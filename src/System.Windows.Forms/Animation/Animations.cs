// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Animation;

/// <summary>
///  The side of a slide or a wipe. Slides follow the animate.css names: <c>slide-in-left</c> enters from the left,
///  <c>slide-in-up</c> moves up (enters from below), <c>slide-out-left</c> leaves to the left, <c>slide-out-up</c> leaves
///  upwards. A wipe uncovers the control towards the side: <c>wipe-right</c> from the left edge to the right one.
///  <see cref="Start"/> and <see cref="End"/> are the logical sides (CSS <c>inline-start</c>/<c>inline-end</c>): left
///  and right for left-to-right text, right and left for a control whose <see cref="Control.RightToLeft"/> is
///  <see cref="RightToLeft.Yes"/> (<see cref="Animation.FlowRelative"/>).
/// </summary>
public enum SlideDirection
{
    Left,
    Right,
    Up,
    Down,

    /// <summary>The side where text starts: left, or right in right-to-left text.</summary>
    Start,

    /// <summary>The side where text ends: right, or left in right-to-left text.</summary>
    End,
}

/// <summary>
///  The preset animations, also available by their CSS names in <see cref="Animation.Parse(string)"/>,
///  <see cref="Animator"/> and the themes (the name of each property is in its summary). See docs/ANIMATIONS.md for the
///  table with the keyframes and the timings.
/// </summary>
public static class Animations
{
    /// <summary>The Fluent "decelerate" curve (fast out, slow in): entrances.</summary>
    internal static readonly Easing Decelerate = Easing.CubicBezier(0.1, 0.9, 0.2, 1);

    /// <summary>The Fluent "accelerate" curve: exits.</summary>
    internal static readonly Easing Accelerate = Easing.CubicBezier(0.7, 0, 1, 0.5);

    /// <summary>The translation of the subtle slides, in logical pixels.</summary>
    public const float SubtleDistance = 24;

    /// <summary>A color of the theme palette (for example "Accent"), resolved when the animation starts: a keyframe color.</summary>
    public static Color ThemeColor(string paletteName) => Color.FromName(ThemeColorPrefix + paletteName);

    internal const string ThemeColorPrefix = "theme:";

    /// <summary><c>fade-in</c>: opacity 0 to 1, 200 ms, ease-out.</summary>
    public static Animation FadeIn { get; } = new("fade-in", new Keyframe(0) { Opacity = 0 }, new Keyframe(1) { Opacity = 1 })
    {
        Duration = TimeSpan.FromMilliseconds(200),
        Easing = Easing.EaseOut,
    };

    /// <summary><c>fade-out</c>: opacity 1 to 0, 200 ms, ease-in, holds the end (forwards).</summary>
    public static Animation FadeOut { get; } = new("fade-out", new Keyframe(0) { Opacity = 1 }, new Keyframe(1) { Opacity = 0 })
    {
        Duration = TimeSpan.FromMilliseconds(200),
        Easing = Easing.EaseIn,
        FillMode = AnimationFillMode.Forwards,
    };

    /// <summary><c>slide-in-left</c>: enters from the left over its own width, 300 ms, decelerate.</summary>
    public static Animation SlideInLeft { get; } = SlideIn(SlideDirection.Left);

    /// <summary><c>slide-in-right</c>: enters from the right over its own width.</summary>
    public static Animation SlideInRight { get; } = SlideIn(SlideDirection.Right);

    /// <summary><c>slide-in-up</c>: moves up from below over its own height.</summary>
    public static Animation SlideInUp { get; } = SlideIn(SlideDirection.Up);

    /// <summary><c>slide-in-down</c>: moves down from above over its own height.</summary>
    public static Animation SlideInDown { get; } = SlideIn(SlideDirection.Down);

    /// <summary><c>slide-out-left</c>: leaves to the left over its own width, holds the end.</summary>
    public static Animation SlideOutLeft { get; } = SlideOut(SlideDirection.Left);

    /// <summary><c>slide-out-right</c>.</summary>
    public static Animation SlideOutRight { get; } = SlideOut(SlideDirection.Right);

    /// <summary><c>slide-out-up</c>.</summary>
    public static Animation SlideOutUp { get; } = SlideOut(SlideDirection.Up);

    /// <summary><c>slide-out-down</c>.</summary>
    public static Animation SlideOutDown { get; } = SlideOut(SlideDirection.Down);

    /// <summary><c>slide-in-start</c>: enters from the start side (the left, the right in right-to-left text) over its own width.</summary>
    public static Animation SlideInStart { get; } = SlideIn(SlideDirection.Start);

    /// <summary><c>slide-in-end</c>: enters from the end side (the right, the left in right-to-left text).</summary>
    public static Animation SlideInEnd { get; } = SlideIn(SlideDirection.End);

    /// <summary><c>slide-out-start</c>: leaves towards the start side, holds the end.</summary>
    public static Animation SlideOutStart { get; } = SlideOut(SlideDirection.Start);

    /// <summary><c>slide-out-end</c>: leaves towards the end side, holds the end.</summary>
    public static Animation SlideOutEnd { get; } = SlideOut(SlideDirection.End);

    /// <summary><c>zoom-in</c>: scale 0.85 to 1 with a fade in, 167 ms, decelerate (the Windows 11 window opening).</summary>
    public static Animation ZoomIn { get; } = new("zoom-in",
        new Keyframe(0) { Opacity = 0, Scale = new SizeF(0.85f, 0.85f) },
        new Keyframe(1) { Opacity = 1, Scale = new SizeF(1, 1) })
    {
        Duration = TimeSpan.FromMilliseconds(167),
        Easing = Decelerate,
    };

    /// <summary><c>zoom-out</c>: scale 1 to 0.85 with a fade out, 150 ms, accelerate, holds the end.</summary>
    public static Animation ZoomOut { get; } = new("zoom-out",
        new Keyframe(0) { Opacity = 1, Scale = new SizeF(1, 1) },
        new Keyframe(1) { Opacity = 0, Scale = new SizeF(0.85f, 0.85f) })
    {
        Duration = TimeSpan.FromMilliseconds(150),
        Easing = Accelerate,
        FillMode = AnimationFillMode.Forwards,
    };

    /// <summary><c>pop-in</c>: scale 0.5 to 1 with a spring that overshoots to about 1.05, fading in, 400 ms.</summary>
    public static Animation PopIn { get; } = new("pop-in",
        new Keyframe(0) { Opacity = 0, Scale = new SizeF(0.5f, 0.5f) },
        new Keyframe(1) { Opacity = 1, Scale = new SizeF(1, 1) })
    {
        Duration = TimeSpan.FromMilliseconds(400),
        Easing = Easing.Spring(300, 20),
    };

    /// <summary><c>bounce</c>: jumps up 30, 15 and 4 pixels (animate.css), 1 s.</summary>
    public static Animation Bounce { get; } = new("bounce",
        new Keyframe(0) { Translate = PointF.Empty, Easing = Easing.CubicBezier(0.215, 0.61, 0.355, 1) },
        new Keyframe(0.2) { Translate = PointF.Empty, Easing = Easing.CubicBezier(0.215, 0.61, 0.355, 1) },
        new Keyframe(0.4) { Translate = new PointF(0, -30), Easing = Easing.CubicBezier(0.755, 0.05, 0.855, 0.06) },
        new Keyframe(0.43) { Translate = new PointF(0, -30), Easing = Easing.CubicBezier(0.755, 0.05, 0.855, 0.06) },
        new Keyframe(0.53) { Translate = PointF.Empty, Easing = Easing.CubicBezier(0.215, 0.61, 0.355, 1) },
        new Keyframe(0.7) { Translate = new PointF(0, -15), Easing = Easing.CubicBezier(0.755, 0.05, 0.855, 0.06) },
        new Keyframe(0.8) { Translate = PointF.Empty, Easing = Easing.CubicBezier(0.215, 0.61, 0.355, 1) },
        new Keyframe(0.9) { Translate = new PointF(0, -4) },
        new Keyframe(1) { Translate = PointF.Empty })
    {
        Duration = TimeSpan.FromSeconds(1),
        Easing = Easing.Linear,
    };

    /// <summary><c>shake</c>: moves 10 pixels left and right five times, 500 ms (the "wrong password" shake).</summary>
    public static Animation Shake { get; } = new("shake", ShakeKeyframes())
    {
        Duration = TimeSpan.FromMilliseconds(500),
        Easing = Easing.EaseInOut,
    };

    /// <summary><c>pulse</c>: scale 1 to 1.05 and back, 1 s, ease-in-out, infinite.</summary>
    public static Animation Pulse { get; } = new("pulse",
        new Keyframe(0) { Scale = new SizeF(1, 1) },
        new Keyframe(0.5) { Scale = new SizeF(1.05f, 1.05f) },
        new Keyframe(1) { Scale = new SizeF(1, 1) })
    {
        Duration = TimeSpan.FromSeconds(1),
        Easing = Easing.EaseInOut,
        IterationCount = double.PositiveInfinity,
    };

    /// <summary><c>spin</c>: one turn clockwise per second, linear, infinite.</summary>
    public static Animation Spin { get; } = new("spin", new Keyframe(0) { Rotate = 0 }, new Keyframe(1) { Rotate = 360 })
    {
        Duration = TimeSpan.FromSeconds(1),
        Easing = Easing.Linear,
        IterationCount = double.PositiveInfinity,
    };

    /// <summary><c>flash</c>: the back color goes to the theme accent and back, 600 ms.</summary>
    public static Animation Flash { get; } = new("flash", new Keyframe(0.5) { BackColor = ThemeColor("Accent") })
    {
        Duration = TimeSpan.FromMilliseconds(600),
        Easing = Easing.EaseInOut,
    };

    /// <summary><c>highlight</c>: the back color starts at the light theme accent and fades back, 1 s, ease-out.</summary>
    public static Animation Highlight { get; } = new("highlight", new Keyframe(0) { BackColor = ThemeColor("AccentLight") })
    {
        Duration = TimeSpan.FromSeconds(1),
        Easing = Easing.EaseOut,
    };

    /// <summary><c>wipe-right</c>: uncovered from the left edge to the right one, 300 ms.</summary>
    public static Animation WipeRight { get; } = Wipe(SlideDirection.Right);

    /// <summary><c>wipe-left</c>: uncovered from the right edge to the left one.</summary>
    public static Animation WipeLeft { get; } = Wipe(SlideDirection.Left);

    /// <summary><c>wipe-down</c>: uncovered from the top edge down.</summary>
    public static Animation WipeDown { get; } = Wipe(SlideDirection.Down);

    /// <summary><c>wipe-up</c>: uncovered from the bottom edge up.</summary>
    public static Animation WipeUp { get; } = Wipe(SlideDirection.Up);

    /// <summary><c>wipe-start</c>: uncovered towards the start side (to the left, to the right in right-to-left text).</summary>
    public static Animation WipeStart { get; } = Wipe(SlideDirection.Start);

    /// <summary><c>wipe-end</c>: uncovered towards the end side (the reading direction).</summary>
    public static Animation WipeEnd { get; } = Wipe(SlideDirection.End);

    /// <summary><c>reveal</c>: uncovered from the center outwards, fading in, 300 ms.</summary>
    public static Animation Reveal { get; } = new("reveal",
        new Keyframe(0) { Clip = new RectangleF(0.5f, 0.5f, 0, 0), Opacity = 0 },
        new Keyframe(1) { Clip = new RectangleF(0, 0, 1, 1), Opacity = 1 })
    {
        Duration = TimeSpan.FromMilliseconds(300),
        Easing = Decelerate,
    };

    /// <summary>
    ///  <c>collapse</c>: the height goes to 0 through the layout (docked and anchored siblings follow), 250 ms, holds the
    ///  end. <c>expand</c> brings it back.
    /// </summary>
    public static Animation Collapse { get; } = new("collapse", new Keyframe(0) { HeightFactor = 1 }, new Keyframe(1) { HeightFactor = 0 })
    {
        Duration = TimeSpan.FromMilliseconds(250),
        Easing = Easing.EaseInOut,
        FillMode = AnimationFillMode.Forwards,
    };

    /// <summary><c>expand</c>: the height grows from 0 to the height the control had before <c>collapse</c> (or its current one), 250 ms.</summary>
    public static Animation Expand { get; } = new("expand", new Keyframe(0) { HeightFactor = 0 }, new Keyframe(1) { HeightFactor = 1 })
    {
        Duration = TimeSpan.FromMilliseconds(250),
        Easing = Easing.EaseInOut,
        FillMode = AnimationFillMode.Forwards,
    };

    /// <summary>A slide in from <paramref name="direction"/>: over the size of the control, or <see cref="SubtleDistance"/> pixels with a fade (<c>slide-in-up-subtle</c>).</summary>
    public static Animation SlideIn(SlideDirection direction, bool subtle = false)
    {
        PointF from = Offset(direction, entering: true);
        string name = "slide-in-" + Name(direction) + (subtle ? "-subtle" : string.Empty);
        return Logical(subtle
            ? new Animation(name,
                new Keyframe(0) { Translate = new PointF(from.X * SubtleDistance, from.Y * SubtleDistance), Opacity = 0 },
                new Keyframe(1) { Translate = PointF.Empty, Opacity = 1 })
            {
                Duration = TimeSpan.FromMilliseconds(200),
                Easing = Decelerate,
            }
            : new Animation(name,
                new Keyframe(0) { TranslateRelative = from },
                new Keyframe(1) { TranslateRelative = PointF.Empty })
            {
                Duration = TimeSpan.FromMilliseconds(300),
                Easing = Decelerate,
            }, direction);
    }

    /// <summary>Marks an animation built for a logical side (<see cref="SlideDirection.Start"/>, <see cref="SlideDirection.End"/>) as flow-relative.</summary>
    private static Animation Logical(Animation animation, SlideDirection direction)
        => direction is SlideDirection.Start or SlideDirection.End ? animation with { FlowRelative = true } : animation;

    /// <summary>A slide out towards <paramref name="direction"/> (holds the end); <paramref name="subtle"/> moves <see cref="SubtleDistance"/> pixels and fades out.</summary>
    public static Animation SlideOut(SlideDirection direction, bool subtle = false)
    {
        PointF to = Offset(direction, entering: false);
        string name = "slide-out-" + Name(direction) + (subtle ? "-subtle" : string.Empty);
        return Logical(subtle
            ? new Animation(name,
                new Keyframe(0) { Translate = PointF.Empty, Opacity = 1 },
                new Keyframe(1) { Translate = new PointF(to.X * SubtleDistance, to.Y * SubtleDistance), Opacity = 0 })
            {
                Duration = TimeSpan.FromMilliseconds(150),
                Easing = Accelerate,
                FillMode = AnimationFillMode.Forwards,
            }
            : new Animation(name,
                new Keyframe(0) { TranslateRelative = PointF.Empty },
                new Keyframe(1) { TranslateRelative = to })
            {
                Duration = TimeSpan.FromMilliseconds(250),
                Easing = Accelerate,
                FillMode = AnimationFillMode.Forwards,
            }, direction);
    }

    /// <summary>A wipe towards <paramref name="direction"/> (a clip that grows from the opposite edge).</summary>
    public static Animation Wipe(SlideDirection direction)
    {
        RectangleF from = direction switch
        {
            SlideDirection.Right or SlideDirection.End => new RectangleF(0, 0, 0, 1),
            SlideDirection.Left or SlideDirection.Start => new RectangleF(1, 0, 0, 1),
            SlideDirection.Down => new RectangleF(0, 0, 1, 0),
            _ => new RectangleF(0, 1, 1, 0),
        };

        return Logical(new Animation("wipe-" + Name(direction),
            new Keyframe(0) { Clip = from },
            new Keyframe(1) { Clip = new RectangleF(0, 0, 1, 1) })
        {
            Duration = TimeSpan.FromMilliseconds(300),
            Easing = Easing.EaseInOut,
        }, direction);
    }

    /// <summary>The presets by CSS name (the names of <see cref="Animation.Parse(string)"/>).</summary>
    public static IReadOnlyList<Animation> All { get; } =
    [
        FadeIn, FadeOut,
        SlideInLeft, SlideInRight, SlideInUp, SlideInDown,
        SlideIn(SlideDirection.Left, true), SlideIn(SlideDirection.Right, true), SlideIn(SlideDirection.Up, true), SlideIn(SlideDirection.Down, true),
        SlideOutLeft, SlideOutRight, SlideOutUp, SlideOutDown,
        SlideOut(SlideDirection.Left, true), SlideOut(SlideDirection.Right, true), SlideOut(SlideDirection.Up, true), SlideOut(SlideDirection.Down, true),
        ZoomIn, ZoomOut, PopIn, Bounce, Shake, Pulse, Spin, Flash, Highlight,
        WipeLeft, WipeRight, WipeUp, WipeDown, Reveal, Collapse, Expand,
        SlideInStart, SlideInEnd, SlideIn(SlideDirection.Start, true), SlideIn(SlideDirection.End, true),
        SlideOutStart, SlideOutEnd, SlideOut(SlideDirection.Start, true), SlideOut(SlideDirection.End, true),
        WipeStart, WipeEnd,
    ];

    private static string Name(SlideDirection direction) => direction switch
    {
        SlideDirection.Left => "left",
        SlideDirection.Right => "right",
        SlideDirection.Up => "up",
        SlideDirection.Start => "start",
        SlideDirection.End => "end",
        _ => "down",
    };

    /// <summary>The unit translation of the off-screen end of a slide (animate.css directions).</summary>
    private static PointF Offset(SlideDirection direction, bool entering) => (direction, entering) switch
    {
        (SlideDirection.Left or SlideDirection.Start, true) => new PointF(-1, 0),
        (SlideDirection.Right or SlideDirection.End, true) => new PointF(1, 0),
        (SlideDirection.Up, true) => new PointF(0, 1),
        (SlideDirection.Down, true) => new PointF(0, -1),
        (SlideDirection.Left or SlideDirection.Start, false) => new PointF(-1, 0),
        (SlideDirection.Right or SlideDirection.End, false) => new PointF(1, 0),
        (SlideDirection.Up, false) => new PointF(0, -1),
        _ => new PointF(0, 1),
    };

    private static IEnumerable<Keyframe> ShakeKeyframes()
    {
        yield return new Keyframe(0) { Translate = PointF.Empty };
        for (int i = 1; i <= 9; i++)
        {
            yield return new Keyframe(i / 10.0) { Translate = new PointF(i % 2 == 1 ? -10 : 10, 0) };
        }

        yield return new Keyframe(1) { Translate = PointF.Empty };
    }
}
