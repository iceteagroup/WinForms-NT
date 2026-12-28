# MCP: driving running applications from an AI agent

**Status: implemented** on the `mcp` branch: the agent in the application, `winforms-nt mcp` (MCP server, command line,
bridge), the shared script engine, unit tests and an end-to-end test. Not tried yet from a real browser page, an
Android or iOS device, or on Win32 and macOS (see [Limits](#limits)). This document is kept up to date.

WinForms-NT applications can expose themselves to an AI agent through the Model Context Protocol (MCP). The agent
sees one MCP server, `winforms-nt`, and through it discovers, launches, inspects and drives every WinForms-NT
application of the user, on every backend, headless included. The same operations are available from a command line.

- **In the application:** `Application.EnableMcp(string? name = null)`, or the environment variable
  `WINFORMS_NT_MCP=1` (or `=<name>`). Off otherwise.
- **For the agent:** the `winforms-nt` tool (the [runner](RUNNER.md), `tools/winforms-nt`), registered once as a
  stdio MCP server. It finds the applications, pings them and forwards the requests.
- **From a shell or CI:** `winforms-nt mcp <tool> ...`, the same operations.

Goals: simple, cross-platform, open source (MIT), secure. No development server, no compilation, no code generation,
no IDE. It reuses what the framework already has.

## Contents

- [Quick start](#quick-start)
- [What it builds on](#what-it-builds-on)
- [Components](#components)
- [Transport and discovery](#transport-and-discovery)
- [Attached to one application](#attached-to-one-application)
- [The winforms-nt command](#the-winforms-nt-command)
- [Tools](#tools)
- [Reading data](#reading-data)
- [Actions](#actions)
- [The command line](#the-command-line)
- [The shared engine](#the-shared-engine)
- [Modal dialogs](#modal-dialogs)
- [Design points](#design-points)
- [Options and hooks](#options-and-hooks)
- [Security](#security)
- [Browser, Android, iOS](#browser-android-ios)
- [Framework changes](#framework-changes)
- [Tests](#tests)
- [Limits](#limits)
- [Decisions](#decisions)

## Quick start

From a source checkout (until a package with the MCP is published):

```bash
tools/binary-compat/fetch-refpacks.sh                      # once: the reference assemblies the runner needs
dotnet build tools/winforms-nt/winforms-nt.csproj           # the winforms-nt tool, Debug
```

**Claude Code.** In this repository nothing else is needed: `.mcp.json` at the root registers the server (Claude Code
asks once whether to trust it; `/mcp` shows it and its tools). Elsewhere, register it once:

```bash
claude mcp add winforms-nt -- dotnet /path/to/WinForms-NT/tools/winforms-nt/bin/Debug/winforms-nt.dll mcp
# with the published tool: claude mcp add winforms-nt -- winforms-nt mcp
```

Any other MCP client takes the same command (`dotnet .../winforms-nt.dll mcp`, stdio transport).

**Applications** take part in any of these ways:

- the agent starts them: *"launch samples/AllControls/bin/Debug/net10.0/AllControls.dll headless and take a
  screenshot"* (`apps_launch` enables MCP in what it starts);
- `WINFORMS_NT_MCP=1 dotnet MyApp.dll` (or `=MyName`);
- `Application.EnableMcp()` in the application, before `Application.Run`;
- `winforms-nt run --mcp App.exe` for an unmodified Windows build.

Then ask in plain words: *"show me the control tree of the main form"*, *"type Alfreds into the customer box, press
Enter and tell me what the grid shows"*, *"click Save, handle the dialog, check the exceptions"*, *"run it at 200 % on
a 1280x800 screen and take a picture of the settings dialog"*. The server gives the agent short instructions on
how to use its tools.

**The same from a shell:**

```bash
alias wnt='dotnet tools/winforms-nt/bin/Debug/winforms-nt.dll'
wnt mcp launch samples/AllControls/bin/Debug/net10.0/AllControls.dll --platform headless
wnt mcp list
wnt mcp tree --depth 3
wnt mcp screenshot -o shot.png
wnt mcp invoke OK click
wnt mcp terminate
```

## What it builds on

| Need | Existing infrastructure |
|---|---|
| Input on every backend | Every backend delivers input through `IPlatformWindowSink`, implemented by `NTTopLevelWindow`. Calling it in-process is the same path real input takes, on Win32, AppKit, Wayland, X11, SDL3, Android, iOS, the browser, the remote backend and headless. No OS-level injection |
| Screenshots | Every window paints into a managed bitmap, `NTTopLevelWindow.Surface`, on every backend. Composing them gives a picture with or without a display. `IPlatformScreenCapture` (X11, Win32, Wayland) reads back the real screen where available |
| Windows and controls | `NTWindowManager.Windows`: every top-level window (forms, dialogs, menus, popups, tooltips) |
| Targets, properties, selection, menus, waits, pictures | The runner's script engine, now the shared engine in `src/System.Windows.Forms.Mcp/Agent` ([RUNNER.md, Scripts](RUNNER.md#scripts)) |
| Work on the UI thread | `NTDispatcher.Post` and `IPlatform.Wakeup`. Posted work also runs inside nested modal loops, so the agent works while a `MessageBox` is up |
| Exceptions | `Application.OnThreadException`, the single path of UI-thread exceptions |
| Virtual displays and DPI | `HeadlessPlatform.Screens`, `WindowScale`, `ResizeSurface`, `HeadlessWindow.SetScale` (at run time); `WINFORMS_NT_SCALE` on the other backends |
| Unmodified Windows builds | The `winforms-nt` runner ([RUNNER.md](RUNNER.md)): with `--mcp`, a compiled `net*-windows` application gets MCP without a change |

## Components

```
src/System.Windows.Forms.Mcp/  the assembly System.Windows.Forms.Mcp (shipped in the IceTeaGroup.WinForms-NT package, beside every application)
  Protocol/                  shared source, also compiled into tools/winforms-nt (and into other clients)
    McpRegistry.cs             the per-user registry directory, entries, liveness
    McpWire.cs                 JSON-RPC 2.0, one message per line; error codes; McpWire.Number
    McpCatalog.cs              the tools: names, descriptions, JSON schemas, CLI names, positional arguments
    McpBridge.cs               the bridge's variable and loopback check
  Agent/                     the agent (it uses the internals of System.Windows.Forms: InternalsVisibleTo)
    Application.Mcp.cs         Application.EnableMcp (static extension members of Application)
    McpAgent.cs                start (EnableMcp, WINFORMS_NT_MCP), the pipe, hello, ping, exit, the registry entry
    McpUi.cs                   work on the UI thread: timeouts, modal detection, idle
    McpEngine.cs               the shared engine: ids, targets, property paths, conversion, select, menu, pictures
    McpActions.cs              the actions tool, invoke's order (published, the control's, input, methods)
    McpData.cs                 the data tool (published, the control's IAutomationData, data sources)
    McpTools.cs                the application's tools
    McpScript.cs               the script language; unattended runs (--script, --do, --shot)
    McpCommandLine.cs          the script options on every application's own command line
    McpDiagnostics.cs          exceptions, console and trace output, the exit record
    McpBridgeClient.cs         the dial-back WebSocket (browser, Android, iOS)
src/System.Windows.Forms/
  NT/McpHost.cs              where System.Windows.Forms meets the agent: the platform is ready, the file dialogs;
                             loads System.Windows.Forms.Mcp by name for WINFORMS_NT_MCP and the runner's options
  Automation/                the public automation API: AutomationAction, IAutomationActions, AutomationData, IAutomationData
  NT/Automation/             NTAutomation, NTAutomationInput (real input), and each data control's *.Automation.cs
tools/winforms-nt/
  Mcp/McpCommand.cs          "winforms-nt mcp": the server, the bridge, the CLI and its help
  Mcp/McpServer.cs           the MCP server on standard input and output
  Mcp/McpHub.cs              discovery, choosing the application, launch/restart/terminate, forwarding
  Mcp/McpClient.cs           a connection to one application
  Mcp/McpLauncher.cs         starting applications as their own processes
  Mcp/McpBridgeServer.cs     "winforms-nt mcp bridge"
  RunWinFormsNT.cs           "winforms-nt run" of an application built on WinForms-NT
.mcp.json                    the server for Claude Code in this repository
```

## Transport and discovery

- **Pipe.** `NamedPipeServerStream` with `PipeOptions.CurrentUserOnly`. On Windows a named pipe; on Unix .NET makes it
  a Unix domain socket and checks the peer's credentials. One API on every desktop system. Name:
  `wfnt-mcp-<pid>-<random>`.
- **Registry directory.** Per user; `WINFORMS_NT_MCP_DIR` overrides it (tests, isolated sessions):
  - Windows: `%LOCALAPPDATA%\WinForms-NT\mcp`
  - Linux, FreeBSD, macOS: `$XDG_RUNTIME_DIR/winforms-nt/mcp`, else `~/.local/state/winforms-nt/mcp`

  Created with mode 0700; on Unix a directory that others can write is not read.
- **Registry entry** (`<id>.json`, mode 0600, written atomically): id, name, pid, process start time (against a reused
  pid), pipe, a 32-byte random token, protocol version, backend, WinForms-NT and .NET versions, read-only, the command
  line to start it again, the working directory, the `WINFORMS_NT_*` variables (and `DISPLAY`, `LANG`...), and the
  launch id of `apps_launch`. The application deletes it when it ends; `winforms-nt mcp` deletes the entries of
  processes that are gone.
- **Exit record** (`<id>.exit.json`): written when the application ends (also on an unhandled exception): exit code,
  exceptions, the last 100 lines of output, the runner's unhandled exception. `apps_list` shows those of the last 30
  minutes; `exceptions` and `logs` still answer for an application that ended. Kept one day.
- **Protocol.** JSON-RPC 2.0, one message per line. `hello` with the token first; then `call` (tool and arguments),
  `ping`, `exit`. `ping` is answered on the pipe's thread: a busy UI thread is reported (`"ui": "busy"`), not waited
  for. Requests are answered concurrently. Pictures are base64 PNG; `winforms-nt mcp` turns them into MCP image
  content, or saves them where `path` / `-o` says.
- **Any startup order.** Nothing keeps a connection: each call reads the directory (cheap). Applications and
  `winforms-nt mcp` start, end and restart in any order; `apps_wait` waits for an application to appear.
- **Several instances.** One pipe and one entry each. Tools take `app`: an id, a pid, `name#2` (by start time), or a
  name. Without it: the only application running, else (in the MCP server) the one used last. An ambiguous call fails
  and lists the candidates.

## Attached to one application

An assistant that runs as its own process, started by an application with that application's pid, uses
`winforms-nt mcp` attached to it:

```bash
winforms-nt mcp --app <pid>          # or WINFORMS_NT_MCP_APP=<pid> winforms-nt mcp; an id, name#2 or name works too
```

```csharp
// In the application: enable MCP, then start the assistant with this process's pid.
Application.EnableMcp();
Process.Start("my-assistant", Environment.ProcessId.ToString());
// In the assistant: the MCP server as a stdio child, attached to that pid.
//   winforms-nt mcp --app <pid>
```

- Every tool acts on that application: the tools take no `app` argument, and the tools that start, list and end
  applications (`apps_*`) are not listed. Naming another application is refused. The server's instructions name it.
- The first call waits up to 15 s for the application to register (the assistant may start first), and fails at once
  when that pid is no longer running. An application that ended is reported with its exit time and code, and
  `exceptions` and `logs` still answer from its exit record.
- From the command line, `WINFORMS_NT_MCP_APP` is the application a command addresses when `--app` is not given.

An application ended by a signal (SIGTERM, SIGINT, SIGQUIT) also removes its registry entry and writes its exit record
(exit code 128 + the signal), as when it ends by itself.

## The winforms-nt command

The MCP lives in the runner, `tools/winforms-nt` (package `IceTeaGroup.WinForms-NT.Runner`, command `winforms-nt`): one tool to
install, which already knows how to start applications. Its first argument is a command:

```
winforms-nt run [options] App.exe [arguments]    # start an application
winforms-nt mcp                                  # the stdio MCP server (also: winforms-nt mcp serve)
winforms-nt mcp <tool> [arguments]               # a tool from the command line
winforms-nt mcp bridge [--port <n>]              # the loopback bridge
winforms-nt --help, --version
```

The old form `winforms-nt App.exe` fails with exit code 2 and says to use `winforms-nt run App.exe`. `run` keeps its
options ([RUNNER.md](RUNNER.md)) and adds `--mcp[=<name>]`; with MCP enabled and no display it runs headless, as an
unattended run does.

### Two kinds of application

`run` and `apps_launch` start both, and tell them apart from the application's own files:

| | A compiled Windows build (`net*-windows`) | A WinForms-NT application (`net10.0`, the IceTeaGroup.WinForms-NT package) |
|---|---|---|
| How it is recognised | no WinForms-NT `System.Windows.Forms.dll` in its folder | its folder carries WinForms-NT's `System.Windows.Forms.dll` (no public key token) |
| How it is started | in the runner's process, in the compat load context: WinForms-NT and SDM from the compat directory replace Microsoft's | as its own process (`dotnet App.dll`, or its apphost) with **its own** WinForms-NT; the runner loads nothing into it |
| Options | applied in-process | `WINFORMS_NT_PLATFORM` (or the AppContext switch `System.Windows.Forms.Platform`; ARCHITECTURE.md, "Choosing the platform"), `WINFORMS_NT_SCALE`, `WINFORMS_NT_THEME`, `WINFORMS_NT_MCP` |
| `--shot`, `--script`, `--do` | the shared engine in the compat WinForms-NT | passed on to the application's command line: its own WinForms-NT runs them |
| `--check`, `--log-missing` | as before | not needed: `--check` says so, `--log-missing` is ignored with a message |

Starting a WinForms-NT application as its own process keeps it on the WinForms-NT version it was built with.

## Tools

The table is `src/System.Windows.Forms.Mcp/Protocol/McpCatalog.cs`; `winforms-nt mcp tools` lists them, `winforms-nt mcp help <tool>` shows
the arguments, `winforms-nt mcp schema` prints what the server lists. Every application tool takes `app`.

| Tool | What it does |
|---|---|
| `apps_list` | The applications: name (`name#2`), id, pid, backend, state (`responsive`, `busy`, `starting`, `unreachable`), forms; those that ended recently |
| `apps_wait` | Waits until an application with a name registers (started by someone else) |
| `apps_launch` | Starts an application with MCP enabled, by default until its UI is ready: `path`, `args`, `name`, `platform` (a name of `WINFORMS_NT_PLATFORM`: headless, wayland, x11, sdl, win32 or windows, mac or macos), `scale`, `screen` (headless, `WIDTHxHEIGHT`), `theme`, `culture`, `env`, `cwd`, `wait`, `timeout`. Without a display it chooses headless |
| `apps_restart` | Ends the application and starts it again with the command line, directory and variables of its entry (also one `winforms-nt mcp` did not start) |
| `apps_terminate` | Asks for `Application.Exit`, waits (`timeout`), then ends the process; `force` ends it at once |
| `app_info` | Backend, screens, window scale, theme, dark mode, culture, forms, active form, idle, read-only |
| `windows_list` | Top-level windows: id, kind (form, dialog, menu, dropdown, tooltip, popup), title, bounds, scale, active, z-order, modal, owner |
| `tree` | The control tree (tool strip items included): id, type, name, text, bounds (screen), visible, enabled, focused, role; `depth`, `properties` to add, `visible_only` |
| `audit` | An accessibility audit (WCAG 2.2 AA) of a form or control, every visible form by default: interactive controls without an accessible name, text below 4.5:1 contrast (3:1 large) in the current theme, pointer targets under 24 px too close to another, controls the keyboard cannot reach, images without a text alternative. `rules` filters, `min_contrast` raises the bar (7 for AAA). Each issue: `rule`, `severity`, `target`, `path`, `message`. In code: `AccessibilityAudit.Run(form)` (System.Windows.Forms.Automation), for UI tests |
| `find` | Controls by selector (see [Targets](#targets)); `all` for every match |
| `props_list` | The public properties of a target: name, type, value, writable |
| `props_get` | Property paths (`Text`, `Rows.0.Cells.1.Value`, `Items.Count`): value, text, type |
| `data` | The content of a data control in one call, as the user sees it, a page at a time (`offset`, `limit` default 100, `columns` by name, header or index): see [Reading data](#reading-data) |
| `actions` | What a control can do: its built-in actions, those the application published, and whether other public methods may be called; each with the JSON schema of its arguments. See [Actions](#actions) |
| `props_set` | A property by path; the value converted to the property's type (`TypeConverter`, invariant culture: `"Red"`, `"10, 20"`, an enum name), from JSON (numbers, booleans, `{"x": 1, "y": 2}`); a structure on the way (`Location.X`) is written back |
| `invoke` | `click`, `double_click`, `right_click` (real input; a tool strip item: `PerformClick`, one with a drop-down opens), `perform_click`, `select` (an index or text; a tree: `2/0/1` or a node's text), `expand`, `collapse`, `focus`, `scroll_into_view`, `menu` (`File > Open`), `close`, `default_action` (accessibility), or a public method of the target with `args`. A click on a hidden or disabled target fails |
| `mouse` | `move`, `down`, `up`, `click`, `double_click`, `wheel`, `drag`: target and client coordinates (negative from the right or bottom edge; default the middle), or window or screen coordinates; `button`, `modifiers`, `delta`, `to_target`/`to_x`/`to_y`, `steps` |
| `keyboard` | `keys` (`Control+S`, `Enter`, a sequence `Control+A Delete`), `text` to type, `action` down/up to hold a key across calls; `target` takes the focus first. Returns the focused control |
| `screenshot` | All visible windows (not tooltips), one window, or one control or item (cropped). `source`: `surface` (default, every backend) or `screen` (X11, Win32, Wayland: the visible frames of the forms, without their invisible resize margin); `max_size`; `path` saves it (the server or the CLI writes the file, not the application) |
| `display` | Headless: `screens` (`{x, y, width, height, scale, primary}`), `width`/`height` of the primary screen, `scale` of every window (a DPI change, `OnScaleChanged`). Every backend: `theme`, `color_mode` |
| `exceptions` | Exceptions of the application with their stacks: UI thread, unhandled, unobserved tasks, raised by a tool's action; `since`, `clear`. Also from the exit record |
| `logs` | The last lines of console and trace output; `lines`, `clear` |
| `wait` | `ready` (a form shown and idle), `idle`, `form`, `no_form`, `property` (`target`, `path`, `value`), `exit`; `timeout` |
| `run` | `steps` (each `{tool, args}`) or `script` (the [script language](RUNNER.md#scripts)); waits for the UI between steps; a result per step; `stop_on_error` |

Every result also carries `new_exceptions` when the application recorded exceptions during the call. The results of
`invoke`, `mouse`, `keyboard` and `props_set` say what the action changed on screen, once the UI is idle again (at most
1 s): `opened` and `closed` windows (dialogs, message boxes, menus), `added` and `removed` controls directly on a window
(a toast, an overlay), each with its id.

### Targets

The script rules ([RUNNER.md, Targets](RUNNER.md#targets)), dialogs first, plus ids and paths:

- `#c12`: an id from `tree`, `find` or `windows_list` (stable for the life of the object);
- a form by `Name` or class; `type:ClassName` (or a base class; forms too);
- a control or tool strip item by `Name`, then by text without the mnemonic `&`; what is shown before what is hidden;
- a component of a form that is not a control (a `CommandPalette`, an `ErrorProvider`) by the name of the field that
  holds it, as the designer named it (`_palette` is `palette`), or by `type:`;
- `MainForm/tabs/nameBox`: a path of names (or texts), through tool strips and menus (`MainForm/menu/File/Open`); a
  step may be `type:ClassName` (`settingsPage/type:CheckBox`, every check box on that page with `find all`).

## Reading data

`data <target>` reads what a control shows, a page at a time, without one `props_get` per cell. Every answer has
`columns`, `rows` (one array per row: the displayed texts, numbers and booleans as they are), `count`, `offset`,
`returned` and `more` (rows after the page), and what the control says about itself (`kind`, the current row, the
selection...). Options: `offset`, `limit` (default 100, at most 1000), `columns` (by name, header text or index),
`values` (the values behind the displayed texts, in `values`), `source`. Cell texts are shortened to 200 characters.

The data comes from, in this order:

1. **What the application published** (`tree` marks such controls with `"data": "published"`), for what a control
   draws itself (cards, an owner-drawn list, a chart), in `System.Windows.Forms.Automation`:
   - `[AutomationData("what the rows are")]` on a public property that returns a list: the items are the rows, their
     public properties the columns (simple values: one column, `value`);
   - its own `IAutomationData`: `GetData(offset, limit[, options])` returning an `AutomationDataPage` (column names,
     rows, total count; optionally the underlying `Values` and `Details`).
2. **The control's own `IAutomationData`**: the data controls of WinForms-NT implement it (explicitly, in their
   `*.Automation.cs` files under `src/System.Windows.Forms/NT/Automation`):

   | Control | Columns | Details |
   |---|---|---|
   | DataGridView | the visible columns in display order (or those asked for), the cells as drawn (a visual column's second line, meter text, sparkline values, action buttons); `values`: the cell values | `columns` (index, name, header, type, bound property, sort), `current`, `selected_rows`; filtered: `search`, `filters`, `row_indexes` (the indexes of the rows given: only those that pass) and `total_rows` |
   | ListView | one per column (the item's text, its sub-items), `Selected`, `Checked` (with check boxes), `Group` (with groups) | `view`, `virtual` |
   | ListBox, ComboBox, DomainUpDown | `Text` (as displayed: DisplayMember, formatting), `Selected` | `selected_index`; a combo box's `text` and `style` |
   | CheckedListBox | `Text`, `Selected`, `Check` (Checked, Unchecked, Indeterminate) | `selected_index` |
   | TreeView | every node depth first: `Path` (child indexes, what the actions take), `Text`, `Level`, `Children`, `Expanded`, `Checked`, `Selected` | `selected_path` |
   | TabControl | `Text`, `Name`, `Selected`, `Enabled` | `selected_index` |
   | DataRepeater | the rows of its data source | `item_count`, `current_index`, `displayed`: the items on screen with what each named control shows |
   | CheckBox, RadioButton | `Text`, `Checked` (`CheckState`) | a radio button's siblings |
   | TrackBar, ScrollBar, ProgressBar | `Value`, `Minimum`, `Maximum` (`SmallChange`, `LargeChange`) | a progress bar's percent |
   | DateTimePicker, MonthCalendar | the value or the selection, `MinDate`, `MaxDate` (`Checked`; `TodayDate`) | the bolded dates |
   | ToolStrip, MenuStrip, StatusStrip, ContextMenuStrip | every item flattened: `Path`, `Text`, `Name`, `Type`, `Enabled`, `Visible`, `Checked`, `ShortcutKeys`, `HasDropDown` | |
   | PropertyGrid | `Category`, `Name`, `Label`, `Value` (as displayed), `Type`, `ReadOnly`, `Selected`, `Expanded` | |
   | SplitContainer, Splitter | the splitter's position, orientation, collapsed panels | |
   | LinkLabel | each link: `Text`, `Name`, `Enabled`, `Visited`, `LinkData`, `Start`, `Length` | |
   | ActionCardList, ActionCard | every record (cards or not): `Title`, `Description`, `Meta`, `Badge`, tones, `Selected`, the card's commands | `item_count`, the cards visible and created |
   | KanbanBoard | cards column by column: `Title`, `Column`, `Status`, `Position`, `Tag`, `Avatar`, `Meta`, `Progress`, `Shown` | each column's count, WIP limit, expanded |
   | ChipGroup, ChipLabel, SegmentedButton | `Text`, `Value`, `Count`, `Selected`, `Enabled` (a chip's tone and variant) | |
   | Stepper, Timeline, ApprovalTrail | steps or entries: text, description or time, state or status, active/pending | `pending_index` (approvals) |
   | AvatarGroup, EmptyState | the people (name, initials, presence, shown) / title, description, buttons | the overflow |
   | ChartView | one row per point: `Series`, `Point`, `X`, `Y` (as the axis formats it), `Low`/`High`/`Open`/`Close`, `Size`, `Visible`; `values`: the raw X and Y | chart types, series, axes, legend, zoom |
   | Sparkline | `Index`, `Value` | min, max, last, average |
   | HeatmapCalendar | one row per day: `Date`, `Value`, `Level` | range, levels, total |
   | GanttView | every task: `Id`, `Text`, `Start`, `End`, `Progress`, `Parent`, `Level`, `DependsOn`, `Milestone`, `Expanded` | time scale, timeline |
   | SchedulerView | the appointments in view: `Id`, `Subject`, `Start`, `End`, `Resource`, `AllDay`, `Recurring` | view, date, range, resources |
   | OrgChart | every node: `Id`, `Text`, `SubText`, `Parent`, `Level`, `Children`, `Expanded`, `Selected` | layout, zoom |
   | MapView | markers and regions: `Name`, `Latitude`, `Longitude`, `Value`, `OnScreen`, `Cluster` | center, zoom, provider |
   | DiffViewer | one row per compared field: `Kind` (added/removed/changed/same), `Field`, `Old`, `New` | counts per kind, mode |
   | KpiPanel | `Title`, `Value`, `Caption`, `Trend`, `Tone`, `Progress`, `Maximum` | the visual, the sparkline samples |
   | MeterBar, RadialGauge | `Label`, `Value`, `Minimum`, `Maximum`, the displayed text, the tone | thresholds, segments |
   | CommandPalette (a component) | the commands: `Text`, `Group`, `Shortcut`, `Enabled`, `Description`, `Listed` | open, the query, the listed results |
   | QueryBuilder | the conditions depth first: `Group`, `Index`, `Join`, `Field`, `Operator`, `Value` | the expression, the fields |
   | DropZone | the files: `Name`, `Size`, `Status`, `Message`, `Path` | the state, the accepted types and sizes |
   | ChatBox | the messages: `Sender`, `Time`, `Text`, `Status` | the title, the input, its attachments, suggestions, who is typing, tools |
   | MarkdownView, HtmlView | the text, a row per line | the links |
   | MediaPlayerView | `Source`, `State`, `Position`, `Duration`, `Volume`, `Muted`, `Rate`, `Captions` | the tracks, the current cues |

3. **The list behind any other control with a `DataSource`** (through its `BindingContext`): one column per property.

A control with several sources answers with the first and lists them all in `sources` (each with `from`:
`application` or `control`); `source` chooses one (`data` is the `IAutomationData`). The Northwind sample publishes
its reorder cards (`ProductsView.ReorderSuggestions`, with the action `OrderProduct`) and its KPI tiles
(`OverviewView` implements `IAutomationData`), from before the cards and tiles had automation of their own; the
controls now read the same (`data reorderList`, `invoke reorderList click_action`):

```bash
winforms-nt mcp data ordersGrid --limit 2 --columns Customer,Amount --values
#  "kind": "grid", "columns": [{"index": 1, "name": "colCustomer", "header": "CUSTOMER", ...}, {"index": 6, "name": "colAmount", "header": "AMOUNT", ...}],
#  "rows": [["Rattlesnake Canyon Grocery", "$1,255.72"], ["Bon app'", "$792.75"]],
#  "values": [["Rattlesnake Canyon Grocery", 1255.72], ["Bon app'", 792.75]],
#  "count": 270, "returned": 2, "more": true, "current": {"row": 0, "column": "colOrder"}, "selected_rows": [0]
winforms-nt mcp data type:ProductsView --limit 1
#  "source": "ReorderSuggestions", "rows": [["Gorgonzola Telino", "Formaggi Fortini s.r.l.", 0, 20, "Out of stock", 10]], "count": 18
```

## Actions

`actions <target>` lists what a control can do, each action with its `description`, the JSON schema of its
`arguments`, and where it comes from (`from`); `invoke <target> <action>` runs one, with its arguments in `arguments`
(`{"row": 3, "column": "Customer"}`) or, for the first one, in `value`. In the order `invoke` tries them:

1. **Published by the application** (`from: "application"`): a public method with
   `[AutomationAction("what it does")]`, its parameters as the arguments; or an `IAutomationActions` of the
   application's own control (`GetActions()` with `AutomationActionInfo` and `AutomationActionParameter`,
   `Invoke(name, arguments)` with the arguments converted to the declared types). `tree` marks such controls with
   `"actions": "published"`. Nothing in the attribute or the interface is about MCP: scripts and UI tests use them
   too.

   ```csharp
   [AutomationAction("Marks the order as shipped and notifies the customer.")]
   public void ShipOrder(int orderNumber, string shipper = "Speedy") { ... }
   ```

2. **The control's own** (`from: "control"`): the controls of WinForms-NT implement `IAutomationActions`
   explicitly (no new public members; in their `*.Automation.cs` files), and a derived control inherits them (its
   `[AutomationAction]` methods come first; re-implementing the interface replaces them). Selecting sets the
   selection as the user's choice would end up; the `click_*` actions are real input on the item's own rectangle,
   after scrolling it into view, so that the same events run:

   | Control | Actions |
   |---|---|
   | DataGridView | `select` (a row), `select_cell`, `select_rows`, `sort`, `edit_cell` (types into the cell's editor, validation runs), `click_cell`, `click_cell_action` (an action button, chip or avatar of a visual column: Northwind's "ship"), `scroll_to`, `filter` (a column by a condition as in the filter row, or by values), `clear_filter`, `search`, `filter_values` (a column's values with their counts), `open_filter` |
   | ListBox | `select`, `select_items` (several), `click_item` |
   | CheckedListBox | the same, and `check` (checked, unchecked, indeterminate) |
   | ListView | `select`, `select_items`, `check`, `click_item`, `ensure_visible` |
   | ComboBox | `select`, `click_item`, `expand`/`collapse` (the drop-down), `type` |
   | TreeView | `select`, `expand`, `collapse`, `check`, `click_node`, `ensure_visible` (nodes by path `2/0/1` or text) |
   | TabControl | `select`, `click_tab` |
   | DataRepeater | `select_item`, `scroll_to` |
   | TextBox, RichTextBox, MaskedTextBox | `type`, `select_text` |
   | NumericUpDown, DomainUpDown | `type`, `up`, `down`; DomainUpDown also `select` |
   | CheckBox, RadioButton | `check`, `toggle` |
   | TrackBar, ScrollBar | `set_value`, `step_up`/`step_down`, `page_up`/`page_down` (through the control's own input: `Scroll`, then `ValueChanged`) |
   | DateTimePicker, MonthCalendar | `select_date`, `click_date`; `select_range` (calendar); `check`, `expand`/`collapse` (picker) |
   | ToolStrip, MenuStrip, StatusStrip, ContextMenuStrip | `click_item` (a path `File > Export > PDF`), `check`, `expand`/`collapse` |
   | PropertyGrid | `select_property` (nested: `Font.Size`), `edit_property` (through the grid: `PropertyValueChanged`; a value the setter refuses fails with its message, no error dialog), `expand`/`collapse` |
   | SplitContainer, Splitter | `move_splitter`; `collapse`/`expand` a panel |
   | LinkLabel | `click_link` |
   | ActionCardList, ActionCard | `select`, `click_card`, `click_action` (a card's `command`), `scroll_to` |
   | KanbanBoard | `select_card`, `click_card`, `move_card` (through the board: `CardMoving`, `CardMoved`, WIP limits), `expand`, `scroll_to` |
   | ChipGroup, SegmentedButton, ChipLabel | `select`, `select_items`, `toggle`, `click_chip`/`click_segment`, `remove`/`close` |
   | Stepper, Timeline, ApprovalTrail | `select_step`, `click_step`, `next`, `previous`; `click_item`, `load_more`; `approve`, `reject`, `click_comment` |
   | AvatarGroup, EmptyState | `click_item`, `click_overflow`; `click_action` (a `button`) |
   | ChartView, Sparkline | `select_point`, `click_point`, `toggle_series`, `reset_zoom`; `hover_point` |
   | HeatmapCalendar | `select_date`, `click_date`, `select_range` |
   | GanttView, OrgChart | `select_task`/`select_node`, `click_task`/`click_node`, `expand`, `collapse`, `scroll_to`/`ensure_visible` |
   | SchedulerView | `select_event`, `click_event`, `go_to_date`, `navigate`, `set_view` |
   | MapView | `select_marker`, `click_marker`, `select_region`, `set_view`, `fit_bounds` |
   | DiffViewer | `click_field`, `revert`, `next_change`, `previous_change`, `scroll_to`, `show_unchanged` |
   | KpiPanel | `click` (when clickable), `click_icon` |
   | CommandPalette (a component) | `open`, `close`, `search` (typed), `run_command` (through the palette: `CommandExecuted`) |
   | QueryBuilder | `add_condition`, `remove_condition`, `set_condition`, `add_group`, `remove_group`, `set_logic`, `clear` |
   | DropZone | `drop_files` (through the window's drop target, as a drag of files from another application), `browse`, `upload`, `cancel_upload`, `remove_file`, `click_file`, `clear` |
   | ChatBox | `send` (types and clicks), `attach_files` (what a drop does), `remove_attachment`, `stop`, `click_suggestion`, `click_tool`, `click_link`, `click_attachment`, `scroll_to_message` |
   | MarkdownView, HtmlView | `click_link`, `select_text` |
   | MediaPlayerView | `open`, `play`, `pause`, `stop`, `seek`, `set_volume`, `mute`, `unmute`, `set_rate`, `select_track`, `toggle_captions` |

   Not covered: drag edits of the scheduler, Gantt and org chart (move, resize, reparent), MapView region clicks
   (`select_region` instead), and controls without anything to act on (labels, panels, group boxes, picture boxes).

   Items are named by index or by their text as displayed (as `data` shows them); grid columns by name, header text or
   index. A request a control cannot do (a row out of range, an unknown item) fails with the reason.

3. **Input** (`from: "input"`), run by the agent for every control: `click`, `double_click`, `right_click`,
   `focus`, `scroll_into_view`, `default_action`; `perform_click` (buttons, tool strip items); `close` and `menu`
   (forms); `expand`/`collapse` (tool strip drop-downs).

4. **Any other public method** of the control, with `args` (an array), unless the switch
   `System.Windows.Forms.Mcp.PublishedActionsOnly` is set (MSBuild `WinFormsNtMcpPublishedActionsOnly=true`, or
   `WINFORMS_NT_MCP_ACTIONS=published`): then only the actions above run. That suits an application that ships with
   MCP enabled.

The script command `select` runs the control's `select` action, so `winforms-nt run --script` selects the same way.

## The command line

`winforms-nt mcp <tool>` takes the tool's name or its CLI name (`apps-list`, `props-get`) or an alias (`list`,
`launch`, `restart`, `terminate`, `info`, `windows`, `get`, `set`, `props`, `read`, `rows`, `keys`, `shot`, `errors`). Arguments:

- positional ones in the order `winforms-nt mcp help <tool>` shows; the last takes the rest of the line:
  `winforms-nt mcp set nameBox Text Around the Corner`;
- `--name value`, `--name=value`; a boolean alone is true (`--force`);
- `--json '{...}'` for all arguments at once; `@file` reads a value from a file; `winforms-nt mcp run steps.script`;
- `--app <app>`; `-o <file>` for a picture (default `screenshot-<time>.png`); `--raw` prints the JSON result.

Exit codes: 0, 1 the tool failed, 2 the command line is wrong, 3 a step of `run` failed, 6 no such application.

## The shared engine

The runner's script engine (it was `ScriptRunner` in `tools/binary-compat/Compat/CompatHost.cs`) now lives in
WinForms-NT itself, `src/System.Windows.Forms.Mcp/Agent`: finding targets, property paths and conversion, select, menus, waits, pictures, real
input through `IPlatformWindowSink` on every backend, stable ids, JSON results. It has three front ends:

```mermaid
flowchart LR
    tools["<b>MCP tools</b><br/>JSON arguments<br/>winforms-nt mcp"]
    cli["<b>CLI commands</b><br/>winforms-nt mcp invoke<br/>OK click"]
    script["<b>Script lines</b><br/>the runner's language:<br/>winforms-nt run<br/>--script, App --script,<br/>the run tool"]
    engine["<b>Shared engine</b><br/>in the app"]
    tools --> engine
    cli --> engine
    script --> engine
```

- `winforms-nt run --script` of a compiled Windows build: `CompatHost` hands the steps to `McpScript.StartUnattended`.
- **Every WinForms-NT application** accepts the script options on its own command line, however it is started:
  `dotnet MyApp.dll --script steps.txt`, `--do "click OK"` (repeatable), `--shot out.png`, `--out <dir>`, `--stay`,
  `--timeout <s>`; exit code 3 when a step failed, 5 on a timeout. The options still reach the application's `Main`.
  An application that uses these names itself, or ships and must not be scripted, turns them off with the feature
  switch `System.Windows.Forms.Scripts.IsSupported=false` (MSBuild `WinFormsNtScripts=false` with the package;
  `samples/AllControls` and `samples/Gallery` set it, they have their own `--shot`).
- The `run` tool takes the same scripts.

Steps run one after another off the UI thread, each posted to it; between two steps the engine waits 120 ms and for
the UI to be idle. Compared with the old runner engine, `click`, `type` and `key` are real input on every backend, not
only headless.

## Modal dialogs

A click that calls `ShowDialog` returns only when the dialog closes, so a tool cannot wait for its action. Every UI
tool runs through `McpUi.RunActionAsync`: the action is posted to the UI thread, and every 100 ms a probe is posted
after it. A probe runs only when a message loop runs; if it runs while the action has not returned and
`Application.NTModalDepth` (the modal loops of `Application.RunModalLoop`) is above its value when the action started,
the call answers:

```json
{"modal": {"id": "c41", "type": "AboutForm", "name": "AboutForm", "text": "About", "kind": "dialog", "modal": true,
           "buttons": [{"id": "c44", "type": "Button", "name": "okButton", "text": "OK", "result": "OK", "default": true}]},
 "pending": "the action continues when the dialog closes"}
```

A dialog is described with its visible buttons: the result each gives, which is the default (`AcceptButton`, Enter)
and which cancels (`CancelButton`, Escape). A message box (`MessageBox.Show` and `MessageBox.ShowAsync`) also gives
what is painted rather than held in controls:

```json
"message_box": {"caption": "Confirm", "text": "Delete 3 files?", "icon": "Question",
                "buttons": [{"id": "c51", "text": "Yes", "result": "Yes"},
                            {"id": "c52", "text": "No", "result": "No", "default": true},
                            {"id": "c53", "text": "Cancel", "result": "Cancel", "cancel": true}]}
```

The same description is in `modal`, in `opened` and in `windows_list`.

The next calls are posted the same way and run inside the dialog's loop: `tree`, `screenshot`, `invoke OK click`,
`keyboard Enter`. A dialog opened from a dialog answers again. A modal loop without a WinForms form (a native picker, a
drag) answers with `"type": "modal-loop"`.

A dialog shown with `ShowDialogAsync` (the asynchronous model, and the only one in the browser) runs no nested loop:
the action returns at once, and its result lists the dialog under `opened` (with `"modal": true`). The calls that follow
address it as any window.

On the desktop backends every dialog is a WinForms-NT form (message boxes, the file, folder, color, font, print and
exception dialogs). On Android, iOS and the browser the file dialogs use the system picker; while an agent drives the
application they show the managed dialog instead, unless `NativeUI.McpNativeDialogs` (the `WinFormsNt.Mcp.NativeDialogs`
switch, `WINFORMSNT_MCP_NATIVEDIALOGS`) is set ([NATIVE-UI.md](NATIVE-UI.md)).

## Design points

1. **Synthetic input state** (`NTSyntheticInput`). Native backends report the operating system's modifier keys,
   buttons and pointer. Simulated input keeps its own: `Control.ModifierKeys`, `Control.MouseButtons`,
   `Control.MousePosition` and `Cursor.Position` report it while it holds keys or buttons, and for 2 s after it moved
   the pointer. It is reset when the last connection closes.
2. **Idle and ready.** Idle: nothing queued, no pending layout or paint, no scroll-layer work, for 150 ms in a row.
   Repeating timers do not count, or a clock on screen would never let the UI be idle. Ready: a form shown and idle.
3. **Exceptions.** `Application.NTExceptionObserver` sees every exception that reaches `OnThreadException`, which then
   handles it as before. An exception of the application's own code in a tool's action (an event handler run by a
   click) is recorded and returned as the tool's error.
4. **Input fidelity.** Input through the sink tests everything from the framework up, the same way on every backend,
   without focus or a visible screen (CI, locked sessions). It does not test a backend's translation of native events.
5. **Output.** The agent keeps the last 2000 lines of the console (`Console.SetOut` through a tee) and of `Trace`.
   Applications started by `winforms-nt mcp` have their output redirected (the server's standard output is the
   protocol; the CLI returns at once).

## Options and hooks

`Application.EnableMcp(McpOptions)` enables MCP with options (`EnableMcp()` and `EnableMcp(name)` stay):

```csharp
Application.EnableMcp(new McpOptions
{
    Name = "Orders",                 // the name it registers under (default: the entry assembly's)
    ReadOnly = false,                // the agent may only read
    PublishedActionsOnly = true,     // invoke runs no public method but the actions (see Actions)

    // Before every call: change the arguments, refuse the call, or answer it here.
    BeforeCall = call =>
    {
        if (call.Tool == "props_set" && call.Arguments["path"]?.ToString() is "Password" or "Salary")
            call.Refuse("private data");                 // the agent gets "refused by the application: private data"
        if (call.Tool == "screenshot" && !UserAllowsScreenshots())
        {
            call.Handled = true;                         // answered here: the tool does not run
            call.Result = new JsonObject { ["error"] = "screenshots are disabled" };
        }
    },

    // After every call: audit it; replace or change the answer.
    AfterCall = call =>
    {
        AuditLog.Write(call.CallId, call.Time, call.Client, call.Tool, call.Arguments, call.Outcome, call.Duration, call.Error);
        call.Result?.Remove("image");                    // the agent does not get pictures
    },
});
```

- The restrictions add to those of the switches and variables (`WINFORMS_NT_MCP_READONLY`, `PublishedActionsOnly`,
  `NativeDialogs`): whichever asks for one, it holds; neither side can lift what the other set. The options also
  hold when the application is started with `WINFORMS_NT_MCP`; an application enabled by the variable alone has no
  hooks.
- `BeforeCall` gets an `McpCall`: `CallId`, `Tool`, `Arguments` (a `JsonObject` the hook may change: the call runs
  with what it leaves), `Client` (what connected: `winforms-nt <version>`, `bridge`), `Time`; `Refuse(reason)`;
  `Handled` with `Result`.
- `AfterCall` gets an `McpCallResult`: the same, and `Outcome` (`ran`, `handled`, `refused`: by `BeforeCall` or the
  read-only mode), `Duration`, `Result` and `Error`, which the hook may replace (set `Error` to fail the call, `Result`
  to answer a failed one).
- Both run on the UI thread, for every tool call (also from the CLI and the bridge; each step of `run` with `steps`
  is a call; a `run` with a `script` is one call, its script in the arguments) and for `exit` (the graceful end of
  `apps_terminate`). They see the calls of the agent, not the application's own code.
- While `BeforeCall` runs, no other call starts: it may ask the user (a dialog), and the agent cannot act on that
  dialog meanwhile. Calls already running go on.
- A hook that throws fails the call (`BeforeCall`: it is refused). The Northwind sample audits every call in its trace
  output (`logs`) and refuses changes to private data.

## Security

- Off unless the application calls `EnableMcp` or `WINFORMS_NT_MCP` is set.
- The feature switch `System.Windows.Forms.Mcp.IsSupported=false` (MSBuild `WinFormsNtMcp=false` with the package)
  turns the agent off and lets the trimmer remove it; the variable then does nothing.
- Pipes for the current user only, a private registry directory, a per-instance token checked by `hello` (constant
  time).
- No network listener on the desktop; the bridge listens on the loopback interface only, when started, with a token.
- Reflection only on the public instance members of the target; values converted from text or JSON; no static members,
  no construction of arbitrary types (structures from JSON objects only). With `PublishedActionsOnly`, `invoke` runs
  only the built-in actions and those the application published.
- Hooks: the application audits every call and refuses, answers or changes any of them (see [Options and hooks](#options-and-hooks)).
- Read-only: `WINFORMS_NT_MCP_READONLY=1`, the switch `System.Windows.Forms.Mcp.ReadOnly` (MSBuild
  `WinFormsNtMcpReadOnly=true`): `props_set`, `invoke`, `mouse`, `keyboard`, `display` and `run` are refused.
- MCP over stdio written directly with `System.Text.Json` (`JsonNode`): no SDK dependency, no source generator; JSON
  numbers are read without the serializer, which trimmed applications may lack.

## Browser, Android, iOS

These cannot serve a pipe, and the browser cannot accept a connection at all. The application dials back instead:

```
winforms-nt mcp bridge [--port <n>]
#   ws://127.0.0.1:41233/3f9c...   (the address; the token is its path)
```

- The bridge listens on 127.0.0.1 only (a free port by default) and accepts a WebSocket upgrade only on
  `/<token>` (403 otherwise). It runs until Ctrl+C, SIGTERM or the end of its standard input.
- The application gets the address from `WINFORMS_NT_MCP_BRIDGE` (an environment variable, or AppContext data of that
  name: `withEnvironmentVariable` in the browser's dotnet.js, a runtimeconfig option on mobile). With it set, the agent
  uses the bridge on any platform; on the browser, Android and iOS it is the only way. Android reaches the host through
  `adb reverse tcp:<port> tcp:<port>`; the iOS simulator shares the host's loopback. Physical iOS devices are out of
  scope.
- The application registers itself with its entry; the bridge opens a local pipe for it and writes a registry entry
  with that pipe, a new token, the bridge's pid and `"bridge": true` (`app_pid` is the application's). Everything
  else (the server, the CLI) works unchanged. Requests from several clients share the socket concurrently.
- The application tries again (0.5 s, then up to every 10 s) while the bridge is not there. A new bridge has a new
  token: applications given the old address must be started again.

## Framework changes

- `Application.EnableMcp(string? name = null)`; `WINFORMS_NT_MCP` read when the platform is created.
- `Application.NTExceptionObserver`, `Application.NTModalDepth`.
- `NTSyntheticInput`, read by `Control.ModifierKeys`, `MouseButtons`, `MousePosition` and `Cursor.Position`.
- `IPlatformScreenCapture` (internal), implemented by the X11 and Win32 backends.
- Headless: `WINFORMS_NT_HEADLESS_SCREEN` (`WIDTHxHEIGHT`) and `WINFORMS_NT_SCALE` when the platform is created.
- `WINFORMS_NT_THEME`, applied when the platform is created.
- The script options on every application's command line (`McpCommandLine`).
- `CommonDialog.NTSystemPicker`: the file dialogs show the managed dialog while an agent drives the application.
- Public: `Application.EnableMcp(McpOptions)`, `McpOptions`, `McpCall`, `McpCallResult`.
- Public: `System.Windows.Forms.Automation.AutomationActionAttribute`, `IAutomationActions`, `AutomationActionInfo`,
  `AutomationActionParameter`, `AutomationDataAttribute`, `IAutomationData`, `AutomationDataOptions`,
  `AutomationDataPage`.
- The data controls implement `IAutomationActions` and `IAutomationData` explicitly
  (`src/System.Windows.Forms/NT/Automation/*.Automation.cs`), with `NTAutomation` (items, nodes, pages) and
  `NTAutomationInput` (real input through the platform window sink, which the agent uses too).

## Tests

- `tests/System.Windows.Forms.Tests/McpAgentTests.cs`: 39 headless tests of the engine (targets, paths, conversion,
  select, menus, invoke), input (clicks, modifiers, drag, wheel, typing, held keys), the tools (tree, windows, props,
  screenshots and their crop at scale 1 and 2), waits, `run`, exceptions, the catalog's schemas, the wire.
- `tests/mcp/run.sh`: 145 end-to-end checks against `samples/AllControls` started headless with a private
  `WINFORMS_NT_MCP_DIR`: the CLI (help, exit codes, argument forms), every tool, a message box over a modal form, two
  instances, restart and terminate, applications started by themselves before and after (one read-only), and the
  stdio server (initialize, tools/list, tools/call with an image, errors, a modal dialog). `REFPACKS=<dir>` reuses
  downloaded reference assemblies.
- `tests/binary-compat/run.sh`: the runner on the `run` command, scripts on the shared engine, and a WinForms-NT
  application (`tests/binary-compat/winforms-nt-apps/NTHello`) run by `winforms-nt run` and by `dotnet` with the
  script options.

## Limits

- Not tried yet: a real browser page, Android or iOS through the bridge (only .NET's WebSocket client); `source:
  screen` and the native backends Win32 and AppKit (the end-to-end test runs headless on Linux).
- A native dialog of the platform (when kept with `NativeDialogs`) is reported but cannot be worked. On Win32 a drag
  that calls `DoDragDrop` runs Windows' OLE loop, which follows the real mouse: a simulated drag does not drop on
  another window. Drags inside a control (selection, splitters, scroll thumbs) work everywhere.
- Run-time DPI changes and virtual screens need the headless platform; on a display the scale is given at start
  (`apps_launch scale`, `WINFORMS_NT_SCALE`).
- The CLI keeps nothing between commands: with several applications running, say which with `--app`. The exit code of
  an application ended by `apps_terminate` is known only when the same process started it.
- `apps_restart` of an application started with script options runs the script again (they are on its command line).
- An application that uses `--script`, `--do` or `--shot` for itself must set `WinFormsNtScripts=false`.

## Decisions

1. **Browser and mobile:** the opt-in loopback bridge.
2. **Agent source:** the assembly `System.Windows.Forms.Mcp` (`src/System.Windows.Forms.Mcp`: `Agent/`, `Protocol/`),
   shipped in the IceTeaGroup.WinForms-NT package. It sees the internals of `System.Windows.Forms`; `System.Windows.Forms` reaches it
   through `McpHost` and loads it by name when `WINFORMS_NT_MCP` or a runner option asks for it, so an application
   that never calls `Application.EnableMcp` is still driven. `Application.EnableMcp` is a C# 14 static extension
   member: the call is the same.
3. **Access:** full access once MCP is enabled; read-only as an option.
4. **Scripts:** the runner's script engine moved into WinForms-NT (the shared engine); every WinForms-NT application
   reads the script options from its own command line (no environment variable).
5. **One tool:** the MCP server is `winforms-nt mcp`, in the runner; `winforms-nt`'s first argument is `run` or `mcp`.
6. **Dialogs:** every tool answers when its action opens a modal loop; the file dialogs are managed while an agent
   drives the application.
