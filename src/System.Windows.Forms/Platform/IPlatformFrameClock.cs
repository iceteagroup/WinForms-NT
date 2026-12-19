// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform;

/// <summary>
///  Optional capability of an <see cref="IPlatform"/>: calls back at the display's frames (vsync), so that animations
///  (<see cref="Animation.Animation"/>) produce one frame per refresh with the time of that refresh. Without it,
///  WinForms-NT ticks animations with a dispatcher timer of about 60 Hz.
/// </summary>
/// <remarks>
///  Times are on the <see cref="Stopwatch"/> clock (<see cref="Stopwatch.GetTimestamp"/> converted to a
///  <see cref="TimeSpan"/>): Android's Choreographer frame time (System.nanoTime) and iOS's CADisplayLink timestamps
///  (mach absolute time) are already on it. A frame time more than a second away from <see cref="Now"/> is replaced by
///  the current time.
/// </remarks>
public interface IPlatformFrameClock
{
    /// <summary>The current time on the clock of the frame times (the <see cref="Stopwatch"/> clock by default).</summary>
    TimeSpan Now => Stopwatch.GetElapsedTime(0);

    /// <summary>
    ///  Calls <paramref name="callback"/> once, at the next display frame, with the time of that frame. The callback may
    ///  run on any thread (WinForms-NT posts the tick to the UI thread). Requests made before a frame are served by the
    ///  same frame.
    /// </summary>
    void RequestFrame(Action<TimeSpan> callback);
}

/// <summary>
///  A frame clock driven by a background thread that waits for the display's vertical blank (<c>DwmFlush</c> on
///  Windows) with a function supplied by a backend, or sleeps for a frame of <see cref="FallbackInterval"/>. The thread
///  runs only while frames are requested.
/// </summary>
public sealed class ThreadFrameClock : IPlatformFrameClock, IDisposable
{
    private readonly Func<bool>? _waitForVerticalBlank;
    private readonly object _lock = new();
    private readonly List<Action<TimeSpan>> _callbacks = [];
    private Thread? _thread;
    private bool _disposed;

    /// <param name="waitForVerticalBlank">
    ///  Blocks until the next vertical blank and returns <see langword="true"/>, or returns <see langword="false"/> when it
    ///  cannot (no compositor): the thread then sleeps for <see cref="FallbackInterval"/>.
    /// </param>
    public ThreadFrameClock(Func<bool>? waitForVerticalBlank = null) => _waitForVerticalBlank = waitForVerticalBlank;

    /// <summary>The frame interval when the vertical blank cannot be waited for (16 ms).</summary>
    public TimeSpan FallbackInterval { get; init; } = TimeSpan.FromMilliseconds(16);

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
                _thread = new Thread(Run) { IsBackground = true, Name = "WinForms-NT frame clock" };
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

            bool waited = false;
            try
            {
                waited = _waitForVerticalBlank?.Invoke() == true;
            }
            catch (Exception ex) when (!ex.IsCriticalException())
            {
            }

            if (!waited)
            {
                Thread.Sleep(FallbackInterval);
            }

            Action<TimeSpan>[] callbacks;
            lock (_lock)
            {
                callbacks = [.. _callbacks];
                _callbacks.Clear();
            }

            TimeSpan now = Stopwatch.GetElapsedTime(0);
            foreach (Action<TimeSpan> callback in callbacks)
            {
                callback(now);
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
