# Hardening: the dotnet/winforms unit tests on WinForms-NT

`tests/System.Windows.Forms.UpstreamTests` compiles a curated subset of the Windows Forms unit tests
(dotnet/winforms `src/test/unit/System.Windows.Forms`, commit in `upstream-commit.txt`) against WinForms-NT and runs
them on the headless platform. The tests are not edited: a generator copies them and leaves out, with a reason, the
members that verify native behavior or that need a different implementation. Every remaining test passes.

## How it works

| Piece | Role |
|---|---|
| `upstream-files.txt` | The upstream files compiled: the tests of the areas below and the test utilities they use (`CommonTestHelper`, `CommonTestHelperEx`, the xUnit data attributes, `TestAccessor`, FluentAssertions extensions...). |
| `exclusions.txt` | `file::Type.Member <TAB> category <TAB> reason`. The generator wraps each listed member in `#if UPSTREAM_EXCLUDED` (the code stays in the generated file, it is not compiled). Members are test methods, theory data, helpers or nested test types. |
| `tools/upstream-tests/UpstreamSync` | Roslyn-based generator: `generate` (copy + exclusions), `exclude-errors` (adds the members that contain compiler errors, categorized from the error), `exclude-tests` (adds failed test methods), `stats`, `list`. |
| `tools/upstream-tests/sync.sh` | Fetches dotnet/winforms at the pinned commit (sparse, depth 1, only the test sources) into `artifacts/upstream-winforms` unless `UPSTREAM` points to a checkout, generates `Upstream/` (git-ignored) and the test data files (`bitmaps/`). `--auto-exclude` loops build + `exclude-errors` until the project compiles. |
| `tools/upstream-tests/run.sh` | Builds and runs the tests with the xUnit v3 runner (verbose log: a hanging test is the last `[STARTING]`), TRX in `artifacts/upstream-tests/results.trx`. |
| `tools/upstream-tests/triage.py` | Groups the failures of a TRX by message, failing source line and class. |
| `tools/upstream-tests/classify.py`, `apply-classes.sh` | Rule-based classification of the failed methods (name, failing line, message) into exclusion categories; what no rule matches is "unclassified" and needs a look. |
| `Shims/` | The compatibility layer: `WinFormsFact`/`WinFormsTheory`/`StaFact`/`StaTheory` (xUnit v3), a per-test reset of the headless platform, the dispatcher and the application state (like `HeadlessTest`), `Debug.Assert` through upstream's `ThrowingTraceListener` (so `NoAssertContext` works), empty `Windows.Win32.*` namespaces (members using CsWin32 types do not compile and are excluded as `native`), `KeyboardSimulator` routed to the managed key handling instead of `SendMessage(WM_KEYDOWN)`. |

The test assembly sets `Product` to `Microsoft® .NET` and copies upstream's `runtimeconfig.template.json`
(`TestSwitch.LocalAppContext.DisableCaching`) like the upstream test assembly.

```bash
export PATH=/root/.dotnet:$PATH
tools/upstream-tests/sync.sh                      # UPSTREAM=/path/to/winforms to use an existing checkout
tools/upstream-tests/run.sh                       # all the tests (about 25 s after the build)
tools/upstream-tests/run.sh -class "System.Windows.Forms.Tests.ButtonTests"
python3 tools/upstream-tests/triage.py artifacts/upstream-tests/results.trx
# After a WinForms-NT change makes an excluded test pass: remove its line from exclusions.txt and sync again.
# After adding files to upstream-files.txt:
tools/upstream-tests/sync.sh --auto-exclude      # compile-time exclusions
tools/upstream-tests/run.sh; python3 tools/upstream-tests/classify.py artifacts/upstream-tests/results.trx /tmp/classes
```

CI (`.github/workflows/ci.yml`) runs `sync.sh` before the build and `dotnet test tests/System.Windows.Forms.UpstreamTests`
after the WinForms-NT tests, on Linux, Windows and macOS. The whole set runs in CI: generation and build add about
1.5 minutes, the 42,500 test cases run in about 25 seconds, so there is no smoke subset.

## What is included

Control (properties, methods, events, handlers, Controls collection), Form, ScrollableControl, ContainerControl,
UserControl, Panel, GroupBox, SplitContainer/Splitter, ButtonBase/Button/CheckBox/RadioButton, Label/LinkLabel (links,
link collection, converters), TextBoxBase/TextBox/MaskedTextBox, ListControl/ListBox/ComboBox/CheckedListBox (and their
collections), UpDownBase/NumericUpDown/DomainUpDown, TrackBar/ProgressBar/ScrollBar, TreeView/TreeNode, ListView
(items, sub-items, columns, groups, insertion mark), DataGridView (columns, rows, cells, styles, editing controls,
event args), TabControl/TabPage, the ToolStrip family (ToolStrip, items, menus, drop-downs, status strip, panels,
containers, control hosts), TableLayoutPanel/FlowLayoutPanel and the layout engines, data binding (Binding,
BindingSource, BindingContext, CurrencyManager/PropertyManager, ListBindingHelper), Timer, Padding and converters,
ImageList, ErrorProvider, PictureBox, ToolTip and the event args types of these areas. Not included: UI Automation
tests (`AccessibleObjects/`), rendering/metafile tests (`Rendering/`, `*RenderingTests`), clipboard/drag and drop,
ActiveX/COM, WebBrowser/HtmlDocument, PropertyGrid, dialogs, printing, MonthCalendar/DateTimePicker.
RichTextBox is included (in "TextBox family"): its members that answer RichEdit messages through a WndProc override are
excluded as native, those that count native repaints or depend on RichEdit quirks as known differences.

## Results

293 upstream test files (and 56 test utility files) with 10,859 test methods; 9,350 methods are compiled and run (44,111 test cases in the last Debug run; 2 are skipped upstream), 1,509 are excluded. None fails. `DataGridViewElement_Subclasses_SuppressFinalizeCall` is excluded (by design): its closed list of types does not know the modern DataGridView columns, which are in System.Windows.Forms too; `DataGridViewElementFinalizerTests` checks every band and cell type of the assembly instead, and the DataGridViewElement constructor skips the empty finalizer of the modern types as well. Generated with
`dotnet artifacts/upstream-tests/tool/UpstreamSync.dll stats tests/System.Windows.Forms.UpstreamTests <upstream> results.trx` (Debug build; a Release build runs 42,417 cases: some theory data is `#if DEBUG`).

| Area | upstream | compiled | cases:NotExecuted | cases:Passed | excluded:api-difference | excluded:by-design | excluded:infrastructure | excluded:known-difference | excluded:native | excluded:net11-api | excluded:upstream-disabled |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| DataGridView | 1675 | 1647 | 0 | 7090 | 0 | 5 | 9 | 1 | 12 | 0 | 1 |
| ToolStrip family | 1619 | 1565 | 1 | 9355 | 0 | 27 | 2 | 0 | 15 | 0 | 10 |
| ListView | 836 | 715 | 0 | 3084 | 0 | 48 | 25 | 0 | 46 | 0 | 2 |
| TreeView | 538 | 418 | 0 | 1137 | 0 | 44 | 8 | 0 | 67 | 0 | 1 |
| TabControl | 494 | 383 | 0 | 1605 | 0 | 63 | 2 | 5 | 41 | 0 | 0 |
| Layout engines | 373 | 367 | 0 | 947 | 0 | 1 | 3 | 0 | 2 | 0 | 0 |
| Data binding | 204 | 203 | 1 | 556 | 0 | 0 | 0 | 0 | 0 | 0 | 1 |
| Control | 988 | 800 | 0 | 4697 | 0 | 62 | 10 | 0 | 115 | 0 | 1 |
| Form | 92 | 57 | 0 | 238 | 0 | 19 | 2 | 0 | 12 | 2 | 0 |
| Containers | 434 | 363 | 0 | 3139 | 0 | 19 | 1 | 1 | 27 | 23 | 0 |
| Buttons | 486 | 337 | 0 | 3289 | 0 | 26 | 0 | 0 | 60 | 46 | 17 |
| TextBox family | 844 | 589 | 0 | 2531 | 4 | 56 | 4 | 44 | 126 | 20 | 1 |
| List controls | 1055 | 803 | 0 | 2381 | 0 | 87 | 1 | 0 | 120 | 44 | 0 |
| UpDown | 246 | 222 | 0 | 1017 | 0 | 3 | 0 | 0 | 12 | 8 | 1 |
| TrackBar/ProgressBar/ScrollBar | 355 | 292 | 0 | 1054 | 0 | 22 | 0 | 0 | 41 | 0 | 0 |
| Label/LinkLabel | 123 | 119 | 0 | 280 | 0 | 1 | 0 | 0 | 3 | 0 | 0 |
| Other (Timer, Padding, ImageList, event args...) | 497 | 470 | 0 | 1709 | 0 | 5 | 6 | 0 | 13 | 0 | 3 |
| **Total** | 10859 | 9350 | 2 | 44109 | 4 | 488 | 73 | 51 | 712 | 143 | 38 |

`upstream` counts the test methods of the included upstream files, `compiled` those that are compiled and run,
`cases` the test cases run (a theory runs one case per data row). `excluded:*` counts the excluded test methods by
category (a test excluded because its class or a helper it uses is excluded counts in that category).

Exclusion categories:

| Category | Meaning |
|---|---|
| `native` | Verifies Win32 behavior: `CreateParams` (window classes, styles), window messages and `WndProc` overrides that fake comctl32 replies, `PInvoke`/CsWin32 types, HWND/HDC/HICON handles, native UI state, the 65535 window size limit, WM_PRINT. |
| `uia` | UI Automation and MSAA accessible objects that WinForms-NT does not have (none left; see STATUS.md, Accessibility). |
| `by-design` | WinForms-NT differs on purpose, see below. |
| `net11-api` | .NET 11 additions (visual styles modes, modern renderers, dark mode, `SystemVisualSettings`): WinForms-NT implements the .NET 10 API. |
| `infrastructure` | Needs test infrastructure the port does not have: `RemoteExecutor` (process isolation), async tests that need the pumping STA thread of Xunit.StaFact, `BinaryFormatter` scopes, mocks of native windows. |
| `upstream-disabled` | `[ActiveIssue]` upstream. |
| `known-difference` | A WinForms-NT difference found and not fixed yet (below). |

## Bugs fixed

| Area | Behavior (upstream test that found it) | Fix |
|---|---|---|
| Control | `OnParentHandleRecreated`/`OnParentHandleRecreating` were `protected` (an API Windows Forms does not have): subclasses overriding them as in upstream did not compile. | `Control.NT.cs`, `TabControl.cs`: `internal`, as upstream. |
| Control | Reading `Handle` of a visible control did not create its children (Windows sends WM_SHOWWINDOW to a window created visible, whose handler calls `CreateControl`); `Created` stayed false (`Button_AutoSizeMode_SetWithParentWithHandle`, `Control_CreateHandle_InvokeWithChildren_Success`, ~900 cases). | `Control.CreateHandle` calls `CreateControl` for a visible control, except for a parent realized for one of its children (upstream parks that child and does not create the parent). |
| Control | Negative sizes: a control with a handle kept a negative size (`SetWindowPos`/`CreateWindowEx` clamp to 0) (`Control_SetBounds_InvokeIntIntIntIntWithHandle_Success`). | `SetBoundsCore` and `CreateHandle` clamp the size of a realized control. |
| Form | `Opacity` was stored as `float` (`form.Opacity = 0.1` read back 0.100000001) and a translucent form did not set `AllowTransparency` (`Form_Opacity_Set_GetReturnsExpected`, `Form_TransparencyKey_*`). | `Form.NT.cs`: as upstream (double, layered state). |
| Buttons, TextBox | `OnMouseUp` raised `Click` for a control that is not in a window, where `WindowFromPoint` finds nothing (`Button_OnMouseUp_InvokeMouseDown_CallsMouseUp`, `TextBoxBase_OnMouseUp_Invoke_CallsMouseUp`). | `NTIsMouseOverSelf` requires a top-level window; `TextBoxBase.OnMouseUp` uses it (it only tested the client rectangle, so a covered text box was clicked too). |
| ComboBox | `SelectionStart`/`SelectionLength`/`Select` were ignored before the combo box was shown, which also broke Ctrl+Backspace (`ToolStripComboBox_SelectionStart_SetAndGet`, `CtrlBackspaceTextChanged`). | The edit selection messages create the handle, as CB_GETEDITSEL/CB_SETEDITSEL did. |
| TextBox | `GetFirstCharIndexOfCurrentLine` ignored a selection set before the text box was shown (`ToolStripTextBox_GetFirstCharIndexOfCurrentLine_Success`). | Creates the handle (EM_LINEINDEX did), which applies the selection. |
| TreeView | `TreeNode.Bounds`, `GetNodeAt`, `HitTest` returned empty results before the tree was shown (`TreeNode_Bounds_GetWithTreeView_ReturnsExpected`, `TreeView_GetNodeAt_*`, `TreeView_HitTest_*`). | They create the handle, as TVM_GETITEMRECT/TVM_HITTEST did. |
| ListBox, ListView | `GetItemRectangle`/`GetItemRect` returned empty rectangles before the control was shown (`*_InvokeWithoutHandle_ReturnsExpectedAndCreatedHandle`). | Same. |
| Control | `IsMirrored` was always `false` (`Control_IsMirrored_GetLayoutRtl_ReturnsExpected`, `..._GetLayoutRtlWithHandle_...`; they were excluded as `not-implemented`). | Right-to-left layout mirroring, see ARCHITECTURE.md (Right to left). The shims declare the `WINDOW_EX_STYLE` right-to-left values the test control uses in its `CreateParams`. |

Regression tests: `tests/System.Windows.Forms.Tests/UpstreamRegressionTests.cs` and `RightToLeftTests.cs`. Test infrastructure fixes (not
WinForms-NT bugs) are in the shims: the product name, the app context switch caching, `Debug.Assert` routing, the test
data files, `KeyboardSimulator`.

## Differences by design (excluded as `by-design`)

- **Managed handles.** WinForms-NT creates no window to answer a query (upstream sends a message, which creates the
  handle as a side effect: `IsHandleCreated` is still false after `GetCharFromPosition`, `SelectionStart`...), has no
  parking window (a child is realized inside its realized parent; an unparented control is not in a window),
  recreates no window when a style changes (`RecreateHandle` keeps the identifier), and has no reflected parent.
  `UpdateBounds()` does not read a native window rectangle.
- **Notifications.** Native controls repaint themselves without `Invalidated` events and recreate their window for some
  style changes (`HandleCreated`, `StyleChanged`); managed controls repaint through `Control.Invalidate`. Tests that
  count `Invalidated`/`StyleChanged`/`HandleCreated` events of native controls are excluded.
- **Transparent backgrounds.** The painter composes the parent under a transparent child: `OnPaintBackground` does not
  paint the parent into the child (`PaintTransparentBackground`).
- **Metrics.** The controls are drawn by WinForms-NT with the Windows 10/11 look and Selawik (PORTING.md): native
  non-client areas (combo box, up-down and group box borders), the tab control display rectangle, edit control margins
  and line breaks, item layout and `GetPreferredSize` of some containers differ from comctl32.
- **Negative sizes.** The client size of a control without a window is at least empty (Windows Forms lets it go
  negative); the layout engines assert on negative sizes and WinForms-NT realizes controls later than Windows.
- **FlatStyle.System.** There is no native button: WinForms-NT paints System buttons itself (`UserPaint`, `UserMouse`
  and owner drawing stay on).
- **Fonts and resources.** The default font is Segoe UI 9pt (Selawik), not `SystemFonts.MessageBoxFont`; only the
  English resources exist; the assembly product name is WinForms-NT's.
- **One UI thread, no OLE.** No cross-thread handle checks between UI threads, no STA requirement for drag and drop.
- **Capture and focus** need a control realized in a shown top-level window.
- **Toggle switches.** `Appearance.ToggleSwitch` is drawn in every `VisualStylesMode` but `Disabled`, the default
  `Classic` included (docs/THEMES.md); upstream draws it from `Net11` on and sizes it as a check box in `Classic`.

## Known differences (not fixed)

- `TabPage.SetToolTip`/`RemoveToolTip` with several `ToolTip` instances hits the `Debug.Assert` "RemoveToolTip should
  remove a toolTip that was set" (`TabPage_*ToolTip_ManagesAssociatedToolTips_*`): the association of external tool tips
  with tab pages differs from upstream (the code of `TabPage` is upstream's; the difference is in `ToolTip`).
- `DataGridViewCell_InitializeEditingControl_Set_Parent` hits a `Debug.Assert` on the current cell in DataGridView.
- `ScrollableControl_SetDisplayRectLocation_Invoke_Success`: children are moved by the scroll offset where the test
  expects them unchanged without a handle.
- Accessibility: no test member is excluded as `uia` any more (the last ones, the combo box child edit and item accessible objects, the list view accessible objects, column header announcements, group state notifications and `ReleaseUiaProvider`, run since W18).

## Intermittent failure (fixed)

A ComboBox paint sometimes threw `ArgumentException: Given combination of Class, Part, and State is not defined by
the current visual style` from `ComboBoxRenderer.DrawDropDownButtonForHandle` → `VisualStyleRenderer.SetParameters`.
Cause: `ComboBoxRenderer` chose its element once, at its first use (a static field); when that first use happened in
dark mode (a test painting a combo box button with the dark theme first: the order of the test classes varies), it
kept the upstream `DarkMode_CFD::COMBOBOX` class, which the WinForms-NT themes do not define, and every later paint
in light mode threw. Fixed: the renderer always uses the COMBOBOX element (the dark theme's palette draws the dark
button).
