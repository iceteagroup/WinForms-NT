// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Drawing;

namespace System.Windows.Forms;
/// <summary>
/// Owns tasks and validates unique identities, hierarchy and dependency graphs.
/// </summary>
/// <example>
/// <code>
/// <![CDATA[
///	gantt.Tasks.Add(new GanttTask { Id = "release", DependsOn = new[] { "test" } });
/// ]]>
/// </code>
/// </example>
/// <remarks>
/// <para>
/// Derives from or implements <see cref="Collection{GanttTask}" />.
/// </para>
/// </remarks>
public class GanttTaskCollection : Collection<GanttTask>
{

    #region Events

    internal event EventHandler Changed;

    #endregion

    #region Methods

    /// <summary>
    /// Inserts a task after validating ownership and both graphs.
    /// </summary>
    /// <param name="index">The zero-based item index.</param>
    /// <param name="item">The item passed to the operation.</param>
    protected override void InsertItem(int index, GanttTask item) { Check(item); ValidateGraph(this.Concat(new[] { item })); base.InsertItem(index, item); Attach(item); Changed?.Invoke(this, EventArgs.Empty); }

    /// <summary>
    /// Replaces an owned task atomically.
    /// </summary>
    /// <param name="index">The zero-based item index.</param>
    /// <param name="item">The item passed to the operation.</param>
    protected override void SetItem(int index, GanttTask item) { if (ReferenceEquals(item, this[index])) return; Check(item); ValidateGraph(this.Where((x, i) => i != index).Concat(new[] { item })); Detach(this[index]); base.SetItem(index, item); Attach(item); Changed?.Invoke(this, EventArgs.Empty); }

    /// <summary>
    /// Releases a task; references to its identity remain unresolved until it is restored.
    /// </summary>
    /// <param name="index">The zero-based item index.</param>
    protected override void RemoveItem(int index) { Detach(this[index]); base.RemoveItem(index); Changed?.Invoke(this, EventArgs.Empty); }

    /// <summary>
    /// Releases all owned tasks.
    /// </summary>
    protected override void ClearItems() { foreach (var task in this) Detach(task); base.ClearItems(); Changed?.Invoke(this, EventArgs.Empty); }

    #endregion

    #region Implementation

    private void Check(GanttTask task) { ModernCompatibilityExtensions.ThrowIfNull(task, nameof(task)); if (task.Owner != null) throw new ArgumentException("Task already has an owner."); if (!task.Milestone && task.End <= task.Start) throw new ArgumentException("End must follow Start."); }

    private void Attach(GanttTask task) { task.Owner = this; task.PropertyChanged += TaskChanged; }

    private void Detach(GanttTask task) { task.Owner = null; task.PropertyChanged -= TaskChanged; }

    private void TaskChanged(object sender, PropertyChangedEventArgs e) => Changed?.Invoke(this, EventArgs.Empty);

    internal void Validate(GanttTask changed, string parent, string[] dependencies) => ValidateGraph(this, changed, parent, dependencies);

    private static void ValidateGraph(IEnumerable<GanttTask> source, GanttTask changed = null, string parent = null, string[] dependencies = null)
    {
        var tasks = source.ToArray();
        var map = new Dictionary<string, GanttTask>(StringComparer.Ordinal);
        foreach (var task in tasks) if (!map.TryAdd(task.Id, task)) throw new ArgumentException("Duplicate task identity: " + task.Id);
        foreach (bool hierarchy in new[] { true, false })
        {
            var done = new HashSet<string>(); var active = new HashSet<string>();
            void Visit(string id)
            {
                if (done.Contains(id) || !map.TryGetValue(id, out var task)) return;
                if (!active.Add(id)) throw new ArgumentException(hierarchy ? "Hierarchy cycle." : "Dependency cycle.");
                var links = hierarchy ? new[] { task == changed ? parent : task.ParentId } : task == changed ? dependencies : task.DependsOn;
                foreach (var link in links) if (!string.IsNullOrEmpty(link)) Visit(link);
                active.Remove(id); done.Add(id);
            }
            foreach (var task in tasks) Visit(task.Id);
        }
    }

    #endregion

}
