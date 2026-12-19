// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Windows.Forms.Platform.Headless;

namespace FluentMarkup;

internal static class Program
{
    /// <summary>
    ///  <c>FluentMarkup [theme]</c>: the form, in a built-in theme. <c>FluentMarkup -shot picture.png [theme]</c> with
    ///  <c>WINFORMS_NT_PLATFORM=headless</c>: a picture of the form.
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        string? shot = args.Length >= 2 && args[0] == "-shot" ? args[1] : null;
        string? theme = shot is null ? args.FirstOrDefault() : args.ElementAtOrDefault(2);
        if (theme is not null)
            Application.SetTheme(theme);

        if (shot is null)
        {
            Application.Run(new MainForm());
            return 0;
        }

        if (Application.Platform is not HeadlessPlatform headless)
        {
            Console.Error.WriteLine("-shot needs WINFORMS_NT_PLATFORM=headless.");
            return 2;
        }

        using MainForm form = new();
        form.Show();
        Stopwatch watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 800)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }

        if (headless.Windows.FirstOrDefault(w => w.Visible)?.Surface is not { } surface)
            return 3;
        surface.Save(Path.GetFullPath(shot), System.Drawing.Imaging.ImageFormat.Png);
        Console.WriteLine(shot);
        return 0;
    }
}
