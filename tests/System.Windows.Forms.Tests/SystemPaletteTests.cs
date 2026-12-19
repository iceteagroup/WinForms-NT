// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

/// <summary>
///  The windows11 caption colors follow the desktop where the platform reports them (theme colors
///  <c>"system:Name, fallback"</c>, <see cref="NTSystemPalette"/>; Win32: accent color on title bars or Mica), and keep
///  the theme constants elsewhere.
/// </summary>
public class SystemPaletteTests : HeadlessTest
{
    private void WithSystemColors(Action test, params (string Name, Color Color)[] colors)
    {
        try
        {
            foreach ((string name, Color color) in colors)
            {
                Platform.SystemPalette[name] = color;
            }

            NTSystemPalette.OnChanged();
            test();
        }
        finally
        {
            Platform.SystemPalette.Clear();
            NTSystemPalette.OnChanged();
        }
    }

    [Fact]
    public void WithoutSystemColors_Windows11KeepsItsConstants()
    {
        Application.SetTheme("windows11-light");
        Assert.Equal(Color.FromArgb(0xEF, 0xF4, 0xF9).ToArgb(), NTFormChrome.CaptionBackColor(active: true).ToArgb());
        Assert.Equal(Color.FromArgb(0xF3, 0xF3, 0xF3).ToArgb(), NTFormChrome.CaptionBackColor(active: false).ToArgb());
        Assert.Equal(Color.Black.ToArgb(), NTTheme.Get("Window.Button.Glyph").ToArgb());
    }

    [Fact]
    public void SystemColors_DriveTheWindows11Caption_AndItsPixels()
    {
        Color accent = Color.FromArgb(210, 226, 251);
        WithSystemColors(
            () =>
            {
                Application.SetTheme("windows11-light");
                Assert.Equal(accent.ToArgb(), NTFormChrome.CaptionBackColor(active: true).ToArgb());
                Assert.Equal(Color.FromArgb(0xF3, 0xF3, 0xF3).ToArgb(), NTFormChrome.CaptionBackColor(active: false).ToArgb());
                Assert.Equal(Color.White.ToArgb(), NTTheme.Get("Window.Button.Glyph").ToArgb());

                using Form form = new() { Text = "Accent", StartPosition = FormStartPosition.Manual, Location = new Point(20, 20), ClientSize = new Size(300, 120) };
                form.Show();
                form.Activate();
                DoEvents();
                Bitmap surface = WindowOf(form).Surface!;
                Rectangle caption = NTFormChrome.GetCaptionRectangle(form);
                Assert.Equal(accent.ToArgb(), surface.GetPixel(caption.X + caption.Width / 2, caption.Y + 2).ToArgb());
            },
            (NTSystemPalette.Caption, accent),
            (NTSystemPalette.CaptionText, Color.White));
    }

    [Fact]
    public void SystemColors_DoNotChangeThemesWithTheirOwnChrome()
    {
        WithSystemColors(
            () =>
            {
                Application.SetTheme("react-light");
                Assert.Equal(Color.White.ToArgb(), NTFormChrome.CaptionBackColor(active: true).ToArgb());
                Application.SetTheme("classic");
                Assert.NotEqual(Color.Red.ToArgb(), NTFormChrome.CaptionBackColor(active: true).ToArgb());
            },
            (NTSystemPalette.Caption, Color.Red));
    }

    [Fact]
    public void DarkThemes_AskForTheDarkVariant()
    {
        WithSystemColors(
            () =>
            {
                Application.SetTheme("windows11-dark");
                Assert.Equal(Color.FromArgb(26, 33, 46).ToArgb(), NTFormChrome.CaptionBackColor(active: true).ToArgb());
                Application.SetTheme("windows11-light");
                Assert.Equal(Color.FromArgb(240, 243, 249).ToArgb(), NTFormChrome.CaptionBackColor(active: true).ToArgb());
            },
            (NTSystemPalette.Caption + ".Dark", NTMica.Caption(Color.FromArgb(30, 90, 200), dark: true)),
            (NTSystemPalette.Caption, NTMica.Caption(Color.FromArgb(30, 90, 200), dark: false)));
    }

    [Theory]
    [InlineData(30, 90, 200, false, 240, 243, 249)]   // a blue wallpaper: the light blue tint of Windows 11
    [InlineData(128, 128, 128, false, 243, 243, 243)] // gray: the base color
    [InlineData(200, 120, 60, false, 249, 241, 236)]  // orange: a warm tint
    [InlineData(30, 90, 200, true, 26, 33, 46)]
    [InlineData(128, 128, 128, true, 32, 32, 32)]
    public void Mica_TintsTheBaseColorWithTheWallpaper(int r, int g, int b, bool dark, int er, int eg, int eb)
        => Assert.Equal(Color.FromArgb(er, eg, eb).ToArgb(), NTMica.Caption(Color.FromArgb(r, g, b), dark).ToArgb());

    [Fact]
    public void AccentColors_FromTheDwmRegistryFormat_AndTheirText()
    {
        Assert.Equal(Color.FromArgb(0, 120, 215).ToArgb(), NTMica.FromAbgr(0xFFD77800).ToArgb());
        Assert.Equal(Color.White, NTMica.TextOn(Color.FromArgb(0, 120, 215)));
        Assert.Equal(Color.Black, NTMica.TextOn(Color.FromArgb(210, 226, 251)));
        Assert.Equal(Color.Black, NTMica.TextOn(Color.FromArgb(255, 185, 0)));
    }
}
