// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Animation;

/// <summary>The direction of the iterations of an <see cref="Animation"/> (CSS <c>animation-direction</c>).</summary>
public enum AnimationDirection
{
    /// <summary>Every iteration plays from 0 % to 100 %.</summary>
    Normal,

    /// <summary>Every iteration plays from 100 % to 0 %.</summary>
    Reverse,

    /// <summary>The first iteration forwards, the next one backwards, and so on.</summary>
    Alternate,

    /// <summary>The first iteration backwards, the next one forwards, and so on.</summary>
    AlternateReverse,
}

/// <summary>What an <see cref="Animation"/> applies before it starts and after it ends (CSS <c>animation-fill-mode</c>).</summary>
public enum AnimationFillMode
{
    /// <summary>Nothing: the control shows its own values during the delay and after the end.</summary>
    None,

    /// <summary>The values of the end are kept after the animation ends.</summary>
    Forwards,

    /// <summary>The values of the start are applied during the delay.</summary>
    Backwards,

    /// <summary>Both <see cref="Forwards"/> and <see cref="Backwards"/>.</summary>
    Both,
}

/// <summary>
///  How the values of an <see cref="Animation"/> combine with the values under it: the control's own values, or the
///  animations started before it (CSS <c>animation-composition</c>).
/// </summary>
public enum AnimationComposition
{
    /// <summary>The values replace those under them (the default).</summary>
    Replace,

    /// <summary>
    ///  The values are added to those under them: translations and rotations are summed, scales multiplied (a transform
    ///  appended to the list under it), opacities and width/height factors summed (CSS clamps the opacity to 1).
    ///  Colors, the clip and the origin are replaced.
    /// </summary>
    Add,

    /// <summary>
    ///  Like <see cref="Add"/>, except that scales are accumulated (<c>a + b - 1</c>, CSS's accumulation of scale
    ///  factors) instead of multiplied.
    /// </summary>
    Accumulate,
}

/// <summary>
///  An animation: keyframes and their timing, like a CSS <c>@keyframes</c> rule with the <c>animation-*</c>
///  properties. Immutable (a record: derive variants with <c>with { Duration = ... }</c>); run it on a control with
///  <see cref="ControlAnimationExtensions.Animate(Control, Animation)"/>. The presets are in <see cref="Animations"/>
///  and <see cref="Parse(string)"/> reads the CSS <c>animation</c> shorthand ("fade-in 300ms ease-out").
/// </summary>
public sealed record Animation
{
    private readonly IReadOnlyList<Keyframe> _keyframes = [];
    private readonly TimeSpan _duration = TimeSpan.FromMilliseconds(300);
    private readonly TimeSpan _delay;
    private readonly double _iterationCount = 1;

    /// <summary>Creates an animation named <paramref name="name"/> with <paramref name="keyframes"/> (any order).</summary>
    public Animation(string name, params IEnumerable<Keyframe> keyframes)
    {
        Name = name ?? string.Empty;
        Keyframes = [.. keyframes];
    }

    /// <summary>The name (the CSS <c>animation-name</c>), for diagnostics and the registry of <see cref="Register"/>.</summary>
    public string Name { get; init; }

    /// <summary>The keyframes, sorted by <see cref="Keyframe.Offset"/>.</summary>
    public IReadOnlyList<Keyframe> Keyframes
    {
        get => _keyframes;
        init => _keyframes = [.. (value ?? []).OrderBy(k => k.Offset)];
    }

    /// <summary>The duration of one iteration (300 ms by default).</summary>
    public TimeSpan Duration
    {
        get => _duration;
        init => _duration = value >= TimeSpan.Zero ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    /// <summary>The time before the first iteration starts; negative starts part-way through.</summary>
    public TimeSpan Delay
    {
        get => _delay;
        init => _delay = value;
    }

    /// <summary>The timing function of each keyframe interval (<see cref="Easing.Ease"/> by default, like CSS).</summary>
    public Easing Easing { get; init; } = Easing.Ease;

    /// <summary>How many times the keyframes play; <see cref="double.PositiveInfinity"/> is CSS <c>infinite</c>. May be fractional.</summary>
    public double IterationCount
    {
        get => _iterationCount;
        init => _iterationCount = value >= 0 && !double.IsNaN(value) ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    /// <summary>The direction of the iterations.</summary>
    public AnimationDirection Direction { get; init; }

    /// <summary>What applies before the start and after the end.</summary>
    public AnimationFillMode FillMode { get; init; }

    /// <summary>
    ///  How the values combine with the values under them (CSS <c>animation-composition</c>; <see cref="AnimationComposition.Replace"/>
    ///  by default). In the shorthand, the WinForms-NT extension keywords <c>replace</c>, <c>add</c> and <c>accumulate</c>.
    /// </summary>
    public AnimationComposition Composition { get; init; }

    /// <summary>
    ///  Whether the horizontal values of the keyframes are written for left-to-right text and mirrored for a control
    ///  whose <see cref="Control.RightToLeft"/> is <see cref="RightToLeft.Yes"/>, like the CSS logical directions
    ///  (<c>inline-start</c>/<c>inline-end</c>): the presets <c>slide-in-start</c>, <c>slide-out-end</c>,
    ///  <c>wipe-start</c>... Physical animations (the default) are mirrored only inside a mirrored container
    ///  (<see cref="Control.IsMirrored"/>, right-to-left layout), whose x axis runs from the right.
    /// </summary>
    public bool FlowRelative { get; init; }

    /// <summary>The total duration of the active phase: <see cref="Duration"/> times <see cref="IterationCount"/>.</summary>
    public TimeSpan ActiveDuration
        => double.IsPositiveInfinity(IterationCount) ? TimeSpan.MaxValue : TimeSpan.FromTicks((long)(Duration.Ticks * IterationCount));

    /// <summary>Whether a keyframe changes a visual property (opacity, transform, clip): the control is then composed from a layer.</summary>
    internal bool HasVisualProperties => _keyframes.Any(k => k.Opacity is not null || k.Translate is not null || k.TranslateRelative is not null
        || k.Scale is not null || k.Rotate is not null || k.Clip is not null);

    /// <summary>
    ///  Parses the CSS <c>animation</c> shorthand of one animation: a name (a preset of <see cref="Animations"/>, or an
    ///  animation added with <see cref="Register"/> or <see cref="ParseKeyframes"/>), then in any order the duration and
    ///  the delay (<c>300ms</c>, <c>.3s</c>: the first time is the duration), an easing function, an iteration count
    ///  (a number or <c>infinite</c>), a direction (<c>normal</c>, <c>reverse</c>, <c>alternate</c>,
    ///  <c>alternate-reverse</c>) and a fill mode (<c>none</c>, <c>forwards</c>, <c>backwards</c>, <c>both</c>).
    ///  Values that are not given keep those of the preset. Example: <c>"fade-in 300ms ease-out 2 alternate"</c>. The
    ///  list form (<c>"a 1s, b 2s"</c>) is read by <see cref="ParseList(string)"/>.
    /// </summary>
    /// <exception cref="FormatException">The text is not an animation, or names an unknown animation.</exception>
    public static Animation Parse(string css) => AnimationParser.ParseShorthand(css);

    /// <summary>
    ///  Parses the list form of the CSS <c>animation</c> shorthand: animations separated by commas
    ///  (<c>"fade-in 200ms, slide-in-up 300ms 100ms"</c>), each one as in <see cref="Parse(string)"/>. Played together
    ///  (<see cref="ControlAnimationExtensions.Animate(Control, IEnumerable{Animation})"/>), a later animation of the list
    ///  overrides the properties of an earlier one (or adds to them, see <see cref="Composition"/>).
    /// </summary>
    /// <exception cref="FormatException">An item is not an animation, or the list is empty.</exception>
    public static IReadOnlyList<Animation> ParseList(string css) => AnimationParser.ParseList(css);

    /// <summary>Parses the list form of the shorthand (see <see cref="ParseList(string)"/>); <see langword="false"/> when it is not one.</summary>
    public static bool TryParseList(string? css, [NotNullWhen(true)] out IReadOnlyList<Animation>? animations)
    {
        animations = null;
        if (string.IsNullOrWhiteSpace(css))
        {
            return false;
        }

        try
        {
            animations = AnimationParser.ParseList(css);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>Parses the CSS <c>animation</c> shorthand (see <see cref="Parse(string)"/>); <see langword="false"/> when it is not one.</summary>
    public static bool TryParse(string? css, [NotNullWhen(true)] out Animation? animation)
    {
        animation = null;
        if (string.IsNullOrWhiteSpace(css))
        {
            return false;
        }

        try
        {
            animation = AnimationParser.ParseShorthand(css);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>
    ///  Parses a CSS <c>@keyframes name { from { ... } 50% { ... } to { ... } }</c> rule (the subset of
    ///  docs/ANIMATIONS.md: <c>opacity</c>, <c>transform</c> with translate/scale/rotate, <c>transform-origin</c>,
    ///  <c>background-color</c>, <c>color</c>, <c>clip-path: inset()</c>, <c>width</c>/<c>height</c> in percent and
    ///  <c>animation-timing-function</c>), registers it under its name (so that <see cref="Parse(string)"/> finds it)
    ///  and returns it with the default timing.
    /// </summary>
    public static Animation ParseKeyframes(string css)
    {
        Animation animation = AnimationParser.ParseKeyframesRule(css);
        Register(animation);
        return animation;
    }

    /// <summary>Makes <paramref name="animation"/> available by its <see cref="Name"/> to <see cref="Parse(string)"/> (and the theme and <see cref="Animator"/> strings).</summary>
    public static void Register(Animation animation)
    {
        ArgumentNullException.ThrowIfNull(animation);
        if (string.IsNullOrWhiteSpace(animation.Name))
        {
            throw new ArgumentException("A registered animation needs a name.", nameof(animation));
        }

        AnimationParser.Register(animation);
    }

    /// <summary>Returns the animation registered (or preset) under <paramref name="name"/>, or <see langword="null"/>.</summary>
    public static Animation? Find(string name) => AnimationParser.Find(name);
}
