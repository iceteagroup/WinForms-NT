// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Generic;
using System.Drawing;
using AFeedback = Android.Views.FeedbackConstants;
using ARunnable = Java.Lang.Runnable;
using AChoreographer = Android.Views.Choreographer;
using MotionEvent = Android.Views.MotionEvent;
using MotionEventActions = Android.Views.MotionEventActions;
using MotionEventToolType = Android.Views.MotionEventToolType;

namespace System.Windows.Forms.Platform.Android;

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
public sealed partial class AndroidPlatform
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
    private AndroidWindow? _touchWindow;
    private Control? _panTarget;
    private bool _menuOnRelease;            // Mouse mode after a long press on a control with a context menu
    private Point _touchDown;               // screen, logical
    private float _touchDownX, _touchDownY, _touchLastX, _touchLastY;
    private float _wheelRestX, _wheelRestY;
    private int _panAxes;                   // 1 = horizontal, 2 = vertical, 3 = both
    private readonly NTVelocityTracker _velocity = new();
    private long _lastTapTime;
    private Point _lastTap;
    private ARunnable? _longPress;
    private FlingCallback? _fling;          // the frame callback of the fling in progress (main thread)
    private int _flingGeneration;           // UI thread: a fling step of another generation is stale
    private Action? _pendingRelease;
    private ARunnable? _releaseRunnable;
    private double _pinchLastDistance;
    private double _pinchRest;

    /// <summary>A touch event from the view, in view pixels: converted to logical units and queued.</summary>
    internal void OnTouch(MotionEvent e)
    {
        float density = Density;
        TouchSample sample = new(
            e.ActionMasked,
            e.GetX(0) / density,
            e.GetY(0) / density,
            e.PointerCount,
            e.PointerCount > 1 ? e.GetX(1) / density : 0,
            e.PointerCount > 1 ? e.GetY(1) / density : 0,
            e.EventTime,
            e.GetToolType(0) switch
            {
                MotionEventToolType.Stylus or MotionEventToolType.Eraser => PointerSource.Pen,
                MotionEventToolType.Mouse => PointerSource.Mouse,
                _ => PointerSource.Touch,
            });
        Post(() => OnTouch(sample));
    }

    private readonly record struct TouchSample(MotionEventActions Action, float X, float Y, int Pointers, float X2, float Y2, long Time, PointerSource Source);

    private void OnTouch(TouchSample e)
    {
        // The mouse events made from it (delayed ones too: a tap's release, a long press, a fling) are of its device.
        NTPointerInput.Report(e.Source);
        if (IsDraggingOut)
        {
            // The finger drives Android's drag (AndroidPlatform.DragDrop.cs).
            return;
        }

        float x = e.X;
        float y = e.Y;
        Point screen = new((int)x, (int)y);
        switch (e.Action)
        {
            case MotionEventActions.Down:
                FlushRelease();
                StopFling();
                CancelLongPress();
                _menuOnRelease = false;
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

                _longPressRetries = 0;
                ScheduleLongPress();
                break;

            case MotionEventActions.PointerDown:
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

            case MotionEventActions.PointerUp:
                if (_touchMode == TouchMode.Pinch)
                {
                    _touchMode = TouchMode.Ignore;
                }

                break;

            case MotionEventActions.Move:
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
                    BeginScrollStats();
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

            case MotionEventActions.Up:
            case MotionEventActions.Cancel:
                if (e.Action == MotionEventActions.Up && _touchMode == TouchMode.Pending && _longPress is not null && HeldStill(e.Time)
                    && _touchWindow?.TopLevel?.HasContextMenuAt(Local(_touchWindow, _touchDown)) == true)
                {
                    // A long press whose timer did not run yet (busy UI thread).
                    _touchMode = TouchMode.LongPress;
                }

                CancelLongPress();
                if (e.Action == MotionEventActions.Up && _touchMode is TouchMode.Pending or TouchMode.Mouse && _touchWindow is not null)
                {
                    OnUserTap(_touchWindow, _touchDown);
                }

                AndroidWindow? window = _touchWindow;
                TouchMode mode = _touchMode;
                bool menu = _menuOnRelease;
                _touchMode = TouchMode.None;
                _menuOnRelease = false;
                if (window is null)
                {
                    _touchWindow = null;
                    return;
                }

                _cursor = screen;
                bool up = e.Action == MotionEventActions.Up;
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

                if (_fling is null)
                {
                    // No fling: the scroll ends with the finger.
                    EndScrollStats();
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

    private void RightClick(AndroidWindow window, Point screen)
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
        _longPressDue = global::Android.OS.SystemClock.UptimeMillis() + delay;
        _longPress = new ARunnable(() =>
        {
            // When the main thread was busy (painting), the timer may run before touch moves that are still queued:
            // wait for them (input is delivered at the next frame) before deciding that the finger stayed still.
            long late = global::Android.OS.SystemClock.UptimeMillis() - _longPressDue;
            if (late > 50 && _longPressRetries++ < 10)
            {
                ScheduleLongPress(34);
                return;
            }

            Post(OnLongPress);
        });
        _handler.PostDelayed(_longPress, delay);
    }

    private long _longPressDue;
    private long _downTime, _firstMoveTime, _lastStillTime;

    /// <summary>Whether, by the event times, the finger stayed within the slop for <see cref="LongPressMs"/> after it went down.</summary>
    private bool HeldStill(long now)
        => (_firstMoveTime == 0 ? now : _firstMoveTime) - _downTime >= LongPressMs || _lastStillTime - _downTime >= LongPressMs;

    private int _longPressRetries;

    private void OnLongPress()
    {
        _longPress = null;
        _longPressRetries = 0;
        if (_touchWindow is null)
        {
            return;
        }

        bool hasMenu = _touchWindow.TopLevel?.HasContextMenuAt(Local(_touchWindow, _touchDown)) == true;

        // A long press in a text box: the word is selected, with handles and Android's text toolbar (NTTouchSelection).
        if (!hasMenu && _touchMode is TouchMode.Pending or TouchMode.Mouse && NativeUI.TextSelection == NativeUIMode.Native
            && TextBoxAt(_touchWindow, _touchDown) is { } box)
        {
            if (_touchMode == TouchMode.Mouse)
            {
                _buttons = MouseButtons.None;
                _touchWindow.TopLevel?.CancelMouse();
            }

            _touchMode = TouchMode.Ignore;
            NTTouchSelection.BeginAt(box, box.PointToClient(_touchDown));
            Haptic(AFeedback.LongPress);
            return;
        }

        if (_touchMode == TouchMode.Pending)
        {
            if (hasMenu)
            {
                _touchMode = TouchMode.LongPress;
            }
            else
            {
                // Press and hold, then move: a mouse drag (cards, list items...).
                Press(MouseButtons.Left, 1);
            }

            Haptic(AFeedback.LongPress);
        }
        else if (_touchMode == TouchMode.Mouse && hasMenu)
        {
            _menuOnRelease = true;
            Haptic(AFeedback.LongPress);
        }
    }

    /// <summary>Runs the release of a tap after <see cref="TapReleaseDelayMs"/> (or as soon as the next touch starts).</summary>
    private void ReleaseLater(Action release)
    {
        FlushRelease();
        _pendingRelease = release;
        _releaseRunnable = new ARunnable(() => Post(FlushRelease));
        _handler.PostDelayed(_releaseRunnable, TapReleaseDelayMs);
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
            _handler.RemoveCallbacks(_releaseRunnable);
            _releaseRunnable = null;
        }

        Action? release = _pendingRelease;
        _pendingRelease = null;
        release?.Invoke();
    }

    /// <summary>Abandons the touch in progress (the activity is paused).</summary>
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

    /// <summary>The enabled text box (without a context menu of its own) at <paramref name="screen"/>, if any.</summary>
    private static TextBoxBase? TextBoxAt(AndroidWindow window, Point screen)
        => window.TopLevel?.HitTest(Local(window, screen), out _) is TextBoxBase { Enabled: true, ContextMenuStrip: null } box ? box : null;

    private static Point Local(AndroidWindow window, Point screen) => new(screen.X - window.Bounds.X, screen.Y - window.Bounds.Y);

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
    ///  The finger (or a fling, <paramref name="fling"/>) moved by (<paramref name="dx"/>, <paramref name="dy"/>) dp: the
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
        if (deltaX == 0 && deltaY == 0)
        {
            return true;
        }

        long start = Diagnostics.Stopwatch.GetTimestamp();
        bool taken = top.TouchPan(_panTarget, Local(_touchWindow, _touchDown), deltaX, deltaY, fling);
        RecordPanWork(Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        return taken;
    }

    /// <summary>
    ///  The finger was lifted while moving at (<paramref name="vx"/>, <paramref name="vy"/>) dp per millisecond at
    ///  <paramref name="upTime"/> (uptime milliseconds): the content keeps moving along the deceleration curve of
    ///  <see cref="NTFling"/>, one step per display frame. The steps are driven by Choreographer frame callbacks (vsync,
    ///  whatever the refresh rate) and computed from the frame time, so the motion is evenly paced even when a callback
    ///  runs late; a timer of 16 ms beat against the refresh (60, 90 or 120 Hz) and made the slow end of a fling choppy.
    /// </summary>
    private void StartFling(AndroidWindow window, float vx, float vy, long upTime)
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

        NTFling fling = new(vx, vy);
        Control target = _panTarget;
        Point down = _touchDown;
        int axes = _panAxes;
        int generation = _flingGeneration;
        FlingCallback callback = new(this, fling, upTime, (dx, dy, finished) =>
        {
            // UI thread.
            if (generation != _flingGeneration || !window.Visible || target.IsDisposed)
            {
                return;
            }

            if (finished)
            {
                // The curve ended (the frame callback stopped): the fling is over.
                _fling = null;
                EndScrollStats();
                return;
            }

            _touchWindow = window;
            _panTarget = target;
            _touchDown = down;
            _panAxes = axes;
            bool taken = Pan(dx, dy, fling: true);
            _touchWindow = null;
            if (!taken)
            {
                // The end: the content bounces (NTOverscroll), the fling stops.
                StopFling();
            }
        });
        _fling = callback;
        RunOnMainThread(callback.Start);
    }

    private void StopFling()
    {
        // UI thread: steps already queued are dropped, the frame callback stops at its next frame.
        _flingGeneration++;
        if (_fling is { } fling)
        {
            fling.Cancel();
            _fling = null;
            EndScrollStats();
        }
    }

    /// <summary>The frame callback of a fling: on the main thread, at every vsync, posts the step of that frame to the UI thread.</summary>
    private sealed class FlingCallback : Java.Lang.Object, AChoreographer.IFrameCallback
    {
        private readonly AndroidPlatform _platform;
        private readonly NTFling _fling;
        private readonly long _upTime;
        private readonly Action<float, float, bool> _step;
        private long _startNanos = -1;
        private volatile bool _cancelled;

        // The steps of the frames whose step is still queued to the UI thread (main thread adds, UI thread takes).
        private readonly object _lock = new();
        private int _pendingX, _pendingY;
        private bool _queued;

        internal FlingCallback(AndroidPlatform platform, NTFling fling, long upTime, Action<float, float, bool> step)
        {
            _platform = platform;
            _fling = fling;
            _upTime = upTime;
            _step = step;
        }

        internal void Cancel() => _cancelled = true;

        /// <summary>Main thread.</summary>
        internal void Start()
        {
            if (!_cancelled)
            {
                AChoreographer.Instance!.PostFrameCallback(this);
            }
        }

        public void DoFrame(long frameTimeNanos)
        {
            if (_cancelled)
            {
                return;
            }

            if (_startNanos < 0)
            {
                // The fling starts when the finger was lifted (frame times and event times are both uptime, on the
                // monotonic clock); a first frame implausibly far from it (another clock) starts it one frame ago.
                long sinceUp = (frameTimeNanos / 1_000_000) - _upTime;
                _startNanos = sinceUp is >= 0 and <= 100 ? _upTime * 1_000_000 : frameTimeNanos - 16_000_000;
            }

            double elapsed = (frameTimeNanos - _startNanos) / 1_000_000.0;
            (int dx, int dy) = _fling.Step(elapsed);
            if (dx != 0 || dy != 0)
            {
                // At most one step queued to the UI thread: while it waits, the next frames add to it. Posting a step per
                // frame let steps pile up behind a busy UI thread and run back to back before its idle pass, so each
                // step painted the strip uncovered by the previous one inside the scroll (the slow way, without the
                // scroll layer) and frames were presented late (measured on a Galaxy S22+: 51 -> 90 fps).
                bool post;
                lock (_lock)
                {
                    _pendingX += dx;
                    _pendingY += dy;
                    post = !_queued;
                    _queued = true;
                }

                if (post)
                {
                    _platform.Post(RunStep);
                }
            }

            if (!_fling.IsFinished(elapsed))
            {
                AChoreographer.Instance!.PostFrameCallback(this);
            }
            else
            {
                _platform.Post(() => _step(0, 0, true));
            }
        }

        /// <summary>UI thread: scrolls by the steps of the frames since the last one.</summary>
        private void RunStep()
        {
            int dx, dy;
            lock (_lock)
            {
                dx = _pendingX;
                dy = _pendingY;
                _pendingX = _pendingY = 0;
            }

            try
            {
                if (dx != 0 || dy != 0)
                {
                    _step(dx, dy, false);
                }
            }
            finally
            {
                // Released after the step: frames that come meanwhile post the next step, which is then delivered after
                // this one's paint and present (the idle pass), not before it.
                lock (_lock)
                {
                    _queued = false;
                }
            }
        }
    }

    private void CancelLongPress()
    {
        if (_longPress is not null)
        {
            _handler.RemoveCallbacks(_longPress);
            _longPress = null;
        }
    }

    private static double Distance(TouchSample e) => Math.Sqrt(((e.X2 - e.X) * (e.X2 - e.X)) + ((e.Y2 - e.Y) * (e.Y2 - e.Y)));

    /// <summary>Two fingers moved: each <see cref="PinchStep"/> of zoom is a Ctrl+wheel notch at their midpoint.</summary>
    private void Pinch(TouchSample e)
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

    private AndroidWindow? HitTest(Point screen)
    {
        // A captured window gets all input; otherwise the topmost window under the finger.
        IReadOnlyList<AndroidWindow> windows = VisibleWindows;
        for (int i = windows.Count - 1; i >= 0; i--)
        {
            if (windows[i].MouseCaptured)
            {
                return windows[i];
            }
        }

        for (int i = windows.Count - 1; i >= 0; i--)
        {
            AndroidWindow w = windows[i];
            if (w.Kind != PlatformWindowKind.Tooltip && w.Bounds.Contains(screen))
            {
                return w;
            }
        }

        return null;
    }
}
