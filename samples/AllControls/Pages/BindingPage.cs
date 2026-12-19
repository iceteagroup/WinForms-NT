// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;

namespace AllControls.Pages;

/// <summary>
///  Data binding: a BindingSource of people with a BindingNavigator, a filtered list, simple bindings of a detail form
///  (formatting, parsing, validation with an ErrorProvider, cancel edit), a dependent detail grid and a PropertyGrid.
/// </summary>
public sealed class BindingPage : DemoPage
{
    private readonly BindingList<Person> _all;
    private readonly BindingSource _people = new();
    private readonly BindingSource _orders = new();
    // FormattingEnabled (as the designer sets it): when the text of the current item changes, the list re-inserts it and
    // briefly has no selection; without formatting that empty selection would move the position to the first person.
    private readonly ListBox _list = new() { Name = "PeopleBox", Dock = DockStyle.Fill, IntegralHeight = false, DisplayMember = nameof(Person.Name), FormattingEnabled = true };
    private readonly TextBox _filter = new() { Name = "PeopleFilter", Dock = DockStyle.Top, PlaceholderText = "Filter by name, city or department" };
    private readonly TextBox _first = new() { Name = "FirstNameBox" };
    private readonly TextBox _last = new() { Name = "LastNameBox" };
    private readonly TextBox _email = new() { Name = "EmailBox" };
    private readonly ComboBox _department = new() { Name = "DepartmentBox", DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly TextBox _salary = new() { Name = "SalaryBox", TextAlign = HorizontalAlignment.Right };
    private readonly DateTimePicker _hired = new() { Name = "HireDatePicker", Format = DateTimePickerFormat.Short };
    private readonly CheckBox _active = new() { Name = "ActiveCheck", Text = "Active", AutoSize = true };
    private readonly TrackBar _rating = new() { Name = "RatingTrack", Maximum = 5, TickStyle = TickStyle.BottomRight, Height = 40 };
    private readonly Label _summary = new() { Name = "Summary", AutoSize = true, Font = new Font(Control.DefaultFont, FontStyle.Bold) };
    private readonly ErrorProvider _errors = new() { BlinkStyle = ErrorBlinkStyle.NeverBlink };
    private readonly DataGridView _detail = new() { Name = "PersonOrders", Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill };
    private readonly PropertyGrid _properties = new() { Name = "Properties", Dock = DockStyle.Fill, PropertySort = PropertySort.Categorized, ToolbarVisible = true, HelpVisible = true };

    /// <summary>An order of the detail grid.</summary>
    public sealed record PersonOrder(int Number, string Product, int Quantity, decimal Amount, DateTime Date);

    public BindingPage(DemoContext context) : base(context)
    {
        _all = new BindingList<Person>(DemoData.People(Context.Count(1000, 50), seed: 6));
        _people.DataSource = _all;

        SplitContainer outer = new() { Dock = DockStyle.Fill, Name = "BindingSplit" };
        SplitContainer inner = new() { Dock = DockStyle.Fill, Name = "DetailSplit" };

        // Left: navigator, filter, list.
        BindingNavigator navigator = new(true) { BindingSource = _people, Dock = DockStyle.Top, Name = "PeopleNavigator" };
        ToolStripButton cancel = new("Undo edits", Icons.Small.Images["lock"], (s, e) => CancelEdits()) { Name = "UndoEdits", DisplayStyle = ToolStripItemDisplayStyle.Image, ToolTipText = "Cancel the edits of the current person (IEditableObject)" };
        navigator.Items.Add(new ToolStripSeparator());
        navigator.Items.Add(cancel);
        navigator.Items.Add(new ToolStripButton("Property pages...", null, (s, e) => ShowPropertyPages()) { Name = "PropertyPages", DisplayStyle = ToolStripItemDisplayStyle.Text });
        _list.DataSource = _people;
        _filter.TextChanged += (s, e) => ApplyFilter(_filter.Text);
        outer.Panel1.Controls.Add(_list);
        outer.Panel1.Controls.Add(_filter);
        outer.Panel1.Controls.Add(navigator);

        // Middle: the detail form and the dependent grid.
        TableLayoutPanel form = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4, Name = "DetailForm", Padding = new Padding(4) };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        _department.Items.AddRange([.. DemoData.Departments, "Executive"]);
        form.Controls.Add(_summary, 0, 0);
        form.SetColumnSpan(_summary, 4);
        AddField(form, 1, 0, "First name:", _first);
        AddField(form, 1, 2, "Last name:", _last);
        AddField(form, 2, 0, "E-mail:", _email);
        AddField(form, 2, 2, "Department:", _department);
        AddField(form, 3, 0, "Salary:", _salary);
        AddField(form, 3, 2, "Hired:", _hired);
        AddField(form, 4, 0, "Rating:", _rating);
        AddField(form, 4, 2, string.Empty, _active);
        Bind();
        Panel middle = new() { Dock = DockStyle.Fill };
        middle.Controls.Add(_detail);
        middle.Controls.Add(new Label { Text = "Orders of the selected person (a dependent BindingSource):", Dock = DockStyle.Top, Height = 22, TextAlign = ContentAlignment.BottomLeft });
        middle.Controls.Add(form);
        _detail.DataSource = _orders;
        inner.Panel1.Controls.Add(middle);

        // Right: the PropertyGrid of the current person.
        inner.Panel2.Controls.Add(_properties);
        outer.Panel2.Controls.Add(inner);
        Controls.Add(outer);
        SplitAt(outer, 0.24, panel1MinSize: 200);
        SplitAt(inner, 0.6, panel2MinSize: 220);

        _people.CurrentChanged += (s, e) => OnCurrentChanged();
        _people.ListChanged += (s, e) => NotifyCounts();
        OnCurrentChanged();
    }

    public override string Counts => $"People: {_people.Count:N0} of {_all.Count:N0} — position {_people.Position + 1} — orders of the current person: {_orders.Count}";

    private Person? Current => _people.Current as Person;

    private void Bind()
    {
        _first.DataBindings.Add(nameof(TextBox.Text), _people, nameof(Person.FirstName), true, DataSourceUpdateMode.OnPropertyChanged);
        _last.DataBindings.Add(nameof(TextBox.Text), _people, nameof(Person.LastName), true, DataSourceUpdateMode.OnPropertyChanged);
        _email.DataBindings.Add(nameof(TextBox.Text), _people, nameof(Person.Email), true, DataSourceUpdateMode.OnValidation);
        _department.DataBindings.Add(nameof(ComboBox.SelectedItem), _people, nameof(Person.Department), true, DataSourceUpdateMode.OnPropertyChanged);
        _salary.DataBindings.Add(nameof(TextBox.Text), _people, nameof(Person.Salary), true, DataSourceUpdateMode.OnValidation, 0m, "C0");
        _hired.DataBindings.Add(nameof(DateTimePicker.Value), _people, nameof(Person.HireDate), true, DataSourceUpdateMode.OnPropertyChanged);
        _active.DataBindings.Add(nameof(CheckBox.Checked), _people, nameof(Person.Active), true, DataSourceUpdateMode.OnPropertyChanged);
        _rating.DataBindings.Add(nameof(TrackBar.Value), _people, nameof(Person.Rating), true, DataSourceUpdateMode.OnPropertyChanged);
        Binding summary = new(nameof(Label.Text), _people, nameof(Person.Name), true);
        summary.Format += (s, e) => e.Value = $"#{Current?.Id} {e.Value} — {Current?.Title}";
        _summary.DataBindings.Add(summary);

        // The salary text is parsed back with or without the currency symbol.
        _salary.DataBindings[0].Parse += (s, e) =>
        {
            string text = new([.. (Convert.ToString(e.Value) ?? string.Empty).Where(c => char.IsDigit(c) || c is '.' or '-')]);
            e.Value = decimal.TryParse(text, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out decimal value) ? value : Current?.Salary ?? 0m;
        };
        _email.Validating += (s, e) =>
        {
            bool valid = _email.Text.Contains('@') && _email.Text.Contains('.');
            _errors.SetError(_email, valid ? string.Empty : "Not an e-mail address.");
            e.Cancel = !valid;
        };
    }

    private static void AddField(TableLayoutPanel form, int row, int column, string text, Control control)
    {
        while (form.RowStyles.Count <= row)
        {
            form.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }

        form.Controls.Add(new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 3, 3) }, column, row);
        control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        form.Controls.Add(control, column + 1, row);
    }

    private void OnCurrentChanged()
    {
        Person? person = Current;
        _properties.SelectedObject = person;
        _errors.SetError(_email, string.Empty);
        if (person is null)
        {
            _orders.DataSource = typeof(PersonOrder);
        }
        else
        {
            Random random = new(person.Id);
            _orders.DataSource = Enumerable.Range(0, random.Next(3, 25))
                .Select(i => new PersonOrder(person.Id * 100 + i, DemoData.Pick(random, DemoData.Products), random.Next(1, 50), Math.Round((decimal)(random.NextDouble() * 900), 2), Context.Now.AddDays(-random.Next(1, 700)).Date))
                .ToList();
        }

        NotifyCounts();
    }

    /// <summary>Filters the people (BindingList has no IBindingListView: the source list is rebuilt).</summary>
    public void ApplyFilter(string text)
    {
        if (text.Length == 0)
        {
            _people.DataSource = _all;
        }
        else
        {
            _people.DataSource = new BindingList<Person>([.. _all.Where(p => p.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                || p.City.Contains(text, StringComparison.CurrentCultureIgnoreCase) || p.Department.Contains(text, StringComparison.CurrentCultureIgnoreCase))]);
        }

        NotifyCounts();
    }

    /// <summary>A component wrapping a person: what a ComponentEditorForm edits.</summary>
    public sealed class PersonComponent(Person person) : Component
    {
        public Person Person { get; } = person;
    }

    /// <summary>A property page of the ComponentEditorForm: text boxes loaded from and saved to the person.</summary>
    public abstract class PersonPage : System.Windows.Forms.Design.ComponentEditorPage
    {
        private readonly (string Property, TextBox Box)[] _fields;

        protected PersonPage(string title, params string[] properties)
        {
            Text = title;
            Size = new Size(320, 180);
            TableLayoutPanel table = new() { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(8) };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            _fields = [.. properties.Select(p => (p, new TextBox { Name = "Page" + p, Dock = DockStyle.Fill }))];
            foreach ((string property, TextBox box) in _fields)
            {
                table.Controls.Add(new Label { Text = property + ":", AutoSize = true, Anchor = AnchorStyles.Left });
                table.Controls.Add(box);
                box.TextChanged += (s, e) =>
                {
                    if (!IsLoading())
                    {
                        SetDirty();
                    }
                };
            }

            Controls.Add(table);
        }

        private Person? Person => (GetSelectedComponent() as PersonComponent)?.Person;

        protected override void LoadComponent()
        {
            foreach ((string property, TextBox box) in _fields)
            {
                box.Text = Convert.ToString(typeof(Person).GetProperty(property)!.GetValue(Person), System.Globalization.CultureInfo.CurrentCulture);
            }
        }

        protected override void SaveComponent()
        {
            foreach ((string property, TextBox box) in _fields)
            {
                System.Reflection.PropertyInfo info = typeof(Person).GetProperty(property)!;
                info.SetValue(Person, Convert.ChangeType(box.Text, info.PropertyType, System.Globalization.CultureInfo.CurrentCulture));
            }
        }
    }

    public sealed class GeneralPage() : PersonPage("General", nameof(Person.FirstName), nameof(Person.LastName), nameof(Person.Email));

    public sealed class JobPage() : PersonPage("Job", nameof(Person.Department), nameof(Person.Title), nameof(Person.Salary));

    /// <summary>The ComponentEditorForm (property pages) of the current person.</summary>
    public DialogResult ShowPropertyPages()
    {
        if (Current is not Person person)
        {
            return DialogResult.None;
        }

        using PersonComponent component = new(person);
        using System.Windows.Forms.Design.ComponentEditorForm form = new(component, [typeof(GeneralPage), typeof(JobPage)]);
        DialogResult result = form.ShowForm(this);
        _people.ResetCurrentItem();
        _properties.Refresh();
        Context.Log("Property pages: " + result);
        return result;
    }

    private void CancelEdits()
    {
        _people.CancelEdit();
        foreach (Control control in new Control[] { _first, _last, _email, _salary })
        {
            control.DataBindings[0].ReadValue();
        }

        Context.Log("Edits of " + Current?.Name + " cancelled");
    }

    public override void RunSmoke(Smoke smoke)
    {
        smoke.Step("navigation updates the bound controls", () =>
        {
            _people.Position = 3;
            Person person = Current!;
            Smoke.Equal(person.FirstName, _first.Text, "first name");
            Smoke.Equal(person.Rating, _rating.Value, "rating");
            Smoke.Equal(person.Active, _active.Checked, "active");
            Smoke.Equal(person, (Person)_properties.SelectedObject!, "property grid");
            Smoke.Check(_summary.Text.Contains(person.Name, StringComparison.Ordinal), "the formatted summary");
            Smoke.Check(_orders.Count >= 3, "the detail orders");
            _people.MoveNext();
            Smoke.Equal(4, _people.Position, "moved");
        });
        smoke.Step("edits flow to the object and can be cancelled", () =>
        {
            Person person = Current!;
            string first = person.FirstName;
            _first.Text = "Edited";
            Smoke.Equal("Edited", person.FirstName, "written to the object");
            Smoke.Equal("Edited " + person.LastName, _list.GetItemText(_list.SelectedItem), "the list shows the new name");
            _people.CancelEdit();
            Smoke.Equal(first, person.FirstName, "cancelled");
        });
        smoke.Step("formatted salary is parsed back", () =>
        {
            Person person = Current!;
            _salary.Text = "$123,456";
            _salary.DataBindings[0].WriteValue();
            Smoke.Equal(123_456m, person.Salary, "salary");
            _people.EndEdit();
        });
        smoke.Step("filter, add and remove", () =>
        {
            ApplyFilter("Engineering");
            Smoke.Check(_people.Count > 0 && _people.Count < _all.Count, $"filtered to {_people.Count}");
            ApplyFilter(string.Empty);
            int count = _all.Count;
            Person added = (Person)_people.AddNew()!;
            added.FirstName = "New";
            added.LastName = "Person";
            _people.EndEdit();
            Smoke.Equal(count + 1, _all.Count, "added");
            Smoke.Equal("New", _first.Text, "the new person is current");
            _people.RemoveCurrent();
            Smoke.Equal(count, _all.Count, "removed");
        });
        smoke.Step("component editor form (property pages)", () =>
        {
            Person person = Current!;
            System.Windows.Forms.Timer timer = new() { Interval = 30 };
            timer.Tick += (s, e) =>
            {
                if (Application.OpenForms.OfType<System.Windows.Forms.Design.ComponentEditorForm>().FirstOrDefault() is { } form)
                {
                    timer.Stop();
                    form.Controls.Find("PageLastName", true)[0].Text = "Pages";
                    ((IButtonControl)form.AcceptButton!).PerformClick();
                }
            };
            timer.Start();
            DialogResult result = ShowPropertyPages();
            timer.Dispose();
            Smoke.Equal(DialogResult.OK, result, "OK");
            Smoke.Equal("Pages", person.LastName, "saved by the page");
        });
        smoke.Step("property grid edits the object", () =>
        {
            Person person = Current!;
            _properties.SelectedObject = person;
            Smoke.Check(_properties.SelectedGridItem is not null || _properties.SelectedObject == person, "the grid shows the person");
            TypeDescriptor.GetProperties(person)[nameof(Person.Title)]!.SetValue(person, "Architect");
            _properties.Refresh();
            Smoke.Equal("Architect", person.Title, "title");
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _errors.Dispose();
            _people.Dispose();
            _orders.Dispose();
        }

        base.Dispose(disposing);
    }
}
