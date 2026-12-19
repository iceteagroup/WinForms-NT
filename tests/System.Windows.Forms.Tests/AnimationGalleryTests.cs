// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;
using System.Windows.Forms.Animation;
using System.Windows.Forms.Platform.Headless;
using GalleryMobile;
using Anim = System.Windows.Forms.Animation.Animation;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The animations page of the galleries (samples/Gallery.Android/AnimationsPage.cs) and the frame strips of the presets
///  (docs/images/animations: written under screenshots/animations).
/// </summary>
public class AnimationGalleryTests : HeadlessTest, IDisposable
{
    private readonly HeadlessFrameClock _clock = new();

    public AnimationGalleryTests()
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

    [Fact]
    public void Page_PlaysPresetsAndCollapsesTheSidebar()
    {
        using AnimationsPage page = new(mobile: false) { StartPosition = FormStartPosition.Manual, Location = Point.Empty };
        page.Show();
        DoEvents();
        FlowLayoutPanel flow = page.Controls.OfType<FlowLayoutPanel>().Single();
        Panel sidebar = page.Controls.OfType<Panel>().Single(p => p.Dock == DockStyle.Left);
        Panel[] tiles = [.. flow.Controls.OfType<Panel>()];
        Assert.Equal(Animations.All.Count, tiles.Length);

        // Play a few presets half-way and take the picture of the page.
        foreach (string name in (string[])["zoom-in", "spin", "slide-in-left", "fade-in", "wipe-right", "flash"])
        {
            Panel tile = tiles.Single(t => ((Anim)t.Tag!).Name == name);
            tile.Animate((Anim)tile.Tag!);
            Assert.NotEmpty(tile.GetAnimations());
        }

        _clock.Advance(TimeSpan.FromMilliseconds(120));
        Snapshot(page, "animations-page");

        // The sidebar: AnimateTo goes through the layout.
        Button toggle = flow.Controls.OfType<Button>().Single(b => b.Text == "Collapse sidebar");
        int width = sidebar.Width;
        toggle.PerformClick();
        _clock.Advance(TimeSpan.FromMilliseconds(125));
        Assert.InRange(sidebar.Width, 1, width - 1);
        Assert.Equal(sidebar.Width, flow.Left);
        _clock.Advance(TimeSpan.FromMilliseconds(200));
        Assert.Equal(0, sidebar.Width);
        Assert.Equal("Expand sidebar", toggle.Text);
        toggle.PerformClick();
        _clock.Advance(TimeSpan.FromMilliseconds(300));
        Assert.Equal(width, sidebar.Width);

        // The custom keyframes animation is registered by name.
        Assert.Equal(TimeSpan.FromSeconds(1), AnimationsPage.Wobble.Duration);
        Assert.NotNull(Anim.Find("wobble"));
        foreach (Panel tile in tiles)
        {
            tile.StopAnimations();
        }
    }

    [Fact]
    public void Page_AnimatedFormClosesAfterItsHideAnimation()
    {
        using AnimationsPage page = new(mobile: false);
        page.Show();
        DoEvents();
        Button open = page.Controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<Button>().Single(b => b.Text.StartsWith("Open a form", StringComparison.Ordinal));
        open.PerformClick();
        Form form = Application.OpenForms.Cast<Form>().Single(f => f.Text == "Animated form");
        Assert.Equal("zoom-in", Assert.Single(form.GetAnimations()).Animation!.Name);
        _clock.Advance(TimeSpan.FromMilliseconds(300));
        Assert.Empty(form.GetAnimations());
        form.Close();
        Assert.False(form.IsDisposed);
        _clock.Advance(TimeSpan.FromMilliseconds(250));
        Assert.True(form.IsDisposed);
    }

    /// <summary>The frame strips of docs/images/animations: each preset at 0, 25, 50, 75 and 100 % of its first iteration.</summary>
    [Fact]
    public void FrameStrips_OfThePresets()
    {
        (string File, string[] Names)[] groups =
        [
            ("entrances", ["fade-in", "zoom-in", "pop-in", "slide-in-left", "slide-in-up-subtle", "wipe-right", "reveal"]),
            ("exits", ["fade-out", "zoom-out", "slide-out-right", "slide-out-down-subtle", "collapse"]),
            ("attention", ["bounce", "shake", "pulse", "spin", "flash", "highlight"]),
        ];
        string directory = Path.Combine(AppContext.BaseDirectory, "screenshots", "animations");
        Directory.CreateDirectory(directory);
        const int CellWidth = 150, CellHeight = 96, LabelWidth = 150;
        double[] stops = [0, 0.25, 0.5, 0.75, 1];

        foreach ((string file, string[] names) in groups)
        {
            using Bitmap strip = new(LabelWidth + (CellWidth * stops.Length), (CellHeight * names.Length) + 24, PixelFormat.Format32bppArgb);
            using Graphics sg = Graphics.FromImage(strip);
            sg.Clear(Color.White);
            using Font font = new("Segoe UI", 9f);
            for (int s = 0; s < stops.Length; s++)
            {
                sg.DrawString($"{stops[s] * 100:0} %", font, Brushes.DimGray, LabelWidth + (s * CellWidth) + 58, 4);
            }

            for (int row = 0; row < names.Length; row++)
            {
                Anim preset = Anim.Parse(names[row]);
                double duration = preset.Duration.TotalMilliseconds;
                sg.DrawString($"{preset.Name}\n{duration:0} ms", font, Brushes.Black, 6, 24 + (row * CellHeight) + 30);
                for (int s = 0; s < stops.Length; s++)
                {
                    using Bitmap frame = RenderFrame(preset with { FillMode = AnimationFillMode.Both, IterationCount = 1 }, stops[s] * duration);
                    sg.DrawImage(frame, LabelWidth + (s * CellWidth), 24 + (row * CellHeight));
                }
            }

            strip.Save(Path.Combine(directory, file + ".png"), ImageFormat.Png);
        }
    }

    /// <summary>A tile on a small form, animated, at <paramref name="time"/> milliseconds.</summary>
    private Bitmap RenderFrame(Anim animation, double time)
    {
        using Form form = new()
        {
            StartPosition = FormStartPosition.Manual,
            FormBorderStyle = FormBorderStyle.None,
            Bounds = new Rectangle(0, 0, 150, 96),
            BackColor = Color.FromArgb(255, 246, 247, 250),
        };
        Panel holder = new() { Bounds = new Rectangle(0, 0, 150, 96) };
        Panel tile = new() { Bounds = new Rectangle(35, 23, 80, 50), BackColor = Color.FromArgb(255, 0, 103, 192) };
        tile.Controls.Add(new Label { Text = "Aa", ForeColor = Color.White, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter });
        holder.Controls.Add(tile);
        form.Controls.Add(holder);
        form.Show();
        DoEvents();
        tile.Animate(animation);
        _clock.Advance(TimeSpan.FromMilliseconds(time));
        DoEvents();
        Bitmap frame = (Bitmap)WindowOf(form).Surface!.Clone();
        tile.StopAnimations();
        return frame;
    }
}
