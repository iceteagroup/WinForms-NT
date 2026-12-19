// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Animation;

/// <summary>
///  Plays one animation on one control, ticked by <see cref="NTAnimationClock"/>: the local time from the clock (with
///  pauses and the playback rate), and what the subclass applies at that time.
/// </summary>
internal abstract class NTAnimationPlayer
{
    private TimeSpan _start;
    private double _pausedAt = -1;
    private bool _started;

    protected NTAnimationPlayer(Control target)
    {
        Target = target;
        Handle = new AnimationHandle(this);
    }

    internal Control Target { get; }

    internal AnimationHandle Handle { get; }

    internal virtual Animation? Animation => null;

    internal virtual string Description => GetType().Name;

    internal double Rate { get; private set; } = 1;

    /// <summary>The local time (milliseconds, scaled by the rate) at the last tick.</summary>
    internal double CurrentLocalTime { get; private set; }

    /// <summary>Whether the player is still ticked (not finished, canceled or held).</summary>
    internal bool IsPlaying => Handle.IsActive;

    /// <summary>Starts the player at the clock's current time (or completes it at once with reduced motion).</summary>
    internal AnimationHandle Start()
    {
        _start = NTAnimationClock.Now;
        _started = true;
        NTAnimationPlayers.Add(Target, this);
        OnStart();
        if (Handle.IsActive && NTAnimationSettings.IsReducedMotion)
        {
            FinishNow();
            return Handle;
        }

        if (Handle.IsActive)
        {
            // The first frame now: the values at time 0 (a fade-in starts invisible, not one frame late).
            Apply(0);
            if (Handle.IsActive)
            {
                NTAnimationClock.Add(this);
            }
        }

        return Handle;
    }

    /// <summary>Called by the clock at each frame; returns whether the player still needs frames.</summary>
    internal bool Tick(TimeSpan now)
    {
        if (!Handle.IsActive)
        {
            return false;
        }

        if (Target.IsDisposed)
        {
            Cancel();
            Handle.Complete(AnimationState.Canceled);
            return false;
        }

        if (Handle.State == AnimationState.Paused)
        {
            return true;
        }

        double local = Math.Max(0, (now - _start).TotalMilliseconds * Rate);
        if (Handle.State == AnimationState.Pending)
        {
            Handle.State = AnimationState.Running;
        }

        Apply(local);
        return Handle.IsActive;
    }

    /// <summary>Applies the values at <paramref name="local"/>; completes the handle (<see cref="Finished"/>) when it is over.</summary>
    private void Apply(double local)
    {
        CurrentLocalTime = local;
        if (ApplyAt(local))
        {
            Finished();
        }
    }

    /// <summary>Applies the values at the local time; returns whether the animation is over.</summary>
    protected abstract bool ApplyAt(double localTime);

    /// <summary>Applies the values of the end (the animation is over).</summary>
    protected abstract void ApplyEnd();

    /// <summary>Removes the effects of the player (cancel, or the end without a forwards fill).</summary>
    protected abstract void RemoveEffects();

    /// <summary>Whether the values of the end stay applied after the end (a forwards fill).</summary>
    protected virtual bool HoldsEnd => false;

    protected virtual void OnStart()
    {
    }

    private void Finished()
    {
        NTAnimationClock.Remove(this);
        if (!HoldsEnd)
        {
            RemoveEffects();
            NTAnimationPlayers.Remove(Target, this);
        }
        else
        {
            OnHeld();
        }

        Handle.Complete(AnimationState.Finished);
    }

    /// <summary>The player ended and keeps its end values (a forwards fill).</summary>
    protected virtual void OnHeld()
    {
    }

    internal void FinishNow()
    {
        if (!Handle.IsActive)
        {
            return;
        }

        ApplyEnd();
        Finished();
    }

    internal void Cancel()
    {
        NTAnimationClock.Remove(this);
        RemoveEffects();
        NTAnimationPlayers.Remove(Target, this);
    }

    internal void Pause()
    {
        _pausedAt = CurrentLocalTime;
        NTAnimationClock.Remove(this);
    }

    internal void Resume()
    {
        if (_pausedAt >= 0)
        {
            _start = NTAnimationClock.Now - TimeSpan.FromMilliseconds(_pausedAt / Rate);
            _pausedAt = -1;
            NTAnimationClock.Add(this);
        }
    }

    internal void SetRate(double rate)
    {
        if (_started && Handle.State != AnimationState.Paused)
        {
            double local = Math.Max(0, (NTAnimationClock.Now - _start).TotalMilliseconds * Rate);
            _start = NTAnimationClock.Now - TimeSpan.FromMilliseconds(local / rate);
        }
        Rate = rate;
    }
}

/// <summary>The players of each control (for <see cref="ControlAnimationExtensions.StopAnimations(Control)"/>, transitions replacing each other).</summary>
internal static class NTAnimationPlayers
{
    internal static void Add(Control control, NTAnimationPlayer player)
        => (control.NTAnimationPlayers ??= []).Add(player);

    internal static void Remove(Control control, NTAnimationPlayer player)
    {
        if (control.NTAnimationPlayers is { } players)
        {
            players.Remove(player);
            if (players.Count == 0)
            {
                control.NTAnimationPlayers = null;
            }
        }
    }

    internal static NTAnimationPlayer[] Of(Control control) => control.NTAnimationPlayers is { } players ? [.. players] : [];
}

/// <summary>The global switches of the animations (reduced motion).</summary>
internal static class NTAnimationSettings
{
    /// <summary>The AppContext switch that turns animations off (they jump to their end).</summary>
    internal const string DisabledSwitch = "System.Windows.Forms.Animations.Disabled";

    /// <summary>
    ///  Whether animations jump to their end: <see cref="AnimationSettings.ReduceMotion"/> when set, else the environment
    ///  variable WINFORMS_NT_ANIMATIONS=0, the AppContext switch, <see cref="SystemInformation.UIEffectsEnabled"/> and
    ///  the platform's reduce motion setting.
    /// </summary>
    internal static bool IsReducedMotion
    {
        get
        {
            if (AnimationSettings.ReduceMotion is { } value)
            {
                return value;
            }

            if (Environment.GetEnvironmentVariable("WINFORMS_NT_ANIMATIONS") is "0" or "false" or "off")
            {
                return true;
            }

            if (AppContext.TryGetSwitch(DisabledSwitch, out bool disabled) && disabled)
            {
                return true;
            }

            if (!SystemInformation.UIEffectsEnabled)
            {
                return true;
            }

            try
            {
                return NTPlatform.Current.PrefersReducedMotion;
            }
            catch (Exception ex) when (!ex.IsCriticalException())
            {
                return false;
            }
        }
    }
}
