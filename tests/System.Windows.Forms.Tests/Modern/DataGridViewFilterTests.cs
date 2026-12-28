// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Forms.Automation;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;
using Xunit.Abstractions;

namespace System.Windows.Forms.Tests;

/// <summary>The filters of the DataGridView: menus, filter row, search (docs/MODERN.md, "DataGridView filters").</summary>
public class DataGridViewFilterTests : HeadlessTest
{
    private readonly ITestOutputHelper _output;

    public DataGridViewFilterTests(ITestOutputHelper output)
    {
        _output = output;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
    }

    public class Order
    {
        public int Id { get; set; }

        public string? City { get; set; }

        public decimal? Amount { get; set; }

        public DateTime Date { get; set; }

        public bool Paid { get; set; }
    }

    private static readonly string?[] s_cities = ["Berlin", "Genève", "Paris", null, "New York"];

    private static BindingList<Order> Orders(int count = 20) => new([.. Enumerable.Range(0, count).Select(i => new Order
    {
        Id = i, City = s_cities[i % 5], Amount = i % 4 == 3 ? null : i * 10.5m, Date = new DateTime(2026, 1 + (i % 12), 5, 13, 0, 0), Paid = i % 2 == 0,
    })]);

    private static (Form Form, DataGridView Grid) Create(object? source = null, Action<DataGridView>? configure = null, Size? size = null)
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new Point(20, 20), ClientSize = size ?? new Size(640, 400) };
        DataGridView grid = new() { Dock = DockStyle.Fill, AllowUserToAddRows = false };
        configure?.Invoke(grid);
        form.Controls.Add(grid);
        grid.DataSource = source;
        form.Show();
        grid.Focus();
        DoEvents();
        return (form, grid);
    }

    private static void Filter(DataGridView grid, string member, string condition) => grid.Filters.Set(member, condition);

    private static int[] Shown(DataGridView grid) => [.. grid.Rows.Cast<DataGridViewRow>().Where(r => r.Visible && !r.IsNewRow).Select(r => r.Index)];

    private static int[] Where(BindingList<Order> orders, Func<Order, bool> passes) => [.. orders.Index().Where(o => passes(o.Item)).Select(o => o.Index)];

    private static void Press(Control window, Keys keys, string? text = null)
    {
        WindowOf(window).KeyPress(keys, text);
        DoEvents();
    }

    private static void Click(Control topLevel, Control control, Point at)
    {
        Point point = topLevel.PointToClient(control.PointToScreen(at));
        WindowOf(topLevel).Click(point.X, point.Y);
        DoEvents();
    }

    private static Point Center(Rectangle r) => new(r.X + (r.Width / 2), r.Y + (r.Height / 2));

    private static void Wait(int milliseconds)
    {
        long end = Environment.TickCount64 + milliseconds;
        while (Environment.TickCount64 < end)
        {
            DoEvents();
            Thread.Sleep(5);
        }
    }

    private static Control Part(DataGridView grid, string name) => grid.NTFilterMenu!.Part(name)!;

    private static object? Invoke(DataGridView grid, string action, params (string Name, object? Value)[] arguments)
        => ((IAutomationActions)grid).Invoke(action, arguments.ToDictionary(a => a.Name, a => a.Value));

    // ---------------------------------------------------------------------------------------------------------
    // Conditions
    // ---------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("berl", "Berlin", true)]
    [InlineData("geneve", "Genève", true)]
    [InlineData("=paris", "Paris", true)]
    [InlineData("=par", "Paris", false)]
    [InlineData("<>paris", "Paris", false)]
    [InlineData("!ar", "Paris", false)]
    [InlineData("!ar", "Berlin", true)]
    [InlineData("p*", "Paris", true)]
    [InlineData("p*", "Berlin park", false)]
    [InlineData("*k", "New York", true)]
    [InlineData("n*k", "New York", true)]
    [InlineData("b..n", "Genève", true)]
    [InlineData("b..n", "Paris", false)]
    [InlineData("=", "", true)]
    [InlineData("=", "x", false)]
    [InlineData("<>", "x", true)]
    public void Conditions_Text(string condition, string value, bool passes)
        => Assert.Equal(passes, FilterCondition.Parse(condition, FilterKind.Text, CultureInfo.InvariantCulture).Matches(value, v => (string)v));

    [Theory]
    [InlineData(">10", 10.0, false)]
    [InlineData(">=10", 10.0, true)]
    [InlineData("10..20", 20.0, true)]
    [InlineData("10..20", 20.5, false)]
    [InlineData("10", 10.0, true)]
    [InlineData("10", 100.0, false)]
    [InlineData("<>10", 10.0, false)]
    public void Conditions_Numbers(string condition, double value, bool passes)
        => Assert.Equal(passes, FilterCondition.Parse(condition, FilterKind.Number, CultureInfo.InvariantCulture).Matches(value, v => $"{v}"));

    [Fact]
    public void Contains_IsTheSameForShortAndLongTexts()
    {
        CompareInfo compare = CultureInfo.InvariantCulture.CompareInfo;
        string padding = new('.', 80);
        foreach (string text in (string[])["", "Berlin", "berLIN park", "Genève", "[a]", "@`{", "aab", "Z z"])
        {
            foreach (string part in (string[])["berlin", "LIN P", "geneve", "{A}", "`", "ab", "zz", " z", "berlin park 2"])
            {
                bool expected = compare.IndexOf(text, part, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
                Assert.Equal((text, part, expected), (text, part, FilterValues.Contains(text, part, compare)));
                Assert.Equal((text, part, expected), (text, part, FilterValues.Contains(padding + text, part, compare)));
            }
        }
    }

    [Fact]
    public void ConditionsAndValuesCombine()
    {
        BindingList<Order> orders = Orders();
        (Form form, DataGridView grid) = Create(orders);
        using (form)
        {
            int changes = 0;
            grid.FilterChanged += (s, e) => changes++;
            Filter(grid, "Amount", ">50");
            Assert.Equal(Where(orders, o => o.Amount > 50), Shown(grid));
            grid.Filters.Set("City", "", ["Berlin", null!]);
            Assert.Equal(Where(orders, o => o.Amount > 50 && o.City is "Berlin" or null && o.Amount > 50), Shown(grid));
            Assert.Equal(2, changes);

            // The data source and its order stay as they were.
            Assert.Equal(20, grid.Rows.Count);
            Assert.Same(orders[15], grid.Rows[15].DataBoundItem);

            Filter(grid, "Date", "2026");
            Filter(grid, "City", "");
            Assert.Equal(Where(orders, o => o.Amount > 50), Shown(grid));
            grid.ClearFilters();
            Assert.Equal(20, Shown(grid).Length);
            Assert.Empty(grid.Filters);
        }
    }

    [Fact]
    public void Conditions_AreReadInTheLanguageOfTheGrid()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        BindingList<Order> orders = Orders();
        (Form form, DataGridView grid) = Create(orders);
        using (form)
        {
            Filter(grid, "Amount", "=10,5");
            Assert.Equal([1], Shown(grid));
            Filter(grid, "Amount", "");
            Filter(grid, "Date", "05.02.2026");
            Assert.Equal(Where(orders, o => o.Date.Month == 2), Shown(grid));
        }
    }

    [Fact]
    public void Search_FindsEachWordInAnyColumn()
    {
        BindingList<Order> orders = Orders();
        (Form form, DataGridView grid) = Create(orders);
        using (form)
        {
            grid.SearchText = "york 42";
            Assert.Equal([4], Shown(grid));
            grid.SearchText = "\"new york\"";
            Assert.Equal(Where(orders, o => o.City == "New York"), Shown(grid));
            grid.SearchText = "";
            Assert.Equal(20, Shown(grid).Length);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Rows and data
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void RowsHiddenByTheApplication_StayHidden()
    {
        BindingList<Order> orders = Orders();
        (Form form, DataGridView grid) = Create(orders);
        using (form)
        {
            grid.Rows[5].Visible = false;
            Filter(grid, "City", "berlin");
            Assert.Equal([0, 10, 15], Shown(grid));
            // Hidden while the filter hides it too.
            grid.Rows[6].Visible = false;
            grid.ClearFilters();
            Assert.Equal(Enumerable.Range(0, 20).Where(i => i is not (5 or 6)), Shown(grid));
        }
    }

    [Fact]
    public void ChangesOfTheList_AreFiltered()
    {
        BindingList<Order> orders = Orders();
        (Form form, DataGridView grid) = Create(orders);
        using (form)
        {
            Filter(grid, "City", "berlin");
            orders.Add(new Order { City = "Paris" });
            orders.Add(new Order { City = "Berlin" });
            Assert.Equal(Where(orders, o => o.City == "Berlin"), Shown(grid));
            orders.Insert(0, new Order { City = "Rome" });
            Assert.Equal(Where(orders, o => o.City == "Berlin"), Shown(grid));
            orders.RemoveAt(1);
            Assert.Equal(Where(orders, o => o.City == "Berlin"), Shown(grid));
            orders.ResetBindings();
            Assert.Equal(Where(orders, o => o.City == "Berlin"), Shown(grid));

            BindingList<Order> others = Orders(7);
            grid.DataSource = others;
            Assert.Equal([0, 5], Shown(grid));
        }
    }

    [Fact]
    public void MovedItems_TakeTheirFilterAlong()
    {
        ObservableCollection<Order> orders = [.. Orders(10)];
        (Form form, DataGridView grid) = Create(orders);
        using (form)
        {
            Filter(grid, "City", "berlin");
            orders.Move(0, 7);
            DoEvents();
            Assert.Equal(orders.Index().Where(o => o.Item.City == "Berlin").Select(o => o.Index), Shown(grid));
            orders.Move(9, 1);
            DoEvents();
            Assert.Equal(orders.Index().Where(o => o.Item.City == "Berlin").Select(o => o.Index), Shown(grid));
        }
    }

    [Fact]
    public void DataTable_IsFilteredWithItsOwnFilter()
    {
        DataTable table = new();
        table.Columns.Add("Name", typeof(string));
        table.Columns.Add("Size", typeof(int));
        for (int i = 0; i < 12; i++)
        {
            table.Rows.Add(i % 3 == 0 ? DBNull.Value : $"n{i % 3}", i);
        }

        table.DefaultView.RowFilter = "Size < 10";
        (Form form, DataGridView grid) = Create(table);
        using (form)
        {
            Filter(grid, "Name", "=");
            Assert.Equal([0, 3, 6, 9], Shown(grid));
            Assert.Equal("Size < 10", table.DefaultView.RowFilter);
            grid.Sort(grid.Columns["Size"]!, ListSortDirection.Descending);
            Assert.Equal([9, 6, 3, 0], Shown(grid).Select(r => (int)grid.Rows[r].Cells["Size"].Value!));
        }
    }

    [Fact]
    public void UnboundRows_FilterAndSort()
    {
        (Form form, DataGridView grid) = Create(null, g =>
        {
            g.AllowUserToAddRows = true;
            g.Columns.Add("Name", "Name");
            g.Columns.Add("Size", "Size");
            for (int i = 0; i < 10; i++)
            {
                g.Rows.Add($"n{i % 3}", 10 - i);
            }
        });
        using (form)
        {
            Filter(grid, "Name", "n1");
            Assert.Equal([1, 4, 7], Shown(grid));
            // The row for new rows is no data.
            Assert.True(grid.Rows[grid.NewRowIndex].Visible);
            grid.Sort(grid.Columns["Size"]!, ListSortDirection.Ascending);
            Assert.Equal([3, 6, 9], Shown(grid).Select(r => (int)grid.Rows[r].Cells["Size"].Value!));
            grid.Rows.Add("n2", 1);
            grid.Rows.Add("n1", 1);
            Assert.Equal([3, 6, 9, 1], Shown(grid).Select(r => (int)grid.Rows[r].Cells["Size"].Value!));
            Filter(grid, "Size", ">5");
            Assert.Equal([6, 9], Shown(grid).Select(r => (int)grid.Rows[r].Cells["Size"].Value!));
        }
    }

    [Fact]
    public void HiddenRows_AreVisibleOutsideOfTheirGrid()
    {
        (Form form, DataGridView grid) = Create(null, g =>
        {
            g.Columns.Add("Name", "Name");
            g.Rows.Add("a");
            g.Rows.Add("b");
            g.Rows.Add("c");
        });
        using (form)
        {
            grid.Rows[2].Visible = false;
            Filter(grid, "Name", "a");
            DataGridViewRow removed = grid.Rows[1];
            DataGridViewRow hidden = grid.Rows[2];
            Assert.False(removed.Visible);
            Assert.True(((DataGridViewRow)removed.Clone()).Visible);
            Assert.False(((DataGridViewRow)hidden.Clone()).Visible);
            grid.Rows.Remove(removed);
            Assert.True(removed.Visible);
            DataGridViewRow[] rows = [grid.Rows[0], grid.Rows[1]];
            grid.Rows.Clear();
            Assert.Equal([true, false], rows.Select(r => r.Visible));
        }
    }

    [Fact]
    public void Headers_AreMeasuredWithTheirButtons()
    {
        (Form form, DataGridView grid) = Create(Orders());
        using (form)
        {
            DataGridViewColumn city = grid.Columns["City"]!;
            Size before = city.HeaderCell.PreferredSize;
            int width = city.GetPreferredWidth(DataGridViewAutoSizeColumnMode.ColumnHeader, true);
            grid.AllowUserToFilterRows = true;
            Assert.Equal(before.Width + grid.NTFilterButtonWidth, city.HeaderCell.PreferredSize.Width);
            Assert.Equal(width + grid.NTFilterButtonWidth, city.GetPreferredWidth(DataGridViewAutoSizeColumnMode.ColumnHeader, true));
        }
    }

    [Fact]
    public void VirtualRows_AreFiltered()
    {
        (Form form, DataGridView grid) = Create(null, g =>
        {
            g.VirtualMode = true;
            g.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", ValueType = typeof(int) });
            g.CellValueNeeded += (s, e) => e.Value = e.RowIndex * 2;
            g.RowCount = 100;
        });
        using (form)
        {
            Filter(grid, "Name", "10..14");
            Assert.Equal([5, 6, 7], Shown(grid));
            grid.RowCount = 5;
            grid.RowCount = 100;
            Assert.Equal([5, 6, 7], Shown(grid));
        }
    }

    [Fact]
    public void ComboBoxColumn_FiltersTheTextsShown()
    {
        (Form form, DataGridView grid) = Create(null, g =>
        {
            g.AutoGenerateColumns = false;
            g.Columns.Add(new DataGridViewComboBoxColumn
            {
                Name = "Country", DataPropertyName = "Id", ValueMember = "Key", DisplayMember = "Value",
                DataSource = new List<KeyValuePair<int, string>> { new(0, "Italy"), new(1, "Spain"), new(2, "Ireland") },
            });
        });
        using (form)
        {
            grid.DataSource = Orders(3);
            Filter(grid, "Country", "i*");
            Assert.Equal([0, 2], Shown(grid));
            Assert.Equal(["Ireland", "Italy", "Spain"], grid.NTFilterValues(grid.Columns[0], new DataGridViewFilterReader(grid, grid.Columns[0])).Select(v => v.Text));
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("N2")]
    [InlineData("C0")]
    public void Texts_AreThoseOfTheCells(string format)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
        object[] values = [1234567, -5L, (byte)7, 1234.5678m, 0.1 + 0.2, 1e30, 1.5f, new DateTime(2026, 3, 4), new DateTime(2026, 3, 4, 5, 6, 7), new DateOnly(2026, 3, 4), TimeSpan.FromMinutes(90), DayOfWeek.Friday];
        foreach (object value in values)
        {
            if (format.Length > 0 && value is not (int or long or decimal or double))
            {
                continue;
            }

            (Form form, DataGridView grid) = Create(null, g =>
            {
                g.Columns.Add("Value", "Value");
                g.Columns[0].DefaultCellStyle.Format = format;
                g.Rows.Add(value);
            });
            using (form)
            {
                Assert.Equal(grid[0, 0].FormattedValue, new DataGridViewFilterReader(grid, grid.Columns[0]).Display(value, 0));
            }
        }
    }

    [Fact]
    public void Filtering_Handled_LeavesTheRowsToTheApplication()
    {
        (Form form, DataGridView grid) = Create(Orders());
        using (form)
        {
            grid.Filtering += (s, e) => e.Handled = true;
            Filter(grid, "City", "berlin");
            Assert.Equal(20, Shown(grid).Length);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Current cell, selection and edits
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void CurrentRow_GoesToTheNextOneShown()
    {
        BindingList<Order> orders = Orders();
        (Form form, DataGridView grid) = Create(orders);
        using (form)
        {
            CurrencyManager manager = (CurrencyManager)grid.BindingContext![orders];
            grid.CurrentCell = grid[1, 7];
            Filter(grid, "City", "berlin");
            Assert.Equal(new Point(1, 10), grid.CurrentCellAddress);
            Assert.Equal(10, manager.Position);

            // A position that the filter hides does not show the row again.
            manager.Position = 3;
            Assert.Equal(new Point(-1, -1), grid.CurrentCellAddress);
            Assert.Equal([0, 5, 10, 15], Shown(grid));
            Assert.Equal(3, manager.Position);
            grid.ClearFilters();
            Assert.Equal(3, grid.CurrentCellAddress.Y);

            Filter(grid, "City", "nowhere");
            Assert.Empty(Shown(grid));
            Assert.Null(grid.CurrentCell);
            grid.ClearFilters();
            Assert.Equal(20, Shown(grid).Length);
            Assert.NotNull(grid.CurrentCell);
        }
    }

    [Theory]
    [InlineData(DataGridViewSelectionMode.FullRowSelect)]
    [InlineData(DataGridViewSelectionMode.RowHeaderSelect)]
    public void SelectAllAndDelete_LeaveTheHiddenRows(DataGridViewSelectionMode mode)
    {
        BindingList<Order> orders = Orders();
        (Form form, DataGridView grid) = Create(orders, g => g.SelectionMode = mode);
        using (form)
        {
            Filter(grid, "City", "berlin");
            Press(form, Keys.Control | Keys.A);
            Assert.Equal(4, grid.SelectedRows.Count);
            Press(form, Keys.Delete);
            Assert.Equal(16, orders.Count);
            Assert.DoesNotContain(orders, o => o.City == "Berlin");

            // Selected before it was hidden.
            grid.ClearFilters();
            grid.ClearSelection();
            grid.Rows[0].Selected = grid.Rows[1].Selected = true;
            Filter(grid, "City", "paris");
            Assert.DoesNotContain(grid.SelectedRows.Cast<DataGridViewRow>(), r => !r.Visible);
        }
    }

    [Fact]
    public void EditedRow_StaysUntilTheFiltersChange()
    {
        BindingList<Order> orders = Orders();
        (Form form, DataGridView grid) = Create(orders);
        using (form)
        {
            Filter(grid, "City", "berlin");
            grid.CurrentCell = grid["City", 5];
            grid.BeginEdit(true);
            grid.EditingControl!.Text = "Rome";
            Press(form, Keys.Enter);
            Assert.Equal("Rome", orders[5].City);
            Assert.Contains(5, Shown(grid));
            grid.ApplyFilters();
            Assert.DoesNotContain(5, Shown(grid));

            // A filter commits the edit first.
            grid.CurrentCell = grid["City", 10];
            grid.BeginEdit(true);
            grid.EditingControl!.Text = "Oslo";
            Filter(grid, "City", "o*");
            Assert.Equal("Oslo", orders[10].City);
            Assert.Equal([10], Shown(grid));
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Filter menu
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Menu_ChoosesValuesWithTheMouse()
    {
        BindingList<Order> orders = Orders();
        (Form form, DataGridView grid) = Create(orders, g => g.AllowUserToFilterRows = true);
        using (form)
        {
            DataGridViewColumn city = grid.Columns["City"]!;
            Click(form, grid, Center(grid.NTFilterButtonBounds(city)));
            DataGridViewFilterMenu menu = grid.NTFilterMenu!;
            Assert.NotNull(menu);
            // The button does not sort.
            Assert.Null(grid.SortedColumn);
            Assert.Equal(["Berlin", "Genève", "New York", "Paris", "(Blanks)"], menu.ShownValueLines.Select(v => v.Text));
            Assert.All(menu.ShownValueLines, v => Assert.Equal(4, v.Count));

            DataGridView list = (DataGridView)Part(grid, "values");
            Click(menu, list, Center(list.GetCellDisplayRectangle(1, 1, false)));
            Assert.False(menu.ShownValueLines[1].IsChecked);
            Assert.Equal(CheckState.Indeterminate, ((CheckBox)Part(grid, "all")).CheckState);
            Control ok = Part(grid, "ok");
            Click(menu, ok, Center(ok.ClientRectangle));
            Assert.Null(grid.NTFilterMenu);
            Assert.True(menu.IsDisposed);
            Assert.True(grid.Focused);
            Assert.Equal(Where(orders, o => o.City != "Genève"), Shown(grid));

            // The other column offers what is left.
            Assert.True(grid.ShowFilterMenu(grid.Columns["Id"]!));
            DoEvents();
            Assert.Equal(16, grid.NTFilterMenu!.ShownValueLines.Count);
            // The button closes the menu that it opened.
            Click(form, grid, Center(grid.NTFilterButtonBounds(grid.Columns["Id"]!)));
            Assert.Null(grid.NTFilterMenu);

            grid.ShowFilterMenu(city);
            DoEvents();
            Control clear = Part(grid, "clear");
            Click(grid.NTFilterMenu!, clear, Center(clear.ClientRectangle));
            Assert.Equal(20, Shown(grid).Length);
        }
    }

    [Fact]
    public void Menu_WithTheKeyboard()
    {
        BindingList<Order> orders = Orders();
        (Form form, DataGridView grid) = Create(orders, g => g.AllowUserToFilterRows = true);
        using (form)
        {
            grid.CurrentCell = grid["Id", 0];
            Press(form, Keys.Control | Keys.Shift | Keys.L);
            DataGridViewFilterMenu menu = grid.NTFilterMenu!;
            Control search = Part(grid, "search");
            Assert.True(search.Focused);
            search.Text = "1";
            // Enter does not wait for the typing to end: 1, 10..19.
            Press(form, Keys.Enter);
            Assert.Null(grid.NTFilterMenu);
            Assert.Equal(Where(orders, o => o.Id == 1 || o.Id >= 10), Shown(grid));

            Press(form, Keys.Control | Keys.Shift | Keys.L);
            Press(form, Keys.Down);
            Assert.True(Part(grid, "values").Focused);
            Press(form, Keys.Space);
            Assert.True(grid.NTFilterMenu!.ShownValueLines[0].IsChecked);
            Press(form, Keys.Tab);
            Assert.True(Part(grid, "clear").Focused);
            Press(form, Keys.Tab);
            Assert.True(Part(grid, "ok").Focused);
            Press(form, Keys.Enter);
            Assert.Equal(Where(orders, o => o.Id <= 1 || o.Id >= 10), Shown(grid));

            Press(form, Keys.Control | Keys.Shift | Keys.L);
            Press(form, Keys.Escape);
            Assert.Null(grid.NTFilterMenu);
            Assert.True(grid.Focused);
        }
    }

    [Fact]
    public void Menu_Conditions()
    {
        BindingList<Order> orders = Orders();
        (Form form, DataGridView grid) = Create(orders, g => g.AllowUserToFilterRows = true);
        using (form)
        {
            grid.ShowFilterMenu(grid.Columns["Amount"]!);
            DoEvents();
            DataGridViewFilterMenu menu = grid.NTFilterMenu!;
            ComboBox condition = (ComboBox)Part(grid, "condition");
            // Its list opens over the menu and does not close it.
            condition.Focus();
            condition.DroppedDown = true;
            DoEvents();
            Assert.Same(menu, grid.NTFilterMenu);
            condition.DroppedDown = false;
            condition.SelectedIndex = condition.FindStringExact("is between");
            Assert.True(Part(grid, "to").Visible);
            Part(grid, "value").Text = "50";
            Part(grid, "to").Text = "100";
            Press(form, Keys.Enter);
            Assert.Equal("50..100", grid.Filters["Amount"]!.Condition);
            Assert.Equal(Where(orders, o => o.Amount is >= 50 and <= 100), Shown(grid));

            grid.ShowFilterMenu(grid.Columns["Amount"]!);
            Assert.Equal("is between", Part(grid, "condition").Text);
            Assert.Equal("100", Part(grid, "to").Text);
            grid.NTFilterMenu!.Close();
        }
    }

    [Fact]
    public void Columns_WithoutFilters()
    {
        (Form form, DataGridView grid) = Create(Orders(), g => g.AllowUserToFilterRows = true);
        using (form)
        {
            DataGridViewColumn city = grid.Columns["City"]!;
            Assert.False(grid.NTFilterButtonBounds(city).IsEmpty);
            city.CanUserFilter = false;
            Assert.True(grid.NTFilterButtonBounds(city).IsEmpty);
            Assert.False(grid.ShowFilterMenu(city));
            Assert.False(((DataGridViewColumn)city.Clone()).CanUserFilter);
            grid.Columns.Add(new DataGridViewButtonColumn { Name = "Go" });
            Assert.False(grid.ShowFilterMenu(grid.Columns["Go"]!));
            grid.AllowUserToFilterRows = false;
            Assert.False(grid.ShowFilterMenu(grid.Columns["Id"]!));
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Filter row
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void FilterRow_TypesTabsAndClears()
    {
        BindingList<Order> orders = Orders();
        (Form form, DataGridView grid) = Create(orders, g => g.ShowFilterRow = true);
        using (form)
        {
            int data = grid.GetCellDisplayRectangle(0, 0, false).Top;
            Assert.Equal(grid.ColumnHeadersHeight + grid.NTFilterRowHeight + 1, data);
            Click(form, grid, Center(grid.NTFilterBoxBounds(grid.Columns["City"]!)));
            TextBox box = Assert.IsAssignableFrom<TextBox>(grid.NTFilterBox);
            Assert.True(box.Focused);
            WindowOf(form).Type("ber");
            Assert.Equal(20, Shown(grid).Length);
            Wait(300);
            Assert.Equal(Where(orders, o => o.City == "Berlin"), Shown(grid));
            Assert.True(box.Focused);
            Assert.Equal("ber", box.Text);

            // Tab applies at once and goes to the next box, not to a cell.
            Press(form, Keys.Tab);
            Assert.Same(grid.Columns["Amount"], grid.NTFilterBoxColumn);
            Assert.True(box.Focused);
            WindowOf(form).Type(">100");
            Press(form, Keys.Enter);
            Assert.Equal(Where(orders, o => o.City == "Berlin" && o.Amount > 100), Shown(grid));
            Press(form, Keys.Shift | Keys.Tab);
            Assert.Equal("ber", box.Text);
            Press(form, Keys.Escape);
            Assert.Null(grid.Filters["City"]);
            Assert.Equal(Where(orders, o => o.Amount > 100), Shown(grid));

            // Down goes into the rows, Up from the first one back.
            Press(form, Keys.Down);
            Assert.True(grid.Focused);
            Assert.Null(grid.NTFilterBox);
            grid.CurrentCell = grid["Amount", Shown(grid)[0]];
            Press(form, Keys.Up);
            Assert.Same(grid.Columns["Amount"], grid.NTFilterBoxColumn);
            Assert.Equal(">100", box.Text);

            grid.ShowFilterRow = false;
            Assert.Equal(grid.ColumnHeadersHeight + 1, grid.GetCellDisplayRectangle(0, Shown(grid)[0], false).Top);
        }
    }

    [Fact]
    public void FilterRow_CheckBox()
    {
        BindingList<Order> orders = Orders();
        (Form form, DataGridView grid) = Create(orders, g => g.ShowFilterRow = true);
        using (form)
        {
            Point at = Center(grid.NTFilterBoxBounds(grid.Columns["Paid"]!));
            Click(form, grid, at);
            Assert.Equal(Where(orders, o => o.Paid), Shown(grid));
            Press(form, Keys.Space);
            Assert.Equal(Where(orders, o => !o.Paid), Shown(grid));
            Click(form, grid, at);
            Assert.Equal(20, Shown(grid).Length);
        }
    }

    [Fact]
    public void FilterRow_ColumnsAndHeadersGoWhileItIsEdited()
    {
        (Form form, DataGridView grid) = Create(Orders(), g => g.ShowFilterRow = true);
        using (form)
        {
            grid.NTBeginFilterBox(grid.Columns["City"]!);
            WindowOf(form).Type("ber");
            grid.Columns.Remove("City");
            DoEvents();
            Assert.Null(grid.NTFilterBox);
            Assert.True(grid.Focused);
            Wait(300);
            Assert.Equal(20, Shown(grid).Length);

            foreach (Action<DataGridView> hide in (Action<DataGridView>[])[g => g.Columns["Id"]!.Visible = false, g => g.Columns["Amount"]!.CanUserFilter = false, g => g.ColumnHeadersVisible = false, g => g.Columns.Clear()])
            {
                grid.NTBeginFilterBox(grid.Columns.Cast<DataGridViewColumn>().First(c => c.Visible && DataGridView.NTCanFilter(c)));
                Assert.NotNull(grid.NTFilterBox);
                hide(grid);
                DoEvents();
                Assert.Null(grid.NTFilterBox);
                grid.ColumnHeadersVisible = true;
            }
        }
    }

    [Fact]
    public void FilterRow_WrongConditionIsMarkedAndFiltersNothing()
    {
        (Form form, DataGridView grid) = Create(Orders(), g => g.ShowFilterRow = true);
        using (form)
        {
            grid.NTBeginFilterBox(grid.Columns["Amount"]!);
            WindowOf(form).Type(">abc");
            Press(form, Keys.Enter);
            Assert.Equal(20, Shown(grid).Length);
            Assert.Equal(DataGridView.NTFilterErrorColor, grid.NTFilterBox!.ForeColor);
        }
    }

    [Theory]
    [InlineData(RightToLeft.No)]
    [InlineData(RightToLeft.Yes)]
    public void Parts_FollowTheColumns(RightToLeft direction)
    {
        (Form form, DataGridView grid) = Create(Orders(), g =>
        {
            g.ShowFilterRow = g.AllowUserToFilterRows = true;
            g.RightToLeft = direction;
        }, new Size(300, 300));
        using (form)
        {
            grid.Columns[0].Frozen = true;
            grid.NTBeginFilterBox(grid.Columns["City"]!);
            Rectangle before = grid.NTFilterBox!.Bounds;
            grid.HorizontalScrollingOffset = 30;
            Assert.Equal(before.Width - 30, grid.NTFilterBox.Width);
            grid.HorizontalScrollingOffset = 200;
            Assert.False(grid.ClientRectangle.IntersectsWith(grid.NTFilterBox.Bounds));
            grid.HorizontalScrollingOffset = 0;
            Assert.Equal(before, grid.NTFilterBox.Bounds);
            grid.Columns["City"]!.Width += 20;
            Assert.Equal(before.Width + 20, grid.NTFilterBox.Width);

            Rectangle header = grid.GetCellDisplayRectangle(1, -1, false);
            Rectangle button = grid.NTFilterButtonBounds(grid.Columns[1]);
            Assert.True(header.Contains(button));
            Assert.Equal(direction == RightToLeft.Yes, button.X - header.X < header.Width / 2);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Accessibility and automation
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Accessibility_NamesTheParts()
    {
        (Form form, DataGridView grid) = Create(Orders(), g => g.ShowFilterRow = g.AllowUserToFilterRows = true);
        using (form)
        {
            Filter(grid, "City", "berlin");
            AccessibleObject table = grid.AccessibilityObject;
            Assert.Equal(1 + 4 + 1, table.GetChildCount());
            AccessibleObject row = table.GetChild(5)!;
            Assert.Equal("Filter row", row.Name);
            Assert.Equal(5, row.GetChildCount());
            AccessibleObject city = row.GetChild(1)!;
            Assert.Equal(("Filter City", AccessibleRole.Text, "berlin"), (city.Name, city.Role, city.Value));
            Assert.Equal(AccessibleRole.CheckButton, row.GetChild(4)!.Role);
            city.Value = "paris";
            Assert.Equal([2, 7, 12, 17], Shown(grid));
            city.Select(AccessibleSelection.TakeFocus);
            Assert.True(grid.NTFilterBox!.Focused);
            Assert.Equal("Filter City", grid.NTFilterBox.AccessibilityObject.Name);
            Assert.Same(grid.NTFilterBox.AccessibilityObject, table.GetFocused());

            AccessibleObject button = grid.Columns["City"]!.HeaderCell.AccessibilityObject.GetChild(0)!;
            Assert.Equal(("Filter City", AccessibleRole.ButtonDropDown, "paris"), (button.Name, button.Role, button.Description));
            Assert.True((button.State & AccessibleStates.Collapsed) != 0);
            button.DoDefaultAction();
            DoEvents();
            Assert.True((button.State & AccessibleStates.Expanded) != 0);
            Assert.Equal("Values", Part(grid, "values").AccessibilityObject.Name);
            grid.NTFilterMenu!.Close();
        }
    }

    [Fact]
    public void Automation_FiltersAndReads()
    {
        (Form form, DataGridView grid) = Create(Orders(), g => g.AllowUserToFilterRows = true);
        using (form)
        {
            var result = (IReadOnlyDictionary<string, object?>)Invoke(grid, "filter", ("column", "City"), ("values", new object[] { "Berlin", "(Blanks)" }))!;
            Assert.Equal((8, 20), ((int)result["rows"]!, (int)result["total_rows"]!));
            Invoke(grid, "filter", ("column", "Amount"), ("condition", "<>"));
            AutomationDataPage page = ((IAutomationData)grid).GetData(1, 2);
            Assert.Equal([5, 8], (int[])page.Details!["row_indexes"]!);
            Assert.Equal("Berlin", page.Rows[0][1]);
            Assert.Equal(6, page.Count);
            Assert.Equal(2, ((object[])page.Details["filters"]!).Length);
            Assert.Throws<NTAutomationException>(() => Invoke(grid, "filter", ("column", "Amount"), ("condition", ">x")));
            Assert.Throws<NTAutomationException>(() => Invoke(grid, "filter", ("column", "City"), ("values", new object[] { "Rome" })));
            Invoke(grid, "clear_filter");
            Assert.Equal(20, Shown(grid).Length);
            Invoke(grid, "search", ("text", "york"));
            Assert.Equal(4, Shown(grid).Length);
            var values = (IReadOnlyDictionary<string, object?>)Invoke(grid, "filter_values", ("column", "City"))!;
            Assert.Equal(1, values["total"]);
            Invoke(grid, "open_filter", ("column", "City"));
            Assert.NotNull(grid.NTFilterMenu);
            grid.NTFilterMenu.Close();
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Memory, speed, pictures
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void ClosedWindows_AreCollected()
    {
        BindingList<Order> orders = Orders();
        WeakReference grid = Use(orders);

        // The window manager remembers the control that had the focus before.
        using Form next = new();
        TextBox[] boxes = [new(), new()];
        next.Controls.AddRange(boxes);
        next.Show();
        boxes[1].Focus();
        boxes[0].Focus();
        for (int i = 0; i < 100 && grid.IsAlive; i++)
        {
            // The timer of a caret is released once its time has passed.
            DoEvents();
            Thread.Sleep(i);
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.False(grid.IsAlive);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference Use(BindingList<Order> orders)
        {
            (Form form, DataGridView grid) = Create(orders, g => g.ShowFilterRow = g.AllowUserToFilterRows = true);
            Filter(grid, "City", "berlin");
            grid.NTBeginFilterBox(grid.Columns["Amount"]!);
            WindowOf(form).Type(">1");
            grid.ShowFilterMenu(grid.Columns["City"]!);
            DoEvents();
            form.Close();
            form.Dispose();
            DoEvents();
            return new WeakReference(grid);
        }
    }

    [Fact]
    public void HundredThousandRows()
    {
        BindingList<Order> orders = Orders(100_000);
        (Form form, DataGridView grid) = Create(orders, g => g.ShowFilterRow = g.AllowUserToFilterRows = true);
        using (form)
        {
            Assert.InRange(Time("condition on a text", () => Filter(grid, "City", "berlin")), 0, 1500);
            // Rows that no one touched stay shared: a filter costs no memory for each row.
            Assert.Equal(-1, grid.Rows.SharedRow(50_000).Index);
            Assert.Equal(20_000, grid.Rows.GetRowCount(DataGridViewElementStates.Visible));
            Assert.InRange(Time("condition on a number", () => Filter(grid, "Amount", ">1000")), 0, 1500);
            Assert.InRange(Time("scroll to the end", () => grid.FirstDisplayedScrollingRowIndex = grid.Rows.GetLastRow(DataGridViewElementStates.Visible)), 0, 500);
            Assert.InRange(Time("filter menu", () => grid.ShowFilterMenu(grid.Columns["Id"]!)), 0, 2000);
            grid.NTFilterMenu!.Close();
            Assert.InRange(Time("clear", grid.ClearFilters), 0, 1500);
            Assert.InRange(Time("search in all columns", () => grid.SearchText = "york 2026"), 0, 3000);
            Assert.InRange(Time("sorted values", () => grid.NTFilterValues(grid.Columns["Date"]!, new DataGridViewFilterReader(grid, grid.Columns["Date"]!))), 0, 1500);
        }

        double Time(string name, Action action)
        {
            Stopwatch watch = Stopwatch.StartNew();
            action();
            DoEvents();
            _output.WriteLine($"{name}: {watch.Elapsed.TotalMilliseconds:N0} ms");
            return watch.Elapsed.TotalMilliseconds;
        }
    }

    [Theory]
    [InlineData("light", false, 1f, false)]
    [InlineData("dark", true, 1f, false)]
    [InlineData("rtl", false, 1f, true)]
    [InlineData("150", false, 1.5f, false)]
    public void Pictures(string name, bool dark, float scale, bool rtl)
    {
        Platform.WindowScale = scale;
        if (dark)
        {
            Application.SetColorMode(SystemColorMode.Dark);
        }

        (Form form, DataGridView grid) = Create(Orders(), g =>
        {
            g.ShowFilterRow = g.AllowUserToFilterRows = true;
            g.RightToLeft = rtl ? RightToLeft.Yes : RightToLeft.No;
        }, new Size(700, 440));
        using (form)
        {
            grid.Filters.Set("City", "", ["Berlin", "Paris", null!]);
            Filter(grid, "Date", "<2026-09");
            Filter(grid, "Amount", ">oops");
            grid.NTBeginFilterBox(grid.Columns["Id"]!);
            Snapshot(form, $"DataGridViewFilter-{name}");
            grid.ShowFilterMenu(grid.Columns["City"]!);
            Snapshot(grid.NTFilterMenu!, $"DataGridViewFilter-menu-{name}");
            grid.NTFilterMenu!.Close();
            grid.ShowFilterMenu(grid.Columns["Date"]!);
            Snapshot(grid.NTFilterMenu!, $"DataGridViewFilter-date-{name}");
            grid.NTFilterMenu!.Close();
        }
    }

    [Theory]
    [InlineData(ListSortDirection.Ascending)]
    [InlineData(ListSortDirection.Descending)]
    public void BoundSort_NeverLeavesTheCurrentCellInAHiddenRow(ListSortDirection direction)
    {
        using DataTable table = new();
        table.Columns.Add("Name");
        table.Columns.Add("Size", typeof(int));
        for (int i = 0; i < 10; i++)
        {
            table.Rows.Add($"Row {i}", (i * 7) % 10);
        }

        (Form form, DataGridView grid) = Create(table);
        using (form)
        {
            Filter(grid, "Size", ">6");
            for (int i = 0; i < 10; i++)
            {
                if (!grid.Rows[i].Visible)
                {
                    continue;
                }

                grid.CurrentCell = grid[0, i];
                grid.Sort(grid.Columns[i % 2]!, direction);
                Assert.True(grid.CurrentRow!.Visible);
                Assert.Equal([7, 8, 9], Shown(grid).Select(r => (int)grid[1, r].Value!).Order());
            }

            // Nothing is left to stand on, except the row for new records.
            grid.AllowUserToAddRows = true;
            grid.CurrentCell = grid[0, grid.NewRowIndex];
            grid.SearchText = "nothing";
            grid.Sort(grid.Columns[0], direction);
            grid.Sort(grid.Columns[1], direction);
            Assert.True(grid.CurrentCell is null || grid.CurrentRow!.IsNewRow);
            grid.ClearFilters();
            grid.SearchText = "";
            Assert.Equal(10, Shown(grid).Length);
        }
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    [InlineData(5, false)]
    [InlineData(6, false)]
    [InlineData(7, false)]
    [InlineData(8, false)]
    public void RandomChanges_ShowTheRowsOfTheModel(int seed, bool bound)
    {
        Random random = new(seed);
        using DataTable table = new();
        table.Columns.Add("Name");
        table.Columns.Add("Size", typeof(int));
        string Name() => $"{"abc"[random.Next(3)]}{random.Next(30)}";
        for (int i = 0; i < 30; i++)
        {
            table.Rows.Add(Name(), random.Next(100));
        }

        (Form form, DataGridView grid) = Create(bound ? table : null, g => g.AllowUserToAddRows = seed % 2 == 0);
        using (form)
        {
            if (!bound)
            {
                grid.Columns.Add("Name", "Name");
                grid.Columns.Add("Size", "Size");
                grid.Columns[1].ValueType = typeof(int);
                foreach (DataRow row in table.Rows)
                {
                    grid.Rows.Add(row.ItemArray!);
                }
            }

            int atLeast = 0;
            string search = "";
            List<string> steps = [];
            for (int step = 0; step < 300; step++)
            {
                int count = grid.Rows.Count - (grid.AllowUserToAddRows ? 1 : 0);
                int action = random.Next(11);
                steps.Add($"{step}: {action}");
                switch (action)
                {
                    case 0:
                        atLeast = random.Next(100);
                        Filter(grid, "Size", $">={atLeast}");
                        break;
                    case 1:
                        atLeast = 0;
                        grid.ClearFilters();
                        grid.SearchText = search;
                        break;
                    case 2:
                        grid.SearchText = search = random.Next(3) == 0 ? "" : "abc"[random.Next(3)].ToString();
                        break;
                    case 3 when bound:
                        table.Rows.Add(Name(), random.Next(100));
                        break;
                    case 3:
                        grid.Rows.Add(Name(), random.Next(100));
                        break;
                    case 4 when bound:
                        DataRow inserted = table.NewRow();
                        inserted.ItemArray = [Name(), random.Next(100)];
                        table.Rows.InsertAt(inserted, random.Next(table.Rows.Count + 1));
                        break;
                    case 4:
                        grid.Rows.Insert(random.Next(count + 1), Name(), random.Next(100));
                        break;
                    case 5 when count > 5:
                        grid.Rows.RemoveAt(random.Next(count));
                        break;
                    case 6:
                        grid.Sort(grid.Columns[random.Next(2)], random.Next(2) == 0 ? ListSortDirection.Ascending : ListSortDirection.Descending);
                        break;
                    case 7 when Shown(grid) is { Length: > 0 } shown:
                        grid.CurrentCell = grid[random.Next(2), shown[random.Next(shown.Length)]];
                        break;
                    case 8 when !bound || !grid.AllowUserToAddRows || Shown(grid).Length > 0:
                        // Down to the row for new records would add one to the table.
                        Press(form, random.Next(bound && grid.AllowUserToAddRows ? 2 : 4) switch { 0 => Keys.Up, 1 => Keys.Control | Keys.Home, 2 => Keys.PageDown, _ => Keys.Down });
                        break;
                    case 9:
                        grid.SelectAll();
                        break;
                    case 10 when bound && count > 0:
                        DataRowView changed = table.DefaultView[random.Next(count)];
                        changed["Size"] = random.Next(100);
                        changed.EndEdit();
                        grid.ApplyFilters();
                        break;
                    case 10 when count > 0:
                        grid[1, random.Next(count)].Value = random.Next(100);
                        grid.ApplyFilters();
                        break;
                }

                count = grid.Rows.Count - (grid.AllowUserToAddRows ? 1 : 0);
                int[] expected = [.. Enumerable.Range(0, count).Where(r => (int)grid[1, r].Value! >= atLeast && (grid[0, r].Value!.ToString()!.Contains(search, StringComparison.Ordinal)))];
                string log = string.Join(", ", steps.TakeLast(6));
                Assert.True(expected.SequenceEqual(Shown(grid)), log);
                Assert.True(grid.CurrentCell is null || grid.CurrentRow!.Visible, log);
                Assert.True(grid.SelectedCells.Cast<DataGridViewCell>().All(c => c.OwningRow!.Visible), log);
                Assert.Equal(expected.Length, grid.Rows.GetRowCount(DataGridViewElementStates.Visible) - (grid.AllowUserToAddRows ? 1 : 0));
            }

            grid.ClearFilters();
            grid.SearchText = "";
            Assert.All(grid.Rows.Cast<DataGridViewRow>(), r => Assert.True(r.Visible));
        }
    }
}
