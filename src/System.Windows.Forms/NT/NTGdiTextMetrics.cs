// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Engine.Text.OpenType;
using System.Runtime.CompilerServices;

namespace System.Windows.Forms;

/// <summary>
///  The vertical text metrics of GDI (<c>TEXTMETRIC</c>) for a font: the ascent and the descent of a line in whole
///  pixels, as <see cref="TextRenderer"/> places text in Windows Forms. Segoe UI 9 pt is a line of 15 pixels with the
///  baseline 12 below its top, where the design metrics (12.95 + 3.01) give 16 and 13: a pixel too low.
/// </summary>
/// <remarks>
///  <para>
///   GDI takes the metrics from the <c>VDMX</c> table of the font at its size in whole pixels, and rounds the design
///   metrics (<c>usWinAscent</c>, <c>usWinDescent</c>) of fonts without one. The fonts that stand in for Windows' own on
///   other systems (Selawik, Liberation) have no such table, so the metrics of the fonts they replace are here, as measured
///   on Windows Server 2025 (<c>NativeReferenceTests.FontMetrics_OfGdi</c>).
///  </para>
/// </remarks>
internal sealed class NTGdiTextMetrics
{
    // Ascent/descent at 8, 9, 10... 96 pixels per em.
    private const int FirstSize = 8;

    private const string SegoeUI =
        "9/2 10/2 10/2 11/2 12/3 14/3 15/4 16/4 17/4 18/5 20/5 20/5 23/5 24/6 24/6 25/6 26/6 28/7 29/7 30/7 31/7 "
        + "32/8 33/8 34/8 36/9 36/9 37/9 38/9 39/9 40/10 41/10 42/10 43/11 44/11 46/11 47/12 48/12 49/12 50/12 "
        + "50/12 52/13 53/13 54/13 55/13 56/14 57/14 58/14 60/14 60/14 61/15 62/15 63/15 65/16 66/16 68/16 69/16 "
        + "69/17 70/17 71/17 72/17 73/18 74/18 75/18 76/18 77/19 79/19 80/19 81/19 81/20 82/20 84/20 85/20 86/20 "
        + "87/21 88/21 89/21 90/22 91/22 92/22 94/22 94/22 95/23 97/23 97/23 99/24 100/24 101/24 102/25 103/25";

    private const string Arial =
        "8/2 9/3 10/3 11/3 12/3 13/3 13/3 14/3 15/3 15/4 17/4 18/4 19/4 19/5 20/5 21/5 21/6 23/5 25/6 26/6 26/6 "
        + "27/6 28/7 28/7 29/7 31/7 32/7 32/8 33/8 34/8 34/9 35/9 36/9 38/9 38/9 39/10 40/10 40/10 42/10 43/10 "
        + "45/10 45/11 46/11 47/11 48/12 48/12 49/12 51/12 52/13 52/13 53/13 53/13 54/13 55/13 56/13 57/14 58/14 "
        + "59/14 60/14 60/15 61/15 62/15 63/16 64/16 65/16 66/16 66/16 67/16 68/16 70/17 70/17 71/17 72/17 73/18 "
        + "73/18 74/18 75/19 77/19 77/19 78/19 79/20 80/20 80/19 81/20 83/20 84/20 84/20 85/21 86/21";

    private const string MicrosoftSansSerif =
        "7/2 10/2 11/2 11/2 13/2 13/3 14/3 15/3 16/4 16/4 18/4 19/5 20/5 20/5 21/5 23/6 23/6 24/5 25/5 26/5 26/6 "
        + "27/6 29/7 29/6 29/8 31/7 32/7 32/7 33/7 35/7 36/8 36/8 37/9 38/9 39/9 41/10 42/10 42/10 43/10 44/10 "
        + "44/11 46/11 47/11 48/11 48/11 49/12 51/12 51/12 52/12 53/12 54/13 54/13 56/13 57/13 58/13 58/14 59/14 "
        + "60/14 61/14 62/14 63/15 64/15 64/15 66/15 67/15 67/16 69/16 69/16 70/16 71/16 72/17 73/17 74/17 75/17 "
        + "76/17 77/18 77/18 78/18 79/18 80/18 82/19 82/19 83/19 83/19 85/19 85/20 87/20 88/20 88/20";

    private const string TimesNewRoman =
        "8/2 10/2 10/2 11/3 12/3 12/3 13/3 13/4 15/4 15/4 16/4 16/5 17/5 18/5 20/5 20/6 21/6 23/6 23/6 24/7 26/7 "
        + "26/7 27/7 28/7 28/8 29/8 31/8 32/8 32/9 33/9 34/9 34/9 36/10 37/10 38/10 39/10 40/11 41/11 42/11 42/11 "
        + "43/12 44/12 45/12 45/12 47/13 48/13 48/13 49/13 50/14 51/14 53/14 53/14 54/14 54/15 55/15 56/15 58/15 "
        + "58/16 59/16 60/16 61/16 61/17 63/17 64/17 64/17 65/18 66/18 67/18 68/18 69/19 70/19 71/19 71/19 72/20 "
        + "74/20 74/20 75/20 76/21 77/21 77/21 79/21 80/21 81/22 81/22 82/22 83/22 84/23 85/23 86/23";

    private static readonly Lazy<(int, int)[]> s_segoeUI = new(() => Parse(SegoeUI));
    private static readonly Lazy<(int, int)[]> s_arial = new(() => Parse(Arial));
    private static readonly Lazy<(int, int)[]> s_microsoftSansSerif = new(() => Parse(MicrosoftSansSerif));
    private static readonly Lazy<(int, int)[]> s_timesNewRoman = new(() => Parse(TimesNewRoman));

    // Fonts do not change: the metrics live as long as the font.
    private static readonly ConditionalWeakTable<Font, NTGdiTextMetrics> s_cache = new();

    private NTGdiTextMetrics(Font font)
    {
        FontFamily family = font.FontFamily;
        FontStyle style = font.Style;
        EmPixels = font.SizeInPoints * 96f / 72f;
        float scale = EmPixels / Math.Max(1, family.GetEmHeight(style));
        float cellAscent = family.GetCellAscent(style) * scale;
        float cellDescent = family.GetCellDescent(style) * scale;
        ReadOnlySpan<byte> vdmx = family.GetLayoutFace(style).Face.GetTable(Tags.Vdmx);
        HasVdmxPlacement = !vdmx.IsEmpty || family.Name is "Liberation Sans" or "Arimo";

        // Windows Forms asks GDI for the size rounded up to whole pixels (16 pt is 21.33: 22).
        int size = Math.Max(1, (int)MathF.Ceiling(EmPixels - 0.001f));
        if (!TryGetVdmx(vdmx, size, out int ascent, out int descent) && !TryGetKnown(font, size, out ascent, out descent))
        {
            float whole = size / (float)Math.Max(1, family.GetEmHeight(style));
            ascent = (int)MathF.Round(family.GetCellAscent(style) * whole, MidpointRounding.AwayFromZero);
            descent = (int)MathF.Round(family.GetCellDescent(style) * whole, MidpointRounding.AwayFromZero);
        }

        Ascent = ascent;
        Height = Math.Max(1, ascent + descent);

        // The lines of the engine are as high as GDI's; it centers the font's own ascent + descent in them.
        LineFont = font.With(
            font.ShouldSerializeWeight() ? font.Weight : 0,
            font.LetterSpacing,
            Height / EmPixels);
        EngineBaselineOffset = ascent - (int)(HasVdmxPlacement ? MathF.Ceiling(cellAscent) : MathF.Round(cellAscent));
        LayoutAscent = cellAscent + ((Height - (cellAscent + cellDescent)) / 2);
    }

    /// <summary>The em size in pixels at 96 DPI.</summary>
    internal float EmPixels { get; }

    /// <summary>The pixels from the top of a line to its baseline (<c>tmAscent</c>).</summary>
    internal int Ascent { get; }

    /// <summary>The height of a line in pixels (<c>tmHeight</c>).</summary>
    internal int Height { get; }

    /// <summary>The font with lines of <see cref="Height"/>, to lay out and draw the text with.</summary>
    internal Font LineFont { get; }

    /// <summary>The distance from the top of a line to the baseline in the layout of <see cref="LineFont"/>.</summary>
    internal float LayoutAscent { get; }

    /// <summary>
    ///  The pixels from the baseline of a line drawn by the engine at the same top (the text boxes, which do not use
    ///  TextRenderer) to GDI's: -1 for Segoe UI 9 pt.
    /// </summary>
    internal int EngineBaselineOffset { get; }

    /// <summary>
    ///  Whether grid-fitted text of the font starts its lines on whole pixels, the baseline the rounded-up ascent below
    ///  (SDM's <c>TextLayout</c>), instead of rounding the baseline itself.
    /// </summary>
    internal bool HasVdmxPlacement { get; }

    /// <summary>
    ///  The metrics to place text of <paramref name="font"/> with, or null when the text is not placed like GDI's: a font
    ///  with a <see cref="Font.LineHeight"/> of its own, or a <see cref="Graphics"/> that is not at 96 DPI (printers).
    /// </summary>
    internal static NTGdiTextMetrics? For(Font font, Graphics? g)
    {
        if (font.ShouldSerializeLineHeight() || font.SizeInPoints <= 0)
        {
            return null;
        }

        NTGdiTextMetrics metrics = s_cache.GetValue(font, static f => new NTGdiTextMetrics(f));
        if (g is not null && MathF.Abs(metrics.LineFont.GetHeight(g) - metrics.Height) > 0.02f * metrics.Height)
        {
            return null;
        }

        return metrics;
    }

    /// <summary>
    ///  The top of <paramref name="lines"/> lines in a box, as GDI's DrawText (one line, DT_SINGLELINE) and Windows Forms
    ///  (other text: from the top when it does not fit) align them. In pixels of the box, which has
    ///  <paramref name="scale"/> device pixels per unit.
    /// </summary>
    internal float AlignLines(float boxHeight, int lines, TextFormatFlags flags, float scale)
    {
        bool center = (flags & TextFormatFlags.VerticalCenter) != 0;
        if (!center && (flags & TextFormatFlags.Bottom) == 0)
        {
            return 0;
        }

        float height = lines * Height;
        bool singleLine = (flags & TextFormatFlags.SingleLine) != 0;
        if (!singleLine && height > boxHeight)
        {
            return 0;
        }

        if (!center)
        {
            return boxHeight - height;
        }

        float top = singleLine
            ? MathF.Truncate((boxHeight - height) * scale / 2)
            : MathF.Floor(boxHeight * scale / 2) - MathF.Floor(height * scale / 2);
        return top / scale;
    }

    private static bool TryGetKnown(Font font, int size, out int ascent, out int descent)
    {
        string requested = font.OriginalFontName ?? font.Name;
        FontFamily family = font.FontFamily;
        FontStyle style = font.Style;
        (int, int)[]? table =
            requested.Equals("Microsoft Sans Serif", StringComparison.OrdinalIgnoreCase) ? s_microsoftSansSerif.Value
            : family.Name switch
            {
                "Liberation Sans" or "Arimo" or "Arial" => s_arial.Value,
                "Liberation Serif" or "Tinos" or "Times New Roman" => s_timesNewRoman.Value,

                // Every weight of Segoe UI has the same metrics; Segoe UI Symbol, Emoji and Variable have others.
                string name when (name == "Selawik" || name.StartsWith("Segoe UI", StringComparison.OrdinalIgnoreCase))
                    && (family.GetEmHeight(style), family.GetCellAscent(style), family.GetCellDescent(style)) == (2048, 2210, 514) => s_segoeUI.Value,
                _ => null,
            };
        if (table is null || size < FirstSize || size - FirstSize >= table.Length)
        {
            ascent = descent = 0;
            return false;
        }

        (ascent, descent) = table[size - FirstSize];
        return true;
    }

    private static (int, int)[] Parse(string table)
        => [.. table.Split(' ').Select(static entry =>
        {
            int slash = entry.IndexOf('/');
            return (int.Parse(entry.AsSpan(0, slash), provider: Globalization.CultureInfo.InvariantCulture),
                int.Parse(entry.AsSpan(slash + 1), provider: Globalization.CultureInfo.InvariantCulture));
        })];

    /// <summary>
    ///  Reads the ascent and the descent at a size from a <c>VDMX</c> table: the group of the first ratio that covers
    ///  square pixels (1:1, or the default 0:0). Like GDI, ratios with a <c>bCharSet</c> of 0 are not used (Tahoma: its
    ///  metrics are the rounded ones).
    /// </summary>
    internal static bool TryGetVdmx(ReadOnlySpan<byte> table, int size, out int ascent, out int descent)
    {
        ascent = descent = 0;
        if (table.Length < 6)
        {
            return false;
        }

        int ratios = BinaryPrimitives.ReadUInt16BigEndian(table[4..]);
        for (int i = 0; i < ratios && 6 + (ratios * 6) <= table.Length; i++)
        {
            ReadOnlySpan<byte> ratio = table.Slice(6 + (i * 4), 4);
            int x = ratio[1], yStart = ratio[2], yEnd = ratio[3];
            if (ratio[0] == 0 || !((x == 0 && yStart == 0 && yEnd == 0) || (x >= yStart && x <= yEnd)))
            {
                continue;
            }

            int offset = BinaryPrimitives.ReadUInt16BigEndian(table[(6 + (ratios * 4) + (i * 2))..]);
            if (offset + 4 > table.Length)
            {
                return false;
            }

            int records = BinaryPrimitives.ReadUInt16BigEndian(table[offset..]);
            for (int r = 0; r < records && offset + 4 + ((r + 1) * 6) <= table.Length; r++)
            {
                ReadOnlySpan<byte> record = table.Slice(offset + 4 + (r * 6), 6);
                if (BinaryPrimitives.ReadUInt16BigEndian(record) == size)
                {
                    ascent = BinaryPrimitives.ReadInt16BigEndian(record[2..]);
                    descent = -BinaryPrimitives.ReadInt16BigEndian(record[4..]);
                    return ascent + descent > 0;
                }
            }

            return false;
        }

        return false;
    }
}
