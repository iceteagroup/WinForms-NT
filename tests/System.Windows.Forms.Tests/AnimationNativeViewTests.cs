// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Animation;
using System.Windows.Forms.Platform.Headless;
using Anim = System.Windows.Forms.Animation.Animation;

namespace System.Windows.Forms.Tests;

/// <summary>Native child views (web views) while an ancestor animates: hidden, their picture painted in the layer.</summary>
public class AnimationNativeViewTests : HeadlessTest, IDisposable
{
    private readonly HeadlessFrameClock _clock = new();

    public AnimationNativeViewTests()
    {
        Platform.PrefersReducedMotion = false;
        Platform.AnimationClock = _clock;
        AnimationSettings.ThemeAnimationsEnabled = false;
        Platform.ResetWebViews();
    }

    void IDisposable.Dispose()
    {
        Platform.AnimationClock = null;
        Platform.PrefersReducedMotion = true;
        AnimationSettings.ReduceMotion = null;
        AnimationSettings.ThemeAnimationsEnabled = true;
        Platform.ResetWebViews();
        Dispose();
    }

    private static Anim Hold(string name, Keyframe values, int milliseconds = 200)
        => new(name, values with { Offset = 0 }, values with { Offset = 1 }) { Duration = TimeSpan.FromMilliseconds(milliseconds), Easing = Easing.Linear };

    private (Form Form, Panel Panel, WebBrowser Browser, HeadlessWebView View) CreateForm(FormBorderStyle border = FormBorderStyle.None)
    {
        Form form = new()
        {
            StartPosition = FormStartPosition.Manual,
            FormBorderStyle = border,
            Bounds = new Rectangle(0, 0, 400, 300),
            BackColor = Color.White,
        };
        Panel panel = new() { Bounds = new Rectangle(40, 40, 200, 150), BackColor = Color.Navy };
        WebBrowser browser = new() { Bounds = new Rectangle(10, 10, 120, 80) };
        panel.Controls.Add(browser);
        form.Controls.Add(panel);
        form.Show();
        DoEvents();
        HeadlessWebView view = Assert.IsType<HeadlessWebView>(browser.NTWebView);
        view.CaptureColor = Color.Lime;
        return (form, panel, browser, view);
    }

    [Fact]
    public void AncestorAnimation_HidesTheViewAndPaintsItsPicture()
    {
        (Form form, Panel panel, WebBrowser browser, HeadlessWebView view) = CreateForm();
        Assert.True(view.Visible);
        int captures = view.CaptureCount;

        panel.Animate(Hold("t", new Keyframe(0) { Translate = new PointF(30, 20) }));
        Assert.False(view.Visible);
        Assert.Equal(captures + 1, view.CaptureCount);

        _clock.Advance(TimeSpan.FromMilliseconds(16));
        DoEvents();
        Bitmap frame = WindowOf(form).Surface!;
        Snapshot(form, "animation-native-view");

        // The picture of the view is in the layer, at the translated place of the browser.
        Point inside = new(panel.Left + browser.Left + 30 + 60, panel.Top + browser.Top + 20 + 40);
        Assert.Equal(Color.Lime.ToArgb(), frame.GetPixel(inside.X, inside.Y).ToArgb());

        // At the end the view is live again (and shown where the control is).
        _clock.Advance(TimeSpan.FromMilliseconds(250));
        DoEvents();
        Assert.Null(panel.NTVisual);
        Assert.True(view.Visible);
        Assert.Equal(new Rectangle(panel.Left + browser.Left, panel.Top + browser.Top, browser.Width, browser.Height), view.Bounds);
        form.Dispose();
    }

    [Fact]
    public void OpacityOfAnAncestor_AlsoUsesThePicture()
    {
        (Form form, Panel panel, _, HeadlessWebView view) = CreateForm();
        AnimationHandle handle = panel.Animate(Hold("o", new Keyframe(0) { Opacity = 0.5 }));
        Assert.False(view.Visible);
        handle.Cancel();
        DoEvents();
        Assert.True(view.Visible);
        form.Dispose();
    }

    [Fact]
    public void TopLevelOpacityOrTranslation_KeepsTheViewLive()
    {
        (Form form, _, _, HeadlessWebView view) = CreateForm();
        AnimationHandle handle = form.Animate(Hold("o", new Keyframe(0) { Opacity = 0.5, Translate = new PointF(0, 20) }));
        _clock.Advance(TimeSpan.FromMilliseconds(16));
        DoEvents();
        Assert.True(view.Visible);
        handle.Cancel();
        form.Dispose();
    }

    [Fact]
    public void TopLevelScale_HidesTheView()
    {
        (Form form, _, _, HeadlessWebView view) = CreateForm(FormBorderStyle.Sizable);
        Assert.True(form.NTOwnWindow!.IsTransparent);
        form.Animate(Hold("s", new Keyframe(0) { Scale = new SizeF(0.9f, 0.9f) }));
        _clock.Advance(TimeSpan.FromMilliseconds(16));
        DoEvents();
        Assert.NotNull(form.NTOwnWindow.PresentationTransform);
        Assert.False(view.Visible);
        _clock.Advance(TimeSpan.FromMilliseconds(250));
        DoEvents();
        Assert.True(view.Visible);
        form.Dispose();
    }
}
