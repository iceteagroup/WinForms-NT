// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Text;

namespace System.Windows.Forms;

/// <summary>
///  The user interface fonts. Windows Forms uses Segoe UI, which exists only on Windows. When it is not installed,
///  WinForms-NT uses Selawik, Microsoft's open source (SIL OFL 1.1) font designed with the metrics of Segoe UI, so
///  text widths and the Font-based auto scaling of forms stay as on Windows. The font files are embedded
///  (Resources/Fonts, see Selawik-LICENSE.txt).
/// </summary>
internal static class NTFonts
{
    private static readonly Lazy<FontFamily?> s_selawik = new(LoadSelawik, LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly Lazy<bool> s_segoeInstalled = new(() => IsInstalled("Segoe UI"));
    private static PrivateFontCollection? s_collection;

    /// <summary>The family used for "Segoe UI": Segoe UI itself when installed, otherwise Selawik.</summary>
    /// <summary>The fonts that WinForms-NT bundles (Selawik), on every platform, whether or not Segoe UI is installed.</summary>
    internal static FontFamily? BundledFamily => s_selawik.Value;

    internal static FontFamily? UIFamily => s_segoeInstalled.Value ? new FontFamily("Segoe UI") : s_selawik.Value;

    /// <summary>The default font of controls: Segoe UI 9pt (or Selawik 9pt).</summary>
    internal static Font CreateDefaultFont() => UIFamily is { } family ? new Font(family, 9f, FontStyle.Regular, GraphicsUnit.Point) { OriginalFontName = "Segoe UI" } : SystemFonts.MessageBoxFont!;

    internal static Font CreateCaptionFont() => UIFamily is { } family ? new Font(family, 9f, FontStyle.Regular, GraphicsUnit.Point) { OriginalFontName = "Segoe UI" } : SystemFonts.CaptionFont!;

    /// <summary>
    ///  Returns a font that can be rendered: a request for Segoe UI (or one of its variants) when it is not installed
    ///  becomes the same font in Selawik, which keeps the name that was asked for (<see cref="Drawing.Font.OriginalFontName"/>,
    ///  the family that the FontConverter writes). Other fonts are returned unchanged.
    /// </summary>
    [return: NotNullIfNotNull(nameof(font))]
    internal static Font? Substitute(Font? font)
    {
        if (font is null || s_segoeInstalled.Value || s_selawik.Value is not { } selawik || ReferenceEquals(font.FontFamily, selawik))
        {
            return font;
        }

        string? requested = font.OriginalFontName ?? font.Name;
        if (requested is null || !requested.StartsWith("Segoe UI", StringComparison.OrdinalIgnoreCase)
            || requested.Contains("Symbol", StringComparison.OrdinalIgnoreCase)
            || requested.Contains("Emoji", StringComparison.OrdinalIgnoreCase))
        {
            return font;
        }

        // The weight variants are separate families in Segoe UI and styles in Selawik.
        FontStyle style = font.Style;
        if (requested.Contains("Semibold", StringComparison.OrdinalIgnoreCase) || requested.Contains("Bold", StringComparison.OrdinalIgnoreCase))
        {
            style |= FontStyle.Bold;
        }

        Font substitute = new Font(selawik, font.Size, style, font.Unit, font.GdiCharSet, font.GdiVerticalFont).CopyTextSettings(font);
        substitute.OriginalFontName = requested;
        return substitute;
    }

    /// <summary>Whether <see cref="Drawing.Font.Weight"/>, LetterSpacing or LineHeight is set on a font.</summary>
    internal static bool HasTextSettings(Font font)
        => font.ShouldSerializeWeight() || font.ShouldSerializeLetterSpacing() || font.ShouldSerializeLineHeight();

    /// <summary>
    ///  The line spacing of the font itself, whatever its <see cref="Drawing.Font.LineHeight"/>:
    ///  <see cref="Drawing.Font.Height"/> when that is not set.
    /// </summary>
    internal static int GetOwnHeight(Font font)
    {
        if (!font.ShouldSerializeLineHeight())
        {
            return font.Height;
        }

        FontFamily family = font.FontFamily;
        return (int)Math.Ceiling(font.SizeInPoints * 96f / 72f * family.GetLineSpacing(font.Style) / Math.Max(1, family.GetEmHeight(font.Style)));
    }

    /// <summary>
    ///  The distance from the top of a line to the baseline and the descent below it, for an em size in pixels. With a
    ///  <see cref="Drawing.Font.LineHeight"/> the text is centered in the line, as it is drawn.
    /// </summary>
    internal static (float Ascent, float Descent) GetLineMetrics(Font font, float emPixels)
    {
        FontFamily family = font.FontFamily;
        FontStyle style = font.Style;
        float scale = emPixels / Math.Max(1, family.GetEmHeight(style));
        float ascent = family.GetCellAscent(style) * scale;
        float descent = family.GetCellDescent(style) * scale;
        return (font.ShouldSerializeLineHeight() ? ascent + (((font.LineHeight * emPixels) - ascent - descent) / 2) : ascent, descent);
    }

    private static bool IsInstalled(string family)
    {
        using InstalledFontCollection installed = new();
        return installed.Families.Any(f => string.Equals(f.Name, family, StringComparison.OrdinalIgnoreCase));
    }

    private static unsafe FontFamily? LoadSelawik()
    {
        try
        {
            PrivateFontCollection collection = new();
            foreach (string file in (ReadOnlySpan<string>)["selawk.ttf", "selawkb.ttf"])
            {
                using Stream? stream = typeof(NTFonts).Assembly.GetManifestResourceStream($"System.Windows.Forms.Fonts.{file}");
                if (stream is null)
                {
                    continue;
                }

                byte[] data = new byte[stream.Length];
                stream.ReadExactly(data);
                fixed (byte* p = data)
                {
                    // The collection copies the data (SDM is fully managed).
                    collection.AddMemoryFont((IntPtr)p, data.Length);
                }
            }

            s_collection = collection;
            return collection.Families.Length > 0 ? collection.Families[0] : null;
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            Debug.WriteLine($"WinForms-NT: Selawik could not be loaded: {ex.Message}");
            return null;
        }
    }
}
