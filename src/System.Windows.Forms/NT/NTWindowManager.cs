// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  Application-wide window state that the Windows window manager used to keep: the windows, the keyboard focus,
///  the mouse capture, the current cursor, the active window and the open popups.
/// </summary>
internal static class NTWindowManager
{
    private static readonly List<NTTopLevelWindow> s_windows = [];
    private static readonly HashSet<NTTopLevelWindow> s_pendingPresent = [];
    private static bool s_paintRequested;
    private static Control? s_focused;
    private static Control? s_capture;

    internal static IReadOnlyList<NTTopLevelWindow> Windows => s_windows;

    internal static NTTopLevelWindow? ActiveWindow { get; private set; }

    /// <summary>The control with the keyboard focus.</summary>
    internal static Control? FocusedControl => s_focused is { IsDisposed: false } ? s_focused : null;

    /// <summary>The control with the mouse capture.</summary>
    /// <summary>The control that had the focus before the last focus change (the WPARAM of WM_SETFOCUS).</summary>
    internal static Control? PreviousFocusedControl { get; private set; }

    internal static Control? CaptureControl => s_capture is { IsDisposed: false } ? s_capture : null;

    /// <summary>The popup window (menu, dropdown) that currently receives the keyboard, if any.</summary>
    internal static NTTopLevelWindow? KeyboardPopup { get; set; }

    internal static Cursor? CurrentCursorInternal { get; set; }

    internal static Cursor? CurrentCursor => CurrentCursorInternal ?? Cursors.Default;

    internal static bool CursorHidden { get; private set; }

    internal static bool HasPendingPaint
    {
        get
        {
            if (s_pendingPresent.Count > 0)
            {
                return true;
            }

            foreach (NTTopLevelWindow window in s_windows)
            {
                if (window.HasPendingPaint)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Raised after a mouse button is pressed anywhere in the application (used to close popups).</summary>
    internal static event Action<NTTopLevelWindow, Point>? MouseDownAnywhere;

    internal static void Register(NTTopLevelWindow window) => s_windows.Add(window);

    internal static void Unregister(NTTopLevelWindow window)
    {
        s_windows.Remove(window);
        s_pendingPresent.Remove(window);
        if (ActiveWindow == window)
        {
            ActiveWindow = null;
        }

        if (KeyboardPopup == window)
        {
            KeyboardPopup = null;
        }

        // Nothing here may keep the controls of a closed window in memory.
        if (BelongsTo(s_focused, window))
        {
            s_focused = null;
        }

        if (BelongsTo(PreviousFocusedControl, window))
        {
            PreviousFocusedControl = null;
        }

        if (BelongsTo(s_capture, window))
        {
            s_capture = null;
        }

        ToolTip.NTOnMouseLeave(window);
    }

    private static bool BelongsTo(Control? control, NTTopLevelWindow window)
    {
        if (control is null)
        {
            return false;
        }

        // By the root: a form that closes has let go of its window (NTTopLevel) before it is unregistered.
        Control root = control;
        while (root.ParentInternal is { } parent)
        {
            root = parent;
        }

        return control.IsDisposed || root == window.Root;
    }

    internal static void RequestPaint()
    {
        if (!s_paintRequested)
        {
            s_paintRequested = true;
            if (!NTDispatcher.IsUIThread)
            {
                NTPlatform.Current.Wakeup();
            }
        }
    }

    internal static void RequestPresent(NTTopLevelWindow window)
    {
        s_pendingPresent.Add(window);
        RequestPaint();
    }

    /// <summary>Paints every window that has an invalid area (the equivalent of WM_PAINT processing).</summary>
    internal static void LayoutAndPaintAll()
    {
        s_paintRequested = false;

        // Native child views (web views) follow their controls after layout and scrolling.
        NTWebViewSite.SyncPlacements();
        if (s_pendingPresent.Count > 0)
        {
            NTTopLevelWindow[] present = [.. s_pendingPresent];
            s_pendingPresent.Clear();
            foreach (NTTopLevelWindow window in present)
            {
                window.PresentAll();
            }
        }

        for (int i = 0; i < s_windows.Count; i++)
        {
            NTTopLevelWindow window = s_windows[i];
            if (window.HasPendingPaint)
            {
                Application.InvokeWithExceptionHandling(window.Paint);
            }
        }

        NTAccessibility.OnIdle();

        // Idle: the pre-painted scroll margin of the control being scrolled, a few bands at a time.
        if (NTScrollLayer.HasIdleWork && !HasPendingPaint && !NTDispatcher.HasPendingWork)
        {
            Application.InvokeWithExceptionHandling(NTScrollLayer.PaintIdle);
        }
    }

    internal static void SetCurrentCursor(Cursor? cursor)
    {
        CurrentCursorInternal = cursor;
        foreach (NTTopLevelWindow window in s_windows)
        {
            window.SetCursor(cursor ?? Cursors.Default);
        }
    }

    internal static void SetCursorHidden(bool hidden)
    {
        CursorHidden = hidden;
        SetCurrentCursor(CurrentCursorInternal);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Capture
    // ---------------------------------------------------------------------------------------------------------

    internal static void SetCapture(Control? control)
    {
        Control? old = CaptureControl;
        if (old == control)
        {
            return;
        }

        s_capture = control;
        old?.NTTopLevel?.Window.SetMouseCapture(false);
        control?.NTTopLevel?.Window.SetMouseCapture(true);
        if (old is not null && !old.IsDisposed)
        {
            old.NTOnCaptureLost();
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Focus and activation
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Moves the keyboard focus to <paramref name="control"/> (or removes it with <see langword="null"/>), raising
    ///  the LostFocus/GotFocus sequence. Returns <see langword="false"/> when a handler moved the focus elsewhere.
    /// </summary>
    internal static void SetFocus(Control? control)
    {
        Control? old = FocusedControl;
        if (old == control)
        {
            return;
        }

        s_focused = control;
        PreviousFocusedControl = old;
        NTAccessibility.OnFocusChanged(old, control);
        if (control?.NTTopLevel is { } window)
        {
            window.LastFocused = control;
        }

        if (old is not null && !old.IsDisposed)
        {
            old.NTOnKillFocus();
        }

        // A LostFocus handler may have moved the focus already.
        if (s_focused != control || control is null || control.IsDisposed)
        {
            return;
        }

        control.NTOnSetFocus();
    }

    internal static void OnWindowActivated(NTTopLevelWindow window)
    {
        NTTopLevelWindow? previous = ActiveWindow;
        ActiveWindow = window;
        if (previous is not null && previous != window && !previous.IsDisposed)
        {
            previous.SetActive(false);
            previous.Root.NTOnActivated(false);
        }

        window.Root.NTOnActivated(true);

        // Restore the focus inside the window, as Windows does for the active window.
        if (FocusedControl?.NTTopLevel != window && ActiveWindow == window)
        {
            Control? restore = window.LastFocused;
            if (restore is not null && !restore.IsDisposed && restore.NTTopLevel == window && restore.CanFocus)
            {
                restore.Focus();
            }
            else
            {
                window.Root.NTOnFocusEnteredWindow();
            }
        }
    }

    internal static void OnWindowDeactivated(NTTopLevelWindow window)
    {
        if (ActiveWindow == window)
        {
            ActiveWindow = null;
        }

        if (FocusedControl?.NTTopLevel == window)
        {
            SetFocus(null);
        }

        window.Root.NTOnActivated(false);
        NTPopupManager.OnWindowDeactivated(window);
    }

    internal static void OnMouseDownAnywhere(NTTopLevelWindow window, Point location) => MouseDownAnywhere?.Invoke(window, location);

    internal static void OnBlockedClick(NTTopLevelWindow window)
    {
        // Bring the modal form to the front, like Windows does when clicking a disabled owner.
        for (int i = s_windows.Count - 1; i >= 0; i--)
        {
            NTTopLevelWindow candidate = s_windows[i];
            if (!candidate.ModalBlocked && candidate.Window.Visible && candidate.Root.NTCanActivate)
            {
                candidate.Window.Activate();
                NTPlatform.Current.Beep();
                return;
            }
        }
    }

    /// <summary>Finds the window that contains <paramref name="screenPoint"/>, top-most first.</summary>
    internal static NTTopLevelWindow? WindowFromPoint(Point screenPoint)
    {
        for (int i = s_windows.Count - 1; i >= 0; i--)
        {
            NTTopLevelWindow window = s_windows[i];
            if (window.Window.Visible && window.Window.Bounds.Contains(screenPoint))
            {
                return window;
            }
        }

        return null;
    }
}
