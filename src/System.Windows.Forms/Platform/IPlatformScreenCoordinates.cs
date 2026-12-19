// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform;

/// <summary>
///  A platform whose screen positions System.Drawing (SDM) uses differently from WinForms-NT: SDM's screen coordinates
///  (<c>Graphics.CopyFromScreen</c>) are the window system's, physical pixels on Windows and X11, while WinForms-NT's
///  are logical units. The platform gives its monitors (<see cref="ScreenLayout"/>), whose native units are SDM's
///  screen coordinates, and WinForms-NT installs SDM's <c>ScreenCoordinateConverter</c> with them
///  (<see cref="NTScreenCoordinates"/>).
/// </summary>
internal interface IPlatformScreenCoordinates
{
    /// <summary>
    ///  The monitors, their native units being SDM's screen coordinates; <see langword="null"/> when they are not
    ///  (SDL on Wayland, whose screenshot portal cannot be mapped to the application's coordinates).
    /// </summary>
    ScreenLayout? ScreenCoordinates { get; }
}
