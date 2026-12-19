// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;

namespace System.Windows.Forms.Tests;

/// <summary>
///  WinForms-NT's screen coordinates for System.Drawing (<see cref="NTScreenCoordinates"/>): SDM's
///  <see cref="ScreenCoordinateConverter"/>, installed with the platform, maps WinForms-NT's logical units to the window
///  system's units SDM captures in (physical pixels on Windows and X11), per monitor.
/// </summary>
public class ScreenCoordinatesTests : HeadlessTest, IDisposable
{
    void IDisposable.Dispose()
    {
        Platform.ScreenCoordinates = null;
        ScreenCoordinateConverter.Current = null;
        NTScreenCoordinates.Install(Platform);
        Dispose();
    }

    // A primary monitor at 150 % (2880 x 1620 pixels: 1920 x 1080 logical) and one at 100 % to its right.
    private static ScreenLayout MixedScales() => new(
    [
        new NativeScreen(new Rectangle(0, 0, 2880, 1620), new Rectangle(0, 0, 2880, 1620), 1.5f),
        new NativeScreen(new Rectangle(2880, 0, 1920, 1080), new Rectangle(2880, 0, 1920, 1080), 1f),
    ]);

    [Fact]
    public void ThePlatformsConverterIsInstalled_AndMapsLogicalToPhysical_PerMonitor()
    {
        Platform.ScreenCoordinates = MixedScales();
        NTScreenCoordinates.Install(Platform);
        ScreenCoordinateConverter converter = Assert.IsType<NTScreenCoordinates>(ScreenCoordinateConverter.Current);

        // The mouse at physical (1500, 900) of the 150 % monitor is logical (1000, 600): SDM gets the physical point back.
        Assert.Equal(new Point(1500, 900), converter.ToPlatform(new Point(1000, 600)));
        Assert.Equal(new Point(1000, 600), converter.ToHost(new Point(1500, 900)));

        // A block keeps the scale of the monitor it starts on: 10 x 10 logical are 15 x 15 pixels there, 10 x 10 on the other.
        Assert.Equal(new Rectangle(1500, 900, 15, 15), converter.ToPlatform(new Rectangle(1000, 600, 10, 10)));
        Assert.Equal(new Rectangle(1000, 600, 10, 10), converter.ToHost(new Rectangle(1500, 900, 15, 15)));
        Assert.Equal(new Rectangle(2880 + 100, 50, 10, 10), converter.ToPlatform(new Rectangle(1920 + 100, 50, 10, 10)));
    }

    [Fact]
    public void WithoutMonitors_TheCoordinatesAreTheSame()
    {
        Platform.ScreenCoordinates = null;
        NTScreenCoordinates.Install(Platform);
        ScreenCoordinateConverter converter = Assert.IsType<NTScreenCoordinates>(ScreenCoordinateConverter.Current);
        Assert.Equal(new Point(-20, 35), converter.ToPlatform(new Point(-20, 35)));
        Assert.Equal(new Rectangle(1, 2, 3, 4), converter.ToPlatform(new Rectangle(1, 2, 3, 4)));
    }

    [Fact]
    public void TheApplicationsOwnConverterIsKept_AndAPlatformWithoutCoordinatesRemovesWinFormsNTs()
    {
        NTScreenCoordinates.Install(null);
        Assert.Null(ScreenCoordinateConverter.Current);

        OwnConverter own = new();
        ScreenCoordinateConverter.Current = own;
        NTScreenCoordinates.Install(Platform);
        Assert.Same(own, ScreenCoordinateConverter.Current);

        ScreenCoordinateConverter.Current = null;
        NTScreenCoordinates.Install(Platform);
        Assert.IsType<NTScreenCoordinates>(ScreenCoordinateConverter.Current);
    }

    [Fact]
    public void CopyFromScreen_TakesLogicalCoordinates_ThroughTheConverter()
    {
        // SDM asks the converter for the source of CopyFromScreen (its capture itself needs a display: not run here).
        Platform.ScreenCoordinates = MixedScales();
        NTScreenCoordinates.Install(Platform);
        Point logical = new(1000, 600);
        Assert.Equal(new Rectangle(1500, 900, 3, 3), ScreenCoordinateConverter.Current!.ToPlatform(new Rectangle(logical, new Size(2, 2))));
    }

    private sealed class OwnConverter : ScreenCoordinateConverter
    {
        public override Point ToPlatform(Point host) => host;

        public override Point ToHost(Point platform) => platform;
    }
}
