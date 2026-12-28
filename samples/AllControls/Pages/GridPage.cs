// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Data;

namespace AllControls.Pages;

/// <summary>
///  DataGridView: 10,000 orders in a DataTable bound through a BindingSource (sorting, filtering, editing, validation,
///  BindingNavigator, every column type); a virtual grid of a million rows; the modern columns; filter menus, filter row and
///  search over 100,000 orders.
/// </summary>
public sealed class GridPage : DemoPage
{
    private readonly DataTable _orders;
    private readonly BindingSource _source = new();
    private readonly DataGridView _grid = new() { Name = "OrdersGrid", Dock = DockStyle.Fill, AutoGenerateColumns = false, AllowUserToOrderColumns = true, SelectionMode = DataGridViewSelectionMode.FullRowSelect, ShowCellErrors = true, ShowRowErrors = true };
    private readonly ToolStripTextBox _filter = new() { Name = "OrderFilter", ToolTipText = "Customer, product or city contains", AutoSize = false, Width = 150 };
    private readonly ToolStripComboBox _statusFilter = new() { Name = "StatusFilter", DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = 110 };
    private readonly DataGridView _virtual = new() { Name = "VirtualGrid", Dock = DockStyle.Fill, VirtualMode = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersWidth = 90 };
    private readonly Dictionary<(int Row, int Column), object?> _edits = [];
    private readonly BindingList<Person> _people;
    private readonly DataGridView _modern = new() { Name = "ModernGrid", Dock = DockStyle.Fill, AutoGenerateColumns = false, RowHeadersVisible = false, AllowUserToAddRows = false, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal, SelectionMode = DataGridViewSelectionMode.FullRowSelect };
    private readonly BindingSource _peopleSource = new();
    private readonly DataGridView _filtered = new() { Name = "FilterGrid", Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToFilterRows = true, ShowFilterRow = true, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill };
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill, Alignment = TabAlignment.Left, Multiline = true, Name = "GridTabs" };
    private int _extraColumns;

    public GridPage(DemoContext context) : base(context)
    {
        _orders = DemoData.Orders(Context.Count(10_000, 200));
        _people = new BindingList<Person>(DemoData.People(Context.Count(2000, 60), seed: 4));
        TabControl tabs = _tabs;
        TabPage bound = new("Bound orders") { Padding = new Padding(4) };
        TabPage virtualPage = new("Virtual mode") { Padding = new Padding(4) };
        TabPage modern = new("Modern columns") { Padding = new Padding(4) };
        bound.Controls.Add(CreateBound());
        virtualPage.Controls.Add(CreateVirtual());
        modern.Controls.Add(CreateModern());
        TabPage filters = new("Filters") { Padding = new Padding(4) };
        filters.Controls.Add(CreateFilters());
        tabs.TabPages.AddRange([bound, virtualPage, modern, filters]);

        // The million rows are created when their tab is first shown (setting RowCount adds the shared rows).
        tabs.SelectedIndexChanged += (s, e) =>
        {
            if (tabs.SelectedTab == virtualPage)
            {
                EnsureVirtualRows();
            }
            else if (tabs.SelectedTab == filters)
            {
                EnsureFilterRows();
            }
        };
        Controls.Add(tabs);
    }

    private int VirtualRows => Context.Count(1_000_000, 1000);

    public override string Counts => $"Orders: {_source.Count:N0} of {_orders.Rows.Count:N0} shown{(string.IsNullOrEmpty(_source.Filter) ? string.Empty : " (filtered)")}, {_orders.GetChanges()?.Rows.Count ?? 0} changed — virtual: {_virtual.RowCount:N0} rows, {_edits.Count} edits — people: {_people.Count:N0}";

    // Bound grid ---------------------------------------------------------------------------------------------------

    private Control CreateBound()
    {
        Panel panel = new() { Dock = DockStyle.Fill };
        _source.DataSource = _orders;
        _source.ListChanged += (s, e) => NotifyCounts();
        _source.PositionChanged += (s, e) => NotifyCounts();

        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "OrderId", DataPropertyName = "OrderId", HeaderText = "Order", ReadOnly = true, Width = 70, Frozen = true });
        _grid.Columns.Add(new DataGridViewImageColumn { Name = "StatusIcon", HeaderText = string.Empty, Width = 28, ImageLayout = DataGridViewImageCellLayout.Normal, Resizable = DataGridViewTriState.False });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Customer", DataPropertyName = "Customer", HeaderText = "Customer", Width = 160 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "City", DataPropertyName = "City", HeaderText = "City", Width = 110 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Country", DataPropertyName = "Country", HeaderText = "Country", Width = 110 });
        DataGridViewComboBoxColumn product = new() { Name = "Product", DataPropertyName = "Product", HeaderText = "Product", Width = 170, FlatStyle = FlatStyle.Flat, DisplayStyle = DataGridViewComboBoxDisplayStyle.Nothing, SortMode = DataGridViewColumnSortMode.Automatic };
        product.Items.AddRange([.. DemoData.Products]);
        _grid.Columns.Add(product);
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Category", DataPropertyName = "Category", HeaderText = "Category", Width = 90 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Quantity", DataPropertyName = "Quantity", HeaderText = "Qty", Width = 50, DefaultCellStyle = { Alignment = DataGridViewContentAlignment.MiddleRight } });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "UnitPrice", DataPropertyName = "UnitPrice", HeaderText = "Price", Width = 75, DefaultCellStyle = { Format = "C2", Alignment = DataGridViewContentAlignment.MiddleRight } });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Discount", DataPropertyName = "Discount", HeaderText = "Disc.", Width = 55, DefaultCellStyle = { Format = "P0", Alignment = DataGridViewContentAlignment.MiddleRight } });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Total", DataPropertyName = "Total", HeaderText = "Total", Width = 90, ReadOnly = true, DefaultCellStyle = { Format = "C2", Alignment = DataGridViewContentAlignment.MiddleRight, Font = new Font(Font, FontStyle.Bold) } });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "OrderDate", DataPropertyName = "OrderDate", HeaderText = "Date", Width = 85, DefaultCellStyle = { Format = "d" } });
        DataGridViewComboBoxColumn status = new() { Name = "Status", DataPropertyName = "Status", HeaderText = "Status", Width = 90, DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton, SortMode = DataGridViewColumnSortMode.Automatic };
        status.Items.AddRange([.. DemoData.Statuses]);
        _grid.Columns.Add(status);
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Priority", DataPropertyName = "Priority", HeaderText = "Prio", Width = 40, SortMode = DataGridViewColumnSortMode.Automatic });
        _grid.Columns.Add(new DataGridViewButtonColumn { Name = "Details", HeaderText = string.Empty, Text = "Details", UseColumnTextForButtonValue = true, Width = 70 });
        _grid.Columns.Add(new DataGridViewLinkColumn { Name = "Map", HeaderText = "Map", Text = "Show", UseColumnTextForLinkValue = true, Width = 50, TrackVisitedState = true });
        // Alternating rows: the theme's window color, shaded a little toward its text color (light and dark themes).
        Application.ThemeChanged += OnThemeChanged;
        OnThemeChanged(this, EventArgs.Empty);
        _grid.DataSource = _source;

        _grid.CellFormatting += (s, e) =>
        {
            if (e.RowIndex >= 0 && _grid.Columns[e.ColumnIndex].Name == "StatusIcon" && _grid.Rows[e.RowIndex].DataBoundItem is DataRowView row)
            {
                e.Value = Icons.Small.Images[(string)row["Status"] switch { "Delivered" => "check", "Overdue" => "flag", "Cancelled" => "lock", "Shipped" => "box", _ => "calendar" }];
            }
            else if (e.RowIndex >= 0 && _grid.Columns[e.ColumnIndex].Name == "Status" && e.Value is "Overdue")
            {
                e.CellStyle!.ForeColor = Color.Firebrick;
            }
        };
        _grid.CellValidating += (s, e) =>
        {
            string column = _grid.Columns[e.ColumnIndex].Name;
            string text = Convert.ToString(e.FormattedValue) ?? string.Empty;
            string error = column switch
            {
                "Customer" when text.Trim().Length == 0 => "The customer is required.",
                "Quantity" when !int.TryParse(text, out int q) || q is < 1 or > 1000 => "The quantity must be between 1 and 1,000.",
                "Discount" when !TryParsePercent(text, out double d) || d is < 0 or > 0.5 => "The discount must be between 0 % and 50 %.",
                _ => string.Empty,
            };
            _grid.Rows[e.RowIndex].ErrorText = error;
            if (error.Length > 0)
            {
                e.Cancel = true;
                Context.Log($"Row {e.RowIndex + 1}: {error}");
            }
        };
        _grid.CellParsing += (s, e) =>
        {
            if (_grid.Columns[e.ColumnIndex].Name == "Discount" && TryParsePercent(Convert.ToString(e.Value) ?? string.Empty, out double value))
            {
                e.Value = value;
                e.ParsingApplied = true;
            }
        };
        _grid.CellEndEdit += (s, e) => _grid.Rows[e.RowIndex].ErrorText = string.Empty;
        _grid.DataError += (s, e) =>
        {
            Context.Log($"Data error at row {e.RowIndex + 1}: {e.Exception?.Message}");
            e.ThrowException = false;
        };
        _grid.CellContentClick += (s, e) =>
        {
            if (e.RowIndex >= 0 && _grid.Rows[e.RowIndex].DataBoundItem is DataRowView row)
            {
                switch (_grid.Columns[e.ColumnIndex].Name)
                {
                    case "Details": Context.Log($"Order {row["OrderId"]}: {row["Quantity"]} × {row["Product"]} for {row["Customer"]}, {row["Total"]:C2}"); break;
                    case "Map": Context.Log($"Map of {row["City"]}, {row["Country"]}"); break;
                }
            }
        };

        // The navigator: position, add, delete, plus a filter, a status filter and the change commands.
        BindingNavigator navigator = new(true) { BindingSource = _source, Name = "OrdersNavigator", Dock = DockStyle.Top };
        _statusFilter.Items.Add("(all)");
        _statusFilter.Items.AddRange([.. DemoData.Statuses]);
        _statusFilter.SelectedIndex = 0;
        _filter.TextChanged += (s, e) => ApplyFilter();
        _statusFilter.SelectedIndexChanged += (s, e) => ApplyFilter();
        navigator.Items.AddRange(
        [
            new ToolStripSeparator(),
            new ToolStripLabel("Filter:"), _filter, _statusFilter,
            new ToolStripSeparator(),
            new ToolStripButton("Commit", null, (s, e) => { _orders.AcceptChanges(); NotifyCounts(); Context.Log("Changes committed"); }) { Name = "Commit" },
            new ToolStripButton("Revert", null, (s, e) => { _orders.RejectChanges(); NotifyCounts(); Context.Log("Changes reverted"); }) { Name = "Revert" },
            new ToolStripSeparator(),
        ]);
        ToolStripDropDownButton columns = new("Columns") { Name = "ColumnsMenu" };
        columns.DropDownItems.Add("Add a computed column", null, (s, e) => AddComputedColumn());
        columns.DropDownItems.Add("Remove the last column", null, (s, e) => RemoveLastColumn());
        columns.DropDownItems.Add("Fill the width", null, (s, e) => _grid.AutoSizeColumnsMode = _grid.AutoSizeColumnsMode == DataGridViewAutoSizeColumnsMode.Fill ? DataGridViewAutoSizeColumnsMode.None : DataGridViewAutoSizeColumnsMode.Fill);
        columns.DropDownItems.Add("Toggle the frozen first column", null, (s, e) => _grid.Columns[0].Frozen = !_grid.Columns[0].Frozen);
        columns.DropDownItems.Add(new ToolStripSeparator());
        foreach (DataGridViewColumn column in _grid.Columns)
        {
            ToolStripMenuItem toggle = new(column.HeaderText.Length == 0 ? column.Name : column.HeaderText) { Checked = true, CheckOnClick = true };
            DataGridViewColumn target = column;
            toggle.CheckedChanged += (s, e) => target.Visible = toggle.Checked;
            columns.DropDownItems.Add(toggle);
        }

        navigator.Items.Add(columns);
        panel.Controls.Add(_grid);
        panel.Controls.Add(navigator);
        return panel;
    }

    private void OnThemeChanged(object? sender, EventArgs e)
        => _grid.AlternatingRowsDefaultCellStyle.BackColor = Blend(SystemColors.Window, SystemColors.WindowText, 0.05);

    private static Color Blend(Color a, Color b, double amount)
        => Color.FromArgb((int)(a.R + (b.R - a.R) * amount), (int)(a.G + (b.G - a.G) * amount), (int)(a.B + (b.B - a.B) * amount));

    private static bool TryParsePercent(string text, out double value)
    {
        text = text.Trim().TrimEnd('%').Trim();
        if (double.TryParse(text, out value))
        {
            if (value > 1)
            {
                value /= 100;
            }

            return true;
        }

        return false;
    }

    /// <summary>Applies the text and status filters (a DataView row filter: the BindingSource Filter).</summary>
    public void ApplyFilter()
    {
        List<string> parts = [];
        string text = _filter.Text.Replace("'", "''", StringComparison.Ordinal).Replace("[", "[[]", StringComparison.Ordinal).Replace("%", "[%]", StringComparison.Ordinal).Replace("*", "[*]", StringComparison.Ordinal);
        if (text.Length > 0)
        {
            parts.Add($"(Customer LIKE '%{text}%' OR Product LIKE '%{text}%' OR City LIKE '%{text}%')");
        }

        if (_statusFilter.SelectedIndex > 0)
        {
            parts.Add($"Status = '{_statusFilter.SelectedItem}'");
        }

        _source.Filter = parts.Count == 0 ? null : string.Join(" AND ", parts);
        NotifyCounts();
    }

    private void AddComputedColumn()
    {
        _extraColumns++;
        string name = "Extra" + _extraColumns;
        string expression = (_extraColumns % 3) switch { 1 => "Total * 0.2", 2 => "Quantity * 2", _ => "UnitPrice * 1.1" };
        _orders.Columns.Add(name, typeof(decimal), expression);
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = name, DataPropertyName = name, HeaderText = expression, ReadOnly = true, Width = 100, DefaultCellStyle = { Format = "N2", Alignment = DataGridViewContentAlignment.MiddleRight } });
        Context.Log($"Added the computed column {expression}");
    }

    private void RemoveLastColumn()
    {
        if (_extraColumns == 0)
        {
            return;
        }

        string name = "Extra" + _extraColumns--;
        _grid.Columns.Remove(name);
        _orders.Columns.Remove(name);
    }

    // Virtual grid -------------------------------------------------------------------------------------------------

    private Control CreateVirtual()
    {
        Panel panel = new() { Dock = DockStyle.Fill };
        string[] headers = ["Sensor", "Site", "Reading", "Unit", "Timestamp", "OK"];
        foreach (string header in headers)
        {
            DataGridViewColumn column = header == "OK" ? new DataGridViewCheckBoxColumn() : new DataGridViewTextBoxColumn();
            column.HeaderText = column.Name = header;
            column.Width = header is "Site" or "Timestamp" ? 150 : 90;
            _virtual.Columns.Add(column);
        }

        _virtual.Columns["Reading"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _virtual.CellValueNeeded += (s, e) => e.Value = _edits.TryGetValue((e.RowIndex, e.ColumnIndex), out object? edited) ? edited : VirtualValue(e.RowIndex, e.ColumnIndex);
        _virtual.CellValuePushed += (s, e) =>
        {
            _edits[(e.RowIndex, e.ColumnIndex)] = e.Value;
            NotifyCounts();
        };
        _virtual.RowPostPaint += (s, e) =>
        {
            Rectangle header = new(e.RowBounds.Left, e.RowBounds.Top, _virtual.RowHeadersWidth - 4, e.RowBounds.Height);
            TextRenderer.DrawText(e.Graphics, (e.RowIndex + 1).ToString("N0"), _virtual.Font, header, _virtual.RowHeadersDefaultCellStyle.ForeColor, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        };
        NumericUpDown go = new() { Maximum = VirtualRows, Minimum = 1, Width = 100, Name = "VirtualRow", ThousandsSeparator = true };
        panel.Controls.Add(_virtual);
        panel.Controls.Add(CommandBar(
            Caption($"{VirtualRows:N0} rows generated on demand (CellValueNeeded); edits are kept (CellValuePushed). Go to row:"),
            go,
            Command("Go", (s, e) => GoToVirtualRow((int)go.Value - 1)),
            Command("Last row", (s, e) => GoToVirtualRow(_virtual.RowCount - 1)),
            Command("Discard edits", (s, e) => { _edits.Clear(); _virtual.Invalidate(); NotifyCounts(); })));
        return panel;
    }

    private void EnsureVirtualRows()
    {
        if (_virtual.RowCount != VirtualRows)
        {
            long start = Environment.TickCount64;
            _virtual.RowCount = VirtualRows;
            Context.Log($"Virtual grid: {VirtualRows:N0} rows{(Context.Live ? $" in {Environment.TickCount64 - start} ms" : string.Empty)}");
            NotifyCounts();
        }
    }

    private static object VirtualValue(int row, int column)
    {
        int hash = unchecked(row * 2654435 + 977);
        return column switch
        {
            0 => $"S-{row % 5000:0000}",
            1 => DemoData.Cities[(hash & 0x7fffffff) % DemoData.Cities.Length].Name + " plant",
            2 => Math.Round(20 + Math.Sin(row / 50.0) * 8 + (hash & 0xff) / 64.0, 2),
            3 => (row % 3) switch { 0 => "°C", 1 => "kPa", _ => "%RH" },
            4 => new DateTime(2026, 1, 1).AddSeconds(row * 30).ToString("yyyy-MM-dd HH:mm:ss"),
            _ => (hash & 0x30) != 0,
        };
    }

    public void GoToVirtualRow(int row)
    {
        EnsureVirtualRows();
        row = Math.Clamp(row, 0, _virtual.RowCount - 1);
        _virtual.FirstDisplayedScrollingRowIndex = row;
        _virtual.CurrentCell = _virtual.Rows[row].Cells[0];
    }

    // Modern columns -----------------------------------------------------------------------------------------------

    private Control CreateModern()
    {
        Panel panel = new() { Dock = DockStyle.Fill };
        _peopleSource.DataSource = _people;
        _modern.RowTemplate.Height = 52;
        _modern.DefaultCellStyle.Padding = new Padding(6, 0, 6, 0);
        DataGridViewAvatarColumn avatar = new() { Name = "Person", DataPropertyName = "Name", SubTextMember = "Email", HeaderText = "Person", Width = 250 };
        DataGridViewSubtitleColumn title = new() { Name = "Title", DataPropertyName = "Title", SubtitleMember = "Department", HeaderText = "Role", Width = 170 };
        DataGridViewChipColumn city = new() { Name = "City", DataPropertyName = "City", HeaderText = "City", Width = 130, ShowDot = true };
        DataGridViewMeterColumn rating = new() { Name = "Rating", DataPropertyName = "Rating", HeaderText = "Rating", Maximum = 5, Width = 130 };
        DataGridViewSparklineColumn trend = new() { Name = "Trend", HeaderText = "Activity", Width = 130, ChartType = SparklineChartType.Area };
        DataGridViewActionsColumn actions = new() { Name = "Actions", HeaderText = string.Empty, Width = 160 };
        actions.Actions.Add(new CardAction { Name = "view", Text = "View" });
        actions.Actions.Add(new CardAction { Name = "promote", Text = "Promote", Primary = true });
        actions.Actions.Add(new CardAction { Name = "remove", Text = "Remove" });
        actions.Overflow = 2;
        actions.ActionClick += (s, e) =>
        {
            if (e.DataBoundItem is Person person)
            {
                RunPersonAction(person, e.Action.Name);
            }
        };
        _modern.Columns.AddRange(avatar, title, city, rating, trend, actions);
        _modern.CellFormatting += (s, e) =>
        {
            if (e.RowIndex >= 0 && _modern.Columns[e.ColumnIndex] == trend)
            {
                Random random = new(e.RowIndex);
                e.Value = Enumerable.Range(0, 12).Select(_ => (double)random.Next(2, 20)).ToArray();
            }
        };
        _modern.DataSource = _peopleSource;
        panel.Controls.Add(_modern);
        panel.Controls.Add(CommandBar(
            Caption("DataGridViewAvatarColumn, SubtitleColumn, ChipColumn, MeterColumn, SparklineColumn, ActionsColumn:"),
            Command("Add person", (s, e) => AddPerson(), "AddPerson"),
            Command("Sort by rating", (s, e) => SortPeople())));
        return panel;
    }

    public void RunPersonAction(Person person, string action)
    {
        switch (action)
        {
            case "promote":
                person.Rating++;
                person.Title = "Senior " + person.Title.ToLowerInvariant();
                _peopleSource.ResetItem(_people.IndexOf(person));
                break;
            case "remove":
                _people.Remove(person);
                NotifyCounts();
                break;
        }

        Context.Log($"{action}: {person.Name}");
    }

    private void AddPerson()
    {
        Person person = DemoData.People(1, seed: _people.Count + 100)[0];
        person.Id = _people.Count + 1;
        _people.Insert(0, person);
        NotifyCounts();
    }

    private void SortPeople()
    {
        Person[] sorted = [.. _people.OrderByDescending(p => p.Rating).ThenBy(p => p.LastName, StringComparer.CurrentCulture)];
        _people.RaiseListChangedEvents = false;
        _people.Clear();
        foreach (Person person in sorted)
        {
            _people.Add(person);
        }

        _people.RaiseListChangedEvents = true;
        _people.ResetBindings();
    }

    // Filters ------------------------------------------------------------------------------------------------------

    private Control CreateFilters()
    {
        Panel panel = new() { Dock = DockStyle.Fill };
        TextBox search = new() { Name = "SearchOrders", Width = 200, PlaceholderText = "Search all columns" };
        search.TextChanged += (s, e) => _filtered.SearchText = search.Text;
        Label rows = Caption(string.Empty);
        void Count() => rows.Text = $"{_filtered.Rows.GetRowCount(DataGridViewElementStates.Visible):N0} of {_filtered.Rows.Count:N0} orders";
        _filtered.FilterChanged += (s, e) => Count();
        _filtered.DataBindingComplete += (s, e) => Count();
        panel.Controls.Add(_filtered);
        panel.Controls.Add(CommandBar(
            search,
            Command("Clear filters", (s, e) => { search.Clear(); _filtered.ClearFilters(); }),
            Command("Large open orders", (s, e) => _filtered.Filters.Update(() =>
            {
                _filtered.Filters.Set("Total", ">=1000");
                _filtered.Filters.Set("Status", "", ["Open", "Overdue"]);
            })),
            rows));
        return panel;
    }

    private void EnsureFilterRows()
    {
        if (_filtered.DataSource is null)
        {
            _filtered.DataSource = DemoData.Orders(Context.Count(100_000, 200));
        }
    }

    public override void RunSmoke(Smoke smoke)
    {
        smoke.Step("filter menus, filter row and search", () =>
        {
            EnsureFilterRows();
            string city = (string)_filtered.Rows[0].Cells["City"].Value!;
            _filtered.Filters.Set("City", "=" + city);
            Smoke.Check(_filtered.Rows.Cast<DataGridViewRow>().All(r => r.Visible == Equals(r.Cells["City"].Value, city)), "only the rows of the city");
            _filtered.ClearFilters();
            Smoke.Equal(_filtered.Rows.Count, _filtered.Rows.GetRowCount(DataGridViewElementStates.Visible), "all rows after clearing");
        });
        smoke.Step("sort by total both ways", () =>
        {
            _grid.Sort(_grid.Columns["Total"]!, ListSortDirection.Descending);
            decimal first = (decimal)((DataRowView)_grid.Rows[0].DataBoundItem!)["Total"];
            decimal second = (decimal)((DataRowView)_grid.Rows[1].DataBoundItem!)["Total"];
            Smoke.Check(first >= second, "descending totals");
            _grid.Sort(_grid.Columns["Customer"]!, ListSortDirection.Ascending);
            Smoke.Equal(SortOrder.Ascending, _grid.SortOrder, "sort order");
        });
        smoke.Step("filter by text and status", () =>
        {
            int all = _source.Count;
            _filter.Text = (string)_orders.Rows[0]["Product"];
            Smoke.Check(_source.Count > 0 && _source.Count < all, $"filtered to {_source.Count}");
            _statusFilter.SelectedItem = "Overdue";
            Smoke.Check(_grid.Rows.Cast<DataGridViewRow>().Where(r => !r.IsNewRow).All(r => (string)((DataRowView)r.DataBoundItem!)["Status"] == "Overdue"), "only overdue rows");
            _filter.Text = string.Empty;
            _statusFilter.SelectedIndex = 0;
            Smoke.Equal(all, _source.Count, "filter cleared");
        });
        smoke.Step("edit, validate, revert", () =>
        {
            _grid.CurrentCell = _grid.Rows[0].Cells["Quantity"];
            Smoke.Check(_grid.BeginEdit(true), "edit started");
            Smoke.Check(_grid.EditingControl is DataGridViewTextBoxEditingControl, "a text box editing control");
            _grid.EditingControl!.Text = "5000";

            // Leaving the cell validates it (EndEdit alone does not): the invalid quantity keeps the cell current.
            bool moved = true;
            try
            {
                _grid.CurrentCell = _grid.Rows[1].Cells["Quantity"];
            }
            catch (InvalidOperationException)
            {
                moved = false;
            }

            Smoke.Check(!moved && _grid.Rows[0].ErrorText.Length > 0, "an invalid quantity is rejected");
            _grid.CancelEdit();
            _grid.Rows[0].ErrorText = string.Empty;
            _grid.CurrentCell = _grid.Rows[0].Cells["Status"];
            Smoke.Check(_grid.BeginEdit(true) && _grid.EditingControl is DataGridViewComboBoxEditingControl { Items.Count: 5 }, "a combo box editing control");
            _grid.CancelEdit();
            _grid.EndEdit();
            DataRowView row = (DataRowView)_grid.Rows[0].DataBoundItem!;
            row["Quantity"] = 7;
            row.EndEdit();
            Smoke.Check(_orders.GetChanges() is not null, "a change is pending");
            _orders.RejectChanges();
            Smoke.Check(_orders.GetChanges() is null, "reverted");
        });
        smoke.Step("navigator add and delete", () =>
        {
            int count = _orders.Rows.Count;
            DataRowView added = (DataRowView)_source.AddNew()!;
            added["OrderId"] = 1;
            added["Customer"] = "New customer";
            added["Quantity"] = 1;
            added["UnitPrice"] = 1m;
            added["Discount"] = 0d;
            added["OrderDate"] = Context.Now;
            added["Status"] = "Open";
            added["Priority"] = false;
            _source.EndEdit();
            Smoke.Equal(count + 1, _orders.Rows.Count, "added");
            _source.RemoveAt(_source.Find("OrderId", 1));
            Smoke.Equal(count, _orders.Rows.Count, "deleted");
            _source.MoveFirst();
            _source.MoveLast();
            Smoke.Equal(_source.Count - 1, _source.Position, "last position");
        });
        smoke.Step("computed columns", () =>
        {
            int columns = _grid.Columns.Count;
            AddComputedColumn();
            Smoke.Equal(columns + 1, _grid.Columns.Count, "added");
            Smoke.Check(_grid.Rows[0].Cells[^1].Value is decimal, "computed value");
            RemoveLastColumn();
            Smoke.Equal(columns, _grid.Columns.Count, "removed");
        });
        smoke.Step("virtual grid: jump, edit, discard", () =>
        {
            _tabs.SelectedIndex = 1;
            Application.DoEvents();
            EnsureVirtualRows();
            Smoke.Equal(VirtualRows, _virtual.RowCount, "virtual rows");
            GoToVirtualRow(VirtualRows - 1);
            Smoke.Equal(VirtualRows - 1, _virtual.CurrentCell!.RowIndex, "last row");
            Smoke.Check(Convert.ToString(_virtual.Rows[VirtualRows - 1].Cells[0].Value)!.StartsWith("S-", StringComparison.Ordinal), "generated");
            _virtual.Rows[5].Cells[2].Value = 99.5;
            Smoke.Equal(99.5, (double)_virtual.Rows[5].Cells[2].Value!, "edit kept");
            _edits.Clear();
            GoToVirtualRow(0);
            _tabs.SelectedIndex = 2;
            Application.DoEvents();
        });
        smoke.Step("modern columns: add, promote, remove, sort", () =>
        {
            int count = _people.Count;
            AddPerson();
            Smoke.Equal(count + 1, _people.Count, "added");
            Person first = _people[0];
            int rating = first.Rating;
            RunPersonAction(first, "promote");
            Smoke.Equal(Math.Min(5, rating + 1), first.Rating, "promoted");
            RunPersonAction(first, "remove");
            Smoke.Equal(count, _people.Count, "removed");
            SortPeople();
            Smoke.Check(_people[0].Rating >= _people[^1].Rating, "sorted by rating");
            _tabs.SelectedIndex = 0;
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Application.ThemeChanged -= OnThemeChanged;
            _source.Dispose();
            _peopleSource.Dispose();
        }

        base.Dispose(disposing);
    }
}
