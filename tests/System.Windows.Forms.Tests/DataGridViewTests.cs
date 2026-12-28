// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;
using System.Windows.Forms.VisualStyles;
using Xunit.Abstractions;

namespace System.Windows.Forms.Tests;

public class DataGridViewTests : HeadlessTest
{
    private readonly ITestOutputHelper _output;

    public DataGridViewTests(ITestOutputHelper output)
    {
        _output = output;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
    }

    private static (Form Form, DataGridView Grid) Create(Action<DataGridView>? configure = null, Size? clientSize = null)
    {
        Form form = new()
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(20, 20),
            ClientSize = clientSize ?? new Size(480, 300),
        };

        DataGridView grid = new() { Dock = DockStyle.Fill };
        configure?.Invoke(grid);
        form.Controls.Add(grid);
        form.Show();
        grid.Focus();
        DoEvents();
        return (form, grid);
    }

    private static DataGridView CreateUnbound(DataGridView g, int rows = 20)
    {
        g.Columns.Add("Name", "Name");
        g.Columns.Add("Value", "Value");
        g.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Done", HeaderText = "Done" });
        for (int i = 0; i < rows; i++)
        {
            g.Rows.Add($"Item {i}", i * 10, i % 2 == 0);
        }

        return g;
    }

    private static HeadlessWindow W(Form form) => WindowOf(form);

    private static void Press(Form form, Keys keys) => W(form).KeyPress(keys);

    /// <summary>The center of a cell (column/row -1 for headers), in surface coordinates of the borderless form.</summary>
    private static Point CellCenter(DataGridView grid, int column, int row)
    {
        Rectangle r = grid.GetCellDisplayRectangle(column, row, cutOverflow: true);
        Assert.False(r.IsEmpty, $"cell ({column}, {row}) is not displayed");
        return grid.FindForm()!.PointToClient(grid.PointToScreen(new Point(r.X + r.Width / 2, r.Y + r.Height / 2)));
    }

    private static void ClickCell(Form form, DataGridView grid, int column, int row, Keys modifiers = Keys.None)
    {
        Point p = CellCenter(grid, column, row);
        Platform.ModifierKeys = modifiers;
        W(form).Click(p.X, p.Y);
        Platform.ModifierKeys = Keys.None;
        DoEvents();
    }

    // ---------------------------------------------------------------------------------------------------------
    // Unit behavior
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Unbound_RowsColumnsAndValues()
    {
        (Form form, DataGridView grid) = Create(g => CreateUnbound(g));
        using (form)
        {
            Assert.Equal(3, grid.ColumnCount);
            Assert.Equal(21, grid.Rows.Count); // 20 rows + the new row
            Assert.True(grid.Rows[20].IsNewRow);
            Assert.Equal("Item 3", grid.Rows[3].Cells[0].Value);
            Assert.Equal(new Point(0, 0), grid.CurrentCellAddress);
            Assert.IsType<HScrollBar>(grid.Controls.OfType<HScrollBar>().Single());
            Assert.True(grid.Controls.OfType<VScrollBar>().Single().Visible);
            Assert.Equal("Item 5", grid.Rows[5].Cells["Name"].FormattedValue);
        }
    }

    [Fact]
    public void Keyboard_Navigation()
    {
        (Form form, DataGridView grid) = Create(g => CreateUnbound(g, 100));
        using (form)
        {
            Press(form, Keys.Down);
            Press(form, Keys.Down);
            Press(form, Keys.Right);
            Assert.Equal(new Point(1, 2), grid.CurrentCellAddress);

            Press(form, Keys.Tab);
            Assert.Equal(new Point(2, 2), grid.CurrentCellAddress);
            Press(form, Keys.Shift | Keys.Tab);
            Assert.Equal(new Point(1, 2), grid.CurrentCellAddress);

            Press(form, Keys.Control | Keys.End);
            Assert.Equal(new Point(2, 100), grid.CurrentCellAddress); // the new row
            Assert.True(grid.FirstDisplayedScrollingRowIndex > 80);

            Press(form, Keys.Control | Keys.Home);
            Assert.Equal(new Point(0, 0), grid.CurrentCellAddress);
            Assert.Equal(0, grid.FirstDisplayedScrollingRowIndex);

            Press(form, Keys.PageDown);
            int pageRow = grid.CurrentCellAddress.Y;
            Assert.True(pageRow >= 8, $"PageDown moved to {pageRow}");
            Press(form, Keys.PageUp);
            Assert.Equal(0, grid.CurrentCellAddress.Y);

            Press(form, Keys.End);
            Assert.Equal(2, grid.CurrentCellAddress.X);
            Press(form, Keys.Home);
            Assert.Equal(0, grid.CurrentCellAddress.X);
        }
    }

    [Fact]
    public void Editing_F2_Type_Enter_Commits_And_Escape_Cancels()
    {
        (Form form, DataGridView grid) = Create(g => CreateUnbound(g));
        using (form)
        {
            Press(form, Keys.F2);
            Assert.True(grid.IsCurrentCellInEditMode);
            TextBox box = Assert.IsType<DataGridViewTextBoxEditingControl>(grid.EditingControl);
            Assert.True(box.Focused);
            box.SelectAll();
            W(form).Type("Hello");
            Assert.Equal("Hello", box.Text);
            Press(form, Keys.Enter);
            Assert.False(grid.IsCurrentCellInEditMode);
            Assert.Equal("Hello", grid.Rows[0].Cells[0].Value);
            Assert.Equal(new Point(0, 1), grid.CurrentCellAddress); // Enter moves down

            // Typing a character starts editing (EditOnKeystrokeOrF2) with that character.
            W(form).Type("x");
            Assert.True(grid.IsCurrentCellInEditMode);
            Assert.Equal("x", grid.EditingControl!.Text);
            Press(form, Keys.Escape);
            Assert.False(grid.IsCurrentCellInEditMode);
            Assert.Equal("Item 1", grid.Rows[1].Cells[0].Value);
        }
    }

    [Fact]
    public void CheckBoxCell_CurrentCell_ShowsItsErrorIcon()
    {
        (Form form, DataGridView grid) = Create(g => CreateUnbound(g));
        using (form)
        {
            DataGridViewCell cell = grid.Rows[0].Cells[2];
            cell.ErrorText = "Error";
            DoEvents();
            Rectangle icon = cell.ErrorIconBounds;
            Assert.False(icon.IsEmpty);

            // A check box cell has no editing control over it: the icon stays while the cell is edited.
            ClickCell(form, grid, 2, 0);
            Assert.True(grid.IsCurrentCellInEditMode);
            Assert.Equal(icon, cell.ErrorIconBounds);

            Rectangle bounds = grid.GetCellDisplayRectangle(2, 0, cutOverflow: false);
            using Bitmap picture = Snapshot(form, "dgv-checkbox-error");
            Point corner = grid.NTClientToSurface(new Point(bounds.X + icon.X, bounds.Y + icon.Y));
            HashSet<int> colors = [];
            for (int y = 0; y < icon.Height; y++)
            {
                for (int x = 0; x < icon.Width; x++)
                {
                    colors.Add(picture.GetPixel(corner.X + x, corner.Y + y).ToArgb());
                }
            }

            Assert.True(colors.Count > 3, "The error icon is not painted.");
        }
    }

    [Fact]
    public void CheckBoxCell_ClickAndSpaceToggle()
    {
        (Form form, DataGridView grid) = Create(g => CreateUnbound(g));
        using (form)
        {
            Assert.Equal(true, grid.Rows[0].Cells[2].Value);
            ClickCell(form, grid, 2, 0);
            Assert.True(grid.IsCurrentCellDirty);
            grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            Assert.Equal(false, grid.Rows[0].Cells[2].Value);

            Press(form, Keys.Space);
            grid.EndEdit();
            Assert.Equal(true, grid.Rows[0].Cells[2].Value);
        }
    }

    [Fact]
    public void Sorting_Programmatic_And_HeaderClick()
    {
        (Form form, DataGridView grid) = Create(g =>
        {
            g.Columns.Add("Name", "Name");
            g.Columns.Add(new DataGridViewTextBoxColumn { Name = "N", HeaderText = "N", ValueType = typeof(int) });
            foreach (int n in new[] { 5, 3, 9, 1, 7 })
            {
                g.Rows.Add($"r{n}", n);
            }

            g.AllowUserToAddRows = false;
        });
        using (form)
        {
            grid.Sort(grid.Columns[1], ListSortDirection.Ascending);
            Assert.Equal([1, 3, 5, 7, 9], grid.Rows.Cast<DataGridViewRow>().Select(r => (int)r.Cells[1].Value!));
            Assert.Equal(SortOrder.Ascending, grid.Columns[1].HeaderCell.SortGlyphDirection);

            ClickCell(form, grid, 1, -1);
            Assert.Equal(SortOrder.Descending, grid.SortOrder);
            Assert.Equal([9, 7, 5, 3, 1], grid.Rows.Cast<DataGridViewRow>().Select(r => (int)r.Cells[1].Value!));

            ClickCell(form, grid, 0, -1);
            Assert.Equal(grid.Columns[0], grid.SortedColumn);
            Assert.Equal("r1", grid.Rows[0].Cells[0].Value);
            Snapshot(form, "dgv-sorted");
        }
    }

    [Fact]
    public void SelectionModes()
    {
        (Form form, DataGridView grid) = Create(g => CreateUnbound(g));
        using (form)
        {
            // Cell range with Shift+click.
            ClickCell(form, grid, 0, 1);
            ClickCell(form, grid, 1, 3, Keys.Shift);
            Assert.Equal(6, grid.SelectedCells.Count);

            // Ctrl+click adds a cell.
            ClickCell(form, grid, 2, 6, Keys.Control);
            Assert.Equal(7, grid.SelectedCells.Count);

            // Row header click selects the row (RowHeaderSelect).
            ClickCell(form, grid, -1, 4);
            Assert.Single(grid.SelectedRows);
            Assert.Equal(4, grid.SelectedRows[0].Index);

            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            ClickCell(form, grid, 1, 2);
            Assert.Equal(2, grid.SelectedRows[0].Index);
            Assert.Equal(3, grid.SelectedCells.Count);

            Press(form, Keys.Control | Keys.A);
            Assert.Equal(21, grid.SelectedRows.Count); // the new row too, like Windows
        }
    }

    [Fact]
    public void ClipboardCopy_Modes()
    {
        (Form form, DataGridView grid) = Create(g => CreateUnbound(g));
        using (form)
        {
            ClickCell(form, grid, 0, 1);
            ClickCell(form, grid, 1, 2, Keys.Shift);
            Press(form, Keys.Control | Keys.C);
            Assert.Equal("Item 1\t10\r\nItem 2\t20", Clipboard.GetText());

            grid.ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableAlwaysIncludeHeaderText;
            Press(form, Keys.Control | Keys.C);
            Assert.Equal("\tName\tValue\r\n\tItem 1\t10\r\n\tItem 2\t20", Clipboard.GetText()); // with the (empty) row headers

            grid.ClipboardCopyMode = DataGridViewClipboardCopyMode.Disable;
            Clipboard.SetText("unchanged");
            Press(form, Keys.Control | Keys.C);
            Assert.Equal("unchanged", Clipboard.GetText());
        }
    }

    [Theory]
    [InlineData("windows11-light", false)]
    [InlineData("windows11-dark", false)]
    [InlineData("windows11-light", true)]
    [InlineData("react-light", false)]
    [InlineData("android-dark", false)]
    [InlineData("classic", false)]
    public void RowHeaders_DrawTheirSymbolsInTheHeaderTextColor(string theme, bool rightToLeft)
    {
        // The symbols were bitmaps: the new row had an asterisk, dark with a white outline in the dark themes.
        Application.SetTheme(theme);
        try
        {
            (Form form, DataGridView grid) = Create(g =>
            {
                CreateUnbound(g, 3);
                g.RowHeadersWidth = 60;
                g.RightToLeft = rightToLeft ? RightToLeft.Yes : RightToLeft.No;
            });
            using (form)
            {
                int newRow = grid.NewRowIndex;
                grid.Rows[1].ErrorText = "Row error";
                grid.CurrentCell = grid.Rows[0].Cells[0];
                Bitmap surface = Snapshot(form, $"dgv-row-headers-{theme}{(rightToLeft ? "-rtl" : "")}");
                Point origin = form.PointToClient(grid.PointToScreen(Point.Empty));

                // Where the symbol and the error icon are: the halves of the header, without its borders.
                Rectangle Half(int row, bool symbol)
                {
                    Rectangle r = grid.GetCellDisplayRectangle(-1, row, false);
                    r.Offset(origin);
                    r.Inflate(-4, -4);
                    return new Rectangle(symbol != rightToLeft ? r.X : r.X + (r.Width / 2), r.Y, r.Width / 2, r.Height);
                }

                List<Point> Ink(int row, bool symbol)
                {
                    Rectangle r = Half(row, symbol);
                    Color back = surface.GetPixel(r.X + (r.Width / 2), r.Y);
                    return [.. from y in Enumerable.Range(r.Y, r.Height) from x in Enumerable.Range(r.X, r.Width)
                               where surface.GetPixel(x, y).ToArgb() != back.ToArgb() select new Point(x, y)];
                }

                // The new row: a plus, one row and one column of pixels of the text color.
                Color text = new VisualStyleRenderer(VisualStyleElement.Header.Item.Normal).GetColor(ColorProperty.TextColor);
                if (!grid.ApplyVisualStylesToHeaderCells)
                {
                    text = NTTheme.Resolve(grid.RowHeadersDefaultCellStyle.ForeColor);
                }

                List<Point> plus = Ink(newRow, symbol: true);
                Assert.Equal(17, plus.Count);
                Assert.All(plus, p => Assert.Equal(text.ToArgb(), surface.GetPixel(p.X, p.Y).ToArgb()));
                Assert.Equal(9, plus.GroupBy(p => p.Y).Max(g => g.Count()));
                Assert.Equal(9, plus.GroupBy(p => p.X).Max(g => g.Count()));

                // The current row has a symbol, the other rows none; the error icon is on the other side.
                Assert.NotEmpty(Ink(0, symbol: true));
                Assert.Empty(Ink(1, symbol: true));
                Assert.Empty(Ink(2, symbol: true));
                Assert.Empty(Ink(0, symbol: false));
                Color error = NTTheme.Get("ToolTip.ErrorIcon");
                Assert.Contains(Ink(1, symbol: false), p => surface.GetPixel(p.X, p.Y).ToArgb() == error.ToArgb());

                // The new row as the current row: the arrow before a smaller plus.
                grid.CurrentCell = grid.Rows[newRow].Cells[0];
                surface = Snapshot(form, $"dgv-row-headers-new-{theme}{(rightToLeft ? "-rtl" : "")}");
                List<Point> both = Ink(newRow, symbol: true);
                int cross = both.GroupBy(p => p.X).OrderByDescending(g => g.Count(p => surface.GetPixel(p.X, p.Y).ToArgb() == text.ToArgb())).First().Key;
                Assert.Contains(both, p => rightToLeft ? p.X > cross + 5 : p.X < cross - 5);
                Assert.Empty(Ink(0, symbol: true));
            }
        }
        finally
        {
            Application.ResetTheme();
        }
    }

    [Fact]
    public void ErrorText_ShowsIcon_AndToolTip()
    {
        (Form form, DataGridView grid) = Create(g => CreateUnbound(g, 5));
        using (form)
        {
            grid.Rows[1].Cells[1].ErrorText = "Value out of range";
            grid.Rows[2].ErrorText = "Row error";
            Bitmap surface = Snapshot(form, "dgv-errors");

            // The error icon is red in the right part of the cell.
            Rectangle cell = grid.GetCellDisplayRectangle(1, 1, false);
            bool red = false;
            for (int x = cell.Right - 20; x < cell.Right; x++)
            {
                for (int y = cell.Top; y < cell.Bottom; y++)
                {
                    Color c = surface.GetPixel(x, y);
                    red |= c.R > 180 && c.G < 90 && c.B < 90;
                }
            }

            Assert.True(red, "no error icon");

            // Hovering the icon shows the error text in a tooltip.
            Point p = new(cell.Right - 10, cell.Top + cell.Height / 2);
            W(form).MouseMove(p.X - 2, p.Y);
            W(form).MouseMove(p.X, p.Y);
            DoEvents();
            Assert.Equal("Value out of range", grid.NTToolTipText);
        }
    }

    public class ComboItem(string name, int id)
    {
        public string Name { get; } = name;

        public int Id { get; } = id;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ComboBoxColumn_ItemsWithTheSameText_KeepTheValueOfTheSelectedItem(bool dataSource)
    {
        ComboItem[] items = [new("One", 1), new("Same", 2), new("Same", 3), new("Four", 4)];
        DataGridViewComboBoxColumn column = new() { DisplayMember = "Name", ValueMember = "Id" };
        if (dataSource)
        {
            column.DataSource = items;
        }
        else
        {
            column.Items.AddRange(items);
        }

        (Form form, DataGridView grid) = Create(g =>
        {
            g.AllowUserToAddRows = false;
            g.Columns.Add(column);
            g.Rows.Add([1]);
            g.Rows.Add([3]);
        });
        using (form)
        {
            // The second "Same" is chosen: its value goes into the cell.
            grid.CurrentCell = grid[0, 0];
            grid.BeginEdit(selectAll: true);
            ComboBox comboBox = Assert.IsAssignableFrom<ComboBox>(grid.EditingControl);
            Assert.Equal(0, comboBox.SelectedIndex);
            comboBox.SelectedIndex = 2;
            grid.EndEdit();
            Assert.Equal(3, grid[0, 0].Value);

            // The editor of a cell with the value 3 starts on that item, and committing it changes nothing.
            grid.CurrentCell = grid[0, 1];
            grid.BeginEdit(selectAll: true);
            Assert.Equal(2, comboBox.SelectedIndex);
            Assert.False(grid.IsCurrentCellDirty);
            ((IDataGridViewEditingControl)comboBox).EditingControlValueChanged = true;
            grid.NotifyCurrentCellDirty(true);
            grid.EndEdit();
            Assert.Equal(3, grid[0, 1].Value);

            // Cancel goes back to the item the cell had, not to the first one with its text.
            grid.BeginEdit(selectAll: true);
            comboBox.SelectedIndex = 1;
            grid.CancelEdit();
            Assert.Equal(3, grid[0, 1].Value);
            Assert.True(grid.IsCurrentCellInEditMode);
            Assert.Equal(2, comboBox.SelectedIndex);
            Assert.False(grid.IsCurrentCellDirty);
        }
    }

    [Fact]
    public void ComboBoxColumn_EditsWithComboBox()
    {
        (Form form, DataGridView grid) = Create(g =>
        {
            DataGridViewComboBoxColumn combo = new() { Name = "Fruit", HeaderText = "Fruit", Width = 150 };
            combo.Items.AddRange("Apple", "Banana", "Cherry");
            g.Columns.Add(combo);
            g.Rows.Add("Banana");
            g.Rows.Add("Cherry");
        });
        using (form)
        {
            Press(form, Keys.F2);
            ComboBox box = Assert.IsType<DataGridViewComboBoxEditingControl>(grid.EditingControl);
            Assert.Equal("Banana", box.Text);
            Press(form, Keys.Alt | Keys.Down);
            Assert.True(box.DroppedDown);
            Press(form, Keys.Down);
            Press(form, Keys.Enter);
            Assert.False(box.DroppedDown);
            grid.EndEdit();
            Assert.Equal("Cherry", grid.Rows[0].Cells[0].Value);
            Snapshot(form, "dgv-combo");
        }
    }

    [Fact]
    public void ButtonAndLinkColumns_RaiseCellContentClick()
    {
        List<Point> clicks = [];
        (Form form, DataGridView grid) = Create(g =>
        {
            g.Columns.Add(new DataGridViewButtonColumn { Name = "B", HeaderText = "Button", Text = "Go", UseColumnTextForButtonValue = true });
            g.Columns.Add(new DataGridViewLinkColumn { Name = "L", HeaderText = "Link" });
            g.Rows.Add(null, "https://example.org");
            g.CellContentClick += (s, e) => clicks.Add(new Point(e.ColumnIndex, e.RowIndex));
        });
        using (form)
        {
            ClickCell(form, grid, 0, 0);
            Rectangle link = grid.GetCellDisplayRectangle(1, 0, false);
            Rectangle content = grid.Rows[0].Cells[1].ContentBounds;
            Point p = new(link.X + content.X + 3, link.Y + content.Y + content.Height / 2);
            W(form).Click(p.X, p.Y);
            Assert.Equal([new Point(0, 0), new Point(1, 0)], clicks);
            Assert.Equal(PlatformCursorShape.Hand, W(form).Cursor);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Complex scenarios
    // ---------------------------------------------------------------------------------------------------------

    private static readonly string[] s_fruits = ["Apple", "Banana", "Cherry", "Grape", "Lemon", "Mango", "Orange", "Pear"];

    private static DataTable CreateTable(int rows)
    {
        DataTable table = new("Orders");
        table.Columns.Add("Name", typeof(string));
        table.Columns.Add("Qty", typeof(int));
        table.Columns.Add("Price", typeof(decimal));
        table.Columns.Add("Date", typeof(DateTime));
        table.Columns.Add("Paid", typeof(bool));
        table.Columns.Add("Icon", typeof(Bitmap));
        table.Columns.Add("Site", typeof(string));
        table.Columns.Add("Fruit", typeof(string));

        Bitmap[] icons = new Bitmap[4];
        Color[] colors = [Color.Crimson, Color.SeaGreen, Color.RoyalBlue, Color.Goldenrod];
        for (int i = 0; i < icons.Length; i++)
        {
            icons[i] = new Bitmap(12, 12);
            using Graphics g = Graphics.FromImage(icons[i]);
            g.Clear(Color.Transparent);
            using SolidBrush brush = new(colors[i]);
            g.FillEllipse(brush, 1, 1, 10, 10);
        }

        DateTime start = new(2024, 1, 1);
        table.BeginLoadData();
        for (int i = 0; i < rows; i++)
        {
            table.Rows.Add(
                $"Customer {i:D5}",
                (i * 7919) % 1000,
                (decimal)((i * 104729) % 100000) / 100m,
                start.AddDays(i % 900),
                i % 3 == 0,
                icons[i % 4],
                $"www.site{i % 50}.example",
                s_fruits[i % s_fruits.Length]);
        }

        table.EndLoadData();
        return table;
    }

    private static void ConfigureBound(DataGridView g, DataTable table)
    {
        g.AutoGenerateColumns = false;
        g.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", DataPropertyName = "Name", HeaderText = "Name", Width = 110, Frozen = true });
        g.Columns.Add(new DataGridViewTextBoxColumn { Name = "Qty", DataPropertyName = "Qty", HeaderText = "Qty", Width = 50 });
        g.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Price",
            DataPropertyName = "Price",
            HeaderText = "Price",
            Width = 80,
            DefaultCellStyle = { Format = "N2", Alignment = DataGridViewContentAlignment.MiddleRight },
        });
        g.Columns.Add(new DataGridViewTextBoxColumn { Name = "Date", DataPropertyName = "Date", HeaderText = "Date", Width = 85, DefaultCellStyle = { Format = "yyyy-MM-dd" } });
        g.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Paid", DataPropertyName = "Paid", HeaderText = "Paid", Width = 45 });
        g.Columns.Add(new DataGridViewImageColumn { Name = "Icon", DataPropertyName = "Icon", HeaderText = "Icon", Width = 40 });
        g.Columns.Add(new DataGridViewLinkColumn { Name = "Site", DataPropertyName = "Site", HeaderText = "Site", Width = 130 });
        DataGridViewComboBoxColumn fruit = new() { Name = "Fruit", DataPropertyName = "Fruit", HeaderText = "Fruit", Width = 90 };
        fruit.Items.AddRange(s_fruits);
        g.Columns.Add(fruit);
        g.DataSource = table;
    }

    [Fact]
    public void Complex_DataTable10k_SortScrollSelectCopyEditAddDelete()
    {
        Stopwatch sw = Stopwatch.StartNew();
        DataTable table = CreateTable(10_000);
        long createTable = sw.ElapsedMilliseconds;

        sw.Restart();
        (Form form, DataGridView grid) = Create(g => ConfigureBound(g, table), new Size(640, 360));
        long bindAndShow = sw.ElapsedMilliseconds;
        using (form)
        {
            Assert.Equal(10_001, grid.Rows.Count);
            Assert.Equal("Customer 00000", grid.Rows[0].Cells[0].FormattedValue);
            Assert.Equal(string.Format(CultureInfo.CurrentCulture, "{0:N2}", table.Rows[1]["Price"]), grid.Rows[1].Cells["Price"].FormattedValue);
            Assert.Equal("2024-01-02", grid.Rows[1].Cells["Date"].FormattedValue);
            Assert.True(grid.Columns["Name"]!.Frozen);
            Snapshot(form, "dgv-complex-initial");

            // Sort by a header click (Qty ascending, then descending), with the sort glyph.
            sw.Restart();
            ClickCell(form, grid, grid.Columns["Qty"]!.Index, -1);
            long sortClick = sw.ElapsedMilliseconds;
            Assert.Equal(grid.Columns["Qty"], grid.SortedColumn);
            Assert.Equal(SortOrder.Ascending, grid.SortOrder);
            Assert.Equal(SortOrder.Ascending, grid.Columns["Qty"]!.HeaderCell.SortGlyphDirection);
            Assert.Equal(0, grid.Rows[0].Cells["Qty"].Value);
            Assert.True((int)grid.Rows[100].Cells["Qty"].Value! <= (int)grid.Rows[101].Cells["Qty"].Value!);
            ClickCell(form, grid, grid.Columns["Qty"]!.Index, -1);
            Assert.Equal(SortOrder.Descending, grid.SortOrder);
            Assert.Equal(999, grid.Rows[0].Cells["Qty"].Value);
            Snapshot(form, "dgv-complex-sorted");

            // Horizontal scrolling keeps the frozen first column.
            grid.HorizontalScrollingOffset = 200;
            DoEvents();
            Assert.True(grid.Columns["Name"]!.Displayed);
            Assert.False(grid.Columns["Qty"]!.Displayed);
            grid.HorizontalScrollingOffset = 0;

            // Scroll to the end (Ctrl+End), the last row and the new row are displayed.
            sw.Restart();
            Press(form, Keys.Control | Keys.End);
            DoEvents();
            long scrollEnd = sw.ElapsedMilliseconds;
            Assert.Equal(10_000, grid.CurrentCellAddress.Y);
            Assert.True(grid.Rows[9_999].Displayed);
            Assert.True(grid.FirstDisplayedScrollingRowIndex > 9_980);
            Snapshot(form, "dgv-complex-end");

            // Select a range (click, Shift+click) and copy it.
            Press(form, Keys.Control | Keys.Home);
            ClickCell(form, grid, 0, 2);
            ClickCell(form, grid, 3, 4, Keys.Shift);
            Assert.Equal(12, grid.SelectedCells.Count);
            Press(form, Keys.Control | Keys.C);
            string[] lines = Clipboard.GetText().Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(3, lines.Length);
            for (int i = 0; i < 3; i++)
            {
                DataGridViewRow row = grid.Rows[2 + i];
                Assert.Equal(
                    string.Join("\t", Enumerable.Range(0, 4).Select(c => (string)row.Cells[c].FormattedValue!)),
                    lines[i]);
            }

            // Edit a cell: begin edit (F2), type, commit with Enter; CellValidating can cancel.
            grid.CellValidating += (s, e) =>
            {
                if (e.ColumnIndex == grid.Columns["Qty"]!.Index && !grid.Rows[e.RowIndex].IsNewRow && !int.TryParse(e.FormattedValue as string, out _))
                {
                    grid.Rows[e.RowIndex].ErrorText = "Qty must be a number";
                    e.Cancel = true;
                }
            };
            grid.CellEndEdit += (s, e) => grid.Rows[e.RowIndex].ErrorText = string.Empty;

            grid.HorizontalScrollingOffset = 0; // Ctrl+End scrolled to the last column
            DoEvents();
            ClickCell(form, grid, grid.Columns["Qty"]!.Index, 2);
            DataRowView view = (DataRowView)grid.Rows[2].DataBoundItem!;
            Press(form, Keys.F2);
            Assert.True(grid.IsCurrentCellInEditMode);
            grid.EditingControl!.Text = string.Empty;
            W(form).Type("abc");
            Press(form, Keys.Enter);
            Assert.True(grid.IsCurrentCellInEditMode); // validation cancelled
            Assert.Equal("Qty must be a number", grid.Rows[2].ErrorText);
            Snapshot(form, "dgv-complex-validation");

            grid.EditingControl!.Text = string.Empty;
            W(form).Type("1234");
            Press(form, Keys.Enter);
            Assert.False(grid.IsCurrentCellInEditMode);
            Assert.Equal(1234, view["Qty"]);
            Assert.Equal(string.Empty, grid.Rows[2].ErrorText);

            // Add a row through the new row.
            int count = table.Rows.Count;
            grid.Sort(grid.Columns["Name"]!, ListSortDirection.Ascending);
            Press(form, Keys.Control | Keys.End);
            Press(form, Keys.Control | Keys.Home);
            Press(form, Keys.Control | Keys.End);
            Press(form, Keys.Home);
            Assert.True(grid.CurrentRow!.IsNewRow);
            W(form).Type("Zed");
            Assert.True(grid.IsCurrentCellInEditMode);
            Press(form, Keys.Tab);
            W(form).Type("5");
            Press(form, Keys.Enter);
            Assert.Equal(count + 1, table.Rows.Count);
            Assert.Equal("Zed", table.Rows[count]["Name"]);
            Assert.Equal(5, table.Rows[count]["Qty"]);

            // Delete the row with Del (row header click selects the row).
            int deleteIndex = grid.Rows.Cast<DataGridViewRow>().First(r => (string?)r.Cells[0].Value == "Customer 00007").Index;
            grid.FirstDisplayedScrollingRowIndex = deleteIndex;
            DoEvents();
            ClickCell(form, grid, -1, deleteIndex);
            Assert.Single(grid.SelectedRows);
            Press(form, Keys.Delete);
            Assert.Equal(count, table.Rows.Count);
            Assert.DoesNotContain(table.Rows.Cast<DataRow>(), r => (string)r["Name"] == "Customer 00007");

            // Paint time of a full repaint.
            sw.Restart();
            const int Repaints = 20;
            for (int i = 0; i < Repaints; i++)
            {
                grid.Invalidate();
                DoEvents();
            }

            long paint = sw.ElapsedMilliseconds / Repaints;
            _output.WriteLine($"DataTable 10k x 8: create table {createTable} ms, bind+show {bindAndShow} ms, header sort click {sortClick} ms, Ctrl+End {scrollEnd} ms, full repaint {paint} ms");
            Assert.True(paint < 500, $"repaint took {paint} ms");
        }
    }

    [Fact]
    public void Complex_VirtualMode_OneMillionRows_PaintsVisibleCellsOnly()
    {
        int needed = 0;
        HashSet<int> rowsTouched = [];
        HashSet<(int, int)> cellsTouched = [];
        (Form form, DataGridView grid) = Create(g =>
        {
            g.VirtualMode = true;
            g.AllowUserToAddRows = false;
            g.Columns.Add("A", "A");
            g.Columns.Add("B", "B");
            g.Columns.Add("C", "C");
            g.CellValueNeeded += (s, e) =>
            {
                needed++;
                rowsTouched.Add(e.RowIndex);
                cellsTouched.Add((e.RowIndex, e.ColumnIndex));
                e.Value = $"R{e.RowIndex}C{e.ColumnIndex}";
            };
        });
        using (form)
        {
            Stopwatch sw = Stopwatch.StartNew();
            grid.RowCount = 1_000_000;
            DoEvents();
            long setRowCount = sw.ElapsedMilliseconds;
            Assert.Equal(1_000_000, grid.RowCount);

            needed = 0;
            rowsTouched.Clear();
            cellsTouched.Clear();
            sw.Restart();
            grid.Invalidate();
            DoEvents();
            long paint = sw.ElapsedMilliseconds;
            int displayed = grid.DisplayedRowCount(includePartialRow: true);
            int paintedRows = rowsTouched.Count;
            int paintedValues = needed;
            Assert.InRange(rowsTouched.Count, 1, displayed + 1);
            // Distinct cells: another timer may repaint the grid once more inside the measured window.
            Assert.True(cellsTouched.Count <= (displayed + 1) * 3, $"{cellsTouched.Count} cells ({needed} requests) for {displayed} rows");

            // Scroll with the wheel near the top.
            sw.Restart();
            for (int i = 0; i < 20; i++)
            {
                W(form).Wheel(100, 100, -120);
                DoEvents();
            }

            long wheelTop = sw.ElapsedMilliseconds;
            Assert.Equal(60, grid.FirstDisplayedScrollingRowIndex);

            // Jump to the middle and to the end.
            sw.Restart();
            grid.FirstDisplayedScrollingRowIndex = 500_000;
            DoEvents();
            Press(form, Keys.Control | Keys.End);
            DoEvents();
            long jump = sw.ElapsedMilliseconds;
            Assert.Equal(999_999, grid.CurrentCellAddress.Y);
            Assert.Contains(999_999, rowsTouched);
            Assert.DoesNotContain(250_000, rowsTouched);

            // Scroll with the wheel near the end.
            needed = 0;
            sw.Restart();
            for (int i = 0; i < 20; i++)
            {
                W(form).Wheel(100, 100, 120);
                DoEvents();
            }

            long wheel = sw.ElapsedMilliseconds;
            Assert.True(grid.FirstDisplayedScrollingRowIndex < 999_990);
            Snapshot(form, "dgv-virtual");
            _output.WriteLine($"Virtual 1M rows: RowCount {setRowCount} ms, repaint {paint} ms ({paintedRows} rows / {paintedValues} values needed for {displayed} displayed rows), jump+Ctrl+End {jump} ms, 20 wheel scrolls at the top {wheelTop} ms, at the end {wheel} ms ({needed} values)");
            Assert.True(paint < 300, $"paint took {paint} ms");
        }
    }

    [Fact]
    public void Complex_ColumnResize_ByMouseDrag()
    {
        (Form form, DataGridView grid) = Create(g => CreateUnbound(g, 5));
        using (form)
        {
            int width = grid.Columns[0].Width;
            Rectangle header = grid.GetCellDisplayRectangle(0, -1, false);
            int x = header.Right - 1;
            int y = header.Top + header.Height / 2;
            W(form).MouseMove(x - 20, y);
            W(form).MouseMove(x, y);
            DoEvents();
            Assert.Equal(PlatformCursorShape.SizeWE, W(form).Cursor);

            W(form).MouseDown(x, y);
            W(form).MouseMove(x + 20, y);
            W(form).MouseMove(x + 40, y);
            W(form).MouseUp(x + 40, y);
            DoEvents();
            Assert.Equal(width + 40, grid.Columns[0].Width);

            // Double-click on the divider auto-sizes the column to its content.
            header = grid.GetCellDisplayRectangle(0, -1, false);
            W(form).MouseMove(header.Right - 1, y);
            W(form).DoubleClick(header.Right - 1, y);
            DoEvents();
            int auto = grid.Columns[0].Width;
            Assert.InRange(auto, 30, width + 39);
            Assert.Equal(grid.Columns[0].GetPreferredWidth(DataGridViewAutoSizeColumnMode.AllCells, fixedHeight: true), auto);

            // Row resize by dragging the row header divider.
            int height = grid.Rows[0].Height;
            Rectangle rowHeader = grid.GetCellDisplayRectangle(-1, 0, false);
            W(form).MouseMove(rowHeader.X + 10, rowHeader.Bottom - 1);
            Assert.Equal(PlatformCursorShape.SizeNS, W(form).Cursor);
            W(form).MouseDown(rowHeader.X + 10, rowHeader.Bottom - 1);
            W(form).MouseMove(rowHeader.X + 10, rowHeader.Bottom + 15);
            W(form).MouseUp(rowHeader.X + 10, rowHeader.Bottom + 15);
            Assert.Equal(height + 16, grid.Rows[0].Height);
            Snapshot(form, "dgv-resized");
        }
    }

    [Fact]
    public void ColumnReorder_ByMouseDrag()
    {
        (Form form, DataGridView grid) = Create(g => { CreateUnbound(g, 5); g.AllowUserToOrderColumns = true; });
        using (form)
        {
            Point from = CellCenter(grid, 0, -1);
            Point to = CellCenter(grid, 2, -1);
            W(form).MouseDown(from.X, from.Y);
            W(form).MouseMove(from.X + 10, from.Y);
            W(form).MouseMove(to.X + 30, to.Y);
            W(form).MouseUp(to.X + 30, to.Y);
            DoEvents();
            Assert.Equal(2, grid.Columns["Name"]!.DisplayIndex);
            Assert.Equal(0, grid.Columns["Value"]!.DisplayIndex);
        }
    }

    [Fact]
    public void AutoSizeModes_ColumnsAndRows()
    {
        (Form form, DataGridView grid) = Create(g =>
        {
            CreateUnbound(g, 5);
            g.Rows[2].Cells[0].Value = "A much longer value\nwith two lines";
            g.Columns[0].DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.AllCells;
            g.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        });
        using (form)
        {
            Assert.True(grid.Columns[0].Width > 100, $"width {grid.Columns[0].Width}");
            Assert.True(grid.Rows[2].Height > grid.Rows[1].Height + 10, $"{grid.Rows[2].Height} vs {grid.Rows[1].Height}");

            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            DoEvents();
            int total = grid.Columns.Cast<DataGridViewColumn>().Sum(c => c.Width) + grid.RowHeadersWidth;
            int client = grid.ClientSize.Width - (grid.Controls.OfType<VScrollBar>().Single().Visible ? SystemInformation.VerticalScrollBarWidth : 0);
            Assert.InRange(total, client - 4, client);
            Snapshot(form, "dgv-autosize");
        }
    }

    [Fact]
    public void BindingList_And_List_DataSources()
    {
        BindingList<Person> people = [new("Ann", 31), new("Bob", 42)];
        (Form form, DataGridView grid) = Create(g => g.DataSource = people);
        using (form)
        {
            Assert.Equal(2, grid.ColumnCount);
            Assert.Equal("Ann", grid.Rows[0].Cells["Name"].Value);
            people.Add(new Person("Cid", 7));
            Assert.Equal(4, grid.Rows.Count); // 3 + new row
            people[0].Age = 32;
            people.ResetItem(0);
            Assert.Equal(32, grid.Rows[0].Cells["Age"].Value);

            BindingSource source = new() { DataSource = new List<Person> { new("X", 1) } };
            grid.DataSource = source;
            Assert.Equal("X", grid.Rows[0].Cells[0].Value);
        }
    }

    public class Person(string name, int age)
    {
        public string Name { get; set; } = name;

        public int Age { get; set; } = age;

        public Person() : this(string.Empty, 0)
        {
        }
    }

    [Fact]
    public void FrozenRowsAndColumns_StayWhenScrolling()
    {
        (Form form, DataGridView grid) = Create(g =>
        {
            CreateUnbound(g, 100);
            g.Columns[0].Width = 300;
            g.Columns[1].Width = 300;
            g.Rows[0].Frozen = true;
            g.Columns[0].Frozen = true;
        });
        using (form)
        {
            Rectangle before = grid.GetCellDisplayRectangle(0, 0, false);
            grid.FirstDisplayedScrollingRowIndex = 50;
            grid.HorizontalScrollingOffset = 250;
            DoEvents();
            Assert.True(grid.Rows[0].Displayed);
            Assert.True(grid.Columns[0].Displayed);
            Assert.False(grid.Rows[1].Displayed);
            Assert.Equal(before, grid.GetCellDisplayRectangle(0, 0, false));
            Assert.Equal(50, grid.FirstDisplayedScrollingRowIndex);
            Snapshot(form, "dgv-frozen");
        }
    }

    [Fact]
    public void ContextMenuStrip_DoesNotKeepRemovedRowsAndCells()
    {
        using ContextMenuStrip menu = new();
        (Form form, DataGridView grid) = Create(g => CreateUnbound(g, 5));
        using (form)
        {
            List<WeakReference> removed = AddMenusAndRemove();
            for (int i = 0; i < 3; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            Assert.DoesNotContain(removed, reference => reference.IsAlive);
        }

        // Not inlined: the rows must not stay in a register or a local of the test.
        [Runtime.CompilerServices.MethodImpl(Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        List<WeakReference> AddMenusAndRemove()
        {
            List<WeakReference> references = [];
            foreach (DataGridViewRow row in grid.Rows)
            {
                if (!row.IsNewRow)
                {
                    row.ContextMenuStrip = menu;
                    row.Cells[0].ContextMenuStrip = menu;
                    references.Add(new WeakReference(row));
                    references.Add(new WeakReference(row.Cells[0]));
                }
            }

            grid.Rows.RemoveAt(0);
            grid.Rows.Clear();
            DoEvents();
            return references;
        }
    }

    [Fact]
    public void ContextMenuStrip_Disposed_LeavesRowsAndCells()
    {
        ContextMenuStrip menu = new();
        (Form form, DataGridView grid) = Create(g => CreateUnbound(g, 3));
        using (form)
        {
            DataGridViewRow inGrid = grid.Rows[0];
            inGrid.ContextMenuStrip = menu;
            inGrid.Cells[0].ContextMenuStrip = menu;
            DataGridViewRow removed = grid.Rows[1];
            removed.ContextMenuStrip = menu;
            removed.Cells[0].ContextMenuStrip = menu;
            grid.Rows.Remove(removed);
            Assert.Same(menu, removed.ContextMenuStrip);
            Assert.Same(menu, removed.Cells[0].ContextMenuStrip);

            int changes = 0;
            grid.RowContextMenuStripChanged += (_, _) => changes++;
            grid.CellContextMenuStripChanged += (_, _) => changes++;
            menu.Dispose();
            Assert.Equal(2, changes);
            Assert.Null(inGrid.ContextMenuStrip);
            Assert.Null(inGrid.Cells[0].ContextMenuStrip);

            // Outside the grid too, and when the row comes back.
            Assert.Null(removed.ContextMenuStrip);
            Assert.Null(removed.Cells[0].ContextMenuStrip);
            grid.Rows.Add(removed);
            Assert.Null(removed.ContextMenuStrip);

            // A menu set outside the grid is followed once the row is in it.
            ContextMenuStrip second = new();
            DataGridViewRow added = new() { ContextMenuStrip = second };
            int index = grid.Rows.Add(added);
            Assert.Same(second, grid.Rows[index].ContextMenuStrip);
            second.Dispose();
            Assert.Null(grid.Rows[index].ContextMenuStrip);
        }
    }

    [Fact]
    public void RightClick_ShowsTheCellContextMenu()
    {
        ContextMenuStrip gridMenu = new();
        gridMenu.Items.Add("Grid");
        ContextMenuStrip cellMenu = new();
        cellMenu.Items.Add("Cell");
        (Form form, DataGridView grid) = Create(g =>
        {
            CreateUnbound(g, 5);
            g.ContextMenuStrip = gridMenu;
            g.Columns[1].ContextMenuStrip = cellMenu;
        });
        using (form)
        {
            Point p = CellCenter(grid, 1, 2);
            W(form).Click(p.X, p.Y, MouseButtons.Right);
            DoEvents();
            Assert.False(gridMenu.Visible);
            Assert.True(cellMenu.Visible);
            cellMenu.Close();
            gridMenu.Close();
        }
    }

    [Fact]
    public void DarkColorMode_AppliesDarkStyles()
    {
#pragma warning disable WFO5001
        Application.SetColorMode(SystemColorMode.Dark);
        try
        {
            (Form form, DataGridView grid) = Create(g => CreateUnbound(g));
            using (form)
            {
                Assert.False(grid.EnableHeadersVisualStyles);
                Bitmap surface = Snapshot(form, "dgv-colormode-dark");
                Rectangle cell = grid.GetCellDisplayRectangle(1, 3, false);
                Color back = surface.GetPixel(cell.X + 3, cell.Y + 3);
                Assert.True(back.GetBrightness() < 0.3f, $"cell back {back}");
            }
        }
        finally
        {
            Application.SetColorMode(SystemColorMode.Classic);
        }
#pragma warning restore WFO5001
    }

    // ---------------------------------------------------------------------------------------------------------
    // Themes
    // ---------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("windows11-light")]
    [InlineData("windows11-dark")]
    [InlineData("classic")]
    [InlineData("bootstrap-light")]
    public void Themes_Snapshot(string theme)
    {
        Application.SetTheme(theme);
        try
        {
            DataTable table = CreateTable(200);
            (Form form, DataGridView grid) = Create(g => ConfigureBound(g, table), new Size(640, 260));
            using (form)
            {
                grid.Sort(grid.Columns["Price"]!, ListSortDirection.Descending);
                grid.Rows[1].Cells["Qty"].ErrorText = "Check this";
                grid.Rows[5].ErrorText = "Row error";
                grid.Rows[4].Cells["Name"].Selected = false;
                ClickCell(form, grid, 1, 2);
                ClickCell(form, grid, 2, 3, Keys.Shift);
                Point hot = CellCenter(grid, grid.Columns["Date"]!.Index, -1);
                W(form).MouseMove(hot.X, hot.Y);
                Bitmap surface = Snapshot(form, $"dgv-theme-{theme}");

                // The cells use the theme's window color.
                Rectangle cell = grid.GetCellDisplayRectangle(1, 6, false);
                Color back = surface.GetPixel(cell.X + 3, cell.Y + 3);
                Color window = NTTheme.Get(KnownColor.Window);
                Assert.Equal(window.ToArgb(), back.ToArgb());
            }
        }
        finally
        {
            Application.ResetTheme();
        }
    }

    [Theory]
    [InlineData("react-light")]
    [InlineData("react-dark")]
    public void ScrollBarCorner_TakesTheThemeControlColor(string theme)
    {
        // The square between the two scroll bars was filled with SystemBrushes.Control: the system's control color
        // (#ECE9D8 in the light set) under any theme.
        Application.SetTheme(theme);
        try
        {
            (Form form, DataGridView grid) = Create(g =>
            {
                CreateUnbound(g, 40);
                foreach (DataGridViewColumn column in g.Columns)
                {
                    column.Width = 220;
                }
            }, new Size(360, 200));
            using (form)
            {
                // both scroll bars: more rows and wider columns than the grid shows.
                Assert.True(grid.DisplayedRowCount(false) < grid.RowCount);
                Assert.True(grid.DisplayedColumnCount(false) < grid.ColumnCount);
                Bitmap surface = Snapshot(form, $"dgv-scroll-corner-{theme}");
                Point origin = form.PointToClient(grid.PointToScreen(Point.Empty));
                Rectangle client = grid.ClientRectangle;
                Point corner = new(origin.X + client.Right - 4, origin.Y + client.Bottom - 4);
                Assert.Equal(NTTheme.Get(KnownColor.Control).ToArgb(), surface.GetPixel(corner.X, corner.Y).ToArgb());
            }
        }
        finally
        {
            Application.ResetTheme();
        }
    }

    [Fact]
    public void FrozenBoundGrid_CreatedWithoutRoom_ThenLaidOut()
    {
        // A grid in the page of a tab control whose tabs take the whole width (Left alignment, 120 px tabs, 200 px
        // user control of the default size): the grid's handle is created and its data bound while its data area has no width, so no column is
        // displayed although the first one is frozen (a debug assertion of DataGridView failed: debug builds of an
        // application ended). Once the tab control is laid out at its size, the grid shows its rows.
        using Form form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(20, 20), ClientSize = new Size(640, 360) };
        form.Show();
        DoEvents();
        DataGridView grid = new() { Dock = DockStyle.Fill };
        ConfigureBound(grid, new DataTable());
        grid.DataSource = new BindingSource { DataSource = CreateTable(50) };
        TabControl tabs = new() { Dock = DockStyle.Fill, Alignment = TabAlignment.Left, Multiline = true, SizeMode = TabSizeMode.Fixed, ItemSize = new Size(28, 120) };
        TabPage page = new("Grid");
        page.Controls.Add(grid);
        tabs.TabPages.Add(page);
        UserControl host = new() { Dock = DockStyle.Fill, Padding = new Padding(6) };
        host.Controls.Add(tabs);
        form.Controls.Add(host);
        DoEvents();
        Assert.True(grid.IsHandleCreated);
        Assert.True(grid.Width > 300);
        Assert.Equal(51, grid.Rows.Count);
        Assert.Equal(0, grid.FirstDisplayedScrollingRowIndex);
        Assert.True(grid.Columns[0].Displayed);
        Assert.Equal(0, grid.CurrentCellAddress.X);
    }

    public sealed record FillRow(int Number, string Product, int Quantity, decimal Amount, DateTime Date);

    [Fact]
    public void FillColumns_AtTheirMinimumWidth_RemovedWhenTheDataSourceChanges()
    {
        // Fill columns squeezed to their minimum widths have used weights scaled to the available width; removing one
        // (the auto-generated columns of the old data source) left the used weights out of step with the fill weights
        // (a debug assertion of AdjustFillingColumns failed). The remaining columns share the width again.
        static List<FillRow> Rows(int seed) => [.. Enumerable.Range(0, 5).Select(i => new FillRow(seed * 10 + i, "Product " + i, i, i * 1.5m, new DateTime(2026, 1, 1).AddDays(i)))];
        BindingSource source = new() { DataSource = Rows(1) };
        (Form form, DataGridView grid) = Create(g =>
        {
            g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            g.RowHeadersVisible = false;
            g.DataSource = source;
        }, new Size(140, 200));
        using (form)
        {
            Assert.Equal(5, grid.Columns.Count);
            form.ClientSize = new Size(600, 200);
            DoEvents();
            form.ClientSize = new Size(140, 200);
            DoEvents();
            source.DataSource = Rows(2);
            DoEvents();
            form.ClientSize = new Size(600, 200);
            DoEvents();
            Assert.Equal(5, grid.Columns.Count);
            int sum = grid.Columns.Cast<DataGridViewColumn>().Sum(c => c.Width);
            Assert.InRange(sum, grid.DisplayRectangle.Width - 25, grid.DisplayRectangle.Width);
        }
    }

    [Fact]
    public void FillColumns_WithOneAtItsMinimumWidth_ShareTheWidthAfterARemoval()
    {
        (Form form, DataGridView grid) = Create(g =>
        {
            g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            g.RowHeadersVisible = false;
            g.Columns.Add("A", "A");
            g.Columns.Add("B", "B");
            g.Columns.Add("C", "C");
            g.Columns.Add("D", "D");
            g.Columns["B"]!.MinimumWidth = 250;
        }, new Size(400, 200));
        using (form)
        {
            // The minimum width of B squeezes the others: the used weights are scaled. Removing A (a debug assertion of
            // AdjustFillingColumns failed: the used weights still summed to the four columns) gives its width to the others.
            grid.Columns.RemoveAt(0);
            DoEvents();
            Assert.True(grid.Columns["B"]!.Width >= 250);
            int sum = grid.Columns.Cast<DataGridViewColumn>().Sum(c => c.Width);
            Assert.InRange(sum, grid.DisplayRectangle.Width - 4, grid.DisplayRectangle.Width);
            Assert.InRange(grid.Columns["C"]!.Width - grid.Columns["D"]!.Width, -1, 1);
        }
    }

    [Fact]
    public void Paint_DoesNotKeepItsGraphicsInTheCachedPaintArguments()
    {
        int cells = 0, rowsBefore = 0, rowsAfter = 0;
        (Form form, DataGridView grid) = Create(g =>
        {
            g.Columns.Add("A", "A");
            g.Columns.Add("B", "B");
            g.Rows.Add("1", "2");
            g.Rows.Add("3", "4");
            g.CellPainting += (_, e) => { Assert.NotNull(e.Graphics); cells++; };
            g.RowPrePaint += (_, e) => { Assert.NotNull(e.Graphics); rowsBefore++; };
            g.RowPostPaint += (_, e) => { Assert.NotNull(e.Graphics); rowsAfter++; };
        });
        using (form)
        {
            grid.Refresh();
            DoEvents();
            Assert.True(cells > 0 && rowsBefore > 0 && rowsAfter > 0);

            // The grid fills in one instance of each of these for every cell and row. Left with the Graphics of the
            // last paint, they kept the surface it drew on alive until the grid painted again: for a grid on a hidden
            // tab page, the window's previous surface after a resize.
            Assert.Null(grid.CellPaintingEventArgs.Graphics);
            Assert.Null(grid.RowPrePaintEventArgs.Graphics);
            Assert.Null(grid.RowPostPaintEventArgs.Graphics);
        }
    }

    [Fact]
    public void TopLeftHeaderCell_PlainHeaderCell_IsMeasuredWithTheColumnHeadersStyle()
    {
        using Form form = new();
        DataGridView grid = new()
        {
            RowHeadersWidthSizeMode = DataGridViewRowHeadersWidthSizeMode.AutoSizeToAllHeaders,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
            TopLeftHeaderCell = new DataGridViewHeaderCell(),
        };
        grid.Columns.Add("column", "Column");
        grid.ColumnHeadersDefaultCellStyle.BackColor = Color.Orange;
        form.Controls.Add(grid);

        // It threw ArgumentOutOfRangeException (rowIndex) when the handle was created.
        form.Show();
        DoEvents();

        DataGridViewCellStyle style = grid.TopLeftHeaderCell.GetInheritedStyle(null, -1, includeColors: true);
        Assert.Equal(Color.Orange, style.BackColor);
        Assert.Equal(grid.ColumnHeadersDefaultCellStyle.Font, style.Font);
        Assert.Throws<ArgumentOutOfRangeException>(() => new DataGridViewTextBoxCell { DataGridView = grid }.GetInheritedStyle(null, -1, true));
    }

    [Fact]
    public void TopLeftHeaderCell_PlainHeaderCell_StyleWithoutColors_KeepsTheColors()
    {
        DataGridViewHeaderCell cell = new();
        using DataGridView grid = new() { TopLeftHeaderCell = cell };
        cell.Style.ForeColor = Color.Blue;

        foreach (Color color in new[] { Color.Empty, Color.Red })
        {
            DataGridViewCellStyle style = new()
            {
                BackColor = color,
                ForeColor = color,
                SelectionBackColor = color,
                SelectionForeColor = color,
                SortGlyphColor = color,
            };
            Assert.Same(style, cell.GetInheritedStyle(style, -1, includeColors: false));
            Assert.Equal(color, style.BackColor);
            Assert.Equal(color, style.ForeColor);
            Assert.Equal(color, style.SelectionBackColor);
            Assert.Equal(color, style.SelectionForeColor);
            Assert.Equal(color, style.SortGlyphColor);
            Assert.Equal(grid.ColumnHeadersDefaultCellStyle.Font, style.Font);
        }
    }
}
