// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform.Win32.Interop;
using static System.Windows.Forms.Platform.Win32.Interop.Win32Const;

namespace System.Windows.Forms.Platform.Win32;

// The window procedure: non-client area, sizing and DPI, mouse, keyboard, IME.
internal sealed unsafe partial class Win32Window
{
    private bool _trackingLeave;
    private bool _trackingNonClientLeave;
    private bool _mouseInMaximizeButton;
    private bool _coreCapture;
    private bool _autoCapture;
    private MouseButtons _buttonsDown;
    private char _pendingHighSurrogate;
    private bool _textInputEnabled = true;
    private Rectangle _caret;

    /// <summary>Attaches the HWND during CreateWindowEx (the first messages arrive before it returns).</summary>
    internal void Attach(nint hwnd) => _hwnd = hwnd;

    internal nint WndProc(nint hwnd, uint message, nint wParam, nint lParam)
    {
        if (message == Platform.SurfaceOffsetMessage && message != 0)
        {
            // Native children placed in surface coordinates (the WebView2 view) ask where the client area starts in it.
            return Win32Mapping.MakeLParam(_margin.Left, _margin.Top);
        }

        switch (message)
        {
            case WM_NCCALCSIZE:
                // The whole window is the client area (also when maximized: the managed chrome paints the invisible
                // border that Windows places outside the monitor, like the native frame).
                return 0;

            case WM_NCACTIVATE:
                // lParam = -1: no repaint of a (nonexistent) non-client area.
                return User32.DefWindowProc(hwnd, message, wParam, -1);

            case WM_NCPAINT:
                return 0;

            case WM_ERASEBKGND:
                return 1;

            case WM_PAINT:
                OnPaint();
                return 0;

            case WM_NCHITTEST:
                return OnNcHitTest(lParam);

            case WM_SETCURSOR:
                if (Win32Mapping.LoWord(lParam) == HTCLIENT && wParam == hwnd)
                {
                    User32.SetCursor(_cursor);
                    return 1;
                }

                break;

            case WM_MOUSEACTIVATE:
                if (IsPopup)
                {
                    return MA_NOACTIVATE;
                }

                break;

            case WM_ACTIVATE:
                {
                    bool active = Win32Mapping.LoWord(wParam) != WA_INACTIVE;
                    if (!IsPopup)
                    {
                        Platform.Notify(this, sink => sink.OnActivated(active));
                    }

                    break;
                }

            case WM_CLOSE:
                Platform.Notify(this, sink => sink.OnCloseRequested());
                return 0;

            case WM_GETMINMAXINFO:
                OnGetMinMaxInfo((MINMAXINFO*)lParam);
                return 0;

            case WM_WINDOWPOSCHANGING:
                OnWindowPosChanging((WINDOWPOS*)lParam);
                break;

            case WM_SHOWWINDOW:
                if (lParam == 0)
                {
                    if (!_inOwnerShowWindow)
                    {
                        _hiddenWithOwner = false;
                    }

                    break;
                }

                // Windows hides or shows an owned window with its owner (minimized, restored). DefWindowProc does it, maybe
                // with a ShowWindow that sends this message again with lParam = 0.
                _hiddenWithOwner = wParam == 0;
                _inOwnerShowWindow = true;
                try
                {
                    return User32.DefWindowProc(hwnd, message, wParam, lParam);
                }
                finally
                {
                    _inOwnerShowWindow = false;
                }

            case WM_WINDOWPOSCHANGED:
                UpdateClientSize();
                OnNativeVisibilityChanged(((WINDOWPOS*)lParam)->flags);
                break;

            case WM_GETDPISCALEDSIZE:
                {
                    // The size at the new DPI keeps the logical size (the default would scale the physical size); the
                    // window is the visible frame, without the margin at the new scale.
                    float newScale = Win32Screens.ScaleOf((uint)(long)wParam);
                    SIZE* size = (SIZE*)lParam;
                    Size window = _clientSize.IsEmpty ? new Size(size->cx, size->cy) : _clientSize;
                    Size logical = DesktopScaling.ToLogicalSize(new Size(window.Width + _margin.Horizontal, window.Height + _margin.Vertical), _scale);
                    Size device = DesktopScaling.ToNativeSize(logical, newScale);
                    Padding margin = MarginFor(logical, newScale, maximized: User32.IsZoomed(hwnd) != 0);
                    size->cx = Math.Max(1, device.Width - margin.Horizontal);
                    size->cy = Math.Max(1, device.Height - margin.Vertical);
                    return 1;
                }

            case WM_DPICHANGED:
                OnDpiChanged(Win32Mapping.HiWord(wParam), (RECT*)lParam);
                return 0;

            // Mouse
            case WM_MOUSEMOVE:
                OnMouseMove(Win32Mapping.GetPoint(lParam));
                return 0;

            case WM_LBUTTONDOWN:
            case WM_LBUTTONUP:
            case WM_LBUTTONDBLCLK:
            case WM_RBUTTONDOWN:
            case WM_RBUTTONUP:
            case WM_RBUTTONDBLCLK:
            case WM_MBUTTONDOWN:
            case WM_MBUTTONUP:
            case WM_MBUTTONDBLCLK:
                OnMouseButton(message, wParam, Win32Mapping.GetPoint(lParam));
                return 0;

            case WM_XBUTTONDOWN:
            case WM_XBUTTONUP:
            case WM_XBUTTONDBLCLK:
                OnMouseButton(message, wParam, Win32Mapping.GetPoint(lParam));
                return 1;

            case WM_MOUSEWHEEL:
            case WM_MOUSEHWHEEL:
                OnMouseWheel(message == WM_MOUSEHWHEEL, wParam, lParam);
                return 0;

            case WM_MOUSELEAVE:
                _trackingLeave = false;
                if (User32.GetCapture() != hwnd && !_mouseInMaximizeButton)
                {
                    Platform.Notify(this, sink => sink.OnMouseLeave());
                }

                return 0;

            case WM_NCMOUSELEAVE:
                _trackingNonClientLeave = false;
                if (_mouseInMaximizeButton)
                {
                    _mouseInMaximizeButton = false;
                    Platform.Notify(this, sink => sink.OnMouseLeave());
                }

                break;

            // The maximize button answers HTMAXBUTTON (Windows 11 snap layouts) but stays a managed button: its
            // non-client mouse messages are delivered as client ones and never reach DefWindowProc. The same for the
            // minimize and close buttons of a WindowChrome (HTMINBUTTON, HTCLOSE: theme buttons or controls).
            case WM_NCMOUSEMOVE:
            case WM_NCLBUTTONDOWN:
            case WM_NCLBUTTONUP:
            case WM_NCLBUTTONDBLCLK:
            case WM_NCRBUTTONDOWN:
            case WM_NCRBUTTONUP:
            case WM_NCRBUTTONDBLCLK:
                if (Win32Mapping.IsManagedCaptionButton((int)wParam))
                {
                    OnMaximizeButtonMouse(message, lParam);
                    return 0;
                }

                if (_mouseInMaximizeButton)
                {
                    _mouseInMaximizeButton = false;
                    Platform.Notify(this, sink => sink.OnMouseLeave());
                }

                break;

            case WM_CAPTURECHANGED:
                if (lParam != hwnd)
                {
                    // Lost to another window (Alt+Tab, a system modal loop): the buttons are not ours any more.
                    _autoCapture = false;
                    _coreCapture = false;
                    _buttonsDown = MouseButtons.None;
                }

                break;

            // Keyboard
            case WM_KEYDOWN:
            case WM_SYSKEYDOWN:
                {
                    int vk = (int)(long)wParam;
                    OnKey(vk, down: true, lParam);
                    if (message == WM_SYSKEYDOWN && Win32Mapping.SysKeyGoesToDefault(vk))
                    {
                        break;
                    }

                    return 0;
                }

            case WM_KEYUP:
            case WM_SYSKEYUP:
                // Not to DefWindowProc: a released Alt or F10 would enter the native menu mode (the menus are managed).
                OnKey((int)(long)wParam, down: false, lParam);
                return 0;

            case WM_CHAR:
                if (Win32Mapping.AccumulateCharacter(ref _pendingHighSurrogate, (char)(long)wParam) is { } text)
                {
                    Platform.Notify(this, sink => sink.OnTextInput(text));
                }

                return 0;

            case WM_UNICHAR:
                if ((long)wParam == 0xFFFF)
                {
                    // UNICODE_NOCHAR: tells the sender that WM_UNICHAR is supported.
                    return 1;
                }

                if (Win32Mapping.FromCodePoint((int)(long)wParam) is { } codePoint)
                {
                    Platform.Notify(this, sink => sink.OnTextInput(codePoint));
                }

                return 0;

            case WM_SYSCHAR:
                // Alt+letter: mnemonics are handled from the key down, Alt+Space too (the managed system menu).
                return 0;

            case WM_DEADCHAR:
            case WM_SYSDEADCHAR:
                return 0;

            case WM_SYSCOMMAND:
                if (((uint)(long)wParam & 0xFFF0) == SC_KEYMENU && lParam == 0)
                {
                    // Alt or F10 alone: the managed menu bar handles them.
                    return 0;
                }

                break;

            // IME
            case WM_IME_SETCONTEXT:
                // The composition is drawn by WinForms-NT (the candidate list stays the IME's).
                return User32.DefWindowProc(hwnd, message, wParam, (nint)((long)lParam & ~(long)ISC_SHOWUICOMPOSITIONWINDOW));

            case WM_IME_STARTCOMPOSITION:
                PlaceImeWindows();
                return 0;

            case WM_IME_COMPOSITION:
                OnImeComposition((uint)(long)lParam);
                return 0;

            case WM_IME_ENDCOMPOSITION:
                Platform.Notify(this, sink => sink.OnTextComposition(string.Empty, 0, 0));
                return 0;

            case WM_IME_CHAR:
                // The result string was delivered by WM_IME_COMPOSITION.
                return 0;

            case WM_DROPFILES:
                OnDropFiles(wParam);
                return 0;

            case WM_GETOBJECT:
                // UI Automation asks for the provider of the window (screen readers, UI tests).
                if (_accessibility is { } accessibility && accessibility.OnGetObject(hwnd, wParam, lParam) is var provider && provider != 0)
                {
                    return provider;
                }

                break;

            case WM_DESTROY:
                // Also when Windows destroys the window with its owner: OLE must let go of the drop target first.
                if (_dropTarget != 0)
                {
                    Ole32.RevokeDragDrop(hwnd);
                }

                break;

            case WM_NCDESTROY:
                {
                    nint result = User32.DefWindowProc(hwnd, message, wParam, lParam);
                    OnDestroyed();
                    return result;
                }
        }

        return User32.DefWindowProc(hwnd, message, wParam, lParam);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Non-client area, sizing, DPI
    // ---------------------------------------------------------------------------------------------------------

    private nint OnNcHitTest(nint lParam)
    {
        if (_options.Kind == PlatformWindowKind.Tooltip)
        {
            return HTTRANSPARENT;
        }

        Point location = ScreenToLogicalClient(Win32Mapping.GetPoint(lParam));
        int hit = Win32Mapping.ToNativeHitTest(Sink.HitTest(location));
        if (Win32Mapping.IsManagedCaptionButton(hit) && IsPopup)
        {
            hit = HTCLIENT;
        }

        return hit;
    }

    private void OnGetMinMaxInfo(MINMAXINFO* info)
    {
        // The minimum and maximum sizes are the form's: the window is its visible frame, without the margin.
        if (!_minimumSize.IsEmpty)
        {
            Size min = DesktopScaling.ToNativeSize(_minimumSize, _scale);
            Padding margin = MarginFor(_minimumSize, _scale, maximized: false);
            info->ptMinTrackSize = new POINT(Math.Max(1, min.Width - margin.Horizontal), Math.Max(1, min.Height - margin.Vertical));
        }
        else if (!_options.Resizable)
        {
            // Windows applies its minimum tracking size (SM_CXMINTRACK) to captioned windows, also in SetWindowPos:
            // small fixed windows keep the size WinForms-NT gives them.
            info->ptMinTrackSize = new POINT(1, 1);
        }

        if (!_maximumSize.IsEmpty)
        {
            Size logical = new(
                _maximumSize.Width > 0 ? _maximumSize.Width : int.MaxValue / 4,
                _maximumSize.Height > 0 ? _maximumSize.Height : int.MaxValue / 4);
            Size max = DesktopScaling.ToNativeSize(logical, _scale);
            Padding margin = _maximumSize.Width > 0 && _maximumSize.Height > 0 ? MarginFor(logical, _scale, maximized: false) : _margin;
            info->ptMaxTrackSize = new POINT(Math.Max(1, max.Width - margin.Horizontal), Math.Max(1, max.Height - margin.Vertical));
        }
    }

    /// <summary>
    ///  Reports the new bounds and state and, when the window was shown or hidden by a native call that WinForms-NT did
    ///  not make (ShowWindow from another process), the visibility. <see cref="Show"/> and <see cref="Hide"/> set
    ///  <see cref="_visible"/> before their call, so they are not reported. WM_SHOWWINDOW is not enough: Windows does not
    ///  send it when a maximized window is shown with SW_RESTORE or SW_SHOWNORMAL.
    /// </summary>
    private void OnNativeVisibilityChanged(uint flags)
    {
        bool visible = (flags & SWP_SHOWWINDOW) != 0;
        bool changed = !IsPopup && (flags & (SWP_SHOWWINDOW | SWP_HIDEWINDOW)) != 0 && visible != _visible
            && (visible || !_hiddenWithOwner);
        if (changed)
        {
            _visible = visible;
        }

        // The state first: a VisibleChanged handler reads the WindowState of the window as it is shown.
        Platform.Notify(this, _ => ReportBoundsAndState());
        if (changed)
        {
            Platform.Notify(this, sink => sink.OnVisibilityChanged(visible));
        }
    }

    private void OnWindowPosChanging(WINDOWPOS* position)
    {
        // Keep the device size on the grid of the logical sizes while the user resizes, so that the back buffer
        // (logical size times the scale, rounded up) has exactly the size of the form: the window is its visible
        // frame, whose margin depends on the size by a pixel at 1.25, 1.5 and 1.75.
        if ((position->flags & SWP_NOSIZE) != 0 || _scale == 1f || _hwnd == 0 || User32.IsZoomed(_hwnd) != 0 || User32.IsIconic(_hwnd) != 0)
        {
            return;
        }

        // The margin of the size it gets, not _margin: restored from maximized, _margin is still the maximized one (none).
        Size proposed = new(position->cx, position->cy);
        if (MarginFor(_bounds.Size, _scale, maximized: false) == Padding.Empty)
        {
            Size snapped = Win32Screens.Snap(proposed, _scale);
            position->cx = snapped.Width;
            position->cy = snapped.Height;
            return;
        }

        // Restored: the visible frame of the size it had (two sizes can have the same frame) is on the grid already.
        if (!_normalSize.IsEmpty)
        {
            Padding normalMargin = MarginFor(_normalSize, _scale, maximized: false);
            Size normal = NativeSize(_normalSize);
            if (proposed == new Size(Math.Max(1, normal.Width - normalMargin.Horizontal), Math.Max(1, normal.Height - normalMargin.Vertical)))
            {
                return;
            }
        }

        (Size logical, Padding margin) = FormSizeOf(proposed, maximized: false);
        Size device = NativeSize(logical);
        position->cx = Math.Max(1, device.Width - margin.Horizontal);
        position->cy = Math.Max(1, device.Height - margin.Vertical);
    }

    private void OnDpiChanged(int dpi, RECT* suggested)
    {
        float scale = Win32Screens.ScaleOf((uint)dpi);
        bool changed = scale != _scale;
        _scale = scale;
        Platform.InvalidateLayout();

        // The size is the form's logical size at the new scale. The suggested rectangle has it when the user drags
        // the window to the other monitor (WM_GETDPISCALEDSIZE), but not when SetWindowPos moved it there (another
        // process placing it, an IDE centering a dialog over itself): then it keeps the physical size, and the form
        // would grow or shrink by the ratio of the two scales while its contents stayed at their size.
        int width = suggested->Width;
        int height = suggested->Height;
        if (changed && !_bounds.Size.IsEmpty && User32.IsZoomed(_hwnd) == 0 && User32.IsIconic(_hwnd) == 0)
        {
            Padding margin = MarginFor(_bounds.Size, scale, maximized: false);
            Size device = DesktopScaling.ToNativeSize(_bounds.Size, scale);
            width = Math.Max(1, device.Width - margin.Horizontal);
            height = Math.Max(1, device.Height - margin.Vertical);
        }

        Win32Platform.CallScope call = Platform.EnterCall();
        try
        {
            User32.SetWindowPos(_hwnd, 0, suggested->left, suggested->top, width, height, SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
        }
        finally
        {
            call.Dispose();
        }

        UpdateClientSize();
        if (changed)
        {
            // The new scale, the bounds, then a frame at once: the back buffer is reallocated at the new scale and
            // presented now. WM_DPICHANGED usually arrives while the user drags the window to the other monitor, inside
            // the modal move loop of Windows, where the idle paint of WinForms-NT does not run: the window kept its
            // new physical size with the old frame (stretched, cropped or partially presented) until the mouse was
            // released. A present of the old surface into the new DIB is also avoided (see Present).
            Platform.Notify(this, sink =>
            {
                sink.OnScaleChanged(scale);
                ReportBoundsAndState();
                sink.OnExposed();
            });
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Mouse
    // ---------------------------------------------------------------------------------------------------------

    private void TrackLeave(bool nonClient)
    {
        if (nonClient ? _trackingNonClientLeave : _trackingLeave)
        {
            return;
        }

        TRACKMOUSEEVENT track = new()
        {
            cbSize = (uint)sizeof(TRACKMOUSEEVENT),
            dwFlags = TME_LEAVE | (nonClient ? TME_NONCLIENT : 0),
            hwndTrack = _hwnd,
        };

        if (User32.TrackMouseEvent(&track) != 0)
        {
            if (nonClient)
            {
                _trackingNonClientLeave = true;
            }
            else
            {
                _trackingLeave = true;
            }
        }
    }

    private void OnMouseMove(Point client)
    {
        TrackLeave(nonClient: false);
        Point surface = ClientToSurface(client);
        Point location = DesktopScaling.ToLogicalPoint(surface.X, surface.Y, _scale);
        Platform.Notify(this, sink => sink.OnMouseMove(location));
    }

    private void OnMouseButton(uint message, nint wParam, Point client)
    {
        MouseButtons button = Win32Mapping.GetButton(message, wParam, out bool down, out int clicks);
        if (button == MouseButtons.None)
        {
            return;
        }

        Point surface = ClientToSurface(client);
        Point location = DesktopScaling.ToLogicalPoint(surface.X, surface.Y, _scale);
        if (down)
        {
            // Like SDL: the window keeps the mouse while a button is down (drags that leave the window).
            _buttonsDown |= button;
            if (User32.GetCapture() != _hwnd)
            {
                User32.SetCapture(_hwnd);
                _autoCapture = true;
            }

            Platform.Notify(this, sink => sink.OnMouseDown(location, button, clicks));
        }
        else
        {
            _buttonsDown &= ~button;
            bool released = false;
            if (_buttonsDown == MouseButtons.None && _autoCapture && !_coreCapture)
            {
                _autoCapture = false;
                User32.ReleaseCapture();
                released = true;
            }

            Platform.Notify(this, sink => sink.OnMouseUp(location, button));
            if (released && !IsMouseOver())
            {
                // The WM_MOUSELEAVE that came while the window had the capture was ignored.
                Platform.Notify(this, sink => sink.OnMouseLeave());
            }
        }
    }

    private void OnMouseWheel(bool horizontal, nint wParam, nint lParam)
    {
        // The wheel messages carry screen coordinates.
        Point location = ScreenToLogicalClient(Win32Mapping.GetPoint(lParam));
        int delta = Win32Mapping.GetWheelDelta(wParam);
        Platform.Notify(this, sink => sink.OnMouseWheel(location, horizontal ? delta : 0, horizontal ? 0 : delta));
    }

    private void OnMaximizeButtonMouse(uint message, nint lParam)
    {
        Point location = ScreenToLogicalClient(Win32Mapping.GetPoint(lParam));
        _mouseInMaximizeButton = true;
        TrackLeave(nonClient: true);
        if (message == WM_NCMOUSEMOVE)
        {
            Platform.Notify(this, sink => sink.OnMouseMove(location));
            return;
        }

        bool right = message is WM_NCRBUTTONDOWN or WM_NCRBUTTONUP or WM_NCRBUTTONDBLCLK;
        bool down = message is not (WM_NCLBUTTONUP or WM_NCRBUTTONUP);
        int clicks = message is WM_NCLBUTTONDBLCLK or WM_NCRBUTTONDBLCLK ? 2 : 1;
        MouseButtons button = right ? MouseButtons.Right : MouseButtons.Left;
        if (down)
        {
            Platform.Notify(this, sink => sink.OnMouseDown(location, button, clicks));
        }
        else
        {
            Platform.Notify(this, sink => sink.OnMouseUp(location, button));
        }
    }

    public void SetMouseCapture(bool capture)
    {
        if (_hwnd == 0)
        {
            return;
        }

        _coreCapture = capture;
        using (Platform.EnterCall())
        {
            if (capture)
            {
                if (User32.GetCapture() != _hwnd)
                {
                    User32.SetCapture(_hwnd);
                }
            }
            else if (User32.GetCapture() == _hwnd && _buttonsDown == MouseButtons.None)
            {
                _autoCapture = false;
                User32.ReleaseCapture();
            }
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Keyboard
    // ---------------------------------------------------------------------------------------------------------

    private void OnKey(int virtualKey, bool down, nint lParam)
    {
        Keys key = Win32Mapping.MapVirtualKey(virtualKey);
        if (key == Keys.None)
        {
            return;
        }

        Keys keyData = key | Platform.GetModifierKeys();
        if (down)
        {
            bool repeat = Win32Mapping.IsRepeat(lParam);
            Platform.Notify(this, sink => sink.OnKeyDown(keyData, repeat));
        }
        else
        {
            Platform.Notify(this, sink => sink.OnKeyUp(keyData));
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Text input and IME
    // ---------------------------------------------------------------------------------------------------------

    public void StartTextInput(Rectangle caret)
    {
        if (_hwnd == 0)
        {
            return;
        }

        if (!_textInputEnabled)
        {
            _textInputEnabled = true;
            Imm32.ImmAssociateContextEx(_hwnd, 0, IACE_DEFAULT);
        }

        if (!caret.IsEmpty)
        {
            _caret = caret;
            PlaceImeWindows();
        }
    }

    public void StopTextInput()
    {
        if (_hwnd != 0 && _textInputEnabled)
        {
            _textInputEnabled = false;

            // No input context: the IME is off for this window.
            Imm32.ImmAssociateContextEx(_hwnd, 0, 0);
        }
    }

    /// <summary>ImmNotifyIME(NI_COMPOSITIONSTR, CPS_COMPLETE): the IME sends the composition as the result string.</summary>
    public void CompleteComposition()
    {
        if (_hwnd == 0 || !_textInputEnabled)
        {
            return;
        }

        using (Platform.EnterCall())
        {
            nint context = Imm32.ImmGetContext(_hwnd);
            if (context != 0)
            {
                Imm32.ImmNotifyIME(context, NI_COMPOSITIONSTR, CPS_COMPLETE, 0);
                Imm32.ImmReleaseContext(_hwnd, context);
            }
        }
    }

    /// <summary>Places the composition and candidate windows of the IME at the caret (SetTextEditing/StartTextInput).</summary>
    private void PlaceImeWindows()
    {
        if (_caret.IsEmpty)
        {
            return;
        }

        nint context = Imm32.ImmGetContext(_hwnd);
        if (context == 0)
        {
            return;
        }

        try
        {
            // The caret in pixels of the client area: the surface's, without the margin left of and above the window.
            Rectangle caret = DesktopScaling.ToNativeRectangle(_caret, _scale);
            caret.Offset(-_margin.Left, -_margin.Top);
            COMPOSITIONFORM composition = new()
            {
                dwStyle = CFS_POINT,
                ptCurrentPos = new POINT(caret.X, caret.Y),
                rcArea = RECT.From(caret),
            };
            Imm32.ImmSetCompositionWindow(context, &composition);

            // The candidate list below the caret, never over it.
            CANDIDATEFORM candidate = new()
            {
                dwIndex = 0,
                dwStyle = CFS_EXCLUDE,
                ptCurrentPos = new POINT(caret.X, caret.Bottom),
                rcArea = RECT.From(caret),
            };
            Imm32.ImmSetCandidateWindow(context, &candidate);
        }
        finally
        {
            Imm32.ImmReleaseContext(_hwnd, context);
        }
    }

    private void OnImeComposition(uint flags)
    {
        nint context = Imm32.ImmGetContext(_hwnd);
        if (context == 0)
        {
            return;
        }

        try
        {
            if ((flags & GCS_RESULTSTR) != 0 && ReadCompositionString(context, GCS_RESULTSTR) is { Length: > 0 } result)
            {
                Platform.Notify(this, sink =>
                {
                    sink.OnTextComposition(string.Empty, 0, 0);
                    sink.OnTextInput(result);
                });
            }

            if ((flags & GCS_COMPSTR) != 0)
            {
                string composition = ReadCompositionString(context, GCS_COMPSTR) ?? string.Empty;
                int cursor = (flags & GCS_CURSORPOS) != 0 ? Imm32.ImmGetCompositionString(context, GCS_CURSORPOS, null, 0) & 0xFFFF : composition.Length;
                byte[] attributes = [];
                if ((flags & GCS_COMPATTR) != 0)
                {
                    int size = Imm32.ImmGetCompositionString(context, GCS_COMPATTR, null, 0);
                    if (size > 0)
                    {
                        attributes = new byte[size];
                        fixed (byte* a = attributes)
                        {
                            Imm32.ImmGetCompositionString(context, GCS_COMPATTR, a, (uint)size);
                        }
                    }
                }

                (int start, int length) = Win32Mapping.CompositionSelection(attributes, Math.Min(cursor, composition.Length));
                Platform.Notify(this, sink => sink.OnTextComposition(composition, start, length));
            }
        }
        finally
        {
            Imm32.ImmReleaseContext(_hwnd, context);
        }

        PlaceImeWindows();
    }

    private static string? ReadCompositionString(nint context, uint index)
    {
        // The length is in bytes.
        int bytes = Imm32.ImmGetCompositionString(context, index, null, 0);
        if (bytes <= 0)
        {
            return null;
        }

        char[] buffer = new char[bytes / 2];
        fixed (char* b = buffer)
        {
            bytes = Imm32.ImmGetCompositionString(context, index, b, (uint)bytes);
        }

        return bytes > 0 ? new string(buffer, 0, bytes / 2) : null;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Files dropped without OLE
    // ---------------------------------------------------------------------------------------------------------

    private void OnDropFiles(nint drop)
    {
        try
        {
            uint count = Shell32.DragQueryFile(drop, 0xFFFFFFFF, null, 0);
            string[] files = new string[count];
            for (uint i = 0; i < count; i++)
            {
                uint length = Shell32.DragQueryFile(drop, i, null, 0);
                char[] buffer = new char[length + 1];
                fixed (char* b = buffer)
                {
                    Shell32.DragQueryFile(drop, i, b, length + 1);
                }

                files[i] = new string(buffer, 0, (int)length);
            }

            POINT point;
            Shell32.DragQueryPoint(drop, &point);
            Point surface = ClientToSurface(new Point(point.x, point.y));
            Point location = DesktopScaling.ToLogicalPoint(surface.X, surface.Y, _scale);
            if (files.Length > 0)
            {
                Platform.Notify(this, sink => sink.OnFilesDropped(location, files));
            }
        }
        finally
        {
            Shell32.DragFinish(drop);
        }
    }
}
