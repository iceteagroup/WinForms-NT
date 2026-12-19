// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace AllControls.Pages;

/// <summary>
///  The visual modern controls: KpiPanel, SegmentedButton, ChartView (every chart type, live data, zoom), MeterBar,
///  RadialGauge, Sparkline, HeatmapCalendar, ChipLabel, ChipGroup, Avatar, AvatarGroup and EmptyState.
/// </summary>
public sealed class ModernVisualPage : DemoPage
{
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill, Name = "VisualTabs" };
    private readonly SegmentedButton _period = new() { Name = "PeriodSegments", Size = new Size(330, 44), Stretch = true };
    private readonly ChartView _sales = new() { Name = "SalesChart", Dock = DockStyle.Fill, ZoomMode = ChartZoomMode.X, Legend = ChartLegend.Top, Crosshair = true };
    private readonly ChartView _live = new() { Name = "LiveChart", Dock = DockStyle.Fill, Title = "Requests per second (live)", Legend = ChartLegend.Hidden, Animated = false };
    private readonly KpiPanel[] _kpis = new KpiPanel[4];
    private readonly MeterBar _cpu = new() { Label = "CPU", Maximum = 100, Format = "{0:N0} %", Dock = DockStyle.Top, Height = 42 };
    private readonly MeterBar _memory = new() { Label = "Memory", Maximum = 64, Format = "{0:N1} / {1:N0} GB", Dock = DockStyle.Top, Height = 42 };
    private readonly MeterBar _storage = new() { Label = "Storage", Maximum = 100, Dock = DockStyle.Top, Height = 42, BarHeight = 10 };
    private readonly RadialGauge _gauge = new() { Name = "LoadGauge", Label = "LOAD", Size = new Size(130, 130) };
    private readonly RadialGauge _arc = new() { Name = "ArcGauge", Label = "SLA", Shape = RadialGaugeShape.Arc, Thickness = 10, Size = new Size(160, 110) };
    private readonly Sparkline _spark = new() { Name = "LiveSpark", ChartType = SparklineChartType.Area, Smooth = true, ShowLastPoint = true, MaxPoints = 60, Size = new Size(180, 48), Tone = SparklineTone.Primary };
    private readonly ChipGroup _filters = new() { Name = "StatusChips", SelectionMode = SegmentSelectionMode.Multiple, ShowCounts = true, Closable = true, Dock = DockStyle.Top, Height = 84 };
    private readonly FlowLayoutPanel _results = new() { Name = "ChipResults", Dock = DockStyle.Fill, AutoScroll = true };
    private readonly EmptyState _empty = new() { Name = "Empty", Dock = DockStyle.Fill, Kind = EmptyStateKind.NoResults, ActionText = "Clear filters", Visible = false };
    private readonly HeatmapCalendar _heatmap = new() { Name = "Heatmap", Dock = DockStyle.Fill, Tone = MeterTone.Success };
    private readonly List<(string Name, string Status)> _tasks = [];
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 800 };
    private readonly Random _liveRandom = new(42);
    private double _liveValue = 120;
    private int _liveTicks;

    public ModernVisualPage(DemoContext context) : base(context)
    {
        AddTab("Dashboard", CreateDashboard());
        AddTab("Chart gallery", CreateGallery());
        AddTab("Chips, avatars, states", CreateChips());
        Controls.Add(_tabs);
        _timer.Tick += (s, e) => LiveTick();
        if (Context.Live)
        {
            _timer.Start();
        }
    }

    public override string Counts => $"Period: {_period.SelectedItem?.Text} — sales months: {(_sales.DataSource as System.Collections.ICollection)?.Count ?? 0} — live ticks: {_liveTicks} — chips selected: {_filters.SelectedItems.Count()}, tasks shown: {_results.Controls.Count}";

    private void AddTab(string text, Control content)
    {
        TabPage page = new(text) { Padding = new Padding(6) };
        page.Controls.Add(content);
        _tabs.TabPages.Add(page);
    }

    // Dashboard -------------------------------------------------------------------------------------------------------

    private Control CreateDashboard()
    {
        TableLayoutPanel grid = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Name = "Dashboard" };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 70));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 150));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // KPIs.
        FlowLayoutPanel kpis = new() { Dock = DockStyle.Fill, WrapContents = false, AutoScroll = true };
        double[] monthly = DemoData.MonthlySales(36);
        _kpis[0] = new KpiPanel { Title = "REVENUE", Value = $"${monthly[^12..].Sum() * 1000 / 1_000_000:N2}M", Caption = "Last 12 months", Trend = 12.8m, AccentPosition = KpiAccentPosition.Top, Visual = KpiVisual.Sparkline, SparklineValues = monthly[^12..], Tone = KpiTone.Primary };
        _kpis[1] = new KpiPanel { Title = "UPTIME", Value = "99.95%", Caption = "Last 30 days", Trend = 0.2m, Tone = KpiTone.Success, AccentPosition = KpiAccentPosition.Top, Visual = KpiVisual.ProgressBar, ProgressValue = 99.95, Icon = "chart" };
        _kpis[2] = new KpiPanel { Title = "OPEN INCIDENTS", Value = "7", Caption = "2 critical", Trend = -3m, Tone = KpiTone.Danger, AccentPosition = KpiAccentPosition.Left };
        _kpis[3] = new KpiPanel { Title = "CAPACITY", Value = "72%", Trend = 4m, Tone = KpiTone.Warning, Visual = KpiVisual.Gauge, ProgressValue = 72, AccentPosition = KpiAccentPosition.Top };
        foreach (KpiPanel kpi in _kpis)
        {
            kpi.Size = new Size(250, 136);
            kpi.Margin = new Padding(4);
            kpi.Clickable = true;
            kpi.Click += (s, e) => Context.Log("KPI " + kpi.Title);
            kpis.Controls.Add(kpi);
        }

        grid.Controls.Add(kpis, 0, 0);
        grid.SetColumnSpan(kpis, 2);

        // The period selector drives the sales chart.
        FlowLayoutPanel bar = new() { Dock = DockStyle.Fill, AutoSize = true };
        foreach (string text in new[] { "6M", "1Y", "2Y", "3Y" })
        {
            _period.Items.Add(new Segment { Text = text, Value = text });
        }

        _period.SelectedIndexChanged += (s, e) => LoadSales();
        bar.Controls.Add(_period);
        bar.Controls.Add(Command("Reset zoom", (s, e) => _sales.ResetZoom()));
        bar.Controls.Add(Command("Export SVG", (s, e) => ExportChart(), "ExportChart"));
        grid.Controls.Add(bar, 0, 1);
        _sales.Title = "Monthly sales vs. target (drag to zoom)";
        _sales.YAxis.Format = "#,0'k'";
        _sales.Annotations.Add(new ChartAnnotation { Value = 150, Text = "Goal", Tone = ChartTone.Success });
        _sales.PointClick += (s, e) => Context.Log($"Point {e.Point.Category}: {e.Point.Value:N1}");
        grid.Controls.Add(_sales, 0, 2);
        _period.SelectedIndex = 1;

        // Indicators on the right.
        Panel indicators = new() { Dock = DockStyle.Fill, AutoScroll = true, Name = "Indicators" };
        _cpu.Thresholds.Add(new MeterThreshold(70, MeterTone.Warning));
        _cpu.Thresholds.Add(new MeterThreshold(90, MeterTone.Danger));
        _memory.Thresholds.Add(new MeterThreshold(48, MeterTone.Warning));
        _storage.Segments.Add(new MeterSegment("Apps", 38, MeterTone.Primary));
        _storage.Segments.Add(new MeterSegment("Media", 22, MeterTone.Success));
        _storage.Segments.Add(new MeterSegment("Logs", 9, MeterTone.Warning));
        _storage.Value = 69;
        _cpu.Value = 42;
        _memory.Value = 27.5;
        _gauge.Thresholds.Add(new MeterThreshold(75, MeterTone.Warning));
        _gauge.Thresholds.Add(new MeterThreshold(90, MeterTone.Danger));
        _gauge.Value = 58;
        _arc.Value = 97;
        _arc.Tone = MeterTone.Success;
        FlowLayoutPanel gauges = new() { Dock = DockStyle.Top, AutoSize = true };
        gauges.Controls.AddRange([_gauge, _arc, _spark]);
        _spark.Values = [.. Enumerable.Range(0, 30).Select(i => 100 + Math.Sin(i / 3.0) * 20)];
        indicators.Controls.Add(gauges);
        indicators.Controls.Add(_storage);
        indicators.Controls.Add(_memory);
        indicators.Controls.Add(_cpu);
        grid.Controls.Add(indicators, 1, 1);
        grid.SetRowSpan(indicators, 2);
        return grid;
    }

    /// <summary>Loads the sales of the selected period (months) into the chart.</summary>
    private void LoadSales()
    {
        int months = _period.SelectedIndex switch { 0 => 6, 2 => 24, 3 => 36, _ => 12 };
        double[] sales = DemoData.MonthlySales(36);
        DateTime last = new(Context.Now.Year, Context.Now.Month, 1);
        var data = Enumerable.Range(0, months).Select(i =>
        {
            DateTime month = last.AddMonths(i - months + 1);
            double value = sales[36 - months + i];
            return new { Month = month.ToString("MMM yy", System.Globalization.CultureInfo.InvariantCulture), Sales = value, Target = Math.Round(115 + (36 - months + i) * 1.4, 1), Cost = Math.Round(value * 0.62, 1) };
        }).ToList();
        _sales.Series.Clear();
        _sales.DataSource = data;
        _sales.Series.Add(new ChartSeries { Name = "Sales", ChartType = ChartType.Area, ValueMember = "Sales", CategoryMember = "Month", Smooth = true, FillOpacity = 0.25 });
        _sales.Series.Add(new ChartSeries { Name = "Target", ChartType = ChartType.Line, ValueMember = "Target", CategoryMember = "Month", Tone = ChartTone.Success, LineStyle = ChartLineStyle.Dashed });
        _sales.Series.Add(new ChartSeries { Name = "Cost", ChartType = ChartType.Column, ValueMember = "Cost", CategoryMember = "Month", Tone = ChartTone.Neutral });
        NotifyCounts();
    }

    private void ExportChart()
    {
        string file = Path.Combine(Path.GetTempPath(), "allcontrols-sales");
        _sales.ExportImage(ChartImageFormat.Svg, file);
        Context.Log("Exported " + file + ".svg");
    }

    /// <summary>One step of the live data: the line chart, the sparkline, the gauges and meters move.</summary>
    public void LiveTick()
    {
        _liveTicks++;
        _liveValue = Math.Clamp(_liveValue + _liveRandom.Next(-15, 16), 40, 220);
        if (_live.Series.Count == 0)
        {
            _live.Series.Add(new ChartSeries { Name = "Requests", ChartType = ChartType.Line, Smooth = true, Markers = ChartMarkers.None });
        }

        ChartPointCollection points = _live.Series[0].Points;
        points.Add(new ChartPoint { Category = _liveTicks.ToString(System.Globalization.CultureInfo.InvariantCulture), Value = _liveValue });
        while (points.Count > 40)
        {
            points.RemoveAt(0);
        }

        _spark.Push(_liveValue);
        _gauge.Value = Math.Clamp(_liveValue / 2.2, 0, 100);
        _cpu.Value = Math.Clamp(_liveValue / 2.4, 0, 100);
        _memory.Value = Math.Clamp(20 + _liveTicks % 30, 0, 64);
        _kpis[2].Value = ((int)(_liveValue / 25)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        NotifyCounts();
    }

    // Chart gallery ---------------------------------------------------------------------------------------------------

    private Control CreateGallery()
    {
        TableLayoutPanel grid = new() { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 3, Name = "ChartGallery" };
        for (int i = 0; i < 4; i++)
        {
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        }

        for (int i = 0; i < 3; i++)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 33.3f));
        }

        Random random = new(8);
        var regions = new[] { "North", "South", "East", "West", "Central" }.Select(r => new { Region = r, Q1 = 40.0 + random.Next(40), Q2 = 40.0 + random.Next(40), Q3 = 40.0 + random.Next(40) }).ToList();
        var categories = DemoData.Categories.Select(c => new { Category = c, Share = 5.0 + random.Next(30) }).ToList();

        ChartView Chart(string title, ChartType type, object? source = null, string value = "Q1", string category = "Region", ChartLegend legend = ChartLegend.Hidden)
        {
            ChartView chart = new() { Title = title, Dock = DockStyle.Fill, Legend = legend, DataSource = source ?? regions, Animated = false };
            chart.Series.Add(new ChartSeries { Name = value, ChartType = type, ValueMember = value, CategoryMember = category });
            return chart;
        }

        ChartView column = Chart("Column", ChartType.Column, legend: ChartLegend.Top);
        column.Series.Add(new ChartSeries { Name = "Q2", ChartType = ChartType.Column, ValueMember = "Q2", CategoryMember = "Region", Tone = ChartTone.Success });
        ChartView stacked = Chart("Stacked column", ChartType.StackedColumn, legend: ChartLegend.Top);
        stacked.Series.Add(new ChartSeries { Name = "Q2", ChartType = ChartType.StackedColumn, ValueMember = "Q2", CategoryMember = "Region", Tone = ChartTone.Warning });
        stacked.Series.Add(new ChartSeries { Name = "Q3", ChartType = ChartType.StackedColumn, ValueMember = "Q3", CategoryMember = "Region", Tone = ChartTone.Success });
        ChartView bar = Chart("Bar", ChartType.Bar);
        ChartView donut = Chart("Donut: sales by category", ChartType.Donut, categories, "Share", "Category", ChartLegend.Right);
        donut.Series[0].CenterText = $"{categories.Sum(c => c.Share):N0}";
        ChartView pie = Chart("Pie", ChartType.Pie, categories.Take(5).ToList(), "Share", "Category");
        pie.Series[0].ShowLabels = true;
        ChartView radar = Chart("Radar", ChartType.Radar, legend: ChartLegend.Bottom);
        radar.Series.Add(new ChartSeries { Name = "Q3", ChartType = ChartType.Radar, ValueMember = "Q3", CategoryMember = "Region", Tone = ChartTone.Danger });
        ChartView funnel = Chart("Funnel: conversion", ChartType.Funnel, new[] { new { Step = "Visits", N = 12000.0 }, new { Step = "Sign-ups", N = 4200.0 }, new { Step = "Trials", N = 1600.0 }, new { Step = "Paid", N = 420.0 } }, "N", "Step");
        funnel.Series[0].ShowConversion = true;
        ChartView treemap = Chart("Treemap", ChartType.Treemap, categories, "Share", "Category");

        ChartView waterfall = new() { Title = "Waterfall: profit bridge", Dock = DockStyle.Fill, Legend = ChartLegend.Hidden, Animated = false };
        ChartSeries w = new() { ChartType = ChartType.Waterfall };
        foreach ((string c, double v, bool t) in new[] { ("Revenue", 420d, true), ("Cost of sales", -180d, false), ("Marketing", -45d, false), ("R&D", -60d, false), ("Other", 12d, false), ("Profit", 147d, true) })
        {
            w.Points.Add(new ChartPoint { Category = c, Value = v, IsTotal = t });
        }

        waterfall.Series.Add(w);
        ChartView bubble = new() { Title = "Bubble: accounts", Dock = DockStyle.Fill, Legend = ChartLegend.Hidden, Animated = false };
        ChartSeries b = new() { Name = "Accounts", ChartType = ChartType.Bubble };
        for (int i = 0; i < 24; i++)
        {
            b.Points.Add(new ChartPoint { X = random.Next(0, 100), Value = random.Next(0, 100), Size = random.Next(1, 20), Category = DemoData.Company(random) });
        }

        bubble.Series.Add(b);
        ChartView candles = new() { Title = "Candlestick: 40 days", Dock = DockStyle.Fill, Legend = ChartLegend.Hidden, Animated = false };
        ChartSeries k = new() { ChartType = ChartType.Candlestick };
        double price = 50;
        for (int i = 0; i < 40; i++)
        {
            double next = Math.Max(5, price + random.Next(-6, 7));
            k.Points.Add(new ChartPoint { Category = new DateTime(2026, 1, 1).AddDays(i).ToString("dd MMM", System.Globalization.CultureInfo.InvariantCulture), Open = price, Close = next, High = Math.Max(price, next) + random.Next(1, 4), Low = Math.Min(price, next) - random.Next(1, 4), Value = next });
            price = next;
        }

        candles.Series.Add(k);
        Control[] charts = [column, stacked, bar, donut, pie, radar, funnel, treemap, waterfall, bubble, candles, _live];
        for (int i = 0; i < charts.Length; i++)
        {
            charts[i].Margin = new Padding(4);
            grid.Controls.Add(charts[i], i % 4, i / 4);
        }

        LiveTick();

        // Smaller than 900 × 720, the gallery scrolls.
        Panel scroller = new() { Dock = DockStyle.Fill, AutoScroll = true, AutoScrollMinSize = new Size(900, 720) };
        scroller.Controls.Add(grid);
        return scroller;
    }

    // Chips, avatars, states ---------------------------------------------------------------------------------------------

    private Control CreateChips()
    {
        SplitContainer split = new() { Dock = DockStyle.Fill, Name = "ChipsSplit" };
        Random random = new(15);
        string[] statuses = ["Open", "In review", "Blocked", "Done", "Archived"];
        for (int i = 0; i < Context.Count(120, 30); i++)
        {
            _tasks.Add(($"{DemoData.Pick(random, DemoData.Words)} {DemoData.Pick(random, DemoData.Words)} #{i + 1}", DemoData.Pick(random, statuses)));
        }

        foreach (string status in statuses)
        {
            _filters.Items.Add(new Segment { Text = status, Value = status, Count = _tasks.Count(t => t.Status == status) });
        }

        _filters.SetSelected(0, true);
        _filters.SetSelected(1, true);
        _filters.SelectionChanged += (s, e) => ApplyChipFilter();
        _filters.ChipClosed += (s, e) => Context.Log("Chip closed: " + e.Item.Text);
        _empty.ActionClick += (s, e) => SelectAllChips();
        Panel left = new() { Dock = DockStyle.Fill };
        left.Controls.Add(_results);
        left.Controls.Add(_empty);
        left.Controls.Add(_filters);
        left.Controls.Add(new Label { Text = "ChipGroup filters the ChipLabels below (EmptyState when nothing matches):", Dock = DockStyle.Top, Height = 22 });
        split.Panel1.Controls.Add(left);

        // People and states on the right.
        FlowLayoutPanel right = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
        FlowLayoutPanel avatars = new() { AutoSize = true, WrapContents = true, MaximumSize = new Size(520, 0) };
        List<Person> people = DemoData.People(8, seed: 21);
        AvatarPresence[] presences = Enum.GetValues<AvatarPresence>();
        for (int i = 0; i < people.Count; i++)
        {
            avatars.Controls.Add(new Avatar { Text = people[i].Name, Presence = presences[i % presences.Length], AvatarSize = 32 + i % 3 * 8, Shape = i % 2 == 0 ? AvatarShape.Circle : AvatarShape.Rounded, Size = new Size(56, 56) });
        }

        Avatar labelled = new() { Text = people[0].Name, Label = people[0].Name, SubLabel = people[0].Title, Presence = AvatarPresence.Online, Size = new Size(260, 48) };
        AvatarGroup group = new() { MaxVisible = 5, Size = new Size(260, 40), Name = "Team" };
        foreach (Person person in DemoData.People(14, seed: 22))
        {
            group.Items.Add(new AvatarItem { Text = person.Name, Presence = person.Active ? AvatarPresence.Online : AvatarPresence.None });
        }

        FlowLayoutPanel chips = new() { AutoSize = true, MaximumSize = new Size(520, 0) };
        foreach (ChipTone tone in Enum.GetValues<ChipTone>())
        {
            chips.Controls.Add(new ChipLabel { Text = tone.ToString(), Tone = tone, ShowDot = true, Size = new Size(96, 28) });
        }

        foreach (ChipVariant variant in Enum.GetValues<ChipVariant>())
        {
            chips.Controls.Add(new ChipLabel { Text = variant.ToString(), Variant = variant, Tone = ChipTone.Primary, Size = new Size(96, 28) });
        }

        chips.Controls.Add(new ChipLabel { Text = "Closable", Closable = true, ChipSize = ChipSize.Large, Size = new Size(120, 34) });
        EmptyState offline = new() { Kind = EmptyStateKind.Offline, Compact = true, Bordered = true, ActionText = "Retry", Size = new Size(480, 100) };
        offline.ActionClick += (s, e) => Context.Log("Retry");
        Random heat = new(30);
        DateTime start = Context.Now.Date.AddDays(-182);
        _heatmap.SetDateRange(start, Context.Now.Date);
        _heatmap.DataSource = Enumerable.Range(0, 183).Select(i => new { Date = start.AddDays(i), Value = (double)(heat.Next(0, 10) < 3 ? 0 : heat.Next(1, 12)) }).ToList();
        _heatmap.Size = new Size(520, 150);
        _heatmap.Dock = DockStyle.None;
        right.Controls.AddRange([new Label { Text = "Avatar, AvatarGroup:", AutoSize = true }, avatars, labelled, group, new Label { Text = "ChipLabel tones and variants:", AutoSize = true }, chips,
            new Label { Text = "EmptyState (offline, compact):", AutoSize = true }, offline, new Label { Text = "HeatmapCalendar: activity of the last 6 months", AutoSize = true }, _heatmap]);
        split.Panel2.Controls.Add(right);
        SplitAt(split, 0.45);
        ApplyChipFilter();
        return split;
    }

    /// <summary>Shows a chip per task whose status is selected in the chip group, or the empty state.</summary>
    public void ApplyChipFilter()
    {
        HashSet<string> selected = [.. _filters.SelectedItems.Select(s => (string)s.Value!)];
        _results.SuspendLayout();
        while (_results.Controls.Count > 0)
        {
            _results.Controls[0].Dispose();
        }

        foreach ((string name, string status) in _tasks.Where(t => selected.Contains(t.Status)))
        {
            ChipTone tone = status switch { "Done" => ChipTone.Success, "Blocked" => ChipTone.Danger, "In review" => ChipTone.Warning, "Archived" => ChipTone.Neutral, _ => ChipTone.Primary };
            _results.Controls.Add(new ChipLabel { Text = name, Tone = tone, ChipSize = ChipSize.Small, Size = new Size(170, 24), Margin = new Padding(3) });
        }

        _results.ResumeLayout(true);
        _empty.Visible = _results.Controls.Count == 0;
        _results.Visible = !_empty.Visible;
        NotifyCounts();
    }

    private void SelectAllChips()
    {
        for (int i = 0; i < _filters.Items.Count; i++)
        {
            _filters.SetSelected(i, true);
        }

        ApplyChipFilter();
    }

    public override void RunSmoke(Smoke smoke)
    {
        smoke.Step("the period drives the sales chart", () =>
        {
            _period.SelectedIndex = 0;
            Smoke.Equal(6, ((System.Collections.ICollection)_sales.DataSource!).Count, "6 months");
            _period.SelectedIndex = 3;
            Smoke.Equal(36, ((System.Collections.ICollection)_sales.DataSource!).Count, "36 months");
            _period.SelectedIndex = 1;
            Smoke.Equal(3, _sales.Series.Count, "three series");
        });
        smoke.Step("live data moves the indicators", () =>
        {
            int points = _live.Series.Count == 0 ? 0 : _live.Series[0].Points.Count;
            for (int i = 0; i < 50; i++)
            {
                LiveTick();
            }

            Smoke.Equal(40, _live.Series[0].Points.Count, "a rolling window of 40 points");
            Smoke.Check(_spark.Values.Length > 0 && _spark.Values.Length <= 60, "sparkline window");
            Smoke.Check(_gauge.Value is >= 0 and <= 100, "gauge in range");
            Smoke.Check(points < 40 || _live.Series[0].Points[0].Category != "1", "old points dropped");
        });
        smoke.Step("chip filter and empty state", () =>
        {
            _tabs.SelectedIndex = 2;
            Application.DoEvents();
            for (int i = 0; i < _filters.Items.Count; i++)
            {
                _filters.SetSelected(i, false);
            }

            ApplyChipFilter();
            Smoke.Check(_empty.Visible && _results.Controls.Count == 0, "empty state shown");
            SelectAllChips();
            Smoke.Equal(_tasks.Count, _results.Controls.Count, "all tasks");
            Smoke.Check(!_empty.Visible, "empty state hidden");
        });
        smoke.Step("chart gallery and export", () =>
        {
            _tabs.SelectedIndex = 1;
            Application.DoEvents();
            ExportChart();
            _tabs.SelectedIndex = 0;
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
        }

        base.Dispose(disposing);
    }
}
