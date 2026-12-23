[![WinForms-NT: your WinForms apps, on New Technology. Run the live demo in your browser, no install.](https://raw.githubusercontent.com/iceteagroup/WinForms-NT/main/docs/images/banner/banner-dark.svg)](https://winforms-nt.org)

[Live demo](https://winforms-nt.org) · [Gallery](https://winforms-nt.org/gallery) · [Docs](https://winforms-nt.org/docs/) · [Designer](https://winforms-nt.org/features#designer)

# WinForms-NT

**Website, samples and docs: [winforms-nt.org](https://winforms-nt.org)**

**Windows Forms for .NET, everywhere.** The System.Windows.Forms API you know, on **Windows, macOS, Linux,
Android, iOS and in the browser (WebAssembly)**. Every control is drawn by WinForms-NT itself with
System.Drawing.Managed: no native Windows controls, no GDI+, the same look and behaviour on every platform.

![The Northwind dashboard sample on Windows](../docs/images/northwind/windows-light-overview.png)

| macOS, dark | Linux | Browser |
|---|---|---|
| ![macOS](../docs/images/northwind/macos-dark-overview.png) | ![Linux](../docs/images/northwind/linux-light-orders.png) | ![Browser](../docs/images/northwind/browser-light-dialog.png) |

| iPad | iPhone, dark | Android |
|---|---|---|
| ![iPad](../docs/images/northwind/ipad-light-overview.png) | ![iPhone](../docs/images/northwind/iphone-dark-overview.png) | ![Android](../docs/images/northwind/android-light-orders.png) |

The same application, one code base, on every platform: the Northwind dashboard sample.

- **Your code, unchanged in most cases:** forms, controls, layout, data binding, the designer's InitializeComponent,
  dialogs, menus, printing.
- **Native windows on each platform:** Win32 on Windows, AppKit on macOS, Wayland and X11 on
  Linux, Android and iOS/iPadOS apps, and a page in the browser.
- **Modern look:** themes (Windows 11, macOS, GNOME, Material, iOS, Bootstrap, React, classic, light and dark), HiDPI,
  touch with fling scrolling, right to left, accessibility.
- **Beyond the classic controls:** RichTextBox with RTF and HTML, WebBrowser on the system web engine (WebView2,
  WKWebView, WebKitGTK), media player, CSS-style animations, custom window chrome, and the Wisej.NET modern controls
  (charts, gauges, kanban, gantt, scheduler...).

## Quick start

A project made by dotnet new winforms needs three changes: a package reference to WinForms-NT (the version floats to
the newest one unless you pin it), net10.0 instead of net10.0-windows, and no UseWindowsForms:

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
        ApplicationConfiguration.Initialize();   // generated from ApplicationHighDpiMode, ApplicationDefaultFont...
        Application.Run(new Form1());
    }
}
```

dotnet run opens the same window on Windows, macOS and Linux: one build, the platform is chosen at run time
(WINFORMS\_NT\_PLATFORM=Win32, Mac, Wayland, X11, Sdl, Remote or Headless, in any case, overrides it; an application missing its
backend DLL fails with the name of the DLL to ship instead of running without windows). The package adds the global usings
System.Drawing and System.Windows.Forms and generates ApplicationConfiguration, as Microsoft's Windows Forms SDK does.

- **Android, iOS:** net10.0-android or net10.0-ios with OutputType Exe (or &lt;TargetFrameworks&gt;net10.0;net10.0-android&lt;/TargetFrameworks&gt;),
  with an activity derived from WinFormsActivity (iOS: WinFormsApplicationDelegate) that returns the main form.
- **Browser:** use the package as the project's MSBuild SDK, which makes the page: &lt;Project
  Sdk="IceTeaGroup.WinForms-NT/1.0.0-preview.21"&gt; (or Sdk="IceTeaGroup.WinForms-NT" and { "msbuild-sdks": { "IceTeaGroup.WinForms-NT": "1.0.0-preview.21" } }
  in global.json) with &lt;RuntimeIdentifier&gt;browser-wasm&lt;/RuntimeIdentifier&gt;; dotnet publish -c Release writes
  the page to bin/Release/net10.0/publish/wwwroot. The same Main runs in Chrome and Edge; await
  Application.RunAsync(new Form1()) in an async Task Main runs in every browser. Needs the wasm-tools workload.

**Or as the project SDK** for any project: &lt;Project Sdk="IceTeaGroup.WinForms-NT/1.0.0-preview.21"&gt; and no PackageReference
(WinExe becomes Exe on Android and iOS by itself).

## Platforms

| Platform | Project | Notes |
|---|---|---|
| Windows | net10.0 | Win32 windows |
| macOS | net10.0 | AppKit windows |
| Linux | net10.0 | Wayland on Wayland sessions, X11 on X sessions (also under XWayland); SDL3 is the fallback. WebBrowser needs WebKitGTK 6.0 |
| Android | net10.0-android | derive the activity from WinFormsActivity |
| iOS, iPadOS | net10.0-ios | derive the application delegate from WinFormsApplicationDelegate |
| Browser | net10.0 and &lt;RuntimeIdentifier&gt;browser-wasm&lt;/RuntimeIdentifier&gt; | the wasm-tools workload; the main form is the page |
| Headless | net10.0 | no display: screenshots and scripted input, for tests and servers |

**In the browser**, Chrome and Edge 137+ run the usual blocking calls (Application.Run, ShowDialog,
MessageBox.Show); other browsers need their asynchronous forms (Application.RunAsync, ShowDialogAsync,
MessageBox.ShowAsync), which work on every platform.

## Designer

WinForms-NT comes with a brand new visual form designer for **Visual Studio**, **VS Code** (Windows, Linux and macOS)
and **Rider** (Windows, Linux and macOS). Download the extensions and the plugin from
[winforms-nt.org](https://winforms-nt.org). The designer is open source, also MIT licensed:
[github.com/iceteagroup/WinForms-NT-Designer](https://github.com/iceteagroup/WinForms-NT-Designer).

## Run a compiled Windows Forms application

The companion tool **IceTeaGroup.WinForms-NT.Runner** runs an application compiled for Windows (net6.0-windows ...
net10.0-windows), unmodified, on Linux, macOS and Windows:

```
dotnet tool install -g IceTeaGroup.WinForms-NT.Runner --prerelease
winforms-nt run path/to/App.exe
```

## License and credits

MIT license. Copyright (c) Ice Tea Group LLC. Large parts come from
[dotnet/winforms](https://github.com/dotnet/winforms) (MIT, .NET Foundation and Contributors); third-party notices are
in the package (THIRD-PARTY-NOTICES.md).

Created by Gianluca Pivato (Ice Tea Group), developed together with Claude (Anthropic's AI model).
