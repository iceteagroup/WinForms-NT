// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms;

/// <summary>
///  Holds the <see cref="IPlatform"/> used by the application: the one set with
///  <see cref="Application.SetPlatform(IPlatform)"/>, else the one <see cref="NTPlatformSelection"/> chooses (the
///  AppContext switch System.Windows.Forms.Platform or WINFORMS_NT_PLATFORM, then the backends of the system in order,
///  headless only without a display). Desktop applications reference every desktop backend, so that the same build is
///  native on Windows, macOS and Linux.
/// </summary>
internal static class NTPlatform
{
    private static IPlatform? s_current;
    private static readonly object s_lock = new();

    internal static IPlatform Current
    {
        get
        {
            if (s_current is { } current)
            {
                return current;
            }

            IPlatform created;
            lock (s_lock)
            {
                if (s_current is { } existing)
                {
                    return existing;
                }

                created = s_current = CreateDefault();
            }

            // The native platforms default to their native look (macos-* with AppKit).
            NTScreenCoordinates.Install(created);
            NTTheme.OnPlatformSet(created.Name);
            ApplyThemeVariable();
            McpHost.OnPlatformReady();
            return created;
        }
    }

    internal static bool IsInitialized => s_current is not null;

    internal static void Set(IPlatform platform)
    {
        ArgumentNullException.ThrowIfNull(platform);
        lock (s_lock)
        {
            if (s_current is not null && !ReferenceEquals(s_current, platform))
            {
                throw new InvalidOperationException(SR.NTPlatformAlreadySet);
            }

            s_current = platform;
        }

        // The native platforms default to their native look (android-*, ios-*, macos-*).
        NTScreenCoordinates.Install(platform);
        NTTheme.OnPlatformSet(platform.Name);
        ApplyThemeVariable();
        McpHost.OnPlatformReady();
    }

    /// <summary>
    ///  WINFORMS_NT_THEME: a theme (a family, one theme or a theme file, as <see cref="Application.SetTheme(string?)"/>)
    ///  for an application started by someone else (winforms-nt run --theme, the MCP tool apps_launch). Applied once the
    ///  platform has chosen its default look and before the application's first form, so that a theme the application
    ///  sets itself still wins. A name that is no theme is reported and ignored: the application must still start.
    /// </summary>
    private static void ApplyThemeVariable()
    {
        string? theme = Environment.GetEnvironmentVariable("WINFORMS_NT_THEME")?.Trim();
        if (string.IsNullOrEmpty(theme))
        {
            return;
        }

        try
        {
            Application.SetTheme(theme);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or FormatException or InvalidOperationException
            or System.Text.Json.JsonException)
        {
            Console.Error.WriteLine($"WinForms-NT: WINFORMS_NT_THEME={theme}: {ex.Message}");
        }
    }

    /// <summary>Replaces the platform. Only for tests: all windows must be closed.</summary>
    internal static void Reset(IPlatform? platform)
    {
        lock (s_lock)
        {
            s_current = platform;
        }

        NTScreenCoordinates.Install(platform);
    }

    /// <summary>The platform when the application set none (<see cref="NTPlatformSelection"/>).</summary>
    private static IPlatform CreateDefault() => new NTPlatformSelection { CreateHeadless = CreateHeadless }.Create();

    /// <summary>
    ///  The headless platform, with the screen size of WINFORMS_NT_HEADLESS_SCREEN (WIDTHxHEIGHT) and the window scale
    ///  of WINFORMS_NT_SCALE when they are set (winforms-nt run --scale, the MCP tool apps_launch).
    /// </summary>
    private static HeadlessPlatform CreateHeadless()
    {
        Size? size = null;
        string? screen = Environment.GetEnvironmentVariable("WINFORMS_NT_HEADLESS_SCREEN");
        if (screen?.Split('x', 'X') is [string w, string h]
            && int.TryParse(w, System.Globalization.CultureInfo.InvariantCulture, out int width)
            && int.TryParse(h, System.Globalization.CultureInfo.InvariantCulture, out int height)
            && width > 0 && height > 0)
        {
            size = new Size(width, height);
        }

        var headless = new HeadlessPlatform(size);
        if (float.TryParse(Environment.GetEnvironmentVariable(DesktopScaling.ScaleOverrideVariable), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float scale) && scale is >= 0.5f and <= 8f)
        {
            headless.WindowScale = scale;
        }

        return headless;
    }
}
