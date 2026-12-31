// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.ObjectModel;
using System.Windows.Forms.Suite;

namespace AllControls.Pages;

/// <summary>
///  The LookupBox of the Suite package: a form of fields that take one or several items of a list with columns, of a tree, and
///  of a server that searches, next to a ComboBox.
/// </summary>
public sealed class LookupBoxPage : DemoPage
{
    /// <summary>A country with cities, or a city.</summary>
    internal sealed record Place(string Name, long Population, IReadOnlyList<Place> Cities);

    private readonly List<Person> _people;
    private readonly ObservableCollection<string> _labels = ["Urgent", "Invoice", "Contract", "Travel", "Hardware", "Training", "Legal", "Archive"];
    private readonly TableLayoutPanel _form = new() { Dock = DockStyle.Left, Width = 560, ColumnCount = 2, RowCount = 0, AutoScroll = true, Padding = new Padding(6) };
    private readonly LookupBox _manager = new() { Name = "LookupManager", PlaceholderText = "Name, city or department" };
    private readonly LookupBox _team = new() { Name = "LookupTeam", SelectionMode = LookupSelectionMode.Multiple, MaxTokenLines = 4, PlaceholderText = "Add people" };
    private readonly LookupBox _offices = new() { Name = "LookupOffices", SelectionMode = LookupSelectionMode.Multiple, MaxTokenLines = 2, ChildrenMemberPath = nameof(Place.Cities), DisplayMemberPath = nameof(Place.Name) };
    private readonly LookupBox _tags = new() { Name = "LookupLabels", SelectionMode = LookupSelectionMode.Multiple, AllowNewItems = true, MaxTokenLines = 3, PlaceholderText = "Write a new one, or take one of the list" };
    private readonly LookupBox _server = new() { Name = "LookupServer", PlaceholderText = "Write some letters" };
    private readonly LookupBox _counted = new() { Name = "LookupCounted", SelectionMode = LookupSelectionMode.Multiple, SelectionDisplay = LookupSelectionDisplay.Count, SearchMode = LookupSearchMode.None };
    private readonly ComboBox _combo = new() { Name = "LookupCompare", DropDownStyle = ComboBoxStyle.DropDownList };

    public LookupBoxPage(DemoContext context) : base(context)
    {
        _people = DemoData.People(context.Count(20000));
        _form.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        PersonColumns(_manager);
        _manager.ValueMemberPath = nameof(Person.Id);
        _manager.ItemsSource = _people;
        _manager.SelectedValue = _people[4].Id;
        _manager.ShowClearButton = true;
        _manager.DropDownResizable = true;

        PersonColumns(_team);
        _team.ItemsSource = _people;
        _team.SelectedItems = [_people[1], _people[2], _people[7], _people[12], _people[14]];

        List<Place> countries = [.. DemoData.Cities.GroupBy(c => c.Country).OrderBy(g => g.Key, StringComparer.CurrentCulture)
            .Select(g => new Place(g.Key, g.Sum(c => (long)c.Population), [.. g.Select(c => new Place(c.Name, c.Population, []))]))];
        _offices.Columns.AddText("Place", nameof(Place.Name), TreeDataGridLength.Star());
        TreeDataGridTextColumn population = _offices.Columns.AddText("Population", nameof(Place.Population), 100);
        population.Format = "N0";
        population.TextAlignment = TreeDataGridTextAlignment.End;
        _offices.ItemsSource = countries;
        _offices.SelectedItems = [countries.First(c => c.Cities.Count > 2).Cities[0], countries.Last(c => c.Cities.Count > 1).Cities[1]];

        _tags.ItemsSource = _labels;
        _tags.SelectedItems = [_labels[0], _labels[2]];
        _tags.NewItemRequested += (s, e) =>
        {
            _labels.Add(e.Text);
            e.Item = e.Text;
            Context.Log("New label: " + e.Text);
        };

        PersonColumns(_server);
        _server.SearchProvider = async (text, cancel) =>
        {
            await Task.Delay(context.Live ? 400 : 1, cancel);
            return _people.Where(p => p.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)).Take(50).ToList();
        };

        _counted.ItemsSource = _labels;
        _counted.SelectedItems = [_labels[1], _labels[3], _labels[4]];
        _combo.Items.AddRange([.. _labels]);
        _combo.SelectedIndex = 0;

        Row("&Manager", _manager);
        Row("&Team", _team);
        Row("&Offices", _offices);
        Row("&Labels", _tags);
        Row("&From a server", _server);
        Row("&Several, counted", _counted);
        Row("A &ComboBox", _combo);
        _form.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _form.RowCount++;
        foreach (LookupBox box in Boxes)
        {
            box.SelectionChangeCommitted += (s, e) => Context.Log($"{box.Name}: {string.Join(", ", box.SelectedItems.Select(box.GetItemText))}");
            box.SelectionChanged += (s, e) => NotifyCounts();
        }

        FlowLayoutPanel bar = CommandBar(
            Command("Open the list", (s, e) =>
            {
                _manager.Focus();
                _manager.DroppedDown = true;
            }, "LookupOpen"),
            Command("Clear all", (s, e) =>
            {
                foreach (LookupBox box in Boxes)
                {
                    box.ClearSelection();
                }
            }, "LookupClear"),
            Option("Read only", on => All(b => b.ReadOnly = on)),
            Option("Disabled", on => All(b => b.Enabled = !on)),
            Option("As text", on => All(b => b.SelectionDisplay = on ? LookupSelectionDisplay.Text : b == _counted ? LookupSelectionDisplay.Count : LookupSelectionDisplay.Tokens)));
        Controls.Add(_form);
        Controls.Add(bar);

        void All(Action<LookupBox> set)
        {
            foreach (LookupBox box in Boxes)
            {
                set(box);
            }
        }

        static CheckBox Option(string text, Action<bool> set)
        {
            CheckBox box = new() { Text = text, AutoSize = true, Margin = new Padding(6, 6, 3, 3) };
            box.CheckedChanged += (s, e) => set(box.Checked);
            return box;
        }
    }

    private IEnumerable<LookupBox> Boxes => [_manager, _team, _offices, _tags, _server, _counted];

    private static void PersonColumns(LookupBox box)
    {
        box.DisplayMemberPath = nameof(Person.Name);
        box.Columns.AddText("Name", nameof(Person.Name), TreeDataGridLength.Star());
        box.Columns.AddText("City", nameof(Person.City), 110);
        box.Columns.AddText("Department", nameof(Person.Department), 110);
        box.DropDownWidth = 480;
    }

    private void Row(string text, Control field)
    {
        int row = _form.RowCount++;
        _form.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _form.Controls.Add(new Label { Text = text, AutoSize = true, Margin = new Padding(3, 7, 9, 3) }, 0, row);
        field.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        field.Margin = new Padding(3, 4, 3, 6);
        _form.Controls.Add(field, 1, row);
    }

    public override string Counts => $"{_people.Count:N0} people, {_team.SelectedItems.Count} in the team";

    public override void RunSmoke(Smoke smoke)
    {
        smoke.Step("open and close the list", () =>
        {
            _manager.DroppedDown = true;
            Application.DoEvents();
            Smoke.Check(_manager.DroppedDown, "it is open");
            _manager.DroppedDown = false;
        });
        smoke.Step("select by value", () =>
        {
            _manager.SelectedValue = _people[9].Id;
            Smoke.Check(_manager.SelectedItem == _people[9], "the person with this id");
            Smoke.Equal(_people[9].Name, _manager.Text, "text");
        });
        smoke.Step("select several", () =>
        {
            int height = _team.Height;
            _team.SelectedItems = [.. _people.Take(12)];
            Application.DoEvents();
            Smoke.Equal(12, _team.SelectedItems.Count, "people");
            Smoke.Check(_team.Height > height, "the field grew");
            _team.SelectedItems = [];
        });
        smoke.Step("an item of the tree", () =>
        {
            Place place = ((List<Place>)_offices.ItemsSource!)[2].Cities[0];
            _offices.SelectedItem = place;
            Smoke.Equal(place.Name, _offices.GetItemText(_offices.SelectedItems.Single()), "place");
        });
    }
}
