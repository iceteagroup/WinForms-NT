// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>A window that touch input goes to (<see cref="NTTouchInput"/>): a backend's window, or a stand-in in the tests.</summary>
internal interface INTTouchWindow
{
    IPlatformWindowSink Sink { get; }

    bool IsClosed { get; }

    bool Visible { get; }

    /// <summary>The "mouse" is at <paramref name="position"/> (window coordinates, logical units): it enters if it was not there.</summary>
    void PointerEnter(PointF position);

    void PointerMotion(PointF position);

    void PointerButton(PointF position, MouseButtons button, bool down, int clicks);

    /// <summary>The finger was lifted: there is no hover on a touch screen, the "mouse" leaves.</summary>
    void PointerLeave();
}

/// <summary>
///  Fingers turned into the input of Windows Forms, the same on every touch backend (docs/TOUCH-GESTURES.md, phase 2;
///  docs/ARCHITECTURE.md, "Touch and on-screen keyboards"). The backends give the raw fingers (<see cref="Down"/>,
///  <see cref="Move"/>, <see cref="Up"/>, <see cref="Cancel"/>); the first finger is the pointer:
///  <list type="bullet">
///   <item>a drag on something that scrolls (<see cref="NTTopLevelWindow.GetTouchPanTarget"/>: lists, grids, scrolled
///   panels) scrolls it through <see cref="NTTopLevelWindow.TouchPan"/>, a lift while moving flings it
///   (<see cref="NTFling"/>, or the steps of a fling run elsewhere: <see cref="FlingStep"/>), content pulled past its end
///   springs back (<see cref="NTOverscroll"/>); a tap there is a click (the press is held back until the finger lifts),
///   a second tap close in time and place a double click;</item>
///   <item>holding still for <see cref="LongPressMs"/> there, then moving, is a mouse drag; holding still and lifting on
///   a control with a context menu is a right click;</item>
///   <item>anywhere else (buttons, thumbs, the caption and borders of a form) the finger is the left mouse button right
///   away;</item>
///   <item>a second finger pinches: each <see cref="PinchStep"/> of zoom is a Ctrl+wheel notch at the fingers' midpoint
///   (OrgChart, Gantt, MapView zoom with it); what the first finger started is abandoned.</item>
///  </list>
///  Before that translation the gestures are raised on the controls (docs/TOUCH-GESTURES.md, "Recognition"):
///  <see cref="Control.LongPress"/> while a finger is held, <see cref="Control.Pan"/> when it moves past the slop,
///  <see cref="Control.Swipe"/> at a quick lift that scrolled nothing, <see cref="Control.Pinch"/> and
///  <see cref="Control.Rotate"/> for two fingers, <see cref="Form.EdgeSwipe"/> from the edge of the screen, and the raw
///  <see cref="Control.TouchDown"/>, <see cref="Control.TouchMove"/>, <see cref="Control.TouchUp"/>. A control that sets
///  Handled in the Began phase takes the gesture: it is not translated.
///  Times are milliseconds on one clock (the platform's event times); positions are window coordinates in logical units.
/// </summary>
internal sealed class NTTouchInput(Func<PlatformMetrics> metrics, Action<MouseButtons> setButtons, Action<Keys>? setModifiers = null)
{
    /// <summary>Distance in logical units a finger may move before a press becomes a pan.</summary>
    internal const float TouchSlop = 8;

    /// <summary>Time a still finger takes to turn into a long press (mouse drag or right click).</summary>
    internal const int LongPressMs = 450;

    /// <summary>The change of the fingers' distance (its logarithm) that makes one Ctrl+wheel notch: a factor of 1.2.</summary>
    internal const double PinchStep = 0.18;

    /// <summary>The change of the distance between two fingers (logical units) that makes a pinch.</summary>
    internal const float PinchSlop = 8;

    /// <summary>The turn of the line between two fingers (degrees) that makes a rotation, when their distance did not change.</summary>
    internal const float RotateSlop = 10;

    /// <summary>A swipe: at least this speed at the lift (logical pixels per millisecond)...</summary>
    internal const float SwipeMinVelocity = 0.3f;

    /// <summary>...at least this distance on its axis...</summary>
    internal const float SwipeMinDistance = 30;

    /// <summary>...at most this long from the finger down...</summary>
    internal const int SwipeMaxTime = 400;

    /// <summary>...and within 30 degrees of its axis (the tangent).</summary>
    private const float SwipeMaxSlant = 0.577f;

    /// <summary>A swipe that starts this close to the left or right edge of the screen is an edge swipe (<see cref="Form.EdgeSwipe"/>).</summary>
    internal const int EdgeWidth = 20;

    private enum TouchMode
    {
        None,
        Mouse,      // the finger is the left mouse button
        Pending,    // on something that scrolls: a tap, a pan or a long press?
        Panning,
        Pinching,   // two fingers
        Ignore,     // a finger of a pinch is still down: nothing until all are lifted
        Raw,        // a TouchDown handler took the touch: its events only, until every finger is lifted
        OwnPan,     // a Pan handler took the movement
        OwnLongPress, // a LongPress handler took the press
        Edge,       // from the edge of the screen, to a form with an EdgeSwipe handler: a swipe at the lift, or nothing
    }

    private readonly NTVelocityTracker _velocity = new();
    private TouchMode _mode;
    private INTTouchWindow? _window;
    private int _finger = -1;
    private int _second = -1;
    private PointF _secondAt;
    private Control? _panTarget;
    private PointF _down;
    private PointF _last;
    private double _downTime;
    private double _firstMoveTime;
    private double _lastStillTime;
    private float _restX;
    private float _restY;
    private int _panAxes;
    private double _lastTapTime = double.NegativeInfinity;
    private PointF _lastTap;
    private double _pinchDistance;
    private double _pinchRest;
    private Fling? _fling;

    // The gestures (docs/TOUCH-GESTURES.md, "Recognition").
    private Control? _hit;              // the control under the first finger when it went down
    private Control? _touchTarget;      // the control that gets the raw touch events (TouchDown...)
    private readonly HashSet<int> _rawFingers = [];
    private bool _moved;                // the first finger moved past the slop
    private bool _swipeEligible;        // the movement scrolled nothing on its axis: a quick lift is a swipe
    private bool _wantsLongPress;
    private bool _edge;                 // the finger went down in the edge zone of a form with an EdgeSwipe handler
    private Control? _panOwner;
    private Point _panTranslation;
    private Control? _longPressOwner;
    private NTTimer? _longPressTimer;
    private bool _pinchStarted;
    private double _pinchStartDistance;
    private double _pinchLastDistance;
    private double _pinchStartAngle;
    private double _pinchLastAngle;
    private Control? _pinchOwner;
    private Control? _rotateOwner;

    private sealed class Fling
    {
        public NTFling? Curve { get; init; }   // null: the steps come from elsewhere (FlingStep)

        public required INTTouchWindow Window { get; init; }

        public required Control Target { get; init; }

        public required PointF Location { get; init; }

        public required int Axes { get; init; }

        public double UpTime { get; init; }

        public double Start { get; set; } = double.NaN;
    }

    /// <summary>
    ///  Whether the fling after a lift is run elsewhere (the remote page runs it and sends its steps,
    ///  <see cref="FlingStep"/>), not on <see cref="StepFling"/>'s clock.
    /// </summary>
    internal bool ExternalFling { get; init; }

    /// <summary>
    ///  A first finger went down at a point of a window, and whether that point is in its client area: the backend arms
    ///  the on-screen keyboard there (<see cref="NTTopLevelWindow.AcceptsTextEditingAt"/>).
    /// </summary>
    internal Action<INTTouchWindow, Point, bool>? FingerDown { get; init; }

    /// <summary>A press was held back (a tap, a pan or a long press, on something that scrolls): the window is activated, as a press would.</summary>
    internal Action<INTTouchWindow>? PressHeld { get; init; }

    /// <summary>A fling started on <see cref="StepFling"/>'s clock: the backend calls it each frame while <see cref="IsFlinging"/>.</summary>
    internal Action? FlingStarted { get; init; }

    /// <summary>Whether a finger is down.</summary>
    internal bool IsActive => _mode != TouchMode.None;

    /// <summary>Whether a fling runs.</summary>
    internal bool IsFlinging => _fling is not null;

    private static NTTopLevelWindow? TopLevel(INTTouchWindow window) => window.Sink as NTTopLevelWindow;

    /// <summary>
    ///  A finger went down (<paramref name="clicks"/>: the click count the platform counted, 0 to count here). The first
    ///  is the pointer; a second one pinches.
    /// </summary>
    internal void Down(INTTouchWindow window, int id, PointF location, double time, int clicks = 0)
    {
        NTPointerInput.Report(PointerSource.Touch);
        if (_mode != TouchMode.None)
        {
            if (window == _window)
            {
                RaiseTouch(0, id, location, primary: false);
            }

            if (_mode == TouchMode.Raw)
            {
                if (window == _window)
                {
                    _rawFingers.Add(id);
                }

                return;
            }

            if (id != _finger && _second < 0 && window == _window && _mode != TouchMode.Ignore)
            {
                StartPinch(id, location);
            }

            return;
        }

        _fling = null;
        _finger = id;
        _second = -1;
        _window = window;
        _down = _last = location;
        _downTime = _lastStillTime = time;
        _firstMoveTime = 0;
        _restX = _restY = 0;
        _panAxes = 0;
        _velocity.Clear();
        _velocity.Add((long)time, location.X, location.Y);

        // The caption and the borders of a form are dragged (moved, resized), never panned.
        Point point = Point.Truncate(location);
        bool client = window.Sink.HitTest(point) == PlatformHitTest.Client;
        NTTopLevelWindow? top = TopLevel(window);
        _hit = client && top is { ModalBlocked: false } ? top.HitTest(point, out _) : null;
        _moved = false;
        _swipeEligible = false;
        _panOwner = _longPressOwner = _pinchOwner = _rotateOwner = null;
        _panTranslation = Point.Empty;
        _rawFingers.Clear();

        // The raw touch events first: a TouchDown handler that sets Handled takes the whole touch.
        _touchTarget = Control.NTTouchTarget(_hit);
        if (RaiseTouch(0, id, location, primary: true))
        {
            _mode = TouchMode.Raw;
            _rawFingers.Add(id);
            PressHeld?.Invoke(window);
            return;
        }

        FingerDown?.Invoke(window, point, client);
        _panTarget = client ? top?.GetTouchPanTarget(point) : null;
        _edge = client && _hit is not null && InEdgeZone(top, point);
        bool gestures = _hit is not null && !_hit.NTIsTouchDragged && _hit.NTWantsTouchGestures;
        _wantsLongPress = _hit is not null && HandlesInChain(_hit, NTGesture.LongPress);
        if (_panTarget is not null || gestures || _edge)
        {
            // Held back: a tap, a pan or a long press.
            _mode = TouchMode.Pending;
            PressHeld?.Invoke(window);
            window.PointerEnter(location);
            StartLongPressTimer();
            return;
        }

        PressMouse(location, clicks > 0 ? clicks : Clicks(location, time));

        // A quick flick over a button is still a swipe for the controls around it; not the drag of a thumb or a splitter.
        _swipeEligible = _hit is not null && !_hit.NTIsTouchDragged;
        StartLongPressTimer();
    }

    private void PressMouse(PointF location, int clicks)
    {
        if (_window is not { } window)
        {
            return;
        }

        _mode = TouchMode.Mouse;
        setButtons(MouseButtons.Left);
        window.PointerEnter(location);
        window.PointerButton(location, MouseButtons.Left, down: true, clicks);
    }

    internal void Move(int id, PointF location, double time)
    {
        NTPointerInput.Report(PointerSource.Touch);
        if (_window is not { } window || _mode == TouchMode.None)
        {
            return;
        }

        RaiseTouch(1, id, location, primary: id == _finger);
        if (_mode == TouchMode.Raw)
        {
            return;
        }

        if (_mode == TouchMode.Pinching)
        {
            if (id == _finger)
            {
                _last = location;
            }
            else if (id == _second)
            {
                _secondAt = location;
            }

            Pinch(window);
            return;
        }

        if (id != _finger || _mode == TouchMode.Ignore)
        {
            return;
        }

        _velocity.Add((long)time, location.X, location.Y);
        bool moved = Math.Abs(location.X - _down.X) + Math.Abs(location.Y - _down.Y) > TouchSlop;
        if (_firstMoveTime == 0)
        {
            _firstMoveTime = time;
        }

        if (!moved)
        {
            _lastStillTime = time;
        }
        else if (!_moved)
        {
            _moved = true;
            _longPressTimer?.Stop();
        }

        if (_mode == TouchMode.OwnLongPress && moved)
        {
            // A long press that moves away: canceled; the finger does nothing more.
            _longPressOwner?.NTRaiseGestureOn(Point.Truncate(location), NTGesture.LongPress, new LongPressEventArgs(GesturePhase.Canceled, Point.Empty));
            _longPressOwner = null;
            _mode = TouchMode.Ignore;
        }

        if (_mode == TouchMode.Pending && moved)
        {
            if (HeldStill(time))
            {
                // Press and hold, then move: a mouse drag (cards, list items).
                PressMouse(_down, 1);
            }
            else if (_edge)
            {
                // From the edge of the screen: an edge swipe at the lift, nothing before.
                _mode = TouchMode.Edge;
            }
            else
            {
                BeginPan(window, location);
            }
        }

        if (_mode == TouchMode.Mouse)
        {
            window.PointerMotion(location);
        }
        else if (_mode == TouchMode.Panning)
        {
            Pan(window, _panTarget, _down, _panAxes, location.X - _last.X, location.Y - _last.Y);
        }
        else if (_mode == TouchMode.OwnPan && _panOwner is { } owner)
        {
            Point translation = Translation(location);
            Point delta = new(translation.X - _panTranslation.X, translation.Y - _panTranslation.Y);
            _panTranslation = translation;
            if (delta != Point.Empty)
            {
                (float vx, float vy) = _velocity.Compute((long)time);
                owner.NTRaiseGestureOn(Point.Truncate(location), NTGesture.Pan, new PanEventArgs(GesturePhase.Changed, Point.Empty, translation, delta, new PointF(vx, vy)));
            }
        }

        _last = location;
    }

    private Point Translation(PointF location) => Point.Round(new PointF(location.X - _down.X, location.Y - _down.Y));

    /// <summary>
    ///  The finger moved past the slop: <see cref="Control.Pan"/> (Began) from the control under it; a control that takes
    ///  it gets the movement, else it scrolls (or, where nothing scrolls, it is a mouse drag).
    /// </summary>
    private void BeginPan(INTTouchWindow window, PointF location)
    {
        Point translation = Translation(location);
        PanEventArgs began = new(GesturePhase.Began, Point.Empty, translation, translation, PointF.Empty);
        if (Control.NTRaiseGesture(_hit, Point.Truncate(location), NTGesture.Pan, began) is { } owner)
        {
            _mode = TouchMode.OwnPan;
            _panOwner = owner;
            _panTranslation = translation;
            _swipeEligible = false;
            return;
        }

        float dx = location.X - _down.X;
        float dy = location.Y - _down.Y;
        _panAxes = Math.Abs(dx) > Math.Abs(dy) * 2 ? 1 : Math.Abs(dy) > Math.Abs(dx) * 2 ? 2 : 3;
        if (_panTarget is not null)
        {
            _mode = TouchMode.Panning;

            // A swipe needs a movement on one axis that nothing scrolls (the row of a vertical list flicked sideways).
            _swipeEligible = _panAxes != 3 && !CanScroll(_panTarget, vertical: _panAxes == 2, forward: _panAxes == 2 ? dy < 0 : dx < 0);
            return;
        }

        // Held back only for the gestures, which nobody took: the finger is the mouse from where it went down.
        PressMouse(_down, 1);
        _swipeEligible = true;
    }

    private static bool CanScroll(Control start, bool vertical, bool forward)
    {
        for (Control? c = start; c is not null; c = c.ParentInternal)
        {
            if (!c.IsDisposed && c.NTCanScrollFurther(vertical, forward) == true)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HandlesInChain(Control start, NTGesture kind)
    {
        for (Control? c = start; c is not null; c = c.ParentInternal)
        {
            if (!c.IsDisposed && c.NTHandlesGesture(kind))
            {
                return true;
            }
        }

        return false;
    }

    internal void Up(int id, double time) => End(id, time, cancelled: false);

    /// <summary>The platform cancelled the touch sequence (it became one of its gestures, the page lost it).</summary>
    internal void Cancel() => End(_finger, 0, cancelled: true);

    /// <summary>Whether a control took the touch with its TouchDown handler (its raw events only).</summary>
    internal bool IsRaw => _mode == TouchMode.Raw;

    private void End(int id, double time, bool cancelled)
    {
        NTPointerInput.Report(PointerSource.Touch);
        if (_window is not { } window)
        {
            return;
        }

        if (_mode == TouchMode.Raw)
        {
            EndRaw(id, cancelled);
            return;
        }

        RaiseTouch(2, id, id == _finger ? _last : id == _second ? _secondAt : _last, primary: id == _finger, cancelled);
        if (_mode == TouchMode.Pinching && (id == _finger || id == _second || cancelled))
        {
            EndPinch(cancelled ? GesturePhase.Canceled : GesturePhase.Ended);
        }

        if (_mode is TouchMode.Pinching or TouchMode.Ignore && !cancelled)
        {
            // A finger of a pinch: nothing more until the last one is lifted.
            if (id == _second)
            {
                _second = -1;
                _mode = TouchMode.Ignore;
                return;
            }

            if (id == _finger && _second >= 0)
            {
                _finger = _second;
                _second = -1;
                _mode = TouchMode.Ignore;
                return;
            }
        }

        if (id != _finger)
        {
            return;
        }

        TouchMode mode = _mode;
        _mode = TouchMode.None;
        _finger = -1;
        _second = -1;
        _window = null;
        _longPressTimer?.Stop();
        Control? panOwner = _panOwner;
        Control? longPressOwner = _longPressOwner;
        _panOwner = _longPressOwner = null;
        if (window.IsClosed)
        {
            setButtons(MouseButtons.None);
            return;
        }

        Point at = Point.Truncate(_last);
        SwipeEventArgs? swipe = cancelled ? null : SwipeAt(time);
        switch (mode)
        {
            case TouchMode.OwnLongPress:
                longPressOwner?.NTRaiseGestureOn(at, NTGesture.LongPress, new LongPressEventArgs(cancelled ? GesturePhase.Canceled : GesturePhase.Ended, Point.Empty));
                break;

            case TouchMode.OwnPan when panOwner is not null:
                (float vx, float vy) = cancelled ? (0f, 0f) : _velocity.Compute((long)time);
                Point translation = Translation(_last);
                panOwner.NTRaiseGestureOn(at, NTGesture.Pan, new PanEventArgs(
                    cancelled ? GesturePhase.Canceled : GesturePhase.Ended,
                    Point.Empty,
                    translation,
                    new Point(translation.X - _panTranslation.X, translation.Y - _panTranslation.Y),
                    new PointF(vx, vy)));
                if (swipe is not null)
                {
                    // The control that took the pan gets its swipe too.
                    panOwner.NTRaiseGestureOn(at, NTGesture.Swipe, swipe);
                }

                break;

            case TouchMode.Edge:
                if (swipe is { Direction: SwipeDirection.Left or SwipeDirection.Right } && TopLevel(window)?.Root is Form form && !form.IsDisposed)
                {
                    swipe.Location = form.NTSurfaceToClient(Point.Truncate(_down));
                    form.NTRaiseEdgeSwipe(swipe);
                }

                break;

            case TouchMode.Pending when !cancelled:
                window.PointerEnter(_down);
                if (HeldStill(time) && TopLevel(window)?.HasContextMenuAt(Point.Truncate(_down)) == true)
                {
                    // A long press on a control with a context menu: a right click.
                    setButtons(MouseButtons.Right);
                    window.PointerButton(_down, MouseButtons.Right, down: true, 1);
                    setButtons(MouseButtons.None);
                    window.PointerButton(_down, MouseButtons.Right, down: false, 1);
                }
                else
                {
                    // A tap on a scrollable area: the press that was held back, and its release.
                    setButtons(MouseButtons.Left);
                    window.PointerButton(_down, MouseButtons.Left, down: true, Clicks(_down, time));
                    setButtons(MouseButtons.None);
                    window.PointerButton(_down, MouseButtons.Left, down: false, 1);
                }

                break;

            case TouchMode.Mouse:
                setButtons(MouseButtons.None);
                if (cancelled)
                {
                    TopLevel(window)?.CancelMouse();
                }
                else
                {
                    window.PointerButton(_last, MouseButtons.Left, down: false, 1);
                }

                break;

            case TouchMode.Panning:
                // Content pulled past its end springs back instead of flinging (NTOverscroll).
                if (TopLevel(window)?.TouchPanEnd() != true && !cancelled)
                {
                    StartFling(window, time);
                }

                break;
        }

        // A quick lift of a movement that scrolled nothing on its axis: a swipe, from the control under the finger.
        if (swipe is not null && _swipeEligible && mode is TouchMode.Panning or TouchMode.Mouse && _hit is { IsDisposed: false } hit)
        {
            Control.NTRaiseGesture(hit, Point.Truncate(_down), NTGesture.Swipe, swipe);
        }

        _hit = null;
        _touchTarget = null;
        if (!window.IsClosed)
        {
            window.PointerLeave();
        }
    }

    /// <summary>
    ///  The swipe a lift at <paramref name="upTime"/> makes, if the movement was one (quick enough, long enough, straight
    ///  enough: docs/TOUCH-GESTURES.md, "Recognition").
    /// </summary>
    private SwipeEventArgs? SwipeAt(double upTime)
    {
        if (!_moved || upTime - _downTime > SwipeMaxTime)
        {
            return null;
        }

        float dx = _last.X - _down.X;
        float dy = _last.Y - _down.Y;
        bool horizontal = Math.Abs(dx) >= Math.Abs(dy);
        float along = horizontal ? Math.Abs(dx) : Math.Abs(dy);
        float across = horizontal ? Math.Abs(dy) : Math.Abs(dx);
        if (along < SwipeMinDistance || across > along * SwipeMaxSlant)
        {
            return null;
        }

        (float vx, float vy) = _velocity.Compute((long)upTime);
        float speed = horizontal ? Math.Abs(vx) : Math.Abs(vy);
        if (speed < SwipeMinVelocity)
        {
            return null;
        }

        SwipeDirection direction = horizontal
            ? dx < 0 ? SwipeDirection.Left : SwipeDirection.Right
            : dy < 0 ? SwipeDirection.Up : SwipeDirection.Down;
        return new SwipeEventArgs(direction, speed, along, Point.Empty);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Long press, raw touches, the edge of the screen
    // ---------------------------------------------------------------------------------------------------------

    private void StartLongPressTimer()
    {
        if (!_wantsLongPress)
        {
            return;
        }

        _longPressTimer ??= new NTTimer(OnLongPressTimer) { Interval = LongPressMs };
        _longPressTimer.Stop();
        _longPressTimer.Start();
    }

    private void OnLongPressTimer()
    {
        _longPressTimer?.Stop();
        LongPressHeld();
    }

    /// <summary>
    ///  The finger was held still for <see cref="LongPressMs"/>: <see cref="Control.LongPress"/> (Began) from the control
    ///  under it. A control that takes it gets the rest of the press (no right click, no mouse drag; a press already
    ///  given to the mouse is withdrawn).
    /// </summary>
    internal void LongPressHeld()
    {
        if (_window is not { } window || _moved || _mode is not (TouchMode.Pending or TouchMode.Mouse) || _hit is null)
        {
            return;
        }

        LongPressEventArgs began = new(GesturePhase.Began, Point.Empty);
        if (Control.NTRaiseGesture(_hit, Point.Truncate(_down), NTGesture.LongPress, began) is not { } owner)
        {
            return;
        }

        if (_mode == TouchMode.Mouse)
        {
            setButtons(MouseButtons.None);
            TopLevel(window)?.CancelMouse();
        }

        _mode = TouchMode.OwnLongPress;
        _longPressOwner = owner;
    }

    /// <summary>
    ///  Raises a raw touch event (0 down, 1 move, 2 up) on the control that gets them. Returns whether its handler set
    ///  Handled (for the first finger's down: the control takes the whole touch).
    /// </summary>
    private bool RaiseTouch(int kind, int id, PointF location, bool primary, bool cancelled = false)
    {
        if (_touchTarget is not { IsDisposed: false } target)
        {
            return false;
        }

        TouchEventArgs e = new(id, Point.Empty, 1, primary) { IsCanceled = cancelled };
        target.NTRaiseTouch(kind, Point.Truncate(location), e);
        return e.Handled;
    }

    private void EndRaw(int id, bool cancelled)
    {
        if (cancelled)
        {
            foreach (int finger in _rawFingers)
            {
                RaiseTouch(2, finger, _last, primary: finger == _finger, cancelled: true);
            }

            _rawFingers.Clear();
        }
        else
        {
            RaiseTouch(2, id, _last, primary: id == _finger);
            _rawFingers.Remove(id);
        }

        if (_rawFingers.Count == 0)
        {
            _mode = TouchMode.None;
            _finger = _second = -1;
            _window = null;
            _hit = _touchTarget = null;
        }
    }

    /// <summary>Whether a finger at <paramref name="point"/> is in the edge zone of a form that has an EdgeSwipe handler.</summary>
    private static bool InEdgeZone(NTTopLevelWindow? top, Point point)
    {
        if (top?.Root is not Form form || !form.NTHandlesEdgeSwipe)
        {
            return false;
        }

        Point origin = top.Window.Bounds.Location;
        Point screenPoint = new(origin.X + point.X, origin.Y + point.Y);
        Rectangle screen = Screen.FromPoint(screenPoint).Bounds;
        return screenPoint.X - screen.Left < EdgeWidth || screen.Right - screenPoint.X <= EdgeWidth;
    }

    // A second tap close in time and place is a double click.
    private int Clicks(PointF location, double time)
    {
        bool second = time - _lastTapTime < metrics().DoubleClickTime
            && Math.Abs(location.X - _lastTap.X) <= TouchSlop && Math.Abs(location.Y - _lastTap.Y) <= TouchSlop;
        _lastTapTime = second ? double.NegativeInfinity : time;
        _lastTap = location;
        return second ? 2 : 1;
    }

    private bool HeldStill(double now)
        => (_firstMoveTime == 0 ? now : _firstMoveTime) - _downTime >= LongPressMs || _lastStillTime - _downTime >= LongPressMs;

    /// <summary>
    ///  The finger (or a fling, <paramref name="fling"/>) moved by (<paramref name="dx"/>, <paramref name="dy"/>): the
    ///  content follows it (the wheel turns the other way for vertical deltas). Whether the movement was taken (false: a
    ///  fling reached the end).
    /// </summary>
    private bool Pan(INTTouchWindow window, Control? target, PointF down, int axes, float dx, float dy, bool fling = false)
    {
        if (TopLevel(window) is not { } top || target is null)
        {
            return false;
        }

        if ((axes & 1) != 0)
        {
            _restX -= dx;
        }

        if ((axes & 2) != 0)
        {
            _restY += dy;
        }

        int deltaX = (int)_restX;
        int deltaY = (int)_restY;
        _restX -= deltaX;
        _restY -= deltaY;
        return (deltaX == 0 && deltaY == 0) || top.TouchPan(target, Point.Truncate(down), deltaX, deltaY, fling);
    }

    private void StartFling(INTTouchWindow window, double upTime)
    {
        if (_panTarget is null)
        {
            return;
        }

        if (ExternalFling)
        {
            // The steps come from where the fling runs (FlingStep).
            _fling = new Fling { Window = window, Target = _panTarget, Location = _down, Axes = _panAxes };
            return;
        }

        (float vx, float vy) = _velocity.Compute((long)upTime);
        vx = (_panAxes & 1) == 0 ? 0 : vx;
        vy = (_panAxes & 2) == 0 ? 0 : vy;
        if (Math.Abs(vx) + Math.Abs(vy) < NTFling.MinimumVelocity)
        {
            return;
        }

        _fling = new Fling { Curve = new NTFling(vx, vy), Window = window, Target = _panTarget, Location = _down, Axes = _panAxes, UpTime = upTime };
        FlingStarted?.Invoke();
    }

    /// <summary>Stops a fling (a finger went down, the wheel turned).</summary>
    internal void StopFling() => _fling = null;

    /// <summary>
    ///  A frame of the fling at <paramref name="now"/> (the clock of the touch events): the content moves to where the
    ///  curve is at that time. From the lift when the first frame follows it closely, else from one frame before.
    /// </summary>
    internal void StepFling(double now)
    {
        if (_fling is not { Curve: { } curve } fling)
        {
            return;
        }

        if (!Alive(fling))
        {
            _fling = null;
            return;
        }

        if (double.IsNaN(fling.Start))
        {
            fling.Start = now - fling.UpTime is >= 0 and <= 100 ? fling.UpTime : now - 16;
        }

        double elapsed = Math.Max(0, now - fling.Start);
        (int dx, int dy) = curve.Step(elapsed);
        if (dx != 0 || dy != 0)
        {
            _restX = _restY = 0;
            if (!Pan(fling.Window, fling.Target, fling.Location, fling.Axes, dx, dy, fling: true) && _fling == fling)
            {
                // The end: the content bounces (NTOverscroll), the fling stops.
                _fling = null;
                return;
            }
        }

        if (_fling == fling && curve.IsFinished(elapsed))
        {
            _fling = null;
        }
    }

    /// <summary>
    ///  A step of a fling run elsewhere (<see cref="ExternalFling"/>: the remote page): (dx, dy) of the finger's direction.
    ///  Whether it was taken (false: the end, the content bounces).
    /// </summary>
    internal bool FlingStep(float dx, float dy)
    {
        if (_fling is not { Curve: null } fling)
        {
            return false;
        }

        if (!Alive(fling))
        {
            _fling = null;
            return false;
        }

        _restX = _restY = 0;
        if (!Pan(fling.Window, fling.Target, fling.Location, fling.Axes, dx, dy, fling: true) && _fling == fling)
        {
            _fling = null;
            return false;
        }

        return true;
    }

    /// <summary>The window of the fling's steps (the remote backend checks that a step is for it).</summary>
    internal INTTouchWindow? FlingWindow => _fling?.Window;

    private static bool Alive(Fling fling) => fling.Window.Visible && !fling.Window.IsClosed && !fling.Target.IsDisposed;

    // ---------------------------------------------------------------------------------------------------------
    // Two fingers
    // ---------------------------------------------------------------------------------------------------------

    private void StartPinch(int id, PointF location)
    {
        // Whatever the first finger started is abandoned.
        _fling = null;
        _longPressTimer?.Stop();
        if (_mode == TouchMode.Mouse && _window is { } window)
        {
            setButtons(MouseButtons.None);
            TopLevel(window)?.CancelMouse();
        }
        else if (_mode == TouchMode.Panning && _window is { } panned)
        {
            TopLevel(panned)?.TouchPanEnd();
        }
        else if (_mode == TouchMode.OwnPan && _panOwner is { } panOwner)
        {
            panOwner.NTRaiseGestureOn(Point.Truncate(_last), NTGesture.Pan, new PanEventArgs(GesturePhase.Canceled, Point.Empty, _panTranslation, Point.Empty, PointF.Empty));
        }
        else if (_mode == TouchMode.OwnLongPress && _longPressOwner is { } pressOwner)
        {
            pressOwner.NTRaiseGestureOn(Point.Truncate(_last), NTGesture.LongPress, new LongPressEventArgs(GesturePhase.Canceled, Point.Empty));
        }

        _panOwner = _longPressOwner = null;
        _swipeEligible = false;
        _mode = TouchMode.Pinching;
        _second = id;
        _secondAt = location;
        _pinchDistance = Distance();
        _pinchRest = 0;
        _pinchStarted = false;
        _pinchStartDistance = _pinchLastDistance = _pinchDistance;
        _pinchStartAngle = _pinchLastAngle = Angle();
        _pinchOwner = _rotateOwner = null;
    }

    // The direction of the line from the first finger to the second, in degrees.
    private double Angle() => Math.Atan2(_secondAt.Y - _last.Y, _secondAt.X - _last.X) * 180 / Math.PI;

    private static double AngleBetween(double from, double to)
    {
        double d = to - from;
        while (d > 180)
        {
            d -= 360;
        }

        while (d < -180)
        {
            d += 360;
        }

        return d;
    }

    private Point Center() => new((int)((_last.X + _secondAt.X) / 2), (int)((_last.Y + _secondAt.Y) / 2));

    /// <summary>
    ///  Two fingers moved: past the slop, <see cref="Control.Pinch"/> and <see cref="Control.Rotate"/> (Began) from the
    ///  control under their center; the controls that take them get the movement. Returns whether one did (else the
    ///  pinch is Ctrl+wheel notches).
    /// </summary>
    private bool PinchGesture(INTTouchWindow window)
    {
        double distance = Distance();
        double angle = Angle();
        Point center = Center();
        if (!_pinchStarted)
        {
            if (Math.Abs(distance - _pinchStartDistance) < PinchSlop && Math.Abs(AngleBetween(_pinchStartAngle, angle)) < RotateSlop)
            {
                return false;
            }

            _pinchStarted = true;
            _pinchStartDistance = _pinchLastDistance = Math.Max(1, distance);
            _pinchStartAngle = _pinchLastAngle = angle;
            Control? under = TopLevel(window) is { ModalBlocked: false } top ? top.HitTest(center, out _) : null;
            _pinchOwner = Control.NTRaiseGesture(under, center, NTGesture.Pinch, new PinchEventArgs(GesturePhase.Began, Point.Empty, 1, 1));
            _rotateOwner = Control.NTRaiseGesture(under, center, NTGesture.Rotate, new RotateEventArgs(GesturePhase.Began, Point.Empty, 0, 0));
            if (_pinchOwner is not null || _rotateOwner is not null)
            {
                _pinchDistance = distance;
                _pinchRest = 0;
            }

            return _pinchOwner is not null || _rotateOwner is not null;
        }

        if (_pinchOwner is null && _rotateOwner is null)
        {
            return false;
        }

        if (_pinchOwner is not null && distance >= 1)
        {
            float scale = (float)(distance / _pinchStartDistance);
            float scaleDelta = (float)(distance / Math.Max(1, _pinchLastDistance));
            if (scaleDelta != 1)
            {
                _pinchOwner.NTRaiseGestureOn(center, NTGesture.Pinch, new PinchEventArgs(GesturePhase.Changed, Point.Empty, scale, scaleDelta));
            }
        }

        if (_rotateOwner is not null)
        {
            float delta = (float)AngleBetween(_pinchLastAngle, angle);
            if (delta != 0)
            {
                _rotateOwner.NTRaiseGestureOn(center, NTGesture.Rotate, new RotateEventArgs(GesturePhase.Changed, Point.Empty, (float)AngleBetween(_pinchStartAngle, angle), delta));
            }
        }

        _pinchLastDistance = distance;
        _pinchLastAngle = angle;
        return true;
    }

    private void EndPinch(GesturePhase phase)
    {
        Point center = Center();
        float scale = (float)(Distance() / Math.Max(1, _pinchStartDistance));
        _pinchOwner?.NTRaiseGestureOn(center, NTGesture.Pinch, new PinchEventArgs(phase, Point.Empty, scale, 1));
        _rotateOwner?.NTRaiseGestureOn(center, NTGesture.Rotate, new RotateEventArgs(phase, Point.Empty, (float)AngleBetween(_pinchStartAngle, Angle()), 0));
        _pinchOwner = _rotateOwner = null;
        _pinchStarted = false;
    }

    private double Distance()
    {
        double dx = _secondAt.X - _last.X;
        double dy = _secondAt.Y - _last.Y;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    // Two fingers moved: the Pinch and Rotate gestures, or each PinchStep of zoom is a Ctrl+wheel notch at their midpoint.
    private void Pinch(INTTouchWindow window)
    {
        if (PinchGesture(window))
        {
            return;
        }

        double distance = Distance();
        if (distance < 1 || _pinchDistance < 1)
        {
            _pinchDistance = distance;
            return;
        }

        _pinchRest += Math.Log(distance / _pinchDistance);
        _pinchDistance = distance;
        Point mid = new((int)((_last.X + _secondAt.X) / 2), (int)((_last.Y + _secondAt.Y) / 2));
        while (Math.Abs(_pinchRest) >= PinchStep)
        {
            int notch = _pinchRest > 0 ? 120 : -120;
            _pinchRest -= Math.Sign(_pinchRest) * PinchStep;
            setModifiers?.Invoke(Keys.Control);
            try
            {
                PinchNotch(window.Sink, mid, notch);
            }
            finally
            {
                setModifiers?.Invoke(Keys.None);
            }
        }
    }

    [ThreadStatic]
    private static bool t_pinchNotch;

    /// <summary>
    ///  One Ctrl+wheel notch of a pinch (the backend has Ctrl down in its modifiers): to the nearest control under
    ///  <paramref name="point"/> that zooms with it, nowhere else (<see cref="IsPinchNotch"/>).
    /// </summary>
    internal static void PinchNotch(IPlatformWindowSink sink, Point point, int notch)
    {
        t_pinchNotch = true;
        try
        {
            sink.OnMouseWheel(point, 0, notch);
        }
        finally
        {
            t_pinchNotch = false;
        }
    }

    /// <summary>
    ///  Whether the wheel event being dispatched is a notch of a pinch: it goes only to a control that zooms with it
    ///  (<see cref="Control.NTTakesPinch"/>), never to one that would scroll.
    /// </summary>
    internal static bool IsPinchNotch => t_pinchNotch;
}
