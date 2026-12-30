# WinForms-NT Suite

`IceTeaGroup.WinForms-NT.Suite` adds the larger controls of business applications to
[WinForms-NT](https://winforms-nt.org). They are in a package of their own, so that applications that do not use them
do not carry them.

| Control | What it does |
|---|---|
| `DockWorkspace` | Tool panes around tabbed documents. The user drags them to other places, into windows of their own or behind the edges; the arrangement is saved as a text and loaded again |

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

The whole description: [docs/SUITE.md](https://github.com/iceteagroup/WinForms-NT/blob/main/docs/SUITE.md).
