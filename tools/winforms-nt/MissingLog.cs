using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.Loader;

namespace WinFormsNT.Run;

/// <summary>
///  --log-missing: every exception that says the application needed something WinForms-NT (or this system) does not
///  have, as it is thrown (first chance: also when the application catches it), once each, with the method that
///  needed it.
/// </summary>
internal sealed class MissingLog
{
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly List<(string Kind, string Message, string Where)> _records = [];
    private readonly StreamWriter? _file;
    private readonly bool _fail;
    private int _binding;
    private int _unsupported;
    private bool _finished;

    [ThreadStatic]
    private static bool t_logging;

    public MissingLog(string? file, bool fail)
    {
        _fail = fail;
        if (file is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
            _file = new StreamWriter(file, append: false) { AutoFlush = true };
        }

        AppDomain.CurrentDomain.FirstChanceException += OnFirstChance;

        // An unhandled exception of the application ends the process without the exit handlers: the summary first.
        AppDomain.CurrentDomain.UnhandledException += (_, _) => Finish(1);

        // Environment.Exit and Application.Exit paths that never return to the launcher's Main.
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            int code = Finish(Environment.ExitCode);
            if (code != Environment.ExitCode)
            {
                Environment.ExitCode = code;
            }
        };
    }

    private static string? Classify(Exception exception) => exception switch
    {
        EntryPointNotFoundException => "entry-point-not-found",
        DllNotFoundException => "dll-not-found",
        TypeLoadException => "type-load",
        MissingMethodException => "missing-method",
        MissingFieldException => "missing-field",
        MissingMemberException => "missing-member",
        MethodAccessException or FieldAccessException => "member-access",
        InvalidProgramException => "invalid-program",
        BadImageFormatException => "bad-image",
        FileNotFoundException { FileName: { } name } when name.Contains("Version=", StringComparison.Ordinal) || name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) => "assembly-not-found",
        FileLoadException { FileName: { } name } when name.Contains("Version=", StringComparison.Ordinal) => "assembly-not-loaded",
        PlatformNotSupportedException => "not-supported",
        NotImplementedException => "not-implemented",
        _ => null,
    };

    private static bool IsBinding(string kind) => kind is not ("not-supported" or "not-implemented" or "dll-not-found" or "entry-point-not-found");

    private void OnFirstChance(object? sender, FirstChanceExceptionEventArgs e)
    {
        if (t_logging)
        {
            return;
        }

        t_logging = true;
        try
        {
            string? kind = Classify(e.Exception);
            if (kind is null)
            {
                return;
            }

            // Satellite assemblies are probed for every culture: not a gap.
            if (kind == "assembly-not-found" && e.Exception is FileNotFoundException { FileName: { } file } && file.Contains(".resources", StringComparison.Ordinal))
            {
                return;
            }

            string message = e.Exception.Message.ReplaceLineEndings(" ").Trim();
            if (kind == "dll-not-found")
            {
                // The loader's advice (strace, LD_DEBUG) and the list of probed paths are not needed here.
                int end = message.IndexOf(" In order to help diagnose", StringComparison.Ordinal);
                if (end > 0)
                {
                    message = message[..end];
                }
            }

            string where = Where();
            string line = $"{kind}: {message}{(where.Length > 0 ? $" [in {where}]" : "")}";
            lock (_seen)
            {
                // A library is reported once for every function of it that is reached.
                if (!_seen.Add(kind + "|" + message + (kind is "dll-not-found" or "entry-point-not-found" ? "|" + where : "")))
                {
                    return;
                }

                if (IsBinding(kind))
                {
                    _binding++;
                }
                else
                {
                    _unsupported++;
                }

                _records.Add((kind, message, where));
                Console.Error.WriteLine("winforms-nt: " + line);
                _file?.WriteLine(line);
            }
        }
        catch (Exception)
        {
            // Never let the log break the application.
        }
        finally
        {
            t_logging = false;
        }
    }

    /// <summary>The innermost methods of the application or of WinForms-NT on the stack: who needed the member.</summary>
    private static string Where()
    {
        var frames = new System.Diagnostics.StackTrace(3, false).GetFrames();
        var names = new List<string>();
        foreach (System.Diagnostics.StackFrame frame in frames)
        {
            MethodBase? method = frame.GetMethod();
            Type? type = method?.DeclaringType;
            if (method is null || type is null)
            {
                continue;
            }

            Assembly assembly = type.Assembly;
            if (assembly == typeof(Program).Assembly || assembly == typeof(object).Assembly)
            {
                continue;
            }

            if (AssemblyLoadContext.GetLoadContext(assembly) == AssemblyLoadContext.Default)
            {
                continue;
            }

            string name = $"{type.FullName}.{method.Name}";
            if (names.Count > 0 && names[^1] == name)
            {
                continue; // the P/Invoke stub and its declaration
            }

            names.Add(name);
            if (names.Count == 2)
            {
                break;
            }
        }

        return string.Join(" < ", names);
    }

    /// <summary>The summary at exit: what was logged, grouped by what the user can do about it.</summary>
    private void Report(TextWriter output)
    {
        string system = OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsMacOS() ? "macOS" : OperatingSystem.IsLinux() ? "Linux" : "this system";
        output.WriteLine("winforms-nt: what the application needed and did not get");

        var native = _records.Where(r => r.Kind is "dll-not-found" or "entry-point-not-found").ToList();
        if (native.Count > 0)
        {
            output.WriteLine($"  Native libraries (P/Invoke) that are not available on {system}: {native.Count}");
            foreach ((string kind, string message, string where) in native)
            {
                string library = Quoted(message, kind == "dll-not-found" ? 0 : 1) ?? message;
                string what = kind == "dll-not-found" ? library : $"{library}: no function '{Quoted(message, 0)}'";
                output.WriteLine($"    {what,-22} {(where.Length > 0 ? "called by " + where : "")}".TrimEnd());
            }

            output.WriteLine("    The call throws DllNotFoundException; the application goes on only if it catches it.");
        }

        var binding = _records.Where(r => IsBinding(r.Kind)).ToList();
        if (binding.Count > 0)
        {
            output.WriteLine($"  Types, members and assemblies that WinForms-NT and System.Drawing.Managed do not have: {binding.Count}");
            foreach ((string kind, string message, string where) in binding)
            {
                output.WriteLine($"    {kind}: {message}{(where.Length > 0 ? $" [in {where}]" : "")}");
            }
        }

        var unsupported = _records.Where(r => r.Kind is "not-supported" or "not-implemented").ToList();
        if (unsupported.Count > 0)
        {
            output.WriteLine($"  API that does nothing on {system} (PlatformNotSupportedException, NotImplementedException): {unsupported.Count}");
            foreach ((string _, string message, string where) in unsupported)
            {
                output.WriteLine($"    {message}{(where.Length > 0 ? $" [in {where}]" : "")}");
            }
        }

        output.WriteLine("  'winforms-nt run --check <application>' lists what the application references without running it.");
        output.WriteLine("  What each of these means: " + Program.Documentation + "#what-does-not-work");
    }

    /// <summary>The n-th text between single quotes of a message of the runtime.</summary>
    private static string? Quoted(string message, int index)
    {
        string[] parts = message.Split('\'');
        return 2 * index + 1 < parts.Length ? parts[2 * index + 1] : null;
    }

    public int Finish(int exitCode)
    {
        if (_finished)
        {
            return _fail && _binding > 0 && exitCode == 0 ? ExitCodes.Missing : exitCode;
        }

        _finished = true;
        AppDomain.CurrentDomain.FirstChanceException -= OnFirstChance;
        string summary = $"{_binding} binding failures (missing or incompatible types and members), {_unsupported} not supported here (platform, native libraries)";
        lock (_seen)
        {
            if (_records.Count > 0)
            {
                var report = new StringWriter();
                Report(report);
                Console.Error.Write(report.ToString());
                _file?.WriteLine();
                _file?.Write(report.ToString());
            }
        }

        Console.Error.WriteLine("winforms-nt: " + summary);
        _file?.WriteLine("# " + summary);
        _file?.Dispose();
        return _fail && _binding > 0 && exitCode == 0 ? ExitCodes.Missing : exitCode;
    }
}
