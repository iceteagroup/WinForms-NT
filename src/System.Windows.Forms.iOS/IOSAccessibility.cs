// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Generic;
using System.Drawing;
using CoreGraphics;
using Foundation;
using UIKit;

namespace System.Windows.Forms.Platform.iOS;

/// <summary>
///  The UIAccessibility bridge of an <see cref="IOSWindow"/>: it keeps the tree of the window and turns its events into
///  UIAccessibility notifications. The <see cref="WinFormsView"/> is the accessibility container of the visible windows
///  (the topmost full-screen window and those above it): its <c>accessibilityElements</c> are the elements
///  (<see cref="WinFormsAccessibilityElement"/>) of their nodes, flattened in reading order (VoiceOver moves through
///  them one by one). UIKit calls them on the main thread, which is the WinForms UI thread.
/// </summary>
internal sealed class IOSAccessibility : IPlatformAccessibility
{
    private readonly Dictionary<int, WinFormsAccessibilityElement> _elements = [];

    internal IOSAccessibility(IOSWindow window, IOSPlatform platform)
    {
        Window = window;
        Platform = platform;
    }

    internal IOSWindow Window { get; }

    internal IOSPlatform Platform { get; }

    internal PlatformAccessibilityTree? Tree { get; private set; }

    /// <summary>Whether an assistive technology asked the view for its elements (the trees of new windows are activated).</summary>
    internal static bool Engaged { get; set; }

    void IPlatformAccessibility.Attach(PlatformAccessibilityTree tree)
    {
        Tree = tree;
        if (Engaged)
        {
            tree.Activate();
        }
    }

    void IPlatformAccessibility.Detach()
    {
        Tree?.Deactivate();
        _elements.Clear();
        if (Engaged)
        {
            UIAccessibility.PostNotification(UIAccessibilityPostNotification.ScreenChanged, null);
        }
    }

    /// <summary>The tree with its first snapshot (activated the first time).</summary>
    internal PlatformAccessibilityTree? ActiveTree()
    {
        if (Tree is not { } tree)
        {
            return null;
        }

        if (!tree.IsActive || tree.Root is null)
        {
            tree.Activate();
            tree.WaitForSnapshot(TimeSpan.FromSeconds(1));
        }

        return tree;
    }

    /// <summary>
    ///  Whether a node is an element VoiceOver stops on: what has a name, a value or an action, except the containers
    ///  whose items are elements (lists, trees, tab strips, menus, tool bars).
    /// </summary>
    internal static bool IsElementNode(PlatformAccessibleNode node)
        => PlatformAccessibilityMapping.IsImportant(node)
            && node.Role is not (AccessibleRole.List or AccessibleRole.Outline or AccessibleRole.Table or AccessibleRole.PageTabList
                or AccessibleRole.MenuBar or AccessibleRole.MenuPopup or AccessibleRole.ToolBar or AccessibleRole.StatusBar)
            && !node.IsOffscreen
            && !IsRowOfCells(node)
            // The cells of a list item in details view: VoiceOver reads the item (with its sub-items in the hint).
            && !(node.IsCell && node.Parent?.Role == AccessibleRole.ListItem)
            && !(node.IsColumnHeader && node.Parent?.Parent?.Role == AccessibleRole.List);

    /// <summary>A row of a table whose cells are elements (VoiceOver reads the cells, with their row and column).</summary>
    private static bool IsRowOfCells(PlatformAccessibleNode node)
    {
        if (node.Role != AccessibleRole.Row || node.IsCell)
        {
            return false;
        }

        foreach (PlatformAccessibleNode child in node.Children)
        {
            if (child.IsCell || child.IsColumnHeader || child.IsRowHeader)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Adds the elements of the tree, in reading order, to <paramref name="elements"/>.</summary>
    internal void Collect(NSObject container, List<NSObject> elements)
    {
        if (ActiveTree()?.Root is not { } root)
        {
            return;
        }

        HashSet<int> alive = [];
        Walk(root);
        if (_elements.Count > alive.Count * 2 + 64)
        {
            foreach (int id in new List<int>(_elements.Keys))
            {
                if (!alive.Contains(id))
                {
                    _elements.Remove(id);
                }
            }
        }

        void Walk(PlatformAccessibleNode node)
        {
            if (IsElementNode(node))
            {
                WinFormsAccessibilityElement element = ElementOf(container, node);
                element.Update(node);
                elements.Add(element);
                alive.Add(node.Id);
            }

            foreach (PlatformAccessibleNode child in node.Children)
            {
                Walk(child);
            }
        }
    }

    private WinFormsAccessibilityElement ElementOf(NSObject container, PlatformAccessibleNode node)
    {
        if (!_elements.TryGetValue(node.Id, out WinFormsAccessibilityElement? element))
        {
            element = new WinFormsAccessibilityElement(container, this, node.Id);
            _elements[node.Id] = element;
        }

        return element;
    }

    /// <summary>The element of a node, if VoiceOver got it already.</summary>
    internal WinFormsAccessibilityElement? ExistingElement(PlatformAccessibleNode node)
        => _elements.TryGetValue(node.Id, out WinFormsAccessibilityElement? element) ? element : null;

    /// <summary>The frame of a node in the coordinates of the view (points).</summary>
    internal CGRect FrameInView(PlatformAccessibleNode node)
    {
        Rectangle bounds = node.VisibleBounds.IsEmpty ? node.Bounds : node.VisibleBounds;
        Rectangle window = Window.Bounds;
        return new CGRect(bounds.X + window.X, bounds.Y + window.Y, bounds.Width, bounds.Height);
    }

    void IPlatformAccessibility.RaiseEvent(PlatformAccessibilityEvent e)
    {
        if (!UIAccessibility.IsVoiceOverRunning && !Engaged)
        {
            return;
        }

        PlatformAccessibleNode node = e.Node;
        switch (e.Kind)
        {
            case PlatformAccessibilityEventKind.Announcement:
            case PlatformAccessibilityEventKind.Alert:
                if ((e.Text ?? node.Label) is { Length: > 0 } text)
                {
                    UIAccessibility.PostNotification(UIAccessibilityPostNotification.Announcement, new NSString(text));
                }

                break;
            case PlatformAccessibilityEventKind.StructureChanged:
                UIAccessibility.PostNotification(UIAccessibilityPostNotification.LayoutChanged, null);
                break;
            case PlatformAccessibilityEventKind.Scrolled:
                UIAccessibility.PostNotification(UIAccessibilityPostNotification.LayoutChanged, null);
                break;
            case PlatformAccessibilityEventKind.ValueChanged:
            case PlatformAccessibilityEventKind.TextSelectionChanged:
            case PlatformAccessibilityEventKind.NameChanged:
            case PlatformAccessibilityEventKind.StateChanged:
                // The element VoiceOver holds gets the new value and insertion point (it reads them again only when it
                // asks the container for its elements); its text input tells VoiceOver that the text or the caret moved.
                if (ExistingElement(node) is { } changed)
                {
                    changed.Update(node);
                    if (e.Kind is PlatformAccessibilityEventKind.ValueChanged or PlatformAccessibilityEventKind.TextSelectionChanged)
                    {
                        changed.TextInput?.NotifyChanged(textChanged: e.Kind == PlatformAccessibilityEventKind.ValueChanged);
                    }
                }

                break;
            case PlatformAccessibilityEventKind.FocusChanged:
                // The keyboard focus moved (a dialog opened, a field was validated): VoiceOver follows it.
                if (ExistingElement(node) is { } focused)
                {
                    UIAccessibility.PostNotification(UIAccessibilityPostNotification.LayoutChanged, focused);
                }

                break;
        }
    }
}

/// <summary>A node of an accessibility tree for VoiceOver (see <see cref="IOSAccessibility"/>).</summary>
internal sealed partial class WinFormsAccessibilityElement : UIAccessibilityElement, IUIAccessibilityReadingContent
{
    private readonly IOSAccessibility _owner;
    private readonly int _id;

    internal WinFormsAccessibilityElement(NSObject container, IOSAccessibility owner, int id)
        : base(container)
    {
        _owner = owner;
        _id = id;
    }

    private PlatformAccessibleNode? Node => _owner.Tree?.Find(_id);

    /// <summary>Copies the properties of the node (called each time VoiceOver asks the container for its elements).</summary>
    internal void Update(PlatformAccessibleNode node)
    {
        bool editable = PlatformAccessibilityMapping.IsEditableText(node);
        AccessibilityLabel = string.IsNullOrEmpty(node.Name) ? (editable ? null : node.Value) : node.Name;
        AccessibilityValue = editable && !node.IsPassword ? node.Value : PlatformAccessibilityMapping.SpokenValue(node);
        AccessibilityHint = Hint(node);
        AccessibilityIdentifier = node.AutomationId;
        ulong traits = (ulong)PlatformAccessibilityMapping.IOSTraitsOf(node);
        if (editable && node.IsFocused)
        {
            traits |= (ulong)UIAccessibilityTrait.UpdatesFrequently;
        }

        AccessibilityTraits = traits;
        // The frame in screen coordinates (VoiceOver reads accessibilityFrame), from the frame in the view.
        if (AccessibilityContainer is UIView view)
        {
            AccessibilityFrame = UIAccessibility.ConvertFrameToScreenCoordinates(_owner.FrameInView(node), view);
        }

        UpdateText(node);
    }

    /// <summary>
    ///  The hint: the description of the node, the position of a cell in its table ("row 2, Name"), the line and the
    ///  character of the insertion point of a focused text.
    /// </summary>
    internal static string? Hint(PlatformAccessibleNode node)
    {
        List<string> parts = [];
        if ((node.Description ?? node.Help) is { Length: > 0 } description)
        {
            parts.Add(description);
        }

        if (PlatformAccessibilityTable.DescribePosition(node) is { } position)
        {
            parts.Add(position);
        }

        if (node.Text is { } text && node.IsFocused && !text.IsPassword)
        {
            parts.Add(text.DescribeCaret());
        }

        return parts.Count == 0 ? null : string.Join(", ", parts);
    }

    // ---------------------------------------------------------------------------------------------------------
    // UIAccessibilityReadingContent: VoiceOver reads a multi-line text line by line (the line under the finger,
    // continuous reading).
    // ---------------------------------------------------------------------------------------------------------

    [Export("accessibilityLineNumberForPoint:")]
    public nint GetAccessibilityLineNumber(CGPoint point)
    {
        if (Node is not { Text: { } text } node || _owner.Tree is not { } tree || AccessibilityContainer is not UIView view)
        {
            return -1;
        }

        // The point is in screen coordinates: to the view, then to the window of the node.
        CGPoint inView = view.ConvertPointFromCoordinateSpace(point, view.Window?.Screen.CoordinateSpace ?? view.Window!);
        Rectangle window = _owner.Window.Bounds;
        int index = tree.GetTextIndexAt(node.Id, new Point((int)Math.Floor(inView.X) - window.X, (int)Math.Floor(inView.Y) - window.Y));
        return index < 0 ? -1 : text.GetLineOfIndex(index);
    }

    [Export("accessibilityContentForLineNumber:")]
    public string? GetAccessibilityContent(nint lineNumber)
    {
        if (Node?.Text is not { } text || lineNumber < 0 || lineNumber >= text.LineCount)
        {
            return null;
        }

        (int start, _) = text.GetLineRange((int)lineNumber);
        return text.GetText(start, text.GetLineContentEnd((int)lineNumber) - start);
    }

    [Export("accessibilityFrameForLineNumber:")]
    public CGRect GetAccessibilityFrame(nint lineNumber)
    {
        if (Node is not { Text: { } text } node || _owner.Tree is not { } tree || lineNumber < 0 || lineNumber >= text.LineCount
            || AccessibilityContainer is not UIView view)
        {
            return CGRect.Empty;
        }

        (int start, int length) = text.GetLineRange((int)lineNumber);
        Rectangle[] rects = tree.GetTextBounds(node.Id, start, Math.Max(1, length));
        if (rects.Length == 0)
        {
            return CGRect.Empty;
        }

        Rectangle line = rects[0];
        Rectangle window = _owner.Window.Bounds;
        return UIAccessibility.ConvertFrameToScreenCoordinates(new CGRect(line.X + window.X, line.Y + window.Y, line.Width, line.Height), view);
    }

    [Export("accessibilityPageContent")]
    public string? GetAccessibilityPageContent() => Node?.Text is { IsPassword: false } text ? text.Text : null;

    /// <summary>A double tap: the default action, else toggle, select or focus (a text box opens the keyboard).</summary>
    [Export("accessibilityActivate")]
    public bool Activate()
    {
        if (Node is not { } node || PlatformAccessibilityMapping.ClickAction(node) is not { } action)
        {
            return false;
        }

        // After this call returns: a button that shows a modal dialog does not run its modal loop inside VoiceOver's request.
        return _owner.Tree!.PerformLater(node.Id, action);
    }

    /// <summary>A swipe up on an adjustable element (a slider, an up-down).</summary>
    [Export("accessibilityIncrement")]
    public void Increment() => Step(+1);

    /// <summary>A swipe down on an adjustable element.</summary>
    [Export("accessibilityDecrement")]
    public void Decrement() => Step(-1);

    private void Step(int direction)
    {
        if (Node is { Range: { } range } node && (node.Actions & PlatformAccessibleActions.SetRangeValue) != 0)
        {
            double step = range.SmallChange > 0 ? range.SmallChange : 1;
            _owner.Tree!.Perform(node.Id, PlatformAccessibleAction.SetRangeValue, value: Math.Clamp(range.Current + direction * step, range.Minimum, range.Maximum));
        }
    }

    /// <summary>A three-finger swipe: scrolls the nearest scrollable container a page.</summary>
    [Export("accessibilityScroll:")]
    public bool Scroll(UIAccessibilityScrollDirection direction)
    {
        bool forward = direction is UIAccessibilityScrollDirection.Up or UIAccessibilityScrollDirection.Next or UIAccessibilityScrollDirection.Left;
        PlatformAccessibleActions wanted = forward ? PlatformAccessibleActions.ScrollForward : PlatformAccessibleActions.ScrollBackward;
        for (PlatformAccessibleNode? node = Node; node is not null; node = node.Parent)
        {
            if ((node.Actions & wanted) != 0)
            {
                bool done = _owner.Tree!.Perform(node.Id, forward ? PlatformAccessibleAction.ScrollForward : PlatformAccessibleAction.ScrollBackward);
                if (done && node.Scroll is { } scroll)
                {
                    double percent = scroll.VerticallyScrollable ? scroll.VerticalPercent : scroll.HorizontalPercent;
                    UIAccessibility.PostNotification(UIAccessibilityPostNotification.PageScrolled, new NSString($"{Math.Round(percent)}%"));
                }

                return done;
            }
        }

        return false;
    }
}
