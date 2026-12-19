// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.Platform.Wayland;

/// <summary>A window that touch input goes to: the Wayland windows, and a stand-in in the tests.</summary>
internal interface IWaylandTouchWindow : INTTouchWindow
{
    void OnPointerEnter(PointF position);

    void OnPointerMotion(PointF position);

    void OnPointerButton(PointF position, MouseButtons button, bool down, int clicks);

    void OnPointerLeave();

    void INTTouchWindow.PointerEnter(PointF position) => OnPointerEnter(position);

    void INTTouchWindow.PointerMotion(PointF position) => OnPointerMotion(position);

    void INTTouchWindow.PointerButton(PointF position, MouseButtons button, bool down, int clicks) => OnPointerButton(position, button, down, clicks);

    void INTTouchWindow.PointerLeave() => OnPointerLeave();
}

/// <summary>
///  Touch screens (<c>wl_touch</c>): the fingers go to the core's <see cref="NTTouchInput"/>, which turns them into the
///  input of Windows Forms as on every touch backend (taps, pans, flings, long presses, pinches; docs/TOUCH-GESTURES.md).
///  The fling runs on the event loop's timer (<see cref="StepFling"/>), on the clock of the touch events (the
///  compositor's, which the seat maps to <see cref="Environment.TickCount64"/>). A cancel (the compositor took the touch
///  for a gesture) cancels the mouse press.
/// </summary>
internal sealed class WaylandTouch(Func<PlatformMetrics> metrics, Action<MouseButtons> setButtons, Action<Keys>? setModifiers = null)
{
    /// <summary>Distance in logical units a finger may move before a press becomes a pan.</summary>
    internal const float TouchSlop = NTTouchInput.TouchSlop;

    /// <summary>Time a still finger takes to turn into a long press (mouse drag or right click).</summary>
    internal const int LongPressMs = NTTouchInput.LongPressMs;

    private readonly NTTouchInput _input = new(metrics, setButtons, setModifiers);

    /// <summary>Whether a finger is down.</summary>
    internal bool IsActive => _input.IsActive;

    /// <summary>Whether a fling runs.</summary>
    internal bool IsFlinging => _input.IsFlinging;

    internal void Down(IWaylandTouchWindow window, int id, PointF location, long time) => _input.Down(window, id, location, time);

    internal void Motion(int id, PointF location, long time) => _input.Move(id, location, time);

    internal void Up(int id, long time) => _input.Up(id, time);

    /// <summary>The compositor cancelled the touch sequence (it became one of its gestures).</summary>
    internal void Cancel() => _input.Cancel();

    /// <summary>Milliseconds until the next step of a fling (one frame), or <see langword="null"/>.</summary>
    internal int? MillisecondsToNextFrame() => _input.IsFlinging ? 16 : null;

    /// <summary>A step of the fling at <paramref name="now"/> (milliseconds, the clock of the touch events).</summary>
    internal void StepFling(long now) => _input.StepFling(now);
}
