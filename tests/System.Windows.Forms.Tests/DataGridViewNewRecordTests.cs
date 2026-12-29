// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Data;

namespace System.Windows.Forms.Tests;

/// <summary>The application changes the list while the user is on the row for new records.</summary>
public class DataGridViewNewRecordTests : HeadlessTest
{
    public class Item
    {
        public string? Name { get; set; }

        public int Size { get; set; }
    }

    private static (Form Form, DataGridView Grid) Create(object source)
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(400, 300) };
        DataGridView grid = new() { Dock = DockStyle.Fill };
        form.Controls.Add(grid);
        grid.DataSource = source;
        form.Show();
        grid.Focus();
        DoEvents();
        return (form, grid);
    }

    private static void Press(Form form, Keys keys)
    {
        WindowOf(form).KeyPress(keys);
        DoEvents();
    }

    private static DataTable Table(int rows)
    {
        DataTable table = new();
        table.Columns.Add("Name");
        table.Columns.Add("Size", typeof(int));
        for (int i = 0; i < rows; i++)
        {
            table.Rows.Add($"Row {i}", (i * 7) % 10);
        }

        return table;
    }

    private static string?[] Names(DataGridView grid) => [.. grid.Rows.Cast<DataGridViewRow>().Where(r => !r.IsNewRow).Select(r => r.Cells[0].Value as string)];

    [Theory]
    [InlineData("", "Row 0,Row 1,Row 2,A,")]
    [InlineData("Name", ",A,Row 0,Row 1,Row 2")]
    [InlineData("Name DESC", "Row 2,Row 1,Row 0,A,")]
    public void DataTable_RowAddedOnTheNewRow_KeepsBothRecords(string sort, string expected)
    {
        using DataTable table = Table(3);
        table.DefaultView.Sort = sort;
        (Form form, DataGridView grid) = Create(table);
        using (form)
        {
            Press(form, Keys.Control | Keys.End);
            Assert.True(grid.CurrentRow!.IsNewRow);

            table.Rows.Add("A", 5);
            Assert.Equal(expected, string.Join(",", Names(grid)));

            // Back to a new record: leaving it untouched adds nothing.
            Press(form, Keys.Control | Keys.End);
            Press(form, Keys.Up);
            Assert.Equal(expected, string.Join(",", Names(grid)));
            Assert.Equal(5, table.Rows.Count);
        }
    }

    [Theory]
    [InlineData(4, "Row 0,Row 1,Row 2,,A")]
    [InlineData(1, "Row 0,A,Row 1,Row 2,")]
    public void BindingList_ItemAddedOnTheNewRow_KeepsBothRecords(int index, string expected)
    {
        BindingList<Item> list = [new() { Name = "Row 0" }, new() { Name = "Row 1" }, new() { Name = "Row 2" }];
        (Form form, DataGridView grid) = Create(list);
        using (form)
        {
            Press(form, Keys.Control | Keys.End);
            Assert.Equal(4, list.Count);

            list.Insert(index, new Item { Name = "A" });
            Assert.Equal(expected, string.Join(",", Names(grid)));
            Press(form, Keys.Control | Keys.End);
            Press(form, Keys.Up);
            Assert.Equal(expected, string.Join(",", Names(grid)));
        }
    }

    [Fact]
    public void RowAddedWhileTheUserTypesANewRecord_KeepsTheText()
    {
        using DataTable table = Table(3);
        (Form form, DataGridView grid) = Create(table);
        using (form)
        {
            Press(form, Keys.Control | Keys.End);
            grid.CurrentCell = grid[0, grid.NewRowIndex];
            WindowOf(form).KeyPress(Keys.X, "x");
            DoEvents();
            Assert.True(grid.IsCurrentCellInEditMode);

            table.Rows.Add("A", 5);
            DoEvents();
            Assert.True(grid.IsCurrentCellInEditMode);
            Press(form, Keys.Up);
            Assert.Equal(["Row 0", "Row 1", "Row 2", "A", "x"], Names(grid));
            Assert.Equal(5, table.Rows.Count);
        }
    }

    [Fact]
    public void ItemAppendedWhileTheUserTypesANewRecord_KeepsTheText()
    {
        BindingList<Item> list = [new() { Name = "Row 0" }];
        (Form form, DataGridView grid) = Create(list);
        using (form)
        {
            Press(form, Keys.Control | Keys.End);
            grid.CurrentCell = grid[0, grid.NewRowIndex];
            WindowOf(form).KeyPress(Keys.X, "x");
            DoEvents();
            list.Add(new Item { Name = "A" });
            DoEvents();
            Press(form, Keys.Up);
            Assert.Equal(["Row 0", "x", "A"], Names(grid));
            Assert.Equal(["Row 0", "x", "A"], list.Select(i => i.Name));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(9)]
    [InlineData(12)]
    public void RandomChanges_GridAndTableStayTheSame(int seed)
    {
        Random random = new(seed);
        using DataTable table = Table(6);
        (Form form, DataGridView grid) = Create(table);
        using (form)
        {
            for (int step = 0; step < 60; step++)
            {
                switch (random.Next(6))
                {
                    case 0:
                        grid.Sort(grid.Columns[random.Next(2)], random.Next(2) == 0 ? ListSortDirection.Ascending : ListSortDirection.Descending);
                        break;
                    case 1:
                        table.Rows.Add($"New {step}", random.Next(50));
                        break;
                    case 2:
                        Press(form, Keys.Down);
                        break;
                    case 3:
                        Press(form, Keys.Control | Keys.End);
                        break;
                    case 4:
                        Press(form, Keys.Up);
                        break;
                    case 5 when table.Rows.Count > 4:
                        table.Rows.RemoveAt(random.Next(table.Rows.Count));
                        break;
                }

                DoEvents();
                // An untouched new record is shown by the row for new records, or by a row of its own when rows went away above it.
                string?[] expected = [.. table.DefaultView.Cast<DataRowView>().Select(r => r["Name"] as string)];
                bool onNewRow = grid.CurrentRow is { IsNewRow: true } && table.DefaultView.Count > 0 && table.DefaultView[table.DefaultView.Count - 1].IsNew;
                Assert.Equal(expected.SkipLast(onNewRow ? 1 : 0), Names(grid));
            }
        }
    }
}
