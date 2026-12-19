// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Drawing2D;

namespace AllControls;

/// <summary>The icons of the sample, drawn in code (no image files): ImageLists of 16 and 32 pixels with the same keys.</summary>
public static class Icons
{
    /// <summary>The keys of the icons, with their colors and glyphs.</summary>
    public static readonly (string Key, Color Color, string Glyph)[] All =
    [
        ("folder", Color.FromArgb(232, 176, 52), "folder"),
        ("folder-open", Color.FromArgb(240, 196, 84), "folder"),
        ("file", Color.FromArgb(120, 130, 150), "page"),
        ("doc", Color.FromArgb(43, 101, 196), "W"),
        ("sheet", Color.FromArgb(32, 140, 72), "X"),
        ("image", Color.FromArgb(178, 64, 160), "▲"),
        ("music", Color.FromArgb(226, 84, 66), "♪"),
        ("video", Color.FromArgb(214, 52, 98), "▶"),
        ("user", Color.FromArgb(0, 120, 212), "person"),
        ("users", Color.FromArgb(0, 99, 177), "person"),
        ("gear", Color.FromArgb(96, 96, 112), "⚙"),
        ("mail", Color.FromArgb(0, 150, 160), "@"),
        ("chart", Color.FromArgb(40, 160, 100), "bars"),
        ("star", Color.FromArgb(240, 160, 0), "★"),
        ("lock", Color.FromArgb(150, 110, 60), "lock"),
        ("calendar", Color.FromArgb(200, 60, 60), "31"),
        ("globe", Color.FromArgb(30, 130, 200), "◍"),
        ("box", Color.FromArgb(150, 100, 60), "■"),
        ("flag", Color.FromArgb(220, 60, 40), "⚑"),
        ("check", Color.FromArgb(30, 150, 80), "✓"),
    ];

    private static ImageList? s_small;
    private static ImageList? s_large;

    /// <summary>16 × 16 icons.</summary>
    public static ImageList Small => s_small ??= Create(16);

    /// <summary>32 × 32 icons.</summary>
    public static ImageList Large => s_large ??= Create(32);

    public static int IndexOf(string key) => Array.FindIndex(All, i => i.Key == key);

    private static ImageList Create(int size)
    {
        ImageList list = new() { ImageSize = new Size(size, size), ColorDepth = ColorDepth.Depth32Bit };
        foreach ((string key, Color color, string glyph) in All)
        {
            list.Images.Add(key, Draw(size, color, glyph));
        }

        return list;
    }

    /// <summary>One icon: a colored rounded tile with a glyph, or a folder, a page, a person, bars or a lock shape.</summary>
    public static Bitmap Draw(int size, Color color, string glyph)
    {
        Bitmap bitmap = new(size, size);
        using Graphics g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);
        float s = size / 16f;
        using SolidBrush fill = new(color);
        using SolidBrush white = new(Color.White);
        switch (glyph)
        {
            case "folder":
                g.FillRectangle(fill, 1 * s, 3 * s, 6 * s, 3 * s);
                g.FillRectangle(fill, 1 * s, 4.5f * s, 14 * s, 9.5f * s);
                using (SolidBrush light = new(Color.FromArgb(70, Color.White)))
                {
                    g.FillRectangle(light, 1 * s, 6 * s, 14 * s, 2 * s);
                }

                break;
            case "page":
                g.FillPolygon(fill, [new PointF(3 * s, 1 * s), new PointF(10 * s, 1 * s), new PointF(13 * s, 4 * s), new PointF(13 * s, 15 * s), new PointF(3 * s, 15 * s)]);
                for (int i = 0; i < 4; i++)
                {
                    g.FillRectangle(white, 5 * s, (6 + i * 2.2f) * s, 6 * s, 0.9f * s);
                }

                break;
            case "person":
                g.FillEllipse(fill, 5 * s, 1 * s, 6 * s, 6 * s);
                g.FillPie(fill, 2 * s, 8 * s, 12 * s, 14 * s, 180, 180);
                break;
            case "bars":
                g.FillRectangle(fill, 2 * s, 9 * s, 3 * s, 6 * s);
                g.FillRectangle(fill, 6.5f * s, 5 * s, 3 * s, 10 * s);
                g.FillRectangle(fill, 11 * s, 2 * s, 3 * s, 13 * s);
                break;
            case "lock":
                using (Pen pen = new(color, 1.6f * s))
                {
                    g.DrawArc(pen, 4.5f * s, 1.5f * s, 7 * s, 8 * s, 180, 180);
                }

                g.FillRectangle(fill, 3 * s, 7 * s, 10 * s, 8 * s);
                break;
            default:
                using (GraphicsPath tile = RoundedRectangle(new RectangleF(0.5f * s, 0.5f * s, 15 * s, 15 * s), 3.5f * s))
                {
                    g.FillPath(fill, tile);
                }

                using (Font font = new(FontFamily.GenericSansSerif, (glyph.Length > 1 ? 6.5f : 8.5f) * s, FontStyle.Bold, GraphicsUnit.Pixel))
                using (StringFormat format = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(glyph, font, white, new RectangleF(0, 0.5f * s, size, size), format);
                }

                break;
        }

        return bitmap;
    }

    public static GraphicsPath RoundedRectangle(RectangleF r, float radius)
    {
        GraphicsPath path = new();
        float d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>A generated picture (a landscape: sky, sun, hills), for the PictureBox size modes and the printing page.</summary>
    public static Bitmap Landscape(int width, int height)
    {
        Bitmap bitmap = new(width, height);
        using Graphics g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (LinearGradientBrush sky = new(new Rectangle(0, 0, width, height), Color.FromArgb(70, 140, 220), Color.FromArgb(250, 210, 160), LinearGradientMode.Vertical))
        {
            g.FillRectangle(sky, 0, 0, width, height);
        }

        using (SolidBrush sun = new(Color.FromArgb(255, 240, 120)))
        {
            g.FillEllipse(sun, width * 0.68f, height * 0.16f, width * 0.16f, width * 0.16f);
        }

        Color[] hills = [Color.FromArgb(90, 150, 90), Color.FromArgb(60, 120, 70), Color.FromArgb(40, 90, 55)];
        for (int h = 0; h < hills.Length; h++)
        {
            using GraphicsPath path = new();
            List<PointF> points = [new(0, height)];
            for (int x = 0; x <= width; x += Math.Max(1, width / 40))
            {
                double y = height * (0.55 + h * 0.12) + Math.Sin(x / (double)width * Math.PI * (2 + h) + h) * height * 0.07;
                points.Add(new PointF(x, (float)y));
            }

            points.Add(new PointF(width, height));
            path.AddPolygon([.. points]);
            using SolidBrush brush = new(hills[h]);
            g.FillPath(brush, path);
        }

        using Pen frame = new(Color.FromArgb(60, 0, 0, 0));
        g.DrawRectangle(frame, 0, 0, width - 1, height - 1);
        return bitmap;
    }
}
