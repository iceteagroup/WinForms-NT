// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.Platform;

/// <summary>
///  A platform that can read back what the display shows (X11, Win32, Wayland): screenshots of what a user sees, other
///  applications' windows included where they cover the area. Used by the scripts of winforms-nt and the MCP agent
///  (docs/MCP.md); the windows' own surfaces are the picture everywhere else.
/// </summary>
internal interface IPlatformScreenCapture
{
    /// <summary>An area of the screen (logical units) in device pixels, or <see langword="null"/>.</summary>
    Bitmap? CaptureScreen(Rectangle area);
}
