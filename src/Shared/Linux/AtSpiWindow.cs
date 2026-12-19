// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Globalization;
using System.Windows.Forms.Platform.Linux.DBus;
using static System.Windows.Forms.Platform.PlatformAccessibilityMapping;
using static System.Windows.Forms.Platform.Linux.AtSpiApplication;

namespace System.Windows.Forms.Platform.Linux;

/// <summary>
///  The AT-SPI2 bridge of an <see cref="IAtSpiWindowHost"/> (an SDL3 or X11 window) on Linux: the root of the accessibility tree of the window is the
///  object <c>/org/a11y/atspi/accessible/w&lt;n&gt;</c> (a frame, a dialog, or the window of a popup), a child of the
///  application root; every other node is <c>/org/a11y/atspi/accessible/&lt;node id&gt;</c> with the Accessible and
///  Component interfaces and, as the node allows, Action, Value, Text, EditableText and Selection. The tree events are
///  sent as AT-SPI2 signals (<c>Event.Object</c>, <c>Event.Focus</c>, <c>Event.Window</c>). See
///  <see cref="AtSpiApplication"/> for the threads.
/// </summary>
internal sealed partial class AtSpiWindow : IPlatformAccessibility
{
    private readonly IAtSpiWindowHost _window;
    private readonly AtSpiApplication _app;
    private readonly bool _screenCoordinates;
    private int _announced;
    private volatile bool _detached;

    // UI thread: the snapshot of the previous events (to compute the removed children and the text changes), the
    // focused object and the caret of the focused text.
    private PlatformAccessibleNode? _currentRoot;
    private PlatformAccessibleNode? _previousRoot;
    private Dictionary<int, PlatformAccessibleNode>? _previousIndex;
    private string? _focusedPath;
    private int _caretNode;
    private (int Start, int Length) _caretSelection = (-1, 0);
    private bool _caretCheckPosted;

    internal AtSpiWindow(IAtSpiWindowHost window, bool screenCoordinates)
    {
        _window = window;
        _screenCoordinates = screenCoordinates;
        _app = AtSpiApplication.Instance;
        Path = _app.AddWindow(this);
    }

    /// <summary>The object path of the root of the window.</summary>
    public string Path { get; }

    public PlatformAccessibilityTree? Tree { get; private set; }

    /// <summary>Whether the window is a child of the application (shown).</summary>
    public bool IsShown => !_detached && _window.Visible;

    void IPlatformAccessibility.Attach(PlatformAccessibilityTree tree)
    {
        Tree = tree;
        if (_app.IsListening)
        {
            tree.Activate();
        }
    }

    void IPlatformAccessibility.Detach()
    {
        if (_detached)
        {
            return;
        }

        AnnounceHidden();
        _detached = true;
        _app.RemoveWindow(this);
        Tree?.Deactivate();
    }

    /// <summary>The tree with its first snapshot (activated on the first request of an assistive technology).</summary>
    internal PlatformAccessibilityTree? ActiveTree()
    {
        if (Tree is not { } tree || _detached)
        {
            return null;
        }

        if (!tree.IsActive || tree.Root is null)
        {
            tree.Activate();
            tree.WaitForSnapshot(TimeSpan.FromSeconds(2));
        }

        return tree;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Window events (UI thread, from the window and the platform of the backend)
    // ---------------------------------------------------------------------------------------------------------

    private string WindowName => Tree?.Root?.Name ?? _window.Title;

    /// <summary>The window was shown: it becomes a child of the application.</summary>
    internal void AnnounceShown()
    {
        if (!_app.IsConnected || !IsShown || Interlocked.Exchange(ref _announced, 1) == 1)
        {
            return;
        }

        int index = _app.ShownWindows().IndexOf(this);
        string bus = _app.BusName;
        _app.Emit(RootPath, EventObject, "ChildrenChanged", "add", index, 0, w => w.WriteVariant("(so)", x => x.WriteObjectReference(bus, Path)));
        _app.Emit(Path, EventWindow, "Create", anyData: w => w.WriteVariantString(WindowName));
    }

    /// <summary>The connection was lost: the window is announced again to the next accessibility bus.</summary>
    internal void ConnectionLost() => Volatile.Write(ref _announced, 0);

    /// <summary>The window was hidden or destroyed.</summary>
    internal void AnnounceHidden()
    {
        if (Interlocked.Exchange(ref _announced, 0) == 0)
        {
            return;
        }

        string bus = _app.BusName;
        _app.Emit(Path, EventWindow, "Destroy", anyData: w => w.WriteVariantString(WindowName));
        _app.Emit(RootPath, EventObject, "ChildrenChanged", "remove", 0, 0, w => w.WriteVariant("(so)", x => x.WriteObjectReference(bus, Path)));
    }

    /// <summary>The window got or lost the keyboard focus of the desktop.</summary>
    internal void OnActivated(bool active)
    {
        if (!_app.IsConnected || _detached)
        {
            return;
        }

        string name = WindowName;
        Log($"{Path} {(active ? "activated" : "deactivated")}");
        _app.Emit(Path, EventWindow, active ? "Activate" : "Deactivate", anyData: w => w.WriteVariantString(name));
        _app.Emit(Path, EventObject, "StateChanged", "active", active ? 1 : 0);
        if (!active && _focusedPath is { } focused)
        {
            _focusedPath = null;
            _app.Emit(focused, EventObject, "StateChanged", "focused", 0);
        }
    }

    /// <summary>The caret of the focused text editor moved (<see cref="IPlatformWindow.SetTextEditing"/>): report it after this pass.</summary>
    internal void OnCaretMoved()
    {
        if (_caretCheckPosted || !_app.IsConnected || Tree is not { IsActive: true } tree)
        {
            return;
        }

        _caretCheckPosted = true;
        _window.Defer(() =>
        {
            _caretCheckPosted = false;
            if (!_detached)
            {
                tree.Refresh();
                CheckCaret(emit: true);
            }
        });
    }

    // ---------------------------------------------------------------------------------------------------------
    // Tree events (UI thread)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The object path of a node (the root of a window: the path of the window).</summary>
    internal static string PathOf(PlatformAccessibleNode node)
        => node.Parent is null && node.Tree.Bridge is AtSpiWindow window
            ? window.Path
            : AccessiblePrefix + node.Id.ToString(CultureInfo.InvariantCulture);

    private (string Bus, string Path) Ref(PlatformAccessibleNode? node) => node is null ? _app.NullReference : (_app.BusName, PathOf(node));

    private void TrackSnapshot()
    {
        PlatformAccessibleNode? root = Tree?.Root;
        if (!ReferenceEquals(root, _currentRoot))
        {
            _previousRoot = _currentRoot;
            _currentRoot = root;
            _previousIndex = null;
        }
    }

    /// <summary>The node <paramref name="id"/> as it was at the previous events.</summary>
    private PlatformAccessibleNode? PreviousNode(int id)
    {
        if (_previousRoot is null)
        {
            return null;
        }

        if (_previousIndex is null)
        {
            _previousIndex = [];
            Stack<PlatformAccessibleNode> stack = new([_previousRoot]);
            while (stack.TryPop(out PlatformAccessibleNode? node))
            {
                _previousIndex[node.Id] = node;
                foreach (PlatformAccessibleNode child in node.Children)
                {
                    stack.Push(child);
                }
            }
        }

        return _previousIndex.GetValueOrDefault(id);
    }

    void IPlatformAccessibility.RaiseEvent(PlatformAccessibilityEvent e)
    {
        if (!_app.IsConnected || _detached)
        {
            return;
        }

        TrackSnapshot();
        PlatformAccessibleNode node = e.Node;
        Log($"{Path} event {e}");
        string path = PathOf(node);
        switch (e.Kind)
        {
            case PlatformAccessibilityEventKind.FocusChanged:
                if (_focusedPath is { } previous && previous != path)
                {
                    _app.Emit(previous, EventObject, "StateChanged", "focused", 0);
                }

                _focusedPath = path;
                _app.Emit(path, EventObject, "StateChanged", "focused", 1);
                _app.Emit(path, EventFocus, "Focus");
                CheckCaret(emit: false);
                break;
            case PlatformAccessibilityEventKind.NameChanged:
                string name = node.Name ?? string.Empty;
                _app.Emit(path, EventObject, "PropertyChange", "accessible-name", anyData: w => w.WriteVariantString(name));
                break;
            case PlatformAccessibilityEventKind.ValueChanged:
                if (HasText(node) && PreviousNode(node.Id) is { } old)
                {
                    string oldText = TextOf(old);
                    (int start, string deleted, string inserted) = AtSpiText.Difference(oldText, TextOf(node));
                    int characterStart = AtSpiText.ToCodePoints(oldText, start);
                    if (deleted.Length > 0)
                    {
                        _app.Emit(path, EventObject, "TextChanged", "delete", characterStart, AtSpiText.CodePointCount(deleted), w => w.WriteVariantString(deleted));
                    }

                    if (inserted.Length > 0)
                    {
                        _app.Emit(path, EventObject, "TextChanged", "insert", characterStart, AtSpiText.CodePointCount(inserted), w => w.WriteVariantString(inserted));
                    }

                    CheckCaret(emit: true);
                }
                else if (node.Range is { } range)
                {
                    _app.Emit(path, EventObject, "PropertyChange", "accessible-value", anyData: w => w.WriteVariantDouble(range.Current));
                }
                else
                {
                    string value = node.Value ?? string.Empty;
                    _app.Emit(path, EventObject, "PropertyChange", "accessible-value", anyData: w => w.WriteVariantString(value));
                }

                break;
            case PlatformAccessibilityEventKind.StateChanged:
                foreach ((string state, bool value) in AtSpiStateChanges(node, e.ChangedStates))
                {
                    _app.Emit(path, EventObject, "StateChanged", state, value ? 1 : 0);
                }

                break;
            case PlatformAccessibilityEventKind.SelectionChanged:
                if (node.Parent is { } container)
                {
                    _app.Emit(PathOf(container), EventObject, "SelectionChanged");
                }

                break;
            case PlatformAccessibilityEventKind.StructureChanged:
                RaiseChildrenChanged(node, path);
                break;
            case PlatformAccessibilityEventKind.Scrolled:
                _app.Emit(path, EventObject, "VisibleDataChanged");
                break;
            case PlatformAccessibilityEventKind.Alert:
            case PlatformAccessibilityEventKind.Announcement:
                if ((e.Text ?? node.Label) is { Length: > 0 } text)
                {
                    // ATSPI_LIVE_POLITE = 1, ATSPI_LIVE_ASSERTIVE = 2.
                    int politeness = e.Important || e.Kind == PlatformAccessibilityEventKind.Alert ? 2 : 1;
                    _app.Emit(path, EventObject, "Announcement", string.Empty, politeness, 0, w => w.WriteVariantString(text));
                }

                break;
        }
    }

    private void RaiseChildrenChanged(PlatformAccessibleNode node, string path)
    {
        string bus = _app.BusName;
        HashSet<int> now = [.. node.Children.Select(c => c.Id)];
        if (PreviousNode(node.Id) is { } old)
        {
            HashSet<int> before = [.. old.Children.Select(c => c.Id)];

            // The removals from the last (their indexes stay valid), then the additions from the first.
            foreach (PlatformAccessibleNode child in old.Children.Reverse())
            {
                if (!now.Contains(child.Id))
                {
                    string childPath = AccessiblePrefix + child.Id.ToString(CultureInfo.InvariantCulture);
                    _app.Emit(path, EventObject, "ChildrenChanged", "remove", child.IndexInParent, 0, w => w.WriteVariant("(so)", x => x.WriteObjectReference(bus, childPath)));
                }
            }

            foreach (PlatformAccessibleNode child in node.Children)
            {
                if (!before.Contains(child.Id))
                {
                    string childPath = PathOf(child);
                    _app.Emit(path, EventObject, "ChildrenChanged", "add", child.IndexInParent, 0, w => w.WriteVariant("(so)", x => x.WriteObjectReference(bus, childPath)));
                }
            }
        }
        else
        {
            foreach (PlatformAccessibleNode child in node.Children)
            {
                string childPath = PathOf(child);
                _app.Emit(path, EventObject, "ChildrenChanged", "add", child.IndexInParent, 0, w => w.WriteVariant("(so)", x => x.WriteObjectReference(bus, childPath)));
            }
        }
    }

    /// <summary>Reports a move of the caret (and a change of the selection) of the focused text.</summary>
    private void CheckCaret(bool emit)
    {
        if (Tree?.Focused is not { TextSelection: { } selection } focused)
        {
            return;
        }

        bool sameNode = focused.Id == _caretNode;
        if (sameNode && selection == _caretSelection)
        {
            return;
        }

        (int Start, int Length) before = _caretSelection;
        _caretNode = focused.Id;
        _caretSelection = selection;
        if (emit && sameNode)
        {
            string path = PathOf(focused);
            if (selection.Start + selection.Length != before.Start + before.Length || selection.Length == 0)
            {
                _app.Emit(path, EventObject, "TextCaretMoved", string.Empty, AtSpiText.ToCodePoints(TextOf(focused), selection.Start + selection.Length));
            }

            if (selection.Length > 0 || before.Length > 0)
            {
                _app.Emit(path, EventObject, "TextSelectionChanged");
            }
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Interfaces
    // ---------------------------------------------------------------------------------------------------------

    private static bool HasText(PlatformAccessibleNode node)
        => node.Text is not null || node.Role is AccessibleRole.Text or AccessibleRole.HotkeyField or AccessibleRole.IpAddress or AccessibleRole.StaticText;

    /// <summary>The text of the Text interface: the value of a text box, the name of a label.</summary>
    internal static string TextOf(PlatformAccessibleNode node)
    {
        if (node.Text is { } snapshot)
        {
            return snapshot.Text;
        }

        if (node.Role is AccessibleRole.StaticText)
        {
            return node.Name ?? string.Empty;
        }

        string value = node.Value ?? string.Empty;
        return node.IsPassword ? new string('•', value.Length) : value;
    }

    private static bool HasSelection(PlatformAccessibleNode node)
        => node.Role is AccessibleRole.List or AccessibleRole.Outline or AccessibleRole.PageTabList or AccessibleRole.Table
            || node.Children.Any(c => c.IsSelectable);

    /// <summary>The D-Bus interfaces of a node.</summary>
    internal static List<string> Interfaces(PlatformAccessibleNode node)
    {
        List<string> interfaces = [IAccessible, IComponent];
        if (AtSpiActions(node).Count > 0)
        {
            interfaces.Add(IAction);
        }

        if (node.Range is not null)
        {
            interfaces.Add(IValue);
        }

        if (HasText(node))
        {
            interfaces.Add(IText);
        }

        if (IsEditableText(node))
        {
            interfaces.Add(IEditableText);
        }

        if (HasSelection(node))
        {
            interfaces.Add(ISelection);
        }

        if (node.IsTable)
        {
            interfaces.Add(ITable);
        }

        if (node.IsCell && PlatformAccessibilityTable.ContainingTable(node) is not null)
        {
            interfaces.Add(ITableCell);
        }

        return interfaces;
    }

    private static TextBoxBase? TextBoxOf(PlatformAccessibleNode node)
        => node.Object is Control.ControlAccessibleObject { Owner: TextBoxBase box } ? box : null;

    private bool IsModal()
        => Tree?.Root?.Object is Control.ControlAccessibleObject { Owner: Form { Modal: true } };

    /// <summary>The AT-SPI2 role of a node (the root: frame, dialog or window).</summary>
    internal AtSpiRole RoleOf(PlatformAccessibleNode node)
        => node.Parent is null
            ? AtSpiWindowRole(node, _window.Kind is PlatformWindowKind.Popup or PlatformWindowKind.Tooltip, IsModal())
            : AtSpiRoleOf(node);

    private ulong StatesOf(PlatformAccessibleNode node)
    {
        bool multiLine = TextBoxOf(node) is { Multiline: true };
        ulong states = AtSpiStatesOf(node, node.Parent is null && Tree is { IsWindowActive: true }, multiLine);
        if (node.Parent is null && IsModal())
        {
            states |= 1UL << (int)AtSpiState.Modal;
        }

        if (!IsShown)
        {
            states &= ~(1UL << (int)AtSpiState.Showing);
        }

        return states;
    }

    private static Dictionary<string, string> AttributesOf(PlatformAccessibleNode node)
    {
        Dictionary<string, string> attributes = new() { ["toolkit"] = "WinForms-NT" };
        if (node.ClassName is { } className)
        {
            attributes["class"] = className;
        }

        if (node.AutomationId is { } id)
        {
            attributes["id"] = id;
        }

        if (node.Role is AccessibleRole.OutlineItem)
        {
            attributes["level"] = Level(node).ToString(CultureInfo.InvariantCulture);
        }

        if (node.ItemPosition is { Index: >= 0, Count: > 0 } position)
        {
            attributes["posinset"] = (position.Index + 1).ToString(CultureInfo.InvariantCulture);
            attributes["setsize"] = position.Count.ToString(CultureInfo.InvariantCulture);
        }

        if (node.CellPosition is { Row: >= 0 } cell)
        {
            attributes["rowindex"] = (cell.Row + 1).ToString(CultureInfo.InvariantCulture);
            attributes["colindex"] = (cell.Column + 1).ToString(CultureInfo.InvariantCulture);
        }

        return attributes;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Coordinates
    // ---------------------------------------------------------------------------------------------------------

    // AtspiCoordType
    private const uint CoordScreen = 0;
    private const uint CoordWindow = 1;
    private const uint CoordParent = 2;

    /// <summary>Window logical units to the coordinates of <paramref name="coordType"/> (pixels of the screen or of the window).</summary>
    private Rectangle ToCoordinates(Rectangle logical, uint coordType, PlatformAccessibleNode? parent)
    {
        float factor = _window.Factor;
        Rectangle device = PlatformAccessibilityTree.ToDevice(logical, factor);
        switch (coordType)
        {
            case CoordScreen when _screenCoordinates:
                Point origin = _window.NativeOrigin;
                device.Offset(origin);
                break;
            case CoordParent when parent is not null:
                Point parentOrigin = PlatformAccessibilityTree.ToDevice(parent.Bounds, factor).Location;
                device.Offset(-parentOrigin.X, -parentOrigin.Y);
                break;
        }

        return device;
    }

    /// <summary>A point in the coordinates of <paramref name="coordType"/> to window logical units.</summary>
    private Point FromCoordinates(int x, int y, uint coordType, PlatformAccessibleNode? parent)
    {
        float factor = _window.Factor;
        Point device = new(x, y);
        switch (coordType)
        {
            case CoordScreen when _screenCoordinates:
                Point origin = _window.NativeOrigin;
                device.Offset(-origin.X, -origin.Y);
                break;
            case CoordParent when parent is not null:
                device.Offset(PlatformAccessibilityTree.ToDevice(parent.Bounds, factor).Location);
                break;
        }

        return PlatformAccessibilityTree.FromDevice(device, factor);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Method calls (reader thread)
    // ---------------------------------------------------------------------------------------------------------

    internal DBusMessage? Handle(DBusMessage call, PlatformAccessibleNode node)
    {
        DBusReader args = call.BodyReader();
        return call.Interface switch
        {
            IProperties => HandleProperties(call, args, node),
            IAccessible => HandleAccessible(call, args, node),
            IComponent => HandleComponent(call, args, node),
            IAction => HandleAction(call, args, node),
            IText when HasText(node) => HandleText(call, args, node),
            IEditableText when IsEditableText(node) => HandleEditableText(call, args, node),
            ISelection => HandleSelection(call, args, node),
            ITable when node.IsTable => HandleTable(call, args, node),
            ITableCell when node.IsCell => HandleTableCell(call, args, node),
            _ => null,
        };
    }

    private static readonly Dictionary<string, string[]> s_properties = new()
    {
        [IAccessible] = ["Name", "Description", "Parent", "ChildCount", "Locale", "AccessibleId", "HelpText"],
        [IAction] = ["NActions"],
        [IValue] = ["MinimumValue", "MaximumValue", "MinimumIncrement", "CurrentValue", "Text"],
        [IText] = ["CharacterCount", "CaretOffset"],
        [ISelection] = ["NSelectedChildren"],
        [ITable] = ["NRows", "NColumns", "Caption", "Summary", "NSelectedRows", "NSelectedColumns"],
        [ITableCell] = ["ColumnSpan", "RowSpan", "Position", "Table"],
    };

    private DBusMessage HandleProperties(DBusMessage call, DBusReader args, PlatformAccessibleNode node)
    {
        string @interface = args.ReadString();
        switch (call.Member)
        {
            case "Get":
            {
                string name = args.ReadString();
                DBusWriter body = new();
                return WriteProperty(@interface, name, node, body) ? call.Reply("v", body) : call.Error(ErrorUnknownProperty, $"No property {@interface}.{name}.");
            }

            case "GetAll":
                return Reply(call, "a{sv}", w =>
                {
                    DBusWriter.ArrayStart array = w.BeginArray(8);
                    foreach (string name in s_properties.GetValueOrDefault(@interface, []))
                    {
                        w.BeginStruct();
                        w.WriteString(name);
                        if (!WriteProperty(@interface, name, node, w))
                        {
                            w.WriteVariantString(string.Empty);
                        }
                    }

                    w.EndArray(array);
                });
            case "Set":
            {
                string name = args.ReadString();
                object? value = args.ReadVariant();
                if (@interface == IValue && name == "CurrentValue" && value is double or int)
                {
                    double number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                    Tree?.Perform(node.Id, PlatformAccessibleAction.SetRangeValue, value: number);
                    return call.Reply();
                }

                return call.Error(ErrorUnknownProperty, $"The property {@interface}.{name} cannot be set.");
            }

            default:
                return call.Error(ErrorUnknownMethod, $"No method {call.Member}.");
        }
    }

    private bool WriteProperty(string @interface, string name, PlatformAccessibleNode node, DBusWriter w)
    {
        switch (@interface, name)
        {
            case (IAccessible, "Name"):
                w.WriteVariantString(node.Name);
                return true;
            case (IAccessible, "Description"):
                w.WriteVariantString(node.Description ?? string.Empty);
                return true;
            case (IAccessible, "Parent"):
                (string bus, string path) parent = node.Parent is { } p ? Ref(p) : _app.RootReference;
                w.WriteVariant("(so)", x => x.WriteObjectReference(parent.bus, parent.path));
                return true;
            case (IAccessible, "ChildCount"):
                w.WriteVariantInt32(node.Children.Count);
                return true;
            case (IAccessible, "Locale"):
                w.WriteVariantString(CultureInfo.CurrentUICulture.Name.Replace('-', '_'));
                return true;
            case (IAccessible, "AccessibleId"):
                w.WriteVariantString(node.AutomationId ?? string.Empty);
                return true;
            case (IAccessible, "HelpText"):
                w.WriteVariantString(node.Help ?? string.Empty);
                return true;
            case (IAction, "NActions"):
                w.WriteVariantInt32(AtSpiActions(node).Count);
                return true;
            case (IValue, "MinimumValue"):
                w.WriteVariantDouble(node.Range?.Minimum ?? 0);
                return true;
            case (IValue, "MaximumValue"):
                w.WriteVariantDouble(node.Range?.Maximum ?? 0);
                return true;
            case (IValue, "MinimumIncrement"):
                w.WriteVariantDouble(node.Range?.SmallChange ?? 0);
                return true;
            case (IValue, "CurrentValue"):
                w.WriteVariantDouble(node.Range?.Current ?? 0);
                return true;
            case (IValue, "Text"):
                w.WriteVariantString(SpokenValue(node) ?? string.Empty);
                return true;
            case (IText, "CharacterCount"):
                w.WriteVariantInt32(AtSpiText.CodePointCount(TextOf(node)));
                return true;
            case (IText, "CaretOffset"):
                int caret = node.Text is { } caretText ? caretText.Caret : node.TextSelection is { } selection ? selection.Start + selection.Length : 0;
                w.WriteVariantInt32(AtSpiText.ToCodePoints(TextOf(node), caret));
                return true;
            case (ITable, _) or (ITableCell, _) when WriteTableProperty(@interface, name, node, w):
                return true;
            case (ISelection, "NSelectedChildren"):
                w.WriteVariantInt32(node.Children.Count(c => c.IsSelected));
                return true;
            default:
                return false;
        }
    }

    private DBusMessage? HandleAccessible(DBusMessage call, DBusReader args, PlatformAccessibleNode node)
    {
        switch (call.Member)
        {
            case "GetChildAtIndex":
            {
                int index = args.ReadInt32();
                return _app.ReplyReference(call, Ref(index >= 0 && index < node.Children.Count ? node.Children[index] : null));
            }

            case "GetChildren":
                return Reply(call, "a(so)", w =>
                {
                    DBusWriter.ArrayStart array = w.BeginArray(8);
                    foreach (PlatformAccessibleNode child in node.Children)
                    {
                        w.WriteObjectReference(_app.BusName, PathOf(child));
                    }

                    w.EndArray(array);
                });
            case "GetIndexInParent":
                return Reply(call, "i", w => w.WriteInt32(node.Parent is null ? _app.ShownWindows().IndexOf(this) : node.IndexInParent));
            case "GetRelationSet":
                return Reply(call, "a(ua(so))", w =>
                {
                    // Labelled by / label for (a label before a control in the tab order), controller for / controlled
                    // by (a combo box and its list, a tab and its page), member of (the radio buttons of a group).
                    DBusWriter.ArrayStart relations = w.BeginArray(8);
                    foreach (PlatformAccessibleRelation relation in node.Relations)
                    {
                        w.BeginStruct();
                        w.WriteUInt32((uint)AtSpiRelationOf(relation.Type));
                        DBusWriter.ArrayStart targets = w.BeginArray(8);
                        foreach (int id in relation.Targets)
                        {
                            if (Tree?.Find(id) is { } target)
                            {
                                w.WriteObjectReference(_app.BusName, PathOf(target));
                            }
                        }

                        w.EndArray(targets);
                    }

                    w.EndArray(relations);
                });
            case "GetRole":
                return Reply(call, "u", w => w.WriteUInt32((uint)RoleOf(node)));
            case "GetRoleName":
            case "GetLocalizedRoleName":
                return Reply(call, "s", w => w.WriteString(AtSpiRoleName(RoleOf(node))));
            case "GetState":
                return Reply(call, "au", w =>
                {
                    ulong states = StatesOf(node);
                    DBusWriter.ArrayStart array = w.BeginArray(4);
                    w.WriteUInt32((uint)states);
                    w.WriteUInt32((uint)(states >> 32));
                    w.EndArray(array);
                });
            case "GetAttributes":
                return Reply(call, "a{ss}", w => w.WriteStringDictionary(AttributesOf(node)));
            case "GetApplication":
                return _app.ReplyReference(call, _app.RootReference);
            case "GetInterfaces":
                return Reply(call, "as", w => w.WriteStringArray(Interfaces(node)));
            default:
                return null;
        }
    }

    private DBusMessage? HandleComponent(DBusMessage call, DBusReader args, PlatformAccessibleNode node)
    {
        switch (call.Member)
        {
            case "Contains":
            {
                int x = args.ReadInt32();
                int y = args.ReadInt32();
                uint coordType = args.ReadUInt32();
                Point point = FromCoordinates(x, y, coordType, node.Parent);
                return Reply(call, "b", w => w.WriteBoolean(node.Bounds.Contains(point)));
            }

            case "GetAccessibleAtPoint":
            {
                int x = args.ReadInt32();
                int y = args.ReadInt32();
                uint coordType = args.ReadUInt32();
                Point point = FromCoordinates(x, y, coordType, node.Parent);
                PlatformAccessibleNode? hit = Tree?.HitTest(point);

                // Only a descendant of the node (the node itself is not an answer).
                PlatformAccessibleNode? answer = null;
                for (PlatformAccessibleNode? n = hit; n is not null; n = n.Parent)
                {
                    if (n.Id == node.Id)
                    {
                        answer = ReferenceEquals(hit, node) ? null : hit;
                        break;
                    }
                }

                return _app.ReplyReference(call, Ref(answer));
            }

            case "GetExtents":
            {
                Rectangle r = ToCoordinates(node.Bounds, args.ReadUInt32(), node.Parent);
                return Reply(call, "(iiii)", w =>
                {
                    w.BeginStruct();
                    w.WriteInt32(r.X);
                    w.WriteInt32(r.Y);
                    w.WriteInt32(r.Width);
                    w.WriteInt32(r.Height);
                });
            }

            case "GetPosition":
            {
                Rectangle r = ToCoordinates(node.Bounds, args.ReadUInt32(), node.Parent);
                return Reply(call, "ii", w =>
                {
                    w.WriteInt32(r.X);
                    w.WriteInt32(r.Y);
                });
            }

            case "GetSize":
            {
                Rectangle r = ToCoordinates(node.Bounds, CoordWindow, null);
                return Reply(call, "ii", w =>
                {
                    w.WriteInt32(r.Width);
                    w.WriteInt32(r.Height);
                });
            }

            case "GetLayer":
                // ATSPI_LAYER_WINDOW for the root, ATSPI_LAYER_WIDGET otherwise.
                return Reply(call, "u", w => w.WriteUInt32(node.Parent is null ? 7u : 3u));
            case "GetMDIZOrder":
                return Reply(call, "n", w => w.WriteInt16(0));
            case "GetAlpha":
                return Reply(call, "d", w => w.WriteDouble(1));
            case "GrabFocus":
            {
                bool done;
                if (node.Parent is null)
                {
                    done = Tree?.Invoke(() =>
                    {
                        _window.Activate();
                        return true;
                    }, false) == true;
                }
                else
                {
                    // The focus of an element of an inactive window: activate the window too (as GTK does).
                    if (Tree is { IsWindowActive: false } tree)
                    {
                        tree.Invoke(() =>
                        {
                            _window.Activate();
                            return true;
                        }, false);
                    }

                    done = Tree?.Perform(node.Id, PlatformAccessibleAction.Focus) == true;
                }

                return Reply(call, "b", w => w.WriteBoolean(done));
            }

            case "ScrollTo":
            case "ScrollToPoint":
            {
                bool done = Tree?.Perform(node.Id, PlatformAccessibleAction.ScrollIntoView) == true;
                return Reply(call, "b", w => w.WriteBoolean(done));
            }

            case "SetExtents":
            case "SetPosition":
            case "SetSize":
                return Reply(call, "b", w => w.WriteBoolean(false));
            default:
                return null;
        }
    }

    private DBusMessage? HandleAction(DBusMessage call, DBusReader args, PlatformAccessibleNode node)
    {
        List<(string Name, PlatformAccessibleAction Action)> actions = AtSpiActions(node);
        switch (call.Member)
        {
            case "GetActions":
                return Reply(call, "a(sss)", w =>
                {
                    DBusWriter.ArrayStart array = w.BeginArray(8);
                    for (int i = 0; i < actions.Count; i++)
                    {
                        w.BeginStruct();
                        w.WriteString(actions[i].Name);
                        w.WriteString(Description(i));
                        w.WriteString(i == 0 ? node.KeyboardShortcut ?? string.Empty : string.Empty);
                    }

                    w.EndArray(array);
                });
            case "GetName":
            case "GetLocalizedName":
            {
                int index = args.ReadInt32();
                return Reply(call, "s", w => w.WriteString(index >= 0 && index < actions.Count ? actions[index].Name : string.Empty));
            }

            case "GetDescription":
            {
                int index = args.ReadInt32();
                return Reply(call, "s", w => w.WriteString(Description(index)));
            }

            case "GetKeyBinding":
            {
                int index = args.ReadInt32();
                return Reply(call, "s", w => w.WriteString(index == 0 ? node.KeyboardShortcut ?? string.Empty : string.Empty));
            }

            case "DoAction":
            {
                int index = args.ReadInt32();
                bool done = index >= 0 && index < actions.Count && Tree?.Perform(node.Id, actions[index].Action) == true;
                return Reply(call, "b", w => w.WriteBoolean(done));
            }

            default:
                return null;
        }

        string Description(int index)
            => index >= 0 && index < actions.Count
                ? actions[index].Action == PlatformAccessibleAction.Invoke && !string.IsNullOrEmpty(node.DefaultAction) ? node.DefaultAction! : actions[index].Name
                : string.Empty;
    }

    private DBusMessage? HandleSelection(DBusMessage call, DBusReader args, PlatformAccessibleNode node)
    {
        IReadOnlyList<PlatformAccessibleNode> children = node.Children;
        List<PlatformAccessibleNode> selected = [.. children.Where(c => c.IsSelected)];
        switch (call.Member)
        {
            case "GetSelectedChild":
            {
                int index = args.ReadInt32();
                return _app.ReplyReference(call, Ref(index >= 0 && index < selected.Count ? selected[index] : null));
            }

            case "SelectChild":
            {
                int index = args.ReadInt32();
                bool done = index >= 0 && index < children.Count && Perform(children[index], PlatformAccessibleAction.Select);
                return Reply(call, "b", w => w.WriteBoolean(done));
            }

            case "DeselectSelectedChild":
            {
                int index = args.ReadInt32();
                bool done = index >= 0 && index < selected.Count && Perform(selected[index], PlatformAccessibleAction.RemoveFromSelection);
                return Reply(call, "b", w => w.WriteBoolean(done));
            }

            case "DeselectChild":
            {
                int index = args.ReadInt32();
                bool done = index >= 0 && index < children.Count && Perform(children[index], PlatformAccessibleAction.RemoveFromSelection);
                return Reply(call, "b", w => w.WriteBoolean(done));
            }

            case "IsChildSelected":
            {
                int index = args.ReadInt32();
                return Reply(call, "b", w => w.WriteBoolean(index >= 0 && index < children.Count && children[index].IsSelected));
            }

            case "SelectAll":
            {
                bool done = children.Count > 0;
                foreach (PlatformAccessibleNode child in children)
                {
                    done &= child.IsSelected || Perform(child, PlatformAccessibleAction.AddToSelection);
                }

                return Reply(call, "b", w => w.WriteBoolean(done));
            }

            case "ClearSelection":
            {
                bool done = true;
                foreach (PlatformAccessibleNode child in selected)
                {
                    done &= Perform(child, PlatformAccessibleAction.RemoveFromSelection);
                }

                return Reply(call, "b", w => w.WriteBoolean(done));
            }

            default:
                return null;
        }
    }

    private bool Perform(PlatformAccessibleNode node, PlatformAccessibleAction action, string? text = null)
        => Tree?.Perform(node.Id, action, text) == true;

    // ---------------------------------------------------------------------------------------------------------
    // Text
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The starts of the wrapped lines of a multi-line text box (after the first), or <see langword="null"/>.</summary>
    private List<int>? LineStarts(PlatformAccessibleNode node)
    {
        // The visual lines of the snapshot (after word wrap), without the first one.
        if (node.Text is { } snapshot)
        {
            return snapshot.IsMultiline ? [.. snapshot.LineStarts.Skip(1)] : null;
        }

        if (TextBoxOf(node) is not { Multiline: true } box || Tree is not { } tree)
        {
            return null;
        }

        return tree.Invoke<List<int>?>(() =>
        {
            List<int> starts = [];
            int length = box.TextLength;
            for (int line = 1; line < 100_000; line++)
            {
                int start = box.GetFirstCharIndexFromLine(line);
                if (start <= 0 || start > length || (starts.Count > 0 && start <= starts[^1]))
                {
                    break;
                }

                starts.Add(start);
            }

            return starts;
        }, null);
    }

    /// <summary>The bounds of a character of a text box in window logical units, or <see langword="null"/>.</summary>
    private Rectangle? CharacterBounds(PlatformAccessibleNode node, int offset)
    {
        if (node.Text is { } snapshot && Tree is { } textTree)
        {
            return offset >= 0 && offset < snapshot.Length && textTree.GetTextBounds(node.Id, offset, 1) is { Length: > 0 } rects ? rects[0] : null;
        }

        if (TextBoxOf(node) is not { } box || Tree is not { } tree)
        {
            return null;
        }

        return tree.Invoke<Rectangle?>(() =>
        {
            int length = box.TextLength;
            if (offset < 0 || offset >= length || box.IsDisposed)
            {
                return null;
            }

            Point position = box.GetPositionFromCharIndex(offset);
            int height = box.Font.Height;
            int width = height / 2;
            if (offset + 1 < length && box.GetLineFromCharIndex(offset + 1) == box.GetLineFromCharIndex(offset))
            {
                width = Math.Max(1, Math.Abs(box.GetPositionFromCharIndex(offset + 1).X - position.X));
            }

            Point screen = box.PointToScreen(position);
            Rectangle window = _window.Bounds;
            return new Rectangle(screen.X - window.X, screen.Y - window.Y, width, height);
        }, null);
    }

    private static void WriteSegment(DBusWriter w, (string Text, int Start, int End) segment)
    {
        w.WriteString(segment.Text);
        w.WriteInt32(segment.Start);
        w.WriteInt32(segment.End);
    }

    private DBusMessage? HandleText(DBusMessage call, DBusReader args, PlatformAccessibleNode node)
    {
        // The offsets of AT-SPI2 are characters (code points); the text snapshot's are UTF-16 indexes.
        string text = TextOf(node);
        int In(int offset) => AtSpiText.ToUtf16(text, offset);
        int Out(int index) => AtSpiText.ToCodePoints(text, index);
        switch (call.Member)
        {
            case "GetText":
            {
                int start = In(args.ReadInt32());
                int end = In(args.ReadInt32());
                return Reply(call, "s", w => w.WriteString(AtSpiText.Substring(text, start, end)));
            }

            case "GetTextAtOffset":
            case "GetTextBeforeOffset":
            case "GetTextAfterOffset":
            {
                int offset = In(args.ReadInt32());
                int boundary = (int)args.ReadUInt32();
                List<int>? lines = boundary is AtSpiText.BoundaryLineStart or AtSpiText.BoundaryLineEnd ? LineStarts(node) : null;
                (string, int, int) segment = call.Member switch
                {
                    "GetTextBeforeOffset" => AtSpiText.TextBeforeOffset(text, offset, boundary, lines),
                    "GetTextAfterOffset" => AtSpiText.TextAfterOffset(text, offset, boundary, lines),
                    _ => AtSpiText.TextAtOffset(text, offset, boundary, lines),
                };
                return Reply(call, "sii", w => WriteSegment(w, AtSpiText.ToCodePoints(text, segment)));
            }

            case "GetStringAtOffset":
            {
                int offset = In(args.ReadInt32());
                int granularity = (int)args.ReadUInt32();
                List<int>? lines = granularity == AtSpiText.GranularityLine ? LineStarts(node) : null;
                return Reply(call, "sii", w => WriteSegment(w, AtSpiText.ToCodePoints(text, AtSpiText.StringAtOffset(text, offset, granularity, lines))));
            }

            case "GetCharacterAtOffset":
            {
                int offset = In(args.ReadInt32());
                int c = offset >= 0 && offset < text.Length ? char.ConvertToUtf32(text, char.IsLowSurrogate(text[offset]) && offset > 0 ? offset - 1 : offset) : 0;
                return Reply(call, "i", w => w.WriteInt32(c));
            }

            case "GetAttributeValue":
            {
                int offset = In(args.ReadInt32());
                string name = args.ReadString();
                string value = node.Text is { IsPassword: false } snapshot && AtSpiText.Attributes(snapshot.GetAttributes(offset)).TryGetValue(name, out string? v) ? v : string.Empty;
                return Reply(call, "s", w => w.WriteString(value));
            }

            case "GetAttributes":
            case "GetAttributeRun":
            {
                int offset = In(args.ReadInt32());
                bool includeDefaults = call.Member == "GetAttributes" || args.ReadBoolean();
                if (node.Text is not { } snapshot)
                {
                    return Reply(call, "a{ss}ii", w =>
                    {
                        w.WriteStringDictionary([]);
                        w.WriteInt32(0);
                        w.WriteInt32(Out(text.Length));
                    });
                }

                PlatformTextRun run = snapshot.GetRun(offset);
                Dictionary<string, string> attributes = snapshot.IsPassword
                    ? []
                    : AtSpiText.Attributes(run.Attributes, includeDefaults ? null : snapshot.DefaultAttributes);
                int runStart = snapshot.Length == 0 ? 0 : run.Start;
                int runEnd = snapshot.Length == 0 ? 0 : run.End;
                return Reply(call, "a{ss}ii", w =>
                {
                    w.WriteStringDictionary(attributes);
                    w.WriteInt32(Out(runStart));
                    w.WriteInt32(Out(runEnd));
                });
            }

            case "GetDefaultAttributes":
            case "GetDefaultAttributeSet":
            {
                Dictionary<string, string> defaults = node.Text is { IsPassword: false } snapshot ? AtSpiText.Attributes(snapshot.DefaultAttributes) : [];
                return Reply(call, "a{ss}", w => w.WriteStringDictionary(defaults));
            }

            case "GetCharacterExtents":
            {
                int offset = In(args.ReadInt32());
                uint coordType = args.ReadUInt32();
                Rectangle r = CharacterBounds(node, offset) is { } bounds ? ToCoordinates(bounds, coordType, node) : Rectangle.Empty;
                return Reply(call, "iiii", w =>
                {
                    w.WriteInt32(r.X);
                    w.WriteInt32(r.Y);
                    w.WriteInt32(r.Width);
                    w.WriteInt32(r.Height);
                });
            }

            case "GetRangeExtents":
            {
                int start = In(args.ReadInt32());
                int end = In(args.ReadInt32());
                uint coordType = args.ReadUInt32();
                Rectangle r = Rectangle.Empty;
                if (end > start && CharacterBounds(node, start) is { } first)
                {
                    Rectangle last = CharacterBounds(node, end - 1) ?? first;
                    r = ToCoordinates(Rectangle.Union(first, last), coordType, node);
                }

                return Reply(call, "iiii", w =>
                {
                    w.WriteInt32(r.X);
                    w.WriteInt32(r.Y);
                    w.WriteInt32(r.Width);
                    w.WriteInt32(r.Height);
                });
            }

            case "GetOffsetAtPoint":
            {
                int x = args.ReadInt32();
                int y = args.ReadInt32();
                uint coordType = args.ReadUInt32();
                Point point = FromCoordinates(x, y, coordType, node);
                int offset = -1;
                if (node.Text is not null && Tree is { } textTree)
                {
                    offset = node.Bounds.Contains(point) ? textTree.GetTextIndexAt(node.Id, point) : -1;
                }
                else if (TextBoxOf(node) is { } box && Tree is { } tree && node.Bounds.Contains(point))
                {
                    offset = tree.Invoke(() =>
                    {
                        Rectangle window = _window.Bounds;
                        Point client = box.PointToClient(new Point(point.X + window.X, point.Y + window.Y));
                        return box.GetCharIndexFromPosition(client);
                    }, -1);
                }

                int characterOffset = offset < 0 ? -1 : Out(offset);
                return Reply(call, "i", w => w.WriteInt32(characterOffset));
            }

            case "GetNSelections":
                return Reply(call, "i", w => w.WriteInt32(node.TextSelection is { Length: > 0 } ? 1 : 0));
            case "GetSelection":
            {
                int index = args.ReadInt32();
                (int start, int end) = index == 0 && node.TextSelection is { Length: > 0 } s ? (s.Start, s.Start + s.Length) : (0, 0);
                return Reply(call, "ii", w =>
                {
                    w.WriteInt32(Out(start));
                    w.WriteInt32(Out(end));
                });
            }

            case "SetCaretOffset":
            {
                int offset = In(args.ReadInt32());
                return Reply(call, "b", w => w.WriteBoolean(SelectText(node, offset, 0)));
            }

            case "AddSelection":
            {
                int start = In(args.ReadInt32());
                int end = In(args.ReadInt32());
                return Reply(call, "b", w => w.WriteBoolean(SelectText(node, start, end - start)));
            }

            case "SetSelection":
            {
                int index = args.ReadInt32();
                int start = In(args.ReadInt32());
                int end = In(args.ReadInt32());
                return Reply(call, "b", w => w.WriteBoolean(index == 0 && SelectText(node, start, end - start)));
            }

            case "RemoveSelection":
            {
                int index = args.ReadInt32();
                int caret = node.TextSelection is { } s ? s.Start + s.Length : 0;
                return Reply(call, "b", w => w.WriteBoolean(index == 0 && SelectText(node, caret, 0)));
            }

            case "GetBoundedRanges":
                return Reply(call, "a(iisv)", w => w.EndArray(w.BeginArray(8)));
            case "ScrollSubstringTo":
            {
                int start = Math.Max(0, In(args.ReadInt32()));
                int end = In(args.ReadInt32());
                uint scrollType = args.ReadUInt32();

                // ATSPI_SCROLL_TOP_LEFT, TOP_EDGE and LEFT_EDGE put the start at the top; the others the end at the bottom.
                bool top = scrollType is 0 or 2 or 4;
                int length = Math.Max(0, (end < 0 ? text.Length : end) - start);
                bool done = node.Text is not null && Tree?.ScrollTextIntoView(node.Id, start, length, top) == true;
                return Reply(call, "b", w => w.WriteBoolean(done));
            }

            case "ScrollSubstringToPoint":
                return Reply(call, "b", w => w.WriteBoolean(false));
            default:
                return null;
        }
    }

    /// <summary>Selects text of a text box (a caret when <paramref name="length"/> is 0), on the UI thread.</summary>
    private bool SelectText(PlatformAccessibleNode node, int start, int length)
    {
        if (node.Text is not null && TextBoxOf(node) is null && Tree is { } textTree)
        {
            // An edit field that is not a text box (a combo box's): through the tree.
            bool done = textTree.SetTextSelection(node.Id, start, Math.Max(0, length));
            return done;
        }

        if (TextBoxOf(node) is not { } box || Tree is not { } tree)
        {
            return false;
        }

        return tree.Invoke(() =>
        {
            if (box.IsDisposed)
            {
                return false;
            }

            int textLength = box.TextLength;
            int from = Math.Clamp(start, 0, textLength);
            box.Select(from, Math.Clamp(length, 0, textLength - from));
            tree.Refresh();
            CheckCaret(emit: true);
            return true;
        }, false);
    }

    private DBusMessage? HandleEditableText(DBusMessage call, DBusReader args, PlatformAccessibleNode node)
    {
        string value = node.Value ?? string.Empty;
        switch (call.Member)
        {
            case "SetTextContents":
                return Reply(call, "b", w => w.WriteBoolean(Perform(node, PlatformAccessibleAction.SetValue, args.ReadString())));
            case "InsertText":
            {
                int position = Math.Clamp(args.ReadInt32(), 0, value.Length);
                string text = args.ReadString();
                int length = args.ReadInt32();
                if (length >= 0 && length < text.Length)
                {
                    text = text[..length];
                }

                return Reply(call, "b", w => w.WriteBoolean(Perform(node, PlatformAccessibleAction.SetValue, value.Insert(position, text))));
            }

            case "DeleteText":
            {
                int start = Math.Clamp(args.ReadInt32(), 0, value.Length);
                int end = args.ReadInt32();
                end = end < 0 ? value.Length : Math.Clamp(end, start, value.Length);
                return Reply(call, "b", w => w.WriteBoolean(Perform(node, PlatformAccessibleAction.SetValue, value.Remove(start, end - start))));
            }

            case "CopyText":
            case "CutText":
            {
                int start = args.ReadInt32();
                int end = args.ReadInt32();
                bool cut = call.Member == "CutText";
                bool done = TextBoxOf(node) is { } box && Tree?.Invoke(() =>
                {
                    int from = Math.Clamp(start, 0, box.TextLength);
                    box.Select(from, Math.Clamp(end - from, 0, box.TextLength - from));
                    if (cut)
                    {
                        box.Cut();
                    }
                    else
                    {
                        box.Copy();
                    }

                    return true;
                }, false) == true;
                return cut ? Reply(call, "b", w => w.WriteBoolean(done)) : call.Reply();
            }

            case "PasteText":
            {
                int position = args.ReadInt32();
                bool done = TextBoxOf(node) is { } box && Tree?.Invoke(() =>
                {
                    box.Select(Math.Clamp(position, 0, box.TextLength), 0);
                    box.Paste();
                    return true;
                }, false) == true;
                return Reply(call, "b", w => w.WriteBoolean(done));
            }

            default:
                return null;
        }
    }
}
