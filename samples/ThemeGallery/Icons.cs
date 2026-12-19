// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace ThemeGallery;

/// <summary>
///  16x16 icons drawn in code, in the style of most application icons: dark gray line art with a few colored parts,
///  on transparent pixels. Dark themes draw them adapted (docs/THEMES.md, "Icons on dark themes").
/// </summary>
internal static class Icons
{
    private static readonly Color s_ink = Color.FromArgb(66, 66, 66);
    private static readonly Color s_paper = Color.White;
    private static readonly Color s_folder = Color.FromArgb(232, 180, 76);
    private static readonly Color s_blue = Color.FromArgb(0, 103, 192);

    internal static Bitmap Document() => Draw(g =>
    {
        Polygon(g, s_paper, new(3, 1), new(10, 1), new(13, 4), new(13, 14), new(3, 14));
        Line(g, new(10, 1), new(10, 4), new(13, 4));
        Line(g, new(5, 7), new(11, 7));
        Line(g, new(5, 9), new(11, 9));
        Line(g, new(5, 11), new(9, 11));
    });

    internal static Bitmap Folder() => Draw(g =>
    {
        Polygon(g, s_folder, new(1, 3), new(6, 3), new(7, 5), new(14, 5), new(14, 13), new(1, 13));
        Line(g, new(1, 6), new(14, 6));
    });

    internal static Bitmap Save() => Draw(g =>
    {
        Polygon(g, Color.Transparent, new(2, 2), new(12, 2), new(14, 4), new(14, 14), new(2, 14));
        Polygon(g, s_paper, new(5, 2), new(11, 2), new(11, 6), new(5, 6));
        Polygon(g, Color.Transparent, new(4, 9), new(12, 9), new(12, 14), new(4, 14));
    });

    internal static Bitmap Copy() => Draw(g =>
    {
        Polygon(g, s_paper, new(1, 1), new(9, 1), new(9, 11), new(1, 11));
        Polygon(g, s_paper, new(6, 5), new(14, 5), new(14, 15), new(6, 15));
    });

    internal static Bitmap Mail() => Draw(g =>
    {
        Polygon(g, s_paper, new(1, 3), new(14, 3), new(14, 12), new(1, 12));
        Line(g, new(1, 3), new(7.5f, 8), new(14, 3));
    });

    internal static Bitmap Music() => Draw(g =>
    {
        Line(g, new(6, 12), new(6, 2), new(13, 1), new(13, 10));
        Line(g, new(6, 5), new(13, 4));
        using SolidBrush ink = new(s_ink);
        g.FillEllipse(ink, 2.5f, 10, 4, 3.5f);
        g.FillEllipse(ink, 9.5f, 8, 4, 3.5f);
    });

    internal static Bitmap Picture() => Draw(g =>
    {
        Polygon(g, s_paper, new(1, 2), new(14, 2), new(14, 13), new(1, 13));
        using (SolidBrush hill = new(Color.FromArgb(76, 160, 80)))
        {
            g.FillPolygon(hill, new PointF[] { new(2, 12.5f), new(6, 7), new(9, 10), new(11, 8), new(13.5f, 12.5f) });
        }

        using SolidBrush sun = new(Color.FromArgb(240, 170, 0));
        g.FillEllipse(sun, 9, 3.5f, 3, 3);
    });

    internal static Bitmap Star() => Draw(g =>
    {
        PointF[] star = new PointF[10];
        for (int i = 0; i < 10; i++)
        {
            double angle = (-90 + (36 * i)) * Math.PI / 180;
            float radius = i % 2 == 0 ? 6.5f : 2.8f;
            star[i] = new PointF(7.5f + (float)(radius * Math.Cos(angle)), 8 + (float)(radius * Math.Sin(angle)));
        }

        Polygon(g, Color.FromArgb(250, 200, 40), star);
    });

    internal static Bitmap Share() => Draw(g =>
    {
        Line(g, new(4, 8), new(11, 4));
        Line(g, new(4, 8), new(11, 12));
        using SolidBrush blue = new(s_blue);
        g.FillEllipse(blue, 1, 5.5f, 5, 5);
        g.FillEllipse(blue, 9.5f, 1.5f, 5, 5);
        g.FillEllipse(blue, 9.5f, 9.5f, 5, 5);
    });

    private static Bitmap Draw(Action<Graphics> draw)
    {
        Bitmap bitmap = new(16, 16, PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(bitmap);
        g.Clear(Color.Transparent);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        draw(g);
        return bitmap;
    }

    private static void Polygon(Graphics g, Color fill, params PointF[] points)
    {
        if (fill.A > 0)
        {
            using SolidBrush brush = new(fill);
            g.FillPolygon(brush, points);
        }

        using Pen pen = new(s_ink, 1f);
        g.DrawPolygon(pen, points);
    }

    private static void Line(Graphics g, params PointF[] points)
    {
        using Pen pen = new(s_ink, 1f);
        g.DrawLines(pen, points);
    }
}
