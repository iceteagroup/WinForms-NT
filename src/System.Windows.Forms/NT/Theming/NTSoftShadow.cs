// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace System.Windows.Forms;

/// <summary>
///  A soft shadow of a part (<c>"shadows"</c> in a theme): the blurred shape, moved by (<see cref="X"/>,
///  <see cref="Y"/>) logical pixels, outside the shape (a raised part) or, with <see cref="Inner"/>, inside it (an inset
///  one). <see cref="Blur"/> is the width of the fade, as in a CSS <c>box-shadow</c>.
/// </summary>
internal readonly record struct NTShadow(bool Inner, float X, float Y, float Blur, string Color)
{
    /// <summary>Parses <c>{ "inner": true, "x": 2, "y": 2, "blur": 4, "color": "@Shadow.Dark" }</c>.</summary>
    internal static NTShadow Parse(JsonElement json)
    {
        bool inner = false;
        float x = 0, y = 0, blur = 0;
        string color = string.Empty;
        foreach (JsonProperty p in json.EnumerateObject())
        {
            switch (p.Name.ToLowerInvariant())
            {
                case "inner":
                    inner = p.Value.GetBoolean();
                    break;
                case "x":
                    x = p.Value.GetSingle();
                    break;
                case "y":
                    y = p.Value.GetSingle();
                    break;
                case "blur":
                    blur = Math.Max(0, p.Value.GetSingle());
                    break;
                case "color":
                    color = p.Value.GetString() ?? string.Empty;
                    break;
                default:
                    throw new InvalidDataException($"Unknown shadow member '{p.Name}'.");
            }
        }

        return new NTShadow(inner, x, y, blur, color);
    }
}

/// <summary>
///  Draws <see cref="NTShadow"/> lists. The shadows of a rounded shape are computed once, in device pixels, as a small
///  bitmap whose middle row and column stretch to the size of the shape, and cached: drawing a part costs a few image
///  copies whatever its size.
/// </summary>
internal static class NTSoftShadow
{
    private const int MaxCached = 256;

    private readonly record struct Key(int Width, int Height, int Radius, bool Inner, string Shadows);

    // The bitmaps by shape and shadows. Thread static: every UI thread paints with its own.
    [ThreadStatic]
    private static Dictionary<Key, (Bitmap Image, int Pad, int CornerX, int CornerY)>? t_cache;

    /// <summary>
    ///  Draws the outer (or the <paramref name="inner"/>) shadows of the rounded rectangle <paramref name="shape"/>. An
    ///  ellipse is a rounded rectangle with a radius of half its size.
    /// </summary>
    internal static void Draw(Graphics g, NTThemeDefinition theme, IReadOnlyList<NTShadow> shadows, Rectangle shape, float radius, bool inner)
    {
        if (shape.Width <= 0 || shape.Height <= 0)
        {
            return;
        }

        NTPixelGrid grid = NTPixelGrid.Of(g);
        float scale = grid.Scale;
        Rectangle device = grid.ToDeviceByCenters(shape);
        if (device.Width <= 0 || device.Height <= 0 || scale <= 0)
        {
            return;
        }

        // The light comes from the same side in mirrored controls, whose painting is flipped afterwards.
        float direction = NTMirror.IsMirrored(g) ? -1 : 1;
        List<(float X, float Y, float Blur, Color Color)> resolved = [];
        foreach (NTShadow s in shadows)
        {
            if (s.Inner == inner && theme.ParseColor(s.Color) is { A: > 0 } color)
            {
                resolved.Add((s.X * scale * direction, s.Y * scale, s.Blur * scale, color));
            }
        }

        if (resolved.Count == 0)
        {
            return;
        }

        int r = (int)Math.Min(MathF.Round(Math.Max(0, radius) * scale), Math.Min(device.Width, device.Height) / 2);
        (Bitmap image, int pad, int cornerX, int cornerY) = GetImage(device.Size, r, resolved, inner);

        InterpolationMode interpolation = g.InterpolationMode;
        PixelOffsetMode pixelOffset = g.PixelOffsetMode;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        try
        {
            Rectangle target = Rectangle.Inflate(device, pad, pad);
            bool stretched = target.Width > image.Width && target.Height > image.Height;
            ReadOnlySpan<int> sx = [0, cornerX, image.Width - cornerX, image.Width];
            ReadOnlySpan<int> sy = [0, cornerY, image.Height - cornerY, image.Height];
            ReadOnlySpan<int> dx = [target.X, target.X + cornerX, target.Right - cornerX, target.Right];
            ReadOnlySpan<int> dy = [target.Y, target.Y + cornerY, target.Bottom - cornerY, target.Bottom];
            for (int row = 0; row < 3; row++)
            {
                for (int column = 0; column < 3; column++)
                {
                    if (stretched && row == 1 && column == 1)
                    {
                        // Stretched both ways: the middle has no shadow.
                        continue;
                    }

                    Rectangle source = Rectangle.FromLTRB(sx[column], sy[row], sx[column + 1], sy[row + 1]);
                    Rectangle destination = Rectangle.FromLTRB(dx[column], dy[row], dx[column + 1], dy[row + 1]);
                    if (source.Width > 0 && source.Height > 0 && destination.Width > 0 && destination.Height > 0)
                    {
                        g.DrawImage(image, grid.FromDevice(destination), source, GraphicsUnit.Pixel);
                    }
                }
            }
        }
        finally
        {
            g.InterpolationMode = interpolation;
            g.PixelOffsetMode = pixelOffset;
        }
    }

    private static (Bitmap Image, int Pad, int CornerX, int CornerY) GetImage(Size size, int radius, List<(float X, float Y, float Blur, Color Color)> shadows, bool inner)
    {
        float reach = 0;
        foreach ((float x, float y, float blur, _) in shadows)
        {
            reach = Math.Max(reach, Math.Max(Math.Abs(x), Math.Abs(y)) + blur);
        }

        // Past a corner (its radius, or the rounding the blur gives a square one) the shadow of an edge is constant.
        int extent = (int)MathF.Ceiling(reach) + 1;
        int corner = Math.Max(radius, extent) + extent;
        Size shape = new(Math.Min(size.Width, 2 * corner + 1), Math.Min(size.Height, 2 * corner + 1));
        Key key = new(shape.Width, shape.Height, radius, inner, string.Join(';', shadows));

        t_cache ??= [];
        if (t_cache.TryGetValue(key, out (Bitmap Image, int Pad, int CornerX, int CornerY) cached))
        {
            return cached;
        }

        if (t_cache.Count >= MaxCached)
        {
            foreach ((Bitmap old, _, _, _) in t_cache.Values)
            {
                old.Dispose();
            }

            t_cache.Clear();
        }

        int pad = inner ? 0 : extent;
        Bitmap image = Render(shape, pad, radius, shadows, inner);
        cached = (image, pad, (image.Width - 1) / 2, (image.Height - 1) / 2);
        t_cache[key] = cached;
        return cached;
    }

    private static Bitmap Render(Size shape, int pad, int radius, List<(float X, float Y, float Blur, Color Color)> shadows, bool inner)
    {
        int width = shape.Width + 2 * pad, height = shape.Height + 2 * pad;
        int[] pixels = new int[width * height];
        float halfWidth = shape.Width / 2f, halfHeight = shape.Height / 2f;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float px = x + 0.5f - pad - halfWidth, py = y + 0.5f - pad - halfHeight;

                // Outer shadows are left out under the shape, which may be translucent; inner ones are cut at its outline.
                float covered = Math.Clamp(0.5f - Distance(px, py, halfWidth, halfHeight, radius), 0, 1);
                float visible = inner ? covered : 1 - covered;
                if (visible <= 0)
                {
                    continue;
                }

                float a = 0, r = 0, g = 0, b = 0;   // premultiplied
                foreach ((float sx, float sy, float blur, Color color) in shadows)
                {
                    float soft = Math.Min(Math.Max(radius, blur), Math.Min(halfWidth, halfHeight));
                    float inside = Fade(Distance(px - sx, py - sy, halfWidth, halfHeight, soft), blur);
                    float alpha = (inner ? 1 - inside : inside) * visible * color.A / 255f;
                    a = alpha + a * (1 - alpha);
                    r = color.R * alpha + r * (1 - alpha);
                    g = color.G * alpha + g * (1 - alpha);
                    b = color.B * alpha + b * (1 - alpha);
                }

                if (a > 1 / 512f)
                {
                    pixels[y * width + x] = Color.FromArgb(Round(a * 255), Round(r / a), Round(g / a), Round(b / a)).ToArgb();
                }
            }
        }

        Bitmap image = new(width, height, PixelFormat.Format32bppArgb);
        BitmapData data = image.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < height; y++)
            {
                Marshal.Copy(pixels, y * width, data.Scan0 + y * data.Stride, width);
            }
        }
        finally
        {
            image.UnlockBits(data);
        }

        return image;

        static int Round(float value) => Math.Clamp((int)MathF.Round(value), 0, 255);
    }

    /// <summary>The distance to the outline of a rounded rectangle centered at the origin (negative inside).</summary>
    private static float Distance(float x, float y, float halfWidth, float halfHeight, float radius)
    {
        float dx = Math.Abs(x) - halfWidth + radius, dy = Math.Abs(y) - halfHeight + radius;
        float ox = Math.Max(dx, 0), oy = Math.Max(dy, 0);
        return MathF.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(dx, dy), 0) - radius;
    }

    /// <summary>The blurred edge: 1 at <paramref name="blur"/> inside the outline, 0 at <paramref name="blur"/> outside.</summary>
    private static float Fade(float distance, float blur)
    {
        // A smooth step close to a Gaussian of half the blur; at least a pixel wide (antialiasing).
        float t = Math.Clamp(0.5f - distance / (2 * Math.Max(blur, 0.5f)), 0, 1);
        return t * t * (3 - 2 * t);
    }
}
