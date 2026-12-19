// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.Platform.iOS;
using Foundation;

namespace WinFormsNT.Samples.iOS;

/// <summary>
///  The self-driving mode of the iOS samples (CI): launched with <c>--smoke</c> (or <c>WINFORMS_NT_SMOKE=1</c>, passed by
///  <c>SIMCTL_CHILD_WINFORMS_NT_SMOKE=1 xcrun simctl launch</c>), the sample shows a few pages and states, saves screenshots
///  rendered by the platform in <c>Documents/smoke/NN-name.png</c>, logs <c>SMOKE PASSED</c> or <c>SMOKE FAILED</c> (console
///  and <c>Documents/smoke/smoke.log</c>) and exits.
/// </summary>
/// <remarks>
///  System sheets and the keyboard are not part of the platform rendering: when <c>WINFORMS_NT_SMOKE_SYSTEM_SHOTS=1</c>, each
///  step also writes <c>Documents/smoke/requests/NN-name</c> and waits (up to 20 s) for <c>NN-name.done</c>, which the CI
///  script creates after taking <c>xcrun simctl io booted screenshot</c>.
/// </remarks>
internal static class Smoke
{
    private static readonly List<string> s_failures = [];
    private static int s_index;
    private static string? s_directory;

    /// <summary>Whether the sample runs in smoke mode.</summary>
    internal static bool Enabled
        => NSProcessInfo.ProcessInfo.Arguments.Contains("--smoke") || Environment.GetEnvironmentVariable("WINFORMS_NT_SMOKE") == "1";

    private static bool SystemShots => Environment.GetEnvironmentVariable("WINFORMS_NT_SMOKE_SYSTEM_SHOTS") == "1";

    /// <summary>Documents/smoke in the app container.</summary>
    internal static string Directory
    {
        get
        {
            if (s_directory is null)
            {
                string documents = NSSearchPath.GetDirectories(NSSearchPathDirectory.DocumentDirectory, NSSearchPathDomain.User)[0];
                s_directory = Path.Combine(documents, "smoke");
                System.IO.Directory.CreateDirectory(Path.Combine(s_directory, "requests"));
            }

            return s_directory;
        }
    }

    internal static IOSPlatform Platform => WinFormsApplicationDelegate.Platform!;

    /// <summary>Runs <paramref name="script"/>, then reports and exits. A step that throws fails the run.</summary>
    internal static async void Run(string name, Func<Task> script)
    {
        Log($"{name}: smoke run on {Platform.Name}, screen {Platform.ScreenSize}, scale {Platform.Scale}, safe area {Platform.SafeAreaInsets}, working area {Screen.PrimaryScreen!.WorkingArea}");

        // The startup time is known once the first frame was drawn (the run can start before it).
        for (int i = 0; i < 100 && IOSPlatform.FirstFrameUtc is null; i++)
        {
            await Task.Delay(50);
        }

        string total = IOSPlatform.TimeToFirstFrame is { } t ? $"{t.TotalMilliseconds:F0} ms" : "unknown";
        Log($"STARTUP {name}: first frame {total} after the process started, {IOSPlatform.ManagedTimeToFirstFrame?.TotalMilliseconds:F0} ms after the application delegate was created; code: {IOSPlatform.CodeExecution}; first frame at {IOSPlatform.FirstFrameUtc:O}");
        File.WriteAllText(Path.Combine(Directory, "startup.txt"), $"{(IOSPlatform.FirstFrameUtc is { } utc ? new DateTimeOffset(utc).ToUnixTimeMilliseconds() : 0)} {IOSPlatform.TimeToFirstFrame?.TotalMilliseconds ?? -1:F0}ms {IOSPlatform.CodeExecution}{Environment.NewLine}");
        try
        {
            await Delay(800);
            if (Environment.GetEnvironmentVariable("WINFORMS_NT_SMOKE_STARTUP_ONLY") != "1")
            {
                await script();
            }
        }
        catch (Exception ex)
        {
            Fail($"{ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
        }

        Finish();
    }

    /// <summary>Waits <paramref name="milliseconds"/> while the message loop runs (a WinForms timer).</summary>
    internal static Task Delay(int milliseconds)
    {
        TaskCompletionSource completion = new();
        System.Windows.Forms.Timer timer = new() { Interval = Math.Max(1, milliseconds) };
        timer.Tick += (s, e) =>
        {
            timer.Dispose();
            completion.TrySetResult();
        };
        timer.Start();
        return completion.Task;
    }

    /// <summary>Waits until <paramref name="condition"/> holds (checked every 100 ms), at most <paramref name="milliseconds"/>.</summary>
    internal static async Task<bool> WaitFor(Func<bool> condition, int milliseconds = 5000)
    {
        for (int waited = 0; waited < milliseconds; waited += 100)
        {
            if (condition())
            {
                return true;
            }

            await Delay(100);
        }

        return condition();
    }

    /// <summary>
    ///  Saves a screenshot rendered by the platform (<see cref="IOSPlatform.CaptureScreen"/>) as <c>NN-name.png</c> and
    ///  checks that it is not blank; then asks for a simulator screenshot (with the keyboard and system sheets).
    /// </summary>
    internal static async Task Shot(string name, bool system = true)
    {
        await Delay(500);
        string file = $"{++s_index:00}-{name}";
        byte[] png = Platform.CaptureScreen();
        File.WriteAllBytes(Path.Combine(Directory, file + ".png"), png);
        int colors = CountColors(png);
        Log($"shot {file}.png: {png.Length} bytes, {colors} colors");
        Check(colors > 8, $"{file}: the screenshot is blank ({colors} colors)");
        if (system)
        {
            await SystemShot(file);
        }
    }

    /// <summary>Asks the CI script for a simulator screenshot (<c>xcrun simctl io booted screenshot</c>) and waits for it.</summary>
    internal static async Task SystemShot(string file)
    {
        if (!SystemShots)
        {
            return;
        }

        string request = Path.Combine(Directory, "requests", file);
        File.WriteAllText(request, file);
        bool done = await WaitFor(() => File.Exists(request + ".done"), 20000);
        Log(done ? $"system shot {file}" : $"system shot {file}: no answer");
    }

    /// <summary>
    ///  Asks the CI script to run a simulator command (<c>openurl URL</c>, <c>location LAT,LON</c>, <c>appearance dark</c>)
    ///  and waits for it. Returns <see langword="false"/> when no script answers (not in CI).
    /// </summary>
    internal static async Task<bool> SimulatorCommand(string name, string command)
    {
        if (!SystemShots)
        {
            return false;
        }

        string request = Path.Combine(Directory, "requests", $"{++s_index:00}-{name}");
        File.WriteAllText(request, $"cmd:{command}\n");
        bool done = await WaitFor(() => File.Exists(request + ".done"), 20000);
        Log(done ? $"simulator: {command}" : $"simulator: {command}: no answer");
        return done;
    }

    /// <summary>Runs <paramref name="action"/> after <paramref name="milliseconds"/> (also while a modal dialog runs its loop).</summary>
    internal static void After(int milliseconds, Func<Task> action)
    {
        _ = Run();

        async Task Run()
        {
            await Delay(milliseconds);
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                Fail($"{ex.GetType().Name}: {ex.Message}");
            }
        }
    }

    /// <summary>
    ///  Waits for a system sheet or picker, takes a simulator screenshot of it and dismisses it (as a cancellation).
    /// </summary>
    internal static async Task ShootAndDismissSheet(string name)
    {
        bool presented = await WaitFor(() => Platform.IsPresenting, 5000);
        Check(presented, $"{name}: the system sheet was not presented");
        await Delay(1200);
        if (presented)
        {
            await SystemShot($"{++s_index:00}-{name}");
        }

        Platform.DismissPresented();
        await WaitFor(() => !Platform.IsPresenting, 3000);
        await Delay(300);
    }

    private static int CountColors(byte[] png)
    {
        try
        {
            using MemoryStream stream = new(png);
            using Bitmap bitmap = new(stream);
            HashSet<int> colors = [];
            for (int y = 0; y < bitmap.Height; y += Math.Max(1, bitmap.Height / 60))
            {
                for (int x = 0; x < bitmap.Width; x += Math.Max(1, bitmap.Width / 40))
                {
                    colors.Add(bitmap.GetPixel(x, y).ToArgb());
                }
            }

            return colors.Count;
        }
        catch (Exception ex)
        {
            Log($"cannot read the screenshot: {ex.Message}");
            return 0;
        }
    }

    /// <summary>Records a failure unless <paramref name="condition"/> holds.</summary>
    internal static void Check(bool condition, string failure)
    {
        if (!condition)
        {
            Fail(failure);
        }
    }

    internal static void Fail(string failure)
    {
        s_failures.Add(failure);
        Log($"FAILURE: {failure}");
    }

    internal static void Log(string text)
    {
        string line = $"{DateTime.Now:HH:mm:ss.fff} {text}";
        Console.WriteLine($"SMOKE: {line}");
        try
        {
            File.AppendAllText(Path.Combine(Directory, "smoke.log"), line + Environment.NewLine);
        }
        catch (IOException)
        {
        }
    }

    /// <summary>The control of type <typeparamref name="T"/> whose text is <paramref name="text"/>, under <paramref name="root"/>.</summary>
    internal static T Find<T>(Control root, string text) where T : Control
        => All(root).OfType<T>().FirstOrDefault(c => c.Text == text) ?? throw new InvalidOperationException($"No {typeof(T).Name} \"{text}\"");

    internal static IEnumerable<Control> All(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (Control descendant in All(child))
            {
                yield return descendant;
            }
        }
    }

    /// <summary>The center of <paramref name="control"/> in screen coordinates.</summary>
    internal static Point Center(Control control)
        => control.PointToScreen(new Point(control.Width / 2, control.Height / 2));

    /// <summary>Taps <paramref name="control"/> through the touch pipeline.</summary>
    internal static async Task Tap(Control control, int hold = 60)
    {
        Platform.SimulateTap(Center(control), hold);
        await Delay(hold + 300);
    }

    private static void Finish()
    {
        bool passed = s_failures.Count == 0;
        string result = passed ? "SMOKE PASSED" : $"SMOKE FAILED: {string.Join("; ", s_failures)}";
        Log(result);
        File.WriteAllText(Path.Combine(Directory, "result.txt"), result + Environment.NewLine);
        Console.Out.Flush();

        // Opens a link of another app last (WINFORMS_NT_SMOKE_OPEN_URL: the cold start deep link check of the gallery,
        // tools/ios/coldlink.sh). iOS 26 asks "… wants to open …" first, and the completion runs only once it is answered:
        // the CI script is asked to press Open now (not after this run, which would wait for the answer forever), and the
        // run ends after 30 s whatever happens.
        if (Environment.GetEnvironmentVariable("WINFORMS_NT_SMOKE_OPEN_URL") is { Length: > 0 } url)
        {
            Log($"opening {url}");
            UIKit.UIApplication.SharedApplication.OpenUrl(new NSUrl(url), new UIKit.UIApplicationOpenUrlOptions(), opened =>
            {
                Log($"opened {url}: {opened}");
                Environment.Exit(passed ? 0 : 1);
            });
            if (SystemShots)
            {
                File.WriteAllText(Path.Combine(Directory, "requests", $"{++s_index:00}-open-link"), "cmd:tap Open\n");
            }

            Foundation.NSTimer.CreateScheduledTimer(30, _ =>
            {
                Log($"opening {url}: no answer after 30 s");
                Environment.Exit(passed ? 0 : 1);
            });
            return;
        }

        Environment.Exit(passed ? 0 : 1);
    }
}
