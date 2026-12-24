// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Text.RegularExpressions;

namespace System.Windows.Forms;

// Layout: fonts and measurement, line breaking with mixed fonts, alignment and indents, list markers, tables,
// coordinates and scrolling.
internal sealed partial class NTRichTextEditor
{
    // RichEdit's default tab stops: every half inch.
    private const float DefaultTabWidth = 48;

    // The padding of a table cell.
    private const float CellPaddingX = 5;
    private const float CellPaddingY = 2;

    // The space between a list marker and the text.
    private const float MarkerGap = 6;

    private static readonly Regex s_url = new(
        @"\b(?:(?:https?|ftp|file|news|telnet|gopher|nntp|wais|tel)://|www\.|mailto:)[^\s<>""]+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>A font of the layout with its vertical metrics (pixels).</summary>
    private sealed class FontInfo
    {
        public FontInfo(Font font, bool nominal)
        {
            Font = font;
            Metrics = NTTextEditor.FontMetrics.Get(font, nominal);
            Height = Math.Max(1, font.Height);
            float em = font.SizeInPoints * 96f / 72f;
            Ascent = (float)Math.Ceiling(NTFonts.GetLineMetrics(font, em).Ascent);
            if ((Ascent <= 0 || Ascent >= Height) && !font.ShouldSerializeLineHeight())
            {
                Ascent = (float)Math.Round(Height * 0.8f);
            }

            Descent = Height - Ascent;
            EmPixels = em;
        }

        public Font Font { get; }

        public NTTextEditor.FontMetrics Metrics { get; }

        public float Ascent { get; }

        public float Descent { get; }

        public int Height { get; }

        public float EmPixels { get; }
    }

    /// <summary>A visual line of a paragraph.</summary>
    private sealed class Line
    {
        /// <summary>The paragraph offset of the first character.</summary>
        public int Start;

        /// <summary>The displayed characters (a final '\v' is not displayed).</summary>
        public int Length;

        /// <summary>The paragraph offset after the line (after a '\v').</summary>
        public int End;

        /// <summary>The top relative to the paragraph box.</summary>
        public float Top;

        public float Height;

        /// <summary>The baseline relative to <see cref="Top"/>.</summary>
        public float Ascent;

        /// <summary>The x of each character boundary relative to the paragraph box (<see cref="Length"/> + 1 values).</summary>
        public float[] X = [0];

        public bool SoftWrapped;

        /// <summary>The visual layout of a bidirectional line, or <see langword="null"/>.</summary>
        public BidiLine? Bidi;

        public int ContentEnd => Start + Length;
    }

    /// <summary>The layout of a paragraph (cached against its version and the layout width).</summary>
    private sealed class ParaLayout
    {
        public required NTRichParagraph Paragraph;
        public int Version;
        public float LayoutWidth;
        public string? Marker;
        public float Zoom;
        public bool DetectUrls;
        public bool RightToLeft;
        public bool WordWrap;
        public NTParaFormat? Format;

        public List<Line> Lines = [];

        /// <summary>The paragraph box in document coordinates (for a cell: the inside of the cell).</summary>
        public float X;
        public float Y;
        public float Width;

        /// <summary>The space before the first line.</summary>
        public float SpaceBefore;

        /// <summary>The height of the lines.</summary>
        public float ContentHeight;

        /// <summary>The height with the spacing before and after.</summary>
        public float Height;

        /// <summary>The global index of the first line, and the document index of the paragraph start.</summary>
        public int FirstLine;
        public int Start;

        // The list marker and where it is drawn (x relative to the box).
        public FontInfo? MarkerFont;
        public NTCharFormat? MarkerFormat;
        public float MarkerX;

        // URLs detected in the text: offsets and the address.
        public List<(int Start, int End)>? Urls;

        // For a table cell: the cell and the row rectangles in document coordinates, and whether the paragraph is the
        // first of its cell.
        public RectangleF CellBounds;
        public bool FirstInCell;
    }

    private readonly Dictionary<(string Family, float Size, FontStyle Style), FontInfo> _fonts = [];
    private List<ParaLayout> _layouts = [];
    private bool _layoutValid;
    private float _contentHeight;
    private float _contentWidth;
    private int _lineCount = 1;
    private Rectangle _lastContentBounds;

    // Scroll state in pixels.
    private int _scrollY;
    private int _scrollX;

    private void InvalidateLayout()
    {
        _layoutValid = false;
        Invalidate();
    }

    // ------------------------------------------------------------------------------------------------------------
    // Fonts
    // ------------------------------------------------------------------------------------------------------------

    private FontInfo FontOf(NTCharFormat format, bool forDisplay = true)
    {
        float size = format.Size * _zoom;
        if (format.Script != NTRichScript.None)
        {
            size *= 0.66f;
        }

        FontStyle style = format.Style;
        if (forDisplay && format.Link is not null)
        {
            style |= FontStyle.Underline;
        }

        size = Math.Max(1, (float)Math.Round(size * 4) / 4);
        (string, float, FontStyle) key = (format.FontFamily, size, style);
        if (!_fonts.TryGetValue(key, out FontInfo? info))
        {
            Font font;
            try
            {
                font = FamilyOf(format.FontFamily) is { } family
                    ? new Font(family, size, style, GraphicsUnit.Point)
                    : new Font(format.FontFamily, size, style, GraphicsUnit.Point);
            }
            catch (ArgumentException)
            {
                font = new Font(_font.FontFamily, size, style, GraphicsUnit.Point);
            }

            // The formats have no weight, letter spacing or line height: those of the control's font apply to all the text.
            info = new FontInfo(font.CopyTextSettings(_font), _clearType);
            _fonts[key] = info;
        }

        return info;
    }

    // Font families known by name that cannot be created from their name (the bundled Selawik, private fonts).
    private static readonly Dictionary<string, FontFamily> s_families = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Remembers the family of a font given to the control, so that text in that family can be drawn.</summary>
    internal static void RegisterFamily(Font font)
    {
        lock (s_families)
        {
            s_families[font.Name] = font.FontFamily;
        }
    }

    /// <summary>A font of a family known by name (see <see cref="RegisterFamily"/>), in points.</summary>
    internal static Font CreateFont(string family, float size, FontStyle style)
        => FamilyOf(family) is { } known ? new Font(known, size, style, GraphicsUnit.Point) : new Font(family, size, style, GraphicsUnit.Point);

    private static FontFamily? FamilyOf(string name)
    {
        lock (s_families)
        {
            if (s_families.TryGetValue(name, out FontFamily? family))
            {
                return family;
            }
        }

        return string.Equals(name, "Segoe UI", StringComparison.OrdinalIgnoreCase) ? NTFonts.UIFamily : null;
    }

    /// <summary>How far a format moves the baseline up (superscript, subscript, character offset), in pixels.</summary>
    private float Raise(NTCharFormat format)
    {
        float em = format.Size * _zoom * 96f / 72f;
        float raise = format.Offset * _zoom;
        if (format.Script == NTRichScript.Superscript)
        {
            raise += em * 0.35f;
        }
        else if (format.Script == NTRichScript.Subscript)
        {
            raise -= em * 0.15f;
        }

        return raise;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Layout
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The width lines wrap at.</summary>
    private float LayoutWidth
    {
        get
        {
            if (_multiline && _wordWrap && _rightMargin > 0)
            {
                return _rightMargin;
            }

            return Math.Max(1, _textArea.Width - CaretWidth);
        }
    }

    private bool Wraps => _multiline && _wordWrap;

    private static int CaretWidth => Math.Max(1, SystemInformation.CaretWidth);

    private void EnsureLayout()
    {
        if (_layoutValid)
        {
            return;
        }

        _layoutValid = true;
        Dictionary<NTRichParagraph, ParaLayout> cache = new(ReferenceEqualityComparer.Instance);
        foreach (ParaLayout old in _layouts)
        {
            cache[old.Paragraph] = old;
        }

        List<ParaLayout> layouts = new(_document.Paragraphs.Count);
        float width = LayoutWidth;
        float y = 0;
        float maxRight = 0;
        int line = 0;
        int[] counters = new int[10];
        NTRichNumbering[] counterTypes = new NTRichNumbering[10];
        bool previousIsList = false;
        List<NTRichParagraph> paragraphs = _document.Paragraphs;
        for (int p = 0; p < paragraphs.Count; p++)
        {
            NTRichParagraph paragraph = paragraphs[p];
            if (paragraph.Format.Cell is { } firstCell)
            {
                int end = p;
                while (end + 1 < paragraphs.Count && paragraphs[end + 1].Format.Cell?.Table == firstCell.Table)
                {
                    end++;
                }

                y = LayoutTable(p, end, width, y, cache, layouts, ref line, ref maxRight);
                p = end;
                previousIsList = false;
                continue;
            }

            string? marker = null;
            NTParaFormat format = paragraph.Format;
            if (format.Numbering != NTRichNumbering.None)
            {
                int level = Math.Clamp(format.ListLevel, 0, counters.Length - 1);
                if (!previousIsList)
                {
                    Array.Clear(counters);
                }

                for (int l = level + 1; l < counters.Length; l++)
                {
                    counters[l] = 0;
                }

                counters[level] = counters[level] > 0 && counterTypes[level] == format.Numbering ? counters[level] + 1 : format.NumberingStart;
                counterTypes[level] = format.Numbering;
                marker = MarkerText(format.Numbering, counters[level]);
                previousIsList = true;
            }
            else
            {
                previousIsList = false;
            }

            ParaLayout layout = GetParagraphLayout(paragraph, cache, width, marker);
            layout.X = 0;
            layout.Y = y;
            layout.Width = width;
            layout.FirstLine = line;
            layout.Start = _document.ParagraphStart(p);
            layout.CellBounds = RectangleF.Empty;
            y += layout.Height;
            line += layout.Lines.Count;
            foreach (Line l in layout.Lines)
            {
                maxRight = Math.Max(maxRight, l.Bidi is { } bidi ? Math.Max(l.X[^1], bidi.Right.Max()) : l.X[^1]);
            }

            layouts.Add(layout);
        }

        _layouts = layouts;
        _lineCount = Math.Max(1, line);
        _contentHeight = y;
        _contentWidth = maxRight;
        ClampScroll();
        RaiseScrollChanged();

        Rectangle content = new(0, 0, (int)Math.Ceiling(Wraps ? width : _contentWidth), (int)Math.Ceiling(_contentHeight));
        if (content != _lastContentBounds)
        {
            _lastContentBounds = content;
            ContentsResized?.Invoke(content);
        }
    }

    private float LayoutTable(int first, int last, float width, float y, Dictionary<NTRichParagraph, ParaLayout> cache, List<ParaLayout> layouts, ref int line, ref float maxRight)
    {
        NTRichTable table = _document.Paragraphs[first].Format.Cell!.Table;
        float[] columnX = ColumnPositions(table, width);
        int columns = columnX.Length - 1;

        int p = first;
        while (p <= last)
        {
            (_, int rowEnd) = _document.RowRange(p);
            rowEnd = Math.Min(rowEnd, last);

            // The cells of the row: their paragraphs one below the other.
            float rowHeight = 0;
            int rowFirst = layouts.Count;
            int q = p;
            while (q <= rowEnd)
            {
                NTRichTableCell cell = _document.Paragraphs[q].Format.Cell!;
                int c0 = Math.Clamp(cell.Column, 0, columns - 1);
                int c1 = Math.Clamp(cell.Column + cell.ColumnSpan, c0 + 1, columns);
                float cellWidth = Math.Max(1, columnX[c1] - columnX[c0] - 2 * CellPaddingX);
                float cellY = y + CellPaddingY;
                bool firstInCell = true;
                do
                {
                    NTRichParagraph paragraph = _document.Paragraphs[q];
                    ParaLayout layout = GetParagraphLayout(paragraph, cache, cellWidth, null);
                    layout.X = columnX[c0] + CellPaddingX;
                    layout.Y = cellY;
                    layout.Width = cellWidth;
                    layout.FirstLine = line;
                    layout.Start = _document.ParagraphStart(q);
                    layout.CellBounds = new RectangleF(columnX[c0], y, columnX[c1] - columnX[c0], 0);
                    layout.FirstInCell = firstInCell;
                    firstInCell = false;
                    line += layout.Lines.Count;
                    cellY += layout.Height;
                    layouts.Add(layout);
                    q++;
                }
                while (q <= rowEnd && cell.SameCell(_document.Paragraphs[q].Format.Cell));

                rowHeight = Math.Max(rowHeight, cellY + CellPaddingY - y);
                maxRight = Math.Max(maxRight, columnX[c1]);
            }

            for (int i = rowFirst; i < layouts.Count; i++)
            {
                RectangleF bounds = layouts[i].CellBounds;
                layouts[i].CellBounds = new RectangleF(bounds.X, bounds.Y, bounds.Width, rowHeight);
            }

            y += rowHeight;
            p = rowEnd + 1;
        }

        return y;
    }

    /// <summary>The x of the column boundaries of a table (scaled to the view when it is wider), document coordinates.</summary>
    private float[] ColumnPositions(NTRichTable table, float width)
    {
        int[] widths = _columnResize is { } resize && ReferenceEquals(resize.Table, table) ? resize.Widths : table.ColumnWidths;
        int columns = Math.Max(1, widths.Length);
        float[] columnX = new float[columns + 1];
        float total = 0;
        for (int c = 0; c < widths.Length; c++)
        {
            total += widths[c] * _zoom;
        }

        float scale = Wraps && total > width && total > 0 ? width / total : 1;
        for (int c = 0; c < columns; c++)
        {
            columnX[c + 1] = columnX[c] + (c < widths.Length ? widths[c] : 96) * _zoom * scale;
        }

        return columnX;
    }

    private static string MarkerText(NTRichNumbering numbering, int number) => numbering switch
    {
        NTRichNumbering.Bullet => "•",
        NTRichNumbering.LowerAlpha => Letters(number) + ".",
        NTRichNumbering.UpperAlpha => Letters(number).ToUpperInvariant() + ".",
        NTRichNumbering.LowerRoman => Roman(number) + ".",
        NTRichNumbering.UpperRoman => Roman(number).ToUpperInvariant() + ".",
        _ => number.ToString(Globalization.CultureInfo.InvariantCulture) + ".",
    };

    private static string Letters(int number)
    {
        if (number <= 0)
        {
            return number.ToString(Globalization.CultureInfo.InvariantCulture);
        }

        string letters = string.Empty;
        for (int n = number; n > 0; n = (n - 1) / 26)
        {
            letters = (char)('a' + ((n - 1) % 26)) + letters;
        }

        return letters;
    }

    private static string Roman(int number)
    {
        if (number <= 0 || number >= 4000)
        {
            return number.ToString(Globalization.CultureInfo.InvariantCulture);
        }

        int[] values = [1000, 900, 500, 400, 100, 90, 50, 40, 10, 9, 5, 4, 1];
        string[] symbols = ["m", "cm", "d", "cd", "c", "xc", "l", "xl", "x", "ix", "v", "iv", "i"];
        Text.StringBuilder roman = new();
        for (int i = 0; i < values.Length; i++)
        {
            for (; number >= values[i]; number -= values[i])
            {
                roman.Append(symbols[i]);
            }
        }

        return roman.ToString();
    }

    private ParaLayout GetParagraphLayout(NTRichParagraph paragraph, Dictionary<NTRichParagraph, ParaLayout> cache, float width, string? marker)
    {
        if (cache.TryGetValue(paragraph, out ParaLayout? cached) && cached.Version == paragraph.Version && cached.LayoutWidth == width
            && cached.Marker == marker && cached.Zoom == _zoom && cached.DetectUrls == _detectUrls && cached.RightToLeft == _rightToLeft
            && cached.WordWrap == Wraps && ReferenceEquals(cached.Format, paragraph.Format))
        {
            return cached;
        }

        ParaLayout layout = new()
        {
            Paragraph = paragraph,
            Version = paragraph.Version,
            LayoutWidth = width,
            Marker = marker,
            Zoom = _zoom,
            DetectUrls = _detectUrls,
            RightToLeft = _rightToLeft,
            WordWrap = Wraps,
            Format = paragraph.Format,
        };
        LayoutParagraph(layout, width, marker);
        return layout;
    }

    private void LayoutParagraph(ParaLayout layout, float width, string? marker)
    {
        NTRichParagraph paragraph = layout.Paragraph;
        NTParaFormat format = paragraph.Format;
        string text = paragraph.Text;
        int length = text.Length;

        // The format and the advance of each character.
        NTCharFormat[] formats = new NTCharFormat[length];
        float[] advances = new float[length];
        NTRichPicture?[]? pictures = null;
        bool[]? hidden = null;
        int offset = 0;
        foreach (NTRichRun run in paragraph.Runs)
        {
            FontInfo info = FontOf(run.Format);
            for (int i = 0; i < run.Length; i++)
            {
                int k = offset + i;
                formats[k] = run.Format;
                char c = run.Text[i];
                if (run.Format.Hidden)
                {
                    // Hidden text takes no room (a hidden line break still ends the line).
                    hidden ??= new bool[length];
                    hidden[k] = true;
                    advances[k] = 0;
                }
                else if (run.Picture is { } picture)
                {
                    pictures ??= new NTRichPicture?[length];
                    pictures[k] = picture;
                    advances[k] = picture.Width * _zoom;
                }
                else if (c == NTRichRun.LineBreakChar || c == '\t' || char.IsLowSurrogate(c))
                {
                    advances[k] = 0;
                }
                else if (char.IsHighSurrogate(c) && i + 1 < run.Length && char.IsLowSurrogate(run.Text[i + 1]))
                {
                    advances[k] = info.Metrics.GetAdvance(char.ConvertToUtf32(c, run.Text[i + 1]));
                }
                else
                {
                    advances[k] = info.Metrics.GetAdvance(c);
                }
            }

            offset += run.Length;
        }

        float zoom = _zoom;
        float right = Wraps ? width - format.RightIndent * zoom : float.MaxValue;

        // A right-to-left paragraph has its indents on the other side: the start indent at the right.
        bool mirrored = Wraps && IsRightToLeftParagraph(format);
        float leftIndent = Math.Max(0, format.LeftIndent * zoom);
        float firstStart = Math.Max(0, format.StartIndent * zoom);
        float firstTextStart = firstStart;
        if (marker is not null)
        {
            NTCharFormat markerFormat = length > 0 ? formats[0] : paragraph.MarkFormat;
            markerFormat = markerFormat with { Script = NTRichScript.None, Offset = 0, Link = null, Style = markerFormat.Style & ~(FontStyle.Underline | FontStyle.Strikeout) };
            FontInfo markerFont = FontOf(markerFormat);
            float markerWidth = 0;
            foreach (char c in marker)
            {
                markerWidth += markerFont.Metrics.GetAdvance(c);
            }

            layout.MarkerFont = markerFont;
            layout.MarkerFormat = markerFormat;
            layout.MarkerX = firstStart;
            if (mirrored)
            {
                // A right-to-left list: the marker is at the right, before the text.
                layout.MarkerX = width - firstStart - markerWidth;
            }

            firstTextStart = firstStart + markerWidth + MarkerGap * zoom;
            if (leftIndent > firstStart && leftIndent >= firstStart + markerWidth + 2)
            {
                firstTextStart = leftIndent;
            }
        }
        else
        {
            layout.MarkerFont = null;
            layout.MarkerFormat = null;
        }

        // Line breaking.
        List<Line> lines = [];
        int start = 0;
        while (true)
        {
            float lineLeft = lines.Count == 0 ? firstTextStart : leftIndent;
            if (mirrored)
            {
                right = width - lineLeft;
                lineLeft = Math.Max(0, format.RightIndent * zoom);
            }

            float x = lineLeft;
            int lastBreak = -1;
            int i = start;
            int lineEnd = -1;
            int contentEnd = -1;
            while (i < length)
            {
                char c = text[i];
                if (c == NTRichRun.LineBreakChar)
                {
                    contentEnd = i;
                    lineEnd = i + 1;
                    break;
                }

                float advance = c == '\t' && hidden?[i] != true ? NextTab(format, x) - x : advances[i];
                if (c == ' ' || (char.IsWhiteSpace(c) && c != '\t'))
                {
                    // White space never wraps: it hangs past the end of the line.
                    x += advance;
                    i++;
                    lastBreak = i;
                    continue;
                }

                if (c == '\t')
                {
                    lastBreak = i + 1;
                }

                if (Wraps && x + advance > right && i > start && !char.IsLowSurrogate(c))
                {
                    int breakAt = lastBreak > start ? lastBreak : i;
                    contentEnd = breakAt;
                    lineEnd = breakAt;
                    break;
                }

                x += advance;
                i++;
            }

            bool soft = lineEnd >= 0 && contentEnd == lineEnd;
            bool hard = lineEnd >= 0 && !soft;
            if (lineEnd < 0)
            {
                contentEnd = length;
                lineEnd = length;
            }

            Line line = new() { Start = start, Length = contentEnd - start, End = lineEnd, SoftWrapped = soft };
            PlaceLine(line, text, advances, hidden, format, lineLeft, right, width, isLast: !soft);
            LayoutBidi(line, text, format);
            MeasureLineHeight(line, formats, pictures, paragraph, format);
            lines.Add(line);
            if (!soft && !hard)
            {
                break;
            }

            start = lineEnd;
        }

        // Vertical positions.
        float y = 0;
        foreach (Line line in lines)
        {
            line.Top = y;
            y += line.Height;
        }

        layout.Lines = lines;
        layout.SpaceBefore = format.SpaceBefore * zoom;
        layout.ContentHeight = y;
        layout.Height = layout.SpaceBefore + y + format.SpaceAfter * zoom;

        layout.Urls = null;
        if (_detectUrls && length > 4)
        {
            foreach (Match match in s_url.Matches(text))
            {
                int end = match.Index + match.Length;
                while (end > match.Index && ".,;:!?)]}'\"".Contains(text[end - 1], StringComparison.Ordinal))
                {
                    end--;
                }

                (layout.Urls ??= []).Add((match.Index, end));
            }
        }
    }

    /// <summary>The next tab stop after <paramref name="x"/> (paragraph tabs, then every half inch).</summary>
    private float NextTab(NTParaFormat format, float x)
    {
        foreach (int tab in format.Tabs)
        {
            float stop = tab * _zoom;
            if (stop > x + 0.5f)
            {
                return stop;
            }
        }

        float width = DefaultTabWidth * _zoom;
        return ((float)Math.Floor(x / width + 0.0001f) + 1) * width;
    }

    /// <summary>The x of each character boundary of a line, with the alignment and justification applied.</summary>
    private void PlaceLine(Line line, string text, float[] advances, bool[]? hidden, NTParaFormat format, float left, float right, float width, bool isLast)
    {
        float[] xs = new float[line.Length + 1];
        float x = left;
        xs[0] = x;
        for (int i = 0; i < line.Length; i++)
        {
            int k = line.Start + i;
            char c = text[k];
            x += c == '\t' && hidden?[k] != true ? NextTab(format, x) - x : advances[k];
            xs[i + 1] = x;
        }

        // The content without the trailing spaces.
        int visible = line.Length;
        while (visible > 0 && text[line.Start + visible - 1] == ' ')
        {
            visible--;
        }

        float contentRight = xs[visible];
        float available = (Wraps ? right : Math.Max(right == float.MaxValue ? width : right, width)) - left;
        float free = available - (contentRight - left);
        NTRichAlignment alignment = format.Alignment;
        if ((_rightToLeft || format.RightToLeft) && alignment == NTRichAlignment.Left)
        {
            alignment = NTRichAlignment.Right;
        }

        float shift = 0;
        if (free > 0)
        {
            switch (alignment)
            {
                case NTRichAlignment.Center:
                    shift = (float)Math.Floor(free / 2);
                    break;
                case NTRichAlignment.Right:
                    shift = free;
                    break;
                case NTRichAlignment.Justify when !isLast:
                    int spaces = 0;
                    int firstSpace = 0;

                    // Spaces after a tab are not stretched (the tab stop fixes the text after it).
                    for (int i = 0; i < visible; i++)
                    {
                        if (text[line.Start + i] == '\t')
                        {
                            spaces = 0;
                            firstSpace = i + 1;
                        }
                        else if (text[line.Start + i] == ' ')
                        {
                            spaces++;
                        }
                    }

                    if (spaces > 0)
                    {
                        float extra = free / spaces;
                        float added = 0;
                        for (int i = 0; i < line.Length; i++)
                        {
                            xs[i] += added;
                            if (i >= firstSpace && i < visible && text[line.Start + i] == ' ')
                            {
                                added += extra;
                            }
                        }

                        xs[line.Length] += added;
                    }

                    break;
            }
        }

        if (shift != 0)
        {
            for (int i = 0; i < xs.Length; i++)
            {
                xs[i] += shift;
            }
        }

        line.X = xs;
    }

    private void MeasureLineHeight(Line line, NTCharFormat[] formats, NTRichPicture?[]? pictures, NTRichParagraph paragraph, NTParaFormat format)
    {
        float ascent = 0;
        float descent = 0;
        float single = 0;
        int end = Math.Max(line.ContentEnd, Math.Min(line.End, formats.Length));
        for (int i = line.Start; i < end; i++)
        {
            NTCharFormat charFormat = formats[i];
            if ((i > line.Start && ReferenceEquals(charFormat, formats[i - 1]) && pictures?[i] is null) || charFormat.Hidden)
            {
                continue;
            }

            if (pictures?[i] is { } picture)
            {
                float raise = charFormat.Offset * _zoom;
                ascent = Math.Max(ascent, picture.Height * _zoom + raise);
                descent = Math.Max(descent, -raise);
                continue;
            }

            FontInfo info = FontOf(charFormat);
            float r = Raise(charFormat);
            ascent = Math.Max(ascent, info.Ascent + r);
            descent = Math.Max(descent, info.Descent - r);
            single = Math.Max(single, info.Height);
        }

        if (ascent <= 0 && descent <= 0)
        {
            // An empty line: the height of the paragraph mark's font.
            FontInfo info = FontOf(paragraph.Length == 0 ? paragraph.MarkFormat : formats[Math.Max(0, Math.Min(formats.Length - 1, line.Start - 1))]);
            ascent = info.Ascent;
            descent = info.Descent;
            single = info.Height;
        }

        if (single <= 0)
        {
            single = ascent + descent;
        }

        float height = (float)Math.Ceiling(ascent + descent);
        if (format.LineHeight > 0)
        {
            // An exact height (the text keeps its baseline above the descent), or a minimum one.
            float target = (float)Math.Round(format.LineHeight * _zoom);
            if (format.LineHeightExact || target > height)
            {
                ascent += target - height;
                height = target;
            }
        }
        else if (format.LineSpacing > 1)
        {
            height += (float)Math.Round(single * (format.LineSpacing - 1));
        }

        line.Ascent = (float)Math.Ceiling(ascent);
        line.Height = Math.Max(1, height);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Lines
    // ------------------------------------------------------------------------------------------------------------

    internal override int LineCount
    {
        get
        {
            EnsureLayout();
            return _lineCount;
        }
    }

    /// <summary>The paragraph layout and the line in it that display <paramref name="index"/>.</summary>
    private (ParaLayout Layout, int Line) LineAt(int index, bool atLineEnd)
    {
        EnsureLayout();
        (int p, int offset) = _document.Locate(index);
        ParaLayout layout = _layouts[p];
        List<Line> lines = layout.Lines;
        int l = lines.Count - 1;
        for (int i = 0; i < lines.Count; i++)
        {
            if (offset < lines[i].End || (offset == lines[i].End && i == lines.Count - 1))
            {
                l = i;
                break;
            }
        }

        if (offset == lines[l].Start && l > 0 && atLineEnd && lines[l - 1].SoftWrapped)
        {
            l--;
        }

        return (layout, l);
    }

    internal override int LineIndexOf(int index)
    {
        (ParaLayout layout, int line) = LineAt(Math.Clamp(index, 0, _document.Length), atLineEnd: false);
        return layout.FirstLine + line;
    }

    internal override int GetLineStart(int line)
    {
        EnsureLayout();
        if (line < 0 || line >= _lineCount)
        {
            return -1;
        }

        ParaLayout layout = LayoutOfLine(line);
        return layout.Start + layout.Lines[line - layout.FirstLine].Start;
    }

    /// <summary>The number of characters of a visual line (EM_LINELENGTH).</summary>
    internal int GetLineLength(int line)
    {
        EnsureLayout();
        if (line < 0 || line >= _lineCount)
        {
            return 0;
        }

        ParaLayout layout = LayoutOfLine(line);
        return layout.Lines[line - layout.FirstLine].Length;
    }

    private ParaLayout LayoutOfLine(int line)
    {
        int lo = 0;
        int hi = _layouts.Count - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (_layouts[mid].FirstLine <= line)
            {
                lo = mid;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return _layouts[lo];
    }

    internal override int CaretLine
    {
        get
        {
            (ParaLayout layout, int line) = LineAt(_caret, _caretAtLineEnd);
            return layout.FirstLine + line;
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Coordinates
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The client x of a document x.</summary>
    private float ClientX(float x) => _textArea.X + x - _scrollX;

    private float ClientY(float y) => _textArea.Y + y - _scrollY;

    private static float LineTop(ParaLayout layout, Line line) => layout.Y + layout.SpaceBefore + line.Top;

    internal override Point GetPositionFromIndex(int index) => GetPositionFromIndex(index, atLineEnd: false);

    private Point GetPositionFromIndex(int index, bool atLineEnd)
    {
        index = Math.Clamp(index, 0, _document.Length);
        (ParaLayout layout, int l) = LineAt(index, atLineEnd);
        Line line = layout.Lines[l];
        int offset = Math.Clamp(index - layout.Start - line.Start, 0, line.Length);
        float x = layout.X + CaretX(line, offset);
        return new Point((int)Math.Round(ClientX(x)), (int)Math.Round(ClientY(LineTop(layout, line))));
    }

    internal override int GetIndexFromPosition(Point point) => GetIndexFromPosition(point, out _);

    internal override int LineHeightAt(int index)
    {
        (ParaLayout layout, int l) = LineAt(Math.Clamp(index, 0, _document.Length), atLineEnd: false);
        return Math.Max(1, (int)Math.Ceiling(layout.Lines[l].Height));
    }

    private int GetIndexFromPosition(Point point, out bool atLineEnd)
    {
        EnsureLayout();
        float x = point.X - _textArea.X + _scrollX;
        float y = point.Y - _textArea.Y + _scrollY;
        ParaLayout layout = LayoutAt(x, y);
        int l = 0;
        float top = layout.Y + layout.SpaceBefore;
        for (int i = 0; i < layout.Lines.Count; i++)
        {
            l = i;
            if (y < top + layout.Lines[i].Top + layout.Lines[i].Height)
            {
                break;
            }
        }

        return layout.Start + IndexFromX(layout, l, x - layout.X, out atLineEnd);
    }

    /// <summary>The paragraph at a document point: the one whose box contains it vertically (and horizontally in a table).</summary>
    private ParaLayout LayoutAt(float x, float y)
    {
        List<ParaLayout> layouts = _layouts;
        if (y < 0)
        {
            return layouts[0];
        }

        for (int i = 0; i < layouts.Count; i++)
        {
            ParaLayout layout = layouts[i];
            if (!layout.CellBounds.IsEmpty)
            {
                RectangleF cell = layout.CellBounds;
                if (y < cell.Bottom)
                {
                    // The row: the cell under the point, or the nearest one; in the cell, the paragraph under the point.
                    ParaLayout best = layout;
                    float row = cell.Y;
                    for (int j = i; j < layouts.Count && !layouts[j].CellBounds.IsEmpty && layouts[j].CellBounds.Y == row; j++)
                    {
                        ParaLayout candidate = layouts[j];
                        if (x >= candidate.CellBounds.X && (candidate.CellBounds.X != best.CellBounds.X || y >= candidate.Y))
                        {
                            best = candidate;
                        }
                    }

                    return best;
                }

                continue;
            }

            if (y < layout.Y + layout.Height)
            {
                return layout;
            }
        }

        return layouts[^1];
    }

    /// <summary>The paragraph offset nearest to <paramref name="x"/> (relative to the box) in a line.</summary>
    private int IndexFromX(ParaLayout layout, int l, float x, out bool atLineEnd)
    {
        Line line = layout.Lines[l];
        string text = layout.Paragraph.Text;
        atLineEnd = false;
        if (line.Bidi is { } bidi)
        {
            int offset = BidiIndexFromX(line, bidi, text, x);
            atLineEnd = offset == line.Length && line.SoftWrapped && l < layout.Lines.Count - 1;
            return line.Start + offset;
        }

        for (int i = 0; i < line.Length; i++)
        {
            float mid = (line.X[i] + line.X[i + 1]) / 2;
            if (x < mid)
            {
                return line.Start + i;
            }

            if (i + 1 < line.Length && char.IsLowSurrogate(text[line.Start + i + 1]))
            {
                i++;
            }
        }

        atLineEnd = line.SoftWrapped && l < layout.Lines.Count - 1;
        return line.ContentEnd;
    }

    /// <summary>The URL or link at a client point: the address, the start and the length; or null.</summary>
    internal (string Link, int Start, int Length)? LinkAt(Point point)
    {
        EnsureLayout();
        float x = point.X - _textArea.X + _scrollX;
        float y = point.Y - _textArea.Y + _scrollY;
        if (!_textArea.Contains(point))
        {
            return null;
        }

        ParaLayout layout = LayoutAt(x, y);
        float top = layout.Y + layout.SpaceBefore;
        foreach (Line line in layout.Lines)
        {
            if (y < top + line.Top || y >= top + line.Top + line.Height)
            {
                continue;
            }

            float lx = x - layout.X;
            for (int i = 0; i < line.Length; i++)
            {
                (float left, float right) = CharEdges(line, i);
                if (lx >= left && lx < right)
                {
                    int offset = line.Start + i;
                    NTCharFormat format = layout.Paragraph.FormatAt(offset);
                    if (format.Link is { } link)
                    {
                        // The extent of the link.
                        int s = offset;
                        int e = offset;
                        while (s > 0 && layout.Paragraph.FormatAt(s - 1).Link == link)
                        {
                            s--;
                        }

                        while (e < layout.Paragraph.Length && layout.Paragraph.FormatAt(e).Link == link)
                        {
                            e++;
                        }

                        return (link, layout.Start + s, e - s);
                    }

                    if (layout.Urls is { } urls)
                    {
                        foreach ((int us, int ue) in urls)
                        {
                            if (offset >= us && offset < ue)
                            {
                                return (layout.Paragraph.Text[us..ue], layout.Start + us, ue - us);
                            }
                        }
                    }

                    return null;
                }
            }
        }

        return null;
    }

    internal override Rectangle CaretBounds
    {
        get
        {
            int index = Math.Clamp(_caret, 0, _document.Length);
            (ParaLayout layout, int l) = LineAt(index, _caretAtLineEnd);
            Line line = layout.Lines[l];
            int offset = Math.Clamp(index - layout.Start - line.Start, 0, line.Length);
            float x = layout.X + CaretX(line, offset);
            NTCharFormat format = _insertionFormat ?? _document.InsertionFormat(index);
            FontInfo info = FontOf(format);
            float raise = Raise(format);
            float top = LineTop(layout, line) + line.Ascent - info.Ascent - raise;
            float height = info.Ascent + info.Descent;
            int width = CaretWidth;
            if (OverwriteMode && SelectionLength == 0 && offset < line.Length)
            {
                (float left, float right) = CharEdges(line, offset);
                width = Math.Max(width, (int)Math.Round(right - left));
                x = Math.Min(x, layout.X + left);
            }

            return new Rectangle((int)Math.Round(ClientX(x)), (int)Math.Round(ClientY(top)), width, (int)Math.Ceiling(height));
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Scrolling
    // ------------------------------------------------------------------------------------------------------------

    internal int ScrollY => _scrollY;

    internal override int VerticalScrollPosition
    {
        get
        {
            EnsureLayout();
            return _scrollY;
        }
    }

    internal override int VerticalScrollMaxPosition
    {
        get
        {
            EnsureLayout();
            return _multiline ? Math.Max(0, (int)Math.Ceiling(_contentHeight) - _textArea.Height) : 0;
        }
    }

    internal override int VerticalScrollExtent
    {
        get
        {
            EnsureLayout();
            return (int)Math.Ceiling(_contentHeight);
        }
    }

    internal override int VerticalScrollPage => Math.Max(1, _textArea.Height);

    internal override int VerticalScrollLine => Math.Max(1, (int)Math.Round(_font.Height * _zoom));

    internal override int ScrollX
    {
        get
        {
            EnsureLayout();
            return _scrollX;
        }
    }

    internal override int ContentWidth
    {
        get
        {
            EnsureLayout();
            return (int)Math.Ceiling(_contentWidth) + CaretWidth;
        }
    }

    internal override int MaxScrollX
    {
        get
        {
            EnsureLayout();
            if (Wraps && _rightMargin <= 0)
            {
                return 0;
            }

            return Math.Max(0, ContentWidth - _textArea.Width);
        }
    }

    /// <summary>The height of the content in pixels.</summary>
    internal int ContentHeight
    {
        get
        {
            EnsureLayout();
            return (int)Math.Ceiling(_contentHeight);
        }
    }

    private void ClampScroll()
    {
        int maxY = _multiline ? Math.Max(0, (int)Math.Ceiling(_contentHeight) - _textArea.Height) : 0;
        _scrollY = Math.Clamp(_scrollY, 0, maxY);
        int maxX = Wraps && _rightMargin <= 0 ? 0 : Math.Max(0, (int)Math.Ceiling(_contentWidth) + CaretWidth - _textArea.Width);
        _scrollX = Math.Clamp(_scrollX, 0, maxX);
    }

    internal override void ScrollTo(int vertical, int scrollX)
    {
        EnsureLayout();
        int y = Math.Clamp(vertical, 0, VerticalScrollMaxPosition);
        int x = Math.Clamp(scrollX, 0, MaxScrollX);
        if (y != _scrollY || x != _scrollX)
        {
            _scrollY = y;
            _scrollX = x;
            OnScrollChanged();
        }
    }

    internal override void EnsureCaretVisible()
    {
        if (_textArea.Width <= 0 || _textArea.Height <= 0)
        {
            return;
        }

        EnsureLayout();
        int index = Math.Clamp(_caret, 0, _document.Length);
        (ParaLayout layout, int l) = LineAt(index, _caretAtLineEnd);
        Line line = layout.Lines[l];
        float top = LineTop(layout, line);
        int scrollY = _scrollY;
        int scrollX = _scrollX;
        if (top < scrollY)
        {
            scrollY = (int)Math.Floor(top);
        }
        else if (top + line.Height > scrollY + _textArea.Height)
        {
            scrollY = (int)Math.Ceiling(top + line.Height - _textArea.Height);
        }

        if (MaxScrollX > 0 || _scrollX > 0)
        {
            int offset = Math.Clamp(index - layout.Start - line.Start, 0, line.Length);
            int caretX = (int)Math.Round(layout.X + CaretX(line, offset));
            if (caretX < scrollX)
            {
                scrollX = Math.Max(0, caretX - _textArea.Width / 4);
            }
            else if (caretX + CaretWidth > scrollX + _textArea.Width)
            {
                scrollX = caretX + CaretWidth - _textArea.Width + _textArea.Width / 4;
            }
        }

        scrollY = Math.Clamp(scrollY, 0, VerticalScrollMaxPosition);
        scrollX = Math.Clamp(scrollX, 0, MaxScrollX);
        if (scrollY != _scrollY || scrollX != _scrollX)
        {
            _scrollY = scrollY;
            _scrollX = scrollX;
            OnScrollChanged();
        }
    }

    /// <summary>The first visible line (EM_GETFIRSTVISIBLELINE).</summary>
    internal int FirstVisibleLine
    {
        get
        {
            EnsureLayout();
            float y = _scrollY;
            foreach (ParaLayout layout in _layouts)
            {
                float top = layout.Y + layout.SpaceBefore;
                for (int i = 0; i < layout.Lines.Count; i++)
                {
                    if (top + layout.Lines[i].Top + layout.Lines[i].Height > y)
                    {
                        return layout.FirstLine + i;
                    }
                }
            }

            return Math.Max(0, _lineCount - 1);
        }
    }

    /// <summary>The number of lines that fit in the view, with the height of the control's font.</summary>
    internal int VisibleLineCount => Math.Max(1, _textArea.Height / VerticalScrollLine);
}
