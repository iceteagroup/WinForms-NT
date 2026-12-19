// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;
using System.Globalization;
using System.Windows.Forms.Platform.Headless;

namespace AllControls;

/// <summary>
///  AllControls [--theme name] [--dark] [--rtl] [--tab n] [--size WxH] [--small]
///  AllControls --shot &lt;dir&gt; [--scale s]   (WINFORMS_NT_PLATFORM=headless: one PNG per tab)
///  AllControls --smoke [--small]               (the dynamic actions of every tab; exit code 1 on failure)
/// </summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--dark"))
        {
            Application.SetColorMode(SystemColorMode.Dark);
        }

        string? theme = Option(args, "--theme");
        if (theme is not null)
        {
            Application.SetTheme(theme);
        }

        string? shot = Option(args, "--shot");
        bool smoke = args.Contains("--smoke");
        if (shot is not null)
        {
            // Pictures look the same on every machine: US English formats.
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        }

        if (Option(args, "--scale") is { } scale && Application.Platform is HeadlessPlatform headless
            && float.TryParse(scale, CultureInfo.InvariantCulture, out float value))
        {
            headless.WindowScale = value;
        }

        // Pictures and smoke runs use fixed data and no live timers; --small shrinks the data sets.
        DemoContext context = new() { DataScale = args.Contains("--small") ? 0.05 : 1, Live = shot is null && !smoke };
        MainForm form = new(context);
        if (args.Contains("--rtl"))
        {
            form.SetRightToLeft(true);
        }

        if (Option(args, "--size") is { } size && size.Split('x') is [{ } w, { } h] && int.TryParse(w, out int width) && int.TryParse(h, out int height))
        {
            form.ClientSize = new Size(width, height);
        }

        if (Option(args, "--tab") is { } tab && int.TryParse(tab, out int index) && index >= 0 && index < MainForm.Tabs.Length)
        {
            form.TabControl.SelectedIndex = index;
        }

        int exitCode = 0;
        if (shot is not null)
        {
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(20, 20);
            form.Shown += (s, e) => form.BeginInvoke(() =>
            {
                exitCode = Shots(form, shot);
                form.Close();
            });
        }
        else if (smoke)
        {
            form.Shown += (s, e) => form.BeginInvoke(() =>
            {
                Smoke result = RunSmoke(form, Console.WriteLine);
                Console.WriteLine($"Smoke: {result.Steps} steps, {result.Failures.Count} failure(s)");
                foreach (string failure in result.Failures)
                {
                    Console.WriteLine("  " + failure);
                }

                exitCode = result.Failures.Count == 0 ? 0 : 1;
                form.Close();
            });
        }

        Application.Run(form);
        return exitCode;
    }

    /// <summary>Visits every tab and runs the smoke actions of its page.</summary>
    public static Smoke RunSmoke(MainForm form, Action<string> log)
    {
        Smoke smoke = new() { Log = log };
        for (int i = 0; i < MainForm.Tabs.Length; i++)
        {
            smoke.BeginPage(MainForm.Tabs[i].Title);
            DemoPage? page = null;
            smoke.Step("create and show", () =>
            {
                page = form.ShowTab(i);
                Application.DoEvents();
                Smoke.Check(page.Visible && page.Width > 0 && page.Height > 0, "the page is visible and laid out");
            });
            if (page is not null)
            {
                page.RunSmoke(smoke);
                smoke.Step("paint", () =>
                {
                    page.Invalidate(true);
                    Application.DoEvents();
                    using Bitmap bitmap = new(Math.Max(1, page.Width), Math.Max(1, page.Height));
                    page.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                });
            }
        }

        smoke.BeginPage("Main window");
        smoke.Step("right to left on and off", () =>
        {
            form.SetRightToLeft(true);
            Application.DoEvents();
            Smoke.Equal(RightToLeft.Yes, form.RightToLeft, "RightToLeft");
            form.SetRightToLeft(false);
            Application.DoEvents();
        });
        smoke.Step("theme switch", () =>
        {
            string before = Application.ThemeName;
            form.NextTheme();
            Application.DoEvents();
            Smoke.Check(Application.ThemeName != before, "the theme changed");
            Application.SetTheme(before);
        });
        smoke.Step("resize small and large", () =>
        {
            Size size = form.Size;
            form.Size = form.MinimumSize;
            Application.DoEvents();
            form.Size = new Size(1600, 1000);
            Application.DoEvents();
            form.Size = size;
        });
        return smoke;
    }

    /// <summary>Saves a picture of every tab (headless platform only); returns the exit code.</summary>
    private static int Shots(MainForm form, string directory)
    {
        if (Application.Platform is not HeadlessPlatform headless)
        {
            Console.Error.WriteLine("--shot needs WINFORMS_NT_PLATFORM=headless.");
            return 3;
        }

        Directory.CreateDirectory(directory);
        for (int i = 0; i < MainForm.Tabs.Length; i++)
        {
            form.ShowTab(i);
            for (int pass = 0; pass < 4; pass++)
            {
                Application.DoEvents();
                Thread.Sleep(30);
            }

            HeadlessWindow? window = headless.Windows.FirstOrDefault(w => w.Visible && w.Surface is not null && w.Bounds.Size == form.Bounds.Size
                && w.Options.Kind is not (System.Windows.Forms.Platform.PlatformWindowKind.Popup or System.Windows.Forms.Platform.PlatformWindowKind.Tooltip));
            if (window?.Surface is not Bitmap surface)
            {
                Console.Error.WriteLine("Nothing was presented.");
                return 3;
            }

            string path = Path.GetFullPath(Path.Combine(directory, MainForm.Tabs[i].Slug + ".png"));
            surface.Save(path, ImageFormat.Png);
            Console.WriteLine($"Screenshot: {path} ({surface.Width}x{surface.Height})");
        }

        return 0;
    }

    private static string? Option(string[] args, string name)
    {
        int index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}
