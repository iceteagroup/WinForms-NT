# Binary compatibility: running compiled Windows Forms applications

A Windows Forms application **compiled for Windows** (.NET 6 to .NET 10, `net*-windows`, against Microsoft's
reference assemblies) runs **unmodified** on WinForms-NT through the launcher `winforms-nt`. No recompilation, no
change to the application's files:

```bash
winforms-nt run path/to/App.dll [arguments]      # or App.exe (an apphost: App.dll is next to it), or the folder
winforms-nt run --check path/to/App.dll          # what it references that is missing, without running it
```

This is the **design document**: how the binding works, the experiments behind it, the comparison of the API with
Microsoft's assemblies, what System.Drawing.Managed lacks, and the applications that were run. It started as the
write-up of a spike; the launcher is now a tool of the repository. **Using the tool** (installing it, every option,
the script language, troubleshooting, automation) is in the user guide, **[RUNNER.md](RUNNER.md)**.

The four sample applications of this repository and seven of eight third-party applications built from their
unmodified sources run on Linux, on the X11 backend and headless (results below). .NET Framework applications are
out of scope.

![CustomerDesk, a net8.0-windows binary, on the X11 backend](images/binary-compat/customerdesk-x11-typed.png)

## Building and packaging

`tools/winforms-nt` (the launcher) and `tools/binary-compat` (the compat directory, the facade generator) are outside
`WinFormsNT.slnx`: the facades are generated from the reference assemblies of Microsoft's Windows Desktop framework,
which `tools/binary-compat/fetch-refpacks.sh` downloads first (the `Microsoft.WindowsDesktop.App.Ref` packages,
metadata only, into `artifacts/refpacks`). A build of the solution needs neither.

```bash
tools/binary-compat/fetch-refpacks.sh                      # once
dotnet build tools/winforms-nt -c Release                  # the launcher and its compat directory
dotnet tools/winforms-nt/bin/Release/winforms-nt.dll run path/to/App.dll
tools/pack-runner.sh --zip                                 # the tool package IceTeaGroup.WinForms-NT.Runner and the zip
```

| Project | Output |
|---|---|
| `tools/winforms-nt` | `winforms-nt.dll`; `Program.cs` (command line, entry point), `CompatLoadContext.cs`, `MissingLog.cs` (`--log-missing`), `Check.cs` (`--check`). Packed as the .NET tool **IceTeaGroup.WinForms-NT.Runner**, command `winforms-nt` ([PACKAGING.md](PACKAGING.md#the-runner-iceteagroupwinforms-ntrunner)) |
| `tools/binary-compat/Compat` | the compat directory (copied to `compat/` next to the launcher) and `WinFormsNT.Compat.dll`, the host services |
| `tools/binary-compat/CompatTool` | `compat-tool`: `facades`, `apidiff`, `appcheck`, `refs`, `types`, `api`. Its metadata reader (`Metadata.cs`), reference check (`AppCheck` in `ApiDiff.cs`) and file inspection (`AppInspection.cs`: target framework, single-file bundles, P/Invokes, COM imports) are compiled into the launcher too, for `--check` and for the messages about files that cannot be run |
| `tools/binary-compat/Microsoft.VisualBasic.Forms`, `Accessibility` | our assemblies of those names |

## Diagnostics

`--log-missing` hooks the first-chance exceptions: every `MissingMethodException`, `MissingFieldException`,
`TypeLoadException`, `EntryPointNotFoundException`, `DllNotFoundException`, assembly that is not found,
`PlatformNotSupportedException` and `NotImplementedException` is written once, also when the application catches it,
with the methods of the application or of WinForms-NT that needed it (a missing native library once for each
function that is reached), and grouped in a summary at exit:

```
winforms-nt: dll-not-found: Unable to load shared library 'user32.dll' or one of its dependencies. [in AntdUI.Win32+User32.DisableProcessWindowsGhosting < AntdUI.Window.OnHandleCreated]
winforms-nt: 0 binding failures (missing or incompatible types and members), 1 not supported here (platform, native libraries)
```

The same question is asked without running anything by `winforms-nt run --check` (and by `compat-tool appcheck`, the
part of it that the tests of the repository started with): the type and member references of the application's
assemblies are checked against the compat directory, by exact signature; `--check` adds the referenced assemblies
that exist nowhere (WPF), every P/Invoke by library and function, `WndProc` and `CreateParams` overrides, COM imports
and mixed-mode assemblies ([RUNNER.md](RUNNER.md#checking-an-application-without-running-it)).

```bash
dotnet tools/binary-compat/CompatTool/bin/Release/net10.0/compat-tool.dll appcheck \
    --impl tools/winforms-nt/bin/Release/compat path/to/application/folder
# AntdUI: 180 types and 738 members of the Windows Desktop assemblies referenced; 11 types and 0 members missing
#   type    [System.Windows.Forms.Design] System.ComponentModel.Design.ComponentDesigner
#   ...
#   type    [System.Windows.Forms.Design] System.Windows.Forms.Design.ControlDesigner
```

An exception that leaves the application's `Main` is caught by the launcher, printed with a hint about what it
usually means here, and becomes exit code 7 (the spike let it end the process through the runtime). The exit codes
of the launcher are listed in [RUNNER.md](RUNNER.md#exit-codes).

## How it works

| Part | Where | What it does |
|---|---|---|
| Launcher | `tools/winforms-nt` | Loads the application into its own `AssemblyLoadContext` and invokes its entry point. References nothing of WinForms-NT. Before loading, it reads the file's metadata (`AppInspection.Identify`) to refuse what cannot run with a message: a .NET Framework assembly (its `TargetFrameworkAttribute`, or a reference to `mscorlib` alone), a single-file bundle (the bundle marker of the apphost with a header offset), a native executable without its `App.dll`, a library, a mixed-mode assembly, an application for a newer .NET than the runtime |
| Compat directory | `tools/binary-compat/Compat` (output copied to `compat/` next to the launcher) | WinForms-NT (`System.Windows.Forms.dll`, the same assembly the NuGet package ships, and its backends), `System.Drawing.Managed.dll`, the facades, our `Microsoft.VisualBasic.Forms.dll` and `Accessibility.dll`, the cross-platform packages of the Windows Desktop framework, and `WinFormsNT.Compat.dll` (the host services: fonts, theme, screenshot, script) |
| Facades | generated by `tools/binary-compat/CompatTool` (`facades`) | Assemblies that only forward types: `System.Drawing.Common`, `System.Drawing`, `System.Windows.Forms.Primitives`, `System.Private.Windows.Core`, `System.Private.Windows.GdiPlus`, `System.Design`, `System.Windows.Forms.Design`, `System.Windows.Forms.Design.Editors`, `System.Drawing.Design`, `Microsoft.VisualBasic` |
| API diff | `tools/binary-compat/CompatTool` (`apidiff`, `appcheck`), `tools/binary-compat/apidiff.sh` | What of Microsoft's public API the compat directory does not provide, by exact signature: [api-diff-net8.0](binary-compat/api-diff-net8.0.md), [net9.0](binary-compat/api-diff-net9.0.md), [net10.0](binary-compat/api-diff-net10.0.md) |

### Assembly identity: the experiments

A compiled application references `System.Windows.Forms, Version=8.0.0.0, PublicKeyToken=b77a5c561934e089`,
`System.Drawing.Common, Version=8.0.0.0, PublicKeyToken=cc7b13ffcd2ddd51`, `System.Windows.Forms.Primitives`... How
CoreCLR (.NET 10) binds such a reference to WinForms-NT's assemblies was established with the binary of a small
`net8.0-windows` application (a form, a button, a `Bitmap`, a `Font`), unchanged in every run:

| # | Binder | System.Windows.Forms | Facades | Result |
|---|---|---|---|---|
| 1 | default (the assemblies next to the application, a runtimeconfig without Microsoft.WindowsDesktop.App) | 1.0.0.0, unsigned | 10.0.0.0, unsigned | **fails**: `FileNotFoundException: System.Windows.Forms, Version=8.0.0.0` (the version found is lower than the one referenced) |
| 2 | default | 10.0.0.0, unsigned | 10.0.0.0, unsigned | **runs** |
| 3 | default | 10.0.0.0, public-signed with the ECMA key (token b77a5c561934e089) | 10.0.0.0, unsigned | runs |
| 4 | default | 10.0.0.0, public-signed | public-signed with the keys of the reference assemblies | runs |
| 5 | default | 1.0.0.0, unsigned | public-signed | fails as 1 |
| 6 | custom `AssemblyLoadContext` (the launcher) | 1.0.0.0, unsigned | 10.0.0.0, unsigned | **runs** |

What follows:

- **The public key token of a reference is not compared.** Neither the default binder nor a load context rejects an
  unsigned `System.Windows.Forms` for a reference that names Microsoft's token (runs 2 and 6). **Public signing buys
  nothing** for binding. (`csc` does public-sign with the 16-byte ECMA public key, and the facade generator can stamp
  the public keys it reads from the reference assemblies: `-p:CompatPublicSign=true`, off.) WinForms-NT's own assemblies
  are public-signed with that ECMA key all the same (Directory.Build.props), for another reason: System.Drawing.Managed
  gives its internals to them, and InternalsVisibleTo needs the friend's public key.
- **The assembly version is compared by the default binder only**: the assembly found must not be older than the
  reference (runs 1 and 5). A load context that returns an assembly from `Load` is not checked: only the simple name
  must match (run 6).
- So there are two mechanisms that need no change to the application's files:
  1. *the launcher*, with its own `AssemblyLoadContext` (chosen): works with the WinForms-NT assembly as it is built
     today (version 1.0.0.0), for applications of any .NET version, and gives the launcher a place for everything
     else an application expects from its process (below);
  2. *app-local binding with the default binder*: `dotnet exec --runtimeconfig <generated> --depsfile <generated> App.dll`
     with the compat directory as a probing path. It needs WinForms-NT's assemblies to carry a version at least as
     high as the application's references (10.0.0.0 or more), a change to the main build, and gives no hook for
     the entry assembly, the base directory or the command line. Not done; run 2 shows that it binds.

The main build is untouched: no signing, no version change, `InternalsVisibleTo` as before (one entry was added, for
`WinFormsNT.Compat`). The compat set is a separate build output (`tools/binary-compat/Compat`), outside
`WinFormsNT.slnx`.

### The load context

`CompatLoadContext` (`tools/winforms-nt/CompatLoadContext.cs`) resolves by simple name, in this order:

1. **the compat directory**: WinForms-NT, SDM, the facades, the packages. Where a package has a build for the
   platform (`runtimes/<rid>/lib/<tfm>`), that one is taken. Satellite assemblies from `<culture>/`;
2. **the launcher's runtime** (the trusted platform assemblies of Microsoft.NETCore.App), also when a self-contained
   application carries its own copy of the runtime;
3. **the application**: its `deps.json` through `AssemblyDependencyResolver` (NuGet dependencies, RID-specific and
   native assets), then its folder.

The application's `Microsoft.WindowsDesktop.App` framework reference is not loaded: the compat directory is what
replaces it. Code of the runtime that resolves types by name on behalf of the application (resources,
`TypeDescriptor`, the Visual Basic runtime) finds the application's assemblies: the launcher enters the context's
contextual reflection scope, and the default context's `Resolving` event falls back to the application's context.

The application sees itself as the process:

| What | How |
|---|---|
| `Assembly.GetEntryAssembly()` | `Assembly.SetEntryAssembly`: product name and version, the settings path, `App.dll.config` |
| `AppContext.BaseDirectory`, `Application.StartupPath` | the application's folder (`APP_CONTEXT_BASE_DIRECTORY`, set before the first read) |
| `Application.ExecutablePath` | `App.exe` when it exists, else `App.dll` (the AppContext data `System.Windows.Forms.ExecutablePath`, new in WinForms-NT) |
| `Environment.GetCommandLineArgs()`, `My.Application.CommandLineArgs` | the application's own command line (the runtime keeps it in a private field of `Environment`, set by reflection) |
| `App.runtimeconfig.json` | every `configProperties` entry becomes an `AppContext` switch or data (`System.Windows.Forms.*` switches, BinaryFormatter and clipboard switches...). Runtime knobs read at startup (server GC, tiered compilation, invariant globalization) cannot be applied to a running runtime |
| `[STAThread]` | on Windows the entry point runs on an STA thread; irrelevant elsewhere |
| Exit code | the entry point's return value, or `Environment.ExitCode` |

**High DPI mode, visual styles and the default font are not in `runtimeconfig.json`.** The `ApplicationHighDpiMode`,
`ApplicationVisualStyles` and `ApplicationDefaultFont` project properties are compiled into the application: the C#
source generator writes them into `ApplicationConfiguration.Initialize()` as calls to `Application.SetHighDpiMode`,
`EnableVisualStyles`, `SetCompatibleTextRenderingDefault` and `SetDefaultFont`; Visual Basic passes them through the
`ApplyApplicationDefaults` event of `WindowsFormsApplicationBase`. They reach WinForms-NT's `Application` like any
other call.

### System.Drawing

`[System.Drawing.Common]System.Drawing.Bitmap` in an application must be SDM's `Bitmap`. The compat directory has a
generated **`System.Drawing.Common.dll` that only forwards types**: 140 to `System.Drawing.Managed` and 10 to
`System.Drawing.Primitives` (Color, Point, Rectangle...: the same types an application built against .NET 6 finds
there). Microsoft's `System.Drawing.Common.dll`, `System.Private.Windows.Core.dll` and
`System.Private.Windows.GdiPlus.dll` (GDI+, Windows only), which the packages bring along, are removed from the
compat directory; their names belong to the facades. SDM's own reference to `System.Drawing.Common` (its conversion
operators) binds to the facade and so back to SDM itself; it was not a problem in any run.

`System.Drawing.dll`, the .NET Framework name that `.resx` files use
(`System.Drawing.Bitmap, System.Drawing, Version=4.0.0.0, PublicKeyToken=b03f5f7f11d50a3a`), is a facade too, so
resources typed that way deserialize to SDM's types: CustomerDesk reads the form icon and the tool strip images of
its `.resx` through `IconConverter` and `ImageConverter`, a bitmap and an icon through file references, and
`Size`, `Color` and `Font` settings through their type converters. The `ImageStream` of its `ImageList` is what the
designer writes: a BinaryFormatter stream of a `System.Windows.Forms.ImageListStreamer`. On .NET 9 and later
System.Resources.Extensions reads such a stream without BinaryFormatter and creates the streamer through its
serialization constructor, and WinForms-NT's `ImageListStreamer` reads the image list format of Windows inside it.

**Fonts.** `new FontFamily("Segoe UI")` throws where the family is missing, and the generated
`ApplicationConfiguration.Initialize()` does exactly that for `ApplicationDefaultFont`. On Windows it never fails.
The compat host (`tools/binary-compat/Compat/WindowsFonts.cs`) registers Selawik (bundled with WinForms-NT, the
metrics of Segoe UI) with SDM's `FontRegistry` and aliases the families every Windows has to what the system has:
Segoe UI to Selawik; Arial, Microsoft Sans Serif to Liberation Sans; Times New Roman to Liberation Serif; Courier New
to Liberation Mono; Calibri to Carlito; Cambria to Caladea; Tahoma, Verdana and Consolas to DejaVu. Only missing
families are aliased. `Font.Name` then reports the substitute.

### The other assembly names

| Assembly | In the compat directory | Notes |
|---|---|---|
| `System.Windows.Forms.Primitives` | facade: 15 types to System.Windows.Forms | complete |
| `System.Private.Windows.Core`, `System.Private.Windows.GdiPlus` | facades, empty | no public type in the reference assemblies (one static extension class, `IIconExtensions`, in .NET 10) |
| `Accessibility` | our own assembly (`tools/binary-compat/Accessibility`): `IAccessible`, `IAccessibleHandler`, `IAccIdentity`, `IAccPropServer`, `IAccPropServices`... | declarations; `AccessibleObject` does not implement `IAccessible` (WinForms-NT's accessibility goes to AT-SPI2, NSAccessibility and UI Automation through the backends) |
| `Microsoft.VisualBasic.Forms` | our own assembly (`tools/binary-compat/Microsoft.VisualBasic.Forms`), written against WinForms-NT | all 41 public types and 360 members. See below |
| `Microsoft.VisualBasic` | facade: 74 types to Microsoft.VisualBasic.Core (the runtime's), 39 to Microsoft.VisualBasic.Forms | complete |
| `System.Design`, `System.Windows.Forms.Design`, `System.Windows.Forms.Design.Editors`, `System.Drawing.Design` | facades for the types WinForms-NT has (`UITypeEditor`, `IWindowsFormsEditorService`, `CollectionEditor`, `ToolStripItemDesignerAvailability`...) | **124 design-time types are missing** (`ComponentDesigner`, `ControlDesigner`, `DesignerActionList`, `ToolboxItem`, the CodeDom serializers...): Microsoft's designer infrastructure. An application does not use them at run time, but a control library that declares its designer with `typeof` (not with a string) names them in its metadata |
| `System.Configuration.ConfigurationManager`, `System.Resources.Extensions`, `Microsoft.Win32.SystemEvents`, `System.CodeDom`, `System.Security.Permissions`, `System.Windows.Extensions`, `System.Formats.Nrbf`, `System.Diagnostics.EventLog`, `System.Diagnostics.PerformanceCounter`, `System.DirectoryServices`, `System.IO.Packaging`, `System.Security.Cryptography.Pkcs/ProtectedData/Xml`, `System.Threading.AccessControl`, `Microsoft.Win32.Registry.AccessControl` | Microsoft's own cross-platform NuGet packages, version 10.0.15 (the servicing release: 10.0.0 of System.Security.Cryptography.Xml has known vulnerabilities; `System.Threading.AccessControl` is part of the .NET 10 runtime itself, and Microsoft.Win32.SystemEvents is the 10.0.0 that WinForms-NT references) | what is Windows-only in them throws `PlatformNotSupportedException`, as in any .NET application on Linux |
| PresentationCore, PresentationFramework, WindowsBase, System.Xaml, UIAutomation*, WindowsFormsIntegration... | not provided | WPF |

**Microsoft.VisualBasic.Forms.** The Visual Basic application framework: `WindowsFormsApplicationBase` (`Run`, the
`Startup`, `StartupNextInstance`, `Shutdown`, `UnhandledException`, `ApplyApplicationDefaults` and
`NetworkAvailabilityChanged` events, the splash screen, the shutdown style, single instance through a named pipe),
`My.Computer` (`Audio`, `Clipboard`, `Clock`, `FileSystem`, `Info`, `Keyboard`, `Mouse`, `Network`, `Registry`,
`Screen`), `My.User`, `My.Application.Info` and `.Log` (`FileLogTraceListener`), and `MsgBox`/`InputBox`:
Microsoft.VisualBasic.Core implements those by invoking `Microsoft.VisualBasic._Interaction` of
Microsoft.VisualBasic.Forms through reflection, and finds ours. Simplified: the splash screen is shown on the
application's thread (not on its own); `Network.DownloadFile`/`UploadFile` use HttpClient without the progress dialog;
`Audio` plays nothing where System.Media does not (it is Windows-only); `AppActivate` throws.

### The compat host and scripts

`WinFormsNT.Compat.dll` is loaded into the application's context by the launcher (it uses WinForms-NT; the launcher
does not). It registers the fonts, applies `--theme` and `--scale`, and runs `--shot` and `--script` once the first
form is visible. A script is one command per line, run on the UI thread a timer tick apart, also inside the modal loop
of a dialog that a previous command opened:

| Command | |
|---|---|
| `click <target>`, `doubleclick <target>` | a control or tool strip item by `Name`, then by text (without `&`); `type:TreeView` is the first control of that type. Headless: a real press and release in the middle of the control through the platform window. Tool strip items: `PerformClick` |
| `menu File > Open` | opens the drop-downs and clicks the last item |
| `type <text>`, `key Control+S` | key events to the active window (headless) |
| `set <target> <text>`, `select <target> <index or text>` | `Text`; the selection of a TabControl, ListBox, ComboBox, ListView, DataGridView, or a TreeView path (`2/0/1`) |
| `expect <target> <Property.Path> <value>`, `expect-text <target> <substring>` | `expect customerGrid Rows.0.Cells.1.Value Alfreds` |
| `expect-title <substring>`, `expect-form <name or title>`, `expect-no-form <...>` | the open forms, dialogs included |
| `wait-for <target> <Property.Path> <value>` | repeats until the property has the value, at most 15 seconds: the script's side of input that comes from outside (xdotool on X11) |
| `shot <png>`, `wait <ms>`, `close [form]`, `print <target> <Property>`, `exit` | `shot`: headless, the surfaces of all windows composed (menus and dialogs too); on a display, the screen read back by the backend |

A failed step prints `script: FAILED at step N (...)` and makes the exit code 3. The language is specified for
users in [RUNNER.md](RUNNER.md#scripts).

## The API diff

`tools/binary-compat/apidiff.sh` compares every public and protected type, method (constructors, accessors and
operators included) and field of Microsoft's reference assemblies with what the compat directory provides, the way
the runtime binds: types by full name wherever a facade forwards them, members by name and exact signature (return
type, parameters, custom modifiers, static), looked up through the base types; plus the kind of each type, base
types, interfaces, sealed/abstract, virtual, accessibility and the values of constants. The full lists are in
`docs/binary-compat/api-diff-<tfm>.md`; `docs/binary-compat/facades.txt` lists what each facade forwards and what it
could not.

| Assembly | net8.0 | net9.0 | net10.0 |
|---|---|---|---|
| **System.Windows.Forms** | 1031 types, 12,428 members: **all present, exact signatures** | 1033 types, 12,471 members: all | 1079 types, 13,343 members: all |
| System.Windows.Forms.Primitives | 15 types, 105 members: all | all | all |
| **System.Drawing.Common** | 158 types, 1923 members: **all present, exact signatures** (100 %) | 183 types, 2063 members: all | 183 types, 2064 members: all |
| Microsoft.VisualBasic.Forms | 41 types, 353 members: all | 357: all | 360: all |
| Accessibility | 10 types, 59 members: all | all | all |
| System.Windows.Forms.Design (and the names forwarding to it) | 137 types, **119 missing**; 1123 members, 1080 in missing types, 14 missing | 142 types, 124 missing | 142 types, 124 missing |
| The packages (ConfigurationManager, CodeDom, Resources.Extensions...) | all | all | all |

Other differences in System.Windows.Forms (all three target frameworks): `AccessibleObject` does not implement
`System.Reflection.IReflect` and `Accessibility.IAccessible`, `DataObject` does not implement
`System.Runtime.InteropServices.ComTypes.IDataObject`, `PropertyGrid` does not implement `IComPropertyBrowser`. No
member is less accessible or lost its `virtual`, and no constant has another value.

That WinForms-NT's System.Windows.Forms matches Microsoft's 13,343 members signature for signature is the result of
the port tracking the public API (`tools/api`); this report confirms it at the level a compiled binary needs.

### What System.Drawing.Managed lacks

SDM is not changed here (another team owns it). The numbers above are for SDM 4.2 @ `96a4d518` (the branch package
`Managed.System.Drawing` 4.2.0-preview.20261122.96a4d51, packages/README.md): **nothing of System.Drawing.Common's
public API is missing any more**, on .NET 8, 9 and 10 (every type, member, interface and constant, exact signatures).
How it got there:

- SDM 4.2 @ `a54ad8ac` added the **handle-based members**: `Graphics.FromHwnd`/`FromHwndInternal`/`FromHdc` (2)/
  `FromHdcInternal`/`GetHalftonePalette`, `Bitmap.GetHbitmap` (2)/`FromResource`, `Image.FromHbitmap` (2),
  `Font.FromHfont`/`ToHfont`/`FromHdc`/`FromLogFont` (4)/`ToLogFont` (4), the `System.Drawing.Interop.LOGFONT` struct,
  `Region.FromHrgn`/`GetHrgn`/`ReleaseHrgn`, `Brush.SetNativeBrush`, and `protected virtual void Dispose(bool)` on
  `Brush`, `Image` and `SolidBrush` (with `SystemDrawing-NT` 4.2.0-preview.1: 43 members missing and 5 with another
  signature on .NET 9 and 10, 37 and 3 on .NET 8, 93.8 % and 96.6 % bind; then 17 and 2, 11 and 0: 95.9 % and 98.8 %).
  Outside Windows, `FromHwnd` gives a `Graphics` that measures, the HBITMAP, HFONT and HRGN handles are SDM's own
  (resolved again by SDM), and `FromHdc`, `Font.FromHdc` and `Bitmap.FromResource` throw
  `PlatformNotSupportedException` ([RUNNER.md](RUNNER.md#handle-based-systemdrawing-members)).
- SDM 4.2 @ `96a4d518` (`fb891126`, `cdfc269f`, `6c7d72e0`) added the rest: `ToolboxBitmapAttribute.GetImage` (5
  overloads), `GetImageFromResource` and `Default` (System.Drawing.Common's resource lookup; no default image);
  `FontFamily.GetFamilies(Graphics)`; `ImageFormat.Heif` (no codec); `Graphics.AddMetafileComment`; `CachedBitmap`
  and `Graphics.DrawCachedBitmap`; `ColorPalette(params Color[])`, `ColorPalette(PaletteType)` and
  `CreateOptimalPalette`; `Bitmap.ConvertFormat` (2); `IDisposable` on `FontConverter.FontNameConverter`; the types
  `BitmapSuffixInSameAssemblyAttribute`, `BitmapSuffixInSatelliteAssemblyAttribute`, `StringUnit`,
  `Design.CategoryNameCollection`, `Imaging.ColorMode`, `PaletteFlags`, `DitherType`, `PaletteType`; the eight
  `RotateFlipType` aliases; on .NET 9 and later the 23 types of `System.Drawing.Imaging.Effects` with
  `Bitmap.ApplyEffect` and `Graphics.DrawImage(Image, Effect...)`; and the fixed buffer of `LOGFONT` named
  `_lfFaceName` as in System.Drawing.Common. Before: 33 types missing on .NET 9 and 10 (8 on .NET 8), 17 members
  missing and 2 with another signature (11 and 0). SDM marks the GDI+ parity of the palette order, the dithering and
  the optimal palette as unverified.
- The fixed buffer type `LOGFONT+<_lfFaceName>e__FixedBuffer` was still reported missing after the rename: the API
  diff cut type names at the first `<` (meant for generic arguments). Fixed in `tools/binary-compat/CompatTool`
  (`TypeModel.DefinitionName`: a `<` that starts a name is part of it); no other count changed.

Remaining in the reports: on .NET 10, `System.Drawing.IIconExtensions` of System.Private.Windows.GdiPlus (an
extension class with no public members; applications do not reference that assembly).

Seen while running, not an API gap: `StringTrimming.EllipsisWord` in a rectangle a line and a half high draws the
second, half visible line (ending with the ellipsis) instead of ending the first one with it (PaintLab's text page).
SDM tried "whole lines only" for the ellipsis trimmings (`6c7d72e0`) and reverted it in `87424ba1`: its GDI+ goldens
(`text/trimming-ellipsis-*`, a rectangle 1.96 lines high) lay out the partly visible second line with the ellipsis,
and SDM applies the same rule as for the other trimmings (a line more than a quarter inside is laid out). Measured
with SDM 4.2 @ `96a4d518`, Segoe UI 10 pt (Liberation Sans here, 15.33 px line) in 250 x 23: 2 lines, 81 of 188
characters, measured 247.17 wide (244.13 with `StringTrimming.Word`: the ellipsis is on the second line), ink below
the first line; the same as with `a54ad8ac`. In 250 x 84 (PaintLab's box, 5.48 lines) the paragraph fits in 5 lines.
What GDI+ draws at exactly 1.5 lines was not checked on Windows.

## Results

Linux x64, .NET 10.0.15 runtime, `tests/binary-compat/run.sh --x11`. Run again with SDM 4.2 @ `96a4d518` (all of
System.Drawing.Common; WinApiProbe's missing member is now `CollectionEditor.CreateCollectionItemType`): the step counts
of the table below, `--x11 --tool` all passed, OxyPlot's example browser rebuilt and run (15 script steps, 0 missing;
the plot titles are drawn again, docs/sdm-issues/typographic-line-limit.md). Before that with SDM 4.2 @ `a54ad8ac` (the
handle members): the step counts of the table below, `--x11 --tool` all passed, OxyPlot's example browser
rebuilt and run (15 script steps, 0 missing); AntdUI checked statically only. Before that, run again on `main` after the merge (the browser
backend and the asynchronous dialogs of `ShowDialog`/`MessageBox` under the launcher for the first time): the same
step counts, nothing had to be fixed; the third-party applications except AntdUI's demo (not rebuilt: its result is
the spike's) gave the same results. "Static" is `winforms-nt run --check` (references
into the Windows Desktop assemblies that the compat directory lacks); "missing at run time" is the first-chance log.

### The sample applications (tests/binary-compat/apps)

Compiled as ordinary Windows Forms projects (`UseWindowsForms`, `EnableWindowsTargeting`; they reference nothing of
WinForms-NT).

| Application | What it is | Static | Run (headless, scripted) |
|---|---|---|---|
| **CustomerDesk** (C#, net8.0-windows, win-x64 with its `CustomerDesk.exe` apphost) | A designer-style form (`InitializeComponent`): MenuStrip, ToolStrip, StatusStrip, SplitContainer, TreeView, TabControl, a DataGridView bound through a BindingSource to `BindingList<Customer>` (text, check box and combo box columns), simple bindings (TextBox, ComboBox, DateTimePicker, NumericUpDown, CheckBox), ErrorProvider, ToolTip, Timer; `.resx` with images, the form icon and the binary `ImageStream` of an ImageList, `Properties.Resources` with file references, `Properties.Settings` (user and application scope, `Size`, `Color`, `Font`), `App.config`; Open/Save/Color/Font dialogs, a modal About form, a PropertyGrid over the settings | 125 types, 265 members: 0 missing | 55 steps pass, 0 missing at run time |
| **VbNotes** (Visual Basic, net9.0-windows) | The application framework: `My.Application` (single instance, splash screen, `ApplyApplicationDefaults`, `Startup`, `Shutdown`), `My.Computer`, `My.User`, `My.Settings`, `MsgBox`, `InputBox`, `Handles` clauses | 59 types, 131 members: 0 missing | 28 steps pass, 0 missing |
| **MdiPad** (C#, net10.0-windows) | An MDI editor: children, the merged menu of the active child, the Window list, tile/cascade, a modeless Find tool window, PrintDocument with PrintPreviewDialog, the save prompt on close, drag and drop of files; returns its exit code from `Main` | 63 types, 136 members: 0 missing | 45 steps pass, 0 missing; exit code as returned |
| **PaintLab** (C#, net8.0-windows) | GDI+: paths, linear/path gradient, hatch and texture brushes, dashed pens with caps and an `AdjustableArrowCap`, transforms, regions and clipping, alpha; `DrawString` with `StringFormat`, `MeasureCharacterRanges`, tab stops, text paths, rotated and vertical text, `TextRenderer`; `LockBits`, `ColorMatrix`, `RotateFlip`, interpolation modes, a PNG round trip; owner-drawn ListBox and ComboBox, a button with a `Region`; `PrintPreviewControl` | 86 types, 219 members: 0 missing | 22 steps pass, 0 missing |
| CustomerDesk on **X11** (Xvfb, no window manager) | The same binary on the X11 backend, driven from outside with xdotool: Ctrl+N, typed text, a pointer click | | 16 steps pass |
| CustomerDesk, **self-contained** (`--self-contained`, win-x64: 245 files, Microsoft's runtime and Windows Forms among them) | The same application with its own copy of the runtime, which is not used | 0 missing | 55 steps pass, 0 missing (`run.sh --published`) |
| **WinApiProbe** (C#, net8.0-windows, `UseWPF` too) | What WinForms-NT cannot serve, each probe caught by the application: P/Invokes into user32, gdi32, kernel32, dwmapi, uxtheme (shell32 declared, not called), a protected member of the design-time `CollectionEditor` called by a subclass (`CreateCollectionItemType`, missing in WinForms-NT; the probe was `ToolboxBitmapAttribute.GetImage` until SDM had it), a `[Designer(typeof(ControlDesigner))]` attribute read through `TypeDescriptor`, a `[ComImport]` class, a WPF type, a font family that is not installed; overridden `WndProc` and `CreateParams`; a German satellite assembly. `Graphics.FromHwnd` of the form's handle, which SDM now has, gives a measuring `Graphics` (96 dpi) | 1 type, 1 member and 1 assembly (PresentationFramework) missing; 8 functions of 6 Windows libraries; exit code 4 | runs: 13 probes, 11 fail as expected (`DllNotFoundException` 6, `MissingMethodException`, `TypeLoadException`, `PlatformNotSupportedException` "COM is not supported", `FileNotFoundException`, `ArgumentException`); 3 binding failures and 7 "not supported" in the log; exit code 4 with `--fail-on-missing`, 0 without |
| **LegacyFx** (C#, net48) | A .NET Framework 4.8 Windows Forms application | refused: exit code 4 | refused with a message: exit code 6 |

| | |
|---|---|
| ![CustomerDesk](images/binary-compat/customerdesk-main.png) | ![CustomerDesk: bound details](images/binary-compat/customerdesk-details.png) |
| ![CustomerDesk: the settings in a PropertyGrid](images/binary-compat/customerdesk-preferences.png) | ![CustomerDesk: open file dialog](images/binary-compat/customerdesk-open.png) |
| ![VbNotes](images/binary-compat/vbnotes-main.png) | ![VbNotes: MsgBox](images/binary-compat/vbnotes-msgbox.png) |
| ![MdiPad: tiled children](images/binary-compat/mdipad-tiled.png) | ![MdiPad: print preview](images/binary-compat/mdipad-preview.png) |
| ![PaintLab: shapes](images/binary-compat/paintlab-shapes.png) | ![PaintLab: text](images/binary-compat/paintlab-text.png) |
| ![PaintLab: images](images/binary-compat/paintlab-images.png) | ![PaintLab: print preview control](images/binary-compat/paintlab-printpreview.png) |

More pictures of the same runs are in `docs/images/binary-compat/`.

### Third-party applications (tests/binary-compat/third-party)

`fetch-and-build.sh` fetches the sources at a pinned commit and builds them unmodified (nothing of them is committed);
`run.sh` runs them headless. Their own target frameworks: net5.0-windows to net10.0-windows.

| Application | Source, license | Static | Run |
|---|---|---|---|
| Sudoku (Visual Basic, net7.0-windows) | dotnet/samples, MIT | 0 missing | runs; scripted (Solution, New): 0 missing |
| Conway's Game of Life (Visual Basic, net7.0-windows) | dotnet/samples | 0 missing | runs, 0 missing |
| WinFormGraphics (C#, net7.0-windows) | dotnet/samples | 0 missing | runs, 0 missing |
| CSWinFormDataGridView (C#, net6.0-windows) | dotnet/samples | 0 missing | runs (the custom column sample), 0 missing |
| TaskDialogDemo (C#, net5.0-windows) | dotnet/samples | 0 missing | runs, 0 missing |
| FormatUtility (C#, net5.0-windows) | dotnet/samples | 0 missing | runs, 0 missing |
| **OxyPlot example browser** (C#, net8.0-windows) with OxyPlot.WindowsForms built from source | oxyplot/oxyplot, MIT | 0 missing (`Graphics.FromHwnd(nint)`, missing with `SystemDrawing-NT` 4.2.0-preview.1, is in SDM 4.2 @ `a54ad8ac`) | runs; scripted (15 steps): examples selected in the tree are plotted through SDM, with their titles since SDM 4.2 @ `96a4d518`; 0 missing |
| **AntdUI demo** (C#, net10.0-windows), a custom-drawn control suite | AntdUI/AntdUI, Apache-2.0 | 11 missing: 11 design-time types (`Bitmap.GetHbitmap(Color)` is in SDM 4.2 @ `a54ad8ac`; checked on the AntdUI library built from the pinned source, the demo was not rebuilt); 67 functions of 9 Windows libraries | **does not start** (the spike's run): `DllNotFoundException` for `dwmapi.dll` (caught by the library), then `user32.dll` (`DisableProcessWindowsGhosting` in `Window.OnHandleCreated`) |

| | |
|---|---|
| ![OxyPlot example browser](images/binary-compat/third-party-OxyPlotExampleBrowser-plot3.png) | ![Sudoku](images/binary-compat/third-party-Sudoku.png) |
| ![WinFormGraphics](images/binary-compat/third-party-WinFormGraphics.png) | ![CSWinFormDataGridView](images/binary-compat/third-party-DataGridViewSamples.png) |

### Fixed in WinForms-NT on the way

- `Application.ExecutablePath` reads the AppContext data `System.Windows.Forms.ExecutablePath` before the process
  path, so a host that runs the application inside its own process can name the application's executable.
- `MdiChildActivate` is raised again when the MDI container becomes visible if a child was activated before (an
  editor that opens its documents before `Application.Run`): `ActiveMdiChild` is null in the handlers at the first
  raise, since the child is not visible yet, and Windows activates the child once the windows exist.
- `InternalsVisibleTo("WinFormsNT.Compat")`: the compat host reaches the headless window of a form for scripted input.
- **X11: `Control.ModifierKeys` while a key event is handled is the state at that event** (`X11Platform.EventModifiers`),
  as the key state of Windows follows the messages; it was the server's state at the time of the call
  (`XQueryPointer`). Keys sent in quick succession had released Ctrl before the "N" of Ctrl+N was handled, and the
  menu shortcut was lost: found when the X11 run of CustomerDesk, driven by xdotool, failed in about one run of four
  on `main` (the key events arrived, `ProcessCmdKey` saw `N` without `Control`). 16 of 16 runs pass since. Mouse
  events still read the live state.

Everything else the applications needed was already there.

## What works and what does not

**Works**: binding (any `net*-windows` application from .NET 5 to .NET 10 on the .NET 10 runtime; the references of
older target frameworks roll forward), the whole public API of System.Windows.Forms, System.Drawing through SDM,
`.resx` resources with images and icons (type converters, file references) and ImageList streams, application
settings and `App.config`, the Visual Basic application framework, NuGet dependencies of the application (its
`deps.json`), control libraries compiled against Microsoft's Windows Forms that only use managed API
(OxyPlot.WindowsForms), printing preview, exit codes, command lines, apphost `.exe` paths, an application's own
satellite assemblies (`de/WinApiProbe.resources.dll`, with `LANG=de_DE.UTF-8`), a self-contained folder (CustomerDesk
published `--self-contained` for win-x64: the load context takes WinForms-NT and the launcher's runtime instead of the
245 files of Microsoft's runtime in the folder; `tests/binary-compat/run.sh --published`).

**Does not work**

- **P/Invoke to Windows libraries** (`user32.dll`, `gdi32.dll`, `comctl32.dll`, `dwmapi.dll`, `uxtheme.dll`,
  `shell32.dll`, `kernel32.dll`): `DllNotFoundException` outside Windows. This is what stops real-world
  applications first: control suites that draw their own window chrome, anything that sends messages, hooks,
  hot keys, shell integration. `--log-missing` names the library and the caller. (On Windows the libraries exist, but
  the calls meet the next point.)
- **Real HWNDs and window messages.** `Control.Handle`, `WndProc`, `CreateParams`, `Message`, `NativeWindow`,
  `SendMessage` exist (the API is complete, so binding succeeds) but there is no native window per control: an
  overridden `WndProc` is never called with Windows messages, and a handle passed to a native function is not an
  HWND. Applications that subclass `WndProc` for behavior (custom non-client areas, `WM_NCHITTEST`, `WM_COPYDATA`)
  bind and run without that behavior.
- **GDI handles**: the HDC, HBITMAP, HFONT and HRGN members of System.Drawing exist in SDM 4.2 (since `a54ad8ac`), but
  outside Windows the handles are SDM's own (a native function does not know them) and `FromHdc` throws
  `PlatformNotSupportedException`; `Graphics.FromHwnd` measures and discards what is drawn. Since SDM 4.2 @
  `96a4d518` no member of System.Drawing.Common is missing.
- **ActiveX and COM interop** (`AxHost`, COM-visible classes, `Accessibility.IAccessible` on `AccessibleObject`,
  drag and drop through `ComTypes.IDataObject`), **mixed-mode (C++/CLI) assemblies**, **WPF interop**
  (`ElementHost`, WindowsFormsIntegration): not available.
- **Third-party suites** (DevExpress, Telerik, Infragistics, Syncfusion, Krypton, AntdUI...): built on the three
  points above, and on licensing code that inspects the host. Not expected to run. Suites or parts of them that are
  pure managed drawing do (OxyPlot).
- **Design-time types** of `System.Windows.Forms.Design`/`System.Design` (124 types): a type that names one of them
  with `typeof` in an attribute (`[Designer(typeof(MyDesigner))]`) or derives from `ControlDesigner` fails to load
  when that attribute or class is touched. Run-time behavior of the control is not affected unless
  `TypeDescriptor` instantiates the attribute.
- **Binary-formatted resources other than an ImageList's stream** (`mimetype="application/x-microsoft.net.object.binary.base64"`
  with an application's own `[Serializable]` types): .NET 9 and later have no BinaryFormatter, with Microsoft's
  Windows Forms as well; System.Resources.Extensions reads the record stream itself and builds the types it can.
  The `ImageStream` of an `ImageList` works (CustomerDesk); other types were not tried.
- **Single-file applications**: the bundle is not unpacked; the launcher recognizes it and says so.
  **Trimmed or Native AOT** applications are not assemblies to load.
- Windows-only API of the packages (registry, event log, performance counters, DPAPI) throws
  `PlatformNotSupportedException` as in any .NET application on Linux; `--log-missing` lists it as "not supported".
- Whatever depends on the process being the application's: `Process.GetCurrentProcess().MainModule` and
  `Environment.ProcessPath` are the `dotnet` host's, so `Application.Restart` and "start another instance of myself"
  code start the wrong thing. Not tried: applications with several UI threads.

## Tests

```bash
tests/binary-compat/run.sh               # builds the applications, static check, headless scripted runs, the command line
tests/binary-compat/run.sh --x11         # also CustomerDesk on the X11 backend under Xvfb, driven with xdotool
tests/binary-compat/run.sh --x11 --tool  # also the tool package: packed, installed, run from another directory, uninstalled
tests/binary-compat/run.sh --published   # also a self-contained folder (runs) and a single-file application (refused)
tests/binary-compat/run.sh --x11 --update-docs     # and copies the screenshots to docs/images/binary-compat
tests/binary-compat/third-party/fetch-and-build.sh && tests/binary-compat/third-party/run.sh
tools/binary-compat/apidiff.sh           # regenerates docs/binary-compat/api-diff-*.md and facades.txt
```

`run.sh` fails when an application does not build, references something the compat directory lacks, a script step
fails, a member or type is missing at run time, or the exit code is not the application's own. Its command-line
part runs the launcher in 32 cases: `--help`, `--version`, the error messages and exit codes (a file that does not
exist, a text file, a library, a .NET Framework 4.8 application built from `apps/LegacyFx`, an apphost without its
assembly, no display, unknown options), `--check` and the `--log-missing` report on `apps/WinApiProbe` (P/Invokes
into six Windows libraries, a System.Drawing member that SDM lacks, `Graphics.FromHwnd` (works), a designer type, a COM import, a WPF type, `WndProc` and
`CreateParams` overrides: every probe is caught, so the application runs), an unhandled exception, a failed script
step, a timeout, the satellite assembly. Results (logs, screenshots, the missing-member logs) are in
`artifacts/binary-compat/results`. The applications' settings start from an empty profile on every run
(`XDG_DATA_HOME`). The script needs network access once (the reference packs and the targeting packs, from
nuget.org); `--published` downloads the Windows runtime packs of .NET 8 as well (about 300 MB). None of this is part
of `WinFormsNT.slnx`, of `dotnet test` or of the CI workflows. `third-party/fetch-and-build.sh [workdir] [name...]`
builds only the named applications when names are given.

## Legal note

- The facades and our `Accessibility.dll` and `Microsoft.VisualBasic.Forms.dll` carry Microsoft's **assembly names**
  because a compiled application asks for those names. They are **not Microsoft's assemblies** and contain no
  Microsoft code: the facades hold type forwards only, generated from type *names*; the two assemblies are written
  from the public API. Each one says so in its `AssemblyCompany` ("WinForms-NT"), `AssemblyProduct` and
  `AssemblyDescription` attributes.
- **Nothing is signed with a Microsoft key**, and by default nothing carries one. The optional public signing
  (`-p:CompatPublicSign=true`, kept for the experiments) writes only the *public* key that the reference assembly
  itself publishes into the facade and marks it as signed with a signature of zeros; no private key is involved and
  the result does not verify as Microsoft's. Since binding does not need it (the experiments above), it stays off.
- The reference assemblies (`Microsoft.WindowsDesktop.App.Ref`, MIT) are downloaded from nuget.org by the user's
  build to read type lists and signatures. They are not committed, not shipped and not loaded for execution.
- Microsoft's packages in the compat directory (System.Configuration.ConfigurationManager...) are the unmodified
  NuGet packages (MIT), restored by the build like any package reference.
- **The tool package IceTeaGroup.WinForms-NT.Runner ships the compat directory**, so it redistributes: WinForms-NT (MIT), the
  facades and our two assemblies (generated or written here, MIT), Microsoft's MIT-licensed packages unmodified,
  SDL3 (zlib) with its binding (MIT), and `System.Drawing.Managed.dll`. It does not contain the reference
  assemblies or anything of Microsoft's Windows Desktop runtime: checked on the built package (its file list is in
  [PACKAGING.md](PACKAGING.md#the-runner-iceteagroupwinforms-ntrunner); `NOTICE.md` in the package names every part and its
  license). System.Drawing.Managed is a separate product of Ice Tea Group LLC under the MIT license (`IceTeaGroup.SystemDrawing-NT`
  on nuget.org; the branch package built by `tools/update-sdm.sh` carries the same `LICENSE.txt`): the WinForms-NT
  library package depends on it; a tool package cannot have dependencies, so the runner contains the binary with
  SDM's license and notices next to it (the build stops when the package of SDM has no license).
- Third-party applications are fetched and built on the user's machine by `fetch-and-build.sh`; only that script and
  screenshots of the running applications are in this repository.

## Next steps

1. **A Windows API shim for the P/Invokes applications make most** (the launcher can resolve `user32.dll` and
   friends through `AssemblyLoadContext.LoadUnmanagedDll`): a small native library, or `DllImport` interception,
   that answers the calls that have a meaning in WinForms-NT (`SendMessage` with the common control messages,
   `GetWindowLong`, `SetWindowPos`, `ShowWindow`, `GetSystemMetrics`, `ReleaseCapture`, DWM queries) and succeeds
   quietly for cosmetic ones. The first-chance log of real applications tells which calls matter.
2. **Back to `IceTeaGroup.SystemDrawing-NT` from nuget.org** once SDM publishes a version with the API above (all of
   System.Drawing.Common since SDM 4.2 @ `96a4d518`; WinForms-NT builds with the branch package until then).
3. **The design-time types**: a `System.Windows.Forms.Design` assembly with the 124 types as inert classes (enough
   to load control libraries), generated from the reference assembly's metadata, or the port of dotnet/winforms'
   System.Windows.Forms.Design onto the WinForms-NT designer.
4. **`WndProc` for the messages that carry behavior**: WinForms-NT already has the virtual methods the messages map
   to; raising `WndProc` with synthesized `WM_*` messages for the common cases would revive much application code.
5. Single-file bundles; binary-formatted resources of application types;
   `IAccessible` on `AccessibleObject`.
6. macOS and Windows: the mechanism is the same (`--platform mac`, `--platform win32`; STA thread on Windows, the
   platform builds of the packages are preferred). Not run.
7. The app-local mechanism (a generated runtimeconfig and deps file) once WinForms-NT's assembly version is
   10.0.0.0 or higher. (Done since the spike: `winforms-nt` as a .NET tool with the compat directory inside,
   `--check`, self-contained folders, satellite assemblies.)
