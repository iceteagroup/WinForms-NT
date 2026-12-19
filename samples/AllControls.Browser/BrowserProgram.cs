// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Windows.Forms.Platform.Browser;
using AllControls;

namespace AllControlsBrowser;

/// <summary>
///  AllControls in the page: the main form is the page (page mode, docs/WASM.md). ?tab=n opens a tab, ?smoke runs the dynamic actions
///  of every tab (AllControls.Program.RunSmoke) and prints the result, ?tour shows every tab in turn and prints a
///  WFNT-TAB marker for each (tools/browser/scenarios/allcontrols.js takes a screenshot of each).
/// </summary>
internal static class BrowserProgram
{
    private static async Task Main(string[] args)
    {
        long start = Stopwatch.GetTimestamp();
        // No system fonts in a page: DejaVu Sans for symbols and other scripts (Selawik and Liberation Sans are built in).
        await BrowserApplication.LoadFontsAsync("fonts/DejaVuSans.ttf", "fonts/DejaVuSans-Bold.ttf");
        Console.WriteLine($"WFNT-START blocking={BrowserPlatform.BlockingMode}");
        BrowserApplication.Run(() =>
        {
            if (Option(args, "--theme") is { } theme)
            {
                Application.SetTheme(theme);
            }

            bool smoke = args.Contains("--smoke");
            bool tour = args.Contains("--tour");
            DemoContext context = new() { DataScale = args.Contains("--small") ? 0.05 : 1, Live = !smoke && !tour };
            MainForm form = new(context);
            int tab = Option(args, "--tab") is { } t && int.TryParse(t, out int index) && index >= 0 && index < MainForm.Tabs.Length ? index : -1;
            form.Shown += (s, e) => form.BeginInvoke(() =>
            {
                if (tab >= 0)
                {
                    form.ShowTab(tab);
                }

                Console.WriteLine($"WFNT-READY {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F0} ms after Main");
                if (smoke)
                {
                    long t = Stopwatch.GetTimestamp();
                    Smoke result = AllControls.Program.RunSmoke(form, Console.WriteLine);
                    Console.WriteLine($"WFNT-SMOKE {result.Steps} steps, {result.Failures.Count} failure(s) in {Stopwatch.GetElapsedTime(t).TotalSeconds:F1} s");
                    foreach (string failure in result.Failures)
                    {
                        Console.WriteLine("WFNT-FAIL " + failure);
                    }

                    Console.WriteLine("WFNT-SMOKE-DONE");
                }
                else if (tour)
                {
                    Tour(form, Option(args, "--interval") is { } ms && int.TryParse(ms, out int interval) ? interval : 1500);
                }
            });
            Application.Run(form);
        });
    }

    private static void Tour(MainForm form, int interval)
    {
        int next = 0;
        System.Windows.Forms.Timer timer = new() { Interval = interval };
        void Step()
        {
            if (next >= MainForm.Tabs.Length)
            {
                timer.Stop();
                Console.WriteLine("WFNT-TOUR-DONE");
                return;
            }

            long t = Stopwatch.GetTimestamp();
            form.ShowTab(next);
            Application.DoEvents();
            Console.WriteLine($"WFNT-TAB {next} {MainForm.Tabs[next].Slug} {Stopwatch.GetElapsedTime(t).TotalMilliseconds:F0} ms");
            next++;
        }

        timer.Tick += (s, e) => Step();
        Step();
        timer.Start();
    }

    private static string? Option(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
