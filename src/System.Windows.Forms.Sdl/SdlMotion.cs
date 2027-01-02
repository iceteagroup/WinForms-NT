// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;
using SDL;
using static SDL.SDL3;

namespace System.Windows.Forms.Platform.Sdl;

/// <summary>
///  The animation support of the SDL3 backend: the refresh rate of the display (the pace of the frame clock) and the
///  reduce motion setting of the operating system, which SDL does not report: SPI_GETCLIENTAREAANIMATION on Windows,
///  NSWorkspace's accessibilityDisplayShouldReduceMotion on macOS, the desktop portal on Linux (GNOME's
///  enable-animations, KDE's AnimationDurationFactor; <see cref="Linux.LinuxMotionSettings"/>).
/// </summary>
internal static unsafe partial class SdlMotion
{
    private const uint SPI_GETCLIENTAREAANIMATION = 0x1042;

    /// <summary>The refresh rate of the current mode of the primary display (SDL_GetCurrentDisplayMode), 0 when unknown.</summary>
    internal static double PrimaryRefreshRate()
    {
        try
        {
            SDL_DisplayID primary = SDL_GetPrimaryDisplay();
            if (primary == 0)
            {
                return 0;
            }

            SDL_DisplayMode* mode = SDL_GetCurrentDisplayMode(primary);
            return RefreshRateOf(mode is null ? 0 : mode->refresh_rate, mode is null ? 0 : mode->refresh_rate_numerator, mode is null ? 0 : mode->refresh_rate_denominator);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return 0;
        }
    }

    /// <summary>
    ///  The refresh rate of a display mode: the exact fraction when SDL gives it (59.94 Hz is 60000/1001), else the
    ///  rounded rate; 0 when unknown.
    /// </summary>
    internal static double RefreshRateOf(float rate, int numerator, int denominator)
        => numerator > 0 && denominator > 0 ? (double)numerator / denominator : rate > 0 ? rate : 0;

    /// <summary>Windows: whether "Animation effects" is off (SPI_GETCLIENTAREAANIMATION).</summary>
    internal static bool WindowsReducedMotion()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        int enabled = 1;
        return SystemParametersInfoW(SPI_GETCLIENTAREAANIMATION, 0, &enabled, 0) != 0 && IsReducedClientAreaAnimation(enabled);
    }

    /// <summary>The value of SPI_GETCLIENTAREAANIMATION (a BOOL) means reduced motion when it is 0.</summary>
    internal static bool IsReducedClientAreaAnimation(int clientAreaAnimation) => clientAreaAnimation == 0;

    /// <summary>macOS: NSWorkspace.sharedWorkspace.accessibilityDisplayShouldReduceMotion.</summary>
    internal static bool MacReducedMotion() => MacDisplayOption("accessibilityDisplayShouldReduceMotion"u8);

    /// <summary>macOS: NSWorkspace.sharedWorkspace.accessibilityDisplayShouldReduceTransparency.</summary>
    internal static bool MacReducedTransparency() => MacDisplayOption("accessibilityDisplayShouldReduceTransparency"u8);

    private static bool MacDisplayOption(ReadOnlySpan<byte> selector)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return false;
        }

        try
        {
            nint workspaceClass = objc_getClass("NSWorkspace"u8);
            if (workspaceClass == 0)
            {
                return false;
            }

            nint workspace = objc_msgSend_id(workspaceClass, sel_registerName("sharedWorkspace"u8));
            return workspace != 0 && objc_msgSend_bool(workspace, sel_registerName(selector)) != 0;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }

    [LibraryImport("user32.dll")]
    private static partial int SystemParametersInfoW(uint action, uint param, void* value, uint winIni);

    private const string ObjC = "/usr/lib/libobjc.A.dylib";

    [LibraryImport(ObjC)]
    private static partial nint objc_getClass(ReadOnlySpan<byte> name);

    [LibraryImport(ObjC)]
    private static partial nint sel_registerName(ReadOnlySpan<byte> name);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint objc_msgSend_id(nint receiver, nint selector);

    // BOOL is a signed char on x86-64 and a bool on arm64: one byte either way.
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial byte objc_msgSend_bool(nint receiver, nint selector);
}
