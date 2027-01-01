# Modern controls

The modern controls of Wisej.NET 4.2 (`Wisej/Wisej.Framework/Web/Controls/Modern` in iceteagroup/Wisej.NET, branch
`4.2.0`) brought to WinForms-NT, in System.Windows.Forms (namespace `System.Windows.Forms`, sources in
`src/System.Windows.Forms/Modern`).

## Approach

- **The C# shape is kept**: public types, properties, events, enums, collections, models, event args, defaults,
  attributes that exist in .NET (`Category`, `Description`, `DefaultValue`, `Browsable`...), XML docs.
- **The web side is replaced**: in Wisej a control sends its state to a JavaScript widget (`OnWebRender`,
  `OnWebEvent`, `wisej.web.*.js`) styled by a theme mixin (`*.mixin.theme`). Here each control paints itself with
  System.Drawing.Managed (`OnPaint`) and handles mouse, keyboard and focus as a Windows Forms control. The JS widget
  and the mixin are the specification of the look and behavior.
- Wisej-only infrastructure is mapped: `Wisej.Web.Control` → `System.Windows.Forms.Control`,
  `AddHandler(nameof(X), value)` → `Events.AddHandler(s_xEvent, value)`, `ApiCategory`/`SRDescription`/
  `IWisejControl`/`AppearanceKey`/`Update()` (client refresh) → removed or `Invalidate()`.
- **Colors**: every mixin color becomes a theme palette name (`"ChipLabel.Success"`), read with
  `ModernTheme.Get(name, lightDefault, darkDefault)`: themes can restyle the modern controls, and all built-in
  themes work without defining them. Fonts, paddings and radii come from the mixin at 96 DPI.
- Popups (command palette, tooltips, menus) use `Control.NTShowPopup`.
- No native calls, no window messages (the `NoNativeCodeTests` rule applies).

## Not ported (yet)

- `Modern/RichTextBox`: not a separate control. Its HTML/RTF converter, `Html`, `ExecuteCommand` and toolbar became part of
  the Windows Forms `RichTextBox` (docs/RICHTEXTBOX.md); the Markdown converter is not ported.
- `MapView` draws OpenStreetMap-style tiles only when a tile source is reachable; otherwise the markers on a plain
  background.

## Status

| Group | Controls | State |
|---|---|---|
| Visual | ChipLabel, Avatar, AvatarGroup, SegmentedButton/ChipGroup, MeterBar, RadialGauge, Sparkline, KpiPanel, HeatmapCalendar, ChartView, EmptyState | done |
| Workflow | Stepper, Timeline, ApprovalTrail, ActionCard, ActionCardList, CommandPalette, DropZone, QueryBuilder/Filtering, DiffViewer | done |
| Planning | KanbanBoard, GanttView, SchedulerView, OrgChart, MapView | done (tiles: OSM/Azure/custom via HttpClient, off in tests) |
| Grid columns | DataGridViewSubtitleColumn, DataGridViewChipColumn, DataGridViewAvatarColumn, DataGridViewMeterColumn, DataGridViewSparklineColumn, DataGridViewActionsColumn (DataGridViewVisualCell) | done |
| Grid filters | DataGridView: filter menus, filter row and search; a WinForms-NT addition, see [below](#datagridview-filters) | done |
| Chat | ChatBox, MarkdownView, HtmlView: WinForms-NT additions, not in Wisej; see [below](#chatbox-markdownview-and-htmlview) | done |

## MediaPlayerView

`Modern/MediaPlayerView` is not a Wisej.NET port: it is the video control of WinForms-NT's audio and video support,
styled like the modern controls (theme palette names `MediaPlayerView.Accent`, `MediaPlayerView.AudioBack`,
`MediaPlayerView.AudioFore`). See [MEDIA.md](MEDIA.md).

## ChatBox, MarkdownView and HtmlView

`MarkdownView` and `HtmlView` show formatted text; `ChatBox` shows a conversation made of it and an input. SDM
(`System.Drawing.Markup`, IceTeaGroup.SystemDrawing-NT 4.2.1-beta.6 or later) reads, lays out and draws the text; the
controls add selection, links, controls inside the text, scrolling, theme colors and automation. No WinForms-NT
assembly has SDM's markup types in its API. All three are in the toolbox and the designer.

```csharp
MarkdownView notes = new() { Text = "# Order 2041\n\n- 24 x **Outback Lager**", Dock = DockStyle.Fill };
notes.LinkClick += (s, e) => OpenLink(e);
HtmlView invoice = new() { Html = html, StyleSheet = "h1 { font-size: 20px }", Dock = DockStyle.Fill };
```

- The text takes the font and `ForeColor` of the control. `StyleSheet` is CSS of the application on top of it.
- The control loads and opens nothing: `ImageLoading` occurs for each image source (set `Image`, or call `SetImage`
  later), `LinkClick` for a link.
- `BlockTemplates` puts controls in the text: ` ```chart ` in Markdown and `<object name="chart">` in HTML become the
  control that the function of the template `chart` returns for the block (`MarkupBlock`). It keeps its size, and takes
  the width of the text when it is docked or anchored left and right.
- `CodeHighlighter` colors code: the function gets the language (`cs` for ` ```cs `) and the code, and returns the parts
  that look different (`MarkupHighlight`), or null. There are no rules for any language in the control.
- `TagHandlers` shows tags of the application, in HTML and inside Markdown:
  `view.TagHandlers["mention"] = tag => MarkupTagContent.FromText("@" + tag.Text, "color: teal")`. `FromContent` keeps
  what is in the tag, `FromHtml` shows HTML, and `FromObject` shows the control of the template in `BlockTemplates` with
  the name of the tag, in the line or as a block; the template gets the data of the function in `MarkupBlock.Data`.
  The size given to `FromObject` is that of the frame shown without a template.
- `MarkdownView.AppendText` adds text as it arrives, from any thread. Only the end of the document is read again.
- The user selects with the mouse and the keyboard (`IsTextSelectionEnabled`), and copies; `Select`, `SelectedText`.

`ChatBox` knows nothing about where messages come from or go to: a colleague, a service, a log, a program.

```csharp
chat.User = me;
chat.MessageSent += (s, e) => service.Post(e.Message);           // the user sent something

ChatBoxMessage answer = chat.Messages.Add(anna);                  // an empty message ...
await foreach (string text in service.ReadAsync())
{
    answer.AppendText(text);                                      // ... that grows, from any thread
}

chat.CanAttach = true;                                            // add button, drop and paste of files
chat.AttachmentAdding += (s, e) => e.Cancel |= e.Attachment.Length > 25_000_000;

chat.Tools.Add(new ChatBoxTool("Urgent") { Kind = ChatBoxToolKind.Toggle });
chat.Tools.Add(new ChatBoxTool("Copy") { Placement = ChatBoxToolPlacement.Message });
chat.PartTemplates["approval"] = part => new ApprovalCard((Order)part.Data);
answer.Parts.Add(new ChatBoxPart("approval", order));             // a control between the texts of a message
```

- **Messages** have a sender, a time, a status and parts: text (Markdown, plain or HTML), attachments, and parts of
  the application's own types with a control for each (`PartTemplates`; `BlockTemplates` for controls inside the text).
  `Messages.ToJson` and `LoadJson` keep a conversation.
- **Sending**: `MessageSending` (change it or cancel), the message in `Messages`, then `MessageSent`. Enter sends and
  Shift+Enter starts a line (`SendOnEnter`). With `IsBusy` the send button is a stop button (`StopClick`).
- **Tools** are buttons, toggles or menus in the header, beside the input or under each message. Toggles under messages
  keep their state in `ChatBoxMessage.CheckedTools`.
- **Attachments**: with `CanAttach` the message box has an add button (the file dialog), files can be dropped anywhere
  on the control, and files and pictures pasted into the input. `AllowedExtensions` limits them. `AttachmentAdding` occurs
  for each file and can refuse it. The files wait in `Attachments`, shown above the text with a thumbnail or their size
  and a remove button, and go with the next message. The control uploads nothing: the application reads the content with
  `ChatBoxAttachmentPart.OpenRead`, and sets `Progress` and `Error`, from any thread. The message cannot be sent while a
  file is loading or has an error. `FromFile` and `FromBytes` make attachments in code.
- **Suggestions** and `TypingUsers` are collections.
- **Scrolling**: the list follows its end until the user scrolls up. `LoadOlder` occurs at the first message;
  `Messages.InsertOlder` adds above it and the view stays where it is.
- **Regions**: `Header`, `InputArea` and `EmptyView` take a control that replaces the whole region, `IsReadOnly` removes the
  input, and `Send(text)` sends from a replaced one.
- **Colors**: palette names `ChatBox.*` and `Markdown.*`; a theme without them gets the default colors.

Messages out of view are laid out and not drawn. Code is shown without syntax colors.

![ChatBox, light](images/modern/chatbox-light.png)
![ChatBox, dark](images/modern/chatbox-dark.png)

## DataGridView filters

Any `DataGridView` filters and searches its rows: bound to a list, a `DataTable` or a `BindingSource`, unbound, or virtual.
The names and conditions are those of WPF NT's `DataGridFilter`.

```csharp
grid.AllowUserToFilterRows = true;                          // a filter button in each column header
grid.ShowFilterRow = true;                                  // a box below each header
grid.Filters.Set("Total", ">=100");                         // in code: the property or the name of the column
grid.Filters.Set("City", "", ["Berlin", "Paris"]);
grid.SearchText = "smith \"new york\"";                     // each of the words, in any column
```

- **Filter menu** (`AllowUserToFilterRows`, Ctrl+Shift+L, `ShowFilterMenu(column)`): a condition that fits the type of the
  column, and the column's values with their number of rows, with a search box when there are more than eight. The values are
  those of the rows that the other columns' filters let through. Enter applies, Escape closes.
- **Filter row** (`ShowFilterRow`): filters while the user types. Enter applies at once, Escape clears the box, Tab goes to
  the next one, Down into the rows, Up from the first row back. It takes `berlin` (contains; a number or a date: equals),
  `=x`, `<>x`, `!x` (does not contain), `a*`, `*z`, `a*b?`, `>10`, `>=10`, `<10`, `<=10`, `10..20`, `=` (blank), `<>` (not
  blank); dates also by year or month (`2026`, `2026-03`). A condition that can't be read is red and filters nothing. A check
  box column has a check box: all rows, the checked ones, the others.
- Texts are compared as the cells show them (`Format`, `CellFormatting`, the list of a combo box column), without case and
  accents. Numbers and dates are read in the culture of the column's cell style, else the current one.
- `CanUserFilter` of a column: false for no button, no box, and no search in it. Button, image, sparkline and actions
  columns have no values to filter by.
- **Rows** that don't pass are hidden, not removed: indexes, `DataBoundItem`, the data source and its own filter stay as they
  are. A row that the application hides stays hidden when the filters are cleared. Rows that a filter hides can't be
  selected, so Ctrl+A and Delete leave them alone. The current cell goes to the nearest row that is shown.
- An edited row stays until the filters change (`ApplyFilters` filters again); added rows are filtered at once.
- `Filtering` with `Handled = true` leaves the filtering to the application, for example in a database; `FilterChanged` follows
  each change. `Filters` is a collection of `DataGridViewColumnFilter` (`Member`, `Condition`, `Values`) to save and restore;
  `Update` makes several changes at once.
- Colors: the palette names `DataGridViewFilter.Active` (the button of a filtered column) and `DataGridViewFilter.Error`.
- MCP: `filter`, `clear_filter`, `search`, `filter_values`, `open_filter` ([MCP.md](MCP.md)).

Not covered: one condition per column (a range counts as one). The filter row needs the column headers. A position of the
data source that the application sets to a hidden row leaves the grid without a current cell.

![Filter menu and filter row, light and dark](images/modern/datagridview-filter.png)

### Speed

100,000 objects in a `BindingList` with five columns (text, numbers, date, check box), measured by the test
`HundredThousandRows` on a 4-core Linux machine, the slowest of three runs:

| | |
|---|---|
| condition on a text column | 62 ms |
| condition on a number column | 64 ms |
| search for two words in all columns | 263 ms |
| opening the menu of a column with 20,000 different values | 335 ms |
| clearing the filters | 38 ms |

The rows stay shared: filtering creates no `DataGridViewRow` objects.

## DataGridView columns

`DataGridViewColumns/` ports the Wisej columns: the C# API is kept (members, events, `DataGridViewVisualCellEventArgs`,
`ToneMap`, `Thresholds`, `Actions`, `Clone`, validation). `DataGridViewVisualCell` paints the layout of the web renderer
(`wisej.web.datagrid.NewControlsCell.js`) in `Paint` (background, border, then the column's content inside the cell
style padding), hit-tests the interactive parts (avatar, chip, chip close button, action buttons, the "…" overflow
menu, a `ContextMenuStrip`) and raises the column events on click, Enter/Space (default part), Delete (chip close) and
Alt+Down (overflow). Colors are `DataGridViewVisualCell.*` palette names (`Neutral`, `Primary`, `Success`, `Warning`,
`Danger`, `Border`, `Track`, `Text`, `ActionBack`, `Soft<Tone>`, `Avatar<N>Back/Fore`); the second-line and chip fonts
are the theme fonts `DataGridViewVisualCell.Detail` (default: 11 px monospace) and `DataGridViewVisualCell.Chip`
(12 px), e.g. `"fonts": { "DataGridViewVisualCell.Detail": "Inter, 12px" }`.

### Commands

An action of `DataGridViewActionsColumn`, and the `DataGridViewButtonColumn` and `DataGridViewLinkColumn` of Windows
Forms, can run an `ICommand`:

```csharp
grid.Columns.Add(new DataGridViewButtonColumn
{
    Text = "Ship", UseColumnTextForButtonValue = true,
    Command = viewModel.ShipCommand        // gets the row's object as its parameter
});
actions.Actions.Add(new CardAction
{
    Text = "Cancel",
    CommandMember = "CancelCommand",       // an ICommand property of the row's object
    VisibleMember = "IsOpen"
});
```

- `Command` is one command for all the rows. `CommandMember` names the property of the row that returns its own command,
  and is used instead of `Command`.
- The parameter is the property that `CommandParameterMember` names, or the row's object: the data-bound item, or the
  `DataGridViewRow` in a grid without a data source (where the members are column names).
- The button is disabled when the property that `EnabledMember` names is false, or when `CanExecute` returns false for
  the row. A disabled button or link raises no `CellContentClick`. `VisibleMember` (actions only) hides the action.
- `CellContentClick` or `ActionClick` is raised first, then the command runs if `CanExecute` still allows it.
- `CanExecute` is asked for the rows on screen, not for the whole list; `CanExecuteChanged`, from any thread, repaints
  the column.

Other controls that run commands, with the same order (event, then command) and disabled in the same way:

- `ActionCard` and `ActionCardList` use the command properties of their `CardAction`s. The object is the record of the card in
  a list, the `DataContext` of a single card, or else the card.
- `LinkLabel.Command`: the parameter is `CommandParameter`, or the `LinkData` of the clicked link.
- `PaletteCommand.Command` in a `CommandPalette`: the parameter is `CommandParameter`, or `Tag`.
- `EmptyState.ActionCommand` and `SecondaryActionCommand`, with their `…Parameter`.

