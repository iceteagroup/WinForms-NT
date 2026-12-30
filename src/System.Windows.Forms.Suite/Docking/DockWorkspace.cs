// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;

namespace System.Windows.Forms.Suite;

/// <summary>
///  A workspace of panes that the user arranges: tool panes at the edges, tabbed documents in the middle, panes behind
///  buttons at the edges and in windows of their own. The arrangement is saved and loaded as a text.
/// </summary>
/// <remarks>
///  <para>
///   Panes are moved with the mouse (the layout changes only when they are dropped; Escape leaves it as it was), from
///   their menu (right-click, or Alt+Minus), and from code. Keys: Ctrl+Tab goes through the panes in the order of their last
///   use, Ctrl+F4 closes a document, Shift+Escape hides a tool pane, Alt+Shift+arrow moves the splitter beside the
///   active pane.
///  </para>
/// </remarks>
[ToolboxItem(true)]
[ToolboxBitmap(typeof(DockWorkspace), "DockWorkspace.png")]
[DefaultProperty(nameof(Panes))]
[DefaultEvent(nameof(ActivePaneChanged))]
[Description("A workspace with dockable, floating and auto-hiding panes and tabbed documents.")]
public partial class DockWorkspace : ContainerControl
{
    private static readonly object s_activePaneChangedEvent = new();
    private static readonly object s_paneClosingEvent = new();
    private static readonly object s_paneClosedEvent = new();
    private static readonly object s_paneStateChangedEvent = new();
    private static readonly object s_paneRequestedEvent = new();
    private static readonly object s_paneMenuOpeningEvent = new();
    private static readonly object s_layoutChangedEvent = new();

    private readonly DockSurface _surface;
    private readonly DockEdgeStrip[] _strips;
    private readonly DockFlyout _flyout;
    private readonly Control _parking;
    private readonly List<DockFloatingWindow> _windows = [];
    private readonly List<DockPane> _autoHidden = [];
    private readonly List<DockPane> _recent = [];
    private readonly List<(DockPane Pane, DockPaneState Old)> _stateChanges = [];
    private readonly bool _built;
    private DockGroupNode _documents;
    private DockPane? _activePane;
    private DockPane? _focusedBefore;
    private DockPane? _moving;
    private bool _commitAgain;
    private ContextMenuStrip? _menu;
    private DockNavigator? _navigator;
    private string? _emptyText;
    private int _updating;
    private bool _committing;
    private bool _layoutNoted;
    private bool _disposing;

    /// <summary>Creates an empty workspace.</summary>
    public DockWorkspace()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Panes = new DockPaneCollection(this);
        _documents = new DockGroupNode { IsDocuments = true, IsPermanent = true };
        _surface = new DockSurface(this, null) { Root = _documents };
        _strips = [new DockEdgeStrip(this, DockEdge.Left), new DockEdgeStrip(this, DockEdge.Top), new DockEdgeStrip(this, DockEdge.Right), new DockEdgeStrip(this, DockEdge.Bottom)];
        _flyout = new DockFlyout(this) { Visible = false };
        _parking = new Control { Visible = false, TabStop = false };
        Controls.Add(_flyout);
        Controls.Add(_surface);
        Controls.AddRange(_strips);
        Controls.Add(_parking);
        _built = true;
        Commit();
    }

    /// <inheritdoc/>
    protected override Size DefaultSize => new(600, 400);

    /// <summary>All panes, wherever they are.</summary>
    [Category("Docking")]
    [Description("The panes of the workspace, wherever they are.")]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    [MergableProperty(false)]
    public DockPaneCollection Panes { get; }

    /// <summary>The pane the user works in, or worked in last.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public DockPane? ActivePane
    {
        get => _activePane;
        set
        {
            if (value is null)
            {
                SetActive(null);
            }
            else
            {
                Activate(value);
            }
        }
    }

    /// <summary>The document the user works in, or worked in last.</summary>
    [Browsable(false)]
    public DockPane? ActiveDocument => _recent.Find(p => p.Group is { IsDocuments: true }) ?? _documents.Selected;

    /// <summary>The panes that are shown or behind a tab or button, the one used last first.</summary>
    [Browsable(false)]
    public IReadOnlyList<DockPane> RecentPanes => [.. _recent.Where(p => p.State != DockPaneState.Hidden), .. Panes.Where(p => p.State != DockPaneState.Hidden && !_recent.Contains(p))];

    /// <summary>The text in the middle while no document is open.</summary>
    [Category("Appearance")]
    [Description("The text in the middle of the workspace while no document is open.")]
    [Localizable(true)]
    [AllowNull]
    public string EmptyText
    {
        get => _emptyText ?? SuiteText.Get("Dock_Empty");
        set
        {
            _emptyText = value;
            _surface.Invalidate(invalidateChildren: true);
        }
    }

    private bool ShouldSerializeEmptyText() => _emptyText is not null;

    private void ResetEmptyText() => EmptyText = null;

    /// <summary>Whether the user can move panes with the mouse.</summary>
    [Category("Behavior")]
    [Description("Whether the user can move panes with the mouse.")]
    [DefaultValue(true)]
    public bool AllowDragging { get; set; } = true;

    /// <summary>Whether the workspace takes its keys: Ctrl+Tab, Ctrl+F4, Shift+Escape, Alt+Minus, Alt+Shift+arrows.</summary>
    [Category("Behavior")]
    [Description("Whether the workspace takes its keys: Ctrl+Tab, Ctrl+F4, Shift+Escape, Alt+Minus, Alt+Shift+arrows.")]
    [DefaultValue(true)]
    public bool ShortcutsEnabled { get; set; } = true;

    /// <summary>Whether a pane slides out when the mouse rests on its button at the edge (else on a click).</summary>
    [Category("Behavior")]
    [Description("Whether a pane slides out when the mouse rests on its button at the edge.")]
    [DefaultValue(true)]
    public bool OpenOnHover { get; set; } = true;

    /// <summary>Occurs when <see cref="ActivePane"/> has changed.</summary>
    [Category("Docking")]
    [Description("Occurs when another pane has become the active one.")]
    public event EventHandler? ActivePaneChanged
    {
        add => Events.AddHandler(s_activePaneChangedEvent, value);
        remove => Events.RemoveHandler(s_activePaneChangedEvent, value);
    }

    /// <summary>Occurs before a pane is closed; it can be cancelled.</summary>
    [Category("Docking")]
    [Description("Occurs before a pane is closed.")]
    public event EventHandler<DockPaneClosingEventArgs>? PaneClosing
    {
        add => Events.AddHandler(s_paneClosingEvent, value);
        remove => Events.RemoveHandler(s_paneClosingEvent, value);
    }

    /// <summary>Occurs when a pane was closed, before a document is disposed.</summary>
    [Category("Docking")]
    [Description("Occurs when a pane was closed.")]
    public event EventHandler<DockPaneEventArgs>? PaneClosed
    {
        add => Events.AddHandler(s_paneClosedEvent, value);
        remove => Events.RemoveHandler(s_paneClosedEvent, value);
    }

    /// <summary>Occurs when a pane was docked, auto-hidden, floated or hidden.</summary>
    [Category("Docking")]
    [Description("Occurs when a pane was docked, auto-hidden, floated or hidden.")]
    public event EventHandler<DockPaneStateChangedEventArgs>? PaneStateChanged
    {
        add => Events.AddHandler(s_paneStateChangedEvent, value);
        remove => Events.RemoveHandler(s_paneStateChangedEvent, value);
    }

    /// <summary>Occurs when a layout that is being loaded names a pane that does not exist: create it here.</summary>
    [Category("Docking")]
    [Description("Occurs when a layout that is being loaded names a pane that does not exist.")]
    public event EventHandler<DockPaneRequestedEventArgs>? PaneRequested
    {
        add => Events.AddHandler(s_paneRequestedEvent, value);
        remove => Events.RemoveHandler(s_paneRequestedEvent, value);
    }

    /// <summary>Occurs before the menu of a pane opens.</summary>
    [Category("Docking")]
    [Description("Occurs before the menu of a pane opens: change its items here.")]
    public event EventHandler<DockPaneMenuEventArgs>? PaneMenuOpening
    {
        add => Events.AddHandler(s_paneMenuOpeningEvent, value);
        remove => Events.RemoveHandler(s_paneMenuOpeningEvent, value);
    }

    /// <summary>Occurs after the arrangement has changed: a pane moved, a splitter, a tab. Several changes at once raise it once.</summary>
    [Category("Docking")]
    [Description("Occurs after the arrangement of the panes has changed.")]
    public event EventHandler? LayoutChanged
    {
        add => Events.AddHandler(s_layoutChangedEvent, value);
        remove => Events.RemoveHandler(s_layoutChangedEvent, value);
    }

    /// <summary>Raises the <see cref="ActivePaneChanged"/> event.</summary>
    protected virtual void OnActivePaneChanged(EventArgs e) => (Events[s_activePaneChangedEvent] as EventHandler)?.Invoke(this, e);

    /// <summary>Raises the <see cref="PaneClosing"/> event.</summary>
    protected virtual void OnPaneClosing(DockPaneClosingEventArgs e) => (Events[s_paneClosingEvent] as EventHandler<DockPaneClosingEventArgs>)?.Invoke(this, e);

    /// <summary>Raises the <see cref="PaneClosed"/> event.</summary>
    protected virtual void OnPaneClosed(DockPaneEventArgs e) => (Events[s_paneClosedEvent] as EventHandler<DockPaneEventArgs>)?.Invoke(this, e);

    /// <summary>Raises the <see cref="PaneStateChanged"/> event.</summary>
    protected virtual void OnPaneStateChanged(DockPaneStateChangedEventArgs e) => (Events[s_paneStateChangedEvent] as EventHandler<DockPaneStateChangedEventArgs>)?.Invoke(this, e);

    /// <summary>Raises the <see cref="PaneRequested"/> event.</summary>
    protected virtual void OnPaneRequested(DockPaneRequestedEventArgs e) => (Events[s_paneRequestedEvent] as EventHandler<DockPaneRequestedEventArgs>)?.Invoke(this, e);

    /// <summary>Raises the <see cref="PaneMenuOpening"/> event.</summary>
    protected virtual void OnPaneMenuOpening(DockPaneMenuEventArgs e) => (Events[s_paneMenuOpeningEvent] as EventHandler<DockPaneMenuEventArgs>)?.Invoke(this, e);

    /// <summary>Raises the <see cref="LayoutChanged"/> event.</summary>
    protected virtual void OnLayoutChanged(EventArgs e) => (Events[s_layoutChangedEvent] as EventHandler)?.Invoke(this, e);

    // For the tests and the other parts of the control.
    internal DockSurface Surface => _surface;

    internal IReadOnlyList<DockFloatingWindow> FloatingWindows => _windows;

    internal DockFlyout Flyout => _flyout;

    internal IReadOnlyList<DockPane> AutoHiddenPanes => _autoHidden;

    internal DockEdgeStrip Strip(DockEdge edge) => _strips[(int)edge];

    internal ContextMenuStrip? PaneMenu => _menu;

    internal DockNavigator? Navigator => _navigator;

    internal DockDrag? Drag { get; private set; }

    // ------------------------------------------------------------------------------------------------------------
    // Moving panes from code
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>Several changes until the matching <see cref="EndUpdate"/> are laid out once.</summary>
    public void BeginUpdate()
    {
        if (_updating++ == 0 && !_committing)
        {
            _focusedBefore = ActivePane is { ContainsFocus: true } active ? active : null;
        }
    }

    /// <summary>Lays out the changes since <see cref="BeginUpdate"/>.</summary>
    public void EndUpdate()
    {
        if (_updating == 0)
        {
            throw new InvalidOperationException("EndUpdate without BeginUpdate.");
        }

        if (--_updating == 0)
        {
            Commit();
        }
    }

    private void Change(Action change)
    {
        BeginUpdate();
        try
        {
            change();
            _layoutNoted = true;
        }
        finally
        {
            EndUpdate();
        }
    }

    private void Check(DockPane pane)
    {
        ArgumentNullException.ThrowIfNull(pane);
        if (pane.Workspace != this)
        {
            throw new ArgumentException("The pane is not in this workspace: add it to Panes first.", nameof(pane));
        }
    }

    /// <summary>Docks a pane at an edge of the whole workspace.</summary>
    /// <param name="pane">The pane.</param>
    /// <param name="edge">The edge.</param>
    /// <param name="size">Its width or height; 0: <see cref="DockPane.PaneSize"/>.</param>
    public void DockToEdge(DockPane pane, DockEdge edge, int size = 0)
    {
        Check(pane);
        CheckTool(pane);
        Change(() =>
        {
            Detach(pane, keepHome: false);
            DockGroupNode group = new();
            Attach(pane, group);
            InsertAtEdge(group, edge, size > 0 ? size : SizeAt(pane, edge));
            pane.SetEdgeCore(edge);
            NoteState(pane, DockPaneState.Docked);
        });
    }

    /// <summary>Docks a pane beside another one, which can also be in a floating window.</summary>
    /// <param name="pane">The pane to move.</param>
    /// <param name="target">The pane it goes beside.</param>
    /// <param name="edge">On which side.</param>
    /// <param name="size">Its width or height; 0: half of the space, or its <see cref="DockPane.PaneSize"/> beside documents.</param>
    public void DockBeside(DockPane pane, DockPane target, DockEdge edge, int size = 0)
    {
        Check(pane);
        Check(target);
        if (pane == target)
        {
            throw new ArgumentException("A pane cannot go beside itself.", nameof(target));
        }

        DockGroupNode group = GroupForTarget(target);
        if (!group.IsDocuments)
        {
            CheckTool(pane);
        }

        MoveBeside([pane], null, group, edge, size);
    }

    /// <summary>Makes a pane a tab beside another one.</summary>
    /// <param name="pane">The pane to move.</param>
    /// <param name="target">The pane whose group it joins.</param>
    /// <param name="index">Its place among the tabs; -1: the last.</param>
    public void TabWith(DockPane pane, DockPane target, int index = -1)
    {
        Check(pane);
        Check(target);
        if (pane == target)
        {
            return;
        }

        DockGroupNode group = GroupForTarget(target);
        if (!group.IsDocuments)
        {
            CheckTool(pane);
        }

        MoveToTabs([pane], group, index);
    }

    /// <summary>Opens a pane as a tab of the document area. A tool pane can be there too.</summary>
    public void DockAsDocument(DockPane pane)
    {
        Check(pane);
        MoveToTabs([pane], DocumentGroup, -1);
    }

    /// <summary>Moves a pane to a window of its own, where it was last.</summary>
    public void Float(DockPane pane) => Float(pane, Rectangle.Empty);

    /// <summary>Moves a pane to a window of its own.</summary>
    /// <param name="pane">The pane.</param>
    /// <param name="bounds">The bounds of the window on the screen; empty: where it was last, or near the workspace.</param>
    public void Float(DockPane pane, Rectangle bounds)
    {
        Check(pane);
        FloatPanes([pane], bounds);
    }

    /// <summary>Moves a pane behind a button at its edge of the workspace.</summary>
    public void AutoHide(DockPane pane)
    {
        Check(pane);
        if (pane.State != DockPaneState.AutoHidden)
        {
            Change(() => AutoHideCore(pane));
        }
    }

    /// <summary>Docks a pane where it was docked last.</summary>
    public void DockBack(DockPane pane)
    {
        Check(pane);
        if (pane.State != DockPaneState.Docked)
        {
            Change(() => DockBackCore(pane));
        }
    }

    /// <summary>Shows a pane where it was last, if it is hidden, and gives it the focus.</summary>
    public void Activate(DockPane pane)
    {
        Check(pane);
        if (pane.State == DockPaneState.Hidden)
        {
            SetPaneState(pane, pane.StateBeforeHidden == DockPaneState.Hidden ? DockPaneState.Docked : pane.StateBeforeHidden);
        }

        if (pane.State == DockPaneState.AutoHidden)
        {
            OpenFlyout(pane, byHover: false);
        }
        else if (pane.Group is { } group && group.Selected != pane)
        {
            group.Selected = pane;
            group.View?.Sync();
            NoteLayoutChanged();
        }

        SetActive(pane);
        if (_updating > 0)
        {
            _focusedBefore = pane;
            return;
        }

        if (pane.Group?.View?.Surface?.FloatingWindow is { Visible: true } window)
        {
            window.Activate();
        }

        if (IsHandleCreated && pane.Visible)
        {
            pane.FocusContent();
        }
    }

    /// <summary>
    ///  Closes a pane as the user does: <see cref="PaneClosing"/> can cancel it; then it is hidden or disposed
    ///  (<see cref="DockPane.CloseAction"/>). False: it was cancelled.
    /// </summary>
    public bool Close(DockPane pane)
    {
        Check(pane);
        if (pane.State == DockPaneState.Hidden && pane.HidesOnClose)
        {
            return true;
        }

        DockPaneClosingEventArgs closing = new(pane);
        pane.OnClosing(closing);
        if (!closing.Cancel)
        {
            OnPaneClosing(closing);
        }

        if (closing.Cancel)
        {
            return false;
        }

        if (pane.Workspace != this)
        {
            return true;
        }

        // The focus goes to the pane used before it in the same group, else to the last document.
        bool focused = pane.ContainsFocus;
        DockGroupNode? group = pane.Group;
        if (group is not null && group.Selected == pane && _recent.Find(p => p != pane && p.Group == group) is { } neighbor)
        {
            group.Selected = neighbor;
        }

        bool dispose = !pane.HidesOnClose;
        if (dispose)
        {
            Panes.Remove(pane);
        }
        else
        {
            SetPaneState(pane, DockPaneState.Hidden);
        }

        if (ActivePane is null || ActivePane == pane || focused)
        {
            // (The group of a pane that slid out holds nothing else.)
            DockPane? next = (group?.Selected is { } other && other != pane ? other : null) ?? ActiveDocument ?? _recent.Find(p => p.IsShown);
            if (next is not null && focused)
            {
                Activate(next);
            }
            else
            {
                SetActive(next);
            }
        }

        pane.OnClosed(EventArgs.Empty);
        OnPaneClosed(new DockPaneEventArgs(pane));
        if (dispose)
        {
            pane.Dispose();
        }

        return true;
    }

    /// <summary>Closes all documents, except one. False: a handler cancelled one; the ones after it stay open.</summary>
    public bool CloseDocuments(DockPane? except = null)
    {
        foreach (DockPane pane in Panes.Where(p => p != except && p.CanClose && p.State != DockPaneState.Hidden && p.Group is { IsDocuments: true }).ToArray())
        {
            if (pane.Workspace == this && !Close(pane))
            {
                return false;
            }
        }

        return true;
    }

    // ------------------------------------------------------------------------------------------------------------
    // The changes of the tree. Each runs inside Change; Commit then brings the controls in line.
    // ------------------------------------------------------------------------------------------------------------

    private static void CheckTool(DockPane pane)
    {
        if (pane.Kind == DockPaneKind.Document)
        {
            throw new ArgumentException("A document can only be in the document area or in a window of its own.", nameof(pane));
        }
    }

    /// <summary>The group a pane is in, or goes back to.</summary>
    private DockGroupNode GroupForTarget(DockPane target)
    {
        if (target.State is DockPaneState.Hidden or DockPaneState.AutoHidden)
        {
            throw new ArgumentException("The target pane is hidden.", nameof(target));
        }

        return target.Group!;
    }

    /// <summary>The document group that takes new documents: the one used last.</summary>
    private DockGroupNode DocumentGroup
    {
        get
        {
            DockGroupNode? used = _recent.Find(p => p.State == DockPaneState.Docked && p.Group is { IsDocuments: true })?.Group;
            return used ?? _documents;
        }
    }

    private bool IsInWorkspace(DockGroupNode group) => Root(group) == _surface.Root;

    private static DockNode Root(DockNode node)
    {
        while (node.Parent is { } parent)
        {
            node = parent;
        }

        return node;
    }

    private DockFloatingWindow? WindowOf(DockGroupNode group)
    {
        DockNode root = Root(group);
        return _windows.Find(w => w.Surface.Root == root);
    }

    private static int SizeAt(DockPane pane, DockEdge edge) => DockTree.IsSideBySide(edge) ? pane.PaneSize.Width : pane.PaneSize.Height;

    private void InsertAtEdge(DockNode node, DockEdge edge, int size)
    {
        DockNode root = _surface.Root!;
        if (root.Bounds.IsEmpty)
        {
            root.Bounds = _surface.ClientRectangle;
        }

        _surface.Root = DockTree.Insert(root, root, node, edge, size);
    }

    /// <summary>Takes a pane out of where it is. With <paramref name="keepHome"/> its docked place waits for it.</summary>
    private void Detach(DockPane pane, bool keepHome)
    {
        _autoHidden.Remove(pane);
        if (!keepHome)
        {
            ForgetHome(pane);
        }

        if (pane.Group is not { } group)
        {
            return;
        }

        if (group == _flyout.Node)
        {
            _flyout.Close();
            return;
        }

        int index = group.Panes.IndexOf(pane);
        if (IsInWorkspace(group))
        {
            if (!group.IsDocuments && !group.Bounds.IsEmpty)
            {
                DockEdge edge = EdgeOf(group) ?? pane.Edge;
                pane.SetEdgeCore(edge);
                pane.SetPaneSizeCore(DockTree.IsSideBySide(edge) ? new Size(group.Bounds.Width, pane.PaneSize.Height) : new Size(pane.PaneSize.Width, group.Bounds.Height));
            }

            if (keepHome)
            {
                ForgetHome(pane);
                group.Absent.Add(pane);
                pane.HomeGroup = group;
                pane.HomeIndex = index;
            }
        }
        else if (WindowOf(group) is { } window)
        {
            pane.FloatingBounds = window.RestoredBounds;
        }

        group.Panes.RemoveAt(index);
        pane.Group = null;
        if (group.Selected == pane)
        {
            group.Selected = group.Panes.Count == 0 ? null : group.Panes[Math.Min(index, group.Panes.Count - 1)];
        }
    }

    private static void ForgetHome(DockPane pane)
    {
        pane.HomeGroup?.Absent.Remove(pane);
        pane.HomeGroup = null;
    }

    private static void Attach(DockPane pane, DockGroupNode group, int index = -1, bool select = true)
    {
        group.Panes.Insert(index < 0 || index > group.Panes.Count ? group.Panes.Count : index, pane);
        pane.Group = group;
        if (select || group.Selected is null)
        {
            group.Selected = pane;
        }
    }

    /// <summary>The side of the documents a tool group is on, or null when it is none.</summary>
    internal DockEdge? EdgeOf(DockGroupNode group)
    {
        // The split where the way to the documents and the way to the group part.
        for (DockNode node = group; node.Parent is { } parent; node = parent)
        {
            int documents = parent.Children.FindIndex(c => c != node && c.Groups.Any(g => g.IsDocuments));
            if (documents >= 0)
            {
                bool before = parent.Children.IndexOf(node) < documents;
                return parent.SideBySide ? (before ? DockEdge.Left : DockEdge.Right) : before ? DockEdge.Top : DockEdge.Bottom;
            }
        }

        return null;
    }

    private void DockBackCore(DockPane pane)
    {
        if (pane.HomeGroup is { } home && (pane.Kind == DockPaneKind.Tool || home.IsDocuments))
        {
            int index = pane.HomeIndex;
            Detach(pane, keepHome: true);
            ForgetHome(pane);
            Attach(pane, home, index);
        }
        else
        {
            Detach(pane, keepHome: false);
            Place(pane);
        }

        NoteState(pane, DockPaneState.Docked);
    }

    /// <summary>The first place of a pane: by its kind and edge.</summary>
    private void Place(DockPane pane)
    {
        if (pane.Kind == DockPaneKind.Document)
        {
            Attach(pane, DocumentGroup);
            return;
        }

        DockGroupNode? group = _surface.Groups.FirstOrDefault(g => g.StartEdge == pane.Edge && g.Panes.Count > 0);
        if (group is not null)
        {
            Attach(pane, group, select: false);
            return;
        }

        group = new DockGroupNode { StartEdge = pane.Edge };
        Attach(pane, group);
        InsertAtEdge(group, pane.Edge, SizeAt(pane, pane.Edge));
    }

    private void AutoHideCore(DockPane pane)
    {
        Detach(pane, keepHome: true);
        _autoHidden.Add(pane);
        NoteState(pane, DockPaneState.AutoHidden);
    }

    internal void AutoHideGroup(DockGroupNode group) => Change(() =>
    {
        foreach (DockPane pane in group.Panes.Where(p => p.Allows(DockPlaces.AutoHide)).ToArray())
        {
            AutoHideCore(pane);
        }
    });

    /// <summary>The pin of a pane that slid out: the panes that were hidden with it come back too.</summary>
    internal void PinGroup(DockPane pane)
    {
        DockPane[] panes = pane.HomeGroup is { } home ? [.. _autoHidden.Where(p => p != pane && p.HomeGroup == home).OrderBy(p => p.HomeIndex), pane] : [pane];
        Change(() =>
        {
            foreach (DockPane member in panes)
            {
                DockBackCore(member);
            }
        });
        Activate(pane);
    }

    internal void ToggleFloating(DockPane[] panes)
    {
        if (panes.Length == 0)
        {
            return;
        }

        DockPane active = panes.FirstOrDefault(p => p.IsActive) ?? panes[0];
        if (active.State == DockPaneState.Floating)
        {
            Change(() =>
            {
                foreach (DockPane pane in panes)
                {
                    DockBackCore(pane);
                }
            });
        }
        else if (AllowDragging && Array.TrueForAll(panes, p => p.Allows(DockPlaces.Floating)))
        {
            FloatPanes(panes, Rectangle.Empty);
        }

        Activate(active);
    }

    internal void FloatPanes(DockPane[] panes, Rectangle bounds)
    {
        if (panes.Length == 0)
        {
            return;
        }

        bool documents = panes[0].Group is { IsDocuments: true } || Array.Exists(panes, p => p.Kind == DockPaneKind.Document);
        DockPane? selected = Array.Find(panes, p => p.IsShown);
        if (bounds.IsEmpty)
        {
            bounds = DefaultFloatingBounds(panes[0], documents);
        }

        Change(() =>
        {
            DockGroupNode group = new() { IsDocuments = documents };
            foreach (DockPane pane in panes)
            {
                Detach(pane, keepHome: true);
                Attach(pane, group, select: pane == selected);
                NoteState(pane, DockPaneState.Floating);
            }

            AddWindow(group, OnScreen(bounds), maximized: false);
        });
    }

    private DockFloatingWindow AddWindow(DockNode root, Rectangle bounds, bool maximized)
    {
        DockFloatingWindow window = new(this, root, bounds, maximized);
        _windows.Add(window);
        return window;
    }

    private Rectangle DefaultFloatingBounds(DockPane pane, bool documents)
    {
        if (!pane.FloatingBounds.IsEmpty)
        {
            return pane.FloatingBounds;
        }

        Rectangle area = IsHandleCreated ? RectangleToScreen(ClientRectangle) : new Rectangle(100, 100, 600, 400);
        Size size = documents ? new Size(Math.Max(320, area.Width / 2), Math.Max(240, area.Height / 2)) : new Size(Math.Max(220, pane.PaneSize.Width), Math.Max(240, pane.PaneSize.Height));
        int step = 24 * (_windows.Count % 8);
        return new Rectangle(area.X + (area.Width - size.Width) / 2 + step, area.Y + (area.Height - size.Height) / 3 + step, size.Width, size.Height);
    }

    /// <summary>Bounds of a window that the user can reach: monitors go away between two runs.</summary>
    internal static Rectangle OnScreen(Rectangle bounds)
    {
        bounds.Width = Math.Max(120, bounds.Width);
        bounds.Height = Math.Max(80, bounds.Height);
        Rectangle caption = new(bounds.X + 24, bounds.Y, Math.Max(1, bounds.Width - 48), 24);
        foreach (Screen screen in Screen.AllScreens)
        {
            Rectangle seen = Rectangle.Intersect(screen.WorkingArea, caption);
            if (seen.Width >= Math.Min(60, caption.Width) && seen.Height >= 16)
            {
                return bounds;
            }
        }

        Rectangle area = Screen.FromRectangle(bounds).WorkingArea;
        bounds.Width = Math.Min(bounds.Width, area.Width);
        bounds.Height = Math.Min(bounds.Height, area.Height);
        bounds.X = Math.Clamp(bounds.X, area.X, area.Right - bounds.Width);
        bounds.Y = Math.Clamp(bounds.Y, area.Y, area.Bottom - bounds.Height);
        return bounds;
    }

    /// <summary>Panes become tabs of a group.</summary>
    internal void MoveToTabs(DockPane[] panes, DockGroupNode group, int index)
    {
        bool docked = IsInWorkspace(group);
        DockPane selected = Array.Find(panes, p => p.IsShown) ?? panes[0];
        Change(() =>
        {
            foreach (DockPane pane in panes)
            {
                if (pane.Group == group && index > group.Panes.IndexOf(pane))
                {
                    index--;
                }

                Detach(pane, keepHome: !docked);
                Attach(pane, group, index, select: pane == selected);
                index = index < 0 ? -1 : index + 1;
                NoteState(pane, docked ? DockPaneState.Docked : DockPaneState.Floating);
            }
        });
    }

    /// <summary>Panes, or the whole content of a floating window, go beside a group.</summary>
    internal void MoveBeside(DockPane[] panes, DockFloatingWindow? window, DockGroupNode target, DockEdge edge, int size)
    {
        bool docked = IsInWorkspace(target);
        bool tool = !Array.Exists(panes, p => p.Kind == DockPaneKind.Document);
        DockPane? selected = Array.Find(panes, p => p.IsShown);
        Change(() =>
        {
            DockNode node = TakeNode(panes, window, asDocuments: target.IsDocuments && !tool, keepHome: !docked, selected);
            if (size <= 0)
            {
                size = SizeAt(panes[0], edge);
            }

            DockSurface surface = docked ? _surface : WindowOf(target)!.Surface;
            surface.Root = DockTree.Insert(surface.Root!, target, node, edge, size);
            foreach (DockPane pane in panes)
            {
                NoteState(pane, docked ? DockPaneState.Docked : DockPaneState.Floating);
            }
        });
    }

    /// <summary>Panes, or the whole content of a floating window, go to an edge of the workspace.</summary>
    internal void MoveToEdge(DockPane[] panes, DockFloatingWindow? window, DockEdge edge)
    {
        DockPane? selected = Array.Find(panes, p => p.IsShown);
        Change(() =>
        {
            DockNode node = TakeNode(panes, window, asDocuments: false, keepHome: false, selected);
            InsertAtEdge(node, edge, SizeAt(panes[0], edge));
            foreach (DockPane pane in panes)
            {
                pane.SetEdgeCore(edge);
                NoteState(pane, DockPaneState.Docked);
            }
        });
    }

    private DockNode TakeNode(DockPane[] panes, DockFloatingWindow? window, bool asDocuments, bool keepHome, DockPane? selected)
    {
        if (window is not null && window.Surface.Root is DockSplitNode root)
        {
            foreach (DockPane pane in panes)
            {
                ForgetHome(pane);
            }

            // Its groups get new views on the other surface.
            foreach (DockGroupNode moved in root.Groups)
            {
                ReleaseView(moved);
            }

            window.Surface.Root = null;
            return root;
        }

        DockGroupNode group = new() { IsDocuments = asDocuments };
        foreach (DockPane pane in panes)
        {
            Detach(pane, keepHome);
            Attach(pane, group, select: pane == selected);
        }

        return group;
    }

    /// <summary>What the setter of <see cref="DockPane.State"/> does.</summary>
    internal void SetPaneState(DockPane pane, DockPaneState state)
    {
        switch (state)
        {
            case DockPaneState.Docked:
                DockBack(pane);
                break;
            case DockPaneState.Floating:
                Float(pane);
                break;
            case DockPaneState.AutoHidden:
                AutoHide(pane);
                break;
            default:
                if (pane.State != DockPaneState.Hidden)
                {
                    Change(() =>
                    {
                        pane.StateBeforeHidden = pane.State;
                        Detach(pane, keepHome: true);
                        NoteState(pane, DockPaneState.Hidden);
                    });
                }

                break;
        }
    }

    private void NoteState(DockPane pane, DockPaneState state)
    {
        DockPaneState old = pane.State;
        if (pane.SetStateCore(state) && !_stateChanges.Exists(c => c.Pane == pane))
        {
            _stateChanges.Add((pane, old));
        }
    }

    internal void NoteLayoutChanged()
    {
        _layoutNoted = true;
        if (_updating == 0 && !_committing)
        {
            RaiseChanges();
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Panes that come, go and change
    // ------------------------------------------------------------------------------------------------------------

    internal void OnPaneAdded(DockPane pane)
    {
        pane.Workspace = this;
        Change(() =>
        {
            switch (pane.State)
            {
                case DockPaneState.AutoHidden:
                    _autoHidden.Add(pane);
                    break;
                case DockPaneState.Floating:
                    DockGroupNode group = new() { IsDocuments = pane.Kind == DockPaneKind.Document };
                    Rectangle bounds = OnScreen(DefaultFloatingBounds(pane, group.IsDocuments));
                    Attach(pane, group);
                    AddWindow(group, bounds, maximized: false);
                    break;
                case DockPaneState.Docked:
                    Place(pane);
                    break;
                default:
                    pane.StateBeforeHidden = DockPaneState.Docked;
                    break;
            }
        });
    }

    internal void OnPaneRemoved(DockPane pane)
    {
        if (_disposing)
        {
            pane.Workspace = null;
            return;
        }

        Change(() =>
        {
            Detach(pane, keepHome: false);
            _recent.Remove(pane);
            _stateChanges.RemoveAll(c => c.Pane == pane);
            if (_focusedBefore == pane)
            {
                _focusedBefore = null;
            }

            pane.Workspace = null;
            pane.Parent = null;
            pane.Visible = true;
        });
        if (ActivePane == pane)
        {
            SetActive(null);
        }
    }

    internal void OnPaneDisposed(DockPane pane)
    {
        if (!_disposing)
        {
            Panes.Remove(pane);
        }
    }

    internal void OnPaneKindChanged(DockPane pane)
    {
        // A document cannot stay among the tool panes.
        if (pane.Kind == DockPaneKind.Document && pane.Group is { IsDocuments: false } or null)
        {
            Change(() =>
            {
                ForgetHome(pane);
                if (pane.State != DockPaneState.Hidden)
                {
                    Detach(pane, keepHome: false);
                    Place(pane);
                    NoteState(pane, DockPaneState.Docked);
                }
            });
        }
    }

    internal void OnPaneEdgeChanged(DockPane pane)
    {
        if (pane.State == DockPaneState.AutoHidden)
        {
            Change(CloseFlyout);
        }
        else if (pane is { State: DockPaneState.Docked, Kind: DockPaneKind.Tool, Group.IsDocuments: false })
        {
            Change(() =>
            {
                DockEdge edge = pane.Edge;
                Detach(pane, keepHome: false);
                pane.SetEdgeCore(edge);
                Place(pane);
            });
        }
        else
        {
            Change(() => ForgetHome(pane));
        }
    }

    /// <summary>The application gave a pane another size: the place it is docked in, at a side of the documents, takes it.</summary>
    internal void OnPaneSizeChanged(DockPane pane)
    {
        if (pane.Group is not { IsDocuments: false } group)
        {
            return;
        }

        if (group == _flyout.Node)
        {
            _flyout.PlaceAgain();
            return;
        }

        if (!IsInWorkspace(group) || EdgeOf(group) is not { } edge)
        {
            return;
        }

        bool sideBySide = DockTree.IsSideBySide(edge);
        for (DockNode node = group; node.Parent is { } parent; node = parent)
        {
            if (parent.SideBySide == sideBySide && parent.Fills && !node.Fills)
            {
                node.Length = SizeAt(pane, edge);
                Commit();
                NoteLayoutChanged();
                return;
            }
        }
    }

    internal void OnPaneAppearanceChanged(DockPane pane)
    {
        pane.Group?.View?.InvalidateTabs();
        if (pane.State == DockPaneState.AutoHidden)
        {
            Strip(pane.Edge).Invalidate();
        }

        if (pane.Group is { } group && WindowOf(group) is { } window)
        {
            window.UpdateTitle();
        }
    }

    /// <summary>The focus went into a pane.</summary>
    internal void NoteActive(DockPane pane)
    {
        if (!_committing && _updating == 0)
        {
            SetActive(pane);
        }
    }

    private void SetActive(DockPane? pane)
    {
        if (_disposing)
        {
            return;
        }

        if (pane is not null && (_recent.Count == 0 || _recent[0] != pane))
        {
            _recent.Remove(pane);
            _recent.Insert(0, pane);
        }

        if (ActivePane == pane)
        {
            return;
        }

        DockPane? old = ActivePane;
        _activePane = pane;
        old?.Group?.View?.Invalidate();
        pane?.Group?.View?.Invalidate();
        if (pane?.Group is { } group && WindowOf(group) is { } window)
        {
            window.UpdateTitle();
        }

        if (_flyout.Pane is { } open && open != pane)
        {
            CloseFlyout();
        }

        OnActivePaneChanged(EventArgs.Empty);
    }

    // ------------------------------------------------------------------------------------------------------------
    // From the tree to the controls
    // ------------------------------------------------------------------------------------------------------------

    private void Commit()
    {
        if (!_built || _updating > 0 || _disposing)
        {
            return;
        }

        if (_committing)
        {
            // Moving a control moves the focus, and code that hears of it can move panes: that comes after this.
            _commitAgain = true;
            return;
        }

        // The places a drag shows are not there any more when the application moves or closes a pane meanwhile.
        Drag?.Cancel();
        _committing = true;
        _commitAgain = false;
        try
        {
            // The document area stays when its last document goes, in the group that still has some.
            if (_documents.Panes.Count == 0 && _surface.Groups.FirstOrDefault(g => g.IsDocuments && g.Panes.Count > 0) is { } used)
            {
                _documents.IsPermanent = false;
                _documents = used;
                used.IsPermanent = true;
            }

            List<DockGroupNode> gone = [];
            _surface.Root = DockTree.Prune(_surface.Root!, gone.Add);
            foreach (DockFloatingWindow window in _windows)
            {
                window.Surface.Root = window.Surface.Root is { } root ? DockTree.Prune(root, gone.Add) : null;
            }

            SyncViews(_surface);
            foreach (DockFloatingWindow window in _windows)
            {
                SyncViews(window.Surface);
            }

            foreach (DockPane pane in Panes)
            {
                if (pane.Group is null)
                {
                    Park(pane);
                }
            }

            foreach (DockGroupNode group in gone)
            {
                ReleaseView(group);
            }

            foreach (DockFloatingWindow window in _windows.FindAll(w => w.Surface.Root is null))
            {
                _windows.Remove(window);
                window.Discard();
            }

            foreach (DockEdgeStrip strip in _strips)
            {
                strip.Sync();
            }

            PerformLayout();
            _surface.Arrange();
            foreach (DockFloatingWindow window in _windows)
            {
                window.Sync();
            }

            ShowWindows();
        }
        finally
        {
            _committing = false;
        }

        if (_commitAgain)
        {
            Commit();
            return;
        }

        if (_focusedBefore is { } focused)
        {
            _focusedBefore = null;
            if (focused.Workspace == this && focused.IsShown && !focused.ContainsFocus)
            {
                Activate(focused);
            }
        }

        RaiseChanges();
    }

    private void RaiseChanges()
    {
        (DockPane Pane, DockPaneState Old)[] changes = [.. _stateChanges];
        _stateChanges.Clear();
        foreach ((DockPane pane, DockPaneState old) in changes)
        {
            if (pane.State != old && pane.Workspace == this)
            {
                pane.OnStateChanged(EventArgs.Empty);
                OnPaneStateChanged(new DockPaneStateChangedEventArgs(pane, old));
            }
        }

        if (_layoutNoted)
        {
            _layoutNoted = false;
            OnLayoutChanged(EventArgs.Empty);
        }
    }

    private void SyncViews(DockSurface surface)
    {
        foreach (DockGroupNode group in surface.Groups)
        {
            if (!group.IsShown)
            {
                continue;
            }

            if (group.View is null)
            {
                // At its size before the panes come in, so that they are laid out once.
                group.View = new DockGroupView(this, group) { Bounds = group.Bounds };
                surface.Controls.Add(group.View);
            }
            else
            {
                group.View.Visible = true;
            }

            group.View.Sync();
        }

        foreach (DockGroupNode group in surface.Groups)
        {
            if (!group.IsShown)
            {
                ReleaseView(group);
            }
        }
    }

    private static void ReleaseView(DockGroupNode group)
    {
        if (group.View is not { } view)
        {
            return;
        }

        // Panes that move on to another view are not disposed with this one.
        group.View = null;
        for (int i = view.Controls.Count - 1; i >= 0; i--)
        {
            view.Controls[i].Visible = false;
            view.Controls.RemoveAt(i);
        }

        view.Parent = null;
        view.Dispose();
    }

    /// <summary>The floating windows are shown while the workspace is.</summary>
    private void ShowWindows()
    {
        Form? host = FindForm();
        bool shown = !DesignMode && IsHandleCreated && Visible && host is { Visible: true };
        foreach (DockFloatingWindow window in _windows.ToArray())
        {
            window.ShowFor(shown ? host : null);
        }
    }

    /// <inheritdoc/>
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        BeginInvoke(ShowWindowsLater);
    }

    private void ShowWindowsLater()
    {
        if (!IsDisposed)
        {
            ShowWindows();
        }
    }

    /// <inheritdoc/>
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (_built && !_disposing && IsHandleCreated)
        {
            if (!Visible)
            {
                Drag?.Cancel();
                CloseFlyout();
            }

            ShowWindows();
        }
    }

    /// <inheritdoc/>
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (!_built)
        {
            return;
        }

        int Extent(DockEdge edge) => Strip(edge).HasButtons ? Strip(edge).Thickness : 0;
        int left = Extent(DockEdge.Left), top = Extent(DockEdge.Top), right = Extent(DockEdge.Right), bottom = Extent(DockEdge.Bottom);
        Rectangle area = new(left, top, Math.Max(0, ClientSize.Width - left - right), Math.Max(0, ClientSize.Height - top - bottom));
        Strip(DockEdge.Left).Bounds = new Rectangle(0, top, left, area.Height);
        Strip(DockEdge.Right).Bounds = new Rectangle(area.Right, top, right, area.Height);
        Strip(DockEdge.Top).Bounds = new Rectangle(0, 0, ClientSize.Width, top);
        Strip(DockEdge.Bottom).Bounds = new Rectangle(0, area.Bottom, ClientSize.Width, bottom);
        _surface.Bounds = area;
        _flyout.Place(area);
    }

    /// <inheritdoc/>
    protected override void OnPaintBackground(PaintEventArgs e)
        => e.Graphics.FillRectangle(NTThemeBrushes.Brush(DockColors.Back), ClientRectangle);

    /// <inheritdoc/>
    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        foreach (DockFloatingWindow window in _windows)
        {
            window.Font = Font;
        }
    }

    /// <inheritdoc/>
    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        foreach (DockFloatingWindow window in _windows)
        {
            window.RightToLeft = RightToLeft;
        }
    }

    /// <inheritdoc/>
    protected override void OnBindingContextChanged(EventArgs e)
    {
        base.OnBindingContextChanged(e);
        foreach (DockFloatingWindow window in _windows)
        {
            window.BindingContext = BindingContext;
        }
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposing)
        {
            _disposing = true;
            Drag?.Cancel();

            // Before its pane goes: closing it while the pane is on its way out would put the pane back.
            _flyout.Close();
            _flyout.StopTimer();
            _menu?.Dispose();
            foreach (DockFloatingWindow window in _windows.ToArray())
            {
                window.Discard();
            }

            _windows.Clear();
            foreach (DockPane pane in Panes.ToArray())
            {
                pane.Dispose();
            }

            _recent.Clear();
        }

        base.Dispose(disposing);
    }

    /// <inheritdoc/>
    protected override ControlCollection CreateControlsInstance() => new WorkspaceControlCollection(this);

    /// <summary>A pane added to <see cref="Control.Controls"/> goes to <see cref="Panes"/>, as the designer and old habits do.</summary>
    private sealed class WorkspaceControlCollection(DockWorkspace owner) : ControlCollection(owner)
    {
        public override void Add(Control? value)
        {
            if (value is DockPane pane)
            {
                owner.Panes.Add(pane);
                return;
            }

            if (value is not (null or DockSurface or DockEdgeStrip or DockFlyout or DockOverlay or DockNavigator) && owner._built)
            {
                throw new ArgumentException("Only a DockPane can be added to a DockWorkspace: put the control into a pane.", nameof(value));
            }

            base.Add(value);
        }
    }

    /// <summary>Not for the designer: the panes are in <see cref="Panes"/>.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new ControlCollection Controls => base.Controls;
}
