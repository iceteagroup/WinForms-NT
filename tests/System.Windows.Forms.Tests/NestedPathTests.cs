using System.ComponentModel;

namespace System.Windows.Forms.Tests;

/// <summary>Members such as <c>Address.City</c> in bindings, lists and grids.</summary>
public class NestedPathTests : HeadlessTest
{
    private sealed class Address(string city) : INotifyPropertyChanged
    {
        private string _city = city;
        public event PropertyChangedEventHandler? PropertyChanged;
        public string City { get => _city; set { _city = value; PropertyChanged?.Invoke(this, new(nameof(City))); } }
        public int Id { get; set; } = city.Length;
    }

    private sealed class Person : INotifyPropertyChanged
    {
        private Address? _address;
        public event PropertyChangedEventHandler? PropertyChanged;
        public string? Name { get; set; }
        public Address? Address { get => _address; set { _address = value; PropertyChanged?.Invoke(this, new(nameof(Address))); } }
    }

    private sealed class Company
    {
        public BindingList<Person> People { get; } = CreatePeople();
    }

    private static BindingList<Person> CreatePeople() =>
        [new() { Name = "Ada", Address = new("Rome") }, new() { Name = "Bob" }, new() { Name = "Cid", Address = new("Paris") }];

    private static string?[] Texts(ListBox list) => [.. list.Items.Cast<object>().Select(list.GetItemText)];

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void TextBox_NullOnTheWay_IsEmpty(int kind)
    {
        BindingList<Person> people = CreatePeople();
        people[0].Address = null;
        object source = kind switch { 0 => people, 1 => new BindingSource { DataSource = people }, _ => people[0] };
        using Form form = new();
        TextBox box = new();
        form.Controls.Add(box);
        form.Show();
        box.DataBindings.Add("Text", source, "Address.City");
        Assert.Equal("", box.Text);

        // Nowhere to write it.
        box.Text = "lost";
        box.DataBindings[0].WriteValue();
        Assert.Null(people[0].Address);

        people[0].Address = new("Oslo");
        Assert.Equal("Oslo", box.Text);
        people[0].Address!.City = "Bonn";
        Assert.Equal("Bonn", box.Text);
        box.Text = "Lima";
        box.DataBindings[0].WriteValue();
        Assert.Equal("Lima", people[0].Address!.City);
        people[0].Address = null;
        Assert.Equal("", box.Text);
    }

    [Fact]
    public void Grid_ShowsAndEditsAPath()
    {
        BindingList<Person> people = CreatePeople();
        using Form form = new();
        DataGridView grid = new() { AutoGenerateColumns = false, AllowUserToAddRows = false };
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "City", DataPropertyName = "Address.City" });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Nothing", DataPropertyName = "Address.Nothing" });
        form.Controls.Add(grid);
        form.Show();
        grid.DataSource = people;
        Assert.Equal(["Rome", null, "Paris"], grid.Rows.Cast<DataGridViewRow>().Select(row => row.Cells[0].Value));
        Assert.Null(grid.Rows[0].Cells[1].Value);
        Assert.True(grid.Columns[0].IsDataBound);
        Assert.False(grid.Columns[1].IsDataBound);
        Assert.Equal(typeof(string), grid.Columns[0].ValueType);

        grid.Rows[0].Cells[0].Value = "Oslo";
        Assert.Equal("Oslo", people[0].Address!.City);

        int errors = 0;
        grid.DataError += (sender, e) => { errors++; e.ThrowException = false; };
        grid.Rows[1].Cells[0].Value = "Oslo";
        Assert.Equal(1, errors);
        Assert.Null(people[1].Address);
    }

    [Fact]
    public void Lists_DisplayAndValuePaths()
    {
        BindingList<Person> people = CreatePeople();
        using Form form = new();
        ListBox list = new() { DisplayMember = "Address.City", ValueMember = "Address.Id", DataSource = people };
        form.Controls.Add(list);
        form.Show();
        Assert.Equal("Address.City", list.DisplayMember);
        Assert.Equal(["Rome", "", "Paris"], Texts(list));
        Assert.Equal(4, list.SelectedValue);
        list.SelectedValue = 5;
        Assert.Equal(2, list.SelectedIndex);
        people.Add(new() { Address = new("Lima") });
        Assert.Equal("Lima", Texts(list)[3]);
        Assert.Throws<ArgumentException>(() => list.ValueMember = "Address.Nothing");

        // With the data source first.
        ListBox other = new() { DataSource = people };
        form.Controls.Add(other);
        other.DisplayMember = "Address.City";
        Assert.Equal("Rome", Texts(other)[0]);
        other.DisplayMember = "Name";
        Assert.Equal("Ada", Texts(other)[0]);
    }

    [Fact]
    public void Lists_PathThroughAList()
    {
        using Form form = new();
        ListBox list = new() { DisplayMember = "People.Address.City", ValueMember = "People.Address.Id", DataSource = new List<Company> { new() } };
        ListBox plain = new() { DisplayMember = "People.Name", ValueMember = "People.Address.Id", DataSource = new List<Company> { new() } };
        form.Controls.Add(list);
        form.Controls.Add(plain);
        form.Show();
        Assert.Equal(["Rome", "", "Paris"], Texts(list));
        Assert.Equal(["Ada", "Bob", "Cid"], Texts(plain));
        Assert.Equal(4, list.SelectedValue);
        Assert.Equal(4, plain.SelectedValue);
    }

    [Fact]
    public void Lists_ItemsWithoutADataSource()
    {
        using ListBox list = new() { DisplayMember = "Address.City" };
        list.Items.Add(new Person { Address = new("Rome") });
        Assert.Equal("Rome", list.GetItemText(list.Items[0]));
    }

    [Fact]
    public void ComboBoxColumn_Paths()
    {
        using Form form = new();
        DataGridView grid = new() { AllowUserToAddRows = false };
        form.Controls.Add(grid);
        form.Show();
        grid.Columns.Add(new DataGridViewComboBoxColumn { DataSource = CreatePeople(), DisplayMember = "Address.City", ValueMember = "Name" });
        grid.Rows.Add("Cid");
        Assert.Equal("Paris", grid.Rows[0].Cells[0].FormattedValue);
    }
}
