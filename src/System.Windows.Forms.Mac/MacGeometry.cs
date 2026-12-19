// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Text;
using System.Windows.Forms.Platform.Cocoa;

namespace System.Windows.Forms.Platform.Mac;

/// <summary>
///  The pure conversions of the macOS backend (no native calls, unit-tested on every OS). WinForms-NT logical units are
///  AppKit points. AppKit screen coordinates have their origin at the bottom-left of the primary screen (the one with
///  the menu bar) and grow upwards; WinForms-NT screen coordinates have theirs at its top-left and grow downwards.
/// </summary>
internal static class MacGeometry
{
    /// <summary>A rectangle in AppKit screen coordinates as a WinForms-NT screen rectangle.</summary>
    public static Rectangle ToLogical(CGRect rect, double primaryHeight)
    {
        int x = (int)Math.Round(rect.X);
        int y = (int)Math.Round(primaryHeight - rect.Y - rect.Height);
        return new Rectangle(x, y, (int)Math.Round(rect.Width), (int)Math.Round(rect.Height));
    }

    /// <summary>A WinForms-NT screen rectangle in AppKit screen coordinates.</summary>
    public static CGRect ToCocoa(Rectangle rect, double primaryHeight)
        => new(rect.X, primaryHeight - rect.Y - rect.Height, rect.Width, rect.Height);

    /// <summary>A point in AppKit screen coordinates (<c>+[NSEvent mouseLocation]</c>) as a WinForms-NT screen point.</summary>
    public static Point ToLogical(CGPoint point, double primaryHeight)
        => new((int)Math.Floor(point.X), (int)Math.Floor(primaryHeight - point.Y));

    /// <summary>
    ///  The new frame (AppKit screen coordinates) of a window resized through one of its edges or corners:
    ///  <paramref name="dx"/> and <paramref name="dy"/> are the mouse movement in AppKit coordinates (y up), and the
    ///  opposite edges stay where they are. The size stays within <paramref name="minimum"/> and
    ///  <paramref name="maximum"/> (empty: no limit).
    /// </summary>
    public static CGRect Resize(CGRect start, PlatformHitTest edge, double dx, double dy, Size minimum, Size maximum)
    {
        bool left = edge is PlatformHitTest.Left or PlatformHitTest.TopLeft or PlatformHitTest.BottomLeft;
        bool right = edge is PlatformHitTest.Right or PlatformHitTest.TopRight or PlatformHitTest.BottomRight;
        bool top = edge is PlatformHitTest.Top or PlatformHitTest.TopLeft or PlatformHitTest.TopRight;
        bool bottom = edge is PlatformHitTest.Bottom or PlatformHitTest.BottomLeft or PlatformHitTest.BottomRight;

        double width = start.Width + (right ? dx : left ? -dx : 0);
        double height = start.Height + (top ? dy : bottom ? -dy : 0);
        double minWidth = Math.Max(1, minimum.Width);
        double minHeight = Math.Max(1, minimum.Height);
        double maxWidth = maximum.Width > 0 ? maximum.Width : double.MaxValue;
        double maxHeight = maximum.Height > 0 ? maximum.Height : double.MaxValue;
        width = Math.Round(Math.Clamp(width, minWidth, Math.Max(minWidth, maxWidth)));
        height = Math.Round(Math.Clamp(height, minHeight, Math.Max(minHeight, maxHeight)));

        // The left edge moves with the mouse and the right one stays; in AppKit coordinates the top edge is
        // y + height, so the bottom edge (y) moves when the bottom is dragged.
        double x = left ? start.X + start.Width - width : start.X;
        double y = bottom ? start.Y + start.Height - height : start.Y;
        return new CGRect(x, y, width, height);
    }

    /// <summary>
    ///  Converts a wheel event to WinForms-NT wheel deltas (120 per notch). Precise deltas (trackpads, Magic Mouse) are
    ///  in points: 120 per <paramref name="pointsPerNotch"/> points. <paramref name="remainder"/> carries the fraction
    ///  to the next event, so that slow scrolls add up. AppKit deltas are positive when the content should move down or
    ///  right (the system's natural scrolling setting applied); WinForms deltas are positive away from the user (up)
    ///  and to the right, hence the horizontal sign change.
    /// </summary>
    public static (int X, int Y) WheelDelta(double deltaX, double deltaY, bool precise, ref (double X, double Y) remainder, double pointsPerNotch = 10)
    {
        double factor = precise ? 120 / pointsPerNotch : 120;
        double x = (-deltaX * factor) + remainder.X;
        double y = (deltaY * factor) + remainder.Y;
        int ix = (int)Math.Truncate(x);
        int iy = (int)Math.Truncate(y);
        remainder = (x - ix, y - iy);
        return (ix, iy);
    }

    /// <summary>Whether text from <c>insertText:</c> is text to insert (not a control or function-key character).</summary>
    public static bool IsInsertableText(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        foreach (char c in text)
        {
            // Control characters, DEL and the private-use characters AppKit uses for function keys (U+F700-U+F8FF).
            if (c < 0x20 || c == 0x7F || (c >= 0xF700 && c <= 0xF8FF))
            {
                return false;
            }
        }

        return true;
    }

    // NSEventModifierFlags
    public const ulong CapsLockFlag = 1 << 16;

    /// <summary>The WinForms modifier keys of <c>-[NSEvent modifierFlags]</c>: Command plays the role of Control.</summary>
    public static Keys Modifiers(ulong flags)
    {
        Keys keys = Keys.None;
        if ((flags & MacMapping.ShiftFlag) != 0)
        {
            keys |= Keys.Shift;
        }

        if ((flags & (MacMapping.ControlFlag | MacMapping.CommandFlag)) != 0)
        {
            keys |= Keys.Control;
        }

        if ((flags & MacMapping.OptionFlag) != 0)
        {
            keys |= Keys.Alt;
        }

        return keys;
    }

    /// <summary>
    ///  The modifier key of a <c>flagsChanged:</c> event and whether it is now pressed, or <see cref="Keys.None"/> for
    ///  other keys.
    /// </summary>
    public static (Keys Key, bool Down) ModifierKey(ushort keyCode, ulong flags) => keyCode switch
    {
        0x38 or 0x3C => (Keys.ShiftKey, (flags & MacMapping.ShiftFlag) != 0),
        0x3B or 0x3E => (Keys.ControlKey, (flags & MacMapping.ControlFlag) != 0),
        0x37 or 0x36 => (Keys.ControlKey, (flags & MacMapping.CommandFlag) != 0),
        0x3A or 0x3D => (Keys.Menu, (flags & MacMapping.OptionFlag) != 0),
        0x39 => (Keys.CapsLock, (flags & CapsLockFlag) != 0),
        _ => (Keys.None, false),
    };

    /// <summary>The mouse buttons of <c>+[NSEvent pressedMouseButtons]</c> (bit 0 left, 1 right, 2 middle, 3 and 4 the side buttons).</summary>
    public static MouseButtons Buttons(nuint pressed)
    {
        MouseButtons buttons = MouseButtons.None;
        if ((pressed & 1) != 0)
        {
            buttons |= MouseButtons.Left;
        }

        if ((pressed & 2) != 0)
        {
            buttons |= MouseButtons.Right;
        }

        if ((pressed & 4) != 0)
        {
            buttons |= MouseButtons.Middle;
        }

        if ((pressed & 8) != 0)
        {
            buttons |= MouseButtons.XButton1;
        }

        if ((pressed & 16) != 0)
        {
            buttons |= MouseButtons.XButton2;
        }

        return buttons;
    }

    /// <summary>The button of <c>-[NSEvent buttonNumber]</c> for the other-mouse events (2 middle, 3 and 4 the side buttons).</summary>
    public static MouseButtons OtherButton(nint buttonNumber) => buttonNumber switch
    {
        2 => MouseButtons.Middle,
        3 => MouseButtons.XButton1,
        4 => MouseButtons.XButton2,
        _ => MouseButtons.Middle,
    };

    // NSDragOperation
    public const nuint DragCopy = 1;
    public const nuint DragLink = 2;
    public const nuint DragGeneric = 4;
    public const nuint DragMove = 16;

    /// <summary>The WinForms effects of an <c>NSDragOperation</c> mask (Generic, used by the Finder for moves, is a move).</summary>
    public static DragDropEffects ToEffects(nuint operations)
    {
        DragDropEffects effects = DragDropEffects.None;
        if ((operations & DragCopy) != 0)
        {
            effects |= DragDropEffects.Copy;
        }

        if ((operations & (DragMove | DragGeneric)) != 0)
        {
            effects |= DragDropEffects.Move;
        }

        if ((operations & DragLink) != 0)
        {
            effects |= DragDropEffects.Link;
        }

        return effects;
    }

    /// <summary>The <c>NSDragOperation</c> mask of WinForms effects.</summary>
    public static nuint ToOperationMask(DragDropEffects effects)
        => ((effects & DragDropEffects.Copy) != 0 ? DragCopy : 0)
            | ((effects & DragDropEffects.Move) != 0 ? DragMove | DragGeneric : 0)
            | ((effects & DragDropEffects.Link) != 0 ? DragLink : 0);

    /// <summary>
    ///  The one operation a drop target answers for an effect: move first (what the target chose when it allows it),
    ///  then copy, then link; <paramref name="allowed"/> is the source's mask.
    /// </summary>
    public static nuint ToOperation(DragDropEffects effect, nuint allowed)
        => (effect & DragDropEffects.Move) != 0 && (allowed & DragMove) != 0 ? DragMove
            : (effect & DragDropEffects.Move) != 0 && (allowed & DragGeneric) != 0 ? DragGeneric
            : (effect & DragDropEffects.Copy) != 0 && (allowed & DragCopy) != 0 ? DragCopy
            : (effect & DragDropEffects.Link) != 0 && (allowed & DragLink) != 0 ? DragLink
            : 0;

    /// <summary>
    ///  The <see cref="DragEventArgs.KeyState"/> of the mouse buttons and modifiers: 1 left, 2 right, 4 Shift, 8 Control
    ///  (or Command), 16 middle, 32 Option (Alt).
    /// </summary>
    public static int KeyState(nuint pressedButtons, ulong modifierFlags)
    {
        int state = 0;
        if ((pressedButtons & 1) != 0)
        {
            state |= 1;
        }

        if ((pressedButtons & 2) != 0)
        {
            state |= 2;
        }

        if ((pressedButtons & 4) != 0)
        {
            state |= 16;
        }

        if ((modifierFlags & MacMapping.ShiftFlag) != 0)
        {
            state |= 4;
        }

        if ((modifierFlags & (MacMapping.ControlFlag | MacMapping.CommandFlag)) != 0)
        {
            state |= 8;
        }

        if ((modifierFlags & MacMapping.OptionFlag) != 0)
        {
            state |= 32;
        }

        return state;
    }

    /// <summary>
    ///  The HTML fragment of the Windows HTML clipboard format (<c>Version:0.9 StartHTML:… EndHTML:…</c>, byte offsets in
    ///  UTF-8), which <see cref="DataFormats.Html"/> carries; plain HTML is returned as it is.
    /// </summary>
    public static string HtmlFromClipboardFormat(string text)
    {
        if (!text.StartsWith("Version:", StringComparison.Ordinal))
        {
            return text;
        }

        int start = HeaderValue(text, "StartHTML:");
        int end = HeaderValue(text, "EndHTML:");
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        if (start < 0 || start > bytes.Length)
        {
            int tag = text.IndexOf('<');
            return tag >= 0 ? text[tag..] : text;
        }

        if (end < start || end > bytes.Length)
        {
            end = bytes.Length;
        }

        return Encoding.UTF8.GetString(bytes, start, end - start);
    }

    /// <summary>Wraps HTML in the Windows HTML clipboard format, the whole document being the fragment unless it has fragment markers.</summary>
    public static string HtmlToClipboardFormat(string html)
    {
        const string StartMarker = "<!--StartFragment-->";
        const string EndMarker = "<!--EndFragment-->";
        if (!html.Contains(StartMarker, StringComparison.Ordinal))
        {
            int body = html.IndexOf("<body", StringComparison.OrdinalIgnoreCase);
            int bodyEnd = body >= 0 ? html.IndexOf('>', body) : -1;
            int close = html.LastIndexOf("</body", StringComparison.OrdinalIgnoreCase);
            if (body >= 0 && bodyEnd > body && close > bodyEnd)
            {
                html = html[..(bodyEnd + 1)] + StartMarker + html[(bodyEnd + 1)..close] + EndMarker + html[close..];
            }
            else
            {
                html = "<html><body>" + StartMarker + html + EndMarker + "</body></html>";
            }
        }

        const string Header = "Version:0.9\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";
        int headerLength = string.Format(Globalization.CultureInfo.InvariantCulture, Header, 0, 0, 0, 0).Length;
        int startFragment = headerLength + Encoding.UTF8.GetByteCount(html[..(html.IndexOf(StartMarker, StringComparison.Ordinal) + StartMarker.Length)]);
        int endFragment = headerLength + Encoding.UTF8.GetByteCount(html[..html.IndexOf(EndMarker, StringComparison.Ordinal)]);
        int endHtml = headerLength + Encoding.UTF8.GetByteCount(html);
        return string.Format(Globalization.CultureInfo.InvariantCulture, Header, headerLength, endHtml, startFragment, endFragment) + html;
    }

    private static int HeaderValue(string text, string name)
    {
        int index = text.IndexOf(name, StringComparison.Ordinal);
        if (index < 0)
        {
            return -1;
        }

        index += name.Length;
        int end = index;
        while (end < text.Length && char.IsAsciiDigit(text[end]))
        {
            end++;
        }

        return int.TryParse(text.AsSpan(index, end - index), out int value) ? value : -1;
    }
}
