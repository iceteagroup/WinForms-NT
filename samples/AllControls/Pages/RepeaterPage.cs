// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;

namespace AllControls.Pages;

/// <summary>
///  DataRepeater: the people of a BindingSource as a list of items cloned from a template of bound controls (with a
///  BindingNavigator on the same source), and a virtual list of rows whose values the page supplies. Only the items in
///  view exist: they are reused while scrolling.
/// </summary>
public sealed class RepeaterPage : DemoPage
{
    private readonly BindingList<Person> _all;
    private readonly BindingSource _people = new();
    private readonly DataRepeater _repeater = new() { Name = "PeopleRepeater", Dock = DockStyle.Fill, ItemSize = new Size(200, 66) };
    private readonly DataRepeater _virtual = new() { Name = "VirtualRepeater", Dock = DockStyle.Fill, VirtualMode = true, ItemSize = new Size(200, 44), ItemBorderStyle = BorderStyle.Fixed3D };
    private readonly CheckBox _horizontal = new() { Name = "HorizontalCheck", Text = "Horizontal", AutoSize = true, Margin = new Padding(6, 6, 2, 2) };
    private readonly CheckBox _headers = new() { Name = "HeadersCheck", Text = "Item headers", AutoSize = true, Checked = true, Margin = new Padding(6, 6, 2, 2) };
    private readonly CheckBox _highlight = new() { Name = "HighlightCheck", Text = "Highlight the current item", AutoSize = true, Margin = new Padding(6, 6, 2, 2) };
    private readonly Dictionary<int, string> _notes = [];
    private int _raises;

    public RepeaterPage(DemoContext context) : base(context)
    {
        _all = new BindingList<Person>(DemoData.People(Context.Count(5000, 60), seed: 11));
        _people.DataSource = _all;

        SplitContainer split = new() { Dock = DockStyle.Fill, Name = "RepeaterSplit" };

        // Left: the people. The controls of the template are bound to the BindingSource; each item applies the bindings
        // to its own person.
        BuildTemplate();
        _repeater.DataSource = _people;
        _repeater.ItemUpdate += (s, e) => ColorSalary(e.DataRepeaterItem);
        _repeater.CurrentItemIndexChanged += (s, e) => NotifyCounts();
        _repeater.DataError += (s, e) => Context.Log($"DataRepeater: {e.Exception.Message}");

        BindingNavigator navigator = new(true) { BindingSource = _people, Dock = DockStyle.Top, Name = "RepeaterNavigator" };
        _horizontal.CheckedChanged += (s, e) => SetHorizontal(_horizontal.Checked);
        _headers.CheckedChanged += (s, e) => _repeater.ItemHeaderVisible = _headers.Checked;
        _highlight.CheckedChanged += (s, e) => _repeater.ItemSelectedBackColor = _highlight.Checked ? SystemColors.Info : Color.Empty;
        FlowLayoutPanel bar = CommandBar(
            Command("Add", (s, e) => _repeater.AddNew(), "RepeaterAdd"),
            Command("Delete", (s, e) => DeleteCurrent(), "RepeaterDelete"),
            Command("Middle", (s, e) => _repeater.CurrentItemIndex = _repeater.ItemCount / 2, "RepeaterMiddle"),
            _horizontal, _headers, _highlight,
            Caption("Insert adds, Delete removes, the arrows move between the items when an item header has the focus."));

        GroupBox people = Section("People (a BindingSource): items cloned from a template of bound controls", DockStyle.Fill);
        people.Controls.Add(_repeater);
        people.Controls.Add(bar);
        people.Controls.Add(navigator);
        split.Panel1.Controls.Add(people);

        // Right: a virtual list. The page gives the values (ItemValueNeeded) and keeps what is typed (ItemValuePushed).
        Label title = new() { Name = "title", Location = new Point(8, 4), AutoSize = true, Font = new Font(Control.DefaultFont, FontStyle.Bold) };
        ProgressBar load = new() { Name = "load", Location = new Point(8, 24), Size = new Size(120, 12) };
        TextBox note = new() { Name = "note", Location = new Point(140, 9), Width = 150, PlaceholderText = "Note" };
        _virtual.ItemTemplate.Controls.AddRange([title, load, note]);
        _virtual.ItemHeaderVisible = false;
        _virtual.ItemValueNeeded += (s, e) => e.Value = e.Control.Name switch
        {
            "title" => $"Row {e.ItemIndex + 1:N0}",
            "load" => (e.ItemIndex * 37) % 101,
            _ => _notes.GetValueOrDefault(e.ItemIndex, string.Empty),
        };
        _virtual.ItemValuePushed += (s, e) =>
        {
            if (e.Control.Name == "note")
            {
                _notes[e.ItemIndex] = Convert.ToString(e.Value) ?? string.Empty;
                NotifyCounts();
            }
        };
        _virtual.ItemCount = Context.Count(1_000_000, 500);

        GroupBox rows = Section("A virtual list: the values are asked for as the rows come into view", DockStyle.Fill);
        rows.Controls.Add(_virtual);
        split.Panel2.Controls.Add(rows);

        Controls.Add(split);
        SplitAt(split, 0.62, panel1MinSize: 300, panel2MinSize: 200);
        _people.ListChanged += (s, e) => NotifyCounts();
    }

    public override string Counts
        => $"People: {_people.Count:N0}, current {_repeater.CurrentItemIndex + 1:N0}, item controls: {_repeater.DisplayedItems.Length} — virtual rows: {_virtual.ItemCount:N0}, item controls: {_virtual.DisplayedItems.Length}, notes: {_notes.Count}";

    private void BuildTemplate()
    {
        DataRepeaterItem template = _repeater.ItemTemplate;
        Label id = new() { Name = "IdLabel", Location = new Point(8, 8), Size = new Size(54, 18), Font = new Font(Control.DefaultFont, FontStyle.Bold) };
        TextBox first = new() { Name = "FirstBox", Location = new Point(64, 5), Width = 110 };
        TextBox last = new() { Name = "LastBox", Location = new Point(180, 5), Width = 130 };
        ComboBox department = new() { Name = "DepartmentBox", Location = new Point(316, 5), Width = 120, DropDownStyle = ComboBoxStyle.DropDownList };
        department.Items.AddRange([.. DemoData.Departments, "Executive"]);
        CheckBox active = new() { Name = "ActiveCheck", Text = "Active", Location = new Point(444, 7), AutoSize = true };
        Label email = new() { Name = "EmailLabel", Location = new Point(64, 36), Size = new Size(246, 18), AutoEllipsis = true, ForeColor = SystemColors.GrayText };
        Label salary = new() { Name = "SalaryLabel", Location = new Point(316, 36), Size = new Size(80, 18), TextAlign = ContentAlignment.MiddleRight };
        Button raise = new() { Name = "RaiseButton", Text = "Raise 5%", Location = new Point(404, 32), Size = new Size(80, 26) };

        Binding number = new(nameof(Label.Text), _people, nameof(Person.Id), true);
        number.Format += (s, e) => e.Value = "#" + e.Value;
        id.DataBindings.Add(number);
        first.DataBindings.Add(nameof(TextBox.Text), _people, nameof(Person.FirstName), true, DataSourceUpdateMode.OnPropertyChanged);
        last.DataBindings.Add(nameof(TextBox.Text), _people, nameof(Person.LastName), true, DataSourceUpdateMode.OnPropertyChanged);
        department.DataBindings.Add(nameof(ComboBox.SelectedItem), _people, nameof(Person.Department), true, DataSourceUpdateMode.OnPropertyChanged);
        active.DataBindings.Add(nameof(CheckBox.Checked), _people, nameof(Person.Active), true, DataSourceUpdateMode.OnPropertyChanged);
        email.DataBindings.Add(nameof(Label.Text), _people, nameof(Person.Email), true);
        salary.DataBindings.Add(nameof(Label.Text), _people, nameof(Person.Salary), true, DataSourceUpdateMode.Never, 0m, "C0");

        // The handler of the template's button is the handler of the button of every item: the item says which person.
        raise.Click += (s, e) => Raise((DataRepeaterItem)((Control)s!).Parent!);
        template.Controls.AddRange([id, first, last, department, active, email, salary, raise]);
    }

    private void Raise(DataRepeaterItem item)
    {
        if (item.ItemIndex >= 0 && _people[item.ItemIndex] is Person person)
        {
            person.Salary = Math.Round(person.Salary * 1.05m);
            _raises++;
            Context.Log($"Raised the salary of {person.Name} to {person.Salary:C0}");
        }
    }

    // Items are reused: what depends on the record is set each time an item gets one.
    private void ColorSalary(DataRepeaterItem item)
    {
        if (item.ItemIndex >= 0 && item.ItemIndex < _people.Count && _people[item.ItemIndex] is Person person && item.Controls["SalaryLabel"] is { } salary)
        {
            salary.ForeColor = person.Salary >= 100_000m ? Color.SeaGreen : SystemColors.ControlText;
        }
    }

    private void DeleteCurrent()
    {
        if (_repeater.CurrentItemIndex >= 0)
        {
            _repeater.RemoveAt(_repeater.CurrentItemIndex);
        }
    }

    private void SetHorizontal(bool horizontal)
    {
        _repeater.LayoutStyle = horizontal ? DataRepeaterLayoutStyles.Horizontal : DataRepeaterLayoutStyles.Vertical;
        _repeater.ItemSize = horizontal ? new Size(500, 66) : new Size(200, 66);
    }

    public override void RunSmoke(Smoke smoke)
    {
        smoke.Step("only the items in view exist", () =>
        {
            Smoke.Equal(_people.Count, _repeater.ItemCount, "item count");
            DataRepeaterItem[] items = _repeater.DisplayedItems;
            Smoke.Check(items.Length > 0 && items.Length < _people.Count, $"{items.Length} item controls for {_people.Count} people");
            Smoke.Equal(_all[items[0].ItemIndex].FirstName, items[0].Controls["FirstBox"]!.Text, "the first name of the first item");
            Smoke.Equal("#" + _all[items[0].ItemIndex].Id, items[0].Controls["IdLabel"]!.Text, "the formatted id");
        });
        smoke.Step("the current item follows the data source", () =>
        {
            _people.Position = 25;
            Smoke.Equal(25, _repeater.CurrentItemIndex, "current index");
            DataRepeaterItem current = _repeater.CurrentItem ?? throw new InvalidOperationException("No current item.");
            Smoke.Equal(_all[25].LastName, current.Controls["LastBox"]!.Text, "last name");
            Smoke.Check(current.Bounds.IntersectsWith(_repeater.ClientRectangle), "the current item is in view");
        });
        smoke.Step("edits go to the person, and the button of an item acts on its person", () =>
        {
            DataRepeaterItem current = _repeater.CurrentItem!;
            Person person = _all[current.ItemIndex];
            string first = person.FirstName;
            current.Controls["FirstBox"]!.Text = "Edited";
            Smoke.Equal("Edited", person.FirstName, "written to the person");
            current.Controls["FirstBox"]!.Text = first;

            decimal salary = person.Salary;
            ((Button)current.Controls["RaiseButton"]!).PerformClick();
            Smoke.Check(person.Salary > salary, "the salary was raised");
            Smoke.Equal(person.Salary.ToString("C0"), current.Controls["SalaryLabel"]!.Text, "the item shows the new salary");
            Smoke.Check(_raises > 0, "the handler of the template's button ran");
        });
        smoke.Step("add and delete", () =>
        {
            int count = _people.Count;
            _repeater.AddNew();
            Smoke.Equal(count + 1, _repeater.ItemCount, "added");
            Smoke.Equal(count, _repeater.CurrentItemIndex, "the new item is the current one");
            _repeater.RemoveAt(count);
            Smoke.Equal(count, _repeater.ItemCount, "removed");
        });
        smoke.Step("horizontal layout and item headers", () =>
        {
            _horizontal.Checked = true;
            DataRepeaterItem[] items = _repeater.DisplayedItems;
            Smoke.Check(items.All(i => i.Top == 0 && i.Width == 500), "the items are side by side");
            _headers.Checked = false;
            Smoke.Check(_repeater.CurrentItem!.ClientSize.Height == _repeater.CurrentItem.Height, "no header");
            _headers.Checked = true;
            _highlight.Checked = true;
            Smoke.Equal(SystemColors.Info, _repeater.CurrentItem!.BackColor, "the current item is highlighted");
            _highlight.Checked = false;
            _horizontal.Checked = false;
            Smoke.Check(_repeater.DisplayedItems.All(i => i.Left == 0), "vertical again");
        });
        smoke.Step("virtual rows", () =>
        {
            int count = _virtual.ItemCount;
            _virtual.ScrollItemIntoView(count - 1);
            DataRepeaterItem last = _virtual.DisplayedItems[^1];
            Smoke.Equal(count - 1, last.ItemIndex, "the last row");
            Smoke.Equal($"Row {count:N0}", last.Controls["title"]!.Text, "its title");
            Smoke.Check(_virtual.DisplayedItems.Length < 200, $"{_virtual.DisplayedItems.Length} item controls for {count:N0} rows");
            last.Controls["note"]!.Text = "Checked";
            Smoke.Equal("Checked", _notes.GetValueOrDefault(count - 1), "the note was pushed");
            _virtual.ScrollItemIntoView(0, alignWithTop: true);
            Smoke.Equal(0, _virtual.FirstDisplayedItemIndex, "back to the top");
        });
    }
}
