// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform;

// The AT-SPI2 part of the mapping (Linux: Orca and the other assistive technologies of the desktop), used by the SDL3
// and X11 backends' bridge (src/Shared/Linux/AtSpi*.cs, compiled into both). Values from at-spi2-core's atspi-constants.h.
public static partial class PlatformAccessibilityMapping
{
    /// <summary>The AT-SPI2 roles the bridge uses (AtspiRole values).</summary>
    public enum AtSpiRole : uint
    {
        Invalid = 0,
        Alert = 2,
        Animation = 3,
        CheckBox = 7,
        CheckMenuItem = 8,
        ColumnHeader = 10,
        ComboBox = 11,
        Dial = 15,
        Dialog = 16,
        Filler = 20,
        Frame = 23,
        Image = 27,
        Label = 29,
        List = 31,
        ListItem = 32,
        Menu = 33,
        MenuBar = 34,
        MenuItem = 35,
        PageTab = 37,
        PageTabList = 38,
        Panel = 39,
        PasswordText = 40,
        ProgressBar = 42,
        PushButton = 43,
        RadioButton = 44,
        RowHeader = 47,
        ScrollBar = 48,
        ScrollPane = 49,
        Separator = 50,
        Slider = 51,
        SpinButton = 52,
        StatusBar = 54,
        Table = 55,
        TableCell = 56,
        TableColumnHeader = 57,
        TableRowHeader = 58,
        Text = 61,
        ToggleButton = 62,
        ToolBar = 63,
        ToolTip = 64,
        Tree = 65,
        Unknown = 67,
        Window = 69,
        Application = 75,
        Chart = 80,
        DocumentFrame = 82,
        Link = 88,
        TableRow = 90,
        TreeItem = 91,
        TitleBar = 104,
    }

    /// <summary>The AT-SPI2 states (AtspiStateType values: bit numbers of the state set).</summary>
    public enum AtSpiState
    {
        Invalid = 0,
        Active = 1,
        Armed = 2,
        Busy = 3,
        Checked = 4,
        Collapsed = 5,
        Defunct = 6,
        Editable = 7,
        Enabled = 8,
        Expandable = 9,
        Expanded = 10,
        Focusable = 11,
        Focused = 12,
        HasTooltip = 13,
        Horizontal = 14,
        Iconified = 15,
        Modal = 16,
        MultiLine = 17,
        Multiselectable = 18,
        Opaque = 19,
        Pressed = 20,
        Resizable = 21,
        Selectable = 22,
        Selected = 23,
        Sensitive = 24,
        Showing = 25,
        SingleLine = 26,
        Stale = 27,
        Transient = 28,
        Vertical = 29,
        Visible = 30,
        ManagesDescendants = 31,
        Indeterminate = 32,
        Required = 33,
        Truncated = 34,
        Animated = 35,
        InvalidEntry = 36,
        SupportsAutocompletion = 37,
        SelectableText = 38,
        IsDefault = 39,
        Visited = 40,
        Checkable = 41,
        HasPopup = 42,
        ReadOnly = 43,
    }

    /// <summary>The AT-SPI2 role of a node (the root of a top-level window: see <see cref="AtSpiWindowRole"/>).</summary>
    public static AtSpiRole AtSpiRoleOf(PlatformAccessibleNode node) => node.Role switch
    {
        AccessibleRole.PushButton or AccessibleRole.ButtonDropDownGrid or AccessibleRole.ButtonMenu or AccessibleRole.ButtonDropDown
            or AccessibleRole.SplitButton or AccessibleRole.OutlineButton => AtSpiRole.PushButton,
        AccessibleRole.CheckButton => node.IsControl ? AtSpiRole.CheckBox : AtSpiRole.ToggleButton,
        AccessibleRole.RadioButton => AtSpiRole.RadioButton,
        AccessibleRole.Text or AccessibleRole.HotkeyField or AccessibleRole.IpAddress => node.IsPassword ? AtSpiRole.PasswordText : AtSpiRole.Text,
        AccessibleRole.StaticText or AccessibleRole.Clock or AccessibleRole.Character => AtSpiRole.Label,
        AccessibleRole.Link => AtSpiRole.Link,
        AccessibleRole.TitleBar => AtSpiRole.TitleBar,
        AccessibleRole.ToolTip or AccessibleRole.HelpBalloon => AtSpiRole.ToolTip,
        AccessibleRole.ComboBox or AccessibleRole.DropList => AtSpiRole.ComboBox,
        AccessibleRole.List when node.IsTable => AtSpiRole.Table,
        AccessibleRole.List => AtSpiRole.List,
        AccessibleRole.ListItem when PlatformAccessibilityTable.IsRow(node) => AtSpiRole.TableRow,
        AccessibleRole.ListItem => AtSpiRole.ListItem,
        AccessibleRole.Outline => AtSpiRole.Tree,
        AccessibleRole.OutlineItem => AtSpiRole.TreeItem,
        AccessibleRole.Table => AtSpiRole.Table,
        AccessibleRole.Row => AtSpiRole.TableRow,
        AccessibleRole.Cell => AtSpiRole.TableCell,
        AccessibleRole.ColumnHeader => AtSpiRole.TableColumnHeader,
        AccessibleRole.RowHeader => AtSpiRole.TableRowHeader,
        AccessibleRole.PageTabList => AtSpiRole.PageTabList,
        AccessibleRole.PageTab => AtSpiRole.PageTab,
        AccessibleRole.MenuBar => AtSpiRole.MenuBar,
        AccessibleRole.MenuPopup => AtSpiRole.Menu,
        AccessibleRole.MenuItem when node.IsCheckable => AtSpiRole.CheckMenuItem,
        AccessibleRole.MenuItem => AtSpiRole.MenuItem,
        AccessibleRole.ToolBar => AtSpiRole.ToolBar,
        AccessibleRole.StatusBar => AtSpiRole.StatusBar,
        AccessibleRole.ProgressBar => AtSpiRole.ProgressBar,
        AccessibleRole.Slider => AtSpiRole.Slider,
        AccessibleRole.Dial => AtSpiRole.Dial,
        AccessibleRole.ScrollBar => AtSpiRole.ScrollBar,
        AccessibleRole.SpinButton => AtSpiRole.SpinButton,
        AccessibleRole.Graphic or AccessibleRole.Diagram => AtSpiRole.Image,
        AccessibleRole.Animation => AtSpiRole.Animation,
        AccessibleRole.Chart => AtSpiRole.Chart,
        AccessibleRole.Separator or AccessibleRole.Grip => AtSpiRole.Separator,
        AccessibleRole.Dialog => AtSpiRole.Dialog,
        AccessibleRole.Alert => AtSpiRole.Alert,
        AccessibleRole.Document => AtSpiRole.DocumentFrame,
        AccessibleRole.Application => AtSpiRole.Application,
        AccessibleRole.WhiteSpace => AtSpiRole.Filler,
        AccessibleRole.Client or AccessibleRole.Pane or AccessibleRole.Window or AccessibleRole.Grouping or AccessibleRole.Border
            or AccessibleRole.PropertyPage or AccessibleRole.Column => node.Scroll is { } scroll && (scroll.VerticallyScrollable || scroll.HorizontallyScrollable)
                ? AtSpiRole.ScrollPane
                : StructuralRole(node),
        _ => node.Children.Count > 0 ? StructuralRole(node) : AtSpiRole.Unknown,
    };

    /// <summary>
    ///  A container: a panel when it has a name (a GroupBox, a tab page, a panel with an AccessibleName: Orca reads it
    ///  when the focus enters it), a filler without one (a layout panel, which Orca does not announce, as GTK's boxes).
    /// </summary>
    private static AtSpiRole StructuralRole(PlatformAccessibleNode node) => string.IsNullOrWhiteSpace(node.Name) ? AtSpiRole.Filler : AtSpiRole.Panel;

    /// <summary>The AT-SPI2 relation types (AtspiRelationType).</summary>
    public enum AtSpiRelation : uint
    {
        LabelFor = 1,
        LabelledBy = 2,
        ControllerFor = 3,
        ControlledBy = 4,
        MemberOf = 5,
    }

    /// <summary>The AT-SPI2 relation of a relation of a node.</summary>
    public static AtSpiRelation AtSpiRelationOf(PlatformAccessibleRelationType type) => type switch
    {
        PlatformAccessibleRelationType.LabelFor => AtSpiRelation.LabelFor,
        PlatformAccessibleRelationType.LabelledBy => AtSpiRelation.LabelledBy,
        PlatformAccessibleRelationType.ControllerFor => AtSpiRelation.ControllerFor,
        PlatformAccessibleRelationType.ControlledBy => AtSpiRelation.ControlledBy,
        _ => AtSpiRelation.MemberOf,
    };

    /// <summary>
    ///  The AT-SPI2 role of the root of a top-level window: a frame, a dialog for a modal form, a window for a popup
    ///  (or the role of its content when it has one: a menu, a list).
    /// </summary>
    public static AtSpiRole AtSpiWindowRole(PlatformAccessibleNode root, bool popup, bool modal)
    {
        if (popup)
        {
            AtSpiRole content = AtSpiRoleOf(root);
            return content is AtSpiRole.Panel or AtSpiRole.Filler or AtSpiRole.ScrollPane or AtSpiRole.Unknown ? AtSpiRole.Window : content;
        }

        return modal || root.Role is AccessibleRole.Dialog ? AtSpiRole.Dialog : AtSpiRole.Frame;
    }

    /// <summary>The role name of AT-SPI2 (atspi_role_get_name): what Orca reads when it has no translation.</summary>
    public static string AtSpiRoleName(AtSpiRole role) => role switch
    {
        AtSpiRole.Alert => "alert",
        AtSpiRole.Animation => "animation",
        AtSpiRole.CheckBox => "check box",
        AtSpiRole.CheckMenuItem => "check menu item",
        AtSpiRole.ColumnHeader => "column header",
        AtSpiRole.ComboBox => "combo box",
        AtSpiRole.Dial => "dial",
        AtSpiRole.Dialog => "dialog",
        AtSpiRole.Filler => "filler",
        AtSpiRole.Frame => "frame",
        AtSpiRole.Image => "image",
        AtSpiRole.Label => "label",
        AtSpiRole.List => "list",
        AtSpiRole.ListItem => "list item",
        AtSpiRole.Menu => "menu",
        AtSpiRole.MenuBar => "menu bar",
        AtSpiRole.MenuItem => "menu item",
        AtSpiRole.PageTab => "page tab",
        AtSpiRole.PageTabList => "page tab list",
        AtSpiRole.Panel => "panel",
        AtSpiRole.PasswordText => "password text",
        AtSpiRole.ProgressBar => "progress bar",
        AtSpiRole.PushButton => "push button",
        AtSpiRole.RadioButton => "radio button",
        AtSpiRole.RowHeader => "row header",
        AtSpiRole.ScrollBar => "scroll bar",
        AtSpiRole.ScrollPane => "scroll pane",
        AtSpiRole.Separator => "separator",
        AtSpiRole.Slider => "slider",
        AtSpiRole.SpinButton => "spin button",
        AtSpiRole.StatusBar => "status bar",
        AtSpiRole.Table => "table",
        AtSpiRole.TableCell => "table cell",
        AtSpiRole.TableColumnHeader => "table column header",
        AtSpiRole.TableRowHeader => "table row header",
        AtSpiRole.Text => "text",
        AtSpiRole.ToggleButton => "toggle button",
        AtSpiRole.ToolBar => "tool bar",
        AtSpiRole.ToolTip => "tool tip",
        AtSpiRole.Tree => "tree",
        AtSpiRole.Window => "window",
        AtSpiRole.Application => "application",
        AtSpiRole.Chart => "chart",
        AtSpiRole.DocumentFrame => "document frame",
        AtSpiRole.Link => "link",
        AtSpiRole.TableRow => "table row",
        AtSpiRole.TreeItem => "tree item",
        AtSpiRole.TitleBar => "title bar",
        AtSpiRole.Invalid => "invalid",
        _ => "unknown",
    };

    /// <summary>
    ///  The AT-SPI2 state set of a node, as the 64 bits of <c>GetState</c> (bit <see cref="AtSpiState"/>).
    ///  <paramref name="windowActive"/> adds <see cref="AtSpiState.Active"/> to the root of the active window;
    ///  <paramref name="multiLine"/> tells a multi-line text box from a single-line one.
    /// </summary>
    public static ulong AtSpiStatesOf(PlatformAccessibleNode node, bool windowActive = false, bool multiLine = false)
    {
        ulong set = 0;
        AccessibleStates states = node.States;
        bool invisible = (states & AccessibleStates.Invisible) != 0;
        if (!invisible)
        {
            Add(AtSpiState.Visible);
            if (!node.IsOffscreen)
            {
                Add(AtSpiState.Showing);
            }
        }

        if (node.IsEnabled)
        {
            Add(AtSpiState.Enabled);
            Add(AtSpiState.Sensitive);
        }

        if (node.IsFocusable)
        {
            Add(AtSpiState.Focusable);
        }

        if (node.IsFocused)
        {
            Add(AtSpiState.Focused);
        }

        if (node.IsSelectable)
        {
            Add(AtSpiState.Selectable);
        }

        if (node.IsSelected)
        {
            Add(AtSpiState.Selected);
        }

        if (node.IsCheckable && node.Role is not (AccessibleRole.PushButton or AccessibleRole.RadioButton))
        {
            Add(AtSpiState.Checkable);
        }

        if (node.IsChecked)
        {
            Add(AtSpiState.Checked);
        }

        if ((states & AccessibleStates.Mixed) != 0)
        {
            Add(AtSpiState.Indeterminate);
        }

        if ((states & AccessibleStates.Pressed) != 0 && ReportsPressed(node))
        {
            Add(AtSpiState.Pressed);
        }

        if (node.IsExpanded || node.IsCollapsed || (node.Actions & (PlatformAccessibleActions.Expand | PlatformAccessibleActions.Collapse)) != 0)
        {
            Add(AtSpiState.Expandable);
        }

        if (node.IsExpanded)
        {
            Add(AtSpiState.Expanded);
        }

        if (node.IsCollapsed)
        {
            Add(AtSpiState.Collapsed);
        }

        if ((states & AccessibleStates.Busy) != 0)
        {
            Add(AtSpiState.Busy);
        }

        if ((states & (AccessibleStates.MultiSelectable | AccessibleStates.ExtSelectable)) != 0)
        {
            Add(AtSpiState.Multiselectable);
        }

        if ((states & AccessibleStates.HasPopup) != 0 || node.Role is AccessibleRole.ButtonMenu or AccessibleRole.ButtonDropDown or AccessibleRole.SplitButton)
        {
            Add(AtSpiState.HasPopup);
        }

        if ((states & AccessibleStates.Default) != 0)
        {
            Add(AtSpiState.IsDefault);
        }

        if ((states & AccessibleStates.Traversed) != 0)
        {
            Add(AtSpiState.Visited);
        }

        if ((states & AccessibleStates.Animated) != 0)
        {
            Add(AtSpiState.Animated);
        }

        if (node.Role is AccessibleRole.Text or AccessibleRole.HotkeyField or AccessibleRole.IpAddress)
        {
            Add(multiLine ? AtSpiState.MultiLine : AtSpiState.SingleLine);
            Add(AtSpiState.SelectableText);
            if (IsEditableText(node))
            {
                Add(AtSpiState.Editable);
            }
            else
            {
                Add(AtSpiState.ReadOnly);
            }
        }
        else if (node.IsReadOnly && (node.Actions & (PlatformAccessibleActions.SetValue | PlatformAccessibleActions.SetRangeValue)) == 0
            && node.Role is AccessibleRole.ComboBox or AccessibleRole.SpinButton or AccessibleRole.Slider)
        {
            Add(AtSpiState.ReadOnly);
        }

        if (node.Role is AccessibleRole.Slider or AccessibleRole.ScrollBar or AccessibleRole.ProgressBar or AccessibleRole.Separator
            or AccessibleRole.ToolBar)
        {
            Add(node.Bounds.Height > node.Bounds.Width ? AtSpiState.Vertical : AtSpiState.Horizontal);
        }

        if (node.Parent is null)
        {
            Add(AtSpiState.Resizable);
            if (windowActive)
            {
                Add(AtSpiState.Active);
            }
        }

        return set;

        void Add(AtSpiState state) => set |= 1UL << (int)state;
    }

    /// <summary>
    ///  Whether the pressed state of a node is reported. Not for check boxes, toggle and radio buttons: theirs is the space
    ///  bar or the mouse button held down, before the state changes, and Orca reads a control again at each change of
    ///  <c>pressed</c> ("checked", the old state, then "not checked" twice). Their state is <c>checked</c>.
    /// </summary>
    private static bool ReportsPressed(PlatformAccessibleNode node) => node.Role is not (AccessibleRole.CheckButton or AccessibleRole.RadioButton);

    /// <summary>
    ///  The AT-SPI2 states (their names in <c>object:state-changed:&lt;name&gt;</c> events) that a change of
    ///  <paramref name="changed"/> affects, with their new value on <paramref name="node"/>.
    /// </summary>
    public static IEnumerable<(string Name, bool Value)> AtSpiStateChanges(PlatformAccessibleNode node, AccessibleStates changed)
    {
        AccessibleStates states = node.States;
        if ((changed & AccessibleStates.Checked) != 0)
        {
            yield return ("checked", node.IsChecked);
        }

        if ((changed & AccessibleStates.Mixed) != 0)
        {
            yield return ("indeterminate", (states & AccessibleStates.Mixed) != 0);
        }

        if ((changed & AccessibleStates.Selected) != 0)
        {
            yield return ("selected", node.IsSelected);
        }

        if ((changed & AccessibleStates.Expanded) != 0)
        {
            yield return ("expanded", node.IsExpanded);
        }

        if ((changed & AccessibleStates.Collapsed) != 0)
        {
            yield return ("collapsed", node.IsCollapsed);
        }

        if ((changed & AccessibleStates.Unavailable) != 0)
        {
            yield return ("enabled", node.IsEnabled);
            yield return ("sensitive", node.IsEnabled);
        }

        if ((changed & AccessibleStates.Pressed) != 0 && ReportsPressed(node))
        {
            yield return ("pressed", (states & AccessibleStates.Pressed) != 0);
        }

        if ((changed & AccessibleStates.Busy) != 0)
        {
            yield return ("busy", (states & AccessibleStates.Busy) != 0);
        }

        if ((changed & AccessibleStates.ReadOnly) != 0)
        {
            yield return ("read-only", node.IsReadOnly);
            if (node.Role is AccessibleRole.Text)
            {
                yield return ("editable", IsEditableText(node));
            }
        }

        if ((changed & AccessibleStates.Invisible) != 0)
        {
            bool visible = (states & AccessibleStates.Invisible) == 0;
            yield return ("visible", visible);
            yield return ("showing", visible && !node.IsOffscreen);
        }
        else if ((changed & AccessibleStates.Offscreen) != 0)
        {
            yield return ("showing", !node.IsOffscreen && (states & AccessibleStates.Invisible) == 0);
        }

        if ((changed & AccessibleStates.Focusable) != 0)
        {
            yield return ("focusable", node.IsFocusable);
        }

        if ((changed & AccessibleStates.Traversed) != 0)
        {
            yield return ("visited", (states & AccessibleStates.Traversed) != 0);
        }
    }

    /// <summary>
    ///  The actions of the AT-SPI2 Action interface of a node, the default one (<see cref="ClickAction"/>) first, with
    ///  their names (<c>click</c>, <c>toggle</c>, <c>select</c>, <c>expand or contract</c>...).
    /// </summary>
    public static List<(string Name, PlatformAccessibleAction Action)> AtSpiActions(PlatformAccessibleNode node)
    {
        List<(string Name, PlatformAccessibleAction Action)> actions = [];
        PlatformAccessibleActions supported = node.Actions;
        if ((supported & PlatformAccessibleActions.Invoke) != 0)
        {
            actions.Add(("click", PlatformAccessibleAction.Invoke));
        }

        if ((supported & PlatformAccessibleActions.Toggle) != 0)
        {
            actions.Add(("toggle", PlatformAccessibleAction.Toggle));
        }

        if ((supported & PlatformAccessibleActions.Select) != 0)
        {
            actions.Add(("select", PlatformAccessibleAction.Select));
        }

        if ((supported & PlatformAccessibleActions.Expand) != 0 && !node.IsExpanded)
        {
            actions.Add(("expand", PlatformAccessibleAction.Expand));
        }

        if ((supported & PlatformAccessibleActions.Collapse) != 0 && node.IsExpanded)
        {
            actions.Add(("collapse", PlatformAccessibleAction.Collapse));
        }

        if ((supported & PlatformAccessibleActions.ScrollForward) != 0)
        {
            actions.Add(("scroll forward", PlatformAccessibleAction.ScrollForward));
        }

        if ((supported & PlatformAccessibleActions.ScrollBackward) != 0)
        {
            actions.Add(("scroll backward", PlatformAccessibleAction.ScrollBackward));
        }

        // The default action first (what a screen reader's "activate" does).
        if (ClickAction(node) is { } click)
        {
            int index = actions.FindIndex(a => a.Action == click);
            if (index > 0)
            {
                (string, PlatformAccessibleAction) first = actions[index];
                actions.RemoveAt(index);
                actions.Insert(0, first);
            }
        }

        return actions;
    }
}
