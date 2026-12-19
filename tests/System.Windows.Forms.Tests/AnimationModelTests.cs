// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Animation;
using Anim = System.Windows.Forms.Animation.Animation;

namespace System.Windows.Forms.Tests;

/// <summary>The animation model without controls: easing functions, the CSS timing model, keyframe interpolation, the parser.</summary>
public class AnimationModelTests
{
    // Reference values: the cubic Bézier curves solved by bisection to 1e-15 (what browsers compute).
    [Theory]
    [InlineData("ease", new[] { 0.094796, 0.408511, 0.802403, 0.960459, 0.994316 })]
    [InlineData("ease-in", new[] { 0.017027, 0.093465, 0.315357, 0.621862, 0.839428 })]
    [InlineData("ease-out", new[] { 0.160572, 0.378138, 0.684643, 0.906535, 0.982973 })]
    [InlineData("ease-in-out", new[] { 0.019722, 0.129162, 0.5, 0.870838, 0.980278 })]
    [InlineData("cubic-bezier(.1, .9, .2, 1)", new[] { 0.585273, 0.84947, 0.966236, 0.994933, 0.999381 })]
    public void CubicBezier_MatchesCss(string name, double[] expected)
    {
        Easing easing = Easing.Parse(name);
        double[] x = [0.1, 0.25, 0.5, 0.75, 0.9];
        for (int i = 0; i < x.Length; i++)
        {
            Assert.Equal(expected[i], easing.Evaluate(x[i]), 5);
        }

        Assert.Equal(0, easing.Evaluate(0));
        Assert.Equal(1, easing.Evaluate(1));
    }

    [Fact]
    public void Linear_IsIdentity()
    {
        Assert.Equal(0.37, Easing.Linear.Evaluate(0.37));
        Assert.Same(Easing.Linear, Easing.Parse("linear"));
        Assert.Same(Easing.Ease, Easing.Parse("EASE"));
    }

    [Theory]
    [InlineData("steps(4)", 0.0, 0.0)]
    [InlineData("steps(4)", 0.24, 0.0)]
    [InlineData("steps(4)", 0.25, 0.25)]
    [InlineData("steps(4)", 0.99, 0.75)]
    [InlineData("steps(4)", 1.0, 1.0)]
    [InlineData("steps(4, jump-start)", 0.0, 0.25)]
    [InlineData("steps(4, start)", 0.5, 0.75)]
    [InlineData("steps(4, jump-start)", 1.0, 1.0)]
    [InlineData("steps(3, jump-none)", 0.0, 0.0)]
    [InlineData("steps(3, jump-none)", 0.5, 0.5)]
    [InlineData("steps(3, jump-none)", 0.99, 1.0)]
    [InlineData("steps(3, jump-both)", 0.0, 0.25)]
    [InlineData("steps(3, jump-both)", 0.5, 0.5)]
    [InlineData("steps(3, jump-both)", 1.0, 1.0)]
    [InlineData("step-start", 0.1, 1.0)]
    [InlineData("step-end", 0.9, 0.0)]
    public void Steps_MatchCss(string name, double progress, double expected)
        => Assert.Equal(expected, Easing.Parse(name).Evaluate(progress), 9);

    [Fact]
    public void Spring_StartsAndEndsAndOvershoots()
    {
        Easing spring = Easing.Spring(300, 20);
        Assert.Equal(0, spring.Evaluate(0));
        Assert.Equal(1, spring.Evaluate(1));
        double max = Enumerable.Range(0, 101).Max(i => spring.Evaluate(i / 100.0));
        Assert.InRange(max, 1.05, 1.15);
        Assert.InRange(Easing.Spring(170, 26).Evaluate(0.999), 0.99, 1.01);
        Assert.True(Easing.TryParse("spring(200, 10)", out _));
    }

    [Theory]
    [InlineData("cubic-bezier(1.5, 0, 0, 1)")]
    [InlineData("steps(0)")]
    [InlineData("bogus")]
    [InlineData("cubic-bezier(0, 0)")]
    public void Easing_RejectsInvalid(string text) => Assert.False(Easing.TryParse(text, out _));

    private static Anim Linear(AnimationDirection direction = AnimationDirection.Normal, double iterations = 1, AnimationFillMode fill = AnimationFillMode.None, int delay = 0)
        => new("t", new Keyframe(0) { Opacity = 0 }, new Keyframe(1) { Opacity = 1 })
        {
            Duration = TimeSpan.FromMilliseconds(100),
            Easing = Easing.Linear,
            Direction = direction,
            IterationCount = iterations,
            FillMode = fill,
            Delay = TimeSpan.FromMilliseconds(delay),
        };

    [Fact]
    public void Timeline_DelayAndFillModes()
    {
        Assert.Null(AnimationTimeline.Progress(Linear(delay: 50), 10, out AnimationPhase phase));
        Assert.Equal(AnimationPhase.Before, phase);
        Assert.Equal(0, AnimationTimeline.Progress(Linear(delay: 50, fill: AnimationFillMode.Backwards), 10, out _));
        Assert.Equal(0, AnimationTimeline.Progress(Linear(delay: 50, fill: AnimationFillMode.Both), 10, out _));
        Assert.Equal(0.5, AnimationTimeline.Progress(Linear(delay: 50), 100, out phase));
        Assert.Equal(AnimationPhase.Active, phase);
        Assert.Null(AnimationTimeline.Progress(Linear(), 150, out phase));
        Assert.Equal(AnimationPhase.After, phase);
        Assert.Equal(1, AnimationTimeline.Progress(Linear(fill: AnimationFillMode.Forwards), 150, out _));
        Assert.Null(AnimationTimeline.Progress(Linear(fill: AnimationFillMode.Backwards), 150, out _));
    }

    [Fact]
    public void Timeline_DirectionsAndIterations()
    {
        Assert.Equal(0.75, AnimationTimeline.Progress(Linear(AnimationDirection.Reverse), 25, out _));
        Assert.Equal(0.25, AnimationTimeline.Progress(Linear(AnimationDirection.Normal, 3), 125, out _));
        Assert.Equal(0.75, AnimationTimeline.Progress(Linear(AnimationDirection.Alternate, 3), 125, out _));
        Assert.Equal(0.25, AnimationTimeline.Progress(Linear(AnimationDirection.Alternate, 3), 225, out _));
        Assert.Equal(0.75, AnimationTimeline.Progress(Linear(AnimationDirection.AlternateReverse, 3), 25, out _));

        // The end of an even number of alternate iterations is at 0 %; a fractional count ends part-way.
        Assert.Equal(0, AnimationTimeline.Progress(Linear(AnimationDirection.Alternate, 2, AnimationFillMode.Forwards), 500, out _));
        Assert.Equal(1, AnimationTimeline.Progress(Linear(AnimationDirection.Alternate, 3, AnimationFillMode.Forwards), 500, out _));
        Assert.Equal(0.5, AnimationTimeline.Progress(Linear(AnimationDirection.Normal, 1.5, AnimationFillMode.Forwards), 500, out _)!.Value, 9);

        // Infinite iterations never reach the after phase.
        AnimationTimeline.Progress(Linear(iterations: double.PositiveInfinity), 1e9 + 30, out AnimationPhase phase);
        Assert.Equal(AnimationPhase.Active, phase);
    }

    [Fact]
    public void Keyframes_MissingValuesInterpolateFromNeighborsAndBase()
    {
        Anim animation = new("k",
            new Keyframe(0.5) { Opacity = 0.2, Translate = new PointF(10, 0) },
            new Keyframe(0.75) { Rotate = 90 },
            new Keyframe(0) { Translate = new PointF(-10, 0) })
        { Easing = Easing.Linear };
        AnimationBase baseValues = new(Color.White, Color.Black);

        // Opacity: base 1 at 0 %, 0.2 at 50 %, base 1 at 100 %.
        Assert.Equal(0.6, AnimationTimeline.Evaluate(animation, 0.25, baseValues).Opacity!.Value, 9);
        Assert.Equal(0.6, AnimationTimeline.Evaluate(animation, 0.75, baseValues).Opacity!.Value, 9);
        Assert.Equal(1, AnimationTimeline.Evaluate(animation, 1, baseValues).Opacity!.Value, 9);

        // Translate: -10 at 0 %, 10 at 50 %, back to 0 (base) at 100 %.
        Assert.Equal(0, AnimationTimeline.Evaluate(animation, 0.25, baseValues).Translate!.Value.X, 4);
        Assert.Equal(5, AnimationTimeline.Evaluate(animation, 0.75, baseValues).Translate!.Value.X, 4);

        // Rotate: 0 at 0 % (base), 90 at 75 %, 0 at 100 %.
        Assert.Equal(60, AnimationTimeline.Evaluate(animation, 0.5, baseValues).Rotate!.Value, 6);
        Assert.Equal(45, AnimationTimeline.Evaluate(animation, 0.875, baseValues).Rotate!.Value, 6);

        // Not animated: null.
        Assert.Null(AnimationTimeline.Evaluate(animation, 0.5, baseValues).Scale);
        Assert.Null(AnimationTimeline.Evaluate(animation, 0.5, baseValues).BackColor);
    }

    [Fact]
    public void Keyframes_PerKeyframeEasingAndColors()
    {
        Anim animation = new("c",
            new Keyframe(0) { BackColor = Color.FromArgb(255, 0, 0, 0), Easing = Easing.Steps(2) },
            new Keyframe(1) { BackColor = Color.FromArgb(255, 200, 100, 50) });
        AnimationBase baseValues = new(Color.White, Color.Black);
        Assert.Equal(Color.FromArgb(255, 0, 0, 0), AnimationTimeline.Evaluate(animation, 0.4, baseValues).BackColor);
        Assert.Equal(Color.FromArgb(255, 100, 50, 25), AnimationTimeline.Evaluate(animation, 0.6, baseValues).BackColor);

        // One keyframe: from and to the base value (flash).
        Anim flash = new("f", new Keyframe(0.5) { BackColor = Color.Black }) { Easing = Easing.Linear };
        Assert.Equal(Color.FromArgb(255, 128, 128, 128), AnimationTimeline.Evaluate(flash, 0.25, baseValues).BackColor);
        Assert.Equal(Color.White.ToArgb(), AnimationTimeline.Evaluate(flash, 1, baseValues).BackColor!.Value.ToArgb());
    }

    [Fact]
    public void ThreadFrameClock_PacesFramesAndBatchesRequests()
    {
        int waits = 0;
        using Platform.ThreadFrameClock clock = new(() =>
        {
            Interlocked.Increment(ref waits);
            Thread.Sleep(5);
            return true;
        });
        using CountdownEvent delivered = new(2);
        TimeSpan first = TimeSpan.Zero, second = TimeSpan.MaxValue;
        clock.RequestFrame(t =>
        {
            first = t;
            delivered.Signal();
        });
        clock.RequestFrame(t =>
        {
            second = t;
            delivered.Signal();
        });
        Assert.True(delivered.Wait(TimeSpan.FromSeconds(5)));
        Assert.True(waits >= 1);
        Assert.True((second - System.Diagnostics.Stopwatch.GetElapsedTime(0)).Duration() < TimeSpan.FromSeconds(1));
        Assert.True(first > TimeSpan.Zero);
    }

    [Fact]
    public void Parse_Shorthand()
    {
        Anim a = Anim.Parse("fade-in 300ms ease-out 2 alternate");
        Assert.Equal("fade-in", a.Name);
        Assert.Equal(TimeSpan.FromMilliseconds(300), a.Duration);
        Assert.Same(Easing.EaseOut, a.Easing);
        Assert.Equal(2, a.IterationCount);
        Assert.Equal(AnimationDirection.Alternate, a.Direction);
        Assert.Equal(Animations.FadeIn.Keyframes, a.Keyframes);

        Anim shake = Anim.Parse("shake 400ms");
        Assert.Equal(TimeSpan.FromMilliseconds(400), shake.Duration);
        Assert.Equal(Animations.Shake.Easing, shake.Easing);

        Anim zoom = Anim.Parse("zoom-in 167ms cubic-bezier(.1,.9,.2,1)");
        Assert.Equal(0.966236, zoom.Easing.Evaluate(0.5), 5);

        Anim spin = Anim.Parse("spin 1s linear infinite");
        Assert.True(double.IsPositiveInfinity(spin.IterationCount));
        Assert.Same(Easing.Linear, spin.Easing);

        Anim delayed = Anim.Parse("slide-in-up-subtle .2s 0.1s both reverse");
        Assert.Equal(TimeSpan.FromMilliseconds(200), delayed.Duration);
        Assert.Equal(TimeSpan.FromMilliseconds(100), delayed.Delay);
        Assert.Equal(AnimationFillMode.Both, delayed.FillMode);
        Assert.Equal(AnimationDirection.Reverse, delayed.Direction);

        // Values not given keep the preset's.
        Assert.Equal(AnimationFillMode.Forwards, Anim.Parse("fade-out").FillMode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("300ms")]
    [InlineData("no-such-animation 1s")]
    [InlineData("fade-in 1s 2s 3s")]
    [InlineData("fade-in 1s, fade-out 1s")]
    [InlineData("fade-in -2")]
    public void Parse_RejectsInvalid(string css) => Assert.False(Anim.TryParse(css, out _));

    [Fact]
    public void Parse_EveryPresetByName()
    {
        foreach (Anim preset in Animations.All)
        {
            Assert.Equal(preset, Anim.Parse(preset.Name));
        }

        Assert.Equal(44, Animations.All.Count);
    }

    [Fact]
    public void ParseKeyframes_CustomRule()
    {
        Anim custom = Anim.ParseKeyframes("""
            @keyframes wobble-test {
              from { transform: translateX(-100%) rotate(-5deg); opacity: 0; }
              /* a comment */
              60%  { transform: translate(8px, 2px) scale(1.1); background-color: #ff000080; animation-timing-function: ease-in; }
              to   { transform: none; opacity: 1; color: rgb(0, 128, 255); clip-path: inset(0 25% 0 0); transform-origin: left top; height: 50%; }
            }
            """);
        Assert.Equal("wobble-test", custom.Name);
        Assert.Equal(3, custom.Keyframes.Count);
        Keyframe from = custom.Keyframes[0];
        Assert.Equal(new PointF(-1, 0), from.TranslateRelative);
        Assert.Equal(-5, from.Rotate);
        Assert.Equal(0, from.Opacity);
        Keyframe middle = custom.Keyframes[1];
        Assert.Equal(0.6, middle.Offset, 9);
        Assert.Equal(new PointF(8, 2), middle.Translate);
        Assert.Equal(new SizeF(1.1f, 1.1f), middle.Scale);
        Assert.Equal(Color.FromArgb(128, 255, 0, 0), middle.BackColor);
        Assert.Same(Easing.EaseIn, middle.Easing);
        Keyframe to = custom.Keyframes[2];
        Assert.Equal(Color.FromArgb(255, 0, 128, 255), to.ForeColor);
        Assert.Equal(new RectangleF(0, 0, 0.75f, 1), to.Clip);
        Assert.Equal(new PointF(0, 0), to.Origin);
        Assert.Equal(0.5, to.HeightFactor);
        Assert.Equal(new SizeF(1, 1), to.Scale);

        // Registered: the shorthand finds it.
        Assert.Equal(TimeSpan.FromSeconds(2), Anim.Parse("wobble-test 2s").Duration);
        Assert.Throws<FormatException>(() => Anim.ParseKeyframes("@keyframes x { 50% { margin: 1px } }"));
    }
}
