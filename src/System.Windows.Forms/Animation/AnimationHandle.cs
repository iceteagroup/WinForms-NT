// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Animation;

/// <summary>The state of a running animation (see <see cref="AnimationHandle"/>).</summary>
public enum AnimationState
{
    /// <summary>Started, waiting for its first frame (or in its delay).</summary>
    Pending,

    /// <summary>Playing.</summary>
    Running,

    /// <summary>Paused with <see cref="AnimationHandle.Pause"/>.</summary>
    Paused,

    /// <summary>Ended (or ended early with <see cref="AnimationHandle.Finish"/>). Values kept by the fill mode stay applied.</summary>
    Finished,

    /// <summary>Stopped with <see cref="AnimationHandle.Cancel"/> or <see cref="ControlAnimationExtensions.StopAnimations(Control)"/>: its effects are removed.</summary>
    Canceled,
}

/// <summary>
///  An animation playing on a control: its state, its completion and its playback controls (the CSS
///  <c>Animation</c> object of the Web Animations API). Returned by
///  <see cref="ControlAnimationExtensions.Animate(Control, Animation)"/> and
///  <see cref="ControlAnimationExtensions.AnimateTo(Control, string, object, TimeSpan, Easing?)"/>. All members must be
///  used on the UI thread.
/// </summary>
public sealed class AnimationHandle
{
    private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly NTAnimationPlayer _player;

    internal AnimationHandle(NTAnimationPlayer player) => _player = player;

    /// <summary>The control being animated.</summary>
    public Control Target => _player.Target;

    /// <summary>The keyframe animation, or <see langword="null"/> for a property transition (AnimateTo).</summary>
    public Animation? Animation => _player.Animation;

    /// <summary>The current state.</summary>
    public AnimationState State { get; internal set; } = AnimationState.Pending;

    /// <summary>
    ///  Completes when the animation finishes; canceled (a <see cref="TaskCanceledException"/> when awaited) when it is
    ///  canceled, like the <c>finished</c> promise of CSS animations. Never completes for an infinite animation that is
    ///  not finished or canceled.
    /// </summary>
    public Task Completion => _completion.Task;

    /// <summary>Raised on the UI thread when the animation finishes or is canceled (<see cref="State"/> tells which).</summary>
    public event EventHandler? Completed;

    /// <summary>The time since the start, delay included, in the time of the animation (scaled by <see cref="PlaybackRate"/>).</summary>
    public TimeSpan CurrentTime => TimeSpan.FromMilliseconds(_player.CurrentLocalTime);

    /// <summary>
    ///  The speed of the playback: 1 is normal, 2 twice as fast, 0.5 half as fast. Must be positive (play
    ///  <see cref="AnimationDirection.Reverse"/> to go backwards). Changing it keeps the current position.
    /// </summary>
    public double PlaybackRate
    {
        get => _player.Rate;
        set
        {
            if (!(value > 0) || double.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }

            _player.SetRate(value);
        }
    }

    /// <summary>Whether the animation still plays or is paused (not finished or canceled).</summary>
    public bool IsActive => State is AnimationState.Pending or AnimationState.Running or AnimationState.Paused;

    /// <summary>Pauses the animation where it is; <see cref="Resume"/> continues from there.</summary>
    public void Pause()
    {
        if (State is AnimationState.Pending or AnimationState.Running)
        {
            _player.Pause();
            State = AnimationState.Paused;
        }
    }

    /// <summary>Continues a paused animation.</summary>
    public void Resume()
    {
        if (State == AnimationState.Paused)
        {
            _player.Resume();
            State = AnimationState.Running;
        }
    }

    /// <summary>Stops the animation and removes its effects (the control shows its own values again).</summary>
    public void Cancel()
    {
        if (IsActive || State == AnimationState.Finished)
        {
            bool wasActive = IsActive;
            _player.Cancel();
            if (wasActive)
            {
                Complete(AnimationState.Canceled);
            }
        }
    }

    /// <summary>Jumps to the end: the values of the end are applied (and kept with a forwards fill mode) and the animation completes.</summary>
    public void Finish()
    {
        if (IsActive)
        {
            _player.FinishNow();
        }
    }

    internal void Complete(AnimationState state)
    {
        if (!IsActive)
        {
            return;
        }

        State = state;
        if (state == AnimationState.Canceled)
        {
            _completion.TrySetCanceled();
        }
        else
        {
            _completion.TrySetResult();
        }

        Completed?.Invoke(this, EventArgs.Empty);
    }

    public override string ToString() => $"{_player.Description} on {Target.Name}: {State}";
}
