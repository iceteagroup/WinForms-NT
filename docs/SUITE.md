# The Suite package

`IceTeaGroup.WinForms-NT.Suite` (`src/System.Windows.Forms.Suite`, assembly and namespace `System.Windows.Forms.Suite`)
holds the larger controls of business applications. It references System.Windows.Forms, never the other way round. It reads
the theme and drawing helpers of System.Windows.Forms, which are internal, so the package asks for exactly the
WinForms-NT version it was built with.

- [DockWorkspace](#dockworkspace): panes that the user arranges
- [The package](#the-package)

## DockWorkspace

![A workspace with tool panes around documents](images/suite/docking.png)

A `DockWorkspace` holds `DockPane`s. A **tool** pane is docked at an edge, a **document** is a tab in the middle. A pane is
a `Panel`: put controls into it.

```csharp
using System.Windows.Forms.Suite;

DockWorkspace workspace = new() { Dock = DockStyle.Fill };
workspace.Panes.AddTool("files", "Files", tree);
workspace.Panes.AddTool("properties", "Properties", grid, DockEdge.Right).PaneSize = new Size(260, 200);
workspace.Panes.AddDocument("readme", "Readme", editor);
```

### Where a pane is

`DockPane.State` says it, and setting it moves the pane:

| State | The pane is |
|---|---|
| `Docked` | in the workspace, alone or as a tab beside others |
| `AutoHidden` | behind a button at its edge; it slides out over the workspace when the mouse rests on the button or the button is clicked |
| `Floating` | in a window of its own, which can hold several panes side by side and as tabs |
| `Hidden` | not shown |

A pane that leaves its docked place keeps it: `DockBack`, the pin and showing it again bring it back to exactly that place
and tab position, even when all its neighbors have left too.

| To | Call |
|---|---|
| dock at an edge of the workspace | `DockToEdge(pane, edge, size)` |
| dock beside another pane | `DockBeside(pane, target, edge, size)` |
| make it a tab beside another pane | `TabWith(pane, target, index)` |
| make it a document tab | `DockAsDocument(pane)` |
| give it a window | `Float(pane, bounds)` |
| put it behind the edge, and back | `AutoHide(pane)`, `DockBack(pane)` |
| show it and give it the focus | `Activate(pane)` |
| close it as the user does | `Close(pane)`, `CloseDocuments(except)` |

`BeginUpdate` and `EndUpdate` around many changes lay out once.

### Dragging

![The guides while a pane is dragged](images/suite/docking-guides.png)

The user drags a tab, a caption (the whole group) or the bar of a window. Guides show the places, and the blue area the one
the pane would take. **Nothing moves until the button is released**: Escape leaves everything as it was. Control while
dragging gives the pane a window wherever the mouse is. A double click on a caption gives the pane a window, and docks it
back.

`DockPane.AllowedPlaces` limits where the user can put a pane, `AllowDragging = false` turns dragging off. Code can still
move panes anywhere.

### Closing

`CanClose = false` takes the button away. `CloseAction` says whether closing hides the pane or disposes it; by default a
tool pane is hidden and a document is disposed. `DockPane.Closing` and `DockWorkspace.PaneClosing` can cancel it (unsaved
changes), `PaneClosed` follows.

### Saving the arrangement

`SaveLayout` gives a JSON text and `LoadLayout` takes it (`SaveLayoutFile`, `LoadLayoutFile` for files). Panes are found by
`DockPane.Name`.

```csharp
workspace.PaneRequested += (s, e) =>
{
    // The layout names a pane that is not there (a document of the last session): make it.
    if (e.Name.StartsWith("file:"))
    {
        e.Pane = OpenFile(e.Name[5..]);
    }
};
workspace.LoadLayoutFile(path);
```

A text that is no layout throws a `FormatException` before anything changes. A pane the text does not name (a new version of
the application) is placed at its own edge, and a window that was on a screen that is gone opens on one that is there.

### Keyboard

| Keys | |
|---|---|
| Ctrl+Tab, Ctrl+Shift+Tab | the list of all panes, the last used first; it stays while Ctrl is down |
| Ctrl+F4 | closes the document |
| Shift+Escape | closes the tool pane |
| Alt+- | the menu of the pane, with every place it can go to |
| Alt+Shift+arrows | moves the nearest splitter |
| Escape | leaves a pane that slid out; cancels a drag |

`ShortcutsEnabled = false` turns them off. `PaneMenuOpening` adds commands to the menu.

### Look

![Dark, with documents side by side and a pane that slid out](images/suite/docking-dark.png)

The control follows the theme (light and dark) and `RightToLeft`. A theme can set the palette entries `Dock.Back`,
`Dock.Content`, `Dock.Text`, `Dock.DimText`, `Dock.Border`, `Dock.Caption`, `Dock.ActiveCaption`, `Dock.Hot` and
`Dock.Preview`; without them they are mixed from the colors every theme has. The texts are translated into the 13 languages
of WinForms-NT.

### Screen readers and agents

Each group is a list of tabs with its tabs and buttons, each pane a pane with its title. Through the MCP server
([MCP.md](MCP.md)) an agent reads the panes with their places as rows, and has the actions `activate`, `close`, `float`,
`auto_hide`, `dock_back`, `dock_as_document`, `dock_to_edge`, `dock_beside`, `tab_with`, `save_layout` and `load_layout`.

### Large workspaces

Measured with 1,000 documents (a text box in each) and 40 tool panes in a window of 1200 x 800, headless Release build on a
4-core Linux container:

| | |
|---|--:|
| Adding the 1,000 documents one by one, without `BeginUpdate` | 581 ms |
| Switching to another document, painted | 5 ms |
| `SaveLayout` | 3 ms |
| `LoadLayout`, painted | 122 ms |
| Resizing the window, per step | 6 ms |

## The package

`tools/pack-suite.sh [--version <version>]` builds it into `artifacts/packages`, with the satellite assemblies. The
`Publish` workflow does not build it yet.
