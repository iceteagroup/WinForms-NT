using System.Diagnostics;

namespace WinFormsNT.Run;

/// <summary>
///  winforms-nt run of an application built on WinForms-NT (net10.0, the WinForms-NT package; docs/MCP.md, "Two kinds
///  of application"): it runs as its own process with its own WinForms-NT, exactly as it ships, and the runner loads
///  nothing into it. The display options become environment variables, which WinForms-NT reads when its platform is
///  created; the unattended options (--script, --do, --shot, --out, --stay, --timeout) are passed on to the
///  application's command line, where WinForms-NT reads them itself and runs the script with the same engine and the
///  same exit codes as the in-process path (src/System.Windows.Forms.Mcp/Agent/McpCommandLine.cs).
/// </summary>
internal static class RunWinFormsNT
{
    /// <summary>How long after --timeout the runner ends an application whose own watchdog did not (a hung process).</summary>
    private static readonly TimeSpan s_grace = TimeSpan.FromSeconds(30);

    /// <summary>winforms-nt run --check of such an application: the compiler already checked what it references.</summary>
    public static int Check(string applicationPath, TextWriter output)
    {
        output.WriteLine($"winforms-nt run --check: {applicationPath}");
        output.WriteLine($"'{Path.GetFileName(applicationPath)}' is built on WinForms-NT: it carries its own System.Windows.Forms, and the compiler "
            + "already checked what it references. There is nothing to check: run it with winforms-nt run.");
        return 0;
    }

    public static int Run(string applicationPath, string given, string[] arguments, Dictionary<string, string> options)
    {
        bool remote = string.Equals(options.GetValueOrDefault("platform"), Serve.RemoteBackend.Platform, StringComparison.OrdinalIgnoreCase);
        foreach (string option in new[] { "log-missing", "fail-on-missing", "compat" })
        {
            // --compat also names where the runner's remote backend is, for an application without its own.
            if (options.ContainsKey(option) && !(option == "compat" && remote))
            {
                Console.Error.WriteLine(Program.Prefix + $"--{option} applies to compiled Windows builds only: "
                    + $"'{Path.GetFileName(applicationPath)}' is built on WinForms-NT and runs with its own. Ignored.");
            }
        }

        bool unattended = options.ContainsKey("shot") || options.ContainsKey("script") || options.ContainsKey("do");

        // The unattended options, after the application's own arguments (an application that reads args[0] still
        // finds its own first), with the paths made absolute.
        var passed = new List<string>(arguments);
        foreach (string name in new[] { "script", "out", "shot", "timeout" })
        {
            if (options.TryGetValue(name, out string? value))
            {
                passed.Add("--" + name);
                passed.Add(name is "timeout" ? value : Path.GetFullPath(value));
            }
        }

        if (options.TryGetValue("do", out string? commands))
        {
            foreach (string command in commands.Split('\n'))
            {
                passed.Add("--do");
                passed.Add(command);
            }
        }

        if (options.ContainsKey("stay"))
        {
            passed.Add("--stay");
        }

        ProcessStartInfo start = McpLauncher.StartInfo(given, applicationPath, passed, redirect: false);

        // The working directory stays the caller's, as in the in-process path: relative paths in the application's
        // arguments mean what they meant where winforms-nt was typed.
        start.WorkingDirectory = Environment.CurrentDirectory;

        if (options.TryGetValue("mcp", out string? mcpName))
        {
            start.Environment["WINFORMS_NT_MCP"] = string.IsNullOrEmpty(mcpName) ? "1" : mcpName;
        }

        bool mcp = start.Environment.TryGetValue("WINFORMS_NT_MCP", out string? mcpVariable)
            && mcpVariable is { Length: > 0 } and not ("0" or "false" or "off");
        if (options.TryGetValue("platform", out string? platform))
        {
            start.Environment["WINFORMS_NT_PLATFORM"] = platform.ToLowerInvariant();
        }
        else if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WINFORMS_NT_PLATFORM")) && OperatingSystem.IsLinux()
            && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"))
            && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")))
        {
            if (!unattended && !mcp)
            {
                Console.Error.WriteLine(Program.Prefix + "there is no display (DISPLAY and WAYLAND_DISPLAY are not set). Run it in a desktop session, "
                    + "or without a display with --platform headless and --shot <png> or --script <file>.");
                return ExitCodes.CannotStart;
            }

            // A picture, a script or an agent and no display: the headless platform, as for a Windows build.
            start.Environment["WINFORMS_NT_PLATFORM"] = "headless";
        }

        // The remote backend (docs/REMOTE.md): the application's own, else the runner's as a startup hook.
        if (start.Environment.TryGetValue("WINFORMS_NT_PLATFORM", out string? chosen) && string.Equals(chosen, Serve.RemoteBackend.Platform, StringComparison.OrdinalIgnoreCase))
        {
            string compat = Program.CompatDirectory(options);
            if (Serve.RemoteBackend.Missing(applicationPath, winFormsNT: true, compat) is { } missing)
            {
                Console.Error.WriteLine(Program.Prefix + missing);
                return ExitCodes.CannotStart;
            }

            Serve.RemoteBackend.Prepare(start, applicationPath, compat);
        }

        if (options.TryGetValue("scale", out string? scale))
        {
            start.Environment["WINFORMS_NT_SCALE"] = scale;
        }

        if (options.TryGetValue("theme", out string? theme))
        {
            start.Environment["WINFORMS_NT_THEME"] = theme;
        }

        if (options.ContainsKey("verbose"))
        {
            Console.Error.WriteLine(Program.Prefix + $"'{Path.GetFileName(applicationPath)}' is built on WinForms-NT: it runs as its own process, with its own WinForms-NT");
            Console.Error.WriteLine(Program.Prefix + "command: " + string.Join(" ", new[] { start.FileName }.Concat(start.ArgumentList).Select(Quote)));
            foreach (string name in new[] { "WINFORMS_NT_PLATFORM", "WINFORMS_NT_SCALE", "WINFORMS_NT_THEME", "WINFORMS_NT_MCP", "DOTNET_STARTUP_HOOKS" })
            {
                if (start.Environment.TryGetValue(name, out string? value) && !string.IsNullOrEmpty(value))
                {
                    Console.Error.WriteLine(Program.Prefix + $"{name}={value}");
                }
            }
        }

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new InvalidOperationException("no process was started");
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Console.Error.WriteLine(Program.Prefix + $"'{start.FileName}' could not be started: {ex.Message}");
            return ExitCodes.CannotStart;
        }

        using (process)
        {
            // Ctrl+C reaches the application too (it shares the console): the runner waits for it to end.
            Console.CancelKeyPress += (_, e) => e.Cancel = true;

            // The application ends itself after --timeout (exit code 5); a process that hangs so badly that it cannot
            // is ended by the runner a little later.
            TimeSpan limit = unattended && !options.ContainsKey("stay")
                ? TimeSpan.FromSeconds(options.TryGetValue("timeout", out string? timeout) && int.TryParse(timeout, out int seconds) ? seconds : 120) + s_grace
                : Timeout.InfiniteTimeSpan;
            if (!process.WaitForExit(limit))
            {
                Console.Error.WriteLine(Program.Prefix + $"script: the application did not end {limit.TotalSeconds:0} s after its start: ended");
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                }

                process.WaitForExit();
                return ExitCodes.Timeout;
            }

            process.WaitForExit();
            return process.ExitCode;
        }
    }

    private static string Quote(string argument)
        => argument.Length > 0 && !argument.Any(c => char.IsWhiteSpace(c) || c is '"' or '\'') ? argument : "\"" + argument.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
}
