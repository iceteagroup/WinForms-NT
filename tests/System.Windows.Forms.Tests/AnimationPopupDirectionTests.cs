// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Animation;
using System.Windows.Forms.Platform.Headless;
using Anim = System.Windows.Forms.Animation.Animation;

namespace System.Windows.Forms.Tests;

/// <summary>The theme animations of menus and drop-downs mirrored when they open upwards or leftwards.</summary>
public class AnimationPopupDirectionTests : HeadlessTest, IDisposable
{
    private readonly HeadlessFrameClock _clock = new();

    public AnimationPopupDirectionTests()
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

    [Theory]
    [InlineData(100, 100, 50, 40, 100, 100, 0, 0, 0)]     // at the point, below right
    [InlineData(100, 60, 50, 40, 100, 100, 0, 0, 1)]          // ends at the point: above
    [InlineData(50, 100, 50, 40, 100, 100, 0, 0, 2)]        // ends at the point: left
    [InlineData(50, 60, 50, 40, 100, 100, 0, 0, 3)]
    [InlineData(100, 80, 50, 40, 100, 100, 0, 0, 0)]     // shifted up over the point: not above
    [InlineData(10, 120, 80, 200, 10, 100, 80, 20, 0)]   // a combo box list below the box
    [InlineData(10, -100, 80, 200, 10, 100, 80, 20, 1)]       // above the box
    [InlineData(-90, 100, 100, 200, 0, 100, 120, 20, 2)]    // a submenu left of its item
    public void DirectionOf_ComparesWithTheAnchor(int x, int y, int w, int h, int ax, int ay, int aw, int ah, int expected)
        => Assert.Equal((NTThemeAnimations.OpenDirection)expected, NTThemeAnimations.DirectionOf(new Rectangle(x, y, w, h), new Rectangle(ax, ay, aw, ah)));

    [Fact]
    public void Mirror_ReflectsTheMirroredAxes()
    {
        Anim slide = Anim.Parse("slide-in-down-subtle");
        Anim up = NTThemeAnimations.Mirror(slide, horizontal: false, vertical: true);
        Assert.Equal(new PointF(0, Animations.SubtleDistance), up.Keyframes[0].Translate);
        Assert.Equal(slide.Keyframes[0].Opacity, up.Keyframes[0].Opacity);
        Assert.Equal(slide.Duration, up.Duration);

        Anim wipe = NTThemeAnimations.Mirror(Animations.WipeRight, horizontal: true, vertical: false);
        Assert.Equal(1, wipe.Keyframes[0].Clip!.Value.X, 3);    // grows from the right edge: wipe-left

        Anim spin = NTThemeAnimations.Mirror(Anim.Parse("spin") with { Keyframes = [new Keyframe(0) { Rotate = 10, Origin = new PointF(0.2f, 0.1f) }] }, horizontal: true, vertical: false);
        Assert.Equal(-10, spin.Keyframes[0].Rotate);
        Assert.Equal(new PointF(0.8f, 0.1f), spin.Keyframes[0].Origin);
    }

    private static Form CreateForm()
    {
        Form form = new() { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(100, 100, 400, 300) };
        AnimationSettings.ThemeAnimationsEnabled = false;
        form.Show();
        AnimationSettings.ThemeAnimationsEnabled = true;
        return form;
    }

    [Fact]
    public void ContextMenu_OpenedAboveThePoint_SlidesUp()
    {
        Form form = CreateForm();
        using ContextMenuStrip menu = new();
        menu.Items.Add("One");
        menu.Items.Add("Two");

        // Below the point: the theme's slide-in-down (from above).
        menu.Show(form, new Point(50, 50));
        Assert.NotNull(menu.NTVisual);
        Assert.True(menu.NTVisual!.Translate.Y < 0, $"{menu.NTVisual.Translate}");
        menu.Close();
        menu.StopAnimations();

        // Above the point: mirrored, from below.
        menu.Show(form, new Point(50, 250), ToolStripDropDownDirection.AboveRight);
        Assert.True(menu.Bounds.Bottom <= form.PointToScreen(new Point(50, 250)).Y);
        Assert.True(menu.NTVisual!.Translate.Y > 0, $"{menu.NTVisual.Translate}");
        menu.Close();
        form.Dispose();
    }

    [Fact]
    public void Submenu_OpenedLeftwards_IsMirroredHorizontally()
    {
        Form form = CreateForm();
        using ContextMenuStrip menu = new();
        ToolStripMenuItem parent = new("Parent");
        parent.DropDownItems.Add("Child");
        menu.Items.Add(parent);
        menu.Show(form, new Point(200, 50));
        parent.DropDownDirection = ToolStripDropDownDirection.Left;
        parent.ShowDropDown();
        ToolStripDropDown sub = parent.DropDown;
        Assert.Equal(NTThemeAnimations.OpenDirection.Left, NTThemeAnimations.DirectionOf(sub));
        Anim oriented = Assert.Single(NTThemeAnimations.Orient(sub, [Animations.SlideIn(SlideDirection.Right, subtle: true)]));
        Assert.Equal(new PointF(-Animations.SubtleDistance, 0), oriented.Keyframes[0].Translate);    // enters from the other side
        menu.Close();
        form.Dispose();
    }
}
