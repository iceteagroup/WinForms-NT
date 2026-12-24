// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// Displays an interactive hierarchy of people, departments, or assets.
/// </summary>
/// <remarks>
/// Multiple roots form a forest. Unknown parent identities are displayed as roots until the parent
/// is added. Root depth is zero. Branch visibility is separate from node ownership.
/// Dragging proposes a move only on drop; the server raises NodeMoving and then NodeMoved if accepted.
/// </remarks>
/// <example>
/// <code>
/// <![CDATA[
///	var chart = new OrgChart { Dock = DockStyle.Fill, AllowDragReparent = true, CollapseBelow = 2 };
///	chart.Nodes.Add(new OrgNode { Id = "operations", Text = "Nadia", SubText = "VP Operations" });
///	chart.Nodes.Add(new OrgNode { Id = "support", ParentId = "operations", Text = "Leila" });
///	chart.NodeMoving += (sender, e) => e.Cancel = e.Node.Id == "operations";
///	Controls.Add(chart);
/// ]]>
/// </code>
/// </example>
[DefaultProperty(nameof(Nodes)), DefaultEvent(nameof(NodeClick))]
[Description("Displays an interactive organization hierarchy.")]
[Category("Modern")]
[ToolboxItem(true)]
public partial class OrgChart : Control
{

    #region Constructors

    /// <summary>
    /// Creates an empty, top-down hierarchy with all branches initially expanded.
    /// </summary>
    public OrgChart()
    {
        Nodes = new OrgNodeCollection();
        Nodes.Changed += NodesChanged;
        InitializeNT();
    }

    #endregion

    #region Events

    private static readonly object s_expandChangedEvent = new();
    private static readonly object s_nodeClickEvent = new();
    private static readonly object s_nodeDoubleClickEvent = new();
    private static readonly object s_nodeMovedEvent = new();
    private static readonly object s_nodeMovingEvent = new();

    /// <summary>
    /// Occurs when a node is activated with the pointer or keyboard.
    /// </summary>
    [Category("Action"), Description("Occurs when a node is activated.")]
    public event EventHandler<OrgNodeEventArgs> NodeClick
    {
        add => Events.AddHandler(s_nodeClickEvent, value);
        remove => Events.RemoveHandler(s_nodeClickEvent, value);
    }

    /// <summary>
    /// Raises NodeClick for subscribers and derived controls.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnNodeClick(OrgNodeEventArgs e) => ((EventHandler<OrgNodeEventArgs>)Events[s_nodeClickEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs when a node is double-clicked.
    /// </summary>
    [Category("Action"), Description("Occurs when a node is double-clicked.")]
    public event EventHandler<OrgNodeEventArgs> NodeDoubleClick
    {
        add => Events.AddHandler(s_nodeDoubleClickEvent, value);
        remove => Events.RemoveHandler(s_nodeDoubleClickEvent, value);
    }

    /// <summary>
    /// Raises NodeDoubleClick for subscribers and derived controls.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnNodeDoubleClick(OrgNodeEventArgs e) => ((EventHandler<OrgNodeEventArgs>)Events[s_nodeDoubleClickEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs before a valid proposed reparent operation; set Cancel to reject it.
    /// </summary>
    [Category("Action"), Description("Occurs before reparenting; set Cancel to reject the proposal.")]
    public event EventHandler<OrgNodeMoveEventArgs> NodeMoving
    {
        add => Events.AddHandler(s_nodeMovingEvent, value);
        remove => Events.RemoveHandler(s_nodeMovingEvent, value);
    }

    /// <summary>
    /// Raises NodeMoving for subscribers and derived controls.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnNodeMoving(OrgNodeMoveEventArgs e) => ((EventHandler<OrgNodeMoveEventArgs>)Events[s_nodeMovingEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs after a reparent operation has been committed.
    /// </summary>
    [Category("Action"), Description("Occurs after the parent change is committed.")]
    public event EventHandler<OrgNodeMoveEventArgs> NodeMoved
    {
        add => Events.AddHandler(s_nodeMovedEvent, value);
        remove => Events.RemoveHandler(s_nodeMovedEvent, value);
    }

    /// <summary>
    /// Raises NodeMoved for subscribers and derived controls.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnNodeMoved(OrgNodeMoveEventArgs e) => ((EventHandler<OrgNodeMoveEventArgs>)Events[s_nodeMovedEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs after a branch is expanded or collapsed through SetExpanded or the client.
    /// </summary>
    [Category("Action"), Description("Occurs after a branch expansion state changes.")]
    public event EventHandler<OrgNodeExpandEventArgs> ExpandChanged
    {
        add => Events.AddHandler(s_expandChangedEvent, value);
        remove => Events.RemoveHandler(s_expandChangedEvent, value);
    }

    /// <summary>
    /// Raises ExpandChanged for subscribers and derived controls.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnExpandChanged(OrgNodeExpandEventArgs e) => ((EventHandler<OrgNodeExpandEventArgs>)Events[s_expandChangedEvent])?.Invoke(this, e);

    #endregion

    #region Properties

    /// <summary>
    /// Gets the owned nodes in sibling and root display order.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    [Category("Data"), Description("The owned hierarchy nodes in display order.")]
    [Design.DesignerActionList]
    public OrgNodeCollection Nodes { get; }

    /// <summary>
    /// Gets or sets the hierarchy direction, without hiding the inherited Layout event.
    /// </summary>
    [DefaultValue(OrgChartLayout.TopDown), Category("Appearance"), Description("The direction of hierarchy levels.")]
    public OrgChartLayout ChartLayout
    {
        get => chartLayout;
        set
        {
            if (!value.IsDefined()) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(OrgChartLayout));
            if (chartLayout == value) return;
            chartLayout = value; InvalidateLayout();
        }
    }

    /// <summary>
    /// Gets or sets the depth whose branches initially collapse; -1 expands all levels and roots have depth zero.
    /// </summary>
    /// <remarks>
    /// Zero shows only roots. One shows roots and their children. Explicit SetExpanded calls override
    /// this default. Changing this property clears all overrides and applies the new default.
    /// </remarks>
    /// <example>
    /// <code>
    /// <![CDATA[
    ///	chart.CollapseBelow = 1;
    ///	chart.SetExpanded(chart.Nodes[1], true); // Open a branch at the collapsed level.
    /// ]]>
    /// </code>
    /// </example>
    [DefaultValue(-1), Category("Behavior"), Description("The initial collapse depth; -1 expands all levels, roots have depth zero.")]
    public int CollapseBelow
    {
        get => collapseBelow;
        set
        {
            if (value < -1) throw new ArgumentOutOfRangeException(nameof(value));
            if (collapseBelow == value) return;
            collapseBelow = value; expansion.Clear(); InvalidateNodes();
        }
    }

    /// <summary>
    /// Gets or sets the concrete UserControl type used as node content, or null for the standard presentation.
    /// </summary>
    /// <remarks>
    /// The type needs a public parameterless constructor. OrgChart owns and disposes instances when
    /// their nodes become hidden or removed, or the template type changes. Tag receives the OrgNode;
    /// implement IOrgNodeTemplate to receive node updates. Template Size determines node geometry.
    /// </remarks>
    /// <example>
    /// <code>
    /// <![CDATA[
    ///	chart.NodeTemplate = typeof(EmployeeNodeControl); // UserControl implementing IOrgNodeTemplate.
    /// ]]>
    /// </code>
    /// </example>
    [DefaultValue(null), Category("Appearance"), Description("The UserControl type used for custom node content.")]
    public Type NodeTemplate
    {
        get => nodeTemplate;
        set
        {
            if (value != null && (!typeof(UserControl).IsAssignableFrom(value) || value.IsAbstract || value.ContainsGenericParameters || value.GetConstructor(Type.EmptyTypes) == null))
                throw new ArgumentException("NodeTemplate must be a concrete UserControl with a public parameterless constructor.", nameof(value));
            if (nodeTemplate == value) return;
            nodeTemplate = value; DisposeTemplates(); InvalidateNodes();
        }
    }

    /// <summary>
    /// Gets or sets whether the user may drag a node onto a new parent; defaults to false.
    /// </summary>
    [DefaultValue(false), Category("Behavior"), Description("Whether dragging may propose a new parent.")]
    public bool AllowDragReparent
    {
        get => allowDragReparent;
        set { if (allowDragReparent == value) return; allowDragReparent = value; InvalidateLayout(); }
    }

    /// <summary>
    /// Gets or sets the localized override for the "{0} report" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// {0} is the direct report count. Used for the CLDR one category of the current UI culture. Literal braces can be written as <c>{{</c> and <c>}}</c>.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “{0} report”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string ReportText
    {
        get => reportText;
        set
        {
            if (reportText == value) return;
            reportText = value;
            InvalidateLayout();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "{0} reports" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// {0} is the direct report count. Used for the CLDR other category of the current UI culture. Literal braces can be written as <c>{{</c> and <c>}}</c>.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “{0} reports”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string ReportsText
    {
        get => reportsText;
        set
        {
            if (reportsText == value) return;
            reportsText = value;
            InvalidateLayout();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "Collapse branch" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Collapse branch”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string CollapseBranchText
    {
        get => collapseBranchText;
        set
        {
            if (collapseBranchText == value) return;
            collapseBranchText = value;
            InvalidateLayout();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "Expand branch" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Expand branch”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string ExpandBranchText
    {
        get => expandBranchText;
        set
        {
            if (expandBranchText == value) return;
            expandBranchText = value;
            InvalidateLayout();
        }
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the effective expansion state, including CollapseBelow and explicit branch overrides.
    /// </summary>
    /// <param name="node">An owned node.</param>
    /// <returns>Whether children are shown when this node is visible.</returns>
    public bool IsExpanded(OrgNode node)
    {
        RequireOwned(node);
        return expansion.TryGetValue(node, out var expanded) ? expanded : CollapseBelow < 0 || Depth(node) < CollapseBelow;
    }

    /// <summary>
    /// Expands or collapses a branch and raises ExpandChanged when the effective state changes.
    /// </summary>
    /// <param name="node">An owned node.</param>
    /// <param name="expanded">Whether to show its children.</param>
    public void SetExpanded(OrgNode node, bool expanded)
    {
        bool old = IsExpanded(node);
        expansion[node] = expanded;
        if (old == expanded) return;
        InvalidateNodes(); OnExpandChanged(new OrgNodeExpandEventArgs(node, expanded));
    }

    /// <summary>
    /// Proposes a reparent operation through the same cancelable server events as a drop.
    /// </summary>
    /// <remarks>
    /// Parent may be null to promote a node to a root. Programmatic moves do not require
    /// AllowDragReparent or an enabled control. Self-parenting and cycles return false.
    /// Reentrant moves and hierarchy mutations during NodeMoving invalidate the original proposal.
    /// </remarks>
    /// <param name="node">An owned node to move.</param>
    /// <param name="parent">An owned new parent, or null for a root.</param>
    /// <returns>True only when the move commits.</returns>
    /// <example>
    /// <code>
    /// <![CDATA[
    ///	chart.MoveNode(chart.Nodes[1], chart.Nodes[0]);
    ///	chart.MoveNode(chart.Nodes[1], null); // Promote to a root.
    /// ]]>
    /// </code>
    /// </example>
    public bool MoveNode(OrgNode node, OrgNode parent)
    {
        RequireOwned(node); if (parent != null) RequireOwned(parent);
        if (moving || ReferenceEquals(node, parent) || node.ParentId == (parent?.Id ?? "")) return false;
        try { Nodes.ValidateParent(node, parent?.Id ?? ""); } catch (ArgumentException) { return false; }
        var args = new OrgNodeMoveEventArgs(node, ParentOf(node), parent);
        int before = revision;
        moving = true;
        try
        {
            OnNodeMoving(args);
            if (args.Cancel || before != revision || node.Owner != Nodes || (parent != null && parent.Owner != Nodes) ||
                (webMove && (!Enabled || !AllowDragReparent || IsDisposed))) return false;
            node.ParentId = parent?.Id ?? "";
            OnNodeMoved(args); return true;
        }
        finally { moving = false; }
    }

    /// <summary>
    /// Releases subscriptions and all chart-owned templates; borrowed images and Tag remain caller-owned.
    /// </summary>
    /// <param name="disposing">Whether managed resources should be released.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing) { Nodes.Changed -= NodesChanged; Nodes.Release(); DisposeTemplates(); DisposeNT(); }
        base.Dispose(disposing);
    }

    #endregion

    #region Implementation

    private string reportText;
    private string reportsText;
    private string collapseBranchText;
    private string expandBranchText;

    private OrgChartLayout chartLayout;
    private int collapseBelow = -1, revision;
    private bool allowDragReparent, moving, buildingTemplates, webMove;
    private Type nodeTemplate;
    private readonly Dictionary<OrgNode, bool> expansion = new Dictionary<OrgNode, bool>();
    private readonly Dictionary<OrgNode, UserControl> templates = new Dictionary<OrgNode, UserControl>();

    private void RequireOwned(OrgNode node)
    {
        if (node == null || node.Owner != Nodes) throw new ArgumentException("Node must belong to this chart.", nameof(node));
    }

    private OrgNode ParentOf(OrgNode node) => Nodes.FirstOrDefault(n => n.Id == node.ParentId);

    private int Depth(OrgNode node)
    {
        int depth = 0;
        while ((node = ParentOf(node)) != null) depth++;
        return depth;
    }

    private bool IsVisible(OrgNode node)
    {
        while ((node = ParentOf(node)) != null) if (!IsExpanded(node)) return false;
        return true;
    }

    private void NodesChanged(object sender, EventArgs e) => InvalidateNodes();

    private void InvalidateNodes()
    {
        unchecked { revision++; }
        foreach (var node in expansion.Keys.Where(n => n.Owner != Nodes).ToArray()) expansion.Remove(node);
        ReconcileTemplates(); InvalidateLayout();
    }

    private void DisposeTemplates()
    {
        foreach (var control in templates.Values) { Controls.Remove(control); control.Dispose(); }
        templates.Clear();
    }

    private void ReconcileTemplates()
    {
        if (buildingTemplates || IsDisposed) return;
        buildingTemplates = true;
        try
        {
            var visible = NodeTemplate == null ? new HashSet<OrgNode>() : new HashSet<OrgNode>(Nodes.Where(IsVisible));
            foreach (var node in templates.Keys.Where(n => !visible.Contains(n)).ToArray())
            {
                var control = templates[node]; templates.Remove(node); Controls.Remove(control); control.Dispose();
            }
            foreach (var node in visible)
            {
                if (!templates.TryGetValue(node, out var control))
                {
                    control = (UserControl)Activator.CreateInstance(NodeTemplate);
                    try { control.Tag = node; if (control is IOrgNodeTemplate template) template.Node = node; Controls.Add(control); templates.Add(node, control); }
                    catch { control.Dispose(); throw; }
                }
                else if (control is IOrgNodeTemplate template) template.Node = node;
            }
        }
        finally { buildingTemplates = false; }
    }

    #endregion

}
