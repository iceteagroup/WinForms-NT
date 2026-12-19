# Modern controls

The modern controls of Wisej.NET 4.2 (`Wisej/Wisej.Framework/Web/Controls/Modern` in iceteagrouplab/Wisej.NET, branch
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

## MediaPlayerView

`Modern/MediaPlayerView` is not a Wisej.NET port: it is the video control of WinForms-NT's audio and video support,
styled like the modern controls (theme palette names `MediaPlayerView.Accent`, `MediaPlayerView.AudioBack`,
`MediaPlayerView.AudioFore`). See [MEDIA.md](MEDIA.md).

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

