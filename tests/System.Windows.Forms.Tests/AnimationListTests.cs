// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Animation;
using System.Windows.Forms.Platform.Headless;
using Anim = System.Windows.Forms.Animation.Animation;

namespace System.Windows.Forms.Tests;

/// <summary>The list form of the shorthand ("a 1s, b 2s") and animation-composition, with the manual frame clock.</summary>
public class AnimationListTests : HeadlessTest, IDisposable
{
    private readonly HeadlessFrameClock _clock = new();

    public AnimationListTests()
    {
        Platform.PrefersReducedMotion = false;
        Platform.AnimationClock = _clock;
        AnimationSettings.ThemeAnimationsEnabled = false;
    }

    void IDisposable.Dispose()
    {
        Platform.AnimationClock = null;
        Platform.PrefersReducedMotion = true;
        AnimationSettings.ReduceMotion = null;
        AnimationSettings.ThemeAnimationsEnabled = true;
        Dispose();
    }

    private static Anim Linear(string name, int milliseconds, params Keyframe[] keyframes)
        => new(name, keyframes) { Duration = TimeSpan.FromMilliseconds(milliseconds), Easing = Easing.Linear };

    private (Form Form, Panel Panel) CreateForm()
    {
        Form form = new()
        {
            StartPosition = FormStartPosition.Manual,
            FormBorderStyle = FormBorderStyle.None,
            Bounds = new Rectangle(0, 0, 400, 300),
        };
        Panel panel = new() { Bounds = new Rectangle(40, 40, 120, 80), BackColor = Color.SteelBlue };
        form.Controls.Add(panel);
        form.Show();
        DoEvents();
        return (form, panel);
    }

    [Fact]
    public void ParseList_ReadsEveryItem()
    {
        IReadOnlyList<Anim> list = Anim.ParseList("animation: fade-in 200ms, slide-in-up 300ms 100ms ease-in;");
        Assert.Equal(2, list.Count);
        Assert.Equal("fade-in", list[0].Name);
        Assert.Equal(TimeSpan.FromMilliseconds(200), list[0].Duration);
        Assert.Equal("slide-in-up", list[1].Name);
        Assert.Equal(TimeSpan.FromMilliseconds(300), list[1].Duration);
        Assert.Equal(TimeSpan.FromMilliseconds(100), list[1].Delay);
        Assert.Same(Easing.EaseIn, list[1].Easing);

        // Parentheses keep their commas.
        IReadOnlyList<Anim> bezier = Anim.ParseList("zoom-in 1s cubic-bezier(.1, .9, .2, 1), pulse");
        Assert.Equal(2, bezier.Count);

        Assert.Single(Anim.ParseList("shake"));
        Assert.False(Anim.TryParseList("fade-in, nope", out _));
        Assert.False(Anim.TryParseList(" , ", out _));

        // The single form still refuses lists.
        Assert.False(Anim.TryParse("fade-in, fade-out", out _));
    }

    [Fact]
    public void Parse_CompositionKeywords()
    {
        Assert.Equal(AnimationComposition.Add, Anim.Parse("spin 1s add").Composition);
        Assert.Equal(AnimationComposition.Accumulate, Anim.Parse("pulse accumulate").Composition);
        Assert.Equal(AnimationComposition.Replace, Anim.Parse("pulse").Composition);
    }

    [Fact]
    public void Compose_FollowsTheCssRules()
    {
        AnimationValues under = new() { Opacity = 0.5, Translate = new PointF(10, 0), Scale = new SizeF(2, 2), Rotate = 10, Clip = new RectangleF(0, 0, 0.5f, 1) };
        AnimationValues over = new() { Translate = new PointF(5, 5), Scale = new SizeF(1.5f, 1.5f), Rotate = 20 };

        AnimationValues replaced = AnimationValues.Compose(under, over, AnimationComposition.Replace);
        Assert.Equal(new PointF(5, 5), replaced.Translate);
        Assert.Equal(new SizeF(1.5f, 1.5f), replaced.Scale);
        Assert.Equal(20, replaced.Rotate);
        Assert.Equal(0.5, replaced.Opacity);              // not set by over: kept
        Assert.Equal(new RectangleF(0, 0, 0.5f, 1), replaced.Clip);

        AnimationValues added = AnimationValues.Compose(under, over, AnimationComposition.Add);
        Assert.Equal(new PointF(15, 5), added.Translate);
        Assert.Equal(new SizeF(3, 3), added.Scale);       // scale(2) scale(1.5)
        Assert.Equal(30, added.Rotate);

        AnimationValues accumulated = AnimationValues.Compose(under, over, AnimationComposition.Accumulate);
        Assert.Equal(new SizeF(2.5f, 2.5f), accumulated.Scale);   // 2 + 1.5 - 1

        // Nothing under: the control's own values (opacity 1, no transform).
        AnimationValues alone = AnimationValues.Compose(default, new AnimationValues { Opacity = -0.25, Rotate = 5 }, AnimationComposition.Add);
        Assert.Equal(0.75, alone.Opacity);
        Assert.Equal(5, alone.Rotate);
    }

    [Fact]
    public void List_PlaysTogetherOnItsOwnTimelines()
    {
        (Form form, Panel panel) = CreateForm();
        Anim fade = Linear("fade", 200, new Keyframe(0) { Opacity = 0 }, new Keyframe(1) { Opacity = 1 });
        Anim slide = Linear("slide", 300, new Keyframe(0) { Translate = new PointF(0, 100) }, new Keyframe(1) { Translate = PointF.Empty }) with
        {
            Delay = TimeSpan.FromMilliseconds(100),
            FillMode = AnimationFillMode.Backwards,
        };

        AnimationHandle handle = panel.Animate([fade, slide]);
        Assert.Equal(0, panel.NTVisual!.Opacity);
        Assert.Equal(100, panel.NTVisual.Translate.Y, 3);   // backwards fill during the delay

        _clock.Jump(TimeSpan.FromMilliseconds(100));
        Assert.Equal(0.5f, panel.NTVisual!.Opacity, 3);
        Assert.Equal(100, panel.NTVisual.Translate.Y, 3);

        _clock.Jump(TimeSpan.FromMilliseconds(150));      // 250 ms: the fade is over (no fill), the slide is half-way
        Assert.Equal(1f, panel.NTVisual!.Opacity);
        Assert.Equal(50, panel.NTVisual.Translate.Y, 3);
        Assert.Equal(AnimationState.Running, handle.State);

        _clock.Jump(TimeSpan.FromMilliseconds(200));      // 450 ms: both ended
        Assert.Equal(AnimationState.Finished, handle.State);
        Assert.Null(panel.NTVisual);
        form.Dispose();
    }

    [Fact]
    public void List_LaterAnimationOverridesTheSameProperty()
    {
        (Form form, Panel panel) = CreateForm();
        Anim.Register(Linear("list-a", 100, new Keyframe(0) { Translate = new PointF(100, 0), Opacity = 0.2 }, new Keyframe(1) { Translate = new PointF(100, 0), Opacity = 0.2 }));
        Anim.Register(Linear("list-b", 100, new Keyframe(0) { Translate = new PointF(0, 40) }, new Keyframe(1) { Translate = new PointF(0, 40) }));

        panel.Animate("list-a 100ms, list-b 100ms");
        _clock.Jump(TimeSpan.FromMilliseconds(50));
        Assert.Equal(new PointF(0, 40), panel.NTVisual!.Translate);   // list-b's translate replaces list-a's
        Assert.Equal(0.2f, panel.NTVisual.Opacity, 3);                 // list-a's opacity stays

        panel.StopAnimations();
        panel.Animate("list-a 100ms, list-b 100ms add");
        _clock.Jump(TimeSpan.FromMilliseconds(50));
        Assert.Equal(new PointF(100, 40), panel.NTVisual!.Translate);  // added
        form.Dispose();
    }

    [Fact]
    public void SeparateAnimations_ComposeWithTheirComposition()
    {
        (Form form, Panel panel) = CreateForm();
        panel.Animate(Linear("r1", 100, new Keyframe(0) { Rotate = 10 }, new Keyframe(1) { Rotate = 10 }));
        panel.Animate(Linear("r2", 100, new Keyframe(0) { Rotate = 20 }, new Keyframe(1) { Rotate = 20 }) with { Composition = AnimationComposition.Add });
        _clock.Jump(TimeSpan.FromMilliseconds(50));
        Assert.Equal(30, panel.NTVisual!.Rotate, 3);
        form.Dispose();
    }

    [Fact]
    public void List_HoldsTheFilledAnimationsOnly()
    {
        (Form form, Panel panel) = CreateForm();
        Anim held = Linear("held", 100, new Keyframe(1) { Opacity = 0.5 }) with { FillMode = AnimationFillMode.Forwards };
        Anim moved = Linear("moved", 100, new Keyframe(1) { Translate = new PointF(30, 0) });
        AnimationHandle handle = panel.Animate([held, moved]);
        handle.Finish();
        Assert.Equal(AnimationState.Finished, handle.State);
        Assert.Equal(0.5f, panel.NTVisual!.Opacity);
        Assert.Equal(PointF.Empty, panel.NTVisual.Translate);
        form.Dispose();
    }

    [Fact]
    public void Animator_PlaysLists()
    {
        (Form form, Panel panel) = CreateForm();
        Animator animator = new();
        animator.SetClickAnimation(panel, "fade-in 200ms, slide-in-up-subtle 200ms");
        panel.PerformClickForTest();
        Assert.Single(panel.GetAnimations());
        animator.Dispose();
        form.Dispose();
    }
}

internal static class AnimationListTestExtensions
{
    internal static void PerformClickForTest(this Control control)
        => typeof(Control).GetMethod("OnClick", Reflection.BindingFlags.Instance | Reflection.BindingFlags.NonPublic)!.Invoke(control, [EventArgs.Empty]);
}
