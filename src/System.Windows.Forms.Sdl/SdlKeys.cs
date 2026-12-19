// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using SDL;

namespace System.Windows.Forms.Platform.Sdl;

/// <summary>Maps SDL keys to <see cref="Keys"/> (Windows virtual key codes).</summary>
internal static class SdlKeys
{
    internal static Keys Modifiers(SDL_Keymod mod)
    {
        Keys keys = Keys.None;
        if ((mod & SDL_Keymod.SDL_KMOD_SHIFT) != 0)
        {
            keys |= Keys.Shift;
        }

        // On macOS the Command key plays the role of Control for shortcuts.
        if ((mod & SDL_Keymod.SDL_KMOD_CTRL) != 0 || (OperatingSystem.IsMacOS() && (mod & SDL_Keymod.SDL_KMOD_GUI) != 0))
        {
            keys |= Keys.Control;
        }

        if ((mod & SDL_Keymod.SDL_KMOD_ALT) != 0)
        {
            keys |= Keys.Alt;
        }

        return keys;
    }

    internal static Keys Map(SDL_Scancode scancode, SDL_Keycode keycode)
    {
        // Letters and digits follow the keyboard layout (like Windows virtual keys): use the key code.
        uint code = (uint)keycode;
        if (code is >= 'a' and <= 'z')
        {
            return (Keys)(code - 'a' + 'A');
        }

        if (code is >= '0' and <= '9' && scancode is < SDL_Scancode.SDL_SCANCODE_KP_1 or > SDL_Scancode.SDL_SCANCODE_KP_0)
        {
            return (Keys)code;
        }

        int sc = (int)scancode;

        // F1..F12 = 58..69, F13..F24 = 104..115 (USB HID usage ids).
        if (sc is >= 58 and <= 69)
        {
            return Keys.F1 + (sc - 58);
        }

        if (sc is >= 104 and <= 115)
        {
            return Keys.F13 + (sc - 104);
        }

        // Keypad 1..9 = 89..97, keypad 0 = 98.
        if (sc is >= 89 and <= 97)
        {
            return Keys.NumPad1 + (sc - 89);
        }

        return scancode switch
        {
            SDL_Scancode.SDL_SCANCODE_KP_0 => Keys.NumPad0,
            SDL_Scancode.SDL_SCANCODE_RETURN => Keys.Enter,
            SDL_Scancode.SDL_SCANCODE_KP_ENTER => Keys.Enter,
            SDL_Scancode.SDL_SCANCODE_ESCAPE => Keys.Escape,
            SDL_Scancode.SDL_SCANCODE_BACKSPACE => Keys.Back,
            SDL_Scancode.SDL_SCANCODE_TAB => Keys.Tab,
            SDL_Scancode.SDL_SCANCODE_SPACE => Keys.Space,
            SDL_Scancode.SDL_SCANCODE_MINUS => Keys.OemMinus,
            SDL_Scancode.SDL_SCANCODE_EQUALS => Keys.Oemplus,
            SDL_Scancode.SDL_SCANCODE_LEFTBRACKET => Keys.OemOpenBrackets,
            SDL_Scancode.SDL_SCANCODE_RIGHTBRACKET => Keys.OemCloseBrackets,
            SDL_Scancode.SDL_SCANCODE_BACKSLASH => Keys.OemPipe,
            SDL_Scancode.SDL_SCANCODE_NONUSBACKSLASH => Keys.OemBackslash,
            SDL_Scancode.SDL_SCANCODE_SEMICOLON => Keys.OemSemicolon,
            SDL_Scancode.SDL_SCANCODE_APOSTROPHE => Keys.OemQuotes,
            SDL_Scancode.SDL_SCANCODE_GRAVE => Keys.Oemtilde,
            SDL_Scancode.SDL_SCANCODE_COMMA => Keys.Oemcomma,
            SDL_Scancode.SDL_SCANCODE_PERIOD => Keys.OemPeriod,
            SDL_Scancode.SDL_SCANCODE_SLASH => Keys.OemQuestion,
            SDL_Scancode.SDL_SCANCODE_CAPSLOCK => Keys.CapsLock,
            SDL_Scancode.SDL_SCANCODE_PRINTSCREEN => Keys.PrintScreen,
            SDL_Scancode.SDL_SCANCODE_SCROLLLOCK => Keys.Scroll,
            SDL_Scancode.SDL_SCANCODE_PAUSE => Keys.Pause,
            SDL_Scancode.SDL_SCANCODE_INSERT => Keys.Insert,
            SDL_Scancode.SDL_SCANCODE_HOME => Keys.Home,
            SDL_Scancode.SDL_SCANCODE_PAGEUP => Keys.PageUp,
            SDL_Scancode.SDL_SCANCODE_DELETE => Keys.Delete,
            SDL_Scancode.SDL_SCANCODE_END => Keys.End,
            SDL_Scancode.SDL_SCANCODE_PAGEDOWN => Keys.PageDown,
            SDL_Scancode.SDL_SCANCODE_RIGHT => Keys.Right,
            SDL_Scancode.SDL_SCANCODE_LEFT => Keys.Left,
            SDL_Scancode.SDL_SCANCODE_DOWN => Keys.Down,
            SDL_Scancode.SDL_SCANCODE_UP => Keys.Up,
            SDL_Scancode.SDL_SCANCODE_NUMLOCKCLEAR => Keys.NumLock,
            SDL_Scancode.SDL_SCANCODE_KP_DIVIDE => Keys.Divide,
            SDL_Scancode.SDL_SCANCODE_KP_MULTIPLY => Keys.Multiply,
            SDL_Scancode.SDL_SCANCODE_KP_MINUS => Keys.Subtract,
            SDL_Scancode.SDL_SCANCODE_KP_PLUS => Keys.Add,
            SDL_Scancode.SDL_SCANCODE_KP_PERIOD => Keys.Decimal,
            SDL_Scancode.SDL_SCANCODE_APPLICATION or SDL_Scancode.SDL_SCANCODE_MENU => Keys.Apps,
            SDL_Scancode.SDL_SCANCODE_LCTRL => Keys.ControlKey,
            SDL_Scancode.SDL_SCANCODE_RCTRL => Keys.ControlKey,
            SDL_Scancode.SDL_SCANCODE_LSHIFT => Keys.ShiftKey,
            SDL_Scancode.SDL_SCANCODE_RSHIFT => Keys.ShiftKey,
            SDL_Scancode.SDL_SCANCODE_LALT => Keys.Menu,
            SDL_Scancode.SDL_SCANCODE_RALT => Keys.Menu,
            SDL_Scancode.SDL_SCANCODE_LGUI => Keys.LWin,
            SDL_Scancode.SDL_SCANCODE_RGUI => Keys.RWin,
            _ => Keys.None,
        };
    }
}
