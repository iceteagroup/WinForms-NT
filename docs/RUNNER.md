# winforms-nt: running a compiled Windows Forms application

`winforms-nt` runs a Windows Forms application that was **compiled for Windows** (`net6.0-windows` to
`net10.0-windows`, `.dll` or `.exe`) on [WinForms-NT](../README.md), without Microsoft's Windows Desktop runtime: on
Linux today, with the same mechanism for macOS and Windows. The application is not recompiled and none of its files
is changed.

```bash
dotnet tool install -g IceTeaGroup.WinForms-NT.Runner --prerelease     # the command it installs is: winforms-nt
winforms-nt run path/to/App.dll                                # or App.exe, or the application's folder
```

![CustomerDesk, a net8.0-windows binary, run by the installed winforms-nt command on the X11 backend](images/binary-compat/runner-tool-x11.png)

This is the user guide. How the binding works, the experiments, the API comparison with Microsoft's assemblies and
the applications that were run are in [BINARY-COMPAT.md](BINARY-COMPAT.md).

- [What it is, and for whom](#what-it-is-and-for-whom)
- [Requirements and what was tested](#requirements-and-what-was-tested)
- [Installing](#installing)
- [Quick start](#quick-start)
- [The command line](#the-command-line): every option
- [Applications built on WinForms-NT](#applications-built-on-winforms-nt)
- [`winforms-nt serve`](#winforms-nt-serve): an application to web browsers
- [Checking an application without running it](#checking-an-application-without-running-it)
- [Scripts](#scripts): the language of unattended runs
- [Exit codes](#exit-codes), [Environment variables](#environment-variables)
- [How the application's files are found](#how-the-applications-files-are-found)
- [Fonts](#fonts)
- [What works](#what-works), [What does not work](#what-does-not-work)
- [Troubleshooting](#troubleshooting), [Reporting an application that fails](#reporting-an-application-that-fails)
- [Automation and CI](#automation-and-ci), [FAQ](#faq)

Every command and every output shown here was run on the system described under
[Requirements](#requirements-and-what-was-tested), with the sample applications of `tests/binary-compat/apps`
(CustomerDesk, MdiPad, WinApiProbe...); `MyApp` stands for your application where a command is a pattern. What was
not run is marked **not verified**.

## What it is, and for whom

A Windows Forms application for .NET references Microsoft's `System.Windows.Forms` and `System.Drawing.Common`,
which exist on Windows only. `winforms-nt` loads the application into the .NET runtime of the machine and gives it
WinForms-NT's `System.Windows.Forms` and System.Drawing.Managed instead: the controls, the drawing, the dialogs, the
Visual Basic application framework, all in managed code, on a native backend (Wayland, X11, AppKit, Win32; SDL3 as the fallback) or with no
display at all.

It is for

- **trying** an existing application on Linux or macOS before deciding to port it: does it start, what does it call
  that only Windows has (`winforms-nt run --check`);
- **running** an application whose sources are not at hand, or that should not be rebuilt, as far as it stays within
  managed Windows Forms and System.Drawing;
- **automation**: screenshots and scripted UI tests of a Windows Forms application on a Linux build agent, without a
  display ([Automation and CI](#automation-and-ci)).

It is not a Windows emulator. Calls into the Windows API (P/Invoke, COM, window messages) have nothing to answer them:
see [What does not work](#what-does-not-work). An application you have the sources of is better **recompiled**
against the [IceTeaGroup.WinForms-NT package](PACKAGING.md) ([PORTING.md](PORTING.md)): the compiler then tells what is missing,
and the application can ship on its own.

## Requirements and what was tested

| | |
|---|---|
| .NET | The **.NET 10 runtime** (`Microsoft.NETCore.App` 10.0) or later. The launcher runs on the newest runtime installed. The Windows Desktop runtime is not needed and not used |
| The application | Compiled for **.NET 6, 7, 8, 9 or 10** (`net6.0-windows` ... `net10.0-windows`), framework-dependent (the usual build output: `App.dll`, `App.exe`, `App.runtimeconfig.json`) or a self-contained folder. C# or Visual Basic. The runtime the application names (.NET 8, say) does not have to be installed: it runs on the launcher's |
| System | Linux x64 with an X display (also XWayland), or no display for unattended runs |

Tested, with the results in this document and in [BINARY-COMPAT.md](BINARY-COMPAT.md#results):

| What | State |
|---|---|
| Linux x64 (Ubuntu 24.04, glibc 2.39), .NET 10.0.15, **headless** | tested: `tests/binary-compat/run.sh` |
| Linux x64, **X11** under Xvfb (no window manager), input from outside with xdotool | tested: `tests/binary-compat/run.sh --x11` |
| The installed tool package and the plain folder, run from another directory | tested: `tests/binary-compat/run.sh --x11 --tool` |
| Applications for net5.0-windows, net6.0, net7.0, net8.0, net9.0, net10.0 | tested: the samples are 8.0 to 10.0; six applications of dotnet/samples (5.0 to 7.0) and OxyPlot's example browser (8.0), built from their unmodified sources, run by `tests/binary-compat/third-party/run.sh` ([results](BINARY-COMPAT.md#results)) |
| A **self-contained** folder (`--self-contained`, win-x64, .NET 8) | tested with one application: `tests/binary-compat/run.sh --published` |
| X11 in a desktop session with a window manager; a Wayland session (the native Wayland backend) | **not verified** with the runner (the backends are those of WinForms-NT, used daily by its samples) |
| **macOS** (`--platform mac`), **Windows** (`--platform win32`) | **not verified**: the code paths exist (the launcher runs the entry point on an STA thread on Windows, prefers the platform builds of the packages), nothing was run |
| Linux arm64 | **not verified** |
| .NET 11 runtime | **not verified** |
| .NET Core 3.1 applications | **not verified**; the launcher warns and tries |
| **Single-file** applications (`PublishSingleFile`), trimmed, Native AOT | not supported: refused with a message |
| **.NET Framework** applications (net48 and earlier) | not supported: refused with a message |

## Installing

### As a .NET tool

```bash
dotnet tool install -g IceTeaGroup.WinForms-NT.Runner --prerelease
winforms-nt --version
```

The package is **IceTeaGroup.WinForms-NT.Runner**; the command it installs is **`winforms-nt`** (`IceTeaGroup.WinForms-NT` alone is the id of
the library package, and NuGet ids are not case-sensitive, so the tool has its own id). `--prerelease` is needed
while the versions are previews (`1.0.0-preview.<date>.<commit>`, the scheme of the IceTeaGroup.WinForms-NT package).
Update with `dotnet tool update -g IceTeaGroup.WinForms-NT.Runner --prerelease`, remove with
`dotnet tool uninstall -g IceTeaGroup.WinForms-NT.Runner`.

> The package is not on nuget.org yet. Until it is, build it (below) and install it from the folder:
> `dotnet tool install -g IceTeaGroup.WinForms-NT.Runner --prerelease --add-source /path/to/winforms-nt/artifacts/packages`.
> Run that from outside the repository: its `NuGet.config` maps package sources, which `--add-source` cannot be
> combined with.

Everything is inside the package (a .NET tool cannot have dependencies): the launcher and its *compat directory*
with WinForms-NT, System.Drawing.Managed and the assemblies described in [What the package contains](#what-the-package-contains).
About 21 MB.

The command of a .NET tool is a small native host. Where .NET is not installed in the system's default location
(a `dotnet-install.sh` installation in `~/.dotnet`, for instance), it needs `DOTNET_ROOT`:

```bash
export DOTNET_ROOT=$HOME/.dotnet
export PATH="$PATH:$HOME/.dotnet/tools"
```

### As a plain folder or zip

For machines without the `dotnet tool` mechanism (no access to a package feed, a locked-down agent):
`tools/pack-runner.sh --zip` writes `artifacts/packages/winforms-nt-<version>.zip`. Unpacked, it is a folder with
`winforms-nt.dll`, the `compat` directory and two scripts, `winforms-nt` (sh) and `winforms-nt.cmd`, that start the
launcher with the `dotnet` on the `PATH`:

```bash
unzip winforms-nt-1.0.0-preview.20261121.5f38984.zip
winforms-nt-1.0.0-preview.20261121.5f38984/winforms-nt run path/to/App.dll
dotnet winforms-nt-1.0.0-preview.20261121.5f38984/winforms-nt.dll run path/to/App.dll      # the same
```

It still needs the .NET 10 runtime on the machine. (A folder that carries its own runtime was not built.)

### From source

```bash
git clone https://github.com/iceteagroup/WinForms-NT && cd WinForms-NT
tools/binary-compat/fetch-refpacks.sh            # once: Microsoft's reference assemblies, into artifacts/refpacks
dotnet build tools/winforms-nt -c Release
dotnet tools/winforms-nt/bin/Release/winforms-nt.dll run path/to/App.dll
```

`tools/winforms-nt` and `tools/binary-compat` are **not part of `WinFormsNT.slnx`**: the type-forwarding facades of
the compat directory are generated from Microsoft's reference assemblies (`Microsoft.WindowsDesktop.App.Ref`, 24 MB for the four target frameworks), which `fetch-refpacks.sh` downloads from nuget.org. A normal build of the
solution needs neither the network nor these projects. The .NET 10 SDK is needed to build.

To build what is distributed:

```bash
tools/pack-runner.sh                              # artifacts/packages/IceTeaGroup.WinForms-NT.Runner.<version>.nupkg
tools/pack-runner.sh --version 1.0.0              # a given version (default 1.0.0-preview.<date>.<commit>)
tools/pack-runner.sh --output /some/folder        # also the plain folder
tools/pack-runner.sh --zip                        # also artifacts/packages/winforms-nt-<version>.zip
```

The script works from a clean checkout: it fetches the reference assemblies itself.

## Quick start

```bash
winforms-nt run --check MyApp/MyApp.exe          # 1. what does it need that is missing? (nothing is run)
winforms-nt run MyApp/MyApp.exe                  # 2. run it
winforms-nt run --log-missing MyApp/MyApp.exe    # 3. run it and report what it asked for and did not get
winforms-nt run --shot myapp.png MyApp/MyApp.exe # a picture of its windows; works without a display
```

What is named is the application's `.dll`, its `.exe` (the `.dll` next to it is what runs: the `.exe` of a .NET
application is a small Windows program that starts it) or its folder, when the folder holds one application.
Everything after it goes to the application as its own command line:

```bash
winforms-nt run MdiPad/MdiPad.dll notes.txt --readonly
```

`MdiPad` sees `notes.txt --readonly` in `Main(string[] args)` and in `Environment.GetCommandLineArgs()`, and its
return value becomes the exit code of `winforms-nt`.

## The command line

```
winforms-nt run [options] <App.dll | App.exe | folder> [application arguments]
winforms-nt run --check [--verbose] <App.dll | App.exe | folder>
winforms-nt mcp [command] [arguments]
winforms-nt serve [options] <App.dll | App.exe | folder> [application arguments]
winforms-nt --help, --version
```

The first argument is a **command**:

- `run` starts an application: a compiled Windows build (what this guide is about), or an application built on
  WinForms-NT itself ([Applications built on WinForms-NT](#applications-built-on-winforms-nt)).
- `mcp` is the MCP server that lets an AI agent see and drive running WinForms-NT applications, registered once with
  the agent (`claude mcp add winforms-nt -- winforms-nt mcp`), and the same tools from a shell
  (`winforms-nt mcp list`, `winforms-nt mcp screenshot -o shot.png`...; `winforms-nt mcp help`). See [MCP.md](MCP.md).
- `serve` serves an application to web browsers: each browser that opens the address gets its own instance, a
  process on this computer drawn in the page, and returns to it after a lost connection or a reload. Compiled Windows
  builds and applications built on WinForms-NT alike. See [`winforms-nt serve`](#winforms-nt-serve) and
  [REMOTE.md](REMOTE.md).

The form without a command, `winforms-nt App.exe`, is refused with exit code 2 and the command to use instead:

```
$ winforms-nt --shot a.png CustomerDesk
winforms-nt: '--shot': the first argument is a command: run (an application), mcp (the MCP server) or serve (to web browsers). For example: winforms-nt run [options] App.exe
```

Options of `run` come **before** the application; an option's value follows it (`--theme macos`) or is attached with
`=` (`--theme=macos`). `--` ends the options (for an application whose path starts with `--`). `winforms-nt --help`
(or `winforms-nt run --help`) prints the summary.

### `--check`

Reads the application's assemblies and lists what they reference that is missing, and every P/Invoke into a Windows
library. Nothing is loaded or run. See [Checking an application without running it](#checking-an-application-without-running-it).

```bash
winforms-nt run --check CustomerDesk/CustomerDesk.exe
```

### `--version`, `--help`

```
$ winforms-nt --version
winforms-nt 0.1.0-preview.20261121.5f38984+5f38984f2418bf9eadd3a3035c5d6ea90f6e5996
  runtime:           .NET 10.0.15 (linux-x64)
  compat directory:  /root/.dotnet/tools/.store/iceteagroup.winforms-nt.runner/0.1.0-preview.20261121.5f38984/iceteagroup.winforms-nt.runner/0.1.0-preview.20261121.5f38984/tools/net10.0/any/compat
  WinForms-NT:       System.Windows.Forms.dll 1.0.0+5f38984f2418bf9eadd3a3035c5d6ea90f6e5996
  SDM:               System.Drawing.Managed.dll 4.0.0.0
```

(The text after `+` is the commit the launcher and WinForms-NT were built from.) `--help` (or `-h`) writes the usage
to the standard output and returns 0.

### `--platform <name>`

The backend that puts the windows on screen: `wayland`, `x11`, `sdl`, `headless`, `win32` (or `windows`), `mac` (or
`macos`) or `remote`, in any case. Without it WinForms-NT chooses the native backend of the system: on Linux and FreeBSD
the Wayland backend in a Wayland session, then X11 through XWayland when `DISPLAY` is set too, and X11 in an X11 session;
AppKit on macOS; Win32 on Windows. SDL3 is the last fallback (the system's SDL 3: the runner does not include it), and
`--platform sdl` asks for it. `headless` has no display at all: the windows are bitmaps in memory, for `--shot` and
`--script`. When `--shot`, `--script` or `--do` is given on Linux and neither `DISPLAY` nor `WAYLAND_DISPLAY` is set,
`headless` is chosen automatically.

```bash
winforms-nt run --platform headless --script smoke.script MyApp/MyApp.dll
winforms-nt run --platform sdl MyApp/MyApp.dll                               # not verified with the runner
winforms-nt run --platform remote MyApp/MyApp.exe                            # shown in a browser: http://127.0.0.1:8090/
```

`remote` is the [remote backend](REMOTE.md): the application serves its own page on loopback, for one user
(`WINFORMS_NT_REMOTE` for another address, `WINFORMS_NT_REMOTE_TOKEN` off loopback). For many users, each with an
instance, use [`winforms-nt serve`](#winforms-nt-serve).

### `--theme <name>`

A [theme](THEMES.md) of WinForms-NT: a family that follows the light or dark mode of the system (`windows11`,
`macos`, `gnome`, `react`, `bootstrap`), one theme (`windows11-dark`, `classic`, `macos-light`...), or the path of a
theme file. The default is the Windows 11 look.

```bash
winforms-nt run --theme windows11-dark --scale 2 --shot dark.png CustomerDesk
```

![CustomerDesk with --theme windows11-dark --scale 2](images/binary-compat/runner-dark-2x.png)

### `--scale <factor>`

The device scale of the **headless** windows (0.5 to 8; `2` renders at 200 %, as on a high-DPI monitor). On a
display the scale is the monitor's.

### `--shot <png>`

Waits until the application shows its first form and is idle, saves a picture of all its windows (open menus and
dialogs included), and ends the application. A relative path is relative to the current directory.

```
$ winforms-nt run --shot customerdesk.png CustomerDesk/CustomerDesk.exe
winforms-nt: screenshot: .../work/customerdesk.png (960x663, 1 windows)
winforms-nt: script: 3 steps passed
```

Headless, the picture is composed from the windows' own surfaces on a plain background. On a display it is the
screen as the backend reads it back (X11, Win32), so it shows what a user sees.

### `--script <file>`, `--do "<command>"`, `--out <dir>`

`--script` runs the commands of a file once the first form is shown, then ends the application; `--do` gives one
command on the command line and can be repeated (they run after the script's). `$OUT` in a command stands for the
folder given with `--out` (default: the current directory). The language is described under [Scripts](#scripts).

```bash
winforms-nt run --platform headless --out shots --script tests/binary-compat/scripts/CustomerDesk.script CustomerDesk
winforms-nt run --platform headless --do "print customerGrid Rows.Count" CustomerDesk
#   customerGrid.Rows.Count = 12
```

### `--stay`

Keeps the application running after `--shot`, `--script` or `--do` instead of ending it: to prepare a state with a
script and go on by hand. Tried by hand, no test covers it: with `--stay --shot` the
picture is saved and the application keeps running until it is closed.

### `--timeout <seconds>`

How long `--shot`/`--script`/`--do` may take, from the start of the application (default 120). After that the run
is given up with exit code 5 and the step it was at:

```
$ winforms-nt run --platform headless --timeout 3 --do "wait 5000" CustomerDesk
winforms-nt: script: timeout after 3 s at step 1 of 2 (wait 5000)
winforms-nt: script: gave up after 0 of 2 steps
```

It also ends an application that never shows a form (`no form was shown`).

### `--mcp[=<name>]`

Enables MCP in the application (the environment variable `WINFORMS_NT_MCP`), under that name (default: the name of
its assembly): `winforms-nt mcp` and the agent behind it then find the running application and can inspect and drive
it ([MCP.md](MCP.md)). Without a display, an application with MCP runs headless, like an unattended one.

```bash
winforms-nt run --platform headless --mcp=desk CustomerDesk &
winforms-nt mcp list
winforms-nt mcp screenshot --app desk -o desk.png
```

### `--log-missing[=file]`, `--fail-on-missing`

`--log-missing` watches the run for everything the application asks for and does not get, also when the application
catches the exception itself:

- a native library or function that does not exist here (`DllNotFoundException`, `EntryPointNotFoundException`):
  the P/Invokes into Windows that are *reached*;
- a type, member or assembly that WinForms-NT and System.Drawing.Managed do not have (`MissingMethodException`,
  `MissingFieldException`, `TypeLoadException`, an assembly that is not found...);
- API of .NET that is Windows-only (`PlatformNotSupportedException`) or not implemented.

Each is written once, as it happens, with the methods of the application that needed it, and again in a summary at
exit. With `=file` the same goes to a file. This is the run of `WinApiProbe`, a test application that calls into
user32, gdi32, kernel32, dwmapi and uxtheme, calls a protected member of the design-time `CollectionEditor` that
WinForms-NT lacks (`CreateCollectionItemType`), uses a designer type, a COM class and a WPF type, and catches every failure
(`Graphics.FromHwnd`, which it calls too, works since SDM has the handle members):

```
$ winforms-nt run --platform headless --log-missing --shot probe.png WinApiProbe
winforms-nt: dll-not-found: Unable to load shared library 'user32.dll' or one of its dependencies. [in WinApiProbe.Native.GetSystemMetrics < WinApiProbe.ProbeForm+<>c.<RunProbes>b__8_0]
...
winforms-nt: what the application needed and did not get
  Native libraries (P/Invoke) that are not available on Linux: 6
    user32.dll             called by WinApiProbe.Native.GetSystemMetrics < WinApiProbe.ProbeForm+<>c.<RunProbes>b__8_0
    user32.dll             called by WinApiProbe.Native.SendMessage < WinApiProbe.ProbeForm.<RunProbes>b__8_1
    gdi32.dll              called by WinApiProbe.Native.GetDeviceCaps < WinApiProbe.ProbeForm+<>c.<RunProbes>b__8_2
    kernel32.dll           called by WinApiProbe.Native.GetTickCount64 < WinApiProbe.ProbeForm+<>c.<RunProbes>b__8_3
    dwmapi.dll             called by WinApiProbe.Native.DwmIsCompositionEnabled < WinApiProbe.ProbeForm+<>c.<RunProbes>b__8_4
    uxtheme.dll            called by WinApiProbe.Native.SetWindowTheme < WinApiProbe.ProbeForm.<RunProbes>b__8_5
    The call throws DllNotFoundException; the application goes on only if it catches it.
  Types, members and assemblies that WinForms-NT and System.Drawing.Managed do not have: 3
    missing-method: Method not found: 'System.Type System.ComponentModel.Design.CollectionEditor.CreateCollectionItemType()'. [in WinApiProbe.ProbeCollectionEditor.ItemType < WinApiProbe.ProbeForm.CollectionItemType]
    type-load: Could not resolve type 'System.Windows.Forms.Design.ControlDesigner' in assembly 'System.Windows.Forms.Design, Version=10.0.0.0, Culture=neutral, PublicKeyToken=null'. [in WinApiProbe.ProbeForm.DesignerAttribute < WinApiProbe.ProbeForm.Probe]
    assembly-not-found: Could not load file or assembly 'PresentationFramework, Version=8.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35'. The system cannot find the file specified. [in WinApiProbe.ProbeForm.Wpf < WinApiProbe.ProbeForm.Probe]
  API that does nothing on Linux (PlatformNotSupportedException, NotImplementedException): 1
    COM is not supported [in WinApiProbe.ProbeForm.Com < WinApiProbe.ProbeForm.Probe]
  'winforms-nt run --check <application>' lists what the application references without running it.
  What each of these means: https://github.com/iceteagroup/WinForms-NT/blob/main/docs/RUNNER.md#what-does-not-work
winforms-nt: 3 binding failures (missing or incompatible types and members), 7 not supported here (platform, native libraries)
```

![WinApiProbe: every probe of a Windows-only technique caught](images/binary-compat/runner-winapiprobe.png)

In `[in A < B]`, `A` is the method that needed the missing thing and `B` its caller. The log only sees what the run
reaches: `--check` lists everything that is declared.

`--fail-on-missing` makes the exit code 4 when a type, member or assembly was missing (the second group) and the
application itself returned 0. Missing native libraries and unsupported API do not count: an application that
catches them is doing what it would do on a Windows without that feature.

### `--verbose`

Prints the frameworks the application names, each `runtimeconfig.json` property that is applied, where every
assembly and native library is found, and the font aliases:

```
$ winforms-nt run --verbose --shot v.png CustomerDesk
winforms-nt: frameworks of the application: Microsoft.NETCore.App 8.0.0, Microsoft.WindowsDesktop.App 8.0.0 (running on .NET 10.0.15)
winforms-nt: System.Windows.Forms, Version=8.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089 -> compat: .../compat/System.Windows.Forms.dll
winforms-nt: System.Runtime, Version=8.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a -> runtime
winforms-nt: font "Segoe UI" -> "Selawik"
...
```

With `--check` it adds the assembly to every P/Invoke and lists all the methods that declare one.

### `--compat <dir>`

Another compat directory than the `compat` folder next to the launcher: a build of WinForms-NT of your own
(`tools/winforms-nt/bin/Release/compat` of a checkout). The environment variable `WINFORMS_NT_COMPAT` does the same.

## Applications built on WinForms-NT

`winforms-nt run` also starts an application built on WinForms-NT itself: a `net10.0` application that references the
IceTeaGroup.WinForms-NT package and carries WinForms-NT's `System.Windows.Forms.dll` (no public key token) in its folder. It is
told apart from a compiled Windows build by that file, and run differently:

- as **its own process** (`dotnet App.dll`, or its apphost), with **its own** WinForms-NT, exactly as it ships. The
  runner loads nothing into it: the compat directory is not used, and the application never runs on another
  WinForms-NT version than the one it was built with. The working directory stays the caller's.
- `--platform`, `--scale`, `--theme` and `--mcp` become the environment variables `WINFORMS_NT_PLATFORM`,
  `WINFORMS_NT_SCALE`, `WINFORMS_NT_THEME` and `WINFORMS_NT_MCP`, which WinForms-NT reads when it starts. Without a
  display, `--shot`, `--script`, `--do` or `--mcp` choose the headless platform, as for a Windows build.
- `--script`, `--do`, `--shot`, `--out`, `--stay` and `--timeout` are **passed on to the application's command
  line**, after its own arguments (paths made absolute). WinForms-NT reads them there itself and runs them with the
  same engine, the same output and the same exit codes (3 for a failed step, 5 for a timeout) as for a Windows build.
- `--check` says that there is nothing to check (the compiler already checked what the application references) and
  returns 0. `--log-missing`, `--fail-on-missing` and `--compat` apply to Windows builds only: they are reported and
  ignored (except `--compat` with `--platform remote`: below).
- `--platform remote`: the application's own remote backend (`System.Windows.Forms.Remote.dll`, which the WinForms-NT
  package puts next to it), else the one of the compat directory, loaded before its `Main` as a startup hook
  (`DOTNET_STARTUP_HOOKS`). That copy is built with the runner's WinForms-NT and serves applications built on the same
  version ([REMOTE.md](REMOTE.md#windows-builds-and-applications-without-the-backend)).
- The exit code is the application's.

```
$ winforms-nt run --platform headless --do "expect-title NT Hello" --shot hello.png NTHello/NTHello.dll
winforms-nt: screenshot: .../hello.png (360x183, 1 windows)
winforms-nt: script: 4 steps passed
```

**Every WinForms-NT application accepts these options itself**, however it is started: `dotnet App.dll --shot a.png`,
`./App --script smoke.script --out shots`, from an IDE or a CI job, without the runner. WinForms-NT reads them from
`Environment.GetCommandLineArgs()` once its platform is created, as `--opt value` or `--opt=value`, and ignores
everything else on the command line (the application still gets all of it in `Main(string[] args)`). With
`WINFORMS_NT_PLATFORM=headless` (or no display) it needs no screen:

```bash
WINFORMS_NT_PLATFORM=headless dotnet bin/Release/net10.0/MyApp.dll --do "expect-title MyApp" --shot main.png
```

An application that uses these option names for something else, or that should not be scripted from its command
line once it ships, turns them off with the MSBuild property `WinFormsNtScripts=false` (the feature switch
`System.Windows.Forms.Scripts.IsSupported`; the code is then trimmed away). The runner turns them off itself for a
compiled Windows build, whose options it applies in its own process.

## `winforms-nt serve`

```
winforms-nt serve [options] <App.dll | App | App.exe | folder> [application arguments]
```

Serves an application to web browsers with the [remote backend](REMOTE.md): every browser that opens the address gets
its own instance of the application, a process on this computer, drawn in the page; it sends the mouse, the keyboard,
IME text, touch, the clipboard and files. A browser that loses its connection or reloads returns to its instance;
closing the tab ends it. Nothing else is needed: no ASP.NET, no web server, no change to the application.

```bash
winforms-nt serve CustomerDesk/CustomerDesk.exe                    # http://127.0.0.1:8080/
winforms-nt serve --host 0.0.0.0 --token auto --cert site.pfx MyApp/MyApp.dll
```

```
$ winforms-nt serve --port 8080 CustomerDesk/CustomerDesk.exe
winforms-nt serve: CustomerDesk.dll at http://127.0.0.1:8080/
winforms-nt serve: session 1 started for 127.0.0.1:39946 (pid 6783)
winforms-nt serve: session 1 ended (exit code 0, 0.2 min)
```

Each session is started the way `winforms-nt run` starts the application, with `WINFORMS_NT_PLATFORM=remote` and the
session's Unix domain socket (`WINFORMS_NT_REMOTE=unix:...`): a **compiled Windows build** in the runner (`winforms-nt
run -- App.dll`) with the compat directory, which has the backend; an **application built on WinForms-NT** as its own
process with its own WinForms-NT and its own backend, or else the compat directory's as a startup hook
([REMOTE.md](REMOTE.md#windows-builds-and-applications-without-the-backend)). The browser talks to `serve` only (HTTP
and a WebSocket); the application process opens no network port. The application's arguments follow it.

| Option | |
|---|---|
| `--port <n>` | The port (default 8080; 0: any free port, printed) |
| `--host <address>` | The address to listen on (default 127.0.0.1; 0.0.0.0: every address). Another address than loopback needs `--token` or `--insecure` |
| `--token <secret>` | The page needs `?token=<secret>` (`auto`: a new random secret, printed in the address) |
| `--insecure` | Another address than loopback without a token, behind a reverse proxy that authenticates |
| `--cert <file.pfx>`, `--cert-password <password>` | HTTPS (and WSS) with this certificate. Off loopback the page needs HTTPS (or a proxy that has it): the key that binds a session to its browser exists in secure pages only |
| `--keep <minutes>` | How long an instance waits for its browser to come back after a lost connection (default 10; 0: not at all) |
| `--leave <seconds>` | How long an instance waits after its page was closed or reloaded (the browser asks first; a reload comes back within it, a closed tab does not) (default 10) |
| `--max-sessions <n>` | Instances at the same time (default 20) |
| `--compat <dir>` | Another compat directory, as for `run` (also `WINFORMS_NT_COMPAT`) |
| `--help` | The summary |

`WINFORMS_NT_REMOTE_CLIENT_KEY=optional` lets pages without Web Crypto in (unbound sessions), `off` turns the keys
off; the other `WINFORMS_NT_REMOTE_*` variables (the upload limit, page mode, the trace...) and `WINFORMS_NT_*` in
general (`WINFORMS_NT_THEME`, `WINFORMS_NT_MCP`...) are passed on to the sessions ([REMOTE.md](REMOTE.md#use-it)).
Exit code: 0 when stopped (Ctrl+C, SIGTERM: the sessions end with it), 2 a wrong command line, 6 the application
cannot be served (not found, no compat directory, no remote backend).

Checked by `tests/remote/run.sh` (Playwright and Chromium): AllControls (a WinForms-NT application without the
backend), the drop and feature probes, and CustomerDesk (a `net8.0-windows` build) served and used in the browser.

## Checking an application without running it

`winforms-nt run --check` answers "will it run?" as far as the files can tell. It reads the metadata of the
application's assembly and of every assembly it references in its folder, and reports

1. **types and members** of Windows Forms, System.Drawing and the other assemblies of the Windows Desktop framework
   that the application references and that WinForms-NT and System.Drawing.Managed do not have, by exact signature,
   as the runtime binds them;
2. **referenced assemblies that are nowhere**: WPF (`PresentationFramework`, `WindowsBase`...), ASP.NET Core, files
   missing from the folder;
3. **P/Invokes**, per library and function with the method that declares each: the libraries of Windows (`user32`,
   `gdi32`, `kernel32`, `shell32`, `dwmapi`, `uxtheme`, `comctl32`...: they do not exist outside Windows), native
   libraries that come with the application (and whether a build for this system is among them), and other
   libraries;
4. **Windows-only techniques** that bind but have no effect or fail: overridden `WndProc` and `CreateParams`,
   imported COM types, mixed-mode (C++/CLI) assemblies, native Windows DLLs in the folder, libraries built for the
   .NET Framework.

An application without findings:

```
$ winforms-nt run --check CustomerDesk/CustomerDesk.exe
winforms-nt run --check: .../work/CustomerDesk/CustomerDesk.dll
  checked against WinForms-NT 0.1.0-preview.20261121.5f38984+5f38984f2418bf9eadd3a3035c5d6ea90f6e5996 on .NET 10.0.15, linux-x64

Assemblies of the application: 1
  CustomerDesk.dll  .NET 8.0           125 types and 265 members of Windows Forms and System.Drawing referenced, all present

Missing types and members: none

Referenced assemblies that are not available: none

Native libraries (P/Invoke): none

Result: nothing is missing. Whether it behaves as on Windows is for a run to show (winforms-nt run --log-missing <application>).
```

And `WinApiProbe`:

```
$ winforms-nt run --check WinApiProbe
...
Assemblies of the application: 1
  WinApiProbe.dll  .NET 8.0           17 types and 34 members of Windows Forms and System.Drawing referenced, 1 type and 1 member MISSING

Missing types and members: 2
  The method that uses one of them fails when it is first run (MissingMethodException, TypeLoadException).
  WinApiProbe
    type    [System.Windows.Forms.Design] System.Windows.Forms.Design.ControlDesigner
    member  System.ComponentModel.Design.CollectionEditor: System.Type CreateCollectionItemType()

Referenced assemblies that are not available: 1
  Code that uses a type of one of them fails with FileNotFoundException.
    PresentationFramework (WPF: not provided), referenced by WinApiProbe

Native libraries (P/Invoke): 8 functions of 6 libraries

  Libraries of Windows: 8 functions of 6 libraries
  They do not exist on Linux: a call throws DllNotFoundException. The application runs as long as it does not reach one, or catches the exception.
    dwmapi.dll (1 function)
      DwmIsCompositionEnabled            WinApiProbe.Native.DwmIsCompositionEnabled
    gdi32.dll (1 function)
      GetDeviceCaps                      WinApiProbe.Native.GetDeviceCaps
    kernel32.dll (1 function)
      GetTickCount64                     WinApiProbe.Native.GetTickCount64
    shell32.dll (1 function)
      SHGetKnownFolderPath               WinApiProbe.Native.SHGetKnownFolderPath
    user32.dll (3 functions)
      GetSystemMetrics                   WinApiProbe.Native.GetSystemMetrics
      SendMessage                        WinApiProbe.Native.SendMessage
      SetWindowLongPtrW                  WinApiProbe.Native.SetWindowLongPtr
    uxtheme.dll (1 function)
      SetWindowTheme                     WinApiProbe.Native.SetWindowTheme

Windows-only techniques:
  - WinApiProbe: WndProc is overridden in 1 type (WinApiProbe.ProbeForm). WinForms-NT has no window messages: the override is never called, so behavior implemented there is absent.
  - WinApiProbe: CreateParams is overridden in 1 type (WinApiProbe.ProbeForm). Window styles set there have no effect.
  - WinApiProbe: 1 COM type imported (WinApiProbe.ShellLink). COM does not exist outside Windows: creating or casting to one of them fails.

Result: 3 references cannot be satisfied. The application may start, and fails where the code that needs them runs; it also declares 8 functions of Windows libraries.
```

The exit code is 0 when nothing was found, 4 when types, members or assemblies are missing (or the application
cannot be run at all: a .NET Framework build), 8 when the only findings are P/Invokes into Windows libraries, 6 when
the file cannot be read.

How to read it:

- A finding is a **possibility**, not a failure. A missing member or a P/Invoke only matters when the code that uses
  it runs. Many applications declare Windows calls for a feature that is rarely used, or guard them. Run the
  application with `--log-missing` to see which are reached.
- Given the application (`App.dll`, `App.exe`, or its folder), the assemblies it can reach through its references
  are checked, its NuGet dependencies included. Plugins that are loaded by name at run time are not referenced: name
  them (`winforms-nt run --check Plugins/MyPlugin.dll`).
- What the check cannot see: calls through reflection, `Type.GetType` with a string, `NativeLibrary.Load`, and what
  a member that exists does differently (a handle that is not an HWND).

`--check` uses the same code as `compat-tool appcheck` of the repository (`tools/binary-compat/CompatTool`), which
the facade generator and the API comparison are built on.

## Scripts

A script drives an application without a person: it clicks, types, checks what the forms show and takes pictures.
It is run by `--script <file>`, by `--do "<command>"` (one command each, after the script's), and `--shot <png>` is
itself the two commands `wait 400` and `shot <png>` at the end.

```
# CustomerDesk: open the details of the selected customer and change the name.
expect-title CustomerDesk - Alfreds Futterkiste
expect customerGrid Rows.Count 12
select tabControl 1
set nameBox Around the Corner
key Tab
expect customerGrid Rows.0.Cells.1.Value Around the Corner
shot $OUT/details.png
menu Help > About CustomerDesk
expect-form AboutForm
click OK
expect-no-form AboutForm
```

### Syntax

- One command per line. Empty lines and lines that start with `#` are ignored.
- A line is split at white space; `"double quotes"` keep words together (there is no escape character, so a quoted
  argument cannot contain `"`). The *last* argument of most commands is the rest of the line and needs no quotes:
  `set nameBox Around the Corner`.
- `$OUT` is replaced, anywhere in a line, by the folder of `--out` (default: the current directory).
- Command names are not case-sensitive.

### When the commands run

The script starts 300 ms after the application shows its first form. The commands run on the application's UI
thread, one per tick of a 120 ms timer, so the application handles its events between two commands. A command that
opens a modal dialog (`click openButton`, `menu File > Open`) does not block the script: the following commands run
inside the dialog's loop and address the dialog. `wait <ms>` postpones the next command.

A command that fails (`expect...` that does not hold, a target that is not found, an exception) is reported with its
step number, and **the script goes on** with the next command; the exit code is 3 at the end. After the last command
the application is ended (all forms disposed, `Application.Exit`), unless `--stay` is given. If the application ends
before the last command (a script that chooses File > Exit as its last step is fine), the remaining commands count
as failed.

```
winforms-nt: script: FAILED at step 1 (expect-title Nope): no form has 'Nope' in its title; open: MainForm "CustomerDesk - Alfreds Futterkiste"
winforms-nt: script: 1 FAILED of 2 steps run (2 in the script)
```

### Targets

Most commands name a *target*: a control, a tool strip item (menu item, tool bar button, status label) or a form.
It is looked for in the open forms, the most recently opened first (so a dialog before the form behind it):

1. a form by its `Name` or by the name of its class (`AboutForm`);
2. `type:TreeView`: the first control whose class, or a base class of it, has that name (for applications whose
   control names are not known);
3. a control or tool strip item by its `Name` (not case-sensitive): the name of the field in the designer file,
   usually;
4. otherwise by its text, without the `&` of the mnemonic and without a trailing `.`, `:` or space: `click OK`,
   `click Save as`.

A target of more than one word must be quoted where it is not the last argument: `expect-text "Customer name" Alfreds`.

### Commands

| Command | What it does |
|---|---|
| `click <target>` | Headless: a real mouse press and release in the middle of the control, through the platform window (the control must be visible; the click goes to whatever is at that point). On a display: `PerformClick` for a button, the `Click` event for another control. A tool strip item: `PerformClick`; one with a drop-down: the drop-down is opened |
| `doubleclick <target>` | The same with a double click (headless) |
| `click-at <target> <x> <y>` | Headless: a real click at a point of the control's client area, or of a tool strip item's bounds, in logical units; a negative coordinate counts from the right or bottom edge: `click-at tierCombo -8 10` clicks the arrow of a combo box, `click-at grid -27 86` the "..." button of a PropertyGrid row. The target is one word (quote it otherwise) |
| `menu <Item> > <Item> > ...` | Opens the menus of the form's `MenuStrip` by the texts of the items and clicks the last one: `menu File > Export > PDF`. Fails when an item does not exist or the last one is disabled. `menu File` alone leaves the menu open (for a picture) |
| `type <text>` | Types the text into the focused control: key events through the platform window (headless), `SendKeys.Send` on a display |
| `key <Key>[+<Key>...]` | One key stroke with modifiers, by the names of `System.Windows.Forms.Keys`: `key Enter`, `key Control+S`, `key Alt+F4`. Headless only (on a display, send keys from outside: xdotool) |
| `set <target> <text>` | Sets the `Text` property |
| `select <target> <what>` | `TabControl`: the page by index or text. `ListBox`, `ComboBox`: the item by index or exact text. `ListView`: the item by index. `DataGridView`: the row by index (the current cell becomes its first visible cell). `TreeView`: the node by the path of child indexes from the root, `2/0/1`; the nodes on the way are expanded |
| `expect <target> <Property.Path> <value>` | The property, converted to text with the invariant culture, must equal the value exactly. A path goes through properties and, with a number, into a list: `expect customerGrid Rows.0.Cells.1.Value Alfreds Futterkiste`, `expect okButton Enabled False`, `expect list Items.Count 3` |
| `expect-text <target> <text>` | The `Text` of the target must contain the text |
| `expect-title <text>` | One of the open forms must have the text in its title |
| `expect-form <form>`, `expect-no-form <form>` | A form with that name, class name or title text must (not) be open: dialogs and message boxes included |
| `print <target> <Property.Path>` | Writes `target.Property = value` to the standard output |
| `shot <png>` | Saves a picture of all visible windows, as `--shot` does. Usually `shot $OUT/name.png` |
| `wait <ms>` | Postpones the next command |
| `wait-for <target> <Property.Path> <value>` | Waits until the property has the value (compared as `expect` does), looking again every 100 ms, and fails after 15 seconds. For what happens outside the script's own commands: data loaded in the background, a form that opens later (a target that does not exist yet is waited for too), input sent to a real display by another program |
| `close [form]` | Closes the form (default: the one opened last), as the user would: `FormClosing` runs |
| `exit` | Ends the application now (what the end of the script does) |

The scripts of the sample applications are in `tests/binary-compat/scripts`: 22 to 55 steps each, with message boxes,
file and color dialogs, MDI children, menus and a PropertyGrid.

Limits: input goes to the middle of a control, or to a point of it with `click-at` (no drag); there is no loop or
condition (`wait-for` is the only command that repeats); `key` and real mouse input need the headless platform. For
input on a real display, drive the application from outside (xdotool on X11, as `tests/binary-compat/run.sh --x11`
does) and keep the script for the checks and pictures.

## Exit codes

`winforms-nt` returns **the application's own exit code** (the return value of `Main`, or `Environment.ExitCode`),
unless the launcher itself has something to say:

| Code | Meaning |
|---|---|
| 0 | The application returned 0; `--check`: nothing found; `--help`, `--version` |
| 2 | The command line of `winforms-nt` is wrong (no command, unknown option, missing value, no application) |
| 3 | A step of `--script`/`--do` failed |
| 4 | `--fail-on-missing`: a type, member or assembly was missing during the run. `--check`: something is missing |
| 5 | `--timeout`: `--shot`/`--script`/`--do` did not finish in time |
| 6 | The application cannot be started: not found, not a .NET assembly, a .NET Framework application, a library, a single-file bundle, no display, an unknown theme, no compat directory, no remote backend (`--platform remote`, `serve`) |
| 7 | The application ended with an unhandled exception (printed, with its stack) |
| 8 | `--check`: nothing is missing, but the application declares P/Invokes into Windows libraries |
| 131, 134... | The process was ended by the .NET host or the runtime (.NET not found: see [Troubleshooting](#troubleshooting); a crash) |

An application that uses the same numbers for itself cannot be told apart; the messages on the standard error can
(they all start with `winforms-nt:`).

## Environment variables

| Variable | |
|---|---|
| `WINFORMS_NT_COMPAT` | The compat directory, as `--compat` |
| `WINFORMS_NT_PLATFORM` | The backend, as `--platform` (which sets it): `wayland`, `x11`, `sdl`, `headless`, `win32`, `mac`, `remote` and the other names of [ARCHITECTURE.md](ARCHITECTURE.md#choosing-the-platform) |
| `WINFORMS_NT_REMOTE`, `WINFORMS_NT_REMOTE_*` | The remote backend (`--platform remote`, `serve`): its address, token, upload limit, keys... ([REMOTE.md](REMOTE.md#use-it)) |
| `WINFORMS_NT_THEME` | A theme, as `--theme` (which sets it for an [application built on WinForms-NT](#applications-built-on-winforms-nt)): read by WinForms-NT when it starts, in any WinForms-NT application; a theme the application sets itself wins. An unknown name is reported and ignored |
| `WINFORMS_NT_SCALE` | The device scale, as `--scale` (which sets it for an application built on WinForms-NT) |
| `WINFORMS_NT_MCP` | `1` or a name: enables MCP in the application, as `--mcp` (which sets it). `WINFORMS_NT_MCP_READONLY=1` allows reading only ([MCP.md](MCP.md)) |
| `DISPLAY`, `WAYLAND_DISPLAY` | Linux: the display. With neither, an interactive run is refused (exit code 6) and an unattended one is headless |
| `DOTNET_ROOT` | Where .NET is installed, for the command of the tool, when that is not the system's default location |
| `LANG`, `LC_ALL` | The culture of the application (`CultureInfo.CurrentUICulture`): `LANG=de_DE.UTF-8 winforms-nt run App.dll` runs it in German: its own satellite assemblies and those of WinForms-NT (13 languages, [LOCALIZATION.md](LOCALIZATION.md)) |
| `XDG_DATA_HOME`, `XDG_CONFIG_HOME` | Linux: where .NET puts the local application data, and so the application's user settings (`user.config`); default `~/.local/share` and `~/.config`. Point them at an empty folder for a run that starts from the default settings |
| `DOTNET_*` | The settings of the .NET runtime (`DOTNET_gcServer`, `DOTNET_TieredPGO`...) apply to the launcher's process and so to the application |

The other `WINFORMS_NT_*` variables of WinForms-NT (scale, X11 details, accessibility...) work as in any WinForms-NT
application; they were not tried with the runner.

## How the application's files are found

The application runs **inside the launcher's process**, in a load context of its own that sees the application as
the process:

| What the application asks | What it gets |
|---|---|
| `Assembly.GetEntryAssembly()`, product name and version | its own assembly |
| `AppContext.BaseDirectory`, `Application.StartupPath` | its own folder: files it opens relative to them are found |
| `Application.ExecutablePath` | `App.exe` when it exists, else `App.dll` |
| `Environment.GetCommandLineArgs()`, `Main(string[] args)`, `My.Application.CommandLineArgs` | its own command line |
| The current directory | unchanged: the directory `winforms-nt` was started from |
| `Environment.ProcessPath`, `Process.GetCurrentProcess().MainModule` | the `dotnet` host, not the application: `Application.Restart` and "start another copy of myself" start the wrong thing |

**Assemblies** are resolved by simple name, in this order; the version and the public key token of a reference are
not compared:

1. the **compat directory**: WinForms-NT's `System.Windows.Forms`, System.Drawing.Managed, the facades
   (`System.Drawing.Common`, `System.Drawing`, `System.Windows.Forms.Primitives`, `Microsoft.VisualBasic`,
   `System.Design`...), `Microsoft.VisualBasic.Forms`, `Accessibility`, and the cross-platform packages of the
   Windows Desktop framework (`System.Configuration.ConfigurationManager`, `System.Resources.Extensions`,
   `System.CodeDom`...). They win over files of the same name in the application's folder: a self-contained
   application's copy of Microsoft's `System.Windows.Forms.dll` is ignored;
2. the **launcher's .NET runtime** (`System.Runtime`, `System.Collections`...), also when a self-contained
   application carries its own;
3. the **application**: its `App.deps.json` (NuGet dependencies, also in `runtimes/<rid>/lib`), then `Name.dll` and
   `Name.exe` in its folder.

`--verbose` prints where each one came from.

**Configuration.** `App.dll.config` (the `App.config` of the project) is read by
System.Configuration.ConfigurationManager as usual: `appSettings`, connection strings, application-scoped settings.
`App.runtimeconfig.json`: every entry of `configProperties` becomes an `AppContext` switch or value (the
`System.Windows.Forms.*` switches, among others). The frameworks it names are not loaded: the compat directory
stands for `Microsoft.WindowsDesktop.App`, and the runtime is the launcher's. Settings of the runtime that are read
when it starts (server GC, tiered compilation, invariant globalization) cannot be applied afterwards: set them with
`DOTNET_*` environment variables.

**User settings** (`Properties.Settings`, `My.Settings`, user scope) are saved where .NET puts local application
data: on Linux `$XDG_DATA_HOME` or `~/.local/share`, in `<Company>/<App>_Url_<hash>/<version>/user.config`.

**Resources.** `.resx` resources compiled into the application are read by the runtime. Images, icons, and the
`ImageStream` of an `ImageList` deserialize to the types of System.Drawing.Managed through the facades (a resource
typed `System.Drawing.Bitmap, System.Drawing, Version=4.0.0.0` finds it). See
[What does not work](#what-does-not-work) for binary-serialized resources of other types.

**Satellite assemblies.** `<culture>/App.resources.dll` in the application's folder is loaded for the UI culture
(tested: `de/WinApiProbe.resources.dll` with `LANG=de_DE.UTF-8`). WinForms-NT's own texts (dialogs, the PropertyGrid)
come from the compat directory in 13 languages.

**Native libraries** that the application ships (SQLite, a codec) are looked for through its `App.deps.json`
(`runtimes/<rid>/native`), then next to the application, under the names of the system (`name.so`, `libname.so` on
Linux). The Linux build of the library has to be there: a NuGet package that only carries `win-x64` has nothing to
load. `--check` says which of the two it is. **Not verified** with a real application (no sample ships a native
library).

## Fonts

Windows applications name fonts that only Windows has, without a fallback: `new Font("Segoe UI", 9)`, and
`new FontFamily("Tahoma")`, which throws where the family does not exist. `winforms-nt` therefore registers
substitutes for the families that are **missing** on the system, before the application starts:

| Windows family | Becomes the first of these that is installed |
|---|---|
| Segoe UI, Segoe UI Semibold/Light/Semilight, Segoe UI Variable (Text, Display) | Selawik (bundled with WinForms-NT; it has the metrics of Segoe UI, so designer layouts keep their sizes) |
| Microsoft Sans Serif, MS Sans Serif, Arial, Helvetica | Liberation Sans, Arimo, DejaVu Sans, Selawik |
| Tahoma, Verdana | DejaVu Sans, Liberation Sans, Selawik |
| Calibri | Carlito, Liberation Sans, DejaVu Sans, Selawik |
| Cambria | Caladea, Liberation Serif, DejaVu Serif |
| Times New Roman, Georgia | Liberation Serif, Tinos, DejaVu Serif |
| Courier New | Liberation Mono, Cousine, DejaVu Sans Mono |
| Consolas, Lucida Console, Cascadia Mono, Cascadia Code | DejaVu Sans Mono, Liberation Mono, Cousine |

`Font.Name` then reports the substitute. `--verbose` prints the aliases that were made (`font "Arial" -> "Liberation
Sans"`). A family that is installed is never replaced.

**Adding fonts.** Install the font on the system as for any program: on Linux copy the `.ttf`/`.otf` files to
`~/.local/share/fonts` (or install the distribution's package: `fonts-liberation`, `fonts-dejavu`,
`fonts-crosextra-carlito`, `fonts-crosextra-caladea` on Debian and Ubuntu give the metric-compatible families of the
table), and the application finds them by name. If you are licensed to use the real Windows fonts (Segoe UI,
Tahoma...), installing them the same way gives the exact Windows rendering, and no alias is made. **Not verified**:
adding a font and seeing an application pick it up was not tried here; the system this was tested on has Liberation,
DejaVu, Carlito and Caladea. A family that is neither installed nor in the table makes `new FontFamily(name)` throw
`ArgumentException`, as on a Windows without that font; `new Font(name, size)` falls back to a font that exists
(Liberation Sans here). Both were tried with WinApiProbe.

Fonts the application loads itself (`PrivateFontCollection.AddFontFile`) are its own business and need nothing.

## What works

Verified by the scripted runs of `tests/binary-compat` (four sample applications written for this purpose, 146 script
steps) and of seven third-party applications built from their unmodified sources
([results](BINARY-COMPAT.md#results)):

- **The whole public API of `System.Windows.Forms`** binds: all 13,343 public and protected members of .NET 10
  (12,428 of .NET 8) exist in WinForms-NT with the exact signature. Forms written with the designer
  (`InitializeComponent`), menus, tool strips, DataGridView with data binding, TreeView, ListView, TabControl,
  PropertyGrid, MDI, dialogs (open, save, color, font, message boxes, task dialogs), printing preview, ErrorProvider,
  ToolTip, timers, drag and drop of files, owner drawing.
- **System.Drawing** through System.Drawing.Managed: GDI+ drawing (paths, gradient and texture brushes, pens,
  transforms, regions, text with `StringFormat`, images, `LockBits`, `ColorMatrix`), all of the types and
  members of System.Drawing.Common, the handle-based ones included ([what is missing](BINARY-COMPAT.md#what-systemdrawingmanaged-lacks)).
- **Visual Basic**: the application framework (`My.Application`, single instance, splash screen, `My.Computer`,
  `My.Settings`, `My.User`), `MsgBox`, `InputBox`.
- Application settings and `App.config`, `.resx` resources with images, icons and ImageList streams, satellite
  assemblies, NuGet dependencies of the application, control libraries compiled against Microsoft's Windows Forms
  that stay in managed code (OxyPlot.WindowsForms), exit codes and command lines, apphost `.exe` paths,
  self-contained folders.

## What does not work

Each entry: why, what you see, and what you can do.

### P/Invoke into Windows libraries

**Why.** `[DllImport("user32.dll")]` and its relatives call functions of Windows itself: `user32`, `gdi32`,
`kernel32`, `shell32`, `comctl32`, `dwmapi`, `uxtheme`, `advapi32`, `ole32`... These libraries do not exist on Linux
or macOS, and WinForms-NT does not imitate them. This is what stops real-world applications first: custom window
chrome, global hot keys, flashing a window, shell integration, anything that sends messages.

**What you see.** `System.DllNotFoundException: Unable to load shared library 'user32.dll' or one of its
dependencies` at the first call of a function of that library. If the application does not catch it, it ends there
(exit code 7, with a hint). If it does (many libraries wrap optional Windows features in `try`), it goes on without
the feature.

**What you can do.** `winforms-nt run --check` lists every declared call, `--log-missing` the ones that are reached.
With the sources: guard the call with `OperatingSystem.IsWindows()`, or replace it with the Windows Forms API that
does the same (most P/Invokes in Windows Forms applications predate an API that now exists). Without the sources:
nothing, short of avoiding the feature. (On Windows the libraries exist, but see the next point.)

### Window handles and window messages

**Why.** WinForms-NT draws every control itself; there is no native window (HWND) per control and no message loop of
Windows. `Control.Handle`, `WndProc`, `CreateParams`, `Message`, `NativeWindow`, `IMessageFilter`,
`SendMessage`-style members exist, so the application binds, but nothing sends Windows messages.

**What you see.** No error. An overridden `WndProc` is never called with `WM_*` messages, so behavior implemented
there is silently absent: custom non-client areas (`WM_NCHITTEST`), `WM_COPYDATA` between instances, hot keys
(`WM_HOTKEY`), device notifications. `CreateParams` overrides (window styles, drop shadows, `WS_EX_NOACTIVATE`) have
no effect. The value of `Handle` is not an HWND: a native function given it would not know it.

**What you can do.** `--check` names the types that override `WndProc` and `CreateParams`. With the sources, move the
behavior to the events and virtual methods of Windows Forms (`OnMouseDown`, `OnResize`, `ProcessCmdKey`...), or to
WinForms-NT's own API where one exists ([WINDOWCHROME.md](WINDOWCHROME.md) for custom title bars).

### Handle-based System.Drawing members

**Why.** System.Drawing.Managed has no GDI: there is no HDC, HBITMAP, HFONT, HRGN or HICON of the system outside
Windows. Since SDM 4.2 @ `a54ad8ac` (WinForms-NT builds with 4.2 @ `96a4d518` and later) the members that take
or return such handles exist, so applications bind: `Graphics.FromHwnd(IntPtr.Zero)` and `FromHwnd` of a control's
`Handle` give a `Graphics` that measures (96 dpi, what is drawn on it is discarded); `Bitmap.GetHbitmap`,
`Image.FromHbitmap`, `Font.ToHfont`/`FromHfont`, `Region.GetHrgn`/`FromHrgn` hand out handles that SDM resolves again
itself (the 256 most recent stay valid), not handles a Windows function would know; `Font.ToLogFont`/`FromLogFont`
and `LOGFONT` are managed and work everywhere. `Graphics.FromHdc` (and `Font.FromHdc`, `Bitmap.FromResource`) throw
`PlatformNotSupportedException` outside Windows: device contexts exist only there. Since SDM 4.2 @ `96a4d518` nothing of
System.Drawing.Common's API is missing ([BINARY-COMPAT.md](BINARY-COMPAT.md#what-systemdrawingmanaged-lacks)):
`ToolboxBitmapAttribute.GetImage`, `ColorPalette`'s constructors, `Bitmap.ConvertFormat`, `CachedBitmap` and the
`System.Drawing.Imaging.Effects` of .NET 9 are there too.

**What you see.** For `FromHdc`, a
`PlatformNotSupportedException` ("Device contexts (HDC) exist only on Windows."). A handle from `GetHbitmap` given to a
P/Invoke of gdi32 meets the [P/Invoke](#pinvoke-into-windows-libraries) limit first.

**What you can do.** With the sources: `control.CreateGraphics()` instead of `Graphics.FromHdc` of a window's device
context; keep `Bitmap`/`Icon`/`Font` objects instead of handles. The SDM members are obsolete with the warning SDM0002
when an application is compiled against SDM itself (compiled Windows Forms binaries bind as before).

### Design-time types

**Why.** `System.Windows.Forms.Design` and `System.Design` hold Microsoft's designer infrastructure
(`ControlDesigner`, `ComponentDesigner`, `DesignerActionList`, `ToolboxItem`, the CodeDom serializers): 124 types
that WinForms-NT does not have. The run-time types of those namespaces (`UITypeEditor`, `CollectionEditor`,
`IWindowsFormsEditorService`...) are there.

**What you see.** Usually nothing: an application does not use designers at run time. A control library that names
its designer with `typeof` (`[Designer(typeof(MyControlDesigner))]`, with `MyControlDesigner : ControlDesigner`)
fails with `TypeLoadException: Could not resolve type 'System.Windows.Forms.Design.ControlDesigner'` when something
reads that attribute (`TypeDescriptor.GetAttributes`, a PropertyGrid showing the control) or touches the designer
class. `--check` lists them as `type`.

**What you can do.** With the sources of the library: name the designer by string
(`[Designer("Namespace.MyDesigner, Assembly")]`), or keep designers in a separate design-time assembly, as .NET
recommends.

### COM and ActiveX

**Why.** COM is part of Windows. `AxHost` (ActiveX controls), `[ComImport]` classes and interfaces, the
`WebBrowser` control's COM object model, Office automation, drag and drop through `ComTypes.IDataObject`,
`Accessibility.IAccessible` on `AccessibleObject`: none exists elsewhere.

**What you see.** `System.PlatformNotSupportedException: COM is not supported` when a COM class is created (seen
with WinApiProbe). `--check` counts the imported COM types.

**What you can do.** Replace the feature. For the common cases WinForms-NT has managed equivalents: the `WebBrowser`
and WebView2 controls host the system's web engine ([WEBBROWSER.md](WEBBROWSER.md)); accessibility goes to AT-SPI2,
NSAccessibility and UI Automation through the backends.

### Mixed-mode assemblies

**Why.** A C++/CLI assembly contains native x86/x64 Windows code next to its IL.

**What you see.** `'X.dll' is a mixed-mode (C++/CLI) assembly: it contains native Windows code and cannot be loaded
outside Windows` from the launcher when it is the application itself; expected for a dependency:
`BadImageFormatException` when it is loaded. `--check` names them. **Not verified**: no mixed-mode assembly was at
hand.

**What you can do.** Nothing without rebuilding that component as managed code or as a native library for each
system.

### WPF interop

**Why.** WPF (`PresentationFramework`, `PresentationCore`, `WindowsBase`, `System.Xaml`, `WindowsFormsIntegration`)
is not provided: `ElementHost`, a WPF window opened from a form.

**What you see.** `System.IO.FileNotFoundException: Could not load file or assembly 'PresentationFramework,
Version=8.0.0.0, ...'. The system cannot find the file specified.` when a method that uses a WPF type is first run
(seen with WinApiProbe). `--check` lists the assemblies under "Referenced assemblies that are not available".

**What you can do.** Nothing here; the WPF part has to be replaced.

### BinaryFormatter

**Why.** .NET 9 removed `BinaryFormatter`; the launcher runs on .NET 10 whatever the application was compiled for.
Microsoft's Windows Forms on .NET 9 and later has the same limit.

**What works.** `.resx` resources with images, icons, strings, and the `ImageStream` of an `ImageList` (the designer
writes it as a BinaryFormatter stream; it is read without BinaryFormatter). Clipboard and drag and drop of the
standard formats.

**What does not.** `.resx` entries with `mimetype="application/x-microsoft.net.object.binary.base64"` that hold the
application's own `[Serializable]` types, the application's own calls to `BinaryFormatter.Serialize`/`Deserialize`
(settings or documents saved that way), custom objects on the clipboard. **Not verified**: none of the applications
that were run had such a resource, so what is seen was not observed. Expected: `PlatformNotSupportedException` or
`NotSupportedException` from the `BinaryFormatter` call, a resource that reads as `null` or throws
`SerializationException`.

**What you can do.** With the sources: the migration .NET documents for BinaryFormatter (JSON, or the
`System.Runtime.Serialization.Formatters` compatibility package, which the application then ships itself).

### Third-party control suites

DevExpress, Telerik, Infragistics, Syncfusion, Krypton, AntdUI and similar suites are built on the three points at
the top (P/Invoke, window messages, GDI handles) and often on licensing code that inspects the host. They are not
expected to run. AntdUI's demo was tried during the spike: it stops at `user32.dll` when its first window is created.
Checked again statically with the handle members of SDM (its library, built from source; the demo was not rebuilt):
`Bitmap.GetHbitmap(Color)` is no longer missing, the 11 design-time types are, and it declares 67 functions of 9
Windows libraries. Libraries that
only draw with managed System.Drawing work: OxyPlot's example browser plots through System.Drawing.Managed.

### Other limits

- **Windows-only API of .NET** (registry, event log, performance counters, DPAPI, `System.Management`): throws
  `PlatformNotSupportedException` outside Windows, as in any .NET program. `--log-missing` lists it.
- **Paths and the file system**: an application that builds paths with `"\\"`, assumes drive letters, or relies on
  file names not being case-sensitive meets the Linux file system. `Environment.SpecialFolder` values map to the
  XDG folders.
- **Single-file, trimmed and Native AOT** builds are not assemblies to load: publish a normal folder.
- **`Application.Restart`**, and code that starts `Environment.ProcessPath` to launch itself again: the process is
  `dotnet`.
- **Several UI threads**, `AppDomain.UnhandledException` handlers of the application for an exception on the main
  thread (the launcher reports it itself): **not verified**.
- **Printing** to a real printer, audio through `System.Media`: not tried with the runner (print preview works).

## Troubleshooting

By the message you see. Messages of the launcher start with `winforms-nt:`.

| Message | Cause and remedy |
|---|---|
| `You must install .NET to run this application` / `App: .../winforms-nt` / `.NET location: Not found` (exit code 131) | The command of the tool did not find .NET. It is installed outside the default location: `export DOTNET_ROOT=$HOME/.dotnet` (where `dotnet` is). Or use the folder layout, whose script calls `dotnet` from the `PATH` |
| `You must install or update .NET to run this application ... Framework: 'Microsoft.NETCore.App', version '10.0.0'` | The .NET 10 runtime is missing (an older one is installed). Install it: https://dotnet.microsoft.com/download/dotnet/10.0 |
| `winforms-nt: command not found` | `~/.dotnet/tools` is not on the `PATH` |
| `winforms-nt: 'X' was not found.` | The path is wrong. Options come first: everything after the application's path belongs to the application |
| `winforms-nt: 'X' is not a .NET assembly.` | The file is something else (a script, a Linux program, a native DLL). Name `App.dll` or `App.exe` |
| `winforms-nt: 'App.exe' is a native executable, not a .NET assembly, and there is no App.dll next to it.` | Only the `.exe` was copied. The application is the `App.dll` (with `App.runtimeconfig.json` and `App.deps.json`) in the same folder: copy the whole folder. Or the program is not .NET at all |
| `winforms-nt: 'App.exe' is a single-file application: ...` | Published with `PublishSingleFile`. Publish without it (`dotnet publish -c Release` gives a folder) |
| `winforms-nt: 'App.exe' is a .NET Framework 4.8 application. Only applications compiled for .NET 6 or later ...` | A .NET Framework build cannot be run. The project has to be retargeted to .NET (`net8.0-windows`) on Windows first, or ported: [PORTING.md](PORTING.md) |
| `winforms-nt: 'X.dll' is a library (it has no entry point): ...` | A class library was named. Name the application |
| `winforms-nt: the folder 'X' has no *.runtimeconfig.json` / `holds N applications (...)` | A folder stands for an application only when exactly one is in it. Name the `.dll` |
| `winforms-nt: 'App.dll' is compiled for .NET 11.0 and this is the .NET 10.0.15 runtime.` | The application needs a newer runtime than the newest installed. Install it; nothing else changes |
| `winforms-nt: --platform sdl asks for the SDL3 backend, and SDL 3 is not installed` | The runner package does not include SDL 3 (it is 13 MB for all systems, and only `--platform sdl` needs it: the native backends Wayland, X11, Win32 and AppKit are included). Install it (`sudo apt install libsdl3-0`, `sudo dnf install SDL3`, `brew install sdl3`), or leave out `--platform` |
| `winforms-nt: there is no display (DISPLAY and WAYLAND_DISPLAY are not set).` | An interactive run from a shell without a desktop (ssh, a container). Run it in the desktop session, forward X (`ssh -X`), start `Xvfb`, or run unattended: `--shot`/`--script` use the headless platform |
| `winforms-nt: the compat directory 'X' has no System.Windows.Forms.dll.` | `--compat` or `WINFORMS_NT_COMPAT` points at the wrong folder; or, from a checkout, `tools/winforms-nt` is not built |
| `winforms-nt: WinForms-NT could not start: 'X' is neither a built-in theme nor a theme file.` | `--theme` with an unknown name: see [THEMES.md](THEMES.md) |
| `winforms-nt: the application ended with an unhandled exception:` followed by `System.DllNotFoundException: Unable to load shared library 'user32.dll'` | [P/Invoke into Windows libraries](#pinvoke-into-windows-libraries) |
| ... followed by `System.MissingMethodException: Method not found:` or `System.TypeLoadException: Could not resolve type` | A member or type that is missing: [handle-based System.Drawing members](#handle-based-systemdrawing-members), [design-time types](#design-time-types). `--check` lists them all |
| ... followed by `System.IO.FileNotFoundException: Could not load file or assembly 'PresentationFramework...'` | [WPF](#wpf-interop). For another assembly: a dependency that is not in the application's folder (copy the whole build output, `App.deps.json` included) |
| ... followed by `System.PlatformNotSupportedException` | Windows-only API of .NET, or [COM](#com-and-activex) |
| ... followed by `System.ArgumentException: Font 'X' cannot be found` | A font family that is neither installed nor aliased: [Fonts](#fonts) |
| ... followed by any other exception | The application's own failure, or a difference in WinForms-NT. Compare with Windows; [report it](#reporting-an-application-that-fails) |
| `winforms-nt: script: FAILED at step N (...)` | The step and why are in the message; `open:` lists the forms that were open. Take a `shot` before the failing step to see the state |
| `winforms-nt: script: timeout after N s at step M of K (no form was shown)` | The application never showed a form within `--timeout`: it waits for something (a splash screen, a login, a single-instance check) or failed silently. Run it with `--log-missing --verbose` |
| `winforms-nt: the application also needs Microsoft.AspNetCore.App, which the launcher does not load.` | The application hosts ASP.NET Core. Not supported |
| The window appears but text is wider or narrower than on Windows | A font alias: `--verbose` shows which. Install the metric-compatible fonts of [Fonts](#fonts) |
| The application runs but a feature does nothing | [Window handles and window messages](#window-handles-and-window-messages): `--check` for `WndProc` overrides; `--log-missing` for exceptions the application swallowed |

## Reporting an application that fails

Open an issue at https://github.com/iceteagroup/WinForms-NT/issues with:

1. `winforms-nt --version` (all five lines) and the system (distribution, desktop session: X11 or Wayland).
2. The output of `winforms-nt run --check --verbose <application>`.
3. The output of the failing run with `--verbose --log-missing=missing.txt`, and `missing.txt`:
   ```bash
   winforms-nt run --verbose --log-missing=missing.txt App.dll > run.log 2>&1
   ```
4. A picture when the problem is visual: `winforms-nt run --shot wrong.png App.dll`, next to one from Windows.
5. What the application is (its own framework version is in the `--check` output) and, when possible, the
   application or the smallest project that shows the problem. A finding that only says "user32.dll" is the known
   limit described above, not a defect.

The logs contain the paths of the machine and the names of the application's types and methods: look through them
before attaching logs of an application that is not public.

## Automation and CI

The headless platform needs no display server, no GPU and no window manager: a container or build agent with the
.NET 10 runtime is enough. Screenshots are deterministic for a given theme, scale and set of fonts.

**A picture of every build.**

```bash
winforms-nt run --theme windows11-light --shot artifacts/main-window.png bin/Release/net8.0-windows/MyApp.dll
```

**A smoke test**: the application starts, shows its main form, and nothing is missing. The exit code is 0 only when
the script passed, the application returned 0 and no type or member was missing:

```bash
winforms-nt run --platform headless --fail-on-missing --timeout 60 \
    --do "expect-form MainForm" --shot artifacts/main.png  bin/Release/net8.0-windows/MyApp.dll
```

**Scripted UI tests of a legacy application.** One script per scenario, the pictures as build artifacts:

```bash
for script in uitests/*.script; do
  XDG_DATA_HOME=$(mktemp -d) winforms-nt run --platform headless --fail-on-missing --timeout 120 \
      --out "artifacts/$(basename "$script" .script)" --script "$script" bin/Release/net8.0-windows/MyApp.dll \
    || failed=1
done
```

`XDG_DATA_HOME` pointing at an empty folder makes every run start from the application's default user settings.
`tests/binary-compat/run.sh` is such a pipeline for the sample applications: build, `--check`, scripted run,
exit-code and log checks.

**A gate before porting.** `winforms-nt run --check` in the build of the Windows application fails (exit code 4 or 8)
when someone adds a P/Invoke or uses a member WinForms-NT lacks.

Notes for agents:

- Install the tool with `dotnet tool install -g IceTeaGroup.WinForms-NT.Runner --prerelease` and set `DOTNET_ROOT` when .NET
  comes from `dotnet-install.sh` (see [Installing](#installing)), or unpack the zip.
- Fonts are part of the picture: install the same font packages on every agent (`fonts-liberation`, `fonts-dejavu`
  on Debian and Ubuntu) or the pictures differ between agents.
- The application is built on Windows, or on Linux with `EnableWindowsTargeting=true`
  (`dotnet build -p:EnableWindowsTargeting=true`): the sample applications of `tests/binary-compat/apps` are built
  that way on Linux.
- For a test on a real X server (focus, the window manager, input methods), `Xvfb` and `xdotool` as in
  `tests/binary-compat/run.sh --x11`.

## FAQ

**Does my application need to be recompiled?**
No. The files of a `net6.0-windows` ... `net10.0-windows` build run as they are, the `.exe` name included. Only
single-file and .NET Framework builds need another build ([Requirements](#requirements-and-what-was-tested)).

**Does the application need a `.pdb`, a `deps.json`, a `runtimeconfig.json`?**
`App.deps.json` is needed when the application has NuGet dependencies in sub-folders (`runtimes/`); it is part of
every build output. `App.runtimeconfig.json` is read for its settings and lets a folder stand for the application.
`.pdb` files only give line numbers in stack traces.

**May I run someone else's binary with it?**
`winforms-nt` loads the files that are on your machine; it contains and distributes nothing of the application. The
application's license decides what you may do with the application, as for any other way of running it: a license
that restricts the systems or the runtime it may run on is for you to read. The tool does not circumvent copy
protection or licensing checks; applications with a license check that depends on Windows (registry, a hardware
dongle driver) fail at that check.

**What does the package itself contain, and under which licenses?**
See [What the package contains](#what-the-package-contains).

**How fast is it?**
Starting CustomerDesk headless, taking a picture and exiting takes 1.9 seconds here (4 virtual CPUs, .NET 10.0.15), most of
it the runtime starting and compiling. There is no emulation: the application's IL is compiled by the same JIT as
on Windows, so its own code runs at the same speed. Drawing is done on the CPU by System.Drawing.Managed, where
Microsoft's Windows Forms uses GDI and the window compositor: forms with heavy custom painting repaint more slowly.
No measurement against Windows was made.

**Can I debug the application?**
The process is an ordinary .NET process (`dotnet`, with the launcher as its entry assembly), so the .NET debuggers
attach to it, and the application's `.pdb` files next to its assemblies give source lines; `dotnet-dump` and
`dotnet-trace` work on it as on any process. **Not verified**: no debugger was attached here. What was seen: the
stack traces the launcher prints carry the application's file names and line numbers. Starting the launcher *under*
a debugger means debugging `winforms-nt.dll` with the application as its argument.

**Can I ship my application with `winforms-nt`?**
You can (the license is MIT), but for an application you build yourself, referencing the
[IceTeaGroup.WinForms-NT package](PACKAGING.md) and compiling for `net10.0` gives a normal self-standing application, compile-time
errors for what is missing, and no launcher in between.

**Does it work on macOS and Windows?**
The mechanism is the same and the backends exist; neither was run with the launcher. On Windows the interest is
limited to testing: Microsoft's own Windows Forms is there.

**Why does the application look like Windows 11 and not like my desktop?**
That is the default theme, chosen so that designer layouts keep their sizes. `--theme gnome` or `--theme macos`
changes it.

**Is input from the keyboard and mouse real on a display?**
Yes: on X11 the application gets the X server's events like any program (tested with xdotool: shortcuts, typed text,
pointer clicks).

**Two instances, single-instance applications?**
Each `winforms-nt` is a process of its own. The Visual Basic single-instance application framework uses a named
pipe: the VbNotes sample is built that way and runs; starting a second instance of it was **not verified**. A check
with a named `Mutex` depends on what named mutexes do on the system.

## What the package contains

The tool package and the folder layout carry the launcher (`winforms-nt.dll`) and the compat directory. The full
list with the license of each part is `NOTICE.md` in the package ([tools/winforms-nt/NOTICE.md](../tools/winforms-nt/NOTICE.md)):

| Part | License |
|---|---|
| The launcher; WinForms-NT (`System.Windows.Forms.dll`, its backends and satellite assemblies), the same assemblies as the IceTeaGroup.WinForms-NT package; `Microsoft.VisualBasic.Forms.dll` and `Accessibility.dll`, written for WinForms-NT from the public API | MIT |
| The **facades** (`System.Drawing.Common.dll`, `System.Drawing.dll`, `System.Windows.Forms.Primitives.dll`, `Microsoft.VisualBasic.dll`, `System.Design.dll`...): generated assemblies that contain type forwards only, no code | MIT (generated by this project) |
| Microsoft's cross-platform NuGet packages of the Windows Desktop framework (`System.Configuration.ConfigurationManager`, `System.Resources.Extensions`, `System.CodeDom`... 15 assemblies, version 10.0.15; `Microsoft.Win32.SystemEvents` 10.0.0), unmodified | MIT |
| `System.Drawing.Managed.dll` (Ice Tea Group LLC), with the Liberation fonts it embeds | see below; the fonts: SIL OFL 1.1 |
| The SDL3 binding (`SDL3-CS.dll`; SDL 3 itself is not included: the system's own is used) | MIT |
| The Selawik font, embedded in `System.Windows.Forms.dll` | SIL OFL 1.1 |

What matters about Microsoft's part, following the [legal note](BINARY-COMPAT.md#legal-note) of the design document:

- **Microsoft's reference assemblies are not in the package.** `Microsoft.WindowsDesktop.App.Ref` (MIT) is
  downloaded when the package is *built*, to read the names of the types the facades must forward and to compare
  API. Checked on the built package: no file of the reference packs, and no assembly of Microsoft's Windows Desktop
  runtime (`System.Windows.Forms`, `System.Drawing.Common`, `PresentationFramework`...) is in it. The files named
  `System.Windows.Forms.dll` and `System.Drawing.Common.dll` are WinForms-NT's own assembly and a generated facade.
- **The facades carry Microsoft's assembly names** because a compiled application asks for those names. They say
  what they are in their assembly attributes (company "WinForms-NT"), contain no Microsoft code, and are **not
  signed**: nothing in the package carries or imitates a Microsoft signature.
- The Microsoft assemblies that *are* in the package are the ordinary MIT-licensed NuGet packages, unmodified.

One point is for the owner of the project to settle before the package is published: **System.Drawing.Managed** is a
separate product of the same company, published on nuget.org as `IceTeaGroup.SystemDrawing-NT` under the MIT license. The
WinForms-NT library package only *depends* on it; a .NET tool package cannot have dependencies, so the runner
*contains* `System.Drawing.Managed.dll`, with SDM's license and the notices of the fonts it embeds (MIT allows it).
