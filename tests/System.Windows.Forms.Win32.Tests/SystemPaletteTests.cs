// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Win32;

namespace System.Windows.Forms.Win32.Tests;

/// <summary>The Windows 11 title bar colors read from the desktop (<see cref="Win32SystemPalette"/>).</summary>
public class SystemPaletteTests
{
    [Fact]
    public void WallpaperAverage_IsTheMeanOfTheImage()
    {
        using Bitmap image = new(64, 32);
        using (Graphics g = Graphics.FromImage(image))
        {
            g.Clear(Color.FromArgb(0, 100, 200));
            using SolidBrush white = new(Color.White);
            g.FillRectangle(white, 0, 0, 32, 32);
        }

        Color average = Win32SystemPalette.Average(image);
        Assert.Equal(Color.FromArgb(127, 177, 227).ToArgb(), average.ToArgb());
    }

    [WindowsFact]
    public void OnWindows_TheCaptionColorsAreRead()
    {
        Win32SystemPalette palette = new();

        // Without accent title bars the active color waits for the wallpaper, read in the background.
        Color? active = palette.Get(NTSystemPalette.Caption, dark: false);
        for (int i = 0; i < 100 && active is null; i++)
        {
            Thread.Sleep(50);
            active = palette.Get(NTSystemPalette.Caption, dark: false);
        }

        Color? inactive = palette.Get(NTSystemPalette.CaptionInactive, dark: false);
        Assert.NotNull(active);
        Assert.NotNull(inactive);
        Assert.Equal(255, active.Value.A);
    }
}
