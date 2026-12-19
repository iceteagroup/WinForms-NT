# Relay CRM

The Relay CRM of [MatteoITG/Modernization-Test](https://github.com/MatteoITG/Modernization-Test), a Windows Forms CRM
that was migrated to Wisej.NET 4.2 and modernized with its new controls (`src/RelayCrm.Wisej`), rebuilt as a
WinForms-NT desktop application: every page and dialog of the Wisej app, the same demo data and logic
(`src/RelayCrm.Core`, in `Core/`), drawn with the standard controls and the modern controls of WinForms-NT
(docs/MODERN.md), in a light and a dark "relay" theme. Only the Wisej app is ported; the repository's other apps
(the WinForms original, the WPF app and the WPF-to-Wisej port) are not part of this sample.

```bash
dotnet run --project samples/RelayCrm                       # the sign-in dialog, then the main window
dotnet run --project samples/RelayCrm -- --user 1 --theme dark
dotnet run --project samples/RelayCrm -- --snapshot /tmp/relay   # every page and dialog, light and dark, headless
WINFORMS_NT_PLATFORM=x11 dotnet run --project samples/RelayCrm -- --user 1
```

Options: `--user N` signs in without the dialog, `--page DealsView` opens a page, `--contact N`, `--company N`,
`--deal N` open a record (the development switches of the original apps), `--theme light|dark` (or any theme name or
file), `--size WxH` (the client size, 1440x900 by default), `--search <query>` opens the search palette and
`--snapshot <dir>` saves `<dir>/<theme>-NN-<name>.png` for the 14 pages and views and the 11 dialogs, in both themes
(`RELAY_SHOT_ONLY=ContactsView,DealDetailDialog` and `RELAY_SHOT_THEMES=dark` narrow it), then exits. It is not
`--shot`: WinForms-NT reads `--shot`, `--script` and `--do` itself (docs/RUNNER.md). `RELAY_EXPORT_DIR` writes the
CSV exports to a folder without asking, `RELAY_DEBUG=1` prints the exceptions behind the error toasts, and
`WINFORMS_NT_MCP=1` lets an agent drive the CRM (docs/MCP.md), with every call audited and the demo-data reset refused.

## What is where

| Wisej app | Here |
|---|---|
| `MainForm` (NavigationBar extension, header, CommandPalette) | `MainForm`, `Controls/NavigationBar.cs`, the palette of WinForms-NT (Ctrl+K) |
| `Views/*View` (Dashboard, Contacts, Companies, Deals, Activities, Tasks, Reports, Settings, ContactDetail, CompanyDetail) | `Views/`, the same names, each a `.Designer.cs` (layout) and a `.cs` (the logic of the Wisej view) |
| `Dialogs/*` (SignIn, ContactEdit, CompanyEdit, DealEdit, DealDetail, TaskEdit, LogActivity, Filter, LostReason, Confirm, InviteUser) | `Dialogs/` (`EditDialogs.cs`, `SimpleDialogs.cs`, `DealDetailDialog.cs`) |
| `Services/*` (Navigator, Notify, GridHelper, CsvExport, ChartStyle, Avatars, ToneExtensions, QueryFilter, SortableBindingList) | `Services/` |
| `Themes/Relay.mixin.theme`, `relay.css` (relay-page, relay-card, relay-toolbar...) | `Themes/relay.json` and `relay-dark.json` (the "Relay.*" colors and the palette of the modern controls), `Controls/Rc.cs` and `Styles.cs` (`control.Look = "card-title"`), `Card`, `RcButton`, `RcGrid`, `RcToolRenderer`, `SearchBox`, `Toast` |
| Bootstrap icons of the Wisej BootstrapIcons extension | `Assets/Icons` (Bootstrap Icons, MIT, see `Assets/Icons/LICENSE`), drawn by `Controls/SvgIcon.cs` |
| `RelayCrm.Core` (EF Core and SQLite) | `Core/`, unchanged but for the lines marked "WinForms-NT:": the store is in memory (`Core/Data/MemoryStore.cs`) |

The modern controls are the ones of the Wisej app: KpiPanel, ChartView, ActionCardList, Timeline, SegmentedButton and
ChipGroup, KanbanBoard, SchedulerView, Stepper, ChipLabel, Avatar, EmptyState, QueryBuilder, CommandPalette and the
Avatar, Chip, Meter, Sparkline and Subtitle grid columns. Fonts: Inter (from `samples/NorthwindDashboard.Browser/fonts`).

## Differences from the Wisej app

- The page toolbars (Wisej `ToolBar`) are `ToolStrip`s and the context menus `ContextMenuStrip`s; the search boxes with
  a clear tool (Wisej `TextBox.Tools`) are `SearchBox`; the toasts (Wisej `AlertBox`) are `Toast`.
- Tasks are shown in ListView groups (the Wisej ListView has none: it writes a bold row before each group); the
  priority and due date keep their tone colors.
- The value axes of the charts read "$800K": the Wisej ChartView falls back to "C0" for the custom format.
- The Timelines do not show a "Load more" button (nothing is loaded on demand).
- The detail tabs show their read-only fields as caption-above-value pairs; the edit dialogs lay out their fields in
  a two-column table at the size of the Inter font.
- "Open website" starts the default browser instead of a browser tab.
- Narrower windows have the layouts of the Northwind dashboard sample instead of Wisej client profiles
  (`MainForm.Responsive.cs`): up to 1199 pixels the navigation bar is an icon rail (tooltips name the pages, a dot
  shows the overdue tasks); up to 767 pixels (a phone) it is hidden behind the menu button of the header, which opens
  it over the page, and the search and New buttons show only their icons. The dashboard rearranges its cards by the
  width of the page; the other pages keep their desktop layout and scroll.
- The data is in memory and starts again from the demo data at each start.
