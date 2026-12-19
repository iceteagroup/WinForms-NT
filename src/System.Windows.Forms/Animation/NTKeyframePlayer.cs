// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.CompilerServices;

namespace System.Windows.Forms.Animation;

/// <summary>
///  Plays an <see cref="Animation"/> (keyframes) on a control, or a list of animations played together (the list form
///  of the CSS shorthand): each one on its own timeline, a later one overriding (or adding to, with its
///  <see cref="Animation.Composition"/>) the properties of an earlier one. The player ends when every animation ended.
/// </summary>
internal sealed class NTKeyframePlayer : NTAnimationPlayer
{
    /// <summary>The size of a control before it was collapsed (the base of <see cref="Keyframe.HeightFactor"/>).</summary>
    private static readonly ConditionalWeakTable<Control, StrongBox<Size>> s_naturalSizes = [];

    private readonly Animation[] _animations;
    private bool _visual;
    private bool _animatesBack, _animatesFore, _animatesWidth, _animatesHeight;
    private Color _backValue, _foreValue;     // the property values before (Color.Empty: inherited)
    private AnimationBase _base;
    private Size _baseSize;
    private bool _appliedBack, _appliedFore;

    internal NTKeyframePlayer(Control target, Animation animation)
        : this(target, [animation])
    {
    }

    internal NTKeyframePlayer(Control target, Animation[] animations)
        : base(target)
    {
        if (animations.Length == 0)
        {
            throw new ArgumentException("No animation.", nameof(animations));
        }

        _animations = animations;
    }

    /// <summary>The first animation (its composition applies to the values of the list over earlier animations).</summary>
    internal override Animation Animation => _animations[0];

    /// <summary>The animations played together.</summary>
    internal IReadOnlyList<Animation> PlayedAnimations => _animations;

    internal override string Description => string.Join(", ", _animations.Select(a => a.Name));

    protected override bool HoldsEnd => _animations.Any(Holds);

    private static bool Holds(Animation animation) => animation.FillMode is AnimationFillMode.Forwards or AnimationFillMode.Both;

    /// <summary>The properties the animation sets (to replace finished animations that hold the same ones).</summary>
    private (bool Visual, bool Back, bool Fore, bool Width, bool Height) Covers
        => (_visual, _animatesBack, _animatesFore, _animatesWidth, _animatesHeight);

    protected override void OnStart()
    {
        Control target = Target;
        _visual = _animations.Any(a => a.HasVisualProperties);
        _animatesBack = _animations.Any(a => a.Keyframes.Any(k => k.BackColor is not null));
        _animatesFore = _animations.Any(a => a.Keyframes.Any(k => k.ForeColor is not null));
        _animatesWidth = _animations.Any(a => a.Keyframes.Any(k => k.WidthFactor is not null));
        _animatesHeight = _animations.Any(a => a.Keyframes.Any(k => k.HeightFactor is not null));

        // Finished animations that hold values this one sets are dropped (without restoring their values: this
        // animation takes the properties over, as a later CSS animation overrides an earlier one).
        foreach (NTAnimationPlayer other in NTAnimationPlayers.Of(target))
        {
            if (other != this && other is NTKeyframePlayer held && !held.IsPlaying && held.IsCoveredBy(Covers))
            {
                NTControlVisual.Remove(target, held);
                NTAnimationPlayers.Remove(target, held);
            }
        }

        _backValue = target.ShouldSerializeBackColor() ? target.BackColor : Color.Empty;
        _foreValue = target.ShouldSerializeForeColor() ? target.ForeColor : Color.Empty;
        _base = new AnimationBase(NTTheme.Resolve(target.BackColor), NTTheme.Resolve(target.ForeColor));

        _baseSize = target.Size;
        if (_animatesWidth || _animatesHeight)
        {
            StrongBox<Size> natural = s_naturalSizes.GetValue(target, _ => new StrongBox<Size>(target.Size));
            if (target.Width > 0 && target.Height > 0 && !IsHeldCollapsed(target))
            {
                natural.Value = target.Size;
            }

            _baseSize = new Size(
                _animatesWidth && natural.Value.Width > 0 ? natural.Value.Width : target.Width,
                _animatesHeight && natural.Value.Height > 0 ? natural.Value.Height : target.Height);
        }
    }

    private static bool IsHeldCollapsed(Control target) => target.Width == 0 || target.Height == 0;

    private bool IsCoveredBy((bool Visual, bool Back, bool Fore, bool Width, bool Height) other)
        => (!_visual || other.Visual) && (!_animatesBack || other.Back) && (!_animatesFore || other.Fore)
            && (!_animatesWidth || other.Width) && (!_animatesHeight || other.Height);

    protected override bool ApplyAt(double localTime)
    {
        AnimationValues? values = null;
        bool over = true;
        foreach (Animation animation in _animations)
        {
            double? progress = AnimationTimeline.Progress(animation, localTime, out AnimationPhase phase);
            if (progress is { } p)
            {
                values = Combine(values, animation, AnimationTimeline.Evaluate(animation, p, _base, ResolveColor));
            }

            over &= phase == AnimationPhase.After && !double.IsPositiveInfinity(animation.IterationCount);
        }

        Apply(values);
        return over;
    }

    protected override void ApplyEnd()
    {
        AnimationValues? values = null;
        foreach (Animation animation in _animations)
        {
            if (Holds(animation))
            {
                values = Combine(values, animation, AnimationTimeline.Evaluate(animation, EndProgress(animation), _base, ResolveColor));
            }
        }

        Apply(values);
    }

    /// <summary>The values of a list so far with those of the next <paramref name="animation"/> of the list over them.</summary>
    private static AnimationValues Combine(AnimationValues? under, Animation animation, AnimationValues values)
        => under is { } u ? AnimationValues.Compose(u, values, animation.Composition) : values;

    /// <summary>The progress of <paramref name="animation"/> at its end (where a forwards fill holds it).</summary>
    private static double EndProgress(Animation animation)
    {
        if (double.IsPositiveInfinity(animation.IterationCount) || animation.Duration <= TimeSpan.Zero)
        {
            return animation.Direction is AnimationDirection.Reverse or AnimationDirection.AlternateReverse ? 0 : 1;
        }

        double end = animation.Delay.TotalMilliseconds + (animation.Duration.TotalMilliseconds * animation.IterationCount);
        return AnimationTimeline.Progress(animation with { FillMode = AnimationFillMode.Both }, end + 1, out _) ?? 1;
    }

    private void Apply(AnimationValues? values)
    {
        Control target = Target;
        if (_visual)
        {
            NTControlVisual.SetValues(target, this, values);
        }

        if (_animatesBack)
        {
            if (values?.BackColor is { } back)
            {
                target.BackColor = back;
                _appliedBack = true;
            }
            else if (_appliedBack)
            {
                target.BackColor = _backValue;
                _appliedBack = false;
            }
        }

        if (_animatesFore)
        {
            if (values?.ForeColor is { } fore)
            {
                target.ForeColor = fore;
                _appliedFore = true;
            }
            else if (_appliedFore)
            {
                target.ForeColor = _foreValue;
                _appliedFore = false;
            }
        }

        if (_animatesWidth || _animatesHeight)
        {
            int width = _animatesWidth && values?.WidthFactor is { } wf ? (int)Math.Round(_baseSize.Width * Math.Max(0, wf)) : _baseSize.Width;
            int height = _animatesHeight && values?.HeightFactor is { } hf ? (int)Math.Round(_baseSize.Height * Math.Max(0, hf)) : _baseSize.Height;
            if (!_animatesWidth)
            {
                width = target.Width;
            }

            if (!_animatesHeight)
            {
                height = target.Height;
            }

            if (target.Size != new Size(width, height))
            {
                target.Size = new Size(width, height);
            }
        }
    }

    protected override void RemoveEffects() => Apply(null);

    protected override void OnHeld() => NTControlVisual.OnHeld(Target);

    /// <summary>Theme palette colors (<see cref="Animations.ThemeColor"/>) and system colors, as painted.</summary>
    private static Color ResolveColor(Color color)
    {
        if (!color.IsKnownColor && color.IsNamedColor && color.Name.StartsWith(Animations.ThemeColorPrefix, StringComparison.Ordinal))
        {
            return NTTheme.Current.GetColor(color.Name[Animations.ThemeColorPrefix.Length..], System.Drawing.SystemColors.Highlight);
        }

        return color.IsSystemColor ? NTTheme.Resolve(color) : color;
    }
}

/// <summary>Plays a transition of one property (<see cref="ControlAnimationExtensions.AnimateTo(Control, string, object, TimeSpan, Easing?)"/>).</summary>
internal sealed class NTTransitionPlayer<T> : NTAnimationPlayer, INTTransition
{
    private readonly Func<T> _get;
    private readonly Action<T> _set;
    private readonly Func<T, T, double, T> _interpolate;
    private readonly T _to;
    private readonly double _duration;
    private readonly Easing _easing;
    private T _from = default!;

    internal NTTransitionPlayer(Control target, string property, Func<T> get, Action<T> set, T to, TimeSpan duration, Easing? easing, Func<T, T, double, T> interpolate)
        : base(target)
    {
        Property = property;
        _get = get;
        _set = set;
        _to = to;
        _duration = Math.Max(0, duration.TotalMilliseconds);
        _easing = easing ?? Easing.Ease;
        _interpolate = interpolate;
    }

    public string Property { get; }

    internal override string Description => "transition of " + Property;

    protected override void OnStart()
    {
        // A transition of the same property in progress is replaced, from where it is (CSS transitions).
        foreach (NTAnimationPlayer other in NTAnimationPlayers.Of(Target))
        {
            if (other != this && other is INTTransition transition && transition.Property == Property && other.IsPlaying)
            {
                other.Cancel();
                other.Handle.Complete(AnimationState.Canceled);
            }
        }

        _from = _get();
    }

    protected override bool ApplyAt(double localTime)
    {
        if (_duration <= 0 || localTime >= _duration)
        {
            _set(_to);
            return true;
        }

        _set(_interpolate(_from, _to, _easing.Evaluate(localTime / _duration)));
        return false;
    }

    protected override void ApplyEnd() => _set(_to);

    /// <summary>A canceled transition leaves the property where it is.</summary>
    protected override void RemoveEffects()
    {
    }
}

/// <summary>The property of a transition player (whatever its type).</summary>
internal interface INTTransition
{
    string Property { get; }
}
