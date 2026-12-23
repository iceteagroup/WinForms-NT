[![WinForms-NT: your WinForms apps, on New Technology. Run the live demo in your browser, no install.](https://raw.githubusercontent.com/iceteagroup/WinForms-NT/main/docs/images/banner/banner-dark.svg)](https://winforms-nt.org)

[Live demo](https://winforms-nt.org) · [Gallery](https://winforms-nt.org/gallery) · [Docs](https://winforms-nt.org/docs/) · [Designer](https://winforms-nt.org/features#designer)

# IceTeaGroup.WinForms-NT.Runner

**Website, samples and docs: [winforms-nt.org](https://winforms-nt.org)**

**Run a compiled Windows Forms application on Linux and macOS, unmodified.** winforms-nt starts an application
built for Windows (net6.0-windows ... net10.0-windows, its .dll or .exe) on WinForms-NT instead of
Microsoft's Windows Desktop runtime. No source code, no recompilation, no change to the application's files.

```
dotnet tool install -g IceTeaGroup.WinForms-NT.Runner --prerelease
winforms-nt run path/to/App.exe [arguments]
```

![OxyPlot's Windows Forms example browser, compiled for Windows, running unmodified on Linux through winforms-nt](../../docs/images/binary-compat/oxyplot-runner-heatmap.png)

OxyPlot's Windows Forms example browser, built as a Windows application (net8.0-windows), running unmodified on Linux.

![A business application compiled for Windows running unmodified on Linux through winforms-nt](../../docs/images/binary-compat/customerdesk-main.png)

A line-of-business test application (net8.0-windows: designer forms, menus, a data-bound grid, resources), also
unmodified on Linux.

Requires the .NET runtime. The application's own files are used as they are; winforms-nt supplies
Windows Forms (WinForms-NT) and System.Drawing (System.Drawing.Managed) in their place.

## Commands

The first argument is a command: run starts an application, mcp is the MCP server for AI agents, serve shows an
application in web browsers.

| Command | What it does |
|---|---|
| winforms-nt run App.exe | runs the application (also App.dll, or the application's folder) |
| winforms-nt run --check App.exe | lists what the application uses that is missing, and its calls into Windows libraries, without running it |
| winforms-nt run --shot app.png App.exe | saves a picture of its windows, also on a machine without a display |
| winforms-nt run --script steps.txt App.exe | drives the application unattended (clicks, typing, checks, pictures), for tests and CI |
| winforms-nt run --log-missing App.exe | runs it and reports anything it needed that is not there |
| winforms-nt run --theme windows11-dark App.exe | picks a theme; --platform x11\|sdl\|headless\|win32\|mac\|remote picks the backend |
| winforms-nt run --mcp App.exe | lets an AI agent see and drive the application (winforms-nt mcp) |
| winforms-nt mcp | the MCP server, registered once with the agent: claude mcp add winforms-nt -- winforms-nt mcp |
| winforms-nt mcp help | the same tools from a shell: winforms-nt mcp list, winforms-nt mcp screenshot -o shot.png... |
| winforms-nt serve App.exe | serves it to web browsers (http://127.0.0.1:8080/): every browser gets its own instance, running on this computer and drawn in the page; a reload returns to it |
| winforms-nt --help, --version | every option, and the versions in use |

winforms-nt run also starts an application built on WinForms-NT itself (net10.0): as its own process, with its
own WinForms-NT.

## What runs, and what does not

Applications that use Windows Forms and System.Drawing run: forms and designer code, data binding, menus, dialogs, MDI,
printing, resources and settings, Visual Basic's application framework, MsgBox and InputBox.

What cannot run is what needs Windows itself: direct calls into Windows libraries (user32, gdi32, comctl32...),
window messages to a WndProc, ActiveX/COM controls, WPF interop and mixed-mode (C++/CLI) assemblies. Many third-party
control suites call user32 directly. winforms-nt run --check shows these before you try.

## License and credits

MIT license. Copyright (c) Ice Tea Group LLC. What the package contains and under which licenses: NOTICE.md.

Created by Gianluca Pivato (Ice Tea Group), developed together with Claude (Anthropic's AI model).
