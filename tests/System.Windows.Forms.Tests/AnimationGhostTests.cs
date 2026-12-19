// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;
using System.Windows.Forms.Animation;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>The close animations of the theme, played by a ghost window while the real window closes synchronously.</summary>
public class AnimationGhostTests : HeadlessTest, IDisposable
{
    private readonly HeadlessFrameClock _clock = new();

    public AnimationGhostTests()
    {
        Platform.PrefersReducedMotion = false;
        Platform.AnimationClock = _clock;
        AnimationSettings.ThemeAnimationsEnabled = true;
        Application.SetTheme("windows11");
    }

    void IDisposable.Dispose()
    {
        Platform.AnimationClock = null;
        Platform.PrefersReducedMotion = true;
        AnimationSettings.ReduceMotion = null;
        Dispose();
    }

    private Form ShowForm()
    {
        Form form = new()
        {
            StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(120, 80, 320, 200),
            Text = "Ghost",
        };
        form.Controls.Add(new Button { Text = "OK", Bounds = new Rectangle(20, 20, 100, 30) });
        form.Controls.Add(new Panel { Bounds = new Rectangle(140, 20, 120, 80), BackColor = Color.OrangeRed });
        form.Show();
        _clock.Advance(TimeSpan.FromMilliseconds(400));    // the open animation ends
        DoEvents();
        return form;
    }

    private static HeadlessWindow GhostWindow(NTGhostWindow ghost) => (HeadlessWindow)ghost.NTOwnWindow!.Window;

    [Fact]
    public void FormClose_IsSynchronous_AndAGhostPlaysTheThemeAnimation()
    {
        Form form = ShowForm();
        HeadlessWindow real = WindowOf(form);
        using Bitmap last = (Bitmap)real.Surface!.Clone();
        bool closed = false;
        form.FormClosed += (_, _) => closed = true;

        form.Close();

        // The real window closed at once: FormClosed raised, disposed, its platform window gone.
        Assert.True(closed);
        Assert.True(form.IsDisposed);
        Assert.DoesNotContain(real, Platform.Windows);

        NTGhostWindow ghost = Assert.Single(NTGhostWindow.Active);
        HeadlessWindow window = GhostWindow(ghost);
        Assert.Equal(PlatformWindowKind.Tooltip, window.Options.Kind);
        Assert.Null(window.Options.Owner);
        Assert.False(window.Options.ShowInTaskbar);
        Assert.True(window.Options.Transparent);
        Assert.True(window.Visible);

        // Presented before Close returned (before the real window hid): painted only at the next tick, one frame showed
        // neither window and the form seemed to close twice.
        Assert.True(window.PresentCount > 0);
        Assert.Equal(last.GetPixel(160, 100).ToArgb(), window.Surface!.GetPixel(160, 100).ToArgb());
        Assert.Equal(new Rectangle(120, 80, 320, 200), window.Bounds);
        Assert.Equal("zoom-out", Assert.Single(ghost.GetAnimations()).Animation!.Name);

        // Its first frame is the last frame of the form, pixel for pixel (zoom-out starts at scale 1, opacity 1).
        Assert.Equal(0, MaxDifference(last, ghost.Frame));
        _clock.Advance(TimeSpan.FromMilliseconds(75));
        Assert.True(window.Opacity < 1 && window.Opacity > 0, $"{window.Opacity}");
        Assert.NotNull(ghost.NTOwnWindow!.PresentationTransform);
        window.Surface!.Save(Path.Combine(AppContext.BaseDirectory, "screenshots", "animation-ghost-close.png"), ImageFormat.Png);

        // Mid-way, the presented frame is the last frame scaled down around the center on a transparent background.
        Assert.Equal(0, window.Surface!.GetPixel(1, 1).A);
        Color center = window.Surface.GetPixel(160, 100);
        Assert.Equal(last.GetPixel(160, 100).ToArgb(), center.ToArgb());

        _clock.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Empty(NTGhostWindow.Active);
        Assert.True(ghost.IsDisposed);
        Assert.DoesNotContain(window, Platform.Windows);
    }

    [Fact]
    public void FormHide_AlsoLeavesAGhost()
    {
        Form form = ShowForm();
        form.Hide();
        Assert.False(WindowOf(form).Visible);
        Assert.Single(NTGhostWindow.Active);
        _clock.Advance(TimeSpan.FromMilliseconds(300));
        Assert.Empty(NTGhostWindow.Active);
        form.Dispose();
        Assert.Empty(NTGhostWindow.Active);    // hidden already: no second ghost
    }

    [Fact]
    public void MenuClose_FadesOutOnAGhost()
    {
        Form form = ShowForm();
        using ContextMenuStrip menu = new();
        menu.Items.Add("One");
        menu.Items.Add("Two");
        menu.Show(form, new Point(30, 60));
        _clock.Advance(TimeSpan.FromMilliseconds(300));
        Rectangle bounds = menu.Bounds;
        menu.Close();
        Assert.False(menu.Visible);
        NTGhostWindow ghost = Assert.Single(NTGhostWindow.Active);
        Assert.Equal("fade-out", Assert.Single(ghost.GetAnimations()).Animation!.Name);
        Assert.Equal(bounds, GhostWindow(ghost).Bounds);
        _clock.Advance(TimeSpan.FromMilliseconds(50));
        Assert.InRange(GhostWindow(ghost).Opacity, 0.4, 0.6);
        _clock.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Empty(NTGhostWindow.Active);
        form.Dispose();
    }

    [Fact]
    public void NoGhost_WithReducedMotion_ThemeAnimationsOff_ClassicTheme_OrAnAnimatorHideAnimation()
    {
        Form form = ShowForm();
        AnimationSettings.ReduceMotion = true;
        form.Close();
        Assert.Empty(NTGhostWindow.Active);
        AnimationSettings.ReduceMotion = null;

        form = ShowForm();
        AnimationSettings.ThemeAnimationsEnabled = false;
        form.Close();
        Assert.Empty(NTGhostWindow.Active);
        AnimationSettings.ThemeAnimationsEnabled = true;

        Application.SetTheme("classic");
        form = ShowForm();
        form.Close();
        Assert.Empty(NTGhostWindow.Active);
        Application.SetTheme("windows11");

        // An Animator HideAnimation wins: the form waits for it, no ghost.
        form = ShowForm();
        using Animator animator = new();
        animator.SetHideAnimation(form, "fade-out 100ms");
        form.Close();
        Assert.False(form.IsDisposed);
        Assert.Empty(NTGhostWindow.Active);
        _clock.Advance(TimeSpan.FromMilliseconds(150));
        Assert.True(form.IsDisposed);
        Assert.Empty(NTGhostWindow.Active);
    }

    /// <summary>
    ///  The system's own animations of the window (Win32: the DWM transitions of captioned windows) are off while
    ///  WinForms-NT animates it: during its show animation (on again when it ends, so that minimize and restore keep
    ///  theirs) and when a ghost replaces it on close, for a modal dialog too. Closing, both played at once: the ghost
    ///  shrank while DWM faded the real window out behind it, and the window seemed to come back before going away.
    ///  Without an animation of WinForms-NT, the system animates the window as usual.
    /// </summary>
    [Fact]
    public void SystemTransitions_AreOff_WhileWinFormsNTAnimatesTheWindow()
    {
        Form form = new() { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(120, 80, 320, 200), Text = "Form" };
        form.Show();
        HeadlessWindow window = WindowOf(form);
        Assert.Equal([false], window.SystemTransitionsHistory);
        _clock.Advance(TimeSpan.FromMilliseconds(400));
        DoEvents();
        Assert.Equal([false, true], window.SystemTransitionsHistory);
        form.Close();
        Assert.Single(NTGhostWindow.Active);
        Assert.Equal([false, true, false], window.SystemTransitionsHistory);
        _clock.Advance(TimeSpan.FromMilliseconds(200));
        Assert.Empty(NTGhostWindow.Active);

        // A modal dialog.
        using Form dialog = new() { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(160, 120, 300, 180), Text = "Dialog" };
        HeadlessWindow? dialogWindow = null;
        dialog.Shown += (_, _) =>
        {
            dialogWindow = WindowOf(dialog);
            _clock.Advance(TimeSpan.FromMilliseconds(400));
            dialog.DialogResult = DialogResult.OK;
        };
        Assert.Equal(DialogResult.OK, dialog.ShowDialog());
        Assert.NotNull(dialogWindow);
        Assert.Equal([false, true, false], dialogWindow.SystemTransitionsHistory);
        Assert.Single(NTGhostWindow.Active);
        _clock.Advance(TimeSpan.FromMilliseconds(200));

        // Without the theme animations the system animates the window: on at the show, untouched at the close.
        AnimationSettings.ThemeAnimationsEnabled = false;
        Form plain = new() { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(120, 80, 320, 200), Text = "Plain" };
        plain.Show();
        HeadlessWindow plainWindow = WindowOf(plain);
        plain.Close();
        Assert.Empty(NTGhostWindow.Active);
        Assert.Equal([true], plainWindow.SystemTransitionsHistory);
        AnimationSettings.ThemeAnimationsEnabled = true;
    }

    [Fact]
    public void Ghost_TakesNoInputAndNoActivation()
    {
        Form below = ShowForm();
        int clicks = 0;
        below.Controls[0].Click += (_, _) => clicks++;
        Form top = new() { StartPosition = FormStartPosition.Manual, Bounds = below.Bounds };
        top.Show();
        _clock.Advance(TimeSpan.FromMilliseconds(400));
        top.Close();
        NTGhostWindow ghost = Assert.Single(NTGhostWindow.Active);
        Assert.False(ghost.NTCanActivate);
        Assert.NotSame(ghost, NTWindowManager.ActiveWindow?.Root);
        Assert.DoesNotContain(ghost, Application.OpenForms.Cast<Control>());
        _clock.Advance(TimeSpan.FromMilliseconds(300));
        below.Dispose();
    }

    [Fact]
    public void Themes_DefineTheCloseAnimations()
    {
        foreach ((string theme, string? form) in new[] { ("windows11", "zoom-out"), ("macos", "zoom-out"), ("gnome", "zoom-out"), ("android", "slide-out-down-subtle"), ("ios", "slide-out-down"), ("classic", null) })
        {
            Application.SetTheme(theme);
            Assert.Equal(form, NTThemeAnimations.GetAnimation(NTThemeAnimations.FormClose)?[0].Name);
            foreach (string name in new[] { NTThemeAnimations.MenuClose, NTThemeAnimations.DropdownClose, NTThemeAnimations.ToolTipHide })
            {
                if (form is null)
                {
                    Assert.Null(NTThemeAnimations.GetAnimation(name));
                }
                else
                {
                    Assert.NotNull(NTThemeAnimations.GetAnimation(name));
                }
            }
        }
    }

    private static int MaxDifference(Bitmap a, Bitmap b)
    {
        Assert.Equal(a.Size, b.Size);
        int max = 0;
        for (int y = 0; y < a.Height; y++)
        {
            for (int x = 0; x < a.Width; x++)
            {
                Color p = a.GetPixel(x, y), q = b.GetPixel(x, y);
                max = Math.Max(max, Math.Max(Math.Max(Math.Abs(p.R - q.R), Math.Abs(p.G - q.G)), Math.Max(Math.Abs(p.B - q.B), Math.Abs(p.A - q.A))));
            }
        }

        return max;
    }
}
