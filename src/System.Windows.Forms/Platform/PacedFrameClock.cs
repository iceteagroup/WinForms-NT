// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform;

/// <summary>
///  A frame clock paced by the refresh rate of the display, for platforms that cannot wait for the vertical blank: a
///  background thread delivers the frames on a grid of <see cref="FrameInterval"/> (one frame per refresh, aligned to
///  a vertical blank when the platform knows one, <see cref="SetVerticalBlank"/>), with the time of the grid point as
///  the frame time. It runs only while frames are requested.
/// </summary>
/// <remarks>
///  Used by the X11 backend (the refresh rate of the RandR mode, when the Present extension cannot notify the frames),
///  the SDL3 backend (SDL_GetCurrentDisplayMode) and the macOS backend when its display link cannot start.
/// </remarks>
public sealed class PacedFrameClock : IPlatformFrameClock, IDisposable
{
    private readonly object _lock = new();
    private readonly List<Action<TimeSpan>> _callbacks = [];
    private Thread? _thread;
    private bool _disposed;
    private double _refreshRate = 60;
    private TimeSpan _phase;

    /// <param name="refreshRate">The refresh rate of the display, in hertz (60 when it is unknown).</param>
    public PacedFrameClock(double refreshRate = 60)
    {
        RefreshRate = refreshRate;
        _phase = Stopwatch.GetElapsedTime(0);
    }

    /// <summary>
    ///  The refresh rate of the display in hertz. Values outside 1 to 1000 (unknown: 0, NaN) mean 60. Platforms update
    ///  it when the displays change.
    /// </summary>
    public double RefreshRate
    {
        get => _refreshRate;
        set => _refreshRate = Sanitize(value);
    }

    /// <summary>The time between two frames: one refresh.</summary>
    public TimeSpan FrameInterval => TimeSpan.FromTicks((long)Math.Round(TimeSpan.TicksPerSecond / _refreshRate));

    /// <summary>The number of frames delivered (diagnostics, tests).</summary>
    public long FrameCount { get; private set; }

    /// <summary>A refresh rate a display reported, or 60 when it is not a plausible one.</summary>
    public static double Sanitize(double refreshRate) => refreshRate is >= 1 and <= 1000 ? refreshRate : 60;

    /// <summary>Aligns the frames to <paramref name="time"/>, the time of a vertical blank on the <see cref="Stopwatch"/> clock.</summary>
    public void SetVerticalBlank(TimeSpan time) => _phase = time;

    /// <summary>
    ///  The first frame of the grid (<paramref name="phase"/> plus a whole number of <paramref name="interval"/>) strictly
    ///  after <paramref name="now"/>.
    /// </summary>
    public static TimeSpan NextFrameTime(TimeSpan now, TimeSpan phase, TimeSpan interval)
    {
        if (interval <= TimeSpan.Zero)
        {
            return now;
        }

        long frames = (long)Math.Floor((double)(now - phase).Ticks / interval.Ticks) + 1;
        TimeSpan next = phase + TimeSpan.FromTicks(frames * interval.Ticks);
        return next > now ? next : next + interval;
    }

    public void RequestFrame(Action<TimeSpan> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _callbacks.Add(callback);
            if (_thread is null)
            {
                _thread = new Thread(Run) { IsBackground = true, Name = "WinForms-NT paced frame clock" };
                _thread.Start();
            }
            else
            {
                Monitor.Pulse(_lock);
            }
        }
    }

    private void Run()
    {
        while (true)
        {
            lock (_lock)
            {
                while (_callbacks.Count == 0 && !_disposed)
                {
                    // Idle: nothing animates. The thread waits (and ends after a while without requests).
                    if (!Monitor.Wait(_lock, TimeSpan.FromSeconds(5)) && _callbacks.Count == 0)
                    {
                        _thread = null;
                        return;
                    }
                }

                if (_disposed)
                {
                    _thread = null;
                    return;
                }
            }

            TimeSpan frame = NextFrameTime(Stopwatch.GetElapsedTime(0), _phase, FrameInterval);
            WaitUntil(frame);

            Action<TimeSpan>[] callbacks;
            lock (_lock)
            {
                callbacks = [.. _callbacks];
                _callbacks.Clear();
                FrameCount++;
            }

            foreach (Action<TimeSpan> callback in callbacks)
            {
                callback(frame);
            }
        }
    }

    /// <summary>Sleeps until <paramref name="time"/> (the last millisecond yielding: sleeps are coarse).</summary>
    private static void WaitUntil(TimeSpan time)
    {
        while (true)
        {
            TimeSpan remaining = time - Stopwatch.GetElapsedTime(0);
            if (remaining <= TimeSpan.Zero)
            {
                return;
            }

            if (remaining > TimeSpan.FromMilliseconds(2))
            {
                Thread.Sleep(remaining - TimeSpan.FromMilliseconds(1));
            }
            else
            {
                Thread.Yield();
            }
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            _callbacks.Clear();
            Monitor.PulseAll(_lock);
        }
    }
}

/// <summary>
///  A frame clock driven by display callbacks of the platform (CVDisplayLink, the Present extension): the platform calls
///  <see cref="OnVerticalBlank"/> at each refresh while the source runs. The source is started when frames are
///  requested and stopped after <see cref="IdleFrames"/> refreshes without a request. When it does not answer (no
///  display, a window off every monitor) the waiting frames go through a paced clock (<see cref="Fallback"/>) and the
///  source is stopped, to be started again by the next request; a source that misses <see cref="MaxMissed"/> times in
///  a row is given up.
/// </summary>
/// <remarks>
///  The start and stop functions are called with the lock of the clock held, from the thread that requests a frame,
///  the thread of <see cref="OnVerticalBlank"/> or a timer thread: they must not block on the source's callback.
/// </remarks>
public sealed class DisplayLinkFrameClock : IPlatformFrameClock, IDisposable
{
    private readonly object _lock = new();
    private readonly List<Action<TimeSpan>> _callbacks = [];
    private readonly Func<bool> _start;
    private readonly Action _stop;
    private readonly Threading.Timer _watchdog;
    private int _idleFrames;
    private int _missed;
    private bool _disposed;

    /// <param name="start">Starts the native source; returns <see langword="false"/> when it cannot (the fallback is used).</param>
    /// <param name="stop">Stops the native source.</param>
    /// <param name="fallback">The clock used while the native source cannot deliver frames.</param>
    public DisplayLinkFrameClock(Func<bool> start, Action stop, PacedFrameClock fallback)
    {
        _start = start;
        _stop = stop;
        Fallback = fallback;
        _watchdog = new Threading.Timer(OnWatchdog);
    }

    /// <summary>The idle refreshes after which the native source is stopped.</summary>
    public const int IdleFrames = 8;

    /// <summary>The watchdog delays without a refresh after which the source is given up.</summary>
    public const int MaxMissed = 3;

    /// <summary>The clock used when the native source is not available or stopped answering.</summary>
    public PacedFrameClock Fallback { get; }

    /// <summary>Whether the native source runs.</summary>
    public bool IsRunning { get; private set; }

    /// <summary>Whether the native source stopped answering (the fallback delivers the frames from then on).</summary>
    public bool IsDisabled { get; private set; }

    /// <summary>The refreshes delivered by the native source (diagnostics, tests).</summary>
    public long VerticalBlankCount { get; private set; }

    /// <summary>How long a requested frame may wait for a refresh before the fallback delivers it.</summary>
    public TimeSpan WatchdogDelay => TimeSpan.FromTicks(Math.Max(Fallback.FrameInterval.Ticks * 4, TimeSpan.FromMilliseconds(50).Ticks));

    public void RequestFrame(Action<TimeSpan> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        bool fallback = false;
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            if (IsDisabled)
            {
                fallback = true;
            }
            else
            {
                _callbacks.Add(callback);
                _idleFrames = 0;
                if (!IsRunning)
                {
                    bool started;
                    try
                    {
                        started = _start();
                    }
                    catch (Exception ex) when (!ex.IsCriticalException())
                    {
                        started = false;
                    }

                    if (started)
                    {
                        IsRunning = true;
                    }
                    else
                    {
                        _callbacks.Remove(callback);
                        fallback = true;
                    }
                }

                if (IsRunning)
                {
                    _watchdog.Change(WatchdogDelay, Timeout.InfiniteTimeSpan);
                }
            }
        }

        if (fallback)
        {
            Fallback.RequestFrame(callback);
        }
    }

    /// <summary>A refresh of the display at <paramref name="time"/> (Stopwatch clock); any thread.</summary>
    public void OnVerticalBlank(TimeSpan time)
    {
        Action<TimeSpan>[] callbacks;
        lock (_lock)
        {
            if (!IsRunning || _disposed)
            {
                return;
            }

            VerticalBlankCount++;
            _missed = 0;
            Fallback.SetVerticalBlank(time);
            if (_callbacks.Count == 0)
            {
                if (++_idleFrames >= IdleFrames)
                {
                    StopSource();
                }

                return;
            }

            callbacks = [.. _callbacks];
            _callbacks.Clear();
            _watchdog.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }

        foreach (Action<TimeSpan> callback in callbacks)
        {
            callback(time);
        }
    }

    private void OnWatchdog(object? state)
    {
        Action<TimeSpan>[] callbacks;
        lock (_lock)
        {
            if (_disposed || _callbacks.Count == 0)
            {
                return;
            }

            // No refresh came: the waiting frames go through the fallback and the source is stopped (the next request
            // starts it again); a source that keeps missing is given up.
            callbacks = [.. _callbacks];
            _callbacks.Clear();
            if (++_missed >= MaxMissed)
            {
                IsDisabled = true;
            }

            StopSource();
        }

        foreach (Action<TimeSpan> callback in callbacks)
        {
            Fallback.RequestFrame(callback);
        }
    }

    /// <summary>Called with the lock held.</summary>
    private void StopSource()
    {
        if (!IsRunning)
        {
            return;
        }

        IsRunning = false;
        _idleFrames = 0;
        try
        {
            _stop();
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            _callbacks.Clear();
            StopSource();
        }

        _watchdog.Dispose();
        Fallback.Dispose();
    }
}
