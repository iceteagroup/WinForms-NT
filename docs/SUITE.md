# The Suite package

`IceTeaGroup.WinForms-NT.Suite` (`src/System.Windows.Forms.Suite`, assembly and namespace `System.Windows.Forms.Suite`)
holds the larger controls of business applications. It references System.Windows.Forms, never the other way round. It reads
the theme and drawing helpers of System.Windows.Forms, which are internal, so the package asks for exactly the
WinForms-NT version it was built with.

- [DockWorkspace](#dockworkspace): panes that the user arranges
- [TreeDataGrid](#treedatagrid): a tree with columns, or a flat table
- [LookupBox](#lookupbox): a field that takes one or several items of a list, which is searched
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

## TreeDataGrid

![A plan of projects as a tree with columns](images/suite/treedatagrid.png)

A `TreeDataGrid` is a grid whose rows can have children: a tree with columns, or a flat table. It orders and filters the rows,
selects rows or cells, lets the user change values and drag rows to other places, and stays fast with hundreds of thousands of
rows.

```csharp
using System.Windows.Forms.Suite;

TreeDataGrid grid = new() { Dock = DockStyle.Fill, ItemsSource = projects, ChildrenMemberPath = "Tasks" };
grid.Columns.AddText("Name", "Name", TreeDataGridLength.Star());
grid.Columns.AddText("Cost", "Cost", 110).Format = "C0";
grid.Columns.AddCheckBox("Approved", "Approved");
```

### Rows

`ItemsSource` takes a list, a `DataTable` or a `BindingSource`. Lists that tell of their changes (`ObservableCollection`,
`BindingList`) are followed, also when another thread changes them, and so are the items that are in view
(`INotifyPropertyChanged`).

| Property | |
|---|---|
| `ChildrenMemberPath` | the property with the children; without it the rows are flat |
| `HasChildrenMemberPath` | says whether there are children, so that they are read only when the row is opened (folders of a disk) |
| `IsExpandedMemberPath` | a `bool` of the item that says whether it is open, and gets what the user does |

A view model can own the rows instead. A `TreeDataGridSource<T>` has the items, the columns, the order, the filter and the
selection, without a control; one or several grids show it:

```csharp
Files = new TreeDataGridSource<FileNode>(roots, f => f.Children, f => f.IsFolder)
    .WithTextColumn("Name", f => f.Name, (f, v) => f.Name = v, c => c.Width = TreeDataGridLength.Star())
    .WithTextColumn("Size", f => f.Size, configure: c => c.StringFormat = "N0")
    .WithCheckBoxColumn("Hidden", f => f.IsHidden, (f, v) => f.IsHidden = v);

grid.Source = Files;
```

Its members work without a grid too, for tests of the view model: `Rows`, `Expand`, `ExpandAll`, `CollapseAll`, `SortBy`,
`Filter`, `SelectedItems`, `MoveRows`, `FindRow`, `FindPath`. A `TreeDataGridPath` such as `2.0.5` says where an item is in the
hierarchy of the application, whatever the order on the screen is.

### Columns

| Column | |
|---|---|
| `TreeDataGridTextColumn` | a text, with `Format`, `TextAlignment`, `WrapsText` (the rows get the height that they need) and `TrimsText` |
| `TreeDataGridCheckBoxColumn` | a check box, `IsThreeState` for a null |
| `TreeDataGridTemplateColumn` | a control of the application for each cell in view |
| `TreeDataGridRowNumberColumn` | the number of the row |
| `TreeDataGridRowHeaderColumn` | selects the whole row, also when cells are selected |

A `Width` is `Auto` (as wide as the cells that were in view), pixels, or a share such as `2*`, within `MinWidth` and
`MaxWidth`. `ColumnFitting = FitToViewport` makes all fit in the width of the grid. `FrozenColumnCount` keeps the first ones in
view. `ShowsExpander` puts the arrows of the hierarchy into another column than the first.

A template makes a control and fills it for a row. The controls are used again while the grid scrolls:

```csharp
grid.Columns.AddTemplate("Progress", TreeDataGridCellTemplate.For<ProgressBar, Job>((bar, job) => bar.Value = job.Percent));
```

`CellFormatting` gives a cell another text, color, font or a picture, and `CellPainting` and `HeaderPainting` let the
application draw it.

### Order and filter

A click on a header orders the rows, another one the other way round, and with `AllowTriStateSorting` a third one takes the
order away. Shift and a click add a column to the order, Ctrl and a click take every order away. Siblings are ordered among
themselves. `ColumnSorting` can change or cancel it, `SortMemberPath` and `SortComparer` say by what; in code there are `SortBy`,
`ClearSort` and the commands `SortCommand` and `ResetSortCommand` of the source.

`Filter` says which items show. Those above one that shows do too, and are opened; when the filter goes, the rows are as open as
before.

### Selection

`SelectionUnit` is `Row` or `Cell`, `SelectionMode` is `None`, `Single` or `Multiple`. `SelectedItem` and `SelectedItems` can be
set, also to items below closed rows. The selection stays when rows are ordered, filtered or moved, and with
`PreserveSelectionOnSourceReset` also when a list is filled again with the same items.

### Editing

F2 and a double click open the editor of a cell; `BeginEditGestures` of a column can be another combination of `F2`, `DoubleTap`,
`Tap`, `Enter`, `Space`, `Typing` and `WhenSelected`. Enter keeps the value, Escape leaves the item as it was, Tab goes on in the
next cell. A text that can't become a value stays in the editor, with the reason below it. `CellEditStarting`, `CellEditEnding`,
`CellEditEnded` and `CellEditFailed` tell of it, an `IEditableObject` is told too. `IsEnabledSelector` turns single cells off; an
editor that is open in one closes.

`RowActivated` and `RowActivationCommand` run with a double click or Enter (`RowActivationGestures`), not from a button inside a
cell.

### Moving rows

With `CanUserReorderRows` the user drags rows before, after or into others, and they move in the lists of the application. Nothing
moves until the button is released, and Escape leaves everything as it was. The grid scrolls near its edges and opens a closed
row when the mouse rests on it. `RowDragStarting`, `RowDragOver` and `RowDrop` can change the place, refuse it or do it another
way; with `Data` in `RowDragStarting` the rows are dragged to other controls and applications. Between ordered rows there is no place to
drop, but into one there is.

### Keyboard

| Keys | |
|---|---|
| arrows, Page Up, Page Down, Home, End | move; with Shift they select, with Ctrl they move without selecting |
| Right, Left | open and close a row, or go to the first child and to the parent |
| `+`, `-`, `*` | open, close, open all siblings |
| letters | go to the next row that begins with them |
| F2, Enter, Space | edit, activate, select or check |
| Ctrl+A, Ctrl+C | select all, copy as a table for a spreadsheet |
| Ctrl+Left, Ctrl+Right | go to another column |
| F3, Shift+F3, Ctrl+F3 | order by it, add it to the order, take the order away |
| Ctrl+Plus, Ctrl+Minus | make it wider and narrower |
| Alt+Up, Alt+Down, Alt+Right, Alt+Left | move the row among its siblings, into the one above, out of its parent |

### Look

![Dark, from right to left, with two orders and an error](images/suite/treedatagrid-dark.png)

`GridLines`, `AlternatingRows`, `ShowSelectionHighlight`, `RowHeight`, `HeaderHeight`, `HeadersVisible`, `Indent` and `EmptyText`
change the look. The control follows the theme and `RightToLeft`. A theme can set the palette entries `TreeDataGrid.DimText`,
`.Line`, `.Border`, `.Header`, `.HeaderText`, `.HeaderHot`, `.Alternating`, `.Selected`, `.SelectedInactive` and `.SelectedText`;
without them they are mixed from the colors every theme has. The texts are translated into the 13 languages of WinForms-NT.

### Screen readers and agents

The grid is a table with a row of headers; rows say their level and whether they are open. Through the MCP server
([MCP.md](MCP.md)) an agent reads the rows with their paths, and has the actions `expand`, `collapse`, `expand_all`,
`collapse_all`, `scroll_to`, `select`, `clear_selection`, `activate`, `set_value`, `sort`, `clear_sort` and `move`.

### Large lists

Measured with 1,000 groups of 99 items, 100,000 rows in all, in a window of 800 x 600, headless Release build on a 4-core Linux
container, each painted:

| | |
|---|--:|
| Opening all groups | 90 ms |
| Ordering by a number | 95 ms |
| Filtering | 250 ms |
| Scrolling to a far row | 6 ms |

## LookupBox

![Several people as tokens, and the list with what was searched for](images/suite/lookupbox.png)

A `LookupBox` is a field that takes one or several items of a list. The list drops down with columns or as a tree, and what the
user writes searches in it. It stays fast with a hundred thousand items.

```csharp
using System.Windows.Forms.Suite;

LookupBox manager = new() { ItemsSource = people, DisplayMemberPath = "Name", ValueMemberPath = "Id", PlaceholderText = "Name or city" };
manager.Columns.AddText("Name", "Name", TreeDataGridLength.Star());
manager.Columns.AddText("City", "City", 110);
manager.DataBindings.Add("SelectedValue", projects, "ManagerId");

LookupBox team = new() { ItemsSource = people, DisplayMemberPath = "Name", SelectionMode = LookupSelectionMode.Multiple, MaxTokenLines = 3 };
```

### Items

`ItemsSource` is any list; what the list and its items tell of their changes shows at once. `DisplayMemberPath` or `DisplaySelector`
say what the field shows of an item, `ValueMemberPath` what its value is. The `Columns` are those of the
[TreeDataGrid](#columns); without any the list shows the texts. `ChildrenMemberPath` makes it a tree. `Filter` leaves items out,
for a field that depends on another one, and `IsEnabledSelector` shows items that can't be taken.

### What is selected

| | |
|---|---|
| `SelectedItem`, `SelectedValue` | the item and its value, for one |
| `SelectedItems`, `SelectedValues` | all of them, in the order in which they were taken |
| `SelectionChanged` | after every change |
| `SelectionChangeCommitted` | after one by the user |

**A value stays when the list doesn't have its item.** It can be set before the list, the field shows the item as soon as there
is one, and a record isn't changed by a list that is too short.

`SelectionMode` is `Single` or `Multiple`. With several the list has check boxes and stays open, and has a line with "Select all",
which means everything that was found, and with the number of selected ones: a click on it shows only those.
`MaxSelectionCount` is a limit for the user. The field shows them as `Tokens`, as `Text` or as their `Count`
(`SelectionDisplay`); tokens take up to `MaxTokenLines` lines, the field grows with them, and "+3" stands for those that have no
room.

### Search

Upper and lower case and accents make no difference. `SearchMode` is `Words` (every word somewhere, in any column: `ber smi` finds
Smith in Berlin), `Contains`, `StartsWith`, or `None` for a field that nobody can write in.

`SearchProvider` asks a server or a database instead of a list, when the user has stopped writing for `SearchDelay` milliseconds.
A search that is no longer wanted is cancelled, and a late answer doesn't replace a newer one:

```csharp
customer.SearchProvider = async (text, cancel) => await service.FindCustomersAsync(text, cancel);
```

With `AllowNewItems` the user can write what isn't in the list. `NewItemRequested` makes the item:

```csharp
labels.AllowNewItems = true;
labels.NewItemRequested += (s, e) => { names.Add(e.Text); e.Item = e.Text; };
```

Several can be pasted, one on each line or with one of the `Separators` between them.

### Keyboard

| Keys | |
|---|---|
| Down, F4, Alt+Down | open the list; F4 and Alt+Up close it |
| Up, Down, Page Up, Page Down, Ctrl+Home, Ctrl+End | move in it |
| Right, Left | open and close a row of a tree, while nothing is written |
| Enter | takes the item, with several it checks or unchecks it |
| Tab | takes the item that was searched for, and goes on to the next field |
| Escape | closes the list and leaves everything as it was; with several, those that were checked stay |
| Ctrl+Enter | makes a new item of what was written |
| Ctrl+A | with several, checks everything that was found, while nothing is written |
| F6 | with several, shows only those that are selected |
| Left, Right, Delete, Backspace | go over the tokens and take one away |

### Look

![Dark, with a tree](images/suite/lookupbox-dark.png)

The field is as high as a `ComboBox` and follows the theme and `RightToLeft`. `PlaceholderText`, `ShowClearButton`,
`ColumnHeadersVisible`, `MaxDropDownItems`, `DropDownWidth` and `DropDownResizable`, with which the user changes the size of the
list, change the look. The texts are translated into the 13 languages of WinForms-NT.

### Screen readers and agents

The field is a combo box that says its text and whether it is open; tokens, buttons and the rows of the list are its children. Through the MCP
server ([MCP.md](MCP.md)) an agent reads the items with their values, and has the actions `select`, `unselect`, `clear`, `search`,
`expand` and `collapse`.

### Large lists

Measured with 100,000 items in two columns, headless Release build on a 4-core Linux container:

| | |
|---|--:|
| Opening the list | 160 ms |
| The first letter that is written | 220 ms |
| Eight letters, one after the other | 190 ms |
| Selecting all | 360 ms |
| Setting `SelectedValue` | 75 ms |

## The package

`tools/pack-suite.sh [--version <version>]` builds it into `artifacts/packages`, with the satellite assemblies. The
`Publish` workflow does not build it yet.
