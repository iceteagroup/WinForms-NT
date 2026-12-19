// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Globalization;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>
/// The modern DataGridView columns: subtitle, chip, avatar, meter, sparkline and actions
/// (System.Windows.Forms/Modern/DataGridViewColumns).
/// </summary>
public class ModernGridColumnsTests : HeadlessTest
{
    public ModernGridColumnsTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
    }

    public sealed class Order
    {
        public string Number { get; set; } = "";
        public string Customer { get; set; } = "";
        public string City { get; set; } = "";
        public string Status { get; set; } = "";
        public ChipTone StatusTone { get; set; }
        public double Share { get; set; }
        public string ShareText { get; set; } = "";
        public double[] Trend { get; set; } = [];
    }

    private static List<Order> Orders() =>
    [
        new() { Number = "#11077", Customer = "Rattlesnake Canyon Grocery", City = "Albuquerque", Status = "Open", StatusTone = ChipTone.Primary, Share = 15.3, ShareText = "15.3%", Trend = [1, 4, 2, 6, 3, 8] },
        new() { Number = "#11076", Customer = "Bon app'", City = "Marseille", Status = "Shipped", StatusTone = ChipTone.Success, Share = 7.6, ShareText = "7.6%", Trend = [5, 3, 4, 2, 6, 1] },
        new() { Number = "#11075", Customer = "Richter Supermarkt", City = "Genève", Status = "Overdue", StatusTone = ChipTone.Danger, Share = 30, ShareText = "30%", Trend = [2, 2, 3, 3, 4, 4] },
    ];

    private sealed class Grid
    {
        public required Form Form;
        public required DataGridView View;
        public required DataGridViewSubtitleColumn Subtitle;
        public required DataGridViewAvatarColumn Avatar;
        public required DataGridViewChipColumn Chip;
        public required DataGridViewMeterColumn Meter;
        public required DataGridViewSparklineColumn Sparkline;
        public required DataGridViewActionsColumn Actions;
        public required List<Order> Rows;
    }

    private static Grid Create(Action<Grid>? configure = null)
    {
        Form form = new()
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(0, 0),
            ClientSize = new Size(900, 220),
        };

        DataGridView view = new()
        {
            Dock = DockStyle.Fill,
            AutoGenerateColumns = false,
            RowHeadersVisible = false,
            AllowUserToAddRows = false,
            BackgroundColor = Color.White,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
        };
        view.RowTemplate.Height = 52;
        view.DefaultCellStyle.Padding = new Padding(8, 0, 8, 0);
        view.DefaultCellStyle.SelectionBackColor = Color.White;
        view.DefaultCellStyle.SelectionForeColor = Color.Black;

        Grid grid = new()
        {
            Form = form,
            View = view,
            Subtitle = new() { Name = "Number", DataPropertyName = "Number", SubtitleMember = "City", Width = 120 },
            Avatar = new() { Name = "Customer", DataPropertyName = "Customer", SubTextMember = "City", Width = 220 },
            Chip = new() { Name = "Status", DataPropertyName = "Status", ToneMember = "StatusTone", ShowDot = true, Width = 120 },
            Meter = new() { Name = "Share", DataPropertyName = "Share", TextMember = "ShareText", Maximum = 30, Width = 130 },
            Sparkline = new() { Name = "Trend", DataPropertyName = "Trend", ChartType = SparklineChartType.Area, Width = 130 },
            Actions = new() { Name = "Actions", Width = 120 },
            Rows = Orders(),
        };

        grid.Actions.Actions.Add(new CardAction { Name = "view", Text = "View" });
        grid.Actions.Actions.Add(new CardAction { Name = "ship", Text = "Ship", Primary = true });
        view.Columns.AddRange(grid.Subtitle, grid.Avatar, grid.Chip, grid.Meter, grid.Sparkline, grid.Actions);
        configure?.Invoke(grid);
        view.DataSource = new BindingList<Order>(grid.Rows);
        form.Controls.Add(view);
        form.Show();
        view.ClearSelection();
        DoEvents();
        return grid;
    }

    private static HeadlessWindow W(Form form) => WindowOf(form);

    /// <summary>A point of a cell, relative to the cell's top-left corner, in surface coordinates.</summary>
    private static Point At(Grid grid, int column, int row, int x, int y)
    {
        Rectangle r = grid.View.GetCellDisplayRectangle(column, row, cutOverflow: true);
        Assert.False(r.IsEmpty);
        return grid.Form.PointToClient(grid.View.PointToScreen(new Point(r.X + x, r.Y + y)));
    }

    private static Rectangle CellOnSurface(Grid grid, int column, int row)
    {
        Rectangle r = grid.View.GetCellDisplayRectangle(column, row, cutOverflow: true);
        return new Rectangle(grid.Form.PointToClient(grid.View.PointToScreen(r.Location)), r.Size);
    }

    private static void Click(Grid grid, Point p)
    {
        W(grid.Form).Click(p.X, p.Y);
        DoEvents();
    }

    private static int CountNear(Bitmap surface, Rectangle area, Color color, int tolerance = 24)
    {
        int count = 0;
        for (int y = Math.Max(0, area.Top); y < Math.Min(surface.Height, area.Bottom); y++)
        {
            for (int x = Math.Max(0, area.Left); x < Math.Min(surface.Width, area.Right); x++)
            {
                Color c = surface.GetPixel(x, y);
                if (Math.Abs(c.R - color.R) <= tolerance && Math.Abs(c.G - color.G) <= tolerance && Math.Abs(c.B - color.B) <= tolerance)
                {
                    count++;
                }
            }
        }

        return count;
    }

    private static Color Hex(string hex) => ColorTranslator.FromHtml(hex);

    // ---------------------------------------------------------------------------------------------------------
    // Rendering
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Columns_Paint_TheirParts()
    {
        Grid grid = Create();
        using (grid.Form)
        {
            Bitmap surface = Snapshot(grid.Form, "Modern-DataGridViewColumns");

            // Chips: soft backgrounds of the row tones (primary, success, danger).
            Assert.True(CountNear(surface, CellOnSurface(grid, 2, 0), Hex("#EEEDFF"), 6) > 40, "soft primary chip");
            Assert.True(CountNear(surface, CellOnSurface(grid, 2, 1), Hex("#E0F5EB"), 6) > 40, "soft success chip");
            Assert.True(CountNear(surface, CellOnSurface(grid, 2, 2), Hex("#FFE6EA"), 6) > 40, "soft danger chip");

            // Meter: the track and a primary fill proportional to the value (15.3 / 30 ≈ half of the track).
            Rectangle meter = CellOnSurface(grid, 3, 0);
            int fill = CountNear(surface, meter, Hex("#4F46E5"), 10);
            int track = CountNear(surface, meter, Hex("#E3E7EF"), 4);
            Assert.True(fill > 100 && track > 100, $"meter fill {fill}, track {track}");
            Rectangle fullMeter = CellOnSurface(grid, 3, 2);
            Assert.True(CountNear(surface, fullMeter, Hex("#4F46E5"), 10) > fill * 1.6, "a full meter has a longer fill");

            // Sparkline: an area chart in the primary color.
            Assert.True(CountNear(surface, CellOnSurface(grid, 4, 0), Hex("#4F46E5"), 40) > 40, "sparkline line");

            // Avatar: the auto color circle of the initials.
            Rectangle avatar = CellOnSurface(grid, 1, 0);
            avatar.Width = 50;
            (string _, int color) = DataGridViewAvatarColumn.Portrait("Rattlesnake Canyon Grocery");
            string[] backs = ["#DCE3FF", "#D6F3EF", "#FFF0D9", "#F6DEF1", "#E8ECF4"];
            Assert.True(CountNear(surface, avatar, Hex(backs[color]), 4) > 200, "avatar circle");

            // Actions: the primary "Ship" button is filled with the primary color.
            Assert.True(CountNear(surface, CellOnSurface(grid, 5, 0), Hex("#4F46E5"), 10) > 300, "primary action button");
        }
    }

    [Fact]
    public void Columns_Paint_InDarkAndReactThemes()
    {
        // The theme is selected before the grid is created: switching it under a live DataGridView throws on Linux
        // (DataGridView.NTOnThemeChanged creates a UserPreferenceChangedEventArgs, PlatformNotSupportedException).
        try
        {
            foreach (string theme in new[] { "windows11-dark", "react-light" })
            {
                Application.SetTheme(theme);
                Grid grid = Create();
                using (grid.Form)
                {
                    Bitmap surface = Snapshot(grid.Form, $"Modern-DataGridViewColumns-{theme}");
                    Assert.True(CountNear(surface, CellOnSurface(grid, 3, 2), theme.EndsWith("dark") ? Hex("#8B85FF") : Hex("#4F46E5"), 12) > 100, theme);
                }
            }
        }
        finally
        {
            Application.ResetTheme();
        }
    }

    [Fact]
    public void Theme_Palette_Restyles_Cells()
    {
        string path = Path.Combine(Path.GetTempPath(), $"grid-columns-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """{ "name": "grid-test", "base": "windows11-light", "palette": { "DataGridViewVisualCell.SoftSuccess": "#00FF00" } }""");
        try
        {
            Application.SetTheme(path);
            Grid grid = Create();
            using (grid.Form)
            {
                Bitmap surface = Snapshot(grid.Form, "Modern-DataGridViewColumns-palette");
                Assert.True(CountNear(surface, CellOnSurface(grid, 2, 1), Hex("#00FF00"), 4) > 40);
            }
        }
        finally
        {
            Application.ResetTheme();
            File.Delete(path);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Interaction
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void ChipColumn_Click_And_Close()
    {
        List<(string Kind, object? Item)> events = [];
        Grid grid = Create(g =>
        {
            g.Chip.Closable = true;
            g.Chip.ChipClick += (s, e) => events.Add(("click", e.DataBoundItem));
            g.Chip.ChipClosed += (s, e) => events.Add(("close", e.DataBoundItem));
        });

        using (grid.Form)
        {
            Rectangle cell = grid.View.GetCellDisplayRectangle(2, 1, cutOverflow: true);
            int padding = 8;

            // The chip is left aligned and vertically centered: its start is the dot.
            Click(grid, At(grid, 2, 1, padding + 12, cell.Height / 2));
            Assert.Equal(("click", (object?)grid.Rows[1]), events.Single());

            // The close button is the last part of the chip; find it by hit testing along the row.
            DataGridViewVisualCell visual = (DataGridViewVisualCell)grid.View.Rows[1].Cells[2];
            int closeX = Enumerable.Range(0, cell.Width).Last(x => visual.HitTest(1, new Point(x, cell.Height / 2)) == "close");
            Click(grid, At(grid, 2, 1, closeX - 2, cell.Height / 2));
            Assert.Equal(("close", (object?)grid.Rows[1]), events[^1]);

            // Outside the chip: nothing.
            int count = events.Count;
            Click(grid, At(grid, 2, 1, cell.Width - 3, 4));
            Assert.Equal(count, events.Count);
        }
    }

    [Fact]
    public void AvatarColumn_Click_RaisesAvatarClick()
    {
        object? clicked = null;
        Grid grid = Create(g => g.Avatar.AvatarClick += (s, e) => clicked = e.DataBoundItem);
        using (grid.Form)
        {
            Rectangle cell = grid.View.GetCellDisplayRectangle(1, 2, cutOverflow: true);
            Click(grid, At(grid, 1, 2, 8 + 100, cell.Height / 2));
            Assert.Null(clicked); // the name is not the avatar

            Click(grid, At(grid, 1, 2, 8 + 16, cell.Height / 2));
            Assert.Same(grid.Rows[2], clicked);
        }
    }

    [Fact]
    public void ActionsColumn_Buttons_Keyboard_And_Overflow()
    {
        List<(string Action, object? Item)> events = [];
        Grid grid = Create(g => g.Actions.ActionClick += (s, e) => events.Add((e.Action.Name, e.DataBoundItem)));
        using (grid.Form)
        {
            Rectangle cell = grid.View.GetCellDisplayRectangle(5, 0, cutOverflow: true);
            DataGridViewVisualCell visual = (DataGridViewVisualCell)grid.View.Rows[0].Cells[5];
            string?[] roles = Enumerable.Range(0, cell.Width).Select(x => visual.HitTest(0, new Point(x, cell.Height / 2))).ToArray();
            int first = Array.FindIndex(roles, r => r is not null);
            int second = Array.FindIndex(roles, first, r => r is not null && r != roles[first]);
            Assert.True(first >= 0 && second > first);

            Click(grid, At(grid, 5, 0, first + 3, cell.Height / 2));
            Click(grid, At(grid, 5, 0, second + 3, cell.Height / 2));
            Assert.Equal([("view", (object?)grid.Rows[0]), ("ship", grid.Rows[0])], events);

            // Enter on the cell runs the first enabled action.
            grid.Actions.Actions[0].Enabled = false;
            grid.View.CurrentCell = grid.View.Rows[2].Cells[5];
            grid.View.Focus();
            W(grid.Form).KeyPress(Keys.Enter);
            DoEvents();
            Assert.Equal(("ship", (object?)grid.Rows[2]), events[^1]);

            // A disabled action does not hit.
            Assert.Null(visual.HitTest(0, new Point(first + 3, cell.Height / 2)));

            // Overflow: with one button, the second action goes to the "…" menu.
            grid.Actions.Overflow = 1;
            DoEvents();
            string?[] withMenu = Enumerable.Range(0, cell.Width).Select(x => visual.HitTest(0, new Point(x, cell.Height / 2))).ToArray();
            Assert.Contains("overflow", withMenu);
        }
    }

    [Fact]
    public void ActionsColumn_ShowOnHover_HidesButtons()
    {
        Grid grid = Create(g => g.Actions.ShowOnHover = true);
        using (grid.Form)
        {
            grid.View.CurrentCell = grid.View.Rows[0].Cells[0];
            DoEvents();
            Rectangle cell = grid.View.GetCellDisplayRectangle(5, 2, cutOverflow: true);
            DataGridViewVisualCell visual = (DataGridViewVisualCell)grid.View.Rows[2].Cells[5];
            Assert.All(Enumerable.Range(0, cell.Width), x => Assert.Null(visual.HitTest(2, new Point(x, cell.Height / 2))));

            Bitmap surface = Snapshot(grid.Form, "Modern-DataGridViewColumns-hover");
            Assert.Equal(0, CountNear(surface, CellOnSurface(grid, 5, 2), Hex("#4F46E5"), 10));
            Assert.True(CountNear(surface, CellOnSurface(grid, 5, 0), Hex("#4F46E5"), 10) > 300, "the current row shows its actions");
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Model
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void ChipColumn_Tones_FromMemberOrMap()
    {
        DataGridViewChipColumn column = new() { DataPropertyName = "Status" };
        column.ToneMap["shipped"] = ChipTone.Success;
        Assert.Equal(ChipTone.Success, column.ToneMap["SHIPPED"]);
        Assert.Throws<InvalidEnumArgumentException>(() => column.ToneMap["x"] = (ChipTone)99);

        // The tone member wins over the map (Create binds StatusTone).
        Grid grid = Create(g => g.Chip.ToneMap["Shipped"] = ChipTone.Warning);
        using (grid.Form)
        {
            Bitmap surface = Snapshot(grid.Form, "Modern-DataGridViewColumns-tones");
            Assert.True(CountNear(surface, CellOnSurface(grid, 2, 1), Hex("#E0F5EB"), 6) > 40);
            Assert.Equal(0, CountNear(surface, CellOnSurface(grid, 2, 1), Hex("#FFF1DF"), 3));
        }
    }

    [Fact]
    public void MeterColumn_Thresholds_SelectTheTone()
    {
        DataGridViewMeterColumn column = new();
        Assert.Equal(MeterTone.Primary, column.ToneOf(5));
        column.Thresholds.Add(new MeterThreshold(0, MeterTone.Danger));
        column.Thresholds.Add(new MeterThreshold(10, MeterTone.Success));
        column.Thresholds.Add(new MeterThreshold(5, MeterTone.Warning));
        Assert.Equal(MeterTone.Danger, column.ToneOf(2));
        Assert.Equal(MeterTone.Warning, column.ToneOf(5));
        Assert.Equal(MeterTone.Success, column.ToneOf(50));
        Assert.Equal(MeterTone.Primary, column.ToneOf(-1));
    }

    [Fact]
    public void SparklineColumn_Geometry_MatchesTheWebRenderer()
    {
        (PointF[] line, float baseline) = DataGridViewSparklineColumn.Geometry([0, 5, 10], null, null, 92, 30, "line", rtl: false);
        Assert.Equal(new PointF(0, 30), line[0]);
        Assert.Equal(new PointF(46, 15), line[1]);
        Assert.Equal(new PointF(92, 0), line[2]);
        Assert.Equal(30, baseline);

        // Bars include zero and are centered in their slots.
        (PointF[] bars, float zero) = DataGridViewSparklineColumn.Geometry([5, 10], null, null, 92, 30, "bar", rtl: false);
        Assert.Equal(23, bars[0].X);
        Assert.Equal(69, bars[1].X);
        Assert.Equal(30, zero);

        // A flat series gets a ±5% (at least ±1) range; right to left mirrors x.
        (PointF[] flat, _) = DataGridViewSparklineColumn.Geometry([4, 4], null, null, 92, 30, "line", rtl: true);
        Assert.Equal(15, flat[0].Y, 3);
        Assert.Equal(92, flat[0].X);

        Assert.Empty(DataGridViewSparklineColumn.Geometry([], null, null, 92, 30, "line", false).Points);
    }

    [Fact]
    public void AvatarColumn_Portrait()
    {
        Assert.Equal("NK", DataGridViewAvatarColumn.Portrait("Nancy King").Initials);
        Assert.Equal("B", DataGridViewAvatarColumn.Portrait("bon").Initials);
        Assert.Equal("?", DataGridViewAvatarColumn.Portrait("  ").Initials);
        Assert.InRange(DataGridViewAvatarColumn.Portrait("Nancy King").Color, 0, 4);
    }

    [Fact]
    public void Columns_Validate_And_Clone()
    {
        DataGridViewAvatarColumn avatar = new() { Size = 40, Shape = AvatarShape.Rounded, TextMember = "Name", SubTextMember = "Title", ImageMember = "Photo", AutoColor = false };
        Assert.Throws<ArgumentOutOfRangeException>(() => avatar.Size = 8);
        Assert.Throws<InvalidCastException>(() => avatar.CellTemplate = new DataGridViewChipCell());
        var avatarClone = (DataGridViewAvatarColumn)avatar.Clone();
        Assert.Equal((40, AvatarShape.Rounded, "Name", "Title", "Photo", false), (avatarClone.Size, avatarClone.Shape, avatarClone.TextMember, avatarClone.SubTextMember, avatarClone.ImageMember, avatarClone.AutoColor));

        DataGridViewMeterColumn meter = new() { Maximum = 5, BarHeight = 8, ShowText = false };
        meter.Thresholds.Add(new MeterThreshold(1, MeterTone.Success));
        Assert.Throws<ArgumentOutOfRangeException>(() => meter.Maximum = 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => meter.BarHeight = 65);
        var meterClone = (DataGridViewMeterColumn)meter.Clone();
        Assert.Equal(5, meterClone.Maximum);
        Assert.Equal(8, meterClone.BarHeight);
        Assert.False(meterClone.ShowText);
        Assert.Single(meterClone.Thresholds);

        DataGridViewSparklineColumn sparkline = new() { Minimum = 0, Maximum = 10, ShowValue = true, ValueFormat = "{0:C0}", Tone = SparklineTone.Success };
        Assert.Throws<ArgumentOutOfRangeException>(() => sparkline.Minimum = 10);
        Assert.Throws<FormatException>(() => sparkline.ValueFormat = "{1}");
        var sparklineClone = (DataGridViewSparklineColumn)sparkline.Clone();
        Assert.Equal((0d, 10d, true, "{0:C0}", SparklineTone.Success), (sparklineClone.Minimum!.Value, sparklineClone.Maximum!.Value, sparklineClone.ShowValue, sparklineClone.ValueFormat, sparklineClone.Tone));

        DataGridViewChipColumn chip = new() { Variant = ChipVariant.Outline, Closable = true, ShowDot = true, ToneMember = "Tone" };
        chip.ToneMap["a"] = ChipTone.Danger;
        var chipClone = (DataGridViewChipColumn)chip.Clone();
        Assert.Equal((ChipVariant.Outline, true, true, "Tone", ChipTone.Danger), (chipClone.Variant, chipClone.Closable, chipClone.ShowDot, chipClone.ToneMember, chipClone.ToneMap["a"]));

        DataGridViewActionsColumn actions = new() { Overflow = 1, IconOnly = false, ShowOnHover = true };
        actions.Actions.Add(new CardAction { Name = "a", Text = "A" });
        Assert.Throws<ArgumentOutOfRangeException>(() => actions.Overflow = -1);
        var actionsClone = (DataGridViewActionsColumn)actions.Clone();
        Assert.Equal((1, false, true, "a"), (actionsClone.Overflow, actionsClone.IconOnly, actionsClone.ShowOnHover, actionsClone.Actions[0].Name));
        Assert.NotSame(actions.Actions[0], actionsClone.Actions[0]);

        DataGridViewSubtitleColumn subtitle = new() { SubtitleMember = "Detail", Monospace = true };
        var subtitleClone = (DataGridViewSubtitleColumn)subtitle.Clone();
        Assert.Equal(("Detail", true), (subtitleClone.SubtitleMember, subtitleClone.Monospace));
        Assert.True(subtitle.ReadOnly);
    }
}
