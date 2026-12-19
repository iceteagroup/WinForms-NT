// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;

namespace System.Windows.Forms.Tests;

/// <summary>
///  A private D-Bus session for the tests of the Linux desktop services: <c>dbus-daemon --session</c> with its own
///  configuration and data directories (XDG_CONFIG_HOME, XDG_DATA_HOME: dconf, portals and input methods never touch
///  the user's settings), and the processes started on it (portals, input methods, the accessibility bus), all ended
///  with it. <see langword="null"/> where dbus-daemon is missing.
/// </summary>
internal sealed class PrivateSession : IDisposable
{
    private readonly Process _daemon;
    private readonly List<Process> _children = [];
    private readonly string _home;

    private PrivateSession(Process daemon, string address, Dictionary<string, string?> environment, string home)
    {
        _daemon = daemon;
        Address = address;
        Environment = environment;
        _home = home;
    }

    internal string Address { get; }

    /// <summary>The environment of the processes of the session (with DBUS_SESSION_BUS_ADDRESS).</summary>
    internal Dictionary<string, string?> Environment { get; }

    /// <summary>Whether a program is installed.</summary>
    internal static bool Has(string path) => OperatingSystem.IsLinux() && File.Exists(path);

    internal static PrivateSession? Start(IReadOnlyDictionary<string, string?>? environment = null)
    {
        if (!Has("/usr/bin/dbus-daemon") || !File.Exists("/usr/share/dbus-1/session.conf"))
        {
            return null;
        }

        string home = Path.Combine(Path.GetTempPath(), $"winforms-nt-session-{System.Environment.ProcessId}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(home, "config"));
        Directory.CreateDirectory(Path.Combine(home, "data"));
        Dictionary<string, string?> env = new()
        {
            ["XDG_CONFIG_HOME"] = Path.Combine(home, "config"),
            ["XDG_DATA_HOME"] = Path.Combine(home, "data"),
            ["GSETTINGS_BACKEND"] = "dconf",
            ["NO_AT_BRIDGE"] = "1",
        };
        foreach ((string key, string? value) in environment ?? new Dictionary<string, string?>())
        {
            env[key] = value;
        }

        ProcessStartInfo info = new("/usr/bin/dbus-daemon", "--session --nofork --print-address=1")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        Apply(info, env);
        Process daemon = Process.Start(info)!;
        string? address = daemon.StandardOutput.ReadLine();
        if (string.IsNullOrEmpty(address))
        {
            daemon.Kill();
            return null;
        }

        env["DBUS_SESSION_BUS_ADDRESS"] = address.Trim();
        return new PrivateSession(daemon, address.Trim(), env, home);
    }

    private static void Apply(ProcessStartInfo info, IReadOnlyDictionary<string, string?> env)
    {
        foreach ((string key, string? value) in env)
        {
            if (value is null)
            {
                info.Environment.Remove(key);
            }
            else
            {
                info.Environment[key] = value;
            }
        }
    }

    /// <summary>Starts a program on the session (ended with it); its output goes to <paramref name="log"/> when given.</summary>
    internal Process Launch(string file, string arguments = "", string? log = null)
    {
        ProcessStartInfo info = new(file, arguments)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        Apply(info, Environment);
        Process process = Process.Start(info)!;
        _children.Add(process);
        StreamWriter? writer = log is null ? null : new StreamWriter(log) { AutoFlush = true };
        process.OutputDataReceived += (_, e) => { lock (_children) { writer?.WriteLine(e.Data); } };
        process.ErrorDataReceived += (_, e) => { lock (_children) { writer?.WriteLine(e.Data); } };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return process;
    }

    /// <summary>Runs a program on the session to its end: its exit code and output.</summary>
    internal (int Exit, string Output) Run(string file, string arguments, int milliseconds = 10000)
    {
        ProcessStartInfo info = new(file, arguments)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        Apply(info, Environment);
        using Process process = Process.Start(info)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(milliseconds))
        {
            process.Kill();
            return (-1, "timeout");
        }

        return (process.ExitCode, output.Result + error.Result);
    }

    /// <summary>Waits until <paramref name="name"/> has an owner on the bus.</summary>
    internal bool WaitForName(string name, int milliseconds = 10000)
    {
        long deadline = System.Environment.TickCount64 + milliseconds;
        while (System.Environment.TickCount64 < deadline)
        {
            if (Run("/usr/bin/gdbus", $"call --session --dest org.freedesktop.DBus --object-path /org/freedesktop/DBus --method org.freedesktop.DBus.NameHasOwner {name}").Output.Contains("true", StringComparison.Ordinal))
            {
                return true;
            }

            Thread.Sleep(100);
        }

        return false;
    }

    public void Dispose()
    {
        foreach (Process child in _children)
        {
            try
            {
                child.Kill(entireProcessTree: true);
                child.WaitForExit(2000);
            }
            catch (InvalidOperationException)
            {
            }

            child.Dispose();
        }

        // Services the bus started itself (dconf-service, the document portal) end with it.
        _daemon.Kill();
        _daemon.WaitForExit(2000);
        _daemon.Dispose();
        try
        {
            Directory.Delete(_home, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
