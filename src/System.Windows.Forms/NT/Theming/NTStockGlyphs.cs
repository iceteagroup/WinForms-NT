// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.CompilerServices;

namespace System.Windows.Forms;

/// <summary>
///  The stock symbols of the controls: the parts of the theme class <c>GLYPH</c>, by name (docs/THEMES.md, "Glyphs").
///  The values are the part numbers.
/// </summary>
internal enum NTStockGlyph
{
    None,

    // BindingNavigator
    MoveFirst,
    MovePrevious,
    MoveNext,
    MoveLast,
    AddNew,
    Delete,

    // PropertyGrid
    Alphabetical,
    Categorized,
    PropertyPages,
    Properties,
    Events,

    // PrintPreviewDialog
    Print,
    Zoom,
    OnePage,
    TwoPages,
    ThreePages,
    FourPages,
    SixPages,

    // Menus
    MenuCheck,
    MenuDot,
    MenuScrollUp,
    MenuScrollDown,
    SubmenuArrow,

    // Tool strips
    DropDownArrow,
    OverflowArrow,

    // The Flat and Popup combo boxes, the calendar
    ComboBoxArrow,
    CalendarArrow,

    // DataGridView, PictureBox, ErrorProvider
    RowCurrent,
    RowNew,
    RowEdited,
    Error,
    ImageError,
    ImageLoading,

    // The Details button of the error dialogs
    Expand,
    Collapse,
}

/// <summary>
///  NT: draws the stock symbols of the controls (<see cref="NTStockGlyph"/>) from the theme, instead of the 16 pixel
///  bitmaps and the solid triangles of Windows Forms.
/// </summary>
/// <remarks>
///  Properties such as <see cref="ToolStripItem.Image"/> or <see cref="PictureBox.ErrorImage"/> still return a bitmap of
///  the same size as before (<see cref="CreateImage"/>), so layout and application code do not change. The bitmap is
///  known here, with its copies: where a control draws it, <see cref="TryDraw"/> draws the symbol of the current theme
///  instead, in the text color and sharp at every scale. Images set by the application are not affected.
/// </remarks>
internal static class NTStockGlyphs
{
    internal const string ClassName = "GLYPH";

    /// <summary>The grid the symbols are designed on: the size of the bitmaps they replace.</summary>
    internal const int DesignSize = 16;

    private const int StateNormal = 1;
    private const int StateDisabled = 4;

    // What an application that draws the bitmap itself gets: dark line art (adapted by NTDarkIcons like any icon).
    private static readonly Color s_imageColor = Color.FromArgb(64, 64, 64);

    private sealed record Tag(NTStockGlyph Glyph, bool Mirrored);

    private static readonly ConditionalWeakTable<Image, Tag> s_images = [];

    /// <summary>The bitmap of a symbol, for the public image properties.</summary>
    internal static Bitmap CreateImage(NTStockGlyph glyph) => CreateImage(glyph, new Size(DesignSize, DesignSize));

    /// <inheritdoc cref="CreateImage(NTStockGlyph)"/>
    internal static Bitmap CreateImage(NTStockGlyph glyph, Size size)
    {
        Bitmap bitmap = new(size.Width, size.Height);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            Draw(g, glyph, new Rectangle(Point.Empty, size), s_imageColor);
        }

        s_images.Add(bitmap, new Tag(glyph, Mirrored: false));
        return bitmap;
    }

    /// <summary>
    ///  <paramref name="copy"/> is a (scaled, or <paramref name="mirrored"/>) copy of <paramref name="image"/>: when that
    ///  is the bitmap of a symbol, so is the copy.
    /// </summary>
    internal static void OnCopied(Image image, Image copy, bool mirrored = false)
    {
        if (!ReferenceEquals(image, copy) && s_images.TryGetValue(image, out Tag? tag))
        {
            s_images.AddOrUpdate(copy, tag with { Mirrored = tag.Mirrored ^ mirrored });
        }
    }

    /// <summary>The symbol <paramref name="image"/> is the bitmap of, or <see cref="NTStockGlyph.None"/>.</summary>
    internal static NTStockGlyph Find(Image? image)
        => image is not null && s_images.TryGetValue(image, out Tag? tag) ? tag.Glyph : NTStockGlyph.None;

    /// <summary>
    ///  Draws the symbol of the theme when <paramref name="image"/> is the bitmap of one; otherwise returns
    ///  <see langword="false"/> and the caller draws the image.
    /// </summary>
    internal static bool TryDraw(Graphics g, Image? image, Rectangle bounds, Color color, bool enabled = true)
    {
        if (image is null || !s_images.TryGetValue(image, out Tag? tag))
        {
            return false;
        }

        Draw(g, tag.Glyph, bounds, color, enabled, tag.Mirrored);
        return true;
    }

    /// <summary>
    ///  Draws a symbol in the largest square centered in <paramref name="bounds"/>, in the color of the theme for it, else
    ///  in <paramref name="color"/> (the gray text color when not <paramref name="enabled"/>).
    /// </summary>
    internal static void Draw(Graphics g, NTStockGlyph glyph, Rectangle bounds, Color color, bool enabled = true, bool mirrored = false)
    {
        int side = Math.Min(bounds.Width, bounds.Height);
        if (side <= 0)
        {
            return;
        }

        Rectangle square = new(bounds.X + ((bounds.Width - side) / 2), bounds.Y + ((bounds.Height - side) / 2), side, side);
        NTPartStyle style = GetStyle(glyph, enabled);
        if (GetImage(style) is { } image)
        {
            DrawImage(g, image, square, enabled, mirrored, angle: 0);
            return;
        }

        float scale = side / (float)DesignSize;
        color = GetColor(glyph, enabled) ?? (enabled ? NTTheme.Resolve(color) : NTTheme.Get(KnownColor.GrayText));
        NTThemePainter.DrawGlyph(g, style.Glyph ?? NTGlyph.None, GetBox(square, style, scale), color, (style.GlyphThickness ?? 1f) * scale, mirrored);
    }

    /// <summary>
    ///  Draws an arrow centered at <paramref name="middle"/>, pointing to <paramref name="direction"/>. Returns
    ///  <see langword="false"/> when the theme asks for the solid triangle of Windows (<c>"glyph": "arrowDown"</c>, the
    ///  classic theme): the caller draws it, in <paramref name="color"/>, now the color of the theme if it has one.
    /// </summary>
    internal static bool DrawArrow(Graphics g, NTStockGlyph glyph, ArrowDirection direction, Point middle, ref Color color, bool enabled = true)
    {
        NTPartStyle style = GetStyle(glyph, enabled);
        if (GetImage(style) is { } image)
        {
            // The images of the arrows that open to the side point to the right, the others down.
            Rectangle bounds = GetBox(new Rectangle(middle, Size.Empty), style, 1);
            bool side = glyph is NTStockGlyph.SubmenuArrow or NTStockGlyph.CalendarArrow;
            int angle = (GetAngle(direction) - (side ? 0 : 90) + 360) % 360;
            bool mirrored = side && direction == ArrowDirection.Left;
            DrawImage(g, image, bounds, enabled, mirrored, mirrored ? 0 : angle);
            return true;
        }

        color = GetColor(glyph, enabled) ?? NTTheme.Resolve(color);
        NTGlyph shape = style.Glyph ?? NTGlyph.None;
        switch (shape)
        {
            case NTGlyph.ArrowUp or NTGlyph.ArrowDown or NTGlyph.ArrowLeft or NTGlyph.ArrowRight:
                return false;
            case NTGlyph.ChevronUp or NTGlyph.ChevronDown or NTGlyph.ChevronLeft or NTGlyph.ChevronRight:
                shape = direction switch
                {
                    ArrowDirection.Up => NTGlyph.ChevronUp,
                    ArrowDirection.Left => NTGlyph.ChevronLeft,
                    ArrowDirection.Right => NTGlyph.ChevronRight,
                    _ => NTGlyph.ChevronDown
                };
                break;
            case NTGlyph.OverflowDown or NTGlyph.OverflowRight:
                shape = direction is ArrowDirection.Left or ArrowDirection.Right ? NTGlyph.OverflowRight : NTGlyph.OverflowDown;
                break;
        }

        NTThemePainter.DrawGlyph(g, shape, GetBox(new Rectangle(middle, Size.Empty), style, 1), color, style.GlyphThickness ?? 1f, direction == ArrowDirection.Left && shape == NTGlyph.OverflowRight);
        return true;
    }

    /// <summary>The style of a symbol in the current theme; of the default theme when the current one has no base and does not define it.</summary>
    internal static NTPartStyle GetStyle(NTStockGlyph glyph, bool enabled = true)
    {
        int state = enabled ? StateNormal : StateDisabled;
        NTPartStyle style = NTTheme.Current.GetPart(ClassName, (int)glyph, state);
        return style.Glyph is null && string.IsNullOrEmpty(style.Image)
            ? NTTheme.GetBuiltInTheme(NTTheme.LightThemeName)!.GetPart(ClassName, (int)glyph, state)
            : style;
    }

    /// <summary>The image a theme replaces a symbol with, or <see langword="null"/>.</summary>
    internal static Bitmap? GetImage(NTPartStyle style)
        => style.Image is { Length: > 0 } image ? NTThemePainter.LoadImage(NTTheme.Current.ResolveImage(image)) : null;

    /// <summary>
    ///  The color of the theme for a symbol, or <see langword="null"/> for the color of the text around it. A disabled
    ///  symbol only takes a color set for its disabled state (<c>GLYPH/part/4</c>).
    /// </summary>
    internal static Color? GetColor(NTStockGlyph glyph, bool enabled = true)
    {
        string? color = GetStyle(glyph).GlyphColor;
        if (!enabled)
        {
            string? disabled = GetStyle(glyph, enabled: false).GlyphColor;
            color = disabled == color ? null : disabled;
        }

        return NTTheme.Current.ParseColor(color);
    }

    /// <summary>
    ///  <paramref name="color"/>, or black or white when it can hardly be seen on <paramref name="background"/> (a black
    ///  picture box with the default text color).
    /// </summary>
    internal static Color MakeVisible(Color color, Color background)
    {
        color = NTTheme.Resolve(color);
        background = NTTheme.Resolve(background);
        return background.A < 255 || Math.Abs(color.GetBrightness() - background.GetBrightness()) >= 0.3f
            ? color
            : background.GetBrightness() < 0.5f ? Color.White : Color.Black;
    }

    private static Rectangle GetBox(Rectangle bounds, NTPartStyle style, float scale)
    {
        int size = style.GlyphSize is > 0 and int glyphSize
            ? Math.Max(1, (int)MathF.Round(glyphSize * scale))
            : bounds.Width > 0 ? bounds.Width : DesignSize / 2;
        return new Rectangle(bounds.X + ((bounds.Width - size) / 2), bounds.Y + ((bounds.Height - size) / 2), size, size);
    }

    private static int GetAngle(ArrowDirection direction) => direction switch
    {
        ArrowDirection.Down => 90,
        ArrowDirection.Left => 180,
        ArrowDirection.Up => 270,
        _ => 0
    };

    private static void DrawImage(Graphics g, Bitmap image, Rectangle bounds, bool enabled, bool mirrored, int angle)
    {
        GraphicsState state = g.Save();
        try
        {
            if (mirrored || angle != 0)
            {
                float x = bounds.X + (bounds.Width / 2f);
                float y = bounds.Y + (bounds.Height / 2f);
                g.TranslateTransform(x, y);
                g.RotateTransform(angle);
                g.ScaleTransform(mirrored ? -1 : 1, 1);
                g.TranslateTransform(-x, -y);
            }

            if (enabled)
            {
                g.DrawImage(image, bounds);
            }
            else
            {
                ControlPaint.DrawImageDisabled(g, image, bounds, unscaledImage: false);
            }
        }
        finally
        {
            g.Restore(state);
        }
    }
}
