// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform.Win32.Interop;
using static System.Windows.Forms.Platform.Win32.Interop.Win32Const;

namespace System.Windows.Forms.Platform.Win32;

/// <summary>The platform-neutral mappings of the backend: message parameters, keys, hit tests, cursors, window styles.</summary>
internal static class Win32Mapping
{
    // ---------------------------------------------------------------------------------------------------------
    // Message parameters
    // ---------------------------------------------------------------------------------------------------------

    public static int LoWord(nint value) => (int)((long)value & 0xFFFF);

    public static int HiWord(nint value) => (int)(((long)value >> 16) & 0xFFFF);

    /// <summary>GET_X_LPARAM: the signed low word (coordinates left of or above the window are negative).</summary>
    public static int GetXLParam(nint lParam) => (short)((long)lParam & 0xFFFF);

    /// <summary>GET_Y_LPARAM: the signed high word.</summary>
    public static int GetYLParam(nint lParam) => (short)(((long)lParam >> 16) & 0xFFFF);

    public static Point GetPoint(nint lParam) => new(GetXLParam(lParam), GetYLParam(lParam));

    /// <summary>GET_WHEEL_DELTA_WPARAM: the signed high word of wParam.</summary>
    public static int GetWheelDelta(nint wParam) => (short)(((long)wParam >> 16) & 0xFFFF);

    /// <summary>MAKELPARAM.</summary>
    public static nint MakeLParam(int low, int high) => (nint)(int)((ushort)low | ((uint)(ushort)high << 16));

    // ---------------------------------------------------------------------------------------------------------
    // Mouse
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The button and click count of a mouse button message, or <see cref="MouseButtons.None"/>.</summary>
    /// <returns>The button; <paramref name="down"/> tells a press from a release, <paramref name="clicks"/> is 2 for a double click.</returns>
    public static MouseButtons GetButton(uint message, nint wParam, out bool down, out int clicks)
    {
        down = false;
        clicks = 1;
        switch (message)
        {
            case WM_LBUTTONDOWN:
            case WM_RBUTTONDOWN:
            case WM_MBUTTONDOWN:
            case WM_XBUTTONDOWN:
            case WM_NCLBUTTONDOWN:
                down = true;
                break;
            case WM_LBUTTONDBLCLK:
            case WM_RBUTTONDBLCLK:
            case WM_MBUTTONDBLCLK:
            case WM_XBUTTONDBLCLK:
            case WM_NCLBUTTONDBLCLK:
                down = true;
                clicks = 2;
                break;
        }

        return message switch
        {
            WM_LBUTTONDOWN or WM_LBUTTONUP or WM_LBUTTONDBLCLK or WM_NCLBUTTONDOWN or WM_NCLBUTTONUP or WM_NCLBUTTONDBLCLK => MouseButtons.Left,
            WM_RBUTTONDOWN or WM_RBUTTONUP or WM_RBUTTONDBLCLK => MouseButtons.Right,
            WM_MBUTTONDOWN or WM_MBUTTONUP or WM_MBUTTONDBLCLK => MouseButtons.Middle,

            // HIWORD(wParam) is XBUTTON1 (1) or XBUTTON2 (2).
            WM_XBUTTONDOWN or WM_XBUTTONUP or WM_XBUTTONDBLCLK => HiWord(wParam) == 2 ? MouseButtons.XButton2 : MouseButtons.XButton1,
            _ => MouseButtons.None,
        };
    }

    /// <summary>The OLE key state (MK_*) of the pressed buttons, as in DragEventArgs.KeyState.</summary>
    public static bool AnyButton(uint keyState) => (keyState & (MK_LBUTTON | MK_RBUTTON | MK_MBUTTON)) != 0;

    // ---------------------------------------------------------------------------------------------------------
    // Keyboard
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  The <see cref="Keys"/> code of a WM_KEYDOWN/WM_KEYUP virtual key. <see cref="Keys"/> values are the Windows
    ///  virtual keys, so this is what Windows Forms reports (Shift is <see cref="Keys.ShiftKey"/>, Enter and the keypad
    ///  Enter are both <see cref="Keys.Return"/>...), except the IME and injected-character placeholders
    ///  (VK_PROCESSKEY, VK_PACKET), which carry no key: the text arrives as WM_CHAR or IME composition, and the SDL
    ///  backend does not report them either.
    /// </summary>
    public static Keys MapVirtualKey(int virtualKey) => virtualKey switch
    {
        <= 0 or >= 0xFF => Keys.None,
        VK_PROCESSKEY or VK_PACKET => Keys.None,
        _ => (Keys)virtualKey,
    };

    /// <summary>The modifier flags of the keyboard state.</summary>
    public static Keys Modifiers(bool shift, bool control, bool alt)
        => (shift ? Keys.Shift : Keys.None) | (control ? Keys.Control : Keys.None) | (alt ? Keys.Alt : Keys.None);

    /// <summary>Whether a key message is an auto-repeat (bit 30 of lParam: the key was already down).</summary>
    public static bool IsRepeat(nint lParam) => ((long)lParam & 0x40000000) != 0;

    /// <summary>
    ///  Whether a WM_SYSKEYDOWN goes to DefWindowProc after WinForms-NT saw it. None does: Alt+F4 is closed by
    ///  WinForms-NT itself (NTKeyboard, after ProcessCmdKey and KeyDown could take it), Alt+Space opens the managed
    ///  system menu, and Alt, F10 and Alt+letter go to the managed menu (DefWindowProc would enter the native menu mode).
    /// </summary>
    public static bool SysKeyGoesToDefault(int virtualKey) => false;

    /// <summary>
    ///  Whether a WM_CHAR character is text input. Control characters (Backspace, Tab, Enter, Escape, Ctrl+letter) are
    ///  produced by WinForms-NT itself from the key down (NTKeyboard.GetControlCharacter), as with SDL.
    /// </summary>
    public static bool IsTextCharacter(char c) => c >= 0x20 && c != 0x7F;

    /// <summary>
    ///  Accumulates WM_CHAR UTF-16 units: a high surrogate waits for its low surrogate. Returns the text to deliver, or
    ///  <see langword="null"/>.
    /// </summary>
    public static string? AccumulateCharacter(ref char pendingHighSurrogate, char c)
    {
        if (char.IsHighSurrogate(c))
        {
            pendingHighSurrogate = c;
            return null;
        }

        if (char.IsLowSurrogate(c))
        {
            char high = pendingHighSurrogate;
            pendingHighSurrogate = '\0';
            return high != '\0' ? new string([high, c]) : null;
        }

        pendingHighSurrogate = '\0';
        return IsTextCharacter(c) ? c.ToString() : null;
    }

    /// <summary>The text of a WM_UNICHAR code point (UTF-32), or <see langword="null"/>.</summary>
    public static string? FromCodePoint(int codePoint)
        => codePoint is >= 0x20 and <= 0x10FFFF and not 0x7F and not (>= 0xD800 and <= 0xDFFF) ? char.ConvertFromUtf32(codePoint) : null;

    /// <summary>
    ///  The selection of an IME composition: the target clause (ATTR_TARGET_CONVERTED or ATTR_TARGET_NOTCONVERTED in the
    ///  GCS_COMPATTR attributes, one byte per character), or the cursor with no selection.
    /// </summary>
    public static (int Start, int Length) CompositionSelection(ReadOnlySpan<byte> attributes, int cursor)
    {
        int start = -1;
        int end = -1;
        for (int i = 0; i < attributes.Length; i++)
        {
            if (attributes[i] is ATTR_TARGET_CONVERTED or ATTR_TARGET_NOTCONVERTED)
            {
                if (start < 0)
                {
                    start = i;
                }

                end = i + 1;
            }
        }

        return start >= 0 ? (start, end - start) : (Math.Max(0, cursor), 0);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Hit test, cursors
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The WM_NCHITTEST code of a WinForms-NT hit test.</summary>
    public static int ToNativeHitTest(PlatformHitTest hit) => hit switch
    {
        PlatformHitTest.Caption => HTCAPTION,
        PlatformHitTest.Left => HTLEFT,
        PlatformHitTest.Right => HTRIGHT,
        PlatformHitTest.Top => HTTOP,
        PlatformHitTest.Bottom => HTBOTTOM,
        PlatformHitTest.TopLeft => HTTOPLEFT,
        PlatformHitTest.TopRight => HTTOPRIGHT,
        PlatformHitTest.BottomLeft => HTBOTTOMLEFT,
        PlatformHitTest.BottomRight => HTBOTTOMRIGHT,
        PlatformHitTest.Transparent => HTTRANSPARENT,
        PlatformHitTest.MaximizeButton => HTMAXBUTTON,
        PlatformHitTest.MinimizeButton => HTMINBUTTON,
        PlatformHitTest.CloseButton => HTCLOSE,
        _ => HTCLIENT,
    };

    /// <summary>
    ///  Whether a WM_NCHITTEST code is a caption button that stays managed (HTMAXBUTTON, and HTMINBUTTON and HTCLOSE of a
    ///  WindowChrome): its non-client mouse messages are delivered to WinForms-NT as client ones, not to DefWindowProc.
    /// </summary>
    public static bool IsManagedCaptionButton(int hit) => hit is HTMAXBUTTON or HTMINBUTTON or HTCLOSE;

    /// <summary>The system cursor (IDC_*) of a cursor shape, 0 for <see cref="PlatformCursorShape.Hidden"/>.</summary>
    public static int ToSystemCursor(PlatformCursorShape shape) => shape switch
    {
        PlatformCursorShape.IBeam => IDC_IBEAM,
        PlatformCursorShape.Wait => IDC_WAIT,
        PlatformCursorShape.AppStarting => IDC_APPSTARTING,
        PlatformCursorShape.Cross => IDC_CROSS,
        PlatformCursorShape.Hand => IDC_HAND,
        PlatformCursorShape.Help => IDC_HELP,
        PlatformCursorShape.No => IDC_NO,
        PlatformCursorShape.SizeAll => IDC_SIZEALL,
        PlatformCursorShape.SizeNESW => IDC_SIZENESW,
        PlatformCursorShape.SizeNS or PlatformCursorShape.HSplit => IDC_SIZENS,
        PlatformCursorShape.SizeNWSE => IDC_SIZENWSE,
        PlatformCursorShape.SizeWE or PlatformCursorShape.VSplit => IDC_SIZEWE,
        PlatformCursorShape.UpArrow => IDC_UPARROW,
        PlatformCursorShape.Hidden => 0,
        _ => IDC_ARROW,
    };

    // ---------------------------------------------------------------------------------------------------------
    // Window styles
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  The styles of the window of a surface. Every window is WS_POPUP: WinForms-NT paints the caption and borders.
    ///  <list type="bullet">
    ///   <item>Forms: WS_SYSMENU and WS_MINIMIZEBOX (taskbar minimize, system menu). Forms with the managed chrome
    ///   (transparent surfaces) add WS_CAPTION (minimize/restore animations, caption double click, Aero Snap of the
    ///   HTCAPTION area) and, when sizable, WS_THICKFRAME and WS_MAXIMIZEBOX (snap resize, maximize to the working
    ///   area with the invisible border outside the monitor, like Windows). WM_NCCALCSIZE makes the whole window the
    ///   client area. Not in the taskbar: WS_EX_TOOLWINDOW (owned forms are never in the taskbar).</item>
    ///   <item>Popups (menus, dropdowns): WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST, owned by the owner form.</item>
    ///   <item>Tooltips: also WS_EX_TRANSPARENT | WS_EX_LAYERED, so that the mouse goes through.</item>
    ///   <item>Transparent surfaces (per-pixel alpha): WS_EX_LAYERED, presented with UpdateLayeredWindow.</item>
    ///  </list>
    /// </summary>
    public static (uint Style, uint ExStyle) GetStyles(PlatformWindowOptions options)
    {
        uint style = WS_POPUP | WS_CLIPCHILDREN;
        uint exStyle = options.Transparent ? WS_EX_LAYERED : 0;
        switch (options.Kind)
        {
            case PlatformWindowKind.Popup:
                exStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST;
                break;
            case PlatformWindowKind.Tooltip:
                exStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST | WS_EX_TRANSPARENT | WS_EX_LAYERED;
                break;
            default:
                style |= WS_SYSMENU | WS_MINIMIZEBOX;
                if (options.Transparent)
                {
                    style |= WS_CAPTION;
                }

                if (options.Resizable)
                {
                    style |= WS_THICKFRAME | WS_MAXIMIZEBOX;
                }

                if (options.TopMost)
                {
                    exStyle |= WS_EX_TOPMOST;
                }

                if (options.Kind == PlatformWindowKind.Normal)
                {
                    exStyle |= options.ShowInTaskbar ? WS_EX_APPWINDOW : WS_EX_TOOLWINDOW;
                }

                break;
        }

        return (style, exStyle);
    }

    /// <summary>How a window presents its surface.</summary>
    /// <param name="normalState">Whether the window is neither maximized nor minimized: only then do its transparent pixels
    /// (the rounded corners) answer the hit test (a maximized window extends past the monitor, its margin must not catch
    /// clicks on a neighbor monitor).</param>
    public static PixelMode GetPixelMode(PlatformWindowOptions options, bool layered, bool normalState = true)
        => !layered ? PixelMode.Opaque
            : normalState && options.Resizable && options.Kind is PlatformWindowKind.Normal or PlatformWindowKind.Owned ? PixelMode.PremultipliedHitTestable
            : PixelMode.Premultiplied;
}
