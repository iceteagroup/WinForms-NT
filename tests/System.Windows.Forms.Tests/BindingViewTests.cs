using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace System.Windows.Forms.Tests;

public class BindingViewTests : HeadlessTest
{
    private enum Status { Open, Closed }

    private sealed class Address
    {
        public string? City { get; set; }
    }

    private sealed class Person : INotifyPropertyChanged
    {
        private int _age;
        private string? _name;
        public event PropertyChangedEventHandler? PropertyChanged;
        public string? Name { get => _name; set { _name = value; PropertyChanged?.Invoke(this, new(nameof(Name))); } }
        public int Age { get => _age; set { _age = value; PropertyChanged?.Invoke(this, new(nameof(Age))); } }
        public Status Status { get; set; }
        public DateTime? Born { get; set; }
        public Address? Address { get; set; }
    }

    private static Person[] People() =>
    [
        new() { Name = "Cid", Age = 40, Address = new() { City = "Rome" } },
        new() { Name = "Ada", Age = 36, Status = Status.Closed, Born = new(1990, 1, 1) },
        new() { Name = "Bob", Age = 20, Address = new() { City = "Paris" } },
        new() { Name = "Dan", Age = 36 },
    ];

    private static string Names(BindingView<Person> view) => string.Concat(view.Select(person => person.Name![0]));

    /// <summary>Applies the events to a copy, as a bound control does.</summary>
    private sealed class Mirror
    {
        private readonly BindingView<Person> _view;
        private readonly List<Person> _items;
        public List<ListChangedType> Events { get; } = [];

        public Mirror(BindingView<Person> view)
        {
            _view = view;
            _items = [.. view];
            view.ListChanged += (sender, e) =>
            {
                Events.Add(e.ListChangedType);
                switch (e.ListChangedType)
                {
                    case ListChangedType.ItemAdded:
                        _items.Insert(e.NewIndex, view[e.NewIndex]);
                        break;
                    case ListChangedType.ItemDeleted:
                        _items.RemoveAt(e.NewIndex);
                        break;
                    case ListChangedType.ItemMoved:
                        Person moved = view[e.NewIndex];
                        _items.RemoveAt(e.OldIndex);
                        _items.Insert(e.NewIndex, moved);
                        break;
                    case ListChangedType.ItemChanged:
                        _items[e.NewIndex] = view[e.NewIndex];
                        break;
                    case ListChangedType.Reset:
                        _items.Clear();
                        _items.AddRange(view);
                        break;
                }

                Check();
            };
        }

        public void Check() => Assert.Equal(_view, _items);
    }

    [Fact]
    public void Sort_IsStable_AndLeavesTheListAlone()
    {
        List<Person> people = [.. People()];
        using BindingView<Person> view = new(people);
        view.ApplySort("Age");
        Assert.Equal("BADC", Names(view));
        view.ApplySort("Age", ListSortDirection.Descending);
        Assert.Equal("CADB", Names(view));
        view.ApplySort("Address.City");
        Assert.Equal("ADBC", Names(view));
        view.RemoveSort();
        Assert.Equal("CABD", Names(view));
        Assert.Equal("Cid", people[0].Name);
        Assert.Throws<ArgumentException>(() => view.ApplySort("Nothing"));
    }

    [Theory]
    [InlineData("Age > 30", "CAD")]
    [InlineData("Name LIKE 'A%' OR Name = 'Bob'", "AB")]
    [InlineData("Status = 'Open' AND Age = 36", "D")]
    [InlineData("Born IS NOT NULL", "A")]
    [InlineData("[Address.City] = 'Rome'", "C")]
    [InlineData("", "CABD")]
    public void Filter_Expression(string filter, string expected)
    {
        using BindingView<Person> view = new(People()) { Filter = filter };
        Assert.Equal(expected, Names(view));
        view.RemoveFilter();
        Assert.Equal("CABD", Names(view));
    }

    [Fact]
    public void Filter_Invalid_KeepsTheOldOne()
    {
        using BindingView<Person> view = new(People()) { Filter = "Age > 36" };
        Assert.ThrowsAny<Exception>(() => view.Filter = "Age >");
        Assert.ThrowsAny<Exception>(() => view.Filter = "Nothing = 1");
        Assert.Equal("Age > 36", view.Filter);
        Assert.Equal("C", Names(view));
    }

    public static TheoryData<bool> Lists => [true, false];

    [Theory]
    [MemberData(nameof(Lists))]
    public void Changes_KeepTheOrderAndTheFilter(bool observable)
    {
        IList<Person> people = observable ? new ObservableCollection<Person>(People()) : new BindingList<Person>([.. People()]);
        using BindingView<Person> view = new(people) { ItemFilter = person => person.Age < 100 };
        view.ApplySort("Name");
        Mirror mirror = new(view);

        people.Add(new Person { Name = "Bea", Age = 1 });
        Assert.Equal("ABBCD", Names(view));
        people[0].Name = "Zoe";
        Assert.Equal("ABBDZ", Names(view));
        people[1].Age = 100;
        Assert.Equal("BBDZ", Names(view));
        people[1].Age = 50;
        Assert.Equal("ABBDZ", Names(view));
        people.RemoveAt(2);
        Assert.Equal("ABDZ", Names(view));
        people[0] = new Person { Name = "Cid" };
        Assert.Equal("ABCD", Names(view));
        Assert.DoesNotContain(ListChangedType.Reset, mirror.Events);
        people.Clear();
        Assert.Empty(view);
    }

    [Theory]
    [MemberData(nameof(Lists))]
    public void Unsorted_FollowsTheOrderOfTheList(bool observable)
    {
        IList<Person> people = observable ? new ObservableCollection<Person>(People()) : new List<Person>(People());
        using BindingView<Person> view = new(people) { ItemFilter = person => person.Name != "Ada" };
        Mirror mirror = new(view);
        view.Insert(1, new Person { Name = "Eve" });
        Assert.Equal("CEBD", Names(view));
        Assert.Equal("CAEBD", string.Concat(people.Select(person => person.Name![0])));
        view.RemoveAt(0);
        view.Add(new Person { Name = "Fay" });
        Assert.Equal("EBDF", Names(view));
        view[1] = new Person { Name = "Gus" };
        Assert.Equal("EGDF", Names(view));
        (people as ObservableCollection<Person>)?.Move(1, 4);
        Assert.Equal(observable ? "GDFE" : "EGDF", Names(view));
        view.Clear();
        Assert.Equal("Ada", Assert.Single(people).Name);
        Assert.DoesNotContain(ListChangedType.Reset, mirror.Events);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void AddNew_StaysLastUntilItIsCommitted(int kind)
    {
        IList<Person> people = kind switch
        {
            0 => new BindingList<Person>([.. People()]),
            1 => new ObservableCollection<Person>(People()),
            _ => new List<Person>(People()),
        };
        using BindingView<Person> view = new(people) { Filter = "Age < 100 AND Name IS NOT NULL" };
        view.ApplySort("Name");
        Mirror mirror = new(view);

        Person added = view.AddNew();
        Assert.Same(added, view[4]);
        added.Name = "Abe";
        Assert.Same(added, view[4]);
        view.EndNew(4);
        Assert.Equal("Abe", view[0].Name);

        view.AddNew();
        view.CancelNew(5);
        Assert.Equal(5, view.Count);
        Assert.Equal(5, people.Count);
        mirror.Check();
    }

    [Fact]
    public void Grid_SortsByHeaderClick_AlsoANestedColumn()
    {
        List<Person> people = [.. People()];
        using Form form = new();
        DataGridView grid = new() { Size = new(600, 200), AllowUserToAddRows = false };
        form.Controls.Add(grid);
        form.Show();
        grid.DataSource = new BindingSource { DataSource = new BindingView<Person>(people) };
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "City", DataPropertyName = "Address.City" });
        Assert.Equal("Rome", grid.Rows[0].Cells["City"].Value);

        grid.Sort(grid.Columns["Name"]!, ListSortDirection.Descending);
        Assert.Equal("Dan", grid.Rows[0].Cells["Name"].Value);
        Assert.Equal(SortOrder.Descending, grid.Columns["Name"]!.HeaderCell.SortGlyphDirection);
        grid.Sort(grid.Columns["City"]!, ListSortDirection.Descending);
        Assert.Equal("Rome", grid.Rows[0].Cells["City"].Value);

        grid.DataSource = new BindingList<Person>(people);
        Assert.Throws<InvalidOperationException>(() => grid.Sort(grid.Columns["City"]!, ListSortDirection.Descending));
    }

    [Fact]
    public void Grid_EditMovesTheRow_WhenItIsCommitted()
    {
        BindingList<Person> people = [.. People()];
        using Form form = new();
        DataGridView grid = new() { Size = new(600, 200) };
        form.Controls.Add(grid);
        form.Show();
        using BindingView<Person> view = new(people);
        view.ApplySort("Name");
        grid.DataSource = view;
        grid.CurrentCell = grid.Rows[0].Cells["Name"];
        grid.BeginEdit(true);
        grid.EditingControl!.Text = "Zoe";
        grid.EndEdit();
        Assert.Equal("BCDZ", Names(view));
        Assert.Equal("Zoe", grid.CurrentCell!.Value);
        Assert.Equal(["Bob", "Cid", "Dan", "Zoe"], grid.Rows.Cast<DataGridViewRow>().Take(4).Select(row => row.Cells["Name"].Value));

        // The row for new items.
        grid.CurrentCell = grid.Rows[4].Cells["Name"];
        grid.BeginEdit(true);
        grid.EditingControl!.Text = "Abe";
        grid.NotifyCurrentCellDirty(true);
        grid.EndEdit();
        grid.CurrentCell = grid.Rows[1].Cells["Name"];
        Assert.Equal("ABCDZ", Names(view));
        Assert.Equal(6, grid.Rows.Count);
        Assert.Equal("Abe", grid.Rows[0].Cells["Name"].Value);
    }

    [Fact]
    public void BindingSource_SortFilterFind()
    {
        using BindingSource source = new() { DataSource = new BindingView<Person>(People()), Sort = "Age DESC, Name", Filter = "Age < 40" };
        Assert.Equal(["Ada", "Dan", "Bob"], source.Cast<Person>().Select(person => person.Name));
        Assert.Equal(2, source.Find("Name", "Bob"));
        Assert.Equal(-1, source.Find("Name", "Cid"));
        source.Sort = "[Address.City]";
        Assert.Equal("Bob", ((Person)source[2]!).Name);
        source.RemoveFilter();
        Assert.Equal(4, source.Count);
    }

    [Fact]
    public void AList_DoesNotKeepTheView()
    {
        ObservableCollection<Person> people = [.. People()];
        BindingList<Person> bindingList = [.. People()];
        WeakReference[] views = Create();
        for (int i = 0; i < 10 && views.Any(view => view.IsAlive); i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.DoesNotContain(views, view => view.IsAlive);
        GC.KeepAlive(people);
        GC.KeepAlive(bindingList);

        [MethodImpl(MethodImplOptions.NoInlining)]
        WeakReference[] Create() => [new(new BindingView<Person>(people)), new(new BindingView<Person>(bindingList))];
    }
}
