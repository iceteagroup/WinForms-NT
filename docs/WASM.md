# WinForms-NT in the browser (WebAssembly)

WinForms-NT runs in a web page as real WebAssembly: .NET's Mono runtime for `browser-wasm`, with the application,
WinForms-NT, System.Drawing.Managed (SDM) and the framework compiled ahead of time to WebAssembly through LLVM
(`RunAOTCompilation=true`), or interpreted (Mono's interpreter, itself WebAssembly) for comparison and fast builds.
The backend is `src/System.Windows.Forms.Browser` (an `IPlatform` like the others); the samples are
`samples/Gallery.Browser`, `samples/AllControls.Browser`, `samples/NorthwindDashboard.Browser` and
`samples/OxyPlot.Browser` (OxyPlot's Windows Forms example browser, compiled unchanged from a git submodule).

Status (branch `wasm`): the Gallery and AllControls run in Chromium, with AOT and with the interpreter. The
AllControls smoke run (the dynamic actions of all 17 tabs, 132 steps) passes in the page with no failure; modal
dialogs, message boxes and `DoEvents` block like on the desktop where the browser has JavaScript Promise Integration
(Chrome and Edge 137 and later), and an application written with the asynchronous calls (`Application.RunAsync`,
`ShowDialogAsync`, `MessageBox.ShowAsync`) runs in every browser: see [Two modes](#two-modes-blocking-and-asynchronous).
Text input, IME compositions, the clipboard, files
dropped from the desktop, the file dialogs, HiDPI, several windows, web views (iframes) and video work. The Northwind
dashboard runs in the page with every view, the order dialog, the dark theme, the responsive profiles, and wheel and
finger scrolling with flings over the pre-painted scroll margin, and a rubber band past the end of the content
(`NTOverscroll`, docs/ARCHITECTURE.md).

![AllControls in Chromium, compiled to WebAssembly](images/wasm-allcontrols-modern-visual.png)

## Architecture

```
 page: index.html + main.js (the sample) + winforms-nt.js (the backend's JavaScript)
   desktop <div> (fills the page)
     window <div> per top-level surface (the main form = the page, other forms, menus, tooltips): position, z-index, opacity
       <canvas> (the back buffer, devicePixelRatio pixels)     <iframe> web views of the window
   hidden <textarea> (keyboard focus, text input, IME, paste)  hidden <video> per MediaPlayer
 .NET (WebAssembly): WinForms-NT -> BrowserPlatform / BrowserWindow (IPlatform / IPlatformWindow) -> JSImport calls
```

- **One element per window.** Every top-level surface is an absolutely positioned element holding its canvas (one
  canvas per window, not one canvas for the page): the browser composes them, so moving a window, stacking it,
  showing a menu over a form or fading a window costs no repaint, and web views (iframes) live inside the element of
  their window and move and stack with it. Window bounds are CSS pixels of the page, which are WinForms-NT's logical
  units; `Screen.PrimaryScreen` is the page's viewport.
- **Pixels.** `BrowserWindow.Present` converts the dirty rectangle of the back buffer (SDM's `Format32bppArgb`, bytes
  B, G, R, A), in bands of at most 1 MB, into an RGBA buffer in WebAssembly memory that all windows share (one SIMD
  shuffle per 4 pixels, both sides straight alpha), then `present()` wraps the band in an `ImageData` (a view, no
  copy) and `putImageData` copies it into the canvas. One conversion and one copy per dirty pixel; a window keeps no
  copy of its pixels besides its back buffer and its canvas (WebAssembly memory never shrinks: a full-size RGBA copy
  per window would stay allocated). Transparent surfaces (rounded corners, popups' shadows) are canvases
  with alpha.
- **Input.** DOM events are never handled by .NET inside the event handler: winforms-nt.js queues them as numbers
  (8 per event) and the loop reads the queue (`takeEvents`) in `BrowserPlatform.ProcessEvents`. Pointer events with
  pointer capture on press (the implicit grab of a desktop), double clicks counted by the backend, the wheel in
  `WHEEL_DELTA` units (a notch of 100 CSS pixels is 120), keys mapped to `Keys` (`KeyboardEvent.key` for letters,
  so the layout's letter, else `code`), text from the textarea's `input` events and IME compositions from its
  `composition*` events (the same `OnTextInput`/`OnTextComposition` contract as the desktop and mobile backends).
  Keys that would make the browser act (Tab, arrows, F keys, Ctrl+letter) are `preventDefault`ed; printable keys are
  not, so that the textarea produces the text.
- **On-screen keyboard.** A hidden textarea keeps the keyboard focus; its `inputmode` is `none` while no text editor
  has the focus, so no keyboard shows. Browsers open the keyboard when a field gets the focus (not when its
  `inputmode` changes), and Safari (iPhone, iPad) only for a focus made while the page handles the user's tap. So, for
  a finger: when it goes down the backend says whether a text editor is under it (`NTTopLevelWindow.AcceptsTextEditingAt`:
  a writable text box, an editable combo box, a numeric up-down), and when it lifts, if the touch was a tap (moved at
  most 8 px, shorter than a long press) on such an editor or one took the focus meanwhile, the textarea is focused
  again with `inputmode` set: the keyboard opens. Moving between fields keeps it open (it is focused again only when
  the layout changes); a tap elsewhere closes it; focus given to an editor by code opens it where the browser allows
  (Chrome while the user's activation lasts). The editor's keyboard options (`TextBox.KeyboardType`...) become
  `inputmode` (`numeric`, `decimal`, `tel`, `email`, `url`, `search`; a signed number gets `text`: phone number pads have
  no minus key), `enterkeyhint` and `autocapitalize`. Checked in Chromium's phone emulation (the focus is made inside
  `pointerup`, with the right `inputmode`, with and without JSPI); not on a real phone (headless browsers draw no
  keyboard).
- **Scroll bars on phones and tablets.** When the page's primary pointer is coarse (`matchMedia('(pointer: coarse)')`:
  phones and tablets, not a laptop with a touch screen and a trackpad), `BrowserPlatform.PrefersOverlayScrollBars` is
  true, as on the Android and iOS backends: with `Application.ScrollBarMode = Auto` (the default) scrollable controls
  hide their scroll bars and show thin indicators while scrolling. `Application.ScrollBarMode` set by the application
  overrides it. Read once at startup.
- **Touch and scrolling.** Pointer events of type `touch` (the primary finger; a second one is ignored) go through
  `BrowserPlatform.Touch.cs`, the same model as the Android and iOS backends: a drag on something that scrolls
  (`NTTopLevelWindow.GetTouchPanTarget`) pans it through `NTTopLevelWindow.TouchPan`, a lift while moving flings it
  (`NTFling`, one step per `requestAnimationFrame`, from the frame's time), a tap there is a click (the press is held
  back until the finger lifts), holding still 450 ms then moving is a mouse drag (Kanban cards) and holding still then
  lifting on a control with a context menu is a right click (both decided from the event times, no timer); anywhere
  else the finger is the left button at once. The scrolled control gets its pre-painted scroll margin
  (`NTScrollLayer`, docs/ARCHITECTURE.md) under a finger, and also under the **wheel**: in a page the wheel is a
  touchpad's stream of pixel deltas as often as a mouse's notches, so the browser backend delivers wheel events in the
  same "touch pan" scope, and the strips they uncover are copied from the layer instead of painted. Pinch is not
  handled yet.
- **Scroll chaining (finger and wheel).** Every scrollable control pans under a finger and flings: panels, flow and
  table layout panels, user controls and forms with `AutoScroll`, list boxes, checked lists, multiline text and rich
  text boxes, trees, list views, grids, the modern controls. When a pan, a fling or a wheel turn reaches the end of the
  control in that direction, the rest goes to the nearest parent that can still scroll that way, up to the page (as
  in a web page, and as on Android and iOS, which share the code: `NTTopLevelWindow.ScrollChain`). Per axis: a control
  that cannot scroll on an axis never blocks its parents on that axis (a vertical pan on a strip that scrolls only
  horizontally scrolls the page; a list too short to scroll lets the page scroll), and a vertical wheel no longer turns
  into a horizontal scroll of such a strip (the Windows Forms fallback; Shift+wheel or a touchpad's horizontal deltas
  scroll it). Lists, trees, list views and text boxes follow the finger by whole lines (a 100 px pan moves about
  100 px of items, not one item per touch event). The wheel chains in the browser only: the desktop backends keep the
  Windows Forms wheel (the control under the mouse takes it, at its end too). A custom control that handles
  `MouseWheel` itself still gets the wheel and passes it on when it leaves it unhandled. Details in
  docs/ARCHITECTURE.md (Touch and on-screen keyboards).
- **Dialogs and other windows on a small page.** A browser has no window manager to keep windows on the screen, and a
  page can be as small as a phone, so the browser backend asks for it (`IPlatform.KeepsWindowsOnScreen`): dialogs
  (`ShowDialog`/`ShowDialogAsync`), owned and other forms shown over the page open **centered on the viewport**, whatever
  their `StartPosition`, except `Manual`, which keeps the application's location and is only moved inside the
  viewport when it is not fully visible; they are **never larger than the viewport** (shrunk to fit, down to their
  `MinimumSize`, which Windows Forms itself keeps within the screen; the top-left corner, with the caption and the
  close button, stays visible); bounds set by code on a shown form are kept inside; and when the viewport changes (a
  phone rotated, a browser window resized) they are fitted again: re-centered if they were still where they were
  centered (else only moved inside), and grown back to the size they had before they were shrunk. Before, a dialog
  larger than a phone opened with `CenterParent` at a negative position, its caption above the top of the page. Message
  boxes and task dialogs lay themselves out for the screen: on a page narrower than 600 px they are a card over a
  scrim that covers the page (no caption, as the alerts of Android and iOS), wider a dialog with its caption; they
  switch on a rotation. Main form: the page itself (page mode); in window mode it is a window and follows the same
  rule. A form is never wider than the screen it was created on plus 12 px (Windows Forms' `MaxWindowTrackSize`), so
  a dialog created on a phone in portrait does not grow beyond that when the phone is rotated.
- **Verified** by `scenarios/gallery-scroll.js` in Chromium, with JSPI and with JSPI removed: in phone emulation
  (Pixel 7: touch events through CDP, coarse pointer, overlay scroll bars) pans on the page, a list box, a multiline
  text box, a grid, a nested AutoScroll panel, a tree, a list view, a checked list and a rich text box (each scrolls
  first, the page only once it is at its end), a fling on the text box that carries on into the page, a vertical and a
  horizontal pan on a horizontal strip, a pan on a list too short to scroll; on a 1280x800 page the wheel on the list,
  the text box and the grid (chaining at their ends) and on the strip; on both, a 900x700 custom dialog
  (`CenterParent`), a message box, a task dialog and an owned form opened, the viewport rotated and rotated back.
  Unit tests: `ScrollChainTests`, `KeepOnScreenTests` (headless platform). Not run: real phones, Safari, Firefox, and
  the Android and iOS apps (they share the chaining code, which the unit tests cover).
- **Window management.** The main form is the page ([The main form is the page](#the-main-form-is-the-page)); the
  other forms (and the main form in window mode) are windows on it. Their managed caption and borders work as on the
  X11 backend: a press on the caption goes to
  the form (a double click maximizes) and the window follows the pointer; a press on a border resizes it (resize
  cursors from `HitTest`); a press activates the window and raises it with its owned windows; popups and tooltips
  stay above; a press on the empty desktop or the page losing the focus deactivates (popups close). Maximized forms
  fill the page (with the invisible frame margin outside it, as Windows places them) and follow the page's size;
  minimized forms are hidden (there is no task bar).
- **HiDPI.** `Scale` is `devicePixelRatio`; a change (browser zoom, moving to another monitor) is watched with
  `matchMedia('(resolution: …dppx)')`, the resize event and a check every half second (an emulated ratio raises
  neither event), and reallocates the back buffers (`OnScaleChanged`); checked by `scenarios/gallery-dpr.js` (1 to 2,
  then a smaller page: the main form, the page, follows).
- **Frame clock.** `IPlatformFrameClock` on `requestAnimationFrame`; timers are the loop's own (its wait has the
  timeout of the next timer, through `setTimeout`).

### The loop and the threading decision

WinForms is synchronous: `Application.Run`, `ShowDialog`, `MessageBox.Show`, `DoEvents` and the modal loops of
menus, drag and drop or the property grid run nested message loops that block until something happens. The
browser's main thread must never block. Three ways were tried:

1. **JavaScript Promise Integration (JSPI) — chosen.** The WinForms loop runs inside one call made through
   `WebAssembly.promising`. When `ProcessEvents` has nothing to do, it calls `wfnt_wait` (a P/Invoke to
   `native/wfnt_browser.c`, linked into `dotnet.native.wasm`), which calls an import that winforms-nt.js wraps with
   `WebAssembly.Suspending` when the module is instantiated: the import returns a promise and the whole WebAssembly
   stack (the managed frames, compiled or interpreted, the Mono runtime) is suspended until an event, a wakeup or the
   timeout resolves it. The browser runs normally meanwhile. Every nested loop is just a deeper stack that suspends the
   same way, so `ShowDialog` and `MessageBox.Show` block and return their result, unchanged.
   - No change to .NET: the runtime's own entry points are untouched; the loop is entered through an
     `[UnmanagedCallersOnly]` function pointer (an index in the function table) wrapped with `WebAssembly.promising`
     (`BrowserApplication.Run`). Works with AOT and with the interpreter.
   - Re-entrance: while the loop is suspended, the runtime's own callbacks (thread pool work items, `Task.Delay`
     timers, finalizers) still enter .NET from `setTimeout`; they run to completion on top of the suspended stack
     (the shadow stack and the interpreter's stack stay last-in first-out) and cannot suspend themselves (the wait
     returns at once outside the loop). Work posted to the UI (`BeginInvoke`, `await` on the UI context) runs in the
     loop, as everywhere.
   - `DoEvents` never waits; a loop of `DoEvents` yields to the browser every 30 ms (a zero-delay suspension), so
     that timers, the thread pool, network, iframes and rendering still progress (AllControls' web browser and
     background worker steps needed it).
   - One thread, no `SharedArrayBuffer`, no special HTTP headers.
   - Needs JSPI in the browser: Chrome and Edge 137 and later (on by default since then). Without JSPI,
     `BrowserPlatform.BlockingMode` is `none` and the loop cannot wait: the page's events drive it and the application
     uses the asynchronous calls (way 3 below, [Two modes](#two-modes-blocking-and-asynchronous)).
2. **The WinForms thread in a web worker** (`WasmEnableThreads`, the `wasm-experimental` workload; Main runs on a
   worker, the "deputy" thread, and may block). Probed with `tools/browser/threads-probe` (Chromium,
   cross-origin isolated): a loop blocked on that thread **cannot be reached by the page's calls**: synchronous
   `[JSExport]` calls from the main thread are refused ("Cannot call synchronous C# methods"), asynchronous ones are
   queued to the blocked thread and never run (0 of 6 reached the loop in 4 s). Only a counter in the shared
   WebAssembly memory, written with `Atomics` by the page and polled by the loop (1 ms sleeps), got through (3 of 3).
   A WinForms backend on it would need its own event ring buffer in shared memory with polling, every call into the
   page proxied synchronously to the main thread (0.09 ms each measured), a copy of every presented frame (an
   `ImageData` cannot be backed by shared memory), COOP/COEP headers on the server, and the multithreaded runtime,
   which .NET 10 still ships as experimental. All feasible, but more moving parts for no gain over JSPI, except
   browsers without JSPI.
3. **A loop driven by the browser** (the page calling one pass of the loop for each event and timer): works for
   code that never blocks; `ShowDialog`/`MessageBox.Show` cannot return a result without blocking, so an application
   has to call their asynchronous counterparts. Rejected as the only way (every application would need changes), and
   **added as the second mode** for the browsers without JSPI: next section.

### Two modes: blocking and asynchronous

| | Chrome, Edge 137 and later (JSPI) | Safari, Firefox, the browsers of iOS, older Chromium (no JSPI) |
|---|---|---|
| `BrowserPlatform.BlockingMode` / `Application.CanBlock` | `jspi` / `true` | `none` / `false` |
| An unmodified application (`Application.Run`, `ShowDialog`, `MessageBox.Show`, `DoEvents`, `DoDragDrop`) | runs | does not start: `Application.Run` throws `PlatformNotSupportedException`; the page shows its message, which names the replacement |
| An application written with the asynchronous calls | runs (the same code) | runs |
| Who drives the loop | the loop itself, suspended in `wfnt_wait` | the page: every event, wakeup and due timer runs one pass (`BrowserApplication.Pump`) |

The same asynchronous code runs on Windows, Linux, macOS, Android, iOS and in both columns: one code base.

```csharp
// The browser host. On the desktop: Application.RunAsync(new MainForm()).GetAwaiter().GetResult(); in a [STAThread] Main
// (there RunAsync runs the loop on the calling thread and returns a completed task once the application has exited).
static async Task Main()
{
    await BrowserApplication.LoadFontsAsync("fonts/DejaVuSans.ttf");
    BrowserApplication.RunAsync(async () =>
    {
        await Application.RunAsync(new MainForm());   // the main form is the page
        // Here the application has exited (in every mode); in page mode the tab is then closed.
    });
}

// In the application.
private async void OnDelete(object sender, EventArgs e)
{
    if (await MessageBox.ShowAsync(this, "Delete the order?", "Orders", MessageBoxButtons.YesNo) != DialogResult.Yes)
        return;

    using OrderDialog dialog = new(order);
    if (await dialog.ShowDialogAsync(this) == DialogResult.OK)
        Save(order);
}
```

**The asynchronous API** (WinForms-NT additions except where noted; all of it works on every platform):

| Blocking | Asynchronous |
|---|---|
| `Application.Run()`, `Run(Form)`, `Run(ApplicationContext)` | `Application.RunAsync()`, `RunAsync(Form)`, `RunAsync(ApplicationContext)`: the task completes when the application exits |
| `Application.DoEvents()` | `Application.DoEventsAsync()`: completes after the loop processed the pending events, timers, layout and painting |
| `Form.ShowDialog()`, `ShowDialog(owner)` | `Form.ShowDialogAsync()`, `ShowDialogAsync(owner)` (.NET 9 API; here without a nested loop) |
| `MessageBox.Show(...)` (21 overloads) | `MessageBox.ShowAsync(...)` (the same 21 overloads), `Task<DialogResult>` |
| `CommonDialog.ShowDialog()`, `ShowDialog(owner)` | `CommonDialog.ShowDialogAsync()`, `ShowDialogAsync(owner)`: `ColorDialog`, `FontDialog`, `FolderBrowserDialog`, `OpenFileDialog`, `SaveFileDialog`, `PrintDialog`, `PageSetupDialog` (their prompts — overwrite, file not found — included; the browser's file chooser is awaited) |
| `PrintPreviewDialog.ShowDialog()` (a form) | `ShowDialogAsync()` of `Form` |
| `TaskDialog.ShowDialog(...)` | `TaskDialog.ShowDialogAsync(...)` (.NET 9 API; here without a nested loop) |
| `Control.DoDragDrop(...)`, `ToolStripItem.DoDragDrop(...)` | `Control.DoDragDropAsync(data, effects)`, `DoDragDropAsync(data, effects, dragImage, cursorOffset, useDefaultDragImage)`, `ToolStripItem.DoDragDropAsync(data, effects)`: `Task<DragDropEffects>` |
| `UITypeEditor.EditValue(context, provider, value)` | `UITypeEditor.EditValueAsync(context, provider, value)` (virtual; the default calls `EditValue`) |
| `IWindowsFormsEditorService.DropDownControl(control)`, `ShowDialog(form)` | `DropDownControlAsync(control)`, `ShowDialogAsync(form)` (default interface methods that call the blocking ones; the property grid implements them) |
| `Device` modules: `Pick()`, `Request(...)`, `Open(...)`, `GetLocation(...)`, ... | their `...Async` methods (they existed) |
| `PictureBox.Load()` of a URL | `PictureBox.LoadAsync()` (it existed) |
| | `Application.CanBlock`: whether the blocking column is available |
| | `BrowserApplication.RunAsync(Func<Task>)`: the entry point of an asynchronous Main in the page |

`ContextMenuStrip`, `ToolStripDropDown`, menus, tooltips, `Form.Show` and combo box lists never blocked: nothing to change.

**How it works.** `Form.ShowDialog` is split into its start (`NTBeginModal`: the form becomes modal, its owner and the
other windows are disabled, it is shown) and its end (`NTEndModal`: the windows enabled again, the form hidden, the
owner activated). The blocking method runs a nested loop between the two; the asynchronous one registers a condition
(`Application.NTBeginWait`) that the dispatcher checks after each of its passes, where the nested loop would test it.
Conditions end in the reverse order of their start, and never inside a blocking loop started after them, so dialogs
nest as loops do; `Application.Exit` ends them all. The asynchronous path is the same on every platform (the desktop
too). `Application.RunAsync` does the start of `Run` (the context, the main form shown) and, where the platform cannot
block, returns a task completed by the pass that sees the exit request; where it can, nobody else would run the loop
(an `async Task Main` blocks its thread on the task), so it runs the loop and returns a completed task. Without JSPI
winforms-nt.js calls the pump for every event it queues, every wakeup (work posted from a `Task` continuation or a
timer of the runtime) and the next due `Timer`, through a `MessageChannel` (the browser renders and takes input
between passes); `wfnt_wait` is never entered.

**Clear failures.** Where `Application.CanBlock` is `false`, `Application.Run`, `Form.ShowDialog`, `MessageBox.Show`,
`CommonDialog.ShowDialog`, `TaskDialog.ShowDialog`, `Application.DoEvents`, `DoDragDrop`,
`IWindowsFormsEditorService.DropDownControl`/`ShowDialog`, the synchronous `Device` methods and `PictureBox.Load` of a
URL throw `PlatformNotSupportedException` at once, with a message that names the asynchronous replacement, and leave
nothing half shown. `WINFORMS_NT_NO_BLOCKING=1` (or the internal `Application.NTNoBlocking`) forces this on any
backend: the unit tests run the asynchronous paths that way on the headless one
(`tests/System.Windows.Forms.Tests/AsyncModalTests.cs`).

**What the library does itself where it cannot block** (its own dialogs, shown from event handlers):

| Site | Without blocking |
|---|---|
| `PropertyGrid`: its value lists (enums, standard values) | The list drops down; the value is committed when it closes |
| `PropertyGrid`: editors of the library (color with its custom color dialog, date and time, dock, anchor, font, file name, format string, collections, string collections) | `EditValueAsync`: the drop-down or dialog is shown, the grid commits the value when it has closed |
| `PropertyGrid`: an editor with only `EditValue` (third party) | **Not supported**: its `DropDownControl`/`ShowDialog` call throws; the grid shows the message (which names `EditValueAsync`) and keeps the value |
| `PropertyGrid`: invalid value and format error dialogs | Shown without waiting; the edit box is selected again and the value reverted (on Cancel) when the dialog closes. `IUIService.ShowDialog` is not used there (it is blocking only) |
| `PropertyGrid`: error messages of commands, editors and commits | Message box shown without waiting (information only) |
| File dialogs: overwrite, create, file not found, read-only, invalid name prompts | Awaited: the dialog stays open until the answer; Yes closes it with OK |
| File and font dialogs: path not found, new folder errors, font and size messages | Message box shown without waiting (information only) |
| `PageSetupDialog` (Printer...), `PrintDialog` (Properties...) | The secondary form is shown; its result is applied when it closes |
| `DataGridView` default data error dialog, `DataRepeater` data error | Message box shown without waiting; the code that raised the error goes on at once |
| `ThreadExceptionDialog` (unhandled exception in the UI thread) | Shown without waiting: the code goes on as after Continue; Quit still exits the application |
| MDI "More windows..." dialog, `DropZone` browse dialog, `RichTextBox` toolbar picture dialog | Shown; the result is applied when it closes |
| `RichTextBox` text drag, `ToolStrip` item reorder drag (Alt) | `DoDragDropAsync`: the handler returns, the drag goes on in the loop |
| `Splitter`, `SendKeys.Flush`, the print status window | One pass of the loop without waiting (no nested loop was needed) |

**Synchronous contracts that cannot be honoured without blocking** (they need the result before returning):

- A `UITypeEditor` that only overrides `EditValue` and shows a drop-down or a dialog; `IUIService.ShowDialog`.
- A class derived from `CommonDialog` outside the library: only `RunDialog` exists, so its `ShowDialogAsync` calls it
  (it blocks, or throws where it cannot).
- `FolderBrowserDialog`/`FileDialog.ShowDialog` with a native picker, and the synchronous `Device` methods: throw; their
  asynchronous forms work.
- Printing to a file (`Print to PDF` with no file name set): the Save dialog is skipped and the default file name used.
- `WebBrowser`'s synchronous DOM (`HtmlDocument`, `InvokeScript`): a script result that is not ready at once is
  `null`, as on a timeout.
- A loop around `Application.DoEvents()` that waits for something: `await` it, or `await Application.DoEventsAsync()`.
- A platform with its own drag loop (Windows OLE, macOS, Android, iOS): `DoDragDropAsync` runs it, blocking, and
  returns a completed task (those platforms can block).
- The two messages of `PlatformNotSupportedException` are English only for now (not in the 13 translations).

**Verified here**: the unit tests (both modes, headless), and in Chromium with JSPI and with JSPI removed from the page
(`run.js --no-jspi` deletes `WebAssembly.Suspending` and `WebAssembly.promising` before any script runs, which is what
the backend tests; Chromium 153 has no switch that turns JSPI off, `--disable-features=WebAssemblyJSPromiseIntegration`
and `--js-flags=--no-experimental-wasm-jspi` leave it on; `?nojspi` on the Gallery and Northwind pages makes the
backend ignore it). `scenarios/northwind-async.js` runs in both: the page starts, views are switched, a `Timer`
ticks, the order dialog opens from the grid (`ShowDialogAsync`), the page under it takes no input, it closes, a message
box (`MessageBox.ShowAsync`) is answered by the keyboard, the dialog opens again. The Gallery scenarios (input, menus,
the About box, the clipboard, dropped files, Open and Save through the browser's file chooser, the bench with a modal
dialog) run without JSPI too. Run with the interpreter builds of the three samples (`smoke.sh interp`) and with an
AOT build of the Northwind dashboard (both modes; view switches and scroll steps take the same time in both:
5.8 and 5.6 ms per scroll step with AOT). **Not run: Safari, Firefox and mobile browsers** (not installed on the build machine):
the mode they would use is what was run in Chromium, but their own behaviour (events, canvas, fonts, input) is untested.

## The main form is the page

A desktop application has a main window; in a browser the tab is that window. So by default
(`BrowserApplication.MainFormMode = BrowserMainFormMode.Page`) the **main form** of the application is the page: the
`ApplicationContext.MainForm` of the running message loop, i.e. the form given to `Application.Run(form)` or
`Application.RunAsync(form)` (or the `MainForm` of the context given to them), whether or not the application starts
through `BrowserApplication.Run(Func<Form>)`. Nothing has to be set on the form.

![The Gallery's main form (FormBorderStyle.Sizable, normal state) as the page, with a dialog as a window above it](images/wasm-gallery-page-dialog.png)

| | In page mode, for the main form |
|---|---|
| Size and position | Always the viewport of the page, exactly (no maximized margin), following resizes and `devicePixelRatio`. `Size`, `Location`, `Bounds`, `ClientSize`, `DesktopBounds`, `StartPosition` set by code are not applied (they are remembered for when the form is a window again); `MinimumSize` and `MaximumSize` do not apply. `Bounds` reports `0,0,viewport` and `ClientSize` the viewport |
| Frame | None: no caption, borders, caption buttons, resize edges or system menu, whatever `FormBorderStyle`, `ControlBox`, `MinimizeBox`, `MaximizeBox`, `ShowIcon`, `HelpButton` say. The properties keep the values the application set (`FormBorderStyle` still returns `Sizable`); the client area is the whole page |
| `WindowState` | Reports `Maximized`. Setting `Normal` or `Minimized` (also `SystemCommands.MinimizeWindow`/`RestoreWindow`) is ignored: the page is not restored or minimized, no `Resize` is raised |
| `Hide()`, `Visible = false` | Ignored: the form stays shown and keeps taking input, `Visible` stays `true`, no `VisibleChanged`. (A hide asked for while the form was the main form applies once it no longer is: a login form that calls `Hide()` and then hands over to the real main form is hidden.) |
| `WindowChrome` | Ignored, as on Android and iOS (no frame to replace): a custom title bar is ordinary client content and keeps working, but its caption area does not drag the form, a double click does not restore it, the theme caption buttons of `UseAeroCaptionButtons` are not drawn, and `WindowChrome.SetHitTest` areas are plain controls |
| Closing | The user cannot close it: Alt+F4 and the platform's close request do nothing and raise no `FormClosing` (there is no close button or system menu). Code can: `Close()`, `Application.Exit()`, `SystemCommands.CloseWindow(form)` (a close button the application draws itself), with `FormClosing`/`FormClosed` as everywhere |
| Title and icon | `document.title` is the form's `Text` (also while a dialog is active); the tab's icon is the form's `Icon` when the application set one (the default icon of forms leaves the page's own `<link rel="icon">`) |
| Other forms | Forms shown with `Show`, owned forms, dialogs, message boxes, MDI children, menus and tooltips are windows above the page, as before. The page stays below all of them |
| A new main form | When `ApplicationContext.MainForm` is reassigned (a login form, then the main form; a splash screen), the new form becomes the page; the former one is a window again (its frame, the bounds and window state it had as a window) and can be hidden, minimized and closed normally |

**Closing closes the tab.** When the application has ended (the code given to `BrowserApplication.Run`/`RunAsync` has
completed after its message loop ended: the main form was closed by code and `FormClosing` did not cancel, or
`Application.Exit()`), `BrowserApplication.Exited` is raised and, in page mode, the runtime calls `window.close()`.
**A browser lets a script close only a tab that a script opened** (`window.open`, a link with `target="_blank"` from
an application launcher, an installed web app's window). A tab the user opened by typing the address or from a
bookmark is not closed: the call is ignored (the HTML standard also allows it for a tab with a single history entry,
but the Chromium run here did not close such a tab). The runtime therefore looks 200 ms later, and where the tab is
still there:

- with `BrowserApplication.ExitUrl` set, the page goes there (`location.replace`: a sign-in page, a portal);
- otherwise the windows are removed and `BrowserApplication.ExitMessage` ("The application has ended. You can close
  this tab.") is shown in an element `#winforms-nt-ended` (class `wfnt-ended`), in the system's colors, light or dark;
  the page's CSS can restyle it (the built-in style has no specificity).

```csharp
BrowserApplication.ExitUrl = "/signed-out.html";          // optional
BrowserApplication.ExitMessage = "Signed out.";           // optional, used without ExitUrl
BrowserApplication.Exited += (s, e) => SaveSettings();    // optional, both modes
BrowserApplication.RunAsync(async () => await Application.RunAsync(new MainForm()));
```

**The user leaving the page** (closing the tab or the browser, reloading, following a link, the back button): a page
cannot prevent it, it can only make the browser show its own "Leave site?" prompt. In page mode the page's
`beforeunload` event raises `FormClosing` on the main form (`CloseReason.UserClosing`; `MdiFormClosing` on MDI
children first) without closing it; `e.Cancel = true` makes the browser prompt. If the user stays, nothing has
changed; if the user leaves, the page is gone and `FormClosed` is **not** raised (nothing can run then). Limits:
browsers show the prompt only after the user has interacted with the page, never show a text of the application, and
mobile browsers often skip the event entirely. The handler cannot wait there: a blocking `MessageBox.Show("Save the
changes?")` in `FormClosing` throws `PlatformNotSupportedException` during this query, which counts as a cancel (the
browser asks instead of the message box); an asynchronous handler should set `e.Cancel` before its first `await`.

**Window mode (the opt-out).** `BrowserApplication.MainFormMode = BrowserMainFormMode.Window`, before the application
runs, gives the earlier behaviour: the page is a desktop (the `#winforms-nt-desktop` element, which the page styles)
and the main form a window on it with its caption and borders, movable, resizable, maximized with
`WindowState = Maximized`, minimized, hidden and closed by the user like any form; when the application ends the page
is left as it is (no `window.close()`, no end page), and leaving the page raises nothing.
`BrowserApplication.Run(Func<Form> createMainForm, bool fillPage = true)` stays source compatible: `fillPage: false`
selects window mode; `fillPage: true` is the page in page mode, and a maximized window when window mode was set. The
Gallery shows it with `?window`.

![Window mode: the main form as a window on the page-desktop](images/wasm-gallery-window.png)

**How it is built.** Not in `Form` for the browser: the platform says that the main form is its surface
(`IPlatform.MainFormIsSurface`, `true` for the browser backend in page mode), `Application` tracks the main form of
the running loop (`NTSurfaceForm`: set when a loop starts, when `ApplicationContext.MainForm` changes, cleared when
the loop ends), the form then answers "no frame" to everything that asks (`Form.NTFrameStyle`, used by the managed
chrome for metrics, painting and hit tests; `NTActiveWindowChrome` is null, as on Android and iOS) and tells its
platform window that it is the application's surface (`IPlatformWindow.IsApplicationSurface`); `BrowserWindow` keeps
that window on the viewport, below the others, and refuses other bounds as a window manager would. Android and iOS
present their forms full screen themselves and do not use the switch (their forms keep `FormBorderStyle.None` in the
samples); the headless platform has it (`HeadlessPlatform.MainFormIsSurface`) for the unit tests.

**Verified** in Chromium by `scenarios/gallery-page.js`, with JSPI and with JSPI removed: the Gallery's main form
(`FormBorderStyle.Sizable`, normal state, `ClientSize` 960x480) covers a 1280x800 viewport with a 1280x800 client
area and follows a resize to 1000x640; `WindowState`, `Hide()` and `Bounds` set by code change nothing and the form
still takes a click; the title follows `Text`; the About box is a 161x165 window above the page; Alt+F4 closes the
dialog and then does nothing; a drag and a double click at the top do nothing; `Close()` in a tab opened with
`window.open` closes the tab; in a tab with history the end page is shown, `ExitUrl` navigates, `ExitMessage` is its
text; a form icon becomes the tab's icon; leaving raises `FormClosing` and a canceling handler brings the browser's
`beforeunload` prompt, after which the application still runs; `?window` shows the framed window, which moves,
minimizes, hides and closes with Alt+F4, the tab left alone. Not run: other browsers, and what a real user sees of
the leave prompt (headless Chromium reports the dialog; its text is the browser's).

## The page and the device

`Browser` (`System.Windows.Forms`) is the page the application runs in, with the same members as under the remote
backend (docs/REMOTE.md): `Info`, `Url`, `QueryParameters`, `Culture`, `TimeZone`, `EvalAsync(script)` (here
JavaScript is called directly; `[JSImport]` works too), `Download` and `Storage` (the application's part of
`localStorage`, read and written directly). `Device` has the browser's modules (`WebDeviceModules`, shared with the
remote backend): `Launcher`, `Email`, `PhoneDialer`, `Map`, `Sms`, `Sharing`, `Geolocation`, `Vibration`,
`HapticFeedback`, `Preferences` (in `Browser.Storage`) and the file pickers.

## Accessibility

The windows are drawings, so the page puts a transparent element with an ARIA role over each control: screen readers, the
browser's own accessibility tree and test tools find a check box where a check box is drawn. The elements come from the
same `PlatformAccessibilityTree` as the desktop bridges (docs/ARCHITECTURE.md, "Accessibility"); an application names its
controls with `AccessibleName` and `AccessibleDescription` as always.

- **Turning it on.** A page cannot know whether a screen reader runs, and the elements cost time with every change, so
  by default they are made on request: the first element of the page is a button that only assistive technologies find,
  "Turn on accessibility". The browser remembers the choice (`localStorage`). `BrowserApplication.Accessibility = Always`
  (set before the application runs) turns it on from the start, `Never` leaves it out.
- **The cost** while it is on, in the interpreter build in headless Chromium: a mouse move and a key take 12 to 17 ms
  of the page's thread without the elements and 29 to 55 ms with them (the Gallery, the scroll test and the accessibility
  test form). Nothing runs while it is off.
- **Elements.** `PlatformAccessibilityMapping.BuildAria` makes them (roles, names, descriptions, values, states, rows and
  cells, place in a set), `AriaDocument` sends only those that changed, at most once for each snapshot.
- **Focus.** The element of the focused control has the focus of the page, also the selected item of a list, a tree or a
  menu, so a screen reader follows the keyboard. The keys go to the application as before.
- **Text boxes.** The page's hidden text field lies over the focused text box with its text, caret and selection (what a
  phone uses for its selection handles). A password has a password field of its own; its text never gets into the page.
- **Actions.** A click of an assistive technology focuses the control and runs its default action; a focus moves the
  focus of the application. The mouse and the finger go to the drawing as before.
- **Modal dialogs** are ARIA dialogs, and the windows behind them are inert. `RaiseAutomationNotification` and live
  regions are spoken through two live regions of the page.

`tools/browser/scenarios/gallery-accessibility.js` checks it on the Gallery's `?a11ytest` form with what Chromium gives to
assistive technologies. Not yet:

- Nobody has listened to it with NVDA, JAWS, VoiceOver or TalkBack yet.
- Lists and grids with many items have elements only for the items realized in the tree; reading past them needs the
  arrow keys of the control. An element that is scrolled out of view is not scrolled into view by reading it, only by a
  focus or a click.
- The edit of an editable combo box and rich text boxes give their text as a value, without the caret.
- Applications shown through the remote backend (docs/REMOTE.md) have no elements in the page.

## Build, serve, run

Needs the .NET 10 SDK and the `wasm-tools` workload (`dotnet workload install wasm-tools`): the backend links its
wait into `dotnet.native.wasm` (`WasmBuildNative`), so even the interpreter build is a native build.

```bash
tools/browser/publish.sh samples/Gallery.Browser aot /tmp/gallery      # about 9 minutes (AOT)
tools/browser/publish.sh samples/Gallery.Browser interp /tmp/gallery   # about 1 minute (interpreter)
tools/browser/serve.py /tmp/gallery/wwwroot 8090                        # then open http://127.0.0.1:8090/
```

**On Windows, without Python or bash.** Publish with `dotnet publish` and serve the `wwwroot` folder with
[dotnet-serve](https://github.com/natemcmaster/dotnet-serve), a .NET global tool (it runs on the .NET 10 SDK alone):

```powershell
dotnet workload install wasm-tools
dotnet publish samples/NorthwindDashboard.Browser -c Release                             # AOT; add -p:RunAOTCompilation=false for the interpreter
dotnet tool install -g dotnet-serve
dotnet serve -d samples/NorthwindDashboard.Browser/bin/Release/net10.0/publish/wwwroot -p 8080 -b   # then open http://localhost:8080/
```

`-d` is the folder served, `-p` the port and `-b` turns on brotli (`dotnet serve --help` lists the rest; `-a any`
serves other machines of the network, `-o` opens the browser). `tools/browser/serve.ps1 <wwwroot> [-Port 8080]` does
the same (and installs the tool the first time). Before publishing again in the other mode, delete the sample's
`obj/Release` and `bin/Release` folders (what `publish.sh` does, see below).

- `publish.sh` removes the sample's `obj/Release` first: an interpreter publish over the intermediate files of an
  AOT publish (or the reverse) mixes their outputs, and the interpreter then fails at start-up with
  `NIY encountered in method ….cctor`.
- Any static file server works; `serve.py` serves the precompressed `.br`/`.gz` files and the `application/wasm` type.
  No COOP/COEP headers are needed (`--isolate` adds them, for the threads probe).
- Query strings of the samples: Gallery `?bench` (frame times), `?window` (window mode: the main form as a framed
  window on the page-desktop), `?exiturl=url` and `?exitmessage=text` (`BrowserApplication.ExitUrl`/`ExitMessage`),
  `?guard` (FormClosing cancels when the user leaves the page), `?icon` (a form icon, shown as the tab's icon),
  `?theme=name`, `?dark`; F6 closes the main form by code, F7 calls `Application.Exit`, F11 tries to restore,
  minimize, hide and move it;
  AllControls `?tab=n`, `?smoke` (the smoke run), `?tour` (every tab in turn), `?small` (small data sets);
  NorthwindDashboard `?view=Sales` (start on a view), `?theme=dark` (or `light`, or any theme name), `?dialog` (opens
  the order dialog of the last order over the Orders view), `?still` (animations jump to their end: the screenshot set
  of [NORTHWIND-SHOTS.md](NORTHWIND-SHOTS.md), `tools/shots/browser.sh`), `?tour` (every view in turn), `?bench` (view
  switches and scroll steps); Gallery and NorthwindDashboard `?nojspi` (the backend behaves as in a browser without
  JSPI); Gallery `?scrolltest` (nested scrollable controls in a scrolled page: `ScrollTest.cs`) with
  `&dialog=custom|message|task|owned` (a dialog opened over it); F8 in the Northwind page shows a message box
  (`MessageBox.ShowAsync`); OxyPlot `?example=<index>|<Category/Title>|<text of a title>` (the example shown first,
  `none` for none), `?theme=name`, `?dark`, `?window`, `?nojspi`, `?layout` (WFNT-NODES: the page coordinates of the
  visible tree nodes, for `scenarios/oxyplot.js`).
- **Smoke tests:** `tools/browser/smoke.sh [interp|aot] [out] [gallery,allcontrols,northwind,oxyplot]` publishes the
  samples (all four, or the ones named; OxyPlot is skipped with a message when its submodule is not initialized), serves them and drives them in
  headless Chromium with Playwright (`tools/browser/run.js` and `tools/browser/scenarios/*.js`): clicks, typing, a
  menu, a message box, clipboard both ways, a file dropped from the desktop, OpenFileDialog through the file
  chooser, SaveFileDialog through a download, the frame-time bench, HiDPI (deviceScaleFactor 2), the AllControls
  page mode (`scenarios/gallery-page.js`, with JSPI and without it: the frameless main form on the viewport, a
  resize, a dialog above it, Alt+F4, hiding and minimizing by code, closing by code in a tab opened by a script, the
  end page, `ExitUrl`, the leave prompt, window mode), the AllControls
  smoke run (must report 0 failures), the media and web browser pages, and the Northwind dashboard (`scenarios/northwind.js`:
  every view, wheel scrolling, a finger drag and a fling through Chromium's touch emulation, the order dialog, the search
  palette, the dark theme and back, the page resized to the Tablet and Phone profiles; a dark HiDPI page). The Gallery
  and the Northwind dashboard run a second time **without JSPI** (`run.js --no-jspi`; `scenarios/northwind-async.js`
  in both modes), and AllControls, left as written for the desktop, must refuse to start there with the message that
  names `Application.RunAsync`. The Gallery's `?scrolltest` page (`scenarios/gallery-scroll.js`, phone emulation with
  `run.js --device "Pixel 7"` and a desktop viewport, with and without JSPI): finger pans, a fling and the wheel on
  every kind of scrollable control inside a scrolled page, chaining at their ends, per-axis targets, and a custom
  dialog, a message box, a task dialog and an owned form opened, rotated and rotated back. OxyPlot's example browser
  (`scenarios/oxyplot.js`, with JSPI, without it and on a phone): six examples (bar, contour, DateTimeAxis, heat map,
  line, pie) selected in the tree with the wheel or a finger, a click or a tap and the Right key, each plot painted
  with no exception or page error. Needs Node with Playwright
  and its Chromium (`NODE_PATH` = the global modules).

**A packaged application (the project SDK).** The simplest way: the project of a desktop application with the
WinForms-NT project SDK and the RuntimeIdentifier browser-wasm (docs/PACKAGING.md, "Project SDK", "Browser"):

```xml
<Project Sdk="IceTeaGroup.WinForms-NT/1.0.0-preview.2">

  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <RuntimeIdentifier>browser-wasm</RuntimeIdentifier>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>

</Project>
```

`dotnet publish -c Release` (the interpreter; `-p:RunAOTCompilation=true` for AOT; the wasm-tools workload either way)
writes the page to `bin/Release/net10.0/publish/wwwroot`, for any static web server. The package supplies `index.html`,
`main.js` (unless the project has its own in `wwwroot/`), winforms-nt.js, DejaVu Sans, and the entry point: the SDK
generates a `Main` that loads the fonts and runs the application's own `Main` inside the page's loop, so
`ApplicationConfiguration.Initialize(); Application.Run(new Form1());` works unchanged in Chrome and Edge 137 and later
(elsewhere the page names `Application.RunAsync`), and an `async Task Main` with `await Application.RunAsync(new Form1())`
in every browser. `tests/Packaging/BrowserApp` and `BrowserAppAsync` are checked by `tests/Packaging/run.sh`.

Without the SDK: a `Microsoft.NET.Sdk.WebAssembly` project (net10.0) with a `PackageReference` to the
**IceTeaGroup.WinForms-NT** package (docs/PACKAGING.md: for WebAssembly projects it brings the browser backend, links its native wait
and adds winforms-nt.js by itself; the wasm-tools workload is needed), or, inside this repository, project references to
`System.Windows.Forms` and `System.Windows.Forms.Browser` and an import of
`src/System.Windows.Forms.Browser/build/System.Windows.Forms.Browser.targets`. Either way it copies the samples' `main.js`
(installs the JSPI hooks before the runtime starts, registers winforms-nt.js, runs Main) and `index.html`. Main:

```csharp
static async Task Main()
{
    await BrowserApplication.LoadFontsAsync("fonts/DejaVuSans.ttf");   // optional: fonts beyond the built-in ones

    // Every browser (the application uses the asynchronous calls):
    BrowserApplication.RunAsync(async () => await Application.RunAsync(new MainForm()));

    // Or, for an unmodified application, Chrome and Edge 137 and later only:
    // BrowserApplication.Run(() => Application.Run(new MainForm()));
}
```

The Gallery and the Northwind dashboard are written the first way, AllControls the second
([Two modes](#two-modes-blocking-and-asynchronous)). The main form needs no `WindowState` or `FormBorderStyle` for the
page: it is the page ([next section](#the-main-form-is-the-page)).

`samples/Browser.Common.props` has the build settings of the samples: AOT in Release, `WasmEnableSIMD`,
`PublishTrimmed` with `TrimMode=partial` (WinForms and SDM use reflection; only the framework is trimmed), the fonts
and media clips. The targets file also turns JSON reflection back on (the WebAssembly SDK turns it off; WinForms-NT's
web browser DOM bridge uses it), and `Directory.Build.targets` adds `System.Formats.Nrbf` to WebAssembly apps (as for
Android and iOS: the AOT compiler fails on `System.Private.Windows.Core` without it).

## Sizes and timings

Headless Chromium (Playwright's build) on a 4-core Linux cloud VM, served from localhost (no network time), 1280x800
viewport, device scale 1; .NET 10.0.15 runtime packs, WebAssembly SIMD on, one thread.

| | Interpreter | AOT |
|---|---:|---:|
| Gallery download, `_framework` (raw / brotli) | 29.7 MB / 8.4 MB | 73.4 MB / 15.8 MB |
| of which `dotnet.native.wasm` (raw / brotli) | 2.9 MB / 0.9 MB | 46.4 MB / 9.6 MB |
| AllControls download (raw / brotli) | 30.8 MB / 8.8 MB | 77.6 MB / 16.7 MB |
| Publish time (`tools/browser/publish.sh`) | about 1 min | about 8.5 min |
| Gallery: navigation to runtime ready (download, compile, start) | 0.5 s | 1.0 s |
| Gallery: Main to the form shown | 1.0–1.1 s | 0.6 s |
| Gallery: navigation to the form shown | 1.6–1.7 s | 1.6–1.7 s |
| Gallery: full repaint of the maximized form (1278x776: layout, paint, convert, putImageData; median) | 47 ms | 9.9 ms |
| Gallery: repaint of one tile (median) | 1.7 ms | 0.6 ms |
| Gallery: a modal dialog shown, painted and closed by a 50 ms timer (`ShowDialog` through JSPI) | 66 ms | 70 ms |
| AllControls: Main to the form shown | 1.75 s | 0.88 s |
| AllControls smoke run (17 tabs, 132 steps, small data sets) | 22 s | 8.1 s |

- AOT draws about 5 times faster than the interpreter (the SDM sample measured AOT at about 2× native and the
  interpreter at about 20× native on pure drawing) and starts the application faster, but downloads twice as much
  (the compiled code of every method, about 9.6 MB brotli, plus the IL that AOT keeps for metadata and the interpreter
  fallback). From localhost both reach the first frame in about 1.7 s; on a real network the AOT download dominates
  (about 16 MB compressed against 8.4 MB).
- The modal dialog figure is dominated by its 50 ms timer: entering and leaving a suspended loop costs about a
  millisecond.
- A full repaint of a 1280x800 form at 10 ms leaves room for 60 frames per second with AOT; the interpreter is usable
  for forms that repaint small areas.

### The Northwind dashboard

`samples/NorthwindDashboard.Browser`: the same sources, data (`northwind.json`, 0.5 MB, embedded), themes and icons as
the desktop and mobile dashboards, the main form as the page. Same machine and browser as above, 1440x900
viewport; `tools/browser/smoke.sh <mode> <out> northwind` (`MEASURE` and `WFNT-BENCH` lines of its logs).

| | Interpreter | AOT |
|---|---:|---:|
| Download, `_framework` (raw / brotli) | 30.7 MB / 8.6 MB | 75.1 MB / 16.1 MB |
| of which `dotnet.native.wasm` (raw / brotli) | 2.9 MB / 0.9 MB | 47.3 MB / 9.8 MB |
| Publish time | about 1 to 1.5 min | about 8.5 min |
| Navigation to runtime ready | 0.5 s | 1.0–1.2 s |
| Main to the dashboard shown (fonts, data loaded, Overview laid out and painted) | 1.9–2.1 s | 1.2–1.3 s |
| Navigation to the dashboard shown | 2.45–2.65 s | 2.3–2.45 s |
| A view shown the first time (created, bound, laid out; click to shown) | 210–480 ms | 100–195 ms |
| A view shown again (`?bench`, median of the views) | 130 ms | 45 ms |
| Wheel: a notch (100 px) to the frame presented, with the pre-painted margin (median / max) | 11 ms / 80 ms | 5.4 ms / 33 ms |
| Scroll step of 12 px set by code, without the margin (`?bench`, strip painted; median) | 21–24 ms | 6.8 ms |
| Fling: interval between presented frames (median / longest) | 16.7 ms / 49–64 ms | 16.7 ms / 44 ms |
| Order dialog: double click to the modal dialog active | 330–360 ms | 128 ms |

- **Scrolling** keeps 60 frames per second with both runtimes during a fling (one frame per display frame; the longest
  gaps are when the layer paints a band). The pre-painted margin does the work: during the scenario 118 to 122 strips
  were copied from it and 1 to 4 painted (`WFNT-SCROLL composed/missed`), so a step costs the pixel move, the copy and
  the present, not the paint of the charts entering the view (compare the 12 px steps set by code, which paint their
  strip: 21 ms interpreted, 6.8 ms AOT).
- **Startup:** from localhost both runtimes show the dashboard in about 2.4 s: AOT spends 0.5 s more compiling the
  9.8 MB (brotli) module and 0.7 s less in Main. On a network the download decides: 8.6 MB against 16.1 MB brotli.
- **Theme switch** (the top bar's moon button, or the command palette's "Use the dark theme"): the shell colors
  (`Nw.UseTheme`, `Themes/northwind-dark.json`) and the WinForms-NT theme change together; every window repaints.

![The Northwind dashboard in Chromium, compiled to WebAssembly](images/wasm-northwind-overview.png)
![The order dialog, modal through JSPI](images/wasm-northwind-order-dialog.png)
![The dark theme](images/wasm-northwind-dark.png)
![Fulfillment: Kanban board and gauges](images/wasm-northwind-fulfillment.png)
![The Phone profile in a 400 px wide page](images/wasm-northwind-phone.png)

### OxyPlot's example browser

`samples/OxyPlot.Browser` ([README](../samples/OxyPlot.Browser/README.md)): OxyPlot's Windows Forms example browser
(a TreeView of 754 examples in 71 categories and OxyPlot's `PlotView`, which draws with System.Drawing), compiled from
the OxyPlot sources of the git submodule `samples/OxyPlot.Browser/oxyplot` (pinned commit, not part of
`WinFormsNT.slnx`: the repository builds without it) with no change to them: `lib/OxyPlot`, `lib/OxyPlot.WindowsForms`
and `lib/ExampleLibrary` compile the submodule's folders as the assemblies OxyPlot publishes, the sample adds the
form's sources and `BrowserProgram.cs`. Two things a desktop application takes for granted are not in a page:
`Application.ExecutablePath` names no file (the backend now creates a stub there, so the form's
`Icon.ExtractAssociatedIcon(Application.ExecutablePath)` gets the default application icon), and the user settings
(`ApplicationSettingsBase.Save`) have no folder (.NET for WebAssembly returns an empty path for every special folder):
the sample gives the form's settings a provider that keeps them for the page's lifetime. On a page narrower than
700 px the tree goes above the plot. Download (`_framework`, raw / brotli): interpreter 31.4 MB / 9.1 MB, AOT
78.3 MB / 17.0 MB (`dotnet.native.wasm` 49.7 MB / 10.2 MB); from localhost the first plot about 1.5 s after
navigation with either. The titles of the plots (18 pt, bold) are drawn since SDM 4.2 @ `96a4d518`: before it, SDM's
`MeasureString` with `StringFormat.GenericTypographic` returned a height below the line spacing its `LineLimit` check
used, so `DrawString` in a rectangle of the measured (ceilinged) size laid out no line at 14.4 pt (OxyPlot draws text
that way; [sdm-issues/typographic-line-limit.md](sdm-issues/typographic-line-limit.md), fixed in SDM `87424ba1`).
The pictures below were taken before the fix and show the plots without their titles.

![OxyPlot's heat map example in Chromium](images/oxyplot-browser/heatmap.png)

### Fonts

A page has no system fonts for SDM: what is not built into System.Windows.Forms (Selawik, the substitute for Segoe UI,
and Liberation Sans) is downloaded from the page's folder by `BrowserApplication.LoadFontsAsync` in Main, before the
application starts, and registered with `FontRegistry.AddMemoryFont`. SDM registers each file under its legacy family
name (name ID 1) and style (Regular, Bold, Italic, Bold Italic). A variable font registers as a single family at its
default instance (`InterVariable.ttf` becomes "Inter Variable", without its named instances), so the samples use static
files.

| Sample | Fonts served (`wwwroot/fonts`) | License | Size (raw / brotli) |
|---|---|---|---:|
| All browser samples (`samples/Browser.Fonts`, through `samples/Browser.Common.props`) | DejaVu Sans, DejaVu Sans Bold (symbols, Greek, Cyrillic…) | Bitstream Vera license, DejaVu changes public domain (`DejaVu-LICENSE.txt`) | 1.47 MB / 0.59 MB |
| `samples/NorthwindDashboard.Browser` (`fonts/`) | Inter 4.1 Regular, SemiBold, Bold (static TTF from the official release `Inter-4.1.zip`, `extras/ttf`, unmodified) | SIL Open Font License 1.1 (`Inter-LICENSE.txt`, served next to the fonts) | 1.25 MB / 0.48 MB |

- **Inter's names:** `Inter-Regular.ttf` and `Inter-Bold.ttf` are the family "Inter" (Regular and Bold),
  `Inter-SemiBold.ttf` the family "Inter SemiBold" (Regular; its typographic family is "Inter", subfamily "SemiBold").
  These are the names `Nw.Font` looks for, and the ones the installed static Inter has on the desktop: weight 400 is
  "Inter", 600 "Inter SemiBold" (falls back to Bold without it), 700 "Inter" Bold; without "Inter" the dashboard uses
  Segoe UI (Selawik in a page) with Bold for 600 and up. Medium (500, "Inter Medium") and the italics are not served:
  the dashboard asks for 400, 600 and 700 only (`Nw.Font` would use "Inter Medium" for 500 if it were loaded).
- **What uses Inter:** the shell fonts of `Nw` (titles, the sidebar, cards, buttons, KPI captions), the grids
  (`NwGrid`: cells and column headers) and the visual cells of the theme (`"DataGridViewVisualCell.Detail"`/`.Chip`:
  `"Inter, 12px"`). The library's own painted parts (ChartView axes and legends, KpiPanel values, the timeline of
  recent orders) and controls without a font of their own use the UI font (`Control.DefaultFont`: Segoe UI, Selawik in
  a page), as on the desktop.
- **Check:** the page prints `WFNT-FONTS` lines (the resolved family/style/size of the mixin fonts, the page and the
  current view's grid) at startup and after each view change; `scenarios/northwind.js` checks them on the Orders view.
- **Size:** the fonts are not part of `_framework` (the download figures above). `samples/Browser.Common.props` adds
  `*.ttf` to the precompressed patterns (the SDK's defaults have `*.otf` only), so the fonts are served with brotli by
  a server that serves the `.br` files: Inter adds 0.48 MB (1.25 MB raw) to the Northwind page, and DejaVu Sans now
  costs 0.59 MB instead of 1.47 MB on every sample.

## What works

| Area | In the browser |
|---|---|
| Forms, controls, layout, themes | All of AllControls (the smoke run passes); windows11 theme by default, every built-in theme works (`?theme=`) |
| Modal loops | `ShowDialog`, `MessageBox.Show`, `TaskDialog`, `DoEvents`: block through JSPI (Chrome, Edge 137+); `ShowDialogAsync`, `MessageBox.ShowAsync`, `DoEventsAsync`, `RunAsync`: every browser ([Two modes](#two-modes-blocking-and-asynchronous)) |
| The main form | It is the page: the viewport's size, no frame, closed by code only, which closes the tab ([The main form is the page](#the-main-form-is-the-page)); `BrowserMainFormMode.Window` for a window on a page-desktop |
| Several windows | Forms, owned forms, dialogs, menus, tooltips as stacked elements above the page; move, resize, activate, maximize; dialogs open centered and fitted in the viewport and are fitted again on a rotation |
| Keyboard, text, IME | Hidden textarea: keys, text, compositions (candidate window at the caret), mobile keyboards (`inputmode` follows `SetTextEditing`) |
| Clipboard | Copy: `navigator.clipboard.writeText` (and images as PNG) from the key or click that copied; paste: the page's paste event updates the clipboard before Ctrl+V/Shift+Insert reach the controls. Rich formats stay inside the application |
| Drag and drop | Files dropped from the desktop: copied into the in-memory file system, `DragEnter`/`DragDrop` with `FileDrop` paths. Inside the application: the in-process drag loop (`DoDragDrop` with JSPI, `DoDragDropAsync` everywhere) |
| File dialogs | `OpenFileDialog`: the browser's file chooser (files copied into memory, ordinary paths); `SaveFileDialog`: a path in memory, downloaded once written; without a user activation (timers, automation) the managed dialog over the in-memory file system |
| Cursors | CSS cursors, custom cursors as PNG data URLs |
| HiDPI | `devicePixelRatio`, live changes |
| Touch | Pans with flings over the pre-painted scroll margin on every scrollable control, chained to the parents at the end; taps, double taps, long press to drag or for the context menu (one finger; no pinch) |
| Scrolling | Wheel and touchpad through the pre-painted scroll margin (`NTScrollLayer`), as touch, chained to the parents at the end |
| Fonts | Selawik (Segoe UI) and Liberation Sans built in; `BrowserApplication.LoadFontsAsync` for more (the samples load DejaVu Sans: symbols, Greek, Cyrillic…; the Northwind dashboard also Inter). See [Fonts](#fonts) |
| Web views | `WebBrowser` and `WebView2` as iframes (below) |
| Media | `MediaPlayer`/`MediaPlayerView` through hidden `<video>` elements |
| Printing | `PrintDocument`, preview, the Print to PDF and Save as Images virtual printers (the file is downloaded) |
| Links | `Process.Start`/`Help.ShowHelp` URLs open in a new tab (`IPlatform.OpenUri`) |

**Web views.** An iframe inside the window's element, clipped to the control's visible part. The browser's rules
apply: a page of another origin is shown but cannot be scripted (no `ExecuteScriptAsync`, no title, only the load
event; and only if the site allows framing), while documents of the page's origin and `NavigateToString` documents get
the full bridge (`window.__wfntPostMessage`, `__wfntReceiveMessage`, scripts, title). Pages of another origin can
still post `{ wfnt: message }` to the parent. The history is the view's own list. `CaptureAsync` returns nothing.

**Media.** A hidden `<video>` per player; each new frame (`requestVideoFrameCallback`) is drawn into a canvas and its
pixels copied into a `PlatformVideoFrame` (two copies per frame: fine for the small clips of the samples, too slow
for HD video, where an overlaid `<video>` element would be the way). The codecs are the browser's (Chromium builds
without H.264 play WebM). Playing with sound needs a user activation; without one the player plays muted.

## Limits and what is missing

- **Without JSPI** (Safari, Firefox) only applications written with the asynchronous calls run; an unmodified one
  shows why it cannot start. The synchronous contracts listed under [Two modes](#two-modes-blocking-and-asynchronous)
  have no asynchronous form (third-party type editors with only `EditValue`, `IUIService.ShowDialog`...).
- **Download size:** 16 MB compressed with AOT, 8.4 MB with the interpreter; WinForms trims poorly (reflection). Not
  tried: NativeAOT-LLVM (smaller, but experimental and it needs the application trim-clean), `WasmStripILAfterAOT`
  tuning, lazy-loaded assemblies.
- **Touch:** one finger only (pinch to zoom is not handled); a long press is decided when the finger moves or lifts
  (no timer), so a press held without moving shows no feedback until then.
- **Accessibility:** what is not covered is listed under [Accessibility](#accessibility).
- **Printing:** to a printer through the browser (`window.print` of rendered pages) is not done; the PDF printer
  downloads the document, which the user prints.
- **Drag and drop out of the page** (to the desktop or another tab) and drags from other pages other than files.
- **Clipboard reads** without a paste event (an application menu's Paste reads the last clipboard the page saw, not
  the system's: the asynchronous `readText` needs a permission prompt). The edit menu of text boxes and combo boxes
  reads the system's clipboard first (`BrowserClipboard.RefreshThen`: the browser may ask once; refused, it pastes
  what the page saw last).
- **FolderBrowserDialog** returns Cancel (the browser's directory picker is not wired).
- **Closing the tab from code** works only where the browser allows it (a tab opened by a script); elsewhere the
  end page or `ExitUrl` ([The main form is the page](#the-main-form-is-the-page)). **Leaving the page** can only be
  answered with the browser's own prompt; FormClosed is not raised when the user leaves.
- **Minimized forms** (not the main form in page mode, which is never minimized) have no task bar to come back from; **NotifyIcon** is inert; **system sounds** are a beep.
- **Threads:** one thread; `Task.Run` and `BackgroundWorker` run their work on that thread when the loop waits or
  yields (they work, but do not run in parallel); SDM's parallel rendering falls back to one thread by itself.
- **Firefox, Safari, mobile browsers:** not run (only Chromium on the build machine); their mode (no JSPI) was run in
  Chromium with JSPI removed from the page.

## SDM

Nothing in SDM needed changing: the package is packed from SDM's branch `42/wasm` (its `samples/wasm`, the SDM
WebAssembly comparison, and the SVG font alias fix on top of 4.2 @ `873b5d7`) without modifications. What WinForms-NT
reuses from that sample: the WebAssembly SDK project shape (`Microsoft.NET.Sdk.WebAssembly`,
`OverrideHtmlAssetPlaceholders`, the fingerprinted `main.js`), SIMD on, fonts registered with
`FontRegistry.AddMemoryFont`, Playwright for headless runs, and its measurements as the reference for pure drawing
(AOT about 2× native, interpreter about 20×).

## Files

| Path | What |
|---|---|
| `src/System.Windows.Forms.Browser/BrowserPlatform.cs` | `IPlatform`: the loop, events, activation and z-order, screens, frame clock, file pickers, downloads |
| `src/System.Windows.Forms.Browser/BrowserPlatform.Touch.cs` | Touch: pans, flings, taps, long presses (the Android and iOS model) |
| `src/System.Windows.Forms.Browser/BrowserWindow.cs` | `IPlatformWindow`: canvas bounds, present (RGBA conversion), move/resize, cursors, text input |
| `src/System.Windows.Forms.Browser/BrowserApplication.cs` | `Run` and `RunAsync` (enter the loop through `WebAssembly.promising`; without JSPI the page calls `Pump`), `LoadFontsAsync`; `MainFormMode`, `ExitUrl`, `ExitMessage`, `Exited`, the leave query |
| `src/System.Windows.Forms/Form.NT.Surface.cs`, `Application.cs` (`NTSurfaceForm`), `Platform/IPlatform.cs` (`MainFormIsSurface`), `Platform/IPlatformWindow.cs` (`IsApplicationSurface`) | The main form as the platform's surface: no non-client area, the surface's bounds, closed by code only (tests: `tests/System.Windows.Forms.Tests/SurfaceFormTests.cs`, on the headless platform) |
| `src/System.Windows.Forms/Application.NT.Async.cs`, `Form.NT.Async.cs`, `Dialogs/MessageBox.NT.Async.cs` | `CanBlock`, `RunAsync`, `DoEventsAsync`, the asynchronous waits; `ShowDialogAsync`; `MessageBox.ShowAsync` |
| `src/System.Windows.Forms.Browser/BrowserClipboard.cs`, `BrowserDevice.cs`, `BrowserWebView.cs`, `BrowserMedia.cs` | Clipboard, file pickers, iframes, video |
| `src/System.Windows.Forms.Browser/BrowserAccessibility.cs` | The accessibility bridge: ARIA elements over the drawn windows |
| `src/System.Windows.Forms.Browser/wwwroot/winforms-nt.js` | The page side: JSPI hooks, desktop and windows, event queue, text input, clipboard, files, iframes, video |
| `src/System.Windows.Forms.Browser/native/` | `wfnt_wait` (C) and the Emscripten library of the suspending import |
| `src/System.Windows.Forms.Browser/build/System.Windows.Forms.Browser.targets` | Native link, JSON reflection, winforms-nt.js in wwwroot |
| `samples/Gallery.Browser`, `samples/AllControls.Browser`, `samples/NorthwindDashboard.Browser`, `samples/OxyPlot.Browser`, `samples/Browser.Common.props`, `samples/Browser.Fonts` | The samples |
| `tools/browser/` | `publish.sh`, `serve.py`, `serve.ps1` (dotnet-serve, Windows), `run.js` (`--no-jspi`), `smoke.sh`, `scenarios/` (`gallery-page.js`: page mode, closing, leaving; `northwind.js`: the dashboard; `northwind-async.js`: the asynchronous calls in both modes), `threads-probe/` |

![The Gallery's About box: a modal message box while the page stays live](images/wasm-gallery-messagebox.png)
![AllControls' DataGridView page in the browser](images/wasm-allcontrols-datagridview.png)
![A video played by MediaPlayerView from a hidden video element](images/wasm-allcontrols-media.png)
![WebBrowser as an iframe over the form's canvas](images/wasm-allcontrols-webbrowser.png)
