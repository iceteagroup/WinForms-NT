// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Forms.Suite;

namespace AllControls.Pages;

/// <summary>
///  The TreeDataGrid of the Suite package: the plan of a project as a hierarchy with columns, which is ordered, filtered,
///  edited and rearranged.
/// </summary>
public sealed class TreeDataGridPage : DemoPage
{
    /// <summary>A task, a phase with tasks, or a project with phases.</summary>
    internal sealed class WorkItem(string name) : INotifyPropertyChanged
    {
        private string _name = name;
        private string _owner = string.Empty;
        private DateTime _start;
        private decimal _cost;
        private int _progress;
        private bool _approved;

        public string Name { get => _name; set => Set(ref _name, value); }

        public string Owner { get => _owner; set => Set(ref _owner, value); }

        public DateTime Start { get => _start; set => Set(ref _start, value); }

        public decimal Cost { get => _cost; set => Set(ref _cost, value); }

        public int Progress { get => _progress; set => Set(ref _progress, value); }

        public bool Approved { get => _approved; set => Set(ref _approved, value); }

        public ObservableCollection<WorkItem> Items { get; } = [];

        public event PropertyChangedEventHandler? PropertyChanged;

        private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
        {
            if (!EqualityComparer<T>.Default.Equals(field, value))
            {
                field = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            }
        }
    }

    private static readonly string[] s_phases = ["Planning", "Design", "Construction", "Handover"];
    private static readonly string[] s_tasks = ["Survey", "Permits", "Drawings", "Foundations", "Steel", "Roof", "Wiring", "Plumbing", "Paint", "Inspection"];
    private static readonly string[] s_places = ["Harbour office", "City library", "North school", "Airport hall", "Old mill", "River bridge"];

    private readonly ObservableCollection<WorkItem> _projects = [];
    private readonly TreeDataGrid _grid = new() { Name = "TreeDataGrid", Dock = DockStyle.Fill, AccessibleName = "Projects" };
    private readonly TextBox _search = new() { Name = "TreeGridSearch", PlaceholderText = "Filter by name or owner", Width = 190, Margin = new Padding(3, 5, 3, 3) };
    private int _count;

    public TreeDataGridPage(DemoContext context) : base(context)
    {
        List<Person> people = DemoData.People(12);
        for (int i = 0; i < context.Count(200); i++)
        {
            WorkItem project = Item($"{s_places[i % s_places.Length]} {i / s_places.Length + 1}", i, i);
            foreach (string name in s_phases)
            {
                WorkItem phase = Item(name, i, _count);
                for (int k = 0; k < 4 + (_count * 7 % 5); k++)
                {
                    phase.Items.Add(Item(s_tasks[(_count * 3 + k) % s_tasks.Length], i, _count));
                }

                phase.Cost = phase.Items.Sum(t => t.Cost);
                project.Items.Add(phase);
            }

            project.Cost = project.Items.Sum(p => p.Cost);
            _projects.Add(project);
        }

        WorkItem Item(string name, int project, int seed)
        {
            _count++;
            Person person = people[seed % people.Count];
            return new WorkItem(name)
            {
                Owner = $"{person.FirstName} {person.LastName}",
                Start = context.Now.Date.AddDays(project * 3 + seed % 40),
                Cost = 800 + seed * 7919 % 9200,
                Progress = seed * 31 % 101,
                Approved = seed % 3 != 0,
            };
        }

        TreeDataGridTextColumn first = _grid.Columns.AddText("Project", nameof(WorkItem.Name), TreeDataGridLength.Star());
        first.MinWidth = 180;
        _grid.Columns.AddText("Owner", nameof(WorkItem.Owner), 140);
        TreeDataGridTextColumn start = _grid.Columns.AddText("Start", nameof(WorkItem.Start), 100);
        start.Format = "d";
        TreeDataGridTextColumn cost = _grid.Columns.AddText("Cost", nameof(WorkItem.Cost), 110);
        cost.Format = "C0";
        cost.TextAlignment = TreeDataGridTextAlignment.End;
        TreeDataGridTemplateColumn progress = _grid.Columns.AddTemplate("Progress", TreeDataGridCellTemplate.For<ProgressBar, WorkItem>((bar, item) => bar.Value = item.Progress), 120);
        progress.SortMemberPath = nameof(WorkItem.Progress);
        progress.TextSearchSelector = item => ((WorkItem)item).Progress + "%";
        progress.CellEditingTemplate = new TreeDataGridCellTemplate(() => new TrackBar { Maximum = 100, TickStyle = TickStyle.None, AutoSize = false }, (control, row) =>
        {
            TrackBar bar = (TrackBar)control;
            bar.Value = ((WorkItem)row.Item).Progress;
            bar.ValueChanged += (_, _) => ((WorkItem)row.Item).Progress = bar.Value;
        });
        _grid.Columns.AddCheckBox("Approved", nameof(WorkItem.Approved), 90);

        _grid.ChildrenMemberPath = nameof(WorkItem.Items);
        _grid.ItemsSource = _projects;
        _grid.SelectionMode = TreeDataGridSelectionMode.Multiple;
        _grid.CanUserReorderRows = true;
        _grid.AllowTriStateSorting = true;
        _grid.EmptyText = "No project has this name or owner.";
        _grid.CellFormatting += (s, e) =>
        {
            if (e.Column == cost && ((WorkItem)e.Item).Cost > 8000 && ((WorkItem)e.Item).Items.Count == 0)
            {
                e.ForeColor = Color.Crimson;
            }
        };
        _grid.RowActivated += (s, e) => Context.Log("Activated: " + ((WorkItem)e.Item).Name);
        _grid.RowDrop += (s, e) => Context.Log($"{e.Rows.Count} moved {e.Position} {((WorkItem?)e.TargetRow?.Item)?.Name}");
        _grid.Source.RowsChanged += (s, e) => NotifyCounts();
        _grid.SelectionChanged += (s, e) => NotifyCounts();
        _grid.Source.Expand(_grid.Rows[0]);
        _grid.Source.Expand(_grid.Rows[1]);
        _search.TextChanged += (s, e) => _grid.Filter = _search.TextLength == 0 ? null : Found;

        CheckBox cells = Option("Select cells", on => _grid.SelectionUnit = on ? TreeDataGridSelectionUnit.Cell : TreeDataGridSelectionUnit.Row);
        FlowLayoutPanel bar = CommandBar(
            _search,
            Command("Expand all", (s, e) => _grid.Source.ExpandAll(), "TreeGridExpand"),
            Command("Collapse all", (s, e) => _grid.Source.CollapseAll(), "TreeGridCollapse"),
            Command("Copy", (s, e) => _grid.CopySelection(), "TreeGridCopy"),
            cells,
            Option("Keep first column in view", on => _grid.FrozenColumnCount = on ? 1 : 0),
            Option("Bands", on => _grid.AlternatingRows = on),
            Option("All lines", on => _grid.GridLines = on ? TreeDataGridLines.All : TreeDataGridLines.Horizontal));
        Controls.Add(_grid);
        Controls.Add(bar);

        static CheckBox Option(string text, Action<bool> set)
        {
            CheckBox box = new() { Text = text, AutoSize = true, Margin = new Padding(6, 6, 3, 3) };
            box.CheckedChanged += (s, e) => set(box.Checked);
            return box;
        }
    }

    private bool Found(object item)
        => ((WorkItem)item).Name.Contains(_search.Text, StringComparison.CurrentCultureIgnoreCase) || ((WorkItem)item).Owner.Contains(_search.Text, StringComparison.CurrentCultureIgnoreCase);

    public override string Counts => $"{_count:N0} items, {_grid.Rows.Count:N0} rows, {_grid.SelectedRows.Count} selected";

    public override void RunSmoke(Smoke smoke)
    {
        smoke.Step("expand and collapse", () =>
        {
            _grid.Source.ExpandAll();
            Application.DoEvents();
            Smoke.Equal(_count, _grid.Rows.Count, "rows");
            _grid.Source.CollapseAll();
            Smoke.Equal(_projects.Count, _grid.Rows.Count, "rows");
        });
        smoke.Step("order by cost", () =>
        {
            _grid.Source.SortBy(new TreeDataGridSortDescription(nameof(WorkItem.Cost), ListSortDirection.Descending));
            Smoke.Equal(_projects.Max(p => p.Cost), ((WorkItem)_grid.Rows[0].Item).Cost, "the first cost");
            _grid.Source.ClearSort();
        });
        smoke.Step("filter", () =>
        {
            _search.Text = "harbour";
            Application.DoEvents();
            Smoke.Check(_grid.Rows.Count > 0 && _grid.Rows.Count < _projects.Count, "some projects show");
            _search.Text = string.Empty;
        });
        smoke.Step("move a project", () =>
        {
            WorkItem second = _projects[1];
            Smoke.Check(_grid.Source.MoveRows([_grid.Rows[1]], _grid.Rows[0], TreeDataGridDropPosition.Before), "it moved");
            Smoke.Check(_projects[0] == second, "it is the first now");
        });
        smoke.Step("change a value", () =>
        {
            Smoke.Check(_grid.BeginEdit(_grid.Rows[0], _grid.Columns[1]), "the editor opened");
            _grid.Controls.OfType<TextBox>().Single().Text = "Ada";
            Smoke.Check(_grid.CommitEdit(), "the item took it");
            Smoke.Equal("Ada", _projects[0].Owner, "owner");
        });
    }
}
