// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;
using System.Windows.Forms.Animation;
using System.Windows.Forms.Platform.Headless;
using Anim = System.Windows.Forms.Animation.Animation;

namespace System.Windows.Forms.Tests;

/// <summary>Transforms inside right-to-left mirrored containers and the flow-relative presets (slide-in-start...).</summary>
public class AnimationRtlTests : HeadlessTest, IDisposable
{
    private readonly HeadlessFrameClock _clock = new();

    public AnimationRtlTests()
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

    private static Anim Hold(string name, Keyframe values)
        => new(name, values with { Offset = 0 }, values with { Offset = 1 }) { Duration = TimeSpan.FromMilliseconds(1000), Easing = Easing.Linear };

    private (Form Form, Panel Panel, Button Button) CreateForm(bool mirrored)
    {
        Form form = new()
        {
            StartPosition = FormStartPosition.Manual,
            FormBorderStyle = FormBorderStyle.None,
            Bounds = new Rectangle(0, 0, 400, 300),
            BackColor = Color.White,
            RightToLeft = mirrored ? RightToLeft.Yes : RightToLeft.No,
            RightToLeftLayout = mirrored,
        };
        Panel panel = new() { Bounds = new Rectangle(40, 40, 120, 80), BackColor = Color.FromArgb(255, 30, 120, 200) };
        panel.Controls.Add(new Label { Text = "Inner", Bounds = new Rectangle(10, 10, 60, 24), BackColor = Color.FromArgb(255, 250, 220, 120) });
        Button button = new() { Text = "Button", Bounds = new Rectangle(220, 200, 100, 30) };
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

    private static int MaxDifference(Bitmap a, Bitmap b)
    {
        int max = 0;
        for (int y = 0; y < a.Height; y++)
        {
            for (int x = 0; x < a.Width; x++)
            {
                Color p = a.GetPixel(x, y), q = b.GetPixel(x, y);
                max = Math.Max(max, Math.Max(Math.Max(Math.Abs(p.R - q.R), Math.Abs(p.G - q.G)), Math.Abs(p.B - q.B)));
            }
        }

        return max;
    }

    [Fact]
    public void MirroredContainer_TranslationFollowsTheMirroredAxis()
    {
        (Form form, Panel panel, _) = CreateForm(mirrored: true);
        Assert.True(form.NTIsMirrored);
        panel.Animate(Hold("t", new Keyframe(0) { Translate = new PointF(20, 30) }));
        _clock.Advance(TimeSpan.FromMilliseconds(16));
        Assert.Equal(-20, panel.NTVisual!.Translate.X);    // surface coordinates: to the left
        using Bitmap animated = Frame(form);
        animated.Save(Path.Combine(AppContext.BaseDirectory, "screenshots", "animation-rtl-translate.png"), ImageFormat.Png);

        // The frame equals the control moved by (20, 30) in the mirrored layout (Left grows to the left).
        panel.StopAnimations();
        panel.Location = new Point(60, 70);
        using Bitmap moved = Frame(form);
        Assert.Equal(0, MaxDifference(animated, moved));
        form.Dispose();
    }

    [Fact]
    public void MirroredContainer_RotationAndOriginAreMirrored()
    {
        (Form form, Panel panel, _) = CreateForm(mirrored: true);
        panel.Controls.Clear();     // the content of a panel is not mirrored: compare the panel's own color only
        panel.Animate(Hold("r", new Keyframe(0) { Rotate = 15, Origin = new PointF(0, 0), Clip = new RectangleF(0, 0, 0.25f, 1) }));
        _clock.Advance(TimeSpan.FromMilliseconds(16));
        NTControlVisual visual = panel.NTVisual!;
        Assert.Equal(-15, visual.Rotate);
        Assert.Equal(new PointF(1, 0), visual.Origin);
        Assert.Equal(0.75f, visual.Clip.X, 3);

        // The mirrored frame equals the mirror image of the same animation in a left-to-right form.
        using Bitmap rtl = Frame(form);
        (Form ltrForm, Panel ltrPanel, _) = CreateForm(mirrored: false);
        ltrPanel.Controls.Clear();
        ltrPanel.Animate(Hold("r", new Keyframe(0) { Rotate = 15, Origin = new PointF(0, 0), Clip = new RectangleF(0, 0, 0.25f, 1) }));
        _clock.Advance(TimeSpan.FromMilliseconds(16));
        using Bitmap ltr = Frame(ltrForm);

        int mismatches = 0;
        for (int y = 20; y < 160; y += 3)
        {
            for (int x = 0; x < 400; x += 3)
            {
                bool a = IsPanelBlue(rtl.GetPixel(399 - x, y));
                bool b = IsPanelBlue(ltr.GetPixel(x, y));
                if (a != b)
                {
                    mismatches++;
                }
            }
        }

        Assert.True(mismatches < 12, $"{mismatches} mismatching samples");
        ltrForm.Dispose();
        form.Dispose();

        static bool IsPanelBlue(Color c) => c.B > 150 && c.R < 80;
    }

    [Fact]
    public void MirroredContainer_HitTestingFollowsTheDrawing()
    {
        (Form form, _, Button button) = CreateForm(mirrored: true);
        int clicks = 0;
        button.Click += (_, _) => clicks++;
        button.Animate(Hold("t", new Keyframe(0) { Translate = new PointF(100, 0) }));
        _clock.Advance(TimeSpan.FromMilliseconds(16));
        HeadlessWindow window = WindowOf(form);

        // Physically, the button is at x = 400 - 220 - 100 = 80; translated by 100 along the mirrored axis: x = -20 .. 80.
        Rectangle physical = new(form.ClientSize.Width - button.Right, button.Top, button.Width, button.Height);
        window.Click(physical.Left + 50, physical.Top + 10);
        DoEvents();
        Assert.Equal(0, clicks);

        window.Click(physical.Left - 100 + 50 + 30, physical.Top + 10);
        DoEvents();
        Assert.Equal(1, clicks);
        form.Dispose();
    }

    [Fact]
    public void LtrContainer_PhysicalAnimationsAreNotMirrored()
    {
        (Form form, Panel panel, _) = CreateForm(mirrored: false);
        panel.RightToLeft = RightToLeft.Yes;     // right-to-left text, not mirrored layout
        panel.Animate(Hold("t", new Keyframe(0) { Translate = new PointF(20, 0), Rotate = 5 }));
        _clock.Advance(TimeSpan.FromMilliseconds(16));
        Assert.Equal(20, panel.NTVisual!.Translate.X);
        Assert.Equal(5, panel.NTVisual.Rotate);
        form.Dispose();
    }

    [Theory]
    [InlineData(false, false, -1)]
    [InlineData(true, false, 1)]   // right-to-left text: the start side is the right
    [InlineData(true, true, 1)]    // mirrored layout: still from the right on the screen
    public void FlowRelative_SlideInStartEntersFromTheStartSide(bool rightToLeft, bool mirrored, int sign)
    {
        (Form form, Panel panel, _) = CreateForm(mirrored);
        panel.RightToLeft = rightToLeft ? RightToLeft.Yes : RightToLeft.No;
        panel.Animate(Animations.SlideInStart);
        Assert.Equal(sign * panel.Width, panel.NTVisual!.Translate.X, 3);
        panel.StopAnimations();

        panel.Animate(Animations.SlideInEnd);
        Assert.Equal(-sign * panel.Width, panel.NTVisual!.Translate.X, 3);
        panel.StopAnimations();

        panel.Animate("wipe-end");
        RectangleF clip = panel.NTVisual!.Clip;
        Assert.Equal(sign < 0 ? 0 : 1, clip.X, 3);   // grows from the start edge
        form.Dispose();
    }

    [Fact]
    public void FlowRelative_PresetsByName()
    {
        foreach (string name in new[] { "slide-in-start", "slide-in-end", "slide-in-start-subtle", "slide-out-end-subtle", "wipe-start" })
        {
            Anim animation = Anim.Parse(name);
            Assert.True(animation.FlowRelative, name);
        }

        Assert.False(Anim.Parse("slide-in-left").FlowRelative);
        Assert.Equal(Animations.SlideInLeft.Keyframes[0].TranslateRelative, Animations.SlideInStart.Keyframes[0].TranslateRelative);
    }
}
