// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.Platform;

/// <summary>
///  The accessibility bridge of a platform window (<see cref="IPlatformWindow.Accessibility"/>): it publishes the
///  <see cref="PlatformAccessibilityTree"/> of the window to the screen readers of the platform (UI Automation on
///  Windows, NSAccessibility on macOS, the AccessibilityNodeProvider of Android, UIAccessibility on iOS) and turns their
///  requests into <see cref="PlatformAccessibilityTree.Perform"/> calls. See docs/ARCHITECTURE.md, Accessibility.
/// </summary>
/// <remarks>
///  <para>
///   The controls are windowless: the window is one drawn surface. WinForms-NT builds, on the UI thread, an immutable
///   snapshot of the <see cref="AccessibleObject"/> tree of the window (<see cref="PlatformAccessibleNode"/>) after it
///   paints, compares it with the previous one and reports the differences as events. The nodes can be read from any
///   thread without blocking; actions are run on the UI thread.
///  </para>
///  <para>
///   No snapshot is built until the backend calls <see cref="PlatformAccessibilityTree.Activate"/> (when an assistive
///   technology asks for the content of the window: WM_GETOBJECT, the first node request of TalkBack...), so the
///   bridge costs nothing without a screen reader.
///  </para>
/// </remarks>
public interface IPlatformAccessibility
{
    /// <summary>
    ///  Called once, on the UI thread, when WinForms-NT creates the tree of the window (right after the window). The
    ///  backend keeps it and activates it when an assistive technology shows up.
    /// </summary>
    void Attach(PlatformAccessibilityTree tree);

    /// <summary>
    ///  A change of an active tree, raised on the UI thread after the snapshot that shows it was published
    ///  (<see cref="PlatformAccessibilityTree.Root"/> already contains <see cref="PlatformAccessibilityEvent.Node"/>).
    /// </summary>
    void RaiseEvent(PlatformAccessibilityEvent e);

    /// <summary>
    ///  A new snapshot of an active tree was published and its events were raised, also when nothing in it changed: for a
    ///  backend that keeps a copy of the tree elsewhere (the page of the browser backend). The default implementation does
    ///  nothing.
    /// </summary>
    void Refreshed()
    {
    }

    /// <summary>The window is being destroyed: release the native elements. The default implementation does nothing.</summary>
    void Detach()
    {
    }
}

/// <summary>What an assistive technology can do with a <see cref="PlatformAccessibleNode"/>.</summary>
[Flags]
public enum PlatformAccessibleActions
{
    None = 0,

    /// <summary>The default action (<see cref="AccessibleObject.DoDefaultAction"/>): press a button, open a link...</summary>
    Invoke = 1 << 0,

    /// <summary>Give the keyboard focus to the element.</summary>
    Focus = 1 << 1,

    /// <summary>Select the element (a list item, a tab, a radio button), replacing the selection.</summary>
    Select = 1 << 2,

    /// <summary>Add the element to the selection of a multiple-selection container.</summary>
    AddToSelection = 1 << 3,

    /// <summary>Remove the element from the selection.</summary>
    RemoveFromSelection = 1 << 4,

    /// <summary>Change the check state (a check box, a checked list item, a check button).</summary>
    Toggle = 1 << 5,

    /// <summary>Set <see cref="AccessibleObject.Value"/> (the text of an editable text box, combo box or up-down).</summary>
    SetValue = 1 << 6,

    /// <summary>Show the children (open a combo box, a menu, expand a tree node).</summary>
    Expand = 1 << 7,

    /// <summary>Hide the children.</summary>
    Collapse = 1 << 8,

    /// <summary>Scroll the content one page forward (down, or right when the element only scrolls horizontally).</summary>
    ScrollForward = 1 << 9,

    /// <summary>Scroll the content one page backward.</summary>
    ScrollBackward = 1 << 10,

    /// <summary>Scroll the containers of the element so that it is visible.</summary>
    ScrollIntoView = 1 << 11,

    /// <summary>Set the value of a range (<see cref="PlatformAccessibleNode.Range"/>): a track bar, a numeric up-down, a scroll bar.</summary>
    SetRangeValue = 1 << 12,

    /// <summary>Move the caret or select a range of the text (<see cref="PlatformAccessibleNode.Text"/>).</summary>
    SetTextSelection = 1 << 13,
}

/// <summary>The actions of <see cref="PlatformAccessibilityTree.Perform"/>: one of <see cref="PlatformAccessibleActions"/>.</summary>
public enum PlatformAccessibleAction
{
    Invoke,
    Focus,
    Select,
    AddToSelection,
    RemoveFromSelection,
    Toggle,
    SetValue,
    Expand,
    Collapse,
    ScrollForward,
    ScrollBackward,
    ScrollIntoView,
    SetRangeValue,

    /// <summary>Scroll by a small step (a line) forward: UI Automation's SmallIncrement.</summary>
    ScrollLineForward,

    /// <summary>Scroll by a small step backward.</summary>
    ScrollLineBackward,

    /// <summary>Scroll one page horizontally forward (right): <see cref="ScrollForward"/> scrolls vertically when it can.</summary>
    ScrollRight,

    /// <summary>Scroll one page horizontally backward (left).</summary>
    ScrollLeft,

    /// <summary>Select a range of the text: see <see cref="PlatformAccessibilityTree.SetTextSelection"/>.</summary>
    SetTextSelection,
}

/// <summary>A numeric range (a track bar, a progress bar, a numeric up-down, a scroll bar).</summary>
public readonly record struct PlatformAccessibleRange(double Minimum, double Maximum, double Current, double SmallChange, double LargeChange);

/// <summary>
///  The scroll state of a scrollable element: positions in percent (0 to 100, -1 when the element does not scroll on
///  that axis, as UI Automation's UIA_ScrollPatternNoScroll) and the visible part of the content in percent.
/// </summary>
public readonly record struct PlatformAccessibleScroll(double HorizontalPercent, double VerticalPercent, double HorizontalViewSize, double VerticalViewSize)
{
    public bool HorizontallyScrollable => HorizontalPercent >= 0;

    public bool VerticallyScrollable => VerticalPercent >= 0;
}

/// <summary>The kinds of <see cref="PlatformAccessibilityEvent"/>.</summary>
public enum PlatformAccessibilityEventKind
{
    /// <summary>The keyboard focus moved to <see cref="PlatformAccessibilityEvent.Node"/>.</summary>
    FocusChanged,

    /// <summary><see cref="PlatformAccessibleNode.Name"/> changed.</summary>
    NameChanged,

    /// <summary><see cref="PlatformAccessibleNode.Value"/> (or <see cref="PlatformAccessibleNode.Range"/>) changed.</summary>
    ValueChanged,

    /// <summary><see cref="PlatformAccessibleNode.States"/> changed (<see cref="PlatformAccessibilityEvent.ChangedStates"/>).</summary>
    StateChanged,

    /// <summary>
    ///  The element was selected (it gained <see cref="AccessibleStates.Selected"/>): a list item, a tab, a menu item.
    ///  Also reported as <see cref="StateChanged"/>.
    /// </summary>
    SelectionChanged,

    /// <summary>The children of <see cref="PlatformAccessibilityEvent.Node"/> changed (added, removed, shown, hidden or reordered).</summary>
    StructureChanged,

    /// <summary><see cref="PlatformAccessibleNode.Bounds"/> changed (layout, scrolling of the container).</summary>
    BoundsChanged,

    /// <summary>The element scrolled its content (<see cref="PlatformAccessibleNode.Scroll"/> changed).</summary>
    Scrolled,

    /// <summary>An alert (<see cref="AccessibleEvents.SystemAlert"/>).</summary>
    Alert,

    /// <summary>
    ///  Text to announce (<see cref="PlatformAccessibilityEvent.Text"/>): a live region changed
    ///  (<see cref="AccessibleObject.RaiseLiveRegionChanged"/>) or <see cref="AccessibleObject.RaiseAutomationNotification"/>.
    /// </summary>
    Announcement,

    /// <summary>The caret moved or the selection of <see cref="PlatformAccessibleNode.Text"/> changed.</summary>
    TextSelectionChanged,
}

/// <summary>A change of a <see cref="PlatformAccessibilityTree"/> (see <see cref="IPlatformAccessibility.RaiseEvent"/>).</summary>
public sealed class PlatformAccessibilityEvent
{
    public PlatformAccessibilityEvent(PlatformAccessibilityEventKind kind, PlatformAccessibleNode node, string? text = null, AccessibleStates changedStates = AccessibleStates.None)
    {
        Kind = kind;
        Node = node;
        Text = text;
        ChangedStates = changedStates;
    }

    public PlatformAccessibilityEventKind Kind { get; }

    /// <summary>The element, as in the snapshot that shows the change.</summary>
    public PlatformAccessibleNode Node { get; }

    /// <summary>The text of an <see cref="PlatformAccessibilityEventKind.Announcement"/> or <see cref="PlatformAccessibilityEventKind.Alert"/>.</summary>
    public string? Text { get; }

    /// <summary>The states that changed (<see cref="PlatformAccessibilityEventKind.StateChanged"/>).</summary>
    public AccessibleStates ChangedStates { get; }

    /// <summary>Whether an announcement interrupts the current speech (<see cref="Automation.AutomationNotificationProcessing.ImportantAll"/>...).</summary>
    public bool Important { get; init; }

    /// <summary>For <see cref="PlatformAccessibilityEventKind.ValueChanged"/>: the previous value, or the previous text of a text element.</summary>
    public string? OldValue { get; init; }

    public override string ToString() => $"{Kind} {Node}{(Text is null ? "" : $" \"{Text}\"")}{(ChangedStates == 0 ? "" : $" [{ChangedStates}]")}";
}

/// <summary>
///  One element of an accessibility snapshot: an <see cref="AccessibleObject"/> (a control, or an item of a control:
///  a list item, a tree node, a tab, a tool strip item, a grid cell) as it was when the snapshot was built. Immutable:
///  safe to read from any thread. <see cref="Id"/> stays the same for the same object in later snapshots.
/// </summary>
public sealed partial class PlatformAccessibleNode
{
    private PlatformAccessibleNode[] _children = [];

    internal PlatformAccessibleNode(int id, PlatformAccessibilityTree tree)
    {
        Id = id;
        Tree = tree;
    }

    /// <summary>
    ///  A positive identifier, unique in the process (across windows) for the life of the object in the tree. Backends
    ///  use it as the virtual view id (Android), the runtime id (UI Automation)...
    /// </summary>
    public int Id { get; }

    /// <summary>The tree (window) of the node.</summary>
    public PlatformAccessibilityTree Tree { get; }

    /// <summary>The parent, <see langword="null"/> for <see cref="PlatformAccessibilityTree.Root"/>.</summary>
    public PlatformAccessibleNode? Parent { get; private set; }

    /// <summary>The children, in the order of <see cref="AccessibleObject.GetChild"/> (for controls: the top of the z-order first).</summary>
    public IReadOnlyList<PlatformAccessibleNode> Children => _children;

    /// <summary>The position in <see cref="Parent"/>'s <see cref="Children"/>.</summary>
    public int IndexInParent { get; private set; }

    public AccessibleRole Role { get; internal set; }

    public string? Name { get; internal set; }

    public string? Value { get; internal set; }

    public string? Description { get; internal set; }

    public string? Help { get; internal set; }

    public string? KeyboardShortcut { get; internal set; }

    public string? DefaultAction { get; internal set; }

    public AccessibleStates States { get; internal set; }

    /// <summary>The bounds in window logical units (relative to the top-left corner of the window surface).</summary>
    public Rectangle Bounds { get; internal set; }

    /// <summary>The bounds clipped by the containers (empty when the element is scrolled out of view).</summary>
    public Rectangle VisibleBounds { get; internal set; }

    public PlatformAccessibleActions Actions { get; internal set; }

    /// <summary>The <see cref="Control.Name"/> of the control (UI Automation's AutomationId), <see langword="null"/> for items.</summary>
    public string? AutomationId { get; internal set; }

    /// <summary>The class name of the control (<c>Button</c>, <c>TextBox</c>...), <see langword="null"/> for items.</summary>
    public string? ClassName { get; internal set; }

    /// <summary>Whether the node is a control (rather than an item of a control).</summary>
    public bool IsControl { get; internal set; }

    public PlatformAccessibleRange? Range { get; internal set; }

    public PlatformAccessibleScroll? Scroll { get; internal set; }

    /// <summary>For an editable text: the selection (caret when the length is 0), in characters of <see cref="Value"/>.</summary>
    public (int Start, int Length)? TextSelection { get; internal set; }

    /// <summary>For an item of a list, a grid or a tree: its position and the number of items (0-based; -1 when unknown).</summary>
    public (int Index, int Count) ItemPosition { get; internal set; } = (-1, -1);

    /// <summary>For a grid cell: its row and column (0-based; -1 when not a cell).</summary>
    public (int Row, int Column) CellPosition { get; internal set; } = (-1, -1);

    /// <summary>The accessible object (only for use on the UI thread, see <see cref="PlatformAccessibilityTree.Invoke{T}"/>).</summary>
    public AccessibleObject Object { get; internal set; } = null!;

    // Convenience members of the states.
    public bool IsFocused => (States & AccessibleStates.Focused) != 0;

    public bool IsFocusable => (States & AccessibleStates.Focusable) != 0;

    public bool IsEnabled => (States & AccessibleStates.Unavailable) == 0;

    public bool IsSelected => (States & AccessibleStates.Selected) != 0;

    public bool IsSelectable => (States & AccessibleStates.Selectable) != 0;

    public bool IsChecked => (States & AccessibleStates.Checked) != 0;

    public bool IsCheckable => Role is AccessibleRole.CheckButton || (States & (AccessibleStates.Checked | AccessibleStates.Mixed)) != 0 || (Actions & PlatformAccessibleActions.Toggle) != 0;

    public bool IsExpanded => (States & AccessibleStates.Expanded) != 0;

    public bool IsCollapsed => (States & AccessibleStates.Collapsed) != 0;

    public bool IsPassword => (States & AccessibleStates.Protected) != 0;

    public bool IsReadOnly => (States & AccessibleStates.ReadOnly) != 0;

    /// <summary>Whether the element is scrolled out of view or outside the window.</summary>
    public bool IsOffscreen => (States & AccessibleStates.Offscreen) != 0;

    /// <summary>The bounds in device pixels of the window surface (<see cref="Bounds"/> times <paramref name="scale"/>, outward rounded).</summary>
    public Rectangle GetDeviceBounds(float scale) => PlatformAccessibilityTree.ToDevice(Bounds, scale);

    /// <summary>The next sibling, or <see langword="null"/>.</summary>
    public PlatformAccessibleNode? NextSibling
        => Parent is { } parent && IndexInParent + 1 < parent._children.Length ? parent._children[IndexInParent + 1] : null;

    /// <summary>The previous sibling, or <see langword="null"/>.</summary>
    public PlatformAccessibleNode? PreviousSibling
        => Parent is { } parent && IndexInParent > 0 ? parent._children[IndexInParent - 1] : null;

    /// <summary>The text a screen reader reads for the element: its name, else its value.</summary>
    public string Label => !string.IsNullOrEmpty(Name) ? Name! : Value ?? string.Empty;

    internal void SetChildren(PlatformAccessibleNode[] children)
    {
        _children = children;
        for (int i = 0; i < children.Length; i++)
        {
            children[i].Parent = this;
            children[i].IndexInParent = i;
        }
    }

    /// <summary>Whether <paramref name="other"/> (the same element in another snapshot) shows the same children.</summary>
    internal bool SameChildren(PlatformAccessibleNode other)
    {
        if (_children.Length != other._children.Length)
        {
            return false;
        }

        for (int i = 0; i < _children.Length; i++)
        {
            if (_children[i].Id != other._children[i].Id)
            {
                return false;
            }
        }

        return true;
    }

    public override string ToString() => $"#{Id} {Role} \"{Name}\"{(Value is null ? "" : $" = \"{Value}\"")}";
}
