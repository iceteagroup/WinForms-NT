// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows.Forms.Platform.Headless;
using WinFormsNT.Mcp;

namespace System.Windows.Forms.Mcp;

/// <summary>
///  The script language of winforms-nt (docs/RUNNER.md, Scripts) on the shared engine: one command per line, run on
///  the UI thread one after the other, waiting for the UI between them; a command that opens a modal dialog does not
///  block the script (the next commands address the dialog). Used by <c>winforms-nt run --script/--do/--shot</c>
///  (<see cref="StartUnattended"/>) and by the MCP tool <c>run</c>.
/// </summary>
internal static class McpScript
{
    private const string Prefix = "winforms-nt: ";

    /// <summary>The outcome of one step: a message to show (a picture saved, a printed value), or why it failed.</summary>
    internal readonly record struct StepResult(bool Ok, string? Message, JsonObject? Data = null);

    /// <summary>Splits a line at white space; "double quotes" keep words together.</summary>
    internal static List<string> Split(string line)
    {
        var parts = new List<string>();
        int i = 0;
        while (i < line.Length)
        {
            if (char.IsWhiteSpace(line[i]))
            {
                i++;
                continue;
            }

            if (line[i] == '"')
            {
                int end = line.IndexOf('"', i + 1);
                if (end < 0)
                {
                    end = line.Length;
                }

                parts.Add(line[(i + 1)..end]);
                i = end + 1;
            }
            else
            {
                int end = i;
                while (end < line.Length && !char.IsWhiteSpace(line[end]))
                {
                    end++;
                }

                parts.Add(line[i..end]);
                i = end;
            }
        }

        return parts;
    }

    /// <summary>The steps of a script: without empty lines and comments.</summary>
    internal static List<string> Steps(IEnumerable<string> lines)
        => [.. lines.Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#'))];

    /// <summary>Runs one script command.</summary>
    internal static async Task<StepResult> ExecuteAsync(string line)
    {
        List<string> args = Split(line);
        string command = args[0].ToLowerInvariant();
        string Arg(int index) => index < args.Count ? args[index] : throw new McpToolException($"'{command}' needs {index} arguments");
        string Rest(int index) => index < args.Count ? string.Join(" ", args.Skip(index)) : throw new McpToolException($"'{command}' needs {index} arguments");

        switch (command)
        {
            case "wait":
                await Task.Delay(int.Parse(Arg(1), CultureInfo.InvariantCulture)).ConfigureAwait(false);
                return new StepResult(true, null);

            case "wait-for":
            {
                if (args.Count < 4)
                {
                    throw new McpToolException("'wait-for' needs a target, a property and a value");
                }

                string expected = Rest(3);
                var watch = Stopwatch.StartNew();
                while (true)
                {
                    string actual = await McpUi.RunAsync(() =>
                    {
                        try
                        {
                            return McpEngine.Text(McpEngine.GetProperty(McpEngine.Find(args[1]), args[2]));
                        }
                        catch (McpToolException ex)
                        {
                            // The target may not exist yet (a form that is still to open).
                            return "(" + ex.Message + ")";
                        }
                    }).ConfigureAwait(false);
                    if (string.Equals(actual, expected, StringComparison.Ordinal))
                    {
                        return new StepResult(true, null);
                    }

                    if (watch.Elapsed > TimeSpan.FromSeconds(15))
                    {
                        throw new McpToolException($"{args[1]}.{args[2]} is '{McpEngine.Shorten(actual, 120)}' after 15 s, expected '{expected}'");
                    }

                    await Task.Delay(100).ConfigureAwait(false);
                }
            }

            case "shot":
            {
                string path = Path.GetFullPath(Rest(1));
                return new StepResult(true, await McpUi.RunAsync(() => Shot(path)).ConfigureAwait(false));
            }

            case "click":
                await Action(() => McpTools.Click(McpEngine.Find(Rest(1)), doubleClick: false)).ConfigureAwait(false);
                return new StepResult(true, null);

            case "doubleclick":
                await Action(() => McpTools.Click(McpEngine.Find(Rest(1)), doubleClick: true)).ConfigureAwait(false);
                return new StepResult(true, null);

            case "click-at":
                // A click at a point of the target (logical units), negative coordinates from its right or bottom edge.
                await Action(() => NTAutomationInput.Click(NTAutomationInput.At(McpEngine.Find(Arg(1)),
                    int.Parse(Arg(2), CultureInfo.InvariantCulture), int.Parse(Arg(3), CultureInfo.InvariantCulture)))).ConfigureAwait(false);
                return new StepResult(true, null);

            case "menu":
                await Action(() => McpEngine.Menu(Rest(1))).ConfigureAwait(false);
                return new StepResult(true, null);

            case "type":
                await Action(() => NTAutomationInput.Type(NTAutomationInput.ActiveWindow(), Rest(1))).ConfigureAwait(false);
                return new StepResult(true, null);

            case "key":
                await Action(() => NTAutomationInput.Press(NTAutomationInput.ActiveWindow(), NTAutomationInput.ParseKeys(Arg(1)))).ConfigureAwait(false);
                return new StepResult(true, null);

            case "set":
                await Action(() => McpEngine.SetProperty(McpEngine.Find(Arg(1)), "Text", JsonValue.Create(Rest(2)))).ConfigureAwait(false);
                return new StepResult(true, null);

            case "select":
                await Action(() => McpEngine.Select(McpEngine.Find(Arg(1)), Rest(2))).ConfigureAwait(false);
                return new StepResult(true, null);

            case "close":
                await Action(() => (args.Count > 1
                    ? McpEngine.FindForm(Rest(1)) ?? throw new McpToolException($"no form '{Rest(1)}'; open: {McpEngine.Titles()}")
                    : McpEngine.Forms().FirstOrDefault() ?? throw new McpToolException("no form is open")).Close()).ConfigureAwait(false);
                return new StepResult(true, null);

            case "expect-title":
                return await Check(() => McpEngine.Forms().Any(f => f.Text.Contains(Rest(1), StringComparison.Ordinal))
                    ? null : $"no form has '{Rest(1)}' in its title; open: {McpEngine.Titles()}").ConfigureAwait(false);

            case "expect-form":
                return await Check(() => McpEngine.FindForm(Rest(1)) is not null ? null : $"no form '{Rest(1)}'; open: {McpEngine.Titles()}").ConfigureAwait(false);

            case "expect-no-form":
                return await Check(() => McpEngine.FindForm(Rest(1)) is null ? null : $"the form '{Rest(1)}' is open").ConfigureAwait(false);

            case "expect-text":
                return await Check(() =>
                {
                    string actual = McpEngine.Text(McpEngine.GetProperty(McpEngine.Find(Arg(1)), "Text"));
                    return actual.Contains(Rest(2), StringComparison.Ordinal) ? null : $"the text of {Arg(1)} is '{McpEngine.Shorten(actual, 120)}', expected to contain '{Rest(2)}'";
                }).ConfigureAwait(false);

            case "expect":
                return await Check(() =>
                {
                    string actual = McpEngine.Text(McpEngine.GetProperty(McpEngine.Find(Arg(1)), Arg(2)));
                    return string.Equals(actual, Rest(3), StringComparison.Ordinal) ? null : $"{Arg(1)}.{Arg(2)} is '{McpEngine.Shorten(actual, 120)}', expected '{Rest(3)}'";
                }).ConfigureAwait(false);

            case "print":
            {
                string value = await McpUi.RunAsync(() => McpEngine.Text(McpEngine.GetProperty(McpEngine.Find(Arg(1)), Arg(2)))).ConfigureAwait(false);
                return new StepResult(true, $"{Arg(1)}.{Arg(2)} = {value}", new JsonObject { ["print"] = true });
            }

            case "exit":
                await McpUi.RunAsync(() =>
                {
                    foreach (Form form in McpEngine.Forms())
                    {
                        form.Dispose();
                    }

                    Application.Exit();
                    return 0;
                }).ConfigureAwait(false);
                return new StepResult(true, null, new JsonObject { ["exit"] = true });

            default:
                throw new McpToolException("unknown command");
        }

        static async Task Action(Action action)
            => await McpUi.RunActionAsync(() =>
            {
                try
                {
                    action();
                }
                catch (McpToolException)
                {
                    throw;
                }
                catch (NTAutomationException ex)
                {
                    throw new McpToolException(ex.Message);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    Exception cause = ex is System.Reflection.TargetInvocationException { InnerException: { } inner } ? inner : ex;
                    McpDiagnostics.Record(cause, "script");
                    throw new McpToolException($"{cause.GetType().Name}: {cause.Message}\n{cause.StackTrace}");
                }

                return [];
            }).ConfigureAwait(false);

        static async Task<StepResult> Check(Func<string?> check)
        {
            string? failure = await McpUi.RunAsync(check).ConfigureAwait(false);
            return failure is null ? new StepResult(true, null) : throw new McpToolException(failure);
        }
    }

    /// <summary>
    ///  The picture of the shot command: headless, the windows' surfaces; on a display, the screen as the backend reads
    ///  it back (X11, Win32, Wayland), else the surfaces.
    /// </summary>
    private static string Shot(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        NTWindowManager.LayoutAndPaintAll();
        if (NTPlatform.Current is not HeadlessPlatform && McpEngine.CaptureScreen() is { } screen)
        {
            using (screen)
            {
                screen.Save(path, ImageFormat.Png);
                return $"screenshot: {path} ({screen.Width}x{screen.Height}, {NTPlatform.Current.Name})";
            }
        }

        using Bitmap picture = McpEngine.CaptureSurfaces(out int windows);
        picture.Save(path, ImageFormat.Png);
        return $"screenshot: {path} ({picture.Width}x{picture.Height}, {windows} windows)";
    }

    /// <summary>Waits until the UI has taken the last step in: a short pause, then idle (or a few seconds).</summary>
    internal static async Task SettleAsync()
    {
        await Task.Delay(120).ConfigureAwait(false);
        await McpUi.WaitIdleAsync(TimeSpan.FromSeconds(3), TimeSpan.FromMilliseconds(50)).ConfigureAwait(false);
    }

    // ---------------------------------------------------------------------------------------------------------
    // The MCP tool "run"
    // ---------------------------------------------------------------------------------------------------------

    internal static async Task<JsonObject> RunToolAsync(JsonObject args)
    {
        bool stopOnError = McpTools.Bool(args, "stop_on_error") ?? false;
        var results = new JsonArray();
        int failed = 0;
        if (McpTools.Str(args, "script") is { Length: > 0 } script)
        {
            List<string> steps = Steps(script.Split('\n'));
            for (int i = 0; i < steps.Count; i++)
            {
                var result = new JsonObject { ["step"] = i + 1, ["line"] = steps[i] };
                try
                {
                    StepResult step = await ExecuteAsync(steps[i]).ConfigureAwait(false);
                    result["ok"] = true;
                    if (step.Message is not null)
                    {
                        result["message"] = step.Message;
                        if (step.Data?["print"] is not null)
                        {
                            result["print"] = true;
                        }
                    }

                    if (step.Data?["exit"] is not null)
                    {
                        results.Add(result);
                        break;
                    }
                }
                catch (Exception ex) when (ex is McpToolException or NTAutomationException or FormatException)
                {
                    failed++;
                    result["ok"] = false;
                    result["error"] = ex.Message;
                }

                results.Add(result);
                if (failed > 0 && stopOnError)
                {
                    break;
                }

                await SettleAsync().ConfigureAwait(false);
            }

            return new JsonObject { ["results"] = results, ["failed"] = failed, ["steps"] = steps.Count };
        }

        if (args["steps"] is not JsonArray list)
        {
            throw new McpToolException("run needs steps or a script");
        }

        for (int i = 0; i < list.Count; i++)
        {
            JsonObject step = list[i] as JsonObject ?? throw new McpToolException($"step {i + 1} is not {{tool, args}}");
            string tool = McpTools.Str(step, "tool") ?? throw new McpToolException($"step {i + 1} has no tool");
            var result = new JsonObject { ["step"] = i + 1, ["tool"] = tool };
            try
            {
                if (McpCatalog.Find(tool) is { Name: "run" })
                {
                    throw new McpToolException("run cannot run itself");
                }

                result["result"] = await McpTools.CallAsync(tool, step["args"] as JsonObject ?? []).ConfigureAwait(false);
                result["ok"] = true;
            }
            catch (McpToolException ex)
            {
                failed++;
                result["ok"] = false;
                result["error"] = ex.Message;
            }

            results.Add(result);
            if (failed > 0 && stopOnError)
            {
                break;
            }

            await SettleAsync().ConfigureAwait(false);
        }

        return new JsonObject { ["results"] = results, ["failed"] = failed, ["steps"] = list.Count };
    }

    // ---------------------------------------------------------------------------------------------------------
    // winforms-nt run --script / --do / --shot, in the application's process
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Runs <paramref name="steps"/> once the application shows its first form (300 ms later), each when the UI has
    ///  taken the previous one in; reports each failure and a summary on the standard error; exit code 3 when a step
    ///  failed, 5 after <paramref name="timeoutSeconds"/> (winforms-nt's codes, docs/RUNNER.md).
    /// </summary>
    internal static void StartUnattended(List<string> steps, int timeoutSeconds)
    {
        var state = new Unattended(steps);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => state.Report();
        var watchdog = new System.Threading.Timer(_ =>
        {
            int at = state.Next;
            Console.Error.WriteLine(Prefix + $"script: timeout after {timeoutSeconds} s at step {at} of {steps.Count}"
                + (at > 0 && at <= steps.Count ? $" ({steps[at - 1].Trim()})" : " (no form was shown)"));
            // The exit code is 5: the steps that were not reached are not reported as failed on top of it.
            state.TimedOut = true;
            Environment.Exit(5);
        }, null, TimeSpan.FromSeconds(timeoutSeconds), Timeout.InfiniteTimeSpan);
        state.Watchdog = watchdog;
        _ = Task.Run(state.RunAsync);
    }

    private sealed class Unattended(List<string> steps)
    {
        private int _failures;
        private bool _reported;
        private volatile int _next;

        public System.Threading.Timer? Watchdog { get; set; }

        public bool TimedOut { get; set; }

        public int Next => _next;

        public async Task RunAsync()
        {
            // The application has not created anything yet: wait for its first visible form.
            while (true)
            {
                if (McpUi.HasUIThread)
                {
                    try
                    {
                        if (await McpUi.RunAsync(() => McpEngine.FirstVisibleForm() is not null, TimeSpan.FromSeconds(1)).ConfigureAwait(false))
                        {
                            break;
                        }
                    }
                    catch (McpToolException)
                    {
                        // Busy starting up.
                    }
                }

                await Task.Delay(100).ConfigureAwait(false);
            }

            await Task.Delay(300).ConfigureAwait(false);
            await McpUi.WaitIdleAsync(TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(50)).ConfigureAwait(false);
            while (_next < steps.Count)
            {
                int index = _next++;
                string line = steps[index].Trim();
                try
                {
                    StepResult result = await ExecuteAsync(line).ConfigureAwait(false);
                    if (result.Message is not null)
                    {
                        if (result.Data?["print"] is not null)
                        {
                            Console.WriteLine(result.Message);
                        }
                        else
                        {
                            Console.Error.WriteLine(Prefix + result.Message);
                        }
                    }

                    if (result.Data?["exit"] is not null)
                    {
                        Watchdog?.Dispose();
                        Report();
                        return;
                    }
                }
                catch (Exception ex) when (ex is McpToolException or NTAutomationException or FormatException or OverflowException)
                {
                    _failures++;
                    Fail();
                    Console.Error.WriteLine(Prefix + $"script: FAILED at step {index + 1} ({line}): {ex.Message}");
                }

                await SettleAsync().ConfigureAwait(false);
            }

            Watchdog?.Dispose();
        }

        /// <summary>The launcher's exit code is 3 whatever the application returns.</summary>
        private static void Fail()
        {
            // An unhandled exception of the application (exit code 7) is the cause of whatever the script missed after it.
            if (AppContext.GetData("winforms-nt.unhandled-exception") is not null)
            {
                return;
            }

            Environment.ExitCode = 3;
            AppContext.SetData("winforms-nt.script-failed", "true");
        }

        public void Report()
        {
            if (_reported)
            {
                return;
            }

            _reported = true;
            if (TimedOut)
            {
                Console.Error.WriteLine(Prefix + $"script: gave up after {Math.Max(0, _next - 1)} of {steps.Count} steps");
                return;
            }

            // The last step is the "exit" added to every script: not reaching it is fine when the script closed the application.
            int pending = steps.Count - _next - (steps.Count > 0 && steps[^1] == "exit" && _next < steps.Count ? 1 : 0);
            if (pending > 0)
            {
                _failures++;
                Fail();
                Console.Error.WriteLine(Prefix + $"script: FAILED: the application ended before step {_next + 1} ({steps[_next].Trim()})");
            }

            Console.Error.WriteLine(Prefix + (_failures == 0 ? $"script: {_next} steps passed" : $"script: {_failures} FAILED of {_next} steps run ({steps.Count} in the script)"));
        }
    }
}
