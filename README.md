<p align="center">
<a href="https://winforms-nt.org"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/banner/banner-dark.svg"><img src="docs/images/banner/banner-light.svg" alt="WinForms-NT: your WinForms apps, on New Technology. Run the live demo in your browser, no install." width="100%"></picture></a>
<br>
<a href="https://winforms-nt.org"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/banner/demo-dark.svg"><img src="docs/images/banner/demo-light.svg" alt="Live demo" width="25%"></picture></a><a href="https://winforms-nt.org/gallery"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/banner/gallery-dark.svg"><img src="docs/images/banner/gallery-light.svg" alt="Gallery" width="25%"></picture></a><a href="https://winforms-nt.org/docs/"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/banner/docs-dark.svg"><img src="docs/images/banner/docs-light.svg" alt="Docs" width="25%"></picture></a><a href="https://winforms-nt.org/features#designer"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/banner/designer-dark.svg"><img src="docs/images/banner/designer-light.svg" alt="Designer" width="25%"></picture></a>
</p>

# WinForms-NT

**Website, samples and docs: [winforms-nt.org](https://winforms-nt.org)**

**Release date: January 12, 2027**

Windows Forms for Windows, macOS, Linux, Android, iOS and the browser (WebAssembly): the Windows Forms controls and
API, rewritten without any native operating system call or window message. Everything is C#; all drawing is done by
[System.Drawing.Managed](https://github.com/iceteagroup/System.Drawing.Managed) (SDM).

<p align="center">
<a href="https://winforms-nt.org"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/infographic/infographic-dark.svg"><img src="docs/images/infographic/infographic-light.svg" alt="WinForms-NT, New Technology for Windows Forms. The same API as .NET 10, with all 13,343 members, 44,109 of Microsoft's own test cases passing, and compiled Windows apps running unmodified on Linux. New ways to build: fluent C#, Reactor components, an MCP server for AI agents and a visual designer for Visual Studio, VS Code and Rider. Modern controls: charts, Kanban, planning, dashboards, chat and maps. Nine theme families. Its drawing engine draws a 4K window 3.3x as fast as GDI+. In any browser: as WebAssembly, or running on a server. Every platform: Windows, Linux, macOS, Android, iOS and the browser. Free and open source, MIT license." width="100%"></picture></a>
</p>

- **Target framework:** .NET, the plain netX.0 target framework (not netX.0-windows).
- **API:** source compatible with the System.Windows.Forms API of .NET. Members that only make sense with native
  windows (Handle, WndProc, Message, CreateParams, NativeWindow...) are kept and marked obsolete
  (WFNT0001).
- **Platforms:** a platform backend puts the managed surfaces on screen and delivers input. The controls never
  see it. Backends: Win32 (native Windows, the default there), AppKit (native macOS, the default there), Wayland
  (native Linux and FreeBSD Wayland sessions, the default there), X11 (native Linux and FreeBSD with an X
  display, XWayland included, the default there), SDL3 (the fallback everywhere), Android, iOS/iPadOS, the browser
  (WebAssembly, see [docs/WASM.md](docs/WASM.md)), remote (the application on a server, shown in a web browser:
  winforms-nt serve, see [docs/REMOTE.md](docs/REMOTE.md)), and Headless (tests, CI, server-side rendering).
  WINFORMS\_NT\_PLATFORM (Win32, Mac, Wayland, X11, Sdl, Remote, Headless... in any case, or a third-party
  backend's type) overrides the choice; headless is chosen only without a display
  ([docs/ARCHITECTURE.md](docs/ARCHITECTURE.md), "Choosing the platform").
- **Drop-in assembly:** the main assembly is named System.Windows.Forms, so a .NET application references it
  instead of the Windows-only Windows Desktop runtime. "NT" only remains in the project name, in the
  \*.NT.cs partial files and the NT/ folder (WinForms-NT code next to files kept close to dotnet/winforms, to make
  upstream merges easy), and in internal NT\* names.

Source code copied from [dotnet/winforms](https://github.com/dotnet/winforms) keeps its MIT license header.

![The Northwind dashboard sample on Windows](docs/images/northwind/windows-light-overview.png)

| macOS, dark | Linux | Browser |
|---|---|---|
| ![macOS](docs/images/northwind/macos-dark-overview.png) | ![Linux](docs/images/northwind/linux-light-orders.png) | ![Browser](docs/images/northwind/browser-light-dialog.png) |

| iPad | iPhone, dark | Android |
|---|---|---|
| ![iPad](docs/images/northwind/ipad-light-overview.png) | ![iPhone](docs/images/northwind/iphone-dark-overview.png) | ![Android](docs/images/northwind/android-light-orders.png) |

One code base, every platform: the Northwind dashboard sample (samples/NorthwindDashboard), in light and dark, on
Windows, macOS, Linux, iPad, iPhone, Android phones and tablets and in the browser. All the pictures:
[docs/NORTHWIND-SHOTS.md](docs/NORTHWIND-SHOTS.md).

## Designer

WinForms-NT comes with a brand new visual form designer for **Visual Studio**, **VS Code** (Windows, Linux and macOS)
and **Rider** (Windows, Linux and macOS). Download the extensions and the plugin from
[winforms-nt.org](https://winforms-nt.org). The designer is open source, also MIT licensed:
[github.com/iceteagroup/WinForms-NT-Designer](https://github.com/iceteagroup/WinForms-NT-Designer).

## Use it

The quickest start is the project templates: `dotnet new install IceTeaGroup.WinForms-NT.Templates`, then `dotnet new winforms-nt -n MyApp`
(add `--browser`, `--android`, `--ios`, `--ui markup` or `--theme windows11` as needed). The pack also has library, UI test, form,
user control, theme and PDF viewer templates; see [templates/README.md](templates/README.md).

WinForms-NT is one NuGet package, **IceTeaGroup.WinForms-NT** (the packages are published under the IceTeaGroup.* prefix on nuget.org,
formerly WinForms-NT, WinForms-NT.Runner and WinForms-NT.Templates). A project made by dotnet new winforms builds for Windows, macOS and
Linux with a package reference to it, a plain .NET target framework (net10.0, not net10.0-windows) and UseWindowsForms gone. The
version floats to the newest one unless you pin it:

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

```csharp
namespace WinFormsApp;

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new Form1());
    }
}
```

The package brings what Microsoft's Windows Forms SDK does, without Windows: the global usings System.Drawing and
System.Windows.Forms (with ImplicitUsings), and ApplicationConfiguration.Initialize() generated from
ApplicationHighDpiMode, ApplicationDefaultFont, ApplicationVisualStyles and ApplicationUseCompatibleTextRendering.

- **Android, iOS:** &lt;TargetFramework&gt;net10.0-android&lt;/TargetFramework&gt; (or net10.0-ios) with OutputType Exe, or
  both next to the desktop: &lt;TargetFrameworks&gt;net10.0;net10.0-android&lt;/TargetFrameworks&gt; and dotnet build -f
  net10.0-android. On the phone the main form comes from an activity derived from WinFormsActivity (iOS: an application delegate derived
  from WinFormsApplicationDelegate) instead of Main ([docs/MOBILE-NATIVE.md](docs/MOBILE-NATIVE.md)).
- **Browser:** the package is also an MSBuild project SDK, which makes the page for you: &lt;Project
  Sdk="IceTeaGroup.WinForms-NT/1.0.0-preview.21"&gt; (or Sdk="IceTeaGroup.WinForms-NT" with the version in global.json "msbuild-sdks"), add
  &lt;RuntimeIdentifier&gt;browser-wasm&lt;/RuntimeIdentifier&gt; and run dotnet publish -c Release:
  bin/Release/net10.0/publish/wwwroot is the page, for any static web server. The same Program.cs runs in Chrome
  and Edge; an async Task Main with await Application.RunAsync(new Form1()) runs in every browser. Needs the
  wasm-tools workload ([docs/WASM.md](docs/WASM.md)).
- **Linux web views:** WebBrowser and WebView2 need WebKitGTK 4.1 (Ubuntu, Debian:
  sudo apt install libwebkit2gtk-4.1-0; Fedora: webkit2gtk4.1; Arch: webkit2gtk-4.1). Without it the rest of the application runs; EnsureCoreWebView2Async throws
  WebView2RuntimeNotFoundException naming the missing library and the standard error says how to install it
  ([docs/WEBBROWSER.md](docs/WEBBROWSER.md)). NativeUI.WebViewSandbox = true runs web pages in WebKit's
  sandbox, off by default; Ubuntu 24.04 needs an AppArmor profile for it (same page).

The project SDK works for desktop and mobile projects too (&lt;Project Sdk="IceTeaGroup.WinForms-NT/1.0.0-preview.21"&gt;, no
PackageReference; WinExe becomes Exe on Android and iOS by itself). Details:
[docs/PACKAGING.md](docs/PACKAGING.md).

## Fluent markup

Forms can also be written as C# expressions, in the style of C# Markup, without a designer file: chained methods for
every property, collection and event of the controls (the modern ones included), grid cells, alignment, bindings to a
data context, styles and themes, in the namespace System.Windows.Forms.Markup. WPF NT and MAUI NT have the same
methods. See [docs/MARKUP.md](docs/MARKUP.md) and samples/FluentMarkup.

```csharp
new TableLayoutPanel()
    .DockFill()
    .Columns(Auto, Star)
    .Children(
        new Label().Text("Name").Cell(0, 0).CenterVertical(),
        new TextBox().Bind(nameof(Customer.Name)).Cell(0, 1).FillHorizontal())
    .DataContext(customer);
```

## Designs in XAML

The design of a form can be written in `Form1.Designer.xaml`, embedded and nested under the form, instead of the code of
InitializeComponent, with visual inheritance between forms of either kind. See [docs/XAML.md](docs/XAML.md).

## Layout

| Path | Content |
|---|---|
| src/System.Windows.Forms | The controls (namespace System.Windows.Forms), including the modern controls in Modern/ ([docs/MODERN.md](docs/MODERN.md)), data binding ([docs/DATABINDING.md](docs/DATABINDING.md)), the DataRepeater ([docs/DATAREPEATER.md](docs/DATAREPEATER.md)) and the managed rich text editor ([docs/RICHTEXTBOX.md](docs/RICHTEXTBOX.md)), audio and video (MediaPlayer, MediaPlayerView: captions, streams, tracks, system media controls, picture in picture; [docs/MEDIA.md](docs/MEDIA.md)), CSS-style animations of controls and windows (System.Windows.Forms.Animation, [docs/ANIMATIONS.md](docs/ANIMATIONS.md)), fluent markup (System.Windows.Forms.Markup, [docs/MARKUP.md](docs/MARKUP.md)), the window manager, the theme engine, the headless platform |
| src/System.Windows.Forms.Suite | The add-on package IceTeaGroup.WinForms-NT.Suite: DockWorkspace, tool panes and documents that the user arranges, TreeDataGrid, a tree with columns, and LookupBox, a field with a list that is searched: see [docs/SUITE.md](docs/SUITE.md) |
| src/System.Windows.Forms.Design | The type editors of the PropertyGrid, as dotnet/winforms' System.Windows.Forms.Design: see [docs/DESIGNER.md](docs/DESIGNER.md) |
| src/System.Windows.Forms.Win32 | The native Windows platform (Win32, GDI, IMM32, OLE), see [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md#win32-backend) |
| src/System.Windows.Forms.X11 | The native X11 platform (Xlib, MIT-SHM, XInput 2, XIM, RandR, selections, XDND, StatusNotifierItem tray), see [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md#x11-backend) |
| src/System.Windows.Forms.Wayland | The native Wayland platform (xdg-shell toplevels and popups, wl_shm, fractional scales, xkbcommon keys, text-input v3, touch and tablets, cursor shapes, the clipboard, PRIMARY selection and drag and drop, screen capture, the StatusNotifierItem tray), see [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md#wayland-backend) |
| src/System.Windows.Forms.Sdl | The SDL3 desktop platform (the fallback) |
| src/Shared/Linux | Linux code compiled into the three Linux backends (Wayland, X11, SDL3): the AT-SPI2 bridge (screen readers) and its D-Bus client, the GStreamer media backend |
| src/Shared/Apple | The AVFoundation media backend, compiled into the macOS and iOS backends |
| src/System.Windows.Forms.Mac | The native macOS platform (AppKit), see [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md#macos-backend-appkit) |
| src/System.Windows.Forms.Android | The Android platform (WinFormsActivity) |
| src/System.Windows.Forms.Browser | The browser platform (WebAssembly): canvases in a page, DOM input, modal loops through JSPI or the asynchronous API, see [docs/WASM.md](docs/WASM.md) |
| src/System.Windows.Forms.Remote | The remote platform: the application on a server, shown in a web browser over a WebSocket (client/: the page and its scripts; Transport/: the HTTP, the frames, the keys of the pages), served to many browsers by winforms-nt serve, Windows builds included; see [docs/REMOTE.md](docs/REMOTE.md) |
| src/System.Windows.Forms.iOS | The iOS/iPadOS platform (WinFormsApplicationDelegate), see [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md#ios) |
| src/System.Windows.Forms.WebView.\* | WebBrowser engines: Linux (WebKitGTK), Windows (WebView2), macOS (WKWebView); Android and iOS host their system web views in their backends; see [docs/WEBBROWSER.md](docs/WEBBROWSER.md) |
| src/System.Windows.Forms.WebView2 | The WebView2 control, source compatible with Microsoft's Microsoft.Web.WebView2.WinForms/Core API, on the same engines, see [docs/WEBVIEW2.md](docs/WEBVIEW2.md) |
| tests/System.Windows.Forms.Tests | Headless tests (they write screenshots under bin/.../screenshots) |
| tests/System.Windows.Forms.Win32.Tests | Win32 backend tests (platform-neutral parts everywhere, real windows on Windows) |
| tests/System.Windows.Forms.UpstreamTests | dotnet/winforms' own unit tests run against WinForms-NT, see [docs/HARDENING.md](docs/HARDENING.md) |
| samples/AllControls | Every public control and component in one window: large generated data sets, dynamic actions, headless screenshots and a smoke run (see below) |
| samples/AnimatedDialog | A sign-in dialog in which everything that moves is an animation: the window opening, shaking and closing, the controls, the avatar's ring that turns into a check mark: [docs/ANIMATIONS.md](docs/ANIMATIONS.md) |
| samples/FluentMarkup | A customer editor and a small dashboard written in fluent markup: layout, bindings, styles, themes and the modern controls in one expression, no designer file: [docs/MARKUP.md](docs/MARKUP.md) |
| samples/ThemeGallery | One page of controls in every built-in theme, with a theme picker; --shots renders them all headless: [docs/THEME-GALLERY.md](docs/THEME-GALLERY.md) |
| samples/ThemeBuilder | A theme editor: a built-in base theme plus overrides (palette, metrics, fonts, animations, parts), with a live preview of every control, saved as a theme file: [docs/THEME-BUILDER.md](docs/THEME-BUILDER.md) |
| samples/Gallery, samples/Gallery.Android, samples/Gallery.iOS | A sample application (desktop, Android, iOS), with a media player demo playing the generated clips of samples/Media |
| samples/Gallery.Browser, samples/AllControls.Browser, samples/NorthwindDashboard.Browser | The Gallery, AllControls and the Northwind dashboard in a web page (WebAssembly, AOT or interpreter); tools/browser: publish, serve and the headless-browser smoke tests |
| samples/OxyPlot.Browser | OxyPlot's Windows Forms example browser in a web page, OxyPlot's sources compiled unchanged from a git submodule (git submodule update --init samples/OxyPlot.Browser/oxyplot; not in the solution) |
| samples/NorthwindDashboard, samples/NorthwindDashboard.Android, samples/NorthwindDashboard.iOS, samples/NorthwindDashboard.Browser | The Wisej.NET Northwind dashboard rebuilt with the modern controls (desktop, Android, iOS, browser), light and dark; the same screens on every platform: [docs/NORTHWIND-SHOTS.md](docs/NORTHWIND-SHOTS.md) (tools/shots, the Screenshots workflow) |
| samples/RelayCrm | The Relay CRM of [MatteoITG/Modernization-Test](https://github.com/MatteoITG/Modernization-Test) (its Wisej.NET 4.2 version) rebuilt with the standard and the modern controls: every page and dialog, the same data and logic, light and dark: [samples/RelayCrm/README.md](samples/RelayCrm/README.md) |
| samples/WebBrowserDemo | WebBrowser with the script bridge |
| samples/WebView2Demo | The WebView2 control used as with Microsoft's package (messages, host objects, capture) |
| tools/winforms-nt, tools/binary-compat, tests/binary-compat | winforms-nt, the runner of compiled Windows Forms applications (the .NET tool package IceTeaGroup.WinForms-NT.Runner, built by tools/pack-runner.sh): the launcher, the facade generator and API diff tool, the compat directory, and the sample applications with their scripted runs. Outside WinFormsNT.slnx (they need Microsoft's reference assemblies, downloaded by tools/binary-compat/fetch-refpacks.sh). User guide: [docs/RUNNER.md](docs/RUNNER.md); design: [docs/BINARY-COMPAT.md](docs/BINARY-COMPAT.md) |
| tools/winforms-nt/Serve, tests/remote | winforms-nt serve, the broker of the remote backend (the page, one process per browser on a Unix domain socket, sessions that survive a lost connection, the token, TLS, limits), and its end-to-end tests (AllControls, drops, web views, keys, an unmodified Windows build; Playwright): [docs/REMOTE.md](docs/REMOTE.md) |
| src/System.Windows.Forms.Mcp, tests/mcp | The MCP agent inside WinForms-NT and its protocol: an AI agent (or winforms-nt mcp on the command line) sees and drives running applications on every backend, headless included: windows, control trees, properties, screenshots, mouse and keyboard, dialogs, exceptions, scripts. Design and use: [docs/MCP.md](docs/MCP.md) |
| tools | Porting tools (see [docs/PORTING.md](docs/PORTING.md)); tools/ios: the iOS simulator smoke run of CI; tools/markup-gen.sh: regenerates the generated fluent markup methods ([docs/MARKUP.md](docs/MARKUP.md)) |

## In the browser (WebAssembly)

WinForms-NT also runs in a web page, compiled to WebAssembly ([docs/WASM.md](docs/WASM.md)). An
unmodified application (Application.Run, ShowDialog, MessageBox.Show) runs in Chrome and Edge 137 and later; one
written with the asynchronous calls (await Application.RunAsync(form), await dialog.ShowDialogAsync(),
await MessageBox.ShowAsync(...)) runs in every browser and, unchanged, on the desktop and on phones:

```bash
dotnet workload install wasm-tools
tools/browser/publish.sh samples/AllControls.Browser aot /tmp/allcontrols   # or interp (faster build, slower run)
tools/browser/serve.py /tmp/allcontrols/wwwroot 8090                        # open http://127.0.0.1:8090/ in Chrome or Edge
# Windows without Python: dotnet tool install -g dotnet-serve, then dotnet serve -d <wwwroot> -p 8080 -b (docs/WASM.md)
tools/browser/smoke.sh                                                      # headless-browser smoke tests (Playwright)
```

An application of your own builds its page with the project SDK and &lt;RuntimeIdentifier&gt;browser-wasm&lt;/RuntimeIdentifier&gt;
([Use it](#use-it)). OxyPlot's Windows Forms example browser runs there too, its sources compiled unchanged from a submodule: [samples/OxyPlot.Browser](samples/OxyPlot.Browser/README.md).

![The Northwind dashboard in Chromium, compiled to WebAssembly (dark theme)](docs/images/northwind/browser-dark-overview.png)

## On a server, shown in a browser

The remote backend runs the application on a server, unchanged, one process per browser, and shows it in a web page:
the page gets the pixels of its windows and sends back the mouse, the keyboard, IME text, touch, the clipboard and
files ([docs/REMOTE.md](docs/REMOTE.md)). Modal dialogs work as on the desktop, and a browser that reloads comes back
to its running instance. winforms-nt serve serves compiled Windows builds and WinForms-NT applications alike:

```bash
winforms-nt serve path/to/App.exe                       # http://127.0.0.1:8080/: every browser gets its own instance
winforms-nt serve --host 0.0.0.0 --token auto --cert site.pfx path/to/App.dll
tests/remote/run.sh                                     # the end-to-end tests (Playwright and Chromium)
```

## Build

```bash
git clone https://github.com/iceteagroup/WinForms-NT
dotnet test tests/System.Windows.Forms.Tests
dotnet test tests/System.Windows.Forms.Win32.Tests
bash tools/upstream-tests/sync.sh && dotnet test tests/System.Windows.Forms.UpstreamTests
dotnet run --project samples/Gallery
```

Solutions:

- WinFormsNT.slnx: the libraries, tests and desktop samples. It needs no mobile workload (CI builds it).
- WinFormsNT.Mobile.slnx: the iOS and Android libraries and samples. It needs the ios and android workloads; in
  Visual Studio on Windows, pair with a Mac to build for iOS. Open this one for the mobile samples: Visual Studio
  restores only the projects of the open solution (otherwise NU1105).

**All controls.** samples/AllControls puts every public control and component of WinForms-NT in one window
(Win32, macOS, X11, SDL3 and headless): a TabControl of 18 pages, each built on its first selection, with seeded data
sets (10,000 bound orders and a million virtual rows in DataGridView, 100,000 virtual ListView items, thousands of tree
nodes, AutoComplete entries, cards, tasks and appointments) and dynamic actions everywhere (add, remove, move, edit,
filter, sort, undo, live timers), a theme switcher, a right-to-left toggle, a command palette (Ctrl+K) and a status
strip with the counts of the page. Not included: the abstract base classes and the obsolete .NET Framework controls
(DataGrid, StatusBar, ToolBar, MainMenu, ContextMenu), which throw PlatformNotSupportedException as upstream.

```bash
dotnet run --project samples/AllControls                     # the desktop backend of the platform
WINFORMS_NT_PLATFORM=headless dotnet run --project samples/AllControls -- --shot docs/images/allcontrols [--scale 1.5]
WINFORMS_NT_PLATFORM=headless dotnet run --project samples/AllControls -- --smoke   # exit code 1 on failure
dotnet run --project samples/AllControls -- --theme windows11-dark --rtl --tab 4 --small
```

| Tab | Content |
|---|---|
| Buttons & Input | Button (every FlatStyle, images), CheckBox, RadioButton, NumericUpDown, DomainUpDown, TrackBar, ProgressBar, HScrollBar/VScrollBar, Label, LinkLabel, ToolTip, Enabled/Visible toggles |
| Text | TextBox (every mode, AutoComplete over 3,600 entries), MaskedTextBox, RichTextBox with a long formatted RTF document (find, bold, undo, toolbar, zoom) |
| Lists & Combos | ListBox (5,000 owner-drawn items: filter, sort, add, remove, move), CheckedListBox, multi-column ListBox, ComboBox in every style |
| ListView | 3,000 files in every view with groups, sorting, check boxes, label editing, added columns; a virtual list of 100,000 items |
| DataGridView | 10,000 orders in a DataTable through a BindingSource and BindingNavigator (every column type, filters, validation, computed columns, revert); 1,000,000 virtual rows; the modern columns |
| Trees | A lazy organization tree of 3,000 people (check boxes, drag and drop, search), an endless lazy folder tree, a Splitter |
| Data binding | Master/detail BindingSources, formatted and parsed simple bindings, IEditableObject undo, ErrorProvider, PropertyGrid, ComponentEditorForm |
| DataRepeater | The 5,000 people of a BindingSource as items cloned from a template of bound controls (BindingNavigator, add, delete, horizontal list, headers, highlight; a button per item); a virtual list of 1,000,000 rows |
| Containers & Layout | FlowLayoutPanel, TableLayoutPanel, nested SplitContainers, Splitter, Panel (AutoScroll, Anchor, limits), GroupBox, nested TabControls (every alignment and appearance), a UserControl |
| Menus & Toolbars | ToolStripContainer with MenuStrip, ToolStrips (every item type, overflow), StatusStrip, ContextMenuStrip, a ToolStripDropDown hosting a MonthCalendar |
| Date & Time | MonthCalendar, DateTimePicker in every format, a live clock, a countdown Timer, world clocks |
| Modern: Visual | KpiPanel, SegmentedButton, ChartView (every chart type, live data), MeterBar, RadialGauge, Sparkline, HeatmapCalendar, ChipLabel, ChipGroup, Avatar, AvatarGroup, EmptyState |
| Modern: Workflow | Stepper, ApprovalTrail, Timeline, ActionCard, ActionCardList (2,000 cards), QueryBuilder over 5,000 deals, DiffViewer, DropZone, CommandPalette |
| Modern: Planning | KanbanBoard, GanttView, SchedulerView, OrgChart, MapView |
| Modern: Chat | ChatBox (a scripted conversation with replies that arrive piece by piece, tools, attachments, suggestions, a chart and an approval card in messages, older messages, JSON), MarkdownView beside an editor, HtmlView with a style sheet |
| Media, Web & Images | MediaPlayerView, MediaPlayer, WebBrowser, WebView2, PictureBox in every size mode, ImageList |
| Dialogs & Components | Common dialogs, MessageBox, TaskDialog, ThreadExceptionDialog, a modal form, ErrorProvider, HelpProvider, ToolTip, NotifyIcon, Timer, BackgroundWorker, Animator, MDI, WindowChrome, a tool window |
| Printing | PrintPreviewControl with a multi-page report, PrintDialog, PageSetupDialog, PrintPreviewDialog |

![AllControls: the DataGridView tab (headless)](docs/images/allcontrols/datagridview.png)

**Animations.** Controls, forms, menus and tooltips animate like CSS: panel.Animate("fade-in 300ms ease-out"),
button.Animate(Animations.Shake), sidebar.AnimateTo("Width", 0, TimeSpan.FromMilliseconds(250)), @keyframes
rules, lists of animations, an Animator extender for the designer (show, hide, hover, click animations), the opening
and closing animations of the windows of each theme (Windows 11, macOS, GNOME, Material, iOS), frames paced by the
display and the system's reduce motion setting; see [docs/ANIMATIONS.md](docs/ANIMATIONS.md).

**Materials.** toolStrip.Material = new GlassMaterial() makes a toolbar, a button or a panel of glass that blurs and bends
what is behind it, and turns light or dark with it. FrostedGlassMaterial, MetalMaterial, WoodMaterial and others work the same
way, and Nt.Material="Glass" in XAML; see [docs/MATERIALS.md](docs/MATERIALS.md).

**Custom title bars.** form.WindowChrome = new WindowChrome { CaptionHeight = 40 } extends the client area over the
caption and borders as WPF's WindowChrome: tabs, a search box or a toolbar in the title bar
(WindowChrome.SetIsHitTestVisibleInChrome), the theme's caption buttons, border and rounded corners drawn over the
content, native moving, resizing, Aero Snap and snap layouts; SystemCommands for the application's own caption
buttons; see [docs/WINDOWCHROME.md](docs/WINDOWCHROME.md).

**Running compiled applications: winforms-nt.** The runner starts a Windows Forms application compiled for
Windows (net6.0-windows and later, .dll or .exe, C# or Visual Basic), unmodified, on WinForms-NT:

```bash
dotnet tool install -g IceTeaGroup.WinForms-NT.Runner --prerelease   # the command is winforms-nt
winforms-nt run path/to/App.exe                          # run it
winforms-nt run --check path/to/App.exe                  # what it needs that is missing (P/Invokes into Windows...), without running it
winforms-nt run --shot app.png path/to/App.exe           # a picture of its windows, also without a display
```

The application binds to WinForms-NT's System.Windows.Forms, and through generated type-forwarding facades to SDM
for System.Drawing.Common. The user guide is [docs/RUNNER.md](docs/RUNNER.md): installing, every option, the
script language of unattended runs, what works and what does not (P/Invoke into Windows libraries, window messages,
COM, WPF), troubleshooting, use in CI. How it works, the API diff against Microsoft's assemblies and the
applications that were run are in [docs/BINARY-COMPAT.md](docs/BINARY-COMPAT.md). Tested on Linux (headless and
X11); macOS and Windows not yet.

![OxyPlot's Windows Forms example browser, built for Windows (net8.0-windows), running unmodified on Linux](docs/images/binary-compat/oxyplot-runner-heatmap.png)

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for how it works, [docs/STATUS.md](docs/STATUS.md) for what is
ported and [docs/LOCALIZATION.md](docs/LOCALIZATION.md) for the languages and how applications localize.

## The NT family

| Project | What it is | Website | Source |
|---|---|---|---|
| SystemDrawing-NT | System.Drawing, fully managed: the drawing engine under the other three | [systemdrawing-nt.org](https://systemdrawing-nt.org) | [iceteagroup/System.Drawing.Managed](https://github.com/iceteagroup/System.Drawing.Managed) |
| **WinForms-NT** (this repository) | Windows Forms on every platform | [winforms-nt.org](https://winforms-nt.org) | [iceteagroup/WinForms-NT](https://github.com/iceteagroup/WinForms-NT) |
| WPF-NT | WPF on every platform | [wpf-nt.org](https://wpf-nt.org) | [iceteagroup/WPF-NT](https://github.com/iceteagroup/WPF-NT) |
| MAUI-NT | .NET MAUI on every platform, every control drawn | [maui-nt.org](https://maui-nt.org) | [iceteagroup/MAUI-NT](https://github.com/iceteagroup/MAUI-NT) |

Tools for each framework:

| | WinForms-NT | WPF-NT | MAUI-NT |
|---|---|---|---|
| Visual designer | [WinForms-NT-Designer](https://github.com/iceteagroup/WinForms-NT-Designer) | [WPF-NT-Designer](https://github.com/iceteagroup/WPF-NT-Designer) | [MAUI-NT-Designer](https://github.com/iceteagroup/MAUI-NT-Designer) |
| PDF viewer | [WinForms-NT.PdfViewer](https://github.com/iceteagroup/WinForms-NT.PdfViewer) | [WPF-NT.PdfViewer](https://github.com/iceteagroup/WPF-NT.PdfViewer) | [MAUI-NT.PdfViewer](https://github.com/iceteagroup/MAUI-NT.PdfViewer) |

Benchmarks of the drawing engine: [SDM-Benchmarks](https://github.com/iceteagroup/SDM-Benchmarks).

## Authors

Created by **Gianluca Pivato** ([Ice Tea Group](https://iceteagroup.com)), developed together with **Claude**
(Anthropic's AI model). See [AUTHORS.md](AUTHORS.md).

## License

MIT, Copyright (c) Ice Tea Group LLC: see [LICENSE.txt](LICENSE.txt). Source code copied from
[dotnet/winforms](https://github.com/dotnet/winforms) keeps its MIT license header; third-party notices are in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
