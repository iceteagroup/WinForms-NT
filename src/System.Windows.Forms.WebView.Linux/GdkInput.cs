// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform.WebKit;

/// <summary>
///  The input mapping of the WebKitGTK host (no native calls: unit-tested on every OS): Windows Forms keys, characters,
///  buttons and modifiers to GDK's key values (the X11 key symbols), button numbers and modifier flags.
/// </summary>
internal static class GdkInput
{
    // GdkModifierType
    internal const uint ShiftMask = 1;
    internal const uint ControlMask = 1 << 2;
    internal const uint AltMask = 1 << 3;
    internal const uint Button1Mask = 1 << 8;
    internal const uint Button2Mask = 1 << 9;
    internal const uint Button3Mask = 1 << 10;

    /// <summary>
    ///  The key value of a key that is not typed as a character (navigation, editing, function keys, modifiers), or of a
    ///  letter or digit with Control or Alt (shortcuts: the character does not come). 0 when the key is typed as a
    ///  character (<see cref="CharacterKeyValue"/> sends it) or has no key value.
    /// </summary>
    internal static uint KeyValue(Keys keyData)
    {
        Keys key = keyData & Keys.KeyCode;
        bool command = (keyData & (Keys.Control | Keys.Alt)) != 0;
        switch (key)
        {
            case >= Keys.A and <= Keys.Z:
                return command ? (uint)('a' + (key - Keys.A)) : 0;
            case >= Keys.D0 and <= Keys.D9:
                return command ? (uint)('0' + (key - Keys.D0)) : 0;
            case >= Keys.F1 and <= Keys.F24:
                return 0xFFBE + (uint)(key - Keys.F1);
            case >= Keys.NumPad0 and <= Keys.NumPad9:
                return 0;
        }

        return key switch
        {
            Keys.Back => 0xFF08,
            Keys.Tab => (keyData & Keys.Shift) != 0 ? 0xFE20u : 0xFF09u,   // ISO_Left_Tab for Shift+Tab, as XKB
            Keys.Return => 0xFF0D,
            Keys.Escape => 0xFF1B,
            Keys.Delete => 0xFFFF,
            Keys.Insert => 0xFF63,
            Keys.Home => 0xFF50,
            Keys.Left => 0xFF51,
            Keys.Up => 0xFF52,
            Keys.Right => 0xFF53,
            Keys.Down => 0xFF54,
            Keys.PageUp => 0xFF55,
            Keys.PageDown => 0xFF56,
            Keys.End => 0xFF57,
            Keys.ShiftKey or Keys.LShiftKey => 0xFFE1,
            Keys.RShiftKey => 0xFFE2,
            Keys.ControlKey or Keys.LControlKey => 0xFFE3,
            Keys.RControlKey => 0xFFE4,
            Keys.Menu or Keys.LMenu => 0xFFE9,
            Keys.RMenu => 0xFFEA,
            Keys.Space when command => 0x20,
            _ => 0,
        };
    }

    /// <summary>The key value of a typed character (gdk_unicode_to_keyval): Latin-1 as itself, others as 0x01000000 + code point.</summary>
    internal static uint CharacterKeyValue(int codePoint)
        => codePoint is >= ' ' and <= '~' or >= 0xA0 and <= 0xFF ? (uint)codePoint : 0x01000000u + (uint)codePoint;

    /// <summary>The GdkModifierType of Windows Forms modifier keys and pressed buttons.</summary>
    internal static uint State(Keys modifiers, MouseButtons buttons = MouseButtons.None)
        => ((modifiers & Keys.Shift) != 0 ? ShiftMask : 0)
            | ((modifiers & Keys.Control) != 0 ? ControlMask : 0)
            | ((modifiers & Keys.Alt) != 0 ? AltMask : 0)
            | ((buttons & MouseButtons.Left) != 0 ? Button1Mask : 0)
            | ((buttons & MouseButtons.Middle) != 0 ? Button2Mask : 0)
            | ((buttons & MouseButtons.Right) != 0 ? Button3Mask : 0);

    /// <summary>The GDK button number: 1 left, 2 middle, 3 right, 8 back, 9 forward; 0 otherwise.</summary>
    internal static uint Button(MouseButtons button) => button switch
    {
        MouseButtons.Left => 1,
        MouseButtons.Middle => 2,
        MouseButtons.Right => 3,
        MouseButtons.XButton1 => 8,
        MouseButtons.XButton2 => 9,
        _ => 0,
    };
}
