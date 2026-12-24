// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// Displays a project task hierarchy with editable dates, completion, dependencies and a working calendar.
/// </summary>
/// <remarks>
/// Dates use calendar dates rather than time zones. End is exclusive. Dragging preserves working-day
/// duration; resizing changes scope. Predecessors constrain start dates. Pointer movement stays local;
/// TaskMoving is raised at drop, followed by a completion event only when accepted. Bound records
/// must expose writable mapped properties for edits. Summary rows do not aggregate dates automatically.
/// </remarks>
/// <example>
/// <code>
/// <![CDATA[
///	var gantt = new GanttView { Dock = DockStyle.Fill, AllowDrag = true, AllowResize = true };
///	gantt.Tasks.Add(new GanttTask { Id = "design", Text = "Design", Start = DateTime.Today, End = DateTime.Today.AddDays(5) });
///	gantt.TaskMoving += (sender, e) => e.Cancel = e.Start < DateTime.Today;
///	Controls.Add(gantt);
/// ]]>
/// </code>
/// </example>
[DefaultProperty(nameof(Tasks)), DefaultEvent(nameof(TaskClick))]
[Description("Project timeline with task dependencies and working dates.")]
[Category("Modern")]
[ToolboxItem(true)]
public partial class GanttView : Control
{

    #region Constructors

    /// <summary>
    /// Creates an empty weekly project timeline.
    /// </summary>
    public GanttView()
    {
        Tasks = new GanttTaskCollection(); Tasks.Changed += TasksChanged;
        WorkCalendar = new GanttWorkCalendar(); WorkCalendar.Changed += TasksChanged;
        InitializeNT();
    }

    #endregion

    #region Events

    private static readonly object s_dependencyCreatedEvent = new();
    private static readonly object s_progressChangedEvent = new();
    private static readonly object s_taskClickEvent = new();
    private static readonly object s_taskDoubleClickEvent = new();
    private static readonly object s_taskMovedEvent = new();
    private static readonly object s_taskMovingEvent = new();
    private static readonly object s_taskResizedEvent = new();

    /// <summary>
    /// Occurs when a task is activated.
    /// </summary>
    [Category("Action"), Description("Occurs when a task is activated.")]
    public event EventHandler<GanttTaskEventArgs> TaskClick
    {
        add => Events.AddHandler(s_taskClickEvent, value);
        remove => Events.RemoveHandler(s_taskClickEvent, value);
    }

    /// <summary>
    /// Raises TaskClick for subscribers and derived controls.
    /// </summary>
    /// <param name="e">The event data.</param>
    protected virtual void OnTaskClick(GanttTaskEventArgs e) => ((EventHandler<GanttTaskEventArgs>)Events[s_taskClickEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs when a task is double-clicked.
    /// </summary>
    [Category("Action"), Description("Occurs when a task is double-clicked.")]
    public event EventHandler<GanttTaskEventArgs> TaskDoubleClick
    {
        add => Events.AddHandler(s_taskDoubleClickEvent, value);
        remove => Events.RemoveHandler(s_taskDoubleClickEvent, value);
    }

    /// <summary>
    /// Raises TaskDoubleClick for subscribers and derived controls.
    /// </summary>
    /// <param name="e">The event data.</param>
    protected virtual void OnTaskDoubleClick(GanttTaskEventArgs e) => ((EventHandler<GanttTaskEventArgs>)Events[s_taskDoubleClickEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs at drop before Move, Resize or Progress is committed; Cancel rejects the edit.
    /// </summary>
    [Category("Action"), Description("Occurs at drop before Move, Resize or Progress is committed; Cancel rejects the edit.")]
    public event EventHandler<GanttTaskChangeEventArgs> TaskMoving
    {
        add => Events.AddHandler(s_taskMovingEvent, value);
        remove => Events.RemoveHandler(s_taskMovingEvent, value);
    }

    /// <summary>
    /// Raises TaskMoving for subscribers and derived controls.
    /// </summary>
    /// <param name="e">The event data.</param>
    protected virtual void OnTaskMoving(GanttTaskChangeEventArgs e) => ((EventHandler<GanttTaskChangeEventArgs>)Events[s_taskMovingEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs after an accepted move. Cancellation belongs to TaskMoving.
    /// </summary>
    [Category("Action"), Description("Occurs after an accepted move. Cancellation belongs to TaskMoving.")]
    public event EventHandler<GanttTaskChangeEventArgs> TaskMoved
    {
        add => Events.AddHandler(s_taskMovedEvent, value);
        remove => Events.RemoveHandler(s_taskMovedEvent, value);
    }

    /// <summary>
    /// Raises TaskMoved for subscribers and derived controls.
    /// </summary>
    /// <param name="e">The event data.</param>
    protected virtual void OnTaskMoved(GanttTaskChangeEventArgs e) => ((EventHandler<GanttTaskChangeEventArgs>)Events[s_taskMovedEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs after an accepted resize. Cancellation belongs to TaskMoving.
    /// </summary>
    [Category("Action"), Description("Occurs after an accepted resize. Cancellation belongs to TaskMoving.")]
    public event EventHandler<GanttTaskChangeEventArgs> TaskResized
    {
        add => Events.AddHandler(s_taskResizedEvent, value);
        remove => Events.RemoveHandler(s_taskResizedEvent, value);
    }

    /// <summary>
    /// Raises TaskResized for subscribers and derived controls.
    /// </summary>
    /// <param name="e">The event data.</param>
    protected virtual void OnTaskResized(GanttTaskChangeEventArgs e) => ((EventHandler<GanttTaskChangeEventArgs>)Events[s_taskResizedEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs after an accepted completion change. Cancellation belongs to TaskMoving.
    /// </summary>
    [Category("Action"), Description("Occurs after an accepted completion change. Cancellation belongs to TaskMoving.")]
    public event EventHandler<GanttTaskChangeEventArgs> ProgressChanged
    {
        add => Events.AddHandler(s_progressChangedEvent, value);
        remove => Events.RemoveHandler(s_progressChangedEvent, value);
    }

    /// <summary>
    /// Raises ProgressChanged for subscribers and derived controls.
    /// </summary>
    /// <param name="e">The event data.</param>
    protected virtual void OnProgressChanged(GanttTaskChangeEventArgs e) => ((EventHandler<GanttTaskChangeEventArgs>)Events[s_progressChangedEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs before a valid dependency is committed; Cancel rejects the link.
    /// </summary>
    [Category("Action"), Description("Occurs before a valid dependency is committed; Cancel rejects the link.")]
    public event EventHandler<GanttDependencyEventArgs> DependencyCreated
    {
        add => Events.AddHandler(s_dependencyCreatedEvent, value);
        remove => Events.RemoveHandler(s_dependencyCreatedEvent, value);
    }

    /// <summary>
    /// Raises DependencyCreated for subscribers and derived controls.
    /// </summary>
    /// <param name="e">The event data.</param>
    protected virtual void OnDependencyCreated(GanttDependencyEventArgs e) => ((EventHandler<GanttDependencyEventArgs>)Events[s_dependencyCreatedEvent])?.Invoke(this, e);

    #endregion

    #region Properties

    /// <summary>
    /// Gets the owned tasks. Assigning DataSource replaces these with bound projections.
    /// </summary>
    [Category("Data"), Description("Gets the owned tasks. Assigning DataSource replaces these with bound projections.")]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    [Design.DesignerActionList]
    public GanttTaskCollection Tasks { get; }

    /// <summary>
    /// Gets the working calendar used by dragging, background shading and critical-path duration.
    /// </summary>
    [Category("Data"), Description("Gets the working calendar used by dragging, background shading and critical-path duration.")]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    public GanttWorkCalendar WorkCalendar { get; }

    /// <summary>
    /// Gets or sets the timeline header scale.
    /// </summary>
    [Category("Behavior"), Description("Gets or sets the timeline header scale.")]
    [DefaultValue(GanttTimeScale.Weeks)]
    public GanttTimeScale TimeScale
    {
        get => timeScale;
        set { if (!value.IsDefined()) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(GanttTimeScale)); if (timeScale == value) return; timeScale = value; InvalidateView(); }
    }

    /// <summary>
    /// Gets or sets whether the current date marker is visible.
    /// </summary>
    [Category("Behavior"), Description("Gets or sets whether the current date marker is visible.")]
    [DefaultValue(true)]
    public bool ShowToday
    {
        get => showToday;
        set {  if (showToday == value) return; showToday = value; InvalidateView(); }
    }

    /// <summary>
    /// Gets or sets whether completion fills and drag handles are visible.
    /// </summary>
    [Category("Behavior"), Description("Gets or sets whether completion fills and drag handles are visible.")]
    [DefaultValue(true)]
    public bool ShowProgress
    {
        get => showProgress;
        set {  if (showProgress == value) return; showProgress = value; InvalidateView(); }
    }

    /// <summary>
    /// Gets or sets whether users may move task bars.
    /// </summary>
    [Category("Behavior"), Description("Gets or sets whether users may move task bars.")]
    [DefaultValue(true)]
    public bool AllowDrag
    {
        get => allowDrag;
        set {  if (allowDrag == value) return; allowDrag = value; InvalidateView(); }
    }

    /// <summary>
    /// Gets or sets whether users may drag bar endpoints or completion handles.
    /// </summary>
    [Category("Behavior"), Description("Gets or sets whether users may drag bar endpoints or completion handles.")]
    [DefaultValue(true)]
    public bool AllowResize
    {
        get => allowResize;
        set {  if (allowResize == value) return; allowResize = value; InvalidateView(); }
    }

    /// <summary>
    /// Gets or sets whether users may drag finish-to-start dependency links.
    /// </summary>
    [Category("Behavior"), Description("Gets or sets whether users may drag finish-to-start dependency links.")]
    [DefaultValue(true)]
    public bool AllowLink
    {
        get => allowLink;
        set {  if (allowLink == value) return; allowLink = value; InvalidateView(); }
    }

    /// <summary>
    /// Gets or sets whether zero-slack tasks are highlighted.
    /// </summary>
    [Category("Behavior"), Description("Gets or sets whether zero-slack tasks are highlighted.")]
    [DefaultValue(false)]
    public bool CriticalPath
    {
        get => criticalPath;
        set {  if (criticalPath == value) return; criticalPath = value; InvalidateView(); }
    }

    /// <summary>
    /// Gets or sets the task-list width in pixels.
    /// </summary>
    [Category("Behavior"), Description("Gets or sets the task-list width in pixels.")]
    [DefaultValue(260)]
    public int TaskListWidth
    {
        get => taskListWidth;
        set { if (value < 100 || value > 1000) throw new ArgumentOutOfRangeException(nameof(value)); if (taskListWidth == value) return; taskListWidth = value; InvalidateView(); }
    }

    /// <summary>
    /// Gets or sets an IEnumerable or IListSource. IBindingList changes refresh task projections.
    /// </summary>
    [Category("Data"), Description("Gets or sets an IEnumerable or IListSource. IBindingList changes refresh task projections.")]
    [DefaultValue(null)]
    public object DataSource
    {
        get => dataSource;
        set
        {
            if (ReferenceEquals(dataSource, value)) return;
            if (value != null && !(value is IEnumerable) && !(value is IListSource)) throw new ArgumentException("An enumerable data source is required.");
            if (bindingList != null) bindingList.ListChanged -= BoundListChanged;
            dataSource = value; bindingList = (value is IListSource source ? source.GetList() : value) as IBindingList;
            if (bindingList != null) bindingList.ListChanged += BoundListChanged;
            RefreshData();
        }
    }

    /// <summary>
    /// Gets or sets the bound member used for Id. Empty optional mappings use defaults.
    /// </summary>
    [Category("Data"), Description("Gets or sets the bound member used for Id. Empty optional mappings use defaults.")]
    [DefaultValue("Id")]
    public string IdMember
    {
        get => idMember;
        set { value ??= ""; if (idMember == value) return; idMember = value; if (DataSource != null) RefreshData(); }
    }

    /// <summary>
    /// Gets or sets the bound member used for Text. Empty optional mappings use defaults.
    /// </summary>
    [Category("Data"), Description("Gets or sets the bound member used for Text. Empty optional mappings use defaults.")]
    [DefaultValue("Text")]
    public string TextMember
    {
        get => textMember;
        set { value ??= ""; if (textMember == value) return; textMember = value; if (DataSource != null) RefreshData(); }
    }

    /// <summary>
    /// Gets or sets the bound member used for Start. Empty optional mappings use defaults.
    /// </summary>
    [Category("Data"), Description("Gets or sets the bound member used for Start. Empty optional mappings use defaults.")]
    [DefaultValue("Start")]
    public string StartMember
    {
        get => startMember;
        set { value ??= ""; if (startMember == value) return; startMember = value; if (DataSource != null) RefreshData(); }
    }

    /// <summary>
    /// Gets or sets the bound member used for End. Empty optional mappings use defaults.
    /// </summary>
    [Category("Data"), Description("Gets or sets the bound member used for End. Empty optional mappings use defaults.")]
    [DefaultValue("End")]
    public string EndMember
    {
        get => endMember;
        set { value ??= ""; if (endMember == value) return; endMember = value; if (DataSource != null) RefreshData(); }
    }

    /// <summary>
    /// Gets or sets the bound member used for Progress. Empty optional mappings use defaults.
    /// </summary>
    [Category("Data"), Description("Gets or sets the bound member used for Progress. Empty optional mappings use defaults.")]
    [DefaultValue("Progress")]
    public string ProgressMember
    {
        get => progressMember;
        set { value ??= ""; if (progressMember == value) return; progressMember = value; if (DataSource != null) RefreshData(); }
    }

    /// <summary>
    /// Gets or sets the bound member used for Tone. Empty optional mappings use defaults.
    /// </summary>
    [Category("Data"), Description("Gets or sets the bound member used for Tone. Empty optional mappings use defaults.")]
    [DefaultValue("Tone")]
    public string ToneMember
    {
        get => toneMember;
        set { value ??= ""; if (toneMember == value) return; toneMember = value; if (DataSource != null) RefreshData(); }
    }

    /// <summary>
    /// Gets or sets the bound member used for Milestone. Empty optional mappings use defaults.
    /// </summary>
    [Category("Data"), Description("Gets or sets the bound member used for Milestone. Empty optional mappings use defaults.")]
    [DefaultValue("Milestone")]
    public string MilestoneMember
    {
        get => milestoneMember;
        set { value ??= ""; if (milestoneMember == value) return; milestoneMember = value; if (DataSource != null) RefreshData(); }
    }

    /// <summary>
    /// Gets or sets the bound member used for ParentId. Empty optional mappings use defaults.
    /// </summary>
    [Category("Data"), Description("Gets or sets the bound member used for ParentId. Empty optional mappings use defaults.")]
    [DefaultValue("ParentId")]
    public string ParentIdMember
    {
        get => parentIdMember;
        set { value ??= ""; if (parentIdMember == value) return; parentIdMember = value; if (DataSource != null) RefreshData(); }
    }

    /// <summary>
    /// Gets or sets the bound member used for DependsOn. Empty optional mappings use defaults.
    /// </summary>
    [Category("Data"), Description("Gets or sets the bound member used for DependsOn. Empty optional mappings use defaults.")]
    [DefaultValue("DependsOn")]
    public string DependsOnMember
    {
        get => dependsOnMember;
        set { value ??= ""; if (dependsOnMember == value) return; dependsOnMember = value; if (DataSource != null) RefreshData(); }
    }

    /// <summary>
    /// Gets or sets the localized override for the "TASK" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “TASK”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string TaskHeaderText
    {
        get => taskHeaderText;
        set
        {
            if (taskHeaderText == value) return;
            taskHeaderText = value;
            InvalidateView();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "TODAY" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “TODAY”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string TodayText
    {
        get => todayText;
        set
        {
            if (todayText == value) return;
            todayText = value;
            InvalidateView();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "milestone" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “milestone”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string MilestoneText
    {
        get => milestoneText;
        set
        {
            if (milestoneText == value) return;
            milestoneText = value;
            InvalidateView();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "No project tasks" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “No project tasks”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string NoTasksText
    {
        get => noTasksText;
        set
        {
            if (noTasksText == value) return;
            noTasksText = value;
            InvalidateView();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "W{0}" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// {0} is the week number. Literal braces can be written as <c>{{</c> and <c>}}</c>.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “W{0}”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string WeekNumberText
    {
        get => weekNumberText;
        set
        {
            if (weekNumberText == value) return;
            weekNumberText = value;
            InvalidateView();
        }
    }

    #endregion

    #region Methods

    /// <summary>
    /// Rebuilds bound task projections. Task ids must be unique; use IdMember for stable identities.
    /// </summary>
    public void RefreshData()
    {
        if (DataSource == null) { bound.Clear(); InvalidateData(); return; }
        var source = (DataSource is IListSource list ? list.GetList() : DataSource) as IEnumerable;
        var staged = new GanttTaskCollection(); var records = new Dictionary<GanttTask, object>(); int index = 0;
        foreach (var record in source)
        {
            var task = new GanttTask
            {
                Id = Convert.ToString(Read(record, IdMember), CultureInfo.InvariantCulture) is string id && id.Length > 0 ? id : "row-" + index,
                Text = Convert.ToString(Read(record, TextMember), CultureInfo.CurrentCulture) ?? "",
                Start = Date(Read(record, StartMember), DateTime.Today), End = Date(Read(record, EndMember), DateTime.Today.AddDays(1)),
                Progress = Read(record, ProgressMember) is object progress ? Convert.ToDouble(progress, CultureInfo.InvariantCulture) : 0,
                ParentId = Convert.ToString(Read(record, ParentIdMember), CultureInfo.InvariantCulture) ?? "",
                Milestone = Read(record, MilestoneMember) is object milestone && Convert.ToBoolean(milestone, CultureInfo.InvariantCulture),
                DependsOn = Read(record, DependsOnMember) is IEnumerable<string> links ? links.ToArray() : Array.Empty<string>(), Tag = record
            };
            if (Enum.TryParse<MeterTone>(Convert.ToString(Read(record, ToneMember)), true, out var tone)) task.Tone = tone;
            staged.Add(task); records.Add(task, record); index++;
        }
        var prepared = staged.ToArray(); staged.Clear(); Tasks.Clear(); bound.Clear();
        foreach (var task in prepared) { Tasks.Add(task); bound.Add(task, records[task]); }
        InvalidateData();
    }

    /// <summary>
    /// Proposes new dates atomically. A move preserves working duration and shifts off non-working starts; resize preserves the requested exclusive end.
    /// </summary>
    /// <param name="task">The task passed to the operation.</param>
    /// <param name="start">The start passed to the operation.</param>
    /// <param name="end">The end passed to the operation.</param>
    /// <param name="resize">The resize passed to the operation. The default is <c>false</c>.</param>
    public bool RescheduleTask(GanttTask task, DateTime start, DateTime end, bool resize = false)
    {
        RequireOwned(task); if (start.Year >= 9999 || start.Year < 2 || end.Year >= 9999 || (end - start).TotalDays > 36525) return false; start = WorkCalendar.NextWorkingDay(start.Date);
        if (!resize) end = task.Milestone ? start : WorkCalendar.AddWorkingDays(start, Math.Max(1, WorkCalendar.WorkingDays(task.Start, task.End)));
        return Change(task, start, task.Milestone ? start : end.Date, task.Progress, resize ? "Resize" : "Move");
    }

    /// <summary>
    /// Proposes a completion percentage between zero and 100.
    /// </summary>
    /// <param name="task">The task passed to the operation.</param>
    /// <param name="progress">The progress passed to the operation.</param>
    public bool SetTaskProgress(GanttTask task, double progress) { RequireOwned(task); return Change(task, task.Start, task.End, progress, "Progress"); }

    /// <summary>
    /// Proposes a finish-to-start link, rejecting duplicate links, cycles and a successor beginning before its predecessor ends.
    /// </summary>
    /// <param name="predecessor">The predecessor passed to the operation.</param>
    /// <param name="successor">The successor passed to the operation.</param>
    public bool AddDependency(GanttTask predecessor, GanttTask successor)
    {
        RequireOwned(predecessor); RequireOwned(successor);
        if (successor.DependsOn.Contains(predecessor.Id)) return false;
        var links = successor.DependsOn.Concat(new[] { predecessor.Id }).ToArray();
        Tasks.Validate(successor, successor.ParentId, links);
        if (successor.Start < (predecessor.Milestone ? predecessor.Start : predecessor.End)) return false;
        var e = new GanttDependencyEventArgs(predecessor, successor); OnDependencyCreated(e);
        if (e.Cancel || successor.Owner != Tasks || predecessor.Owner != Tasks || successor.Start < (predecessor.Milestone ? predecessor.Start : predecessor.End)) return false;
        Tasks.Validate(successor, successor.ParentId, links);
        if (!WriteBound(successor, new[] { DependsOnMember }, new object[] { links })) return false;
        successor.DependsOn = links; return true;
    }

    /// <summary>
    /// Returns zero-slack task identities using a duration-based finish-to-start critical path. Explicit gaps in scheduled dates are not constraints.
    /// </summary>
    public string[] GetCriticalTaskIds()
    {
        var map = Tasks.ToDictionary(t => t.Id); var early = new Dictionary<string, double>(); var late = new Dictionary<string, double>();
        double Duration(GanttTask task) => task.Milestone ? 0 : Math.Max(1, WorkCalendar.WorkingDays(task.Start, task.End));
        double Finish(GanttTask task)
        {
            if (early.TryGetValue(task.Id, out var result)) return result;
            result = task.DependsOn.Where(map.ContainsKey).Select(id => Finish(map[id])).DefaultIfEmpty(0).Max() + Duration(task);
            early[task.Id] = result; return result;
        }
        var length = Tasks.Select(Finish).DefaultIfEmpty(0).Max();
        double Latest(GanttTask task)
        {
            if (late.TryGetValue(task.Id, out var result)) return result;
            result = Tasks.Where(t => t.DependsOn.Contains(task.Id)).Select(t => Latest(t) - Duration(t)).DefaultIfEmpty(length).Min();
            late[task.Id] = result; return result;
        }
        return Tasks.Where(t => Math.Abs(Latest(t) - Finish(t)) < 0.0001).Select(t => t.Id).ToArray();
    }

    /// <summary>
    /// Scrolls the timeline to a calendar date.
    /// </summary>
    /// <param name="date">The date passed to the operation.</param>
    public void ScrollTo(DateTime date) => ScrollToDate(date);

    /// <summary>
    /// Expands every hierarchy branch.
    /// </summary>
    public void ExpandAll() { collapsed.Clear(); InvalidateData(); }

    /// <summary>
    /// Expands or collapses a task branch without changing task ownership.
    /// </summary>
    /// <param name="task">The task passed to the operation.</param>
    /// <param name="expanded">The expanded passed to the operation.</param>
    public void SetExpanded(GanttTask task, bool expanded) { RequireOwned(task); if (expanded) collapsed.Remove(task.Id); else collapsed.Add(task.Id); InvalidateData(); }

    #endregion

    #region Implementation

    private string taskHeaderText;
    private string todayText;
    private string milestoneText;
    private string noTasksText;
    private string weekNumberText;

    private GanttTimeScale timeScale = GanttTimeScale.Weeks;
    private bool showToday = true;
    private bool showProgress = true;
    private bool allowDrag = true;
    private bool allowResize = true;
    private bool allowLink = true;
    private bool criticalPath = false;
    private int taskListWidth = 260;
    private string idMember = "Id";
    private string textMember = "Text";
    private string startMember = "Start";
    private string endMember = "End";
    private string progressMember = "Progress";
    private string toneMember = "Tone";
    private string milestoneMember = "Milestone";
    private string parentIdMember = "ParentId";
    private string dependsOnMember = "DependsOn";
    private object dataSource;
    private IBindingList bindingList;
    private int revision;
    private bool editing;
    private readonly Dictionary<GanttTask, object> bound = new Dictionary<GanttTask, object>();
    private readonly HashSet<string> collapsed = new HashSet<string>();

    private static DateTime Date(object value, DateTime fallback) => value == null ? fallback : Convert.ToDateTime(value, CultureInfo.CurrentCulture).Date;

    private static object Read(object record, string member) => string.IsNullOrEmpty(member) || record == null ? null : record is IDictionary dictionary ? dictionary[member] : TypeDescriptor.GetProperties(record)[member]?.GetValue(record);

    private void RequireOwned(GanttTask task) { if (task == null || task.Owner != Tasks) throw new ArgumentException("Task must belong to this view."); }

    private void TasksChanged(object sender, EventArgs e) => InvalidateData();

    private void BoundListChanged(object sender, ListChangedEventArgs e) { if (!editing) RefreshData(); }

    private void InvalidateData() { unchecked { revision++; } InvalidateView(); }

    private bool WriteBound(GanttTask task, string[] members, object[] values)
    {
        if (!bound.TryGetValue(task, out var record)) return true;
        var props = members.Select(m => TypeDescriptor.GetProperties(record)[m]).ToArray();
        if (record is not IDictionary && props.Any(p => p == null || p.IsReadOnly)) return false;
        if (members.Any(string.IsNullOrEmpty) || record is IDictionary readOnly && (readOnly.IsReadOnly || readOnly.IsFixedSize && members.Any(m => !readOnly.Contains(m)))) return false;
        var old = members.Select(m => Read(record, m)).ToArray(); editing = true; int applied = 0;
        try
        {
            for (; applied < members.Length; applied++)
                if (record is IDictionary dictionary) dictionary[members[applied]] = values[applied]; else props[applied].SetValue(record, ConvertMemberValue(values[applied], props[applied].PropertyType));
            return true;
        }
        catch
        {
            for (int i = applied - 1; i >= 0; i--) { if (record is IDictionary dictionary) dictionary[members[i]] = old[i]; else props[i].SetValue(record, old[i]); }
            return false;
        }
        finally { editing = false; }
    }

    private static object ConvertMemberValue(object value, Type target)
    {
        target = Nullable.GetUnderlyingType(target) ?? target;
        if (value == null || target.IsInstanceOfType(value)) return value;
        if (target.IsEnum) return Enum.Parse(target, Convert.ToString(value, CultureInfo.InvariantCulture), true);
        return Convert.ChangeType(value, target, CultureInfo.InvariantCulture);
    }

    private bool Change(GanttTask task, DateTime start, DateTime end, double progress, string operation)
    {
        if (editing || !progress.IsFinite() || progress < 0 || progress > 100 || !task.Milestone && end <= start) return false;
        bool ValidDates() => !Tasks.Any(p => task.DependsOn.Contains(p.Id) && start < (p.Milestone ? p.Start : p.End)) && !Tasks.Any(t => t.DependsOn.Contains(task.Id) && t.Start < (task.Milestone ? start : end));
        if (!ValidDates()) return false;
        var e = new GanttTaskChangeEventArgs(task, start, end, progress, operation); editing = true;
        try { OnTaskMoving(e); } finally { editing = false; }
        if (e.Cancel || task.Owner != Tasks || !ValidDates()) return false;
        if (operation == "Progress") { if (!WriteBound(task, new[] { ProgressMember }, new object[] { progress })) return false; task.Progress = progress; OnProgressChanged(e); }
        else
        {
            if (!WriteBound(task, new[] { StartMember, EndMember }, new object[] { start, end })) return false;
            task.SetDates(start, end); if (operation == "Resize") OnTaskResized(e); else OnTaskMoved(e);
        }
        return true;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { if (bindingList != null) bindingList.ListChanged -= BoundListChanged; Tasks.Changed -= TasksChanged; WorkCalendar.Changed -= TasksChanged; Tasks.Clear(); DisposeNT(); }
        base.Dispose(disposing);
    }

    #endregion

}
