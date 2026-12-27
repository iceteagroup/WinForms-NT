[![WinForms-NT: your WinForms apps, on New Technology. Run the live demo in your browser, no install.](https://raw.githubusercontent.com/iceteagroup/WinForms-NT/main/docs/images/banner/banner-dark.svg)](https://winforms-nt.org)

[Live demo](https://winforms-nt.org) · [Gallery](https://winforms-nt.org/gallery) · [Docs](https://winforms-nt.org/docs/) · [Designer](https://winforms-nt.org/features#designer)

# IceTeaGroup.WinForms-NT.Templates

`dotnet new` project and item templates for WinForms NT. One pack holds every template for the stack; Visual Studio, VS Code (C# Dev Kit) and Rider read the same templates from the .NET template engine.

## Install

```sh
dotnet new install IceTeaGroup.WinForms-NT.Templates            # latest
dotnet new install IceTeaGroup.WinForms-NT.Templates::1.0.0-preview.21
dotnet new uninstall IceTeaGroup.WinForms-NT.Templates
```

## Project templates

| Short name | Template | Description |
|---|---|---|
| `winforms-nt` | WinForms NT App | A Windows Forms application for WinForms-NT: one project for Windows, macOS and Linux, with optional Android, iOS and browser (WebAssembly) targets, a theme, MCP for AI agents and fluent markup. |
| `winforms-nt-controllib` | WinForms NT Control Library | A library of user controls for WinForms NT apps; its controls show in the WinForms NT designer's toolbox. |
| `winforms-nt-lib` | WinForms NT Class Library | A class library that references WinForms-NT: forms, controls and code shared by WinForms NT apps. |
| `winforms-nt-test` | WinForms NT UI Tests | An xUnit project that runs WinForms NT forms on the headless platform (HeadlessApp): clicks, typing, assertions and screenshots, on any machine. |

## Item templates

Run item templates inside a project folder; they pick up the project's root namespace.

| Short name | Template | Description |
|---|---|---|
| `winforms-nt-component` | WinForms NT Component | A component (Component1.cs, Component1.Designer.cs): a non-visual part that sits in the designer's component tray. |
| `winforms-nt-dialog` | WinForms NT Dialog | A modal dialog with OK and Cancel (AcceptButton, CancelButton, fixed border), shown with ShowDialog(owner). |
| `winforms-nt-form` | WinForms NT Form | A form (Form1.cs, Form1.Designer.cs, Form1.resx) that opens in the WinForms NT designer. |
| `winforms-nt-inheritedform` | WinForms NT Inherited Form | A form that inherits from another form of the project, its references or its packages (`--base`): it starts with the base form's controls and opens in the WinForms NT designer. |
| `winforms-nt-inheritedusercontrol` | WinForms NT Inherited User Control | A user control that inherits from another one of the project, its references or its packages (`--base`): it starts with the base control's controls and opens in the WinForms NT designer. |
| `winforms-nt-markupform` | WinForms NT Markup Form | A form written in fluent markup (System.Windows.Forms.Markup): layout, bindings and handlers in one C# expression, no designer file. |
| `winforms-nt-pdfform` | WinForms NT PDF Viewer Form | A form with the WinForms NT PDF viewer (view, annotate, fill and sign): adds the IceTeaGroup.WinForms-NT.PdfViewer package. |
| `winforms-nt-theme` | WinForms NT Theme | A theme file (Themes/Theme1.json) built on a WinForms NT theme: palette and metrics, applied with Application.SetTheme("Themes/Theme1.json") and editable in the Theme Builder. |
| `winforms-nt-usercontrol` | WinForms NT User Control | A user control (UserControl1.cs, .Designer.cs, .resx) that opens in the WinForms NT designer. |

The two inherited items need `--base`, the full type name of the form or user control to inherit from:

```sh
dotnet new winforms-nt-inheritedform -n CustomerForm --base MyApp.BaseForm
dotnet new winforms-nt-inheritedusercontrol -n AddressControl --base MyApp.BaseControl
```

The form, the user control and the two inherited items take `--design xaml`: the design is written in Form1.Designer.xaml, embedded and nested under the form, instead of the code of the designer file ([docs/XAML.md](../docs/XAML.md)).

```sh
dotnet new winforms-nt-form -n CustomerForm --design xaml
```

In the IDEs the WinForms NT designer lists the forms and user controls to choose from: WinForms NT: New Item... in VS Code, Add New Item in Visual Studio (its own two items: this pack's are hidden there, since they would ask for no base class), and Add WinForms NT Inherited Form... on the solution explorer's menu in Rider.

## App options

```sh
dotnet new winforms-nt -n MyApp
dotnet new winforms-nt -n MyApp --ui markup --browser
dotnet new winforms-nt -n MyApp --android --ios --reference sdk
```

| Option | Values | Default |
|---|---|---|
| `--theme` | `default` (the platform theme), or a built-in theme such as `windows11`, `macos`, `gnome`, `bootstrap`, `dark` | `default` |
| `--ui` | `designer` (Form + .Designer.cs + .resx, editable in the designer) or `markup` (fluent C# markup, no designer file) | `designer` |
| `--code` | how the designer file's InitializeComponent is written: `modern` (target-typed `new()`: `okButton = new();`, `Location = new(12, 12)`) or `classic` (the type after every `new`, as Visual Studio writes it: `new Button()`, `new Point(12, 12)`). The WinForms NT designer reads both | `modern` |
| `--mcp` | `debug` calls `Application.EnableMcp()` in Debug builds only, `always` in every build, `off` never | `debug` |
| `--android`, `--ios`, `--browser` | add the platform head (Android and iOS are target frameworks of the app; browser is a separate WebAssembly project) | off |
| `--reference` | `package` (a PackageReference to the WinForms NT package) or `sdk` (an MSBuild project SDK `IceTeaGroup.WinForms-NT/<version>`) | `package` |
| `--nt-version` | the NT package version, or `float` for the newest prerelease (`*-*`) | `float`; `--reference sdk` needs an exact version and takes the one this pack was built with |
| `--no-restore` | skip the restore after creating | off |

Library and test templates take `--reference`, `--nt-version` and `--no-restore`; the control library also takes `--code`. The form, dialog and user control item templates take `--code` too (`dotnet new winforms-nt-form -n CustomerForm --code classic`). An IDE dialog that shows no template options (an Add New Item dialog may not) creates the default, `modern`; the component template has no code that `--code` changes. The Visual Basic templates are unchanged. The test template also takes `--app <path to .csproj>` to reference the app under test.

Every app includes `Properties/launchSettings.json` with profiles for the normal run, headless with MCP on, remote (browser) and MCP on, using `WINFORMS_NT_PLATFORM`, `WINFORMS_NT_MCP`, `WINFORMS_NT_REMOTE`. It also includes `.mcp.json` so AI agents can drive the running app (`winforms-nt`) and look up the documentation (`winforms-nt-docs`, https://winforms-nt.org/mcp), and `global.json` pinning the .NET SDK.

Every Visual Basic project also includes `.vscode/settings.json` with `"debug.allowBreakpointsEverywhere": true`: VS Code allows breakpoints only in the languages a debugger extension names, and the C# extension names C# only, so this lets breakpoints be set in the project's `.vb` files.

## Visual Basic

Every template also comes in Visual Basic: pass `-lang VB`. The VB versions share the C# templates' short names and group identities, with the language tag VB, so the IDEs offer them for Visual Basic.

```sh
dotnet new winforms-nt -lang VB -n MyApp
dotnet new winforms-nt-form -lang VB -n CustomerForm
```

- The VB app is a desktop app (Windows, macOS, Linux): it has no `--android`, `--ios` or `--browser`, because the WinForms NT project SDK generates the browser entry point and the phone platforms in C# only. It takes the other options.
- Forms, dialogs and user controls are `.vb` + `.Designer.vb` + `.resx`, events wired with `Handles`, the root namespace not written in the files, as Visual Studio writes them; the WinForms NT designer opens them.
- `Application.EnableMcp()` is a C# extension member, so VB calls it as `ApplicationMcpExtensions.EnableMcp()`; `Program.vb` sets up the application with `Application.SetHighDpiMode`, `EnableVisualStyles` and `SetCompatibleTextRenderingDefault` (`ApplicationConfiguration.Initialize()` is generated for C# only).
- Fluent markup: Visual Basic picks a property over an extension method of the same name (`.Text("x")` reads the `Text` property), so the VB markup forms set properties in `With { }` and chain the markup methods that are not properties (`Cell`, `Columns`, `Rows`, `Children`, `OnClick`, `DockFill`...).

## Versioning

The pack is released with WinForms NT, under the same version number. Each pack is stamped at build time with the WinForms NT version it was tested against, but new projects are not pinned to it: they reference the newest version, prereleases included (`*-*`). Only `--reference sdk` writes the stamped version, in `global.json`, because an MSBuild project SDK needs an exact one. Pass `--nt-version <version>` to pin a project to a version. A pack built without a version takes the newest on nuget.org.

## Build and test

```sh
dotnet pack templates/WinForms-NT.Templates.csproj -c Release -p:Version=<pack version> -p:NtVersion=<WinForms NT version>
templates/test.sh [--quick] [--source <local package feed>] [--nt-version <version>] [--no-pdf-build]
```

`test.sh` packs the templates, installs them into a private template hive, creates every project and item template with the main option combinations, builds them with warnings as errors, runs the apps headless and runs the generated UI tests. `--quick` skips the theme matrix and the browser publish. The publish workflow runs it before packing the release.

## Editing the templates

Templates live under `content/<name>/.template.config/template.json`, the Visual Basic versions under `content/<name>-vb/`. `@NT_VERSION@` and `@PDFVIEWER_VERSION@` in any template file are replaced at pack time. IDE display names and option labels come from `ide.host.json` (Visual Studio) and `dotnetcli.host.json` (CLI long names).
