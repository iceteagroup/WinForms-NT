// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Win32;
using System.Windows.Forms.Platform.Win32.Interop;

namespace System.Windows.Forms.Win32.Tests;

/// <summary>The platform-neutral part of the UI Automation provider (runs on every OS).</summary>
public class UiaMappingTests
{
    private static PlatformAccessibleNode Node(AccessibleRole role, AccessibleStates states = AccessibleStates.None,
        PlatformAccessibleActions actions = PlatformAccessibleActions.None, string? value = null, bool control = true, PlatformAccessibleNode? parent = null)
    {
        PlatformAccessibleNode node = new(1, null!) { Role = role, States = states, Actions = actions, Value = value, IsControl = control };
        if (parent is not null)
        {
            parent.SetChildren([node]);
        }
        else
        {
            PlatformAccessibleNode root = new(2, null!) { Role = AccessibleRole.Client };
            root.SetChildren([node]);
        }

        return node;
    }

    [Theory]
    [InlineData(AccessibleRole.PushButton, Win32UiaMapping.Button)]
    [InlineData(AccessibleRole.CheckButton, Win32UiaMapping.CheckBox)]
    [InlineData(AccessibleRole.RadioButton, Win32UiaMapping.RadioButton)]
    [InlineData(AccessibleRole.Text, Win32UiaMapping.Edit)]
    [InlineData(AccessibleRole.StaticText, Win32UiaMapping.Text)]
    [InlineData(AccessibleRole.Link, Win32UiaMapping.Hyperlink)]
    [InlineData(AccessibleRole.ComboBox, Win32UiaMapping.ComboBox)]
    [InlineData(AccessibleRole.List, Win32UiaMapping.List)]
    [InlineData(AccessibleRole.ListItem, Win32UiaMapping.ListItem)]
    [InlineData(AccessibleRole.Outline, Win32UiaMapping.Tree)]
    [InlineData(AccessibleRole.OutlineItem, Win32UiaMapping.TreeItem)]
    [InlineData(AccessibleRole.PageTabList, Win32UiaMapping.Tab)]
    [InlineData(AccessibleRole.PageTab, Win32UiaMapping.TabItem)]
    [InlineData(AccessibleRole.MenuBar, Win32UiaMapping.MenuBar)]
    [InlineData(AccessibleRole.MenuItem, Win32UiaMapping.MenuItem)]
    [InlineData(AccessibleRole.ToolBar, Win32UiaMapping.ToolBar)]
    [InlineData(AccessibleRole.Slider, Win32UiaMapping.Slider)]
    [InlineData(AccessibleRole.SpinButton, Win32UiaMapping.Spinner)]
    [InlineData(AccessibleRole.Grouping, Win32UiaMapping.Group)]
    [InlineData(AccessibleRole.Table, Win32UiaMapping.Table)]
    [InlineData(AccessibleRole.Cell, Win32UiaMapping.DataItem)]
    [InlineData(AccessibleRole.Client, Win32UiaMapping.Pane)]
    [InlineData(AccessibleRole.None, Win32UiaMapping.Custom)]
    public void Roles_MapToControlTypes(AccessibleRole role, int controlType)
        => Assert.Equal(controlType, Win32UiaMapping.ControlType(role));

    [Fact]
    public void Roots_AreWindowsOrMenus()
    {
        Assert.Equal(Win32UiaMapping.Window, Win32UiaMapping.ControlType(new PlatformAccessibleNode(1, null!) { Role = AccessibleRole.Client }));
        Assert.Equal(Win32UiaMapping.Menu, Win32UiaMapping.ControlType(new PlatformAccessibleNode(1, null!) { Role = AccessibleRole.MenuPopup }));
        Assert.Equal(Win32UiaMapping.Pane, Win32UiaMapping.ControlType(Node(AccessibleRole.Client)));
    }

    [Fact]
    public void Patterns_FollowTheActions()
    {
        PlatformAccessibleNode button = Node(AccessibleRole.PushButton, actions: PlatformAccessibleActions.Invoke | PlatformAccessibleActions.Focus);
        Assert.True(Win32UiaMapping.SupportsPattern(button, Uia.InvokePattern));
        Assert.False(Win32UiaMapping.SupportsPattern(button, Uia.TogglePattern));
        Assert.False(Win32UiaMapping.SupportsPattern(button, Uia.ValuePattern));

        PlatformAccessibleNode check = Node(AccessibleRole.CheckButton, AccessibleStates.Checked, PlatformAccessibleActions.Toggle);
        Assert.True(Win32UiaMapping.SupportsPattern(check, Uia.TogglePattern));
        Assert.False(Win32UiaMapping.SupportsPattern(check, Uia.SelectionItemPattern));
        Assert.Equal(1, Win32UiaMapping.ToggleState(check.States));
        Assert.Equal(2, Win32UiaMapping.ToggleState(AccessibleStates.Mixed));
        Assert.Equal(0, Win32UiaMapping.ToggleState(AccessibleStates.None));

        PlatformAccessibleNode readOnlyText = Node(AccessibleRole.Text, AccessibleStates.ReadOnly, value: "text");
        Assert.True(Win32UiaMapping.SupportsPattern(readOnlyText, Uia.ValuePattern));
        Assert.False(Win32UiaMapping.SupportsPattern(Node(AccessibleRole.OutlineItem, value: "0", control: false), Uia.ValuePattern));

        PlatformAccessibleNode item = Node(AccessibleRole.ListItem, AccessibleStates.Selectable, PlatformAccessibleActions.Select | PlatformAccessibleActions.ScrollIntoView, control: false);
        Assert.True(Win32UiaMapping.SupportsPattern(item, Uia.SelectionItemPattern));
        Assert.True(Win32UiaMapping.SupportsPattern(item, Uia.ScrollItemPattern));
        Assert.True(Win32UiaMapping.SupportsPattern(Node(AccessibleRole.List), Uia.SelectionPattern));
        Assert.True(Win32UiaMapping.SupportsPattern(Node(AccessibleRole.RadioButton, actions: PlatformAccessibleActions.Select), Uia.SelectionItemPattern));

        PlatformAccessibleNode combo = Node(AccessibleRole.ComboBox, AccessibleStates.Collapsed, PlatformAccessibleActions.Expand | PlatformAccessibleActions.Collapse | PlatformAccessibleActions.SetValue);
        Assert.True(Win32UiaMapping.SupportsPattern(combo, Uia.ExpandCollapsePattern));
        Assert.True(Win32UiaMapping.SupportsPattern(combo, Uia.ValuePattern));
        Assert.Equal(0, Win32UiaMapping.ExpandCollapseState(combo.States));
        Assert.Equal(1, Win32UiaMapping.ExpandCollapseState(AccessibleStates.Expanded));
        Assert.Equal(3, Win32UiaMapping.ExpandCollapseState(AccessibleStates.None));

        PlatformAccessibleNode slider = Node(AccessibleRole.Slider);
        slider.Range = new PlatformAccessibleRange(0, 10, 3, 1, 5);
        Assert.True(Win32UiaMapping.SupportsPattern(slider, Uia.RangeValuePattern));
        Assert.False(Win32UiaMapping.SupportsPattern(slider, Uia.ScrollPattern));
        slider.Scroll = new PlatformAccessibleScroll(-1, 50, 100, 20);
        Assert.True(Win32UiaMapping.SupportsPattern(slider, Uia.ScrollPattern));
    }

    [Fact]
    public void TreeLevels_AndScrollAmounts()
    {
        PlatformAccessibleNode tree = Node(AccessibleRole.Outline);
        PlatformAccessibleNode top = new(3, null!) { Role = AccessibleRole.OutlineItem };
        PlatformAccessibleNode child = new(4, null!) { Role = AccessibleRole.OutlineItem };
        tree.SetChildren([top]);
        top.SetChildren([child]);
        Assert.Equal(1, Win32UiaMapping.Level(top));
        Assert.Equal(2, Win32UiaMapping.Level(child));

        Assert.Equal(PlatformAccessibleAction.ScrollForward, Win32UiaMapping.ScrollAction(Uia.LargeIncrement, vertical: true));
        Assert.Equal(PlatformAccessibleAction.ScrollLineBackward, Win32UiaMapping.ScrollAction(Uia.SmallDecrement, vertical: true));
        Assert.Equal(PlatformAccessibleAction.ScrollRight, Win32UiaMapping.ScrollAction(Uia.SmallIncrement, vertical: false));
        Assert.Equal(PlatformAccessibleAction.ScrollLeft, Win32UiaMapping.ScrollAction(Uia.LargeDecrement, vertical: false));
    }

    [Fact]
    public unsafe void Variants_HaveTheWindowsLayout()
    {
        Assert.Equal(IntPtr.Size == 8 ? 24 : 16, sizeof(VARIANT));
        Assert.Equal(32, sizeof(UiaRect));
        VARIANT i = VARIANT.FromInt(-7);
        Assert.Equal(VARIANT.VT_I4, i.vt);
        Assert.Equal(-7, *(int*)&i.data1);
        VARIANT b = VARIANT.FromBool(true);
        Assert.Equal(unchecked((short)0xFFFF), *(short*)&b.data1);
        VARIANT d = VARIANT.FromDouble(2.5);
        Assert.Equal(2.5, *(double*)&d.data1);
        Assert.Equal(VARIANT.VT_EMPTY, VARIANT.FromString(null).vt);
        Assert.Equal(8, (int)Marshal.OffsetOf<VARIANT>(nameof(VARIANT.data1)));
    }
}
