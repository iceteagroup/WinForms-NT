// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.Platform.Win32;

/// <summary>A display monitor in physical pixels (per-monitor DPI aware coordinates) with its scale (DPI / 96).</summary>
internal readonly record struct MonitorInfo(string Name, Rectangle Bounds, Rectangle WorkingArea, float Scale, bool Primary, nint Handle = 0);

/// <summary>
///  The monitors of a per-monitor DPI aware process, mapped to the logical units of WinForms-NT with the
///  <see cref="ScreenLayout"/> shared by the desktop backends (the same logical desktop as the SDL backend: each monitor
///  keeps its logical size, adjacent monitors stay adjacent). On Windows the factor of a monitor (pixels per logical
///  unit) is its scale, DPI / 96, which is also the device scale of the windows on it.
/// </summary>
internal sealed class Win32Screens
{
    public Win32Screens(IReadOnlyList<MonitorInfo> monitors)
    {
        Monitors = monitors.Count > 0
            ? monitors
            : [new MonitorInfo("DISPLAY1", new Rectangle(0, 0, 1920, 1080), new Rectangle(0, 0, 1920, 1040), 1f, true)];
        int primary = 0;
        for (int i = 0; i < Monitors.Count; i++)
        {
            if (Monitors[i].Primary)
            {
                primary = i;
                break;
            }
        }

        Layout = new ScreenLayout([.. Monitors.Select(m => new NativeScreen(m.Bounds, m.WorkingArea, m.Scale))], primary);
    }

    public IReadOnlyList<MonitorInfo> Monitors { get; }

    public ScreenLayout Layout { get; }

    /// <summary>The scale of a DPI value.</summary>
    public static float ScaleOf(uint dpi) => dpi == 0 ? 1f : dpi / 96f;

    /// <summary>A device size snapped to the grid of the logical sizes (the device size of its logical size).</summary>
    public static Size Snap(Size native, float scale) => DesktopScaling.ToNativeSize(DesktopScaling.ToLogicalSize(native, scale), scale);

    /// <summary>The screens in logical units, the primary first.</summary>
    public List<PlatformScreen> GetScreens()
    {
        List<PlatformScreen> screens = [];
        for (int i = 0; i < Monitors.Count; i++)
        {
            MonitorInfo monitor = Monitors[i];
            screens.Add(new PlatformScreen(monitor.Name, Layout.GetBounds(i), Layout.GetWorkingArea(i), monitor.Primary, 32, monitor.Scale));
        }

        screens.Sort((a, b) => b.Primary.CompareTo(a.Primary));
        return screens;
    }

    /// <summary>A physical screen point in logical units.</summary>
    public Point ToLogical(Point physical) => Layout.ToLogical(physical);

    /// <summary>A logical screen point in physical pixels.</summary>
    public Point ToPhysical(Point logical) => Layout.ToNative(logical);

    /// <summary>The scale of the monitor at a logical point.</summary>
    public float ScaleAt(Point logical) => Layout.FactorAt(logical);

    /// <summary>The physical rectangle of a logical screen rectangle (captures): its position, and its size at the scale there.</summary>
    public Rectangle ToPhysical(Rectangle logical)
        => new(ToPhysical(logical.Location), DesktopScaling.ToNativeSize(logical.Size, ScaleAt(logical.Location)));
}
