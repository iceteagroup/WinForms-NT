// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace System.Windows.Forms;

/// <summary>
///  Provides methods used to measure and render text. Windows Forms implements it with GDI DrawTextEx;
///  WinForms-NT reproduces the GDI layout rules (padding, mnemonic prefixes, ellipses, alignment, word breaks)
///  on top of System.Drawing.Managed.
/// </summary>
/// <remarks>
///  <para>
///   As in Windows Forms, the methods take an <see cref="IDeviceContext"/>; it must be a <see cref="Graphics"/> or
///   wrap one (<see cref="PaintEventArgs"/>, <see cref="DrawItemEventArgs"/>): other device contexts throw
///   <see cref="ArgumentException"/> because WinForms-NT has no HDC. Overloads that take a <see cref="Graphics"/>
///   directly are also provided (WinForms-NT extension) and draw the same.
///  </para>
/// </remarks>
public static partial class TextRenderer
{
    private const float ItalicPaddingFactor = 1 / 2f;

    [ThreadStatic]
    private static Graphics? t_measureGraphics;

    public static void DrawText(Graphics dc, string? text, Font? font, Point pt, Color foreColor)
        => DrawTextInternal(dc, text, font, new Rectangle(pt, MaxSize), foreColor, Color.Empty, TextFormatFlags.Default);

    public static void DrawText(Graphics dc, ReadOnlySpan<char> text, Font font, Point pt, Color foreColor)
        => DrawTextInternal(dc, text.ToString(), font, new Rectangle(pt, MaxSize), foreColor, Color.Empty, TextFormatFlags.Default);

    public static void DrawText(Graphics dc, string? text, Font? font, Point pt, Color foreColor, Color backColor)
        => DrawTextInternal(dc, text, font, new Rectangle(pt, MaxSize), foreColor, backColor, TextFormatFlags.Default);

    public static void DrawText(Graphics dc, ReadOnlySpan<char> text, Font font, Point pt, Color foreColor, Color backColor)
        => DrawTextInternal(dc, text.ToString(), font, new Rectangle(pt, MaxSize), foreColor, backColor, TextFormatFlags.Default);

    public static void DrawText(Graphics dc, string? text, Font? font, Point pt, Color foreColor, TextFormatFlags flags)
        => DrawTextInternal(dc, text, font, new Rectangle(pt, MaxSize), foreColor, Color.Empty, flags);

    public static void DrawText(Graphics dc, ReadOnlySpan<char> text, Font? font, Point pt, Color foreColor, TextFormatFlags flags)
        => DrawTextInternal(dc, text.ToString(), font, new Rectangle(pt, MaxSize), foreColor, Color.Empty, flags);

    public static void DrawText(Graphics dc, string? text, Font? font, Point pt, Color foreColor, Color backColor, TextFormatFlags flags)
        => DrawTextInternal(dc, text, font, new Rectangle(pt, MaxSize), foreColor, backColor, flags);

    public static void DrawText(Graphics dc, ReadOnlySpan<char> text, Font? font, Point pt, Color foreColor, Color backColor, TextFormatFlags flags)
        => DrawTextInternal(dc, text.ToString(), font, new Rectangle(pt, MaxSize), foreColor, backColor, flags);

    public static void DrawText(Graphics dc, string? text, Font? font, Rectangle bounds, Color foreColor)
        => DrawTextInternal(dc, text, font, bounds, foreColor, Color.Empty, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

    public static void DrawText(Graphics dc, ReadOnlySpan<char> text, Font? font, Rectangle bounds, Color foreColor)
        => DrawTextInternal(dc, text.ToString(), font, bounds, foreColor, Color.Empty, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

    public static void DrawText(Graphics dc, string? text, Font? font, Rectangle bounds, Color foreColor, Color backColor)
        => DrawTextInternal(dc, text, font, bounds, foreColor, backColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

    public static void DrawText(Graphics dc, ReadOnlySpan<char> text, Font? font, Rectangle bounds, Color foreColor, Color backColor)
        => DrawTextInternal(dc, text.ToString(), font, bounds, foreColor, backColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

    public static void DrawText(Graphics dc, string? text, Font? font, Rectangle bounds, Color foreColor, TextFormatFlags flags)
        => DrawTextInternal(dc, text, font, bounds, foreColor, Color.Empty, flags);

    public static void DrawText(Graphics dc, ReadOnlySpan<char> text, Font? font, Rectangle bounds, Color foreColor, TextFormatFlags flags)
        => DrawTextInternal(dc, text.ToString(), font, bounds, foreColor, Color.Empty, flags);

    public static void DrawText(Graphics dc, string? text, Font? font, Rectangle bounds, Color foreColor, Color backColor, TextFormatFlags flags)
        => DrawTextInternal(dc, text, font, bounds, foreColor, backColor, flags);

    public static void DrawText(Graphics dc, ReadOnlySpan<char> text, Font? font, Rectangle bounds, Color foreColor, Color backColor, TextFormatFlags flags)
        => DrawTextInternal(dc, text.ToString(), font, bounds, foreColor, backColor, flags);

    public static Size MeasureText(string? text, Font? font)
        => MeasureTextInternal(null, text, font, MaxSize, TextFormatFlags.Bottom);

    public static Size MeasureText(ReadOnlySpan<char> text, Font? font)
        => MeasureTextInternal(null, text.ToString(), font, MaxSize, TextFormatFlags.Bottom);

    public static Size MeasureText(string? text, Font? font, Size proposedSize)
        => MeasureTextInternal(null, text, font, proposedSize, TextFormatFlags.Bottom);

    public static Size MeasureText(ReadOnlySpan<char> text, Font? font, Size proposedSize)
        => MeasureTextInternal(null, text.ToString(), font, proposedSize, TextFormatFlags.Bottom);

    public static Size MeasureText(string? text, Font? font, Size proposedSize, TextFormatFlags flags)
        => MeasureTextInternal(null, text, font, proposedSize, flags);

    public static Size MeasureText(ReadOnlySpan<char> text, Font? font, Size proposedSize, TextFormatFlags flags)
        => MeasureTextInternal(null, text.ToString(), font, proposedSize, flags);

    public static Size MeasureText(Graphics dc, string? text, Font? font)
        => MeasureTextInternal(dc, text, font, MaxSize, TextFormatFlags.Bottom);

    public static Size MeasureText(Graphics dc, ReadOnlySpan<char> text, Font? font)
        => MeasureTextInternal(dc, text.ToString(), font, MaxSize, TextFormatFlags.Bottom);

    public static Size MeasureText(Graphics dc, string? text, Font? font, Size proposedSize)
        => MeasureTextInternal(dc, text, font, proposedSize, TextFormatFlags.Bottom);

    public static Size MeasureText(Graphics dc, ReadOnlySpan<char> text, Font? font, Size proposedSize)
        => MeasureTextInternal(dc, text.ToString(), font, proposedSize, TextFormatFlags.Bottom);

    public static Size MeasureText(Graphics dc, string? text, Font? font, Size proposedSize, TextFormatFlags flags)
        => MeasureTextInternal(dc, text, font, proposedSize, flags);

    public static Size MeasureText(Graphics dc, ReadOnlySpan<char> text, Font? font, Size proposedSize, TextFormatFlags flags)
        => MeasureTextInternal(dc, text.ToString(), font, proposedSize, flags);

    private static Size MaxSize => new(int.MaxValue, int.MaxValue);

    // ---------------------------------------------------------------------------------------------------------
    // Implementation
    // ---------------------------------------------------------------------------------------------------------

    internal static void DrawTextInternal(Graphics dc, string? text, Font? font, Rectangle bounds, Color foreColor, Color backColor, TextFormatFlags flags)
    {
        ArgumentNullException.ThrowIfNull(dc);
        if (string.IsNullOrEmpty(text) || foreColor == Color.Transparent && backColor.IsEmpty)
        {
            return;
        }

        font ??= Control.DefaultFont;

        // A mirrored control (RightToLeftLayout): like GDI in a mirrored DC, the text box is mirrored but the text is
        // not; its horizontal alignment goes to the other side of the box.
        if (NTMirror.IsMirrored(dc))
        {
            if (bounds.Width == int.MaxValue)
            {
                // Text at a point extends from it to the (logical) right: the box is the text's width.
                bounds.Width = MeasureTextInternal(dc, text, font, new Size(int.MaxValue, int.MaxValue), flags).Width;
            }

            using NTMirror.Scope mirror = NTMirror.CounterMirror(dc, bounds);
            DrawTextCore(dc, text, font, bounds, foreColor, backColor, NTMirror.SwapHorizontal(flags));
            return;
        }

        DrawTextCore(dc, text, font, bounds, foreColor, backColor, flags);
    }

    private static void DrawTextCore(Graphics dc, string text, Font font, Rectangle bounds, Color foreColor, Color backColor, TextFormatFlags flags)
    {
        (int leftMargin, int rightMargin) = GetMargins(font, flags);

        // Unbounded rectangles (DrawText at a point) must not overflow.
        if (bounds.Width == int.MaxValue)
        {
            bounds.Width = int.MaxValue / 4;
        }

        if (bounds.Height == int.MaxValue)
        {
            bounds.Height = int.MaxValue / 4;
        }

        Rectangle layout = new(bounds.X + leftMargin, bounds.Y, Math.Max(0, bounds.Width - leftMargin - rightMargin), bounds.Height);
        string displayText = PrepareText(text, flags);
        using StringFormat format = CreateStringFormat(flags, forMeasure: false);
        if ((flags & TextFormatFlags.WordBreak) != 0 && (flags & TextFormatFlags.SingleLine) == 0 && layout.Width < int.MaxValue / 8)
        {
            // A word wider than the box overflows it (clipped by the bounds), as with GDI: the box grows around the
            // alignment point instead of the word being split.
            int word = (int)Math.Ceiling(WidestWord(dc, displayText, font, layout.Width));
            if (word > layout.Width)
            {
                int extra = word - layout.Width;
                int shift = (flags & TextFormatFlags.HorizontalCenter) != 0 ? extra / 2 : (flags & TextFormatFlags.Right) != 0 ? extra : 0;
                layout = new Rectangle(layout.X - shift, layout.Y, word, layout.Height);
            }
        }

        // The lines are where GDI puts them (null: the text is placed by the engine).
        NTGdiTextMetrics? metrics = NTGdiTextMetrics.For(font, dc);
        NTPixelGrid grid = NTPixelGrid.Of(dc);
        int lines = 1;
        float lineTop = 0;
        if (metrics is not null)
        {
            font = metrics.LineFont;
            if ((flags & (TextFormatFlags.VerticalCenter | TextFormatFlags.Bottom)) != 0)
            {
                lines = CountLines(dc, displayText, font, layout.Width, format);
                lineTop = metrics.AlignLines(bounds.Height, lines, flags, grid.Scale);
            }
        }

        if (!backColor.IsEmpty && backColor != Color.Transparent)
        {
            SizeF extent = dc.MeasureString(displayText, font, layout.Width, format);
            Rectangle background = AlignRectangle(layout, Size.Ceiling(extent), flags);
            if (metrics is not null)
            {
                background.Y = layout.Y + (int)MathF.Floor(lineTop);
            }

            using SolidBrush back = new(NTTheme.Resolve(backColor));
            dc.FillRectangle(back, background);
        }

        Color color = NTTheme.Resolve(foreColor);
        using SolidBrush brush = new(color);
        // Like GDI, the hint of the Graphics does not matter: hinted glyphs at the positions of the measured layout
        // (NTTextRendering).
        TextRenderingHint hint = dc.TextRenderingHint;
        bool fractional = dc.FractionalGridFitAdvances;
        TextSubpixelOrder subpixels = dc.TextSubpixelOrder;
        float gamma = dc.TextGamma;
        float contrast = dc.TextEnhancedContrast;
        NTTextRendering.Apply(dc, font);

        RectangleF textLayout = layout;
        Matrix? transform = null;
        if (metrics is not null)
        {
            // The engine fits text to the pixels counted from the origin of the control, which can be between two device
            // pixels (at 125 and 150 %): the origin moves to a whole pixel, or the baseline would be off by a half.
            float origin = grid.ToDeviceY(0), offset = (NTPixelGrid.Round(origin) - origin) / grid.Scale;
            if (MathF.Abs(offset) > 0.001f && grid.ToDeviceY(1) > origin)
            {
                transform = dc.Transform;
                dc.TranslateTransform(0, offset);
            }
            else
            {
                offset = 0;
            }

            // The top of the engine's lines that puts the first baseline on the pixel where GDI has it.
            format.LineAlignment = StringAlignment.Near;
            // Halves go up, as the edges of the borders (NTPixelGrid.ToDeviceByCenters).
            float baseline = MathF.Ceiling(grid.ToDeviceY(layout.Y + lineTop + metrics.Ascent) - 0.5f - 1e-3f);
            bool startsOnPixel = metrics.HasVdmxPlacement
                && dc.TextRenderingHint is TextRenderingHint.AntiAliasGridFit or TextRenderingHint.ClearTypeGridFit;
            float top = grid.FromDeviceY(baseline) - offset - (startsOnPixel
                ? (MathF.Ceiling(metrics.LayoutAscent * grid.Scale) + 0.01f) / grid.Scale
                : metrics.LayoutAscent);
            textLayout = new RectangleF(layout.X, top, layout.Width, Math.Max(layout.Height, metrics.Height));
        }

        try
        {
            if ((flags & TextFormatFlags.NoClipping) == 0 && bounds.Width < int.MaxValue / 8 && bounds.Height < int.MaxValue / 8)
            {
                GraphicsState state = dc.Save();
                dc.IntersectClip(bounds);

                // Like GDI, a line taller than the bounds is drawn clipped, not dropped.
                format.FormatFlags |= StringFormatFlags.NoClip;
                int lineHeight = (int)Math.Ceiling(font.GetHeight(dc));
                if (metrics is null && layout.Height < lineHeight)
                {
                    int extra = lineHeight - layout.Height;
                    int top = (flags & TextFormatFlags.VerticalCenter) != 0 ? layout.Y - extra / 2
                        : (flags & TextFormatFlags.Bottom) != 0 ? layout.Y - extra
                        : layout.Y;
                    textLayout = new Rectangle(layout.X, top, layout.Width, lineHeight);
                }

                dc.DrawString(displayText, font, brush, textLayout, format);
                dc.Restore(state);
            }
            else
            {
                // DT_NOCLIP: not clipped at all, not even to the layout rectangle (SDM would fill the glyphs that cross
                // it from their outlines, without the glyph masks of the text rendering: grayscale, not ClearType).
                format.FormatFlags |= StringFormatFlags.NoClip;
                dc.DrawString(displayText, font, brush, textLayout, format);
            }
        }
        finally
        {
            if (transform is not null)
            {
                dc.Transform = transform;
                transform.Dispose();
            }

            dc.TextRenderingHint = hint;
            dc.FractionalGridFitAdvances = fractional;
            dc.TextSubpixelOrder = subpixels;
            dc.TextGamma = gamma;
            dc.TextEnhancedContrast = contrast;
        }
    }

    /// <summary>The lines of a text in a box of a width, also those that do not fit its height.</summary>
    private static int CountLines(Graphics g, string text, Font font, float width, StringFormat format)
    {
        if ((format.FormatFlags & StringFormatFlags.NoWrap) != 0 && text.AsSpan().IndexOfAny('\r', '\n') < 0)
        {
            return 1;
        }

        using StringFormat all = (StringFormat)format.Clone();
        all.Trimming = StringTrimming.None;
        all.FormatFlags = (all.FormatFlags | StringFormatFlags.NoClip) & ~StringFormatFlags.LineLimit;
        g.MeasureString(text, font, new SizeF(width, 0), all, out _, out int lines);
        return Math.Max(1, lines);
    }

    /// <summary>
    ///  The width of the widest word of <paramref name="text"/> that may be wider than <paramref name="layoutWidth"/>
    ///  (0 when none is). GDI's DrawText with DT_WORDBREAK breaks lines between words only: a word wider than the box
    ///  overflows it. GDI+ (and System.Drawing.Managed) break such a word between characters, so the layout width given
    ///  to them is never less than this. Words short enough that they cannot be wider (by a generous estimate of their
    ///  characters' width) are not measured: long texts stay cheap.
    /// </summary>
    private static float WidestWord(Graphics g, string text, Font font, float layoutWidth)
    {
        float maxCharWidth = Math.Max(1, font.GetHeight(g) * 1.5f);
        if (NTFonts.HasTextSettings(font))
        {
            // The line height says nothing of the width, and the letter spacing adds to it.
            float em = font.GetHeight(g) / font.LineHeight;
            maxCharWidth = Math.Max(maxCharWidth, em * 2) + Math.Max(0, em * font.LetterSpacing / font.Size);
        }

        int minChars = Math.Max(1, (int)(layoutWidth / maxCharWidth));
        float widest = 0;
        StringFormat? noWrap = null;
        try
        {
            int start = -1;
            for (int i = 0; i <= text.Length; i++)
            {
                bool separator = i == text.Length || IsWordSeparator(text, i);
                if (!separator)
                {
                    if (start < 0)
                    {
                        start = i;
                    }

                    continue;
                }

                if (start >= 0 && i - start >= minChars)
                {
                    noWrap ??= new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces };
                    widest = Math.Max(widest, g.MeasureString(text.Substring(start, i - start), font, new SizeF(0, 0), noWrap).Width);
                }

                start = -1;
            }
        }
        finally
        {
            noWrap?.Dispose();
        }

        return widest;
    }

    /// <summary>
    ///  Where GDI breaks a line between words: spaces, tabs, line feeds (and CR LF), the other Unicode spaces. Not a lone
    ///  carriage return, nor the no-break spaces: they belong to the word.
    /// </summary>
    private static bool IsWordSeparator(string text, int index)
    {
        char c = text[index];
        return c switch
        {
            ' ' or '\t' or '\n' => true,
            '\r' => index + 1 < text.Length && text[index + 1] == '\n',
            '\u00A0' or '\u2007' or '\u202F' or '\uFEFF' => false,
            _ => c > 127 && char.IsWhiteSpace(c),
        };
    }

    internal static Size MeasureTextInternal(Graphics? dc, string? text, Font? font, Size proposedSize, TextFormatFlags flags)
    {
        if (string.IsNullOrEmpty(text))
        {
            return Size.Empty;
        }

        font ??= Control.DefaultFont;
        (int leftMargin, int rightMargin) = GetMargins(font, flags);
        Graphics g = dc ?? MeasureGraphics;
        string displayText = PrepareText(text, flags);

        // GDI only wraps when DT_WORDBREAK is set and the proposed width is meaningful.
        int width = proposedSize.Width;
        bool wrap = (flags & TextFormatFlags.WordBreak) != 0 && (flags & TextFormatFlags.SingleLine) == 0
            && width > 0 && width < int.MaxValue;
        using StringFormat format = CreateStringFormat(flags, forMeasure: true);
        if (!wrap)
        {
            format.FormatFlags |= StringFormatFlags.NoWrap;
        }

        float layoutWidth = wrap ? Math.Max(1, width - leftMargin - rightMargin) : 0;
        if (wrap)
        {
            layoutWidth = Math.Max(layoutWidth, WidestWord(g, displayText, font, layoutWidth));
        }

        if (NTGdiTextMetrics.For(font, g) is { } metrics)
        {
            // DT_CALCRECT: whole lines of GDI's height.
            SizeF extent = g.MeasureString(displayText, metrics.LineFont, new SizeF(layoutWidth, 0), format, out _, out int lines);
            return new Size((int)Math.Ceiling(extent.Width) + leftMargin + rightMargin, Math.Max(1, lines) * metrics.Height);
        }

        SizeF size = g.MeasureString(displayText, font, new SizeF(layoutWidth, 0), format);
        int height = Math.Max((int)Math.Ceiling(size.Height), font.Height);
        return new Size((int)Math.Ceiling(size.Width) + leftMargin + rightMargin, height);
    }

    private static Graphics MeasureGraphics
    {
        get
        {
            if (t_measureGraphics is null)
            {
                Bitmap bitmap = new(1, 1, PixelFormat.Format32bppArgb);
                t_measureGraphics = Graphics.FromImage(bitmap);
                t_measureGraphics.TextRenderingHint = TextRenderingHint.AntiAlias;
            }

            return t_measureGraphics;
        }
    }

    /// <summary>The DRAWTEXTPARAMS margins TextRenderer applies for the padding flags.</summary>
    internal static (int Left, int Right) GetMargins(Font font, TextFormatFlags flags)
    {
        float overhangPadding = NTFonts.GetOwnHeight(font) / 6f;
        float italic = font.Italic ? ItalicPaddingFactor : 0;
        if ((flags & TextFormatFlags.NoPadding) != 0)
        {
            return (0, 0);
        }

        if ((flags & TextFormatFlags.LeftAndRightPadding) != 0)
        {
            return ((int)Math.Ceiling(2 * overhangPadding), (int)Math.Ceiling(overhangPadding * (2 + italic)));
        }

        // GlyphOverhangPadding is the default.
        return ((int)Math.Ceiling(overhangPadding), (int)Math.Ceiling(overhangPadding * (1 + italic)));
    }

    private static string PrepareText(string text, TextFormatFlags flags)
    {
        if ((flags & TextFormatFlags.SingleLine) != 0)
        {
            // DT_SINGLELINE: line breaks are not honored.
            text = text.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');
        }

        if ((flags & TextFormatFlags.ExpandTabs) == 0 && text.Contains('\t'))
        {
            // Without DT_EXPANDTABS GDI does not expand tabs: they show as nothing.
            text = text.Replace("\t", string.Empty);
        }

        return text;
    }

    internal static StringFormat CreateStringFormat(TextFormatFlags flags, bool forMeasure)
    {
        StringFormat format = (StringFormat)StringFormat.GenericTypographic.Clone();
        format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;

        // DT_RTLREADING changes the reading order only: DT_LEFT/DT_RIGHT keep their sides. In GDI+ (and SDM),
        // StringFormatFlags.DirectionRightToLeft also makes Near the right side, so the alignment is swapped.
        bool rtl = (flags & TextFormatFlags.RightToLeft) != 0;
        format.Alignment = (flags & TextFormatFlags.HorizontalCenter) != 0 ? StringAlignment.Center
            : ((flags & TextFormatFlags.Right) != 0) != rtl ? StringAlignment.Far
            : StringAlignment.Near;

        format.LineAlignment = (flags & TextFormatFlags.VerticalCenter) != 0 ? StringAlignment.Center
            : (flags & TextFormatFlags.Bottom) != 0 && !forMeasure ? StringAlignment.Far
            : StringAlignment.Near;

        if ((flags & TextFormatFlags.WordBreak) == 0 || (flags & TextFormatFlags.SingleLine) != 0)
        {
            format.FormatFlags |= StringFormatFlags.NoWrap;
        }

        if ((flags & TextFormatFlags.NoClipping) != 0)
        {
            format.FormatFlags |= StringFormatFlags.NoClip;
        }

        if ((flags & TextFormatFlags.RightToLeft) != 0)
        {
            format.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
        }

        format.HotkeyPrefix = (flags & TextFormatFlags.NoPrefix) != 0 ? HotkeyPrefix.None
            : (flags & TextFormatFlags.HidePrefix) != 0 ? HotkeyPrefix.Hide
            : HotkeyPrefix.Show;

        format.Trimming = (flags & TextFormatFlags.EndEllipsis) != 0 ? StringTrimming.EllipsisCharacter
            : (flags & TextFormatFlags.WordEllipsis) != 0 ? StringTrimming.EllipsisWord
            : (flags & TextFormatFlags.PathEllipsis) != 0 ? StringTrimming.EllipsisPath
            : StringTrimming.None;

        if (forMeasure && format.Trimming != StringTrimming.None && (format.FormatFlags & StringFormatFlags.NoWrap) == 0)
        {
            // DT_CALCRECT: a wrapped text is measured with all its lines; the ellipsis does not shorten it.
            format.Trimming = StringTrimming.None;
        }
        else if (format.Trimming != StringTrimming.None && (flags & TextFormatFlags.WordBreak) != 0)
        {
            // GDI shows the ellipsis on the last visible line only.
            format.FormatFlags |= StringFormatFlags.LineLimit;
        }

        return format;
    }

    private static Rectangle AlignRectangle(Rectangle layout, Size size, TextFormatFlags flags)
    {
        int x = (flags & TextFormatFlags.HorizontalCenter) != 0 ? layout.X + (layout.Width - size.Width) / 2
            : (flags & TextFormatFlags.Right) != 0 ? layout.Right - size.Width
            : layout.X;
        int y = (flags & TextFormatFlags.VerticalCenter) != 0 ? layout.Y + (layout.Height - size.Height) / 2
            : (flags & TextFormatFlags.Bottom) != 0 ? layout.Bottom - size.Height
            : layout.Y;
        return new Rectangle(x, y, size.Width, size.Height);
    }

    /// <summary>Converts the alignment of a <see cref="ContentAlignment"/> to text format flags.</summary>
    internal static TextFormatFlags TranslateAlignmentForGDI(ContentAlignment align)
    {
        TextFormatFlags flags = TextFormatFlags.Default;
        if ((align & WindowsFormsUtils.AnyBottomAlign) != 0)
        {
            flags |= TextFormatFlags.Bottom;
        }
        else if ((align & WindowsFormsUtils.AnyMiddleAlign) != 0)
        {
            flags |= TextFormatFlags.VerticalCenter;
        }

        if ((align & WindowsFormsUtils.AnyRightAlign) != 0)
        {
            flags |= TextFormatFlags.Right;
        }
        else if ((align & WindowsFormsUtils.AnyCenterAlign) != 0)
        {
            flags |= TextFormatFlags.HorizontalCenter;
        }

        return flags;
    }

    internal static TextFormatFlags TranslateLineAlignmentForGDI(ContentAlignment align)
        => (align & WindowsFormsUtils.AnyBottomAlign) != 0 ? TextFormatFlags.Bottom
            : (align & WindowsFormsUtils.AnyMiddleAlign) != 0 ? TextFormatFlags.VerticalCenter
            : TextFormatFlags.Top;

    /// <summary>Draws disabled (grayed) text the way Windows Forms does: in the control dark color.</summary>
    internal static void DrawTextDisabled(Graphics g, string? text, Font font, Rectangle bounds, Color backColor, TextFormatFlags flags)
        => DrawTextInternal(g, text, font, bounds, SystemColors.GrayText, Color.Empty, flags);
}
