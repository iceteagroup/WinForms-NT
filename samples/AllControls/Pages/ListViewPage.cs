// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;

namespace AllControls.Pages;

/// <summary>ListView: thousands of items in every view with groups, sorting, check boxes and label editing; a virtual list of 100,000 items.</summary>
public sealed class ListViewPage : DemoPage
{
    private static readonly string[] s_kinds = ["doc", "sheet", "image", "music", "video", "file"];
    private static readonly string[] s_extensions = [".docx", ".xlsx", ".png", ".mp3", ".mp4", ".txt"];

    private readonly ListView _files = new() { Name = "FilesView", Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true, LabelEdit = true, AllowColumnReorder = true, HideSelection = false, ShowItemToolTips = true };
    private readonly ComboBox _view = new() { Name = "ViewCombo", DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    private readonly TextBox _search = new() { Name = "FileSearch", PlaceholderText = "Find (Enter)", Width = 130 };
    private readonly ListView _virtual = new() { Name = "VirtualView", Dock = DockStyle.Fill, View = View.Details, VirtualMode = true, FullRowSelect = true, GridLines = true, HideSelection = false };
    private readonly TextBox _virtualSearch = new() { Name = "VirtualSearch", PlaceholderText = "Go to #", Width = 110 };
    private readonly Dictionary<int, ListViewItem> _cache = [];
    private int[] _order = [];
    private int _sortColumn = -1;
    private SortOrder _sortOrder = SortOrder.None;
    private int _virtualSortColumn;
    private bool _virtualDescending;
    private int _created;

    public ListViewPage(DemoContext context) : base(context)
    {
        TabControl tabs = new() { Dock = DockStyle.Fill, Alignment = TabAlignment.Bottom, Name = "ListViewTabs" };
        TabPage items = new("Items in every view") { Padding = new Padding(4) };
        TabPage virtualPage = new($"Virtual mode ({VirtualCount:N0} items)") { Padding = new Padding(4) };
        items.Controls.Add(CreateFiles());
        virtualPage.Controls.Add(CreateVirtual());
        tabs.TabPages.AddRange([items, virtualPage]);
        Controls.Add(tabs);
    }

    private int VirtualCount => Context.Count(100_000, 1000);

    public override string Counts => $"Files: {_files.Items.Count:N0} in {_files.Groups.Count} groups, {_files.CheckedItems.Count} checked, {_files.SelectedItems.Count} selected — virtual: {_virtual.VirtualListSize:N0} items, {_cache.Count} cached";

    private Control CreateFiles()
    {
        Panel panel = new() { Dock = DockStyle.Fill };
        _files.SmallImageList = Icons.Small;
        _files.LargeImageList = Icons.Large;
        _files.TileSize = new Size(240, 48);
        _files.Columns.Add("Name", 220);
        _files.Columns.Add("Type", 80);
        _files.Columns.Add("Size", 90, HorizontalAlignment.Right);
        _files.Columns.Add("Modified", 130);
        _files.Columns.Add("Owner", 140);
        foreach (string kind in s_kinds)
        {
            _files.Groups.Add(kind, char.ToUpperInvariant(kind[0]) + kind[1..] + " files");
        }

        _files.BeginUpdate();
        Random random = new(21);
        int count = Context.Count(3000, 60);
        for (int i = 0; i < count; i++)
        {
            _files.Items.Add(CreateFileItem(random, i));
        }

        _files.EndUpdate();
        _files.ColumnClick += (s, e) => SortBy(e.Column);
        _files.ItemChecked += (s, e) => NotifyCounts();
        _files.SelectedIndexChanged += (s, e) => NotifyCounts();
        _files.AfterLabelEdit += (s, e) =>
        {
            if (e.Label is { Length: 0 })
            {
                e.CancelEdit = true;
                Context.Log("A name cannot be empty");
            }
            else if (e.Label is not null)
            {
                Context.Log($"Renamed to {e.Label}");
            }
        };
        _files.ItemActivate += (s, e) => Context.Log("Opened " + _files.FocusedItem?.Text);

        foreach (View view in Enum.GetValues<View>())
        {
            _view.Items.Add(view);
        }

        _view.SelectedItem = View.Details;
        _view.SelectedIndexChanged += (s, e) => _files.View = (View)_view.SelectedItem!;
        CheckBox groups = new() { Text = "Groups", Checked = true, AutoSize = true, Margin = new Padding(6, 6, 2, 2) };
        groups.CheckedChanged += (s, e) => _files.ShowGroups = groups.Checked;
        CheckBox checks = new() { Text = "Check boxes", AutoSize = true, Margin = new Padding(6, 6, 2, 2) };
        checks.CheckedChanged += (s, e) => _files.CheckBoxes = checks.Checked;
        CheckBox grid = new() { Text = "Grid lines", Checked = true, AutoSize = true, Margin = new Padding(6, 6, 2, 2) };
        grid.CheckedChanged += (s, e) => _files.GridLines = grid.Checked;
        _search.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                Find(_search.Text);
                e.SuppressKeyPress = true;
            }
        };

        panel.Controls.Add(_files);
        panel.Controls.Add(CommandBar(
            Caption("View:"), _view, groups, checks, grid, _search,
            Command("Add", (s, e) => AddFile(), "AddFile"),
            Command("Rename", (s, e) => _files.FocusedItem?.BeginEdit()),
            Command("Remove", (s, e) => RemoveSelected(), "RemoveFiles"),
            Command("Add column", (s, e) => AddColumn(), "AddColumn"),
            Command("Auto size", (s, e) => _files.AutoResizeColumns(ColumnHeaderAutoResizeStyle.ColumnContent))));
        return panel;
    }

    private ListViewItem CreateFileItem(Random random, int index)
    {
        int kind = random.Next(s_kinds.Length);
        string name = $"{DemoData.Pick(random, DemoData.Words)}-{DemoData.Pick(random, DemoData.Words)}-{index + 1:0000}{s_extensions[kind]}";
        long size = (long)(Math.Pow(10, 2 + random.NextDouble() * 6));
        DateTime modified = new DateTime(2025, 1, 1).AddMinutes(random.Next(0, 600_000));
        ListViewItem item = new([name, s_kinds[kind], FormatSize(size), modified.ToString("yyyy-MM-dd HH:mm"), $"{DemoData.Pick(random, DemoData.FirstNames)} {DemoData.Pick(random, DemoData.LastNames)}"], s_kinds[kind])
        {
            Group = _files.Groups[s_kinds[kind]],
            Tag = (size, modified),
            ToolTipText = $"{name}\n{FormatSize(size)}",
        };
        if (index % 17 == 0)
        {
            item.ForeColor = Color.Firebrick;
        }

        return item;
    }

    private static string FormatSize(long size) => size switch
    {
        < 1024 => $"{size} B",
        < 1024 * 1024 => $"{size / 1024.0:0.0} KB",
        _ => $"{size / 1024.0 / 1024.0:0.0} MB",
    };

    /// <summary>Sorts by a column (click again to reverse); sizes and dates sort by value.</summary>
    public void SortBy(int column)
    {
        _sortOrder = column == _sortColumn && _sortOrder == SortOrder.Ascending ? SortOrder.Descending : SortOrder.Ascending;
        _sortColumn = column;
        _files.ListViewItemSorter = new FileComparer(column, _sortOrder);
        _files.Sort();
        Context.Log($"Sorted by {_files.Columns[column].Text} ({_sortOrder})");
    }

    private sealed class FileComparer(int column, SortOrder order) : IComparer
    {
        public int Compare(object? x, object? y)
        {
            ListViewItem a = (ListViewItem)x!, b = (ListViewItem)y!;
            int result = column switch
            {
                2 when a.Tag is (long sa, DateTime) && b.Tag is (long sb, DateTime) => sa.CompareTo(sb),
                3 when a.Tag is (long, DateTime da) && b.Tag is (long, DateTime db) => da.CompareTo(db),
                _ => string.Compare(column < a.SubItems.Count ? a.SubItems[column].Text : string.Empty, column < b.SubItems.Count ? b.SubItems[column].Text : string.Empty, StringComparison.CurrentCulture),
            };
            return order == SortOrder.Descending ? -result : result;
        }
    }

    public ListViewItem AddFile()
    {
        ListViewItem item = CreateFileItem(new Random(1000 + ++_created), _files.Items.Count);
        item.Text = $"new-file-{_created}{s_extensions[Array.IndexOf(s_kinds, item.ImageKey)]}";
        _files.Items.Insert(0, item);
        _files.SelectedItems.Clear();
        item.Selected = item.Focused = true;
        item.EnsureVisible();
        NotifyCounts();
        return item;
    }

    private void RemoveSelected()
    {
        _files.BeginUpdate();
        foreach (ListViewItem item in _files.SelectedItems.Cast<ListViewItem>().ToArray())
        {
            _files.Items.Remove(item);
        }

        _files.EndUpdate();
        NotifyCounts();
    }

    private void AddColumn()
    {
        ColumnHeader header = _files.Columns.Add($"Extra {_files.Columns.Count - 4}", 90);
        foreach (ListViewItem item in _files.Items)
        {
            while (item.SubItems.Count < _files.Columns.Count - 1)
            {
                item.SubItems.Add(string.Empty);
            }

            item.SubItems.Add((item.Index % 10).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        Context.Log("Added the column " + header.Text);
    }

    /// <summary>Selects the first item whose name contains the text (after the focused item).</summary>
    public ListViewItem? Find(string text)
    {
        if (text.Length == 0)
        {
            return null;
        }

        int start = _files.FocusedItem is { } focused ? focused.Index + 1 : 0;
        ListViewItem? found = _files.Items.Cast<ListViewItem>().Skip(start).Concat(_files.Items.Cast<ListViewItem>().Take(start))
            .FirstOrDefault(i => i.Text.Contains(text, StringComparison.CurrentCultureIgnoreCase));
        if (found is not null)
        {
            _files.SelectedItems.Clear();
            found.Selected = found.Focused = true;
            found.EnsureVisible();
        }

        Context.Log(found is null ? $"\"{text}\" not found" : $"Found {found.Text}");
        return found;
    }

    // Virtual mode -------------------------------------------------------------------------------------------------

    private Control CreateVirtual()
    {
        Panel panel = new() { Dock = DockStyle.Fill };
        _virtual.SmallImageList = Icons.Small;
        _virtual.Columns.Add("#", 80, HorizontalAlignment.Right);
        _virtual.Columns.Add("Customer", 200);
        _virtual.Columns.Add("City", 140);
        _virtual.Columns.Add("Amount", 100, HorizontalAlignment.Right);
        _virtual.Columns.Add("Date", 110);
        _order = [.. Enumerable.Range(0, VirtualCount)];
        _virtual.VirtualListSize = VirtualCount;
        _virtual.RetrieveVirtualItem += (s, e) => e.Item = GetVirtualItem(e.ItemIndex);
        _virtual.CacheVirtualItems += (s, e) =>
        {
            // Keep only the rows around the view (a small cache).
            if (_cache.Count > 2000)
            {
                _cache.Clear();
            }

            for (int i = e.StartIndex; i <= e.EndIndex; i++)
            {
                GetVirtualItem(i);
            }
        };
        _virtual.SearchForVirtualItem += (s, e) =>
        {
            if (int.TryParse(e.Text?.TrimStart('#'), out int number))
            {
                e.Index = Array.IndexOf(_order, number - 1);
            }
        };
        _virtual.ColumnClick += (s, e) => SortVirtual(e.Column);
        _virtual.SelectedIndexChanged += (s, e) => NotifyCounts();
        _virtualSearch.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                GoToVirtual(_virtualSearch.Text);
                e.SuppressKeyPress = true;
            }
        };
        panel.Controls.Add(_virtual);
        panel.Controls.Add(CommandBar(
            _virtualSearch,
            Command("Go", (s, e) => GoToVirtual(_virtualSearch.Text)),
            Command("Top", (s, e) => _virtual.EnsureVisible(0)),
            Command("Bottom", (s, e) => _virtual.EnsureVisible(_virtual.VirtualListSize - 1)),
            Command("Shrink by 1,000", (s, e) => ResizeVirtual(-1000)),
            Command("Grow by 1,000", (s, e) => ResizeVirtual(1000)),
            Caption("Click a column to sort; rows are generated on demand.")));
        return panel;
    }

    /// <summary>The row of an original index, generated from the index alone (no storage).</summary>
    private static (string Customer, string City, decimal Amount, DateTime Date) Row(int original)
    {
        Random random = new(original * 7919 + 13);
        return (DemoData.Company(random), DemoData.Pick(random, DemoData.Cities).Name, Math.Round((decimal)(random.NextDouble() * 9999), 2), new DateTime(2020, 1, 1).AddDays(random.Next(0, 2400)));
    }

    private ListViewItem GetVirtualItem(int index)
    {
        if (_cache.TryGetValue(index, out ListViewItem? item))
        {
            return item;
        }

        int original = index < _order.Length ? _order[index] : index;
        var row = Row(original);
        item = new ListViewItem([$"{original + 1:N0}", row.Customer, row.City, row.Amount.ToString("N2"), row.Date.ToString("yyyy-MM-dd")], original % 7 == 0 ? "star" : "box");
        _cache[index] = item;
        return item;
    }

    private void SortVirtual(int column)
    {
        _virtualDescending = column == _virtualSortColumn && !_virtualDescending;
        _virtualSortColumn = column;
        Func<int, IComparable> key = column switch
        {
            1 => i => Row(i).Customer,
            2 => i => Row(i).City,
            3 => i => Row(i).Amount,
            4 => i => Row(i).Date,
            _ => i => i,
        };
        IComparable[] keys = [.. _order.Select(key)];
        int[] order = [.. _order];
        Array.Sort(keys, order);
        if (_virtualDescending)
        {
            Array.Reverse(order);
        }

        _order = order;
        _cache.Clear();
        _virtual.Invalidate();
        Context.Log($"Virtual list sorted by {_virtual.Columns[column].Text}{(_virtualDescending ? " (descending)" : string.Empty)}");
    }

    private void ResizeVirtual(int delta)
    {
        int size = Math.Max(0, _virtual.VirtualListSize + delta);
        _order = size <= _order.Length ? _order[..size] : [.. _order, .. Enumerable.Range(_order.Length, size - _order.Length)];
        _cache.Clear();
        _virtual.VirtualListSize = size;
        NotifyCounts();
    }

    private void GoToVirtual(string text)
    {
        ListViewItem? item = _virtual.FindItemWithText(text.Trim());
        if (item is not null)
        {
            _virtual.SelectedIndices.Clear();
            _virtual.SelectedIndices.Add(item.Index);
            _virtual.EnsureVisible(item.Index);
            Context.Log($"Row {text} is at index {item.Index}");
        }
    }

    public override void RunSmoke(Smoke smoke)
    {
        smoke.Step("every view", () =>
        {
            foreach (View view in Enum.GetValues<View>())
            {
                _view.SelectedItem = view;
                Application.DoEvents();
                Smoke.Equal(view, _files.View, "view");
            }

            _view.SelectedItem = View.Details;
        });
        smoke.Step("sort by size both ways", () =>
        {
            SortBy(2);
            long first = ((ValueTuple<long, DateTime>)_files.Items[0].Tag!).Item1;
            long last = ((ValueTuple<long, DateTime>)_files.Items[^1].Tag!).Item1;
            Smoke.Check(first <= last, "ascending sizes");
            SortBy(2);
            Smoke.Check(((ValueTuple<long, DateTime>)_files.Items[0].Tag!).Item1 >= ((ValueTuple<long, DateTime>)_files.Items[^1].Tag!).Item1, "descending sizes");
        });
        smoke.Step("add, find, edit label, remove", () =>
        {
            int count = _files.Items.Count;
            ListViewItem added = AddFile();
            Smoke.Equal(count + 1, _files.Items.Count, "added");
            Smoke.Check(Find("new-file") is not null, "found");
            added.Text = "renamed.txt";
            Smoke.Equal("renamed.txt", _files.Items[added.Index].Text, "renamed");
            RemoveSelected();
            Smoke.Equal(count, _files.Items.Count, "removed");
        });
        smoke.Step("check boxes and groups", () =>
        {
            _files.CheckBoxes = true;
            _files.Items[0].Checked = true;
            _files.Items[1].Checked = true;
            Smoke.Equal(2, _files.CheckedItems.Count, "checked");
            _files.CheckBoxes = false;
            _files.ShowGroups = false;
            Application.DoEvents();
            _files.ShowGroups = true;
            Smoke.Equal(s_kinds.Length, _files.Groups.Count, "groups");
        });
        smoke.Step("add a column", () =>
        {
            int columns = _files.Columns.Count;
            AddColumn();
            Smoke.Equal(columns + 1, _files.Columns.Count, "columns");
            Smoke.Equal(columns + 1, _files.Items[0].SubItems.Count, "sub-items");
        });
        smoke.Step("virtual list: scroll, sort, find, resize", () =>
        {
            Smoke.Equal(VirtualCount, _virtual.VirtualListSize, "virtual size");
            _virtual.EnsureVisible(VirtualCount / 2);
            Smoke.Check(_virtual.Items[VirtualCount - 1].Text.Length > 0, "the last item is generated");
            SortVirtual(3);
            decimal a = decimal.Parse(_virtual.Items[0].SubItems[3].Text), b = decimal.Parse(_virtual.Items[1].SubItems[3].Text);
            Smoke.Check(a <= b, "sorted by amount");
            SortVirtual(0);
            Smoke.Equal("1", _virtual.Items[0].Text, "sorted by number");
            GoToVirtual("42");
            Smoke.Equal(41, _virtual.SelectedIndices[0], "found row 42");
            ResizeVirtual(-500);
            Smoke.Equal(VirtualCount - 500, _virtual.VirtualListSize, "shrunk");
            ResizeVirtual(500);
            Smoke.Check(_cache.Count <= 2001, "the cache stays small");
        });
    }
}
