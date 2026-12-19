// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;

namespace System.Windows.Forms.Animation;

/// <summary>
///  The clock of the animations, on the UI thread: one tick per display frame for all the players that are running,
///  with the time of the frame. It asks the platform for the next frame (<see cref="IPlatformFrameClock"/>:
///  Choreographer, CADisplayLink, a vsync-paced thread) or, without one, starts a dispatcher timer of about 60 Hz.
///  Nothing is requested while nothing animates. The values come from the frame time, so a late frame catches up
///  instead of slowing the animation down.
/// </summary>
internal static class NTAnimationClock
{
    private static readonly List<NTAnimationPlayer> s_players = [];
    private static bool s_frameRequested;
    private static int s_generation;
    private static NTTimer? s_timer;
    private static TimeSpan s_lastFrame;

    /// <summary>The frame interval of the timer used without a platform frame clock.</summary>
    internal const int FallbackInterval = 16;

    /// <summary>The number of frames ticked (diagnostics, tests).</summary>
    internal static long FrameCount { get; private set; }

    /// <summary>Whether a player is running.</summary>
    internal static bool IsActive => s_players.Count > 0;

    /// <summary>The players being ticked.</summary>
    internal static int PlayerCount => s_players.Count;

    /// <summary>The current time of the animations: the platform frame clock's, else the <see cref="Stopwatch"/> clock.</summary>
    internal static TimeSpan Now => FrameClock?.Now ?? Stopwatch.GetElapsedTime(0);

    private static IPlatformFrameClock? FrameClock
    {
        get
        {
            try
            {
                return NTPlatform.Current.FrameClock;
            }
            catch (Exception ex) when (!ex.IsCriticalException())
            {
                return null;
            }
        }
    }

    internal static void Add(NTAnimationPlayer player)
    {
        if (!s_players.Contains(player))
        {
            s_players.Add(player);
        }

        RequestFrame();
    }

    internal static void Remove(NTAnimationPlayer player) => s_players.Remove(player);

    /// <summary>Only for tests: forgets every player.</summary>
    internal static void Reset()
    {
        s_players.Clear();
        s_frameRequested = false;
        s_generation++;
        s_timer?.Stop();
        s_timer = null;
        s_lastFrame = TimeSpan.Zero;
        NTControlVisual.ResetAll();
    }

    private static void RequestFrame()
    {
        if (s_frameRequested || s_players.Count == 0)
        {
            return;
        }

        s_frameRequested = true;
        int generation = ++s_generation;
        if (FrameClock is { } clock)
        {
            clock.RequestFrame(time => NTDispatcher.Post(() => OnFrame(generation, time)));
            return;
        }

        s_timer ??= new NTTimer(OnTimer) { Interval = FallbackInterval };
        if (!s_timer.Enabled)
        {
            s_timer.Start();
        }
    }

    private static void OnTimer()
    {
        s_timer?.Stop();
        OnFrame(s_generation, Now);
    }

    private static void OnFrame(int generation, TimeSpan time)
    {
        if (generation != s_generation)
        {
            return;
        }

        s_frameRequested = false;

        // A frame time on another clock (or far in the past) would jump the animations: the current time instead.
        TimeSpan now = Now;
        if ((time - now).Duration() > TimeSpan.FromSeconds(1))
        {
            time = now;
        }

        if (time < s_lastFrame)
        {
            time = s_lastFrame;
        }

        Tick(time);
    }

    /// <summary>Ticks every player at <paramref name="time"/>, then updates the composed controls and asks for the next frame.</summary>
    internal static void Tick(TimeSpan time)
    {
        s_lastFrame = time;
        FrameCount++;
        IsTicking = true;
        try
        {
            TickPlayers(time);
        }
        finally
        {
            IsTicking = false;
        }

        NTControlVisual.CommitAll();
        RequestFrame();
    }

    /// <summary>Whether the players are being ticked (their values are committed together after).</summary>
    internal static bool IsTicking { get; private set; }

    private static void TickPlayers(TimeSpan time)
    {
        foreach (NTAnimationPlayer player in s_players.ToArray())
        {
            bool running;
            try
            {
                running = player.Tick(time);
            }
            catch (Exception ex) when (!ex.IsCriticalException())
            {
                running = false;
                player.Cancel();
                player.Handle.Complete(AnimationState.Canceled);
                Application.OnThreadException(ex);
            }

            if (!running)
            {
                s_players.Remove(player);
            }
        }
    }
}
