// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.Platform;

/// <summary>
///  The accessibility tree of one top-level window (a form, a dropdown, a menu): immutable snapshots of its
///  <see cref="AccessibleObject"/> tree, built on the UI thread while the tree is active, and the actions an assistive
///  technology performs on it. Created by WinForms-NT for each window whose platform has an
///  <see cref="IPlatformWindow.Accessibility"/> bridge. See <see cref="IPlatformAccessibility"/>.
/// </summary>
public sealed partial class PlatformAccessibilityTree
{
    private static int s_nextId;

    private readonly NTTopLevelWindow _window;
    private readonly IPlatformAccessibility _bridge;
    private readonly ManualResetEventSlim _firstSnapshot = new(false);
    private readonly List<PlatformAccessibilityEvent> _pending = [];
    private volatile Snapshot? _snapshot;
    private Dictionary<AccessibleObject, int> _ids = new(ReferenceEqualityComparer.Instance);
    private volatile bool _active;
    private bool _dirty;
    private bool _focusDirty;
    private bool _refreshPosted;
    private long _lastBuild;
    private NTTimer? _timer;
    private bool _building;

    /// <summary>The most nodes a snapshot holds (the rest of a very large tree is left out).</summary>
    public static int MaxNodes { get; set; } = 5000;

    /// <summary>The shortest time between two snapshots built after painting (a focus change or an action is immediate).</summary>
    public static TimeSpan MinimumInterval { get; set; } = TimeSpan.FromMilliseconds(100);

    /// <summary>How long a call from another thread waits for the UI thread (<see cref="Perform"/>, <see cref="Invoke{T}"/>).</summary>
    public static TimeSpan UIThreadTimeout { get; set; } = TimeSpan.FromSeconds(3);

    internal PlatformAccessibilityTree(NTTopLevelWindow window, IPlatformAccessibility bridge)
    {
        _window = window;
        _bridge = bridge;
    }

    private sealed class Snapshot(PlatformAccessibleNode root, Dictionary<int, PlatformAccessibleNode> byId, PlatformAccessibleNode? focused)
    {
        public PlatformAccessibleNode Root { get; } = root;

        public Dictionary<int, PlatformAccessibleNode> ById { get; } = byId;

        public PlatformAccessibleNode? Focused { get; } = focused;
    }

    /// <summary>The platform window.</summary>
    public IPlatformWindow Window => _window.Window;

    /// <summary>The bridge of the platform window.</summary>
    public IPlatformAccessibility Bridge => _bridge;

    /// <summary>Whether snapshots are built (<see cref="Activate"/> was called).</summary>
    public bool IsActive => _active;

    /// <summary>Whether the window is the active window (it has the keyboard focus).</summary>
    public bool IsWindowActive => _window.IsActive;

    /// <summary>The root of the latest snapshot (the top-level control), or <see langword="null"/> before the first one.</summary>
    public PlatformAccessibleNode? Root => _snapshot?.Root;

    /// <summary>The element with the keyboard focus in the latest snapshot (only while the window is active).</summary>
    public PlatformAccessibleNode? Focused => _snapshot?.Focused;

    /// <summary>The number of nodes of the latest snapshot.</summary>
    public int Count => _snapshot?.ById.Count ?? 0;

    /// <summary>All the nodes of the latest snapshot, in no particular order.</summary>
    public IEnumerable<PlatformAccessibleNode> Nodes => _snapshot?.ById.Values ?? (IEnumerable<PlatformAccessibleNode>)[];

    /// <summary>The node <paramref name="id"/> of the latest snapshot, or <see langword="null"/> when it is gone.</summary>
    public PlatformAccessibleNode? Find(int id)
        => _snapshot is { } snapshot && snapshot.ById.TryGetValue(id, out PlatformAccessibleNode? node) ? node : null;

    /// <summary>The deepest visible node at <paramref name="location"/> (window logical units), or <see langword="null"/>.</summary>
    public PlatformAccessibleNode? HitTest(Point location)
    {
        PlatformAccessibleNode? node = Root;
        if (node is null || !node.Bounds.Contains(location))
        {
            return null;
        }

        while (true)
        {
            PlatformAccessibleNode? hit = null;
            foreach (PlatformAccessibleNode child in node.Children)
            {
                if (!child.IsOffscreen && child.VisibleBounds.Contains(location))
                {
                    hit = child;
                    break;
                }
            }

            if (hit is null)
            {
                return node;
            }

            node = hit;
        }
    }

    /// <summary>Converts window logical units to device pixels of the surface (outward rounded).</summary>
    public static Rectangle ToDevice(Rectangle logical, float scale)
    {
        if (scale == 1f)
        {
            return logical;
        }

        int left = (int)Math.Floor(logical.Left * scale);
        int top = (int)Math.Floor(logical.Top * scale);
        int right = (int)Math.Ceiling(logical.Right * scale);
        int bottom = (int)Math.Ceiling(logical.Bottom * scale);
        return Rectangle.FromLTRB(left, top, right, bottom);
    }

    /// <summary>Converts a point in device pixels of the surface to window logical units.</summary>
    public static Point FromDevice(Point device, float scale)
        => scale == 1f ? device : new Point((int)Math.Floor(device.X / scale), (int)Math.Floor(device.Y / scale));

    // ---------------------------------------------------------------------------------------------------------
    // Activation and threading
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Starts building snapshots (an assistive technology asked for the window). Callable from any thread; the first
    ///  snapshot is built on the UI thread when it is idle, or at once by <see cref="WaitForSnapshot"/>. (Not here: a
    ///  backend may activate the tree of a window that is being created, from <see cref="IPlatformAccessibility.Attach"/>,
    ///  while its controls are half made.)
    /// </summary>
    public void Activate()
    {
        if (_active)
        {
            return;
        }

        _active = true;
        NTAccessibility.OnTreeActivated();
        _dirty = true;
        _focusDirty = true;
        PostRefresh();
    }

    /// <summary>Stops building snapshots (the assistive technology went away). The last snapshot stays readable.</summary>
    public void Deactivate() => _active = false;

    /// <summary>Waits until the first snapshot exists (builds it now on the UI thread). Returns whether it exists.</summary>
    public bool WaitForSnapshot(TimeSpan timeout)
    {
        if (_snapshot is not null)
        {
            return true;
        }

        if (NTDispatcher.IsUIThread)
        {
            Refresh();
            return _snapshot is not null;
        }

        return _firstSnapshot.Wait(timeout);
    }

    /// <summary>
    ///  Runs <paramref name="func"/> on the UI thread and returns its result: directly on the UI thread, otherwise
    ///  through the dispatcher, waiting at most <see cref="UIThreadTimeout"/> (then returns <paramref name="fallback"/>).
    /// </summary>
    public T Invoke<T>(Func<T> func, T fallback)
    {
        if (NTDispatcher.IsUIThread)
        {
            return func();
        }

        T result = fallback;
        using ManualResetEventSlim done = new(false);
        bool abandoned = false;
        object gate = new();
        NTDispatcher.Post(() =>
        {
            lock (gate)
            {
                if (abandoned)
                {
                    return;
                }
            }

            try
            {
                result = func();
            }
            finally
            {
                lock (gate)
                {
                    if (!abandoned)
                    {
                        done.Set();
                    }
                }
            }
        });

        if (!done.Wait(UIThreadTimeout))
        {
            lock (gate)
            {
                abandoned = !done.IsSet;
            }
        }

        return result;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Actions
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Performs <paramref name="action"/> on the node <paramref name="id"/>, on the UI thread, then builds a new snapshot.
    ///  From another thread the action is queued: the call waits for it at most <see cref="UIThreadTimeout"/>, so an
    ///  action that opens a modal dialog does not block the caller. Returns whether the node supports the action.
    /// </summary>
    /// <param name="text">The text of <see cref="PlatformAccessibleAction.SetValue"/>.</param>
    /// <param name="value">The value of <see cref="PlatformAccessibleAction.SetRangeValue"/>.</param>
    public bool Perform(int id, PlatformAccessibleAction action, string? text = null, double value = 0)
    {
        PlatformAccessibleNode? node = Find(id);
        if (node is null || !Supports(node, action))
        {
            return false;
        }

        if (NTDispatcher.IsUIThread)
        {
            return PerformOnUIThread(node, action, text, value);
        }

        NTDispatcher.Post(() => PerformOnUIThread(node, action, text, value));
        return true;
    }

    /// <summary>
    ///  Queues <paramref name="action"/> on the node <paramref name="id"/> to run on the UI thread after the current call
    ///  returns, even on the UI thread. For the platforms that call the accessibility methods on the UI thread (macOS,
    ///  iOS): a default action that shows a modal dialog runs its modal loop outside the assistive technology's request,
    ///  which would otherwise wait for the dialog to close. Returns whether the node supports the action.
    /// </summary>
    public bool PerformLater(int id, PlatformAccessibleAction action, string? text = null, double value = 0)
    {
        PlatformAccessibleNode? node = Find(id);
        if (node is null || !Supports(node, action) || _window.IsDisposed || _window.ModalBlocked)
        {
            return false;
        }

        NTDispatcher.Post(() => PerformOnUIThread(node, action, text, value));
        return true;
    }

    private static bool Supports(PlatformAccessibleNode node, PlatformAccessibleAction action)
    {
        PlatformAccessibleActions actions = node.Actions;
        return action switch
        {
            PlatformAccessibleAction.Invoke => (actions & PlatformAccessibleActions.Invoke) != 0,
            PlatformAccessibleAction.Focus => (actions & PlatformAccessibleActions.Focus) != 0,
            PlatformAccessibleAction.Select => (actions & PlatformAccessibleActions.Select) != 0,
            PlatformAccessibleAction.AddToSelection => (actions & PlatformAccessibleActions.AddToSelection) != 0,
            PlatformAccessibleAction.RemoveFromSelection => (actions & PlatformAccessibleActions.RemoveFromSelection) != 0,
            PlatformAccessibleAction.Toggle => (actions & PlatformAccessibleActions.Toggle) != 0,
            PlatformAccessibleAction.SetValue => (actions & PlatformAccessibleActions.SetValue) != 0,
            PlatformAccessibleAction.Expand => (actions & PlatformAccessibleActions.Expand) != 0,
            PlatformAccessibleAction.Collapse => (actions & PlatformAccessibleActions.Collapse) != 0,
            PlatformAccessibleAction.ScrollForward or PlatformAccessibleAction.ScrollLineForward or PlatformAccessibleAction.ScrollRight
                => (actions & PlatformAccessibleActions.ScrollForward) != 0,
            PlatformAccessibleAction.ScrollBackward or PlatformAccessibleAction.ScrollLineBackward or PlatformAccessibleAction.ScrollLeft
                => (actions & PlatformAccessibleActions.ScrollBackward) != 0,
            PlatformAccessibleAction.ScrollIntoView => (actions & PlatformAccessibleActions.ScrollIntoView) != 0,
            PlatformAccessibleAction.SetRangeValue => (actions & PlatformAccessibleActions.SetRangeValue) != 0,
            _ => false,
        };
    }

    private bool PerformOnUIThread(PlatformAccessibleNode node, PlatformAccessibleAction action, string? text, double value)
    {
        if (_window.IsDisposed || _window.ModalBlocked && action is not (PlatformAccessibleAction.ScrollIntoView))
        {
            return false;
        }

        bool done;
        try
        {
            done = NTAccessibility.Perform(node.Object, action, text, value);
        }
        finally
        {
            if (!_window.IsDisposed)
            {
                _dirty = true;
                _focusDirty = true;
                Refresh();
            }
        }

        return done;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Snapshots
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Marks the snapshot out of date (after a paint, a notification): rebuilt at idle, throttled.</summary>
    internal void MarkDirty(bool focus = false)
    {
        _dirty = true;
        _focusDirty |= focus;
    }

    /// <summary>Queues an explicit event (alert, announcement), raised after the next snapshot.</summary>
    internal void Enqueue(AccessibleObject source, PlatformAccessibilityEventKind kind, string? text, bool important)
    {
        _pending.Add(new PlatformAccessibilityEvent(kind, PlaceholderNode(source), text) { Important = important });
        _dirty = true;
    }

    // An event of an object not in the snapshot yet: the node is resolved after the next snapshot.
    private PlatformAccessibleNode PlaceholderNode(AccessibleObject source) => new(0, this) { Object = source };

    /// <summary>Called at the end of each idle pass (after painting): builds the snapshot when due.</summary>
    internal void OnIdle()
    {
        if (!_active || !_dirty || _building || _window.IsDisposed)
        {
            return;
        }

        long now = Environment.TickCount64;
        long wait = (long)MinimumInterval.TotalMilliseconds - (now - _lastBuild);
        if (_focusDirty || wait <= 0 || _snapshot is null)
        {
            Refresh();
            return;
        }

        _timer ??= new NTTimer(() =>
        {
            _timer?.Stop();
            OnIdle();
        });

        if (!_timer.Enabled)
        {
            _timer.Interval = (int)Math.Max(1, wait);
            _timer.Start();
        }
    }

    private void PostRefresh()
    {
        if (_refreshPosted)
        {
            return;
        }

        _refreshPosted = true;
        NTDispatcher.Post(() =>
        {
            _refreshPosted = false;
            Refresh();
        });
    }

    /// <summary>
    ///  Builds a snapshot now and raises the events of the differences with the previous one. On another thread, queues
    ///  it on the UI thread. Does nothing while the tree is not active.
    /// </summary>
    public void Refresh()
    {
        if (!NTDispatcher.IsUIThread)
        {
            _dirty = true;
            PostRefresh();
            return;
        }

        if (!_active || _building || _window.IsDisposed)
        {
            return;
        }

        // The window is still being created (a screen reader asked for it from inside its creation): later.
        if (_window.Root.NTCreatingHandle)
        {
            _dirty = true;
            PostRefresh();
            return;
        }

        _building = true;
        try
        {
            _dirty = false;
            _focusDirty = false;
            _lastBuild = Environment.TickCount64;
            Snapshot? previous = _snapshot;
            Snapshot next = Build();
            _snapshot = next;
            _firstSnapshot.Set();

            List<PlatformAccessibilityEvent> events = previous is null ? [] : Diff(previous, next);
            if (previous is null && next.Focused is { } focused)
            {
                events.Add(new PlatformAccessibilityEvent(PlatformAccessibilityEventKind.FocusChanged, focused));
            }

            foreach (PlatformAccessibilityEvent pending in _pending)
            {
                PlatformAccessibleNode? node = NodeOf(next, pending.Node.Object);
                if (node is not null)
                {
                    events.Add(new PlatformAccessibilityEvent(pending.Kind, node, pending.Text ?? node.Name) { Important = pending.Important });
                }
            }

            _pending.Clear();
            foreach (PlatformAccessibilityEvent e in events)
            {
                _bridge.RaiseEvent(e);
            }

            _bridge.Refreshed();
        }
        finally
        {
            _building = false;
        }
    }

    // The node of an object, or of its nearest ancestor in the snapshot.
    private PlatformAccessibleNode? NodeOf(Snapshot snapshot, AccessibleObject obj)
    {
        for (AccessibleObject? o = obj; o is not null; o = SafeParent(o))
        {
            if (_ids.TryGetValue(o, out int id) && snapshot.ById.TryGetValue(id, out PlatformAccessibleNode? node))
            {
                return node;
            }
        }

        return snapshot.Root;

        static AccessibleObject? SafeParent(AccessibleObject o)
        {
            try
            {
                return o.Parent;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }

    private Snapshot Build()
    {
        Control root = _window.Root;
        Dictionary<AccessibleObject, int> ids = new(ReferenceEqualityComparer.Instance);
        Dictionary<int, PlatformAccessibleNode> byId = [];
        Point origin = _window.Window.Bounds.Location;
        Rectangle windowRect = new(Point.Empty, root.Size);

        PlatformAccessibleNode rootNode = BuildNode(root.AccessibilityObject, null, isRoot: true)!;

        // The focused element: the accessible object of the focused control, then its focused descendant (a list item).
        PlatformAccessibleNode? focused = null;
        if (_window.IsActive && NTWindowManager.FocusedControl is { } focusedControl && focusedControl.NTTopLevel == _window)
        {
            AccessibleObject? obj = focusedControl.AccessibilityObject;
            for (int depth = 0; depth < 8 && obj is not null; depth++)
            {
                AccessibleObject? inner;
                try
                {
                    inner = obj.GetFocused();
                }
                catch (Exception)
                {
                    inner = null;
                }

                if (inner is null || ReferenceEquals(inner, obj) || !ids.ContainsKey(inner))
                {
                    break;
                }

                obj = inner;
            }

            for (AccessibleObject? o = obj; o is not null && focused is null; o = o.Parent)
            {
                if (ids.TryGetValue(o, out int id))
                {
                    focused = byId[id];
                }
            }
        }

        FillRelations(ids, byId);
        _ids = ids;
        return new Snapshot(rootNode, byId, focused);

        PlatformAccessibleNode? BuildNode(AccessibleObject obj, PlatformAccessibleNode? parent, bool isRoot = false)
        {
            if (byId.Count >= MaxNodes || ids.ContainsKey(obj))
            {
                return null;
            }

            AccessibleStates states;
            try
            {
                states = obj.State;
            }
            catch (Exception)
            {
                return null;
            }

            if (!isRoot && (states & AccessibleStates.Invisible) != 0)
            {
                return null;
            }

            if (!_ids.TryGetValue(obj, out int id))
            {
                id = Interlocked.Increment(ref s_nextId);
            }

            ids[obj] = id;
            PlatformAccessibleNode node = new(id, this) { Object = obj };
            byId[id] = node;
            Fill(node, obj, states, isRoot, parent);

            int count;
            try
            {
                count = Math.Max(0, obj.GetChildCount());
            }
            catch (Exception)
            {
                count = 0;
            }

            // A large grid or list holds only the rows around its view (the others are realized on demand).
            IEnumerable<int>? realized = Safe(() => obj.NTRealizedChildren, null);
            node.IsVirtualized = realized is not null;
            List<PlatformAccessibleNode> children = new(Math.Min(count, 256));
            foreach (int i in realized ?? Enumerable.Range(0, count))
            {
                if (byId.Count >= MaxNodes)
                {
                    break;
                }

                AccessibleObject? child;
                try
                {
                    child = obj.GetChild(i);
                }
                catch (Exception)
                {
                    child = null;
                }

                if (child is not null && BuildNode(child, node) is { } childNode)
                {
                    children.Add(childNode);
                }
            }

            node.SetChildren([.. children]);
            return node;
        }

        void Fill(PlatformAccessibleNode node, AccessibleObject obj, AccessibleStates states, bool isRoot, PlatformAccessibleNode? parent)
        {
            AccessibleRole role = Safe(() => obj.Role, AccessibleRole.None);
            string? defaultAction = Safe(() => obj.DefaultAction, null);
            node.Role = role;
            node.Name = Safe(() => obj.Name, null);
            node.Value = Safe(() => obj.Value, null);
            node.Description = Safe(() => obj.Description, null);
            node.Help = Safe(() => obj.Help, null);
            node.KeyboardShortcut = Safe(() => obj.KeyboardShortcut, null);
            node.DefaultAction = defaultAction;

            Rectangle bounds = isRoot ? windowRect : Safe(() => obj.Bounds, Rectangle.Empty);
            if (!isRoot && !bounds.IsEmpty)
            {
                bounds.Offset(-origin.X, -origin.Y);
            }

            node.Bounds = bounds;
            Rectangle clip = parent is null ? windowRect : parent.VisibleBounds;
            Rectangle visible = Rectangle.Intersect(bounds, clip);
            if (!isRoot && (visible.Width <= 0 || visible.Height <= 0))
            {
                visible = Rectangle.Empty;
                states |= AccessibleStates.Offscreen;
            }

            node.VisibleBounds = visible;
            if (obj is Control.ControlAccessibleObject { Owner: { } owner })
            {
                node.IsControl = true;
                node.AutomationId = string.IsNullOrEmpty(owner.Name) ? null : owner.Name;
                node.ClassName = owner.GetType().Name;
                if (!owner.Visible && !isRoot)
                {
                    states |= AccessibleStates.Invisible;
                }
            }

            node.States = states;
            node.Actions = Safe(() => obj.NTGetActions(role, states, defaultAction), PlatformAccessibleActions.None);
            node.Range = Safe(() => obj.NTRange, null);
            node.Scroll = Safe(() => obj.NTScroll, null);
            node.TextSelection = Safe(() => obj.NTTextSelection, null);
            node.ItemPosition = Safe(() => obj.NTItemPosition, (-1, -1));
            node.CellPosition = Safe(() => obj.NTCellPosition, (-1, -1));
            FillExtra(node, obj);
        }

        static T Safe<T>(Func<T> get, T fallback)
        {
            try
            {
                return get();
            }
            catch (Exception)
            {
                return fallback;
            }
        }
    }

    private static List<PlatformAccessibilityEvent> Diff(Snapshot previous, Snapshot next)
    {
        List<PlatformAccessibilityEvent> events = [];
        foreach (PlatformAccessibleNode node in next.ById.Values)
        {
            if (!previous.ById.TryGetValue(node.Id, out PlatformAccessibleNode? old))
            {
                continue;
            }

            if (!node.SameChildren(old))
            {
                events.Add(new PlatformAccessibilityEvent(PlatformAccessibilityEventKind.StructureChanged, node));
            }

            if (node.Name != old.Name)
            {
                events.Add(new PlatformAccessibilityEvent(PlatformAccessibilityEventKind.NameChanged, node));
            }

            if (node.Value != old.Value || node.Range != old.Range || node.Text?.Text != old.Text?.Text)
            {
                events.Add(new PlatformAccessibilityEvent(PlatformAccessibilityEventKind.ValueChanged, node) { OldValue = old.Text?.Text ?? old.Value });
            }

            if (TextSelectionChanged(old, node))
            {
                events.Add(new PlatformAccessibilityEvent(PlatformAccessibilityEventKind.TextSelectionChanged, node));
            }

            AccessibleStates changed = (node.States ^ old.States) & ~(AccessibleStates.Focused | AccessibleStates.HotTracked);
            if (changed != 0)
            {
                events.Add(new PlatformAccessibilityEvent(PlatformAccessibilityEventKind.StateChanged, node, changedStates: changed));
                if ((changed & AccessibleStates.Selected) != 0 && node.IsSelected)
                {
                    events.Add(new PlatformAccessibilityEvent(PlatformAccessibilityEventKind.SelectionChanged, node));
                }
            }

            if (node.Scroll != old.Scroll)
            {
                events.Add(new PlatformAccessibilityEvent(PlatformAccessibilityEventKind.Scrolled, node));
            }
            else if (node.Bounds != old.Bounds)
            {
                events.Add(new PlatformAccessibilityEvent(PlatformAccessibilityEventKind.BoundsChanged, node));
            }
        }

        if (next.Focused is { } focused && (previous.Focused is null || previous.Focused.Id != focused.Id))
        {
            events.Add(new PlatformAccessibilityEvent(PlatformAccessibilityEventKind.FocusChanged, focused));
        }

        return events;
    }
}
