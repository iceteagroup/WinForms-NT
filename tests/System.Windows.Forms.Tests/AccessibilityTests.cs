// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>The platform accessibility bridge (PlatformAccessibilityTree) through the recording headless fake.</summary>
public class AccessibilityTests : HeadlessTest
{
    private static (Form Form, PlatformAccessibilityTree Tree, HeadlessAccessibility Bridge) Show(params Control[] controls)
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(400, 300), Text = "Accessible form" };
        form.Controls.AddRange(controls);
        form.Show();
        DoEvents();
        HeadlessAccessibility bridge = WindowOf(form).Accessibility;
        PlatformAccessibilityTree tree = bridge.Activate();
        DoEvents();
        return (form, tree, bridge);
    }

    private static PlatformAccessibleNode NodeOf(PlatformAccessibilityTree tree, AccessibleObject obj)
        => tree.Nodes.Single(n => ReferenceEquals(n.Object, obj));

    private static PlatformAccessibleNode NodeOf(PlatformAccessibilityTree tree, Control control) => NodeOf(tree, control.AccessibilityObject);

    [Fact]
    public void Tree_IsNotBuiltUntilActivated()
    {
        using Form form = new() { FormBorderStyle = FormBorderStyle.None };
        form.Controls.Add(new Button { Text = "OK" });
        form.Show();
        DoEvents();
        HeadlessAccessibility bridge = WindowOf(form).Accessibility;
        Assert.NotNull(bridge.Tree);
        Assert.False(bridge.Tree!.IsActive);
        Assert.Null(bridge.Tree.Root);
        Assert.Empty(bridge.Events);

        bridge.Activate();
        Assert.True(bridge.Tree.IsActive);
        Assert.NotNull(bridge.Tree.Root);
    }

    [Fact]
    public void Snapshot_HasRolesNamesValuesAndBounds()
    {
        Label label = new() { Text = "&Name:", Bounds = new Rectangle(10, 10, 60, 20), TabIndex = 0 };
        TextBox textBox = new() { Name = "nameBox", Text = "Ada", Bounds = new Rectangle(80, 10, 120, 23), TabIndex = 1 };
        Button button = new() { Name = "okButton", Text = "&OK", Bounds = new Rectangle(10, 50, 75, 23), TabIndex = 2 };
        CheckBox checkBox = new() { Text = "Remember", Checked = true, Bounds = new Rectangle(10, 80, 100, 20), TabIndex = 3 };
        TrackBar trackBar = new() { Minimum = 0, Maximum = 10, Value = 4, Bounds = new Rectangle(10, 110, 200, 45), TabIndex = 4 };
        (Form form, PlatformAccessibilityTree tree, _) = Show(label, textBox, button, checkBox, trackBar);
        using (form)
        {
            PlatformAccessibleNode root = tree.Root!;
            Assert.Equal(AccessibleRole.Client, root.Role);
            Assert.Equal("Accessible form", root.Name);
            Assert.Equal(new Rectangle(0, 0, 400, 300), root.Bounds);
            Assert.Equal(5, root.Children.Count);

            PlatformAccessibleNode labelNode = NodeOf(tree, label);
            Assert.Equal(AccessibleRole.StaticText, labelNode.Role);
            Assert.Equal("Name:", labelNode.Name);

            PlatformAccessibleNode textNode = NodeOf(tree, textBox);
            Assert.Equal(AccessibleRole.Text, textNode.Role);
            Assert.Equal("Name:", textNode.Name); // the preceding label, as in Windows Forms
            Assert.Equal("Ada", textNode.Value);
            Assert.Equal("nameBox", textNode.AutomationId);
            Assert.Equal("TextBox", textNode.ClassName);
            Assert.Equal(new Rectangle(80, 10, 120, 23), textNode.Bounds);
            Assert.True(textNode.IsFocusable);
            Assert.True((textNode.Actions & PlatformAccessibleActions.SetValue) != 0);
            Assert.Same(root, textNode.Parent);

            PlatformAccessibleNode buttonNode = NodeOf(tree, button);
            Assert.Equal(AccessibleRole.PushButton, buttonNode.Role);
            Assert.Equal("OK", buttonNode.Name);
            Assert.Equal("Alt+o", buttonNode.KeyboardShortcut);
            Assert.True((buttonNode.Actions & PlatformAccessibleActions.Invoke) != 0);

            PlatformAccessibleNode checkNode = NodeOf(tree, checkBox);
            Assert.Equal(AccessibleRole.CheckButton, checkNode.Role);
            Assert.True(checkNode.IsChecked);
            Assert.True((checkNode.Actions & PlatformAccessibleActions.Toggle) != 0);
            Assert.True((checkNode.Actions & PlatformAccessibleActions.Invoke) == 0);

            PlatformAccessibleNode trackNode = NodeOf(tree, trackBar);
            Assert.Equal(AccessibleRole.Slider, trackNode.Role);
            Assert.Equal(new PlatformAccessibleRange(0, 10, 4, 1, 5), trackNode.Range);
            Assert.True((trackNode.Actions & PlatformAccessibleActions.SetRangeValue) != 0);

            Assert.Same(tree.Find(textNode.Id), textNode);
            Assert.Same(buttonNode, tree.HitTest(new Point(20, 60)));
            Assert.Same(root, tree.HitTest(new Point(390, 290)));
            Assert.Null(tree.HitTest(new Point(500, 10)));
        }
    }

    [Fact]
    public void Ids_AreStableAcrossSnapshots()
    {
        Button button = new() { Text = "OK", Bounds = new Rectangle(10, 10, 75, 23) };
        (Form form, PlatformAccessibilityTree tree, _) = Show(button);
        using (form)
        {
            int id = NodeOf(tree, button).Id;
            button.Text = "Apply";
            tree.Refresh();
            Assert.Equal(id, NodeOf(tree, button).Id);
            Assert.Equal("Apply", tree.Find(id)!.Name);
        }
    }

    [Fact]
    public void Changes_RaiseEvents()
    {
        Button button = new() { Text = "OK", Bounds = new Rectangle(10, 10, 75, 23) };
        TextBox textBox = new() { Bounds = new Rectangle(10, 40, 120, 23) };
        CheckBox checkBox = new() { Text = "Check", Bounds = new Rectangle(10, 70, 100, 20) };
        (Form form, PlatformAccessibilityTree tree, HeadlessAccessibility bridge) = Show(button, textBox, checkBox);
        using (form)
        {
            bridge.ClearEvents();
            button.Text = "Go";
            textBox.Text = "typed";
            checkBox.Checked = true;
            DoEvents();
            tree.Refresh();

            IReadOnlyList<PlatformAccessibilityEvent> events = bridge.Events;
            Assert.Contains(events, e => e.Kind == PlatformAccessibilityEventKind.NameChanged && e.Node.Object == button.AccessibilityObject && e.Node.Name == "Go");
            Assert.Contains(events, e => e.Kind == PlatformAccessibilityEventKind.ValueChanged && e.Node.Object == textBox.AccessibilityObject && e.Node.Value == "typed");
            Assert.Contains(events, e => e.Kind == PlatformAccessibilityEventKind.StateChanged && e.Node.Object == checkBox.AccessibilityObject
                && (e.ChangedStates & AccessibleStates.Checked) != 0);

            bridge.ClearEvents();
            Label added = new() { Text = "New", Bounds = new Rectangle(200, 10, 60, 20) };
            form.Controls.Add(added);
            DoEvents();
            tree.Refresh();
            Assert.Contains(bridge.Events, e => e.Kind == PlatformAccessibilityEventKind.StructureChanged && e.Node == tree.Root);
            Assert.Contains(tree.Root!.Children, n => n.Name == "New");

            bridge.ClearEvents();
            added.Visible = false;
            DoEvents();
            tree.Refresh();
            Assert.Contains(bridge.Events, e => e.Kind == PlatformAccessibilityEventKind.StructureChanged && e.Node == tree.Root);
            Assert.DoesNotContain(tree.Root!.Children, n => n.Name == "New");
        }
    }

    [Fact]
    public void Focus_RaisesFocusChangedForControlsAndItems()
    {
        Button button = new() { Text = "OK", Bounds = new Rectangle(10, 10, 75, 23), TabIndex = 0 };
        ListBox listBox = new() { Bounds = new Rectangle(10, 40, 120, 80), TabIndex = 1 };
        listBox.Items.AddRange(["Red", "Green", "Blue"]);
        (Form form, PlatformAccessibilityTree tree, HeadlessAccessibility bridge) = Show(button, listBox);
        using (form)
        {
            button.Focus();
            DoEvents();
            Assert.Equal(button.AccessibilityObject, tree.Focused?.Object);
            Assert.Equal(PlatformAccessibilityEventKind.FocusChanged, bridge.Events.Last(e => e.Kind == PlatformAccessibilityEventKind.FocusChanged).Kind);
            Assert.Same(button.AccessibilityObject, bridge.Events.Last(e => e.Kind == PlatformAccessibilityEventKind.FocusChanged).Node.Object);

            listBox.Focus();
            listBox.SelectedIndex = 1;
            DoEvents();
            PlatformAccessibleNode focused = tree.Focused!;
            Assert.Equal(AccessibleRole.ListItem, focused.Role);
            Assert.Equal("Green", focused.Name);
            Assert.True(focused.IsSelected);
            Assert.Equal((1, 3), focused.ItemPosition);
            Assert.Same(focused, bridge.Events.Last(e => e.Kind == PlatformAccessibilityEventKind.FocusChanged).Node);
        }
    }

    [Fact]
    public void Actions_RunOnTheControls()
    {
        int clicks = 0;
        Button button = new() { Text = "OK", Bounds = new Rectangle(10, 10, 75, 23) };
        button.Click += (_, _) => clicks++;
        CheckBox checkBox = new() { Text = "Check", Bounds = new Rectangle(10, 40, 100, 20) };
        TextBox textBox = new() { Bounds = new Rectangle(10, 70, 120, 23) };
        TrackBar trackBar = new() { Maximum = 10, Bounds = new Rectangle(10, 100, 200, 45) };
        ComboBox comboBox = new() { Bounds = new Rectangle(220, 10, 120, 23), DropDownStyle = ComboBoxStyle.DropDownList };
        comboBox.Items.AddRange(["One", "Two"]);
        (Form form, PlatformAccessibilityTree tree, _) = Show(button, checkBox, textBox, trackBar, comboBox);
        using (form)
        {
            Assert.True(tree.Perform(NodeOf(tree, button).Id, PlatformAccessibleAction.Invoke));
            Assert.Equal(1, clicks);

            Assert.True(tree.Perform(NodeOf(tree, checkBox).Id, PlatformAccessibleAction.Toggle));
            Assert.True(checkBox.Checked);
            Assert.True(NodeOf(tree, checkBox).IsChecked); // the snapshot is rebuilt after an action

            Assert.True(tree.Perform(NodeOf(tree, textBox).Id, PlatformAccessibleAction.SetValue, "hello"));
            Assert.Equal("hello", textBox.Text);
            Assert.Equal("hello", NodeOf(tree, textBox).Value);

            Assert.True(tree.Perform(NodeOf(tree, textBox).Id, PlatformAccessibleAction.Focus));
            Assert.True(textBox.Focused);

            Assert.True(tree.Perform(NodeOf(tree, trackBar).Id, PlatformAccessibleAction.SetRangeValue, value: 7));
            Assert.Equal(7, trackBar.Value);

            PlatformAccessibleNode comboNode = NodeOf(tree, comboBox);
            Assert.True(comboNode.IsCollapsed);
            Assert.True(tree.Perform(comboNode.Id, PlatformAccessibleAction.SetValue, "Two"));
            Assert.Equal(1, comboBox.SelectedIndex);
            Assert.Equal("Two", NodeOf(tree, comboBox).Value);

            // Not supported: a label has no default action.
            Label label = new() { Text = "x", Bounds = new Rectangle(300, 200, 30, 20) };
            form.Controls.Add(label);
            tree.Refresh();
            Assert.False(tree.Perform(NodeOf(tree, label).Id, PlatformAccessibleAction.Invoke));
            Assert.False(tree.Perform(-5, PlatformAccessibleAction.Invoke));
        }
    }

    [Fact]
    public void Actions_FromAnotherThread_RunOnTheUIThread()
    {
        int clickThread = -1;
        Button button = new() { Text = "OK", Bounds = new Rectangle(10, 10, 75, 23) };
        button.Click += (_, _) => clickThread = Environment.CurrentManagedThreadId;
        (Form form, PlatformAccessibilityTree tree, _) = Show(button);
        using (form)
        {
            int id = NodeOf(tree, button).Id;
            bool queued = false;
            string? name = null;
            Thread thread = new(() =>
            {
                queued = tree.Perform(id, PlatformAccessibleAction.Invoke);
                name = tree.Find(id)?.Name; // reading a snapshot never blocks
            });
            thread.Start();
            Assert.True(thread.Join(5000));
            Assert.True(queued);
            Assert.Equal("OK", name);
            DoEvents();
            Assert.Equal(Environment.CurrentManagedThreadId, clickThread);
        }
    }

    [Fact]
    public void ListBoxItems_AreChildrenWithSelectionActions()
    {
        ListBox listBox = new() { Bounds = new Rectangle(10, 10, 150, 60), SelectionMode = SelectionMode.MultiExtended };
        for (int i = 0; i < 20; i++)
        {
            listBox.Items.Add($"Item {i}");
        }

        (Form form, PlatformAccessibilityTree tree, _) = Show(listBox);
        using (form)
        {
            PlatformAccessibleNode list = NodeOf(tree, listBox);
            Assert.Equal(AccessibleRole.List, list.Role);
            Assert.Equal(20, list.Children.Count);
            PlatformAccessibleNode first = list.Children[0];
            Assert.Equal("Item 0", first.Name);
            Assert.Equal(AccessibleRole.ListItem, first.Role);
            Assert.False(first.IsOffscreen);
            Assert.True(list.Children[19].IsOffscreen); // scrolled out of view
            Assert.True((first.Actions & PlatformAccessibleActions.AddToSelection) != 0);
            Assert.NotNull(list.Scroll);
            Assert.Equal(0, list.Scroll!.Value.VerticalPercent);

            Assert.True(tree.Perform(list.Children[2].Id, PlatformAccessibleAction.Select));
            Assert.Equal([2], listBox.SelectedIndices.Cast<int>());
            Assert.True(tree.Perform(list.Children[4].Id, PlatformAccessibleAction.AddToSelection));
            Assert.Equal([2, 4], listBox.SelectedIndices.Cast<int>());
            Assert.True(tree.Find(list.Children[4].Id)!.IsSelected);

            Assert.True(tree.Perform(list.Children[19].Id, PlatformAccessibleAction.ScrollIntoView));
            DoEvents();
            Assert.False(tree.Find(list.Children[19].Id)!.IsOffscreen);

            Assert.True(tree.Perform(list.Id, PlatformAccessibleAction.ScrollBackward));
            DoEvents();
            Assert.True(listBox.TopIndex < 19);
        }
    }

    [Fact]
    public void CheckedListBoxItems_Toggle()
    {
        CheckedListBox listBox = new() { Bounds = new Rectangle(10, 10, 150, 80) };
        listBox.Items.AddRange(["A", "B"]);
        (Form form, PlatformAccessibilityTree tree, _) = Show(listBox);
        using (form)
        {
            PlatformAccessibleNode item = NodeOf(tree, listBox).Children[1];
            Assert.Equal(AccessibleRole.CheckButton, item.Role);
            Assert.True(tree.Perform(item.Id, PlatformAccessibleAction.Toggle));
            Assert.True(listBox.GetItemChecked(1));
            Assert.True(tree.Find(item.Id)!.IsChecked);
        }
    }

    [Fact]
    public void TreeViewNodes_ExpandAndCollapse()
    {
        TreeView treeView = new() { Bounds = new Rectangle(10, 10, 200, 150) };
        TreeNode fruits = treeView.Nodes.Add("Fruits");
        fruits.Nodes.Add("Apple");
        fruits.Nodes.Add("Pear");
        treeView.Nodes.Add("Vegetables");
        (Form form, PlatformAccessibilityTree tree, HeadlessAccessibility bridge) = Show(treeView);
        using (form)
        {
            PlatformAccessibleNode outline = NodeOf(tree, treeView);
            Assert.Equal(AccessibleRole.Outline, outline.Role);
            PlatformAccessibleNode fruitsNode = outline.Children[0];
            Assert.Equal(AccessibleRole.OutlineItem, fruitsNode.Role);
            Assert.True(fruitsNode.IsCollapsed);
            Assert.Empty(fruitsNode.Children);
            Assert.True((fruitsNode.Actions & PlatformAccessibleActions.Expand) != 0);

            bridge.ClearEvents();
            Assert.True(tree.Perform(fruitsNode.Id, PlatformAccessibleAction.Expand));
            Assert.True(fruits.IsExpanded);
            fruitsNode = tree.Find(fruitsNode.Id)!;
            Assert.True(fruitsNode.IsExpanded);
            Assert.Equal(["Apple", "Pear"], fruitsNode.Children.Select(n => n.Name));
            Assert.Equal((1, 2), fruitsNode.Children[1].ItemPosition);
            Assert.Contains(bridge.Events, e => e.Kind == PlatformAccessibilityEventKind.StructureChanged && e.Node.Id == fruitsNode.Id);

            Assert.True(tree.Perform(fruitsNode.Children[1].Id, PlatformAccessibleAction.Select));
            Assert.Equal("Pear", treeView.SelectedNode?.Text);
        }
    }

    [Fact]
    public void TabControl_ExposesTabsAndTheSelectedPage()
    {
        TabControl tabs = new() { Bounds = new Rectangle(10, 10, 300, 200) };
        tabs.TabPages.Add("General");
        tabs.TabPages.Add("Advanced");
        tabs.TabPages[1].Controls.Add(new Button { Text = "Reset", Bounds = new Rectangle(10, 10, 75, 23) });
        (Form form, PlatformAccessibilityTree tree, _) = Show(tabs);
        using (form)
        {
            PlatformAccessibleNode tabList = NodeOf(tree, tabs);
            Assert.Equal(AccessibleRole.PageTabList, tabList.Role);
            Assert.Equal(["General", "Advanced", "General"], tabList.Children.Select(n => n.Name));
            Assert.Equal(AccessibleRole.PageTab, tabList.Children[1].Role);
            Assert.True(tabList.Children[0].IsSelected);
            Assert.False(tabList.Children[1].Bounds.IsEmpty);

            Assert.True(tree.Perform(tabList.Children[1].Id, PlatformAccessibleAction.Select));
            Assert.Equal(1, tabs.SelectedIndex);
            tabList = NodeOf(tree, tabs);
            Assert.True(tabList.Children[1].IsSelected);
            Assert.Equal("Reset", tabList.Children[2].Children.Single().Name);
        }
    }

    [Fact]
    public void ScrollablePanel_ScrollsAndScrollsIntoView()
    {
        Panel panel = new() { Bounds = new Rectangle(10, 10, 200, 100), AutoScroll = true };
        Button far = new() { Text = "Far", Bounds = new Rectangle(10, 400, 75, 23) };
        panel.Controls.Add(new Button { Text = "Near", Bounds = new Rectangle(10, 10, 75, 23) });
        panel.Controls.Add(far);
        (Form form, PlatformAccessibilityTree tree, HeadlessAccessibility bridge) = Show(panel);
        using (form)
        {
            PlatformAccessibleNode panelNode = NodeOf(tree, panel);
            Assert.NotNull(panelNode.Scroll);
            Assert.True(panelNode.Scroll!.Value.VerticallyScrollable);
            Assert.False(panelNode.Scroll!.Value.HorizontallyScrollable);
            Assert.True(NodeOf(tree, far).IsOffscreen);

            bridge.ClearEvents();
            Assert.True(tree.Perform(panelNode.Id, PlatformAccessibleAction.ScrollForward));
            DoEvents();
            Assert.True(panel.VerticalScroll.Value > 0);
            Assert.Contains(bridge.Events, e => e.Kind == PlatformAccessibilityEventKind.Scrolled && e.Node.Id == panelNode.Id);

            Assert.True(tree.Perform(NodeOf(tree, far).Id, PlatformAccessibleAction.ScrollIntoView));
            DoEvents();
            Assert.False(NodeOf(tree, far).IsOffscreen);
        }
    }

    [Fact]
    public void PasswordText_IsNotExposed()
    {
        TextBox password = new() { UseSystemPasswordChar = true, Text = "secret", Bounds = new Rectangle(10, 10, 100, 23) };
        (Form form, PlatformAccessibilityTree tree, _) = Show(password);
        using (form)
        {
            PlatformAccessibleNode node = NodeOf(tree, password);
            Assert.True(node.IsPassword);
            Assert.Null(node.Value);
            Assert.Null(node.TextSelection);
        }
    }

    [Fact]
    public void Notifications_AreAnnounced()
    {
        Label status = new() { Text = "Ready", Bounds = new Rectangle(10, 10, 100, 20) };
        (Form form, PlatformAccessibilityTree tree, HeadlessAccessibility bridge) = Show(status);
        using (form)
        {
            bridge.ClearEvents();
            Assert.True(status.AccessibilityObject.RaiseAutomationNotification(AutomationNotificationKind.Other, AutomationNotificationProcessing.ImportantAll, "Saved"));
            status.Text = "Done";
            status.AccessibilityObject.RaiseLiveRegionChanged();
            DoEvents();
            tree.Refresh();
            PlatformAccessibilityEvent saved = Assert.Single(bridge.Events, e => e.Kind == PlatformAccessibilityEventKind.Announcement && e.Text == "Saved");
            Assert.True(saved.Important);
            Assert.Contains(bridge.Events, e => e.Kind == PlatformAccessibilityEventKind.Announcement && e.Text == "Done");
        }
    }

    [Fact]
    public void DeviceBounds_FollowTheScale()
    {
        Assert.Equal(new Rectangle(20, 20, 150, 46), PlatformAccessibilityTree.ToDevice(new Rectangle(10, 10, 75, 23), 2f));
        Assert.Equal(new Rectangle(26, 26, 198, 61), PlatformAccessibilityTree.ToDevice(new Rectangle(10, 10, 75, 23), 2.625f));
        Assert.Equal(new Point(10, 10), PlatformAccessibilityTree.FromDevice(new Point(27, 27), 2.625f));
        Platform.WindowScale = 2f;
        Button button = new() { Text = "OK", Bounds = new Rectangle(10, 10, 75, 23) };
        (Form form, PlatformAccessibilityTree tree, _) = Show(button);
        using (form)
        {
            Assert.Equal(2f, tree.Window.Scale);
            Assert.Equal(new Rectangle(10, 10, 75, 23), NodeOf(tree, button).Bounds);
            Assert.Equal(new Rectangle(20, 20, 150, 46), NodeOf(tree, button).GetDeviceBounds(tree.Window.Scale));
        }
    }

    [Fact]
    public void ClosedWindow_DetachesTheBridge()
    {
        (Form form, _, HeadlessAccessibility bridge) = Show(new Button());
        form.Close();
        form.Dispose();
        DoEvents();
        Assert.True(bridge.Detached);
    }

    [Fact]
    public void MenuDropDown_HasItsOwnTree()
    {
        MenuStrip menu = new();
        ToolStripMenuItem file = new("&File");
        file.DropDownItems.Add("&Open");
        file.DropDownItems.Add("E&xit");
        menu.Items.Add(file);
        (Form form, PlatformAccessibilityTree tree, _) = Show(menu);
        using (form)
        {
            PlatformAccessibleNode bar = NodeOf(tree, menu);
            Assert.Equal(AccessibleRole.MenuBar, bar.Role);
            PlatformAccessibleNode fileNode = bar.Children.Single(n => n.Name == "File");
            Assert.Equal(AccessibleRole.MenuItem, fileNode.Role);
            Assert.True((fileNode.Actions & PlatformAccessibleActions.Invoke) != 0);

            Assert.True(tree.Perform(fileNode.Id, PlatformAccessibleAction.Invoke));
            DoEvents();
            Assert.True(file.DropDown.Visible);
            HeadlessAccessibility dropDown = WindowOf(file.DropDown).Accessibility;
            PlatformAccessibilityTree dropTree = dropDown.Activate();
            Assert.Equal(["Open", "Exit"], dropTree.Root!.Children.Where(n => n.Role == AccessibleRole.MenuItem).Select(n => n.Name));
            file.DropDown.Close();
        }
    }
    [Fact]
    public void ActivatedWhileTheWindowIsCreated_BuildsTheSnapshotAfterwards()
    {
        HeadlessAccessibility.ActivateOnAttach = true;
        try
        {
            using Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(300, 200) };
            TextBox textBox = new() { Text = "typed before the handle", Bounds = new Rectangle(10, 10, 200, 23) };
            form.Controls.Add(textBox);
            textBox.SelectedText = "more";   // creates the handle of the form from inside the text box
            form.Show();
            DoEvents();
            PlatformAccessibilityTree tree = WindowOf(form).Accessibility.Tree!;
            Assert.True(tree.IsActive);
            Assert.NotNull(tree.Root);
            Assert.Contains(tree.Nodes, n => n.Role == AccessibleRole.Text && n.Value?.Contains("more", StringComparison.Ordinal) == true);
        }
        finally
        {
            HeadlessAccessibility.ActivateOnAttach = false;
        }
    }

    [Fact]
    public void PerformLater_RunsTheActionAfterTheCall()
    {
        int clicks = 0;
        Button button = new() { Text = "OK", Bounds = new Rectangle(10, 10, 75, 23) };
        button.Click += (_, _) => clicks++;
        Panel panel = new() { Bounds = new Rectangle(10, 40, 100, 50), TabStop = true };
        (Form form, PlatformAccessibilityTree tree, _) = Show(button, panel);
        using (form)
        {
            PlatformAccessibleNode node = NodeOf(tree, button);
            Assert.True(tree.PerformLater(node.Id, PlatformAccessibleAction.Invoke));
            Assert.Equal(0, clicks);
            DoEvents();
            Assert.Equal(1, clicks);
            Assert.False(tree.PerformLater(node.Id, PlatformAccessibleAction.Toggle));

            // A focusable panel without a name is not an element of its own.
            Assert.False(PlatformAccessibilityMapping.IsImportant(NodeOf(tree, panel)));
        }
    }

    [Fact]
    public void MessageBox_ExposesItsTextAndButtons()
    {
        string[]? texts = null;
        string[]? buttons = null;
        AccessibleRole role = AccessibleRole.None;
        void Handler(object? sender, NTMessageBoxForm box)
        {
            box.Shown += (s, e) => box.BeginInvoke(() =>
            {
                PlatformAccessibilityTree tree = WindowOf(box).Accessibility.Activate();
                role = tree.Root!.Role;
                texts = [.. tree.Root.Children.Where(n => n.Role == AccessibleRole.StaticText).Select(n => n.Name!)];
                buttons = [.. tree.Root.Children.Where(n => n.Role == AccessibleRole.PushButton).Select(n => n.Name!)];
                Assert.All(tree.Root.Children, n => Assert.False(n.Bounds.IsEmpty));
                box.DialogResult = DialogResult.OK;
            });
        }

        MessageBox.NTShowing += Handler;
        try
        {
            MessageBox.Show("Hello, Ada!", "Greeting", MessageBoxButtons.OKCancel);
        }
        finally
        {
            MessageBox.NTShowing -= Handler;
        }

        Assert.Equal(AccessibleRole.Dialog, role);
        Assert.Contains("Hello, Ada!", texts!);
        Assert.Equal(["Cancel", "OK"], buttons!.Order());
    }

    // -----------------------------------------------------------------------------------------------------------------
    // The mappings of the Android, macOS and iOS bridges (PlatformAccessibilityMapping)
    // -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Mapping_RolesOfTheCommonControls()
    {
        Button button = new() { Text = "OK", Bounds = new Rectangle(10, 10, 75, 23) };
        CheckBox checkBox = new() { Text = "Remember", Checked = true, Bounds = new Rectangle(10, 40, 100, 20) };
        RadioButton radio = new() { Text = "Small", Bounds = new Rectangle(10, 70, 100, 20) };
        TextBox textBox = new() { Bounds = new Rectangle(10, 100, 100, 23) };
        TextBox password = new() { UseSystemPasswordChar = true, Text = "secret", Bounds = new Rectangle(120, 100, 100, 23) };
        Label label = new() { Text = "Hello", Bounds = new Rectangle(10, 130, 100, 20) };
        TrackBar trackBar = new() { Minimum = 0, Maximum = 10, Value = 3, Bounds = new Rectangle(10, 160, 200, 45) };
        ProgressBar progress = new() { Value = 40, Bounds = new Rectangle(10, 210, 200, 20) };
        ListBox list = new() { Bounds = new Rectangle(220, 10, 100, 80) };
        list.Items.AddRange(["Red", "Green"]);
        (Form form, PlatformAccessibilityTree tree, _) = Show(button, checkBox, radio, textBox, password, label, trackBar, progress, list);
        using (form)
        {
            PlatformAccessibleNode buttonNode = NodeOf(tree, button);
            Assert.Equal("android.widget.Button", PlatformAccessibilityMapping.AndroidClassName(buttonNode));
            Assert.Equal("AXButton", PlatformAccessibilityMapping.MacRole(buttonNode));
            Assert.Equal(PlatformAccessibilityMapping.IOSTraits.Button, PlatformAccessibilityMapping.IOSTraitsOf(buttonNode));
            Assert.Equal(PlatformAccessibleAction.Invoke, PlatformAccessibilityMapping.ClickAction(buttonNode));
            Assert.True(PlatformAccessibilityMapping.IsImportant(buttonNode));

            PlatformAccessibleNode checkNode = NodeOf(tree, checkBox);
            Assert.Equal("android.widget.CheckBox", PlatformAccessibilityMapping.AndroidClassName(checkNode));
            Assert.Equal("AXCheckBox", PlatformAccessibilityMapping.MacRole(checkNode));
            Assert.Equal("checked", PlatformAccessibilityMapping.SpokenValue(checkNode));
            Assert.True(PlatformAccessibilityMapping.IOSTraitsOf(checkNode).HasFlag(PlatformAccessibilityMapping.IOSTraits.Selected));
            Assert.NotNull(PlatformAccessibilityMapping.ClickAction(checkNode));

            PlatformAccessibleNode radioNode = NodeOf(tree, radio);
            Assert.Equal("android.widget.RadioButton", PlatformAccessibilityMapping.AndroidClassName(radioNode));
            Assert.Equal("AXRadioButton", PlatformAccessibilityMapping.MacRole(radioNode));

            PlatformAccessibleNode textNode = NodeOf(tree, textBox);
            Assert.Equal("android.widget.EditText", PlatformAccessibilityMapping.AndroidClassName(textNode));
            Assert.Equal("AXTextField", PlatformAccessibilityMapping.MacRole(textNode));
            Assert.True(PlatformAccessibilityMapping.IsEditableText(textNode));
            Assert.Equal(PlatformAccessibleAction.Focus, PlatformAccessibilityMapping.ClickAction(textNode));

            PlatformAccessibleNode passwordNode = NodeOf(tree, password);
            Assert.Equal("AXSecureTextField", PlatformAccessibilityMapping.MacSubrole(passwordNode));
            Assert.DoesNotContain("secret", PlatformAccessibilityMapping.SpokenValue(passwordNode) ?? string.Empty);

            PlatformAccessibleNode labelNode = NodeOf(tree, label);
            Assert.Equal("android.widget.TextView", PlatformAccessibilityMapping.AndroidClassName(labelNode));
            Assert.Equal("AXStaticText", PlatformAccessibilityMapping.MacRole(labelNode));
            Assert.Equal(PlatformAccessibilityMapping.IOSTraits.StaticText, PlatformAccessibilityMapping.IOSTraitsOf(labelNode));
            Assert.True(PlatformAccessibilityMapping.IsImportant(labelNode));

            PlatformAccessibleNode trackNode = NodeOf(tree, trackBar);
            Assert.Equal("android.widget.SeekBar", PlatformAccessibilityMapping.AndroidClassName(trackNode));
            Assert.Equal("AXSlider", PlatformAccessibilityMapping.MacRole(trackNode));
            Assert.True(PlatformAccessibilityMapping.IOSTraitsOf(trackNode).HasFlag(PlatformAccessibilityMapping.IOSTraits.Adjustable));

            PlatformAccessibleNode progressNode = NodeOf(tree, progress);
            Assert.Equal("android.widget.ProgressBar", PlatformAccessibilityMapping.AndroidClassName(progressNode));
            Assert.Equal("AXProgressIndicator", PlatformAccessibilityMapping.MacRole(progressNode));
            Assert.Equal("40%", PlatformAccessibilityMapping.SpokenValue(progressNode));

            PlatformAccessibleNode listNode = NodeOf(tree, list);
            Assert.Equal("android.widget.ListView", PlatformAccessibilityMapping.AndroidClassName(listNode));
            Assert.Equal("AXList", PlatformAccessibilityMapping.MacRole(listNode));
            PlatformAccessibleNode item = listNode.Children.First(n => n.Name == "Green");
            Assert.Equal(PlatformAccessibleAction.Select, PlatformAccessibilityMapping.ClickAction(item));
            Assert.True(PlatformAccessibilityMapping.IOSTraitsOf(item).HasFlag(PlatformAccessibilityMapping.IOSTraits.Button));

            Assert.False(PlatformAccessibilityMapping.IsImportant(tree.Root!));
        }
    }

    [Fact]
    public void Mapping_DisabledAndTreeItems()
    {
        Button button = new() { Text = "Off", Enabled = false, Bounds = new Rectangle(10, 10, 75, 23) };
        TreeView treeView = new() { Bounds = new Rectangle(10, 40, 200, 150) };
        TreeNode parent = treeView.Nodes.Add("Parent");
        parent.Nodes.Add("Child");
        (Form form, PlatformAccessibilityTree tree, _) = Show(button, treeView);
        using (form)
        {
            Assert.True(PlatformAccessibilityMapping.IOSTraitsOf(NodeOf(tree, button)).HasFlag(PlatformAccessibilityMapping.IOSTraits.NotEnabled));

            PlatformAccessibleNode treeNode = NodeOf(tree, treeView);
            Assert.Equal("AXOutline", PlatformAccessibilityMapping.MacRole(treeNode));
            PlatformAccessibleNode parentNode = treeNode.Children.Single(n => n.Name == "Parent");
            Assert.Equal("AXRow", PlatformAccessibilityMapping.MacRole(parentNode));
            Assert.Equal(1, PlatformAccessibilityMapping.Level(parentNode));
            Assert.Equal("collapsed", PlatformAccessibilityMapping.SpokenValue(parentNode));
        }
    }
}
