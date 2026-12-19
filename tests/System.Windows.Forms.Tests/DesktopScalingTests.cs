// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The coordinate conversions of the desktop backends (<see cref="DesktopScaling"/>) and the logical virtual desktop
///  composed from monitors with different scales (<see cref="ScreenLayout"/>).
/// </summary>
public class DesktopScalingTests
{
    [Theory]
    [InlineData("2", 2f)]
    [InlineData("1.5", 1.5f)]
    [InlineData(" 150% ", 1.5f)]
    [InlineData("1", 1f)]
    public void ParseScale_AcceptsNumbersAndPercentages(string value, float expected)
        => Assert.Equal(expected, DesktopScaling.ParseScale(value));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-2")]
    [InlineData("100")]
    [InlineData("NaN")]
    public void ParseScale_RejectsInvalidValues(string? value)
        => Assert.Null(DesktopScaling.ParseScale(value));

    [Fact]
    public void Factor1_IsTheIdentity()
    {
        Assert.Equal(new Size(976, 519), DesktopScaling.ToNativeSize(new Size(976, 519), 1f));
        Assert.Equal(new Size(976, 519), DesktopScaling.ToLogicalSize(new Size(976, 519), 1f));
        Assert.Equal(new Point(10, -3), DesktopScaling.ToLogicalPoint(10.7f, -3.2f, 1f));
        Assert.Equal(new Rectangle(1, 2, 3, 4), DesktopScaling.ToNativeRectangle(new Rectangle(1, 2, 3, 4), 1f));
    }

    [Theory]
    [InlineData(976, 2f, 1952)]
    [InlineData(519, 1.5f, 779)]
    [InlineData(1, 1.25f, 2)]
    [InlineData(4, 1.25f, 5)]
    [InlineData(100, 1.75f, 175)]
    [InlineData(0, 2f, 0)]
    public void ToNativeLength_RoundsUpLikeTheBackBuffer(int logical, float factor, int expected)
        => Assert.Equal(expected, DesktopScaling.ToNativeLength(logical, factor));

    [Theory]
    [InlineData(1.25f)]
    [InlineData(1.5f)]
    [InlineData(1.75f)]
    [InlineData(2f)]
    [InlineData(2.25f)]
    [InlineData(3f)]
    public void Lengths_RoundTrip(float factor)
    {
        for (int logical = 0; logical < 2000; logical++)
        {
            Assert.Equal(logical, DesktopScaling.ToLogicalLength(DesktopScaling.ToNativeLength(logical, factor), factor));
        }
    }

    [Theory]
    [InlineData(0.5f)]
    [InlineData(0.75f)]
    public void NativeLengths_RoundTrip_BelowFactor1(float factor)
    {
        // Factors below 1 (WINFORMS_NT_SCALE=1 on a 2x Retina display) keep the native size of the window stable.
        for (int native = 1; native < 2000; native++)
        {
            Assert.Equal(native, DesktopScaling.ToNativeLength(DesktopScaling.ToLogicalLength(native, factor), factor));
        }
    }

    [Fact]
    public void ToLogicalPoint_FloorsWindowCoordinates()
    {
        Assert.Equal(new Point(10, 20), DesktopScaling.ToLogicalPoint(21.9f, 41f, 2f));
        Assert.Equal(new Point(-1, 0), DesktopScaling.ToLogicalPoint(-0.5f, 1.4f, 1.5f));
        Assert.Equal(new Point(66, 33), DesktopScaling.ToLogicalPoint(100f, 50f, 1.5f));
    }

    [Fact]
    public void ToNativeRectangle_CoversTheLogicalRectangle()
    {
        Assert.Equal(new Rectangle(20, 40, 2, 30), DesktopScaling.ToNativeRectangle(new Rectangle(10, 20, 1, 15), 2f));
        Assert.Equal(Rectangle.FromLTRB(15, 30, 17, 53), DesktopScaling.ToNativeRectangle(new Rectangle(10, 20, 1, 15), 1.5f));
    }

    [Fact]
    public void ScreenLayout_SingleFactor_IsAUniformScale()
    {
        ScreenLayout layout = new([
            new NativeScreen(new Rectangle(0, 0, 3840, 2160), new Rectangle(0, 0, 3840, 2080), 2f),
            new NativeScreen(new Rectangle(3840, 0, 3840, 2160), new Rectangle(3840, 0, 3840, 2160), 2f)]);

        Assert.Equal(new Rectangle(0, 0, 1920, 1080), layout.GetBounds(0));
        Assert.Equal(new Rectangle(0, 0, 1920, 1040), layout.GetWorkingArea(0));
        Assert.Equal(new Rectangle(1920, 0, 1920, 1080), layout.GetBounds(1));
        Assert.Equal(new Point(4000, 200), layout.ToNative(new Point(2000, 100)));
        Assert.Equal(new Point(2000, 100), layout.ToLogical(new Point(4000, 200)));
    }

    [Fact]
    public void ScreenLayout_Factor1_IsTheIdentity()
    {
        ScreenLayout layout = new([
            new NativeScreen(new Rectangle(0, 0, 1920, 1080), new Rectangle(0, 0, 1920, 1040), 1f),
            new NativeScreen(new Rectangle(-1280, 100, 1280, 1024), Rectangle.Empty, 1f)]);

        Assert.Equal(new Rectangle(0, 0, 1920, 1080), layout.GetBounds(0));
        Assert.Equal(new Rectangle(0, 0, 1920, 1040), layout.GetWorkingArea(0));
        Assert.Equal(new Rectangle(-1280, 100, 1280, 1024), layout.GetBounds(1));
        Assert.Equal(new Rectangle(-1280, 100, 1280, 1024), layout.GetWorkingArea(1));
        Assert.Equal(new Point(-5, 7), layout.ToNative(new Point(-5, 7)));
        Assert.Equal(new Point(5000, 7), layout.ToLogical(new Point(5000, 7)));
    }

    [Fact]
    public void ScreenLayout_MixedFactors_KeepsAdjacentMonitorsAdjacent()
    {
        // A 100 % primary monitor and a 4K monitor at 200 % on its right, 500 pixels lower; a 150 % monitor on the
        // left of the primary; a 100 % monitor below the 4K one.
        ScreenLayout layout = new([
            new NativeScreen(new Rectangle(0, 0, 1920, 1080), new Rectangle(0, 0, 1920, 1040), 1f),
            new NativeScreen(new Rectangle(1920, 500, 3840, 2160), new Rectangle(1920, 500, 3840, 2100), 2f),
            new NativeScreen(new Rectangle(-2880, 0, 2880, 1620), new Rectangle(-2880, 0, 2880, 1620), 1.5f),
            new NativeScreen(new Rectangle(1920, 2660, 1920, 1080), new Rectangle(1920, 2660, 1920, 1080), 1f)]);

        Assert.Equal(new Rectangle(0, 0, 1920, 1080), layout.GetBounds(0));
        Assert.Equal(new Rectangle(1920, 500, 1920, 1080), layout.GetBounds(1));
        Assert.Equal(new Rectangle(1920, 500, 1920, 1050), layout.GetWorkingArea(1));
        Assert.Equal(new Rectangle(-1920, 0, 1920, 1080), layout.GetBounds(2));
        Assert.Equal(new Rectangle(1920, 1580, 1920, 1080), layout.GetBounds(3));

        // Points map through their monitor and back.
        Assert.Equal(new Point(1920 + 200, 500 + 400), layout.ToNative(new Point(2020, 700)));
        Assert.Equal(new Point(2020, 700), layout.ToLogical(new Point(2120, 900)));
        Assert.Equal(new Point(-2880 + 150, 300), layout.ToNative(new Point(-1820, 200)));
        Assert.Equal(new Point(-1820, 200), layout.ToLogical(new Point(-2730, 300)));
        Assert.Equal(2f, layout.FactorAt(new Point(2500, 600)));
        Assert.Equal(1.5f, layout.FactorAt(new Point(-10, 10)));
        Assert.Equal(1, layout.ScreenFromNative(new Point(5000, 1000)));
        Assert.Equal(1, layout.ScreenFromLogical(new Point(3000, 1000)));
    }

    [Fact]
    public void ScreenLayout_PrimaryElsewhere_AndDetachedMonitor()
    {
        // The primary monitor is the second one; the first touches it from above; the third touches nothing.
        ScreenLayout layout = new(
            [
                new NativeScreen(new Rectangle(0, -2160, 3840, 2160), Rectangle.Empty, 2f),
                new NativeScreen(new Rectangle(0, 0, 1920, 1080), Rectangle.Empty, 1f),
                new NativeScreen(new Rectangle(5000, 5000, 1000, 1000), Rectangle.Empty, 2f),
            ],
            primary: 1);

        Assert.Equal(new Rectangle(0, 0, 1920, 1080), layout.GetBounds(1));
        Assert.Equal(new Rectangle(0, -1080, 1920, 1080), layout.GetBounds(0));
        Assert.Equal(new Rectangle(2500, 2500, 500, 500), layout.GetBounds(2));
    }

    [Fact]
    public void ScreenLayout_Empty_MapsPointsUnchanged()
    {
        ScreenLayout layout = new([]);
        Assert.Equal(0, layout.Count);
        Assert.Equal(1f, layout.FactorAt(new Point(3, 4)));
        Assert.Equal(new Point(3, 4), layout.ToNative(new Point(3, 4)));
    }
}
