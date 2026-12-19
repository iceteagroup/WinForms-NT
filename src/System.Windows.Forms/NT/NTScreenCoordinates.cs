// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>
///  WinForms-NT's screen coordinates for System.Drawing: SDM's <see cref="ScreenCoordinateConverter"/>, installed when
///  the platform is chosen, so that SDM's APIs with screen coordinates (<c>Graphics.CopyFromScreen</c>) take WinForms-NT's
///  logical units, as <see cref="Control.MousePosition"/>, <see cref="Screen.Bounds"/> and <see cref="Control.PointToScreen"/>
///  give them: <c>CopyFromScreen(Control.MousePosition, ...)</c> copies what is under the mouse on a scaled screen too.
/// </summary>
/// <remarks>
///  The platforms whose window system units differ from the logical units give their monitors
///  (<see cref="IPlatformScreenCoordinates"/>): Win32 and X11, SDL on Windows and X11. macOS needs none (points are the
///  logical units there); Wayland has none (its screenshots cannot be mapped to the application's coordinates); Android,
///  iOS, browsers and the remote backend have no screen to capture. A converter the application installed itself is
///  kept.
/// </remarks>
internal sealed class NTScreenCoordinates : ScreenCoordinateConverter
{
    private readonly IPlatformScreenCoordinates _platform;

    private NTScreenCoordinates(IPlatformScreenCoordinates platform) => _platform = platform;

    /// <summary>Installs the converter for <paramref name="platform"/>, or removes WinForms-NT's for a platform without one.</summary>
    internal static void Install(IPlatform? platform)
    {
        ScreenCoordinateConverter? current = Current;
        if (current is not null and not NTScreenCoordinates)
        {
            // The application's own converter.
            return;
        }

        Current = platform is IPlatformScreenCoordinates coordinates ? new NTScreenCoordinates(coordinates) : null;
    }

    public override Point ToPlatform(Point host) => _platform.ScreenCoordinates is { } layout ? layout.ToNative(host) : host;

    public override Point ToHost(Point platform) => _platform.ScreenCoordinates is { } layout ? layout.ToLogical(platform) : platform;

    /// <summary>The position through its monitor, the size at that monitor's scale (a block stays one block on mixed scales).</summary>
    public override Rectangle ToPlatform(Rectangle host)
    {
        if (_platform.ScreenCoordinates is not { } layout)
        {
            return host;
        }

        return new Rectangle(layout.ToNative(host.Location), DesktopScaling.ToNativeSize(host.Size, layout.FactorAt(host.Location)));
    }

    public override Rectangle ToHost(Rectangle platform)
    {
        if (_platform.ScreenCoordinates is not { } layout)
        {
            return platform;
        }

        int index = layout.ScreenFromNative(platform.Location);
        float factor = index < 0 ? 1f : layout.GetNative(index).Factor;
        return new Rectangle(layout.ToLogical(platform.Location), DesktopScaling.ToLogicalSize(platform.Size, factor));
    }
}
