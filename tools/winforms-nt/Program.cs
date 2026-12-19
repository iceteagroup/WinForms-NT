using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using WinFormsNT.BinaryCompat;

namespace WinFormsNT.Run;

/// <summary>The exit codes of the launcher itself; any other value is the application's own.</summary>
internal static class ExitCodes
{
    /// <summary>The command line of the launcher is wrong.</summary>
    public const int Usage = 2;

    /// <summary>A step of --script/--do failed.</summary>
    public const int ScriptFailed = 3;

    /// <summary>--fail-on-missing: a type or member was missing at run time; --check: types, members or assemblies are missing.</summary>
    public const int Missing = 4;

    /// <summary>--shot/--script did not finish within --timeout.</summary>
    public const int Timeout = 5;

    /// <summary>The application cannot be started: not found, not a .NET 6+ assembly, no compat directory, no display.</summary>
    public const int CannotStart = 6;

    /// <summary>The application ended with an unhandled exception.</summary>
    public const int UnhandledException = 7;

    /// <summary>--check: nothing is missing, but the application declares P/Invokes into Windows libraries.</summary>
    public const int WindowsLibraries = 8;
}

/// <summary>
///  Runs a compiled Windows Forms application on WinForms-NT (docs/RUNNER.md, docs/BINARY-COMPAT.md).
/// </summary>
internal static partial class Program
{
    internal const string Prefix = "winforms-nt: ";
    internal const string Documentation = "https://github.com/iceteagroup/WinForms-NT/blob/main/docs/RUNNER.md";

    private static readonly string[] s_platforms = ["wayland", "x11", "sdl", "headless", "win32", "windows", "mac", "macos", "remote"];

    /// <summary>The command line that started winforms-nt (to start an application it runs again: MCP apps_restart).</summary>
    internal static string[] OwnCommand { get; private set; } = [];

    /// <summary>
    ///  winforms-nt run ... (an application), winforms-nt mcp ... (the MCP server and its command line, docs/MCP.md) or
    ///  winforms-nt serve ... (an application to web browsers, docs/REMOTE.md): the first argument names the command.
    /// </summary>
    private static int Main(string[] args)
    {
        OwnCommand = [.. Launcher(), .. args];
        if (args.Length == 0)
        {
            return Usage(Console.Error, ExitCodes.Usage);
        }

        switch (args[0])
        {
            case "run":
                return Run(args[1..]);
            case "mcp":
                return Mcp.McpCommand.Execute(args[1..]);
            case "serve":
                return Serve.ServeCommand.Execute(args[1..]);
            case "-h" or "-?" or "/?" or "--help" or "help":
                return Usage(Console.Out, 0);
            case "--version" or "version":
                return PrintVersion(new Dictionary<string, string>(StringComparer.Ordinal));
            default:
                return UsageError($"'{args[0]}': the first argument is a command: run (an application), mcp (the MCP server) or serve (to web browsers). "
                    + $"For example: winforms-nt run {(args[0].StartsWith('-') ? "[options] App.exe" : args[0])}");
        }
    }

    /// <summary>How to start winforms-nt itself: its apphost, or "dotnet winforms-nt.dll".</summary>
    internal static string[] Launcher()
    {
        string? process = Environment.ProcessPath;
        string assembly = typeof(Program).Assembly.Location;
        if (process is null)
        {
            return ["dotnet", assembly];
        }

        return Path.GetFileNameWithoutExtension(process).Equals("dotnet", StringComparison.OrdinalIgnoreCase) ? [process, assembly] : [process];
    }

    /// <summary>winforms-nt run [options] App [arguments].</summary>
    private static int Run(string[] args)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        string? application = null;
        string[] applicationArguments = [];
        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            if (arg is "-h" or "-?" or "/?")
            {
                return Usage(Console.Out, 0);
            }

            if (arg == "--")
            {
                if (i + 1 < args.Length)
                {
                    application = args[i + 1];
                    applicationArguments = args[(i + 2)..];
                }

                break;
            }

            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                application = arg;
                applicationArguments = args[(i + 1)..];
                break;
            }

            string name = arg[2..];
            string? value = null;
            int equals = name.IndexOf('=');
            if (equals >= 0)
            {
                value = name[(equals + 1)..];
                name = name[..equals];
            }

            switch (name)
            {
                case "help":
                    return Usage(Console.Out, 0);
                case "version":
                    return PrintVersion(options);
                case "log-missing":
                case "fail-on-missing":
                case "stay":
                case "verbose":
                case "check":
                case "mcp":
                    options[name] = value ?? "";
                    break;
                case "platform":
                case "theme":
                case "shot":
                case "script":
                case "compat":
                case "scale":
                case "timeout":
                case "out":
                case "do":
                    if (value is null)
                    {
                        if (i + 1 >= args.Length)
                        {
                            return UsageError($"{arg} needs a value");
                        }

                        value = args[++i];
                    }

                    options[name] = name == "do" && options.TryGetValue("do", out string? steps) ? steps + "\n" + value : value;
                    break;
                default:
                    return UsageError("unknown option " + arg);
            }
        }

        if (application is null)
        {
            if (args.Length == 0)
            {
                return Usage(Console.Error, ExitCodes.Usage);
            }

            return UsageError("no application was given");
        }

        if (options.TryGetValue("platform", out string? platform) && !s_platforms.Contains(platform, StringComparer.OrdinalIgnoreCase))
        {
            return UsageError($"--platform {platform}: unknown platform (one of {string.Join(", ", s_platforms)})");
        }

        if (options.TryGetValue("scale", out string? scale)
            && (!float.TryParse(scale, System.Globalization.CultureInfo.InvariantCulture, out float factor) || factor is < 0.5f or > 8))
        {
            return UsageError($"--scale {scale}: a number between 0.5 and 8 is expected (1.5, 2)");
        }

        if (options.TryGetValue("timeout", out string? timeout) && (!int.TryParse(timeout, out int seconds) || seconds <= 0))
        {
            return UsageError($"--timeout {timeout}: a number of seconds is expected");
        }

        if (options.TryGetValue("script", out string? script) && !File.Exists(script))
        {
            return UsageError($"--script {script}: the file does not exist");
        }

        bool verbose = options.ContainsKey("verbose");

        // An application built on WinForms-NT itself (net10.0, the WinForms-NT package): it runs as its own process,
        // with its own WinForms-NT, and needs no compat directory (docs/MCP.md, "Two kinds of application").
        if (ApplicationLocator.Locate(application, out _, out _) is { } located && McpLauncher.IsWinFormsNTApplication(located))
        {
            return options.ContainsKey("check")
                ? RunWinFormsNT.Check(located, Console.Out)
                : RunWinFormsNT.Run(located, application, applicationArguments, options);
        }

        string compat = CompatDirectory(options);
        if (!File.Exists(Path.Combine(compat, "System.Windows.Forms.dll")))
        {
            Console.Error.WriteLine(Prefix + $"the compat directory '{compat}' has no System.Windows.Forms.dll. It is installed next to the launcher; "
                + "from a source checkout build tools/winforms-nt, or pass --compat <dir> (or set WINFORMS_NT_COMPAT).");
            return ExitCodes.CannotStart;
        }

        if (options.ContainsKey("check"))
        {
            return Check.Run(application, compat, verbose, Console.Out);
        }

        string? applicationPath = ApplicationLocator.Locate(application, out FileIdentity? identity, out string? error);
        if (applicationPath is null || identity is null)
        {
            Console.Error.WriteLine(Prefix + error);
            return ExitCodes.CannotStart;
        }

        if (identity.NetCoreVersion is { Major: < 5 })
        {
            Console.Error.WriteLine(Prefix + $"'{Path.GetFileName(applicationPath)}' is compiled for {identity.FrameworkDisplay}: not tested, applications for .NET 6 and later are.");
        }

        string applicationDirectory = Path.GetDirectoryName(applicationPath)!;

        // The application sees itself as the process: its folder as the base directory (AppContext.BaseDirectory,
        // Application.StartupPath), itself as the entry assembly and its own command line. The base directory is
        // cached by the first reader: it is set before anything else.
        AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", applicationDirectory + Path.DirectorySeparatorChar);
        string executable = Path.ChangeExtension(applicationPath, ".exe");
        AppContext.SetData("System.Windows.Forms.ExecutablePath", File.Exists(executable) ? executable : applicationPath);

        ApplyRuntimeConfig(applicationPath, verbose);

        // How to start it again (MCP apps_restart): the command line of winforms-nt.
        AppContext.SetData("winforms-nt.command", OwnCommand);

        // An application with MCP enabled is driven by an agent: like an unattended one, it runs headless without a display.
        if (options.TryGetValue("mcp", out string? mcpName))
        {
            Environment.SetEnvironmentVariable("WINFORMS_NT_MCP", string.IsNullOrEmpty(mcpName) ? "1" : mcpName);
        }

        bool unattended = options.ContainsKey("shot") || options.ContainsKey("script") || options.ContainsKey("do")
            || Environment.GetEnvironmentVariable("WINFORMS_NT_MCP") is { Length: > 0 } and not ("0" or "false" or "off");
        if (platform is not null)
        {
            Environment.SetEnvironmentVariable("WINFORMS_NT_PLATFORM", platform.ToLowerInvariant());
        }
        else if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WINFORMS_NT_PLATFORM")) && OperatingSystem.IsLinux()
            && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"))
            && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")))
        {
            if (!unattended)
            {
                Console.Error.WriteLine(Prefix + "there is no display (DISPLAY and WAYLAND_DISPLAY are not set). Run it in a desktop session, "
                    + "or without a display with --platform headless and --shot <png> or --script <file>.");
                return ExitCodes.CannotStart;
            }

            // A picture or a script was asked for and there is no display: the headless platform.
            Environment.SetEnvironmentVariable("WINFORMS_NT_PLATFORM", "headless");
        }

        if (string.Equals(Environment.GetEnvironmentVariable("WINFORMS_NT_PLATFORM"), Serve.RemoteBackend.Platform, StringComparison.OrdinalIgnoreCase)
            && Serve.RemoteBackend.RunnerCopy(compat) is null)
        {
            Console.Error.WriteLine(Prefix + $"the remote backend was asked for, and the compat directory '{compat}' has no {Serve.RemoteBackend.FileName}.");
            return ExitCodes.CannotStart;
        }

        if (NeedsSdl() && !SdlAvailable())
        {
            Console.Error.WriteLine(Prefix + "--platform sdl asks for the SDL3 backend, and SDL 3 is not installed: the runner does not "
                + "carry it. Install SDL 3 (for example: sudo apt install libsdl3-0, sudo dnf install SDL3, brew install sdl3), or use "
                + "the native backend of the system (no --platform: Wayland, X11, Win32 or AppKit).");
            return ExitCodes.CannotStart;
        }

        MissingLog? log = options.TryGetValue("log-missing", out string? logFile) || options.ContainsKey("fail-on-missing")
            ? new MissingLog(string.IsNullOrEmpty(logFile) ? null : logFile, options.ContainsKey("fail-on-missing"))
            : null;

        var context = new CompatLoadContext(applicationPath, compat, verbose);

        // Code of the runtime that resolves a type by name on behalf of the application (resources, TypeDescriptor,
        // the Visual Basic runtime looking for Microsoft.VisualBasic.Forms) must find the application's assemblies:
        // the contextual reflection context, and the default context falls back to the application's.
        AssemblyLoadContext.Default.Resolving += (_, name) => context.LoadForDefault(name);
        using AssemblyLoadContext.ContextualReflectionScope scope = context.EnterContextualReflection();

        Assembly entryAssembly;
        try
        {
            entryAssembly = context.LoadFromAssemblyPath(applicationPath);
        }
        catch (Exception ex) when (ex is BadImageFormatException or FileLoadException)
        {
            Console.Error.WriteLine(Prefix + $"'{applicationPath}' is not a .NET assembly that can be loaded: {ex.Message}");
            return ExitCodes.CannotStart;
        }

        MethodInfo? entryPoint = entryAssembly.EntryPoint;
        if (entryPoint is null)
        {
            Console.Error.WriteLine(Prefix + $"'{applicationPath}' has no entry point (a library?).");
            return ExitCodes.CannotStart;
        }

        // The runner applies --shot, --script and --do itself (CompatHost): WinForms-NT must not also read them from
        // the command line of the process (src/System.Windows.Forms.Mcp/Agent/McpCommandLine.cs), which is the runner's own if the application's
        // cannot be set.
        AppContext.SetSwitch("System.Windows.Forms.Scripts.IsSupported", false);

        Assembly.SetEntryAssembly(entryAssembly);
        SetCommandLine([applicationPath, .. applicationArguments]);

        // The host services of the compat directory (fonts, theme, screenshot, script): WinFormsNT.Compat.dll, in the
        // application's context, since it uses WinForms-NT.
        try
        {
            Assembly host = context.LoadFromAssemblyName(new AssemblyName("WinFormsNT.Compat"));
            host.GetType("WinFormsNT.Compat.CompatHost", throwOnError: true)!
                .GetMethod("Start", BindingFlags.Public | BindingFlags.Static)!
                .Invoke(null, [options]);
        }
        catch (Exception ex)
        {
            Exception cause = ex is TargetInvocationException { InnerException: { } inner } ? inner : ex;
            Console.Error.WriteLine(Prefix + "WinForms-NT could not start: " + cause.Message);
            if (verbose)
            {
                Console.Error.WriteLine(cause);
            }

            return ExitCodes.CannotStart;
        }

        int exitCode = 0;
        Exception? unhandled = null;
        void Run()
        {
            try
            {
                object?[] parameters = entryPoint.GetParameters().Length == 0 ? [] : [applicationArguments];
                object? result = entryPoint.Invoke(null, parameters);
                if (result is Task task)
                {
                    task.GetAwaiter().GetResult();
                    result = task.GetType().GetProperty("Result")?.GetValue(task);
                }

                if (result is int code)
                {
                    exitCode = code;
                }
            }
            catch (TargetInvocationException ex) when (ex.InnerException is not null)
            {
                unhandled = ex.InnerException;
            }
            catch (Exception ex)
            {
                // An asynchronous Main that failed.
                unhandled = ex;
            }
        }

        if (OperatingSystem.IsWindows())
        {
            // [STAThread] of the application's Main: the entry point runs on a single-threaded apartment thread.
            var thread = new Thread(Run);
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
        }
        else
        {
            Run();
        }

        if (unhandled is not null)
        {
            // The application's own unhandled exception, with its stack, and what it usually means here.
            AppContext.SetData("winforms-nt.unhandled-exception", unhandled.ToString());
            Console.Error.WriteLine(Prefix + "the application ended with an unhandled exception:");
            Console.Error.WriteLine(unhandled);
            if (Hint(unhandled) is { } hint)
            {
                Console.Error.WriteLine(Prefix + hint);
            }

            return log?.Finish(ExitCodes.UnhandledException) ?? ExitCodes.UnhandledException;
        }

        if (Environment.ExitCode != 0 && exitCode == 0)
        {
            exitCode = Environment.ExitCode;
        }

        // A failed --script step wins over the application's own exit code.
        if (AppContext.GetData("winforms-nt.script-failed") is not null)
        {
            exitCode = ExitCodes.ScriptFailed;
        }

        return log?.Finish(exitCode) ?? exitCode;
    }

    internal static string CompatDirectory(Dictionary<string, string> options)
    {
        string launcherDirectory = Path.GetDirectoryName(typeof(Program).Assembly.Location)!;
        string? compat = options.GetValueOrDefault("compat");
        if (string.IsNullOrEmpty(compat))
        {
            compat = Environment.GetEnvironmentVariable("WINFORMS_NT_COMPAT");
        }

        return Path.GetFullPath(string.IsNullOrEmpty(compat) ? Path.Combine(launcherDirectory, "compat") : compat);
    }

    /// <summary>What an exception that ended the application usually means under the launcher.</summary>
    internal static string? Hint(Exception exception)
    {
        for (Exception? e = exception; e is not null; e = e.InnerException)
        {
            switch (e)
            {
                case EntryPointNotFoundException:
                case DllNotFoundException:
                    return OperatingSystem.IsWindows()
                        ? "a native library the application calls was not found."
                        : "the application calls a native library through P/Invoke; the libraries of Windows (user32.dll, gdi32.dll, kernel32.dll...) do not exist here. "
                            + "'winforms-nt run --check <application>' lists every such call. See " + Documentation + "#what-does-not-work";
                case MissingMethodException:
                case MissingFieldException:
                case TypeLoadException:
                    return "the application uses a type or member that WinForms-NT or System.Drawing.Managed does not have. "
                        + "'winforms-nt run --check <application>' lists them all. See " + Documentation + "#what-does-not-work";
                case FileNotFoundException { FileName: { } file } when file.Contains("Version=", StringComparison.Ordinal):
                    return "an assembly the application references was not found: WPF (PresentationFramework, WindowsBase...) and other Windows-only "
                        + "assemblies are not provided. 'winforms-nt run --check <application>' lists them. See " + Documentation + "#what-does-not-work";
                case PlatformNotSupportedException:
                    return "the application uses an API of .NET that only works on Windows (registry, event log, COM...). See " + Documentation + "#what-does-not-work";
            }
        }

        return null;
    }

    internal static string Version
        => typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? typeof(Program).Assembly.GetName().Version?.ToString()
            ?? "?";

    /// <summary>Printed by --version and --help.</summary>
    private const string CopyrightNotice =
        "Copyright (c) Ice Tea Group LLC. MIT license.\nCreated by Gianluca Pivato, developed together with Claude (Anthropic's AI model).";

    /// <summary>
    ///  Whether the SDL3 backend was asked for (--platform sdl). By default it is only the last candidate after the native
    ///  backends (Wayland, X11, Win32, AppKit), which the runner carries; there WinForms-NT reports why none could start.
    /// </summary>
    private static bool NeedsSdl()
        => string.Equals(Environment.GetEnvironmentVariable("WINFORMS_NT_PLATFORM"), "sdl", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the SDL 3 library of the system can be loaded (the runner package does not include it).</summary>
    private static bool SdlAvailable()
    {
        string[] names = OperatingSystem.IsWindows() ? ["SDL3.dll"]
            : OperatingSystem.IsMacOS() ? ["libSDL3.dylib", "libSDL3.0.dylib", "/opt/homebrew/lib/libSDL3.dylib", "/usr/local/lib/libSDL3.dylib"]
            : ["libSDL3.so.0", "libSDL3.so"];
        foreach (string name in names)
        {
            if (System.Runtime.InteropServices.NativeLibrary.TryLoad(name, out nint handle))
            {
                System.Runtime.InteropServices.NativeLibrary.Free(handle);
                return true;
            }
        }

        return false;
    }

    private static int PrintVersion(Dictionary<string, string> options)
    {
        Console.Out.WriteLine("winforms-nt " + Version);
        Console.Out.WriteLine(CopyrightNotice);
        Console.Out.WriteLine("  runtime:           .NET " + Environment.Version + " (" + RuntimeInformation.RuntimeIdentifier + ")");
        string compat = CompatDirectory(options);
        Console.Out.WriteLine("  compat directory:  " + compat);
        foreach ((string label, string file) in new[] { ("WinForms-NT:      ", "System.Windows.Forms.dll"), ("SDM:              ", "System.Drawing.Managed.dll") })
        {
            string path = Path.Combine(compat, file);
            string version = File.Exists(path) ? FileVersionInfo.GetVersionInfo(path).ProductVersion ?? "?" : "not found";
            Console.Out.WriteLine($"  {label} {file} {version}");
        }

        return 0;
    }

    private static int UsageError(string message)
    {
        Console.Error.WriteLine(Prefix + message);
        Console.Error.WriteLine("Usage: winforms-nt run [options] <App.dll | App.exe | folder> [application arguments]");
        Console.Error.WriteLine("       winforms-nt mcp [command] [arguments]   (winforms-nt --help, winforms-nt mcp help)");
        Console.Error.WriteLine("       winforms-nt serve [options] <App.dll | App.exe | folder>   (winforms-nt serve --help)");
        return ExitCodes.Usage;
    }

    private static int Usage(TextWriter output, int code)
    {
        output.WriteLine("""
            winforms-nt run [options] <App.dll | App.exe | folder> [application arguments]
            winforms-nt run --check [--verbose] <App.dll | App.exe | folder>
            winforms-nt mcp [command] [arguments]
            winforms-nt serve [options] <App.dll | App.exe | folder> [application arguments]

            run: runs a compiled Windows Forms application (net6.0-windows ... net10.0-windows), unmodified, on
            WinForms-NT: Linux, macOS and Windows, without Microsoft's Windows Desktop runtime. Also runs an application
            built on WinForms-NT (net10.0), as its own process with its own WinForms-NT. Everything after the
            application is passed to the application.

            mcp: the MCP server of WinForms-NT applications, for AI agents (register it once:
            claude mcp add winforms-nt -- winforms-nt mcp), and the same tools from the command line:
            winforms-nt mcp list, winforms-nt mcp screenshot -o shot.png... (winforms-nt mcp help).

            serve: serves an application to web browsers (the remote backend, docs/REMOTE.md): each browser gets its
            own instance, running here and drawn in the page; Windows builds and WinForms-NT applications alike
            (winforms-nt serve --help).

            The application:
              App.dll                the application's assembly
              App.exe                its Windows executable: the App.dll next to it is run
              folder                 a folder with one application (one *.runtimeconfig.json)

            Before running:
              --check                do not run: list what the application references that is missing (types, members,
                                     assemblies) and its P/Invokes into Windows libraries, per library and function.
                                     Exit code 0: nothing found, 4: something is missing, 8: Windows libraries only
              --version              the versions of the launcher, of WinForms-NT and of the runtime
              --help, -h             this text

            Display:
              --platform <name>      wayland, x11, sdl, headless, win32, mac or remote (default: the native backend
                                     of the system; headless when --shot/--script is given and there is no display; remote:
                                     shown in a web browser at http://127.0.0.1:8090/, for one user, docs/REMOTE.md)
              --theme <name>         a WinForms-NT theme: windows11-dark, classic, macos, gnome... (docs/THEMES.md) or a theme file
              --scale <factor>       the device scale of the headless windows (1.5, 2...)

            Unattended runs:
              --shot <png>           save a picture of the application's windows once it is idle, then exit
              --script <file>        run a script once the first form is shown, then exit
              --do "<command>"       one script command (repeatable; run after those of --script)
              --out <dir>            what $OUT stands for in a script (default: the current directory)
              --stay                 keep the application running after --shot/--script/--do
              --mcp[=<name>]         enable MCP in the application (WINFORMS_NT_MCP), under that name
              --timeout <seconds>    give up (exit code 5) when --shot/--script did not finish (default 120)

            Diagnostics:
              --log-missing[=file]   report what the application needs at run time and does not get: missing types and
                                     members, native libraries (P/Invoke), what is not supported on this system, each
                                     with the method that needed it; a summary at exit
              --fail-on-missing      exit code 4 when a type or member was missing (and the application returned 0)
              --verbose              print how each assembly, native library and font is resolved
              --compat <dir>         another compat directory (default: compat/ next to the launcher, or the
                                     environment variable WINFORMS_NT_COMPAT)

            Exit code: the application's own, or 2 wrong command line, 3 a script step failed, 4 missing types or
            members (--fail-on-missing, --check), 5 timeout, 6 the application cannot be started (not found, not a
            .NET 6+ assembly, no display), 7 the application ended with an unhandled exception, 8 --check found
            P/Invokes into Windows libraries only.

            Documentation: https://github.com/iceteagroup/WinForms-NT/blob/main/docs/RUNNER.md
            """);
        output.WriteLine(CopyrightNotice);
        return code;
    }
}

/// <summary>Finds the assembly to run from what the user named, and says why when there is none.</summary>
internal static class ApplicationLocator
{
    /// <summary>
    ///  App.dll, App.exe (an apphost: App.dll is next to it), App (the same on Unix) or the folder of one application.
    ///  Null with <paramref name="error"/> set when the application cannot be run.
    /// </summary>
    public static string? Locate(string given, out FileIdentity? identity, out string? error)
    {
        identity = null;
        error = null;
        string path = given;
        if (Directory.Exists(path))
        {
            string[] configs = RuntimeConfigs(path);
            if (configs.Length == 0)
            {
                error = $"the folder '{given}' has no *.runtimeconfig.json: name the application's .dll or .exe.";
                return null;
            }

            if (configs.Length > 1)
            {
                error = $"the folder '{given}' holds {configs.Length} applications ({string.Join(", ", configs.Select(c => Path.GetFileName(c)[..^".runtimeconfig.json".Length] + ".dll"))}): name one.";
                return null;
            }

            path = configs[0][..^".runtimeconfig.json".Length] + ".dll";
        }

        path = Path.GetFullPath(path);
        if (!File.Exists(path))
        {
            if (File.Exists(path + ".dll"))
            {
                path += ".dll";
            }
            else
            {
                error = $"'{given}' was not found.";
                return null;
            }
        }

        try
        {
            identity = AppInspection.Identify(path);
            if (identity.Kind is FileKind.Native or FileKind.SingleFileBundle or FileKind.NotPortableExecutable)
            {
                // An apphost (App.exe on Windows, App on Unix): the application is the App.dll next to it.
                string[] candidates = [Path.ChangeExtension(path, ".dll"), path + ".dll"];
                string? assembly = path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? null : candidates.FirstOrDefault(File.Exists);
                if (assembly is null)
                {
                    error = identity.Kind switch
                    {
                        FileKind.SingleFileBundle => $"'{given}' is a single-file application: its assemblies are packed inside the executable and cannot be loaded from there. "
                            + "Publish the application without PublishSingleFile (a folder with App.dll).",
                        FileKind.Native => $"'{given}' is a native executable, not a .NET assembly, and there is no {Path.GetFileName(candidates[0])} next to it. "
                            + "The .exe of a .NET application is a small host that starts the App.dll in the same folder: that file is needed. "
                            + "(A Native AOT or C++ program cannot be run.)",
                        _ => $"'{given}' is not a .NET assembly.",
                    };
                    return null;
                }

                path = assembly;
                identity = AppInspection.Identify(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = $"'{given}' cannot be read: {ex.Message}";
            return null;
        }

        string file = Path.GetFileName(path);
        switch (identity.Kind)
        {
            case FileKind.NotPortableExecutable:
            case FileKind.Native:
            case FileKind.SingleFileBundle:
                error = $"'{file}' is not a .NET assembly.";
                return null;
            case FileKind.MixedMode when !OperatingSystem.IsWindows():
                error = $"'{file}' is a mixed-mode (C++/CLI) assembly: it contains native Windows code and cannot be loaded outside Windows.";
                return null;
        }

        if (identity.IsNetFramework)
        {
            error = $"'{file}' is a {identity.FrameworkDisplay} application. Only applications compiled for .NET 6 or later (net6.0-windows ... net10.0-windows) "
                + "can be run: the assemblies of the .NET Framework are another runtime. Retarget the project to .NET first, "
                + "or port its sources to the WinForms-NT package (docs/PORTING.md).";
            return null;
        }

        if (!identity.HasEntryPoint)
        {
            error = $"'{file}' is a library (it has no entry point): name the application's own assembly.";
            return null;
        }

        if (identity.NetCoreVersion is { } version && version.Major > Environment.Version.Major)
        {
            error = $"'{file}' is compiled for {identity.FrameworkDisplay} and this is the .NET {Environment.Version} runtime. "
                + $"Install the .NET {version.Major} runtime: winforms-nt runs on the newest runtime that is installed.";
            return null;
        }

        return path;
    }

    public static string[] RuntimeConfigs(string directory)
        => Directory.GetFiles(directory, "*.runtimeconfig.json")
            .Where(f => !f.EndsWith(".runtimeconfig.dev.json", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToArray();
}
