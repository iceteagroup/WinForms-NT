// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Win32;

namespace System.Windows.Forms.Win32.Tests;

public unsafe class PixelConversionTests
{
    [Fact]
    public void Premultiply_IsExactlyRounded_ForEveryValue()
    {
        for (uint a = 0; a < 256; a++)
        {
            for (uint c = 0; c < 256; c++)
            {
                uint expected = a == 0 ? 0 : (uint)Math.Round(c * a / 255.0, MidpointRounding.AwayFromZero);
                uint pixel = PixelConversion.Premultiply((a << 24) | (c << 16) | (c << 8) | c);
                Assert.Equal(a == 0 ? 0u : (a << 24) | (expected << 16) | (expected << 8) | expected, pixel);
            }
        }
    }

    [Fact]
    public void ConvertRow_Modes()
    {
        uint[] source = [0xFF102030, 0x80FF0000, 0x00FFFFFF, 0x00000000, 0x40FFFFFF];
        uint[] destination = new uint[source.Length];
        fixed (uint* s = source)
        fixed (uint* d = destination)
        {
            PixelConversion.ConvertRow(s, d, source.Length, PixelMode.Opaque);
            Assert.Equal([0xFF102030, 0xFFFF0000, 0xFFFFFFFF, 0xFF000000, 0xFFFFFFFF], destination);

            PixelConversion.ConvertRow(s, d, source.Length, PixelMode.Premultiplied);
            Assert.Equal([0xFF102030, 0x80800000, 0x00000000, 0x00000000, 0x40404040], destination);

            // The transparent pixels of a sizable layered form (its rounded corners) stay hit-testable (alpha 1, black: invisible).
            PixelConversion.ConvertRow(s, d, source.Length, PixelMode.PremultipliedHitTestable);
            Assert.Equal([0xFF102030, 0x80800000, 0x01000000, 0x01000000, 0x40404040], destination);
        }
    }

    [Theory]
    [InlineData(0xFF123456u)]
    [InlineData(0x80FF8040u)]
    [InlineData(0x00000000u)]
    [InlineData(0xC0102030u)]
    public void Unpremultiply_RoundTrips(uint argb)
    {
        uint back = PixelConversion.Unpremultiply(PixelConversion.Premultiply(argb));
        Assert.Equal(argb >> 24, back >> 24);
        for (int shift = 0; shift < 24; shift += 8)
        {
            Assert.InRange((int)((back >> shift) & 0xFF) - (int)((argb >> shift) & 0xFF), -2, 2);
        }
    }

    [Fact]
    public void ClipPresent_ClipsTheDirtyRectangleToSurfaceAndDib()
    {
        Assert.Equal(new Rectangle(10, 10, 20, 20), PixelConversion.ClipPresent(new Rectangle(10, 10, 20, 20), new Size(100, 100), new Size(100, 100), full: false));

        // The window is one pixel smaller than the surface (between a resize and the next paint).
        Assert.Equal(Rectangle.FromLTRB(90, 0, 99, 100), PixelConversion.ClipPresent(Rectangle.FromLTRB(90, 0, 100, 100), new Size(100, 100), new Size(99, 100), full: false));

        // A new DIB gets the whole surface whatever the dirty rectangle.
        Assert.Equal(new Rectangle(0, 0, 80, 60), PixelConversion.ClipPresent(new Rectangle(5, 5, 1, 1), new Size(80, 60), new Size(100, 100), full: true));
        Assert.Equal(Rectangle.Empty, PixelConversion.ClipPresent(new Rectangle(200, 200, 10, 10), new Size(100, 100), new Size(100, 100), full: false));
    }

    [Fact]
    public void ClipPresent_WindowOfTheVisibleFrame_LeavesTheMarginOut()
    {
        // A 400x300 surface whose window is its visible frame: 7 pixels of margin left, right and below.
        Size surface = new(400, 300);
        Size window = new(386, 293);
        Point origin = new(7, 0);

        // The whole visible frame for a new DIB (surface coordinates; minus the origin in the DIB).
        Assert.Equal(new Rectangle(7, 0, 386, 293), PixelConversion.ClipPresent(new Rectangle(0, 0, 1, 1), surface, window, full: true, origin));

        // A dirty rectangle across the left margin: only its part in the window.
        Assert.Equal(Rectangle.FromLTRB(7, 10, 20, 20), PixelConversion.ClipPresent(Rectangle.FromLTRB(0, 10, 20, 20), surface, window, full: false, origin));

        // Only in the margin (the right band, the bottom band): nothing to present.
        Assert.Equal(Rectangle.Empty, PixelConversion.ClipPresent(Rectangle.FromLTRB(393, 0, 400, 300), surface, window, full: false, origin));
        Assert.Equal(Rectangle.Empty, PixelConversion.ClipPresent(Rectangle.FromLTRB(0, 293, 400, 300), surface, window, full: false, origin));
    }

    /// <summary>
    ///  The logical size of a form from the size of its window (the visible frame) at every scale: at 1.25, 1.5 and 1.75
    ///  the right margin depends on the width by a pixel (the frame's right edge is rounded to the nearest pixel, the
    ///  surface's width rounded up), so the window's width maps back to exactly one form width, which the interactive
    ///  sizes snap to.
    /// </summary>
    [Theory]
    [InlineData(1f)]
    [InlineData(1.25f)]
    [InlineData(1.5f)]
    [InlineData(1.75f)]
    [InlineData(2f)]
    [InlineData(2.25f)]
    public void FitLength_FindsTheFormWidthOfAWindowWidth(float scale)
    {
        // The visible frame of a sizable form 7 logical units of margin wide on each side, rounded as the painter does
        // (NTPixelGrid.Round: the nearest device pixel boundary).
        static int Round(float device) => (int)MathF.Floor(device + 0.5f);
        int margin = Round(7 * scale);
        int Frame(int width) => Round((width - 7) * scale) - margin;

        int previous = int.MinValue;
        for (int width = 150; width < 450; width++)
        {
            int frame = Frame(width);
            Assert.True(frame > previous, $"the frame does not grow at {width} ({frame} after {previous})");
            previous = frame;

            int estimate = DesktopScaling.ToLogicalLength(frame + 2 * margin, scale);
            Assert.Equal(width, Win32Window.FitLength(estimate, frame, Frame));
            Assert.Equal(width, Win32Window.FitLength(estimate, frame, Frame, cover: true));

            // Between two frames of the grid: the largest width whose frame fits, or the smallest that covers.
            if (Frame(width + 1) > frame + 1)
            {
                Assert.Equal(width, Win32Window.FitLength(estimate, frame + 1, Frame));
                Assert.Equal(width + 1, Win32Window.FitLength(estimate, frame + 1, Frame, cover: true));
            }
        }
    }

    [Fact]
    public void ResizeBorder_CoversTheMarginAroundTheWindow()
    {
        Rectangle window = Rectangle.FromLTRB(107, 100, 493, 393);
        Padding margin = new(7, 0, 7, 7);
        Rectangle[] parts = Win32ResizeBorder.Layout(window, margin);

        // Left and right: as high as the form (the bottom corners are theirs); bottom: under the window.
        Assert.Equal(Rectangle.FromLTRB(100, 100, 107, 400), parts[0]);
        Assert.Equal(Rectangle.FromLTRB(493, 100, 500, 400), parts[1]);
        Assert.Equal(Rectangle.FromLTRB(107, 393, 493, 400), parts[2]);

        // Edges and corners only (HTLEFT to HTBOTTOMRIGHT).
        Assert.True(Win32ResizeBorder.IsResizeEdge(Win32Mapping.ToNativeHitTest(PlatformHitTest.Left)));
        Assert.True(Win32ResizeBorder.IsResizeEdge(Win32Mapping.ToNativeHitTest(PlatformHitTest.BottomRight)));
        Assert.False(Win32ResizeBorder.IsResizeEdge(Win32Mapping.ToNativeHitTest(PlatformHitTest.Caption)));
        Assert.False(Win32ResizeBorder.IsResizeEdge(Win32Mapping.ToNativeHitTest(PlatformHitTest.Transparent)));
        Assert.False(Win32ResizeBorder.IsResizeEdge(Win32Mapping.ToNativeHitTest(PlatformHitTest.Client)));
    }

    [Fact]
    public void TouchesEdges_OnlyNearTheBorder()
    {
        Size size = new(400, 300);
        Assert.True(PixelConversion.TouchesEdges(new Rectangle(0, 100, 10, 10), size, 24));
        Assert.True(PixelConversion.TouchesEdges(new Rectangle(380, 100, 10, 10), size, 24));
        Assert.True(PixelConversion.TouchesEdges(new Rectangle(100, 290, 10, 10), size, 24));
        Assert.False(PixelConversion.TouchesEdges(new Rectangle(100, 100, 50, 50), size, 24));
    }

    [Theory]
    [InlineData(400, 300, 400, 300, true)]       // the window's size
    [InlineData(401, 300, 400, 300, true)]       // rounding
    [InlineData(500, 300, 400, 300, true)]       // a resize in progress (one side)
    [InlineData(500, 375, 400, 300, false)]      // painted at 1.25 for a window now at 1 (WM_DPICHANGED)
    [InlineData(600, 450, 800, 600, false)]      // 1.5 -> 2
    [InlineData(700, 525, 800, 600, false)]      // 1.75 -> 2
    [InlineData(420, 315, 400, 300, true)]       // within 5%: a resize, not a scale change
    public void MatchesScale_RejectsOnlyASurfaceOfAnotherScale(int sw, int sh, int ww, int wh, bool expected)
        => Assert.Equal(expected, PixelConversion.MatchesScale(new Size(sw, sh), new Size(ww, wh)));
}

public unsafe class AlphaRegionTests
{
    [Fact]
    public void Compute_CutsMarginsAndCorners_AndMergesRows()
    {
        // 10x6 image: a transparent 1-pixel margin, the corners of the visible part cut.
        const int width = 10;
        const int height = 6;
        uint[] pixels = new uint[width * height];
        for (int y = 1; y < height - 1; y++)
        {
            for (int x = 1; x < width - 1; x++)
            {
                bool corner = (y == 1 || y == height - 2) && (x == 1 || x == width - 2);
                pixels[y * width + x] = corner ? 0u : 0xFF808080u;
            }
        }

        fixed (uint* p = pixels)
        {
            List<Rectangle> rects = AlphaRegion.Compute(p, width, height, width);
            Assert.Equal(
                [Rectangle.FromLTRB(2, 1, 8, 2), Rectangle.FromLTRB(1, 2, 9, 4), Rectangle.FromLTRB(2, 4, 8, 5)],
                rects);
            Assert.False(AlphaRegion.IsFull(rects, new Size(width, height)));
        }
    }

    [Fact]
    public void Compute_OpaqueImage_IsOneFullRectangle()
    {
        uint[] pixels = Enumerable.Repeat(0xFF000000u, 12).ToArray();
        fixed (uint* p = pixels)
        {
            List<Rectangle> rects = AlphaRegion.Compute(p, 4, 3, 4);
            Assert.Equal([new Rectangle(0, 0, 4, 3)], rects);
            Assert.True(AlphaRegion.IsFull(rects, new Size(4, 3)));
        }
    }

    [Fact]
    public void Compute_HonorsTheStride()
    {
        // 2x2 visible pixels in a 4-pixel stride whose padding is opaque garbage.
        uint[] pixels = [0xFF000000, 0x00000000, 0xFFFFFFFF, 0xFFFFFFFF, 0x00000000, 0xFF000000, 0xFFFFFFFF, 0xFFFFFFFF];
        fixed (uint* p = pixels)
        {
            Assert.Equal([new Rectangle(0, 0, 1, 1), new Rectangle(1, 1, 1, 1)], AlphaRegion.Compute(p, 2, 2, 4));
        }
    }
}

public class Win32ScreensTests
{
    private static readonly MonitorInfo s_primary = new("\\\\.\\DISPLAY1", new Rectangle(0, 0, 1920, 1080), new Rectangle(0, 0, 1920, 1040), 1f, true);

    // A 4K monitor at 150 % to the right of the primary one, and a 1080p one at 100 % to its left.
    private static readonly MonitorInfo s_hiDpi = new("\\\\.\\DISPLAY2", new Rectangle(1920, 0, 3840, 2160), new Rectangle(1920, 0, 3840, 2100), 1.5f, false);
    private static readonly MonitorInfo s_left = new("\\\\.\\DISPLAY3", new Rectangle(-1920, -200, 1920, 1080), new Rectangle(-1920, -200, 1920, 1080), 1f, false);

    [Theory]
    [InlineData(100, 1f, 100)]
    [InlineData(100, 1.5f, 150)]
    [InlineData(101, 1.5f, 152)]
    [InlineData(101, 1.25f, 127)]
    public void WindowSizes_HaveTheSizeOfTheBackBuffer(int logical, float scale, int device)
    {
        Assert.Equal(device, DesktopScaling.ToNativeLength(logical, scale));
        Assert.Equal(new Size(device, device), NTTopLevelWindow.ToDeviceSize(new Size(logical, logical), scale));
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(1.25f)]
    [InlineData(1.5f)]
    [InlineData(1.75f)]
    [InlineData(2f)]
    [InlineData(2.5f)]
    public void Snap_KeepsInteractiveSizesOnTheGridOfLogicalSizes(float scale)
    {
        for (int device = 4; device < 600; device++)
        {
            Size snapped = Win32Screens.Snap(new Size(device, device), scale);
            Assert.Equal(snapped, DesktopScaling.ToNativeSize(DesktopScaling.ToLogicalSize(snapped, scale), scale));
            Assert.InRange(device - snapped.Width, -1, (int)Math.Ceiling(scale));
        }
    }

    [Fact]
    public void ScaleOf_Dpi()
    {
        Assert.Equal(1f, Win32Screens.ScaleOf(96));
        Assert.Equal(1.25f, Win32Screens.ScaleOf(120));
        Assert.Equal(1.5f, Win32Screens.ScaleOf(144));
        Assert.Equal(2f, Win32Screens.ScaleOf(192));
        Assert.Equal(1f, Win32Screens.ScaleOf(0));
    }

    [Fact]
    public void Screens_AreLogical_PrimaryFirst_AdjacentMonitorsStayAdjacent()
    {
        Win32Screens screens = new([s_hiDpi, s_primary, s_left]);
        List<PlatformScreen> list = screens.GetScreens();
        Assert.Equal(["\\\\.\\DISPLAY1", "\\\\.\\DISPLAY2", "\\\\.\\DISPLAY3"], list.Select(s => s.DeviceName));
        Assert.True(list[0].Primary);
        Assert.Equal(new Rectangle(0, 0, 1920, 1080), list[0].Bounds);
        Assert.Equal(new Rectangle(0, 0, 1920, 1040), list[0].WorkingArea);

        // The 150 % monitor: 2560x1440 logical units, right of the primary one; its task bar of 60 pixels is 40 units.
        Assert.Equal(new Rectangle(1920, 0, 2560, 1440), list[1].Bounds);
        Assert.Equal(new Rectangle(1920, 0, 2560, 1400), list[1].WorkingArea);
        Assert.Equal(1.5f, list[1].Scale);
        Assert.Equal(new Rectangle(-1920, -200, 1920, 1080), list[2].Bounds);
    }

    [Fact]
    public void Points_MapThroughTheirMonitor()
    {
        Win32Screens screens = new([s_primary, s_hiDpi, s_left]);
        Assert.Equal(new Point(100, 100), screens.ToLogical(new Point(100, 100)));
        Assert.Equal(new Point(1920 + 200, 100), screens.ToLogical(new Point(1920 + 300, 150)));
        Assert.Equal(new Point(1920 + 300, 150), screens.ToPhysical(new Point(1920 + 200, 100)));
        Assert.Equal(new Point(-1000, -100), screens.ToPhysical(new Point(-1000, -100)));
        Assert.Equal(1.5f, screens.ScaleAt(new Point(2500, 100)));
        Assert.Equal(1f, screens.ScaleAt(new Point(100, 100)));

        // Captures: position and size through the monitor of the top-left corner.
        Assert.Equal(new Rectangle(1920 + 30, 15, 300, 150), screens.ToPhysical(new Rectangle(1920 + 20, 10, 200, 100)));
    }

    [Fact]
    public void NoMonitor_HasADefaultOne()
    {
        Win32Screens screens = new([]);
        Assert.Single(screens.Monitors);
        Assert.True(screens.GetScreens()[0].Primary);
    }
}
