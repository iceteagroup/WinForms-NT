// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The inner items of the controls as accessible objects in the platform tree: combo box items, grid cells and headers,
///  calendar days, property grid entries, and the table semantics (<see cref="PlatformAccessibilityTable"/>).
/// </summary>
public class AccessibilityItemTests : HeadlessTest
{
    private static (Form Form, PlatformAccessibilityTree Tree, HeadlessAccessibility Bridge) Show(Size size, params Control[] controls)
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = size, Text = "Items form" };
        form.Controls.AddRange(controls);
        form.Show();
        DoEvents();
        HeadlessAccessibility bridge = WindowOf(form).Accessibility;
        PlatformAccessibilityTree tree = bridge.Activate();
        DoEvents();
        return (form, tree, bridge);
    }

    private static PlatformAccessibleNode NodeOf(PlatformAccessibilityTree tree, Control control)
        => tree.Nodes.Single(n => ReferenceEquals(n.Object, control.AccessibilityObject));

    private static IEnumerable<PlatformAccessibleNode> Descendants(PlatformAccessibleNode node)
    {
        foreach (PlatformAccessibleNode child in node.Children)
        {
            yield return child;
            foreach (PlatformAccessibleNode descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
    }

    [Fact]
    public void ComboBox_ExposesEditAndItems()
    {
        ComboBox combo = new() { Name = "fruit", Bounds = new Rectangle(10, 10, 150, 23), DropDownStyle = ComboBoxStyle.DropDown };
        combo.Items.AddRange(["Apple", "Banana", "Cherry"]);
        (Form form, PlatformAccessibilityTree tree, _) = Show(new Size(300, 300), combo);
        using (form)
        {
            PlatformAccessibleNode node = NodeOf(tree, combo);
            Assert.Equal(AccessibleRole.ComboBox, node.Role);
            Assert.Equal(2, node.Children.Count);
            PlatformAccessibleNode edit = node.Children[0];
            Assert.Equal(AccessibleRole.Text, edit.Role);
            Assert.NotNull(edit.Text);
            Assert.True((edit.Actions & PlatformAccessibleActions.SetValue) != 0);
            PlatformAccessibleNode list = node.Children[1];
            Assert.Equal(AccessibleRole.List, list.Role);
            Assert.Equal(["Apple", "Banana", "Cherry"], list.Children.Select(n => n.Name));
            PlatformAccessibleNode banana = list.Children[1];
            Assert.Equal(AccessibleRole.ListItem, banana.Role);
            Assert.Equal((1, 3), banana.ItemPosition);
            Assert.True(banana.IsOffscreen); // the list is closed

            // Selecting an item without opening the list.
            Assert.True(tree.Perform(banana.Id, PlatformAccessibleAction.Select));
            Assert.Equal(1, combo.SelectedIndex);
            Assert.Equal("Banana", combo.Text);
            Assert.True(tree.Find(banana.Id)!.IsSelected);
            Assert.Equal("Banana", tree.Find(edit.Id)!.Text!.Text);

            // Opened: the items have bounds.
            Assert.True(tree.Perform(node.Id, PlatformAccessibleAction.Expand));
            DoEvents();
            tree.Refresh();
            Assert.True(combo.DroppedDown);
            PlatformAccessibleNode shown = tree.Find(list.Children[2].Id)!;
            Assert.False(shown.Bounds.IsEmpty);
            Assert.True(tree.Perform(shown.Id, PlatformAccessibleAction.Select));
            Assert.Equal(2, combo.SelectedIndex);
            tree.Perform(node.Id, PlatformAccessibleAction.Collapse);
            DoEvents();
            Assert.False(combo.DroppedDown);

            // The edit field has the focus of the combo box.
            combo.Focus();
            DoEvents();
            tree.Refresh();
            Assert.Equal(edit.Id, tree.Focused?.Id);
        }
    }

    [Fact]
    public void ComboBox_DropDownList_HasItemsOnly()
    {
        ComboBox combo = new() { Bounds = new Rectangle(10, 10, 150, 23), DropDownStyle = ComboBoxStyle.DropDownList };
        combo.Items.AddRange(["One", "Two"]);
        (Form form, PlatformAccessibilityTree tree, _) = Show(new Size(300, 300), combo);
        using (form)
        {
            PlatformAccessibleNode node = NodeOf(tree, combo);
            PlatformAccessibleNode list = Assert.Single(node.Children);
            Assert.Equal(AccessibleRole.List, list.Role);
            Assert.True(tree.Perform(list.Children[1].Id, PlatformAccessibleAction.Select));
            Assert.Equal("Two", combo.Text);
            Assert.Equal("Two", tree.Find(node.Id)!.Value);
        }
    }

    [Fact]
    public void DataGridView_IsATableOfCellsWithHeaders()
    {
        DataGridView grid = new() { Bounds = new Rectangle(0, 0, 380, 200), AllowUserToAddRows = false };
        grid.Columns.Add("name", "Name");
        grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "done", HeaderText = "Done" });
        grid.Rows.Add("Ada", false);
        grid.Rows.Add("Grace", true);
        (Form form, PlatformAccessibilityTree tree, _) = Show(new Size(400, 250), grid);
        using (form)
        {
            PlatformAccessibleNode table = NodeOf(tree, grid);
            Assert.Equal(AccessibleRole.Table, table.Role);
            Assert.Equal((2, 2), table.TableSize);
            Assert.True(table.IsTable);

            List<PlatformAccessibleNode> headers = PlatformAccessibilityTable.GetColumnHeaders(table);
            Assert.Equal(["Name", "Done"], headers.Select(h => h.Name));
            Assert.Equal(2, PlatformAccessibilityTable.GetRowHeaders(table).Count);
            Assert.Equal(2, PlatformAccessibilityTable.GetRows(table).Count);

            PlatformAccessibleNode grace = PlatformAccessibilityTable.GetCell(table, 1, 0)!;
            Assert.Equal("Grace", grace.Value);
            Assert.Equal(AccessibleRole.Cell, grace.Role);
            Assert.Same(table, PlatformAccessibilityTable.ContainingTable(grace));
            Assert.Equal("Name", PlatformAccessibilityTable.GetColumnHeader(grace)!.Name);
            Assert.NotNull(PlatformAccessibilityTable.GetRowHeader(grace));
            Assert.Equal("row 2, Name", PlatformAccessibilityTable.DescribePosition(grace));
            Assert.True((grace.Actions & PlatformAccessibleActions.SetValue) != 0);

            // Editing a cell value.
            Assert.True(tree.Perform(grace.Id, PlatformAccessibleAction.SetValue, "Hopper"));
            Assert.Equal("Hopper", grid.Rows[1].Cells[0].Value);
            Assert.Equal("Hopper", tree.Find(grace.Id)!.Value);

            // Toggling a check box cell.
            PlatformAccessibleNode check = PlatformAccessibilityTable.GetCell(table, 0, 1)!;
            Assert.True((check.Actions & PlatformAccessibleActions.Toggle) != 0);
            Assert.False(check.IsChecked);
            Assert.True(tree.Perform(check.Id, PlatformAccessibleAction.Toggle));
            Assert.True(tree.Find(check.Id)!.IsChecked);

            // Selecting a cell makes it current.
            PlatformAccessibleNode ada = PlatformAccessibilityTable.GetCell(table, 0, 0)!;
            Assert.True(tree.Perform(ada.Id, PlatformAccessibleAction.Select));
            Assert.Same(grid.Rows[0].Cells[0], grid.CurrentCell);
        }
    }

    [Fact]
    public void MonthCalendar_HasButtonsDaysAndDayNames()
    {
        MonthCalendar calendar = new() { Location = new Point(5, 5) };
        calendar.SetDate(new DateTime(2026, 3, 10));
        (Form form, PlatformAccessibilityTree tree, _) = Show(new Size(500, 400), calendar);
        using (form)
        {
            PlatformAccessibleNode node = NodeOf(tree, calendar);
            Assert.Contains(node.Children, n => n.Role == AccessibleRole.PushButton && n.Name == SR.MonthCalendarNextButtonAccessibleName);
            PlatformAccessibleNode month = node.Children.First(n => n.IsTable);
            Assert.Equal((6, 7), month.TableSize);
            Assert.Contains("2026", month.Name);
            Assert.Equal(7, PlatformAccessibilityTable.GetColumnHeaders(month).Count);

            List<PlatformAccessibleNode> days = Descendants(month).Where(n => n.IsCell).ToList();
            PlatformAccessibleNode tenth = days.Single(d => d.IsSelected);
            Assert.Equal(new DateTime(2026, 3, 10).ToLongDateString(), tenth.Name);
            Assert.NotNull(PlatformAccessibilityTable.GetColumnHeader(tenth)!.Name);

            PlatformAccessibleNode twelfth = days.Single(d => d.Name == new DateTime(2026, 3, 12).ToLongDateString());
            Assert.True(tree.Perform(twelfth.Id, PlatformAccessibleAction.Select));
            Assert.Equal(new DateTime(2026, 3, 12), calendar.SelectionStart);
            Assert.True(tree.Find(twelfth.Id)!.IsSelected);

            // The next button shows the next month.
            PlatformAccessibleNode next = node.Children.First(n => n.Name == SR.MonthCalendarNextButtonAccessibleName);
            Assert.True(tree.Perform(next.Id, PlatformAccessibleAction.Invoke));
            Assert.Contains(tree.Find(month.Id)!.Name!, new[] { new DateTime(2026, 4, 1).ToString("Y", Globalization.CultureInfo.CurrentCulture) });
        }
    }

    private sealed class Settings
    {
        [Category("Look")]
        public string Title { get; set; } = "Hello";

        [Category("Look")]
        public int Size { get; set; } = 12;

        [Category("Behavior")]
        public bool Enabled { get; set; } = true;
    }

    [Fact]
    public void PropertyGrid_EntriesAreRowsWithValues()
    {
        Settings settings = new();
        PropertyGrid grid = new() { Bounds = new Rectangle(0, 0, 300, 380), SelectedObject = settings };
        (Form form, PlatformAccessibilityTree tree, _) = Show(new Size(320, 400), grid);
        using (form)
        {
            PlatformAccessibleNode view = tree.Nodes.Single(n => n.IsTable && n.ClassName == "PropertyGridView");
            List<PlatformAccessibleNode> rows = [.. view.Children];
            Assert.Contains(rows, r => r.Name == "Look" && r.IsExpanded);
            PlatformAccessibleNode title = rows.Single(r => r.Name == "Title");
            Assert.Equal("Hello", title.Value);
            Assert.Equal(AccessibleRole.Row, title.Role);
            Assert.True((title.Actions & PlatformAccessibleActions.SetValue) != 0);

            Assert.True(tree.Perform(title.Id, PlatformAccessibleAction.SetValue, "World"));
            Assert.Equal("World", settings.Title);
            Assert.Equal("World", tree.Find(title.Id)!.Value);

            PlatformAccessibleNode size = rows.Single(r => r.Name == "Size");
            Assert.True(tree.Perform(size.Id, PlatformAccessibleAction.Select));
            Assert.True(tree.Find(size.Id)!.IsSelected);

            PlatformAccessibleNode look = rows.Single(r => r.Name == "Look");
            Assert.True(tree.Perform(look.Id, PlatformAccessibleAction.Collapse));
            tree.Refresh();
            Assert.True(tree.Find(look.Id)!.IsCollapsed);
            Assert.DoesNotContain(tree.Find(view.Id)!.Children, r => r.Name == "Title");
        }
    }

    [Fact]
    public void TableMapping_PositionsAndHeaders()
    {
        DataGridView grid = new() { Bounds = new Rectangle(0, 0, 380, 200), AllowUserToAddRows = false, RowHeadersVisible = false };
        grid.Columns.Add("a", "A");
        grid.Columns.Add("b", "B");
        grid.Rows.Add("1", "2");
        (Form form, PlatformAccessibilityTree tree, _) = Show(new Size(400, 250), grid);
        using (form)
        {
            PlatformAccessibleNode table = NodeOf(tree, grid);
            PlatformAccessibleNode b = PlatformAccessibilityTable.GetCell(table, 0, 1)!;
            Assert.Equal("2", b.Value);
            Assert.True(b.IsCell);
            Assert.Null(PlatformAccessibilityTable.GetRowHeader(b));
            Assert.Empty(PlatformAccessibilityTable.GetRowHeaders(table));
            Assert.True(PlatformAccessibilityTable.GetColumnHeaders(table)[1].IsColumnHeader);
            Assert.Equal(0, PlatformAccessibilityTable.RowIndex(b.Parent!));
        }
    }
}
