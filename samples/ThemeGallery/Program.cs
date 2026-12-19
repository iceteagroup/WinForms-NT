// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace ThemeGallery;

internal static class Program
{
    /// <summary>
    ///  <c>ThemeGallery [--theme name]</c>: the gallery, in a built-in theme (or a family following the color mode, or a
    ///  theme file). <c>ThemeGallery --shots folder [--theme name] [--scale s]</c> with
    ///  <c>WINFORMS_NT_PLATFORM=headless</c>: pictures of every built-in theme (or the one given), see <see cref="Shots"/>.
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string? theme = Value(args, "--theme");
        if (Value(args, "--shots") is { } folder)
        {
            float scale = float.TryParse(Value(args, "--scale"), System.Globalization.CultureInfo.InvariantCulture, out float s) ? s : 1f;
            return Shots.Run(folder, theme is null ? Application.BuiltInThemes : [theme], scale);
        }

        if (theme is not null)
        {
            Application.SetTheme(theme);
        }

        Application.Run(new ShowcaseForm());
        return 0;
    }

    private static string? Value(string[] args, string name)
    {
        int index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}
