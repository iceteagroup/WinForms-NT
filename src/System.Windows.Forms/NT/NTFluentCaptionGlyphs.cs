// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;

namespace System.Windows.Forms;

/// <summary>
///  The caption button glyphs of Windows 11: ChromeMinimize (E921), ChromeMaximize (E922), ChromeRestore (E923) and
///  ChromeClose (E8BB) of Segoe Fluent Icons at 10 pixels (times the device scale), reproduced as coverage masks
///  computed here, on the device pixel grid, instead of strokes rasterized by SDM.
/// </summary>
/// <remarks>
///  <para>
///   The geometry was measured on Windows 11 at 100 % (docs/images/caption-glyphs-*.png): every glyph fills a 10 × 10
///   pixel box centered in its 46 pixel button and in the caption band including the top border; strokes are 1
///   pixel. Minimize is a 10 pixel line centered on the box, so at 100 % it straddles two rows at half coverage (as
///   Windows draws it). Maximize is the outline of the box with rounded corners of an outer radius of 1.5 pixels
///   (corner pixels at 55 % coverage). Close is two diagonals from corner to corner of the box, clipped to it: a full
///   pixel on the diagonal and about a quarter on each side. Anti-aliased SDM strokes of rounded rectangles came out
///   asymmetric (a blob at one corner, a missing pixel at another) and the X was 11 pixels wide.
///  </para>
///  <para>
///   At other scales the box is 10 × scale rounded to whole pixels and the strokes are 1 or 2 pixels
///   (<see cref="NTPixelGrid.StrokePixels"/>), so the glyphs stay sharp at 125, 150 and 175 % like the rest of the chrome.
///   The glyphs are not drawn from the Segoe Fluent Icons font even on Windows, where it is installed: SDM rasterizes
///   fonts without DirectWrite's rendering (the result would differ from Windows anyway), the font is not on other
///   systems and cannot be shipped, and these masks match the measured pixels at 100 %.
///  </para>
/// </remarks>
internal static class NTFluentCaptionGlyphs
{
    private const int Samples = 16;

    private static readonly Dictionary<(CaptionButton Button, int Size, int Stroke), float[]> s_masks = [];

    /// <summary>The outer corner radius of the maximize/restore squares, per 10 pixels of glyph.</summary>
    internal const float CornerRadius = 1.5f;

    /// <summary>
    ///  Draws the glyph of <paramref name="button"/>, <paramref name="size"/> logical pixels square (10 for windows),
    ///  centered in <paramref name="area"/> (device pixel boundaries).
    /// </summary>
    internal static void Draw(Graphics g, RectangleF area, CaptionButton button, Color color, int size)
    {
        if (button == CaptionButton.Help)
        {
            NTClassic.DrawCaptionGlyphCrisp(g, area, button, color, size, 1f, 0);
            return;
        }

        NTPixelGrid grid = NTPixelGrid.Of(g);
        (int n, int w) = GetGeometry(grid, size);
        float cx = (grid.ToDeviceX(area.Left) + grid.ToDeviceX(area.Right)) / 2f;
        float cy = (grid.ToDeviceY(area.Top) + grid.ToDeviceY(area.Bottom)) / 2f;
        float x0 = NTPixelGrid.Round(cx - n / 2f);
        float y0 = NTPixelGrid.Round(cy - n / 2f);
        float[] mask = GetMask(button, n, w);

        SmoothingMode smoothing = g.SmoothingMode;
        PixelOffsetMode offset = g.PixelOffsetMode;
        g.SmoothingMode = SmoothingMode.None;
        g.PixelOffsetMode = PixelOffsetMode.Default;
        using SolidBrush brush = new(color);
        for (int y = 0; y < n; y++)
        {
            // Runs of equal coverage as one fill.
            int x = 0;
            while (x < n)
            {
                float coverage = mask[y * n + x];
                int end = x + 1;
                while (end < n && mask[y * n + end] == coverage)
                {
                    end++;
                }

                int alpha = (int)MathF.Round(color.A * coverage);
                if (alpha > 0)
                {
                    brush.Color = Color.FromArgb(alpha, color);
                    grid.FillDevice(g, brush, new RectangleF(x0 + x, y0 + y, end - x, 1));
                }

                x = end;
            }
        }

        g.SmoothingMode = smoothing;
        g.PixelOffsetMode = offset;
    }

    /// <summary>The glyph box (device pixels) and the stroke (device pixels) at the scale of <paramref name="grid"/>.</summary>
    internal static (int Size, int Stroke) GetGeometry(NTPixelGrid grid, int size)
        => (Math.Max(3, (int)NTPixelGrid.Round(size * grid.Scale)), grid.StrokePixels(1f));

    /// <summary>The coverage (0 to 1) of the <paramref name="n"/> × <paramref name="n"/> pixels of a glyph, row by row.</summary>
    internal static float[] GetMask(CaptionButton button, int n, int w)
    {
        lock (s_masks)
        {
            if (!s_masks.TryGetValue((button, n, w), out float[]? mask))
            {
                mask = Compute(button, n, w);
                s_masks[(button, n, w)] = mask;
            }

            return mask;
        }
    }

    private static float[] Compute(CaptionButton button, int n, int w)
    {
        float[] mask = new float[n * n];
        float radius = CornerRadius * n / 10f;
        int d = Math.Max(w + 1, (int)NTPixelGrid.Round(n / 5f));   // restore: the offset of the back square
        int m = n - d;                                               // restore: the size of each square
        for (int py = 0; py < n; py++)
        {
            for (int px = 0; px < n; px++)
            {
                float coverage;
                if (button == CaptionButton.Close)
                {
                    // Distance of the pixel center to the nearer diagonal: a full pixel on the line and a quarter
                    // beside it at 1 pixel strokes, as measured on Windows (an exact 1 pixel band would give 91 % and
                    // 25 %, DirectWrite's contrast makes the line pixel solid).
                    float cxp = px + 0.5f, cyp = py + 0.5f;
                    float distance = Math.Min(Math.Abs(cxp - cyp), Math.Abs(cxp + cyp - n)) / MathF.Sqrt(2);
                    coverage = Math.Clamp(1 - Math.Max(0, distance - (w - 1) / 2f) * 1.06f, 0, 1);
                }
                else
                {
                    int inside = 0;
                    for (int sy = 0; sy < Samples; sy++)
                    {
                        float y = py + (sy + 0.5f) / Samples;
                        for (int sx = 0; sx < Samples; sx++)
                        {
                            float x = px + (sx + 0.5f) / Samples;
                            bool ink = button switch
                            {
                                CaptionButton.Minimize => Math.Abs(y - n / 2f) <= w / 2f,
                                CaptionButton.Maximize => InOutline(x, y, 0, 0, n, n, radius, w),
                                CaptionButton.Restore => InOutline(x, y, 0, d, m, n, radius, w)
                                    || (InOutline(x, y, d, 0, n, m, radius, w) && !InRounded(x, y, 0, d, m, n, radius)),
                                _ => false,
                            };
                            inside += ink ? 1 : 0;
                        }
                    }

                    coverage = inside / (float)(Samples * Samples);
                }

                // Nearly empty or full pixels are empty or full (the measured corners: 55 % at the corner pixel, its
                // neighbors solid, nothing inside), the rest snapped to 1/64 so that equal pixels form runs.
                coverage = coverage < 1 / 16f ? 0 : coverage > 15 / 16f ? 1 : coverage;
                mask[py * n + px] = MathF.Round(coverage * 64) / 64;
            }
        }

        return mask;
    }

    /// <summary>Whether a point is in the rounded rectangle (left, top, right, bottom, corner radius).</summary>
    private static bool InRounded(float x, float y, float left, float top, float right, float bottom, float radius)
    {
        if (x < left || x > right || y < top || y > bottom)
        {
            return false;
        }

        radius = Math.Min(radius, Math.Min(right - left, bottom - top) / 2);
        float nx = Math.Clamp(x, left + radius, right - radius);
        float ny = Math.Clamp(y, top + radius, bottom - radius);
        return (x - nx) * (x - nx) + (y - ny) * (y - ny) <= radius * radius;
    }

    /// <summary>Whether a point is in the outline, <paramref name="stroke"/> wide inside the rounded rectangle.</summary>
    private static bool InOutline(float x, float y, float left, float top, float right, float bottom, float radius, int stroke)
        => InRounded(x, y, left, top, right, bottom, radius)
            && !InRounded(x, y, left + stroke, top + stroke, right - stroke, bottom - stroke, Math.Max(0, radius - stroke));
}
