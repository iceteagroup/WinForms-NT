using System.Collections;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Dynamic;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace System.Windows.Forms.Tests;

/// <summary>Data sources that are not an <see cref="IList"/>, and lists of items without properties of their own.</summary>
public class DataSourceTests : HeadlessTest
{
    private class Person
    {
        public string? Name { get; set; }
        public int Age { get; set; }
        public HashSet<Pet>? Pets { get; set; }
    }

    private sealed class Employee : Person
    {
        public string? Company { get; set; }
    }

    private sealed class Pet
    {
        public string? Nick { get; set; }
    }

    private struct Point3
    {
        public int X { get; set; }
        public string? Label { get; set; }
    }

    private interface INamed
    {
        string? Name { get; set; }
    }

    private interface ITeacher : INamed
    {
        int Room { get; set; }
    }

    private sealed class Teacher : ITeacher
    {
        public string? Name { get; set; }
        public int Room { get; set; }
    }

    /// <summary>Implements only <see cref="IList{T}"/>.</summary>
    private class PlainList<T>(params T[] items) : IList<T>
    {
        protected List<T> Items { get; } = [.. items];
        public virtual T this[int index] { get => Items[index]; set => Items[index] = value; }
        public int Count => Items.Count;
        public bool IsReadOnly => false;
        public void Add(T item) => Insert(Count, item);
        public virtual void Clear() => Items.Clear();
        public bool Contains(T item) => Items.Contains(item);
        public void CopyTo(T[] array, int arrayIndex) => Items.CopyTo(array, arrayIndex);
        public IEnumerator<T> GetEnumerator() => Items.GetEnumerator();
        public int IndexOf(T item) => Items.IndexOf(item);
        public virtual void Insert(int index, T item) => Items.Insert(index, item);
        public bool Remove(T item)
        {
            int index = IndexOf(item);
            if (index >= 0)
            {
                RemoveAt(index);
            }

            return index >= 0;
        }

        public virtual void RemoveAt(int index) => Items.RemoveAt(index);
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class LiveList<T>(params T[] items) : PlainList<T>(items), INotifyCollectionChanged
    {
        public event NotifyCollectionChangedEventHandler? CollectionChanged;
        public override void Insert(int index, T item)
        {
            base.Insert(index, item);
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Add, item, index));
        }

        public override void RemoveAt(int index)
        {
            T item = this[index];
            base.RemoveAt(index);
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Remove, item, index));
        }

        public override T this[int index]
        {
            get => base[index];
            set
            {
                T old = base[index];
                base[index] = value;
                CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Replace, value, old, index));
            }
        }

        public override void Clear()
        {
            base.Clear();
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Reset));
        }

        public void Move(int from, int to)
        {
            T item = Items[from];
            Items.RemoveAt(from);
            Items.Insert(to, item);
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Move, item, to, from));
        }
    }

    private sealed class LiveSet<T> : IEnumerable<T>, INotifyCollectionChanged
    {
        private readonly HashSet<T> _items = [];
        public event NotifyCollectionChangedEventHandler? CollectionChanged;
        public bool HasListeners => CollectionChanged is not null;
        public void Add(T item)
        {
            _items.Add(item);
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Add, item));
        }

        public void Remove(T item)
        {
            _items.Remove(item);
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Remove, item));
        }

        public IEnumerator<T> GetEnumerator() => _items.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private static Person[] People() => [new() { Name = "Ada", Age = 36 }, new() { Name = "Bob", Age = 20 }];

    private static DataGridView Grid(Form form, object? source)
    {
        DataGridView grid = new() { AllowUserToAddRows = false, Size = new(300, 200) };
        form.Controls.Add(grid);
        form.Show();
        grid.DataSource = source;
        return grid;
    }

    private static string?[] Column(DataGridView grid, string name)
        => [.. grid.Rows.Cast<DataGridViewRow>().Select(row => row.Cells[name].Value?.ToString())];

    private static string?[] Texts(ListControl list, IList items) => [.. items.Cast<object>().Select(list.GetItemText)];

    public static TheoryData<string> Kinds => ["IList", "IReadOnlyList", "HashSet", "Queue", "LinkedList", "Bag", "Values", "Query", "Queryable", "Iterator"];

    private static IEnumerable Source(string kind) => kind switch
    {
        "IList" => new PlainList<Person>(People()),
        "IReadOnlyList" => new ReadOnlyOnly<Person>(People()),
        "HashSet" => new HashSet<Person>(People()),
        "Queue" => new Queue<Person>(People()),
        "LinkedList" => new LinkedList<Person>(People()),
        "Bag" => new ConcurrentQueue<Person>(People()),
        "Values" => People().ToDictionary(person => person.Name!).Values,
        "Query" => People().Where(person => person.Age > 0),
        "Queryable" => People().AsQueryable().Where(person => person.Age > 0),
        _ => Iterate(),
    };

    private static IEnumerable<Person> Iterate()
    {
        foreach (Person person in People())
        {
            yield return person;
        }
    }

    private sealed class ReadOnlyOnly<T>(T[] items) : IReadOnlyList<T>
    {
        public T this[int index] => items[index];
        public int Count => items.Length;
        public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)items).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => items.GetEnumerator();
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Sequence_ShowsInGridAndLists(string kind)
    {
        IEnumerable source = Source(kind);
        using Form form = new();
        DataGridView grid = Grid(form, source);
        ListBox list = new() { DisplayMember = "Name", DataSource = source };
        ComboBox combo = new() { DisplayMember = "Name", ValueMember = "Age", DataSource = source };
        form.Controls.Add(list);
        form.Controls.Add(combo);

        Assert.Same(source, grid.DataSource);
        Assert.Equal(["Ada", "Bob"], Column(grid, "Name"));
        Assert.Equal(["Ada", "Bob"], Texts(list, list.Items));
        Assert.Same(source, list.DataSource);
        combo.SelectedValue = 20;
        Assert.Equal(1, combo.SelectedIndex);

        using BindingSource binding = new() { DataSource = source };
        Assert.Equal(2, binding.Count);
        grid.DataSource = binding;
        Assert.Equal(["Ada", "Bob"], Column(grid, "Name"));
    }

    [Fact]
    public void Dictionary_ShowsKeysAndValues()
    {
        using Form form = new();
        DataGridView grid = Grid(form, new Dictionary<int, string> { [1] = "one", [2] = "two" });
        Assert.Equal(["Key", "Value"], grid.Columns.Cast<DataGridViewColumn>().Select(column => column.Name));
        Assert.Equal(["one", "two"], Column(grid, "Value"));
    }

    [Fact]
    public void NotASequence_IsStillRefused()
    {
        using ListBox list = new();
        Assert.Throws<ArgumentException>(() => list.DataSource = "text");
        Assert.Throws<ArgumentException>(() => list.DataSource = new object());
        Assert.Throws<ArgumentException>(() => new DataGridViewComboBoxCell().DataSource = "text");
    }

    [Fact]
    public void Query_SetAgain_IsReadAgain()
    {
        List<Person> people = [.. People()];
        IEnumerable<Person> query = people.Where(person => person.Age > 30);
        using Form form = new();
        DataGridView grid = Grid(form, query);
        Assert.Single(grid.Rows);

        people.Add(new Person { Name = "Cid", Age = 50 });
        grid.DataSource = null;
        grid.DataSource = query;
        Assert.Equal(["Ada", "Cid"], Column(grid, "Name"));
    }

    [Fact]
    public void EmptySet_HasColumnsAndNoRows()
    {
        using BindingSource binding = new() { DataSource = new HashSet<Person>() };
        Assert.Empty(binding);
        Assert.NotNull(binding.GetItemProperties(null)["Name"]);
        using BindingSource query = new() { DataSource = Iterate().Where(person => person.Age > 100) };
        Assert.Empty(query);
        using Form form = new();
        DataGridView grid = Grid(form, new HashSet<Person>());
        Assert.Empty(grid.Rows);
        Assert.NotNull(grid.Columns["Age"]);
    }

    [Fact]
    public void NullAndDerivedItems_UseTheDeclaredType()
    {
        using BindingSource withNull = new() { DataSource = new Queue<Person?>([null, new Person { Name = "Ada" }]) };
        Assert.Equal(2, withNull.Count);
        using BindingSource derived = new() { DataSource = new Queue<Person>([new Employee { Name = "Eve" }, new Person { Name = "Ada" }]) };
        Assert.Equal(2, derived.Count);
        Assert.IsAssignableFrom<BindingList<Person>>(derived.List);

        // As before: all the items are employees.
        using BindingSource employees = new() { DataSource = new Queue<Person>([new Employee { Name = "Eve" }]) };
        Assert.NotNull(employees.GetItemProperties(null)["Company"]);
    }

    [Fact]
    public void LiveList_IsFollowed()
    {
        LiveList<string> source = new("a", "b", "c");
        using Form form = new();
        ListBox list = new() { DataSource = source };
        form.Controls.Add(list);
        form.Show();
        using BindingSource binding = new() { DataSource = source };

        void Check()
        {
            Assert.Equal(source, list.Items.Cast<string>());
            Assert.Equal(source, binding.Cast<string>());
        }

        Check();
        source.Insert(1, "x");
        Check();
        source.RemoveAt(0);
        Check();
        source[0] = "y";
        Check();
        source.Move(0, 2);
        Check();
        source.Clear();
        Check();
        source.Add("z");
        Check();
    }

    [Fact]
    public void WritableList_GetsTheChanges()
    {
        foreach (PlainList<Person> source in new[] { new PlainList<Person>(People()), new LiveList<Person>(People()) })
        {
            using BindingSource binding = new() { DataSource = source };
            ((Person)binding.AddNew()!).Name = "Cid";
            binding.EndEdit();
            Assert.Equal(3, source.Count);
            Assert.Equal(3, binding.Count);
            binding.RemoveAt(0);
            Assert.Equal(["Bob", "Cid"], source.Select(person => person.Name));
            Assert.Equal(2, binding.Count);
        }

        PlainList<Person> plain = new(People());
        using BindingSource reset = new() { DataSource = plain };
        plain.RemoveAt(0);
        reset.ResetBindings(false);
        Assert.Single(reset);
    }

    [Fact]
    public void LiveSet_IsFollowed_AlsoFromAWorkerThread()
    {
        LiveSet<string> source = ["a", "b"];
        using Form form = new();
        ListBox list = new() { DataSource = source };
        DataGridView grid = Grid(form, null);
        form.Controls.Add(list);
        grid.DataSource = source;
        source.Add("c");
        source.Remove("a");
        Assert.Equal(["b", "c"], list.Items.Cast<string>());
        Assert.Equal(2, grid.Rows.Count);

        Thread worker = new(() =>
        {
            source.Add("d");
            source.Remove("b");
        });
        worker.Start();
        worker.Join();
        Assert.Equal(["b", "c"], list.Items.Cast<string>());
        Application.DoEvents();
        Assert.Equal(["c", "d"], list.Items.Cast<string>());
        Assert.Equal(2, grid.Rows.Count);

        list.DataSource = null;
        grid.DataSource = null;
        Assert.False(source.HasListeners);
    }

    [Fact]
    public void MasterDetail_SetProperty()
    {
        BindingList<Person> people =
        [
            new() { Name = "Ada", Pets = [] },
            new() { Name = "Bob", Pets = [new() { Nick = "Rex" }, new() { Nick = "Tom" }] },
            new() { Name = "Cid" },
        ];
        using BindingSource master = new() { DataSource = people };
        using BindingSource detail = new(master, "Pets");
        Assert.Empty(detail);
        Assert.NotNull(detail.GetItemProperties(null)["Nick"]);
        master.Position = 1;
        Assert.Equal(["Rex", "Tom"], detail.Cast<Pet>().Select(pet => pet.Nick));
        master.Position = 2;
        Assert.Empty(detail);
    }

    [Fact]
    public void ComboBoxColumn_TakesASet()
    {
        using Form form = new();
        DataGridView grid = Grid(form, null);
        HashSet<Person> choices = [.. People()];
        grid.Columns.Add(new DataGridViewComboBoxColumn { Name = "Who", DataSource = choices, DisplayMember = "Name", ValueMember = "Age" });
        grid.Rows.Add((object)20);
        Assert.Equal("Bob", grid.Rows[0].Cells[0].FormattedValue);
    }

    private static List<ExpandoObject> Expandos()
    {
        dynamic first = new ExpandoObject();
        first.Name = "Ada";
        first.Age = 36;
        dynamic second = new ExpandoObject();
        second.Name = "Bob";
        second.City = "Rome";
        return [first, second];
    }

    [Fact]
    public void KeyedItems_HaveAColumnPerKey()
    {
        object[] sources =
        [
            Expandos(),
            new List<Dictionary<string, object>> { new() { ["Name"] = "Ada", ["Age"] = 36 }, new() { ["Name"] = "Bob", ["City"] = "Rome" } },
            JsonNode.Parse("""[{"Name":"Ada","Age":36},{"Name":"Bob","City":"Rome"}]""")!,
        ];

        foreach (object source in sources)
        {
            using Form form = new();
            DataGridView grid = Grid(form, source);
            Assert.Equal(["Name", "Age", "City"], grid.Columns.Cast<DataGridViewColumn>().Select(column => column.Name));
            Assert.Equal(["Ada", "Bob"], Column(grid, "Name"));
            Assert.Equal(["36", null], Column(grid, "Age"));

            grid.Rows[0].Cells["Name"].Value = "Eve";
            using BindingSource binding = new() { DataSource = source };
            using TextBox box = new();
            form.Controls.Add(box);
            box.DataBindings.Add("Text", binding, "Name");
            Assert.Equal("Eve", box.Text);
            box.Text = "Zoe";
            binding.EndEdit();
            ListBox list = new() { DisplayMember = "Name", DataSource = source };
            form.Controls.Add(list);
            Assert.Equal(["Zoe", "Bob"], Texts(list, list.Items));
        }
    }

    [Fact]
    public void KeyedItems_EmptyList_BindsAnyKey()
    {
        using Form form = new();
        BindingList<ExpandoObject> source = [];
        using BindingSource binding = new() { DataSource = source };
        TextBox box = new();
        form.Controls.Add(box);
        form.Show();
        box.DataBindings.Add("Text", binding, "Name");
        source.Add(Expandos()[0]);
        Assert.Equal("Ada", box.Text);
        ((IDictionary<string, object?>)source[0])["Name"] = "Eve";
        Assert.Equal("Eve", box.Text);
    }

    [Fact]
    public void Structs_AreWrittenBack()
    {
        List<Point3> points = [new() { X = 1, Label = "a" }, new() { X = 2, Label = "b" }];
        using Form form = new();
        DataGridView grid = Grid(form, points);
        grid.Rows[1].Cells["X"].Value = 5;
        Assert.Equal(5, points[1].X);

        using BindingSource binding = new() { DataSource = points };
        TextBox box = new();
        form.Controls.Add(box);
        box.DataBindings.Add("Text", binding, "Label");
        box.Text = "z";
        binding.EndEdit();
        Assert.Equal("z", points[0].Label);
    }

    [Fact]
    public void InheritedInterfaceMembers_BindByName()
    {
        List<ITeacher> teachers = [new Teacher { Name = "Ada", Room = 3 }];
        using Form form = new();
        DataGridView grid = Grid(form, teachers);
        Assert.Equal("Room", Assert.Single(grid.Columns.Cast<DataGridViewColumn>()).Name);
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Who", DataPropertyName = "Name" });
        Assert.Equal(["Ada"], Column(grid, "Who"));
        grid.Rows[0].Cells["Who"].Value = "Eve";
        Assert.Equal("Eve", teachers[0].Name);

        TextBox box = new();
        form.Controls.Add(box);
        box.DataBindings.Add("Text", teachers, "Name");
        Assert.Equal("Eve", box.Text);
    }

    private static async IAsyncEnumerable<int> Numbers(TaskCompletionSource gate, [EnumeratorCancellation] CancellationToken token = default)
    {
        yield return 1;
        yield return 2;
        await gate.Task.WaitAsync(token);
        yield return 3;
    }

    private static void Pump(Task task)
    {
        for (int i = 0; i < 200 && !task.IsCompleted; i++)
        {
            Application.DoEvents();
            Thread.Sleep(5);
        }

        Assert.True(task.IsCompleted);
    }

    [Fact]
    public void LoadAsync_AddsTheItemsAsTheyArrive()
    {
        using Form form = new();
        form.Show();
        using BindingSource binding = [];
        TaskCompletionSource gate = new();
        Task load = binding.LoadAsync(Numbers(gate));
        Assert.Equal([1, 2], binding.Cast<int>());
        gate.SetResult();
        Pump(load);
        load.GetAwaiter().GetResult();
        Assert.Equal([1, 2, 3], binding.Cast<int>());
    }

    [Fact]
    public void LoadAsync_Stops()
    {
        using Form form = new();
        form.Show();
        using BindingSource binding = [];
        Task replaced = binding.LoadAsync(Numbers(new()));
        binding.DataSource = People();
        Pump(replaced);
        Assert.True(replaced.IsCompletedSuccessfully);
        Assert.Equal(2, binding.Count);

        using CancellationTokenSource cancel = new();
        Task canceled = binding.LoadAsync(Numbers(new()), cancel.Token);
        cancel.Cancel();
        Pump(canceled);
        Assert.True(canceled.IsCanceled);
        Assert.Equal(2, binding.Count);
    }
}
