// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace ThemeBuilder;

internal static class Program
{
    /// <summary>
    ///  <c>ThemeBuilder [theme.json]</c>: the theme builder, with a theme file open. <c>ThemeBuilder --shots folder</c>
    ///  with <c>WINFORMS_NT_PLATFORM=headless</c>: pictures of the builder editing a few themes (<see cref="Shots"/>);
    ///  <c>ThemeBuilder --selftest</c>: the end to end checks of <see cref="SelfTest"/>.
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (args.Contains("--selftest"))
        {
            return SelfTest.Run();
        }

        int shots = Array.IndexOf(args, "--shots");
        if (shots >= 0 && shots + 1 < args.Length)
        {
            return Shots.Run(args[shots + 1]);
        }

        string? path = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
        Application.Run(new MainForm(path is not null && File.Exists(path) ? Path.GetFullPath(path) : null));
        return 0;
    }
}
