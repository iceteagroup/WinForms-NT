// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// Services for touch backends (Android, iOS, the browser): they turn fingers into mouse, wheel and right-button events, and need to
// know what is under a finger before deciding (a drag on a list scrolls it, a drag on a scroll bar thumb or a splitter
// moves it).
internal sealed partial class NTTopLevelWindow
{
    /// <summary>
    ///  The control that a finger dragged from <paramref name="location"/> (window coordinates) should scroll: the
    ///  control under the point or the nearest of its parents that scrolls (<see cref="Control.NTTouchScrolls"/>), or
    ///  <see langword="null"/> when the drag should be a mouse drag (nothing scrolls there, or the finger is on
    ///  something that is dragged: a scroll bar, a track bar, a splitter).
    /// </summary>
    internal Control? GetTouchPanTarget(Point location)
    {
        if (IsDisposed || ModalBlocked || HitTest(location, out _) is not { } hit)
        {
            return null;
        }

        for (Control? c = hit; c is not null; c = c.ParentInternal)
        {
            if (c.NTIsTouchDragged || (c == hit && c is SplitContainer))
            {
                return null;
            }

            // A control that refreshes when pulled is panned even when it cannot scroll (a short list).
            if (c.NTCanReceiveMouse && (c.NTTouchScrolls || c.NTPullToRefresh))
            {
                return c;
            }
        }

        return null;
    }

    /// <summary>
    ///  Scrolls by a finger movement. <paramref name="deltaX"/> and <paramref name="deltaY"/> are wheel deltas, one
    ///  unit per logical pixel, with the wheel conventions: a positive <paramref name="deltaY"/> scrolls towards the
    ///  top (the finger moved down), a positive <paramref name="deltaX"/> towards the right (the finger moved left).
    ///  Each axis goes through <see cref="ScrollChain"/> from <paramref name="target"/>: to the nearest control, the
    ///  target or one of its parents, that can still scroll on that axis in that direction, so that a list at its
    ///  end passes the movement to the panel or page around it (scroll chaining, as on the web and native mobile
    ///  platforms), and a control that does not scroll on an axis never blocks its parents on that axis. Controls that
    ///  scroll by lines (<see cref="Control.NTTouchLineHeight"/>) get whole lines as the finger covers them.
    /// </summary>
    /// <returns>
    ///  Whether the movement was taken: scrolled, or taken by the overscroll (<see cref="NTOverscroll"/>). A fling
    ///  (<paramref name="fling"/>) whose step was not taken has reached the end: its backend stops it, the content bounces.
    /// </returns>
    internal bool TouchPan(Control target, Point location, int deltaX, int deltaY, bool fling = false)
    {
        using NTPointerInput.DispatchScope pointer = NTPointerInput.Dispatch();
        if (IsDisposed || ModalBlocked || target.IsDisposed || target.NTTopLevel != this)
        {
            return false;
        }

        // The scrolled control gets a pre-painted scroll margin (NTScrollLayer) while the finger drives it.
        using NTScrollLayer.TouchPanScope touch = NTScrollLayer.BeginTouchPan();
        bool taken = false;
        if (deltaY != 0)
        {
            taken |= PanAxis(target, location, vertical: true, deltaY, fling);
        }

        if (deltaX != 0)
        {
            taken |= PanAxis(target, location, vertical: false, deltaX, fling);
        }

        return taken;
    }

    /// <summary>
    ///  One axis of <see cref="TouchPan"/>: a pull past the end is taken back first; what is left scrolls the chain; what
    ///  no control takes pulls the content past its end (or, for a fling, bounces it).
    /// </summary>
    private bool PanAxis(Control target, Point location, bool vertical, int delta, bool fling)
    {
        // The content's movement: a positive vertical wheel delta (the finger moved down) moves it down, a positive
        // horizontal one (the finger moved left) moves it left.
        float shift = vertical ? delta : -delta;
        if (!fling)
        {
            float left = NTOverscroll.TakeMovement(this, vertical, shift);
            if (left == 0)
            {
                return true;
            }

            delta = (int)(vertical ? left : -left);
            shift = left;
            if (delta == 0)
            {
                return true;
            }
        }

        bool taken = vertical ? ScrollChain(target, location, 0, delta, touch: true) : ScrollChain(target, location, delta, 0, touch: true);
        if (taken)
        {
            if (fling)
            {
                _lastFlingStep = Environment.TickCount64;
            }

            return true;
        }

        bool forward = vertical ? delta < 0 : delta > 0;
        if (fling)
        {
            long now = Environment.TickCount64;
            double elapsed = _lastFlingStep > 0 && now - _lastFlingStep is > 0 and < 100 ? now - _lastFlingStep : 16;
            NTOverscroll.Bounce(this, target, vertical, forward, shift / elapsed);
            _lastFlingStep = 0;
            return false;
        }

        NTOverscroll.Pull(this, target, vertical, forward, shift);
        return NTOverscroll.Current is not null;
    }

    // The time of the last fling step taken (Environment.TickCount64), for the speed of a fling that reaches the end.
    private long _lastFlingStep;

    /// <summary>
    ///  The finger that panned was lifted (or the pan was cancelled): content pulled past its end springs back. Returns
    ///  whether it was pulled; the backend then starts no fling.
    /// </summary>
    internal bool TouchPanEnd() => NTOverscroll.Release(this);

    /// <summary>
    ///  The wheel with scroll chaining (the browser backend, where a page scrolls this way): as
    ///  <see cref="Platform.IPlatformWindowSink.OnMouseWheel"/> (the control under the mouse, message filters), but each axis
    ///  goes to the nearest control that can still scroll that way (<see cref="ScrollChain"/>), so a list scrolled to
    ///  its end passes the wheel to the panel or page around it. The desktop backends keep the Windows Forms behaviour
    ///  (the control under the mouse takes the wheel, at its end too).
    /// </summary>
    internal void ChainedMouseWheel(Point location, int deltaX, int deltaY)
    {
        using NTPointerInput.DispatchScope pointer = NTPointerInput.Dispatch();
        if (IsDisposed || ModalBlocked || HitTest(location, out _) is not { } target)
        {
            return;
        }

        if (Application.FilterMouseMessage(deltaY != 0 ? Message.WM_MOUSEWHEEL : Message.WM_MOUSEHWHEEL, target, target.NTSurfaceToClient(location), 0))
        {
            return;
        }

        if (deltaY != 0)
        {
            ScrollChain(target, location, 0, deltaY, touch: false);
        }

        if (deltaX != 0)
        {
            ScrollChain(target, location, deltaX, 0, touch: false);
        }
    }

    // Pixels of a finger movement not yet delivered to a control that scrolls by lines (NTTouchLineHeight).
    private static WeakReference<Control>? s_lineRestControl;
    private static bool s_lineRestVertical;
    private static int s_lineRest;

    /// <summary>
    ///  Delivers one axis of a wheel or touch movement (only one of <paramref name="deltaX"/>, <paramref name="deltaY"/>
    ///  is not zero) to <paramref name="start"/> or the nearest of its parents that takes it: controls that cannot
    ///  scroll further that way (<see cref="Control.NTCanScrollFurther"/> is <see langword="false"/>) are skipped; the
    ///  others get the wheel event, and the first that handles it ends the walk (a control that does not say, like a
    ///  custom control with a wheel handler, gets it as before and passes it on when it does not handle it). Returns
    ///  whether a control took the movement.
    /// </summary>
    internal static bool ScrollChain(Control start, Point location, int deltaX, int deltaY, bool touch)
    {
        bool vertical = deltaY != 0;
        int delta = vertical ? deltaY : deltaX;
        if (delta == 0)
        {
            return false;
        }

        // A negative vertical wheel delta scrolls down, a positive horizontal one to the right: towards the end.
        bool forward = vertical ? delta < 0 : delta > 0;
        bool wasTouch = t_touchMovement;
        t_touchMovement = touch;
        try
        {
            return ScrollChainCore(start, location, vertical, delta, forward, touch);
        }
        finally
        {
            t_touchMovement = wasTouch;
        }
    }

    [ThreadStatic]
    private static bool t_touchMovement;

    /// <summary>
    ///  Whether the wheel event a control receives, or the scroll chaining question it answers
    ///  (<see cref="Control.NTCanScrollFurther"/>), comes from a finger moving (<see cref="TouchPan"/>) rather than a
    ///  wheel or touchpad: a control that turns the vertical wheel into sideways scrolling lets a vertical swipe pass
    ///  to the page.
    /// </summary>
    internal static bool IsTouchMovement => t_touchMovement;

    private static bool ScrollChainCore(Control start, Point location, bool vertical, int delta, bool forward, bool touch)
    {
        for (Control? c = start; c is not null; c = c.ParentInternal)
        {
            if (!c.NTCanReceiveMouse || c.IsDisposed)
            {
                continue;
            }

            bool? can = c.NTCanScrollFurtherAt(c.NTSurfaceToClient(location), vertical, forward);
            if (can == false)
            {
                continue;
            }

            int units = delta;
            int line = touch && can == true ? c.NTTouchLineHeight(vertical) : 0;
            if (line > 0)
            {
                units = TouchLines(c, vertical, delta, line);
                if (units == 0)
                {
                    // Less than a line so far: kept for the next movement.
                    return true;
                }
            }

            Point client = c.NTSurfaceToClient(location);
            if (vertical ? c.NTOnMouseWheel(client, 0, units) : c.NTOnMouseWheel(client, units, 0))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///  The wheel units for <paramref name="pixels"/> of a finger on a control that scrolls by lines of
    ///  <paramref name="line"/> pixels: whole lines (<c>120 / MouseWheelScrollLines</c> units each), the rest kept for
    ///  the next movement on the same control and axis.
    /// </summary>
    private static int TouchLines(Control control, bool vertical, int pixels, int line)
    {
        if (s_lineRestControl is null || !s_lineRestControl.TryGetTarget(out Control? previous) || previous != control || s_lineRestVertical != vertical
            || Math.Sign(s_lineRest) == -Math.Sign(pixels))
        {
            s_lineRestControl = new WeakReference<Control>(control);
            s_lineRestVertical = vertical;
            s_lineRest = 0;
        }

        s_lineRest += pixels;
        int lines = s_lineRest / line;
        s_lineRest -= lines * line;
        int wheelLines = SystemInformation.MouseWheelScrollLines;
        return lines * (120 / (wheelLines is > 0 and <= 120 ? wheelLines : 3));
    }

    /// <summary>
    ///  Whether a tap at <paramref name="location"/> lands on a text editor (<see cref="Control.NTAcceptsTextEditing"/>:
    ///  an enabled, writable text box, an editable combo box...): browsers open their on-screen keyboard only while the
    ///  page handles the user's tap, so the browser backend decides when the finger goes down.
    /// </summary>
    internal bool AcceptsTextEditingAt(Point location)
        => !IsDisposed && !ModalBlocked && HitTest(location, out _) is { } hit
            && (hit.NTAcceptsTextEditing || hit.ParentInternal is { NTAcceptsTextEditing: true });

    /// <summary>
    ///  Whether a long press at <paramref name="location"/> should be a right click: the control under the point or
    ///  one of its parents has a <see cref="Control.ContextMenuStrip"/>, or shows a menu of its own on a right click.
    /// </summary>
    internal bool HasContextMenuAt(Point location)
    {
        if (IsDisposed || ModalBlocked || HitTest(location, out _) is not { } hit)
        {
            return false;
        }

        for (Control? c = hit; c is not null; c = c.ParentInternal)
        {
            if (c.ContextMenuStrip is not null || c.NTHasBuiltInContextMenu)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///  WM_CANCELMODE: abandons the mouse press in progress (a touch that turned into a scroll or a long press): the
    ///  control with the capture loses it, so a button pops up without raising Click.
    /// </summary>
    internal void CancelMouse()
    {
        if (NTWindowManager.CaptureControl is { } capture && capture.NTTopLevel == this)
        {
            capture.Capture = false;
        }

        ((Platform.IPlatformWindowSink)this).OnMouseLeave();
    }
}
