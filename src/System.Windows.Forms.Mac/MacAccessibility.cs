// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms.Platform.Cocoa;

namespace System.Windows.Forms.Platform.Mac;

/// <summary>
///  The NSAccessibility bridge of a <see cref="MacWindow"/> (VoiceOver, Voice Control, Switch Control, the AX API of UI
///  tests): every node of the accessibility tree of the window is an instance of <c>WinFormsNTAccessibilityElement</c>,
///  a subclass of <c>NSAccessibilityElement</c> registered at run time whose methods answer from the latest snapshot;
///  the content view (<c>WinFormsNTView</c>) returns the elements of the children of the root as its accessibility
///  children. The tree is activated the first time AppKit asks the view for them. The tree events are posted as
///  NSAccessibility notifications.
/// </summary>
/// <remarks>AppKit calls the accessibility methods on the main thread, which is the WinForms UI thread.</remarks>
internal sealed unsafe partial class MacAccessibility : IPlatformAccessibility
{
    private const string Rect = "{CGRect={CGPoint=dd}{CGSize=dd}}";
    private const string Point = "{CGPoint=dd}";

    private static nint s_elementClass;
    private static readonly Dictionary<nint, (MacAccessibility Owner, int Id)> s_elements = [];

    private readonly MacWindow _window;
    private readonly Dictionary<int, nint> _byId = [];

    internal MacAccessibility(MacWindow window) => _window = window;

    internal PlatformAccessibilityTree? Tree { get; private set; }

    void IPlatformAccessibility.Attach(PlatformAccessibilityTree tree) => Tree = tree;

    void IPlatformAccessibility.Detach()
    {
        Tree?.Deactivate();
        foreach (nint element in _byId.Values)
        {
            s_elements.Remove(element);
            Post(element, "AXUIElementDestroyed");
            ObjC.Release(element);
        }

        _byId.Clear();
    }

    // ---------------------------------------------------------------------------------------------------------
    // Classes
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Registers the element class and adds the accessibility methods of the content view class.</summary>
    internal static void Register(nint viewClass)
    {
        if (s_elementClass != 0)
        {
            return;
        }

        string b = ObjC.BoolEncoding;
        nint cls = ObjC.AllocateClassPair(ObjC.Class("NSAccessibilityElement"), "WinFormsNTAccessibilityElement", 0);
        ObjC.AddMethod(cls, "accessibilityParent", (nint)(delegate* unmanaged<nint, nint, nint>)&Parent, "@@:");
        ObjC.AddMethod(cls, "accessibilityChildren", (nint)(delegate* unmanaged<nint, nint, nint>)&Children, "@@:");
        ObjC.AddMethod(cls, "accessibilityChildrenInNavigationOrder", (nint)(delegate* unmanaged<nint, nint, nint>)&Children, "@@:");
        ObjC.AddMethod(cls, "accessibilitySelectedChildren", (nint)(delegate* unmanaged<nint, nint, nint>)&SelectedChildren, "@@:");
        ObjC.AddMethod(cls, "accessibilityRole", (nint)(delegate* unmanaged<nint, nint, nint>)&Role, "@@:");
        ObjC.AddMethod(cls, "accessibilitySubrole", (nint)(delegate* unmanaged<nint, nint, nint>)&Subrole, "@@:");
        ObjC.AddMethod(cls, "accessibilityRoleDescription", (nint)(delegate* unmanaged<nint, nint, nint>)&RoleDescription, "@@:");
        ObjC.AddMethod(cls, "accessibilityLabel", (nint)(delegate* unmanaged<nint, nint, nint>)&Label, "@@:");
        ObjC.AddMethod(cls, "accessibilityValue", (nint)(delegate* unmanaged<nint, nint, nint>)&Value, "@@:");
        ObjC.AddMethod(cls, "accessibilityMinValue", (nint)(delegate* unmanaged<nint, nint, nint>)&MinValue, "@@:");
        ObjC.AddMethod(cls, "accessibilityMaxValue", (nint)(delegate* unmanaged<nint, nint, nint>)&MaxValue, "@@:");
        ObjC.AddMethod(cls, "accessibilityHelp", (nint)(delegate* unmanaged<nint, nint, nint>)&Help, "@@:");
        ObjC.AddMethod(cls, "accessibilityIdentifier", (nint)(delegate* unmanaged<nint, nint, nint>)&Identifier, "@@:");
        ObjC.AddMethod(cls, "accessibilityFrame", (nint)(delegate* unmanaged<nint, nint, CGRect>)&Frame, Rect + "@:");
        ObjC.AddMethod(cls, "accessibilityWindow", (nint)(delegate* unmanaged<nint, nint, nint>)&Window, "@@:");
        ObjC.AddMethod(cls, "accessibilityTopLevelUIElement", (nint)(delegate* unmanaged<nint, nint, nint>)&Window, "@@:");
        ObjC.AddMethod(cls, "accessibilityTitleUIElement", (nint)(delegate* unmanaged<nint, nint, nint>)&TitleUIElement, "@@:");
        ObjC.AddMethod(cls, "accessibilityLinkedUIElements", (nint)(delegate* unmanaged<nint, nint, nint>)&LinkedUIElements, "@@:");
        ObjC.AddMethod(cls, "accessibilityServesAsTitleForUIElements", (nint)(delegate* unmanaged<nint, nint, nint>)&ServesAsTitleFor, "@@:");
        ObjC.AddMethod(cls, "accessibilityIndex", (nint)(delegate* unmanaged<nint, nint, nint>)&Index, "q@:");
        ObjC.AddMethod(cls, "accessibilityDisclosureLevel", (nint)(delegate* unmanaged<nint, nint, nint>)&DisclosureLevel, "q@:");
        ObjC.AddMethod(cls, "isAccessibilityElement", (nint)(delegate* unmanaged<nint, nint, byte>)&IsElement, b + "@:");
        ObjC.AddMethod(cls, "isAccessibilityEnabled", (nint)(delegate* unmanaged<nint, nint, byte>)&IsEnabled, b + "@:");
        ObjC.AddMethod(cls, "isAccessibilityFocused", (nint)(delegate* unmanaged<nint, nint, byte>)&IsFocused, b + "@:");
        ObjC.AddMethod(cls, "isAccessibilitySelected", (nint)(delegate* unmanaged<nint, nint, byte>)&IsSelected, b + "@:");
        ObjC.AddMethod(cls, "isAccessibilityExpanded", (nint)(delegate* unmanaged<nint, nint, byte>)&IsExpanded, b + "@:");
        ObjC.AddMethod(cls, "isAccessibilityDisclosed", (nint)(delegate* unmanaged<nint, nint, byte>)&IsExpanded, b + "@:");
        ObjC.AddMethod(cls, "isAccessibilityProtectedContent", (nint)(delegate* unmanaged<nint, nint, byte>)&IsProtected, b + "@:");
        ObjC.AddMethod(cls, "setAccessibilityFocused:", (nint)(delegate* unmanaged<nint, nint, byte, void>)&SetFocused, "v@:" + b);
        ObjC.AddMethod(cls, "setAccessibilitySelected:", (nint)(delegate* unmanaged<nint, nint, byte, void>)&SetSelected, "v@:" + b);
        ObjC.AddMethod(cls, "setAccessibilityExpanded:", (nint)(delegate* unmanaged<nint, nint, byte, void>)&SetExpanded, "v@:" + b);
        ObjC.AddMethod(cls, "setAccessibilityDisclosed:", (nint)(delegate* unmanaged<nint, nint, byte, void>)&SetExpanded, "v@:" + b);
        ObjC.AddMethod(cls, "setAccessibilityValue:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&SetValue, "v@:@");
        ObjC.AddMethod(cls, "accessibilityPerformPress", (nint)(delegate* unmanaged<nint, nint, byte>)&Press, b + "@:");
        ObjC.AddMethod(cls, "accessibilityPerformIncrement", (nint)(delegate* unmanaged<nint, nint, byte>)&Increment, b + "@:");
        ObjC.AddMethod(cls, "accessibilityPerformDecrement", (nint)(delegate* unmanaged<nint, nint, byte>)&Decrement, b + "@:");
        ObjC.AddMethod(cls, "accessibilityPerformScrollToVisible", (nint)(delegate* unmanaged<nint, nint, byte>)&ScrollToVisible, b + "@:");
        ObjC.AddMethod(cls, "accessibilityHitTest:", (nint)(delegate* unmanaged<nint, nint, CGPoint, nint>)&ElementHitTest, "@@:" + Point);
        ObjC.AddMethod(cls, "isAccessibilitySelectorAllowed:", (nint)(delegate* unmanaged<nint, nint, nint, byte>)&SelectorAllowed, b + "@::");
        RegisterTextAndTable(cls);
        ObjC.RegisterClassPair(cls);
        s_elementClass = cls;

        // The content view: not an element itself; its children are the elements of the window.
        ObjC.AddMethod(viewClass, "accessibilityChildren", (nint)(delegate* unmanaged<nint, nint, nint>)&ViewChildren, "@@:");
        ObjC.AddMethod(viewClass, "accessibilityHitTest:", (nint)(delegate* unmanaged<nint, nint, CGPoint, nint>)&ViewHitTest, "@@:" + Point);
        ObjC.AddMethod(viewClass, "accessibilityFocusedUIElement", (nint)(delegate* unmanaged<nint, nint, nint>)&ViewFocused, "@@:");
    }

    // ---------------------------------------------------------------------------------------------------------
    // Elements
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The element of a node (created on first use, kept until the node goes away).</summary>
    private nint ElementOf(PlatformAccessibleNode node)
    {
        if (!_byId.TryGetValue(node.Id, out nint element))
        {
            element = ObjC.Send(ObjC.Send(s_elementClass, "alloc"), "init");
            _byId[node.Id] = element;
            s_elements[element] = (this, node.Id);
        }

        return element;
    }

    /// <summary>The tree activated with its first snapshot (AppKit asks for the content of the window).</summary>
    private PlatformAccessibilityTree? ActiveTree()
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
    ///  Whether a node is an accessibility element: the containers without a name or a role of their own (panels) are
    ///  ignored and their children belong to the next element up.
    /// </summary>
    internal static bool IsElementNode(PlatformAccessibleNode node)
        => node.Parent is not null
            && (PlatformAccessibilityMapping.IsImportant(node)
                || node.Role is AccessibleRole.List or AccessibleRole.Outline or AccessibleRole.Table or AccessibleRole.PageTabList
                    or AccessibleRole.MenuBar or AccessibleRole.MenuPopup or AccessibleRole.ToolBar or AccessibleRole.StatusBar
                || (node.Role is AccessibleRole.Grouping && !string.IsNullOrEmpty(node.Name)));

    /// <summary>The elements of the children of a node, the children of ignored containers in their place.</summary>
    private nint ChildArray(PlatformAccessibleNode node)
    {
        List<nint> elements = [];
        Collect(node);
        return Array(elements);

        void Collect(PlatformAccessibleNode parent)
        {
            foreach (PlatformAccessibleNode child in parent.Children)
            {
                if (IsElementNode(child))
                {
                    elements.Add(ElementOf(child));
                }
                else
                {
                    Collect(child);
                }
            }
        }
    }

    /// <summary>The element of the nearest element ancestor, or the content view.</summary>
    private nint ParentElement(PlatformAccessibleNode node)
    {
        for (PlatformAccessibleNode? parent = node.Parent; parent is not null; parent = parent.Parent)
        {
            if (IsElementNode(parent))
            {
                return ElementOf(parent);
            }
        }

        return _window.View;
    }

    private static nint Array(List<nint> elements)
    {
        fixed (nint* items = CollectionsMarshal.AsSpan(elements))
        {
            return ObjC.Send(ObjC.Class("NSArray"), "arrayWithObjects:count:", (nint)items, elements.Count);
        }
    }

    private static nint Number(double value)
        => ((delegate* unmanaged<nint, nint, double, nint>)ObjC.MsgSend)(ObjC.Class("NSNumber"), ObjC.Sel("numberWithDouble:"), value);

    private static nint Integer(long value)
        => ((delegate* unmanaged<nint, nint, long, nint>)ObjC.MsgSend)(ObjC.Class("NSNumber"), ObjC.Sel("numberWithLongLong:"), value);

    /// <summary>The bounds of a node in AppKit screen coordinates.</summary>
    private CGRect ScreenFrame(PlatformAccessibleNode node)
    {
        Rectangle bounds = node.Bounds;
        Rectangle window = _window.Bounds;
        bounds.Offset(window.Location);
        return MacGeometry.ToCocoa(bounds, MacPlatform.PrimaryHeight);
    }

    /// <summary>The element under a point of the screen (AppKit coordinates), or the view.</summary>
    private nint HitTest(CGPoint point)
    {
        if (ActiveTree() is not { } tree)
        {
            return _window.View;
        }

        Point screen = MacGeometry.ToLogical(point, MacPlatform.PrimaryHeight);
        Rectangle window = _window.Bounds;
        PlatformAccessibleNode? node = tree.HitTest(new Point(screen.X - window.X, screen.Y - window.Y));
        while (node is not null && !IsElementNode(node))
        {
            node = node.Parent;
        }

        return node is null ? _window.View : ElementOf(node);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Events
    // ---------------------------------------------------------------------------------------------------------

    [DllImport(MacNative.AppKit)]
    private static extern void NSAccessibilityPostNotification(nint element, nint notification);

    [DllImport(MacNative.AppKit)]
    private static extern void NSAccessibilityPostNotificationWithUserInfo(nint element, nint notification, nint userInfo);

    [DllImport(MacNative.AppKit)]
    private static extern nint NSAccessibilityRoleDescription(nint role, nint subrole);

    private static void Post(nint element, string notification)
    {
        using AutoreleasePool pool = new();
        NSAccessibilityPostNotification(element, ObjC.NSString(notification));
    }

    void IPlatformAccessibility.RaiseEvent(PlatformAccessibilityEvent e)
    {
        PlatformAccessibleNode node = e.Node;
        if (e.Kind is PlatformAccessibilityEventKind.Announcement or PlatformAccessibilityEventKind.Alert)
        {
            if ((e.Text ?? node.Label) is { Length: > 0 } text)
            {
                using AutoreleasePool pool = new();
                nint keys = Array([ObjC.NSString("AXAnnouncementKey"), ObjC.NSString("AXPriorityKey")]);
                nint values = Array([ObjC.NSString(text), Integer(e.Important || e.Kind == PlatformAccessibilityEventKind.Alert ? 90 : 50)]);
                nint info = ObjC.Send(ObjC.Class("NSDictionary"), "dictionaryWithObjects:forKeys:", values, keys);
                NSAccessibilityPostNotificationWithUserInfo(ObjC.Send(ObjC.Class("NSApplication"), "sharedApplication"), ObjC.NSString("AXAnnouncementRequested"), info);
            }

            return;
        }

        bool isElement = IsElementNode(node);
        nint element = isElement ? ElementOf(node) : _window.View;
        switch (e.Kind)
        {
            case PlatformAccessibilityEventKind.FocusChanged:
                Post(element, "AXFocusedUIElementChanged");
                break;
            case PlatformAccessibilityEventKind.NameChanged:
                Post(element, "AXTitleChanged");
                break;
            case PlatformAccessibilityEventKind.ValueChanged:
                Post(element, "AXValueChanged");
                break;
            case PlatformAccessibilityEventKind.StateChanged:
                if ((e.ChangedStates & (AccessibleStates.Checked | AccessibleStates.Mixed)) != 0)
                {
                    Post(element, "AXValueChanged");
                }

                if ((e.ChangedStates & AccessibleStates.Expanded) != 0)
                {
                    Post(element, node.IsExpanded ? "AXRowExpanded" : "AXRowCollapsed");
                }

                break;
            case PlatformAccessibilityEventKind.SelectionChanged:
                Post(node.Parent is { } parent ? ParentElement(node) : element, "AXSelectedChildrenChanged");
                break;
            case PlatformAccessibilityEventKind.StructureChanged:
                Prune();
                Post(element, "AXLayoutChanged");
                break;
            case PlatformAccessibilityEventKind.Scrolled:
                Post(element, "AXLayoutChanged");
                break;
            case PlatformAccessibilityEventKind.TextSelectionChanged:
                Post(element, "AXSelectedTextChanged");
                break;
        }
    }

    /// <summary>Releases the elements of the nodes that left the tree.</summary>
    private void Prune()
    {
        if (Tree is not { } tree)
        {
            return;
        }

        List<int>? gone = null;
        foreach (int id in _byId.Keys)
        {
            if (tree.Find(id) is null)
            {
                (gone ??= []).Add(id);
            }
        }

        if (gone is null)
        {
            return;
        }

        foreach (int id in gone)
        {
            nint element = _byId[id];
            _byId.Remove(id);
            s_elements.Remove(element);
            Post(element, "AXUIElementDestroyed");
            ObjC.Release(element);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Content view methods
    // ---------------------------------------------------------------------------------------------------------

    private static MacAccessibility? OfView(nint view)
        => MacClasses.Views.TryGetValue(view, out MacWindow? window) && !window.IsDisposed ? window.AccessibilityBridge : null;

    [UnmanagedCallersOnly]
    private static nint ViewChildren(nint self, nint sel)
    {
        try
        {
            if (OfView(self) is { } bridge && bridge.ActiveTree()?.Root is { } root)
            {
                return bridge.ChildArray(root);
            }
        }
        catch (Exception)
        {
        }

        return Array([]);
    }

    [UnmanagedCallersOnly]
    private static nint ViewHitTest(nint self, nint sel, CGPoint point)
    {
        try
        {
            return OfView(self) is { } bridge ? bridge.HitTest(point) : self;
        }
        catch (Exception)
        {
            return self;
        }
    }

    [UnmanagedCallersOnly]
    private static nint ViewFocused(nint self, nint sel)
    {
        try
        {
            if (OfView(self) is { } bridge && bridge.ActiveTree()?.Focused is { } focused)
            {
                PlatformAccessibleNode? node = focused;
                while (node is not null && !IsElementNode(node))
                {
                    node = node.Parent;
                }

                if (node is not null)
                {
                    return bridge.ElementOf(node);
                }
            }
        }
        catch (Exception)
        {
        }

        return self;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Element methods
    // ---------------------------------------------------------------------------------------------------------

    private static T With<T>(nint self, Func<MacAccessibility, PlatformAccessibleNode, T> func, T fallback)
    {
        try
        {
            if (s_elements.TryGetValue(self, out (MacAccessibility Owner, int Id) entry) && entry.Owner.Tree?.Find(entry.Id) is { } node)
            {
                return func(entry.Owner, node);
            }
        }
        catch (Exception)
        {
        }

        return fallback;
    }

    private static byte Bool(bool value) => value ? (byte)1 : (byte)0;

    private static bool Perform(MacAccessibility owner, PlatformAccessibleNode node, PlatformAccessibleAction action, string? text = null, double value = 0)
        => owner.Tree?.Perform(node.Id, action, text, value) == true;

    [UnmanagedCallersOnly]
    private static nint Parent(nint self, nint sel) => With(self, (o, n) => o.ParentElement(n), 0);

    [UnmanagedCallersOnly]
    private static nint Children(nint self, nint sel) => With(self, (o, n) => o.ChildArray(n), 0);

    // The relations: the label of a control (VoiceOver reads it as the title), the controls a label names, the
    // elements a control controls (a combo box's list, a tab's page).
    [UnmanagedCallersOnly]
    private static nint TitleUIElement(nint self, nint sel)
        => With(self, (o, n) => n.GetRelated(PlatformAccessibleRelationType.LabelledBy).FirstOrDefault(IsElementNode) is { } label ? o.ElementOf(label) : 0, 0);

    [UnmanagedCallersOnly]
    private static nint LinkedUIElements(nint self, nint sel) => With(self, (o, n) => Related(o, n, PlatformAccessibleRelationType.ControllerFor), 0);

    [UnmanagedCallersOnly]
    private static nint ServesAsTitleFor(nint self, nint sel) => With(self, (o, n) => Related(o, n, PlatformAccessibleRelationType.LabelFor), 0);

    private static nint Related(MacAccessibility o, PlatformAccessibleNode n, PlatformAccessibleRelationType type)
    {
        List<nint> elements = [];
        foreach (PlatformAccessibleNode target in n.GetRelated(type))
        {
            if (IsElementNode(target))
            {
                elements.Add(o.ElementOf(target));
            }
        }

        return Array(elements);
    }

    [UnmanagedCallersOnly]
    private static nint SelectedChildren(nint self, nint sel) => With(self, (o, n) =>
    {
        List<nint> selected = [];
        foreach (PlatformAccessibleNode child in n.Children)
        {
            if (child.IsSelected && IsElementNode(child))
            {
                selected.Add(o.ElementOf(child));
            }
        }

        return Array(selected);
    }, 0);

    [UnmanagedCallersOnly]
    private static nint Role(nint self, nint sel) => With(self, (o, n) => ObjC.NSString(PlatformAccessibilityMapping.MacRole(n)), 0);

    [UnmanagedCallersOnly]
    private static nint Subrole(nint self, nint sel) => With(self, (o, n) => ObjC.NSString(PlatformAccessibilityMapping.MacSubrole(n)), 0);

    [UnmanagedCallersOnly]
    private static nint RoleDescription(nint self, nint sel) => With(self, (o, n) =>
    {
        if (PlatformAccessibilityMapping.AndroidRoleDescription(n) is { } custom && n.Role is AccessibleRole.Outline or AccessibleRole.OutlineItem)
        {
            return ObjC.NSString(custom.ToLowerInvariant());
        }

        return NSAccessibilityRoleDescription(ObjC.NSString(PlatformAccessibilityMapping.MacRole(n)), ObjC.NSString(PlatformAccessibilityMapping.MacSubrole(n)));
    }, 0);

    [UnmanagedCallersOnly]
    private static nint Label(nint self, nint sel) => With(self, (o, n) => ObjC.NSString(string.IsNullOrEmpty(n.Name) && !PlatformAccessibilityMapping.IsEditableText(n) ? n.Value : n.Name), 0);

    [UnmanagedCallersOnly]
    private static nint Value(nint self, nint sel) => With(self, (o, n) =>
    {
        if (n.Role is AccessibleRole.CheckButton or AccessibleRole.RadioButton)
        {
            return Integer((n.States & AccessibleStates.Mixed) != 0 ? 2 : n.IsChecked ? 1 : 0);
        }

        if (n.Role is AccessibleRole.PageTab)
        {
            return Integer(n.IsSelected ? 1 : 0);
        }

        if (n.Range is { } range)
        {
            return Number(range.Current);
        }

        if (n.IsPassword)
        {
            return ObjC.NSString(PlatformAccessibilityMapping.SpokenValue(n) ?? string.Empty);
        }

        return n.Role is AccessibleRole.StaticText ? 0 : ObjC.NSString(n.Value);
    }, 0);

    [UnmanagedCallersOnly]
    private static nint MinValue(nint self, nint sel) => With(self, (o, n) => n.Range is { } range ? Number(range.Minimum) : 0, 0);

    [UnmanagedCallersOnly]
    private static nint MaxValue(nint self, nint sel) => With(self, (o, n) => n.Range is { } range ? Number(range.Maximum) : 0, 0);

    [UnmanagedCallersOnly]
    private static nint Help(nint self, nint sel) => With(self, (o, n) => ObjC.NSString(n.Description ?? n.Help), 0);

    [UnmanagedCallersOnly]
    private static nint Identifier(nint self, nint sel) => With(self, (o, n) => ObjC.NSString(n.AutomationId), 0);

    [UnmanagedCallersOnly]
    private static CGRect Frame(nint self, nint sel) => With(self, (o, n) => o.ScreenFrame(n), default);

    [UnmanagedCallersOnly]
    private static nint Window(nint self, nint sel) => With(self, (o, n) => o._window.NativeHandle, 0);

    [UnmanagedCallersOnly]
    private static nint Index(nint self, nint sel) => With(self, (o, n) => (nint)Math.Max(0,
        n.Role == AccessibleRole.Row && PlatformAccessibilityTable.RowIndex(n) is >= 0 and int row ? row
        : n.ItemPosition.Index >= 0 ? n.ItemPosition.Index : n.IndexInParent), 0);

    [UnmanagedCallersOnly]
    private static nint DisclosureLevel(nint self, nint sel) => With(self, (o, n) => (nint)(n.Role is AccessibleRole.OutlineItem ? PlatformAccessibilityMapping.Level(n) - 1 : 0), 0);

    [UnmanagedCallersOnly]
    private static byte IsElement(nint self, nint sel) => With(self, (o, n) => Bool(IsElementNode(n)), (byte)0);

    [UnmanagedCallersOnly]
    private static byte IsEnabled(nint self, nint sel) => With(self, (o, n) => Bool(n.IsEnabled), (byte)0);

    [UnmanagedCallersOnly]
    private static byte IsFocused(nint self, nint sel) => With(self, (o, n) => Bool(n.IsFocused), (byte)0);

    [UnmanagedCallersOnly]
    private static byte IsSelected(nint self, nint sel) => With(self, (o, n) => Bool(n.IsSelected), (byte)0);

    [UnmanagedCallersOnly]
    private static byte IsExpanded(nint self, nint sel) => With(self, (o, n) => Bool(n.IsExpanded), (byte)0);

    [UnmanagedCallersOnly]
    private static byte IsProtected(nint self, nint sel) => With(self, (o, n) => Bool(n.IsPassword), (byte)0);

    [UnmanagedCallersOnly]
    private static void SetFocused(nint self, nint sel, byte value)
        => With(self, (o, n) => value != 0 && Perform(o, n, PlatformAccessibleAction.Focus), false);

    [UnmanagedCallersOnly]
    private static void SetSelected(nint self, nint sel, byte value)
        => With(self, (o, n) => Perform(o, n, value != 0 ? PlatformAccessibleAction.Select : PlatformAccessibleAction.RemoveFromSelection), false);

    [UnmanagedCallersOnly]
    private static void SetExpanded(nint self, nint sel, byte value)
        => With(self, (o, n) => Perform(o, n, value != 0 ? PlatformAccessibleAction.Expand : PlatformAccessibleAction.Collapse), false);

    [UnmanagedCallersOnly]
    private static void SetValue(nint self, nint sel, nint value) => With(self, (o, n) =>
    {
        if (value == 0)
        {
            return false;
        }

        if (ObjC.IsKindOf(value, "NSNumber"))
        {
            double number = ((delegate* unmanaged<nint, nint, double>)ObjC.MsgSend)(value, ObjC.Sel("doubleValue"));
            return (n.Actions & PlatformAccessibleActions.SetRangeValue) != 0
                ? Perform(o, n, PlatformAccessibleAction.SetRangeValue, value: number)
                : Perform(o, n, PlatformAccessibleAction.SetValue, number.ToString(Globalization.CultureInfo.CurrentCulture));
        }

        string? text = ObjC.IsKindOf(value, "NSString") ? ObjC.ToManagedString(value) : ObjC.ToManagedString(ObjC.Send(value, "description"));
        return Perform(o, n, PlatformAccessibleAction.SetValue, text);
    }, false);

    [UnmanagedCallersOnly]
    private static byte Press(nint self, nint sel)
        => With(self, (o, n) => Bool(PlatformAccessibilityMapping.ClickAction(n) is { } action && o.Tree?.PerformLater(n.Id, action) == true), (byte)0);

    [UnmanagedCallersOnly]
    private static byte Increment(nint self, nint sel) => With(self, (o, n) => Bool(Step(o, n, +1)), (byte)0);

    [UnmanagedCallersOnly]
    private static byte Decrement(nint self, nint sel) => With(self, (o, n) => Bool(Step(o, n, -1)), (byte)0);

    private static bool Step(MacAccessibility owner, PlatformAccessibleNode node, int direction)
    {
        if (node.Range is { } range && (node.Actions & PlatformAccessibleActions.SetRangeValue) != 0)
        {
            double step = range.SmallChange > 0 ? range.SmallChange : 1;
            return Perform(owner, node, PlatformAccessibleAction.SetRangeValue, value: Math.Clamp(range.Current + direction * step, range.Minimum, range.Maximum));
        }

        return Perform(owner, node, direction > 0 ? PlatformAccessibleAction.ScrollLineForward : PlatformAccessibleAction.ScrollLineBackward);
    }

    [UnmanagedCallersOnly]
    private static byte ScrollToVisible(nint self, nint sel) => With(self, (o, n) => Bool(Perform(o, n, PlatformAccessibleAction.ScrollIntoView)), (byte)0);

    [UnmanagedCallersOnly]
    private static nint ElementHitTest(nint self, nint sel, CGPoint point) => With(self, (o, n) => o.HitTest(point), self);

    [UnmanagedCallersOnly]
    private static byte SelectorAllowed(nint self, nint sel, nint selector) => With(self, (o, n) =>
    {
        PlatformAccessibleActions actions = n.Actions;
        string? name = Marshal.PtrToStringUTF8(sel_getName(selector));
        bool allowed = TextOrTableSelectorAllowed(n, name) ?? name switch
        {
            "accessibilityPerformPress" => PlatformAccessibilityMapping.ClickAction(n) is not (null or PlatformAccessibleAction.Focus),
            "accessibilityPerformIncrement" or "accessibilityPerformDecrement" => n.Range is not null && (actions & PlatformAccessibleActions.SetRangeValue) != 0,
            "setAccessibilityValue:" => (actions & (PlatformAccessibleActions.SetValue | PlatformAccessibleActions.SetRangeValue)) != 0,
            "setAccessibilityFocused:" => (actions & PlatformAccessibleActions.Focus) != 0,
            "setAccessibilitySelected:" => (actions & PlatformAccessibleActions.Select) != 0,
            "setAccessibilityExpanded:" or "setAccessibilityDisclosed:" => (actions & (PlatformAccessibleActions.Expand | PlatformAccessibleActions.Collapse)) != 0,
            "accessibilityPerformScrollToVisible" => (actions & PlatformAccessibleActions.ScrollIntoView) != 0,
            "accessibilityMinValue" or "accessibilityMaxValue" => n.Range is not null,
            "accessibilityDisclosureLevel" or "isAccessibilityExpanded" or "isAccessibilityDisclosed" => n.Role is AccessibleRole.OutlineItem || (actions & (PlatformAccessibleActions.Expand | PlatformAccessibleActions.Collapse)) != 0,
            _ => true,
        };
        return Bool(allowed);
    }, (byte)1);

    [DllImport("/usr/lib/libobjc.A.dylib")]
    private static extern nint sel_getName(nint selector);
}
