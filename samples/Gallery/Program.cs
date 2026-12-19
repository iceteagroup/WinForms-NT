// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace Gallery;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--dark"))
        {
            Application.SetColorMode(SystemColorMode.Dark);
        }

        // --theme <name or path>: a built-in theme (Application.BuiltInThemes), a family following the color mode
        // (windows11, macos, gnome, android, ios...) or a theme file.
        int theme = Array.IndexOf(args, "--theme");
        if (theme >= 0 && theme + 1 < args.Length)
        {
            Application.SetTheme(args[theme + 1]);
        }

        // --scale <s>: the device scale of the windows with WINFORMS_NT_PLATFORM=headless (--shot).
        Shots.Configure(args);

        MainForm form = new();
        if (args.Contains("--print-preview"))
        {
            // Opens the print preview when the form is shown (screenshots of the printing support).
            form.Shown += (s, e) => form.BeginInvoke(form.ShowPrintPreview);
        }

        // --shot <png> [--scale s] [--mdi [max]]: headless pictures of the windows (docs/images).
        int shot = Array.IndexOf(args, "--shot");
        int mdi = Array.IndexOf(args, "--mdi");
        if (shot >= 0 && shot + 1 < args.Length)
        {
            Shots.Run(form, args[shot + 1], mdi >= 0, mdi >= 0 && mdi + 1 < args.Length && args[mdi + 1] == "max");
            mdi = -1;
        }

        // --mdi [tabs]: opens the MDI demo when the form is shown (in the Tabs mode with "tabs").
        if (mdi >= 0)
        {
            bool tabs = mdi + 1 < args.Length && args[mdi + 1] == "tabs";
            form.Shown += (s, e) => form.BeginInvoke(() => form.ShowMdiDemo(tabs));
        }

        // --smoke <png>: show the form, open a menu, take a screenshot through the platform, close (CI).
        int smoke = Array.IndexOf(args, "--smoke");
        if (smoke >= 0 && smoke + 1 < args.Length)
        {
            Smoke.Run(form, args[smoke + 1]);
        }

        // --smoke-mdi <png>: the MDI demo, floating and maximized, without transparent holes (CI).
        int smokeMdi = Array.IndexOf(args, "--smoke-mdi");
        if (smokeMdi >= 0 && smokeMdi + 1 < args.Length)
        {
            Smoke.RunMdi(form, args[smokeMdi + 1]);
        }

        // --chrome [buttons|splash]: opens the custom title bar demo (WindowChrome) or one of its variants when the form is shown.
        int chrome = Array.IndexOf(args, "--chrome");
        if (chrome >= 0)
        {
            string variant = chrome + 1 < args.Length ? args[chrome + 1] : string.Empty;
            form.Shown += (s, e) => form.BeginInvoke(() => form.ShowCustomTitleBarDemo(variant));
        }

        // --animations: opens the animations demo when the form is shown.
        if (args.Contains("--animations"))
        {
            form.Shown += (s, e) => form.BeginInvoke(() => form.ShowAnimationsDemo());
        }

        // --media: opens the media demo when the form is shown.
        if (args.Contains("--media"))
        {
            form.Shown += (s, e) => form.BeginInvoke(() => form.ShowMediaDemo());
        }

        // --media-smoke <png>: the media demo plays the color bars clip; the picture must show the bars (CI).
        int smokeMedia = Array.IndexOf(args, "--media-smoke");
        if (smokeMedia >= 0 && smokeMedia + 1 < args.Length)
        {
            Smoke.RunMedia(form, args[smokeMedia + 1]);
        }

        // --media-features-smoke: captions, a stream, the system's media controls, picture in picture (CI).
        bool mediaFeatures = args.Contains("--media-features-smoke");
        if (mediaFeatures)
        {
            MediaFeaturesSmoke.Run(form);
        }

        Application.Run(form);
        return mediaFeatures ? MediaFeaturesSmoke.ExitCode : Smoke.ExitCode;
    }
}
