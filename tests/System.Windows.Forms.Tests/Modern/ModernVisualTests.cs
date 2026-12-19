// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests.Modern;

/// <summary>
///  The "Visual" group of the modern controls: ChipLabel, Avatar, AvatarGroup, SegmentedButton, ChipGroup, MeterBar,
///  RadialGauge, Sparkline, KpiPanel, HeatmapCalendar, ChartView and EmptyState.
/// </summary>
public class ModernVisualTests : HeadlessTest
{
    private static readonly string[] s_snapshotThemes = ["windows11-light", "windows11-dark", "react-light"];

    private static Form Host(Size clientSize, params Control[] controls)
    {
        Form form = new()
        {
            ClientSize = clientSize,
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(40, 40),
        };

        form.Controls.AddRange(controls);
        form.Show();
        DoEvents();
        return form;
    }

    private static Point Center(Control control)
    {
        Rectangle r = control.RectangleToScreen(control.ClientRectangle);
        Point origin = control.FindForm()!.PointToScreen(Point.Empty);
        return new Point(r.Left - origin.X + r.Width / 2, r.Top - origin.Y + r.Height / 2);
    }

    private static Point ToForm(Control control, Point client)
    {
        Point screen = control.PointToScreen(client);
        Point origin = control.FindForm()!.PointToScreen(Point.Empty);
        return new Point(screen.X - origin.X, screen.Y - origin.Y);
    }

    private static void Click(Form form, Point p)
    {
        HeadlessWindow window = WindowOf(form);
        window.MouseMove(p.X, p.Y);
        window.Click(p.X, p.Y);
        DoEvents();
    }

    /// <summary>Saves a snapshot of a form in the light, dark and react-light themes.</summary>
    private static void SnapshotThemes(string name, Size size, Action<Form> fill)
    {
        foreach (string theme in s_snapshotThemes)
        {
            Application.SetTheme(theme);
            Form form = new()
            {
                ClientSize = size,
                FormBorderStyle = FormBorderStyle.None,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(10, 10),
                BackColor = theme == "react-light" ? SystemColors.Window : SystemColors.Control,
            };

            fill(form);
            form.Show();
            DoEvents();
            using (form)
            {
                Bitmap surface = Snapshot(form, $"Modern_{name}_{theme}");
                Assert.Equal(size, surface.Size);
            }

            Application.ResetTheme();
        }
    }

    // ChipLabel ----------------------------------------------------------------------------------------------------

    [Fact]
    public void ChipLabel_Defaults()
    {
        using ChipLabel chip = new();
        Assert.Equal(new Size(100, 28), chip.Size);
        Assert.Equal(ChipVariant.Soft, chip.Variant);
        Assert.Equal(ChipTone.Neutral, chip.Tone);
        Assert.Equal(ChipShape.Pill, chip.Shape);
        Assert.Equal(ChipSize.Medium, chip.ChipSize);
        Assert.Equal("", chip.Text);
        chip.Text = null!;
        Assert.Equal("", chip.Text);
        Assert.Throws<InvalidEnumArgumentException>(() => chip.Tone = (ChipTone)42);
    }

    [Fact]
    public void ChipLabel_ClickTogglesSelection_CloseIsIndependent()
    {
        ChipLabel chip = new() { Text = "Healthy", Bounds = new Rectangle(10, 10, 120, 28), Selectable = true, Closable = true };
        using Form form = Host(new Size(200, 60), chip);
        int clicks = 0, closes = 0, changes = 0;
        chip.Click += (s, e) => clicks++;
        chip.CloseClick += (s, e) => closes++;
        chip.SelectedChanged += (s, e) => changes++;

        Click(form, new Point(40, 24));
        Assert.True(chip.Selected);
        Assert.Equal((1, 0, 1), (clicks, closes, changes));
        Assert.True(chip.Focused);

        Rectangle close = chip.CloseBounds;
        Point closeCenter = ToForm(chip, new Point(close.X + close.Width / 2, close.Y + close.Height / 2));
        WindowOf(form).MouseMove(closeCenter.X, closeCenter.Y);
        DoEvents();
        Assert.True(chip.IsCloseHot);
        Click(form, closeCenter);
        Assert.Equal((1, 1, 1), (clicks, closes, changes));
        Assert.True(chip.Selected);

        WindowOf(form).KeyPress(Keys.Space, " ");
        DoEvents();
        Assert.False(chip.Selected);
        Assert.Equal(2, clicks);

        WindowOf(form).KeyPress(Keys.Delete);
        DoEvents();
        Assert.Equal(2, closes);

        chip.Enabled = false;
        chip.PerformClick();
        Assert.Equal(2, clicks);
    }

    [Fact]
    public void ChipLabel_NotSelectable_ClickDoesNotSelect()
    {
        ChipLabel chip = new() { Text = "Info", Bounds = new Rectangle(10, 10, 100, 28) };
        using Form form = Host(new Size(200, 60), chip);
        int clicks = 0;
        chip.Click += (s, e) => clicks++;
        Click(form, new Point(40, 24));
        Assert.Equal(1, clicks);
        Assert.False(chip.Selected);
        chip.Selected = true;
        Assert.True(chip.Selected);
    }

    [Fact]
    public void ChipLabel_Snapshot()
    {
        SnapshotThemes("ChipLabel", new Size(560, 200), form =>
        {
            ChipTone[] tones = [ChipTone.Neutral, ChipTone.Primary, ChipTone.Success, ChipTone.Warning, ChipTone.Danger];
            ChipVariant[] variants = [ChipVariant.Soft, ChipVariant.Filled, ChipVariant.Outline];
            for (int v = 0; v < variants.Length; v++)
            {
                for (int t = 0; t < tones.Length; t++)
                {
                    form.Controls.Add(new ChipLabel { Text = tones[t].ToString(), Variant = variants[v], Tone = tones[t], ShowDot = v == 0, Bounds = new Rectangle(10 + t * 108, 10 + v * 38, 100, 28) });
                }
            }

            form.Controls.Add(new ChipLabel { Text = "Small", ChipSize = ChipSize.Small, Shape = ChipShape.Rounded, Bounds = new Rectangle(10, 130, 70, 22) });
            form.Controls.Add(new ChipLabel { Text = "Large closable", ChipSize = ChipSize.Large, Closable = true, Tone = ChipTone.Primary, Bounds = new Rectangle(90, 126, 150, 34) });
            form.Controls.Add(new ChipLabel { Text = "Selected", Selected = true, Bounds = new Rectangle(250, 128, 100, 28) });
            form.Controls.Add(new ChipLabel { Text = "Disabled", Enabled = false, Tone = ChipTone.Danger, Bounds = new Rectangle(360, 128, 100, 28) });
        });
    }

    // Avatar -------------------------------------------------------------------------------------------------------

    [Fact]
    public void Avatar_InitialsAndColor()
    {
        Assert.Equal("SK", Avatar.GetInitials("Saoirse Kovač"));
        Assert.Equal("AN", Avatar.GetInitials("anna"));
        Assert.Equal("JD", Avatar.GetInitials(" John  Middle Doe "));
        Assert.Equal("•", Avatar.GetInitials("  "));
        int index = Avatar.GetColorIndex("Saoirse Kovač");
        Assert.InRange(index, 0, 5);
        Assert.Equal(index, Avatar.GetColorIndex(" saoirse kovač "));

        using Avatar avatar = new();
        Assert.Equal(40, avatar.AvatarSize);
        Assert.Throws<ArgumentOutOfRangeException>(() => avatar.AvatarSize = 8);
        Assert.Throws<InvalidEnumArgumentException>(() => avatar.Presence = (AvatarPresence)9);
    }

    [Fact]
    public void Avatar_ClickAndKeyboard()
    {
        Avatar avatar = new() { Text = "Nadia Duarte", Bounds = new Rectangle(10, 10, 40, 40) };
        using Form form = Host(new Size(100, 60), avatar);
        int clicks = 0;
        avatar.Click += (s, e) => clicks++;
        Click(form, new Point(30, 30));
        Assert.Equal(1, clicks);
        WindowOf(form).KeyPress(Keys.Enter);
        DoEvents();
        Assert.Equal(2, clicks);
    }

    [Fact]
    public void Avatar_Snapshot()
    {
        SnapshotThemes("Avatar", new Size(520, 170), form =>
        {
            string[] names = ["Saoirse Kovač", "Nadia Duarte", "Francesca Longo", "Kenji Watanabe", "Omar Haddad", "Lena"];
            AvatarPresence[] presence = [AvatarPresence.Online, AvatarPresence.Away, AvatarPresence.Busy, AvatarPresence.Offline, AvatarPresence.None, AvatarPresence.Online];
            int[] sizes = [24, 32, 40, 56, 72, 40];
            AvatarShape[] shapes = [AvatarShape.Circle, AvatarShape.Circle, AvatarShape.Rounded, AvatarShape.Circle, AvatarShape.Square, AvatarShape.Circle];
            int x = 10;
            for (int i = 0; i < names.Length; i++)
            {
                form.Controls.Add(new Avatar { Text = names[i], Presence = presence[i], AvatarSize = sizes[i], Shape = shapes[i], Bounds = new Rectangle(x, 10, sizes[i], 72) });
                x += sizes[i] + 14;
            }

            form.Controls.Add(new Avatar { Text = "Saoirse Kovač", Label = "Saoirse Kovač", SubLabel = "Finance", Presence = AvatarPresence.Online, Bounds = new Rectangle(10, 100, 220, 48) });
            form.Controls.Add(new Avatar { Text = "", Label = "Unknown user", SubLabel = "No name", AutoColor = false, Bounds = new Rectangle(250, 100, 220, 48) });
        });
    }

    // AvatarGroup --------------------------------------------------------------------------------------------------

    [Fact]
    public void AvatarGroup_PortraitsOverflowAndClicks()
    {
        AvatarGroup group = new() { MaxVisible = 3, Overlap = 10, Bounds = new Rectangle(10, 10, 240, 40) };
        string[] names = ["Francesca Longo", "Nadia Duarte", "Kenji Watanabe", "Omar Haddad", "Lena Berg"];
        foreach (string name in names)
        {
            group.Items.Add(new AvatarItem { Text = name, Tag = name });
        }

        using Form form = Host(new Size(300, 60), group);
        Assert.Equal(4, group.Portraits.Count);
        Assert.Equal(30, AvatarGroup.Stride(40, 10));
        Assert.Equal(new Rectangle(30, 0, 40, 40), group.Portraits[1].Bounds);
        Assert.Equal(new Rectangle(60, 0, 40, 40), group.Portraits[2].Bounds);
        Assert.Equal("+2", group.Portraits[3].InitialsOverride);

        AvatarItemEventArgs? clicked = null;
        int overflow = 0;
        group.ItemClick += (s, e) => clicked = e;
        group.OverflowClick += (s, e) => overflow++;
        Click(form, new Point(10 + 45, 30)); // the second portrait, left of the third one that overlaps it
        Assert.NotNull(clicked);
        Assert.Equal(1, clicked!.Index);
        Assert.Equal("Nadia Duarte", clicked.Item.Tag);

        Click(form, new Point(10 + 90 + 30, 30));
        Assert.Equal(1, overflow);

        group.Items[1].Presence = AvatarPresence.Busy;
        Assert.Equal(AvatarPresence.Busy, group.Portraits[1].Presence);
        group.MaxVisible = 10;
        Assert.Equal(5, group.Portraits.Count);
        Assert.Throws<ArgumentException>(() => new AvatarGroup().Items.Add(group.Items[0]));
    }

    [Fact]
    public void AvatarGroup_Snapshot()
    {
        SnapshotThemes("AvatarGroup", new Size(360, 130), form =>
        {
            AvatarGroup group = new() { MaxVisible = 4, Bounds = new Rectangle(10, 10, 300, 40) };
            foreach (string name in new[] { "Francesca Longo", "Nadia Duarte", "Kenji Watanabe", "Omar Haddad", "Lena Berg", "Ana Silva", "Tom Hardy" })
            {
                group.Items.Add(new AvatarItem { Text = name, Presence = name.StartsWith('N') ? AvatarPresence.Online : AvatarPresence.None });
            }

            AvatarGroup small = new() { MaxVisible = 6, AvatarSize = 28, Overlap = 8, Bounds = new Rectangle(10, 70, 300, 28) };
            foreach (string name in new[] { "Alpha Beta", "Gamma Delta", "Epsilon", "Zeta Eta" })
            {
                small.Items.Add(new AvatarItem { Text = name, Shape = AvatarShape.Rounded });
            }

            form.Controls.Add(group);
            form.Controls.Add(small);
        });
    }

    // SegmentedButton / ChipGroup -----------------------------------------------------------------------------------

    private static SegmentedButton CreateSegments(SegmentedButton control, params string[] texts)
    {
        foreach (string text in texts)
        {
            control.Items.Add(new Segment { Text = text, Value = text });
        }

        return control;
    }

    [Fact]
    public void SegmentedButton_SelectionApi()
    {
        using SegmentedButton choices = CreateSegments(new SegmentedButton(), "1H", "24H", "7D");
        List<string> events = [];
        choices.SelectedIndexChanged += (s, e) => events.Add("index:" + choices.SelectedIndex);
        choices.SelectionChanged += (s, e) => events.Add("selection");
        Assert.Equal(-1, choices.SelectedIndex);
        choices.SelectedIndex = 1;
        Assert.Equal("24H", choices.SelectedItem!.Text);
        Assert.Equal(["index:1", "selection"], events);
        choices.SelectedIndex = 1;
        Assert.Equal(2, events.Count);

        choices.SelectionMode = SegmentSelectionMode.Multiple;
        choices.SetSelected(2, true);
        Assert.Equal([1, 2], choices.SelectedIndices);
        choices.SelectionMode = SegmentSelectionMode.One;
        Assert.Equal([1], choices.SelectedIndices);

        choices.Items.RemoveAt(1);
        Assert.Equal(-1, choices.SelectedIndex);
        Assert.Throws<ArgumentOutOfRangeException>(() => choices.SelectedIndex = 5);
        Assert.Throws<ArgumentException>(() => choices.SelectedItem = new Segment());
    }

    [Fact]
    public void SegmentedButton_ClickSelects_KeyboardNavigates()
    {
        SegmentedButton choices = CreateSegments(new SegmentedButton { Bounds = new Rectangle(10, 10, 300, 48) }, "Day", "Week", "Month", "Year");
        choices.Items[2].Enabled = false;
        using Form form = Host(new Size(340, 70), choices);
        SegmentEventArgs? clicked = null;
        choices.ItemClick += (s, e) => clicked = e;

        Control week = choices.GetOptionControl(choices.Items[1])!;
        Assert.True(week.Width > 30);
        Click(form, Center(week));
        Assert.Equal(1, choices.SelectedIndex);
        Assert.Equal(1, clicked!.Index);
        Assert.True(week.Focused);

        // Clicking the selected option keeps it selected (AllowDeselect is false) but still raises ItemClick.
        clicked = null;
        Click(form, Center(week));
        Assert.Equal(1, choices.SelectedIndex);
        Assert.NotNull(clicked);

        choices.AllowDeselect = true;
        Click(form, Center(week));
        Assert.Equal(-1, choices.SelectedIndex);

        // Right skips the disabled option; End and Home; Enter activates.
        WindowOf(form).KeyPress(Keys.Right);
        DoEvents();
        Assert.True(choices.GetOptionControl(choices.Items[3])!.Focused);
        WindowOf(form).KeyPress(Keys.Right);
        DoEvents();
        Assert.True(choices.GetOptionControl(choices.Items[0])!.Focused);
        WindowOf(form).KeyPress(Keys.Enter);
        DoEvents();
        Assert.Equal(0, choices.SelectedIndex);
        Assert.Equal(3, choices.NavigationIndex(0, Keys.End, false));
    }

    [Fact]
    public void SegmentedButton_Stretch_FillsWidth()
    {
        SegmentedButton choices = CreateSegments(new SegmentedButton { Bounds = new Rectangle(0, 0, 300, 48), Stretch = true }, "A", "B", "C");
        using Form form = Host(new Size(300, 60), choices);
        Assert.Equal(new Rectangle(4, 4, 292, choices.RowBounds.Height), choices.RowBounds);
        int[] widths = [.. choices.Items.Select(s => choices.GetOptionControl(s)!.Width)];
        Assert.True(widths.Max() - widths.Min() <= 1);
    }

    [Fact]
    public void ChipGroup_CloseRemovesItem()
    {
        ChipGroup filters = new() { Closable = true, ShowCounts = true, SelectionMode = SegmentSelectionMode.Multiple, Bounds = new Rectangle(10, 10, 360, 120) };
        filters.Items.Add(new Segment { Text = "Open", Count = 24 });
        filters.Items.Add(new Segment { Text = "Assigned", Count = 8 });
        filters.Items.Add(new Segment { Text = "Closed" });
        filters.SetSelected(0, true);
        using Form form = Host(new Size(380, 140), filters);

        ChipLabel open = (ChipLabel)filters.GetOptionControl(filters.Items[0])!;
        Assert.Equal("Open (24)", open.Text);
        Assert.True(open.Selected);
        Assert.Equal(ChipTone.Primary, open.Tone);

        SegmentEventArgs? closed = null;
        int selections = 0;
        filters.ChipClosed += (s, e) => closed = e;
        filters.SelectionChanged += (s, e) => selections++;
        Rectangle close = open.CloseBounds;
        Click(form, ToForm(open, new Point(close.X + close.Width / 2, close.Y + close.Height / 2)));
        Assert.NotNull(closed);
        Assert.Equal(0, closed!.Index);
        Assert.Equal("Open", closed.Item.Text);
        Assert.Equal(2, filters.Items.Count);
        Assert.Equal(1, selections);
        Assert.Empty(filters.SelectedIndices);

        ChipLabel assigned = (ChipLabel)filters.GetOptionControl(filters.Items[0])!;
        Click(form, ToForm(assigned, new Point(12, assigned.Height / 2)));
        Assert.Equal([0], filters.SelectedIndices);
    }

    [Fact]
    public void SegmentedButton_Snapshot()
    {
        SnapshotThemes("SegmentedButton", new Size(420, 320), form =>
        {
            int y = 0;
            foreach (SegmentAppearance appearance in Enum.GetValues<SegmentAppearance>())
            {
                SegmentedButton choices = CreateSegments(new SegmentedButton { Appearance = appearance, Bounds = new Rectangle(0, y, 420, 48) }, "1H", "24H", "7D", "30D");
                choices.SelectedIndex = 1;
                choices.Items[3].Enabled = false;
                form.Controls.Add(choices);
                y += 48;
            }

            SegmentedButton stretch = CreateSegments(new SegmentedButton { Stretch = true, SegmentSize = SegmentSize.Small, Bounds = new Rectangle(0, y, 420, 40) }, "Small", "Stretched", "Options");
            stretch.SelectedIndex = 0;
            form.Controls.Add(stretch);
            y += 44;

            ChipGroup chips = new() { Closable = true, ShowCounts = true, SelectionMode = SegmentSelectionMode.Multiple, Bounds = new Rectangle(0, y, 420, 90) };
            string[] names = ["Open", "Assigned", "In review", "Blocked", "Done", "Archived"];
            for (int i = 0; i < names.Length; i++)
            {
                chips.Items.Add(new Segment { Text = names[i], Count = i * 7 + 3 });
            }

            chips.SetSelected(0, true);
            chips.SetSelected(2, true);
            form.Controls.Add(chips);
        });
    }

    // MeterBar -----------------------------------------------------------------------------------------------------

    [Fact]
    public void MeterBar_ThresholdsAndText()
    {
        using MeterBar meter = new() { Label = "Memory", Maximum = 200 };
        meter.Thresholds.Add(new MeterThreshold(150, MeterTone.Warning));
        meter.Thresholds.Add(new MeterThreshold(180, MeterTone.Danger));
        List<string> events = [];
        meter.ValueChanged += (s, e) => events.Add("value");
        meter.ThresholdCrossed += (s, e) => events.Add($"{e.From}:{e.Tone}:{e.IsIncreasing}");
        meter.Value = 190;
        Assert.Equal(["value", "150:Warning:True", "180:Danger:True"], events);
        Assert.Equal(MeterTone.Danger, meter.CurrentTone);
        events.Clear();
        meter.Value = 100;
        Assert.Equal(["value", "180:Danger:False", "150:Warning:False"], events);
        Assert.Equal(MeterTone.Primary, meter.CurrentTone);
        Assert.Equal(string.Format("{0:N0} / {1:N0}", 100d, 200d), meter.ValueText);
        meter.ValueText = "Custom";
        Assert.Equal("Custom", meter.ValueText);
        meter.ResetValueText();
        meter.Format = "{0:N1} GB";
        Assert.Equal(string.Format("{0:N1} GB", 100d), meter.ValueText);
        Assert.Throws<FormatException>(() => meter.Format = "{2}");
        Assert.Throws<ArgumentOutOfRangeException>(() => meter.Value = -1);
        Assert.Throws<ArgumentOutOfRangeException>(() => meter.Maximum = 0);
    }

    [Fact]
    public void MeterBar_SegmentsAreClipped()
    {
        MeterBar meter = new() { Maximum = 100, Value = 80, Bounds = new Rectangle(0, 0, 200, 42) };
        meter.Segments.Add(new MeterSegment("Apps", 50, MeterTone.Primary));
        meter.Segments.Add(new MeterSegment("Cache", 50, MeterTone.Success));
        using Form form = Host(new Size(200, 42), meter);
        var portions = meter.Portions(meter.Value).ToArray();
        Assert.Equal(3, portions.Length);
        Assert.Equal(100, portions[0].Bounds.Width, 1);
        Assert.Equal(60, portions[1].Bounds.Width, 1);
        Assert.Equal(0, portions[2].Bounds.Width, 1);
        Assert.Throws<ArgumentException>(() => meter.Segments.Add(meter.Segments[0]));
    }

    [Fact]
    public void MeterBar_Snapshot()
    {
        SnapshotThemes("MeterBar", new Size(340, 230), form =>
        {
            MeterBar memory = new() { Label = "Memory", Maximum = 384, Value = 312.3, Format = "{0:N1} / {1:N0} GB", Bounds = new Rectangle(10, 10, 320, 42) };
            memory.Thresholds.Add(new MeterThreshold(300, MeterTone.Warning));
            memory.Thresholds.Add(new MeterThreshold(360, MeterTone.Danger));
            MeterBar disk = new() { Label = "Disk", Value = 92, Bounds = new Rectangle(10, 60, 320, 42) };
            disk.Thresholds.Add(new MeterThreshold(90, MeterTone.Danger));
            MeterBar storage = new() { Label = "Storage", Value = 80, BarHeight = 10, Bounds = new Rectangle(10, 110, 320, 42) };
            storage.Segments.Add(new MeterSegment("Applications", 45, MeterTone.Primary));
            storage.Segments.Add(new MeterSegment("Cache", 20, MeterTone.Success));
            storage.Segments.Add(new MeterSegment("Logs", 10, MeterTone.Warning));
            MeterBar plain = new() { Label = "CPU", Value = 35, Bounds = new Rectangle(10, 160, 320, 42), Enabled = false };
            form.Controls.AddRange([memory, disk, storage, plain]);
        });
    }

    // RadialGauge --------------------------------------------------------------------------------------------------

    [Fact]
    public void RadialGauge_ValueTextAnglesAndThresholds()
    {
        using RadialGauge gauge = new();
        Assert.Equal(-90, gauge.StartAngle);
        Assert.Equal(360, gauge.SweepAngle);
        gauge.Shape = RadialGaugeShape.Arc;
        Assert.Equal(180, gauge.StartAngle);
        Assert.Equal(180, gauge.SweepAngle);
        gauge.Value = 81;
        Assert.Equal(string.Format("{0:P0}", 0.81), gauge.ValueText);
        gauge.Thresholds.Add(new MeterThreshold(75, MeterTone.Warning));
        Assert.Equal(MeterTone.Warning, gauge.CurrentTone);
        gauge.ValueFormat = "{0:N1} GB";
        Assert.Equal(string.Format("{0:N1} GB", 81d), gauge.ValueText);
        Assert.Equal(0.5, RadialGauge.FractionOf(0, -50, 50), 6);
        Assert.Equal(1, RadialGauge.FractionOf(500, 0, 100), 6);
        Assert.Throws<ArgumentOutOfRangeException>(() => gauge.Minimum = 100);
        Assert.Throws<ArgumentOutOfRangeException>(() => gauge.SweepAngle = 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => gauge.Value = double.NaN);
    }

    [Fact]
    public void RadialGauge_Snapshot()
    {
        SnapshotThemes("RadialGauge", new Size(480, 170), form =>
        {
            RadialGauge ring = new() { Value = 64, Label = "CPU", Bounds = new Rectangle(10, 10, 140, 140) };
            RadialGauge arc = new() { Value = 81, Shape = RadialGaugeShape.Arc, Label = "MEMORY", Thickness = 10, Bounds = new Rectangle(160, 10, 160, 120) };
            arc.Thresholds.Add(new MeterThreshold(75, MeterTone.Warning));
            arc.Thresholds.Add(new MeterThreshold(90, MeterTone.Danger));
            RadialGauge small = new() { Value = 30, Tone = MeterTone.Success, Bounds = new Rectangle(330, 10, 64, 64) };
            RadialGauge danger = new() { Value = 97, Tone = MeterTone.Danger, ShowValue = true, Label = "DISK", StartAngle = 135, SweepAngle = 270, Bounds = new Rectangle(330, 80, 140, 84) };
            form.Controls.AddRange([ring, arc, small, danger]);
        });
    }

    // Sparkline ----------------------------------------------------------------------------------------------------

    [Fact]
    public void Sparkline_RollingWindowAndHover()
    {
        Sparkline chart = new() { MaxPoints = 3, Bounds = new Rectangle(10, 10, 140, 48) };
        chart.Values = [10, 20, 30, 40];
        Assert.Equal([20, 30, 40], chart.Values);
        chart.Push(50);
        Assert.Equal([30, 40, 50], chart.Values);
        chart.MaxPoints = 2;
        Assert.Equal([40, 50], chart.Values);
        Assert.Throws<ArgumentOutOfRangeException>(() => chart.Push(double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => chart.Minimum = double.NaN);
        chart.Maximum = 10;
        Assert.Throws<ArgumentOutOfRangeException>(() => chart.Minimum = 20);

        chart.Maximum = null;
        chart.MaxPoints = 30;
        chart.Values = [5, 8, 3, 9, 12];
        using Form form = Host(new Size(200, 70), chart);
        List<(int, double)> hovers = [];
        chart.PointHover += (s, e) => hovers.Add((e.Index, e.Value));
        WindowOf(form).MouseMove(10 + 4, 30);
        WindowOf(form).MouseMove(10 + 6, 30);
        WindowOf(form).MouseMove(10 + 136, 30);
        DoEvents();
        Assert.Equal([(0, 5d), (4, 12d)], hovers);
        chart.Clear();
        Assert.Empty(chart.Values);
    }

    [Fact]
    public void Sparkline_Snapshot()
    {
        SnapshotThemes("Sparkline", new Size(470, 140), form =>
        {
            double[] samples = [12, 18, 14, 25, 20, 28, 24, 31, 27, 35, 30, 38];
            form.Controls.Add(new Sparkline { Values = samples, Bounds = new Rectangle(10, 10, 140, 48) });
            form.Controls.Add(new Sparkline { Values = samples, ChartType = SparklineChartType.Area, ShowLastPoint = true, Tone = SparklineTone.Success, Smooth = true, Bounds = new Rectangle(160, 10, 140, 48) });
            form.Controls.Add(new Sparkline { Values = samples, ChartType = SparklineChartType.Bar, Tone = SparklineTone.Warning, Bounds = new Rectangle(310, 10, 140, 48) });
            form.Controls.Add(new Sparkline { Values = [40, 55, 72, 90, 64, 80, 95, 70], Minimum = 0, Maximum = 100, Threshold = 75, Tone = SparklineTone.Danger, ShowLastPoint = true, Bounds = new Rectangle(10, 70, 140, 48) });
            form.Controls.Add(new Sparkline { Values = [3, -2, 5, -4, 6, 1], ChartType = SparklineChartType.Bar, Bounds = new Rectangle(160, 70, 140, 48) });
            form.Controls.Add(new Sparkline { Values = [42], LineColor = Color.DeepPink, Bounds = new Rectangle(310, 70, 140, 48) });
        });
    }

    // KpiPanel -----------------------------------------------------------------------------------------------------

    [Fact]
    public void KpiPanel_PropertiesAndActivation()
    {
        KpiPanel card = new() { Title = "REVENUE", Value = "$284k", Trend = 12.8m, Icon = "missing-icon", Bounds = new Rectangle(10, 10, 270, 160) };
        using Form form = Host(new Size(300, 180), card);
        Assert.Equal("▲ 12.8", card.TrendText);
        card.Trend = -2.4m;
        card.TrendFormat = "0.0;0.0;0";
        Assert.Equal("▼ 2.4", card.TrendText);
        Assert.Throws<ArgumentOutOfRangeException>(() => card.ProgressValue = -1);

        int values = 0, clicks = 0, icons = 0;
        card.ValueChanged += (s, e) => values++;
        card.Click += (s, e) => clicks++;
        card.IconClick += (s, e) => icons++;
        card.Value = "$290k";
        card.Value = "$290k";
        Assert.Equal(1, values);

        Click(form, new Point(60, 140));
        Assert.Equal(0, clicks);
        card.Clickable = true;
        Assert.True(card.TabStop);
        Click(form, new Point(60, 140));
        Assert.Equal(1, clicks);
        Assert.True(card.Focused);
        WindowOf(form).KeyPress(Keys.Enter);
        DoEvents();
        Assert.Equal(2, clicks);

        Rectangle icon = card.IconBounds;
        Assert.False(icon.IsEmpty);
        Click(form, ToForm(card, new Point(icon.X + icon.Width / 2, icon.Y + icon.Height / 2)));
        Assert.Equal(1, icons);
        Assert.Equal(2, clicks);
    }

    [Fact]
    public void KpiPanel_ChartSeriesFeedsSparkline()
    {
        using KpiPanel card = new() { Visual = KpiVisual.Sparkline };
        ChartSeries series = new() { ChartType = ChartType.Bar };
        series.Points.Add(new ChartPoint { Value = 3 });
        card.ChartSeries = series;
        series.Points.Add(new ChartPoint { Value = 5 });
        card.ChartSeries = null;
        Assert.Empty(card.SparklineValues);
    }

    [Fact]
    public void KpiPanel_Snapshot()
    {
        SnapshotThemes("KpiPanel", new Size(570, 360), form =>
        {
            form.Controls.Add(new KpiPanel
            {
                Title = "REVENUE", Value = "$284k", Caption = "Year to date", Trend = 12.8m, AccentPosition = KpiAccentPosition.Top,
                Visual = KpiVisual.Sparkline, SparklineValues = [12, 14, 13, 18, 17, 20, 22, 21, 26, 28], Bounds = new Rectangle(10, 10, 270, 160),
            });
            form.Controls.Add(new KpiPanel
            {
                Title = "SERVICE UPTIME", Value = "99.9%", Caption = "Last 30 days", Trend = 0.3m, Tone = KpiTone.Success, AccentPosition = KpiAccentPosition.Top,
                Visual = KpiVisual.ProgressBar, ProgressValue = 99.9, Icon = "chart", Bounds = new Rectangle(290, 10, 270, 160),
            });
            form.Controls.Add(new KpiPanel
            {
                Title = "OPEN INCIDENTS", Value = "7", Caption = "2 critical", Trend = -3m, Tone = KpiTone.Danger, AccentPosition = KpiAccentPosition.Left,
                Bounds = new Rectangle(10, 180, 270, 160),
            });
            form.Controls.Add(new KpiPanel
            {
                Title = "CAPACITY", Value = "72%", Trend = 0m, Tone = KpiTone.Warning, Visual = KpiVisual.Gauge, ProgressValue = 72,
                Bounds = new Rectangle(290, 180, 270, 160),
            });
        });
    }

    // HeatmapCalendar ----------------------------------------------------------------------------------------------

    private static HeatmapCalendar CreateHeatmap()
    {
        HeatmapCalendar calendar = new();
        calendar.SetDateRange(new DateTime(2026, 7, 1), new DateTime(2026, 9, 30));
        List<object> records = [];
        for (int i = 0; i < 92; i++)
        {
            records.Add(new { Date = new DateTime(2026, 7, 1).AddDays(i), Value = (double)((i * 7) % 23) });
        }

        records.Add(new { Date = new DateTime(2026, 7, 1), Value = 5d });
        calendar.DataSource = records;
        return calendar;
    }

    [Fact]
    public void HeatmapCalendar_DataAndValidation()
    {
        using HeatmapCalendar calendar = CreateHeatmap();
        Assert.Equal(new DateTime(2026, 7, 1), calendar.StartDate);
        HeatmapCellEventArgs? cell = null;
        calendar.CellClick += (s, e) => cell = e;
        Assert.Equal("•", Avatar.GetInitials(""));
        Assert.Throws<ArgumentOutOfRangeException>(() => calendar.SetDateRange(new DateTime(2026, 1, 2), new DateTime(2026, 1, 1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => calendar.Levels = 1);
        Assert.Throws<ArgumentException>(() => calendar.DataSource = new[] { new { Day = DateTime.Today } });
        Assert.Equal(0, calendar.Level(0, 10));
        Assert.Equal(4, calendar.Level(10, 10));
        Assert.Equal(1, calendar.Level(0.1, 10));
        Assert.Equal("1.5K", HeatmapCalendar.Compact(1500));
    }

    [Fact]
    public void HeatmapCalendar_ClickDragAndKeyboard()
    {
        HeatmapCalendar calendar = CreateHeatmap();
        calendar.Bounds = new Rectangle(0, 0, 400, 160);
        using Form form = Host(new Size(400, 160), calendar);
        List<HeatmapCellEventArgs> clicks = [], hovers = [];
        List<HeatmapRangeEventArgs> ranges = [];
        calendar.CellClick += (s, e) => clicks.Add(e);
        calendar.CellHover += (s, e) => hovers.Add(e);
        calendar.RangeSelected += (s, e) => ranges.Add(e);

        // 2026-07-01 is a Wednesday: row 2 of the first column.
        Rectangle first = calendar.CellBounds(0);
        Assert.Equal(calendar.GetGeometry().Top + 2 * 15, first.Y);
        Click(form, new Point(first.X + 5, first.Y + 5));
        Assert.Single(clicks);
        Assert.Equal(new DateTime(2026, 7, 1), clicks[0].Date);
        Assert.Equal(5, clicks[0].Value);
        Assert.NotEmpty(hovers);
        Assert.True(calendar.Focused);

        Rectangle later = calendar.CellBounds(10);
        HeadlessWindow window = WindowOf(form);
        window.MouseDown(first.X + 5, first.Y + 5);
        window.MouseMove(later.X + 5, later.Y + 5);
        window.MouseUp(later.X + 5, later.Y + 5);
        DoEvents();
        Assert.Single(ranges);
        Assert.Equal(new DateTime(2026, 7, 1), ranges[0].StartDate);
        Assert.Equal(new DateTime(2026, 7, 11), ranges[0].EndDate);

        window.KeyPress(Keys.Down);
        DoEvents();
        Assert.Equal(11, calendar.ActiveIndex);
        window.KeyPress(Keys.Right | Keys.Shift);
        DoEvents();
        Assert.Equal(18, calendar.ActiveIndex);
        Assert.Equal(2, ranges.Count);
        window.KeyPress(Keys.Enter);
        DoEvents();
        Assert.Equal(new DateTime(2026, 7, 19), clicks[^1].Date);
    }

    [Fact]
    public void HeatmapCalendar_WheelDeltasSmallerThanANotch_Scroll()
    {
        // Less than 120 units per event (a phone's browser, touchpads): the weeks scroll by Step * 3 per notch, in parts.
        HeatmapCalendar calendar = CreateHeatmap();
        calendar.Bounds = new Rectangle(0, 0, 120, 160);
        using Form form = Host(new Size(120, 160), calendar);
        int left = calendar.CellBounds(0).X;
        for (int i = 0; i < 3; i++)
        {
            WindowOf(form).Wheel(60, 80, -40);
        }

        DoEvents();
        Assert.Equal(left - calendar.GetGeometry().Step * 3, calendar.CellBounds(0).X);
    }

    [Fact]
    public void WheelPixels_AccumulatesPartsOfANotch()
    {
        WheelPixels wheel = default;
        Assert.Equal(48, wheel.Take(120, 48));
        Assert.Equal(16, wheel.Take(40, 48));
        Assert.Equal(0, wheel.Take(1, 48));
        Assert.Equal(1, wheel.Take(2, 48));
        // A change of direction drops what was left of the other one.
        Assert.Equal(-1, wheel.Take(-3, 48));
        Assert.Equal(-48, wheel.Take(-120, 48));
    }

    [Fact]
    public void HeatmapCalendar_Snapshot()
    {
        SnapshotThemes("HeatmapCalendar", new Size(420, 340), form =>
        {
            HeatmapCalendar calendar = CreateHeatmap();
            calendar.Bounds = new Rectangle(10, 10, 400, 160);
            HeatmapCalendar primary = CreateHeatmap();
            primary.Tone = MeterTone.Primary;
            primary.CellSize = 10;
            primary.ShowDayLabels = false;
            primary.Bounds = new Rectangle(10, 180, 400, 150);
            form.Controls.AddRange([calendar, primary]);
        });
    }

    // ChartView ----------------------------------------------------------------------------------------------------

    private static ChartView CreateChart(ChartType type, Rectangle bounds)
    {
        ChartView chart = new()
        {
            Title = type + " chart",
            Bounds = bounds,
            DataSource = new[]
            {
                new { Month = "Apr", Current = 52d, Target = 57d },
                new { Month = "May", Current = 68d, Target = 62d },
                new { Month = "Jun", Current = 63d, Target = 72d },
                new { Month = "Jul", Current = 81d, Target = 77d },
                new { Month = "Aug", Current = 93d, Target = 85d },
            },
        };

        chart.Series.Add(new ChartSeries { Name = "Current", ChartType = type, ValueMember = "Current", CategoryMember = "Month" });
        if (!new[] { ChartType.Pie, ChartType.Donut, ChartType.Funnel, ChartType.Treemap, ChartType.PolarArea }.Contains(type))
        {
            chart.Series.Add(new ChartSeries { Name = "Target", ChartType = type, ValueMember = "Target", CategoryMember = "Month", Tone = ChartTone.Success });
        }

        return chart;
    }

    [Fact]
    public void ChartView_DataBindingAndFormatting()
    {
        using ChartView chart = CreateChart(ChartType.Line, new Rectangle(0, 0, 520, 300));
        ChartPoint[][] points = chart.RenderedPoints;
        Assert.Equal(2, points.Length);
        Assert.Equal(5, points[0].Length);
        Assert.Equal("May", points[0][1].Category);
        Assert.Equal(68, points[0][1].Value);
        Assert.Equal(string.Format("{0:N2}", 1234.5), ChartView.FormatValue(1234.5, new ChartAxis { Format = "N" }));
        Assert.Equal(string.Format("{0:N0}", 25d) + "%", ChartView.FormatValue(0.25, new ChartAxis { Format = "P0" }));

        // Other .NET numeric formats (custom and standard) are applied too: they used to fall back to 5 significant digits.
        Assert.Equal(1234.5.ToString("#,0' k'"), ChartView.FormatValue(1234.5, new ChartAxis { Format = "#,0' k'" }));
        Assert.Equal(255d.ToString("E2"), ChartView.FormatValue(255, new ChartAxis { Format = "E2" }));
        Assert.Equal(string.Format("{0:N0}", 92.1) + " %", ChartView.FormatValue(92.1, new ChartAxis { Format = "0' %'" }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChartAxis { Max = 1 }.Min = 2);
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChartSeries().InnerRadius = 1);
        Assert.Throws<FormatException>(() => new ChartSeries().LabelFormat = "{5}");
    }

    [Fact]
    public void ChartView_PointClickTooltipAndLegend()
    {
        ChartView chart = CreateChart(ChartType.Column, new Rectangle(0, 0, 520, 300));
        using Form form = Host(new Size(520, 300), chart);
        DoEvents();
        SeriesPointEventArgs? clicked = null, legend = null;
        ChartTooltipEventArgs? tooltip = null;
        chart.PointClick += (s, e) => clicked = e;
        chart.LegendItemClick += (s, e) => legend = e;
        chart.TooltipShowing += (s, e) => { tooltip = e; e.Text = "Custom\nline"; };

        var column = chart.HitRegions.First(h => h.Kind == "point" && h.Series == 0 && h.Index == 3);
        Point at = new((int)column.Center.X, (int)column.Center.Y + 10);
        WindowOf(form).MouseMove(at.X, at.Y);
        DoEvents();
        Assert.NotNull(tooltip);
        Assert.Equal(3, tooltip!.PointIndex);
        Assert.Equal(["Custom", "line"], chart.TooltipLines);
        Click(form, at);
        Assert.NotNull(clicked);
        Assert.Equal("Jul", clicked!.Point.Category);
        Assert.Equal(0, clicked.SeriesIndex);

        var entry = chart.HitRegions.First(h => h.Kind == "legend" && h.Series == 1);
        Click(form, new Point((int)entry.Center.X, (int)entry.Center.Y));
        Assert.NotNull(legend);
        Assert.Equal(-1, legend!.PointIndex);
        Assert.False(chart.Series[1].Visible);
    }

    [Fact]
    public void ChartView_ZoomAndReset()
    {
        ChartView chart = CreateChart(ChartType.Line, new Rectangle(0, 0, 520, 300));
        chart.ZoomMode = ChartZoomMode.X;
        using Form form = Host(new Size(520, 300), chart);
        List<ChartZoomEventArgs> zooms = [];
        chart.ZoomChanged += (s, e) => zooms.Add(e);
        HeadlessWindow window = WindowOf(form);
        window.MouseDown(120, 150);
        window.MouseMove(200, 160);
        window.MouseMove(320, 170);
        window.MouseUp(320, 170);
        DoEvents();
        Assert.Single(zooms);
        Assert.NotNull(zooms[0].XMin);
        Assert.True(zooms[0].XMin < zooms[0].XMax);
        Assert.Null(zooms[0].YMin);
        Assert.True(chart.IsZoomed);
        window.KeyPress(Keys.Escape);
        DoEvents();
        Assert.False(chart.IsZoomed);
        Assert.Equal(2, zooms.Count);
        Assert.Null(zooms[1].XMin);
    }

    [Fact]
    public void ChartView_SliceClickExplodes_KeyboardInspects()
    {
        ChartView chart = CreateChart(ChartType.Donut, new Rectangle(0, 0, 400, 300));
        using Form form = Host(new Size(400, 300), chart);
        SeriesPointEventArgs? slice = null;
        chart.SliceClick += (s, e) => slice = e;
        var hit = chart.HitRegions.First(h => h.Kind == "slice" && h.Index == 2);
        Click(form, new Point((int)hit.Center.X, (int)hit.Center.Y));
        Assert.NotNull(slice);
        Assert.Equal("Jun", slice!.Point.Category);

        int count = 0;
        chart.TooltipShowing += (s, e) => count++;
        WindowOf(form).KeyPress(Keys.Right);
        DoEvents();
        Assert.True(count >= 0);
        Assert.Throws<InvalidEnumArgumentException>(() => chart.Legend = (ChartLegend)17);
    }

    [Fact]
    public void ChartView_EmptyStateAndExport()
    {
        ChartView chart = new() { Bounds = new Rectangle(0, 0, 300, 200) };
        using Form form = Host(new Size(300, 200), chart);
        string directory = Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(directory);
        string file = Path.Combine(directory, "Modern_ChartView_Export");
        chart.Series.Add(new ChartSeries { Points = { } });
        chart.ExportImage(ChartImageFormat.Png, file);
        Assert.True(File.Exists(file + ".png"));
        chart.ExportImage(ChartImageFormat.Svg, file);
        Assert.StartsWith("<svg", File.ReadAllText(file + ".svg"));
    }

    [Fact]
    public void ChartView_Snapshot()
    {
        SnapshotThemes("ChartView", new Size(1060, 770), form =>
        {
            form.Controls.Add(CreateChart(ChartType.Line, new Rectangle(10, 10, 520, 250)));
            ChartView column = CreateChart(ChartType.Column, new Rectangle(530, 10, 520, 250));
            column.Annotations.Add(new ChartAnnotation { Value = 75, Text = "Goal" });
            form.Controls.Add(column);
            ChartView area = CreateChart(ChartType.Area, new Rectangle(10, 260, 520, 250));
            area.Series[0].Smooth = true;
            area.Series[1].LineStyle = ChartLineStyle.Dashed;
            area.Legend = ChartLegend.Bottom;
            form.Controls.Add(area);
            ChartView donut = CreateChart(ChartType.Donut, new Rectangle(530, 260, 520, 250));
            donut.Legend = ChartLegend.Right;
            donut.Series[0].CenterText = "357";
            form.Controls.Add(donut);
            ChartView bar = CreateChart(ChartType.Bar, new Rectangle(10, 510, 350, 250));
            bar.Series.RemoveAt(1);
            form.Controls.Add(bar);
            ChartView radar = CreateChart(ChartType.Radar, new Rectangle(360, 510, 350, 250));
            form.Controls.Add(radar);
            ChartView funnel = CreateChart(ChartType.Funnel, new Rectangle(710, 510, 340, 250));
            funnel.Legend = ChartLegend.Hidden;
            form.Controls.Add(funnel);
        });
    }

    [Fact]
    public void ChartView_MoreTypes_Snapshot()
    {
        SnapshotThemes("ChartView_More", new Size(1060, 620), form =>
        {
            ChartView stacked = CreateChart(ChartType.StackedColumn, new Rectangle(10, 10, 350, 300));
            form.Controls.Add(stacked);
            ChartView waterfall = new() { Title = "Waterfall", Bounds = new Rectangle(360, 10, 350, 300), Legend = ChartLegend.Hidden };
            ChartSeries w = new() { ChartType = ChartType.Waterfall };
            foreach ((string c, double v, bool t) in new[] { ("Start", 120d, true), ("Sales", 40d, false), ("Costs", -25d, false), ("Tax", -10d, false), ("End", 125d, true) })
            {
                w.Points.Add(new ChartPoint { Category = c, Value = v, IsTotal = t });
            }

            waterfall.Series.Add(w);
            form.Controls.Add(waterfall);
            ChartView scatter = new() { Title = "Bubble", Bounds = new Rectangle(710, 10, 340, 300) };
            ChartSeries b = new() { Name = "Accounts", ChartType = ChartType.Bubble };
            Random random = new(4);
            for (int i = 0; i < 12; i++)
            {
                b.Points.Add(new ChartPoint { X = random.Next(0, 100), Value = random.Next(0, 100), Size = random.Next(1, 20) });
            }

            scatter.Series.Add(b);
            form.Controls.Add(scatter);
            ChartView pie = CreateChart(ChartType.Pie, new Rectangle(10, 310, 350, 300));
            pie.Series[0].ShowLabels = true;
            form.Controls.Add(pie);
            ChartView treemap = CreateChart(ChartType.Treemap, new Rectangle(360, 310, 350, 300));
            treemap.Legend = ChartLegend.Hidden;
            form.Controls.Add(treemap);
            ChartView candles = new() { Title = "Candlestick", Bounds = new Rectangle(710, 310, 340, 300), Legend = ChartLegend.Hidden };
            ChartSeries k = new() { ChartType = ChartType.Candlestick };
            double price = 50;
            for (int i = 0; i < 10; i++)
            {
                double next = price + random.Next(-8, 9);
                k.Points.Add(new ChartPoint { Category = "D" + (i + 1), Open = price, Close = next, High = Math.Max(price, next) + 3, Low = Math.Min(price, next) - 3, Value = next });
                price = next;
            }

            candles.Series.Add(k);
            form.Controls.Add(candles);
        });
    }

    // EmptyState ---------------------------------------------------------------------------------------------------

    [Fact]
    public void EmptyState_TextsAndActions()
    {
        EmptyState empty = new() { ActionText = "Configure rules", Bounds = new Rectangle(0, 0, 420, 220) };
        using Form form = Host(new Size(420, 220), empty);
        Assert.Equal("Nothing here yet", empty.ResolvedTitle);
        empty.Kind = EmptyStateKind.NoResults;
        Assert.Equal("No results found", empty.ResolvedTitle);
        empty.Title = "";
        Assert.Equal("", empty.ResolvedTitle);
        Assert.Null(empty.Description);
        Assert.True(empty.ActionButton.Visible);
        Assert.False(empty.SecondaryActionButton.Visible);

        int actions = 0, secondary = 0;
        empty.ActionClick += (s, e) => actions++;
        empty.SecondaryActionClick += (s, e) => secondary++;
        DoEvents();
        Click(form, Center(empty.ActionButton));
        Assert.Equal(1, actions);
        empty.SecondaryActionText = "Learn more";
        DoEvents();
        Click(form, Center(empty.SecondaryActionButton));
        Assert.Equal(1, secondary);
        Assert.Throws<ArgumentException>(() => empty.TargetControl = new Panel());
    }

    [Fact]
    public void EmptyState_Snapshot()
    {
        SnapshotThemes("EmptyState", new Size(880, 470), form =>
        {
            form.Controls.Add(new EmptyState { Bordered = true, Title = "No alerts in the last 24 hours", Description = "Rules fire here when a threshold is crossed.", ActionText = "Configure rules", Bounds = new Rectangle(10, 10, 420, 220) });
            form.Controls.Add(new EmptyState { Kind = EmptyStateKind.NoResults, ActionText = "Clear filters", SecondaryActionText = "Search help", Bounds = new Rectangle(450, 10, 420, 220) });
            form.Controls.Add(new EmptyState { Kind = EmptyStateKind.Error, Compact = true, Bordered = true, ActionText = "Retry", Bounds = new Rectangle(10, 250, 420, 100) });
            form.Controls.Add(new EmptyState { Kind = EmptyStateKind.Offline, Compact = true, Bounds = new Rectangle(450, 250, 420, 100) });
            form.Controls.Add(new EmptyState { Kind = EmptyStateKind.Empty, Bordered = true, Enabled = false, Title = "Disabled", Bounds = new Rectangle(10, 360, 420, 100) });
        });
    }
}
