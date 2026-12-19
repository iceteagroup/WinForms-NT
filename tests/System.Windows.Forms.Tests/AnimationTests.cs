// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms.Animation;
using System.Windows.Forms.Platform.Headless;
using Anim = System.Windows.Forms.Animation.Animation;

namespace System.Windows.Forms.Tests;

/// <summary>Animations on controls with the manual headless frame clock: handles, painting, invalidation, hit testing, layout.</summary>
public class AnimationTests : HeadlessTest, IDisposable
{
    private readonly HeadlessFrameClock _clock = new();

    public AnimationTests()
    {
        Platform.PrefersReducedMotion = false;
        Platform.AnimationClock = _clock;

        // The windows of these tests open without the theme's animation.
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

    private static Anim Linear(string name, TimeSpan duration, params Keyframe[] keyframes)
        => new(name, keyframes) { Duration = duration, Easing = Easing.Linear };

    private (Form Form, Panel Panel, Button Button) CreateForm()
    {
        Form form = new()
        {
            StartPosition = FormStartPosition.Manual,
            FormBorderStyle = FormBorderStyle.None,
            Bounds = new Rectangle(0, 0, 400, 300),
            BackColor = Color.White,
        };
        Panel panel = new() { Bounds = new Rectangle(40, 40, 120, 80), BackColor = Color.FromArgb(255, 30, 120, 200) };
        Label inner = new() { Text = "Inner", Bounds = new Rectangle(10, 10, 80, 24), BackColor = Color.FromArgb(255, 250, 220, 120) };
        panel.Controls.Add(inner);
        Button button = new() { Text = "Button", Bounds = new Rectangle(220, 40, 100, 30) };
        form.Controls.Add(panel);
        form.Controls.Add(button);
        form.Show();
        DoEvents();
        return (form, panel, button);
    }

    private static Bitmap Frame(Form form)
    {
        DoEvents();
        return (Bitmap)WindowOf(form).Surface!.Clone();
    }

    private static Bitmap Crop(Bitmap source, Rectangle area)
    {
        Bitmap crop = new(area.Width, area.Height, PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(crop);
        g.CompositingMode = CompositingMode.SourceCopy;
        g.DrawImage(source, new Rectangle(Point.Empty, area.Size), area, GraphicsUnit.Pixel);
        return crop;
    }

    private static int MaxDifference(Bitmap a, Bitmap b, Rectangle? area = null)
    {
        Rectangle r = area ?? new Rectangle(Point.Empty, a.Size);
        int max = 0;
        for (int y = r.Top; y < r.Bottom; y++)
        {
            for (int x = r.Left; x < r.Right; x++)
            {
                Color p = a.GetPixel(x, y), q = b.GetPixel(x, y);
                max = Math.Max(max, Math.Max(Math.Max(Math.Abs(p.R - q.R), Math.Abs(p.G - q.G)), Math.Max(Math.Abs(p.B - q.B), Math.Abs(p.A - q.A))));
            }
        }

        return max;
    }

    [Fact]
    public void Handle_RunsToCompletion()
    {
        (Form form, Panel panel, _) = CreateForm();
        AnimationHandle handle = panel.Animate(Linear("t", TimeSpan.FromMilliseconds(100), new Keyframe(0) { Opacity = 0 }));
        Assert.Equal(AnimationState.Pending, handle.State);
        Assert.NotNull(panel.NTVisual);
        Assert.Equal(0, panel.NTVisual!.Opacity);
        bool completed = false;
        handle.Completed += (_, _) => completed = true;

        _clock.Advance(TimeSpan.FromMilliseconds(50));
        Assert.Equal(AnimationState.Running, handle.State);
        Assert.InRange(panel.NTVisual!.Opacity, 0.45f, 0.55f);

        _clock.Advance(TimeSpan.FromMilliseconds(60));
        Assert.Equal(AnimationState.Finished, handle.State);
        Assert.True(handle.Completion.IsCompletedSuccessfully);
        Assert.True(completed);
        Assert.Null(panel.NTVisual);
        Assert.Equal(0, NTAnimationClock.PlayerCount);
        Assert.False(_clock.HasPendingFrame);
        form.Dispose();
    }

    [Fact]
    public void Handle_PauseResumeCancelFinishAndRate()
    {
        (Form form, Panel panel, _) = CreateForm();
        AnimationHandle handle = panel.Animate(Linear("t", TimeSpan.FromMilliseconds(200), new Keyframe(0) { Translate = new PointF(-100, 0) }));
        _clock.Advance(TimeSpan.FromMilliseconds(50));
        handle.Pause();
        Assert.Equal(AnimationState.Paused, handle.State);
        float paused = panel.NTVisual!.Translate.X;
        _clock.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Equal(paused, panel.NTVisual!.Translate.X);
        handle.Resume();
        _clock.Advance(TimeSpan.FromMilliseconds(50));
        Assert.InRange(panel.NTVisual!.Translate.X, -51, -49);

        handle.PlaybackRate = 2;
        _clock.Advance(TimeSpan.FromMilliseconds(25));
        Assert.InRange(panel.NTVisual!.Translate.X, -26, -24);

        handle.Cancel();
        Assert.Equal(AnimationState.Canceled, handle.State);
        Assert.True(handle.Completion.IsCanceled);
        Assert.Null(panel.NTVisual);

        AnimationHandle fill = panel.Animate(Linear("f", TimeSpan.FromMilliseconds(200), new Keyframe(1) { Opacity = 0.5 }) with { FillMode = AnimationFillMode.Forwards });
        fill.Finish();
        Assert.Equal(AnimationState.Finished, fill.State);
        Assert.Equal(0.5f, panel.NTVisual!.Opacity);
        Assert.Single(panel.GetAnimations());
        panel.StopAnimations();
        Assert.Null(panel.NTVisual);
        Assert.Empty(panel.GetAnimations());
        form.Dispose();
    }

    [Fact]
    public void LateFrames_CatchUp()
    {
        (Form form, Panel panel, _) = CreateForm();
        panel.Animate(Linear("t", TimeSpan.FromMilliseconds(1000), new Keyframe(1) { Translate = new PointF(100, 0) }));
        _clock.Jump(TimeSpan.FromMilliseconds(700));
        Assert.Equal(70, panel.NTVisual!.Translate.X, 3);
        form.Dispose();
    }

    [Fact]
    public void Translate_FrameEqualsTheControlMoved()
    {
        (Form form, Panel panel, _) = CreateForm();
        panel.Animate(Linear("t", TimeSpan.FromMilliseconds(100), new Keyframe(0) { Translate = new PointF(20, 30) }, new Keyframe(1) { Translate = new PointF(20, 30) }));
        _clock.Advance(TimeSpan.FromMilliseconds(16));
        using Bitmap animated = Frame(form);
        Snapshot(form, "animation-translate");
        panel.StopAnimations();
        panel.Location = new Point(60, 70);
        using Bitmap moved = Frame(form);
        Assert.Equal(0, MaxDifference(animated, moved));
        form.Dispose();
    }

    [Fact]
    public void Opacity_FrameIsTheBlend()
    {
        (Form form, Panel panel, _) = CreateForm();
        Rectangle area = panel.Bounds;
        using Bitmap opaque = Frame(form);
        panel.Visible = false;
        using Bitmap background = Frame(form);
        panel.Visible = true;
        DoEvents();

        panel.Animate(Linear("o", TimeSpan.FromMilliseconds(100), new Keyframe(0) { Opacity = 0.25 }, new Keyframe(1) { Opacity = 0.25 }));
        _clock.Advance(TimeSpan.FromMilliseconds(16));
        using Bitmap faded = Frame(form);
        for (int y = area.Top; y < area.Bottom; y += 7)
        {
            for (int x = area.Left; x < area.Right; x += 7)
            {
                Color o = opaque.GetPixel(x, y), b = background.GetPixel(x, y), f = faded.GetPixel(x, y);
                Assert.InRange(f.R, (0.25 * o.R) + (0.75 * b.R) - 3, (0.25 * o.R) + (0.75 * b.R) + 3);
                Assert.InRange(f.B, (0.25 * o.B) + (0.75 * b.B) - 3, (0.25 * o.B) + (0.75 * b.B) + 3);
            }
        }

        Assert.Equal(0, MaxDifference(background, faded, new Rectangle(0, 0, 400, 30)));
        form.Dispose();
    }

    [Fact]
    public void Scale_FrameEqualsTheReferenceComposite()
    {
        (Form form, Panel panel, _) = CreateForm();
        Rectangle area = panel.Bounds;
        using Bitmap opaque = Frame(form);
        using Bitmap content = Crop(opaque, area);
        panel.Visible = false;
        using Bitmap expected = Frame(form);
        panel.Visible = true;
        DoEvents();

        panel.Animate(Linear("s", TimeSpan.FromMilliseconds(100),
            new Keyframe(0) { Scale = new SizeF(0.5f, 0.5f), Rotate = 30 }, new Keyframe(1) { Scale = new SizeF(0.5f, 0.5f), Rotate = 30 }));
        _clock.Advance(TimeSpan.FromMilliseconds(16));
        using Bitmap scaled = Frame(form);

        // The reference: the untransformed pixels of the panel drawn with the same transform in a reference Graphics.
        using (Graphics g = Graphics.FromImage(expected))
        {
            g.TranslateTransform(area.X + (area.Width / 2f), area.Y + (area.Height / 2f));
            g.RotateTransform(30);
            g.ScaleTransform(0.5f, 0.5f);
            g.TranslateTransform(-area.Width / 2f, -area.Height / 2f);
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(content, new RectangleF(0, 0, area.Width, area.Height), new RectangleF(0, 0, area.Width, area.Height), GraphicsUnit.Pixel);
        }

        Assert.InRange(MaxDifference(expected, scaled), 0, 8);
        Snapshot(form, "animation-scale-rotate");
        form.Dispose();
    }

    [Fact]
    public void Frame_InvalidatesOnlyOldAndNewBounds()
    {
        (Form form, Panel panel, Button button) = CreateForm();
        NTTopLevelWindow window = form.NTOwnWindow!;
        panel.Animate(Linear("t", TimeSpan.FromMilliseconds(1000), new Keyframe(1) { Translate = new PointF(100, 0) }));
        _clock.Advance(TimeSpan.FromMilliseconds(100));
        Rectangle before = Rectangle.Ceiling(new RectangleF(panel.Left + panel.NTVisual!.Translate.X, panel.Top, panel.Width, panel.Height));

        // One more frame, without painting it: the invalid area is the union of where the panel was and where it is.
        NTAnimationClock.Tick(_clock.Now + TimeSpan.FromMilliseconds(100));
        Rectangle after = Rectangle.Ceiling(new RectangleF(panel.Left + panel.NTVisual!.Translate.X, panel.Top, panel.Width, panel.Height));
        Rectangle dirty = window.DirtyRectangles.Aggregate(Rectangle.Union);
        Rectangle union = Rectangle.Union(before, after);
        Assert.True(dirty.Contains(union) && Rectangle.Inflate(union, 1, 1).Contains(dirty), $"{dirty} for {union}");
        Assert.False(dirty.IntersectsWith(button.Bounds));
        form.Dispose();
    }

    [Fact]
    public void InvalidationInsideTheAnimatedSubtree_RepaintsTheLayer()
    {
        (Form form, Panel panel, _) = CreateForm();
        Label inner = (Label)panel.Controls[0];
        panel.Animate(Linear("t", TimeSpan.FromMilliseconds(1000), new Keyframe(0) { Translate = new PointF(30, 0) }, new Keyframe(1) { Translate = new PointF(30, 0) }));
        _clock.Advance(TimeSpan.FromMilliseconds(16));
        int painted = NTControlVisual.LayerPaintCount;
        _clock.Advance(TimeSpan.FromMilliseconds(50));
        Assert.Equal(painted, NTControlVisual.LayerPaintCount);

        inner.BackColor = Color.FromArgb(255, 200, 0, 0);
        NTTopLevelWindow window = form.NTOwnWindow!;
        Rectangle dirty = window.DirtyRectangles.Aggregate(Rectangle.Union);
        Assert.Equal(new Rectangle(panel.Left + 30 + inner.Left, panel.Top + inner.Top, inner.Width, inner.Height), dirty);
        using Bitmap frame = Frame(form);
        Assert.Equal(painted + 1, NTControlVisual.LayerPaintCount);
        Assert.Equal(Color.FromArgb(255, 200, 0, 0), frame.GetPixel(panel.Left + 30 + inner.Left + 2, panel.Top + inner.Top + 2));
        form.Dispose();
    }

    [Fact]
    public void HitTesting_UsesTheInverseTransform()
    {
        (Form form, _, Button button) = CreateForm();
        int clicks = 0;
        button.Click += (_, _) => clicks++;
        MouseEventArgs? down = null;
        button.MouseDown += (_, e) => down = e;
        button.Animate(Linear("t", TimeSpan.FromMilliseconds(1000), new Keyframe(0) { Translate = new PointF(0, 100) }, new Keyframe(1) { Translate = new PointF(0, 100) }));
        _clock.Advance(TimeSpan.FromMilliseconds(16));
        HeadlessWindow window = WindowOf(form);

        window.Click(button.Left + 10, button.Top + 10);
        DoEvents();
        Assert.Equal(0, clicks);

        window.Click(button.Left + 10, button.Top + 110);
        DoEvents();
        Assert.Equal(1, clicks);
        Assert.Equal(new Point(10, 10), down!.Location);

        // Held at opacity 0: no input.
        button.StopAnimations();
        button.Animate(Linear("o", TimeSpan.FromMilliseconds(10), new Keyframe(1) { Opacity = 0 }) with { FillMode = AnimationFillMode.Forwards });
        _clock.Advance(TimeSpan.FromMilliseconds(20));
        window.Click(button.Left + 10, button.Top + 10);
        DoEvents();
        Assert.Equal(1, clicks);
        form.Dispose();
    }

    [Fact]
    public void HeldTransform_PaintsWithoutALayer()
    {
        (Form form, Panel panel, _) = CreateForm();
        panel.Animate(Linear("t", TimeSpan.FromMilliseconds(50), new Keyframe(1) { Translate = new PointF(25, 5) }) with { FillMode = AnimationFillMode.Forwards });
        _clock.Advance(TimeSpan.FromMilliseconds(100));
        Assert.NotNull(panel.NTVisual);
        Assert.Null(panel.NTVisual!.Layer);
        using Bitmap held = Frame(form);
        panel.StopAnimations();
        panel.Location = new Point(65, 45);
        using Bitmap moved = Frame(form);
        Assert.Equal(0, MaxDifference(held, moved));
        form.Dispose();
    }

    [Fact]
    public void Colors_GoThroughTheProperties()
    {
        (Form form, Panel panel, _) = CreateForm();
        Color original = panel.BackColor;
        panel.Animate(Linear("c", TimeSpan.FromMilliseconds(100), new Keyframe(1) { BackColor = Color.FromArgb(255, 230, 120, 0) }));
        _clock.Advance(TimeSpan.FromMilliseconds(50));
        Assert.Equal(AnimationTimeline.LerpColor(original, Color.FromArgb(255, 230, 120, 0), 0.5), panel.BackColor);
        _clock.Advance(TimeSpan.FromMilliseconds(60));
        Assert.Equal(original, panel.BackColor);

        // An inherited color is inherited again after the animation.
        Label label = (Label)panel.Controls[0];
        label.BackColor = Color.Empty;
        Assert.False(label.ShouldSerializeBackColor());
        label.Animate(Animations.Flash);
        _clock.Advance(TimeSpan.FromMilliseconds(300));
        Assert.NotEqual(panel.BackColor, label.BackColor);
        _clock.Advance(TimeSpan.FromMilliseconds(400));
        Assert.False(label.ShouldSerializeBackColor());
        form.Dispose();
    }

    [Fact]
    public void AnimateTo_LayoutUpdatesSiblings()
    {
        Form form = new() { StartPosition = FormStartPosition.Manual, FormBorderStyle = FormBorderStyle.None, Bounds = new Rectangle(0, 0, 400, 300) };
        Panel fill = new() { Dock = DockStyle.Fill };
        Panel sidebar = new() { Dock = DockStyle.Left, Width = 200 };
        form.Controls.Add(fill);
        form.Controls.Add(sidebar);
        form.Show();
        DoEvents();
        Assert.Equal(200, fill.Left);

        AnimationHandle handle = sidebar.AnimateTo("Width", 50, TimeSpan.FromMilliseconds(100), Easing.Linear);
        _clock.Advance(TimeSpan.FromMilliseconds(50));
        Assert.Equal(125, sidebar.Width);
        Assert.Equal(125, fill.Left);

        // A new transition of the same property replaces the running one, from where it is.
        AnimationHandle back = sidebar.AnimateTo("width", 225, TimeSpan.FromMilliseconds(100), Easing.Linear);
        Assert.Equal(AnimationState.Canceled, handle.State);
        _clock.Advance(TimeSpan.FromMilliseconds(50));
        Assert.Equal(175, sidebar.Width);
        _clock.Advance(TimeSpan.FromMilliseconds(60));
        Assert.Equal(AnimationState.Finished, back.State);
        Assert.Equal(225, fill.Left);

        sidebar.AnimateTo("BackColor", Color.Red, TimeSpan.FromMilliseconds(10));
        sidebar.AnimateTo("Padding", new Padding(4), TimeSpan.FromMilliseconds(10));
        sidebar.AnimateTo("Bounds", new Rectangle(0, 0, 100, 300), TimeSpan.FromMilliseconds(10));
        _clock.Advance(TimeSpan.FromMilliseconds(20));
        Assert.Equal(Color.Red, sidebar.BackColor);
        Assert.Equal(new Padding(4), sidebar.Padding);
        Assert.Throws<ArgumentException>(() => sidebar.AnimateTo("Text", "x", TimeSpan.FromMilliseconds(10)));
        Assert.Throws<ArgumentException>(() => sidebar.AnimateTo("Location", 5, TimeSpan.FromMilliseconds(10)));
        form.Dispose();
    }

    [Fact]
    public void CollapseAndExpand_GoThroughTheLayout()
    {
        Form form = new() { StartPosition = FormStartPosition.Manual, FormBorderStyle = FormBorderStyle.None, Bounds = new Rectangle(0, 0, 400, 300) };
        Panel fill = new() { Dock = DockStyle.Fill };
        Panel header = new() { Dock = DockStyle.Top, Height = 80 };
        form.Controls.Add(fill);
        form.Controls.Add(header);
        form.Show();
        DoEvents();

        header.Animate("collapse 100ms linear");
        _clock.Advance(TimeSpan.FromMilliseconds(50));
        Assert.Equal(40, header.Height);
        Assert.Equal(40, fill.Top);
        _clock.Advance(TimeSpan.FromMilliseconds(60));
        Assert.Equal(0, header.Height);

        header.Animate("expand 100ms linear");
        _clock.Advance(TimeSpan.FromMilliseconds(25));
        Assert.Equal(20, header.Height);
        _clock.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Equal(80, header.Height);
        Assert.Equal(80, fill.Top);
        form.Dispose();
    }

    [Fact]
    public void ReducedMotion_JumpsToTheEnd()
    {
        (Form form, Panel panel, _) = CreateForm();
        Platform.PrefersReducedMotion = true;
        AnimationHandle handle = panel.Animate("fade-out 1s");
        Assert.Equal(AnimationState.Finished, handle.State);
        Assert.Equal(0, panel.NTVisual!.Opacity);
        panel.StopAnimations();

        Platform.PrefersReducedMotion = false;
        AnimationSettings.ReduceMotion = true;
        Assert.True(AnimationSettings.IsReducedMotion);
        Assert.True(panel.Animate("spin").Completion.IsCompleted);
        AnimationSettings.ReduceMotion = null;

        AppContext.SetSwitch("System.Windows.Forms.Animations.Disabled", true);
        try
        {
            Assert.True(AnimationSettings.IsReducedMotion);
        }
        finally
        {
            AppContext.SetSwitch("System.Windows.Forms.Animations.Disabled", false);
        }

        Environment.SetEnvironmentVariable("WINFORMS_NT_ANIMATIONS", "0");
        try
        {
            Assert.True(AnimationSettings.IsReducedMotion);
        }
        finally
        {
            Environment.SetEnvironmentVariable("WINFORMS_NT_ANIMATIONS", null);
        }

        Assert.False(AnimationSettings.IsReducedMotion);
        form.Dispose();
    }

    [Fact]
    public void Form_OpacityAndTranslateGoToThePlatformWindow()
    {
        (Form form, _, _) = CreateForm();
        HeadlessWindow window = WindowOf(form);
        window.OpacityHistory.Clear();
        window.BoundsHistory.Clear();
        form.Animate(Linear("w", TimeSpan.FromMilliseconds(100), new Keyframe(0) { Opacity = 0, Translate = new PointF(0, 40) }));
        Assert.Equal(0, window.Opacity);
        Assert.Equal(new Rectangle(0, 40, 400, 300), window.Bounds);
        Assert.Equal(new Rectangle(0, 0, 400, 300), form.Bounds);
        _clock.Advance(TimeSpan.FromMilliseconds(50));
        Assert.InRange(window.Opacity, 0.45, 0.55);
        Assert.Equal(new Rectangle(0, 20, 400, 300), window.Bounds);

        // A move reported by the platform during the animation does not move the form by the offset.
        ((System.Windows.Forms.Platform.IPlatformWindowSink)form.NTOwnWindow!).OnBoundsChanged(new Rectangle(10, 30, 400, 300));
        Assert.Equal(new Point(10, 10), form.Location);

        _clock.Advance(TimeSpan.FromMilliseconds(60));
        Assert.Equal(1, window.Opacity);
        Assert.Equal(new Rectangle(10, 10, 400, 300), window.Bounds);
        Assert.True(window.OpacityHistory.Count >= 3);
        Assert.Contains(window.BoundsHistory, b => b.Y == 40);
        form.Dispose();
    }

    [Fact]
    public void Form_ScalePresentsTheSurfaceTransformed()
    {
        Form form = new()
        {
            StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(0, 0, 300, 200),
            BackColor = Color.FromArgb(255, 20, 140, 60),
        };
        form.Show();
        DoEvents();
        HeadlessWindow window = WindowOf(form);
        form.Animate(Linear("z", TimeSpan.FromMilliseconds(100), new Keyframe(0) { Scale = new SizeF(0.5f, 0.5f) }, new Keyframe(1) { Scale = new SizeF(0.5f, 0.5f) }));
        _clock.Advance(TimeSpan.FromMilliseconds(16));
        Assert.NotNull(form.NTOwnWindow!.PresentationTransform);
        Bitmap presented = window.Surface!;
        Assert.Equal(0, presented.GetPixel(20, 20).A);
        Assert.Equal(Color.FromArgb(255, 20, 140, 60), presented.GetPixel(150, 120));
        form.StopAnimations();
        DoEvents();
        Assert.Null(form.NTOwnWindow!.PresentationTransform);
        Assert.Equal(Color.FromArgb(255, 20, 140, 60), window.Surface!.GetPixel(30, 120));
        form.Dispose();
    }

    [Fact]
    public void NoFramesWhenIdle()
    {
        (Form form, Panel panel, _) = CreateForm();
        Assert.False(_clock.HasPendingFrame);
        AnimationHandle handle = panel.Animate("pulse");
        Assert.True(_clock.HasPendingFrame);
        _clock.Advance(TimeSpan.FromMilliseconds(100));
        handle.Cancel();
        _clock.Frame();
        Assert.False(_clock.HasPendingFrame);
        form.Dispose();
    }
}
