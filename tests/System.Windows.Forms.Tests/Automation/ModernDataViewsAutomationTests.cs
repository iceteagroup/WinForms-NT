// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Text.Json.Nodes;
using System.Windows.Forms.Automation;
using System.Windows.Forms.Mcp;
using WinFormsNT.Mcp;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The automation of the modern data views (docs/MCP.md, "Reading data", "Actions"): their <see cref="IAutomationData"/>
///  (the rows they draw themselves, paging, the underlying values, the details) and their <see cref="IAutomationActions"/>
///  (selection as the keyboard ends up, real clicks on the drawn items, view changes), directly and through the MCP tools.
/// </summary>
public class ModernDataViewsAutomationTests : HeadlessTest
{
    public ModernDataViewsAutomationTests() => NTSyntheticInput.Reset();

    private sealed class Host : IDisposable
    {
        public Form Form { get; } = new() { Name = "ModernForm", FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(640, 420), StartPosition = FormStartPosition.Manual, Location = new Point(30, 30) };

        public Host(Control control)
        {
            Form.Controls.Add(control);
            Form.Show();
            DoEvents();
        }

        public void Dispose() => Form.Dispose();
    }

    private static JsonObject Args(string json) => (JsonObject)JsonNode.Parse(json)!;

    private static object? Invoke(object control, string action, object? arguments = null)
    {
        var values = new Dictionary<string, object?>();
        if (arguments is not null)
        {
            foreach (System.Reflection.PropertyInfo property in arguments.GetType().GetProperties())
            {
                values[property.Name] = property.GetValue(arguments);
            }
        }

        object? result = ((IAutomationActions)control).Invoke(action, values);
        DoEvents();
        return result;
    }

    private static AutomationDataPage Data(object control, int offset = 0, int limit = 100, bool values = false, params string[] columns)
        => ((IAutomationData)control).GetData(offset, limit, new AutomationDataOptions(columns.Length > 0 ? columns : null, values));

    private static object? Detail(AutomationDataPage page, string name) => page.Details![name];

    private static object? Value(object? dictionary, string key) => ((IReadOnlyDictionary<string, object?>)dictionary!)[key];

    private static object?[] R(params object?[] values) => values;

    private static string[] Names(IEnumerable<AutomationActionInfo> actions) => [.. actions.Select(a => a.Name)];

    // ---------------------------------------------------------------------------------------------------------
    // ChartView
    // ---------------------------------------------------------------------------------------------------------

    private static ChartView Chart()
    {
        var chart = new ChartView { Name = "chart", Bounds = new Rectangle(0, 0, 560, 320), Animated = false, Title = "Sales" };
        chart.YAxis.Format = "N0";
        chart.YAxis.Title = "Revenue";
        chart.YAxis.Min = 0;
        var revenue = new ChartSeries { Name = "Revenue", ChartType = ChartType.Column };
        revenue.Points.Add(new ChartPoint { Category = "Q1", Value = 1200 });
        revenue.Points.Add(new ChartPoint { Category = "Q2", Value = 1500.5 });
        revenue.Points.Add(new ChartPoint { Category = "Q3", Value = 900 });
        var cost = new ChartSeries { Name = "Cost", ChartType = ChartType.Line };
        cost.Points.Add(new ChartPoint { Category = "Q1", Value = 700 });
        cost.Points.Add(new ChartPoint { Category = "Q2", Value = 800 });
        cost.Points.Add(new ChartPoint { Category = "Q3", Value = 650 });
        chart.Series.Add(revenue);
        chart.Series.Add(cost);
        return chart;
    }

    [Fact]
    public void ChartView_DataIsOneRowPerPointWithTheAxesFormatting()
    {
        ChartView chart = Chart();
        using var host = new Host(chart);

        AutomationDataPage page = Data(chart);
        Assert.Equal(["Series", "Point", "X", "Y", "Visible"], page.Columns);
        Assert.Equal(6, page.Count);
        Assert.Equal(R("Revenue", 1, "Q2", 1500.5.ToString("N0"), true), page.Rows[1]);
        Assert.Equal(R("Cost", 0, "Q1", "700", true), page.Rows[3]);
        Assert.Equal("chart", Detail(page, "kind"));
        Assert.Equal(new[] { "Column", "Line" }, Detail(page, "chart_types"));
        var series = (Dictionary<string, object?>[])Detail(page, "series")!;
        Assert.Equal("Cost", series[1]["name"]);
        Assert.StartsWith("#", (string)series[0]["color"]!);
        Assert.Equal("Revenue", Value(Value(Detail(page, "axes"), "y"), "title"));
        Assert.Equal(0d, Value(Value(Detail(page, "axes"), "y"), "min"));
        Assert.Equal("Top", Value(Detail(page, "legend"), "position"));

        // Paging across the series, and the raw values behind the formatted texts.
        page = Data(chart, offset: 2, limit: 2, values: true);
        Assert.Equal(6, page.Count);
        Assert.Equal(2, page.Rows.Count);
        Assert.Equal(R("Revenue", 2, "Q3", "900", true), page.Rows[0]);
        Assert.Equal(R("Cost", 0, "Q1", 700d, true), page.Values![1]);

        // Columns by name; through the MCP tool.
        page = Data(chart, columns: ["Series", "Y"]);
        Assert.Equal(["Series", "Y"], page.Columns);
        JsonObject data = McpTools.Run("data", Args("""{"target": "chart", "offset": 4, "limit": 10}"""));
        Assert.Equal(6, data["count"]!.GetValue<int>());
        Assert.Equal(2, data["returned"]!.GetValue<int>());
        Assert.Null(data["more"]);
        Assert.Equal("""["Cost",1,"Q2","800",true]""", data["rows"]![0]!.ToJsonString());
        Assert.Equal("The value as its axis shows it.", data["columns"]![3]!["description"]!.GetValue<string>());
    }

    [Fact]
    public void ChartView_ActionsInspectClickAndToggleSeries()
    {
        ChartView chart = Chart();
        var clicks = new List<string>();
        var tooltips = new List<int>();
        var legend = new List<string>();
        chart.PointClick += (s, e) => clicks.Add($"{e.Series.Name}/{e.PointIndex}");
        chart.TooltipShowing += (s, e) => tooltips.Add(e.PointIndex);
        chart.LegendItemClick += (s, e) => legend.Add(e.Series.Name);
        using var host = new Host(chart);

        Assert.Equal(["select_point", "click_point", "toggle_series", "reset_zoom"], Names(((IAutomationActions)chart).GetActions()));

        // A real click on a bar and on a line's point (by category).
        Invoke(chart, "click_point", new { series = "Revenue", point = 1 });
        Assert.Equal(["Revenue/1"], clicks);
        Invoke(chart, "click_point", new { series = 1, point = "Q3" });
        Assert.Equal("Cost/2", clicks[^1]);

        // Inspecting a point is the keyboard's hover: the tooltip is asked for, the data tells the current point.
        tooltips.Clear();
        Invoke(chart, "select_point", new { series = "Revenue", point = "Q3" });
        Assert.Equal([2], tooltips);
        Assert.Equal(2, Value(Detail(Data(chart), "current"), "point"));

        // The legend toggles a series: LegendItemClick, the series hidden, its points no longer shown.
        Invoke(chart, "toggle_series", new { series = "Cost" });
        Assert.Equal(["Cost"], legend);
        Assert.False(chart.Series[1].Visible);
        Assert.Equal(false, Data(chart).Rows[4][4]);
        Invoke(chart, "toggle_series", new { series = "Cost", visible = false });
        Assert.Single(legend);

        // A hidden series' point is not drawn; an unknown point.
        NTAutomationException hidden = Assert.Throws<NTAutomationException>(() => Invoke(chart, "click_point", new { series = "Cost", point = 0 }));
        Assert.Contains("not drawn", hidden.Message);
        Assert.Contains("no point 'Q9'", Assert.Throws<NTAutomationException>(() => Invoke(chart, "select_point", new { point = "Q9" })).Message);

        // Through MCP: the action listed as the control's, run by name.
        JsonObject actions = McpTools.Run("actions", Args("""{"target": "chart"}"""));
        Assert.Equal("control", actions["actions"]!.AsArray().First(a => a!["name"]!.GetValue<string>() == "click_point")!["from"]!.GetValue<string>());
        McpTools.Run("invoke", Args("""{"target": "chart", "action": "click_point", "arguments": {"series": "Revenue", "point": "Q1"}}"""));
        DoEvents();
        Assert.Equal("Revenue/0", clicks[^1]);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Sparkline
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Sparkline_DataIsTheSamplesWithMinMaxLast()
    {
        var sparkline = new Sparkline { Name = "spark", Bounds = new Rectangle(10, 10, 200, 60), Values = [3, 1, 4, 1, 5, 9, 2, 6] };
        var hovered = new List<(int, double)>();
        sparkline.PointHover += (s, e) => hovered.Add((e.Index, e.Value));
        using var host = new Host(sparkline);

        AutomationDataPage page = Data(sparkline, offset: 4, limit: 2);
        Assert.Equal(["Index", "Value"], page.Columns);
        Assert.Equal(8, page.Count);
        Assert.Equal(R(4, 5d), page.Rows[0]);
        Assert.Equal(R(5, 9d), page.Rows[1]);
        Assert.Equal(1d, Detail(page, "min"));
        Assert.Equal(9d, Detail(page, "max"));
        Assert.Equal(6d, Detail(page, "last"));
        Assert.Equal("sparkline", Detail(page, "kind"));

        Invoke(sparkline, "hover_point", new { index = 5 });
        Assert.Equal([(5, 9d)], hovered);
        Assert.Throws<NTAutomationException>(() => Invoke(sparkline, "hover_point", new { index = 8 }));
    }

    // ---------------------------------------------------------------------------------------------------------
    // HeatmapCalendar
    // ---------------------------------------------------------------------------------------------------------

    private sealed record DayValue(DateTime Date, double Value);

    [Fact]
    public void HeatmapCalendar_DataIsOneRowPerDayAndActionsSelectAndClickDays()
    {
        var heatmap = new HeatmapCalendar { Name = "heatmap", Bounds = new Rectangle(0, 0, 400, 160) };
        heatmap.SetDateRange(new DateTime(2026, 1, 1), new DateTime(2026, 12, 31));
        heatmap.DataSource = new List<DayValue> { new(new DateTime(2026, 1, 3), 4), new(new DateTime(2026, 1, 3), 4), new(new DateTime(2026, 11, 20), 2) };
        var clicked = new List<DateTime>();
        var ranges = new List<(DateTime, DateTime)>();
        heatmap.CellClick += (s, e) => clicked.Add(e.Date);
        heatmap.RangeSelected += (s, e) => ranges.Add((e.StartDate, e.EndDate));
        using var host = new Host(heatmap);

        AutomationDataPage page = Data(heatmap, offset: 1, limit: 3, values: true);
        Assert.Equal(["Date", "Value", "Level"], page.Columns);
        Assert.Equal(365, page.Count);
        Assert.Equal(R(new DateTime(2026, 1, 3).ToString("d"), 8d, 4), page.Rows[1]);
        Assert.Equal(R("2026-01-03T00:00:00", 8d, 4), page.Values![1]);
        Assert.Equal(0, page.Rows[0][2]);
        Assert.Equal(8d, Detail(page, "maximum"));
        Assert.Equal(2, Detail(page, "days_with_value"));

        // A day by date or index: the active one (scrolled into view), a real click far to the right (CellClick).
        Invoke(heatmap, "select_date", new { date = "2026-01-03" });
        Assert.Equal(2, heatmap.ActiveIndex);
        Invoke(heatmap, "click_date", new { date = "2026-11-20" });
        Assert.Equal([new DateTime(2026, 11, 20)], clicked);
        Invoke(heatmap, "click_date", new { date = 0 });
        Assert.Equal(new DateTime(2026, 1, 1), clicked[^1]);
        Invoke(heatmap, "select_range", new { start = "2026-02-01", end = "2026-02-10" });
        Assert.Equal([(new DateTime(2026, 2, 1), new DateTime(2026, 2, 10))], ranges);

        Assert.Contains("not in the calendar", Assert.Throws<NTAutomationException>(() => Invoke(heatmap, "click_date", new { date = "2027-01-01" })).Message);
    }

    // ---------------------------------------------------------------------------------------------------------
    // GanttView
    // ---------------------------------------------------------------------------------------------------------

    private static GanttView Gantt()
    {
        var gantt = new GanttView { Name = "gantt", Bounds = new Rectangle(0, 0, 620, 400), TimeScale = GanttTimeScale.Days };
        gantt.Tasks.Add(new GanttTask { Id = "design", Text = "Design", Start = new DateTime(2026, 3, 2), End = new DateTime(2026, 3, 12) });
        gantt.Tasks.Add(new GanttTask { Id = "wire", Text = "Wireframes", Start = new DateTime(2026, 3, 2), End = new DateTime(2026, 3, 5), Progress = 100, ParentId = "design" });
        gantt.Tasks.Add(new GanttTask { Id = "mock", Text = "Mockups", Start = new DateTime(2026, 3, 5), End = new DateTime(2026, 3, 12), Progress = 40, ParentId = "design", DependsOn = ["wire"] });
        gantt.Tasks.Add(new GanttTask { Id = "launch", Text = "Launch", Start = new DateTime(2026, 4, 20), Milestone = true, DependsOn = ["mock"] });
        return gantt;
    }

    [Fact]
    public void GanttView_DataIsTheTasksInTreeOrder()
    {
        GanttView gantt = Gantt();
        using var host = new Host(gantt);

        AutomationDataPage page = Data(gantt);
        Assert.Equal(["Id", "Text", "Start", "End", "Progress", "Parent", "Level", "DependsOn", "Milestone", "Expanded", "Critical", "Shown", "Active"], page.Columns);
        Assert.Equal(4, page.Count);
        Assert.Equal(R("design", "Design", new DateTime(2026, 3, 2).ToString("d"), new DateTime(2026, 3, 12).ToString("d"), 0d, null, 0, "", false, true, null, true), page.Rows[0].Take(12));
        Assert.Equal(R("mock", "Mockups", 40d, "design", 1, "wire"), new[] { 0, 1, 4, 5, 6, 7 }.Select(c => page.Rows[2][c]));
        Assert.Equal(true, page.Rows[3][8]);
        Assert.Equal("gantt", Detail(page, "kind"));

        page = Data(gantt, offset: 1, limit: 1, values: true, columns: ["Id", "Start"]);
        Assert.Equal(R("wire", "2026-03-02T00:00:00"), page.Values![0]);
        Assert.Equal(4, page.Count);
    }

    [Fact]
    public void GanttView_ActionsSelectClickScrollAndCollapse()
    {
        GanttView gantt = Gantt();
        var clicks = new List<string>();
        var doubleClicks = new List<string>();
        gantt.TaskClick += (s, e) => clicks.Add(e.Task.Id);
        gantt.TaskDoubleClick += (s, e) => doubleClicks.Add(e.Task.Id);
        using var host = new Host(gantt);

        Invoke(gantt, "collapse", new { task = "Design" });
        AutomationDataPage page = Data(gantt);
        Assert.Equal(R(true, false, false, true), page.Rows.Select(r => r[11]));
        Assert.Equal(false, page.Rows[0][9]);

        // A click on a task of a collapsed group expands it first; by text, by row index.
        Invoke(gantt, "click_task", new { task = "Mockups" });
        Assert.Equal(["mock"], clicks);
        Assert.Equal(true, Data(gantt).Rows[2][11]);
        Invoke(gantt, "click_task", new { task = 3, @double = true });
        Assert.Equal(["launch"], doubleClicks);

        Invoke(gantt, "select_task", new { task = "wire" });
        Assert.Equal(true, Data(gantt).Rows[1][12]);
        Assert.Equal("wire", Detail(Data(gantt), "active"));

        Invoke(gantt, "collapse");
        Assert.Equal(false, Data(gantt).Rows[0][9]);
        Invoke(gantt, "expand");
        Assert.Equal(true, Data(gantt).Rows[0][9]);
        Invoke(gantt, "scroll_to", new { date = "2026-04-20" });
        Invoke(gantt, "scroll_to", new { task = "launch" });

        Assert.Contains("no task 'Nope'", Assert.Throws<NTAutomationException>(() => Invoke(gantt, "select_task", new { task = "Nope" })).Message);
        Assert.Contains("no subtasks", Assert.Throws<NTAutomationException>(() => Invoke(gantt, "expand", new { task = "launch" })).Message);
    }

    // ---------------------------------------------------------------------------------------------------------
    // SchedulerView
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void SchedulerView_DataIsTheAppointmentsInViewAndActionsChangeTheView()
    {
        var scheduler = new SchedulerView { Name = "scheduler", Bounds = new Rectangle(0, 0, 640, 420), Date = new DateTime(2026, 3, 2), View = SchedulerViewMode.Week, ShowCurrentTime = false };
        scheduler.Resources.Add(new SchedulerResource { Id = "r1", Text = "Room A" });
        scheduler.Appointments.Add(new SchedulerAppointment { Id = "standup", Text = "Standup", Start = new DateTime(2026, 3, 2, 9, 0, 0), End = new DateTime(2026, 3, 2, 9, 30, 0) });
        scheduler.Appointments.Add(new SchedulerAppointment { Id = "review", Text = "Review", Start = new DateTime(2026, 3, 4, 16, 0, 0), End = new DateTime(2026, 3, 4, 17, 0, 0), ResourceId = "r1" });
        scheduler.Appointments.Add(new SchedulerAppointment { Id = "offsite", Text = "Offsite", Start = new DateTime(2026, 3, 5), End = new DateTime(2026, 3, 6), AllDay = true });
        scheduler.Appointments.Add(new SchedulerAppointment { Id = "later", Text = "Later", Start = new DateTime(2026, 4, 10, 10, 0, 0), End = new DateTime(2026, 4, 10, 11, 0, 0) });
        var clicks = new List<string>();
        var views = new List<SchedulerViewMode>();
        scheduler.AppointmentClick += (s, e) => clicks.Add(e.Appointment.Id);
        scheduler.ViewChanged += (s, e) => views.Add(scheduler.View);
        using var host = new Host(scheduler);

        AutomationDataPage page = Data(scheduler, values: true);
        Assert.Equal(["Id", "Subject", "Start", "End", "Resource", "AllDay", "Recurring", "Focused"], page.Columns);
        Assert.Equal(3, page.Count);
        Assert.Equal(R("review", "Review", "Room A", false), new[] { 0, 1, 4, 5 }.Select(c => page.Rows[1][c]));
        Assert.Equal("2026-03-04T16:00:00", page.Values![1][2]);
        Assert.Equal("r1", page.Values[1][4]);
        Assert.Equal(true, page.Rows[2][5]);
        Assert.Equal("Week", Detail(page, "view"));
        Assert.Equal("2026-03-02", Detail(page, "range_start"));
        Assert.Equal("2026-03-09", Detail(page, "range_end"));

        // A real click on an appointment below the visible hours (scrolled into view first); focus as Tab does.
        Invoke(scheduler, "click_event", new { @event = "Review" });
        Assert.Equal(["review"], clicks);
        Invoke(scheduler, "select_event", new { @event = 0 });
        Assert.Equal(true, Data(scheduler).Rows[0][7]);

        // The view and the period.
        Invoke(scheduler, "set_view", new { view = "month" });
        Assert.Equal([SchedulerViewMode.Month], views);
        Invoke(scheduler, "go_to_date", new { date = "2026-04-10" });
        Assert.Equal("Later", Data(scheduler).Rows.Single()[1]);
        Invoke(scheduler, "navigate", new { direction = "previous" });
        Assert.Equal(new DateTime(2026, 3, 10), scheduler.Date);

        Assert.Contains("no view", Assert.Throws<NTAutomationException>(() => Invoke(scheduler, "set_view", new { view = "Year" })).Message);
        Assert.Contains("no appointment in view 'Later'", Assert.Throws<NTAutomationException>(() => Invoke(scheduler, "click_event", new { @event = "Later" })).Message);
    }

    // ---------------------------------------------------------------------------------------------------------
    // OrgChart
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void OrgChart_DataIsTheNodesAndActionsExpandSelectAndClick()
    {
        var chart = new OrgChart { Name = "org", Bounds = new Rectangle(0, 0, 640, 420) };
        chart.Nodes.Add(new OrgNode { Id = "ceo", Text = "Ada", SubText = "CEO" });
        chart.Nodes.Add(new OrgNode { Id = "cto", Text = "Linus", SubText = "CTO", ParentId = "ceo" });
        chart.Nodes.Add(new OrgNode { Id = "dev", Text = "Grace", SubText = "Developer", ParentId = "cto" });
        chart.Nodes.Add(new OrgNode { Id = "cfo", Text = "Bob", SubText = "CFO", ParentId = "ceo" });
        var clicks = new List<string>();
        var expanded = new List<string>();
        chart.NodeClick += (s, e) => clicks.Add(e.Node.Id);
        chart.ExpandChanged += (s, e) => expanded.Add($"{e.Node.Id}:{e.Expanded}");
        using var host = new Host(chart);

        AutomationDataPage page = Data(chart);
        Assert.Equal(["Id", "Text", "SubText", "Parent", "Level", "Children", "Expanded", "Shown", "Selected"], page.Columns);
        Assert.Equal(4, page.Count);
        Assert.Equal(["ceo", "cto", "dev", "cfo"], page.Rows.Select(r => r[0]));
        Assert.Equal(R("dev", "Grace", "Developer", "cto", 2, 0, true, true, false), page.Rows[2]);
        Assert.Equal(2, page.Rows[0][5]);
        Assert.Single(Data(chart, offset: 3, limit: 5).Rows);

        Invoke(chart, "collapse", new { node = "Linus" });
        Assert.Equal(["cto:False"], expanded);
        Assert.Equal(false, Data(chart).Rows[2][7]);

        // A click on a node of a collapsed branch expands it first.
        Invoke(chart, "click_node", new { node = "dev" });
        Assert.Equal(["cto:False", "cto:True"], expanded);
        Assert.Equal(["dev"], clicks);
        Assert.Equal(true, Data(chart).Rows[2][8]);
        Invoke(chart, "select_node", new { node = 3 });
        Assert.Equal("cfo", Detail(Data(chart), "selected"));
        Assert.Single(clicks);

        Assert.Contains("no reports", Assert.Throws<NTAutomationException>(() => Invoke(chart, "expand", new { node = "Bob" })).Message);
        Assert.Contains("no node 'Zed'", Assert.Throws<NTAutomationException>(() => Invoke(chart, "click_node", new { node = "Zed" })).Message);
    }

    // ---------------------------------------------------------------------------------------------------------
    // MapView
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void MapView_DataIsTheMarkersAndRegionsAndActionsClickAndMoveTheView()
    {
        var map = new MapView { Name = "map", Bounds = new Rectangle(0, 0, 640, 420), Center = new GeoPoint(48, 8), Zoom = 4 };
        map.Markers.Add(new MapMarker { Text = "Paris", Location = new GeoPoint(48.8566, 2.3522), Badge = "HQ" });
        map.Markers.Add(new MapMarker { Text = "Berlin", Location = new GeoPoint(52.52, 13.405) });
        map.Markers.Add(new MapMarker { Text = "Lyon", Location = new GeoPoint(45.764, 4.8357) });
        map.Regions = """{"type": "FeatureCollection", "features": [{"type": "Feature", "id": "zone", "properties": {"name": "Zone", "value": 42}, "geometry": {"type": "Polygon", "coordinates": [[[0, 40], [10, 40], [10, 50], [0, 50], [0, 40]]]}}]}""";
        var clicks = new List<string>();
        var views = new List<int>();
        map.MarkerClick += (s, e) => clicks.Add(e.Marker.Text);
        map.ViewChanged += (s, e) => views.Add(e.Zoom);
        using var host = new Host(map);

        AutomationDataPage page = Data(map);
        Assert.Equal(["Kind", "Index", "Name", "Latitude", "Longitude", "Value", "Badge", "OnScreen", "Cluster", "Focused"], page.Columns);
        Assert.Equal(4, page.Count);
        Assert.Equal(R("marker", 0, "Paris", 48.8566, 2.3522, null, "HQ", true, 1, false), page.Rows[0]);
        Assert.Equal(R("region", 0, "Zone", 45d, 5d, 42d), page.Rows[3].Take(6));
        Assert.Equal(4, Detail(page, "zoom"));
        Assert.Equal(48d, Value(Detail(page, "center"), "latitude"));

        Invoke(map, "click_marker", new { marker = "Berlin" });
        Assert.Equal(["Berlin"], clicks);

        // Zoomed out, the markers share a cluster chip: the click zooms in until the marker has a chip of its own.
        Invoke(map, "set_view", new { latitude = 47.0, longitude = 4.0, zoom = 2 });
        Assert.Equal(2, map.Zoom);
        Assert.Equal(3, Data(map).Rows[2][8]);
        Invoke(map, "click_marker", new { marker = "Lyon" });
        Assert.Equal("Lyon", clicks[^1]);
        Assert.True(map.Zoom > 2);

        Invoke(map, "select_marker", new { marker = 0 });
        Assert.Equal(true, Data(map).Rows[0][9]);
        Invoke(map, "select_region", new { region = "Zone" });
        Assert.Equal("zone", Detail(Data(map), "focused_region"));

        Assert.Contains("0 to 19", Assert.Throws<NTAutomationException>(() => Invoke(map, "set_view", new { zoom = 25 })).Message);
        Assert.Throws<NTAutomationException>(() => Invoke(map, "set_view", new { latitude = 120.0 }));
    }

    // ---------------------------------------------------------------------------------------------------------
    // DiffViewer
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void DiffViewer_DataIsOneRowPerFieldWithItsKindAndActionsWalkTheChanges()
    {
        var diff = new DiffViewer
        {
            Name = "diff",
            Bounds = new Rectangle(0, 0, 560, 400),
            AllowRevert = true,
            OldValue = new Dictionary<string, object?> { ["Name"] = "Ada", ["Stage"] = "Draft", ["Owner"] = "Bob" },
            NewValue = new Dictionary<string, object?> { ["Name"] = "Ada", ["Stage"] = "Approved", ["Amount"] = 5 },
        };
        var clicks = new List<string>();
        var reverts = new List<string>();
        diff.FieldClick += (s, e) => clicks.Add(e.Field.Name);
        diff.RevertClick += (s, e) => reverts.Add(e.Field.Name);
        using var host = new Host(diff);

        AutomationDataPage page = Data(diff, values: true);
        Assert.Equal(["Index", "Kind", "Name", "Field", "Old", "New", "Shown"], page.Columns);
        Assert.Equal(4, page.Count);
        Assert.Equal(["added", "same", "removed", "changed"], page.Rows.Select(r => r[1]));
        Assert.Equal(R(3, "changed", "Stage", "Stage", "Draft", "Approved", true), page.Rows[3]);
        Assert.Equal(5, page.Values![0][5]);
        Assert.Null(page.Values[0][4]);
        Assert.Equal(1, Value(Detail(page, "counts"), "changed"));
        Assert.Equal(1, Value(Detail(page, "counts"), "same"));
        Assert.Equal(3, Detail(page, "changes"));

        // Real clicks on a field's label and on its revert button.
        Invoke(diff, "click_field", new { field = "Stage" });
        Assert.Equal(["Stage"], clicks);
        Invoke(diff, "revert", new { field = 3 });
        Assert.Equal(["Stage"], reverts);

        // The changes one after the other, from the focused field.
        Invoke(diff, "scroll_to", new { field = "Amount" });
        Assert.Equal("Owner", Value(Invoke(diff, "next_change"), "field"));
        Assert.Equal("Stage", Value(Invoke(diff, "next_change"), "field"));
        Assert.Contains("no change after", Assert.Throws<NTAutomationException>(() => Invoke(diff, "next_change")).Message);
        Assert.Equal("Owner", Value(Invoke(diff, "previous_change"), "field"));

        Invoke(diff, "show_unchanged", new { show = false });
        Assert.Equal(false, Data(diff).Rows[1][6]);
        Assert.Contains("not shown", Assert.Throws<NTAutomationException>(() => Invoke(diff, "click_field", new { field = "Name" })).Message);
        McpToolException error = Assert.Throws<McpToolException>(() => McpTools.Run("invoke", Args("""{"target": "diff", "action": "revert", "arguments": {"field": "Nope"}}""")));
        Assert.Contains("no field 'Nope'", error.Message);
    }
}
