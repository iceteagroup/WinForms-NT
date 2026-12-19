// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The keyboard operation of the common controls (an audit for users who cannot use a pointer, docs/ARCHITECTURE.md,
///  Accessibility): tab order, the default and cancel buttons, mnemonics, space and arrows on the controls, the menu bar.
/// </summary>
public class KeyboardAccessibilityTests : HeadlessTest
{
    private static Form Show(params Control[] controls)
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(500, 400) };
        form.Controls.AddRange(controls);
        form.Show();
        form.Activate();
        DoEvents();
        return form;
    }

    private static void Press(Form form, Keys keys, string? text = null)
    {
        WindowOf(form).KeyPress(keys, text);
        DoEvents();
    }

    [Fact]
    public void Tab_And_ShiftTab_FollowTheTabOrder()
    {
        Button first = new() { Text = "First", Bounds = new Rectangle(10, 10, 80, 23), TabIndex = 0 };
        TextBox text = new() { Bounds = new Rectangle(10, 40, 80, 23), TabIndex = 1 };
        Label label = new() { Text = "Not a stop", Bounds = new Rectangle(10, 70, 80, 20), TabIndex = 2 };
        CheckBox check = new() { Text = "Check", Bounds = new Rectangle(10, 100, 80, 20), TabIndex = 3 };
        using Form form = Show(first, text, label, check);
        first.Focus();
        Press(form, Keys.Tab);
        Assert.True(text.Focused);
        Press(form, Keys.Tab);
        Assert.True(check.Focused);
        Press(form, Keys.Tab);
        Assert.True(first.Focused);
        Press(form, Keys.Shift | Keys.Tab);
        Assert.True(check.Focused);
    }

    [Fact]
    public void Space_ClicksButtons_AndTogglesCheckBoxes()
    {
        int clicks = 0;
        Button button = new() { Text = "Go", Bounds = new Rectangle(10, 10, 80, 23) };
        button.Click += (_, _) => clicks++;
        CheckBox check = new() { Text = "Check", Bounds = new Rectangle(10, 40, 80, 20) };
        using Form form = Show(button, check);
        button.Focus();
        Press(form, Keys.Space, " ");
        Assert.Equal(1, clicks);
        Press(form, Keys.Enter, "\r");
        Assert.Equal(2, clicks);
        check.Focus();
        Press(form, Keys.Space, " ");
        Assert.True(check.Checked);
    }

    [Fact]
    public void Enter_And_Escape_PressTheAcceptAndCancelButtons()
    {
        int accepted = 0;
        int cancelled = 0;
        Button ok = new() { Text = "OK", Bounds = new Rectangle(10, 10, 80, 23) };
        ok.Click += (_, _) => accepted++;
        Button cancel = new() { Text = "Cancel", Bounds = new Rectangle(100, 10, 80, 23) };
        cancel.Click += (_, _) => cancelled++;
        TextBox text = new() { Bounds = new Rectangle(10, 40, 80, 23) };
        using Form form = Show(ok, cancel, text);
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        text.Focus();
        Press(form, Keys.Enter, "\r");
        Assert.Equal(1, accepted);
        Press(form, Keys.Escape);
        Assert.Equal(1, cancelled);
    }

    [Fact]
    public void Mnemonics_FocusTheControlAfterALabel_AndClickButtons()
    {
        int clicks = 0;
        Label label = new() { Text = "&Name:", Bounds = new Rectangle(10, 10, 60, 20), TabIndex = 0 };
        TextBox text = new() { Bounds = new Rectangle(80, 10, 100, 23), TabIndex = 1 };
        Button button = new() { Text = "&Save", Bounds = new Rectangle(10, 40, 80, 23), TabIndex = 2 };
        button.Click += (_, _) => clicks++;
        using Form form = Show(label, text, button);
        button.Focus();
        Press(form, Keys.Alt | Keys.N);
        Assert.True(text.Focused);
        Press(form, Keys.Alt | Keys.S);
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void Arrows_MoveTheCheckInARadioGroup()
    {
        RadioButton small = new() { Text = "Small", Checked = true, Bounds = new Rectangle(10, 10, 80, 20) };
        RadioButton large = new() { Text = "Large", Bounds = new Rectangle(10, 35, 80, 20) };
        using Form form = Show(small, large);
        small.Focus();
        Press(form, Keys.Down);
        Assert.True(large.Checked);
        Assert.True(large.Focused);
        Assert.False(small.Checked);
    }

    [Fact]
    public void Arrows_ChangeTheSelectionOfLists_AndTheValueOfRanges()
    {
        ListBox list = new() { Bounds = new Rectangle(10, 10, 100, 80) };
        list.Items.AddRange(["Red", "Green", "Blue"]);
        list.SelectedIndex = 0;
        ComboBox combo = new() { Bounds = new Rectangle(120, 10, 100, 23), DropDownStyle = ComboBoxStyle.DropDownList };
        combo.Items.AddRange(["One", "Two"]);
        combo.SelectedIndex = 0;
        TrackBar track = new() { Bounds = new Rectangle(10, 100, 200, 45), Maximum = 10, Value = 5 };
        NumericUpDown number = new() { Bounds = new Rectangle(230, 10, 80, 23), Value = 3 };
        using Form form = Show(list, combo, track, number);
        list.Focus();
        Press(form, Keys.Down);
        Assert.Equal(1, list.SelectedIndex);
        combo.Focus();
        Press(form, Keys.Down);
        Assert.Equal(1, combo.SelectedIndex);
        Press(form, Keys.Alt | Keys.Down);
        Assert.True(combo.DroppedDown);
        Press(form, Keys.Escape);
        Assert.False(combo.DroppedDown);
        track.Focus();
        Press(form, Keys.Right);
        Assert.Equal(6, track.Value);
        number.Focus();
        Press(form, Keys.Up);
        Assert.Equal(4, number.Value);
    }

    [Fact]
    public void TreeView_ExpandsAndMovesWithArrows()
    {
        TreeView tree = new() { Bounds = new Rectangle(10, 10, 200, 150) };
        TreeNode parent = tree.Nodes.Add("Parent");
        parent.Nodes.Add("Child");
        tree.Nodes.Add("Sibling");
        tree.SelectedNode = parent;
        using Form form = Show(tree);
        tree.Focus();
        Press(form, Keys.Right);
        Assert.True(parent.IsExpanded);
        Press(form, Keys.Down);
        Assert.Equal("Child", tree.SelectedNode?.Text);
        Press(form, Keys.Left);
        Assert.Same(parent, tree.SelectedNode);
    }

    [Fact]
    public void TabControl_CtrlTab_SwitchesPages()
    {
        TabControl tabs = new() { Bounds = new Rectangle(10, 10, 300, 200) };
        tabs.TabPages.Add("One");
        tabs.TabPages.Add("Two");
        using Form form = Show(tabs);
        tabs.Focus();
        Press(form, Keys.Control | Keys.Tab);
        Assert.Equal(1, tabs.SelectedIndex);
        Press(form, Keys.Left);
        Assert.Equal(0, tabs.SelectedIndex);
    }

    [Fact]
    public void MenuBar_OpensWithAltAndMnemonic()
    {
        int opened = 0;
        MenuStrip menu = new();
        ToolStripMenuItem file = new("&File");
        file.DropDownItems.Add("&Open", null, (_, _) => opened++);
        menu.Items.Add(file);
        Button button = new() { Text = "Focus", Bounds = new Rectangle(10, 50, 80, 23) };
        using Form form = Show(menu, button);
        form.MainMenuStrip = menu;
        button.Focus();
        Press(form, Keys.Alt | Keys.F);
        Assert.True(file.DropDown.Visible);
        Press(form, Keys.O, "o");
        Assert.Equal(1, opened);
        Assert.False(file.DropDown.Visible);
    }

    [Fact]
    public void LinkLabel_EnterActivatesTheLink()
    {
        int clicked = 0;
        LinkLabel link = new() { Text = "Open the site", Bounds = new Rectangle(10, 10, 150, 20), TabStop = true };
        link.LinkClicked += (_, _) => clicked++;
        using Form form = Show(link);
        link.Focus();
        Assert.True(link.Focused);
        Press(form, Keys.Enter, "\r");
        Assert.Equal(1, clicked);
    }
    [Fact]
    public void CheckedListBox_ListView_DataGridView_WorkWithTheKeyboard()
    {
        CheckedListBox checkedList = new() { Bounds = new Rectangle(10, 10, 120, 80) };
        checkedList.Items.AddRange(["Apples", "Pears"]);
        checkedList.SelectedIndex = 0;
        ListView listView = new() { Bounds = new Rectangle(140, 10, 150, 100), View = View.List };
        listView.Items.Add("One");
        listView.Items.Add("Two");
        listView.Items[0].Selected = true;
        listView.Items[0].Focused = true;
        DataGridView grid = new() { Bounds = new Rectangle(10, 120, 300, 150), ColumnCount = 2, AllowUserToAddRows = false };
        grid.Rows.Add("a", "b");
        grid.Rows.Add("c", "d");
        using Form form = Show(checkedList, listView, grid);

        checkedList.Focus();
        Press(form, Keys.Space, " ");
        Assert.True(checkedList.GetItemChecked(0));

        listView.Focus();
        Press(form, Keys.Down);
        Assert.True(listView.Items[1].Selected);

        grid.Focus();
        grid.CurrentCell = grid[0, 0];
        Press(form, Keys.Right);
        Assert.Equal(1, grid.CurrentCell!.ColumnIndex);
        Press(form, Keys.Down);
        Assert.Equal(1, grid.CurrentCell!.RowIndex);
    }
}
