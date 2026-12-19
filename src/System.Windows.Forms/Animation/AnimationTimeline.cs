// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Animation;

/// <summary>The phase of an animation at a given time (CSS Web Animations: before, active, after).</summary>
internal enum AnimationPhase
{
    Before,
    Active,
    After,
}

/// <summary>The values of the animated properties at one time; null members are not animated.</summary>
internal struct AnimationValues
{
    internal double? Opacity;
    internal PointF? Translate;
    internal PointF? TranslateRelative;
    internal SizeF? Scale;
    internal double? Rotate;
    internal PointF? Origin;
    internal RectangleF? Clip;
    internal Color? BackColor;
    internal Color? ForeColor;
    internal double? WidthFactor;
    internal double? HeightFactor;

    /// <summary>
    ///  The values mirrored horizontally inside the box of the control (a right-to-left mirroring): the x translations
    ///  negated, the rotation reversed, the origin and the clip reflected.
    /// </summary>
    internal readonly AnimationValues MirroredHorizontally()
    {
        AnimationValues m = this;
        if (Translate is { } t)
        {
            m.Translate = new PointF(-t.X, t.Y);
        }

        if (TranslateRelative is { } r)
        {
            m.TranslateRelative = new PointF(-r.X, r.Y);
        }

        if (Rotate is { } rotate)
        {
            m.Rotate = -rotate;
        }

        if (Origin is { } origin)
        {
            m.Origin = new PointF(1 - origin.X, origin.Y);
        }

        if (Clip is { } clip)
        {
            m.Clip = new RectangleF(1 - clip.Right, clip.Y, clip.Width, clip.Height);
        }

        return m;
    }

    /// <summary>The values mirrored vertically inside the box of the control (a menu opened upwards).</summary>
    internal readonly AnimationValues MirroredVertically()
    {
        AnimationValues m = this;
        if (Translate is { } t)
        {
            m.Translate = new PointF(t.X, -t.Y);
        }

        if (TranslateRelative is { } r)
        {
            m.TranslateRelative = new PointF(r.X, -r.Y);
        }

        if (Rotate is { } rotate)
        {
            m.Rotate = -rotate;
        }

        if (Origin is { } origin)
        {
            m.Origin = new PointF(origin.X, 1 - origin.Y);
        }

        if (Clip is { } clip)
        {
            m.Clip = new RectangleF(clip.X, 1 - clip.Bottom, clip.Width, clip.Height);
        }

        return m;
    }

    /// <summary>
    ///  The values of an animation (<paramref name="over"/>) combined with the values under it (<paramref name="under"/>:
    ///  earlier animations; a missing value is the control's own: opacity 1, no transform, factor 1), CSS
    ///  <c>animation-composition</c>. With <see cref="AnimationComposition.Replace"/> a value of <paramref name="over"/>
    ///  replaces the one under it; the translation in pixels and the relative one are one property (CSS
    ///  <c>translate</c>).
    /// </summary>
    internal static AnimationValues Compose(in AnimationValues under, in AnimationValues over, AnimationComposition composition)
    {
        AnimationValues result = under;
        bool add = composition != AnimationComposition.Replace;
        if (over.Translate is not null || over.TranslateRelative is not null)
        {
            if (add)
            {
                result.Translate = Sum(under.Translate, over.Translate);
                result.TranslateRelative = Sum(under.TranslateRelative, over.TranslateRelative);
            }
            else
            {
                result.Translate = over.Translate;
                result.TranslateRelative = over.TranslateRelative;
            }
        }

        if (over.Opacity is { } opacity)
        {
            result.Opacity = add ? (under.Opacity ?? 1) + opacity : opacity;
        }

        if (over.Scale is { } scale)
        {
            SizeF below = under.Scale ?? new SizeF(1, 1);
            result.Scale = composition switch
            {
                AnimationComposition.Add => new SizeF(below.Width * scale.Width, below.Height * scale.Height),
                AnimationComposition.Accumulate => new SizeF(below.Width + scale.Width - 1, below.Height + scale.Height - 1),
                _ => scale,
            };
        }

        if (over.Rotate is { } rotate)
        {
            result.Rotate = add ? (under.Rotate ?? 0) + rotate : rotate;
        }

        if (over.WidthFactor is { } width)
        {
            result.WidthFactor = add ? (under.WidthFactor ?? 1) + width : width;
        }

        if (over.HeightFactor is { } height)
        {
            result.HeightFactor = add ? (under.HeightFactor ?? 1) + height : height;
        }

        result.Origin = over.Origin ?? under.Origin;
        result.Clip = over.Clip ?? under.Clip;
        result.BackColor = over.BackColor ?? under.BackColor;
        result.ForeColor = over.ForeColor ?? under.ForeColor;
        return result;

        static PointF? Sum(PointF? a, PointF? b)
            => a is null && b is null ? null : new PointF((a?.X ?? 0) + (b?.X ?? 0), (a?.Y ?? 0) + (b?.Y ?? 0));
    }
}

/// <summary>The base values the keyframes are interpolated with where they do not set a property (CSS "underlying values").</summary>
internal readonly record struct AnimationBase(Color BackColor, Color ForeColor);

/// <summary>
///  The timing model of CSS animations (CSS Animations Level 1 with the Web Animations timing model): from the local time
///  of an animation, its phase, the current iteration and the directed progress; then the keyframe interpolation.
/// </summary>
internal static class AnimationTimeline
{
    /// <summary>
    ///  The directed progress (0 to 1) of <paramref name="animation"/> at <paramref name="localTime"/> (milliseconds since
    ///  it was started, the delay included), or <see langword="null"/> when it has no effect then (before the delay or
    ///  after the end without the matching fill mode).
    /// </summary>
    internal static double? Progress(Animation animation, double localTime, out AnimationPhase phase)
    {
        double delay = animation.Delay.TotalMilliseconds;
        double duration = animation.Duration.TotalMilliseconds;
        double iterations = animation.IterationCount;
        double activeDuration = duration <= 0 || iterations == 0 ? 0 : duration * iterations;

        double activeTime;
        if (localTime < delay)
        {
            phase = AnimationPhase.Before;
            if (animation.FillMode is not (AnimationFillMode.Backwards or AnimationFillMode.Both))
            {
                return null;
            }

            activeTime = 0;
        }
        else if (localTime < delay + activeDuration)
        {
            phase = AnimationPhase.Active;
            activeTime = localTime - delay;
        }
        else
        {
            phase = AnimationPhase.After;
            if (animation.FillMode is not (AnimationFillMode.Forwards or AnimationFillMode.Both))
            {
                return null;
            }

            activeTime = activeDuration;
        }

        double overall = duration <= 0
            ? (phase == AnimationPhase.Before ? 0 : iterations)
            : activeTime / duration;
        if (double.IsInfinity(overall))
        {
            overall = 0;
        }

        double simple = overall - Math.Floor(overall);
        double iteration = Math.Floor(overall);
        if (simple == 0 && phase == AnimationPhase.After && iterations != 0 && overall != 0)
        {
            // The end of an iteration: 100 % of the last one, not 0 % of the next.
            simple = 1;
            iteration--;
        }

        bool forwards = animation.Direction switch
        {
            AnimationDirection.Normal => true,
            AnimationDirection.Reverse => false,
            AnimationDirection.Alternate => iteration % 2 == 0,
            _ => iteration % 2 != 0,
        };

        return forwards ? simple : 1 - simple;
    }

    /// <summary>Interpolates the keyframes of <paramref name="animation"/> at <paramref name="progress"/>.</summary>
    internal static AnimationValues Evaluate(Animation animation, double progress, AnimationBase baseValues, Func<Color, Color>? resolveColor = null)
    {
        IReadOnlyList<Keyframe> keyframes = animation.Keyframes;
        AnimationValues values = default;
        Easing easing = animation.Easing;

        values.Opacity = Interpolate(keyframes, k => k.Opacity, 1d, progress, easing, static (a, b, t) => a + ((b - a) * t));
        values.Translate = Interpolate(keyframes, k => k.Translate, PointF.Empty, progress, easing, static (a, b, t) => new PointF((float)(a.X + ((b.X - a.X) * t)), (float)(a.Y + ((b.Y - a.Y) * t))));
        values.TranslateRelative = Interpolate(keyframes, k => k.TranslateRelative, PointF.Empty, progress, easing, static (a, b, t) => new PointF((float)(a.X + ((b.X - a.X) * t)), (float)(a.Y + ((b.Y - a.Y) * t))));
        values.Scale = Interpolate(keyframes, k => k.Scale, new SizeF(1, 1), progress, easing, static (a, b, t) => new SizeF((float)(a.Width + ((b.Width - a.Width) * t)), (float)(a.Height + ((b.Height - a.Height) * t))));
        values.Rotate = Interpolate(keyframes, k => k.Rotate, 0d, progress, easing, static (a, b, t) => a + ((b - a) * t));
        values.Clip = Interpolate(keyframes, k => k.Clip, new RectangleF(0, 0, 1, 1), progress, easing, static (a, b, t) => new RectangleF(
            (float)(a.X + ((b.X - a.X) * t)), (float)(a.Y + ((b.Y - a.Y) * t)), (float)(a.Width + ((b.Width - a.Width) * t)), (float)(a.Height + ((b.Height - a.Height) * t))));
        values.WidthFactor = Interpolate(keyframes, k => k.WidthFactor, 1d, progress, easing, static (a, b, t) => a + ((b - a) * t));
        values.HeightFactor = Interpolate(keyframes, k => k.HeightFactor, 1d, progress, easing, static (a, b, t) => a + ((b - a) * t));

        Func<Color, Color> resolve = resolveColor ?? (c => c);
        values.BackColor = Interpolate(keyframes, k => k.BackColor is { } c ? resolve(c) : null, baseValues.BackColor, progress, easing, LerpColor);
        values.ForeColor = Interpolate(keyframes, k => k.ForeColor is { } c ? resolve(c) : null, baseValues.ForeColor, progress, easing, LerpColor);

        foreach (Keyframe keyframe in keyframes)
        {
            if (keyframe.Origin is { } origin)
            {
                values.Origin = origin;
                break;
            }
        }

        return values;
    }

    /// <summary>Linear interpolation of two colors channel by channel (with straight alpha, like CSS in sRGB).</summary>
    internal static Color LerpColor(Color a, Color b, double t)
    {
        static int Channel(int x, int y, double t) => Math.Clamp((int)Math.Round(x + ((y - x) * t)), 0, 255);
        return Color.FromArgb(Channel(a.A, b.A, t), Channel(a.R, b.R, t), Channel(a.G, b.G, t), Channel(a.B, b.B, t));
    }

    /// <summary>
    ///  The value of one property at <paramref name="progress"/>: between the keyframes that set it, with the base value
    ///  at 0 % and 100 % where no keyframe sets it there; <see langword="null"/> when no keyframe sets it.
    /// </summary>
    private static T? Interpolate<T>(IReadOnlyList<Keyframe> keyframes, Func<Keyframe, T?> select, T baseValue, double progress, Easing defaultEasing, Func<T, T, double, T> lerp)
        where T : struct
    {
        // The keyframes that set the property, sorted by offset (Animation sorts them).
        double fromOffset = 0, toOffset = 1;
        T from = baseValue, to = baseValue;
        Easing easing = defaultEasing;
        bool any = false;
        bool haveTo = false;
        foreach (Keyframe keyframe in keyframes)
        {
            if (select(keyframe) is not { } value)
            {
                continue;
            }

            any = true;
            if (keyframe.Offset <= progress)
            {
                // Same offset: the later keyframe wins.
                fromOffset = keyframe.Offset;
                from = value;
                easing = keyframe.Easing ?? defaultEasing;
            }
            else
            {
                toOffset = keyframe.Offset;
                to = value;
                haveTo = true;
                break;
            }
        }

        if (!any)
        {
            return null;
        }

        if (!haveTo)
        {
            if (fromOffset >= 1)
            {
                return from;
            }

            // No keyframe after: the base value at 100 %.
            toOffset = 1;
            to = baseValue;
        }

        double span = toOffset - fromOffset;
        if (span <= 0)
        {
            return to;
        }

        double local = Math.Clamp((progress - fromOffset) / span, 0, 1);
        return lerp(from, to, easing.Evaluate(local));
    }
}
