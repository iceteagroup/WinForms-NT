// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>The kinds of gestures (<see cref="Control.NTHandlesGesture"/>).</summary>
internal enum NTGesture
{
    LongPress,
    Swipe,
    Pan,
    Pinch,
    Rotate,
    Touch,
}

// The touch gestures (docs/TOUCH-GESTURES.md, "Events"): raised by the core's recognizer (NTTouchInput) on the control
// under the finger, then its parents, until a handler sets Handled; a gesture nobody takes is turned into mouse and
// wheel input as before. There is no switch to turn them on: having a handler (or overriding the On method) is enough.
public partial class Control
{
    private static readonly object s_longPressEvent = new();
    private static readonly object s_swipeEvent = new();
    private static readonly object s_panEvent = new();
    private static readonly object s_pinchEvent = new();
    private static readonly object s_rotateEvent = new();
    private static readonly object s_touchDownEvent = new();
    private static readonly object s_touchMoveEvent = new();
    private static readonly object s_touchUpEvent = new();

    /// <summary>
    ///  A finger held still for <see cref="SystemInformation.LongPressTime"/>: <see cref="GesturePhase.Began"/> while it
    ///  is held (set <see cref="HandledEventArgs.Handled"/> to take it: no right click, no mouse drag), then
    ///  <see cref="GesturePhase.Ended"/> when it lifts or <see cref="GesturePhase.Canceled"/> when it moves away.
    /// </summary>
    [Category("Touch")]
    [Description("Occurs when a finger is held still on the control.")]
    public event EventHandler<LongPressEventArgs>? LongPress
    {
        add => Events.AddHandler(s_longPressEvent, value);
        remove => Events.RemoveHandler(s_longPressEvent, value);
    }

    /// <summary>
    ///  A quick flick, raised once when the finger lifts: when the movement scrolled nothing on its axis (the row of a
    ///  vertical list flicked sideways), or at the end of a <see cref="Pan"/> the control took.
    /// </summary>
    [Category("Touch")]
    [Description("Occurs when a finger flicks over the control.")]
    public event EventHandler<SwipeEventArgs>? Swipe
    {
        add => Events.AddHandler(s_swipeEvent, value);
        remove => Events.RemoveHandler(s_swipeEvent, value);
    }

    /// <summary>
    ///  A finger dragged: <see cref="GesturePhase.Began"/> when it moves past <see cref="SystemInformation.TouchSlop"/>
    ///  (set <see cref="HandledEventArgs.Handled"/> to take the movement: nothing scrolls), then
    ///  <see cref="GesturePhase.Changed"/> and <see cref="GesturePhase.Ended"/> with the speed it was lifted at.
    /// </summary>
    [Category("Touch")]
    [Description("Occurs when a finger drags over the control.")]
    public event EventHandler<PanEventArgs>? Pan
    {
        add => Events.AddHandler(s_panEvent, value);
        remove => Events.RemoveHandler(s_panEvent, value);
    }

    /// <summary>
    ///  Two fingers moving apart or together: <see cref="GesturePhase.Began"/> (set <see cref="HandledEventArgs.Handled"/>
    ///  to take it: no Ctrl+wheel zoom), <see cref="GesturePhase.Changed"/>, <see cref="GesturePhase.Ended"/> when one lifts.
    /// </summary>
    [Category("Touch")]
    [Description("Occurs when two fingers pinch over the control.")]
    public event EventHandler<PinchEventArgs>? Pinch
    {
        add => Events.AddHandler(s_pinchEvent, value);
        remove => Events.RemoveHandler(s_pinchEvent, value);
    }

    /// <summary>Two fingers turning, raised alongside <see cref="Pinch"/> (one gesture, two readings).</summary>
    [Category("Touch")]
    [Description("Occurs when two fingers turn over the control.")]
    public event EventHandler<RotateEventArgs>? Rotate
    {
        add => Events.AddHandler(s_rotateEvent, value);
        remove => Events.RemoveHandler(s_rotateEvent, value);
    }

    /// <summary>
    ///  A finger went down on the control (drawing, signatures, games: no recognition). Setting
    ///  <see cref="HandledEventArgs.Handled"/> for the first finger makes the whole touch the control's: no mouse events,
    ///  no gestures, until every finger is lifted.
    /// </summary>
    [Category("Touch")]
    [Description("Occurs when a finger touches the control.")]
    public event EventHandler<TouchEventArgs>? TouchDown
    {
        add => Events.AddHandler(s_touchDownEvent, value);
        remove => Events.RemoveHandler(s_touchDownEvent, value);
    }

    /// <summary>A finger that went down on the control moved.</summary>
    [Category("Touch")]
    [Description("Occurs when a finger that touched the control moves.")]
    public event EventHandler<TouchEventArgs>? TouchMove
    {
        add => Events.AddHandler(s_touchMoveEvent, value);
        remove => Events.RemoveHandler(s_touchMoveEvent, value);
    }

    /// <summary>A finger that went down on the control was lifted (or the platform cancelled it: <see cref="TouchEventArgs.IsCanceled"/>).</summary>
    [Category("Touch")]
    [Description("Occurs when a finger that touched the control is lifted.")]
    public event EventHandler<TouchEventArgs>? TouchUp
    {
        add => Events.AddHandler(s_touchUpEvent, value);
        remove => Events.RemoveHandler(s_touchUpEvent, value);
    }

    protected virtual void OnLongPress(LongPressEventArgs e) => (Events[s_longPressEvent] as EventHandler<LongPressEventArgs>)?.Invoke(this, e);

    protected virtual void OnSwipe(SwipeEventArgs e) => (Events[s_swipeEvent] as EventHandler<SwipeEventArgs>)?.Invoke(this, e);

    protected virtual void OnPan(PanEventArgs e) => (Events[s_panEvent] as EventHandler<PanEventArgs>)?.Invoke(this, e);

    protected virtual void OnPinch(PinchEventArgs e) => (Events[s_pinchEvent] as EventHandler<PinchEventArgs>)?.Invoke(this, e);

    protected virtual void OnRotate(RotateEventArgs e) => (Events[s_rotateEvent] as EventHandler<RotateEventArgs>)?.Invoke(this, e);

    protected virtual void OnTouchDown(TouchEventArgs e) => (Events[s_touchDownEvent] as EventHandler<TouchEventArgs>)?.Invoke(this, e);

    protected virtual void OnTouchMove(TouchEventArgs e) => (Events[s_touchMoveEvent] as EventHandler<TouchEventArgs>)?.Invoke(this, e);

    protected virtual void OnTouchUp(TouchEventArgs e) => (Events[s_touchUpEvent] as EventHandler<TouchEventArgs>)?.Invoke(this, e);

    // Per type and gesture: whether the type overrides the On method (a delegate binds the override: no reflection lookup,
    // safe when trimmed).
    private static readonly Dictionary<(Type, NTGesture), bool> s_gestureOverrides = [];

    /// <summary>
    ///  Whether the control takes part in a gesture: a handler is attached, or its type overrides the On method. Decides
    ///  where the recognizer raises gestures, whether a press is held back until it is known to be a tap (a control with
    ///  a <see cref="Pan"/> or <see cref="LongPress"/> handler), and where the remote page does not scroll ahead of the
    ///  server (a <see cref="Pan"/> handler).
    /// </summary>
    internal virtual bool NTHandlesGesture(NTGesture kind)
    {
        bool subscribed = kind switch
        {
            NTGesture.LongPress => Events[s_longPressEvent] is not null,
            NTGesture.Swipe => Events[s_swipeEvent] is not null,
            NTGesture.Pan => Events[s_panEvent] is not null,
            NTGesture.Pinch => Events[s_pinchEvent] is not null,
            NTGesture.Rotate => Events[s_rotateEvent] is not null,
            _ => Events[s_touchDownEvent] is not null || Events[s_touchMoveEvent] is not null || Events[s_touchUpEvent] is not null,
        };

        if (subscribed)
        {
            return true;
        }

        (Type, NTGesture) key = (GetType(), kind);
        lock (s_gestureOverrides)
        {
            if (s_gestureOverrides.TryGetValue(key, out bool known))
            {
                return known;
            }
        }

        Type? declaring = kind switch
        {
            NTGesture.LongPress => new Action<LongPressEventArgs>(OnLongPress).Method.DeclaringType,
            NTGesture.Swipe => new Action<SwipeEventArgs>(OnSwipe).Method.DeclaringType,
            NTGesture.Pan => new Action<PanEventArgs>(OnPan).Method.DeclaringType,
            NTGesture.Pinch => new Action<PinchEventArgs>(OnPinch).Method.DeclaringType,
            NTGesture.Rotate => new Action<RotateEventArgs>(OnRotate).Method.DeclaringType,
            _ => new Action<TouchEventArgs>(OnTouchDown).Method.DeclaringType,
        };

        bool overridden = declaring != typeof(Control);
        lock (s_gestureOverrides)
        {
            s_gestureOverrides[key] = overridden;
        }

        return overridden;
    }

    /// <summary>
    ///  Raises a gesture on <paramref name="start"/> and its parents (those that take part in it, <see cref="NTHandlesGesture"/>)
    ///  until one sets <see cref="HandledEventArgs.Handled"/>: that control is returned, it takes the gesture.
    ///  <paramref name="surfacePoint"/> is where the gesture is, in surface coordinates.
    /// </summary>
    internal static Control? NTRaiseGesture(Control? start, Point surfacePoint, NTGesture kind, GestureEventArgs e)
    {
        for (Control? c = start; c is not null; c = c.ParentInternal)
        {
            if (c.IsDisposed || !c.NTCanReceiveMouse || !c.NTHandlesGesture(kind))
            {
                continue;
            }

            c.NTRaiseGestureOn(surfacePoint, kind, e);
            if (e.Handled)
            {
                return c;
            }
        }

        return null;
    }

    /// <summary>Raises a gesture on this control only (the later phases go to the control that took the gesture).</summary>
    internal void NTRaiseGestureOn(Point surfacePoint, NTGesture kind, GestureEventArgs e)
    {
        if (IsDisposed)
        {
            return;
        }

        e.Location = NTSurfaceToClient(surfacePoint);
        switch (kind)
        {
            case NTGesture.LongPress:
                OnLongPress((LongPressEventArgs)e);
                break;
            case NTGesture.Swipe:
                OnSwipe((SwipeEventArgs)e);
                break;
            case NTGesture.Pan:
                OnPan((PanEventArgs)e);
                break;
            case NTGesture.Pinch:
                OnPinch((PinchEventArgs)e);
                break;
            case NTGesture.Rotate:
                OnRotate((RotateEventArgs)e);
                break;
        }
    }

    /// <summary>The nearest of <paramref name="start"/> and its parents with touch handlers (<see cref="TouchDown"/>...).</summary>
    internal static Control? NTTouchTarget(Control? start)
    {
        for (Control? c = start; c is not null; c = c.ParentInternal)
        {
            if (!c.IsDisposed && c.NTCanReceiveMouse && c.NTHandlesGesture(NTGesture.Touch))
            {
                return c;
            }
        }

        return null;
    }

    /// <summary>Raises <see cref="TouchDown"/> (0), <see cref="TouchMove"/> (1) or <see cref="TouchUp"/> (2) on this control.</summary>
    internal void NTRaiseTouch(int kind, Point surfacePoint, TouchEventArgs e)
    {
        if (IsDisposed)
        {
            return;
        }

        e.Location = NTSurfaceToClient(surfacePoint);
        switch (kind)
        {
            case 0:
                OnTouchDown(e);
                break;
            case 1:
                OnTouchMove(e);
                break;
            default:
                OnTouchUp(e);
                break;
        }
    }

    // Pull to refresh (ScrollableControl, ListBox, ListView and DataGridView expose it: PullToRefresh, RefreshRequested).
    private static readonly int s_propPullToRefresh = PropertyStore.CreateKey();
    private static readonly object s_refreshRequestedEvent = new();

    /// <summary>
    ///  Whether a finger pulling the control down at its top past a threshold asks for a refresh
    ///  (<see cref="NTOverscroll"/>: a spinner in the gap, the content held down until the refresh completes).
    /// </summary>
    internal bool NTPullToRefresh
    {
        get => Properties.GetValueOrDefault<bool>(s_propPullToRefresh);
        set => Properties.AddOrRemoveValue(s_propPullToRefresh, value, defaultValue: false);
    }

    internal void NTAddRefreshRequested(EventHandler<RefreshRequestedEventArgs>? value) => Events.AddHandler(s_refreshRequestedEvent, value);

    internal void NTRemoveRefreshRequested(EventHandler<RefreshRequestedEventArgs>? value) => Events.RemoveHandler(s_refreshRequestedEvent, value);

    /// <summary>Raises the RefreshRequested event of the control (its <c>OnRefreshRequested</c> calls it).</summary>
    internal void NTRaiseRefreshRequested(RefreshRequestedEventArgs e)
        => (Events[s_refreshRequestedEvent] as EventHandler<RefreshRequestedEventArgs>)?.Invoke(this, e);

    /// <summary>The pull reached the threshold and was released: the control's <c>OnRefreshRequested</c>.</summary>
    internal virtual void NTOnRefreshRequested(RefreshRequestedEventArgs e) => NTRaiseRefreshRequested(e);

    /// <summary>
    ///  Whether a finger on this control (or in it) is held back until it is known to be a tap: the control or a parent
    ///  takes pans or long presses (<see cref="NTHandlesGesture"/>).
    /// </summary>
    internal bool NTWantsTouchGestures
    {
        get
        {
            for (Control? c = this; c is not null; c = c.ParentInternal)
            {
                if (!c.IsDisposed && (c.NTHandlesGesture(NTGesture.Pan) || c.NTHandlesGesture(NTGesture.LongPress)))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
