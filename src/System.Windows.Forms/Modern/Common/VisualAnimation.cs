// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  A cheap value transition for the visual modern controls (meter fill, gauge sweep, chart fade): a WinForms timer
///  repaints the owner until the duration has elapsed. <see cref="Progress"/> goes from 0 to 1 with an ease curve.
/// </summary>
internal sealed class VisualAnimation : IDisposable
{
    private readonly Control _owner;
    private readonly int _duration;
    private Timer? _timer;
    private DateTime _start;

    internal VisualAnimation(Control owner, int durationMilliseconds)
    {
        _owner = owner;
        _duration = Math.Max(1, durationMilliseconds);
    }

    /// <summary>Whether a transition is running.</summary>
    internal bool IsRunning => _timer is not null;

    /// <summary>The eased progress of the running transition (1 when none runs).</summary>
    internal double Progress
    {
        get
        {
            if (_timer is null)
            {
                return 1;
            }

            double t = Math.Clamp((DateTime.UtcNow - _start).TotalMilliseconds / _duration, 0, 1);

            // CSS "ease" approximated by a smoothstep.
            return t * t * (3 - 2 * t);
        }
    }

    /// <summary>Interpolates from <paramref name="from"/> to <paramref name="to"/> with the current progress.</summary>
    internal double Interpolate(double from, double to) => from + (to - from) * Progress;

    /// <summary>Starts (or restarts) a transition when animations are enabled and the owner is shown.</summary>
    internal void Start()
    {
        if (!_owner.IsHandleCreated || !_owner.Visible || !SystemInformation.UIEffectsEnabled)
        {
            Stop();
            return;
        }

        _start = DateTime.UtcNow;
        if (_timer is null)
        {
            _timer = new Timer { Interval = 16 };
            _timer.Tick += OnTick;
            _timer.Start();
        }

        _owner.Invalidate();
    }

    internal void Stop()
    {
        if (_timer is not null)
        {
            _timer.Dispose();
            _timer = null;
            _owner.Invalidate();
        }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (_owner.IsDisposed || (DateTime.UtcNow - _start).TotalMilliseconds >= _duration)
        {
            Stop();
            return;
        }

        _owner.Invalidate();
    }

    public void Dispose() => Stop();
}
