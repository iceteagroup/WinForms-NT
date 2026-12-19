// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform.X11.Native;

/// <summary>
///  The X state masks that the keysym tables of the X11 backend (<c>X11Input</c>, compiled into this assembly) read. The
///  Wayland backend passes them the same bits (it builds them from the xkb modifier state); nothing here calls libX11.
/// </summary>
internal static class Xlib
{
    internal const uint ShiftMask = 1 << 0;
    internal const uint LockMask = 1 << 1;
    internal const uint ControlMask = 1 << 2;
    internal const uint Mod1Mask = 1 << 3;
    internal const uint Mod2Mask = 1 << 4;
    internal const uint Button1Mask = 1 << 8;
    internal const uint Button2Mask = 1 << 9;
    internal const uint Button3Mask = 1 << 10;
}
