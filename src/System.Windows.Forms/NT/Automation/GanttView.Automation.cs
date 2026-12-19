// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a Gantt view and read from it (docs/MCP.md, "Actions", "Reading data").
public partial class GanttView : IAutomationActions, IAutomationData
{
    private static readonly AutomationActionParameter s_ganttTask = NTAutomation.Parameter("task", typeof(object), "The task: its id, its text, or its row index (as data lists them).");
    private static readonly AutomationActionParameter s_ganttOptionalTask = NTAutomation.Parameter("task", typeof(object), "The task (none: every task).", required: false);

    private static readonly NTAutomationActions s_ganttViewActions = new(
        NTAutomationActions.Action<GanttView>("select_task", "Makes a task the active one, as the arrow keys do (its parents expanded, scrolled into view; Enter would click it).",
            [s_ganttTask], (g, a) =>
        {
            Row row = g.NTAutomationShow(g.NTAutomationTask(NTAutomation.Required(a, "task")));
            g.Activate(row.Index);
            g.ScrollToDate(row.Task.Start);
            return g.NTAutomationDescribe(row.Task);
        }),
        NTAutomationActions.Action<GanttView>("click_task", "A real click on a task's name in the task list, scrolled into view first (TaskClick; TaskDoubleClick with double).",
            [s_ganttTask, NTAutomation.Parameter("double", typeof(bool), "A double click.", required: false)], (g, a) =>
        {
            Row row = g.NTAutomationShow(g.NTAutomationTask(NTAutomation.Required(a, "task")));
            g.Activate(row.Index);
            int left = 36 + row.Depth * 16;
            Rectangle area = new(left, g.RowTop(row.Index), Math.Max(0, g.ListWidth - left), RowHeight);
            area.Intersect(new Rectangle(0, HeaderHeight + 1, g.ListWidth, g.ChartViewport.Height));
            NTAutomation.Click(g, area, NTAutomation.Bool(a, "double", false));
            return g.NTAutomationDescribe(row.Task);
        }),
        NTAutomationActions.Action<GanttView>("scroll_to", "Scrolls the timeline to a date, or to a task (its parents expanded, its row and its start in view).",
            [NTAutomation.Parameter("date", typeof(string), "A date (2026-03-01).", required: false), NTAutomation.Parameter("task", typeof(object), "A task: its id, text or row index.", required: false)], (g, a) =>
        {
            if (NTAutomation.Text(a, "task") is not null)
            {
                Row row = g.NTAutomationShow(g.NTAutomationTask(NTAutomation.Required(a, "task")));
                g.NTAutomationScrollRow(row.Index);
                g.ScrollTo(row.Task.Start);
                return g.NTAutomationDescribe(row.Task);
            }

            DateTime date = NTAutomation.Date(a, "date");
            g.ScrollTo(date);
            return new Dictionary<string, object?> { ["date"] = date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) };
        }),
        NTAutomationActions.Action<GanttView>("expand", "Expands a summary task (none: every task).", [s_ganttOptionalTask], (g, a) => g.NTAutomationExpand(a, expand: true)),
        NTAutomationActions.Action<GanttView>("collapse", "Collapses a summary task (none: every task).", [s_ganttOptionalTask], (g, a) => g.NTAutomationExpand(a, expand: false)));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_ganttViewActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_ganttViewActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit) => ((IAutomationData)this).GetData(offset, limit, new AutomationDataOptions());

    /// <summary>
    ///  One row per task, in tree order (those of collapsed groups too): its id, name, start, end, progress, parent and
    ///  level, its dependencies, whether it is a milestone, a group (expanded), critical, shown and active. Details: the
    ///  time scale, the timeline's range, the active task.
    /// </summary>
    AutomationDataPage IAutomationData.GetData(int offset, int limit, AutomationDataOptions options)
    {
        EnsureRows();
        List<(GanttTask Task, int Level, bool Group)> tasks = NTAutomationTasks();
        HashSet<string> critical = CriticalPath ? new HashSet<string>(GetCriticalTaskIds(), StringComparer.Ordinal) : [];
        var details = new Dictionary<string, object?>
        {
            ["time_scale"] = TimeScale.ToString(),
            ["timeline_start"] = _first.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            ["timeline_days"] = _days,
            ["active"] = _activeId,
            ["shown"] = _rows.Count,
        };

        return NTAutomation.Table(
            [
                new("Id", "The task's id (what the actions take, as its text or row index)."), new("Text", "The task's name."),
                new("Start", "Its start date."), new("End", "Its end date (a milestone: its start)."), new("Progress", "Its progress, in percent."),
                new("Parent", "The id of its summary task."), new("Level", "Its depth in the tree (0: a top-level task)."),
                new("DependsOn", "The ids of its predecessors."), new("Milestone", "Whether it is a milestone."),
                new("Expanded", "A summary task: whether its subtasks are shown (else null)."), new("Critical", "Whether it is on the critical path (with CriticalPath)."),
                new("Shown", "Whether its row is shown (its summary tasks expanded)."), new("Active", "Whether it is the active task."),
            ],
            tasks.Count, offset, limit, options, "gantt", i =>
            {
                (GanttTask task, int level, bool group) = tasks[i];
                DateTime end = task.Milestone ? task.Start : task.End;
                object?[] shown =
                [
                    task.Id, task.Text, NTAutomation.DateText(task.Start), NTAutomation.DateText(end), task.Progress, task.ParentId.Length > 0 ? task.ParentId : null, level,
                    string.Join(", ", task.DependsOn), task.Milestone, group ? !collapsed.Contains(task.Id) : null, CriticalPath ? critical.Contains(task.Id) : null,
                    _rowById.ContainsKey(task.Id), task.Id == _activeId,
                ];
                object?[] raw = (object?[])shown.Clone();
                raw[2] = task.Start;
                raw[3] = end;
                return (shown, raw);
            },
            details);
    }

    /// <summary>Every task in tree order (the order of the rows), with its level and whether it has subtasks.</summary>
    private List<(GanttTask Task, int Level, bool Group)> NTAutomationTasks()
    {
        HashSet<string> ids = new(Tasks.Select(t => t.Id), StringComparer.Ordinal);
        ILookup<string, GanttTask> children = Tasks.Where(t => !string.IsNullOrEmpty(t.ParentId) && ids.Contains(t.ParentId)).ToLookup(t => t.ParentId, StringComparer.Ordinal);
        var result = new List<(GanttTask, int, bool)>();
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (GanttTask task in Tasks.Where(t => string.IsNullOrEmpty(t.ParentId) || !ids.Contains(t.ParentId)))
        {
            Add(task, 0);
        }

        return result;

        void Add(GanttTask task, int level)
        {
            if (!seen.Add(task.Id))
            {
                return;
            }

            result.Add((task, level, children.Contains(task.Id)));
            foreach (GanttTask child in children[task.Id])
            {
                Add(child, level + 1);
            }
        }
    }

    private GanttTask NTAutomationTask(object task)
    {
        List<(GanttTask Task, int Level, bool Group)> tasks = NTAutomationTasks();
        return tasks[NTAutomation.Pick(tasks.Count, task, "task", i => tasks[i].Task.Id, i => tasks[i].Task.Text)].Task;
    }

    /// <summary>Expands the summary tasks above a task, and gives its row.</summary>
    private Row NTAutomationShow(GanttTask task)
    {
        Dictionary<string, GanttTask> byId = Tasks.GroupBy(t => t.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        for (GanttTask? parent = byId.GetValueOrDefault(task.ParentId ?? ""); parent is not null && parent != task; parent = byId.GetValueOrDefault(parent.ParentId ?? ""))
        {
            if (collapsed.Contains(parent.Id))
            {
                SetExpanded(parent, true);
            }
        }

        EnsureRows();
        return _rowById.TryGetValue(task.Id, out Row? row) ? row : throw new NTAutomationException($"the task '{task.Text}' is not shown");
    }

    /// <summary>Scrolls a row into view vertically (as <see cref="Activate"/>, without making it active).</summary>
    private void NTAutomationScrollRow(int index)
    {
        string? active = _activeId;
        Activate(index);
        _activeId = active;
    }

    private Dictionary<string, object?>? NTAutomationExpand(IReadOnlyDictionary<string, object?> arguments, bool expand)
    {
        if (NTAutomation.Text(arguments, "task") is null)
        {
            if (expand)
            {
                ExpandAll();
            }
            else
            {
                foreach ((GanttTask task, _, bool group) in NTAutomationTasks())
                {
                    if (group)
                    {
                        collapsed.Add(task.Id);
                    }
                }

                InvalidateData();
            }

            return null;
        }

        GanttTask target = NTAutomationTask(NTAutomation.Required(arguments, "task"));
        if (!NTAutomationTasks().Any(t => t.Task == target && t.Group))
        {
            throw new NTAutomationException($"the task '{target.Text}' has no subtasks");
        }

        SetExpanded(target, expand);
        return new Dictionary<string, object?> { ["task"] = target.Id, ["expanded"] = !collapsed.Contains(target.Id) };
    }

    private Dictionary<string, object?> NTAutomationDescribe(GanttTask task)
        => new() { ["task"] = task.Id, ["text"] = task.Text, ["active"] = task.Id == _activeId };
}
