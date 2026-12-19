// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform.WebKit;

/// <summary>
///  The input mapping of the WPE host (no native calls: unit-tested on every OS): Windows Forms keys, characters, buttons
///  and modifiers to libwpe's keysyms (the X11/XKB key symbols), button numbers and modifier flags.
/// </summary>
public static class WpeInput
{
    /// <summary>wpe_input_keyboard_modifier_* and wpe_input_pointer_modifier_button1..3.</summary>
    public const uint ModifierControl = 1 << 0;
    public const uint ModifierShift = 1 << 1;
    public const uint ModifierAlt = 1 << 2;
    public const uint ModifierButton1 = 1 << 20;
    public const uint ModifierButton2 = 1 << 21;
    public const uint ModifierButton3 = 1 << 22;

    /// <summary>
    ///  The keysym of a key that is not typed as a character (navigation, editing, function keys, modifiers), or of a
    ///  letter or digit with Control or Alt (shortcuts: the character does not come). 0 when the key is typed as a
    ///  character (<see cref="CharacterKeysym"/> sends it) or has no keysym.
    /// </summary>
    public static uint KeyKeysym(Keys keyData)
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

    /// <summary>The keysym of a typed character: Latin-1 as itself, other Unicode characters as 0x01000000 + code point.</summary>
    public static uint CharacterKeysym(char character)
        => character is >= ' ' and <= '~' or >= ' ' and <= 'ÿ' ? character : 0x01000000u + character;

    /// <summary>The libwpe modifier flags of Windows Forms modifier keys and pressed buttons.</summary>
    public static uint Modifiers(Keys modifiers, MouseButtons buttons = MouseButtons.None)
    {
        uint flags = 0;
        if ((modifiers & Keys.Control) != 0)
        {
            flags |= ModifierControl;
        }

        if ((modifiers & Keys.Shift) != 0)
        {
            flags |= ModifierShift;
        }

        if ((modifiers & Keys.Alt) != 0)
        {
            flags |= ModifierAlt;
        }

        if ((buttons & MouseButtons.Left) != 0)
        {
            flags |= ModifierButton1;
        }

        if ((buttons & MouseButtons.Right) != 0)
        {
            flags |= ModifierButton2;
        }

        if ((buttons & MouseButtons.Middle) != 0)
        {
            flags |= ModifierButton3;
        }

        return flags;
    }

    /// <summary>The libwpe button number: 1 left, 2 right, 3 middle (as WebKit's WPE event factory reads them); 0 otherwise.</summary>
    public static uint Button(MouseButtons button) => button switch
    {
        MouseButtons.Left => 1,
        MouseButtons.Right => 2,
        MouseButtons.Middle => 3,
        _ => 0,
    };

    /// <summary>The scroll distance in pixels of a wheel delta: 120 (one notch) scrolls one WebKit line step, 40 pixels.</summary>
    public static double WheelPixels(int delta) => delta / 120.0 * 40.0;
}
