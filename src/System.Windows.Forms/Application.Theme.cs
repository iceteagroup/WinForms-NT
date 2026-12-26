// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

// WinForms-NT extension: themes (see docs/THEMES.md). Not part of the Windows Forms API.
public sealed partial class Application
{
    /// <summary>
    ///  The names of the built-in themes: "windows11-light" (the default), "windows11-dark", "classic" (Windows 2000),
    ///  "react-light", "react-dark" (modern React component libraries), "bootstrap-light", "bootstrap-dark", "macos-light", "macos-dark", "gnome-light", "gnome-dark",
    ///  "android-light", "android-dark" (Material Design 3), "ios-light", "ios-dark" (iOS/UIKit) and
    ///  "neumorphic-light", "neumorphic-dark" (soft UI: raised and inset parts of one surface).
    /// </summary>
    public static IReadOnlyList<string> BuiltInThemes => NTTheme.BuiltInThemeNames;

    /// <summary>
    ///  The name of the theme in use. Unless a theme was set with <see cref="SetTheme(string?)"/>, this is
    ///  "windows11-light", or "windows11-dark" when <see cref="IsDarkModeEnabled"/> (on Android "android-light" or
    ///  "android-dark", on iOS "ios-light" or "ios-dark").
    /// </summary>
    public static string ThemeName => NTTheme.ApplicationTheme.Name;

    /// <summary>Occurs after the theme in use changed and all windows were invalidated.</summary>
    public static event EventHandler? ThemeChanged
    {
        add => NTTheme.ThemeChanged += value;
        remove => NTTheme.ThemeChanged -= value;
    }

    /// <summary>
    ///  Draws the user interface with a theme: the name of a built-in theme (<see cref="BuiltInThemes"/>; also
    ///  "light" and "dark"), the name of a family of built-in themes ("windows11", "react", "bootstrap", "macos",
    ///  "gnome", "android", "ios", "neumorphic": its light or dark theme, following the color mode) or the path of a theme file
    ///  (JSON, see docs/THEMES.md). <see langword="null"/>, an empty string or "system" goes back to the default: the
    ///  light or the dark theme of the platform (windows11; android on Android, ios on iOS, macos on macOS), according to the color mode.
    ///  All windows are laid out and repainted.
    /// </summary>
    /// <exception cref="FileNotFoundException">No built-in theme has that name, and there is no such file.</exception>
    /// <exception cref="InvalidDataException">The file is not a valid theme.</exception>
    public static void SetTheme(string? nameOrPath)
    {
        if (string.IsNullOrEmpty(nameOrPath) || nameOrPath.Equals("system", StringComparison.OrdinalIgnoreCase))
        {
            NTTheme.SelectDefault();
            return;
        }

        NTThemeDefinition? theme = NTTheme.GetBuiltInTheme(nameOrPath);
        if (theme is null && NTTheme.IsFamily(nameOrPath))
        {
            NTTheme.SelectFamily(nameOrPath);
            return;
        }

        if (theme is null)
        {
            if (!File.Exists(nameOrPath))
            {
                throw new FileNotFoundException($"'{nameOrPath}' is neither a built-in theme nor a theme file.", nameOrPath);
            }

            using FileStream stream = File.OpenRead(nameOrPath);
            theme = NTTheme.Load(stream);
        }

        NTTheme.Select(theme);
    }

    /// <summary>
    ///  Goes back to the default theme: the light or the dark theme of the platform (windows11; android on Android,
    ///  ios on iOS, macos on macOS), according to the color mode.
    /// </summary>
    public static void ResetTheme() => NTTheme.SelectDefault();

    /// <summary>
    ///  Draws a part of the user interface with its own theme: <paramref name="control"/> and the controls it contains,
    ///  its menus, drop-down lists and tooltips, and the windows and dialogs shown for it (with it, or a control inside,
    ///  as owner), whatever the application theme is. <paramref name="nameOrPath"/> is as for
    ///  <see cref="SetTheme(string?)"/> (a family is its light or dark theme, following the color mode);
    ///  <see langword="null"/> or an empty string makes the part follow the application theme again. A theme preview
    ///  (a theme editor drawing the theme being edited next to its own user interface) is the use case: layouts follow
    ///  the window chrome metrics of the part's theme; the sizes of scroll bars and check boxes are those of the
    ///  application theme (they are the same in every built-in theme).
    /// </summary>
    /// <exception cref="FileNotFoundException">No built-in theme has that name, and there is no such file.</exception>
    /// <exception cref="InvalidDataException">The file is not a valid theme.</exception>
    public static void SetTheme(Control control, string? nameOrPath)
    {
        ArgumentNullException.ThrowIfNull(control);
        if (string.IsNullOrEmpty(nameOrPath))
        {
            NTTheme.SetControlTheme(control, null);
            return;
        }

        NTThemeDefinition? theme = NTTheme.GetBuiltInTheme(nameOrPath)
            ?? (NTTheme.IsFamily(nameOrPath) ? NTTheme.GetBuiltInTheme($"{nameOrPath}-{(IsDarkModeEnabled ? "dark" : "light")}") : null);
        if (theme is null)
        {
            if (!File.Exists(nameOrPath))
            {
                throw new FileNotFoundException($"'{nameOrPath}' is neither a built-in theme nor a theme file.", nameOrPath);
            }

            using FileStream stream = File.OpenRead(nameOrPath);
            theme = NTTheme.Load(stream);
        }

        NTTheme.SetControlTheme(control, theme);
    }

    /// <summary>
    ///  Draws <paramref name="control"/> (and what belongs to it, see <see cref="SetTheme(Control, string?)"/>) with the
    ///  theme read from <paramref name="stream"/> (JSON, see docs/THEMES.md).
    /// </summary>
    /// <exception cref="InvalidDataException">The stream does not contain a valid theme.</exception>
    public static void SetTheme(Control control, Stream stream)
    {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(stream);
        NTTheme.SetControlTheme(control, NTTheme.Load(stream));
    }

    /// <summary>
    ///  The name of the theme set on <paramref name="control"/> with <see cref="SetTheme(Control, string?)"/>, or
    ///  <see langword="null"/> when it has none (it follows the application theme, or the theme of a control it belongs to).
    /// </summary>
    public static string? GetThemeName(Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        return NTTheme.GetControlTheme(control)?.Name;
    }

    /// <summary>Draws the user interface with the theme read from <paramref name="stream"/> (JSON, see docs/THEMES.md).</summary>
    /// <exception cref="InvalidDataException">The stream does not contain a valid theme.</exception>
    public static void SetTheme(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        NTTheme.Select(NTTheme.Load(stream));
    }
}
