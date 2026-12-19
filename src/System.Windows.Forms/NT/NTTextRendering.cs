// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Text;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>
///  The font smoothing of the desktop (Windows: <c>SystemParametersInfo</c> <c>SPI_GETFONTSMOOTHING</c>,
///  <c>SPI_GETFONTSMOOTHINGTYPE</c>, <c>SPI_GETFONTSMOOTHINGORIENTATION</c>, <c>SPI_GETFONTSMOOTHINGCONTRAST</c>).
/// </summary>
/// <param name="ClearType">Whether ClearType (subpixel) font smoothing is on.</param>
/// <param name="Order">The subpixel order of the display.</param>
/// <param name="Gamma">The contrast of the smoothing as a gamma (<c>SPI_GETFONTSMOOTHINGCONTRAST</c> / 1000).</param>
/// <param name="EnhancedContrast">
///  DirectWrite's enhanced contrast of the desktop's text (<see cref="Graphics.TextEnhancedContrast"/>): 1 at the default
///  ClearType contrast of Windows (1200), in proportion to <c>SPI_GETFONTSMOOTHINGCONTRAST</c>; 0 where the platform does
///  not smooth text like Windows. Themes opt in with the metric <c>Text.EnhancedContrast</c>.
/// </param>
internal readonly record struct NTTextSmoothing(bool ClearType, TextSubpixelOrder Order, float Gamma, float EnhancedContrast = 0f)
{
    /// <summary>No ClearType (grayscale font smoothing), no enhanced contrast.</summary>
    internal static NTTextSmoothing Grayscale => new(false, TextSubpixelOrder.None, 1f);

    /// <summary>ClearType as Windows sets it up by default: RGB stripes, contrast 1200 (enhanced contrast 1).</summary>
    internal static NTTextSmoothing WindowsDefault => new(true, TextSubpixelOrder.Rgb, 1.2f, 1f);
}

/// <summary>A platform that knows the font smoothing of its desktop (Win32).</summary>
internal interface IPlatformTextSmoothing
{
    /// <summary>The font smoothing of the desktop.</summary>
    NTTextSmoothing TextSmoothing { get; }
}

/// <summary>
///  How WinForms-NT draws text with <see cref="TextRenderer"/> (the text of the controls): ClearType text at 100 % where
///  the desktop uses ClearType, otherwise small text with hinted glyphs at their nominal positions.
/// </summary>
/// <remarks>
///  <para>
///   <b>ClearType</b> (<see cref="UsesClearType"/>): on a platform whose desktop has ClearType on
///   (<see cref="IPlatformTextSmoothing"/>: Win32), with a theme that asks for it (metric <c>Text.ClearType</c>, the
///   windows11 themes), at a device scale of 100 %, text is drawn with <see cref="TextRenderingHint.ClearTypeGridFit"/>
///   and SDM's subpixel rendering (<see cref="Graphics.TextSubpixelOrder"/> from the display's subpixel order,
///   <see cref="Graphics.TextGamma"/> from the ClearType contrast): glyphs hinted vertically, placed at fractional
///   positions (the layout and <see cref="TextRenderer.MeasureText(string, Font)"/> do not change), rasterized per
///   subpixel with the 5-tap LCD filter and blended per color channel over opaque pixels, as Windows draws the text of
///   Win32 applications. Pixels that are not opaque (the transparent margin of layered windows, bitmaps with alpha) get
///   grayscale coverage. Text of mirrored (right-to-left) controls, painted left to right and flipped, gets the opposite
///   subpixel order. At higher scales (HiDPI) text stays grayscale, as on the Mac and in the DirectWrite text of modern
///   Windows applications: subpixel rendering matters less there and does not survive scaling.
///  </para>
///  <para>
///   <b>Grayscale</b>: <see cref="TextRenderingHint.AntiAliasGridFit"/> runs the TrueType instructions of the font
///   (Segoe UI on Windows, following its <c>gasp</c> table) and starts every glyph on a whole device pixel, the baseline
///   included; with <see cref="Graphics.FractionalGridFitAdvances"/> the glyphs keep the advances of unhinted text, so
///   the layout does not change and letters stay evenly spaced. Only small text is hinted
///   (<see cref="MaxHintedPixelsPerEm"/>); fonts without hinting (Selawik) draw as before.
///  </para>
///  <para>
///   The environment variable <c>WINFORMS_NT_TEXT_HINT</c> or the AppContext switch
///   <c>System.Windows.Forms.NT.TextRenderingHint</c> choose: <c>Auto</c> (default: ClearType as above, else
///   <c>AntiAliasGridFit</c>), <c>ClearType</c> (ClearType wherever the scale is 100 %, with the desktop's settings or
///   RGB and contrast 1200), <c>AntiAliasGridFit</c> (never ClearType), <c>ClearTypeGridFit</c> (hinted at whole pixels,
///   grayscale) or <c>AntiAlias</c> (unhinted).
///  </para>
/// </remarks>
internal static class NTTextRendering
{
    internal const string SwitchName = "System.Windows.Forms.NT.TextRenderingHint";

    internal const string EnvironmentVariable = "WINFORMS_NT_TEXT_HINT";

    private static readonly (TextRenderingHint Hint, bool? ClearType) s_setting = Read();

    /// <summary>The hint grayscale text is drawn with.</summary>
    internal static TextRenderingHint Hint => s_setting.Hint;

    /// <summary>
    ///  Whether ClearType is forced on (true), off (false) or follows the desktop and the theme (null), from the setting;
    ///  tests set it.
    /// </summary>
    internal static bool? ClearTypeOverride { get; set; } = s_setting.ClearType;

    /// <summary>
    ///  The largest size, in device pixels per em, drawn with <see cref="TextRenderingHint.AntiAliasGridFit"/>: hinting
    ///  sharpens small text (Segoe UI 9 pt at 100 % and 125 %: 12 and 15 pixels); at larger sizes the grayscale hinting
    ///  of SDM (on a quarter pixel grid, at the size rounded to whole pixels) does not help and is not used.
    /// </summary>
    internal const float MaxHintedPixelsPerEm = 16f;

    /// <summary>
    ///  Whether text drawn on <paramref name="g"/> is ClearType text, and with which smoothing (see the remarks of the
    ///  class).
    /// </summary>
    internal static bool UsesClearType(Graphics g, out NTTextSmoothing smoothing)
    {
        if (!UsesClearTypeAt(NTPixelGrid.Of(g).Scale, out smoothing))
        {
            return false;
        }

        if (NTPainter.PaintingMirrored)
        {
            // Painted left to right and flipped: the subpixels of the flipped pixels are in the opposite order.
            smoothing = smoothing with { Order = smoothing.Order == TextSubpixelOrder.Rgb ? TextSubpixelOrder.Bgr : TextSubpixelOrder.Rgb };
        }

        return true;
    }

    /// <summary>
    ///  Whether text drawn at the device scale <paramref name="scale"/> is ClearType text (the desktop, the theme, the
    ///  setting and 100 %; not the mirroring of the painter), and with which smoothing. The text boxes measure with it
    ///  before they paint.
    /// </summary>
    internal static bool UsesClearTypeAt(float scale, out NTTextSmoothing smoothing, IPlatformWindow? window = null)
    {
        smoothing = NTTextSmoothing.Grayscale;
        bool? forced = ClearTypeOverride;
        if (forced == false)
        {
            return false;
        }

        NTTextSmoothing desktop = DesktopSmoothing(window)?.TextSmoothing ?? NTTextSmoothing.Grayscale;
        if (forced is null && (!desktop.ClearType || NTTheme.GetMetric("Text.ClearType", 0) == 0))
        {
            return false;
        }

        // 100 % only (rotated or mirrored text is filled from outlines by SDM: grayscale).
        if (Math.Abs(scale - 1f) > 0.01f)
        {
            return false;
        }

        smoothing = desktop.ClearType ? desktop : NTTextSmoothing.WindowsDefault;
        if (smoothing.Order == TextSubpixelOrder.None)
        {
            smoothing = smoothing with { Order = TextSubpixelOrder.Rgb };
        }

        return true;
    }

    /// <summary>
    ///  Where the font smoothing of the desktop comes from: the platform window of <paramref name="window"/> or of the
    ///  window being painted when it has its own (a native dialog of a designer, whose platform is a headless one),
    ///  else the platform.
    /// </summary>
    private static IPlatformTextSmoothing? DesktopSmoothing(IPlatformWindow? window)
        => window as IPlatformTextSmoothing
            ?? NTPainter.CurrentTextSmoothing
            ?? (NTPlatform.IsInitialized ? NTPlatform.Current as IPlatformTextSmoothing : null);

    /// <summary>Sets ClearType text with <paramref name="smoothing"/> on <paramref name="g"/>.</summary>
    internal static void ApplyClearType(Graphics g, in NTTextSmoothing smoothing)
    {
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.TextSubpixelOrder = smoothing.Order;
        g.TextGamma = Math.Clamp(smoothing.Gamma, 1f, 3f);
        g.TextEnhancedContrast = EnhancedContrast(smoothing);
        g.FractionalGridFitAdvances = true;
    }

    /// <summary>
    ///  DirectWrite's enhanced contrast for text drawn with <paramref name="smoothing"/>: the desktop's value
    ///  (<see cref="NTTextSmoothing.EnhancedContrast"/>) times the theme's metric <c>Text.EnhancedContrast</c> (percent;
    ///  100 in the windows11 themes, 0 elsewhere).
    /// </summary>
    internal static float EnhancedContrast(in NTTextSmoothing smoothing)
    {
        int percent = NTTheme.GetMetric("Text.EnhancedContrast", 0);
        return percent <= 0 || smoothing.EnhancedContrast <= 0 ? 0f : Math.Clamp(smoothing.EnhancedContrast * percent / 100f, 0f, 10f);
    }

    /// <summary>
    ///  The enhanced contrast of grayscale text on <paramref name="g"/>: where the desktop smooths text like Windows (its
    ///  enhanced contrast, <see cref="IPlatformTextSmoothing"/>) and the theme asks for it, at 100 %; otherwise 0.
    /// </summary>
    internal static float GrayscaleEnhancedContrast(Graphics g)
    {
        if (ClearTypeOverride == false || DesktopSmoothing(null) is not { } platform
            || Math.Abs(NTPixelGrid.Of(g).Scale - 1f) > 0.01f)
        {
            return 0f;
        }

        return EnhancedContrast(platform.TextSmoothing);
    }

    /// <summary>Sets the text rendering of <paramref name="g"/> to draw <paramref name="font"/>.</summary>
    /// <summary>
    ///  <paramref name="hint"/> for grayscale text of <paramref name="font"/> on <paramref name="g"/>: hinted
    ///  (<see cref="TextRenderingHint.AntiAliasGridFit"/>) only up to <see cref="MaxHintedPixelsPerEm"/> device pixels per em,
    ///  unhinted above. Text boxes draw with it too, so that their text has the pixels of TextRenderer's.
    /// </summary>
    internal static TextRenderingHint GrayscaleHint(Graphics g, Font font, TextRenderingHint hint)
    {
        if (hint == TextRenderingHint.AntiAliasGridFit && font.SizeInPoints * 96f / 72f * NTPixelGrid.Of(g).Scale > MaxHintedPixelsPerEm + 0.01f)
        {
            return TextRenderingHint.AntiAlias;
        }

        return hint;
    }

    internal static void Apply(Graphics g, Font font)
    {
        if (UsesClearType(g, out NTTextSmoothing smoothing))
        {
            ApplyClearType(g, smoothing);
            return;
        }

        g.TextRenderingHint = GrayscaleHint(g, font, Hint);
        g.TextSubpixelOrder = TextSubpixelOrder.None;
        g.TextGamma = 1f;
        g.TextEnhancedContrast = GrayscaleEnhancedContrast(g);
        g.FractionalGridFitAdvances = true;
    }

    /// <summary>
    ///  The text settings of the <see cref="Graphics"/> of paint events (NTPainter): ClearType
    ///  (<see cref="TextRenderingHint.ClearTypeGridFit"/> with subpixels and fractional positions) where
    ///  <see cref="UsesClearType"/>, otherwise <see cref="TextRenderingHint.AntiAlias"/>.
    /// </summary>
    internal static void ApplyPaintDefaults(Graphics g)
    {
        if (UsesClearType(g, out NTTextSmoothing smoothing))
        {
            ApplyClearType(g, smoothing);
            return;
        }

        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        g.TextSubpixelOrder = TextSubpixelOrder.None;
        g.TextGamma = 1f;
        g.TextEnhancedContrast = GrayscaleEnhancedContrast(g);
    }

    internal static TextRenderingHint Parse(string? value, TextRenderingHint fallback) => ParseSetting(value, fallback).Hint;

    /// <summary>The hint of grayscale text and whether ClearType is forced on or off (null: automatic).</summary>
    internal static (TextRenderingHint Hint, bool? ClearType) ParseSetting(string? value, TextRenderingHint fallback)
        => value?.Trim() switch
        {
            string s when s.Equals("AntiAlias", StringComparison.OrdinalIgnoreCase) => (TextRenderingHint.AntiAlias, false),
            string s when s.Equals("AntiAliasGridFit", StringComparison.OrdinalIgnoreCase) => (TextRenderingHint.AntiAliasGridFit, false),
            string s when s.Equals("Grayscale", StringComparison.OrdinalIgnoreCase) => (TextRenderingHint.AntiAliasGridFit, false),
            string s when s.Equals("ClearTypeGridFit", StringComparison.OrdinalIgnoreCase) => (TextRenderingHint.ClearTypeGridFit, false),
            string s when s.Equals("ClearType", StringComparison.OrdinalIgnoreCase) => (TextRenderingHint.AntiAliasGridFit, true),
            _ => (fallback, null),
        };

    private static (TextRenderingHint, bool?) Read()
    {
        string? value = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (string.IsNullOrWhiteSpace(value))
        {
            value = AppContext.GetData(SwitchName) as string;
        }

        return ParseSetting(value, TextRenderingHint.AntiAliasGridFit);
    }
}
