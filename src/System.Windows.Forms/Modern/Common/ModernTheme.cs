// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  Colors and metrics of the modern controls. Every color has a palette name (e.g. "ChipLabel.Success") that a
///  theme can define; when the current theme does not, the light or dark default given here is used. The defaults
///  come from the Wisej.NET theme mixins (<c>*.mixin.theme</c>) of each control.
/// </summary>
internal static class ModernTheme
{
    /// <summary>Whether the current theme is dark.</summary>
    internal static bool IsDark => NTTheme.IsDark;

    /// <summary>
    ///  The palette color <paramref name="name"/> of the current theme, or <paramref name="light"/> /
    ///  <paramref name="dark"/> (by the theme's dark flag) when the theme does not define it.
    /// </summary>
    internal static Color Get(string name, Color light, Color dark)
    {
        NTThemeDefinition theme = NTTheme.Current;
        return theme.HasColor(name) ? theme.GetColor(name, light) : theme.IsDark ? dark : light;
    }

    /// <summary>Same as <see cref="Get(string, Color, Color)"/> with "#RRGGBB" or "#AARRGGBB" defaults.</summary>
    internal static Color Get(string name, string light, string dark) => Get(name, Parse(light), Parse(dark));

    /// <summary>A theme palette color that always exists (system color names, "Accent", "Window.Caption.Text"...).</summary>
    internal static Color Palette(string name) => NTTheme.Get(name);

    /// <summary>The paint color of a system color (theme resolved).</summary>
    internal static Color System(KnownColor color) => NTTheme.Get(color);

    internal static Color Parse(string text)
    {
        string hex = text.TrimStart('#');
        uint value = Convert.ToUInt32(hex, 16);
        return hex.Length == 6 ? Color.FromArgb((int)(0xFF000000 | value)) : Color.FromArgb((int)value);
    }

    /// <summary>The theme's default UI font (Segoe UI, or Selawik where it is not installed).</summary>
    internal static Font DefaultFont => Control.DefaultFont;
}
