// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Win32.Interop;

namespace System.Windows.Forms.Platform.Win32;

/// <summary>
///  The platform-neutral part of the UI Automation provider: MSAA roles and states to UI Automation control types,
///  patterns and pattern states (what OLEACC's MSAA-to-UIA proxy and the upstream providers answer). Tested on every OS.
/// </summary>
internal static class Win32UiaMapping
{
    public const int Button = 50000;
    public const int Calendar = 50001;
    public const int CheckBox = 50002;
    public const int ComboBox = 50003;
    public const int Edit = 50004;
    public const int Hyperlink = 50005;
    public const int Image = 50006;
    public const int ListItem = 50007;
    public const int List = 50008;
    public const int Menu = 50009;
    public const int MenuBar = 50010;
    public const int MenuItem = 50011;
    public const int ProgressBar = 50012;
    public const int RadioButton = 50013;
    public const int ScrollBar = 50014;
    public const int Slider = 50015;
    public const int Spinner = 50016;
    public const int StatusBar = 50017;
    public const int Tab = 50018;
    public const int TabItem = 50019;
    public const int Text = 50020;
    public const int ToolBar = 50021;
    public const int ToolTip = 50022;
    public const int Tree = 50023;
    public const int TreeItem = 50024;
    public const int Custom = 50025;
    public const int Group = 50026;
    public const int Thumb = 50027;
    public const int DataGrid = 50028;
    public const int DataItem = 50029;
    public const int Document = 50030;
    public const int SplitButton = 50031;
    public const int Window = 50032;
    public const int Pane = 50033;
    public const int Header = 50034;
    public const int HeaderItem = 50035;
    public const int Table = 50036;
    public const int TitleBar = 50037;
    public const int Separator = 50038;

    /// <summary>The control type of a node. The root of a form is a window; the root of a menu, a menu.</summary>
    public static int ControlType(PlatformAccessibleNode node)
    {
        if (node.Parent is null)
        {
            return node.Role switch
            {
                AccessibleRole.MenuPopup or AccessibleRole.MenuBar => Menu,
                AccessibleRole.ToolTip => ToolTip,
                AccessibleRole.List => List,
                _ => Window,
            };
        }

        // A month calendar is a calendar (its months are tables of days).
        if (node.IsControl && node.ClassName == "MonthCalendar" && node.Role == AccessibleRole.Table)
        {
            return Calendar;
        }

        // An item of a list in details view is a row of cells (as upstream's ListView details items).
        if (node.Role == AccessibleRole.ListItem && PlatformAccessibilityTable.IsRow(node))
        {
            return DataItem;
        }

        return ControlType(node.Role);
    }

    /// <summary>The control type of an MSAA role (as OLEACC's MSAA proxy maps them).</summary>
    public static int ControlType(AccessibleRole role) => role switch
    {
        AccessibleRole.PushButton or AccessibleRole.ButtonDropDownGrid or AccessibleRole.ButtonMenu => Button,
        AccessibleRole.ButtonDropDown or AccessibleRole.SplitButton => SplitButton,
        AccessibleRole.CheckButton => CheckBox,
        AccessibleRole.RadioButton => RadioButton,
        AccessibleRole.Text or AccessibleRole.HotkeyField or AccessibleRole.IpAddress => Edit,
        AccessibleRole.StaticText => Text,
        AccessibleRole.Link => Hyperlink,
        AccessibleRole.ComboBox or AccessibleRole.DropList => ComboBox,
        AccessibleRole.List => List,
        AccessibleRole.ListItem => ListItem,
        AccessibleRole.Outline => Tree,
        AccessibleRole.OutlineItem or AccessibleRole.OutlineButton => TreeItem,
        AccessibleRole.PageTabList => Tab,
        AccessibleRole.PageTab => TabItem,
        AccessibleRole.MenuBar => MenuBar,
        AccessibleRole.MenuPopup => Menu,
        AccessibleRole.MenuItem => MenuItem,
        AccessibleRole.ToolBar => ToolBar,
        AccessibleRole.StatusBar => StatusBar,
        AccessibleRole.ProgressBar => ProgressBar,
        AccessibleRole.Slider or AccessibleRole.Dial => Slider,
        AccessibleRole.ScrollBar => ScrollBar,
        AccessibleRole.SpinButton => Spinner,
        AccessibleRole.Grouping => Group,
        AccessibleRole.Graphic or AccessibleRole.Animation or AccessibleRole.Chart or AccessibleRole.Diagram => Image,
        AccessibleRole.Table => Table,
        AccessibleRole.Row or AccessibleRole.Cell => DataItem,
        AccessibleRole.ColumnHeader or AccessibleRole.RowHeader => HeaderItem,
        AccessibleRole.Column => Header,
        AccessibleRole.Separator => Separator,
        AccessibleRole.ToolTip or AccessibleRole.HelpBalloon => ToolTip,
        AccessibleRole.Document => Document,
        AccessibleRole.TitleBar => TitleBar,
        AccessibleRole.Grip or AccessibleRole.Indicator => Thumb,
        AccessibleRole.Window or AccessibleRole.Application => Window,
        AccessibleRole.Client or AccessibleRole.Pane or AccessibleRole.PropertyPage or AccessibleRole.Dialog or AccessibleRole.Border => Pane,
        _ => Custom,
    };

    /// <summary>Whether the node supports a pattern (from its actions, value and role).</summary>
    public static bool SupportsPattern(PlatformAccessibleNode node, int patternId)
    {
        PlatformAccessibleActions actions = node.Actions;
        return patternId switch
        {
            Uia.InvokePattern => (actions & PlatformAccessibleActions.Invoke) != 0,
            Uia.TogglePattern => (actions & PlatformAccessibleActions.Toggle) != 0,
            Uia.ValuePattern => (actions & PlatformAccessibleActions.SetValue) != 0
                || (node.Value is not null && node.Range is null && node.Role is AccessibleRole.Text or AccessibleRole.ComboBox
                    or AccessibleRole.SpinButton or AccessibleRole.Cell or AccessibleRole.DropList or AccessibleRole.Link),
            Uia.RangeValuePattern => node.Range is not null,
            Uia.ExpandCollapsePattern => (actions & (PlatformAccessibleActions.Expand | PlatformAccessibleActions.Collapse)) != 0,
            Uia.SelectionItemPattern => (actions & PlatformAccessibleActions.Select) != 0
                && (node.Role is AccessibleRole.ListItem or AccessibleRole.OutlineItem or AccessibleRole.PageTab or AccessibleRole.RadioButton
                    or AccessibleRole.Cell or AccessibleRole.Row
                    || (node.Role is AccessibleRole.CheckButton && !node.IsControl)),
            Uia.SelectionPattern => IsSelectionContainer(node.Role),
            Uia.ScrollPattern => node.Scroll is not null,
            Uia.ScrollItemPattern => (actions & PlatformAccessibleActions.ScrollIntoView) != 0,
            _ => false,
        };
    }

    /// <summary>The roles whose children are selectable items (ISelectionProvider).</summary>
    public static bool IsSelectionContainer(AccessibleRole role)
        => role is AccessibleRole.List or AccessibleRole.Outline or AccessibleRole.PageTabList or AccessibleRole.Table;

    /// <summary>ToggleState: Off 0, On 1, Indeterminate 2.</summary>
    public static int ToggleState(AccessibleStates states)
        => (states & AccessibleStates.Checked) != 0 ? 1 : (states & AccessibleStates.Mixed) != 0 ? 2 : 0;

    /// <summary>ExpandCollapseState: Collapsed 0, Expanded 1, PartiallyExpanded 2, LeafNode 3.</summary>
    public static int ExpandCollapseState(AccessibleStates states)
        => (states & AccessibleStates.Expanded) != 0 ? 1 : (states & AccessibleStates.Collapsed) != 0 ? 0 : 3;

    /// <summary>The 1-based level of a tree item (UIA_LevelPropertyId).</summary>
    public static int Level(PlatformAccessibleNode node)
    {
        int level = 1;
        for (PlatformAccessibleNode? parent = node.Parent; parent is { Role: AccessibleRole.OutlineItem }; parent = parent.Parent)
        {
            level++;
        }

        return level;
    }

    /// <summary>The platform action of a UI Automation ScrollAmount on an axis.</summary>
    public static PlatformAccessibleAction ScrollAction(int amount, bool vertical) => (amount, vertical) switch
    {
        (Uia.LargeIncrement, true) => PlatformAccessibleAction.ScrollForward,
        (Uia.LargeDecrement, true) => PlatformAccessibleAction.ScrollBackward,
        (Uia.SmallIncrement, true) => PlatformAccessibleAction.ScrollLineForward,
        (Uia.SmallDecrement, true) => PlatformAccessibleAction.ScrollLineBackward,
        (Uia.LargeIncrement or Uia.SmallIncrement, false) => PlatformAccessibleAction.ScrollRight,
        _ => PlatformAccessibleAction.ScrollLeft,
    };
}
