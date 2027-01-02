// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using Microsoft.Win32;
using System.Windows.Forms.Platform.Win32.Interop;
using System.Runtime.InteropServices;
using static System.Windows.Forms.Platform.Win32.Interop.Win32Const;

namespace System.Windows.Forms.Platform.Win32;

/// <summary>The personalization settings of Windows: light/dark apps, accent color.</summary>
internal static unsafe class Win32Theme
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    /// <summary>
    ///  Whether the user chose the dark mode for applications (Settings &gt; Personalization &gt; Colors:
    ///  HKCU\...\Themes\Personalize, AppsUseLightTheme = 0). Changes are broadcast as WM_SETTINGCHANGE "ImmersiveColorSet".
    /// </summary>
    public static bool AppsUseDarkTheme()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
        }
        catch (Exception ex) when (ex is Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    /// <summary>Whether the transparency effects of Windows are off (Personalize, EnableTransparency = 0).</summary>
    public static bool ReducedTransparency()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return key?.GetValue("EnableTransparency") is int enabled && enabled == 0;
        }
        catch (Exception ex) when (ex is Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    /// <summary>The accent (colorization) color of the desktop, or <see langword="null"/>.</summary>
    public static Color? AccentColor()
    {
        uint color;
        int opaque;
        return Dwmapi.DwmGetColorizationColor(&color, &opaque) >= 0 ? Color.FromArgb(255, Color.FromArgb((int)color)) : null;
    }
}

/// <summary>
///  The colors of the Windows 11 title bars (<see cref="IPlatformSystemPalette"/>, theme colors <c>system:Caption</c>...),
///  read from the DWM settings: HKCU\Software\Microsoft\Windows\DWM <c>ColorPrevalence</c> ("Show accent color on
///  title bars and window borders"), <c>AccentColor</c> and <c>AccentColorInactive</c> (0xAABBGGRR; else
///  DwmGetColorizationColor); without accent title bars, the Mica material over the wallpaper (<see cref="NTMica"/>:
///  the average color of the wallpaper of SPI_GETDESKWALLPAPER, or the solid desktop color). Read on first use and
///  again after WM_SETTINGCHANGE (ImmersiveColorSet, SPI_SETDESKWALLPAPER) or WM_DWMCOLORIZATIONCOLORCHANGED.
/// </summary>
internal sealed unsafe class Win32SystemPalette
{
    private const string DwmKey = @"Software\Microsoft\Windows\DWM";

    private readonly Lock _lock = new();
    private bool _read;
    private bool _accentTitleBars;
    private Color? _accent;
    private Color? _accentInactive;
    private Color? _wallpaper;
    private bool _wallpaperRead;
    private int _wallpaperGeneration;

    /// <summary>Forgets what was read (the settings changed). <paramref name="wallpaper"/>: the wallpaper too.</summary>
    internal void Invalidate(bool wallpaper)
    {
        lock (_lock)
        {
            _read = false;
            if (wallpaper)
            {
                _wallpaperRead = false;
                _wallpaperGeneration++;
            }
        }
    }

    internal Color? Get(string name, bool dark)
    {
        lock (_lock)
        {
            if (!_read)
            {
                ReadDwmSettings();
                _read = true;
            }

            if (_accentTitleBars && _accent is { } accent)
            {
                return name switch
                {
                    NTSystemPalette.Caption => accent,
                    NTSystemPalette.CaptionText => NTMica.TextOn(accent),
                    NTSystemPalette.Border => accent,

                    // Windows 11 draws inactive title bars without the accent (AccentColorInactive when the user set one).
                    NTSystemPalette.CaptionInactive => _accentInactive ?? NTMica.Base(dark),
                    _ => null,
                };
            }

            switch (name)
            {
                case NTSystemPalette.Caption:
                    if (!_wallpaperRead)
                    {
                        // Decoding the wallpaper (a 4K JPEG) takes a while: in the background; until it is done the
                        // theme fallback (the Mica tint of the default wallpaper), then the windows repaint.
                        _wallpaperRead = true;
                        int generation = _wallpaperGeneration;
                        Task.Run(() =>
                        {
                            Color? color = ReadWallpaperColor();
                            lock (_lock)
                            {
                                if (generation != _wallpaperGeneration)
                                {
                                    return;
                                }

                                _wallpaper = color;
                            }

                            if (NTPlatform.IsInitialized)
                            {
                                NTDispatcher.Post(NTSystemPalette.OnChanged);
                            }
                        });
                    }

                    return _wallpaper is { } wallpaper ? NTMica.Caption(wallpaper, dark) : null;
                case NTSystemPalette.CaptionInactive:
                    return NTMica.Base(dark);
                default:
                    // The title, the glyphs and the border keep the theme colors.
                    return null;
            }
        }
    }

    private void ReadDwmSettings()
    {
        _accentTitleBars = false;
        _accent = null;
        _accentInactive = null;
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(DwmKey);
            _accentTitleBars = key?.GetValue("ColorPrevalence") is int prevalence && prevalence != 0;
            if (key?.GetValue("AccentColor") is int accent)
            {
                _accent = NTMica.FromAbgr(unchecked((uint)accent));
            }

            if (key?.GetValue("AccentColorInactive") is int inactive)
            {
                _accentInactive = NTMica.FromAbgr(unchecked((uint)inactive));
            }
        }
        catch (Exception ex) when (ex is Security.SecurityException or UnauthorizedAccessException or IOException)
        {
        }

        _accent ??= Win32Theme.AccentColor();
    }

    /// <summary>The average color of the desktop wallpaper, or the solid desktop color.</summary>
    private static Color? ReadWallpaperColor()
    {
        try
        {
            char* buffer = stackalloc char[1024];
            buffer[0] = '\0';
            string? path = User32.SystemParametersInfo(SPI_GETDESKWALLPAPER, 1024, buffer, 0) != 0 ? new string(buffer) : null;
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                using Bitmap image = new(path);
                return Average(image);
            }
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or OutOfMemoryException or NotSupportedException or ExternalException)
        {
            // An image SDM cannot decode: the solid desktop color.
        }

        uint color = User32.GetSysColor(COLOR_DESKTOP);
        return Color.FromArgb((int)(color & 0xFF), (int)((color >> 8) & 0xFF), (int)((color >> 16) & 0xFF));
    }

    /// <summary>The average color of a 32 × 32 grid of samples.</summary>
    internal static Color Average(Bitmap image)
    {
        const int Grid = 32;
        long r = 0, g = 0, b = 0;
        for (int j = 0; j < Grid; j++)
        {
            int y = (int)((j + 0.5) * image.Height / Grid);
            for (int i = 0; i < Grid; i++)
            {
                Color c = image.GetPixel((int)((i + 0.5) * image.Width / Grid), y);
                r += c.R;
                g += c.G;
                b += c.B;
            }
        }

        const int Count = Grid * Grid;
        return Color.FromArgb((int)(r / Count), (int)(g / Count), (int)(b / Count));
    }
}
