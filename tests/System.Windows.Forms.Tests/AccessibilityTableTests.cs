// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;
using static System.Windows.Forms.Platform.PlatformAccessibilityMapping;

namespace System.Windows.Forms.Tests;

/// <summary>
///  Tables beyond their shape: ListView details as a table of sub-item cells, row and column selection, virtualized
///  large grids and lists (rows realized on demand) and merged cells.
/// </summary>
public class AccessibilityTableTests : HeadlessTest
{
    private static (Form Form, PlatformAccessibilityTree Tree) Show(params Control[] controls)
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(600, 400), Text = "Tables" };
        form.Controls.AddRange(controls);
        form.Show();
        DoEvents();
        HeadlessAccessibility bridge = WindowOf(form).Accessibility;
        PlatformAccessibilityTree tree = bridge.Activate();
        DoEvents();
        return (form, tree);
    }

    private static PlatformAccessibleNode NodeOf(PlatformAccessibilityTree tree, Control control)
        => tree.Nodes.Single(n => ReferenceEquals(n.Object, control.AccessibilityObject));

    private static ListView DetailsList(int items)
    {
        ListView list = new() { View = View.Details, Bounds = new Rectangle(10, 10, 400, 200), FullRowSelect = true, MultiSelect = true };
        list.Columns.Add("Name", 120);
        list.Columns.Add("Size", 80);
        list.Columns.Add("Type", 120);
        for (int i = 0; i < items; i++)
        {
            list.Items.Add(new ListViewItem([$"File {i}", $"{i} KB", "Text"]));
        }

        return list;
    }

    [Fact]
    public void ListViewDetails_IsATableOfSubItemCells()
    {
        ListView list = DetailsList(3);
        (Form form, PlatformAccessibilityTree tree) = Show(list);
        using (form)
        {
            PlatformAccessibleNode table = NodeOf(tree, list);
            Assert.True(table.IsTable);
            Assert.Equal((3, 3), table.TableSize);
            Assert.Equal(AtSpiRole.Table, AtSpiRoleOf(table));

            Assert.Equal(["Name", "Size", "Type"], PlatformAccessibilityTable.GetColumnHeaders(table).Select(h => h.Name));
            PlatformAccessibleNode cell = PlatformAccessibilityTable.GetCell(table, 1, 1)!;
            Assert.Equal("1 KB", cell.Name);
            Assert.Equal("Size", PlatformAccessibilityTable.GetColumnHeader(cell)!.Name);
            Assert.False(cell.Bounds.IsEmpty);

            List<PlatformAccessibleNode> rows = PlatformAccessibilityTable.GetRows(table);
            Assert.Equal(3, rows.Count);
            Assert.Equal(AccessibleRole.ListItem, rows[2].Role);
            Assert.Equal(AtSpiRole.TableRow, AtSpiRoleOf(rows[2]));
            Assert.Equal(2, PlatformAccessibilityTable.RowIndex(rows[2]));

            // Rows are selected through the table.
            Assert.Equal(PlatformTableSelectionModes.Rows | PlatformTableSelectionModes.Multiple, table.TableSelectionModes);
            Assert.True(tree.SelectTableRow(table.Id, 1, PlatformSelectionChange.Replace));
            Assert.True(tree.SelectTableRow(table.Id, 2, PlatformSelectionChange.Add));
            DoEvents();
            Assert.Equal([1, 2], list.SelectedIndices.Cast<int>());
            Assert.Equal([1, 2], NodeOf(tree, list).SelectedRows);
            Assert.True(tree.SelectTableRow(table.Id, 1, PlatformSelectionChange.Remove));
            DoEvents();
            Assert.Equal([2], list.SelectedIndices.Cast<int>());
        }
    }

    [Fact]
    public void ListViewList_IsNotATable()
    {
        ListView list = DetailsList(2);
        list.View = View.List;
        (Form form, PlatformAccessibilityTree tree) = Show(list);
        using (form)
        {
            PlatformAccessibleNode node = NodeOf(tree, list);
            Assert.False(node.IsTable);
            Assert.Equal(2, node.Children.Count);
            Assert.All(node.Children, item => Assert.Empty(item.Children));
        }
    }

    [Fact]
    public void DataGridView_RowAndColumnSelection()
    {
        DataGridView grid = new() { Bounds = new Rectangle(10, 10, 400, 200), AllowUserToAddRows = false, SelectionMode = DataGridViewSelectionMode.CellSelect };
        grid.Columns.Add("a", "A");
        grid.Columns.Add("b", "B");
        for (int i = 0; i < 4; i++)
        {
            grid.Rows.Add($"a{i}", $"b{i}");
        }

        (Form form, PlatformAccessibilityTree tree) = Show(grid);
        using (form)
        {
            PlatformAccessibleNode table = NodeOf(tree, grid);
            Assert.Equal(PlatformTableSelectionModes.Rows | PlatformTableSelectionModes.Columns | PlatformTableSelectionModes.Multiple, table.TableSelectionModes);

            Assert.True(tree.SelectTableRow(table.Id, 2, PlatformSelectionChange.Replace));
            DoEvents();
            Assert.True(grid.Rows[2].Cells[0].Selected && grid.Rows[2].Cells[1].Selected);
            Assert.False(grid.Rows[0].Cells[0].Selected);
            Assert.Equal([2], NodeOf(tree, grid).SelectedRows);

            Assert.True(tree.SelectTableColumn(table.Id, 1, PlatformSelectionChange.Replace));
            DoEvents();
            Assert.All(Enumerable.Range(0, 4), i => Assert.True(grid.Rows[i].Cells[1].Selected));
            Assert.Equal([1], NodeOf(tree, grid).SelectedColumns);
            Assert.Empty(NodeOf(tree, grid).SelectedRows);

            // Full row selection selects the rows themselves.
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.MultiSelect = false;
            DoEvents();
            tree.Refresh();
            table = NodeOf(tree, grid);
            Assert.Equal(PlatformTableSelectionModes.Rows, table.TableSelectionModes);
            Assert.False(tree.SelectTableColumn(table.Id, 0, PlatformSelectionChange.Replace));
            Assert.True(tree.SelectTableRow(table.Id, 3, PlatformSelectionChange.Replace));
            DoEvents();
            Assert.True(grid.Rows[3].Selected);
            Assert.Equal([3], NodeOf(tree, grid).SelectedRows);
        }
    }

    [Fact]
    public void LargeGrid_IsVirtualized_AndRealizesRowsOnDemand()
    {
        DataGridView grid = new() { Bounds = new Rectangle(10, 10, 400, 300), AllowUserToAddRows = false };
        grid.Columns.Add("n", "N");
        grid.Columns.Add("s", "Square");
        for (int i = 0; i < 5_000; i++)
        {
            grid.Rows.Add(i.ToString(), (i * i).ToString());
        }

        (Form form, PlatformAccessibilityTree tree) = Show(grid);
        using (form)
        {
            PlatformAccessibleNode table = NodeOf(tree, grid);
            Assert.True(table.IsVirtualized);
            Assert.Equal((5_000, 2), table.TableSize);
            Assert.InRange(tree.Count, 10, PlatformAccessibilityTree.MaxNodes / 2);
            Assert.NotNull(PlatformAccessibilityTable.GetCell(table, 0, 0));
            Assert.Null(PlatformAccessibilityTable.GetCell(table, 4_000, 1));

            // A cell far away: its row scrolls into view and the snapshot has it.
            PlatformAccessibleNode? cell = tree.RealizeCell(table.Id, 4_000, 1);
            Assert.NotNull(cell);
            Assert.Equal("16000000", cell!.Value);
            Assert.Equal((4_000, 1), cell.CellPosition);
            Assert.True(grid.Rows[4_000].Displayed);

            // An item found by its name beyond the view.
            string name = grid.Rows[4_999].AccessibilityObject.Name!;
            PlatformAccessibleNode? row = tree.FindItem(NodeOf(tree, grid).Id, 0, o => o.Name == name);
            Assert.NotNull(row);
            Assert.True(grid.Rows[4_999].Displayed);
        }
    }

    [Fact]
    public void LargeList_IsVirtualized()
    {
        ListView list = DetailsList(5_000);
        (Form form, PlatformAccessibilityTree tree) = Show(list);
        using (form)
        {
            PlatformAccessibleNode table = NodeOf(tree, list);
            Assert.True(table.IsVirtualized);
            Assert.Equal((5_000, 3), table.TableSize);
            Assert.True(PlatformAccessibilityTable.GetRows(table).Count < 200);
            PlatformAccessibleNode? cell = tree.RealizeCell(table.Id, 4_321, 0);
            Assert.Equal("File 4321", cell?.Name);
        }
    }

    [Fact]
    public void SmallGrid_IsNotVirtualized()
    {
        DataGridView grid = new() { Bounds = new Rectangle(10, 10, 400, 100), AllowUserToAddRows = false };
        grid.Columns.Add("n", "N");
        for (int i = 0; i < 50; i++)
        {
            grid.Rows.Add(i.ToString());
        }

        (Form form, PlatformAccessibilityTree tree) = Show(grid);
        using (form)
        {
            PlatformAccessibleNode table = NodeOf(tree, grid);
            Assert.False(table.IsVirtualized);
            Assert.Equal(50, PlatformAccessibilityTable.GetRows(table).Count);
        }
    }

    [Fact]
    public void MergedCells_HaveSpans()
    {
        SpanningControl control = new() { Bounds = new Rectangle(10, 10, 200, 100) };
        (Form form, PlatformAccessibilityTree tree) = Show(control);
        using (form)
        {
            PlatformAccessibleNode table = NodeOf(tree, control);
            PlatformAccessibleNode merged = PlatformAccessibilityTable.GetCell(table, 0, 0)!;
            Assert.Equal((2, 3), merged.CellSpan);
            Assert.Equal((1, 1), PlatformAccessibilityTable.GetCell(table, 2, 0)!.CellSpan);
        }
    }

    // A control whose accessible object is a table with a merged cell (rows 0-1, columns 0-2).
    private sealed class SpanningControl : Control
    {
        protected override AccessibleObject CreateAccessibilityInstance() => new TableObject(this);

        private sealed class TableObject(SpanningControl owner) : ControlAccessibleObject(owner)
        {
            private readonly CellObject[] _cells = [new(owner, 0, 0, (2, 3)), new(owner, 2, 0, (1, 1))];

            public override AccessibleRole Role => AccessibleRole.Table;

            public override int GetChildCount() => _cells.Length;

            public override AccessibleObject GetChild(int index) => _cells[index];

            internal override (int Rows, int Columns) NTTableSize => (3, 3);
        }

        private sealed class CellObject(SpanningControl owner, int row, int column, (int, int) span) : AccessibleObject
        {
            public override AccessibleObject Parent => owner.AccessibilityObject;

            public override AccessibleRole Role => AccessibleRole.Cell;

            public override string Name => $"{row},{column}";

            internal override (int Row, int Column) NTCellPosition => (row, column);

            internal override (int RowSpan, int ColumnSpan) NTCellSpan => span;
        }
    }
}
