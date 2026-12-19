# Porting notes

Upstream: dotnet/winforms `main` at commit `a3dfb37` (sources are .NET 11; WinForms-NT implements the .NET 10
shipped API: upstream code under `NET11_0_OR_GREATER` is excluded).

## Workflow for a file

1. `tools/import.sh System/Windows/Forms/Path/File.cs` copies it and normalizes it (removes `DispId`, replaces Win32
   constants with their values using `tools/win32consts.py`, removes UIA/metafile printing overrides).
2. `tools/csmembers.py list|remove FILE MEMBER...` removes the members bound to native windows.
3. Reimplement them in a `*.NT.cs` partial (window → `NT*` members of Control, messages → virtual methods).
4. `tools/errs.sh` builds and summarizes the compiler errors; `tools/autoimport.sh` imports the missing types whose
   upstream files are free of native code.
5. Add tests under `tests/` (headless, with screenshots).

## Conventions

- `NT-TODO(Area): ...` marks code waiting for another part of the port (ToolStrip, ToolTip, Dialogs...).
- Members only kept for compatibility are `[Obsolete(NTObsoletions.Message, DiagnosticId = "WFNT0001")]`.
- Colors used for painting go through `NTTheme.Resolve` (or the cached `GetCachedSolidBrushScope`/`GetCachedPenScope`,
  `NTThemeBrushes`, `CreatePenScope`/`CreateBrushScope`, which resolve).
- Replacements for native controls override `NTDialogCode` (WM_GETDLGCODE), `NTDefaultKeyDown/KeyPress`
  (DefWndProc), `NTNonClientPadding`/`NTPaintNonClient` (window borders and scroll bars).

## Fonts

Windows Forms uses Segoe UI 9pt. When Segoe UI is not installed, WinForms-NT uses Selawik (Microsoft, SIL OFL 1.1,
embedded in `Resources/Fonts`), which has the metrics of Segoe UI: `NTFonts` substitutes it for the default font,
the caption font and fonts assigned to controls. The Font-based auto scaling uses the GDI text metric height
(truncated cell height), so designer forms with `AutoScaleDimensions = (7F, 15F)` are not rescaled.

## Requests for System.Drawing.Managed

- A public way to register fonts or family substitutions application-wide (so that `new Font("Segoe UI", 9)` itself
  resolves to Selawik, also in user drawing code).
- Grid-fit text hinting quality: the GridFit modes snap glyph advances to whole pixels (uneven spacing); WinForms-NT
  paints with `TextRenderingHint.AntiAlias`.

- **Glyph drawn at a wrong size: fixed.** The glyph mask cache key did not include the size of the cached outline
  (sizes on a quarter pixel shared masks). Diagnosis in `docs/sdm-issues/glyph-cache.md`; the fix is SDM commit
  `e1128ad`, merged into `42/no-sixlabors`. Regression test: `GlyphMaskCacheTests`.

WinForms-NT bridges these until SDM provides them:

- .NET 8/9 additions: `ImageAttributes.SetRemapTable(ColorAdjustType, ReadOnlySpan<(Color, Color)>)`,
  `ColorMatrix(ReadOnlySpan<float>)`, `Graphics.DrawImage` with a callback, `Graphics.FillRoundedRectangle` /
  `DrawRoundedRectangle`, `GraphicsPath.AddRoundedRectangle` (`NT/NTDrawingCompat.cs`).
- (`Icon`, `IconConverter`, `SystemIcons`, `ImageAnimator`, `BufferedGraphics` and `IDeviceContext` now come from SDM.)
- `Graphics.DrawImage` with a source rectangle treats pixels outside the source rectangle as transparent when
  scaling (edges fade, and with the default `PixelOffsetMode` the last row/column is lost even with
  `NearestNeighbor`); `ImageAttributes.SetWrapMode(TileFlipXY)` is ignored. `ImageList.NativeImageList.Scale` works
  around it by padding the source.
- `Graphics.DrawString` drops a line taller than the layout rectangle when `LineAlignment` is not `Near` (GDI+ draws
  it clipped). `TextRenderer` works around it.
- Consumers must exclude the compile assets of `System.Drawing.Common` (see `Directory.Build.targets`).

## Help

`Help.ShowHelp` opens HTML files and URLs with the desktop's associated application (`Process.Start` with
`UseShellExecute`, the replacement of `ShellExecute`). Compiled HTML Help (`.chm`, `.col`) needs the Windows HTML Help
engine (hhctrl.ocx) and is **not supported**: the request is ignored. `Help.ShowPopup` (and `HelpProvider` help
strings, shown on F1) uses a managed popup window with the look of the HtmlHelp text popup. F1 raises `HelpRequested`
on the focused control (WM_HELP) when no handler processed the key.
