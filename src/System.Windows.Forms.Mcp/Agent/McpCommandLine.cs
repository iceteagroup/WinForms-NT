// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;

namespace System.Windows.Forms.Mcp;

/// <summary>
///  The unattended options of <c>winforms-nt run</c> on the command line of a WinForms-NT application itself:
///  <c>--script &lt;file&gt;</c>, <c>--do "&lt;command&gt;"</c> (repeatable), <c>--shot &lt;png&gt;</c>, <c>--out &lt;dir&gt;</c>,
///  <c>--stay</c>, <c>--timeout &lt;seconds&gt;</c> (docs/RUNNER.md). Read once the platform exists, so that any
///  WinForms-NT application, however it is started (<c>dotnet App.dll --shot a.png</c>, its apphost, or
///  <c>winforms-nt run</c>, which passes them on), can be scripted and photographed with the engine of the runner,
///  without the runner loading anything into it. Everything else on the command line is the application's.
/// </summary>
internal static class McpCommandLine
{
    private const string FeatureSwitch = "System.Windows.Forms.Scripts.IsSupported";
    private const string Prefix = "winforms-nt: ";

    private static int s_started;

    /// <summary>
    ///  Whether the options are read (false: trimmed away, the options are left to the application). MSBuild property
    ///  WinFormsNtScripts=false. The runner sets it to false for a compiled Windows build, whose options it applies itself.
    /// </summary>
    [FeatureSwitchDefinition(FeatureSwitch)]
    internal static bool IsSupported => !AppContext.TryGetSwitch(FeatureSwitch, out bool supported) || supported;

    /// <summary>The platform was created: starts the script of the command line, if it has one.</summary>
    internal static void OnPlatformReady()
    {
        if (!IsSupported || Interlocked.Exchange(ref s_started, 1) != 0)
        {
            return;
        }

        string[] arguments = Environment.GetCommandLineArgs();
        List<string>? steps;
        int timeout;
        try
        {
            steps = Parse(arguments.Length > 0 ? arguments[1..] : [], out timeout);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Console.Error.WriteLine(Prefix + ex.Message);
            Environment.Exit(2);
            return;
        }

        if (steps is null)
        {
            return;
        }

        McpScript.StartUnattended(steps, timeout);

        // A failed step makes the exit code 3 also when Main returns its own (an int Main returning 0): the handler runs
        // after the report of StartUnattended, which may record a failure itself.
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            if (AppContext.GetData("winforms-nt.script-failed") is not null && AppContext.GetData("winforms-nt.unhandled-exception") is null)
            {
                Environment.ExitCode = 3;
            }
        };
    }

    /// <summary>
    ///  The steps the options ask for, built as the runner builds them (tools/binary-compat/Compat/CompatHost.cs): the
    ///  lines of --script, then those of --do, then "wait 400" and "shot" for --shot; $OUT replaced; a last "exit"
    ///  unless --stay. Null when there is nothing to run. Throws <see cref="ArgumentException"/> for a value that is
    ///  missing or wrong, <see cref="IOException"/> for a script that cannot be read.
    /// </summary>
    internal static List<string>? Parse(IReadOnlyList<string> arguments, out int timeout)
    {
        timeout = 120;
        string? script = null;
        string? shot = null;
        string? output = null;
        bool stay = false;
        var commands = new List<string>();
        for (int i = 0; i < arguments.Count; i++)
        {
            string argument = arguments[i];
            if (!argument.StartsWith("--", StringComparison.Ordinal))
            {
                continue;
            }

            string name = argument[2..];
            string? value = null;
            int equals = name.IndexOf('=');
            if (equals >= 0)
            {
                value = name[(equals + 1)..];
                name = name[..equals];
            }

            if (name == "stay")
            {
                stay = true;
                continue;
            }

            if (name is not ("script" or "do" or "shot" or "out" or "timeout"))
            {
                continue;
            }

            if (value is null)
            {
                if (i + 1 >= arguments.Count)
                {
                    throw new ArgumentException($"--{name} needs a value");
                }

                value = arguments[++i];
            }

            switch (name)
            {
                case "script":
                    script = value;
                    break;
                case "do":
                    commands.Add(value);
                    break;
                case "shot":
                    shot = value;
                    break;
                case "out":
                    output = value;
                    break;
                case "timeout":
                    if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out timeout) || timeout <= 0)
                    {
                        throw new ArgumentException($"--timeout {value}: a number of seconds is expected");
                    }

                    break;
            }
        }

        var steps = new List<string>();
        if (script is not null)
        {
            if (!File.Exists(script))
            {
                throw new ArgumentException($"--script {script}: the file does not exist");
            }

            steps.AddRange(File.ReadAllLines(script));
        }

        steps.AddRange(commands.SelectMany(c => c.Split('\n')));
        if (shot is not null)
        {
            steps.Add("wait 400");
            steps.Add("shot \"" + shot + "\"");
        }

        steps.RemoveAll(s => s.Trim().Length == 0 || s.TrimStart().StartsWith('#'));
        if (steps.Count == 0)
        {
            return null;
        }

        // $OUT in a script: the folder given with --out (screenshots), else the current directory.
        string folder = output is not null ? Path.GetFullPath(output) : Directory.GetCurrentDirectory();
        for (int i = 0; i < steps.Count; i++)
        {
            steps[i] = steps[i].Replace("$OUT", folder, StringComparison.Ordinal);
        }

        if (!stay)
        {
            steps.Add("exit");
        }

        return steps;
    }
}
