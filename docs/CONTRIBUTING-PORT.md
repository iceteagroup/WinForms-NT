# How to port a control family (brief for contributors and agents)

Read first: `docs/ARCHITECTURE.md`, `docs/PORTING.md`. The upstream sources are in `/home/user/winforms`
(dotnet/winforms at `a3dfb37`), folder `src/System.Windows.Forms/System/Windows/Forms`.

## The rule

No native calls, no window messages, no COM, no HWND/HDC types in `src/System.Windows.Forms`. Everything is
drawn with System.Drawing.Managed (`System.Drawing` types from the IceTeaGroup.SystemDrawing-NT package). The test
`NoNativeCodeTests` must keep passing.

## Environment

```bash
export PATH=/root/.dotnet:$PATH DOTNET_NOLOGO=1 UPSTREAM=/home/user/winforms
tools/errs.sh                        # build the core project, summary in /tmp/errs.txt (use a private copy if several builds run)
dotnet test tests/System.Windows.Forms.Tests
```

## Steps for each upstream file

1. `tools/import.sh System/Windows/Forms/<path>.cs` (copies + removes DispId + replaces Win32 constants).
2. Remove members bound to native windows with `python3 tools/csmembers.py remove <file> <Member>...`
   (`list` shows the members). Typical: `CreateParams`, `WndProc`, `Wm*`, `DefWndProc`, `OnHandleCreated` parts that
   send messages, UIA accessibility objects (`*AccessibleObject` nested classes: drop them and let
   `CreateAccessibilityInstance` return `new ControlAccessibleObject(this)` or remove the override).
3. Reimplement what the native control did, in a `<Type>.NT.cs` partial file:
   - painting: override `OnPaint`/`OnPaintBackground`; the border and scroll bars go in the non-client area:
     override `NTNonClientPadding` + `NTPaintNonClient` (Control) or `NTBorderPadding` + `NTPaintBorder`
     (ScrollableControl subclasses). `NTBorders` draws the standard borders. Call `NTUpdateNonClient()` when the
     non-client area changes (border style, scroll bar visibility).
   - scroll bars: `NTScrollBar` (see `Scrolling/ScrollableControl.NT.cs` for how to host one in the non-client area).
   - keyboard: `NTDialogCode` (what WM_GETDLGCODE answered: arrows, tab, chars), `NTDefaultKeyDown`/`NTDefaultKeyPress`
     (what the native window procedure did when the user's handlers did not handle the key).
   - mouse: the standard `OnMouse*` events are raised by the core; native behaviors go in overrides.
   - text: `TextRenderer` (GDI-compatible layout) and `NTTheme` colors. Resolve every color you paint with through
     `NTTheme.Resolve` (or use `NTThemeBrushes`, `GetCachedSolidBrushScope`, `CreatePenScope`...). Visuals follow
     Windows 10/11 (light) and the .NET dark palette (`NTTheme.IsDark`).
   - popups (dropdowns, tooltips): a top-level `Control` (no parent, `SetTopLevel(true)`) whose
     `NTGetWindowOptions` returns `PlatformWindowKind.Popup`/`Tooltip` (see `docs/ARCHITECTURE.md`).
   - timers: `System.Windows.Forms.Timer` or `NTTimer`.
4. `tools/errs.sh` until 0 errors. `tools/autoimport.sh` imports missing types whose upstream file is native-free.
5. Tests in `tests/System.Windows.Forms.Tests/<Area>Tests.cs` (derive from `HeadlessTest`; use `WindowOf(form)` to
   inject mouse/keyboard; `Snapshot(form, "name")` writes a PNG you can look at).

## Conventions

- Keep the upstream code and public API whenever possible (same members, same behavior, same defaults).
- Keep upstream license headers on copied files; new files: `// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.`
- Public members that only exist for native windows: `[Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]`.
- Mark code that waits for another family with `// NT-TODO(Area): ...`.
- **Shared files** (to keep parallel work mergeable): do not edit `Resources/SR.resx`/`SR.cs` (if you need a new
  string, add it as a constant in your own file); avoid editing core files (`Control*.cs`, `Form*.cs`, `NT/*`,
  `Application.cs`). If you need a core hook, add it in a new partial file `NT/Hooks.<Area>.cs`; if you must change
  an existing core file, keep the change minimal and list it in your report. Do not touch `_Pending/*` unless your
  family replaces those placeholders.
- Commit on your branch with clear messages. Do not push.
