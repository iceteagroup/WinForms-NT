// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Windows.Forms.Animation;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>The <see cref="Animator"/> extender (show, hide, hover, click) and the theme animations of the built-in windows.</summary>
public class AnimatorTests : HeadlessTest, IDisposable
{
    private readonly HeadlessFrameClock _clock = new();

    public AnimatorTests()
    {
        Platform.PrefersReducedMotion = false;
        Platform.AnimationClock = _clock;
    }

    void IDisposable.Dispose()
    {
        Platform.AnimationClock = null;
        Platform.PrefersReducedMotion = true;
        AnimationSettings.ReduceMotion = null;
        AnimationSettings.ThemeAnimationsEnabled = true;
        Application.ResetTheme();
        Dispose();
    }

    private static Form CreateForm()
    {
        Form form = new()
        {
            StartPosition = FormStartPosition.Manual,
            FormBorderStyle = FormBorderStyle.None,
            Bounds = new Rectangle(0, 0, 400, 300),
            BackColor = Color.White,
        };
        return form;
    }

    [Fact]
    public void ExtenderProperties_AreDesignerFriendly()
    {
        using Animator animator = new();
        using Button button = new();
        Assert.True(animator.CanExtend(button));
        Assert.False(animator.CanExtend(new object()));
        Assert.Equal(string.Empty, animator.GetShowAnimation(button));
        animator.SetShowAnimation(button, " fade-in 200ms ");
        animator.SetClickAnimation(button, "shake");
        Assert.Equal("fade-in 200ms", animator.GetShowAnimation(button));
        Assert.Equal("shake", animator.GetClickAnimation(button));
        animator.SetShowAnimation(button, null);
        Assert.Equal(string.Empty, animator.GetShowAnimation(button));

        ProvidePropertyAttribute[] provided = [.. TypeDescriptor.GetAttributes(typeof(Animator)).OfType<ProvidePropertyAttribute>()];
        Assert.Equal(["ClickAnimation", "HideAnimation", "HoverAnimation", "ShowAnimation"], provided.Select(p => p.PropertyName).Order());
    }

    [Fact]
    public void ShowAnimation_PlaysWhenTheControlBecomesVisible()
    {
        using Form form = CreateForm();
        Panel panel = new() { Bounds = new Rectangle(20, 20, 100, 100), BackColor = Color.Navy, Visible = false };
        form.Controls.Add(panel);
        using Animator animator = new();
        animator.SetShowAnimation(panel, "fade-in 100ms linear");
        form.Show();
        DoEvents();
        Assert.Null(panel.NTVisual);

        panel.Visible = true;
        Assert.Equal(0, panel.NTVisual!.Opacity);
        _clock.Advance(TimeSpan.FromMilliseconds(50));
        Assert.InRange(panel.NTVisual!.Opacity, 0.45f, 0.55f);
        _clock.Advance(TimeSpan.FromMilliseconds(60));
        Assert.Null(panel.NTVisual);
    }

    [Fact]
    public void HideAnimation_DelaysTheHide()
    {
        using Form form = CreateForm();
        Panel panel = new() { Bounds = new Rectangle(20, 20, 100, 100), BackColor = Color.Navy };
        form.Controls.Add(panel);
        using Animator animator = new();
        animator.SetHideAnimation(panel, "fade-out 100ms linear");
        form.Show();
        DoEvents();
        int visibleChanged = 0;
        panel.VisibleChanged += (_, _) => visibleChanged++;

        panel.Visible = false;
        Assert.True(panel.Visible);
        _clock.Advance(TimeSpan.FromMilliseconds(50));
        Assert.True(panel.Visible);
        Assert.InRange(panel.NTVisual!.Opacity, 0.45f, 0.55f);
        panel.Visible = false;
        _clock.Advance(TimeSpan.FromMilliseconds(60));
        Assert.False(panel.Visible);
        Assert.Equal(1, visibleChanged);
        Assert.Null(panel.NTVisual);

        // Shown again, it is opaque (the held fade-out is gone).
        panel.Visible = true;
        Assert.Null(panel.NTVisual);

        // Reduced motion: hidden at once.
        Platform.PrefersReducedMotion = true;
        panel.Visible = false;
        Assert.False(panel.Visible);
    }

    [Fact]
    public void HideAnimation_DelaysFormClose()
    {
        Form form = CreateForm();
        using Animator animator = new();
        animator.SetHideAnimation(form, "fade-out 100ms");
        form.Show();
        DoEvents();
        int closing = 0, closed = 0;
        form.FormClosing += (_, _) => closing++;
        form.FormClosed += (_, _) => closed++;
        HeadlessWindow window = WindowOf(form);

        form.Close();
        Assert.Equal(1, closing);
        Assert.Equal(0, closed);
        Assert.False(form.IsDisposed);
        _clock.Advance(TimeSpan.FromMilliseconds(50));
        Assert.InRange(window.Opacity, 0.05, 0.95);
        form.Close();
        Assert.Equal(1, closing);
        _clock.Advance(TimeSpan.FromMilliseconds(60));
        Assert.Equal(1, closed);
        Assert.True(form.IsDisposed);
    }

    [Fact]
    public void ShowAnimation_OfAForm_StartsBeforeTheWindowShows()
    {
        using Form form = CreateForm();
        using Animator animator = new();
        animator.SetShowAnimation(form, "slide-in-up-subtle 100ms linear");
        form.Show();
        HeadlessWindow window = WindowOf(form);
        Assert.Contains(0d, window.OpacityHistory);
        Assert.Equal(new Rectangle(0, 24, 400, 300), window.BoundsHistory[0]);
        _clock.Advance(TimeSpan.FromMilliseconds(110));
        Assert.Equal(1, window.Opacity);
        Assert.Equal(new Rectangle(0, 0, 400, 300), window.Bounds);
    }

    [Fact]
    public void HoverAndClickAnimations()
    {
        using Form form = CreateForm();
        Button button = new() { Text = "B", Bounds = new Rectangle(20, 20, 100, 30) };
        form.Controls.Add(button);
        using Animator animator = new();
        animator.SetHoverAnimation(button, "pulse");
        animator.SetClickAnimation(button, "shake 200ms");
        form.Show();
        DoEvents();
        HeadlessWindow window = WindowOf(form);

        window.MouseMove(30, 30);
        DoEvents();
        AnimationHandle hover = Assert.Single(button.GetAnimations());
        Assert.Equal("pulse", hover.Animation!.Name);

        window.Click(30, 30);
        DoEvents();
        Assert.Contains(button.GetAnimations(), h => h.Animation!.Name == "shake");

        window.MouseMove(300, 200);
        DoEvents();
        Assert.Equal(AnimationState.Canceled, hover.State);
        _clock.Advance(TimeSpan.FromMilliseconds(250));
        Assert.Empty(button.GetAnimations());

        animator.Enabled = false;
        window.Click(30, 30);
        DoEvents();
        Assert.Empty(button.GetAnimations());
    }

    [Theory]
    [InlineData("windows11", "zoom-in", "slide-in-down-subtle", "slide-in-down-subtle", "fade-in")]
    [InlineData("macos", "zoom-in", "fade-in", "fade-in", "fade-in")]
    [InlineData("gnome", "zoom-in", "fade-in", "fade-in", "fade-in")]
    [InlineData("android", "slide-in-up-subtle", "fade-in", "slide-in-down-subtle", "fade-in")]
    [InlineData("ios", "slide-in-up", "zoom-in", "fade-in", "fade-in")]
    [InlineData("classic", null, null, null, null)]
    [InlineData("react", null, null, null, null)]
    [InlineData("bootstrap", null, null, null, null)]
    public void Themes_DefineTheWindowAnimations(string theme, string? form, string? menu, string? dropdown, string? tooltip)
    {
        Application.SetTheme(theme);
        Assert.Equal(form, NTThemeAnimations.GetAnimation(NTThemeAnimations.FormShow)?[0].Name);
        Assert.Equal(menu, NTThemeAnimations.GetAnimation(NTThemeAnimations.MenuOpen)?[0].Name);
        Assert.Equal(dropdown, NTThemeAnimations.GetAnimation(NTThemeAnimations.DropdownOpen)?[0].Name);
        Assert.Equal(tooltip, NTThemeAnimations.GetAnimation(NTThemeAnimations.ToolTipShow)?[0].Name);
        if (theme == "windows11")
        {
            Assert.Equal(TimeSpan.FromMilliseconds(167), NTThemeAnimations.GetAnimation(NTThemeAnimations.FormShow)![0].Duration);
        }
    }

    [Fact]
    public void ThemeMenuAnimation_PlaysWhenAMenuOpens()
    {
        Application.SetTheme("windows11");
        using Form form = CreateForm();
        form.Show();
        DoEvents();
        using ContextMenuStrip menu = new();
        menu.Items.Add("One");
        menu.Items.Add("Two");
        menu.Show(form, new Point(50, 50));
        HeadlessWindow window = WindowOf(menu);
        Assert.Equal(0, window.OpacityHistory.Min());
        Assert.Contains(window.BoundsHistory, b => b.Y == menu.Top - 24);
        Assert.Equal("slide-in-down-subtle", Assert.Single(menu.GetAnimations()).Animation!.Name);
        _clock.Advance(TimeSpan.FromMilliseconds(200));
        Assert.Empty(menu.GetAnimations());
        Assert.Equal(1, window.Opacity);
        Assert.Equal(menu.Bounds, window.Bounds);

        // Closed while it opens: the window comes back to its own opacity and place for the next show.
        menu.Close();
        menu.Show(form, new Point(50, 50));
        _clock.Advance(TimeSpan.FromMilliseconds(30));
        menu.Close();
        Assert.Empty(menu.GetAnimations());
        Assert.Equal(1, window.Opacity);
    }

    [Fact]
    public void ThemeFormAnimation_ZoomsTheFormIn()
    {
        Application.SetTheme("windows11");
        using Form form = new() { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(0, 0, 300, 200) };
        form.Show();
        Assert.NotNull(form.NTOwnWindow!.PresentationTransform);
        Assert.Equal(0, WindowOf(form).Opacity);
        _clock.Advance(TimeSpan.FromMilliseconds(200));
        Assert.Null(form.NTOwnWindow!.PresentationTransform);
        Assert.Equal(1, WindowOf(form).Opacity);

        // Off: no animation.
        AnimationSettings.ThemeAnimationsEnabled = false;
        using Form other = new() { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(0, 0, 300, 200) };
        other.Show();
        Assert.Empty(other.GetAnimations());
    }

    [Fact]
    public void ThemeAnimations_NotWithReducedMotion()
    {
        Application.SetTheme("windows11");
        Platform.PrefersReducedMotion = true;
        using Form form = new() { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(0, 0, 300, 200) };
        form.Show();
        Assert.Empty(form.GetAnimations());
        Assert.Null(form.NTOwnWindow!.PresentationTransform);
    }

    [Fact]
    public void ThemeJson_AnimationsSection()
    {
        string path = Path.Combine(Path.GetTempPath(), $"anim-theme-{Environment.ProcessId}.json");
        File.WriteAllText(path, """
            { "name": "anim-test", "base": "classic", "animations": { "Menu.Open": "pop-in 120ms", "ToolTip.Show": "bogus" } }
            """);
        try
        {
            Application.SetTheme(path);
            Assert.Equal(TimeSpan.FromMilliseconds(120), NTThemeAnimations.GetAnimation(NTThemeAnimations.MenuOpen)![0].Duration);
            Assert.Null(NTThemeAnimations.GetAnimation(NTThemeAnimations.ToolTipShow));
            Assert.Null(NTThemeAnimations.GetAnimation(NTThemeAnimations.FormShow));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
