// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Data;
using System.Runtime.CompilerServices;

namespace System.Windows.Forms.Tests;

/// <summary>Lists that raise CollectionChanged, and the position of the current item when a list changes.</summary>
public class CollectionBindingTests : HeadlessTest
{
    private sealed class Item(string name) : INotifyPropertyChanged
    {
        private string _name = name;

        public event PropertyChangedEventHandler? PropertyChanged;

        public string Name
        {
            get => _name;
            set
            {
                _name = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
            }
        }

        [Browsable(false)]
        public int HandlerCount => PropertyChanged?.GetInvocationList().Length ?? 0;
    }

    // Has a change event for its property instead of INotifyPropertyChanged.
    private sealed class ClassicItem
    {
        private string _name = "";

        public event EventHandler? NameChanged;

        public string Name
        {
            get => _name;
            set
            {
                _name = value;
                NameChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private sealed class MovableList : BindingList<Item>
    {
        public void Move(int oldIndex, int newIndex)
        {
            RaiseListChangedEvents = false;
            Item item = this[oldIndex];
            RemoveAt(oldIndex);
            Insert(newIndex, item);
            RaiseListChangedEvents = true;
            OnListChanged(new ListChangedEventArgs(ListChangedType.ItemMoved, newIndex, oldIndex));
        }
    }

    // Adds several items with one event, as the range collections of MVVM libraries do.
    private sealed class RangeCollection : ObservableCollection<Item>
    {
        public void AddRange(params Item[] items)
        {
            int index = Count;
            foreach (Item item in items)
            {
                Items.Add(item);
            }

            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, (IList)items, index));
        }
    }

    private static ObservableCollection<Item> CreateItems(string names) => [.. names.Select(name => new Item(name.ToString()))];

    private static string Names(IEnumerable items) => string.Concat(items.Cast<Item>().Select(item => item.Name));

    private static string Shown(Control control) => control switch
    {
        DataGridView grid => string.Concat(grid.Rows.Cast<DataGridViewRow>().Select(row => row.Cells[0].FormattedValue)),
        ListControl list => string.Concat(((IList)((dynamic)list).Items).Cast<object>().Select(list.GetItemText)),
        _ => throw new ArgumentException(null, nameof(control)),
    };

    private static Control CreateControl(Type type) => type == typeof(DataGridView)
        ? new DataGridView { AllowUserToAddRows = false }
        : (Control)Activator.CreateInstance(type)!;

    private static void Bind(Control control, object dataSource)
    {
        if (control is ListControl list)
        {
            list.DisplayMember = nameof(Item.Name);
            list.DataSource = dataSource;
        }
        else
        {
            ((DataGridView)control).DataSource = dataSource;
        }
    }

    public static TheoryData<Type, bool> BoundControls => new()
    {
        { typeof(DataGridView), false },
        { typeof(DataGridView), true },
        { typeof(ListBox), false },
        { typeof(ListBox), true },
        { typeof(ComboBox), false },
        { typeof(ComboBox), true },
        { typeof(CheckedListBox), false },
    };

    [Theory]
    [MemberData(nameof(BoundControls))]
    public void ObservableCollection_Changes_AreShown(Type controlType, bool useBindingSource)
    {
        ObservableCollection<Item> items = CreateItems("abc");
        using Form form = new();
        using BindingSource bindingSource = new();
        Control control = CreateControl(controlType);
        form.Controls.Add(control);
        form.Show();
        if (useBindingSource)
        {
            bindingSource.DataSource = items;
        }

        Bind(control, useBindingSource ? bindingSource : items);
        Assert.Equal("abc", Shown(control));

        items.Add(new Item("d"));
        Assert.Equal("abcd", Shown(control));
        items.Insert(0, new Item("e"));
        Assert.Equal("eabcd", Shown(control));
        items.RemoveAt(1);
        Assert.Equal("ebcd", Shown(control));
        items[1] = new Item("f");
        Assert.Equal("efcd", Shown(control));
        items.Move(0, 3);
        Assert.Equal("fcde", Shown(control));
        items[0].Name = "g";
        Assert.Equal("gcde", Shown(control));
        items[2].Name = "h";
        Assert.Equal("gche", Shown(control));
        items.Clear();
        Assert.Equal("", Shown(control));
        items.Add(new Item("i"));
        Assert.Equal("i", Shown(control));
    }

    [Fact]
    public void ReadOnlyObservableCollection_Changes_AreShown()
    {
        ObservableCollection<Item> items = CreateItems("ab");
        using Form form = new();
        DataGridView grid = new() { AllowUserToAddRows = false };
        form.Controls.Add(grid);
        form.Show();
        grid.DataSource = new ReadOnlyObservableCollection<Item>(items);

        items.Insert(1, new Item("c"));

        Assert.Equal("acb", Shown(grid));
    }

    [Fact]
    public void RangeOfItems_ResetsTheList()
    {
        RangeCollection items = [new Item("a")];
        using BindingSource bindingSource = new() { DataSource = items };
        List<ListChangedType> events = [];
        bindingSource.ListChanged += (_, e) => events.Add(e.ListChangedType);

        items.AddRange(new Item("b"), new Item("c"));
        items[2].Name = "d";

        Assert.Equal([ListChangedType.Reset, ListChangedType.ItemChanged], events);
    }

    [Fact]
    public void BindingSource_OwnChanges_RaiseListChangedOnce()
    {
        ObservableCollection<Item> items = CreateItems("ab");
        using BindingSource bindingSource = new() { DataSource = items };
        List<string> events = [];
        bindingSource.ListChanged += (_, e) => events.Add($"{e.ListChangedType} {e.NewIndex}");

        bindingSource.Add(new Item("c"));
        bindingSource.Insert(0, new Item("d"));
        bindingSource.RemoveAt(1);
        bindingSource[0] = new Item("e");
        bindingSource.Clear();

        Assert.Equal(["ItemAdded 2", "ItemAdded 0", "ItemDeleted 1", "ItemChanged 0", "Reset -1"], events);
        Assert.Same(items, bindingSource.List);
    }

    [Fact]
    public void BindingSource_ItemChange_RaisesListChangedOnce()
    {
        ObservableCollection<Item> items = CreateItems("abc");
        using BindingSource bindingSource = new() { DataSource = items, Position = 1 };
        List<string> events = [];
        bindingSource.ListChanged += (_, e) => events.Add($"{e.ListChangedType} {e.NewIndex}");

        items[1].Name = "current";
        items[2].Name = "other";
        bindingSource.Position = 2;
        items[1].Name = "other";
        items[2].Name = "current";

        Assert.Equal(["ItemChanged 1", "ItemChanged 2", "ItemChanged 1", "ItemChanged 2"], events);
    }

    [Fact]
    public void BindingSource_ItemWithChangeEvents_StillReportsTheCurrentItem()
    {
        ObservableCollection<ClassicItem> items = [new(), new()];
        using BindingSource bindingSource = new() { DataSource = items };
        int changes = 0;
        bindingSource.ListChanged += (_, _) => changes++;

        items[0].Name = "a";

        Assert.Equal(1, changes);
    }

    [Fact]
    public void BindingSource_CancelNew_RemovesTheNewItem()
    {
        ObservableCollection<ClassicItem> items = [new()];
        using BindingSource bindingSource = new() { DataSource = items };

        object? added = bindingSource.AddNew();
        Assert.Same(added, items[1]);
        Assert.Equal(1, bindingSource.Position);
        bindingSource.CancelEdit();

        Assert.Single(items);
        Assert.Equal(0, bindingSource.Position);
    }

    [Fact]
    public void BindingSource_InsertWhileAddingNew_KeepsBothItems()
    {
        ObservableCollection<ClassicItem> items = [new()];
        using BindingSource bindingSource = new() { DataSource = items };
        object? added = bindingSource.AddNew();
        ClassicItem inserted = new();

        items.Insert(0, inserted);
        Assert.Same(added, bindingSource.Current);
        bindingSource.CancelEdit();

        Assert.Equal(3, items.Count);
        Assert.Same(inserted, items[0]);
        Assert.Same(added, items[2]);
    }

    [Fact]
    public void ItemsAreReleased_WhenRemovedOrUnbound()
    {
        ObservableCollection<Item> items = CreateItems("abc");
        Item twice = items[1];
        Item removed = items[2];
        items.Add(twice);
        using BindingSource bindingSource = new() { DataSource = items };

        items.Remove(removed);
        Assert.Equal(0, removed.HandlerCount);
        items.RemoveAt(1);
        Assert.Equal(1, twice.HandlerCount);

        bindingSource.DataSource = null;
        Assert.All(items, item => Assert.Equal(0, item.HandlerCount));
    }

    [Fact]
    public void Collection_DoesNotKeepTheBindingAlive()
    {
        ObservableCollection<Item> items = CreateItems("ab");
        WeakReference manager = BindAndForget(items);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.False(manager.IsAlive);
        items.Add(new Item("c"));
        Assert.All(items, item => Assert.Equal(0, item.HandlerCount));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference BindAndForget(object list) => new(new BindingContext()[list]);

    [Fact]
    public void ChangesOnAnotherThread_AreShownOnTheThreadOfTheControl()
    {
        ObservableCollection<Item> items = CreateItems("ab");
        using Form form = new();
        DataGridView grid = new() { AllowUserToAddRows = false };
        form.Controls.Add(grid);
        form.Show();
        grid.DataSource = items;
        List<int> threads = [];
        grid.DataBindingComplete += (_, _) => threads.Add(Environment.CurrentManagedThreadId);

        Thread worker = new(() =>
        {
            items.Add(new Item("c"));
            items.RemoveAt(0);
            items[0].Name = "d";
        });
        worker.Start();
        worker.Join();
        Assert.Empty(threads);
        Application.DoEvents();

        Assert.Equal("dc", Shown(grid));
        Assert.All(threads, thread => Assert.Equal(Environment.CurrentManagedThreadId, thread));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ItemInserted_BeforeTheCurrentItem_KeepsUnsavedText(bool observable)
    {
        IList<Item> items = observable ? CreateItems("ABC") : new BindingList<Item>(CreateItems("ABC"));
        using Form form = new();
        using BindingSource bindingSource = new() { DataSource = items };
        TextBox textBox = new();
        textBox.DataBindings.Add("Text", bindingSource, nameof(Item.Name), true, DataSourceUpdateMode.OnValidation);
        form.Controls.Add(textBox);
        form.Show();
        bindingSource.Position = 1;
        int positionChanges = 0;
        bindingSource.PositionChanged += (_, _) => positionChanges++;

        textBox.Text = "x";
        items.Insert(0, new Item("N"));

        Assert.Equal("NAxC", Names(items));
        Assert.Equal("x", textBox.Text);
        Assert.Equal(2, bindingSource.Position);
        Assert.Equal(1, positionChanges);
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(1, 2)]
    [InlineData(3, 2)]
    [InlineData(4, 2)]
    [InlineData(0, 4)]
    [InlineData(4, 0)]
    [InlineData(2, 0)]
    [InlineData(2, 4)]
    public void ItemMoved_KeepsTheCurrentItemAndUnsavedText(int oldIndex, int newIndex)
    {
        MovableList items = [.. CreateItems("abcde")];
        using Form form = new();
        using BindingSource bindingSource = new() { DataSource = items };
        TextBox textBox = new();
        textBox.DataBindings.Add("Text", bindingSource, nameof(Item.Name), true, DataSourceUpdateMode.OnValidation);
        form.Controls.Add(textBox);
        form.Show();
        bindingSource.Position = 2;
        Item current = (Item)bindingSource.Current!;

        textBox.Text = "x";
        items.Move(oldIndex, newIndex);
        bindingSource.EndEdit();

        Assert.Same(current, bindingSource.Current);
        Assert.Equal("x", current.Name);
        Assert.Equal("abdex", string.Concat(Names(items).Order()));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(4, 3)]
    public void ItemMoved_OnOneSideOfTheCurrentItem_DoesNotChangeThePosition(int oldIndex, int newIndex)
    {
        MovableList items = [.. CreateItems("abcde")];
        using BindingSource bindingSource = new() { DataSource = items, Position = 2 };
        bool positionChanged = false;
        bindingSource.PositionChanged += (_, _) => positionChanged = true;

        items.Move(oldIndex, newIndex);

        Assert.Same(items[2], bindingSource.Current);
        Assert.False(positionChanged);
    }

    private static (Form Form, TextBox TextBox) ShowTextBox(BindingSource bindingSource, string member, DataSourceUpdateMode mode = DataSourceUpdateMode.OnValidation)
    {
        Form form = new();
        TextBox textBox = new();
        textBox.DataBindings.Add("Text", bindingSource, member, true, mode);
        form.Controls.Add(textBox);
        form.Show();
        return (form, textBox);
    }

    public static TheoryData<string, bool, string> ChangesOfOtherItems
    {
        get
        {
            TheoryData<string, bool, string> data = [];
            foreach (bool observable in new[] { false, true })
            {
                data.Add("append", observable, "abxdeN");
                data.Add("insert after", observable, "abxNde");
                data.Add("remove before", observable, "bxde");
                data.Add("remove after", observable, "abxd");
            }

            data.Add("move before", true, "baxde");
            data.Add("move after", true, "abxed");
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(ChangesOfOtherItems))]
    public void OtherItemsChange_UnsavedTextStays(string change, bool observable, string expected)
    {
        IList<Item> items = observable ? CreateItems("abcde") : new BindingList<Item>(CreateItems("abcde"));
        using BindingSource bindingSource = new() { DataSource = items, Position = 2 };
        (Form form, TextBox textBox) = ShowTextBox(bindingSource, nameof(Item.Name));
        using Form _ = form;
        Item current = items[2];

        textBox.Text = "x";
        switch (change)
        {
            case "append":
                items.Add(new Item("N"));
                break;
            case "insert after":
                items.Insert(3, new Item("N"));
                break;
            case "remove before":
                items.RemoveAt(0);
                break;
            case "remove after":
                items.RemoveAt(4);
                break;
            case "move before":
                ((ObservableCollection<Item>)items).Move(0, 1);
                break;
            case "move after":
                ((ObservableCollection<Item>)items).Move(4, 3);
                break;
        }

        Assert.Equal("x", textBox.Text);
        Assert.Same(current, bindingSource.Current);
        bindingSource.EndEdit();
        Assert.Equal(expected, Names(items));
    }

    [Fact]
    public void PlainList_ChangedThroughTheBindingSource_UnsavedTextStays()
    {
        List<Item> items = [.. CreateItems("abc")];
        using BindingSource bindingSource = new() { DataSource = items, Position = 1 };
        (Form form, TextBox textBox) = ShowTextBox(bindingSource, nameof(Item.Name));
        using Form _ = form;

        textBox.Text = "x";
        bindingSource.Add(new Item("d"));
        bindingSource.RemoveAt(0);

        Assert.Equal("x", textBox.Text);
        bindingSource.EndEdit();
        Assert.Equal("xcd", Names(items));
    }

    [Fact]
    public void DataTable_RowsAddedAndRemoved_UnsavedTextStays()
    {
        DataTable table = new();
        table.Columns.Add("Name");
        table.Rows.Add("a");
        table.Rows.Add("b");
        table.Rows.Add("c");
        using BindingSource bindingSource = new() { DataSource = table, Position = 1 };
        (Form form, TextBox textBox) = ShowTextBox(bindingSource, "Name");
        using Form _ = form;

        textBox.Text = "x";
        table.Rows.Add("d");
        Assert.Equal("x", textBox.Text);
        table.Rows.RemoveAt(0);
        Assert.Equal("x", textBox.Text);
        bindingSource.EndEdit();

        Assert.Equal(["x", "c", "d"], table.Rows.Cast<DataRow>().Select(row => (string)row["Name"]));
    }

    [Fact]
    public void ItemsAddedAsRangeOrOnAnotherThread_UnsavedTextStays()
    {
        RangeCollection items = [new Item("a"), new Item("b")];
        using BindingSource bindingSource = new() { DataSource = items, Position = 1 };
        (Form form, TextBox textBox) = ShowTextBox(bindingSource, nameof(Item.Name));
        using Form _ = form;

        textBox.Text = "x";
        items.AddRange(new Item("c"), new Item("d"));
        Assert.Equal("x", textBox.Text);
        Thread worker = new(() => items.Add(new Item("e")));
        worker.Start();
        worker.Join();
        Application.DoEvents();
        Assert.Equal("x", textBox.Text);
        bindingSource.EndEdit();

        Assert.Equal("axcde", Names(items));
    }

    [Fact]
    public void IncompleteNumber_StaysWhileTyping()
    {
        DataTable table = new();
        table.Columns.Add("Price", typeof(decimal));
        table.Rows.Add(1m);
        using BindingSource bindingSource = new() { DataSource = table };
        (Form form, TextBox textBox) = ShowTextBox(bindingSource, "Price", DataSourceUpdateMode.OnPropertyChanged);
        using Form _ = form;

        textBox.Text = "2-";
        table.Rows.Add(5m);

        Assert.Equal("2-", textBox.Text);
    }

    [Fact]
    public void CurrentItemRemovedOrReplaced_UnsavedTextIsDiscarded()
    {
        ObservableCollection<Item> items = CreateItems("abcd");
        using BindingSource bindingSource = new() { DataSource = items, Position = 1 };
        (Form form, TextBox textBox) = ShowTextBox(bindingSource, nameof(Item.Name));
        using Form _ = form;

        textBox.Text = "x";
        items.RemoveAt(1);
        Assert.Equal("c", textBox.Text);

        textBox.Text = "x";
        items[1] = new Item("e");
        Assert.Equal("e", textBox.Text);

        textBox.Text = "x";
        items.Clear();
        Assert.Equal("", textBox.Text);
        items.Add(new Item("f"));
        Assert.Equal("f", textBox.Text);
        bindingSource.EndEdit();
        Assert.Equal("f", Names(items));
    }

    [Fact]
    public void ResetBindingsAndCancelEdit_StillDiscardUnsavedText()
    {
        using BindingSource bindingSource = new() { DataSource = CreateItems("ab") };
        (Form form, TextBox textBox) = ShowTextBox(bindingSource, nameof(Item.Name));
        using Form _ = form;

        textBox.Text = "x";
        bindingSource.ResetBindings(false);
        Assert.Equal("a", textBox.Text);

        textBox.Text = "x";
        bindingSource.CancelEdit();
        Assert.Equal("a", textBox.Text);
    }

    private static DataView CreateSortedView()
    {
        DataTable table = new();
        table.Columns.Add("Key", typeof(int));
        for (int i = 0; i < 5; i++)
        {
            table.Rows.Add(i * 10);
        }

        return new DataView(table) { Sort = "Key" };
    }

    [Fact]
    public void SortedDataView_RowMovesPastTheCurrentRow_KeepsTheCurrentRow()
    {
        DataView view = CreateSortedView();
        using BindingSource bindingSource = new() { DataSource = view, Position = 2 };

        view.Table!.Rows[0]["Key"] = 25;

        Assert.Equal(20, ((DataRowView)bindingSource.Current!)["Key"]);
    }

    [Fact]
    public void SortedDataView_EditOfTheKey_MovesTheRowAndKeepsItCurrent()
    {
        DataView view = CreateSortedView();
        using Form form = new();
        using BindingSource bindingSource = new() { DataSource = view, Position = 1 };
        TextBox textBox = new();
        textBox.DataBindings.Add("Text", bindingSource, "Key", true, DataSourceUpdateMode.OnValidation);
        form.Controls.Add(textBox);
        form.Show();

        textBox.Text = "35";
        bindingSource.EndEdit();

        Assert.Equal([0, 20, 30, 35, 40], view.Cast<DataRowView>().Select(row => (int)row["Key"]));
        Assert.Equal(35, ((DataRowView)bindingSource.Current!)["Key"]);
        Assert.Equal("35", textBox.Text);

        // Leaving the row while its edit moves it.
        textBox.Text = "5";
        bindingSource.MoveLast();
        Assert.Equal([0, 5, 20, 30, 40], view.Cast<DataRowView>().Select(row => (int)row["Key"]));
        Assert.Equal(40, ((DataRowView)bindingSource.Current!)["Key"]);
        Assert.Equal("40", textBox.Text);
    }

    // The fixes that dotnet/winforms made after the port.

    [Fact]
    public void BindingMemberInfo_EqualValues_HaveEqualHashCodes()
    {
        BindingMemberInfo first = new("Customer.Name");
        BindingMemberInfo second = new("customer.name");

        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
    }

    [Fact]
    public void BindingNavigator_ReplacedAddNewItem_IsReleased()
    {
        using BindingSource bindingSource = new() { DataSource = new BindingList<ClassicItem> { new() } };
        using BindingNavigator navigator = new(bindingSource);
        ToolStripItem oldItem = navigator.AddNewItem!;
        using ToolStripButton newItem = new();
        navigator.AddNewItem = newItem;

        oldItem.Enabled = false;
        navigator.Validate();
        bindingSource.ResetBindings(false);

        Assert.True(newItem.Enabled);
    }

    private sealed class Choice : INotifyPropertyChanged
    {
        private bool _first = true;
        private bool _second;

        public event PropertyChangedEventHandler? PropertyChanged;

        public bool First
        {
            get => _first;
            set
            {
                _first = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(First)));
            }
        }

        public bool Second
        {
            get => _second;
            set
            {
                _second = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Second)));
            }
        }
    }

    [Fact]
    public void GroupedRadioButtons_BoundOnPropertyChanged_UpdateBothValues()
    {
        Choice choice = new();
        using Form form = new();
        RadioButton first = new();
        RadioButton second = new();
        first.DataBindings.Add("Checked", choice, nameof(Choice.First), true, DataSourceUpdateMode.OnPropertyChanged);
        second.DataBindings.Add("Checked", choice, nameof(Choice.Second), true, DataSourceUpdateMode.OnPropertyChanged);
        form.Controls.Add(first);
        form.Controls.Add(second);
        form.Show();

        second.Checked = true;

        Assert.True(choice.Second);
        Assert.False(choice.First);
        Assert.True(second.Checked);
        Assert.False(first.Checked);
    }
}
