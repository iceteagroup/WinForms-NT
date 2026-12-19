// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace System.Windows.Forms.Platform.X11;

/// <summary>
///  The user's settings on X11: the XSETTINGS manager's settings (GNOME, Xfce, MATE, KDE's xsettingsd publish them:
///  double-click time and distance, drag threshold, caret blink, theme name, DPI, window scaling factor) and the
///  resource database's <c>Xft.dpi</c>. Values a desktop does not publish keep the Windows defaults. Derived from the
///  X11 backend of WPF-NT; the parsers are pure (tested in X11BackendTests).
/// </summary>
internal sealed class X11Settings
{
    private IReadOnlyDictionary<string, object> _settings = new Dictionary<string, object>();
    private double _resourceDpi;

    /// <summary>The XSETTINGS values (int, string or a color tuple).</summary>
    internal IReadOnlyDictionary<string, object> Values => _settings;

    /// <summary>The <c>Xft.dpi</c> of the resource database (0 when absent).</summary>
    internal double ResourceDpi => _resourceDpi;

    /// <summary>
    ///  The user-interface scale (device pixels per logical unit): XSETTINGS <c>Gdk/WindowScalingFactor</c> (times the
    ///  text scale of <c>Gdk/UnscaledDPI</c>) when GNOME publishes it, else XSETTINGS <c>Xft/DPI</c>, else
    ///  <c>Xft.dpi</c>, divided by 96 (1 when none is set).
    /// </summary>
    internal float Scale => ScaleFrom(Int("Gdk/WindowScalingFactor"), Int("Gdk/UnscaledDPI"), Int("Xft/DPI"), _resourceDpi);

    /// <summary>The scale of the published values (pure).</summary>
    internal static float ScaleFrom(int? windowScalingFactor, int? unscaledDpi, int? xftDpi, double resourceDpi)
    {
        if (windowScalingFactor is int factor and > 1)
        {
            // GNOME: an integer window scale, and the text scale as the unscaled DPI (1024ths of a DPI).
            double text = unscaledDpi is int unscaled and > 0 ? ScaleFromDpi(unscaled / 1024.0) : 1.0;
            return (float)(factor * text);
        }

        double dpi = xftDpi is int xft and > 0 ? xft / 1024.0 : resourceDpi;
        return (float)ScaleFromDpi(dpi);
    }

    /// <summary>The scale of a DPI: steps of 1/4 as desktops offer them; 1 for unset or implausible values.</summary>
    internal static double ScaleFromDpi(double dpi) =>
        dpi is < 48 or > 960 or double.NaN ? 1.0 : Math.Max(1.0, Math.Round(dpi / 96.0 * 4, MidpointRounding.AwayFromZero) / 4);

    /// <summary>Replaces the settings; returns whether anything changed.</summary>
    internal bool Update(IReadOnlyDictionary<string, object> settings, double resourceDpi)
    {
        bool changed = resourceDpi != _resourceDpi || !Same(settings, _settings);
        _settings = settings;
        _resourceDpi = resourceDpi;
        return changed;
    }

    /// <summary>
    ///  Whether the desktop turned animations off: <c>Gtk/EnableAnimations</c> 0 (GNOME's
    ///  org.gnome.desktop.interface enable-animations, published by gsd-xsettings; Xfce and others publish it too).
    /// </summary>
    internal bool AnimationsDisabled => Int("Gtk/EnableAnimations") is 0;

    /// <summary>Whether the desktop asks for a dark theme: the color scheme of the desktop portal, else XSETTINGS.</summary>
    internal bool PrefersDarkTheme(bool? portalDark) =>
        portalDark ?? (Int("Gtk/ApplicationPreferDarkTheme") is 1 || (String("Net/ThemeName") is { } theme && IsDarkThemeName(theme)));

    /// <summary>The metrics of WinForms-NT (SystemInformation) from the settings.</summary>
    internal PlatformMetrics ToMetrics(bool? portalDark)
    {
        PlatformMetrics defaults = new();
        int doubleClickDistance = Int("Net/DoubleClickDistance") is int distance and > 0 ? distance : defaults.DoubleClickSize.Width;
        int drag = Int("Net/DndDragThreshold") is int threshold and > 0 ? threshold : defaults.DragSize.Width;
        int blink = defaults.CaretBlinkTime;
        if (Int("Net/CursorBlinkTime") is int period and > 0)
        {
            // XSETTINGS has the whole period, Windows the time of one phase.
            blink = Math.Max(100, period / 2);
        }

        return new PlatformMetrics
        {
            DoubleClickTime = Int("Net/DoubleClickTime") is int ms and > 0 ? ms : defaults.DoubleClickTime,
            DoubleClickSize = new System.Drawing.Size(doubleClickDistance, doubleClickDistance),
            DragSize = new System.Drawing.Size(drag, drag),
            CaretBlinkTime = blink,
            PrefersDarkMode = PrefersDarkTheme(portalDark),
            HighContrast = String("Net/ThemeName") is { } theme && theme.Contains("HighContrast", StringComparison.OrdinalIgnoreCase),
        };
    }

    /// <summary>Whether a GTK theme name is a dark variant ("Adwaita-dark", "Yaru-dark", "Breeze Dark", ...).</summary>
    internal static bool IsDarkThemeName(string theme) =>
        theme.EndsWith("-dark", StringComparison.OrdinalIgnoreCase) || theme.EndsWith(" Dark", StringComparison.OrdinalIgnoreCase)
        || theme.EndsWith("_dark", StringComparison.OrdinalIgnoreCase) || theme.Contains("-dark-", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Parses the XSETTINGS property (<c>_XSETTINGS_SETTINGS</c>): byte order, serial, then each setting's type,
    /// name and integer, string or color value. Returns an empty dictionary for malformed data.
    /// </summary>
    internal static Dictionary<string, object> ParseXSettings(ReadOnlySpan<byte> data)
    {
        var result = new Dictionary<string, object>(StringComparer.Ordinal);
        if (data.Length < 12)
        {
            return result;
        }

        bool big = data[0] == 1;
        uint count = Read32(data, 8, big);
        int offset = 12;
        for (uint i = 0; i < count; i++)
        {
            if (offset + 4 > data.Length)
            {
                break;
            }

            byte type = data[offset];
            int nameLength = Read16(data, offset + 2, big);
            offset += 4;
            if (offset + nameLength > data.Length)
            {
                break;
            }

            string name = Encoding.UTF8.GetString(data.Slice(offset, nameLength));
            offset += Pad4(nameLength) + 4; // name, last-change serial
            switch (type)
            {
                case 0:
                    if (offset + 4 > data.Length)
                    {
                        return result;
                    }

                    result[name] = (int)Read32(data, offset, big);
                    offset += 4;
                    break;

                case 1:
                {
                    if (offset + 4 > data.Length)
                    {
                        return result;
                    }

                    int length = (int)Read32(data, offset, big);
                    offset += 4;
                    if (length < 0 || offset + length > data.Length)
                    {
                        return result;
                    }

                    result[name] = Encoding.UTF8.GetString(data.Slice(offset, length));
                    offset += Pad4(length);
                    break;
                }

                case 2:
                    if (offset + 8 > data.Length)
                    {
                        return result;
                    }

                    // Red, blue, green, alpha (16 bits each).
                    result[name] = ((byte)(Read16(data, offset, big) >> 8), (byte)(Read16(data, offset + 4, big) >> 8), (byte)(Read16(data, offset + 2, big) >> 8));
                    offset += 8;
                    break;

                default:
                    return result;
            }
        }

        return result;
    }

    /// <summary>Reads <c>Xft.dpi</c> from the resource database string (<c>RESOURCE_MANAGER</c>); 0 when absent.</summary>
    internal static double ParseResourceDpi(string? resources)
    {
        if (string.IsNullOrEmpty(resources))
        {
            return 0;
        }

        foreach (string raw in resources.Split('\n'))
        {
            string line = raw.Trim();
            int colon = line.IndexOf(':');
            if (colon <= 0)
            {
                continue;
            }

            string key = line[..colon].Trim();
            if (key is "Xft.dpi" or "*dpi" or "Xft*dpi" && double.TryParse(line[(colon + 1)..].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double dpi))
            {
                return dpi;
            }
        }

        return 0;
    }

    private int? Int(string name) => _settings.TryGetValue(name, out object? value) && value is int i ? i : null;

    private string? String(string name) => _settings.TryGetValue(name, out object? value) && value is string s && s.Length > 0 ? s : null;

    private static bool Same(IReadOnlyDictionary<string, object> a, IReadOnlyDictionary<string, object> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        foreach (KeyValuePair<string, object> pair in a)
        {
            if (!b.TryGetValue(pair.Key, out object? other) || !Equals(pair.Value, other))
            {
                return false;
            }
        }

        return true;
    }

    private static int Pad4(int length) => (length + 3) & ~3;

    private static uint Read32(ReadOnlySpan<byte> data, int offset, bool big) =>
        big ? BinaryPrimitives.ReadUInt32BigEndian(data[offset..]) : BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);

    private static int Read16(ReadOnlySpan<byte> data, int offset, bool big) =>
        big ? BinaryPrimitives.ReadUInt16BigEndian(data[offset..]) : BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);
}
