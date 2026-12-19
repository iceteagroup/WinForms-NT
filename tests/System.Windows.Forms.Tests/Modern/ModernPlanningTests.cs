// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>The Planning modern controls: KanbanBoard, GanttView, SchedulerView, OrgChart, MapView.</summary>
public class ModernPlanningTests : HeadlessTest
{
    private static Form Host(Control control, Size size)
    {
        Form form = new()
        {
            FormBorderStyle = FormBorderStyle.None,
            ClientSize = size,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(0, 0),
        };
        control.Dock = DockStyle.Fill;
        form.Controls.Add(control);
        form.Show();
        DoEvents();
        return form;
    }

    /// <summary>Saves a snapshot of the form in each of the given themes.</summary>
    private static void Snapshots(Form form, string name, params string[] themes)
    {
        foreach (string theme in themes)
        {
            Application.SetTheme(theme);
            form.Invalidate(true);
            DoEvents();
            Snapshot(form, $"Modern-{name}-{theme}");
        }

        Application.ResetTheme();
    }

    private static readonly string[] s_themes = ["windows11-light", "windows11-dark", "react-light"];

    // ---------------------------------------------------------------------------------------------------------
    // KanbanBoard
    // ---------------------------------------------------------------------------------------------------------

    public sealed class Job : INotifyPropertyChanged
    {
        private string _status = "";

        public event PropertyChangedEventHandler? PropertyChanged;

        public string Title { get; set; } = "";

        public string Status
        {
            get => _status;
            set
            {
                _status = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Status)));
            }
        }

        public string Tag { get; set; } = "";

        public string Tone { get; set; } = "";

        public string Owner { get; set; } = "";

        public string Meta { get; set; } = "";

        public double? Progress { get; set; }

        public int Order { get; set; }
    }

    private static (KanbanBoard Board, List<Job> Jobs) CreateBoard()
    {
        KanbanBoard board = new()
        {
            TitleMember = "Title",
            StatusMember = "Status",
            TagMember = "Tag",
            TagToneMember = "Tone",
            AvatarMember = "Owner",
            MetaMember = "Meta",
            ProgressMember = "Progress",
            OrderMember = "Order",
        };
        board.Columns.Add(new KanbanColumn { Text = "Backlog", Value = "todo", Tone = MeterTone.Neutral });
        board.Columns.Add(new KanbanColumn { Text = "In progress", Value = "doing", Tone = MeterTone.Primary, WipLimit = 3 });
        board.Columns.Add(new KanbanColumn { Text = "Review", Value = "review", Tone = MeterTone.Warning });
        board.Columns.Add(new KanbanColumn { Text = "Done", Value = "done", Tone = MeterTone.Success });
        List<Job> jobs =
        [
            new() { Title = "Design the login page", Status = "todo", Tag = "Design", Tone = "Primary", Owner = "Ada Lovelace", Meta = "UX-112", Order = 0 },
            new() { Title = "Database migration", Status = "todo", Tag = "Backend", Tone = "Warning", Owner = "Alan Turing", Order = 1 },
            new() { Title = "Write release notes", Status = "todo", Meta = "DOC-7", Order = 2 },
            new() { Title = "Payment provider", Status = "doing", Tag = "Urgent", Tone = "Danger", Owner = "Grace Hopper", Progress = 60, Meta = "PAY-31", Order = 0 },
            new() { Title = "Search indexing", Status = "doing", Tag = "Backend", Tone = "Neutral", Progress = 25, Order = 1 },
            new() { Title = "Accessibility audit", Status = "review", Tag = "QA", Tone = "Success", Owner = "Linus Torvalds", Order = 0 },
            new() { Title = "Dark mode", Status = "done", Tag = "Design", Tone = "Primary", Progress = 100, Order = 0 },
        ];
        board.DataSource = jobs;
        return (board, jobs);
    }

    [Fact]
    public void Kanban_MoveCard_WritesStatusAndOrder_AndRaisesEvents()
    {
        (KanbanBoard board, List<Job> jobs) = CreateBoard();
        using Form form = Host(board, new Size(900, 420));
        List<string> log = [];
        board.CardMoving += (s, e) => log.Add($"moving {((Job)e.Item).Title} {e.OldColumn.Value}->{e.Column.Value} {e.Index}");
        board.CardMoved += (s, e) => log.Add($"moved {((Job)e.Item).Title}");

        Assert.True(board.MoveCard(jobs[0], board.Columns[2], 0));
        Assert.Equal("review", jobs[0].Status);
        Assert.Equal(0, jobs[0].Order);
        Assert.Equal(1, jobs[5].Order);
        Assert.Equal(["moving Design the login page todo->review 0", "moved Design the login page"], log);

        // Cancel rejects the move.
        board.CardMoving += (s, e) => e.Cancel = e.Column.Value == "done";
        Assert.False(board.MoveCard(jobs[1], board.Columns[3]));
        Assert.Equal("todo", jobs[1].Status);
    }

    [Fact]
    public void Kanban_WipLimit_RejectsMoves()
    {
        (KanbanBoard board, List<Job> jobs) = CreateBoard();
        using Form form = Host(board, new Size(900, 420));
        int exceeded = 0;
        board.WipLimitExceeded += (s, e) => exceeded++;
        Assert.True(board.MoveCard(jobs[0], board.Columns[1]));
        Assert.False(board.MoveCard(jobs[1], board.Columns[1]));
        Assert.Equal(1, exceeded);
        Assert.Equal("todo", jobs[1].Status);
    }

    [Fact]
    public void Kanban_DragCardToAnotherColumn_MovesIt_AndCancelKeepsIt()
    {
        (KanbanBoard board, List<Job> jobs) = CreateBoard();
        using Form form = Host(board, new Size(900, 420));
        HeadlessWindow window = WindowOf(form);
        Point card = board.GetCardBounds(jobs[2]).Location + new Size(30, 20);
        Rectangle review = board.GetCardBounds(jobs[5]);
        int moving = 0;
        board.CardMoving += (s, e) => moving++;

        window.MouseDown(card.X, card.Y);
        window.MouseMove(card.X + 20, card.Y + 5);
        window.MouseMove(review.X + 40, review.Bottom + 30);
        window.MouseMove(review.X + 40, review.Bottom + 40);
        Snapshot(form, "Modern-KanbanBoard-dragging");
        window.MouseUp(review.X + 40, review.Bottom + 40);
        Assert.Equal(1, moving);
        Assert.Equal("review", jobs[2].Status);
        Assert.Equal(1, jobs[2].Order);

        // A canceled drop leaves the record unchanged.
        board.CardMoving += (s, e) => e.Cancel = true;
        Point from = board.GetCardBounds(jobs[1]).Location + new Size(30, 20);
        Rectangle done = board.GetCardBounds(jobs[6]);
        window.MouseDown(from.X, from.Y);
        window.MouseMove(from.X + 30, from.Y);
        window.MouseMove(done.X + 30, done.Bottom + 30);
        window.MouseUp(done.X + 30, done.Bottom + 30);
        Assert.Equal("todo", jobs[1].Status);
    }

    [Fact]
    public void Kanban_ClickDoubleClickAndKeyboard()
    {
        (KanbanBoard board, List<Job> jobs) = CreateBoard();
        using Form form = Host(board, new Size(900, 420));
        HeadlessWindow window = WindowOf(form);
        List<string> log = [];
        board.CardClick += (s, e) => log.Add("click " + ((Job)e.Item).Title);
        board.CardDoubleClick += (s, e) => log.Add("double " + ((Job)e.Item).Title);
        Point p = board.GetCardBounds(jobs[3]).Location + new Size(20, 20);
        window.Click(p.X, p.Y);
        Assert.Equal(["click Payment provider"], log);
        window.DoubleClick(p.X, p.Y);
        Assert.Contains("double Payment provider", log);
        Assert.True(board.Focused);

        // Down focuses the next card of the lane; Enter activates it; Alt+Right moves it to the next lane.
        log.Clear();
        window.KeyPress(Keys.Down);
        window.KeyPress(Keys.Enter);
        Assert.Equal(["click Search indexing"], log);
        window.KeyPress(Keys.Alt | Keys.Right);
        Assert.Equal("review", jobs[4].Status);
    }

    [Fact]
    public void Kanban_MoreButton_ExpandsColumn_AndWheelScrollsLane()
    {
        KanbanBoard board = new() { MaxVisibleCards = 5 };
        board.Columns.Add(new KanbanColumn { Text = "Todo", Value = "todo" });
        List<Job> jobs = Enumerable.Range(0, 2000).Select(i => new Job { Title = "Task " + i, Status = "todo" }).ToList();
        board.DataSource = jobs;
        using Form form = Host(board, new Size(400, 300));
        Rectangle more = board.GetMoreButtonBounds(board.Columns[0]);
        Assert.False(more.IsEmpty);
        WindowOf(form).Click(more.X + 10, more.Y + 10);
        Assert.True(board.GetMoreButtonBounds(board.Columns[0]).IsEmpty);
        Rectangle first = board.GetCardBounds(jobs[0]);
        WindowOf(form).Wheel(first.X + 10, first.Y + 10, -120);
        Assert.True(board.GetCardBounds(jobs[0]).Y < first.Y);
        Snapshot(form, "Modern-KanbanBoard-many");
    }

    [Fact]
    public void Kanban_Snapshots()
    {
        (KanbanBoard board, _) = CreateBoard();
        using Form form = Host(board, new Size(1000, 420));
        Snapshots(form, "KanbanBoard", s_themes);
    }

    // ---------------------------------------------------------------------------------------------------------
    // GanttView
    // ---------------------------------------------------------------------------------------------------------

    private static readonly DateTime s_monday = new(2026, 3, 2);

    private static GanttView CreateGantt()
    {
        GanttView gantt = new() { TimeScale = GanttTimeScale.Days, ShowToday = false };
        gantt.Tasks.Add(new GanttTask { Id = "project", Text = "Website relaunch", Start = s_monday, End = s_monday.AddDays(12), Progress = 40, Tone = MeterTone.Neutral });
        gantt.Tasks.Add(new GanttTask { Id = "design", ParentId = "project", Text = "Design", Start = s_monday, End = s_monday.AddDays(4), Progress = 100, Tone = MeterTone.Success });
        gantt.Tasks.Add(new GanttTask { Id = "build", ParentId = "project", Text = "Build", Start = s_monday.AddDays(7), End = s_monday.AddDays(11), Progress = 30, DependsOn = ["design"] });
        gantt.Tasks.Add(new GanttTask { Id = "review", ParentId = "project", Text = "Review", Start = s_monday.AddDays(11), End = s_monday.AddDays(12), Tone = MeterTone.Warning, DependsOn = ["build"] });
        gantt.Tasks.Add(new GanttTask { Id = "launch", Text = "Launch", Start = s_monday.AddDays(14), Milestone = true, Tone = MeterTone.Danger, DependsOn = ["review"] });
        return gantt;
    }

    [Fact]
    public void Gantt_DragBar_MovesTaskByWorkingDays_AndCancelRejects()
    {
        GanttView gantt = CreateGantt();
        using Form form = Host(gantt, new Size(900, 360));
        GanttTask review = gantt.Tasks[1];
        List<string> log = [];
        gantt.TaskMoving += (s, e) => log.Add($"{e.Operation} {e.Start:MM-dd} {e.End:MM-dd}");
        gantt.TaskMoved += (s, e) => log.Add("moved");
        Rectangle bar = gantt.GetTaskBounds(review);
        HeadlessWindow window = WindowOf(form);

        // Design (Monday to Friday, four working days) + 1 day keeps four working days: Tuesday to Saturday (exclusive).
        window.MouseDown(bar.X + bar.Width / 2, bar.Y + 10);
        window.MouseMove(bar.X + bar.Width / 2 + 20, bar.Y + 10);
        window.MouseMove(bar.X + bar.Width / 2 + 42, bar.Y + 10);
        window.MouseUp(bar.X + bar.Width / 2 + 42, bar.Y + 10);
        Assert.Equal(["Move 03-03 03-07", "moved"], log);
        Assert.Equal(new DateTime(2026, 3, 3), review.Start);

        // Moving "build" after its successor is rejected (dependency order).
        Assert.False(gantt.RescheduleTask(gantt.Tasks[2], s_monday.AddDays(20), s_monday.AddDays(22), resize: true));

        gantt.TaskMoving += (s, e) => e.Cancel = true;
        Assert.False(gantt.RescheduleTask(review, review.Start.AddDays(1), review.End.AddDays(1)));
    }

    [Fact]
    public void Gantt_ResizeEndAndProgress()
    {
        GanttView gantt = CreateGantt();
        using Form form = Host(gantt, new Size(900, 360));
        GanttTask design = gantt.Tasks[1];
        HeadlessWindow window = WindowOf(form);
        Rectangle bar = gantt.GetTaskBounds(design);
        int resized = 0;
        gantt.TaskResized += (s, e) => resized++;

        // Select it first (the handles act on the selected task), then drag the right edge one day back.
        window.Click(bar.X + 10, bar.Y + 10);
        window.MouseDown(bar.Right - 2, bar.Y + 10);
        window.MouseMove(bar.Right - 30, bar.Y + 10);
        window.MouseMove(bar.Right - 44, bar.Y + 10);
        window.MouseUp(bar.Right - 44, bar.Y + 10);
        Assert.Equal(1, resized);
        Assert.Equal(s_monday.AddDays(3), design.End);

        Assert.True(gantt.SetTaskProgress(design, 50));
        Assert.Equal(50, design.Progress);
    }

    [Fact]
    public void Gantt_LinkDrag_AddsDependency_AndExpandCollapse()
    {
        GanttView gantt = CreateGantt();
        using Form form = Host(gantt, new Size(900, 360));
        HeadlessWindow window = WindowOf(form);
        GanttTask design = gantt.Tasks[1], launch = gantt.Tasks[4];
        Rectangle bar = gantt.GetTaskBounds(design);
        window.Click(bar.X + 10, bar.Y + 10);
        Rectangle target = gantt.GetTaskBounds(launch);
        window.MouseDown(bar.Right + 9, bar.Y + 14);
        window.MouseMove(bar.Right + 40, bar.Y + 40);
        window.MouseMove(target.X, target.Y + 10);
        window.MouseUp(target.X, target.Y + 10);
        Assert.Contains("design", launch.DependsOn);

        // Collapsing the summary hides its children; Right expands again.
        int clicks = 0;
        gantt.TaskClick += (s, e) => clicks++;
        Rectangle project = gantt.GetTaskBounds(gantt.Tasks[0]);
        window.Click(20, project.Y + 10);
        Assert.True(gantt.GetTaskBounds(design).IsEmpty);
        Assert.Equal(0, clicks);
        window.KeyPress(Keys.Right);
        Assert.False(gantt.GetTaskBounds(design).IsEmpty);
        window.KeyPress(Keys.Enter);
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void Gantt_CtrlWheel_ZoomsTheTimeScale_AndHandlesManyTasks()
    {
        GanttView gantt = new() { TimeScale = GanttTimeScale.Weeks };
        for (int i = 0; i < 3000; i++)
        {
            gantt.Tasks.Add(new GanttTask { Id = "t" + i, Text = "Task " + i, Start = s_monday.AddDays(i % 60), End = s_monday.AddDays(i % 60 + 3), Progress = i % 100 });
        }

        using Form form = Host(gantt, new Size(800, 400));
        Platform.ModifierKeys = Keys.Control;
        WindowOf(form).Wheel(500, 200, 120);
        Platform.ModifierKeys = Keys.None;
        Assert.Equal(GanttTimeScale.Days, gantt.TimeScale);
        WindowOf(form).Wheel(500, 200, -120 * 10);
        Snapshot(form, "Modern-GanttView-many");
    }

    [Fact]
    public void Gantt_Snapshots()
    {
        GanttView gantt = CreateGantt();
        gantt.CriticalPath = true;
        using Form form = Host(gantt, new Size(1000, 340));
        Snapshots(form, "GanttView", s_themes);
    }

    // ---------------------------------------------------------------------------------------------------------
    // SchedulerView
    // ---------------------------------------------------------------------------------------------------------

    private static SchedulerView CreateScheduler()
    {
        SchedulerView scheduler = new() { Date = s_monday.AddDays(2), ShowCurrentTime = false, StartHour = 8, EndHour = 18 };
        scheduler.Resources.Add(new SchedulerResource { Id = "a", Text = "Room A" });
        scheduler.Resources.Add(new SchedulerResource { Id = "b", Text = "Design studio", Tone = MeterTone.Success });
        scheduler.Appointments.Add(new SchedulerAppointment { Id = "planning", Text = "Planning", Start = s_monday.AddHours(9), End = s_monday.AddHours(10.5), ResourceId = "a", Recurrence = new SchedulerRecurrence { Frequency = SchedulerRecurrenceFrequency.Daily, Count = 5 } });
        scheduler.Appointments.Add(new SchedulerAppointment { Id = "review", Text = "Design review", Start = s_monday.AddDays(1).AddHours(14), End = s_monday.AddDays(1).AddHours(15), Tone = MeterTone.Success, ResourceId = "b" });
        scheduler.Appointments.Add(new SchedulerAppointment { Id = "standup", Text = "Stand-up", Start = s_monday.AddDays(2).AddHours(9.5), End = s_monday.AddDays(2).AddHours(10), Tone = MeterTone.Warning });
        scheduler.Appointments.Add(new SchedulerAppointment { Id = "offsite", Text = "Offsite", Start = s_monday.AddDays(3), End = s_monday.AddDays(4), AllDay = true, Tone = MeterTone.Danger });
        return scheduler;
    }

    [Fact]
    public void Scheduler_DragAppointment_MovesIt_AndResizeExtendsIt()
    {
        SchedulerView scheduler = CreateScheduler();
        using Form form = Host(scheduler, new Size(1000, 640));
        HeadlessWindow window = WindowOf(form);
        SchedulerAppointment review = scheduler.Appointments[1];
        List<string> log = [];
        scheduler.AppointmentMoving += (s, e) => log.Add($"moving {e.Start:ddd HH:mm}-{e.End:HH:mm}");
        scheduler.AppointmentMoved += (s, e) => log.Add("moved");
        Rectangle box = scheduler.GetAppointmentBounds(review);
        Point target = scheduler.GetSlotPoint(s_monday.AddDays(3).AddHours(15));
        window.MouseDown(box.X + 20, box.Y + 8);
        window.MouseMove(box.X + 30, box.Y + 20);
        window.MouseMove(target.X, target.Y - 4);
        Snapshot(form, "Modern-SchedulerView-dragging");
        window.MouseUp(target.X, target.Y - 4);
        Assert.Equal(["moving Thu 15:00-16:00", "moved"], log);
        Assert.Equal(s_monday.AddDays(3).AddHours(15), review.Start);

        // Resize from the bottom edge by one hour.
        int resized = 0;
        scheduler.AppointmentResized += (s, e) => resized++;
        box = scheduler.GetAppointmentBounds(review);
        window.MouseDown(box.X + 20, box.Bottom - 3);
        window.MouseMove(box.X + 20, box.Bottom + 10);
        window.MouseMove(box.X + 20, box.Bottom + 48);
        window.MouseUp(box.X + 20, box.Bottom + 48);
        Assert.Equal(1, resized);
        Assert.Equal(s_monday.AddDays(3).AddHours(17), review.End);

        // A recurring occurrence moved detaches into a new appointment.
        int count = scheduler.Appointments.Count;
        box = scheduler.GetAppointmentBounds(scheduler.Appointments[0]);
        window.MouseDown(box.X + 20, box.Y + 8);
        window.MouseMove(box.X + 20, box.Y + 30);
        window.MouseMove(box.X + 20, box.Y + 56);
        window.MouseUp(box.X + 20, box.Y + 56);
        Assert.Equal(count + 1, scheduler.Appointments.Count);
    }

    [Fact]
    public void Scheduler_DragEmptySlots_CreatesAppointment_AndCancelRejects()
    {
        SchedulerView scheduler = CreateScheduler();
        using Form form = Host(scheduler, new Size(1000, 640));
        HeadlessWindow window = WindowOf(form);
        SchedulerAppointment? created = null;
        scheduler.AppointmentCreating += (s, e) => created = e.Appointment;
        Point from = scheduler.GetSlotPoint(s_monday.AddDays(4).AddHours(11));
        Point to = scheduler.GetSlotPoint(s_monday.AddDays(4).AddHours(12.5));
        window.MouseDown(from.X, from.Y);
        window.MouseMove(from.X, from.Y + 10);
        window.MouseMove(to.X, to.Y);
        window.MouseUp(to.X, to.Y);
        Assert.NotNull(created);
        Assert.Equal(s_monday.AddDays(4).AddHours(11), created!.Start);
        Assert.Equal(s_monday.AddDays(4).AddHours(13), created.End);
        Assert.Contains(created, scheduler.Appointments);

        scheduler.AppointmentCreating += (s, e) => e.Cancel = true;
        int count = scheduler.Appointments.Count;
        window.MouseDown(from.X, from.Y);
        window.MouseMove(from.X, from.Y + 30);
        window.MouseUp(from.X, from.Y + 30);
        Assert.Equal(count, scheduler.Appointments.Count);
    }

    [Fact]
    public void Scheduler_ToolbarNavigation_ClicksAndKeyboard()
    {
        SchedulerView scheduler = CreateScheduler();
        using Form form = Host(scheduler, new Size(1000, 640));
        HeadlessWindow window = WindowOf(form);
        List<string> log = [];
        scheduler.AppointmentClick += (s, e) => log.Add("click " + e.Appointment.Text);
        scheduler.AppointmentDoubleClick += (s, e) => log.Add("double " + e.Appointment.Text);
        scheduler.SlotDoubleClick += (s, e) => log.Add($"slot {e.Start:ddd HH:mm}");
        Rectangle box = scheduler.GetAppointmentBounds(scheduler.Appointments[2]);
        window.Click(box.X + 10, box.Y + 5);
        window.DoubleClick(box.X + 10, box.Y + 5);
        Point slot = scheduler.GetSlotPoint(s_monday.AddHours(16));
        window.DoubleClick(slot.X, slot.Y);
        Assert.Equal(["click Stand-up", "double Stand-up", "slot Mon 16:00"], log.Distinct());

        // Keyboard: Down then Enter on the focused slot.
        log.Clear();
        window.KeyPress(Keys.Down);
        window.KeyPress(Keys.Enter);
        Assert.Equal(["slot Mon 16:30"], log);

        // Navigation: next week, then the month view.
        DateTime date = scheduler.Date;
        window.KeyPress(Keys.PageDown);
        Assert.Equal(date.AddDays(7), scheduler.Date);
        scheduler.Navigate(-1);
        scheduler.View = SchedulerViewMode.Month;
        Assert.Equal(42, (scheduler.RangeEnd - scheduler.RangeStart).Days);
    }

    [Fact]
    public void Scheduler_Snapshots()
    {
        SchedulerView scheduler = CreateScheduler();
        using Form form = Host(scheduler, new Size(1000, 600));
        Snapshots(form, "SchedulerView", s_themes);
        foreach (SchedulerViewMode mode in new[] { SchedulerViewMode.Month, SchedulerViewMode.Agenda, SchedulerViewMode.Timeline, SchedulerViewMode.Day })
        {
            scheduler.View = mode;
            Snapshot(form, "Modern-SchedulerView-" + mode);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // OrgChart
    // ---------------------------------------------------------------------------------------------------------

    private static OrgChart CreateOrgChart()
    {
        OrgChart chart = new();
        chart.Nodes.Add(new OrgNode { Id = "ceo", Text = "Maya Chen", SubText = "CEO" });
        chart.Nodes.Add(new OrgNode { Id = "product", ParentId = "ceo", Text = "Eli Morgan", SubText = "Product", Tone = MeterTone.Success });
        chart.Nodes.Add(new OrgNode { Id = "sales", ParentId = "ceo", Text = "Noah Patel", SubText = "Sales", Tone = MeterTone.Warning });
        chart.Nodes.Add(new OrgNode { Id = "design", ParentId = "product", Text = "Ava Brooks", SubText = "Design", Tone = MeterTone.Danger });
        chart.Nodes.Add(new OrgNode { Id = "eng", ParentId = "product", Text = "Liam Ortiz", SubText = "Engineering", Tone = MeterTone.Neutral });
        return chart;
    }

    [Fact]
    public void OrgChart_ExpandCollapse_ClickAndKeyboard()
    {
        OrgChart chart = CreateOrgChart();
        using Form form = Host(chart, new Size(800, 500));
        HeadlessWindow window = WindowOf(form);
        OrgNode product = chart.Nodes[1], design = chart.Nodes[3];
        List<string> log = [];
        chart.NodeClick += (s, e) => log.Add("click " + e.Node.Text);
        chart.ExpandChanged += (s, e) => log.Add($"expand {e.Node.Text} {e.Expanded}");
        Assert.False(chart.GetNodeBounds(design).IsEmpty);
        Rectangle expand = chart.GetExpandBounds(product);
        window.Click(expand.X + expand.Width / 2, expand.Y + 10);
        Assert.True(chart.GetNodeBounds(design).IsEmpty);
        Assert.False(chart.IsExpanded(product));

        Rectangle node = chart.GetNodeBounds(product);
        window.Click(node.X + 20, node.Y + 20);
        window.KeyPress(Keys.Add);
        Assert.True(chart.IsExpanded(product));
        window.KeyPress(Keys.Down);
        window.KeyPress(Keys.Enter);
        Assert.Equal(["expand Eli Morgan False", "click Eli Morgan", "expand Eli Morgan True", "click Ava Brooks"], log);

        chart.CollapseBelow = 1;
        Assert.False(chart.IsExpanded(product));
    }

    [Fact]
    public void OrgChart_AFingerPansIt_OnAPersonToo_PixelForPixel()
    {
        // A phone: the chart is wider than its view. A finger on a person pans (a long press would drag the person).
        OrgChart chart = CreateOrgChart();
        chart.AllowDragReparent = true;
        using Form form = Host(chart, new Size(300, 260));
        NTTopLevelWindow window = form.NTOwnWindow!;
        OrgNode person = chart.Nodes.Cast<OrgNode>().First(n => Rectangle.Intersect(chart.GetNodeBounds(n), chart.ClientRectangle) is { Width: > 10, Height: > 10 });
        Rectangle before = chart.GetNodeBounds(person);
        Rectangle visible = Rectangle.Intersect(before, chart.ClientRectangle);
        Point onPerson = chart.PointToScreen(new Point(visible.X + (visible.Width / 2), visible.Y + (visible.Height / 2)));
        onPerson.Offset(-form.Location.X, -form.Location.Y);
        Assert.Same(chart, window.GetTouchPanTarget(onPerson));

        // The finger moves 40 pixels to the left: the chart follows it exactly (not the wheel's lines).
        window.TouchPan(chart, onPerson, 40, 0);
        DoEvents();
        Assert.Equal(before.X - 40, chart.GetNodeBounds(person).X);

        // Back past the start: it stops at its edge, and the rest goes to whatever is around it.
        window.TouchPan(chart, onPerson, -400, 0);
        DoEvents();
        Assert.Equal(before.X, chart.GetNodeBounds(person).X);
        Assert.False(chart.NTCanScrollFurther(vertical: false, forward: false));
        Assert.True(chart.NTCanScrollFurther(vertical: false, forward: true));
    }

    [Fact]
    public void OrgChart_DragReparent_MovesNode_AndCancelRejects()
    {
        OrgChart chart = CreateOrgChart();
        chart.AllowDragReparent = true;
        using Form form = Host(chart, new Size(800, 500));
        HeadlessWindow window = WindowOf(form);
        OrgNode design = chart.Nodes[3], sales = chart.Nodes[2];
        int moved = 0;
        chart.NodeMoved += (s, e) => moved++;
        Rectangle from = chart.GetNodeBounds(design), to = chart.GetNodeBounds(sales);
        window.MouseDown(from.X + 30, from.Y + 20);
        window.MouseMove(from.X + 50, from.Y + 10);
        window.MouseMove(to.X + 40, to.Y + 20);
        Snapshot(form, "Modern-OrgChart-dragging");
        window.MouseUp(to.X + 40, to.Y + 20);
        Assert.Equal("sales", design.ParentId);
        Assert.Equal(1, moved);

        // A node cannot move under its own descendant; Cancel rejects.
        Assert.False(chart.MoveNode(chart.Nodes[0], chart.Nodes[1]));
        chart.NodeMoving += (s, e) => e.Cancel = true;
        Assert.False(chart.MoveNode(design, chart.Nodes[1]));
        Assert.Equal("sales", design.ParentId);
    }

    [Fact]
    public void OrgChart_PanAndZoom()
    {
        OrgChart chart = new();
        for (int i = 0; i < 21; i++)
        {
            chart.Nodes.Add(new OrgNode { Id = "n" + i, ParentId = i == 0 ? "" : "n" + ((i - 1) / 4), Text = "Person " + i, SubText = "Team " + (i % 7) });
        }

        using Form form = Host(chart, new Size(700, 400));
        HeadlessWindow window = WindowOf(form);
        Rectangle root = chart.GetNodeBounds(chart.Nodes[0]);

        // Drag the background to pan.
        window.MouseDown(600, 370);
        window.MouseMove(450, 330);
        window.MouseMove(300, 300);
        window.MouseUp(300, 300);
        Rectangle panned = chart.GetNodeBounds(chart.Nodes[0]);
        Assert.NotEqual(root.Location, panned.Location);

        Platform.ModifierKeys = Keys.Control;
        for (int i = 0; i < 4; i++)
        {
            window.Wheel(350, 200, -120);
        }

        Platform.ModifierKeys = Keys.None;
        Assert.True(chart.ZoomFactor < 1);
        Assert.True(chart.GetNodeBounds(chart.Nodes[0]).Width < root.Width);
        Snapshot(form, "Modern-OrgChart-zoomed");
    }

    [Fact]
    public void OrgChart_Snapshots()
    {
        OrgChart chart = CreateOrgChart();
        using Form form = Host(chart, new Size(700, 380));
        Snapshots(form, "OrgChart", s_themes);
        chart.ChartLayout = OrgChartLayout.LeftRight;
        Snapshot(form, "Modern-OrgChart-LeftRight");
    }

    // ---------------------------------------------------------------------------------------------------------
    // MapView
    // ---------------------------------------------------------------------------------------------------------

    private const string Regions = """
        { "type": "FeatureCollection", "features": [
          { "type": "Feature", "id": "north", "properties": { "name": "North", "value": 12 },
            "geometry": { "type": "Polygon", "coordinates": [[[8.5, 52.3], [11.5, 52.3], [11.5, 54.8], [8.5, 54.8], [8.5, 52.3]]] } },
          { "type": "Feature", "id": "center", "properties": { "name": "Center", "value": 41 },
            "geometry": { "type": "Polygon", "coordinates": [[[7.2, 49.4], [10.2, 49.4], [10.2, 51.6], [7.2, 51.6], [7.2, 49.4]]] } },
          { "type": "Feature", "id": "south", "properties": { "name": "South", "value": 3 },
            "geometry": { "type": "Polygon", "coordinates": [[[10.2, 47.4], [13.4, 47.4], [13.4, 49.4], [10.2, 49.4], [10.2, 47.4]]] } }
        ] }
        """;

    private static MapView CreateMap()
    {
        MapView map = new() { Center = new GeoPoint(51, 10), Zoom = 5, Regions = Regions, Attribution = "Sample data" };
        map.Markers.Add(new MapMarker { Location = new GeoPoint(53.55, 9.99), Text = "Hamburg", Badge = "12", Tone = ChipTone.Success });
        map.Markers.Add(new MapMarker { Location = new GeoPoint(50.11, 8.68), Text = "Frankfurt", Badge = "41" });
        map.Markers.Add(new MapMarker { Location = new GeoPoint(48.14, 11.58), Text = "Munich", Badge = "3", Tone = ChipTone.Danger, Pulse = true });
        map.Markers.Add(new MapMarker { Location = new GeoPoint(52.52, 13.40), Text = "Berlin" });
        map.Markers.Add(new MapMarker { Location = new GeoPoint(52.40, 13.06), Text = "Potsdam" });
        return map;
    }

    [Fact]
    public void Map_Clusters_MarkerClick_RegionClick_MapClick()
    {
        MapView map = CreateMap();
        using Form form = Host(map, new Size(800, 500));
        HeadlessWindow window = WindowOf(form);
        Assert.Equal(4, map.ChipCount); // Berlin and Potsdam are clustered at zoom 5.
        List<string> log = [];
        map.MarkerClick += (s, e) => log.Add("marker " + e.Marker.Text);
        map.RegionClick += (s, e) => log.Add($"region {e.FeatureId} {e.Value}");
        map.MapClick += (s, e) => log.Add($"map {e.Location.Latitude:0} {e.Location.Longitude:0}");
        Point hamburg = map.GetScreenPoint(map.Markers[0].Location);
        window.Click(hamburg.X, hamburg.Y);
        Point south = map.GetScreenPoint(new GeoPoint(47.8, 12.8));
        window.Click(south.X, south.Y);
        Point empty = map.GetScreenPoint(new GeoPoint(45, 2));
        window.Click(empty.X, empty.Y);
        Assert.Equal(["marker Hamburg", "region south 3", "map 45 2"], log);

        // Activating a cluster zooms in by two levels and separates its markers.
        Point berlin = map.GetScreenPoint(map.Markers[3].Location);
        window.Click(berlin.X, berlin.Y);
        Assert.Equal(7, map.Zoom);
        Assert.Equal(map.Markers[3].Location, map.Center);
    }

    [Fact]
    public void Map_DragPans_WheelAndKeysZoom_FitBounds()
    {
        MapView map = CreateMap();
        using Form form = Host(map, new Size(800, 500));
        HeadlessWindow window = WindowOf(form);
        int views = 0;
        map.ViewChanged += (s, e) => views++;
        GeoPoint start = map.Center;
        window.MouseDown(100, 450);
        window.MouseMove(130, 440);
        window.MouseMove(300, 400);
        Assert.Equal(start, map.Center); // committed on release
        window.MouseUp(300, 400);
        Assert.True(map.Center.Longitude < start.Longitude);
        Assert.True(map.Center.Latitude < start.Latitude);
        Assert.Equal(1, views);

        window.Wheel(400, 250, 120);
        Assert.Equal(6, map.Zoom);
        window.KeyPress(Keys.Subtract);
        window.KeyPress(Keys.Subtract);
        Assert.Equal(4, map.Zoom);
        GeoPoint before = map.Center;
        window.KeyPress(Keys.Right);
        Assert.True(map.Center.Longitude > before.Longitude);

        map.FitBounds();
        Assert.InRange(map.Zoom, 4, 7);
        foreach (MapMarker marker in map.Markers)
        {
            Assert.True(map.ClientRectangle.Contains(map.GetScreenPoint(marker.Location)));
        }
    }

    [Fact]
    public void Map_Tiles_AreDownloadedOnceAndCached()
    {
        int requests = 0;
        Func<string, CancellationToken, Task<byte[]>> fetch = MapTileCache.Shared.Fetch;
        MapTileCache.Shared.Clear();
        MapTileCache.Shared.Fetch = (url, token) =>
        {
            Interlocked.Increment(ref requests);
            using Bitmap tile = new(256, 256);
            using (Graphics g = Graphics.FromImage(tile))
            {
                g.Clear(Color.FromArgb(170, 211, 223));
                g.FillEllipse(Brushes.Beige, 40, 40, 176, 176);
                g.DrawRectangle(Pens.SlateGray, 0, 0, 255, 255);
            }

            using MemoryStream stream = new();
            tile.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
            return Task.FromResult(stream.ToArray());
        };
        MapView.TilesEnabledOverride = true;
        try
        {
            MapView map = CreateMap();
            using Form form = Host(map, new Size(600, 400));
            DateTime deadline = DateTime.UtcNow.AddSeconds(10);
            while (requests == 0 || MapTileCache.Shared.Count < requests)
            {
                Assert.True(DateTime.UtcNow < deadline, "Tiles were not loaded.");
                DoEvents();
                Thread.Sleep(10);
            }

            map.Invalidate();
            int first = requests;
            Bitmap surface = Snapshot(form, "Modern-MapView-tiles");
            Color sea = surface.GetPixel(300, 6);
            Assert.True(Math.Abs(sea.R - 170) < 40 && Math.Abs(sea.B - 223) < 40, sea.ToString());

            // Repainting does not download again.
            map.Invalidate();
            DoEvents();
            Assert.Equal(first, requests);
        }
        finally
        {
            MapView.TilesEnabledOverride = null;
            MapTileCache.Shared.Fetch = fetch;
            MapTileCache.Shared.Clear();
        }
    }

    [Fact]
    public void Map_Snapshots()
    {
        MapView map = CreateMap();
        using Form form = Host(map, new Size(800, 500));
        Snapshots(form, "MapView", s_themes);
    }
}
