# Packaging

WinForms-NT ships as one NuGet package, **IceTeaGroup.WinForms-NT** (the id on nuget.org; formerly WinForms-NT, the packages are
published under the IceTeaGroup.* prefix), described by
`packaging/WinForms-NT.nuspec` and built by `tools/pack.sh` into `artifacts/packages`. A second package,
**IceTeaGroup.WinForms-NT.Runner**, is the .NET tool `winforms-nt` that runs compiled Windows Forms applications:
[The runner](#the-runner-iceteagroupwinforms-ntrunner) below.

| Folder | Contents |
|---|---|
| `lib/net10.0` | System.Windows.Forms, the Win32, AppKit, Wayland, X11 and SDL3 backends, the WebView2, WKWebView and WebKitGTK hosts (and System.Windows.Forms.WebView2 when present): one build for Windows, macOS and Linux, the platform chosen at run time (each backend declares itself with `[assembly: WinFormsPlatform(...)]`; the order and the variable `WINFORMS_NT_PLATFORM` are in ARCHITECTURE.md, "Choosing the platform"; an application whose backend DLLs were left out fails with the name of the DLL to ship instead of running without windows). Also the browser (WebAssembly) backend, System.Windows.Forms.Browser, used by WebAssembly applications (copied to desktop outputs too, about 100 KB, never loaded there), and the remote backend, System.Windows.Forms.Remote (about 220 KB with its page and scripts; never chosen by default: `WINFORMS_NT_PLATFORM=remote`, `winforms-nt serve`, docs/REMOTE.md). With the XML documentation of System.Windows.Forms and the browser backend (IntelliSense, API documentation) |
| `lib/<tfm>` (`net10.0`, Android, iOS) | `System.Windows.Forms.Design.dll` with its XML documentation: the design assembly (docs/DESIGNER.md), as dotnet/winforms' System.Windows.Forms.Design: the type editors of the `PropertyGrid` (`ColorEditor`, `AnchorEditor`, the collection editors...) and the designers of the controls for the WinForms-NT designer. Applications ship it next to System.Windows.Forms.dll, where the designer also looks for it. One build for every target framework |
| `buildTransitive/browser` | For WebAssembly applications only (`Microsoft.NET.Sdk.WebAssembly`; WinForms-NT.targets imports it when `UsingMicrosoftNETSdkWebAssembly` is true): the browser backend's build (`build/System.Windows.Forms.Browser.targets`), which links the native wait of `native/` into `dotnet.native.wasm` (the wasm-tools workload is needed) and adds `wwwroot/winforms-nt.js` to the application's wwwroot. A `Microsoft.NET.Sdk.WebAssembly` project supplies its `index.html` and `main.js` (docs/WASM.md, samples/*.Browser); the project SDK supplies them |
| `Sdk/` | The project SDK (`<Project Sdk="IceTeaGroup.WinForms-NT/<version>">`, [Project SDK](#project-sdk)): `Sdk.props`, `Sdk.targets`, `WinFormsNT.Browser.props` and `.targets` (the RuntimeIdentifier browser-wasm), `WinFormsNT.Version.props` (the package version, written when packing) |
| `analyzers/dotnet/cs` | `System.Windows.Forms.NT.Analyzers.dll` (src/System.Windows.Forms.Analyzers): the source generator of `ApplicationConfiguration.Initialize()`, for SDK and PackageReference projects |
| `buildTransitive/browser/template`, `buildTransitive/browser/fonts` | The default `index.html` and `main.js` of a browser application built with the SDK, and DejaVu Sans and DejaVu Sans Bold with their license (`samples/Browser.Fonts`) |
| `lib/<tfm>/<culture>` | the satellite assemblies `System.Windows.Forms.resources.dll` of the 13 languages (docs/LOCALIZATION.md), in each target framework folder |
| `lib/net10.0-android36.0` | System.Windows.Forms and the Android backend, with their XML documentation |
| `lib/net10.0-ios26.0` | System.Windows.Forms and the iOS backend, with their XML documentation |
| `build/`, `buildTransitive/IceTeaGroup.WinForms-NT.props` | Android Debug builds: `UseInterpreter=false` unless the application sets `UseInterpreter` or `AndroidUseInterpreter` (or `WinFormsNTKeepInterpreter=true`). The Android SDK defaults Debug to the Mono interpreter (for Hot Reload), which ran the drawing engine about 9 times slower than Release, so a tap took seconds; with the JIT a Debug build is within about 1.6 times of Release. Set `UseInterpreter=true` in the project for Hot Reload. No effect on iOS and the desktop (false is their default). See docs/MOBILE-NATIVE.md, "Debug builds" |
| `build/`, `buildTransitive/IceTeaGroup.WinForms-NT.targets` | hides the compile assemblies of System.Drawing.Common (SDM references it for its conversion operators; they would make System.Drawing ambiguous), removes the `Android.Widget` implicit using on Android (its Button, ListView... clash with Windows Forms), compiles the `.resx` files with their System.Drawing types (`System.Drawing.Bitmap, System.Drawing`, Font, Icon, ContentAlignment...) named in System.Drawing.Managed, from copies in `obj/WinFormsNT.resx` (otherwise `ResourceManager.GetObject` gives System.Drawing.Common objects and the cast to the application's `Bitmap` throws InvalidCastException; `WinFormsNTKeepResxDrawingTypes=true` turns it off), stops with WFNT0100 when `UseWindowsForms` is set |

Dependencies: System.Drawing.Managed (SdmPackageId and SdmVersion of Directory.Build.props, the minimum: it must be on nuget.org
before WinForms-NT is published there: `SystemDrawing-NT` 4.2.0-preview.3, unlisted on nuget.org and restored by its
exact version), `System.Configuration.ConfigurationManager`, `ppy.SDL3-CS` (SDL3 native
libraries for Windows, macOS and Linux) and `Microsoft.Web.WebView2` (runtime only: the engine of the Windows web host)
on the desktop; `System.Formats.Nrbf` on Android, iOS and in WebAssembly applications (the `net10.0` group lists it too:
their runtime packs lack it).

**IceTeaGroup.WinForms-NT.Suite** ([SUITE.md](SUITE.md)), the larger controls of business applications, is an add-on package
built by `tools/pack-suite.sh`. It depends on exactly the same version of IceTeaGroup.WinForms-NT.

```bash
tools/pack.sh                       # every target framework (macOS: android and ios workloads)
tools/pack.sh no-ios                # Linux with the android workload (ANDROID_SDK_ROOT=/path/to/sdk)
tools/pack.sh desktop-only          # net10.0 only
tools/pack.sh --version 1.0.0       # a given version (default 1.0.0-preview.<date>.<commit>)
```

The `Publish` workflow (`.github/workflows/publish.yml`, run on demand) builds the full package on macOS and the runner's
.NET tool `IceTeaGroup.WinForms-NT.Runner` with the same version, uploads both as an artifact and, with "publish" checked, pushes both
to nuget.org with trusted publishing (`NuGet/login`, no API key). The nuget.org trusted publishing policy names
`iceteagroup/WinForms-NT`, workflow `publish.yml`, environment `nuget`; the repository variable `NUGET_USER` is the
nuget.org account that owns it. The `NUGET_API_KEY` secret is no longer used. Pushing a tag `v<version>` runs it as a
release: that version for the package, the runner and the templates, pushed to nuget.org.

A release needs passing tests: run `tools/test-release.sh` on Linux with everything committed and merge the record it writes
(`tools/release-tests.txt`) with the pull request. The workflow looks for the record of exactly this source and runs no
tests itself, so any later change needs a new run. A manual run can go without in an emergency ("Publish without
tests"); a tag can not. `--no-record` only runs the tests; `tools/release-tests.sh` lists them.

Checked (1.0.0-preview.20261122, `tools/pack.sh no-ios`): a new `Microsoft.NET.Sdk.WebAssembly` application referencing
only the package (its own `index.html` and `main.js`, no WinForms-NT project or file of the repository) publishes with the
interpreter, gets `winforms-nt.js` and the native wait from the package, and runs in Chromium with and without JSPI (a form,
text typed into a TextBox, a Button click); a new `net10.0` console-style WinForms application from the same package builds
and runs headless.

Checked before: a new `net10.0` application referencing only the package builds without warnings and runs (a form with a
DataGridView, a modern control and a RichTextBox loaded from RTF); a new `net10.0-android` application referencing only
the package builds and runs on an Android emulator. The iOS folder is built by the workflow only (no ios workload on
Linux). The satellite assemblies (`tools/pack.sh desktop-only`): a `net10.0` console application referencing the package
gets `de/`, `ja/`... `System.Windows.Forms.resources.dll` in its output and reads the German and Japanese texts.

## Package reference (recommended)

An application or a library references the package; the version floats to the newest one unless the project pins it.
A project made by `dotnet new winforms`, with `net10.0` for `net10.0-windows` and `UseWindowsForms` removed (it stops
the build with WFNT0100):

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="IceTeaGroup.WinForms-NT" Version="*-*" />
  </ItemGroup>

</Project>
```

The package's build files (`buildTransitive/IceTeaGroup.WinForms-NT.props` and `.targets`) give it what the project SDK gives: the
global usings `System.Drawing` and `System.Windows.Forms` with `ImplicitUsings` (and on Android without `Android.App`,
`WinFormsNTKeepAndroidAppUsing=true` keeps it), the `ApplicationConfiguration` generator, the browser backend's build for
`Microsoft.NET.Sdk.WebAssembly` projects. What only the project SDK does: `WinExe` as `Exe` on Android and iOS (a
package-reference project sets `Exe` there itself), and the page of a browser application (`RuntimeIdentifier`
browser-wasm: the WebAssembly SDK, `index.html`, `main.js`, the fonts and the generated entry point, below). Checked by
`tests/Packaging/PackageReferenceApp`.

## Project SDK


The package is also an MSBuild project SDK (package types `Dependency` and `MSBuildSdk`), like wpf-nt's `IceTeaGroup.WPF-NT`. A
project made by `dotnet new winforms`, with its first line changed, `net10.0` for `net10.0-windows` and `UseWindowsForms`
removed (it stops the build with WFNT0100):

```xml
<Project Sdk="IceTeaGroup.WinForms-NT/1.0.0-preview.2">

  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>

</Project>
```

The version can come from `global.json` instead, for every project below it (MSBuild's NuGet SDK resolver reads
`msbuild-sdks`; nothing of WinForms-NT is involved): `<Project Sdk="IceTeaGroup.WinForms-NT">` and

```json
{
  "msbuild-sdks": {
    "IceTeaGroup.WinForms-NT": "1.0.0-preview.2"
  }
}
```

What the SDK does (`packaging/sdk`):

- **Microsoft.NET.Sdk around it**: `Sdk.props` imports Microsoft.NET.Sdk's props, `Sdk.targets` its targets.
- **WinForms-NT as an implicit PackageReference to this same package**, at the exact version of the SDK
  (`[$(WinFormsNTSdkVersion)]`, `IsImplicitlyDefined`). Chosen over referencing the package folder's assemblies
  directly (wpf-nt's way, which has no other package to restore): WinForms-NT depends on other packages
  (IceTeaGroup.SystemDrawing-NT, System.Drawing.Common's runtime assets, ppy.SDL3-CS with SDL3 for each RID, WebView2's engine,
  System.Formats.Nrbf...), which an SDK cannot restore by itself, and NuGet already picks the right folder for each
  target framework (`lib/net10.0` with the core, every desktop backend and the web hosts; `lib/net10.0-android36.0`,
  `lib/net10.0-ios26.0` with the core and the mobile backend). So everything the package's build files do for a
  PackageReference applies unchanged: System.Drawing.Common's compile assets hidden, `Android.Widget` removed from the
  implicit usings, `UseInterpreter=false` for Android Debug builds, WFNT0100 with `UseWindowsForms`, the project
  capability `WinFormsNT`. A project that references the package itself
  keeps its own reference; `WinFormsNTImplicitPackageReference=false` leaves it out.
- **Implicit usings** `System.Drawing` and `System.Windows.Forms` when `ImplicitUsings` is enabled (as
  Microsoft.NET.Sdk.WindowsDesktop does for Windows Forms).
- **`ApplicationConfiguration.Initialize()`**: the package's source generator (`analyzers/dotnet/cs`, so also for
  PackageReference projects; the properties are made visible to it by `buildTransitive/IceTeaGroup.WinForms-NT.props`) generates
  the class from `ApplicationVisualStyles` (default true), `ApplicationUseCompatibleTextRendering` (false),
  `ApplicationHighDpiMode` (SystemAware) and `ApplicationDefaultFont` (none; `"Segoe UI, 9pt"`,
  `"Tahoma, 12pt, style=Bold"`...), with the behavior and the diagnostics of Microsoft's generator (WFO0001 for a
  library, WFO0002 for an invalid value): generated only where code calls it, in the namespace of the first call (a
  block-bodied namespace, else the global one). Written for WinForms-NT (derived from dotnet/winforms'
  ApplicationConfigurationGenerator, MIT, with its attribution in the header). Two differences: the default font is
  created by family name (`new Font("Tahoma", ...)`, not `new FontFamily("Tahoma")`), so that a Windows font missing on
  Linux, Android or in a page falls back to the default family instead of throwing; and a project that declares
  `ApplicationConfiguration.Initialize()` itself keeps its own class. Works on every target (desktop, Android, iOS, browser).
- **OutputType** `WinExe` becomes `Exe` for `net10.0-android` and `net10.0-ios` (their SDKs make an application of
  `Exe` only), so `<TargetFrameworks>net10.0;net10.0-android</TargetFrameworks>` builds both from one project. On
  Android the main form comes from an activity derived from `WinFormsActivity`, on iOS from `WinFormsApplicationDelegate`.
- **Designer items**: none beyond Microsoft.NET.Sdk's. Microsoft's Windows Forms SDK adds none either: Visual Studio
  writes `<SubType>Form</SubType>` into the project (`dotnet new winforms` into the `.csproj.user`), and a `.resx` is
  matched with its `.cs` by the .NET SDK's `EmbeddedResourceUseDependentUponConvention`. IDE extensions recognize the
  project by its capability `WinFormsNT`.
- **Not taken from Microsoft's SDK**: the feature switches it sets for trimmed applications (data binding, UI type
  editors... off): WinForms-NT keeps them.

### Browser

`<RuntimeIdentifier>browser-wasm</RuntimeIdentifier>` in the project (or `-r browser-wasm` on the command line) builds the
page: `Sdk.targets` then imports Microsoft.NET.Sdk.WebAssembly's props before Microsoft.NET.Sdk's targets and its targets
after them (`WinFormsNT.Browser.props` and `.targets`), as wpf-nt does.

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

```bash
dotnet workload install wasm-tools
dotnet publish -c Release            # the page: bin/Release/net10.0/publish/wwwroot, for any static web server
tools/browser/serve.py bin/Release/net10.0/publish/wwwroot 8090   # (in this repository) then http://127.0.0.1:8090/
```

- **References**: the core, the browser backend and System.Windows.Forms.WebView2; not the desktop backends, their
  web hosts, SDL3 or WebView2's engine (removed after NuGet resolves the package). The backend's build comes from the
  package (`buildTransitive/browser/build`: winforms-nt.js in wwwroot, the native wait linked into `dotnet.native.wasm`).
- **The workload**: `wasm-tools` is needed, also for the interpreter, because that native wait (`wfnt_browser.c`)
  is linked into the runtime. wpf-nt avoids it for interpreter builds by wrapping an import the shipped runtime already
  has (`env.mono_wasm_console_clear`, behind `Console.Clear()`) with `WebAssembly.Suspending`; WinForms-NT's backend
  could do the same, which is a change of the backend (winforms-nt.js and its interop), not of the SDK: not done yet.
- **The entry point**: a desktop `Main` (`ApplicationConfiguration.Initialize(); Application.Run(new Form1());`) has to
  run inside the page's WinForms loop. Unless the project sets a `StartupObject` (a `Main` written for the page, which
  calls `BrowserApplication` itself) or `WinFormsNTBrowserGenerateMain=false`, the SDK generates `WinFormsNTBrowserProgram`
  and makes it the `StartupObject`: it loads the fonts, finds the application's `Main` (of the class named by the
  project's `StartupObject` when `WinFormsNTBrowserGenerateMain=true` is set with one; top-level statements too) and
  runs it with `BrowserApplication.Run` (a `Main` that returns `void` or `int`: Chrome and Edge 137 and later, with
  JavaScript Promise Integration; elsewhere the page shows the message that names `Application.RunAsync`) or
  `BrowserApplication.RunAsync` (a `Main` that returns a `Task`, such as `await Application.RunAsync(new Form1())`:
  every browser). A `Main` that calls `BrowserApplication.Run` or `RunAsync` itself still works: called while the
  application already runs, they run their code at once.
- **The page**: `index.html` and `main.js` from the package (`buildTransitive/browser/template`) unless the project has
  `wwwroot/index.html` (`wwwroot/main.js`). `?nojspi` runs the page as in a browser without JSPI; other query
  parameters are passed to `Main` (`?page=x` as `--page x`).
- **Fonts**: DejaVu Sans and DejaVu Sans Bold (with their license) in `wwwroot/fonts`, loaded before `Main`
  (Liberation Sans and Selawik are built into System.Drawing.Managed). `<WinFormsNTBrowserFont Include="Fonts/My.ttf" />`
  adds one; `WinFormsNTBrowserDefaultFonts=false` leaves the defaults out (about 1.5 MB, 0.7 MB with gzip).
- **Build settings** as the browser samples: `TrimMode=partial` (only the framework is trimmed; the application
  assembly is rooted whole too, its `Main` is found by reflection), `.ttf` precompressed, `OverrideHtmlAssetPlaceholders`,
  `SatelliteResourceLanguages=en`, the trimming warnings off. The interpreter by default; `-p:RunAOTCompilation=true`
  compiles ahead of time (about 9 minutes for the Gallery, see docs/WASM.md).

### Checked

`tests/Packaging/run.sh` packs the package (`tools/pack.sh no-ios --version 1.0.0-preview.2`) and builds the projects of
`tests/Packaging` against it from the local feed `artifacts/packages` (their `NuGet.config` maps WinForms-NT to that feed
only; the version is pinned; the packed version is removed from the global packages folder first):

- `WinFormsApp`: the files of `dotnet new winforms` (a button and a label added to Form1), `Sdk="IceTeaGroup.WinForms-NT/1.0.0-preview.2"`,
  `net10.0`: builds without warnings, runs headless (`WINFORMS_NT_PLATFORM=headless`; the form prints
  `WFNT-SHOWN HighDpiMode=SystemAware Font=Selawik, 9pt, Regular`), and with
  `-p:ApplicationHighDpiMode=PerMonitorV2 "-p:ApplicationDefaultFont=DejaVu Serif%2C 11pt%2C style=Italic"` prints
  `HighDpiMode=PerMonitorV2 Font=DejaVu Serif, 11pt, Italic`.
- `BrowserApp` (the same sources, `RuntimeIdentifier` browser-wasm, `<Project Sdk="IceTeaGroup.WinForms-NT">` with the version in
  `global.json`): `dotnet publish -c Release` with the interpreter; in Chromium with JSPI the form appears and a click
  on its button reaches the application; without JSPI the page shows the message that names `Application.RunAsync`.
- `BrowserAppAsync` (top-level statements, `await Application.RunAsync(new Form1())`): the form and the click, with
  and without JSPI.
- `AndroidApp` (`<TargetFrameworks>net10.0;net10.0-android</TargetFrameworks>`, an activity): `dotnet build -f net10.0-android`
  and `-f net10.0` (not deployed).
- `PackageReferenceApp`: the recommended form (`Microsoft.NET.Sdk`, `ImplicitUsings`, `Version="*-*"`, top-level statements without usings) builds without warnings and runs headless.

Not checked: iOS (no ios workload on Linux), real devices, Visual Studio and Rider with an SDK project (their designers).
The SDK added about 0.8 MB to the package (9.6 MB to 10.3 MB), mostly the two fonts.

## The runner: IceTeaGroup.WinForms-NT.Runner

`winforms-nt` ([RUNNER.md](RUNNER.md)) is packed as a **.NET tool**: `dotnet tool install -g IceTeaGroup.WinForms-NT.Runner --prerelease`
installs the command `winforms-nt`. The id differs from the command because `IceTeaGroup.WinForms-NT` is the library package and
NuGet ids are not case-sensitive. The version is that of the library package, `1.0.0-preview.<date>.<commit>` by
default.

```bash
tools/pack-runner.sh                      # artifacts/packages/IceTeaGroup.WinForms-NT.Runner.<version>.nupkg
tools/pack-runner.sh --version 1.0.0      # a given version
tools/pack-runner.sh --output <dir>       # also a plain folder: winforms-nt.dll, compat/, the scripts winforms-nt and winforms-nt.cmd
tools/pack-runner.sh --zip                # also artifacts/packages/winforms-nt-<version>.zip with that folder
```

The script works from a clean checkout. It first downloads the reference assemblies of Microsoft's Windows Desktop
framework (`tools/binary-compat/fetch-refpacks.sh`: nuget.org, 24 MB into `artifacts/refpacks`), from which the
facades are generated; this is why `tools/winforms-nt` and `tools/binary-compat` are not in `WinFormsNT.slnx` and
`tools/pack.sh` does not build them. The project is `tools/winforms-nt/winforms-nt.csproj` (`PackAsTool`,
`ToolCommandName` `winforms-nt`, `RollForward` `LatestMajor`: it runs on .NET 10 or later).

A tool package cannot have dependencies, so everything is inside, under `tools/net10.0/any` (21 MB packed):

| Path | Contents |
|---|---|
| `winforms-nt.dll`, `.runtimeconfig.json`, `.deps.json`, `DotnetToolSettings.xml` | the launcher |
| `compat/System.Windows.Forms.dll`, `System.Windows.Forms.X11.dll`, `.Wayland.dll`, `.Sdl.dll`, `.Win32.dll`, `.Mac.dll`, `.Remote.dll` (the remote backend: `--platform remote`, `winforms-nt serve`; also the copy loaded into WinForms-NT applications that do not ship it), `.WebView.Mac.dll`, `.WebView.Linux.dll`, `.WebView.Windows.dll` (the web hosts of WebBrowser: WKWebView, WebKitGTK, WebView2; with `Microsoft.Web.WebView2.Core.dll` and `runtimes/win-*/native/WebView2Loader.dll`; the engines are the system's), `System.Windows.Forms.Design.dll` (the type editors), `compat/<culture>/System.Windows.Forms.resources.dll` (13 languages) | WinForms-NT, as built for the library package |
| `compat/WinFormsNT.Compat.dll` | the host services of the launcher (fonts, theme, screenshots, scripts) |
| `compat/System.Drawing.Managed.dll`, `compat/LICENSE-SystemDrawing-NT.txt`, `compat/THIRD-PARTY-NOTICES-SystemDrawing-NT.txt`, `compat/LICENSE-LiberationFonts.txt`, `compat/LICENSE-Unicode-ICU-dictionaries.txt` | SDM and its license and notices, from the SDM package of the build (SdmPackageId: `IceTeaGroup.SystemDrawing-NT` from nuget.org, or the branch package `Managed.System.Drawing` of packages/, packed from SDM's own nuspec with the same files) |
| `compat/Microsoft.VisualBasic.Forms.dll`, `compat/Accessibility.dll` | our assemblies of those names (`tools/binary-compat`) |
| `compat/System.Drawing.Common.dll`, `System.Drawing.dll`, `System.Windows.Forms.Primitives.dll`, `System.Private.Windows.Core.dll`, `System.Private.Windows.GdiPlus.dll`, `System.Design.dll`, `System.Windows.Forms.Design.Editors.dll`, `System.Drawing.Design.dll`, `Microsoft.VisualBasic.dll` | the generated facades: type forwards only |
| `compat/System.CodeDom.dll`, `System.Configuration.ConfigurationManager.dll`, `System.Resources.Extensions.dll`... (15 assemblies) and `compat/runtimes/win/lib/net10.0` (their Windows builds) | Microsoft's cross-platform NuGet packages of the Windows Desktop framework, 10.0.15, unmodified |
| `compat/SDL3-CS.dll` | The SDL3 binding. SDL 3's native libraries are not included (13 MB for all systems): the SDL3 backend is only the last fallback after the native backends (Wayland, X11, Win32, AppKit) and `--platform sdl`, and uses the system's SDL 3; asked for without one, the runner stops with a message saying how to install it |
| `README.md`, `NOTICE.md`, `LICENSE.txt` | the package readme, what the package contains with the license of each part, the MIT license |

Left out of the compat directory of a build: debug symbols, documentation files, `facades.txt`.

**Licenses.** The package is MIT like the library. `NOTICE.md` lists every part. Checked on the built package (the
list of its files): it has **no file of Microsoft's reference packs** and no assembly of Microsoft's Windows Desktop
runtime; the facades and our two assemblies carry Microsoft's assembly *names*, contain no Microsoft code and are not
signed ([BINARY-COMPAT.md, Legal note](BINARY-COMPAT.md#legal-note)). The package
*contains* `System.Drawing.Managed.dll`, where the library package only depends on `IceTeaGroup.SystemDrawing-NT`: SDM is MIT
licensed (`SystemDrawing-NT` 4.2.0-preview.1 on nuget.org; the branch builds carry the same LICENSE.txt), so it may be
redistributed with its license and notices.

**Published** by the `Publish` workflow (`.github/workflows/publish.yml`) with WinForms-NT and the same version.

Checked (`tests/binary-compat/run.sh --x11 --tool`): the package is built with a test version, installed with
`dotnet tool install IceTeaGroup.WinForms-NT.Runner --tool-path <temp> --add-source artifacts/packages --version <version>` (from
outside the repository: its `NuGet.config` maps package sources, which `--add-source` cannot be combined with), and
the installed `winforms-nt` is run from another working directory: `--version`, `--check`, CustomerDesk headless
with `--shot`, CustomerDesk on X11 (Xvfb) with the screen read back; the folder of `--output` runs CustomerDesk's
51-step script; then the tool is uninstalled and the temporary files, the test package and its copy in the NuGet
cache are deleted.
