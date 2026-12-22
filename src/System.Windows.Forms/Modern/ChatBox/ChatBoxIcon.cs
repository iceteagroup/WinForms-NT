// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Svg;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace System.Windows.Forms;

/// <summary>
/// The icons of a <see cref="ChatBox"/>: SVG (markup, path data of 24 by 24 units, a file or a data URI), drawn as shapes
/// with <c>currentColor</c> in the color of the text, or an image file.
/// </summary>
internal static partial class ChatBoxIcon
{
    internal const string Attach = "<svg viewBox='0 0 24 24' fill='none' stroke='currentColor' stroke-width='1.8' stroke-linecap='round'><path d='M12 5v14M5 12h14'/></svg>";
    internal const string Send = "<svg viewBox='0 0 24 24' fill='none' stroke='currentColor' stroke-width='2.2' stroke-linecap='round' stroke-linejoin='round'><path d='M12 19V5M6 11l6-6 6 6'/></svg>";
    internal const string Stop = "<svg viewBox='0 0 16 16' fill='currentColor'><rect x='3' y='3' width='10' height='10' rx='1.5'/></svg>";
    internal const string Remove = "<svg viewBox='0 0 16 16' fill='none' stroke='currentColor' stroke-width='1.4' stroke-linecap='round'><path d='M5 5l6 6M11 5l-6 6'/></svg>";

    private static readonly ConcurrentDictionary<string, string> s_markup = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<(string Source, int Color), Image> s_images = new();

    [GeneratedRegex(@"^\s*[Mm][\s\d.,+\-eEMmLlHhVvCcSsQqTtAaZz]*$", RegexOptions.CultureInvariant)]
    private static partial Regex PathData();

    /// <summary>Whether there is something to draw; the control shows the text instead when not.</summary>
    internal static bool Exists(string source) => Get(source, Color.Black) is not null;

    /// <summary>The icon in a color, or null.</summary>
    internal static Image Get(string source, Color color)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            return null;
        }

        string markup = s_markup.GetOrAdd(source, ReadMarkup);
        if (markup.Length == 0)
        {
            return VisualPaint.ResolveImage(source) ?? WorkflowDraw.Icon(source);
        }

        // An icon without currentColor has colors of its own.
        bool tinted = markup.Contains("currentColor", StringComparison.OrdinalIgnoreCase);
        return s_images.GetOrAdd((source, tinted ? color.ToArgb() : 0), _ => Load(tinted
            ? markup.Replace("currentColor", string.Create(CultureInfo.InvariantCulture, $"rgba({color.R},{color.G},{color.B},{color.A / 255.0:0.###})"), StringComparison.OrdinalIgnoreCase)
            : markup));
    }

    private static Image Load(string markup)
    {
        try
        {
            return new SvgImage(Encoding.UTF8.GetBytes(markup));
        }
        catch (Exception e) when (e is ArgumentException or XmlException or InvalidOperationException or NotSupportedException)
        {
            // Not a valid document.
            return null;
        }
    }

    // The SVG document of a source, or an empty string when it is something else.
    private static string ReadMarkup(string source)
    {
        string s = source.Trim();
        try
        {
            if (s.StartsWith("data:image/svg", StringComparison.OrdinalIgnoreCase))
            {
                int comma = s.IndexOf(',');
                s = comma < 0 ? string.Empty
                    : s.AsSpan(0, comma).Contains(";base64", StringComparison.OrdinalIgnoreCase) ? Encoding.UTF8.GetString(Convert.FromBase64String(s[(comma + 1)..]))
                    : Uri.UnescapeDataString(s[(comma + 1)..]);
            }
            else if (PathData().IsMatch(s))
            {
                s = "<svg viewBox='0 0 24 24' fill='none' stroke='currentColor' stroke-width='1.8' stroke-linecap='round' stroke-linejoin='round'><path d='" + WebUtility.HtmlEncode(s) + "'/></svg>";
            }
            else if (!s.StartsWith('<'))
            {
                if (!s.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
                {
                    return string.Empty;
                }

                string path = Uri.TryCreate(s, UriKind.Absolute, out Uri uri) ? uri.IsFile ? uri.LocalPath : null : Path.Combine(AppContext.BaseDirectory, s);
                s = path is not null && File.Exists(path) ? File.ReadAllText(path) : string.Empty;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or ArgumentException or NotSupportedException)
        {
            return string.Empty;
        }

        int start = s.IndexOf("<svg", StringComparison.OrdinalIgnoreCase);
        return start >= 0 && !s.Contains("http://www.w3.org/2000/svg", StringComparison.Ordinal) ? s.Insert(start + 4, " xmlns='http://www.w3.org/2000/svg'") : s;
    }

    /// <summary>Draws an icon. Returns false when there is none.</summary>
    internal static bool Draw(Graphics g, string source, RectangleF bounds, Color color)
    {
        if (Get(source, color) is not { } image)
        {
            return false;
        }

        WorkflowDraw.DrawImage(g, image, bounds);
        return true;
    }

    /// <summary>A sheet with a folded corner.</summary>
    internal static void Document(Graphics g, Color color, RectangleF r, float width = 1.2f)
    {
        using Pen pen = WorkflowDraw.GlyphPen(color, width);
        float s = Math.Min(r.Width, r.Height), w = s * 0.76f, fold = s * 0.26f;
        float x = r.X + ((r.Width - w) / 2), y = r.Y + ((r.Height - s) / 2);
        g.DrawLines(pen, [new PointF(x + w - fold, y), new PointF(x, y), new PointF(x, y + s), new PointF(x + w, y + s), new PointF(x + w, y + fold), new PointF(x + w - fold, y), new PointF(x + w - fold, y + fold), new PointF(x + w, y + fold)]);
    }

    internal static void Progress(Graphics g, RectangleF bounds, double value, Color track, Color bar, bool mirrored)
    {
        WorkflowDraw.Fill(g, track, bounds, bounds.Height / 2);
        if (value > 0)
        {
            float width = Math.Max(bounds.Height, (float)(bounds.Width * value));
            WorkflowDraw.Fill(g, bar, new RectangleF(mirrored ? bounds.Right - width : bounds.X, bounds.Y, width, bounds.Height), bounds.Height / 2);
        }
    }

    /// <summary>Draws a picture over the whole of a rounded area.</summary>
    internal static void Picture(Graphics g, Image image, Rectangle bounds, float radius)
    {
        GraphicsState saved = g.Save();
        using GraphicsPath path = WorkflowDraw.RoundRect(bounds, radius);
        g.SetClip(path, CombineMode.Intersect);
        VisualPaint.DrawImage(g, image, bounds, cover: true);
        g.Restore(saved);
    }
}
