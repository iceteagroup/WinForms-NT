// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace AllControls.Pages;

/// <summary>
///  TreeView: an organization of thousands of people loaded lazily (images, check boxes cascading to the children,
///  label editing, drag and drop to reorder or reparent, add, delete, move, search); an endless lazy folder tree; a Splitter.
/// </summary>
public sealed class TreePage : DemoPage
{
    private const string Placeholder = "(loading...)";

    private readonly List<Person> _people;
    private readonly ILookup<int, Person> _reports;
    private readonly TreeView _org = new() { Name = "OrgTree", Dock = DockStyle.Fill, CheckBoxes = true, LabelEdit = true, AllowDrop = true, HideSelection = false, ShowNodeToolTips = true };
    private readonly TreeView _folders = new() { Name = "FolderTree", Dock = DockStyle.Fill, HideSelection = false, FullRowSelect = true, ShowLines = false, HotTracking = true };
    private readonly TextBox _search = new() { Name = "TreeSearch", PlaceholderText = "Find a person (Enter)", Width = 150 };
    private readonly Label _details = new() { Dock = DockStyle.Fill, Name = "NodeDetails", Padding = new Padding(6) };
    private bool _checking;
    private int _added;

    public TreePage(DemoContext context) : base(context)
    {
        _people = DemoData.People(Context.Count(3000, 80), seed: 2);
        _reports = _people.ToLookup(p => p.ManagerId);

        // Left: the organization (Dock Left with a Splitter), right: the folders and the details.
        Panel left = new() { Dock = DockStyle.Left, Width = 420, MinimumSize = new Size(220, 0), Name = "OrgPanel" };
        left.Controls.Add(_org);
        left.Controls.Add(CommandBar(
            _search,
            Command("Add child", (s, e) => AddChild(_org.SelectedNode), "AddChild"),
            Command("Rename", (s, e) => _org.SelectedNode?.BeginEdit()),
            Command("Delete", (s, e) => DeleteNode(_org.SelectedNode), "DeleteNode"),
            Command("Up", (s, e) => MoveSibling(_org.SelectedNode, -1), "NodeUp"),
            Command("Down", (s, e) => MoveSibling(_org.SelectedNode, 1), "NodeDown"),
            Command("Expand 2 levels", (s, e) => ExpandLevels(2)),
            Command("Collapse", (s, e) => _org.CollapseAll())));
        Splitter splitter = new() { Dock = DockStyle.Left, Width = 5, MinSize = 200, MinExtra = 200, BackColor = SystemColors.ControlDark, Name = "TreeSplitter" };
        SplitContainer right = new() { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, Name = "FolderSplit" };
        Panel folders = new() { Dock = DockStyle.Fill };
        CheckBox lines = new() { Text = "Lines", AutoSize = true, Margin = new Padding(6, 6, 2, 2) };
        lines.CheckedChanged += (s, e) => { _folders.ShowLines = lines.Checked; _folders.FullRowSelect = !lines.Checked; };
        CheckBox sorted = new() { Text = "Sorted", AutoSize = true, Margin = new Padding(6, 6, 2, 2) };
        sorted.CheckedChanged += (s, e) => _folders.Sorted = sorted.Checked;
        folders.Controls.Add(_folders);
        folders.Controls.Add(CommandBar(Caption("An endless lazy tree (BeforeExpand):"), lines, sorted, Command("Collapse all", (s, e) => _folders.CollapseAll())));
        right.Panel1.Controls.Add(folders);
        right.Panel2.Controls.Add(_details);
        SplitAt(right, 0.7);
        Controls.Add(right);
        Controls.Add(splitter);
        Controls.Add(left);

        SetUpOrg();
        SetUpFolders();
    }

    public override string Counts => $"People: {_people.Count:N0} — loaded nodes: {CountNodes(_org.Nodes):N0} (organization), {CountNodes(_folders.Nodes):N0} (folders) — checked: {CountChecked(_org.Nodes)}";

    private static int CountNodes(TreeNodeCollection nodes) => nodes.Cast<TreeNode>().Sum(n => 1 + CountNodes(n.Nodes));

    private static int CountChecked(TreeNodeCollection nodes) => nodes.Cast<TreeNode>().Sum(n => (n.Checked ? 1 : 0) + CountChecked(n.Nodes));

    // Organization ---------------------------------------------------------------------------------------------------

    private void SetUpOrg()
    {
        _org.ImageList = Icons.Small;
        _org.ImageKey = "user";
        _org.SelectedImageKey = "star";
        foreach (Person root in _reports[0])
        {
            _org.Nodes.Add(CreatePersonNode(root));
        }

        _org.Nodes[0].Expand();
        _org.BeforeExpand += (s, e) => LoadChildren(e.Node!);
        _org.AfterExpand += (s, e) => NotifyCounts();
        _org.AfterSelect += (s, e) => ShowDetails(e.Node);
        _org.AfterCheck += (s, e) =>
        {
            // Checking a node checks its loaded descendants.
            if (_checking)
            {
                return;
            }

            _checking = true;
            SetChecked(e.Node!.Nodes, e.Node.Checked);
            _checking = false;
            NotifyCounts();
        };
        _org.AfterLabelEdit += (s, e) =>
        {
            if (e.Label is null)
            {
                return;
            }

            if (e.Label.Trim().Length == 0)
            {
                e.CancelEdit = true;
                return;
            }

            if (e.Node!.Tag is Person person)
            {
                string[] parts = e.Label.Split(' ', 2);
                person.FirstName = parts[0];
                person.LastName = parts.Length > 1 ? parts[1] : string.Empty;
            }
        };
        _org.ItemDrag += (s, e) =>
        {
            if (e.Item is TreeNode node)
            {
                _org.SelectedNode = node;
                DoDragDrop(node, DragDropEffects.Move);
            }
        };
        _org.DragEnter += (s, e) => e.Effect = e.Data!.GetDataPresent(typeof(TreeNode)) ? DragDropEffects.Move : DragDropEffects.None;
        _org.DragOver += (s, e) =>
        {
            TreeNode? target = _org.GetNodeAt(_org.PointToClient(new Point(e.X, e.Y)));
            TreeNode? dragged = e.Data!.GetData(typeof(TreeNode)) as TreeNode;
            e.Effect = dragged is not null && target is not null && CanMove(dragged, target) ? DragDropEffects.Move : DragDropEffects.None;
            if (target is not null)
            {
                _org.SelectedNode = target;
            }
        };
        _org.DragDrop += (s, e) =>
        {
            TreeNode? target = _org.GetNodeAt(_org.PointToClient(new Point(e.X, e.Y)));
            if (e.Data!.GetData(typeof(TreeNode)) is TreeNode dragged && target is not null)
            {
                MoveNode(dragged, target);
            }
        };
        _search.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                Find(_search.Text);
                e.SuppressKeyPress = true;
            }
        };
    }

    private TreeNode CreatePersonNode(Person person)
    {
        TreeNode node = new(person.Name) { Tag = person, ToolTipText = $"{person.Title}, {person.Department}\n{person.Email}", ImageKey = _reports[person.Id].Any() ? "users" : "user" };
        node.SelectedImageKey = node.ImageKey;
        if (!person.Active)
        {
            node.ForeColor = SystemColors.GrayText;
        }

        if (_reports[person.Id].Any())
        {
            node.Nodes.Add(new TreeNode(Placeholder));
        }

        return node;
    }

    /// <summary>Replaces the placeholder child with the person's direct reports (lazy loading).</summary>
    private void LoadChildren(TreeNode node)
    {
        if (node.Nodes.Count != 1 || node.Nodes[0].Text != Placeholder || node.Tag is not Person person)
        {
            return;
        }

        _org.BeginUpdate();
        node.Nodes.Clear();
        foreach (Person report in _reports[person.Id])
        {
            TreeNode child = CreatePersonNode(report);
            child.Checked = node.Checked;
            node.Nodes.Add(child);
        }

        _org.EndUpdate();
    }

    private void SetChecked(TreeNodeCollection nodes, bool value)
    {
        foreach (TreeNode node in nodes)
        {
            node.Checked = value;
            SetChecked(node.Nodes, value);
        }
    }

    private void ShowDetails(TreeNode? node)
    {
        _details.Text = node?.Tag switch
        {
            Person p => $"{p.Name}\n{p.Title}, {p.Department}\n{p.City}, {p.Country}\n{p.Email}\nHired {p.HireDate:d}, {p.Rating} stars\nReports: {_reports[p.Id].Count()}\nPath: {node.FullPath}",
            string path => $"Folder {path}\nLevel {node!.Level}, {node.Nodes.Count} children",
            _ => node?.Text ?? string.Empty,
        };
    }

    public TreeNode? AddChild(TreeNode? parent)
    {
        if (parent is null)
        {
            return null;
        }

        LoadChildren(parent);
        Person person = DemoData.People(1, seed: 500 + ++_added)[0];
        person.Id = _people.Count + 1000 + _added;
        person.ManagerId = (parent.Tag as Person)?.Id ?? 0;
        TreeNode node = CreatePersonNode(person);
        node.Text = $"New hire {_added}: {person.Name}";
        parent.Nodes.Add(node);
        parent.Expand();
        _org.SelectedNode = node;
        NotifyCounts();
        return node;
    }

    public void DeleteNode(TreeNode? node)
    {
        if (node is null)
        {
            return;
        }

        TreeNode? next = node.NextNode ?? node.PrevNode ?? node.Parent;
        node.Remove();
        _org.SelectedNode = next;
        NotifyCounts();
    }

    public void MoveSibling(TreeNode? node, int delta)
    {
        if (node is null)
        {
            return;
        }

        TreeNodeCollection siblings = node.Parent?.Nodes ?? _org.Nodes;
        int index = node.Index + delta;
        if (index < 0 || index >= siblings.Count)
        {
            return;
        }

        _org.BeginUpdate();
        node.Remove();
        siblings.Insert(index, node);
        _org.EndUpdate();
        _org.SelectedNode = node;
    }

    private static bool CanMove(TreeNode dragged, TreeNode target)
    {
        for (TreeNode? n = target; n is not null; n = n.Parent)
        {
            if (n == dragged)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Drag and drop: moves <paramref name="dragged"/> under <paramref name="target"/> (not into its own subtree).</summary>
    public bool MoveNode(TreeNode dragged, TreeNode target)
    {
        if (!CanMove(dragged, target) || dragged.Parent == target)
        {
            return false;
        }

        LoadChildren(target);
        _org.BeginUpdate();
        dragged.Remove();
        target.Nodes.Add(dragged);
        if (dragged.Tag is Person person && target.Tag is Person manager)
        {
            person.ManagerId = manager.Id;
        }

        target.Expand();
        _org.EndUpdate();
        _org.SelectedNode = dragged;
        Context.Log($"Moved {dragged.Text} under {target.Text}");
        return true;
    }

    private void ExpandLevels(int levels)
    {
        _org.BeginUpdate();
        void Expand(TreeNodeCollection nodes, int level)
        {
            foreach (TreeNode node in nodes)
            {
                if (level < levels)
                {
                    node.Expand();
                    Expand(node.Nodes, level + 1);
                }
            }
        }

        Expand(_org.Nodes, 0);
        _org.EndUpdate();
        NotifyCounts();
    }

    /// <summary>Finds a person by name: loads the path of managers down to the person and selects the node.</summary>
    public TreeNode? Find(string text)
    {
        Person? person = _people.FirstOrDefault(p => p.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase));
        if (person is null)
        {
            Context.Log($"\"{text}\" not found");
            return null;
        }

        Stack<Person> path = new();
        for (Person? p = person; p is not null; p = _people.FirstOrDefault(m => m.Id == p.ManagerId))
        {
            path.Push(p);
            if (p.ManagerId == 0)
            {
                break;
            }
        }

        TreeNodeCollection nodes = _org.Nodes;
        TreeNode? node = null;
        while (path.Count > 0)
        {
            Person step = path.Pop();
            node = nodes.Cast<TreeNode>().FirstOrDefault(n => n.Tag == step);
            if (node is null)
            {
                break;
            }

            if (path.Count > 0)
            {
                node.Expand();
                nodes = node.Nodes;
            }
        }

        if (node is not null)
        {
            _org.SelectedNode = node;
            node.EnsureVisible();
        }

        NotifyCounts();
        return node;
    }

    // Folders --------------------------------------------------------------------------------------------------------

    private void SetUpFolders()
    {
        _folders.ImageList = Icons.Small;
        _folders.ImageKey = "folder";
        _folders.SelectedImageKey = "folder-open";
        _folders.BeginUpdate();
        string[] roots = ["Documents", "Pictures", "Music", "Videos", "Projects", "Downloads", "Desktop", "Archive"];
        foreach (string root in roots)
        {
            _folders.Nodes.Add(CreateFolder(root, root));
        }

        _folders.EndUpdate();
        _folders.BeforeExpand += (s, e) =>
        {
            TreeNode node = e.Node!;
            if (node.Nodes.Count == 1 && node.Nodes[0].Text == Placeholder)
            {
                _folders.BeginUpdate();
                node.Nodes.Clear();
                Random random = new(((string)node.Tag!).GetHashCode(StringComparison.Ordinal) & 0x7fffffff);
                int folders = node.Level == 0 ? Context.Count(50, 10) : random.Next(2, 12);
                for (int i = 0; i < folders; i++)
                {
                    string name = $"{DemoData.Pick(random, DemoData.Words)}-{i + 1}";
                    node.Nodes.Add(CreateFolder(name, node.Tag + "/" + name));
                }

                for (int i = 0; i < random.Next(1, 6); i++)
                {
                    TreeNode file = new($"{DemoData.Pick(random, DemoData.Words)}.{DemoData.Pick(random, new[] { "txt", "png", "mp3", "docx" })}") { ImageKey = "file", SelectedImageKey = "file" };
                    node.Nodes.Add(file);
                }

                _folders.EndUpdate();
            }
        };
        _folders.AfterExpand += (s, e) => NotifyCounts();
        _folders.AfterSelect += (s, e) => ShowDetails(e.Node);
        _folders.NodeMouseDoubleClick += (s, e) => Context.Log("Opened " + e.Node?.FullPath);
    }

    private static TreeNode CreateFolder(string name, string path)
    {
        TreeNode node = new(name) { Tag = path };
        node.Nodes.Add(new TreeNode(Placeholder));
        return node;
    }

    public override void RunSmoke(Smoke smoke)
    {
        smoke.Step("lazy loading", () =>
        {
            TreeNode root = _org.Nodes[0];
            Smoke.Check(root.IsExpanded && root.Nodes.Count > 0 && root.Nodes[0].Text != Placeholder, "the root is loaded");
            TreeNode child = root.Nodes[0];
            child.Expand();
            Smoke.Check(child.Nodes.Count == 0 || child.Nodes[0].Text != Placeholder, "the child loaded its reports");
            ExpandLevels(3);
            Smoke.Check(CountNodes(_org.Nodes) > 10, "three levels loaded");
        });
        smoke.Step("check cascades", () =>
        {
            TreeNode root = _org.Nodes[0];
            root.Checked = true;
            Smoke.Check(root.Nodes.Cast<TreeNode>().All(n => n.Checked), "children checked");
            root.Checked = false;
            Smoke.Equal(0, CountChecked(_org.Nodes), "none checked");
        });
        smoke.Step("add, rename, move, delete", () =>
        {
            TreeNode root = _org.Nodes[0];
            int count = root.Nodes.Count;
            TreeNode added = AddChild(root)!;
            Smoke.Equal(count + 1, root.Nodes.Count, "added");
            added.Text = "Renamed hire";
            MoveSibling(added, -1);
            Smoke.Equal(count - 1, added.Index, "moved up");
            MoveSibling(added, 1);
            Smoke.Equal(count, added.Index, "moved down");
            DeleteNode(added);
            Smoke.Equal(count, root.Nodes.Count, "deleted");
        });
        smoke.Step("drag and drop reparenting", () =>
        {
            TreeNode root = _org.Nodes[0];
            TreeNode a = root.Nodes[0], b = root.Nodes[1];
            Smoke.Check(MoveNode(b, a), "moved under a sibling");
            Smoke.Equal(a, b.Parent, "new parent");
            Smoke.Check(!MoveNode(a, b), "a node cannot move into its own subtree");
            Smoke.Check(MoveNode(b, root), "moved back");
        });
        smoke.Step("search loads the path", () =>
        {
            _org.CollapseAll();
            Person deep = _people[^1];
            TreeNode? found = Find(deep.Name);
            Smoke.Check(found is not null && found.Tag is Person, "found");
            Smoke.Equal<TreeNode?>(found, _org.SelectedNode, "selected");
            Smoke.Check(found!.Level >= 2, $"a deep node (level {found.Level})");
        });
        smoke.Step("endless folders", () =>
        {
            TreeNode node = _folders.Nodes[0];
            for (int level = 0; level < 6; level++)
            {
                node.Expand();
                Smoke.Check(node.Nodes.Count > 0 && node.Nodes[0].Text != Placeholder, $"level {level} loaded");
                node = node.Nodes[0];
            }

            _folders.Sorted = true;
            _folders.Sorted = false;
            _folders.CollapseAll();
        });
    }
}
