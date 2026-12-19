// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Generic;
using System.Drawing;
using CoreAnimation;
using Foundation;

namespace System.Windows.Forms.Platform.iOS;

// Touch input: one finger is the left mouse button, except that
//  - a drag on something that scrolls (NTTopLevelWindow.GetTouchPanTarget: lists, grids, scrolled panels, multiline
//    text boxes, the modern controls that scroll on the wheel...) scrolls it, horizontally and vertically, with a
//    fling when the finger is lifted while moving; a tap there is a click (the press is held back until the finger
//    lifts, then the release is delayed a little so that the pressed state shows);
//  - holding still for LongPressMs on something that scrolls starts a mouse drag (Kanban cards, splitters...);
//  - holding still for LongPressMs on a control with a context menu and lifting the finger is a right click (the
//    context menu opens); moving after the long press still drags;
//  - two fingers pinch: the zoom is sent as Ctrl+wheel (OrgChart, Gantt, MapView zoom on Ctrl+wheel).
// Anywhere else the touch is the left button right away (pressed state, drags of thumbs, sliders, maps).
public sealed partial class IOSPlatform
{
    /// <summary>Distance in dp a finger may move before a press becomes a pan.</summary>
    private const float TouchSlop = 8;

    /// <summary>Time a still finger takes to turn into a long press (mouse drag or right click).</summary>
    private const int LongPressMs = 450;

    /// <summary>How long a tap keeps the button pressed, so that the pressed state is visible.</summary>
    private const int TapReleaseDelayMs = 90;

    /// <summary>Pinch scale factor that makes one wheel notch (Ctrl+wheel 120).</summary>
    private const double PinchStep = 0.18; // ln(1.2)

    private enum TouchMode
    {
        None,
        Mouse,          // the touch is the left mouse button
        Pending,        // on a scrollable area: tap, pan or long press?
        Panning,
        LongPress,      // held still on a scrollable area with a context menu: lift = right click, move = drag
        Pinch,
        Ignore,         // until all fingers are lifted
    }

    private TouchMode _touchMode;
    private IOSWindow? _touchWindow;
    private Control? _panTarget;
    private bool _menuOnRelease;            // Mouse mode after a long press on a control with a context menu
    private bool _editMenuOnRelease;        // after a long press on a text box: the system edit menu on release
    private Point _touchDown;               // screen, logical
    private float _touchDownX, _touchDownY, _touchLastX, _touchLastY;
    private float _wheelRestX, _wheelRestY;
    private int _panAxes;                   // 1 = horizontal, 2 = vertical, 3 = both
    private readonly NTVelocityTracker _velocity = new();
    private long _lastTapTime;
    private Point _lastTap;
    private NSTimer? _longPress;
    private CADisplayLink? _fling;          // the display link of the fling in progress
    private int _flingGeneration;           // a fling step of another generation is stale
    private Action? _pendingRelease;
    private NSTimer? _releaseRunnable;
    private double _pinchLastDistance;
    private double _pinchRest;

    /// <summary>A touch event from the view, in points (logical units): queued.</summary>
    internal void OnTouch(IOSTouchSample sample) => Post(() => OnTouchEvent(sample));

    private void OnTouchEvent(IOSTouchSample e)
    {
        // The mouse events made from it (delayed ones too: a tap's release, a long press, a fling) are of its device.
        NTPointerInput.Report(e.Source);
        if (OnDragTouch(e))
        {
            // The finger drives the application's drag (IOSPlatform.DragDrop.cs).
            return;
        }

        float x = e.X;
        float y = e.Y;
        Point screen = new((int)x, (int)y);
        switch (e.Action)
        {
            case IOSTouchAction.Down:
                FlushRelease();
                StopFling();
                CancelLongPress();
                _menuOnRelease = false;
                _editMenuOnRelease = false;
                View.HideEditMenu();
                _touchWindow = HitTest(screen);
                if (_touchWindow is null)
                {
                    _touchMode = TouchMode.None;
                    return;
                }

                _cursor = screen;
                _touchDown = screen;
                _touchDownX = _touchLastX = x;
                _touchDownY = _touchLastY = y;
                _wheelRestX = _wheelRestY = 0;
                _panAxes = 0;
                _velocity.Clear();
                _velocity.Add(e.Time, x, y);
                _downTime = _lastStillTime = e.Time;
                _firstMoveTime = 0;
                _panTarget = _touchWindow.TopLevel?.GetTouchPanTarget(Local(_touchWindow, screen));
                if (_panTarget is not null)
                {
                    _touchMode = TouchMode.Pending;
                }
                else
                {
                    Press(MouseButtons.Left, Clicks(screen, e.Time));
                }

                ScheduleLongPress();
                break;

            case IOSTouchAction.PointerDown:
                // A second finger: pinch to zoom. Whatever the first finger started is abandoned.
                CancelLongPress();
                StopFling();
                if (_touchWindow is not null && e.Pointers >= 2)
                {
                    if (_touchMode == TouchMode.Mouse)
                    {
                        _buttons = MouseButtons.None;
                        _touchWindow.TopLevel?.CancelMouse();
                    }

                    _touchMode = TouchMode.Pinch;
                    _pinchLastDistance = Distance(e);
                    _pinchRest = 0;
                }

                break;

            case IOSTouchAction.PointerUp:
                if (_touchMode == TouchMode.Pinch)
                {
                    _touchMode = TouchMode.Ignore;
                }

                break;

            case IOSTouchAction.Move:
                if (_touchWindow is null || _touchMode is TouchMode.None or TouchMode.Ignore)
                {
                    return;
                }

                if (_touchMode == TouchMode.Pinch)
                {
                    Pinch(e);
                    return;
                }

                _cursor = screen;
                _velocity.Add(e.Time, x, y);

                bool moved = Math.Abs(x - _touchDownX) + Math.Abs(y - _touchDownY) > TouchSlop;
                if (_firstMoveTime == 0)
                {
                    _firstMoveTime = e.Time;
                }

                if (!moved)
                {
                    _lastStillTime = e.Time;
                }

                // The finger stayed still long enough (by the event times: the long-press timer may be late when the
                // UI thread is busy), then moved: a long press, then a drag.
                if (moved && _touchMode == TouchMode.Pending && _longPress is not null && HeldStill(e.Time))
                {
                    CancelLongPress();
                    OnLongPress();
                }

                if (moved)
                {
                    CancelLongPress();
                    _menuOnRelease = false;
                }

                if (_touchMode == TouchMode.Pending && moved)
                {
                    _touchMode = TouchMode.Panning;
                    float dx = Math.Abs(x - _touchDownX);
                    float dy = Math.Abs(y - _touchDownY);
                    _panAxes = dx > dy * 2 ? 1 : dy > dx * 2 ? 2 : 3;
                }
                else if (_touchMode == TouchMode.LongPress && moved)
                {
                    // Moving after a long press drags.
                    Press(MouseButtons.Left, 1);
                }

                if (_touchMode == TouchMode.Mouse)
                {
                    _touchWindow.Sink.OnMouseMove(Local(_touchWindow, screen));
                }
                else if (_touchMode == TouchMode.Panning)
                {
                    Pan(x - _touchLastX, y - _touchLastY);
                }

                _touchLastX = x;
                _touchLastY = y;
                break;

            case IOSTouchAction.Up:
            case IOSTouchAction.Cancel:
                if (e.Action == IOSTouchAction.Up && _touchMode == TouchMode.Pending && _longPress is not null && HeldStill(e.Time)
                    && _touchWindow?.TopLevel?.HasContextMenuAt(Local(_touchWindow, _touchDown)) == true)
                {
                    // A long press whose timer did not run yet (busy UI thread).
                    _touchMode = TouchMode.LongPress;
                }

                CancelLongPress();
                if (e.Action == IOSTouchAction.Up && _touchMode is TouchMode.Pending or TouchMode.Mouse && _touchWindow is not null)
                {
                    OnUserTap(_touchWindow, _touchDown);
                }

                IOSWindow? window = _touchWindow;
                TouchMode mode = _touchMode;
                bool menu = _menuOnRelease;
                bool editMenu = _editMenuOnRelease && mode == TouchMode.Mouse && e.Action == IOSTouchAction.Up;
                _touchMode = TouchMode.None;
                _menuOnRelease = false;
                _editMenuOnRelease = false;
                if (editMenu && window is not null)
                {
                    // After the release placed the caret (or ended the selection) and the tap opened the keyboard.
                    Point at = screen;
                    Post(() => Post(() => Post(() => ShowEditMenuAfterLongPress(at))));
                }

                if (window is null)
                {
                    _touchWindow = null;
                    return;
                }

                _cursor = screen;
                bool up = e.Action == IOSTouchAction.Up;
                if (mode == TouchMode.Pending && up)
                {
                    // A tap on a scrollable area: the press that was held back, and its release a little later.
                    Press(MouseButtons.Left, Clicks(_touchDown, e.Time));
                    Point at = Local(window, _touchDown);
                    ReleaseLater(() =>
                    {
                        _buttons = MouseButtons.None;
                        window.Sink.OnMouseUp(at, MouseButtons.Left);
                        window.Sink.OnMouseLeave();
                    });
                    _touchMode = TouchMode.None;
                    _touchWindow = null;
                    return;
                }

                if (mode == TouchMode.LongPress && up)
                {
                    RightClick(window, _touchDown);
                }
                else if (mode == TouchMode.Mouse)
                {
                    if (menu && up)
                    {
                        // Held still on a control with a context menu: no click, a right click.
                        _buttons = MouseButtons.None;
                        window.TopLevel?.CancelMouse();
                        RightClick(window, _touchDown);
                    }
                    else if (up)
                    {
                        _buttons = MouseButtons.None;
                        window.Sink.OnMouseUp(Local(window, screen), MouseButtons.Left);
                    }
                    else
                    {
                        _buttons = MouseButtons.None;
                        window.TopLevel?.CancelMouse();
                    }
                }
                else if (mode == TouchMode.Panning)
                {
                    // Content pulled past its end springs back instead of flinging (NTOverscroll); a cancelled pan too.
                    if (window.TopLevel?.TouchPanEnd() != true && up)
                    {
                        // From the moves before the lift (the finger may have stopped before it was lifted).
                        (float vx, float vy) = _velocity.Compute(e.Time);
                        StartFling(window, vx, vy, e.Time);
                    }
                }

                // There is no hover on a touch screen: the "mouse" leaves when the finger is lifted.
                window.Sink.OnMouseLeave();
                _touchWindow = null;
                break;
        }
    }

    /// <summary>Presses <paramref name="button"/> at the point where the finger went down.</summary>
    private void Press(MouseButtons button, int clicks)
    {
        if (_touchWindow is null)
        {
            return;
        }

        _touchMode = TouchMode.Mouse;
        Point local = Local(_touchWindow, _touchDown);
        _touchWindow.Sink.OnMouseMove(local);
        _buttons = button;
        _touchWindow.Sink.OnMouseDown(local, button, clicks);
    }

    private void RightClick(IOSWindow window, Point screen)
    {
        Point local = Local(window, screen);
        window.Sink.OnMouseMove(local);
        _buttons = MouseButtons.Right;
        window.Sink.OnMouseDown(local, MouseButtons.Right, 1);
        _buttons = MouseButtons.None;
        window.Sink.OnMouseUp(local, MouseButtons.Right);
    }

    private void ScheduleLongPress(int delay = LongPressMs)
    {
        // Touches are queued in order with the timer's callback: the moves that came before it were processed.
        _longPress = Schedule(delay, () =>
        {
            if (_longPress is not null)
            {
                OnLongPress();
            }
        });
    }

    private long _downTime, _firstMoveTime, _lastStillTime;

    /// <summary>Whether, by the event times, the finger stayed within the slop for <see cref="LongPressMs"/> after it went down.</summary>
    private bool HeldStill(long now)
        => (_firstMoveTime == 0 ? now : _firstMoveTime) - _downTime >= LongPressMs || _lastStillTime - _downTime >= LongPressMs;

    private void OnLongPress()
    {
        _longPress = null;
        if (_touchWindow is null)
        {
            return;
        }

        bool hasMenu = _touchWindow.TopLevel?.HasContextMenuAt(Local(_touchWindow, _touchDown)) == true;
        if (_touchMode == TouchMode.Pending)
        {
            if (hasMenu)
            {
                _touchMode = TouchMode.LongPress;
            }
            else
            {
                // Press and hold, then move: a mouse drag (cards, list items...), a selection in a text box.
                Press(MouseButtons.Left, 1);
                _editMenuOnRelease = IsTextEditorAt(_touchWindow, _touchDown);
            }

            Haptic();
        }
        else if (_touchMode == TouchMode.Mouse && hasMenu)
        {
            _menuOnRelease = true;
            Haptic();
        }
        else if (_touchMode == TouchMode.Mouse && IsTextEditorAt(_touchWindow, _touchDown))
        {
            // A long press in a text box: the selection (dragging) as with a mouse, then the system edit menu.
            _editMenuOnRelease = true;
            Haptic();
        }

        if (_touchMode == TouchMode.Mouse && !hasMenu && !_editMenuOnRelease)
        {
            // A drag source starts its drag now, so that UIKit can lift it.
            ProbeDrag();
        }
    }

    /// <summary>Whether a text box (or the edit field of a combo box) without its own context menu is at <paramref name="screen"/>.</summary>
    private static bool IsTextEditorAt(IOSWindow window, Point screen)
        => window.TopLevel?.HitTest(Local(window, screen), out _) is { Enabled: true } hit
            && hit.ContextMenuStrip is null
            && hit is TextBoxBase or ComboBox { DropDownStyle: not ComboBoxStyle.DropDownList };

    /// <summary>
    ///  Shows the system edit menu for the focused text box (after a long press), with the selection's handles, unless
    ///  <see cref="NativeUI.TextSelection"/> is <see cref="NativeUIMode.Nt"/>.
    /// </summary>
    private void ShowEditMenuAfterLongPress(Point screen)
    {
        if (!WantsSoftKeyboard || NativeUI.TextSelection != NativeUIMode.Native)
        {
            return;
        }

        // The handles of the selection, and the edit menu next to it (NTTouchSelection).
        if (NTWindowManager.FocusedControl is TextBoxBase box)
        {
            NTTouchSelection.Show(box);
            return;
        }

        if (!View.IsFirstResponder)
        {
            ShowKeyboard(reload: true);
        }

        View.ShowEditMenu(new CoreGraphics.CGPoint(screen.X, screen.Y));
    }

    /// <summary>Runs the release of a tap after <see cref="TapReleaseDelayMs"/> (or as soon as the next touch starts).</summary>
    private void ReleaseLater(Action release)
    {
        FlushRelease();
        _pendingRelease = release;
        _releaseRunnable = Schedule(TapReleaseDelayMs, FlushRelease);
    }

    private void FlushRelease()
    {
        if (_pendingRelease is not null)
        {
            // The click runs now: what it focuses was focused by the user.
            _lastUserInput = Environment.TickCount64;
        }

        if (_releaseRunnable is not null)
        {
            _releaseRunnable.Invalidate();
            _releaseRunnable = null;
        }

        Action? release = _pendingRelease;
        _pendingRelease = null;
        release?.Invoke();
    }

    /// <summary>Abandons the touch in progress (the application went to the background).</summary>
    private void CancelTouch()
    {
        CancelLongPress();
        StopFling();
        if (_touchWindow is { } window && _touchMode == TouchMode.Mouse)
        {
            window.TopLevel?.CancelMouse();
        }

        _buttons = MouseButtons.None;
        _touchMode = TouchMode.None;
        _touchWindow = null;
        FlushRelease();
    }

    private static Point Local(IOSWindow window, Point screen) => new(screen.X - window.Bounds.X, screen.Y - window.Bounds.Y);

    // A second tap close in time and place is a double click.
    private int Clicks(Point screen, long time)
    {
        bool second = time - _lastTapTime < Metrics.DoubleClickTime
            && Math.Abs(screen.X - _lastTap.X) <= Metrics.DoubleClickSize.Width
            && Math.Abs(screen.Y - _lastTap.Y) <= Metrics.DoubleClickSize.Height;
        _lastTapTime = second ? 0 : time;
        _lastTap = screen;
        return second ? 2 : 1;
    }

    /// <summary>
    ///  The finger (or a fling, <paramref name="fling"/>) moved by (<paramref name="dx"/>, <paramref name="dy"/>) points: the
    ///  content follows it. Returns whether the movement was taken (false: a fling reached the end, NTOverscroll).
    /// </summary>
    private bool Pan(float dx, float dy, bool fling = false)
    {
        if (_touchWindow?.TopLevel is not { } top || _panTarget is null)
        {
            return false;
        }

        // The wheel turns the other way for vertical deltas (a positive wheel delta scrolls up).
        if ((_panAxes & 1) != 0)
        {
            _wheelRestX -= dx;
        }

        if ((_panAxes & 2) != 0)
        {
            _wheelRestY += dy;
        }

        int deltaX = (int)_wheelRestX;
        int deltaY = (int)_wheelRestY;
        _wheelRestX -= deltaX;
        _wheelRestY -= deltaY;
        return deltaX == 0 && deltaY == 0 || top.TouchPan(_panTarget, Local(_touchWindow, _touchDown), deltaX, deltaY, fling);
    }

    /// <summary>
    ///  The finger was lifted while moving at (<paramref name="vx"/>, <paramref name="vy"/>) points per millisecond at
    ///  <paramref name="upTime"/> (milliseconds of system uptime, the clock of UITouch.timestamp): the content keeps
    ///  moving along the deceleration curve of <see cref="NTFling"/> (with the friction of UIScrollView's normal
    ///  deceleration rate, 0.998 per millisecond), one step per display frame. The steps are driven by a CADisplayLink
    ///  and computed from the target time of the frame, so the motion is evenly paced whatever the refresh rate
    ///  (ProMotion: up to 120 Hz); a 16 ms timer beat against the refresh and made the slow end of a fling choppy.
    /// </summary>
    private void StartFling(IOSWindow window, float vx, float vy, long upTime)
    {
        StopFling();
        if ((_panAxes & 1) == 0)
        {
            vx = 0;
        }

        if ((_panAxes & 2) == 0)
        {
            vy = 0;
        }

        if (Math.Abs(vx) + Math.Abs(vy) < NTFling.MinimumVelocity || _panTarget is null)
        {
            return;
        }

        NTFling fling = new(vx, vy, timeConstant: 500);
        Control target = _panTarget;
        Point down = _touchDown;
        int axes = _panAxes;
        int generation = _flingGeneration;
        double start = -1;
        int pendingX = 0, pendingY = 0;     // the steps of the frames since the queued step ran (main thread)
        bool queued = false;
        CADisplayLink? link = null;
        link = CADisplayLink.Create(() =>
        {
            // Main thread, from the run loop: the step is delivered as an event.
            if (generation != _flingGeneration || link is null)
            {
                return;
            }

            double now = link.TargetTimestamp * 1000;
            if (start < 0)
            {
                // CADisplayLink times and touch times are both seconds of uptime; a first frame implausibly far from the
                // lift (another clock) starts the fling one frame ago.
                start = now - upTime is >= 0 and <= 100 ? upTime : now - (link.TargetTimestamp - link.Timestamp) * 1000;
            }

            double elapsed = now - start;
            (int dx, int dy) = fling.Step(elapsed);
            if (fling.IsFinished(elapsed))
            {
                link.Invalidate();
                link = null;
            }

            if (dx == 0 && dy == 0)
            {
                return;
            }

            // At most one step queued: while it waits behind a paint, the next frames add to it, so steps do not pile
            // up and run back to back before the idle pass (see AndroidPlatform.Touch.cs, FlingCallback).
            pendingX += dx;
            pendingY += dy;
            if (queued)
            {
                return;
            }

            queued = true;
            Post(() =>
            {
                int stepX = pendingX, stepY = pendingY;
                pendingX = pendingY = 0;
                queued = false;
                if (generation != _flingGeneration || !window.Visible || target.IsDisposed)
                {
                    return;
                }

                _touchWindow = window;
                _panTarget = target;
                _touchDown = down;
                _panAxes = axes;
                bool taken = Pan(stepX, stepY, fling: true);
                _touchWindow = null;
                if (!taken && generation == _flingGeneration)
                {
                    // The end: the content bounces (NTOverscroll), the fling stops.
                    StopFling();
                }
            });
        });
        link.AddToRunLoop(NSRunLoop.Main, NSRunLoopMode.Common);
        _fling = link;
    }

    private void StopFling()
    {
        _flingGeneration++;
        if (_fling is not null)
        {
            _fling.Invalidate();
            _fling = null;
        }
    }

    private void CancelLongPress()
    {
        if (_longPress is not null)
        {
            _longPress.Invalidate();
            _longPress = null;
        }
    }

    private static double Distance(IOSTouchSample e) => Math.Sqrt(((e.X2 - e.X) * (e.X2 - e.X)) + ((e.Y2 - e.Y) * (e.Y2 - e.Y)));

    /// <summary>Two fingers moved: each <see cref="PinchStep"/> of zoom is a Ctrl+wheel notch at their midpoint.</summary>
    private void Pinch(IOSTouchSample e)
    {
        if (_touchWindow is null || e.Pointers < 2)
        {
            return;
        }

        double distance = Distance(e);
        if (distance < 1 || _pinchLastDistance < 1)
        {
            _pinchLastDistance = distance;
            return;
        }

        _pinchRest += Math.Log(distance / _pinchLastDistance);
        _pinchLastDistance = distance;
        Point mid = Local(_touchWindow, new Point((int)((e.X + e.X2) / 2), (int)((e.Y + e.Y2) / 2)));
        _cursor = new Point((int)((e.X + e.X2) / 2), (int)((e.Y + e.Y2) / 2));
        while (Math.Abs(_pinchRest) >= PinchStep)
        {
            int notch = _pinchRest > 0 ? 120 : -120;
            _pinchRest -= Math.Sign(_pinchRest) * PinchStep;
            _modifiers = Keys.Control;
            try
            {
                NTTouchInput.PinchNotch(_touchWindow.Sink, mid, notch);
            }
            finally
            {
                _modifiers = Keys.None;
            }
        }
    }

    private IOSWindow? HitTest(Point screen)
    {
        // A captured window gets all input; otherwise the topmost window under the finger.
        IReadOnlyList<IOSWindow> windows = VisibleWindows;
        for (int i = windows.Count - 1; i >= 0; i--)
        {
            if (windows[i].MouseCaptured)
            {
                return windows[i];
            }
        }

        for (int i = windows.Count - 1; i >= 0; i--)
        {
            IOSWindow w = windows[i];
            if (w.Kind != PlatformWindowKind.Tooltip && w.Bounds.Contains(screen))
            {
                return w;
            }
        }

        return null;
    }
}
