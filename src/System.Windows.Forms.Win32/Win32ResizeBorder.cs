// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform.Win32.Interop;
using static System.Windows.Forms.Platform.Win32.Interop.Win32Const;

namespace System.Windows.Forms.Platform.Win32;

/// <summary>
///  The invisible resize border of a sizable window: three windows over the invisible margin of the form's chrome, at
///  the left, the right and the bottom of the HWND, which only covers the visible frame (<see cref="Win32Window"/>).
///  They resize the window from just outside its border, as the invisible border of a native window does.
/// </summary>
/// <remarks>
///  The windows are owned by the HWND (they stay above it, without overlapping it, and Windows hides them with it when
///  it is minimized and destroys them with it), never activated, out of the taskbar and Alt+Tab, layered with a
///  constant alpha of 1 (invisible, but they get the mouse: the margin's pixels of alpha 1 did the same).
///  <list type="bullet">
///   <item>WM_NCHITTEST answers the form's own hit test at that point (<see cref="IPlatformWindowSink.HitTest"/>: the
///   resize edges and corners of the margin, which also follow a <see cref="WindowChrome"/>'s resize border).</item>
///   <item>A press (and a double click) is sent to the HWND as a press on its own border: DefWindowProc runs the sizing
///   loop of Windows on the window itself; the window is activated first, as a press on a native border activates it.</item>
///   <item>DefWindowProc shows the cursor of the edge (WM_SETCURSOR with the hit test code).</item>
///  </list>
/// </remarks>
internal sealed unsafe class Win32ResizeBorder : IDisposable
{
    private readonly Win32Window _window;
    private readonly nint[] _hwnds = new nint[3];
    private readonly Rectangle[] _placed = new Rectangle[3];
    private bool _shown;

    internal Win32ResizeBorder(Win32Window window) => _window = window;

    /// <summary>The windows of the border (left, right, bottom), 0 before they are needed or after they are gone.</summary>
    internal IReadOnlyList<nint> Handles => _hwnds;

    /// <summary>
    ///  The rectangles (physical screen pixels) of the left, right and bottom parts of the margin around a window of
    ///  <paramref name="window"/>: the left and right parts are as high as the form (the bottom corners are theirs).
    /// </summary>
    internal static Rectangle[] Layout(Rectangle window, Padding margin) =>
    [
        new Rectangle(window.Left - margin.Left, window.Top - margin.Top, margin.Left, window.Height + margin.Vertical),
        new Rectangle(window.Right, window.Top - margin.Top, margin.Right, window.Height + margin.Vertical),
        new Rectangle(window.Left, window.Bottom, window.Width, margin.Bottom),
    ];

    /// <summary>
    ///  Places the border around the HWND at <paramref name="window"/> (physical screen pixels) over its
    ///  <paramref name="margin"/>, and shows it, or hides it.
    /// </summary>
    internal void Update(Rectangle window, Padding margin, bool show)
    {
        if (!show)
        {
            Hide();
            return;
        }

        Rectangle[] parts = Layout(window, margin);
        for (int i = 0; i < parts.Length; i++)
        {
            Rectangle part = parts[i];
            if (part.Width <= 0 || part.Height <= 0)
            {
                if (_hwnds[i] != 0 && _shown)
                {
                    User32.ShowWindow(_hwnds[i], SW_HIDE);
                }

                _placed[i] = Rectangle.Empty;
                continue;
            }

            if (_hwnds[i] == 0 || User32.IsWindow(_hwnds[i]) == 0)
            {
                _hwnds[i] = _window.Platform.CreateResizeBorderWindow(this, _window.Hwnd);
                _placed[i] = Rectangle.Empty;
                if (_hwnds[i] == 0)
                {
                    continue;
                }
            }

            bool visible = User32.IsWindowVisible(_hwnds[i]) != 0;
            if (_placed[i] == part && visible)
            {
                continue;
            }

            if (visible)
            {
                User32.SetWindowPos(_hwnds[i], 0, part.X, part.Y, part.Width, part.Height, SWP_NOZORDER | SWP_NOOWNERZORDER | SWP_NOACTIVATE);
            }
            else
            {
                // Shown just above the owner: under its other owned windows (dialogs over the edge of the form keep
                // their clicks), as owned windows always stay above their owner.
                nint above = User32.GetWindow(_window.Hwnd, GW_HWNDPREV);
                uint keep = above == _hwnds[i] ? SWP_NOZORDER : 0;
                User32.SetWindowPos(_hwnds[i], above == 0 ? HWND_TOP : above, part.X, part.Y, part.Width, part.Height, keep | SWP_NOOWNERZORDER | SWP_NOACTIVATE | SWP_SHOWWINDOW);
            }

            _placed[i] = part;
        }

        _shown = true;
    }

    internal void Hide()
    {
        if (!_shown)
        {
            return;
        }

        _shown = false;
        foreach (nint hwnd in _hwnds)
        {
            if (hwnd != 0)
            {
                User32.ShowWindow(hwnd, SW_HIDE);
            }
        }
    }

    internal nint WndProc(nint hwnd, uint message, nint wParam, nint lParam)
    {
        switch (message)
        {
            case WM_NCHITTEST:
                return HitTest(Win32Mapping.GetPoint(lParam));

            case WM_MOUSEACTIVATE:
                return MA_NOACTIVATE;

            case WM_NCLBUTTONDOWN:
            case WM_NCLBUTTONDBLCLK:
                if (IsResizeEdge((int)wParam))
                {
                    _window.BeginResizeFromBorder(message, wParam, lParam);
                    return 0;
                }

                break;

            case WM_ERASEBKGND:
                return 1;

            case WM_PAINT:
                {
                    // Nothing to draw: the window is invisible (constant alpha 1).
                    PAINTSTRUCT paint;
                    User32.BeginPaint(hwnd, &paint);
                    User32.EndPaint(hwnd, &paint);
                    return 0;
                }

            case WM_NCDESTROY:
                _window.Platform.UnregisterResizeBorderWindow(hwnd);
                for (int i = 0; i < _hwnds.Length; i++)
                {
                    if (_hwnds[i] == hwnd)
                    {
                        _hwnds[i] = 0;
                        _placed[i] = Rectangle.Empty;
                    }
                }

                break;
        }

        return User32.DefWindowProc(hwnd, message, wParam, lParam);
    }

    /// <summary>The form's hit test at a physical screen point of the margin: a resize edge or corner, else transparent.</summary>
    private nint HitTest(Point screen)
    {
        int hit = Win32Mapping.ToNativeHitTest(_window.Sink.HitTest(_window.ScreenToLogicalClient(screen)));
        return IsResizeEdge(hit) ? hit : HTTRANSPARENT;
    }

    /// <summary>HTLEFT to HTBOTTOMRIGHT: the edges and corners of a sizing border.</summary>
    internal static bool IsResizeEdge(int hit) => hit is >= HTLEFT and <= HTBOTTOMRIGHT;

    public void Dispose()
    {
        for (int i = 0; i < _hwnds.Length; i++)
        {
            nint hwnd = _hwnds[i];
            _hwnds[i] = 0;
            if (hwnd != 0 && User32.IsWindow(hwnd) != 0)
            {
                User32.DestroyWindow(hwnd);
            }

            _window.Platform.UnregisterResizeBorderWindow(hwnd);
        }

        _shown = false;
    }
}
