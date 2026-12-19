// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

/// <summary>
///  The pinch of a control that zooms itself (OrgChart, GanttView, MapView: docs/TOUCH-GESTURES.md, "Decisions"): it
///  takes the <see cref="Control.Pinch"/> gesture unless a handler of the application took it first, and turns the
///  fingers' scale into its zoom, continuously or in steps (zoom levels: one each time the scale passes
///  <see cref="StepFactor"/> more).
/// </summary>
internal sealed class NTPinchZoom(float stepFactor)
{
    private bool _mine;
    private int _steps;

    /// <summary>The scale of one step (1: continuous).</summary>
    internal float StepFactor { get; } = stepFactor;

    /// <summary>
    ///  After the control's <c>OnPinch</c> raised the event: in Began, takes the pinch if the application did not.
    ///  Returns the zoom to apply now: a factor (continuous) or a number of steps (stepped), or null.
    /// </summary>
    internal float? Take(PinchEventArgs e)
    {
        switch (e.Phase)
        {
            case GesturePhase.Began:
                _mine = !e.Handled;
                _steps = 0;
                e.Handled = true;
                return null;

            case GesturePhase.Changed when _mine:
                if (StepFactor <= 1)
                {
                    return e.ScaleDelta;
                }

                int steps = (int)Math.Truncate(Math.Log(Math.Max(e.Scale, 0.001f)) / Math.Log(StepFactor));
                int change = steps - _steps;
                _steps = steps;
                return change == 0 ? null : change;

            default:
                _mine = _mine && e.Phase == GesturePhase.Changed;
                return null;
        }
    }
}
