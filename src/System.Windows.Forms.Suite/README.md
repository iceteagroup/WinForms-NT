# WinForms-NT Suite

`IceTeaGroup.WinForms-NT.Suite` adds the larger controls of business applications to
[WinForms-NT](https://winforms-nt.org). They are in a package of their own, so that applications that do not use them
do not carry them.

| Control | What it does |
|---|---|
| `DockWorkspace` | Tool panes around tabbed documents. The user drags them to other places, into windows of their own or behind the edges; the arrangement is saved as a text and loaded again |
| `TreeDataGrid` | A grid whose rows can have children, with ordering, filtering, selection of rows or cells, editing, dragging of rows and controls in cells; 100,000 rows are no problem |
| `LookupBox` | A field that takes one or several items of a list with columns or of a tree. What the user writes searches in it, or on a server; several items show as tokens |

## Install

```shell
dotnet add package IceTeaGroup.WinForms-NT.Suite --prerelease
```

The package needs exactly the same version of `IceTeaGroup.WinForms-NT`: update both together.

## Quick start

```csharp
using System.Windows.Forms.Suite;

DockWorkspace workspace = new() { Dock = DockStyle.Fill };
Controls.Add(workspace);

workspace.Panes.AddTool("files", "Files", new TreeView());
workspace.Panes.AddTool("log", "Log", new ListBox(), DockEdge.Bottom);
workspace.Panes.AddDocument("readme", "Readme", new RichTextBox());

string layout = workspace.SaveLayout();   // JSON
workspace.LoadLayout(layout);
```

A tree with columns:

```csharp
TreeDataGrid grid = new() { Dock = DockStyle.Fill, ItemsSource = projects, ChildrenMemberPath = "Tasks", CanUserReorderRows = true };
grid.Columns.AddText("Name", "Name", TreeDataGridLength.Star());
grid.Columns.AddText("Cost", "Cost", 110).Format = "C0";
grid.Columns.AddCheckBox("Approved", "Approved");
```

A field with a list that is searched:

```csharp
LookupBox manager = new() { ItemsSource = people, DisplayMemberPath = "Name", ValueMemberPath = "Id" };
manager.Columns.AddText("Name", "Name", TreeDataGridLength.Star());
manager.Columns.AddText("City", "City", 110);
manager.DataBindings.Add("SelectedValue", project, "ManagerId");
```

The whole description: [docs/SUITE.md](https://github.com/iceteagroup/WinForms-NT/blob/main/docs/SUITE.md).
