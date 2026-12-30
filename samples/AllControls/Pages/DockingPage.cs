// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Suite;

namespace AllControls.Pages;

/// <summary>
///  The DockWorkspace of the Suite package: tool panes around documents that the user drags to other places, into
///  windows of their own or behind the edges, with the arrangement saved and loaded.
/// </summary>
public sealed class DockingPage : DemoPage
{
    private readonly DockWorkspace _workspace = new() { Name = "DockWorkspace", Dock = DockStyle.Fill, EmptyText = "Open an order from the list on the left." };
    private readonly ListBox _log = new() { Name = "DockLog", IntegralHeight = false, BorderStyle = BorderStyle.None, AccessibleName = "Events" };
    private readonly PropertyGrid _properties = new() { Name = "DockProperties", HelpVisible = false, ToolbarVisible = false };
    private readonly List<Person> _customers;
    private readonly string _start;
    private string? _saved;
    private int _next = 1;

    public DockingPage(DemoContext context) : base(context)
    {
        _customers = DemoData.People(context.Count(400));
        TreeView tree = new() { Name = "DockTree", BorderStyle = BorderStyle.None, HideSelection = false, AccessibleName = "Customers" };
        foreach (IGrouping<string, Person> group in _customers.GroupBy(p => p.Department).OrderBy(g => g.Key))
        {
            TreeNode node = tree.Nodes.Add(group.Key);
            foreach (Person person in group)
            {
                node.Nodes.Add(new TreeNode($"{person.FirstName} {person.LastName}") { Tag = person });
            }
        }

        tree.Nodes[0].Expand();
        tree.NodeMouseDoubleClick += (s, e) => OpenPerson(e.Node?.Tag as Person);
        tree.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                OpenPerson(tree.SelectedNode?.Tag as Person);
            }
        };

        TextBox search = new() { Name = "DockSearch", PlaceholderText = "Find a customer", Dock = DockStyle.Top };
        ListBox found = new() { Name = "DockFound", Dock = DockStyle.Fill, IntegralHeight = false, BorderStyle = BorderStyle.None, AccessibleName = "Found" };
        search.TextChanged += (s, e) =>
        {
            found.BeginUpdate();
            found.Items.Clear();
            if (search.TextLength > 0)
            {
                found.Items.AddRange([.. _customers.Where(p => $"{p.FirstName} {p.LastName}".Contains(search.Text, StringComparison.CurrentCultureIgnoreCase)).Take(100).Select(p => $"{p.FirstName} {p.LastName}")]);
            }

            found.EndUpdate();
        };
        Panel finder = new() { Padding = new Padding(6) };
        finder.Controls.Add(found);
        finder.Controls.Add(search);

        _workspace.BeginUpdate();
        _workspace.Panes.AddTool("customers", "Customers", tree).PaneSize = new Size(220, 200);
        _workspace.Panes.AddTool("search", "Search", finder);
        _workspace.Panes.AddTool("properties", "Properties", _properties, DockEdge.Right).PaneSize = new Size(250, 200);
        DockPane events = _workspace.Panes.AddTool("events", "Events", _log, DockEdge.Bottom);
        events.PaneSize = new Size(200, 130);
        DockPane notes = _workspace.Panes.AddTool("notes", "Notes", new TextBox { Name = "DockNotes", Multiline = true, BorderStyle = BorderStyle.None, Text = "Drag a tab or a caption: the guides show where the pane can go.\r\nCtrl+Tab lists all panes." }, DockEdge.Right);
        notes.State = DockPaneState.AutoHidden;
        for (int i = 0; i < 3; i++)
        {
            OpenPerson(_customers[i]);
        }

        _workspace.Activate(_workspace.Panes["customers"]!);
        _workspace.Activate(_workspace.Panes["doc1"]!);
        _workspace.EndUpdate();
        _start = _workspace.SaveLayout();

        _workspace.ActivePaneChanged += (s, e) =>
        {
            Note("Active: " + (_workspace.ActivePane?.Text ?? "none"));
            if (_workspace.ActiveDocument?.Tag is Person person && _properties.SelectedObject != person)
            {
                _properties.SelectedObject = person;
            }
        };
        _workspace.PaneStateChanged += (s, e) => Note($"{e.Pane.Text}: {e.OldState} to {e.Pane.State}");
        _workspace.PaneClosed += (s, e) => NotifyCounts();
        _workspace.PaneRequested += (s, e) =>
        {
            // A layout that names a document closed since then.
            if (e.Name.StartsWith("doc", StringComparison.Ordinal) && int.TryParse(e.Name.AsSpan(3), out int number) && number <= _customers.Count)
            {
                e.Pane = Document(e.Name, _customers[number - 1]);
            }
        };

        FlowLayoutPanel bar = CommandBar(
            Command("New document", (s, e) => OpenPerson(_customers[(_next - 1) % _customers.Count]), "DockNew"),
            Command("Documents side by side", (s, e) => SideBySide(), "DockSide"),
            Command("Float", (s, e) => _workspace.ActivePane?.Float(), "DockFloat"),
            Command("Behind the edge", (s, e) => _workspace.ActivePane?.AutoHide(), "DockHide"),
            Command("Save layout", (s, e) => _saved = _workspace.SaveLayout(), "DockSave"),
            Command("Load layout", (s, e) => _workspace.LoadLayout(_saved ?? _start), "DockLoad"),
            Command("First layout", (s, e) => _workspace.LoadLayout(_start), "DockReset"));
        Controls.Add(_workspace);
        Controls.Add(bar);
        _properties.SelectedObject = _workspace.ActiveDocument?.Tag;
    }

    public override string Counts => $"{_workspace.Panes.Count} panes, {_workspace.Panes.Count(p => p.Kind == DockPaneKind.Document)} documents";

    private void Note(string text)
    {
        _log.Items.Add(text);
        _log.TopIndex = _log.Items.Count - 1;
    }

    private void OpenPerson(Person? person)
    {
        if (person is null)
        {
            return;
        }

        if (_workspace.Panes.FirstOrDefault(p => p.Tag == person) is { } open)
        {
            _workspace.Activate(open);
            return;
        }

        string name = "doc" + (_customers.IndexOf(person) + 1);
        DockPane pane = Document(name, person);
        _workspace.Panes.Add(pane);
        _workspace.Activate(pane);
        _next = Math.Max(_next, _customers.IndexOf(person) + 2);
        NotifyCounts();
    }

    private DockPane Document(string name, Person person)
    {
        DataGridView grid = new()
        {
            Name = name + "Grid",
            BorderStyle = BorderStyle.None,
            AllowUserToAddRows = false,
            ReadOnly = true,
            RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            DataSource = DemoData.Orders(Context.Count(60), person.Id),
        };
        return new DockPane($"{person.FirstName} {person.LastName}", grid) { Name = name, Kind = DockPaneKind.Document, Tag = person, ToolTipText = person.Department };
    }

    private void SideBySide()
    {
        DockPane[] documents = [.. _workspace.Panes.Where(p => p.Kind == DockPaneKind.Document && p.State == DockPaneState.Docked)];
        if (documents.Length > 1)
        {
            _workspace.DockBeside(documents[^1], documents[0], DockEdge.Right);
        }
    }

    public override void RunSmoke(Smoke smoke)
    {
        smoke.Step("open a document", () =>
        {
            int before = _workspace.Panes.Count;
            OpenPerson(_customers[_next - 1]);
            Smoke.Equal(before + 1, _workspace.Panes.Count, "panes");
        });
        smoke.Step("documents side by side", () =>
        {
            SideBySide();
            Application.DoEvents();
            Smoke.Equal(2, _workspace.Panes.Count(p => p.Kind == DockPaneKind.Document && p.IsShown), "documents shown");
        });
        smoke.Step("float and back", () =>
        {
            DockPane pane = _workspace.Panes["properties"]!;
            pane.Float();
            Application.DoEvents();
            Smoke.Equal(DockPaneState.Floating, pane.State, "state");
            _workspace.DockBack(pane);
            Smoke.Equal(DockPaneState.Docked, pane.State, "state");
        });
        smoke.Step("slide out", () =>
        {
            DockPane notes = _workspace.Panes["notes"]!;
            _workspace.Activate(notes);
            Application.DoEvents();
            Smoke.Check(notes.IsShown, "the notes slid out");
        });
        smoke.Step("load the first layout", () =>
        {
            _workspace.LoadLayout(_start);
            Application.DoEvents();
            Smoke.Equal(1, _workspace.Panes.Count(p => p.Kind == DockPaneKind.Document && p.IsShown), "documents shown");
        });
    }
}
