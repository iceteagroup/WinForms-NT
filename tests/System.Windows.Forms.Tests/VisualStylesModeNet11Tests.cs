// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The .NET 11 modern visual styles mode (<see cref="VisualStylesMode.Net11"/>): the modern TextBox, ComboBox, UpDown
///  and GroupBox metrics, layout and painting, drawn with the colors of the theme.
/// </summary>
public class VisualStylesModeNet11Tests : HeadlessTest
{
    private static int FieldHeight(Font font)
        => ModernControlVisualStyles.GetSingleLineTextBoxPreferredHeight(font.Height, BorderStyle.Fixed3D, new Size(1, 1), 1f, 96);

    /// <summary>A form with the four modern controls (and their classic twins when <paramref name="mode"/> is Classic).</summary>
    private static Form CreateForm(VisualStylesMode mode, out TextBox textBox, out NumericUpDown upDown, out ComboBox comboBox, out GroupBox groupBox)
    {
        Form form = new()
        {
            Text = $"VisualStylesMode.{mode}",
            ClientSize = new Size(420, 250),
            StartPosition = FormStartPosition.Manual,
            Location = new Point(10, 10),
            VisualStylesMode = mode,
        };

        textBox = new TextBox { Text = "Text box", Location = new Point(12, 12), Width = 180 };
        TextBox readOnly = new() { Text = "Read-only", ReadOnly = true, Location = new Point(210, 12), Width = 180 };
        upDown = new NumericUpDown { Value = 42, Location = new Point(12, 52), Width = 180 };
        comboBox = new ComboBox { Location = new Point(210, 52), Width = 180, DropDownStyle = ComboBoxStyle.DropDownList };
        comboBox.Items.AddRange(["First", "Second", "Third"]);
        comboBox.SelectedIndex = 1;
        ComboBox editable = new() { Location = new Point(210, 92), Width = 180, Text = "Editable" };
        TextBox disabled = new() { Text = "Disabled", Enabled = false, Location = new Point(12, 92), Width = 180 };
        groupBox = new GroupBox { Text = "Group box", Bounds = new Rectangle(12, 132, 180, 100) };
        groupBox.Controls.Add(new CheckBox { Text = "Check box", Location = groupBox.DisplayRectangle.Location + new Size(6, 4), AutoSize = true });
        GroupBox popup = new() { Text = "Popup", FlatStyle = FlatStyle.Popup, Bounds = new Rectangle(210, 132, 85, 100) };
        GroupBox flat = new() { Text = "Flat", FlatStyle = FlatStyle.Flat, Bounds = new Rectangle(305, 132, 85, 100) };
        form.Controls.AddRange([textBox, readOnly, upDown, comboBox, editable, disabled, groupBox, popup, flat]);
        return form;
    }

    [Fact]
    public void DefaultMode_IsUnchanged()
    {
        Assert.Equal(VisualStylesMode.Classic, Application.DefaultVisualStylesMode);
        using TextBox textBox = new();
        Assert.Equal(textBox.Font.Height + 7, textBox.PreferredHeight);
        using NumericUpDown upDown = new();
        Assert.False(upDown.UseSideBySideButtons);
        using ComboBox comboBox = new();
        Assert.False(comboBox.UsesModernComboAdapter);
    }

    [Fact]
    public void TextBox_Net11_UsesTheModernMetricsAndChrome()
    {
        using Form form = CreateForm(VisualStylesMode.Net11, out TextBox textBox, out _, out _, out _);
        form.Show();
        DoEvents();

        // Metrics: the padding band of ModernControlVisualStyles.GetFieldPadding (Fixed3D: 2 + 1 focus + 2 inset).
        Assert.Equal(FieldHeight(textBox.Font), textBox.PreferredHeight);
        Assert.Equal(textBox.PreferredHeight, textBox.Height);
        // (A single line keeps room for its text: the vertical carve is floored at the font height + 3.)
        Assert.Equal(new Size(textBox.Width - 10, Math.Max(textBox.Height - 10, textBox.Font.Height + 3)), textBox.ClientSize);

        // The read-only text box has the focus (the first one gets it when the form is shown).
        form.Controls[1].Focus();
        DoEvents();
        using Bitmap shot = new(Snapshot(form, "Net11_TextBox"));
        Point origin = Locate(form, textBox);

        // Rounded corners: the corner pixel shows the form; the middle of the bottom edge is the strong stroke.
        Color formBack = NTTheme.Get(KnownColor.Control);
        Assert.Equal(formBack.ToArgb(), shot.GetPixel(origin.X, origin.Y).ToArgb());
        Color strong = ModernControlColorMath.GetFieldStrokeStrong(NTTheme.Get(KnownColor.Window), darkMode: false);
        Assert.Equal(strong.ToArgb(), shot.GetPixel(origin.X + textBox.Width / 2, origin.Y + textBox.Height - 1).ToArgb());

        // Focused: the accent underline.
        textBox.Focus();
        DoEvents();
        using Bitmap focused = new(Snapshot(form, "Net11_TextBox_Focused"));
        Assert.Equal(NTTheme.Accent.ToArgb(), focused.GetPixel(origin.X + textBox.Width / 2, origin.Y + textBox.Height - 1).ToArgb());
    }

    [Fact]
    public void TextBox_ModeChange_SwitchesMetrics()
    {
        using Form form = CreateForm(VisualStylesMode.Classic, out TextBox textBox, out NumericUpDown upDown, out ComboBox comboBox, out _);
        form.Show();
        DoEvents();
        int classicHeight = textBox.Height;
        Assert.Equal(textBox.Font.Height + 7, classicHeight);
        Assert.False(upDown.UseSideBySideButtons);

        form.VisualStylesMode = VisualStylesMode.Net11;
        DoEvents();
        Assert.Equal(FieldHeight(textBox.Font), textBox.Height);
        Assert.Equal(Math.Max(textBox.Height - 10, textBox.Font.Height + 3), textBox.ClientSize.Height);
        Assert.True(upDown.UseSideBySideButtons);
        Assert.Equal(FieldHeight(upDown.Font), upDown.Height);
        Assert.True(comboBox.UsesModernComboAdapter);
        Assert.Equal(FieldHeight(comboBox.Font), comboBox.Height);

        form.VisualStylesMode = VisualStylesMode.Classic;
        DoEvents();
        Assert.Equal(classicHeight, textBox.Height);
        Assert.False(upDown.UseSideBySideButtons);
    }

    [Fact]
    public void UpDown_Net11_SideBySideButtons()
    {
        using Form form = CreateForm(VisualStylesMode.Net11, out _, out NumericUpDown upDown, out _, out _);
        form.Show();
        DoEvents();

        Assert.True(upDown.UseSideBySideButtons);
        Assert.Equal(FieldHeight(upDown.Font), upDown.PreferredHeight);
        UpDownBase.UpDownButtons buttons = upDown._upDownButtons;
        Assert.Equal(upDown.GetModernButtonGroupWidth(), buttons.Width);

        // Decrement on the leading edge, increment on the trailing edge, both inside the frame (inset 4).
        Rectangle up = buttons.GetButtonRectangle(UpDownBase.ButtonID.Up);
        Rectangle down = buttons.GetButtonRectangle(UpDownBase.ButtonID.Down);
        Assert.True(down.Right < up.Left);
        Assert.Equal(up.Height, down.Height);
        Assert.Equal(4, buttons.Top);
        Assert.Equal(upDown.Width - 4, buttons.Right);

        // A click on the trailing button increments.
        Snapshot(form, "Net11_UpDown");
        decimal value = upDown.Value;
        upDown.UpButton();
        Assert.Equal(value + 1, upDown.Value);
    }

    [Fact]
    public void ComboBox_Net11_ModernFieldAndButton()
    {
        using Form form = CreateForm(VisualStylesMode.Net11, out _, out _, out ComboBox comboBox, out _);
        form.Show();
        DoEvents();

        Assert.True(comboBox.UsesModernComboAdapter);
        Assert.Equal(FieldHeight(comboBox.Font), comboBox.PreferredHeight);
        Assert.Equal(comboBox.PreferredHeight, comboBox.Height);

        Rectangle button = comboBox.NTButtonRectangle;
        Assert.Equal(SystemInformation.HorizontalScrollBarArrowWidth + 4, button.Width);
        Assert.Equal(comboBox.ClientSize.Height, button.Height);
        Assert.Equal(comboBox.ClientSize.Width, button.Right);

        using Bitmap shot = new(Snapshot(form, "Net11_ComboBox"));
        Point origin = Locate(form, comboBox);
        Assert.Equal(NTTheme.Get(KnownColor.Control).ToArgb(), shot.GetPixel(origin.X, origin.Y).ToArgb());

        // FlatStyle.System keeps the classic field.
        comboBox.FlatStyle = FlatStyle.System;
        Assert.False(comboBox.UsesModernComboAdapter);
    }

    [Fact]
    public void GroupBox_Net11_CardLayout()
    {
        using Form form = CreateForm(VisualStylesMode.Net11, out _, out _, out _, out GroupBox groupBox);
        form.Show();
        DoEvents();

        // Standard: the caption band (the caption font, 1.15 times larger) and a 4 pixel gap above the card, then the
        // padding only (no frame inset).
        using Font caption = new(groupBox.Font.FontFamily, groupBox.Font.Size * 1.15f, groupBox.Font.Style, groupBox.Font.Unit);
        Rectangle display = groupBox.DisplayRectangle;
        Padding padding = groupBox.Padding;
        Assert.Equal(padding.Left, display.Left);
        Assert.InRange(display.Top, padding.Top + caption.Height + 4 - 1, padding.Top + caption.Height + 4 + 1);
        Assert.Equal(groupBox.Width - padding.Horizontal, display.Width);

        using Bitmap shot = new(Snapshot(form, "Net11_GroupBox"));
        Point origin = Locate(form, groupBox);

        // The card surface is slightly off the form color.
        Color card = shot.GetPixel(origin.X + groupBox.Width / 2, origin.Y + groupBox.Height - 4);
        Assert.NotEqual(NTTheme.Get(KnownColor.Control).ToArgb(), card.ToArgb());
    }

    [Theory]
    [InlineData("windows11-light")]
    [InlineData("windows11-dark")]
    [InlineData("classic")]
    [InlineData("react-light")]
    [InlineData("react-dark")]
    [InlineData("macos-dark")]
    [InlineData("android-light")]
    [InlineData("ios-dark")]
    public void Net11_DrawsWithTheThemeColors(string theme)
    {
        Application.SetTheme(theme);
        using Form form = CreateForm(VisualStylesMode.Net11, out TextBox textBox, out _, out _, out _);
        form.Show();
        textBox.Focus();
        DoEvents();
        using Bitmap shot = new(Snapshot(form, $"Net11_{theme}"));

        // The focus underline is the theme's accent and the field is the theme's window color.
        Point origin = Locate(form, textBox);
        Assert.Equal(NTTheme.Accent.ToArgb(), shot.GetPixel(origin.X + textBox.Width / 2, origin.Y + textBox.Height - 1).ToArgb());
        Assert.Equal(NTTheme.Get(KnownColor.Window).ToArgb(), shot.GetPixel(origin.X + textBox.Width - 6, origin.Y + textBox.Height / 2).ToArgb());
    }

    [Fact]
    public void Net11_BeforeAfter_Screenshots()
    {
        // Documentation images: the same form in the default (Classic) mode and in the Net11 mode, light and dark.
        List<Bitmap> shots = [];
        foreach (string theme in new[] { "windows11-light", "windows11-dark" })
        {
            Application.SetTheme(theme);
            foreach (VisualStylesMode mode in new[] { VisualStylesMode.Classic, VisualStylesMode.Net11 })
            {
                using Form form = CreateForm(mode, out TextBox textBox, out _, out _, out _);
                form.Show();
                textBox.Focus();
                DoEvents();
                shots.Add(new Bitmap(Snapshot(form, $"Net11_{theme}_{mode}")));
            }
        }

        Size cell = shots[0].Size;
        using Bitmap all = new(2 * (cell.Width + 10), 2 * (cell.Height + 10), PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(all))
        {
            g.Clear(Color.FromArgb(0x60, 0x70, 0x80));
            for (int i = 0; i < shots.Count; i++)
            {
                g.DrawImage(shots[i], (i % 2) * (cell.Width + 10), (i / 2) * (cell.Height + 10));
            }
        }

        all.Save(Path.Combine(AppContext.BaseDirectory, "screenshots", "Net11_ClassicVsNet11.png"), ImageFormat.Png);
        shots.ForEach(s => s.Dispose());
    }

    /// <summary>The top left corner of <paramref name="control"/> in the window surface of <paramref name="form"/>.</summary>
    private static Point Locate(Form form, Control control)
    {
        Rectangle window = WindowOf(form).Bounds;
        Point screen = control.Parent!.PointToScreen(control.Location);
        return new Point(screen.X - window.X, screen.Y - window.Y);
    }
}
