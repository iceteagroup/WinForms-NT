// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

/// <summary>
///  The velocity of a finger when it is lifted, for the touch backends (Android, iOS): estimated from the last
///  <see cref="Window"/> milliseconds of its movement, so that a slow release after a fast drag (or a fast flick at the
///  end of a slow drag) gives the speed the finger had at the end, not its average over the drag.
/// </summary>
internal sealed class NTVelocityTracker
{
    private readonly List<(long Time, float X, float Y)> _samples = [];

    /// <summary>The span of movement the velocity is estimated from, in milliseconds.</summary>
    internal const int Window = 80;

    /// <summary>
    ///  A finger that did not move for this long before it was lifted stopped: no fling. (Touch screens report no move
    ///  while the finger holds still, so the last samples are old.)
    /// </summary>
    internal const int StoppedAfter = 40;

    /// <summary>Forgets the samples (a finger went down).</summary>
    internal void Clear() => _samples.Clear();

    /// <summary>Adds the position (logical units) of the finger at <paramref name="time"/> (milliseconds).</summary>
    internal void Add(long time, float x, float y)
    {
        if (_samples.Count > 0 && time < _samples[^1].Time)
        {
            // Out of order (another clock): start again.
            _samples.Clear();
        }

        _samples.Add((time, x, y));
        int keep = 0;
        while (keep < _samples.Count - 2 && time - _samples[keep].Time > Window)
        {
            keep++;
        }

        if (keep > 0)
        {
            _samples.RemoveRange(0, keep);
        }
    }

    /// <summary>
    ///  The velocity (logical units per millisecond) of the finger lifted at <paramref name="upTime"/>: the slope of a
    ///  least-squares line through the positions of the last <see cref="Window"/> milliseconds of movement; zero when
    ///  there are fewer than two of them or the finger stopped (<see cref="StoppedAfter"/>) before it was lifted.
    /// </summary>
    internal (float X, float Y) Compute(long upTime)
    {
        if (_samples.Count < 2 || upTime - _samples[^1].Time > StoppedAfter)
        {
            return (0, 0);
        }

        long last = _samples[^1].Time;
        int first = 0;
        while (first < _samples.Count - 2 && last - _samples[first].Time > Window)
        {
            first++;
        }

        int count = _samples.Count - first;
        double meanT = 0, meanX = 0, meanY = 0;
        for (int i = first; i < _samples.Count; i++)
        {
            meanT += _samples[i].Time - last;
            meanX += _samples[i].X;
            meanY += _samples[i].Y;
        }

        meanT /= count;
        meanX /= count;
        meanY /= count;
        double stt = 0, stx = 0, sty = 0;
        for (int i = first; i < _samples.Count; i++)
        {
            double t = _samples[i].Time - last - meanT;
            stt += t * t;
            stx += t * (_samples[i].X - meanX);
            sty += t * (_samples[i].Y - meanY);
        }

        if (stt <= 0)
        {
            // All the samples at the same time.
            return (0, 0);
        }

        return ((float)(stx / stt), (float)(sty / stt));
    }
}

/// <summary>
///  The motion of the content after a fling, for the touch backends: given the velocity of the finger, how far the
///  content has moved after a given time. The touch backends drive it from the display's frame callbacks
///  (Choreographer on Android, CADisplayLink on iOS) with the time of the frame, so every frame shows the position the
///  curve has at that frame, whatever the refresh rate and however late a callback ran.
/// </summary>
/// <remarks>
///  <para>
///   The velocity decays exponentially (time constant <see cref="TimeConstant"/>, the friction of the platform's own
///   scroll views) and, in addition, by a constant <see cref="EndVelocity"/> per <see cref="TimeConstant"/>:
///   <c>dv/dt = -(v + EndVelocity) / TimeConstant</c>. The velocity therefore reaches zero at a finite time, quickly at
///   the end, instead of creeping towards zero forever: the scroll position is in whole logical pixels (2 to 3 device
///   pixels on a phone), and a motion slower than about one logical pixel per frame shows as single-pixel jumps every
///   few frames, which looked choppy.
///  </para>
///  <para>
///   <c>v(t) = (v0 + k) e^(-t/T) - k</c> and <c>x(t) = T (v0 + k) (1 - e^(-t/T)) - k t</c>, with <c>k</c> the end velocity
///   and <c>T</c> the time constant. The fling ends when the velocity falls below <see cref="StopVelocity"/>, at
///   <c>T ln((v0 + k) / (stop + k))</c>, a couple of logical pixels before the curve would stop by itself: below it,
///   steps of one logical pixel come less often than every 25 ms, which shows as a crawl.
///  </para>
/// </remarks>
internal sealed class NTFling
{
    private readonly Axis _x;
    private readonly Axis _y;
    private int _deliveredX;
    private int _deliveredY;

    /// <param name="velocityX">The horizontal velocity of the content, in logical units per millisecond.</param>
    /// <param name="velocityY">The vertical velocity of the content, in logical units per millisecond.</param>
    /// <param name="timeConstant">The time constant of the exponential decay, in milliseconds.</param>
    /// <param name="endVelocity">The constant part of the deceleration, in logical units per millisecond.</param>
    /// <param name="stopVelocity">The velocity at which the fling ends, in logical units per millisecond.</param>
    internal NTFling(float velocityX, float velocityY, double timeConstant = TimeConstant, double endVelocity = EndVelocity, double stopVelocity = StopVelocity)
    {
        _x = new Axis(velocityX, timeConstant, endVelocity, stopVelocity);
        _y = new Axis(velocityY, timeConstant, endVelocity, stopVelocity);
        Duration = Math.Max(_x.Duration, _y.Duration);
    }

    /// <summary>
    ///  The time constant of the decay, in milliseconds: Android's scroll views lose about 5% of their speed per 16 ms
    ///  frame at the start of a fling (the previous fling of the touch backends did exactly that).
    /// </summary>
    internal const double TimeConstant = 325;

    /// <summary>
    ///  The constant part of the deceleration (logical units per millisecond): the speed lost per time constant on top of
    ///  the exponential decay. About a logical pixel per 60 Hz frame: the fling ends within a fifth of a second of
    ///  slowing down to that speed.
    /// </summary>
    internal const double EndVelocity = 0.08;

    /// <summary>
    ///  The velocity at which a fling ends, in logical units per millisecond: a logical pixel per 25 ms. The content
    ///  stops from 40 logical pixels per second, a couple of pixels short of where the curve comes to rest.
    /// </summary>
    internal const double StopVelocity = 0.04;

    /// <summary>The slowest fling, in logical units per millisecond (Android's minimum fling velocity is 50 dp/s).</summary>
    internal const float MinimumVelocity = 0.1f;

    /// <summary>How long the fling lasts, in milliseconds.</summary>
    internal double Duration { get; }

    /// <summary>The distance the content moves in total, in logical units.</summary>
    internal (double X, double Y) Distance => (_x.Offset(_x.Duration), _y.Offset(_y.Duration));

    /// <summary>The distance the content moved after <paramref name="elapsed"/> milliseconds, in logical units.</summary>
    internal (double X, double Y) Offset(double elapsed) => (_x.Offset(elapsed), _y.Offset(elapsed));

    /// <summary>The velocity of the content after <paramref name="elapsed"/> milliseconds, in logical units per millisecond.</summary>
    internal (double X, double Y) Velocity(double elapsed) => (_x.Velocity(elapsed), _y.Velocity(elapsed));

    /// <summary>Whether the fling is over after <paramref name="elapsed"/> milliseconds.</summary>
    internal bool IsFinished(double elapsed) => elapsed >= Duration;

    /// <summary>
    ///  The whole logical pixels to move by for the frame at <paramref name="elapsed"/> milliseconds: the rounded position
    ///  of the curve minus what was moved so far (a late frame catches up, two frames at the same time move once).
    /// </summary>
    internal (int X, int Y) Step(double elapsed)
    {
        (double x, double y) = Offset(Math.Min(elapsed, Duration));
        int targetX = (int)Math.Round(x, MidpointRounding.AwayFromZero);
        int targetY = (int)Math.Round(y, MidpointRounding.AwayFromZero);
        (int X, int Y) step = (targetX - _deliveredX, targetY - _deliveredY);
        _deliveredX = targetX;
        _deliveredY = targetY;
        return step;
    }

    private readonly struct Axis
    {
        private readonly double _sign;
        private readonly double _v0;
        private readonly double _tau;
        private readonly double _k;

        internal Axis(double velocity, double timeConstant, double endVelocity, double stopVelocity)
        {
            _sign = Math.Sign(velocity);
            _v0 = Math.Abs(velocity);
            _tau = Math.Max(1, timeConstant);
            _k = Math.Max(1e-6, endVelocity);
            stopVelocity = Math.Max(0, stopVelocity);
            Duration = _v0 > stopVelocity ? _tau * Math.Log((_v0 + _k) / (stopVelocity + _k)) : 0;
        }

        internal double Duration { get; }

        internal double Offset(double t)
        {
            t = Math.Clamp(t, 0, Duration);
            return _sign * ((_tau * (_v0 + _k) * (1 - Math.Exp(-t / _tau))) - (_k * t));
        }

        internal double Velocity(double t)
            => t >= Duration ? 0 : _sign * Math.Max(0, ((_v0 + _k) * Math.Exp(-Math.Max(0, t) / _tau)) - _k);
    }
}
