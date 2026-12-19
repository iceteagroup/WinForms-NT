// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace AllControls.Pages;

/// <summary>ListBox (thousands of items: add, remove, move, sort, filter; owner drawn; multi-column), CheckedListBox and ComboBox in every style.</summary>
public sealed class ListsPage : DemoPage
{
    private readonly List<string> _all;
    private readonly ListBox _list = new() { Name = "PeopleList", Dock = DockStyle.Fill, SelectionMode = SelectionMode.MultiExtended, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 20 };
    private readonly TextBox _filter = new() { Name = "ListFilter", PlaceholderText = "Filter", Width = 120 };
    private readonly CheckBox _sorted = new() { Text = "Sorted", AutoSize = true, Margin = new Padding(6, 6, 2, 2) };
    private readonly CheckedListBox _checked = new() { Name = "DepartmentChecks", Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
    private readonly ListBox _multiColumn = new() { Name = "MultiColumnList", Dock = DockStyle.Fill, MultiColumn = true, ColumnWidth = 110, IntegralHeight = false };
    private readonly ComboBox _simple = new() { Name = "SimpleCombo", DropDownStyle = ComboBoxStyle.Simple, Height = 120, Dock = DockStyle.Top };
    private readonly ComboBox _dropDown = new() { Name = "ProductCombo", DropDownStyle = ComboBoxStyle.DropDown, AutoCompleteMode = AutoCompleteMode.SuggestAppend, AutoCompleteSource = AutoCompleteSource.ListItems, Dock = DockStyle.Top, MaxDropDownItems = 12 };
    private readonly ComboBox _dropDownList = new() { Name = "CityCombo", DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top, DisplayMember = nameof(City.Name), ValueMember = nameof(City.Country) };
    private readonly ComboBox _colors = new() { Name = "ColorCombo", DropDownStyle = ComboBoxStyle.DropDownList, DrawMode = DrawMode.OwnerDrawFixed, Dock = DockStyle.Top, ItemHeight = 20 };
    private readonly Label _comboStatus = new() { Dock = DockStyle.Top, Height = 40, Name = "ComboStatus" };
    private int _added;

    public ListsPage(DemoContext context) : base(context)
    {
        Random random = new(5);
        _all = [.. Enumerable.Range(0, Context.Count(5000, 100)).Select(i => $"{DemoData.Pick(random, DemoData.FirstNames)} {DemoData.Pick(random, DemoData.LastNames)} #{i + 1:0000}")];

        TableLayoutPanel table = new() { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2, Name = "ListsGrid" };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        GroupBox list = CreateListBox();
        table.Controls.Add(list, 0, 0);
        table.SetRowSpan(list, 2);
        table.Controls.Add(CreateCheckedList(), 1, 0);
        table.Controls.Add(CreateMultiColumn(), 1, 1);
        GroupBox combos = CreateCombos();
        table.Controls.Add(combos, 2, 0);
        table.SetRowSpan(combos, 2);
        Controls.Add(table);
        ApplyFilter();
        Load += (s, e) => UpdateComboStatus();
    }

    public override string Counts => $"ListBox: {_list.Items.Count:N0} of {_all.Count:N0} items, {_list.SelectedIndices.Count} selected — checked departments: {_checked.CheckedItems.Count}";

    private GroupBox CreateListBox()
    {
        GroupBox box = Section("ListBox (owner drawn, multi-select, thousands of items)", DockStyle.Fill);
        _list.DrawItem += (s, e) =>
        {
            if (e.Index < 0)
            {
                return;
            }

            e.DrawBackground();
            string text = (string)_list.Items[e.Index];
            Image icon = Icons.Small.Images[e.Index % 3 == 0 ? "users" : "user"]!;
            e.Graphics.DrawImage(icon, e.Bounds.X + 2, e.Bounds.Y + (e.Bounds.Height - 16) / 2, 16, 16);
            Rectangle textBounds = Rectangle.FromLTRB(e.Bounds.X + 22, e.Bounds.Y, e.Bounds.Right, e.Bounds.Bottom);
            TextRenderer.DrawText(e.Graphics, text, e.Font, textBounds, e.ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            e.DrawFocusRectangle();
        };
        _list.SelectedIndexChanged += (s, e) => NotifyCounts();
        _list.DoubleClick += (s, e) => Context.Log("Double-clicked " + _list.SelectedItem);
        _filter.TextChanged += (s, e) => ApplyFilter();
        _sorted.CheckedChanged += (s, e) => ApplyFilter();
        box.Controls.Add(_list);
        box.Controls.Add(CommandBar(
            _filter, _sorted,
            Command("Add", (s, e) => AddItem(), "AddItem"),
            Command("Remove", (s, e) => RemoveSelected(), "RemoveItems"),
            Command("Up", (s, e) => MoveItem(-1), "MoveUp"),
            Command("Down", (s, e) => MoveItem(1), "MoveDown"),
            Command("Select all", (s, e) => SelectAll()),
            Command("Reset", (s, e) => { _filter.Text = string.Empty; ApplyFilter(); })));
        return box;
    }

    private GroupBox CreateCheckedList()
    {
        GroupBox box = Section("CheckedListBox", DockStyle.Fill);
        foreach (string department in DemoData.Departments)
        {
            _checked.Items.Add(department, department.Length % 2 == 0);
        }

        _checked.SetItemCheckState(2, CheckState.Indeterminate);
        _checked.ItemCheck += (s, e) => BeginInvoke(NotifyCounts);
        box.Controls.Add(_checked);
        box.Controls.Add(CommandBar(
            Command("All", (s, e) => SetAllChecked(true), "CheckAll"),
            Command("None", (s, e) => SetAllChecked(false), "CheckNone"),
            Command("Add", (s, e) => _checked.Items.Add("Department " + (_checked.Items.Count + 1), true))));
        return box;
    }

    private GroupBox CreateMultiColumn()
    {
        GroupBox box = Section("MultiColumn ListBox", DockStyle.Fill);
        _multiColumn.Items.AddRange([.. DemoData.Products.OrderBy(p => p, StringComparer.CurrentCulture)]);
        box.Controls.Add(_multiColumn);
        return box;
    }

    private GroupBox CreateCombos()
    {
        GroupBox box = Section("ComboBox: every style", DockStyle.Fill);
        Panel stack = new() { Dock = DockStyle.Fill, AutoScroll = true };

        // DropDown with AutoComplete over thousands of entries.
        Random random = new(9);
        _dropDown.BeginUpdate();
        foreach (string product in Enumerable.Range(0, Context.Count(4000, 100)).Select(i => $"{DemoData.Products[i % DemoData.Products.Length]} ({DemoData.Pick(random, DemoData.Categories)}, lot {i + 1})"))
        {
            _dropDown.Items.Add(product);
        }

        _dropDown.EndUpdate();
        _dropDown.SelectedIndex = 0;

        // DropDownList bound to objects (DisplayMember/ValueMember).
        _dropDownList.DataSource = DemoData.Cities.OrderBy(c => c.Name, StringComparer.CurrentCulture).ToList();
        _dropDownList.SelectedIndexChanged += (s, e) => UpdateComboStatus();

        // Simple: always-open list with an edit field.
        _simple.Items.AddRange(DemoData.Departments);
        _simple.SelectedIndex = 0;

        // Owner drawn colors.
        foreach (KnownColor known in new[] { KnownColor.Firebrick, KnownColor.DarkOrange, KnownColor.Gold, KnownColor.SeaGreen, KnownColor.SteelBlue, KnownColor.MediumPurple, KnownColor.HotPink, KnownColor.SlateGray })
        {
            _colors.Items.Add(Color.FromKnownColor(known));
        }

        _colors.DrawItem += (s, e) =>
        {
            e.DrawBackground();
            if (e.Index >= 0)
            {
                Color color = (Color)_colors.Items[e.Index]!;
                using SolidBrush brush = new(color);
                e.Graphics.FillRectangle(brush, e.Bounds.X + 3, e.Bounds.Y + 3, 24, e.Bounds.Height - 6);
                TextRenderer.DrawText(e.Graphics, color.Name, e.Font, new Point(e.Bounds.X + 32, e.Bounds.Y + 2), e.ForeColor);
            }
        };
        _colors.SelectedIndex = 4;
        foreach (ComboBox combo in new[] { _simple, _dropDown, _colors })
        {
            combo.SelectedIndexChanged += (s, e) => UpdateComboStatus();
        }

        stack.Controls.Add(_comboStatus);
        stack.Controls.Add(_colors);
        stack.Controls.Add(Caption("Owner drawn (DrawMode.OwnerDrawFixed):"));
        stack.Controls.Add(_simple);
        stack.Controls.Add(Caption("Simple:"));
        stack.Controls.Add(_dropDownList);
        stack.Controls.Add(Caption("DropDownList (DataSource, DisplayMember, ValueMember):"));
        stack.Controls.Add(_dropDown);
        stack.Controls.Add(Caption($"DropDown with AutoComplete ({_dropDown.Items.Count:N0} items):"));
        foreach (Control label in stack.Controls.OfType<Label>())
        {
            label.Dock = DockStyle.Top;
        }

        box.Controls.Add(stack);
        UpdateComboStatus();
        return box;
    }

    private void UpdateComboStatus()
        => _comboStatus.Text = $"City: {_dropDownList.Text} ({_dropDownList.SelectedValue}); color: {(_colors.SelectedItem is Color c ? c.Name : "-")}; department: {_simple.Text}";

    /// <summary>Rebuilds the visible items from the master list with the filter and the sort order.</summary>
    private void ApplyFilter()
    {
        IEnumerable<string> items = _all.Where(i => _filter.Text.Length == 0 || i.Contains(_filter.Text, StringComparison.CurrentCultureIgnoreCase));
        if (_sorted.Checked)
        {
            items = items.OrderBy(i => i, StringComparer.CurrentCulture);
        }

        _list.BeginUpdate();
        _list.Items.Clear();
        _list.Items.AddRange([.. items]);
        _list.EndUpdate();
        NotifyCounts();
    }

    private void AddItem()
    {
        string item = $"New person {++_added}";
        _all.Insert(0, item);
        ApplyFilter();
        int index = _list.Items.IndexOf(item);
        if (index >= 0)
        {
            _list.ClearSelected();
            _list.SelectedIndex = index;
        }

        Context.Log("Added " + item);
    }

    private void RemoveSelected()
    {
        string[] selected = [.. _list.SelectedItems.Cast<string>()];
        foreach (string item in selected)
        {
            _all.Remove(item);
            _list.Items.Remove(item);
        }

        Context.Log($"Removed {selected.Length} item(s)");
        NotifyCounts();
    }

    /// <summary>Moves the selected item up or down (in the master list too).</summary>
    private void MoveItem(int delta)
    {
        int index = _list.SelectedIndex;
        int target = index + delta;
        if (index < 0 || target < 0 || target >= _list.Items.Count || _sorted.Checked)
        {
            return;
        }

        string item = (string)_list.Items[index];
        string other = (string)_list.Items[target];
        _list.Items[index] = other;
        _list.Items[target] = item;
        int a = _all.IndexOf(item), b = _all.IndexOf(other);
        (_all[a], _all[b]) = (_all[b], _all[a]);
        _list.ClearSelected();
        _list.SelectedIndex = target;
    }

    private void SelectAll()
    {
        _list.BeginUpdate();
        for (int i = 0; i < _list.Items.Count; i++)
        {
            _list.SetSelected(i, true);
        }

        _list.EndUpdate();
        NotifyCounts();
    }

    private void SetAllChecked(bool value)
    {
        for (int i = 0; i < _checked.Items.Count; i++)
        {
            _checked.SetItemChecked(i, value);
        }

        NotifyCounts();
    }

    public override void RunSmoke(Smoke smoke)
    {
        smoke.Step("filter and reset", () =>
        {
            int all = _list.Items.Count;
            Smoke.Equal(_all.Count, all, "all items listed");
            string name = _all[0].Split(' ')[0];
            try
            {
                _filter.Text = name;
                Smoke.Check(_list.Items.Count > 0 && _list.Items.Count < all, $"filtered to {_list.Items.Count}");
                Smoke.Check(_list.Items.Cast<string>().All(i => i.Contains(name, StringComparison.CurrentCultureIgnoreCase)), "matches only");
            }
            finally
            {
                _filter.Text = string.Empty;
            }

            Smoke.Equal(all, _list.Items.Count, "reset");
        });
        smoke.Step("add, move, remove", () =>
        {
            int count = _list.Items.Count;
            AddItem();
            Smoke.Equal(count + 1, _list.Items.Count, "added");
            Smoke.Equal(0, _list.SelectedIndex, "the new item is selected");
            MoveItem(1);
            Smoke.Equal(1, _list.SelectedIndex, "moved down");
            Smoke.Check(((string)_list.Items[1]).StartsWith("New person", StringComparison.Ordinal), "the item moved");
            MoveItem(-1);
            Smoke.Equal(0, _list.SelectedIndex, "moved up");
            RemoveSelected();
            Smoke.Equal(count, _list.Items.Count, "removed");
        });
        smoke.Step("sort", () =>
        {
            _sorted.Checked = true;
            string[] items = [.. _list.Items.Cast<string>()];
            Smoke.Check(items.SequenceEqual(items.OrderBy(i => i, StringComparer.CurrentCulture)), "sorted");
            _sorted.Checked = false;
        });
        smoke.Step("select all", () =>
        {
            SelectAll();
            Smoke.Equal(_list.Items.Count, _list.SelectedIndices.Count, "all selected");
            _list.ClearSelected();
        });
        smoke.Step("check all and none", () =>
        {
            SetAllChecked(true);
            Smoke.Equal(_checked.Items.Count, _checked.CheckedItems.Count, "all checked");
            SetAllChecked(false);
            Smoke.Equal(0, _checked.CheckedItems.Count, "none checked");
        });
        smoke.Step("combo boxes", () =>
        {
            _dropDownList.SelectedIndex = 3;
            Smoke.Check(_comboStatus.Text.Contains(_dropDownList.Text, StringComparison.Ordinal), "status follows the selection");
            Smoke.Equal(((City)_dropDownList.SelectedItem!).Country, (string)_dropDownList.SelectedValue!, "ValueMember");
            int found = _dropDown.FindString("Chai");
            Smoke.Check(found >= 0, "FindString");
            _dropDown.SelectedIndex = found;
            Smoke.Check(_dropDown.Text.StartsWith("Chai", StringComparison.Ordinal), "selected");
            _dropDown.DroppedDown = true;
            Application.DoEvents();
            _dropDown.DroppedDown = false;
            _colors.SelectedIndex = 0;
            _simple.Text = "Custom";
            Smoke.Equal("Custom", _simple.Text, "free text in the simple combo");
        });
    }
}
