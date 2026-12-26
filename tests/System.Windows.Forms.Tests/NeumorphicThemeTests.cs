// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Text.Json;
using System.Windows.Forms.VisualStyles;

namespace System.Windows.Forms.Tests;

/// <summary>The neumorphic themes, and the soft shadows of part styles they are made of.</summary>
public class NeumorphicThemeTests : HeadlessTest
{
    private static double Luminance(Color c)
    {
        static double Channel(int v)
        {
            double s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    private static double Contrast(Color a, Color b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    [Theory]
    [InlineData("neumorphic-light")]
    [InlineData("neumorphic-dark")]
    public void TextContrast_IsAA(string name)
    {
        NTThemeDefinition theme = NTTheme.GetBuiltInTheme(name)!;
        (string Text, string Back)[] pairs =
        [
            ("ControlText", "Control"), ("WindowText", "Window"), ("GrayText", "Control"), ("GrayText", "Window"),
            ("HotTrack", "Control"), ("HighlightText", "Highlight"), ("InfoText", "Info"), ("MenuText", "Menu.Fill"),
            ("InactiveCaptionText", "InactiveCaption"), ("MutedText", "Control"),
            ("Button.Text", "Button.Face"), ("Button.Text", "Button.HotFace"), ("Button.Text", "Button.PressedFace"),
            ("Button.DefaultText", "Button.DefaultFace"), ("Button.DefaultText", "Button.DefaultHotFace"),
            ("Tab.Text", "Control"), ("Tab.SelectedText", "Tab.SelectedFace"), ("Header.Text", "Window"),
            ("Header.Text", "Header.PressedFace"), ("Item.SelectedText", "Item.SelectedFace"),
            ("Item.SelectedText", "Item.SelectedNoFocusFace"), ("Menu.HotText", "Menu.HotFace"),
            ("ChipLabel.Primary", "ChipLabel.PrimarySoft"), ("ChipLabel.Success", "ChipLabel.SuccessSoft"),
            ("ChipLabel.Warning", "ChipLabel.WarningSoft"), ("ChipLabel.Danger", "ChipLabel.DangerSoft"),
            ("ChipLabel.Neutral", "ChipLabel.NeutralSoft"), ("SegmentedButton.Text", "SegmentedButton.Track"),
            ("Stepper.Text", "Control"),
            ("Calendar.Text", "Calendar.Back"), ("Calendar.DayOfWeekText", "Calendar.Back"), ("Calendar.TrailingText", "Calendar.Back"),
            ("Calendar.SelectedText", "Calendar.SelectedBack"), ("Calendar.Text", "Calendar.HotBack"),
            ("ControlText", "Item.SelectedFace"), ("Item.SelectedText", "Button.PressedFace"),
        ];
        foreach ((string text, string back) in pairs)
        {
            double contrast = Contrast(theme.ParseColor("@" + text)!.Value, theme.ParseColor("@" + back)!.Value);
            Assert.True(contrast >= 4.5, $"{name}: {text} on {back} is {contrast:0.00}:1");
        }

        // White text on the filled accent.
        Assert.True(Contrast(Color.White, theme.ParseColor("@ChipLabel.PrimaryFilled")!.Value) >= 4.5);
    }

    [Theory]
    [InlineData("neumorphic-light")]
    [InlineData("neumorphic-dark")]
    public void Button_IsRaised_PressedIsInset(string name)
    {
        Application.SetTheme(name);
        using Form form = new() { ClientSize = new Size(300, 60), StartPosition = FormStartPosition.Manual, Location = new Point(5, 5) };
        Button raised = new() { Bounds = new Rectangle(10, 10, 100, 32), TabStop = false };
        CheckBox pressed = new() { Appearance = Appearance.Button, Checked = true, Bounds = new Rectangle(150, 10, 100, 32), TabStop = false };
        form.Controls.AddRange([raised, pressed]);
        form.Show();
        using Bitmap image = Snapshot(form, "Neumorphic_Buttons_" + name);
        Point origin = form.PointToScreen(Point.Empty) - (Size)form.Location;
        double At(int x, int y) => Luminance(image.GetPixel(origin.X + x, origin.Y + y));
        double surface = At(130, 26);

        // Raised: light above the button, shade below it.
        Assert.True(At(60, 9) > surface, "light above");
        Assert.True(At(60, 44) < surface, "shade below");

        // Inset: shade inside the top edge, lighter at the bottom edge.
        Assert.True(At(200, 13) < At(200, 26), "shade inside the top");
        Assert.True(At(200, 36) > At(200, 26), "light inside the bottom");
    }

    [Fact]
    public void Well_StaysInPlace_WhenTheContentScrolls()
    {
        Application.SetTheme("neumorphic-light");
        using Form form = new() { ClientSize = new Size(260, 160), StartPosition = FormStartPosition.Manual, Location = new Point(5, 5) };
        ListBox list = new() { Bounds = new Rectangle(10, 10, 220, 130), IntegralHeight = false };
        for (int i = 0; i < 100; i++)
        {
            list.Items.Add(string.Empty);
        }

        form.Controls.Add(list);
        form.Show();
        Point origin = form.PointToScreen(Point.Empty) - (Size)form.Location;
        Rectangle edge = new(origin.X + 10, origin.Y + 10, 60, 130);
        using Bitmap before = Snapshot(form, "Neumorphic_Well");
        Assert.True(Luminance(before.GetPixel(edge.X + 30, edge.Y + 1)) < Luminance(before.GetPixel(edge.X + 30, edge.Y + 60)), "shade");

        // The corner outside of the well has the color of the form.
        Assert.Equal(before.GetPixel(edge.X - 5, edge.Y), before.GetPixel(edge.X, edge.Y));

        list.TopIndex = 3;
        list.TopIndex = 17;
        using Bitmap after = Snapshot(form, "Neumorphic_Well_Scrolled");
        for (int y = edge.Top; y < edge.Bottom; y++)
        {
            for (int x = edge.Left; x < edge.Right; x++)
            {
                Assert.True(before.GetPixel(x, y) == after.GetPixel(x, y), $"{x - edge.X},{y - edge.Y}");
            }
        }
    }

    [Fact]
    public void RaisedShadow_ContinuesAroundTheControl_AndFollowsIt()
    {
        Application.SetTheme("neumorphic-light");
        using Form form = new() { ClientSize = new Size(300, 160), StartPosition = FormStartPosition.Manual, Location = new Point(5, 5) };

        // In a container as small as the button: the shadow leaves it.
        Panel row = new() { Bounds = new Rectangle(30, 30, 100, 32) };
        Button button = new() { Dock = DockStyle.Fill, TabStop = false };
        row.Controls.Add(button);
        form.Controls.Add(row);
        form.Show();
        Point origin = form.PointToScreen(Point.Empty) - (Size)form.Location;
        Color At(Bitmap image, int x, int y) => image.GetPixel(origin.X + x, origin.Y + y);

        using Bitmap raised = Snapshot(form, "Neumorphic_Halo");
        Color surface = At(raised, 250, 140), shade = At(raised, 80, 65);   // (the surface is painted on)
        Assert.True(Luminance(At(raised, 80, 28)) > Luminance(surface), "light above the row");
        Assert.True(Luminance(shade) < Luminance(surface), "shade below the row");

        // Flat when disabled.
        button.Enabled = false;
        using Bitmap disabled = Snapshot(form, "Neumorphic_Halo_Disabled");
        Assert.Equal(surface, At(disabled, 80, 28));
        Assert.Equal(surface, At(disabled, 80, 65));

        // Moved with its container: nothing stays where it was.
        button.Enabled = true;
        using Bitmap again = Snapshot(form, "Neumorphic_Halo_Enabled");
        Assert.Equal(shade, At(again, 80, 65));
        row.Location = new Point(150, 90);
        using Bitmap moved = Snapshot(form, "Neumorphic_Halo_Moved");
        Assert.Equal(surface, At(moved, 80, 28));
        Assert.Equal(surface, At(moved, 80, 65));
        Assert.Equal(shade, At(moved, 200, 125));

        row.Visible = false;
        using Bitmap hidden = Snapshot(form, "Neumorphic_Halo_Hidden");
        Assert.Equal(surface, At(hidden, 200, 125));
    }

    private static Form TestForm(params Control[] controls)
    {
        Form form = new() { ClientSize = new Size(360, 260), StartPosition = FormStartPosition.Manual, Location = new Point(5, 5) };
        form.Controls.AddRange(controls);
        form.Show();
        return form;
    }

    private static Func<int, int, Color> Pixels(Form form, Bitmap image)
    {
        Point origin = form.PointToScreen(Point.Empty) - (Size)form.Location;
        return (x, y) => image.GetPixel(origin.X + x, origin.Y + y);
    }

    [Theory]
    [InlineData("neumorphic-light")]
    [InlineData("neumorphic-dark")]
    public void Calendar_IsACard_SelectedDaysAreOneKey(string name)
    {
        Application.SetTheme(name);
        MonthCalendar calendar = new() { Location = new Point(30, 30), TodayDate = new DateTime(2026, 11, 24), MaxSelectionCount = 7, TabStop = false };
        calendar.SelectionRange = new SelectionRange(new DateTime(2026, 11, 10), new DateTime(2026, 11, 12));
        using Form form = TestForm(calendar);
        using Bitmap image = Snapshot(form, "Neumorphic_Calendar_" + name);
        Func<int, int, Color> at = Pixels(form, image);
        Color surface = at(355, 255), key = NTTheme.Get("Calendar.SelectedBack");

        // The corner shows the surface, and the light and the shade go on around the card.
        Assert.NotEqual(NTTheme.Get("Calendar.Back"), at(30, 30));
        int middle = calendar.Left + (calendar.Width / 2);
        Assert.True(Luminance(at(middle, calendar.Top - 2)) > Luminance(surface), "light above");
        Assert.True(Luminance(at(middle, calendar.Bottom + 2)) < Luminance(surface), "shade below");

        // No gap between the selected days.
        Rectangle first = calendar.NTCellBounds(0, 16), last = calendar.NTCellBounds(0, 18);
        int y = calendar.Top + first.Y + 3;
        for (int x = first.Left + 8; x < last.Right - 8; x++)
        {
            Assert.Equal(key, at(calendar.Left + x, y));
        }

        Assert.NotEqual(key, at(calendar.Left + last.Right + 4, y));
    }

    [Theory]
    [InlineData("neumorphic-light")]
    [InlineData("neumorphic-dark")]
    public void ToolStrip_IsARaisedBar(string name)
    {
        Application.SetTheme(name);
        ToolStrip strip = new() { Dock = DockStyle.None, Location = new Point(30, 30), GripStyle = ToolStripGripStyle.Hidden };
        ToolStripButton plain = new("Plain"), on = new() { Checked = true, AutoSize = false, Width = 60 };
        strip.Items.AddRange([plain, on]);
        using Form form = TestForm(strip);
        using Bitmap image = Snapshot(form, "Neumorphic_ToolStrip_" + name);
        Func<int, int, Color> at = Pixels(form, image);
        Color surface = at(355, 255);
        int middle = strip.Left + (strip.Width / 2);
        Assert.True(Luminance(at(middle, strip.Top - 2)) > Luminance(surface), "light above");
        Assert.True(Luminance(at(middle, strip.Bottom + 2)) < Luminance(surface), "shade below");
        Assert.Equal(NTTheme.Get("Button.Face"), at(strip.Left + plain.Bounds.Left + 4, strip.Top + 5));
        Assert.Equal(NTTheme.Get("Button.PressedFace"), at(strip.Left + on.Bounds.Right - 7, strip.Top + (strip.Height / 2)));

        // The colors of an application's own table win.
        strip.Renderer = new ToolStripProfessionalRenderer(new OwnColors());
        using Bitmap own = Snapshot(form, "Neumorphic_ToolStrip_OwnColors_" + name);
        Assert.Equal(Color.Red.ToArgb(), Pixels(form, own)(strip.Left + plain.Bounds.Left + 4, strip.Top + 5).ToArgb());
        Assert.Equal(surface, Pixels(form, own)(middle, strip.Bottom + 2));
    }

    private sealed class OwnColors : ProfessionalColorTable
    {
        public override Color ToolStripGradientBegin => Color.Red;
        public override Color ToolStripGradientMiddle => Color.Red;
        public override Color ToolStripGradientEnd => Color.Red;
    }

    private static DataGridView Grid(DataGridViewSelectionMode mode)
    {
        DataGridView grid = new()
        {
            Bounds = new Rectangle(20, 20, 300, 160), RowHeadersVisible = false, AllowUserToAddRows = false, SelectionMode = mode,
            ReadOnly = true, BackgroundColor = SystemColors.Window, TabStop = false,
        };
        for (int i = 0; i < 4; i++)
        {
            grid.Columns.Add(new DataGridViewTextBoxColumn { Width = 60 });
        }

        for (int i = 0; i < 5; i++)
        {
            grid.Rows.Add();
        }

        return grid;
    }

    [Theory]
    [InlineData("neumorphic-light")]
    [InlineData("neumorphic-dark")]
    public void DataGridView_IsAWell_SelectedRowIsOneKey(string name)
    {
        Application.SetTheme(name);
        DataGridView grid = Grid(DataGridViewSelectionMode.FullRowSelect);
        using Form form = TestForm(grid);
        grid.ClearSelection();
        grid.Rows[2].Selected = true;
        using Bitmap image = Snapshot(form, "Neumorphic_Grid_" + name);
        Func<int, int, Color> at = Pixels(form, image);

        Assert.Equal(at(355, 255), at(grid.Left, grid.Top));   // rounded corner
        Assert.True(Luminance(at(grid.Left + 270, grid.Top + 2)) < Luminance(at(grid.Left + 270, grid.Top + 80)), "shade inside the top");
        Rectangle row = grid.GetRowDisplayRectangle(2, false);
        for (int x = 12; x < 230; x++)
        {
            Assert.Equal(NTTheme.Get("Item.SelectedFace"), at(grid.Left + x, grid.Top + row.Y + (row.Height / 2)));
        }
    }

    [Fact]
    public void DataGridView_JoinsSelectedCells_WhenTheSelectionChanges()
    {
        Application.SetTheme("neumorphic-light");
        DataGridView grid = Grid(DataGridViewSelectionMode.CellSelect);
        using Form form = TestForm(grid);
        grid.ClearSelection();
        grid[1, 2].Selected = true;
        Rectangle cell = grid.GetCellDisplayRectangle(1, 2, false);
        Point edge = new(grid.Left + cell.Right - 1, grid.Top + cell.Y + (cell.Height / 2));
        Color face = NTTheme.Get("Item.SelectedFace");
        using Bitmap one = Snapshot(form, "Neumorphic_Grid_Cell");
        Assert.NotEqual(face, Pixels(form, one)(edge.X, edge.Y));
        grid[2, 2].Selected = true;
        using Bitmap two = Snapshot(form, "Neumorphic_Grid_Cells");
        Assert.Equal(face, Pixels(form, two)(edge.X, edge.Y));
        grid[2, 2].Selected = false;
        using Bitmap back = Snapshot(form, "Neumorphic_Grid_Cell_Again");
        Assert.NotEqual(face, Pixels(form, back)(edge.X, edge.Y));

        // The selection color of the application wins.
        grid.DefaultCellStyle.SelectionBackColor = Color.Lime;
        using Bitmap own = Snapshot(form, "Neumorphic_Grid_OwnColor");
        Assert.Equal(Color.Lime.ToArgb(), Pixels(form, own)(edge.X - 6, edge.Y).ToArgb());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ListBox_SelectedRowIsAKey(bool withCheckBoxes)
    {
        Application.SetTheme("neumorphic-light");
        ListBox list = withCheckBoxes ? new CheckedListBox() : new ListBox();
        list.Bounds = new Rectangle(20, 20, 200, 120);
        list.TabStop = false;
        list.Items.AddRange([" ", " ", " "]);
        using Form form = TestForm(list);
        list.SelectedIndex = 1;
        using Bitmap image = Snapshot(form, "Neumorphic_ListBox_" + withCheckBoxes);
        Rectangle item = list.GetItemRectangle(1);
        Color At(int y) => Pixels(form, image)(list.Left + 100, list.Top + 2 + y);
        Assert.Equal(NTTheme.Get("Item.SelectedFace"), At(item.Y + (item.Height / 2)));
        Assert.True(Luminance(At(item.Bottom - 1)) < Luminance(NTTheme.Get("Window")), "shade below the row");
    }

    [Fact]
    public void OtherThemes_HaveNoSuchParts()
    {
        foreach (string name in Application.BuiltInThemes.Where(n => !n.StartsWith("neumorphic", StringComparison.Ordinal)))
        {
            Application.SetTheme(name);
            Assert.False(NTVisualStyles.IsStyled("MONTHCAL", 1), name);
            Assert.False(NTVisualStyles.IsStyled("MONTHCAL", 5, 1), name);
            Assert.False(NTVisualStyles.IsStyled("TOOLSTRIP", 1), name);
            Assert.False(NTVisualStyles.IsStyled("DATAGRIDVIEW", 1, 3), name);
            Assert.False(NTVisualStyles.IsStyled("LISTBOX", 5, 3), name);
        }
    }

    [Fact]
    public void ButtonThatPaintsItself_HasNoShadowAround()
    {
        Application.SetTheme("neumorphic-light");
        using Form form = new() { ClientSize = new Size(200, 100), StartPosition = FormStartPosition.Manual, Location = new Point(5, 5) };
        form.Controls.Add(new PaintedButton { Bounds = new Rectangle(30, 30, 100, 32) });
        form.Show();
        Point origin = form.PointToScreen(Point.Empty) - (Size)form.Location;
        using Bitmap image = Snapshot(form, "Neumorphic_Halo_OwnPaint");
        Assert.Equal(image.GetPixel(origin.X + 180, origin.Y + 90), image.GetPixel(origin.X + 80, origin.Y + 65));
    }

    private sealed class PaintedButton : Button
    {
        protected override void OnPaint(PaintEventArgs e) => e.Graphics.Clear(Color.Red);
    }

    [Fact]
    public void Shadows_AreInherited_AndRemovedWithAnEmptyList()
    {
        Application.SetTheme("neumorphic-dark");
        Assert.Equal(2, NTVisualStyles.GetStyle("BUTTON", 1, 1).Shadows!.Count);
        Assert.All(NTVisualStyles.GetStyle("BUTTON", 1, 1).Shadows!, s => Assert.False(s.Inner));
        Assert.All(NTVisualStyles.GetStyle("BUTTON", 1, 3).Shadows!, s => Assert.True(s.Inner));
        Assert.True(NTVisualStyles.GetStyle("BUTTON", 1, 4).Shadows is null or { Count: 0 });

        Application.SetTheme("react-light");
        Assert.True(NTVisualStyles.GetStyle("BUTTON", 1, 1).Shadows is null or { Count: 0 });
    }

    [Fact]
    public void Shadow_Parse_RejectsUnknownMembers()
    {
        using JsonDocument good = JsonDocument.Parse("""{ "inner": true, "x": 1, "y": -2.5, "blur": 3, "color": "#102030" }""");
        Assert.Equal(new NTShadow(true, 1, -2.5f, 3, "#102030"), NTShadow.Parse(good.RootElement));
        using JsonDocument bad = JsonDocument.Parse("""{ "spread": 1 }""");
        Assert.Throws<InvalidDataException>(() => NTShadow.Parse(bad.RootElement));
    }
}
