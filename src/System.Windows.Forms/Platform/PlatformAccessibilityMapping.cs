// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform;

/// <summary>
///  The platform-neutral part of the accessibility bridges of the backends that are not tested on every OS: MSAA roles
///  and states of a <see cref="PlatformAccessibleNode"/> to the class names of Android's AccessibilityNodeInfo, the roles
///  and subroles of macOS's NSAccessibility and the traits of iOS's UIAccessibility. Only strings and numbers, so that
///  the headless tests cover them (the UI Automation mapping of the Win32 backend is Win32UiaMapping).
/// </summary>
public static partial class PlatformAccessibilityMapping
{
    // ---------------------------------------------------------------------------------------------------------
    // Common
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  What a tap (Android's ACTION_CLICK, iOS's accessibilityActivate, macOS's AXPress) does on the node: its default
    ///  action, else toggling, selecting or focusing it; <see langword="null"/> when it does nothing.
    /// </summary>
    public static PlatformAccessibleAction? ClickAction(PlatformAccessibleNode node)
    {
        PlatformAccessibleActions actions = node.Actions;
        if ((actions & PlatformAccessibleActions.Invoke) != 0)
        {
            return PlatformAccessibleAction.Invoke;
        }

        if ((actions & PlatformAccessibleActions.Toggle) != 0)
        {
            return PlatformAccessibleAction.Toggle;
        }

        if ((actions & PlatformAccessibleActions.Select) != 0)
        {
            return PlatformAccessibleAction.Select;
        }

        if ((actions & PlatformAccessibleActions.Expand) != 0 && node.IsCollapsed)
        {
            return PlatformAccessibleAction.Expand;
        }

        if ((actions & PlatformAccessibleActions.Collapse) != 0 && node.IsExpanded)
        {
            return PlatformAccessibleAction.Collapse;
        }

        return (actions & PlatformAccessibleActions.Focus) != 0 ? PlatformAccessibleAction.Focus : null;
    }

    /// <summary>Whether the node is an editable text (a text box, the edit of a combo box or an up-down).</summary>
    public static bool IsEditableText(PlatformAccessibleNode node)
        => node.Role is AccessibleRole.Text && !node.IsReadOnly && (node.Actions & PlatformAccessibleActions.SetValue) != 0;

    /// <summary>
    ///  Whether a screen reader should stop on the node on its own (rather than read it as part of its container): it
    ///  has a name, a value or an action, or is a container a user moves into (a list, a tree, a table).
    /// </summary>
    public static bool IsImportant(PlatformAccessibleNode node)
    {
        if (node.Parent is null)
        {
            return false;
        }

        // (Being focusable, scrollable or scrolled into view alone does not make an element: a panel is all of them.)
        const PlatformAccessibleActions Incidental = PlatformAccessibleActions.ScrollIntoView | PlatformAccessibleActions.ScrollForward
            | PlatformAccessibleActions.ScrollBackward | PlatformAccessibleActions.Focus;
        if ((node.Actions & ~Incidental) != 0)
        {
            return true;
        }

        return node.Role switch
        {
            AccessibleRole.Client or AccessibleRole.Pane or AccessibleRole.Window or AccessibleRole.Grouping or AccessibleRole.Border
                or AccessibleRole.Separator or AccessibleRole.WhiteSpace or AccessibleRole.None => false,
            _ => !string.IsNullOrEmpty(node.Name) || !string.IsNullOrEmpty(node.Value) || node.Range is not null,
        };
    }

    /// <summary>The 1-based level of a tree item.</summary>
    public static int Level(PlatformAccessibleNode node)
    {
        int level = 1;
        for (PlatformAccessibleNode? parent = node.Parent; parent is { Role: AccessibleRole.OutlineItem }; parent = parent.Parent)
        {
            level++;
        }

        return level;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Android (AccessibilityNodeInfo)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  The class name of the AccessibilityNodeInfo of a node: the Android widget TalkBack speaks the role of ("button",
    ///  "check box", "edit box"...).
    /// </summary>
    public static string AndroidClassName(PlatformAccessibleNode node) => node.Role switch
    {
        AccessibleRole.PushButton or AccessibleRole.ButtonDropDown or AccessibleRole.ButtonDropDownGrid or AccessibleRole.ButtonMenu
            or AccessibleRole.SplitButton or AccessibleRole.OutlineButton => "android.widget.Button",
        AccessibleRole.CheckButton => "android.widget.CheckBox",
        AccessibleRole.RadioButton => "android.widget.RadioButton",
        AccessibleRole.Text => node.IsReadOnly ? "android.widget.TextView" : "android.widget.EditText",
        AccessibleRole.StaticText or AccessibleRole.Link or AccessibleRole.TitleBar or AccessibleRole.ToolTip
            or AccessibleRole.HelpBalloon or AccessibleRole.ColumnHeader or AccessibleRole.RowHeader => "android.widget.TextView",
        AccessibleRole.ComboBox or AccessibleRole.DropList => "android.widget.Spinner",
        AccessibleRole.List when node.IsTable => "android.widget.GridView",
        AccessibleRole.List or AccessibleRole.Outline or AccessibleRole.MenuPopup => "android.widget.ListView",
        AccessibleRole.Table => "android.widget.GridView",
        AccessibleRole.PageTabList => "android.widget.TabWidget",
        AccessibleRole.Slider or AccessibleRole.Dial => "android.widget.SeekBar",
        AccessibleRole.ProgressBar => "android.widget.ProgressBar",
        AccessibleRole.Graphic or AccessibleRole.Animation or AccessibleRole.Chart or AccessibleRole.Diagram => "android.widget.ImageView",
        AccessibleRole.SpinButton => "android.widget.NumberPicker",
        AccessibleRole.ScrollBar => "android.widget.AbsSeekBar",
        _ when node.Scroll is { } scroll && (scroll.VerticallyScrollable || scroll.HorizontallyScrollable)
            => scroll.VerticallyScrollable ? "android.widget.ScrollView" : "android.widget.HorizontalScrollView",
        _ => node.Children.Count > 0 ? "android.view.ViewGroup" : "android.view.View",
    };

    /// <summary>The role description TalkBack speaks for the roles Android has no widget for, or <see langword="null"/>.</summary>
    public static string? AndroidRoleDescription(PlatformAccessibleNode node) => node.Role switch
    {
        AccessibleRole.Link => SR.NTAccRoleLink,
        AccessibleRole.PageTab => SR.NTAccRoleTab,
        AccessibleRole.MenuItem => SR.NTAccRoleMenuItem,
        AccessibleRole.MenuBar => SR.NTAccRoleMenuBar,
        AccessibleRole.ToolBar => SR.NTAccRoleToolbar,
        AccessibleRole.StatusBar => SR.NTAccRoleStatusBar,
        AccessibleRole.Outline => SR.NTAccRoleTree,
        AccessibleRole.OutlineItem => SR.NTAccRoleTreeItem,
        AccessibleRole.ColumnHeader or AccessibleRole.RowHeader => SR.NTAccRoleHeader,
        AccessibleRole.SplitButton or AccessibleRole.ButtonDropDown => SR.NTAccRoleSplitButton,
        AccessibleRole.ButtonMenu => SR.NTAccRoleMenuButton,
        _ => null,
    };

    // ---------------------------------------------------------------------------------------------------------
    // macOS (NSAccessibility)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The NSAccessibilityRole of a node (the root of a form is a group inside the window of AppKit).</summary>
    public static string MacRole(PlatformAccessibleNode node) => node.Role switch
    {
        AccessibleRole.PushButton or AccessibleRole.ButtonDropDownGrid or AccessibleRole.OutlineButton => "AXButton",
        AccessibleRole.ButtonMenu or AccessibleRole.ButtonDropDown or AccessibleRole.SplitButton => "AXMenuButton",
        AccessibleRole.CheckButton => "AXCheckBox",
        AccessibleRole.RadioButton or AccessibleRole.PageTab => "AXRadioButton",
        AccessibleRole.Text or AccessibleRole.HotkeyField or AccessibleRole.IpAddress
            => node.Text is { IsMultiline: true } ? "AXTextArea" : node.IsReadOnly && !node.IsPassword ? "AXStaticText" : "AXTextField",
        AccessibleRole.StaticText or AccessibleRole.TitleBar => "AXStaticText",
        AccessibleRole.Link => "AXLink",
        AccessibleRole.ComboBox => "AXComboBox",
        AccessibleRole.DropList => "AXPopUpButton",
        AccessibleRole.List when node.IsTable => "AXTable",
        AccessibleRole.List => "AXList",
        AccessibleRole.ListItem when PlatformAccessibilityTable.IsRow(node) => "AXRow",
        AccessibleRole.ListItem => "AXStaticText",
        AccessibleRole.Outline => "AXOutline",
        AccessibleRole.OutlineItem => "AXRow",
        AccessibleRole.Table => "AXTable",
        AccessibleRole.Row => "AXRow",
        AccessibleRole.Cell => "AXCell",
        AccessibleRole.Column => "AXColumn",
        AccessibleRole.ColumnHeader or AccessibleRole.RowHeader => "AXButton",
        AccessibleRole.PageTabList => "AXTabGroup",
        AccessibleRole.MenuBar => "AXMenuBar",
        AccessibleRole.MenuPopup => "AXMenu",
        AccessibleRole.MenuItem => "AXMenuItem",
        AccessibleRole.ToolBar => "AXToolbar",
        AccessibleRole.StatusBar or AccessibleRole.Grouping or AccessibleRole.Client or AccessibleRole.Pane or AccessibleRole.Window
            or AccessibleRole.Dialog or AccessibleRole.PropertyPage or AccessibleRole.Border => "AXGroup",
        AccessibleRole.ProgressBar => "AXProgressIndicator",
        AccessibleRole.Slider or AccessibleRole.Dial => "AXSlider",
        AccessibleRole.ScrollBar => "AXScrollBar",
        AccessibleRole.SpinButton => "AXIncrementor",
        AccessibleRole.Graphic or AccessibleRole.Animation or AccessibleRole.Chart or AccessibleRole.Diagram => "AXImage",
        AccessibleRole.Separator => "AXSplitter",
        AccessibleRole.ToolTip or AccessibleRole.HelpBalloon => "AXHelpTag",
        AccessibleRole.Document => "AXTextArea",
        _ when node.Scroll is not null => "AXScrollArea",
        _ => "AXGroup",
    };

    /// <summary>The NSAccessibilitySubrole of a node, or <see langword="null"/>.</summary>
    public static string? MacSubrole(PlatformAccessibleNode node) => node.Role switch
    {
        AccessibleRole.PageTab => "AXTabButton",
        AccessibleRole.Text when node.IsPassword => "AXSecureTextField",
        AccessibleRole.OutlineItem => "AXOutlineRow",
        AccessibleRole.CheckButton when !node.IsControl => "AXToggle",
        AccessibleRole.ColumnHeader => "AXSortButton",
        _ => null,
    };

    // ---------------------------------------------------------------------------------------------------------
    // iOS (UIAccessibility)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>UIAccessibilityTraits values (UIAccessibilityConstants.h).</summary>
    [Flags]
    public enum IOSTraits : ulong
    {
        None = 0,
        Button = 1 << 0,
        Link = 1 << 1,
        Image = 1 << 2,
        Selected = 1 << 3,
        StaticText = 1 << 6,
        NotEnabled = 1 << 8,
        UpdatesFrequently = 1 << 9,
        SearchField = 1 << 10,
        Adjustable = 1 << 12,
        TabBar = 1 << 15,
        Header = 1 << 16,
    }

    /// <summary>The UIAccessibilityTraits of a node.</summary>
    public static IOSTraits IOSTraitsOf(PlatformAccessibleNode node)
    {
        IOSTraits traits = node.Role switch
        {
            AccessibleRole.PushButton or AccessibleRole.ButtonDropDown or AccessibleRole.ButtonDropDownGrid or AccessibleRole.ButtonMenu
                or AccessibleRole.SplitButton or AccessibleRole.OutlineButton or AccessibleRole.CheckButton or AccessibleRole.RadioButton
                or AccessibleRole.PageTab or AccessibleRole.MenuItem or AccessibleRole.ComboBox or AccessibleRole.DropList
                or AccessibleRole.ListItem or AccessibleRole.OutlineItem => IOSTraits.Button,
            AccessibleRole.Link => IOSTraits.Link,
            AccessibleRole.Graphic or AccessibleRole.Animation or AccessibleRole.Chart or AccessibleRole.Diagram => IOSTraits.Image,
            AccessibleRole.StaticText or AccessibleRole.TitleBar or AccessibleRole.ToolTip or AccessibleRole.HelpBalloon => IOSTraits.StaticText,
            AccessibleRole.Text when node.IsReadOnly => IOSTraits.StaticText,
            AccessibleRole.ColumnHeader or AccessibleRole.RowHeader => IOSTraits.Header | IOSTraits.Button,
            AccessibleRole.PageTabList => IOSTraits.TabBar,
            AccessibleRole.ProgressBar => IOSTraits.UpdatesFrequently,
            _ => IOSTraits.None,
        };

        if (node.Range is not null && (node.Actions & PlatformAccessibleActions.SetRangeValue) != 0)
        {
            traits |= IOSTraits.Adjustable;
        }

        if (node.IsSelected || (node.IsChecked && node.Role is AccessibleRole.CheckButton or AccessibleRole.RadioButton))
        {
            traits |= IOSTraits.Selected;
        }

        if (!node.IsEnabled)
        {
            traits |= IOSTraits.NotEnabled;
        }

        return traits;
    }

    /// <summary>
    ///  The accessibilityValue of a node on iOS and the AXValue description of a check box: its value, else the check
    ///  state or the position of its range, else <see langword="null"/>.
    /// </summary>
    public static string? SpokenValue(PlatformAccessibleNode node)
    {
        if (node.IsPassword)
        {
            return node.Value is { Length: > 0 } secret ? new string('•', secret.Length) : null;
        }

        // (The value of a tree item is its level, which the platforms have their own properties for.)
        if (!string.IsNullOrEmpty(node.Value) && node.Value != node.Name && node.Role is not AccessibleRole.OutlineItem)
        {
            return node.Value;
        }

        if (node.IsCheckable && node.Role is AccessibleRole.CheckButton)
        {
            return (node.States & AccessibleStates.Mixed) != 0 ? "mixed" : node.IsChecked ? "checked" : "not checked";
        }

        if (node.Range is { } range)
        {
            double span = range.Maximum - range.Minimum;
            return span > 0 && node.Role is AccessibleRole.ProgressBar
                ? $"{Math.Round((range.Current - range.Minimum) * 100 / span)}%"
                : range.Current.ToString(Globalization.CultureInfo.CurrentCulture);
        }

        if (node.IsExpanded)
        {
            return "expanded";
        }

        return node.IsCollapsed ? "collapsed" : null;
    }
}
