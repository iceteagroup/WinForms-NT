// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

// The touch gestures of controls (docs/TOUCH-GESTURES.md): raised by the core's recognizer (NTTouchInput) on every touch
// backend, before a finger is turned into mouse and wheel input. A handler that sets Handled in the Began phase takes the
// gesture: no mouse or wheel events for it.

/// <summary>The phase of a gesture.</summary>
public enum GesturePhase
{
    /// <summary>The gesture was recognized: a handler that sets <see cref="HandledEventArgs.Handled"/> takes it.</summary>
    Began,

    /// <summary>The fingers moved (the control that took the gesture).</summary>
    Changed,

    /// <summary>The fingers were lifted.</summary>
    Ended,

    /// <summary>The gesture stopped before its end (another finger, the platform took the touches, the window closed).</summary>
    Canceled,
}

/// <summary>The direction of a swipe: where the finger went.</summary>
public enum SwipeDirection
{
    Left,
    Right,
    Up,
    Down,
}

/// <summary>The arguments of the touch gestures.</summary>
public class GestureEventArgs : HandledEventArgs
{
    public GestureEventArgs(GesturePhase phase, Point location, PointerSource source = PointerSource.Touch)
    {
        Phase = phase;
        Location = location;
        Source = source;
    }

    public GesturePhase Phase { get; }

    /// <summary>Where the gesture is, in client coordinates of the control raising it (the fingers' center for two).</summary>
    public Point Location { get; internal set; }

    public PointerSource Source { get; }
}

/// <summary>The arguments of <see cref="Control.LongPress"/>.</summary>
public class LongPressEventArgs : GestureEventArgs
{
    public LongPressEventArgs(GesturePhase phase, Point location, PointerSource source = PointerSource.Touch)
        : base(phase, location, source)
    {
    }
}

/// <summary>The arguments of <see cref="Control.Swipe"/> and <see cref="Form.EdgeSwipe"/>.</summary>
public class SwipeEventArgs : GestureEventArgs
{
    public SwipeEventArgs(SwipeDirection direction, float velocity, float distance, Point location, PointerSource source = PointerSource.Touch)
        : base(GesturePhase.Ended, location, source)
    {
        Direction = direction;
        Velocity = velocity;
        Distance = distance;
    }

    public SwipeDirection Direction { get; }

    /// <summary>The speed of the finger when it was lifted, in logical pixels per millisecond.</summary>
    public float Velocity { get; }

    /// <summary>The distance the finger covered in the swipe's direction, in logical pixels.</summary>
    public float Distance { get; }
}

/// <summary>The arguments of <see cref="Control.Pan"/>.</summary>
public class PanEventArgs : GestureEventArgs
{
    public PanEventArgs(GesturePhase phase, Point location, Point translation, Point delta, PointF velocity, PointerSource source = PointerSource.Touch)
        : base(phase, location, source)
    {
        Translation = translation;
        Delta = delta;
        Velocity = velocity;
    }

    /// <summary>
    ///  The movement of the finger since it went down, in logical pixels (the Began phase has the movement past the
    ///  slop already: content that follows the finger by it stays under it).
    /// </summary>
    public Point Translation { get; }

    /// <summary>The movement since the last event of the pan.</summary>
    public Point Delta { get; }

    /// <summary>
    ///  The finger's velocity in logical pixels per millisecond: in <see cref="GesturePhase.Ended"/>, the speed it was
    ///  lifted at (the control flings itself, or not).
    /// </summary>
    public PointF Velocity { get; }
}

/// <summary>The arguments of <see cref="Control.Pinch"/>.</summary>
public class PinchEventArgs : GestureEventArgs
{
    public PinchEventArgs(GesturePhase phase, Point center, float scale, float scaleDelta, PointerSource source = PointerSource.Touch)
        : base(phase, center, source)
    {
        Scale = scale;
        ScaleDelta = scaleDelta;
    }

    /// <summary>The distance between the fingers relative to when the pinch began (1 at the start, 2: twice as far apart).</summary>
    public float Scale { get; }

    /// <summary>The change since the last event of the pinch (a factor).</summary>
    public float ScaleDelta { get; }

    /// <summary>The fingers' center, in client coordinates (the same as <see cref="GestureEventArgs.Location"/>).</summary>
    public Point Center => Location;
}

/// <summary>The arguments of <see cref="Control.Rotate"/>.</summary>
public class RotateEventArgs : GestureEventArgs
{
    public RotateEventArgs(GesturePhase phase, Point center, float angle, float angleDelta, PointerSource source = PointerSource.Touch)
        : base(phase, center, source)
    {
        Angle = angle;
        AngleDelta = angleDelta;
    }

    /// <summary>The rotation of the line between the fingers since the gesture began, in degrees (clockwise positive).</summary>
    public float Angle { get; }

    /// <summary>The rotation since the last event, in degrees.</summary>
    public float AngleDelta { get; }

    /// <summary>The fingers' center, in client coordinates (the same as <see cref="GestureEventArgs.Location"/>).</summary>
    public Point Center => Location;
}

/// <summary>
///  The arguments of <see cref="Control.TouchDown"/>, <see cref="Control.TouchMove"/> and <see cref="Control.TouchUp"/>:
///  one finger, as it comes.
/// </summary>
public class TouchEventArgs : HandledEventArgs
{
    public TouchEventArgs(int id, Point location, float pressure, bool isPrimary, PointerSource source = PointerSource.Touch)
    {
        Id = id;
        Location = location;
        Pressure = pressure;
        IsPrimary = isPrimary;
        Source = source;
    }

    /// <summary>The finger: the same from its <see cref="Control.TouchDown"/> to its <see cref="Control.TouchUp"/>.</summary>
    public int Id { get; }

    /// <summary>Where the finger is, in client coordinates.</summary>
    public Point Location { get; internal set; }

    /// <summary>The pressure, from 0 to 1 (1 where the platform does not measure it).</summary>
    public float Pressure { get; }

    /// <summary>Whether this is the first finger of the touch (the one that would be the mouse).</summary>
    public bool IsPrimary { get; }

    public PointerSource Source { get; }

    /// <summary>Whether <see cref="Control.TouchUp"/> is raised because the platform cancelled the touch.</summary>
    public bool IsCanceled { get; init; }
}

/// <summary>
///  The arguments of the <c>RefreshRequested</c> events (pull to refresh): the content stays pulled down, with a spinner,
///  while the refresh runs. A handler that refreshes asynchronously sets <see cref="Deferral"/> to the task of its work
///  (<c>e.Deferral = LoadAsync();</c>): the content springs back when it finishes, or at <see cref="Complete"/>. Without a
///  task the refresh ends when the handlers return.
/// </summary>
public class RefreshRequestedEventArgs : EventArgs
{
    private Action? _complete;
    private bool _completed;

    public RefreshRequestedEventArgs()
    {
    }

    /// <summary>Ends the refresh now: the content springs back.</summary>
    public void Complete()
    {
        if (_completed)
        {
            return;
        }

        _completed = true;
        _complete?.Invoke();
    }

    /// <summary>The work of the refresh: the content springs back when it finishes.</summary>
    public Threading.Tasks.Task? Deferral { get; set; }

    internal bool IsCompleted => _completed;

    /// <summary>Called by the core after the handlers returned: <paramref name="complete"/> runs when the refresh ends.</summary>
    internal void Track(Action complete)
    {
        _complete = complete;
        if (_completed || Deferral is not { } task || task.IsCompleted)
        {
            _completed = false;
            Complete();
            return;
        }

        task.ContinueWith(_ => NTDispatcher.Post(Complete), Threading.Tasks.TaskScheduler.Default);
    }
}

/// <summary>The arguments of <see cref="ListView.ItemSwiped"/>.</summary>
public class ListViewItemSwipedEventArgs : HandledEventArgs
{
    public ListViewItemSwipedEventArgs(ListViewItem item, SwipeDirection direction)
    {
        Item = item;
        Direction = direction;
    }

    public ListViewItem Item { get; }

    public SwipeDirection Direction { get; }
}

/// <summary>The arguments of <see cref="DataGridView.RowSwiped"/>.</summary>
public class DataGridViewRowSwipedEventArgs : HandledEventArgs
{
    public DataGridViewRowSwipedEventArgs(int rowIndex, SwipeDirection direction)
    {
        RowIndex = rowIndex;
        Direction = direction;
    }

    public int RowIndex { get; }

    public SwipeDirection Direction { get; }
}
