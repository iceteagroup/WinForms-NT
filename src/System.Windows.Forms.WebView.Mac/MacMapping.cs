// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform.Cocoa;

/// <summary>The pure mappings of the macOS host (keys, coordinates, versions): no native calls, unit-tested on every OS.</summary>
internal static class MacMapping
{
    // NSEventModifierFlags
    public const ulong ShiftFlag = 1 << 17;
    public const ulong ControlFlag = 1 << 18;
    public const ulong OptionFlag = 1 << 19;
    public const ulong CommandFlag = 1 << 20;

    /// <summary>
    ///  The key data of a key-down, or <see cref="Keys.None"/> when it is not a shortcut the host should see first (keys
    ///  with Command, Control or Option, and the function keys). Command plays the role of Control, as in the SDL backend.
    /// </summary>
    /// <param name="keyCode">The virtual key code (<c>kVK_*</c>, <c>-[NSEvent keyCode]</c>).</param>
    /// <param name="characters"><c>-[NSEvent charactersIgnoringModifiers]</c> (layout-aware letters and digits).</param>
    /// <param name="modifierFlags"><c>-[NSEvent modifierFlags]</c>.</param>
    public static Keys MapShortcut(ushort keyCode, string? characters, ulong modifierFlags)
    {
        Keys key = MapKey(keyCode, characters);
        if (key == Keys.None)
        {
            return Keys.None;
        }

        bool command = (modifierFlags & (CommandFlag | ControlFlag)) != 0;
        bool option = (modifierFlags & OptionFlag) != 0;
        if (!command && !option && key is not (>= Keys.F1 and <= Keys.F24))
        {
            return Keys.None;
        }

        if ((modifierFlags & ShiftFlag) != 0)
        {
            key |= Keys.Shift;
        }

        if (command)
        {
            key |= Keys.Control;
        }

        if (option)
        {
            key |= Keys.Alt;
        }

        return key;
    }

    /// <summary>The key without modifiers: letters and digits from the characters (keyboard layout), others by key code.</summary>
    public static Keys MapKey(ushort keyCode, string? characters)
    {
        Keys special = keyCode switch
        {
            0x24 => Keys.Enter,
            0x30 => Keys.Tab,
            0x31 => Keys.Space,
            0x33 => Keys.Back,
            0x35 => Keys.Escape,
            0x75 => Keys.Delete,
            0x73 => Keys.Home,
            0x77 => Keys.End,
            0x74 => Keys.PageUp,
            0x79 => Keys.PageDown,
            0x7B => Keys.Left,
            0x7C => Keys.Right,
            0x7D => Keys.Down,
            0x7E => Keys.Up,
            0x7A => Keys.F1,
            0x78 => Keys.F2,
            0x63 => Keys.F3,
            0x76 => Keys.F4,
            0x60 => Keys.F5,
            0x61 => Keys.F6,
            0x62 => Keys.F7,
            0x64 => Keys.F8,
            0x65 => Keys.F9,
            0x6D => Keys.F10,
            0x67 => Keys.F11,
            0x6F => Keys.F12,
            0x69 => Keys.F13,
            0x6B => Keys.F14,
            0x71 => Keys.F15,
            0x6A => Keys.F16,
            0x40 => Keys.F17,
            0x4F => Keys.F18,
            0x50 => Keys.F19,
            0x5A => Keys.F20,
            _ => Keys.None,
        };

        if (special != Keys.None)
        {
            return special;
        }

        if (characters is { Length: 1 } && char.IsAsciiLetterOrDigit(characters[0]))
        {
            return (Keys)char.ToUpperInvariant(characters[0]);
        }

        return keyCode switch
        {
            0x18 => Keys.Oemplus,
            0x1B => Keys.OemMinus,
            0x2B => Keys.Oemcomma,
            0x2F => Keys.OemPeriod,
            0x2C => Keys.OemQuestion,
            0x29 => Keys.OemSemicolon,
            0x27 => Keys.OemQuotes,
            0x21 => Keys.OemOpenBrackets,
            0x1E => Keys.OemCloseBrackets,
            0x2A => Keys.OemPipe,
            0x32 => Keys.Oemtilde,
            _ => AnsiLetterOrDigit(keyCode),
        };
    }

    /// <summary>The letter or digit of a US-layout key code (when the event has no usable characters).</summary>
    private static Keys AnsiLetterOrDigit(ushort keyCode) => keyCode switch
    {
        0x00 => Keys.A,
        0x0B => Keys.B,
        0x08 => Keys.C,
        0x02 => Keys.D,
        0x0E => Keys.E,
        0x03 => Keys.F,
        0x05 => Keys.G,
        0x04 => Keys.H,
        0x22 => Keys.I,
        0x26 => Keys.J,
        0x28 => Keys.K,
        0x25 => Keys.L,
        0x2E => Keys.M,
        0x2D => Keys.N,
        0x1F => Keys.O,
        0x23 => Keys.P,
        0x0C => Keys.Q,
        0x0F => Keys.R,
        0x01 => Keys.S,
        0x11 => Keys.T,
        0x20 => Keys.U,
        0x09 => Keys.V,
        0x0D => Keys.W,
        0x07 => Keys.X,
        0x10 => Keys.Y,
        0x06 => Keys.Z,
        0x1D => Keys.D0,
        0x12 => Keys.D1,
        0x13 => Keys.D2,
        0x14 => Keys.D3,
        0x15 => Keys.D4,
        0x17 => Keys.D5,
        0x16 => Keys.D6,
        0x1A => Keys.D7,
        0x1C => Keys.D8,
        0x19 => Keys.D9,
        _ => Keys.None,
    };

    /// <summary>
    ///  The frame of a view whose top-left placement is <paramref name="rect"/> in a superview of height
    ///  <paramref name="superviewHeight"/>: unchanged in a flipped superview, mirrored otherwise (AppKit's default origin
    ///  is bottom-left).
    /// </summary>
    public static CGRect ToSuperview(System.Drawing.Rectangle rect, double superviewHeight, bool superviewFlipped)
        => superviewFlipped
            ? new CGRect(rect.X, rect.Y, rect.Width, rect.Height)
            : new CGRect(rect.X, superviewHeight - rect.Bottom, rect.Width, rect.Height);

    /// <summary>Parses a WebKit bundle version ("20619.2.8.11.10", up to four numbers kept).</summary>
    public static Version ParseVersion(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return new Version(0, 0);
        }

        string[] parts = text.Split('.', StringSplitOptions.RemoveEmptyEntries);
        int[] numbers = new int[Math.Clamp(parts.Length, 2, 4)];
        for (int i = 0; i < numbers.Length && i < parts.Length; i++)
        {
            numbers[i] = int.TryParse(parts[i], out int n) ? n : 0;
        }

        return numbers.Length switch
        {
            2 => new Version(numbers[0], numbers[1]),
            3 => new Version(numbers[0], numbers[1], numbers[2]),
            _ => new Version(numbers[0], numbers[1], numbers[2], numbers[3]),
        };
    }
}
