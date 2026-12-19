// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Windows.Forms.Platform.Win32.Interop;

namespace System.Windows.Forms.Platform.Win32;

/// <summary>
///  The UI Automation provider of a <see cref="Win32Window"/> (Narrator, NVDA, JAWS, Windows Magnifier, UI tests):
///  WM_GETOBJECT(UiaRootObjectId) returns the root fragment through UiaReturnRawElementProvider, which activates the
///  accessibility tree of the window; every node of the tree is a fragment (<see cref="UiaElement"/>) with the patterns
///  its actions allow, and the tree events are raised with UiaRaiseAutomationEvent and friends.
/// </summary>
/// <remarks>
///  UI Automation calls the provider on its own threads (ProviderOptions_ServerSideProvider without COM threading):
///  the elements read the immutable snapshots of <see cref="PlatformAccessibilityTree"/> and queue the actions on the
///  UI thread, so a busy or modal UI thread never blocks a screen reader.
/// </remarks>
internal sealed unsafe partial class Win32Accessibility : IPlatformAccessibility
{
    private readonly Win32Window _window;
    private readonly Dictionary<int, UiaElement> _elements = [];
    private UiaElement? _root;

    internal Win32Accessibility(Win32Window window) => _window = window;

    internal PlatformAccessibilityTree? Tree { get; private set; }

    internal nint Hwnd => _window.Hwnd;

    internal float Scale => _window.Scale;

    void IPlatformAccessibility.Attach(PlatformAccessibilityTree tree) => Tree = tree;

    void IPlatformAccessibility.Detach()
    {
        Tree?.Deactivate();
        if (_window.Hwnd != 0 && _root is not null)
        {
            // Releases the references UI Automation holds on the provider of the window.
            UiaCore.UiaReturnRawElementProvider(_window.Hwnd, 0, 0, 0);
        }

        lock (_elements)
        {
            foreach (UiaElement element in _elements.Values)
            {
                nint unknown = ComObjects.GetInterfacePointer<IRawElementProviderSimple>(element);
                UiaCore.UiaDisconnectProvider(unknown);
                Marshal.Release(unknown);
            }

            _elements.Clear();
        }

        _root = null;
    }

    /// <summary>WM_GETOBJECT: returns the root provider for UiaRootObjectId, 0 (not handled) otherwise.</summary>
    internal nint OnGetObject(nint hwnd, nint wParam, nint lParam)
    {
        if ((int)lParam != Uia.UiaRootObjectId || Tree is not { } tree)
        {
            return 0;
        }

        tree.Activate();
        tree.WaitForSnapshot(TimeSpan.FromSeconds(1));
        if (tree.Root is null)
        {
            return 0;
        }

        nint provider = ComObjects.GetInterfacePointer<IRawElementProviderSimple>(Root);
        try
        {
            return UiaCore.UiaReturnRawElementProvider(hwnd, wParam, lParam, provider);
        }
        finally
        {
            Marshal.Release(provider);
        }
    }

    internal UiaElement Root => _root ??= new UiaElement(this, isRoot: true, 0);

    /// <summary>The element of a node (the root element for the root of the tree).</summary>
    internal UiaElement? ElementOf(PlatformAccessibleNode? node)
    {
        if (node is null)
        {
            return null;
        }

        if (node.Parent is null)
        {
            return Root;
        }

        lock (_elements)
        {
            if (!_elements.TryGetValue(node.Id, out UiaElement? element))
            {
                if (_elements.Count > 256 && _elements.Count > 2 * (Tree?.Count ?? 0))
                {
                    // Forget the elements of nodes that are gone (their next call answers ELEMENTNOTAVAILABLE anyway).
                    foreach (int id in _elements.Keys.ToArray())
                    {
                        if (Tree?.Find(id) is null)
                        {
                            _elements.Remove(id);
                        }
                    }
                }

                element = new UiaElement(this, isRoot: false, node.Id);
                _elements[node.Id] = element;
            }

            return element;
        }
    }

    /// <summary>An AddRef'ed interface pointer of the element of <paramref name="node"/>, or 0.</summary>
    internal nint PointerOf<T>(PlatformAccessibleNode? node)
        => ElementOf(node) is { } element ? ComObjects.GetInterfacePointer<T>(element) : 0;

    /// <summary>The bounds of a node in physical screen pixels.</summary>
    internal UiaRect ScreenRect(PlatformAccessibleNode node)
    {
        // Device bounds from the form's origin, which is before the window by the invisible margin.
        Rectangle device = node.GetDeviceBounds(Scale);
        Point origin = _window.SurfaceOriginOnScreen();
        return new UiaRect { left = device.X + origin.X, top = device.Y + origin.Y, width = device.Width, height = device.Height };
    }

    /// <summary>The node at a physical screen point.</summary>
    internal PlatformAccessibleNode? NodeAt(double x, double y)
    {
        Point p = _window.ScreenToSurface(new Point((int)Math.Floor(x), (int)Math.Floor(y)));
        return Tree?.HitTest(PlatformAccessibilityTree.FromDevice(p, Scale));
    }

    // ---------------------------------------------------------------------------------------------------------
    // Events
    // ---------------------------------------------------------------------------------------------------------

    void IPlatformAccessibility.RaiseEvent(PlatformAccessibilityEvent e)
    {
        if (_window.Hwnd == 0 || UiaCore.UiaClientsAreListening() == 0)
        {
            return;
        }

        PlatformAccessibleNode node = e.Node;
        nint provider = PointerOf<IRawElementProviderSimple>(node);
        if (provider == 0)
        {
            return;
        }

        try
        {
            switch (e.Kind)
            {
                case PlatformAccessibilityEventKind.FocusChanged:
                    UiaCore.UiaRaiseAutomationEvent(provider, Uia.AutomationFocusChangedEvent);
                    break;
                case PlatformAccessibilityEventKind.NameChanged:
                    RaiseProperty(provider, Uia.NameProperty, VARIANT.FromString(node.Name ?? string.Empty));
                    break;
                case PlatformAccessibilityEventKind.ValueChanged:
                    if (node.Range is { } range)
                    {
                        RaiseProperty(provider, Uia.RangeValueValueProperty, VARIANT.FromDouble(range.Current));
                    }
                    else if (node.Value is { } value)
                    {
                        RaiseProperty(provider, Uia.ValueValueProperty, VARIANT.FromString(value));
                    }

                    if (node.Text is not null)
                    {
                        UiaCore.UiaRaiseAutomationEvent(provider, UiaText.Text_TextChangedEvent);
                    }

                    break;
                case PlatformAccessibilityEventKind.StateChanged:
                    if ((e.ChangedStates & (AccessibleStates.Checked | AccessibleStates.Mixed)) != 0)
                    {
                        RaiseProperty(provider, Uia.ToggleStateProperty, VARIANT.FromInt(Win32UiaMapping.ToggleState(node.States)));
                    }

                    if ((e.ChangedStates & (AccessibleStates.Expanded | AccessibleStates.Collapsed)) != 0)
                    {
                        RaiseProperty(provider, Uia.ExpandCollapseStateProperty, VARIANT.FromInt(Win32UiaMapping.ExpandCollapseState(node.States)));
                    }

                    if ((e.ChangedStates & AccessibleStates.Unavailable) != 0)
                    {
                        RaiseProperty(provider, Uia.IsEnabledProperty, VARIANT.FromBool(node.IsEnabled));
                    }

                    if ((e.ChangedStates & AccessibleStates.Selected) != 0)
                    {
                        RaiseProperty(provider, Uia.SelectionItemIsSelectedProperty, VARIANT.FromBool(node.IsSelected));
                    }

                    if ((e.ChangedStates & AccessibleStates.Offscreen) != 0)
                    {
                        RaiseProperty(provider, Uia.IsOffscreenProperty, VARIANT.FromBool(node.IsOffscreen));
                    }

                    break;
                case PlatformAccessibilityEventKind.SelectionChanged:
                    UiaCore.UiaRaiseAutomationEvent(provider, Uia.SelectionItem_ElementSelectedEvent);
                    break;
                case PlatformAccessibilityEventKind.StructureChanged:
                    int* runtimeId = stackalloc int[2] { Uia.UiaAppendRuntimeId, node.Id };
                    UiaCore.UiaRaiseStructureChangedEvent(provider, Uia.ChildrenInvalidated, runtimeId, 2);
                    break;
                case PlatformAccessibilityEventKind.Scrolled:
                    if (node.Scroll is { } scroll)
                    {
                        RaiseProperty(provider, Uia.ScrollVerticalScrollPercentProperty, VARIANT.FromDouble(scroll.VerticalPercent));
                        RaiseProperty(provider, Uia.ScrollHorizontalScrollPercentProperty, VARIANT.FromDouble(scroll.HorizontalPercent));
                    }

                    break;
                case PlatformAccessibilityEventKind.Alert:
                    UiaCore.UiaRaiseAutomationEvent(provider, Uia.SystemAlertEvent);
                    break;
                case PlatformAccessibilityEventKind.TextSelectionChanged:
                    UiaCore.UiaRaiseAutomationEvent(provider, UiaText.Text_TextSelectionChangedEvent);
                    break;
                case PlatformAccessibilityEventKind.Announcement:
                    if (UiaCore.RaiseNotificationEvent(provider, Uia.NotificationKind_Other,
                        e.Important ? Uia.NotificationProcessing_ImportantAll : Uia.NotificationProcessing_All, e.Text ?? node.Label, "WinFormsNT") != 0)
                    {
                        UiaCore.UiaRaiseAutomationEvent(provider, Uia.LiveRegionChangedEvent);
                    }

                    break;
            }
        }
        finally
        {
            Marshal.Release(provider);
        }

        static void RaiseProperty(nint provider, int property, VARIANT newValue)
        {
            UiaCore.UiaRaiseAutomationPropertyChangedEvent(provider, property, VARIANT.Empty, newValue);
            if (newValue.vt == VARIANT.VT_BSTR)
            {
                Marshal.FreeBSTR(newValue.data1);
            }
        }
    }
}

/// <summary>
///  A UI Automation fragment for one node of the accessibility tree (the fragment root for the root node). The patterns
///  are implemented by the same object; <see cref="GetPatternProvider"/> answers those the node supports.
/// </summary>
[GeneratedComClass]
internal sealed unsafe partial class UiaElement :
    IRawElementProviderSimple,
    IRawElementProviderFragment,
    IRawElementProviderFragmentRoot,
    IInvokeProvider,
    IToggleProvider,
    IValueProvider,
    IExpandCollapseProvider,
    ISelectionItemProvider,
    ISelectionProvider,
    IRangeValueProvider,
    IScrollProvider,
    IScrollItemProvider
{
    private readonly Win32Accessibility _owner;
    private readonly bool _isRoot;
    private readonly int _id;

    internal UiaElement(Win32Accessibility owner, bool isRoot, int id)
    {
        _owner = owner;
        _isRoot = isRoot;
        _id = id;
    }

    private PlatformAccessibleNode? Node => _isRoot ? _owner.Tree?.Root : _owner.Tree?.Find(_id);

    private static int Write(nint* result, nint value)
    {
        *result = value;
        return Uia.S_OK;
    }

    private int Perform(PlatformAccessibleAction action, string? text = null, double value = 0)
    {
        PlatformAccessibleNode? node = Node;
        if (node is null || _owner.Tree is not { } tree)
        {
            return Uia.UIA_E_ELEMENTNOTAVAILABLE;
        }

        if (!node.IsEnabled)
        {
            return Uia.UIA_E_ELEMENTNOTENABLED;
        }

        return tree.Perform(node.Id, action, text, value) ? Uia.S_OK : Uia.UIA_E_INVALIDOPERATION;
    }

    // ---------------------------------------------------------------------------------------------------------
    // IRawElementProviderSimple
    // ---------------------------------------------------------------------------------------------------------

    int IRawElementProviderSimple.get_ProviderOptions(int* options)
    {
        *options = Uia.ProviderOptions_ServerSideProvider;
        return Uia.S_OK;
    }

    int IRawElementProviderSimple.GetPatternProvider(int patternId, nint* provider)
    {
        *provider = 0;
        PlatformAccessibleNode? node = Node;
        if (node is null)
        {
            return Uia.UIA_E_ELEMENTNOTAVAILABLE;
        }

        if (TryGetExtraPattern(node, patternId, provider) || !Win32UiaMapping.SupportsPattern(node, patternId))
        {
            return Uia.S_OK;
        }

        *provider = patternId switch
        {
            Uia.InvokePattern => ComObjects.GetInterfacePointer<IInvokeProvider>(this),
            Uia.TogglePattern => ComObjects.GetInterfacePointer<IToggleProvider>(this),
            Uia.ValuePattern => ComObjects.GetInterfacePointer<IValueProvider>(this),
            Uia.ExpandCollapsePattern => ComObjects.GetInterfacePointer<IExpandCollapseProvider>(this),
            Uia.SelectionItemPattern => ComObjects.GetInterfacePointer<ISelectionItemProvider>(this),
            Uia.SelectionPattern => ComObjects.GetInterfacePointer<ISelectionProvider>(this),
            Uia.RangeValuePattern => ComObjects.GetInterfacePointer<IRangeValueProvider>(this),
            Uia.ScrollPattern => ComObjects.GetInterfacePointer<IScrollProvider>(this),
            Uia.ScrollItemPattern => ComObjects.GetInterfacePointer<IScrollItemProvider>(this),
            _ => 0,
        };
        return Uia.S_OK;
    }

    int IRawElementProviderSimple.GetPropertyValue(int propertyId, VARIANT* value)
    {
        *value = VARIANT.Empty;
        PlatformAccessibleNode? node = Node;
        if (node is null)
        {
            return Uia.UIA_E_ELEMENTNOTAVAILABLE;
        }

        *value = propertyId switch
        {
            Uia.ControlTypeProperty => VARIANT.FromInt(Win32UiaMapping.ControlType(node)),
            Uia.NameProperty => VARIANT.FromString(node.Name),
            Uia.AutomationIdProperty => VARIANT.FromString(node.AutomationId),
            Uia.ClassNameProperty => VARIANT.FromString(node.ClassName is null ? null : "WindowsForms10." + node.ClassName),
            Uia.HelpTextProperty => VARIANT.FromString(node.Help ?? node.Description),
            Uia.FullDescriptionProperty => VARIANT.FromString(node.Description),
            Uia.AccessKeyProperty => VARIANT.FromString(node.KeyboardShortcut),
            Uia.HasKeyboardFocusProperty => VARIANT.FromBool(node.IsFocused || (_owner.Tree?.Focused?.Id == node.Id)),
            Uia.IsKeyboardFocusableProperty => VARIANT.FromBool(node.IsFocusable),
            Uia.IsEnabledProperty => VARIANT.FromBool(node.IsEnabled),
            Uia.IsOffscreenProperty => VARIANT.FromBool(node.IsOffscreen),
            Uia.IsPasswordProperty => VARIANT.FromBool(node.IsPassword),
            Uia.IsControlElementProperty => VARIANT.FromBool(true),
            Uia.IsContentElementProperty => VARIANT.FromBool(true),
            Uia.ProcessIdProperty => VARIANT.FromInt(Environment.ProcessId),
            Uia.FrameworkIdProperty => VARIANT.FromString("WinForm"),
            Uia.PositionInSetProperty when node.ItemPosition.Index >= 0 => VARIANT.FromInt(node.ItemPosition.Index + 1),
            Uia.SizeOfSetProperty when node.ItemPosition.Count >= 0 => VARIANT.FromInt(node.ItemPosition.Count),
            Uia.LevelProperty when node.Role == AccessibleRole.OutlineItem => VARIANT.FromInt(Win32UiaMapping.Level(node)),
            Uia.LabeledByProperty when node.GetRelated(PlatformAccessibleRelationType.LabelledBy).FirstOrDefault() is { } label
                => VARIANT.FromUnknown(_owner.PointerOf<IRawElementProviderSimple>(label)),
            Uia.ControllerForProperty when node.GetRelated(PlatformAccessibleRelationType.ControllerFor).ToList() is { Count: > 0 } controlled
                => new VARIANT { vt = VARIANT.VT_ARRAY | VARIANT.VT_UNKNOWN, data1 = _owner.ElementArray(controlled) },
            _ => VARIANT.Empty,
        };
        return Uia.S_OK;
    }

    int IRawElementProviderSimple.get_HostRawElementProvider(nint* provider)
    {
        *provider = 0;
        return _isRoot && _owner.Hwnd != 0 ? UiaCore.UiaHostProviderFromHwnd(_owner.Hwnd, provider) : Uia.S_OK;
    }

    // ---------------------------------------------------------------------------------------------------------
    // IRawElementProviderFragment
    // ---------------------------------------------------------------------------------------------------------

    int IRawElementProviderFragment.Navigate(int direction, nint* fragment)
    {
        *fragment = 0;
        PlatformAccessibleNode? node = Node;
        if (node is null)
        {
            return Uia.UIA_E_ELEMENTNOTAVAILABLE;
        }

        PlatformAccessibleNode? target = direction switch
        {
            Uia.NavigateParent => _isRoot ? null : node.Parent,
            Uia.NavigateNextSibling => _isRoot ? null : node.NextSibling,
            Uia.NavigatePreviousSibling => _isRoot ? null : node.PreviousSibling,
            Uia.NavigateFirstChild => node.Children.Count > 0 ? node.Children[0] : null,
            Uia.NavigateLastChild => node.Children.Count > 0 ? node.Children[^1] : null,
            _ => null,
        };

        return Write(fragment, _owner.PointerOf<IRawElementProviderFragment>(target));
    }

    int IRawElementProviderFragment.GetRuntimeId(nint* runtimeId)
    {
        *runtimeId = 0;
        if (_isRoot)
        {
            return Uia.S_OK; // the host provider of the window gives it
        }

        nint array = OleAut32.SafeArrayCreateVector(OleAut32.VT_I4, 0, 2);
        int index = 0;
        int part = Uia.UiaAppendRuntimeId;
        OleAut32.SafeArrayPutElement(array, &index, &part);
        index = 1;
        part = _id;
        OleAut32.SafeArrayPutElement(array, &index, &part);
        *runtimeId = array;
        return Uia.S_OK;
    }

    int IRawElementProviderFragment.get_BoundingRectangle(UiaRect* rect)
    {
        *rect = default;
        PlatformAccessibleNode? node = Node;
        if (node is null)
        {
            return Uia.UIA_E_ELEMENTNOTAVAILABLE;
        }

        if (!_isRoot && !node.IsOffscreen)
        {
            *rect = _owner.ScreenRect(node);
        }

        return Uia.S_OK;
    }

    int IRawElementProviderFragment.GetEmbeddedFragmentRoots(nint* roots)
    {
        *roots = 0;
        return Uia.S_OK;
    }

    int IRawElementProviderFragment.SetFocus() => Perform(PlatformAccessibleAction.Focus);

    int IRawElementProviderFragment.get_FragmentRoot(nint* root)
        => Write(root, ComObjects.GetInterfacePointer<IRawElementProviderFragmentRoot>(_owner.Root));

    // ---------------------------------------------------------------------------------------------------------
    // IRawElementProviderFragmentRoot
    // ---------------------------------------------------------------------------------------------------------

    int IRawElementProviderFragmentRoot.ElementProviderFromPoint(double x, double y, nint* fragment)
        => Write(fragment, _owner.PointerOf<IRawElementProviderFragment>(_owner.NodeAt(x, y)));

    int IRawElementProviderFragmentRoot.GetFocus(nint* fragment)
    {
        PlatformAccessibleNode? focused = _owner.Tree?.Focused;
        return Write(fragment, focused is null || focused.Parent is null ? 0 : _owner.PointerOf<IRawElementProviderFragment>(focused));
    }

    // ---------------------------------------------------------------------------------------------------------
    // Patterns
    // ---------------------------------------------------------------------------------------------------------

    int IInvokeProvider.Invoke() => Perform(PlatformAccessibleAction.Invoke);

    int IToggleProvider.Toggle() => Perform(PlatformAccessibleAction.Toggle);

    int IToggleProvider.get_ToggleState(int* state)
    {
        *state = Node is { } node ? Win32UiaMapping.ToggleState(node.States) : 0;
        return Uia.S_OK;
    }

    int IValueProvider.SetValue(char* value) => Perform(PlatformAccessibleAction.SetValue, value is null ? string.Empty : new string(value));

    int IValueProvider.get_Value(nint* bstr)
    {
        PlatformAccessibleNode? node = Node;
        *bstr = Marshal.StringToBSTR(node is null || node.IsPassword ? string.Empty : node.Value ?? string.Empty);
        return Uia.S_OK;
    }

    int IValueProvider.get_IsReadOnly(int* readOnly)
    {
        *readOnly = Node is { } node && ((node.Actions & PlatformAccessibleActions.SetValue) == 0 || node.IsReadOnly) ? 1 : 0;
        return Uia.S_OK;
    }

    int IExpandCollapseProvider.Expand() => Perform(PlatformAccessibleAction.Expand);

    int IExpandCollapseProvider.Collapse() => Perform(PlatformAccessibleAction.Collapse);

    int IExpandCollapseProvider.get_ExpandCollapseState(int* state)
    {
        *state = Node is { } node ? Win32UiaMapping.ExpandCollapseState(node.States) : 3;
        return Uia.S_OK;
    }

    int ISelectionItemProvider.Select() => Perform(PlatformAccessibleAction.Select);

    int ISelectionItemProvider.AddToSelection()
        => Node is { IsSelected: true } ? Uia.S_OK : Perform((Node?.Actions & PlatformAccessibleActions.AddToSelection) != 0 ? PlatformAccessibleAction.AddToSelection : PlatformAccessibleAction.Select);

    int ISelectionItemProvider.RemoveFromSelection()
        => Node is { IsSelected: false } ? Uia.S_OK : Perform(PlatformAccessibleAction.RemoveFromSelection);

    int ISelectionItemProvider.get_IsSelected(int* selected)
    {
        *selected = Node is { IsSelected: true } ? 1 : 0;
        return Uia.S_OK;
    }

    int ISelectionItemProvider.get_SelectionContainer(nint* container)
    {
        PlatformAccessibleNode? parent = Node?.Parent;
        while (parent is not null && !Win32UiaMapping.IsSelectionContainer(parent.Role))
        {
            parent = parent.Parent;
        }

        return Write(container, _owner.PointerOf<IRawElementProviderSimple>(parent));
    }

    int ISelectionProvider.GetSelection(nint* selection)
    {
        List<PlatformAccessibleNode> selected = [];
        if (Node is { } node)
        {
            Collect(node, selected, 0);
        }

        nint array = OleAut32.SafeArrayCreateVector(OleAut32.VT_UNKNOWN, 0, (uint)selected.Count);
        for (int i = 0; i < selected.Count; i++)
        {
            nint item = _owner.PointerOf<IRawElementProviderSimple>(selected[i]);
            int index = i;
            OleAut32.SafeArrayPutElement(array, &index, (void*)item); // AddRefs the element
            Marshal.Release(item);
        }

        *selection = array;
        return Uia.S_OK;

        static void Collect(PlatformAccessibleNode node, List<PlatformAccessibleNode> selected, int depth)
        {
            foreach (PlatformAccessibleNode child in node.Children)
            {
                if (child.IsSelected)
                {
                    selected.Add(child);
                }

                // Tree nodes and grid rows: the selected items are deeper.
                if (depth < 16 && !child.IsControl && child.Children.Count > 0)
                {
                    Collect(child, selected, depth + 1);
                }
            }
        }
    }

    int ISelectionProvider.get_CanSelectMultiple(int* multiple)
    {
        *multiple = Node is { } node && (node.States & AccessibleStates.MultiSelectable) != 0 ? 1 : 0;
        return Uia.S_OK;
    }

    int ISelectionProvider.get_IsSelectionRequired(int* required)
    {
        *required = Node is { Role: AccessibleRole.PageTabList } ? 1 : 0;
        return Uia.S_OK;
    }

    int IRangeValueProvider.SetValue(double value) => Perform(PlatformAccessibleAction.SetRangeValue, value: value);

    int IRangeValueProvider.get_Value(double* value) => GetRange(value, r => r.Current);

    int IRangeValueProvider.get_IsReadOnly(int* readOnly)
    {
        *readOnly = Node is { } node && (node.Actions & PlatformAccessibleActions.SetRangeValue) == 0 ? 1 : 0;
        return Uia.S_OK;
    }

    int IRangeValueProvider.get_Maximum(double* value) => GetRange(value, r => r.Maximum);

    int IRangeValueProvider.get_Minimum(double* value) => GetRange(value, r => r.Minimum);

    int IRangeValueProvider.get_LargeChange(double* value) => GetRange(value, r => r.LargeChange);

    int IRangeValueProvider.get_SmallChange(double* value) => GetRange(value, r => r.SmallChange);

    private int GetRange(double* value, Func<PlatformAccessibleRange, double> get)
    {
        *value = Node?.Range is { } range ? get(range) : 0;
        return Uia.S_OK;
    }

    int IScrollProvider.Scroll(int horizontalAmount, int verticalAmount)
    {
        int hr = Uia.S_OK;
        if (verticalAmount != Uia.NoAmount)
        {
            hr = Perform(Win32UiaMapping.ScrollAction(verticalAmount, vertical: true));
        }

        if (horizontalAmount != Uia.NoAmount && hr == Uia.S_OK)
        {
            hr = Perform(Win32UiaMapping.ScrollAction(horizontalAmount, vertical: false));
        }

        return hr;
    }

    int IScrollProvider.SetScrollPercent(double horizontalPercent, double verticalPercent) => Uia.UIA_E_INVALIDOPERATION;

    int IScrollProvider.get_HorizontalScrollPercent(double* value) => GetScroll(value, s => s.HorizontalPercent);

    int IScrollProvider.get_VerticalScrollPercent(double* value) => GetScroll(value, s => s.VerticalPercent);

    int IScrollProvider.get_HorizontalViewSize(double* value) => GetScroll(value, s => s.HorizontalViewSize);

    int IScrollProvider.get_VerticalViewSize(double* value) => GetScroll(value, s => s.VerticalViewSize);

    int IScrollProvider.get_HorizontallyScrollable(int* value)
    {
        *value = Node?.Scroll is { HorizontallyScrollable: true } ? 1 : 0;
        return Uia.S_OK;
    }

    int IScrollProvider.get_VerticallyScrollable(int* value)
    {
        *value = Node?.Scroll is { VerticallyScrollable: true } ? 1 : 0;
        return Uia.S_OK;
    }

    private int GetScroll(double* value, Func<PlatformAccessibleScroll, double> get)
    {
        *value = Node?.Scroll is { } scroll ? get(scroll) : -1;
        return Uia.S_OK;
    }

    int IScrollItemProvider.ScrollIntoView() => Perform(PlatformAccessibleAction.ScrollIntoView);
}
