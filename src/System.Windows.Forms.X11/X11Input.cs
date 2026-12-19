// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Text;
using System.Windows.Forms.Platform.X11.Native;

namespace System.Windows.Forms.Platform.X11;

/// <summary>
///  The backend's input translation (pure logic, tested on every OS): X keysyms and evdev keycodes to
///  <see cref="Keys"/> (the Windows virtual keys), modifier and button state masks, core and XInput 2 wheel steps,
///  keysyms to text when no input method is open, and click counting.
/// </summary>
internal static class X11Input
{
    // Win32 virtual keys used below.
    private const int VK_SHIFT_L = 0xA0;
    private const int VK_SHIFT_R = 0xA1;
    private const int VK_CONTROL_L = 0xA2;
    private const int VK_CONTROL_R = 0xA3;
    private const int VK_MENU_L = 0xA4;
    private const int VK_MENU_R = 0xA5;
    private const int VK_LWIN = 0x5B;
    private const int VK_RWIN = 0x5C;

    private static readonly Dictionary<int, int> s_keysyms = BuildKeysyms();
    private static readonly int[] s_evdev = BuildEvdev();

    /// <summary>
    /// The virtual key of a key: from its level-0 keysym (layout-aware, as Win32 maps letters of the active layout),
    /// the keypad's effective keysym (NumLock decides between digits and navigation, as on Windows), else the US
    /// position of the evdev keycode (layouts whose letters are not Latin, such as Cyrillic or Greek).
    /// </summary>
    internal static int ToVirtualKey(long baseKeysym, long effectiveKeysym, int keycode)
    {
        if (effectiveKeysym is >= 0xff80 and <= 0xffbd && KeysymToVirtualKey(effectiveKeysym) is int keypad and > 0)
        {
            return keypad;
        }

        int vk = KeysymToVirtualKey(baseKeysym);
        if (vk != 0)
        {
            return vk;
        }

        vk = KeysymToVirtualKey(effectiveKeysym);
        if (vk != 0)
        {
            return vk;
        }

        int code = keycode - 8;
        return (uint)code < (uint)s_evdev.Length ? s_evdev[code] : 0;
    }

    /// <summary>The virtual key of a keysym, or 0.</summary>
    internal static int KeysymToVirtualKey(long keysym)
    {
        if (keysym is >= 'a' and <= 'z')
        {
            return (int)(keysym - 'a' + 'A');
        }

        if (keysym is >= 'A' and <= 'Z' or >= '0' and <= '9')
        {
            return (int)keysym;
        }

        if (keysym is >= 0xffbe and <= 0xffd5)
        {
            return 0x70 + (int)(keysym - 0xffbe); // F1..F24
        }

        if (keysym is >= 0xffb0 and <= 0xffb9)
        {
            return 0x60 + (int)(keysym - 0xffb0); // keypad 0..9
        }

        // Latin-1 letters with diacritics on European layouts (é, ü, ...) are OEM keys on Windows.
        return s_keysyms.TryGetValue((int)keysym, out int vk) ? vk : 0;
    }

    /// <summary>
    /// The Windows (set 1) scan code of an evdev keycode (X keycode - 8): the same numbers for the main block, the
    /// extended codes for the keys that have one.
    /// </summary>
    internal static int ScanCode(int keycode)
    {
        int code = keycode - 8;
        return code switch
        {
            < 0 => 0,
            <= 88 => code,
            96 => 0x1C, // keypad Enter
            97 => 0x1D, // right Ctrl
            98 => 0x35, // keypad /
            99 => 0x37, // SysRq
            100 => 0x38, // right Alt
            102 => 0x47, // Home
            103 => 0x48, // Up
            104 => 0x49, // Page Up
            105 => 0x4B, // Left
            106 => 0x4D, // Right
            107 => 0x4F, // End
            108 => 0x50, // Down
            109 => 0x51, // Page Down
            110 => 0x52, // Insert
            111 => 0x53, // Delete
            119 => 0x45, // Pause
            125 => 0x5B, // left Super
            126 => 0x5C, // right Super
            127 => 0x5D, // Menu
            _ => 0,
        };
    }

    /// <summary>
    ///  The <see cref="Keys"/> of a key event: the virtual key (<see cref="ToVirtualKey"/>) with the left and right
    ///  modifier keys folded into ShiftKey, ControlKey and Menu, as WM_KEYDOWN reports them.
    /// </summary>
    internal static Keys ToKeys(long baseKeysym, long effectiveKeysym, int keycode) => Generic(ToVirtualKey(baseKeysym, effectiveKeysym, keycode));

    /// <summary>The generic virtual key of a left or right modifier key (VK_LSHIFT is ShiftKey...).</summary>
    internal static Keys Generic(int virtualKey) => virtualKey switch
    {
        VK_SHIFT_L or VK_SHIFT_R => Keys.ShiftKey,
        VK_CONTROL_L or VK_CONTROL_R => Keys.ControlKey,
        VK_MENU_L or VK_MENU_R => Keys.Menu,
        _ => (Keys)virtualKey,
    };

    /// <summary>The modifiers (Shift, Control, Alt) of an X state mask (Mod1 is Alt, as every current keymap has it).</summary>
    internal static Keys Modifiers(uint state)
    {
        Keys result = Keys.None;
        if ((state & Xlib.ShiftMask) != 0)
        {
            result |= Keys.Shift;
        }

        if ((state & Xlib.ControlMask) != 0)
        {
            result |= Keys.Control;
        }

        if ((state & Xlib.Mod1Mask) != 0)
        {
            result |= Keys.Alt;
        }

        return result;
    }

    /// <summary>
    ///  The modifiers after a modifier key went down or up (an X event's state is the one before the event): Shift is
    ///  held in the KeyDown of Shift, as with the key state of Windows.
    /// </summary>
    internal static Keys ModifiersAfter(Keys before, Keys key, bool down)
    {
        Keys flag = key switch
        {
            Keys.ShiftKey => Keys.Shift,
            Keys.ControlKey => Keys.Control,
            Keys.Menu => Keys.Alt,
            _ => Keys.None,
        };
        return down ? before | flag : before & ~flag;
    }

    /// <summary>The mouse buttons held in an X state mask.</summary>
    internal static MouseButtons Buttons(uint state)
    {
        MouseButtons buttons = MouseButtons.None;
        if ((state & Xlib.Button1Mask) != 0)
        {
            buttons |= MouseButtons.Left;
        }

        if ((state & Xlib.Button2Mask) != 0)
        {
            buttons |= MouseButtons.Middle;
        }

        if ((state & Xlib.Button3Mask) != 0)
        {
            buttons |= MouseButtons.Right;
        }

        return buttons;
    }

    /// <summary>The mouse button of a core button number (4 to 7 are wheel steps, not buttons).</summary>
    internal static MouseButtons Button(uint button) => button switch
    {
        1 => MouseButtons.Left,
        2 => MouseButtons.Middle,
        3 => MouseButtons.Right,
        8 => MouseButtons.XButton1,
        9 => MouseButtons.XButton2,
        _ => MouseButtons.None,
    };

    /// <summary>
    /// The wheel step of a core button (4 up, 5 down, 6 left, 7 right) in notches: positive is up or right, as
    /// Win32's <c>WM_MOUSEWHEEL</c>/<c>WM_MOUSEHWHEEL</c>.
    /// </summary>
    internal static bool WheelStep(uint button, out double deltaX, out double deltaY)
    {
        (deltaX, deltaY) = button switch
        {
            4 => (0.0, 1.0),
            5 => (0.0, -1.0),
            6 => (-1.0, 0.0),
            7 => (1.0, 0.0),
            _ => (0.0, 0.0),
        };
        return button is >= 4 and <= 7;
    }

    /// <summary>
    /// An XInput2 smooth-scroll valuator change in notches: the valuator grows downwards (and to the right) by
    /// <paramref name="increment"/> per notch; the wheel delta of Windows is positive upwards.
    /// </summary>
    internal static double ScrollNotches(double previous, double current, double increment, bool vertical)
    {
        if (increment == 0 || double.IsNaN(previous))
        {
            return 0;
        }

        double notches = (current - previous) / increment;
        return vertical ? -notches : notches;
    }

    /// <summary>
    /// The text a key enters when no input method is open (keysyms of Latin-1 and Unicode keysyms), or null for keys
    /// that enter none (control keys and characters, keys with Ctrl or Alt held, as Win32's <c>WM_CHAR</c> filtered by
    /// WinForms-NT).
    /// </summary>
    internal static string? KeysymText(long keysym, Keys modifiers)
    {
        if ((modifiers & (Keys.Control | Keys.Alt)) != 0)
        {
            return null;
        }

        int code = keysym switch
        {
            >= 0x20 and <= 0x7e or >= 0xa0 and <= 0xff => (int)keysym,
            >= 0x01000100 and <= 0x0110ffff => (int)(keysym - 0x01000000),
            >= 0xffb0 and <= 0xffb9 => '0' + (int)(keysym - 0xffb0),
            0xffaa => '*',
            0xffab => '+',
            0xffad => '-',
            0xffae => '.',
            0xffaf => '/',
            0xff80 => ' ',
            _ => 0,
        };
        return code > 0 && System.Text.Rune.IsValid(code) ? char.ConvertFromUtf32(code) : null;
    }

    /// <summary>
    /// Text an input method or <c>Xutf8LookupString</c> produced, without the control characters WinForms-NT does not take as
    /// text input (Backspace, Enter, Tab and Escape come as keys), or null when nothing is left. Text typed with Alt
    /// (without AltGr) is dropped, as Win32's <c>WM_SYSCHAR</c>.
    /// </summary>
    internal static string? FilterText(string? text, Keys modifiers)
    {
        if (string.IsNullOrEmpty(text) || (modifiers & (Keys.Alt | Keys.Control)) != 0)
        {
            return null;
        }

        StringBuilder? builder = null;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsControl(c))
            {
                builder ??= new StringBuilder(text, 0, i, text.Length);
                continue;
            }

            builder?.Append(c);
        }

        string result = builder?.ToString() ?? text;
        return result.Length > 0 ? result : null;
    }

    private static Dictionary<int, int> BuildKeysyms() => new()
    {
        [0x20] = 0x20, // space
        [0xff08] = 0x08, // BackSpace
        [0xff09] = 0x09, // Tab
        [0xfe20] = 0x09, // ISO_Left_Tab (Shift+Tab)
        [0xff0d] = 0x0D, // Return
        [0xff13] = 0x13, // Pause
        [0xff14] = 0x91, // Scroll_Lock
        [0xff15] = 0x2C, // Sys_Req
        [0xff1b] = 0x1B, // Escape
        [0xffff] = 0x2E, // Delete
        [0xff50] = 0x24, // Home
        [0xff51] = 0x25, // Left
        [0xff52] = 0x26, // Up
        [0xff53] = 0x27, // Right
        [0xff54] = 0x28, // Down
        [0xff55] = 0x21, // Prior
        [0xff56] = 0x22, // Next
        [0xff57] = 0x23, // End
        [0xff58] = 0x0C, // Begin (Clear)
        [0xff60] = 0x29, // Select
        [0xff61] = 0x2C, // Print
        [0xff62] = 0x2B, // Execute
        [0xff63] = 0x2D, // Insert
        [0xff67] = 0x5D, // Menu
        [0xff6a] = 0x2F, // Help
        [0xff6b] = 0x03, // Break (Cancel)
        [0xff7f] = 0x90, // Num_Lock
        [0xff80] = 0x20, // KP_Space
        [0xff89] = 0x09, // KP_Tab
        [0xff8d] = 0x0D, // KP_Enter
        [0xff95] = 0x24, // KP_Home
        [0xff96] = 0x25, // KP_Left
        [0xff97] = 0x26, // KP_Up
        [0xff98] = 0x27, // KP_Right
        [0xff99] = 0x28, // KP_Down
        [0xff9a] = 0x21, // KP_Prior
        [0xff9b] = 0x22, // KP_Next
        [0xff9c] = 0x23, // KP_End
        [0xff9d] = 0x0C, // KP_Begin
        [0xff9e] = 0x2D, // KP_Insert
        [0xff9f] = 0x2E, // KP_Delete
        [0xffaa] = 0x6A, // KP_Multiply
        [0xffab] = 0x6B, // KP_Add
        [0xffac] = 0x6C, // KP_Separator
        [0xffad] = 0x6D, // KP_Subtract
        [0xffae] = 0x6E, // KP_Decimal
        [0xffaf] = 0x6F, // KP_Divide
        [0xffe1] = VK_SHIFT_L,
        [0xffe2] = VK_SHIFT_R,
        [0xffe3] = VK_CONTROL_L,
        [0xffe4] = VK_CONTROL_R,
        [0xffe5] = 0x14, // Caps_Lock
        [0xffe6] = 0x14, // Shift_Lock
        [0xffe7] = VK_LWIN, // Meta_L
        [0xffe8] = VK_RWIN, // Meta_R
        [0xffe9] = VK_MENU_L, // Alt_L
        [0xffea] = VK_MENU_R, // Alt_R
        [0xffeb] = VK_LWIN, // Super_L
        [0xffec] = VK_RWIN, // Super_R
        [0xffed] = VK_LWIN, // Hyper_L
        [0xffee] = VK_RWIN, // Hyper_R
        [0xfe03] = VK_MENU_R, // ISO_Level3_Shift (AltGr)
        ['-'] = 0xBD,
        ['='] = 0xBB,
        ['+'] = 0xBB,
        ['['] = 0xDB,
        [']'] = 0xDD,
        ['\\'] = 0xDC,
        [';'] = 0xBA,
        ['\''] = 0xDE,
        ['`'] = 0xC0,
        [','] = 0xBC,
        ['.'] = 0xBE,
        ['/'] = 0xBF,
        ['<'] = 0xE2,
        [0xfe50] = 0xC0, // dead_grave
        [0xfe51] = 0xDD, // dead_acute
        [0xfe52] = 0xDC, // dead_circumflex
    };

    // Linux input event codes (evdev, X keycode - 8) to the virtual keys of the US layout's positions.
    private static int[] BuildEvdev()
    {
        var map = new int[128];
        map[1] = 0x1B;
        for (int i = 0; i < 9; i++)
        {
            map[2 + i] = 0x31 + i; // 1..9
        }

        map[11] = 0x30;
        map[12] = 0xBD;
        map[13] = 0xBB;
        map[14] = 0x08;
        map[15] = 0x09;
        Row(map, 16, "QWERTYUIOP");
        map[26] = 0xDB;
        map[27] = 0xDD;
        map[28] = 0x0D;
        map[29] = VK_CONTROL_L;
        Row(map, 30, "ASDFGHJKL");
        map[39] = 0xBA;
        map[40] = 0xDE;
        map[41] = 0xC0;
        map[42] = VK_SHIFT_L;
        map[43] = 0xDC;
        Row(map, 44, "ZXCVBNM");
        map[51] = 0xBC;
        map[52] = 0xBE;
        map[53] = 0xBF;
        map[54] = VK_SHIFT_R;
        map[55] = 0x6A;
        map[56] = VK_MENU_L;
        map[57] = 0x20;
        map[58] = 0x14;
        for (int i = 0; i < 10; i++)
        {
            map[59 + i] = 0x70 + i; // F1..F10
        }

        map[86] = 0xE2;
        map[87] = 0x7A; // F11
        map[88] = 0x7B; // F12
        map[97] = VK_CONTROL_R;
        map[100] = VK_MENU_R;
        map[125] = VK_LWIN;
        map[126] = VK_RWIN;
        map[127] = 0x5D;
        return map;
    }

    private static void Row(int[] map, int start, string letters)
    {
        for (int i = 0; i < letters.Length; i++)
        {
            map[start + i] = letters[i];
        }
    }
}

/// <summary>Counts the clicks of a button within the double-click time and distance (X has no click counting).</summary>
internal sealed class X11ClickCounter
{
    private MouseButtons _button = MouseButtons.None;
    private long _time;
    private double _x;
    private double _y;
    private int _count;

    /// <summary>Registers a press at a server time (ms) and returns its click count (1, 2 for a double click, ...).</summary>
    internal int Press(MouseButtons button, double x, double y, long time, int doubleClickTime, int distance)
    {
        bool continues = _count > 0 && button == _button
            && time - _time >= 0 && time - _time <= doubleClickTime
            && Math.Abs(x - _x) <= distance && Math.Abs(y - _y) <= distance;
        _count = continues ? _count + 1 : 1;
        _button = button;
        _time = time;
        _x = x;
        _y = y;
        return _count;
    }

    /// <summary>Forgets the sequence.</summary>
    internal void Reset() => _count = 0;
}
