// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Runtime.CompilerServices;

namespace System.Windows.Forms;

/// <summary>
///  The colors WinForms-NT paints with. Windows Forms gets system colors from the operating system; on other
///  platforms <see cref="SystemColors"/> returns a fixed table that does not match current Windows. Controls keep
///  using <see cref="SystemColors"/> values (so property values and comparisons behave as in Windows Forms), and
///  the colors are resolved here when painting.
///  <para>
///   Everything comes from the current theme (<see cref="Current"/>, a <see cref="NTThemeDefinition"/>): the
///   built-in "windows11-light" theme, or "windows11-dark" when
///   <see cref="Application.SetColorMode(SystemColorMode)"/> enables dark mode ("android-light"/"android-dark" on
///   Android and "ios-light"/"ios-dark" on iOS: <see cref="DefaultFamily"/>). Both are JSON documents embedded in
///   the assembly (<c>NT/Theming/Themes</c>); <see cref="Load(Stream)"/> reads other themes in the same format and
///   <see cref="SetTheme(NTThemeDefinition)"/> installs them.
///  </para>
/// </summary>
internal static class NTTheme
{
    internal const string LightThemeName = "windows11-light";
    internal const string DarkThemeName = "windows11-dark";
    internal const string ClassicThemeName = "classic";

    /// <summary>The names of the built-in themes.</summary>
    internal static readonly string[] BuiltInThemeNames =
        [LightThemeName, DarkThemeName, ClassicThemeName, "react-light", "react-dark", "bootstrap-light", "bootstrap-dark", "macos-light", "macos-dark", "gnome-light", "gnome-dark", "android-light", "android-dark", "ios-light", "ios-dark", "neumorphic-light", "neumorphic-dark"];

    private static readonly Dictionary<string, NTThemeDefinition> s_builtIn = new(StringComparer.OrdinalIgnoreCase);
    private static NTThemeDefinition? s_light;
    private static NTThemeDefinition? s_dark;
    private static NTThemeDefinition? s_selected;
    private static string s_defaultFamily = "windows11";

    // Themes of parts of the user interface (Application.SetTheme(Control, ...)): a control and what it contains,
    // its popups (menus, drop-down lists, tooltips) and the windows shown for it. The theme of the control being
    // painted (or measured) is the scoped theme of the thread while it is (see Enter).
    private static readonly ConditionalWeakTable<Control, NTThemeDefinition> s_controlThemes = [];
    private static int s_controlThemeCount;
    [ThreadStatic]
    private static NTThemeDefinition? t_scoped;
    [ThreadStatic]
    private static bool t_inScope;

    /// <summary>Whether the theme in use is dark.</summary>
    internal static bool IsDark => Current.IsDark;

    /// <summary>
    ///  The theme in use: the theme selected with <see cref="Select(NTThemeDefinition?)"/>, or else the light or the
    ///  dark theme, depending on the application color mode.
    /// </summary>
    internal static NTThemeDefinition Current => t_inScope && t_scoped is { } scoped ? scoped : ApplicationTheme;

    /// <summary>The theme of the application: <see cref="Current"/> outside the parts that have their own theme.</summary>
    internal static NTThemeDefinition ApplicationTheme => s_selected ?? (Application.IsDarkModeEnabled ? DarkTheme : LightTheme);

    // -------------------------------------------------------------------------------------------------------------
    // Themes of controls
    // -------------------------------------------------------------------------------------------------------------

    /// <summary>Whether any control has its own theme (nothing to look up otherwise).</summary>
    internal static bool HasControlThemes => s_controlThemeCount > 0;

    /// <summary>The theme set on <paramref name="control"/> itself, if any.</summary>
    internal static NTThemeDefinition? GetControlTheme(Control control)
        => s_controlThemeCount > 0 && s_controlThemes.TryGetValue(control, out NTThemeDefinition? theme) ? theme : null;

    /// <summary>
    ///  Draws <paramref name="control"/>, what it contains, its popups and the windows shown for it with
    ///  <paramref name="theme"/>, or again with the application theme (<see langword="null"/>). Lays them out and
    ///  repaints them.
    /// </summary>
    internal static void SetControlTheme(Control control, NTThemeDefinition? theme)
    {
        NTThemeDefinition? old = GetControlTheme(control);
        if (ReferenceEquals(old, theme))
        {
            return;
        }

        if (theme is null)
        {
            s_controlThemes.Remove(control);
            s_controlThemeCount--;
            control.Disposed -= OnThemedControlDisposed;
        }
        else
        {
            if (old is null)
            {
                s_controlThemeCount++;
                control.Disposed += OnThemedControlDisposed;
            }

            s_controlThemes.AddOrUpdate(control, theme);
        }

        NTThemeBrushes.Clear();
        if (!control.IsDisposed)
        {
            // Metrics (borders, the caption of embedded forms) may differ: lay out and repaint the part.
            using (Enter(control))
            {
                control.NTOnThemeChanged();
            }

            control.Invalidate(invalidateChildren: true);
            if (control.NTTopLevel is { } window)
            {
                window.InvalidateAll();
            }

            foreach (NTTopLevelWindow other in NTWindowManager.Windows.ToArray())
            {
                // Popups and windows that follow the control's theme.
                if (other.Root != control && !other.Root.IsDisposed && IsThemedBy(other.Root, control))
                {
                    using (Enter(other.Root))
                    {
                        other.Root.NTOnThemeChanged();
                    }

                    other.InvalidateAll();
                }
            }
        }
    }

    private static void OnThemedControlDisposed(object? sender, EventArgs e)
    {
        if (sender is Control control && s_controlThemes.Remove(control))
        {
            s_controlThemeCount--;
            control.Disposed -= OnThemedControlDisposed;
        }
    }

    /// <summary>
    ///  The theme of <paramref name="control"/>: the theme set on it or on the nearest control it belongs to (its
    ///  parents; for a popup, the control it was opened for; for a window, the control it was shown for, then its
    ///  owner), or <see langword="null"/> for the application theme.
    /// </summary>
    internal static NTThemeDefinition? ThemeOf(Control? control)
    {
        if (s_controlThemeCount == 0)
        {
            return null;
        }

        for (int depth = 0; control is not null && depth < 256; depth++)
        {
            if (s_controlThemes.TryGetValue(control, out NTThemeDefinition? theme))
            {
                return theme;
            }

            control = Next(control);
        }

        return null;
    }

    private static Control? Next(Control control)
        => control.ParentInternal ?? control.NTThemeSource ?? control.NTPopupOwner ?? (control as Form)?.OwnerInternal;

    private static bool IsThemedBy(Control control, Control themed)
    {
        for (int depth = 0; control is not null && depth < 256; depth++)
        {
            if (control == themed)
            {
                return true;
            }

            control = Next(control)!;
        }

        return false;
    }

    /// <summary>
    ///  Uses the theme of <paramref name="control"/> (<see cref="ThemeOf"/>) as <see cref="Current"/> until the scope
    ///  is disposed: painting, measuring and laying out a control call it with the control.
    /// </summary>
    internal static Scope Enter(Control? control)
        => s_controlThemeCount == 0 && !t_inScope ? default : new Scope(ThemeOf(control));

    /// <summary>Uses <paramref name="theme"/> (<see langword="null"/>: the application theme) as <see cref="Current"/> until the scope is disposed.</summary>
    internal static Scope Enter(NTThemeDefinition? theme) => new(theme);

    /// <summary>A scope of <see cref="Enter(Control?)"/>: restores the theme in use when disposed.</summary>
    internal readonly struct Scope : IDisposable
    {
        private readonly NTThemeDefinition? _previous;
        private readonly bool _previousInScope;
        private readonly bool _previousDark;
        private readonly bool _active;

        internal Scope(NTThemeDefinition? theme)
        {
            _previous = t_scoped;
            _previousInScope = t_inScope;
#pragma warning disable SYSLIB5002
            _previousDark = SystemColors.UseAlternativeColorSet;
            _active = true;
            t_scoped = theme;
            t_inScope = true;

            // SystemColors returns the dark palette to the code painting a dark theme (and the light one to a light theme).
            bool dark = (theme ?? ApplicationTheme).IsDark;
            if (dark != _previousDark)
            {
                SystemColors.UseAlternativeColorSet = dark;
            }
#pragma warning restore SYSLIB5002
        }

        public void Dispose()
        {
            if (!_active)
            {
                return;
            }

            t_scoped = _previous;
            t_inScope = _previousInScope;
#pragma warning disable SYSLIB5002
            if (SystemColors.UseAlternativeColorSet != _previousDark)
            {
                SystemColors.UseAlternativeColorSet = _previousDark;
            }
#pragma warning restore SYSLIB5002
        }
    }

    /// <summary>The theme selected explicitly (<see cref="Application.SetTheme(string?)"/>), if any.</summary>
    internal static NTThemeDefinition? Selected => s_selected;

    /// <summary>Raised after the theme in use changed.</summary>
    internal static event EventHandler? ThemeChanged;

    /// <summary>The theme used in light mode.</summary>
    internal static NTThemeDefinition LightTheme => s_light ??= GetBuiltInTheme(s_defaultFamily + "-light") ?? GetBuiltInTheme(LightThemeName)!;

    /// <summary>The theme used in dark mode.</summary>
    internal static NTThemeDefinition DarkTheme => s_dark ??= GetBuiltInTheme(s_defaultFamily + "-dark") ?? GetBuiltInTheme(DarkThemeName)!;

    /// <summary>
    ///  The built-in theme family used when no theme is selected: "windows11" (windows11-light and windows11-dark), or
    ///  the native look of the platform: "android" on Android, "ios" on iOS, "macos" with the AppKit backend (see
    ///  <see cref="OnPlatformSet"/>).
    /// </summary>
    internal static string DefaultFamily => s_defaultFamily;

    /// <summary>Whether <paramref name="family"/> names a pair of built-in themes ("android": android-light and android-dark).</summary>
    internal static bool IsFamily(string family)
        => Array.Exists(BuiltInThemeNames, n => n.Equals(family + "-light", StringComparison.OrdinalIgnoreCase))
            && Array.Exists(BuiltInThemeNames, n => n.Equals(family + "-dark", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    ///  Uses a family of built-in themes (<see cref="IsFamily(string)"/>) as the light and the dark theme, so that the
    ///  theme follows the color mode, and drops the theme selected explicitly. Repaints all windows.
    /// </summary>
    internal static void SelectFamily(string family)
    {
        s_light = GetBuiltInTheme(family + "-light");
        s_dark = GetBuiltInTheme(family + "-dark");
        s_selected = null;
        OnThemeChanged();
    }

    /// <summary>
    ///  Goes back to the default themes: the family of the platform (<see cref="DefaultFamily"/>), light or dark
    ///  according to the color mode. Repaints all windows when the theme in use changes.
    /// </summary>
    internal static void SelectDefault()
    {
        NTThemeDefinition before = Current;
        s_light = null;
        s_dark = null;
        s_selected = null;
        if (!ReferenceEquals(before, Current))
        {
            OnThemeChanged();
        }
    }

    /// <summary>Changes the default family (<see cref="DefaultFamily"/>); a theme selected explicitly still wins.</summary>
    internal static void SetDefaultFamily(string family)
    {
        if (string.Equals(s_defaultFamily, family, StringComparison.OrdinalIgnoreCase) || !IsFamily(family))
        {
            return;
        }

        s_defaultFamily = family;
        s_light = null;
        s_dark = null;
        OnThemeChanged();
    }

    /// <summary>The platform was chosen: the native platforms of Android, iOS and macOS default to their native look.</summary>
    internal static void OnPlatformSet(string platformName)
    {
        switch (platformName)
        {
            case "Android":
                SetDefaultFamily("android");
                break;
            case "iOS":
                SetDefaultFamily("ios");
                break;
            case "AppKit":
                SetDefaultFamily("macos");
                break;
        }
    }

    /// <summary>Returns a built-in theme by name ("windows11-light", "windows11-dark"), or <see langword="null"/>.</summary>
    internal static NTThemeDefinition? GetBuiltInTheme(string name)
    {
        lock (s_builtIn)
        {
            if (s_builtIn.TryGetValue(name, out NTThemeDefinition? theme))
            {
                return theme;
            }
        }

        string resource = name.ToLowerInvariant() switch
        {
            "windows10.light" or "light" => LightThemeName,
            "windows10.dark" or "dark" => DarkThemeName,
            string other => other,
        };

        using Stream? stream = typeof(NTTheme).Assembly.GetManifestResourceStream($"System.Windows.Forms.Themes.{resource}.json");
        if (stream is null)
        {
            return null;
        }

        NTThemeDefinition loaded = NTThemeDefinition.Load(stream, GetBuiltInTheme);
        lock (s_builtIn)
        {
            s_builtIn[name] = loaded;
        }

        return loaded;
    }

    /// <summary>Reads a theme (JSON). It is not installed: see <see cref="SetTheme(NTThemeDefinition)"/>.</summary>
    internal static NTThemeDefinition Load(Stream stream) => NTThemeDefinition.Load(stream, GetBuiltInTheme);

    /// <summary>
    ///  Installs <paramref name="theme"/> as the light or the dark theme (according to <see cref="NTThemeDefinition.IsDark"/>)
    ///  and repaints all windows.
    /// </summary>
    internal static void SetTheme(NTThemeDefinition theme)
    {
        if (theme.IsDark)
        {
            s_dark = theme;
        }
        else
        {
            s_light = theme;
        }

        OnThemeChanged();
    }

    /// <summary>
    ///  Uses <paramref name="theme"/> regardless of the application color mode, or, with <see langword="null"/>, the
    ///  light or dark theme again. Repaints all windows.
    /// </summary>
    internal static void Select(NTThemeDefinition? theme)
    {
        if (ReferenceEquals(s_selected, theme))
        {
            return;
        }

        s_selected = theme;
        OnThemeChanged();
    }

    /// <summary>Restores the built-in themes and the automatic (color mode) selection.</summary>
    internal static void ResetThemes()
    {
        s_light = null;
        s_dark = null;
        s_selected = null;
        s_controlThemes.Clear();
        s_controlThemeCount = 0;
        OnThemeChanged();
    }

    /// <summary>
    ///  Layout metrics changed without a theme change (<see cref="Application.ScrollBarMode"/>): lays out and repaints
    ///  all windows like a theme change, without raising <see cref="ThemeChanged"/>.
    /// </summary>
    internal static void OnMetricsChanged()
    {
        foreach (NTTopLevelWindow window in NTWindowManager.Windows.ToArray())
        {
            if (!window.Root.IsDisposed)
            {
                using (Enter(window.Root))
                {
                    window.Root.NTOnThemeChanged();
                }
            }

            window.InvalidateAll();
        }
    }

    private static void OnThemeChanged()
    {
        UpdateSystemColors();
        NTThemeBrushes.Clear();

        // Metrics (scroll bar size...) may have changed too: lay out and repaint everything, like WM_THEMECHANGED.
        foreach (NTTopLevelWindow window in NTWindowManager.Windows.ToArray())
        {
            if (!window.Root.IsDisposed)
            {
                using (Enter(window.Root))
                {
                    window.Root.NTOnThemeChanged();
                }
            }

            window.InvalidateAll();
        }

        ThemeChanged?.Invoke(null, EventArgs.Empty);
    }

    private static void UpdateSystemColors()
    {
#pragma warning disable SYSLIB5002
        // Like Windows Forms: in dark mode, SystemColors returns the dark palette to application code too.
        SystemColors.UseAlternativeColorSet = ApplicationTheme.IsDark;
#pragma warning restore SYSLIB5002
    }

    /// <summary>Resolves a system color to the color to paint with; other colors are returned unchanged.</summary>
    internal static Color Resolve(Color color)
    {
        if (!color.IsSystemColor)
        {
            return color;
        }

        KnownColor known = color.ToKnownColor();
        Color resolved = Current.GetColor(known.ToString());
        return resolved.IsEmpty ? Color.FromArgb(color.ToArgb()) : resolved;
    }

    /// <summary>Resolves a known system color.</summary>
    internal static Color Get(KnownColor color) => Resolve(Color.FromKnownColor(color));

    /// <summary>A named color of the current theme palette (e.g. "Accent", "ScrollBar.Thumb").</summary>
    internal static Color Get(string name) => Current.GetColor(name, Color.Magenta);

    /// <summary>A named metric of the current theme.</summary>
    internal static int GetMetric(string name, int fallback) => Current.GetMetric(name, fallback);

    internal static void OnColorModeChanged()
    {
        UpdateSystemColors();
        NTThemeBrushes.Clear();
    }

    // -------------------------------------------------------------------------------------------------------------
    // Colors of the Windows 10/11 control visuals (not system colors), from the theme palette.
    // -------------------------------------------------------------------------------------------------------------

    internal static Color ScrollBarTrack => Get("ScrollBar.Track");

    internal static Color ScrollBarThumb => Get("ScrollBar.Thumb");

    internal static Color ScrollBarThumbHot => Get("ScrollBar.ThumbHot");

    internal static Color ScrollBarThumbPressed => Get("ScrollBar.ThumbPressed");

    internal static Color ScrollBarArrow => Get("ScrollBar.Arrow");

    internal static Color ScrollBarArrowDisabled => Get("ScrollBar.ArrowDisabled");

    internal static Color ScrollBarArrowHotBack => Get("ScrollBar.ArrowHotBack");

    internal static Color ScrollBarArrowPressedBack => Get("ScrollBar.ArrowPressedBack");

    internal static Color ScrollBarArrowPressed => Get("ScrollBar.ArrowPressed");

    /// <summary>The 1 pixel border of text boxes, list boxes... (Fixed3D/FixedSingle borders under visual styles).</summary>
    internal static Color ControlBorder => Get("Edit.Border");

    internal static Color ControlBorderHot => Get("Edit.BorderHot");

    internal static Color ControlBorderFocused => Get("Edit.BorderFocused");

    internal static Color ControlBorderDisabled => Get("Edit.BorderDisabled");

    internal static Color Accent => Get("Accent");
}

/// <summary>Cached brushes and pens of resolved theme colors.</summary>
internal static class NTThemeBrushes
{
    private static readonly Dictionary<int, SolidBrush> s_brushes = [];
    private static readonly Dictionary<(int, float), Pen> s_pens = [];

    internal static SolidBrush Brush(Color color)
    {
        int argb = NTTheme.Resolve(color).ToArgb();
        lock (s_brushes)
        {
            if (!s_brushes.TryGetValue(argb, out SolidBrush? brush))
            {
                brush = new SolidBrush(Color.FromArgb(argb));
                s_brushes[argb] = brush;
            }

            return brush;
        }
    }

    internal static Pen Pen(Color color, float width = 1)
    {
        int argb = NTTheme.Resolve(color).ToArgb();
        lock (s_pens)
        {
            if (!s_pens.TryGetValue((argb, width), out Pen? pen))
            {
                pen = new Pen(Color.FromArgb(argb), width);
                s_pens[(argb, width)] = pen;
            }

            return pen;
        }
    }

    internal static void Clear()
    {
        lock (s_brushes)
        {
            s_brushes.Clear();
        }

        lock (s_pens)
        {
            s_pens.Clear();
        }
    }
}
