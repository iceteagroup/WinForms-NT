// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms.VisualStyles;

namespace System.Windows.Forms;

/// <summary>
///  The managed theme engine that replaces uxtheme: it answers the DrawThemeBackground, GetThemePartSize,
///  GetThemeColor... calls of <see cref="VisualStyleRenderer"/> from the part styles of the current theme
///  (<see cref="NTTheme.Current"/>). It never fails: elements the theme does not describe get the "*" style.
/// </summary>
internal static class NTVisualStyles
{
    /// <summary>The HRESULT reported when the theme has no value for a property (E_PROP_ID_UNSUPPORTED).</summary>
    internal const int PropertyNotFound = unchecked((int)0x80070490);

    private static NTThemeDefinition Theme => NTTheme.Current;

    internal static NTPartStyle GetStyle(string className, int part, int state) => Theme.GetPart(className, part, state);

    internal static bool IsClassDefined(string className) => Theme.IsPartDefined(className, 0);

    internal static bool IsPartDefined(string className, int part) => part == 0 ? IsClassDefined(className) : Theme.IsPartDefined(className, part);

    internal static void DrawBackground(Graphics g, string className, int part, int state, Rectangle bounds, Rectangle? clip = null)
    {
        NTPartStyle style = GetStyle(className, part, state);
        if (clip is { } c)
        {
            GraphicsState saved = g.Save();
            g.IntersectClip(c);
            NTThemePainter.Draw(g, Theme, style, bounds);
            g.Restore(saved);
        }
        else
        {
            NTThemePainter.Draw(g, Theme, style, bounds);
        }
    }

    /// <summary>
    ///  Whether the theme gives an optional part a look of its own (a <c>fill</c>): the rows of list boxes and data grids,
    ///  the month calendar and the tool strip, which are plain rectangles in the system colors otherwise.
    /// </summary>
    internal static bool IsStyled(string className, int part, int state = 0)
        => Application.RenderWithVisualStyles && Theme.IsPartDefined(className, part) && GetStyle(className, part, state).Fill is not null;

    /// <summary>
    ///  Draws one cell of a part that spans several cells of a row: the shape has no end at the sides where the next cell
    ///  belongs to it.
    /// </summary>
    internal static void DrawCellOfRow(Graphics g, string className, int part, int state, Rectangle cell, bool joinsLeft, bool joinsRight)
    {
        const int Beyond = 32;   // (more than the radius and the reach of the shadows)
        int left = joinsLeft ? Beyond : 0;
        int right = joinsRight ? Beyond : 0;
        DrawBackground(g, className, part, state, new Rectangle(cell.X - left, cell.Y, cell.Width + left + right, cell.Height), cell);
    }

    private static Padding ContentMargins(NTPartStyle style)
    {
        if (style.ContentMargins is { } margins)
        {
            return margins;
        }

        int border = style.EdgeStyle is { } edge and not NTEdgeStyle.Flat ? 2
            : string.IsNullOrEmpty(style.Border) ? 0 : style.BorderWidth ?? 1;
        return new Padding(border);
    }

    internal static Rectangle GetContentRectangle(string className, int part, int state, Rectangle bounds)
    {
        Padding m = ContentMargins(GetStyle(className, part, state));
        return new Rectangle(bounds.X + m.Left, bounds.Y + m.Top, Math.Max(0, bounds.Width - m.Horizontal), Math.Max(0, bounds.Height - m.Vertical));
    }

    internal static Rectangle GetBackgroundExtent(string className, int part, int state, Rectangle content)
    {
        Padding m = ContentMargins(GetStyle(className, part, state));
        return new Rectangle(content.X - m.Left, content.Y - m.Top, content.Width + m.Horizontal, content.Height + m.Vertical);
    }

    internal static Size GetPartSize(string className, int part, int state, Rectangle? bounds, ThemeSizeType type)
    {
        NTPartStyle style = GetStyle(className, part, state);
        if (style.Size is { } size)
        {
            if (type == ThemeSizeType.Draw && bounds is { } b && style.FixedSize != true)
            {
                return b.Size;
            }

            return size;
        }

        if (type == ThemeSizeType.Minimum)
        {
            Padding m = ContentMargins(style);
            return new Size(m.Horizontal, m.Vertical);
        }

        return bounds?.Size ?? Size.Empty;
    }

    internal static GraphicsPath? GetBackgroundPath(string className, int part, int state, Rectangle bounds)
    {
        NTPartStyle style = GetStyle(className, part, state);
        return NTThemePainter.GetShapePath(style, NTThemePainter.GetShapeBounds(style, bounds));
    }

    internal static bool IsPartiallyTransparent(string className, int part, int state)
    {
        NTPartStyle style = GetStyle(className, part, state);
        if (style.Shape is NTShape.None or NTShape.Ellipse or NTShape.PointerDown or NTShape.PointerLeft or NTShape.PointerRight or NTShape.PointerUp
            || style.Radius > 0 || style.Inset is not null || style.FixedSize == true || !string.IsNullOrEmpty(style.Image))
        {
            return true;
        }

        return Theme.ParseColor(style.Fill) is not { A: 255 };
    }

    internal static HitTestCode HitTest(string className, int part, int state, Rectangle bounds, Point point, HitTestOptions options)
    {
        if (!bounds.Contains(point))
        {
            return HitTestCode.Nowhere;
        }

        using GraphicsPath? path = GetBackgroundPath(className, part, state, bounds);
        if (path is not null && !path.IsVisible(point))
        {
            return HitTestCode.Nowhere;
        }

        if ((options & HitTestOptions.ResizingBorder) != 0)
        {
            Padding m = ContentMargins(GetStyle(className, part, state));
            bool left = point.X < bounds.X + Math.Max(1, m.Left);
            bool right = point.X >= bounds.Right - Math.Max(1, m.Right);
            bool top = point.Y < bounds.Y + Math.Max(1, m.Top);
            bool bottom = point.Y >= bounds.Bottom - Math.Max(1, m.Bottom);
            return (left, right, top, bottom) switch
            {
                (true, _, true, _) => HitTestCode.TopLeft,
                (_, true, true, _) => HitTestCode.TopRight,
                (true, _, _, true) => HitTestCode.BottomLeft,
                (_, true, _, true) => HitTestCode.BottomRight,
                (true, _, _, _) => HitTestCode.Left,
                (_, true, _, _) => HitTestCode.Right,
                (_, _, true, _) => HitTestCode.Top,
                (_, _, _, true) => HitTestCode.Bottom,
                _ => HitTestCode.Client,
            };
        }

        return HitTestCode.Client;
    }

    // -------------------------------------------------------------------------------------------------------------
    // Properties
    // -------------------------------------------------------------------------------------------------------------

    internal static Color? GetColor(string className, int part, int state, ColorProperty property)
    {
        NTPartStyle style = GetStyle(className, part, state);
        string? value = style.GetProperty(property.ToString()) ?? property switch
        {
            ColorProperty.FillColor => style.Fill,
            ColorProperty.BorderColor => style.Border,
            ColorProperty.TextColor => style.TextColor,
            ColorProperty.GlyphTextColor => style.GlyphColor,
            ColorProperty.GradientColor1 => style.Fill,
            ColorProperty.GradientColor2 => style.FillEnd,
            _ => null,
        };

        return Theme.ParseColor(value);
    }

    internal static int? GetInteger(string className, int part, int state, IntegerProperty property)
    {
        NTPartStyle style = GetStyle(className, part, state);
        if (style.GetProperty(property.ToString()) is { } text && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
        {
            return value;
        }

        return property switch
        {
            IntegerProperty.BorderSize => style.Border is null ? null : style.BorderWidth ?? 1,
            IntegerProperty.RoundCornerWidth or IntegerProperty.RoundCornerHeight => style.Radius,
            IntegerProperty.Width => style.Size?.Width,
            IntegerProperty.Height => style.Size?.Height,
            IntegerProperty.ImageCount => string.IsNullOrEmpty(style.Image) ? null : 1,
            _ => null,
        };
    }

    internal static bool? GetBoolean(string className, int part, int state, BooleanProperty property)
    {
        NTPartStyle style = GetStyle(className, part, state);
        if (style.GetProperty(property.ToString()) is { } text && bool.TryParse(text, out bool value))
        {
            return value;
        }

        return property switch
        {
            BooleanProperty.Transparent or BooleanProperty.BackgroundFill => IsPartiallyTransparent(className, part, state) == (property == BooleanProperty.Transparent),
            BooleanProperty.BorderOnly => style.Fill is null && style.Border is not null,
            BooleanProperty.GlyphOnly => style.Glyph is not null && style.Fill is null && style.Border is null,
            _ => null,
        };
    }

    internal static int? GetEnumValue(string className, int part, int state, EnumProperty property)
    {
        NTPartStyle style = GetStyle(className, part, state);
        string? text = style.GetProperty(property.ToString());
        if (text is not null)
        {
            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number))
            {
                return number;
            }

            Type? enumType = property switch
            {
                EnumProperty.BackgroundType => typeof(BackgroundType),
                EnumProperty.BorderType => typeof(BorderType),
                EnumProperty.FillType => typeof(FillType),
                EnumProperty.SizingType => typeof(SizingType),
                EnumProperty.HorizontalAlignment => typeof(HorizontalAlign),
                EnumProperty.ContentAlignment => typeof(VisualStyles.ContentAlignment),
                EnumProperty.VerticalAlignment => typeof(VerticalAlignment),
                EnumProperty.OffsetType => typeof(OffsetType),
                EnumProperty.IconEffect => typeof(IconEffect),
                EnumProperty.TextShadowType => typeof(TextShadowType),
                EnumProperty.ImageLayout => typeof(ImageOrientation),
                EnumProperty.GlyphType => typeof(GlyphType),
                EnumProperty.ImageSelectType => typeof(ImageSelectType),
                EnumProperty.GlyphFontSizingType => typeof(GlyphFontSizingType),
                EnumProperty.TrueSizeScalingType => typeof(TrueSizeScalingType),
                _ => null,
            };

            if (enumType is not null && Enum.TryParse(enumType, text, ignoreCase: true, out object? parsed))
            {
                return Convert.ToInt32(parsed, CultureInfo.InvariantCulture);
            }
        }

        return property switch
        {
            EnumProperty.BackgroundType => !string.IsNullOrEmpty(style.Image) ? (int)BackgroundType.ImageFile : style.Shape == NTShape.None ? (int)BackgroundType.None : (int)BackgroundType.BorderFill,
            EnumProperty.BorderType => (int)(style.Radius > 0 ? BorderType.RoundedRectangle : style.Shape == NTShape.Ellipse ? BorderType.Ellipse : BorderType.Rectangle),
            EnumProperty.FillType => (int)(style.FillEnd is not null ? FillType.VerticalGradient : FillType.Solid),
            EnumProperty.SizingType => (int)SizingType.Stretch,
            EnumProperty.GlyphType => (int)(style.Glyph is null or NTGlyph.None ? GlyphType.None : GlyphType.ImageGlyph),
            _ => null,
        };
    }

    internal static Padding? GetMargins(string className, int part, int state, MarginProperty property)
    {
        NTPartStyle style = GetStyle(className, part, state);
        if (NTPartStyle.ParsePadding(style.GetProperty(property.ToString())) is { } margins)
        {
            return margins;
        }

        return property switch
        {
            MarginProperty.ContentMargins => ContentMargins(style),
            MarginProperty.SizingMargins => style.ImageMargins ?? Padding.Empty,
            _ => null,
        };
    }

    internal static Point? GetPoint(string className, int part, int state, PointProperty property)
    {
        NTPartStyle style = GetStyle(className, part, state);
        if (style.GetProperty(property.ToString()) is { } text)
        {
            string[] values = text.Split(',');
            if (values.Length == 2
                && int.TryParse(values[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int x)
                && int.TryParse(values[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int y))
            {
                return new Point(x, y);
            }
        }

        return property == PointProperty.MinSize && style.Size is { } size ? new Point(size.Width, size.Height) : null;
    }

    internal static string? GetString(string className, int part, int state, string property)
        => GetStyle(className, part, state).GetProperty(property);

    /// <summary>The font of an element ("fonts": { "GlyphFont": "Segoe UI, 9" }), or the default font.</summary>
    internal static Font? GetFont(string className, int part, int state, FontProperty property)
    {
        if (GetStyle(className, part, state).GetProperty(property.ToString()) is { } text)
        {
            try
            {
                return (Font?)new FontConverter().ConvertFromInvariantString(text);
            }
            catch (Exception ex) when (ex is ArgumentException or FormatException or NotSupportedException)
            {
            }
        }

        return null;
    }

    // -------------------------------------------------------------------------------------------------------------
    // Text
    // -------------------------------------------------------------------------------------------------------------

    internal static Color GetTextColor(string className, int part, int state, bool disabled)
    {
        if (disabled)
        {
            return Theme.GetColor("GrayText", Color.Gray);
        }

        return GetColor(className, part, state, ColorProperty.TextColor) ?? Theme.GetColor("ControlText", Color.Black);
    }

    internal static Font GetTextFont(string className, int part, int state)
        => GetFont(className, part, state, FontProperty.GlyphFont) ?? Control.DefaultFont;

    internal static void DrawText(Graphics g, string className, int part, int state, Rectangle bounds, string text, bool disabled, TextFormatFlags flags)
        => TextRenderer.DrawText(g, text, GetTextFont(className, part, state), bounds, GetTextColor(className, part, state, disabled), flags);

    internal static Rectangle GetTextExtent(Graphics g, string className, int part, int state, Rectangle? bounds, string text, TextFormatFlags flags)
    {
        Font font = GetTextFont(className, part, state);
        Size size = bounds is { } b
            ? TextRenderer.MeasureText(g, text, font, b.Size, flags)
            : TextRenderer.MeasureText(g, text, font, new Size(int.MaxValue, int.MaxValue), flags);
        Point origin = bounds?.Location ?? Point.Empty;
        return new Rectangle(origin, size);
    }
}
