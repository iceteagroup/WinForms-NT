// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Globalization;
using System.Text;

namespace AllControls.Pages;

/// <summary>
///  The planning modern controls: KanbanBoard (hundreds of cards, WIP limits), GanttView (a project of hundreds of tasks
///  with dependencies), SchedulerView (a busy week, every view), OrgChart (the company) and MapView (offices and regions).
/// </summary>
public sealed class ModernPlanningPage : DemoPage
{
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill, Appearance = TabAppearance.Buttons, Name = "PlanningTabs" };
    private readonly KanbanBoard _kanban = new() { Name = "Kanban", Dock = DockStyle.Fill, MaxVisibleCards = 30 };
    private readonly BindingList<WorkItem> _work = [];
    private readonly GanttView _gantt = new() { Name = "Gantt", Dock = DockStyle.Fill, TimeScale = GanttTimeScale.Weeks, ShowToday = true, CriticalPath = true };
    private readonly SchedulerView _scheduler = new() { Name = "Scheduler", Dock = DockStyle.Fill, StartHour = 7, EndHour = 20, ShowCurrentTime = false };
    private readonly OrgChart _org = new() { Name = "Org", Dock = DockStyle.Fill, AllowDragReparent = true, CollapseBelow = 2 };
    private readonly MapView _map = new() { Name = "Map", Dock = DockStyle.Fill, Cluster = true, ShowLegend = true, Attribution = "Sample data" };
    private int _added;

    /// <summary>A card of the board.</summary>
    public sealed class WorkItem : INotifyPropertyChanged
    {
        private string _status = string.Empty;
        private int _order;

        public event PropertyChangedEventHandler? PropertyChanged;

        public string Title { get; set; } = string.Empty;

        public string Status { get => _status; set { _status = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Status))); } }

        public int Order { get => _order; set { _order = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Order))); } }

        public string Tag { get; set; } = string.Empty;

        public string Tone { get; set; } = string.Empty;

        public string Owner { get; set; } = string.Empty;

        public string Meta { get; set; } = string.Empty;

        public double? Progress { get; set; }
    }

    public ModernPlanningPage(DemoContext context) : base(context)
    {
        AddTab("KanbanBoard", CreateKanban());
        AddTab("GanttView", CreateGantt());
        AddTab("SchedulerView", CreateScheduler());
        AddTab("OrgChart", CreateOrgChart());
        AddTab("MapView", CreateMap());
        Controls.Add(_tabs);
    }

    public override string Counts => $"Cards: {_work.Count:N0} ({string.Join(", ", _kanban.Columns.Cast<KanbanColumn>().Select(c => $"{c.Text} {_work.Count(w => w.Status == (string)c.Value!)}"))}) — tasks: {_gantt.Tasks.Count:N0} — appointments: {_scheduler.Appointments.Count} — people: {_org.Nodes.Count} — markers: {_map.Markers.Count}";

    private void AddTab(string text, Control content)
    {
        TabPage page = new(text) { Padding = new Padding(4) };
        page.Controls.Add(content);
        _tabs.TabPages.Add(page);
    }

    // Kanban -----------------------------------------------------------------------------------------------------------

    private Control CreateKanban()
    {
        _kanban.TitleMember = nameof(WorkItem.Title);
        _kanban.StatusMember = nameof(WorkItem.Status);
        _kanban.OrderMember = nameof(WorkItem.Order);
        _kanban.TagMember = nameof(WorkItem.Tag);
        _kanban.TagToneMember = nameof(WorkItem.Tone);
        _kanban.AvatarMember = nameof(WorkItem.Owner);
        _kanban.MetaMember = nameof(WorkItem.Meta);
        _kanban.ProgressMember = nameof(WorkItem.Progress);
        _kanban.Columns.Add(new KanbanColumn { Text = "Backlog", Value = "todo", Tone = MeterTone.Neutral });
        _kanban.Columns.Add(new KanbanColumn { Text = "In progress", Value = "doing", Tone = MeterTone.Primary, WipLimit = Context.Count(40, 8) });
        _kanban.Columns.Add(new KanbanColumn { Text = "Review", Value = "review", Tone = MeterTone.Warning, WipLimit = Context.Count(25, 6) });
        _kanban.Columns.Add(new KanbanColumn { Text = "Done", Value = "done", Tone = MeterTone.Success });
        Random random = new(50);
        string[] statuses = ["todo", "todo", "todo", "doing", "review", "done", "done"];
        (string Tag, string Tone)[] tags = [("Design", "Primary"), ("Backend", "Warning"), ("Urgent", "Danger"), ("QA", "Success"), ("Docs", "Neutral")];
        Dictionary<string, int> order = [];
        foreach (string status in statuses.Distinct())
        {
            order[status] = 0;
        }

        for (int i = 0; i < Context.Count(300, 30); i++)
        {
            string status = DemoData.Pick(random, statuses);
            if ((status == "doing" && order["doing"] >= _kanban.Columns[1].WipLimit - 3) || (status == "review" && order["review"] >= _kanban.Columns[2].WipLimit - 2))
            {
                status = "todo";
            }

            (string tag, string tone) = DemoData.Pick(random, tags);
            _work.Add(new WorkItem
            {
                Title = $"{char.ToUpperInvariant(DemoData.Words[i % DemoData.Words.Length][0])}{DemoData.Words[i % DemoData.Words.Length][1..]} {DemoData.Pick(random, DemoData.Words)} {DemoData.Pick(random, DemoData.Products)}",
                Status = status,
                Order = order[status]++,
                Tag = tag,
                Tone = tone,
                Owner = random.Next(3) == 0 ? string.Empty : $"{DemoData.Pick(random, DemoData.FirstNames)} {DemoData.Pick(random, DemoData.LastNames)}",
                Meta = $"WEB-{100 + i}",
                Progress = status == "doing" ? random.Next(5, 95) : null,
            });
        }

        _kanban.DataSource = _work;
        _kanban.CardMoved += (s, e) => { Context.Log($"Moved \"{((WorkItem)e.Item).Title}\" to {e.Column.Text}"); NotifyCounts(); };
        _kanban.WipLimitExceeded += (s, e) => Context.Log($"WIP limit of {e.Column.Text} reached");
        _kanban.CardDoubleClick += (s, e) => Context.Log("Open " + ((WorkItem)e.Item).Title);
        Panel panel = new() { Dock = DockStyle.Fill };
        panel.Controls.Add(_kanban);
        panel.Controls.Add(CommandBar(
            Command("Add card", (s, e) => AddCard(), "AddCard"),
            Command("Advance the first backlog card", (s, e) => AdvanceFirst(), "AdvanceCard"),
            Command("Remove a done card", (s, e) => RemoveDone(), "RemoveDone"),
            Caption("Drag cards between lanes; Alt+arrows move the focused card.")));
        return panel;
    }

    public WorkItem AddCard()
    {
        WorkItem item = new() { Title = $"New task {++_added}", Status = "todo", Order = -_added, Tag = "Docs", Tone = "Neutral", Meta = $"NEW-{_added}" };
        _work.Insert(0, item);
        _kanban.RefreshData();
        NotifyCounts();
        return item;
    }

    public bool AdvanceFirst()
    {
        WorkItem? item = _work.Where(w => w.Status == "todo").OrderBy(w => w.Order).FirstOrDefault();
        bool moved = item is not null && _kanban.MoveCard(item, _kanban.Columns[1]);
        NotifyCounts();
        return moved;
    }

    private void RemoveDone()
    {
        if (_work.FirstOrDefault(w => w.Status == "done") is { } item)
        {
            _work.Remove(item);
            _kanban.RefreshData();
            NotifyCounts();
        }
    }

    // Gantt ------------------------------------------------------------------------------------------------------------

    private Control CreateGantt()
    {
        Random random = new(60);
        DateTime start = Context.Now.Date.AddDays(-(int)Context.Now.DayOfWeek + 1).AddDays(-21);
        string[] phases = ["Discovery", "Design", "Build", "Test", "Launch"];
        int perPhase = Context.Count(40, 4);
        DateTime phaseStart = start;
        string? previousPhase = null;
        _gantt.Tasks.Add(new GanttTask { Id = "project", Text = "Platform relaunch", Start = start, End = start.AddDays(phases.Length * 21), Tone = MeterTone.Neutral });
        for (int p = 0; p < phases.Length; p++)
        {
            string phaseId = "phase" + p;
            _gantt.Tasks.Add(new GanttTask { Id = phaseId, ParentId = "project", Text = phases[p], Start = phaseStart, End = phaseStart.AddDays(21), Tone = MeterTone.Primary, DependsOn = previousPhase is null ? [] : [previousPhase] });
            string? previousTask = null;
            for (int t = 0; t < perPhase; t++)
            {
                DateTime taskStart = phaseStart.AddDays(random.Next(0, 14));
                string id = $"t{p}-{t}";
                bool milestone = t == perPhase - 1;
                _gantt.Tasks.Add(new GanttTask
                {
                    Id = id,
                    ParentId = phaseId,
                    Text = milestone ? $"{phases[p]} sign-off" : $"{DemoData.Pick(random, DemoData.Words)} {DemoData.Pick(random, DemoData.Words)} ({DemoData.Pick(random, DemoData.FirstNames)})",
                    Start = milestone ? phaseStart.AddDays(20) : taskStart,
                    End = milestone ? phaseStart.AddDays(20) : taskStart.AddDays(random.Next(2, 8)),
                    Milestone = milestone,
                    Progress = p < 2 ? 100 : p == 2 ? random.Next(0, 100) : 0,
                    Tone = milestone ? MeterTone.Danger : p < 2 ? MeterTone.Success : MeterTone.Primary,
                    DependsOn = previousTask is not null && random.Next(3) == 0 ? [previousTask] : [],
                });
                previousTask = id;
            }

            previousPhase = phaseId;
            phaseStart = phaseStart.AddDays(21);
        }

        _gantt.TaskMoved += (s, e) => Context.Log($"{e.Task.Text}: {e.Start:d} – {e.End:d}");
        _gantt.DependencyCreated += (s, e) => Context.Log($"{e.Predecessor.Text} → {e.Successor.Text}");
        ComboBox scale = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 90 };
        scale.Items.AddRange([.. Enum.GetNames<GanttTimeScale>()]);
        scale.SelectedItem = nameof(GanttTimeScale.Weeks);
        scale.SelectedIndexChanged += (s, e) => _gantt.TimeScale = Enum.Parse<GanttTimeScale>((string)scale.SelectedItem!);
        CheckBox critical = new() { Text = "Critical path", Checked = true, AutoSize = true, Margin = new Padding(6, 6, 2, 2) };
        critical.CheckedChanged += (s, e) => _gantt.CriticalPath = critical.Checked;
        Panel panel = new() { Dock = DockStyle.Fill };
        panel.Controls.Add(_gantt);
        panel.Controls.Add(CommandBar(Caption("Scale:"), scale, critical, Command("Add task", (s, e) => AddTask(), "AddTask"), Command("Shift the build phase by a week", (s, e) => ShiftBuild(), "ShiftBuild")));
        return panel;
    }

    public GanttTask AddTask()
    {
        GanttTask task = new() { Id = "new" + ++_added, ParentId = "phase4", Text = $"Added task {_added}", Start = _gantt.Tasks[^1].Start.AddDays(-3), End = _gantt.Tasks[^1].Start.AddDays(1), Tone = MeterTone.Warning };
        _gantt.Tasks.Add(task);
        NotifyCounts();
        return task;
    }

    public bool ShiftBuild()
    {
        GanttTask build = _gantt.Tasks.First(t => t.Id == "phase2");
        return _gantt.RescheduleTask(build, build.Start.AddDays(7), build.End.AddDays(7));
    }

    // Scheduler --------------------------------------------------------------------------------------------------------

    private Control CreateScheduler()
    {
        DateTime monday = Context.Now.Date.AddDays(-(((int)Context.Now.DayOfWeek + 6) % 7));
        _scheduler.Date = Context.Now.Date;
        _scheduler.Resources.Add(new SchedulerResource { Id = "a", Text = "Room Aurora" });
        _scheduler.Resources.Add(new SchedulerResource { Id = "b", Text = "Room Borealis", Tone = MeterTone.Success });
        _scheduler.Resources.Add(new SchedulerResource { Id = "c", Text = "Studio", Tone = MeterTone.Warning });
        _scheduler.Appointments.Add(new SchedulerAppointment { Id = "standup", Text = "Stand-up", Start = monday.AddHours(9), End = monday.AddHours(9.25), ResourceId = "a", Recurrence = new SchedulerRecurrence { Frequency = SchedulerRecurrenceFrequency.Daily, Count = 5 } });
        _scheduler.Appointments.Add(new SchedulerAppointment { Id = "offsite", Text = "Team offsite", Start = monday.AddDays(4), End = monday.AddDays(5), AllDay = true, Tone = MeterTone.Danger });
        Random random = new(70);
        string[] topics = ["Design review", "1:1", "Customer call", "Planning", "Interview", "Demo", "Retro", "Budget", "Workshop", "Lunch & learn"];
        MeterTone[] tones = [MeterTone.Primary, MeterTone.Success, MeterTone.Warning, MeterTone.Neutral];
        string[] rooms = ["a", "b", "c"];
        for (int i = 0; i < Context.Count(140, 20); i++)
        {
            DateTime day = monday.AddDays(random.Next(-14, 21));
            if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            {
                continue;
            }

            DateTime start = day.AddHours(8 + random.Next(0, 18) * 0.5);
            _scheduler.Appointments.Add(new SchedulerAppointment { Id = "a" + i, Text = DemoData.Pick(random, topics), Start = start, End = start.AddMinutes(30 * random.Next(1, 5)), Tone = DemoData.Pick(random, tones), ResourceId = DemoData.Pick(random, rooms) });
        }

        _scheduler.AppointmentMoved += (s, e) => Context.Log($"{e.Appointment.Text} moved to {e.Start:g}");
        _scheduler.SlotDoubleClick += (s, e) => AddAppointment(e.Start);
        ComboBox view = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100, Name = "SchedulerMode" };
        view.Items.AddRange([.. Enum.GetNames<SchedulerViewMode>()]);
        view.SelectedItem = _scheduler.View.ToString();
        view.SelectedIndexChanged += (s, e) => _scheduler.View = Enum.Parse<SchedulerViewMode>((string)view.SelectedItem!);
        Panel panel = new() { Dock = DockStyle.Fill };
        panel.Controls.Add(_scheduler);
        panel.Controls.Add(CommandBar(Caption("View:"), view,
            Command("Previous", (s, e) => _scheduler.Navigate(-1)), Command("Next", (s, e) => _scheduler.Navigate(1)),
            Command("Add a meeting", (s, e) => AddAppointment(_scheduler.Date.Date.AddHours(16)), "AddMeeting"),
            Caption("Double-click a slot to add; drag to move or resize.")));
        return panel;
    }

    public SchedulerAppointment AddAppointment(DateTime start)
    {
        SchedulerAppointment appointment = new() { Id = "new" + ++_added, Text = $"New meeting {_added}", Start = start, End = start.AddHours(1), Tone = MeterTone.Success, ResourceId = "a" };
        _scheduler.Appointments.Add(appointment);
        NotifyCounts();
        return appointment;
    }

    // Org chart --------------------------------------------------------------------------------------------------------

    private Control CreateOrgChart()
    {
        List<Person> people = DemoData.People(Context.Count(120, 20), seed: 80);
        MeterTone[] tones = [MeterTone.Primary, MeterTone.Success, MeterTone.Warning, MeterTone.Danger, MeterTone.Neutral];
        foreach (Person person in people)
        {
            _org.Nodes.Add(new OrgNode { Id = "p" + person.Id, ParentId = person.ManagerId == 0 ? string.Empty : "p" + person.ManagerId, Text = person.Name, SubText = person.Title, Tone = tones[person.Id % tones.Length] });
        }

        _org.NodeMoved += (s, e) => Context.Log($"{e.Node.Text} now reports to {e.Parent?.Text}");
        _org.NodeClick += (s, e) => Context.Log("Person: " + e.Node.Text);
        CheckBox leftRight = new() { Text = "Left to right", AutoSize = true, Margin = new Padding(6, 6, 2, 2) };
        leftRight.CheckedChanged += (s, e) => _org.ChartLayout = leftRight.Checked ? OrgChartLayout.LeftRight : OrgChartLayout.TopDown;
        NumericUpDown levels = new() { Minimum = 1, Maximum = 6, Value = 2, Width = 50 };
        levels.ValueChanged += (s, e) => _org.CollapseBelow = (int)levels.Value;
        Panel panel = new() { Dock = DockStyle.Fill };
        panel.Controls.Add(_org);
        panel.Controls.Add(CommandBar(leftRight, Caption("Expanded levels:"), levels, Command("Expand the first manager", (s, e) => _org.SetExpanded(_org.Nodes[1], true)),
            Caption("Drag the background to pan, Ctrl+wheel to zoom, drag a person onto another to reparent.")));
        return panel;
    }

    // Map --------------------------------------------------------------------------------------------------------------

    private Control CreateMap()
    {
        Random random = new(90);
        foreach (City city in DemoData.Cities)
        {
            int customers = random.Next(3, 400);
            _map.Markers.Add(new MapMarker
            {
                Location = new GeoPoint(city.Latitude, city.Longitude),
                Text = $"{city.Name}, {city.Country}",
                Badge = customers.ToString(CultureInfo.InvariantCulture),
                Tone = customers > 300 ? ChipTone.Success : customers < 30 ? ChipTone.Danger : ChipTone.Primary,
                Pulse = customers > 380,
            });
        }

        _map.Regions = Regions(random);
        _map.ValueMember = "value";
        _map.Center = new GeoPoint(30, 10);
        _map.Zoom = 2;
        _map.MarkerClick += (s, e) => Context.Log($"Office {e.Marker.Text}: {e.Marker.Badge} customers");
        _map.RegionClick += (s, e) => Context.Log($"Region {e.FeatureId}: {e.Value}");
        _map.MapClick += (s, e) => Context.Log($"Map at {e.Location.Latitude:0.0}, {e.Location.Longitude:0.0}");
        CheckBox cluster = new() { Text = "Cluster", Checked = true, AutoSize = true, Margin = new Padding(6, 6, 2, 2) };
        cluster.CheckedChanged += (s, e) => _map.Cluster = cluster.Checked;
        Panel panel = new() { Dock = DockStyle.Fill };
        panel.Controls.Add(_map);
        panel.Controls.Add(CommandBar(cluster,
            Command("Europe", (s, e) => { _map.Center = new GeoPoint(50, 10); _map.Zoom = 4; }),
            Command("Asia", (s, e) => { _map.Center = new GeoPoint(25, 110); _map.Zoom = 3; }),
            Command("Fit all", (s, e) => _map.FitBounds(), "FitMap"),
            Command("Add an office", (s, e) => AddOffice(), "AddOffice"),
            Caption("Tiles are drawn when a tile server is reachable; offline, the regions and markers.")));
        return panel;
    }

    /// <summary>Sales regions as GeoJSON rectangles with a value each (choropleth).</summary>
    private static string Regions(Random random)
    {
        (string Id, string Name, double West, double South, double East, double North)[] regions =
        [
            ("na", "North America", -130, 20, -60, 55), ("sa", "South America", -82, -45, -35, 10), ("eu", "Europe", -10, 36, 30, 62),
            ("af", "Africa", -15, -35, 50, 30), ("me", "Middle East", 35, 15, 60, 38), ("as", "Asia", 70, 5, 145, 50), ("oc", "Oceania", 112, -45, 178, -10),
        ];
        StringBuilder json = new("""{ "type": "FeatureCollection", "features": [""");
        for (int i = 0; i < regions.Length; i++)
        {
            (string id, string name, double w, double s, double e, double n) = regions[i];
            string F(double v) => v.ToString(CultureInfo.InvariantCulture);
            json.Append(i == 0 ? string.Empty : ",")
                .Append($$"""{ "type": "Feature", "id": "{{id}}", "properties": { "name": "{{name}}", "value": {{random.Next(5, 100)}} }, "geometry": { "type": "Polygon", "coordinates": [[[{{F(w)}}, {{F(s)}}], [{{F(e)}}, {{F(s)}}], [{{F(e)}}, {{F(n)}}], [{{F(w)}}, {{F(n)}}], [{{F(w)}}, {{F(s)}}]]] } }""");
        }

        return json.Append("] }").ToString();
    }

    public MapMarker AddOffice()
    {
        _added++;
        MapMarker marker = new() { Location = new GeoPoint(-20 + _added * 3 % 60, -60 + _added * 17 % 200), Text = $"New office {_added}", Badge = "1", Tone = ChipTone.Warning };
        _map.Markers.Add(marker);
        NotifyCounts();
        return marker;
    }

    public override void RunSmoke(Smoke smoke)
    {
        smoke.Step("kanban: add, advance, WIP limit", () =>
        {
            int count = _work.Count;
            WorkItem added = AddCard();
            Smoke.Equal(count + 1, _work.Count, "added");
            Smoke.Check(AdvanceFirst(), "moved to in progress");
            Smoke.Equal("doing", added.Status, "the new card moved");
            int limit = _kanban.Columns[1].WipLimit;
            int guard = 0;
            while (_work.Count(w => w.Status == "doing") < limit && guard++ < 200)
            {
                AdvanceFirst();
            }

            Smoke.Check(!AdvanceFirst(), "the WIP limit rejects a move");
            RemoveDone();
        });
        smoke.Step("gantt: add task, reschedule, scales", () =>
        {
            _tabs.SelectedIndex = 1;
            Application.DoEvents();
            int count = _gantt.Tasks.Count;
            AddTask();
            Smoke.Equal(count + 1, _gantt.Tasks.Count, "added");
            DateTime start = _gantt.Tasks.First(t => t.Id == "phase2").Start;
            ShiftBuild();
            Smoke.Check(_gantt.Tasks.First(t => t.Id == "phase2").Start >= start, "rescheduled or rejected by a dependency");
            foreach (GanttTimeScale scale in Enum.GetValues<GanttTimeScale>())
            {
                _gantt.TimeScale = scale;
                Application.DoEvents();
            }

            _gantt.TimeScale = GanttTimeScale.Weeks;
        });
        smoke.Step("scheduler: every view, navigate, add", () =>
        {
            _tabs.SelectedIndex = 2;
            Application.DoEvents();
            foreach (SchedulerViewMode mode in Enum.GetValues<SchedulerViewMode>())
            {
                _scheduler.View = mode;
                Application.DoEvents();
            }

            _scheduler.View = SchedulerViewMode.Week;
            DateTime date = _scheduler.Date;
            _scheduler.Navigate(1);
            Smoke.Check(_scheduler.Date > date, "next week");
            _scheduler.Navigate(-1);
            int count = _scheduler.Appointments.Count;
            AddAppointment(date.Date.AddHours(15));
            Smoke.Equal(count + 1, _scheduler.Appointments.Count, "added");
        });
        smoke.Step("org chart: expand, reparent, layout", () =>
        {
            _tabs.SelectedIndex = 3;
            Application.DoEvents();
            OrgNode first = _org.Nodes[1];
            _org.SetExpanded(first, true);
            Smoke.Check(_org.IsExpanded(first), "expanded");
            OrgNode moved = _org.Nodes[^1];
            Smoke.Check(_org.MoveNode(moved, _org.Nodes[2]) || moved.ParentId == _org.Nodes[2].Id, "reparented");
            Smoke.Equal(_org.Nodes[2].Id, moved.ParentId, "new parent");
            Smoke.Check(!_org.MoveNode(_org.Nodes[0], moved), "the root cannot move under a descendant");
            _org.ChartLayout = OrgChartLayout.LeftRight;
            Application.DoEvents();
            _org.ChartLayout = OrgChartLayout.TopDown;
        });
        smoke.Step("map: offices, zoom, fit", () =>
        {
            _tabs.SelectedIndex = 4;
            Application.DoEvents();
            int count = _map.Markers.Count;
            AddOffice();
            Smoke.Equal(count + 1, _map.Markers.Count, "added");
            _map.Zoom = 5;
            _map.FitBounds();
            Application.DoEvents();
            Smoke.Check(_map.Zoom is >= 1 and <= 6, $"zoom {_map.Zoom}");
            _tabs.SelectedIndex = 0;
        });
    }
}
