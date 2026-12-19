// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>
///  The UI thread's work queue: cross-thread invocations, posted callbacks, timers and deferred painting. It replaces
///  the Windows message queue. There is one UI thread per application: the thread that first creates a top-level
///  window or calls <see cref="Application.Run()"/>.
/// </summary>
internal static class NTDispatcher
{
    private static readonly object s_lock = new();
    private static readonly Queue<Action> s_queue = new();
    private static readonly PriorityQueue<(NTTimer Timer, long Sequence), long> s_timers = new();
    private static Thread? s_uiThread;
    private static long s_timerSequence;

    /// <summary>The UI thread, or <see langword="null"/> before any window has been created.</summary>
    internal static Thread? UIThread => s_uiThread;

    internal static bool IsUIThread => s_uiThread is null || s_uiThread == Thread.CurrentThread;

    /// <summary>Makes the current thread the UI thread, if there is none yet.</summary>
    internal static void EnsureUIThread()
    {
        if (s_uiThread is null)
        {
            lock (s_lock)
            {
                s_uiThread ??= Thread.CurrentThread;
            }
        }
    }

    /// <summary>Only for tests: forgets the UI thread and all pending work.</summary>
    internal static void Reset()
    {
        lock (s_lock)
        {
            s_uiThread = null;
            s_queue.Clear();
            s_timers.Clear();
            s_running = 0;
        }

        Animation.NTAnimationClock.Reset();
    }

    /// <summary>Queues <paramref name="action"/> to run on the UI thread. Callable from any thread.</summary>
    internal static void Post(Action action)
    {
        lock (s_lock)
        {
            s_queue.Enqueue(action);
        }

        if (!IsUIThread || s_waiting || NeedsWakeupOutsideLoop)
        {
            NTPlatform.Current.Wakeup();
        }
    }

    private static volatile bool s_waiting;
    private static int s_running;

    // Where the platform's own event loop drives the dispatcher (IPlatform.CanBlock is false: a browser without
    // JSPI), work queued outside a pass (a continuation of the runtime, a timer started by one) needs a pass.
    private static bool NeedsWakeupOutsideLoop => s_running == 0 && NTPlatform.IsInitialized && !NTPlatform.Current.CanBlock;

    internal static bool HasPendingWork
    {
        get
        {
            lock (s_lock)
            {
                return s_queue.Count > 0;
            }
        }
    }

    /// <summary>Runs the queued callbacks (only those queued before the call).</summary>
    internal static bool RunQueued()
    {
        int count;
        lock (s_lock)
        {
            count = s_queue.Count;
        }

        bool any = count > 0;
        while (count-- > 0)
        {
            Action? action;
            lock (s_lock)
            {
                if (!s_queue.TryDequeue(out action))
                {
                    break;
                }
            }

            Application.InvokeWithExceptionHandling(action);
        }

        return any;
    }

    internal static void AddTimer(NTTimer timer)
    {
        lock (s_lock)
        {
            timer.Sequence = ++s_timerSequence;
            s_timers.Enqueue((timer, timer.Sequence), timer.DueTicks);
        }

        if (!IsUIThread || s_waiting || NeedsWakeupOutsideLoop)
        {
            NTPlatform.Current.Wakeup();
        }
    }

    /// <summary>Fires the timers that are due. Returns <see langword="true"/> if any fired.</summary>
    internal static bool RunTimers()
    {
        bool any = false;
        long now = Environment.TickCount64;
        while (true)
        {
            (NTTimer Timer, long Sequence) entry;
            lock (s_lock)
            {
                if (!s_timers.TryPeek(out entry, out long due) || due > now)
                {
                    break;
                }

                s_timers.Dequeue();
            }

            // A timer that was stopped or restarted after being queued has a different sequence: skip the stale entry.
            NTTimer timer = entry.Timer;
            if (!timer.Enabled || entry.Sequence != timer.Sequence)
            {
                continue;
            }

            any = true;
            timer.DueTicks = now + Math.Max(1, timer.Interval);
            AddTimer(timer);
            Application.InvokeWithExceptionHandling(timer.Fire);
        }

        return any;
    }

    /// <summary>The time until the next timer is due, or <see langword="null"/> when there are no timers.</summary>
    internal static TimeSpan? TimeToNextTimer()
    {
        lock (s_lock)
        {
            while (s_timers.TryPeek(out (NTTimer Timer, long Sequence) entry, out long due))
            {
                if (!entry.Timer.Enabled || entry.Sequence != entry.Timer.Sequence)
                {
                    s_timers.Dequeue();
                    continue;
                }

                return TimeSpan.FromMilliseconds(Math.Max(0, due - Environment.TickCount64));
            }

            return null;
        }
    }

    /// <summary>
    ///  Processes all available work once: platform events, queued callbacks, timers and painting. Waits for new
    ///  work for up to <paramref name="wait"/> when there is nothing to do (<see langword="null"/> waits forever,
    ///  <see cref="TimeSpan.Zero"/> never waits).
    /// </summary>
    internal static void RunOnce(TimeSpan? wait)
    {
        EnsureUIThread();
        IPlatform platform = NTPlatform.Current;
        s_running++;
        try
        {
            RunOnceCore(platform, wait);
        }
        finally
        {
            s_running--;
        }

        // The asynchronous dialogs and Application.RunAsync end here, where a blocking loop would test its condition.
        Application.NTAfterRunOnce();
    }

    private static void RunOnceCore(IPlatform platform, TimeSpan? wait)
    {
        bool busy = HasPendingWork || NTWindowManager.HasPendingPaint || NTScrollLayer.HasIdleWork;
        TimeSpan? timeout = busy ? TimeSpan.Zero : Min(wait, TimeToNextTimer());

        s_waiting = true;
        try
        {
            platform.ProcessEvents(timeout);
        }
        finally
        {
            s_waiting = false;
        }

        RunQueued();
        RunTimers();
        NTWindowManager.LayoutAndPaintAll();

        if (!HasPendingWork)
        {
            Application.RaiseIdle(EventArgs.Empty);
        }

        static TimeSpan? Min(TimeSpan? a, TimeSpan? b)
            => a is null ? b : b is null ? a : (a.Value < b.Value ? a : b);
    }
}

/// <summary>A timer driven by <see cref="NTDispatcher"/>; fires on the UI thread.</summary>
internal sealed class NTTimer
{
    private readonly Action _callback;
    private bool _enabled;

    internal NTTimer(Action callback) => _callback = callback;

    internal int Interval { get; set; } = 100;

    internal long DueTicks { get; set; }

    internal long Sequence { get; set; }

    internal bool Enabled
    {
        get => _enabled;
        set
        {
            if (value)
            {
                Start();
            }
            else
            {
                _enabled = false;
            }
        }
    }

    internal void Start()
    {
        _enabled = true;
        DueTicks = Environment.TickCount64 + Math.Max(1, Interval);
        NTDispatcher.AddTimer(this);
    }

    internal void Stop() => _enabled = false;

    internal void Fire()
    {
        if (_enabled)
        {
            _callback();
        }
    }
}
