// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.Platform.Win32;

/// <summary>
///  The window region of a surface whose transparent pixels must be cut out without a layered window (a window that
///  hosts a native child, such as the WebView2 view, cannot use UpdateLayeredWindow: its children would not be drawn).
///  Each row keeps the span from its first to its last visible pixel (alpha above <see cref="Threshold"/>), which covers
///  the transparent margins and the rounded corners of the managed form chrome; consecutive rows with the same span are
///  merged into one rectangle.
/// </summary>
internal static class AlphaRegion
{
    /// <summary>Pixels with an alpha at or below this value are outside the region.</summary>
    public const uint Threshold = 0;

    /// <summary>Computes the region rectangles of a 32bpp ARGB image (<paramref name="stride"/> in pixels).</summary>
    public static unsafe List<Rectangle> Compute(uint* pixels, int width, int height, int stride)
    {
        List<Rectangle> rects = [];
        int runStart = -1;
        int runLeft = 0;
        int runRight = 0;
        for (int y = 0; y < height; y++)
        {
            uint* row = pixels + (long)y * stride;
            int left = 0;
            while (left < width && (row[left] >> 24) <= Threshold)
            {
                left++;
            }

            int right = width;
            while (right > left && (row[right - 1] >> 24) <= Threshold)
            {
                right--;
            }

            bool empty = left >= right;
            if (runStart >= 0 && (empty || left != runLeft || right != runRight))
            {
                rects.Add(Rectangle.FromLTRB(runLeft, runStart, runRight, y));
                runStart = -1;
            }

            if (!empty && runStart < 0)
            {
                runStart = y;
                runLeft = left;
                runRight = right;
            }
        }

        if (runStart >= 0)
        {
            rects.Add(Rectangle.FromLTRB(runLeft, runStart, runRight, height));
        }

        return rects;
    }

    /// <summary>Whether the region is the whole image (no window region is needed).</summary>
    public static bool IsFull(List<Rectangle> rects, Size size)
        => rects.Count == 1 && rects[0] == new Rectangle(Point.Empty, size);
}
