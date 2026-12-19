// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.CompilerServices;

namespace System.Windows.Forms;

// Measurement, line layout (word wrap), coordinates and scrolling.
internal sealed partial class NTTextEditor
{
    /// <summary>A visual line: <see cref="Length"/> displayed characters, then the line break (if any) up to <see cref="End"/>.</summary>
    private struct Line
    {
        public int Start;
        public int Length;
        public int End;
        public float Width;

        public readonly int ContentEnd => Start + Length;

        /// <summary>Whether the line ends with a soft (word wrap) break.</summary>
        public readonly bool IsSoftWrapped => End == Start + Length;
    }

    private readonly List<Line> _lines = [new Line()];
    private float _maxLineWidth;
    private FontMetrics? _metrics;

    // Scroll state: the first visible line (multi-line) and the horizontal offset in pixels.
    private int _firstLine;
    private int _scrollX;

    // ------------------------------------------------------------------------------------------------------------
    // Font metrics
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Per-font advance widths, shared by all editors using the same <see cref="Font"/> instance: hinted (grayscale
    ///  text, <see cref="TextRenderingHint.AntiAliasGridFit"/>) or nominal (ClearType text, which keeps the advances of
    ///  unhinted text).
    /// </summary>
    internal sealed class FontMetrics
    {
        private static readonly ConditionalWeakTable<Font, FontMetrics> s_cache = [];
        private static readonly ConditionalWeakTable<Font, FontMetrics> s_nominalCache = [];

        [ThreadStatic]
        private static Graphics? t_graphics;

        [ThreadStatic]
        private static Graphics? t_nominalGraphics;

        private readonly Font _font;
        private readonly Dictionary<int, float> _advances = [];
        private readonly float[] _ascii = new float[128];

        private FontMetrics(Font font, bool nominal)
        {
            _font = font;
            Nominal = nominal;
            Array.Fill(_ascii, -1);
            LineHeight = font.Height;
            string sample = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";
            float total = 0;
            foreach (char c in sample)
            {
                total += GetAdvance(c);
            }

            AverageCharWidth = (float)Math.Round(total / sample.Length);
            TabWidth = Math.Max(1, AverageCharWidth * 8);
        }

        internal static FontMetrics Get(Font font, bool nominal = false)
            => nominal ? s_nominalCache.GetValue(font, f => new FontMetrics(f, nominal: true)) : s_cache.GetValue(font, f => new FontMetrics(f, nominal: false));

        /// <summary>Whether the advances are those of unhinted text (ClearType).</summary>
        internal bool Nominal { get; }

        /// <summary>The hint the advances are measured with.</summary>
        internal TextRenderingHint MeasureHint => Nominal ? TextRenderingHint.AntiAlias : RenderingHint;

        internal int LineHeight { get; }

        internal float AverageCharWidth { get; }

        /// <summary>The distance between tab stops (EDIT: 32 dialog units, 8 average characters).</summary>
        internal float TabWidth { get; }

        /// <summary>The string format text is measured and drawn with.</summary>
        internal static StringFormat Format { get; } = CreateFormat();

        private static StringFormat CreateFormat()
        {
            StringFormat format = (StringFormat)StringFormat.GenericTypographic.Clone();
            format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
            format.Trimming = StringTrimming.None;
            format.HotkeyPrefix = Drawing.Text.HotkeyPrefix.None;
            return format;
        }

        internal const TextRenderingHint RenderingHint = TextRenderingHint.AntiAliasGridFit;

        private Graphics MeasureGraphics
        {
            get
            {
                ref Graphics? graphics = ref Nominal ? ref t_nominalGraphics : ref t_graphics;
                if (graphics is null)
                {
                    Bitmap bitmap = new(1, 1, PixelFormat.Format32bppArgb);
                    graphics = Graphics.FromImage(bitmap);
                    graphics.TextRenderingHint = MeasureHint;
                    graphics.PageUnit = GraphicsUnit.Pixel;
                }

                return graphics;
            }
        }

        internal float GetAdvance(char c)
        {
            if (c < 128)
            {
                float cached = _ascii[c];
                if (cached < 0)
                {
                    cached = _ascii[c] = c < 0x20 ? 0 : Measure(c.ToString());
                }

                return cached;
            }

            if (!_advances.TryGetValue(c, out float advance))
            {
                advance = char.IsSurrogate(c) ? 0 : Measure(c.ToString());
                _advances[c] = advance;
            }

            return advance;
        }

        internal float GetAdvance(int codePoint)
        {
            if (codePoint < 0x10000)
            {
                return GetAdvance((char)codePoint);
            }

            if (!_advances.TryGetValue(codePoint, out float advance))
            {
                advance = Measure(char.ConvertFromUtf32(codePoint));
                _advances[codePoint] = advance;
            }

            return advance;
        }

        private float Measure(string s) => MeasureGraphics.MeasureString(s, _font, new SizeF(0, 0), Format).Width;
    }

    private FontMetrics Metrics => _metrics ??= FontMetrics.Get(_font, _clearType);

    internal int LineHeight => Metrics.LineHeight;

    internal static StringFormat DrawFormat => FontMetrics.Format;

    internal static TextRenderingHint DrawRenderingHint => FontMetrics.RenderingHint;

    /// <summary>
    ///  The advance of the character at <paramref name="index"/> when it starts at <paramref name="x"/> (tabs
    ///  advance to the next tab stop). Line breaks and the low half of surrogate pairs have no width.
    /// </summary>
    private float AdvanceAt(int index, float x)
    {
        char c = _text[index];
        if (c == '\t')
        {
            float tab = Metrics.TabWidth;
            return ((float)Math.Floor(x / tab + 0.0001f) + 1) * tab - x;
        }

        if (_passwordChar != '\0')
        {
            return char.IsLowSurrogate(c) && index > 0 && char.IsHighSurrogate(_text[index - 1]) ? 0 : Metrics.GetAdvance(_passwordChar);
        }

        if (char.IsHighSurrogate(c) && index + 1 < _text.Length && char.IsLowSurrogate(_text[index + 1]))
        {
            return Metrics.GetAdvance(char.ConvertToUtf32(c, _text[index + 1]));
        }

        return Metrics.GetAdvance(c);
    }

    /// <summary>The width of the characters from <paramref name="start"/> to <paramref name="end"/>, from a line start.</summary>
    private float MeasureRange(int lineStart, int start, int end)
    {
        float x = 0;
        for (int i = lineStart; i < end; i++)
        {
            x += AdvanceAt(i, x);
        }

        if (start == lineStart)
        {
            return x;
        }

        return x - MeasureRange(lineStart, lineStart, start);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Layout
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The width available for text before wrapping (the caret needs one pixel at the end).</summary>
    private float WrapWidth => Math.Max(1, _textArea.Width - CaretWidth);

    private static int CaretWidth => Math.Max(1, SystemInformation.CaretWidth);

    private void RelayoutAll()
    {
        _lines.Clear();
        if (!_multiline)
        {
            _lines.Add(WithBidiWidth(new Line { Start = 0, Length = _text.Length, End = _text.Length, Width = MeasureRange(0, 0, _text.Length) }));
        }
        else
        {
            LayoutParagraphs(0, _text.Length, toEnd: true, _lines);
        }

        UpdateMaxWidth();
        ClampScroll();
        OnScrollChanged();
    }

    /// <summary>Lays out the text after replacing <paramref name="removed"/> characters at <paramref name="start"/> by <paramref name="inserted"/>.</summary>
    private void RelayoutRange(int start, int removed, int inserted)
    {
        if (!_multiline)
        {
            _lines[0] = WithBidiWidth(new Line { Start = 0, Length = _text.Length, End = _text.Length, Width = MeasureRange(0, 0, _text.Length) });
            _maxLineWidth = _lines[0].Width;
            ClampScroll();
            OnScrollChanged();
            return;
        }

        int delta = inserted - removed;

        // The paragraphs touched by the change (old line indexes), extended by one paragraph on each side so that line
        // breaks created or split by the change (CR + LF) are laid out again.
        int first = ParagraphFirstLine(LineIndexOf(start));
        if (first > 0)
        {
            first = ParagraphFirstLine(first - 1);
        }

        int last = ParagraphLastLine(LineIndexOf(Math.Min(start + removed, _lines[^1].End)));
        if (last < _lines.Count - 1)
        {
            last = ParagraphLastLine(last + 1);
        }

        bool toEnd = last == _lines.Count - 1;
        int layoutStart = _lines[first].Start;
        int layoutEnd = toEnd ? _text.Length : _lines[last].End + delta;

        List<Line> fresh = [];
        LayoutParagraphs(layoutStart, layoutEnd, toEnd, fresh);

        _lines.RemoveRange(first, last - first + 1);
        _lines.InsertRange(first, fresh);
        if (delta != 0)
        {
            Span<Line> lines = Runtime.InteropServices.CollectionsMarshal.AsSpan(_lines);
            for (int i = first + fresh.Count; i < lines.Length; i++)
            {
                lines[i].Start += delta;
                lines[i].End += delta;
            }
        }

        UpdateMaxWidth();
        ClampScroll();
        OnScrollChanged();
    }

    private void UpdateMaxWidth()
    {
        float max = 0;
        foreach (Line line in Runtime.InteropServices.CollectionsMarshal.AsSpan(_lines))
        {
            if (line.Width > max)
            {
                max = line.Width;
            }
        }

        _maxLineWidth = max;
    }

    private int ParagraphFirstLine(int line)
    {
        while (line > 0 && _lines[line - 1].IsSoftWrapped)
        {
            line--;
        }

        return line;
    }

    private int ParagraphLastLine(int line)
    {
        while (line < _lines.Count - 1 && _lines[line].IsSoftWrapped)
        {
            line++;
        }

        return line;
    }

    /// <summary>Lays out the paragraphs from <paramref name="start"/> (a paragraph start) up to <paramref name="end"/>.</summary>
    private void LayoutParagraphs(int start, int end, bool toEnd, List<Line> output)
    {
        int p = start;
        while (true)
        {
            int e = p;
            while (e < _text.Length && !IsLineBreak(_text[e]))
            {
                e++;
            }

            int breakLength = e >= _text.Length ? 0 : (_text[e] == '\r' && e + 1 < _text.Length && _text[e + 1] == '\n') ? 2 : 1;
            LayoutParagraph(p, e, breakLength, output);
            if (breakLength == 0)
            {
                break;
            }

            p = e + breakLength;
            if (!toEnd && p >= end)
            {
                break;
            }
        }
    }

    private void LayoutParagraph(int start, int end, int breakLength, List<Line> output)
    {
        if (!_wordWrap)
        {
            output.Add(WithBidiWidth(new Line { Start = start, Length = end - start, End = end + breakLength, Width = MeasureRange(start, start, end) }));
            return;
        }

        float wrapWidth = WrapWidth;
        int lineStart = start;
        int lastBreak = -1;
        float x = 0;
        int i = start;
        while (i < end)
        {
            char c = _text[i];
            float advance = AdvanceAt(i, x);
            if (c is ' ' or '\t' || (char.IsWhiteSpace(c) && c != ' '))
            {
                // White space never wraps: it hangs past the end of the line.
                x += advance;
                i++;
                lastBreak = i;
                continue;
            }

            if (x + advance > wrapWidth && i > lineStart && !char.IsLowSurrogate(c))
            {
                int breakAt = lastBreak > lineStart ? lastBreak : i;
                output.Add(WithBidiWidth(new Line { Start = lineStart, Length = breakAt - lineStart, End = breakAt, Width = MeasureRange(lineStart, lineStart, breakAt) }));
                lineStart = breakAt;
                lastBreak = -1;
                x = MeasureRange(lineStart, lineStart, i);
                continue;
            }

            x += advance;
            i++;
        }

        output.Add(WithBidiWidth(new Line { Start = lineStart, Length = end - lineStart, End = end + breakLength, Width = x }));
    }

    // ------------------------------------------------------------------------------------------------------------
    // Lines
    // ------------------------------------------------------------------------------------------------------------

    internal override int LineCount => _lines.Count;

    /// <summary>The visual line containing <paramref name="index"/> (EM_LINEFROMCHAR).</summary>
    internal override int LineIndexOf(int index)
    {
        if (index <= 0)
        {
            return 0;
        }

        int lo = 0;
        int hi = _lines.Count - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (_lines[mid].Start <= index)
            {
                lo = mid;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return lo;
    }

    /// <summary>The first character of a visual line (EM_LINEINDEX), or -1.</summary>
    internal override int GetLineStart(int line) => line >= 0 && line < _lines.Count ? _lines[line].Start : -1;

    /// <summary>The number of displayed characters of a visual line (EM_LINELENGTH).</summary>
    internal int GetLineLength(int line) => line >= 0 && line < _lines.Count ? _lines[line].Length : 0;

    /// <summary>The line the caret is displayed on (taking the wrap affinity into account).</summary>
    internal override int CaretLine => DisplayLineOf(_caret, _caretAtLineEnd);

    private int DisplayLineOf(int index, bool atLineEnd)
    {
        int line = LineIndexOf(index);
        if (atLineEnd && line > 0 && _lines[line].Start == index && _lines[line - 1].IsSoftWrapped)
        {
            line--;
        }

        return line;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Coordinates
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The offset of a line for the alignment, in content coordinates.</summary>
    private float AlignmentOffset(in Line line)
    {
        if (_alignment == HorizontalAlignment.Left)
        {
            return 0;
        }

        float free = WrapWidth - line.Width;
        if (free <= 0)
        {
            return 0;
        }

        return _alignment == HorizontalAlignment.Right ? free : (float)Math.Floor(free / 2);
    }

    /// <summary>The x coordinate (content coordinates, without scrolling) of <paramref name="index"/> in a line.</summary>
    private float XOf(int lineIndex, int index)
    {
        Line line = _lines[lineIndex];
        index = Math.Clamp(index, line.Start, line.ContentEnd);
        if (UsesBidi(line))
        {
            return AlignmentOffset(line) + BidiX(line, index);
        }

        return AlignmentOffset(line) + MeasureRange(line.Start, line.Start, index);
    }

    private int LineTop(int lineIndex) => _textArea.Y + (lineIndex - _firstLine) * LineHeight;

    /// <summary>The client position of the character at <paramref name="index"/> (EM_POSFROMCHAR).</summary>
    internal override Point GetPositionFromIndex(int index) => GetPositionFromIndex(index, atLineEnd: false);

    private Point GetPositionFromIndex(int index, bool atLineEnd)
    {
        index = Math.Clamp(index, 0, _text.Length);
        int line = DisplayLineOf(index, atLineEnd);
        float x = XOf(line, index);
        return new Point(_textArea.X + (int)Math.Round(x) - _scrollX, LineTop(line));
    }

    /// <summary>The character nearest to a client point (EM_CHARFROMPOS).</summary>
    internal override int GetIndexFromPosition(Point point) => GetIndexFromPosition(point, out _);

    private int GetIndexFromPosition(Point point, out bool atLineEnd)
    {
        int line = _multiline ? _firstLine + (int)Math.Floor((point.Y - _textArea.Y) / (double)LineHeight) : 0;
        line = Math.Clamp(line, 0, _lines.Count - 1);
        return IndexFromX(line, point.X - _textArea.X + _scrollX, out atLineEnd);
    }

    private int IndexFromX(int lineIndex, float x, out bool atLineEnd)
    {
        Line line = _lines[lineIndex];
        x -= AlignmentOffset(line);
        if (UsesBidi(line))
        {
            int index = BidiIndexFromX(line, x);
            atLineEnd = index == line.ContentEnd && line.IsSoftWrapped && lineIndex < _lines.Count - 1;
            return index;
        }

        float position = 0;
        int i = line.Start;
        atLineEnd = false;
        while (i < line.ContentEnd)
        {
            int next = i + 1;
            float advance = AdvanceAt(i, position);
            if (next < line.ContentEnd && char.IsLowSurrogate(_text[next]))
            {
                next++;
            }

            if (x < position + advance / 2)
            {
                return i;
            }

            position += advance;
            i = next;
        }

        // Past the end of the line: a wrapped line puts the caret at its end, before the next line.
        atLineEnd = line.IsSoftWrapped && lineIndex < _lines.Count - 1;
        return line.ContentEnd;
    }

    /// <summary>The caret rectangle in client coordinates.</summary>
    internal override Rectangle CaretBounds
    {
        get
        {
            Point p = GetPositionFromIndex(_caret, _caretAtLineEnd);
            int width = CaretWidth;
            if (OverwriteMode && SelectionLength == 0 && _caret < _text.Length && !IsLineBreak(_text[_caret]))
            {
                int line = CaretLine;
                width = Math.Max(width, (int)Math.Round(XOf(line, NextCharIndex(_caret)) - XOf(line, _caret)));
            }

            return new Rectangle(p.X, p.Y, width, LineHeight);
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Scrolling
    // ------------------------------------------------------------------------------------------------------------

    internal override int VerticalScrollPosition => _firstLine;

    internal override int VerticalScrollMaxPosition => MaxFirstLine;

    internal override int VerticalScrollExtent => _lines.Count;

    internal override int VerticalScrollPage => VisibleLineCount;

    internal override int VerticalScrollLine => 1;

    /// <summary>The first visible line (EM_GETFIRSTVISIBLELINE).</summary>
    internal int FirstVisibleLine => _firstLine;

    /// <summary>The horizontal scroll offset in pixels.</summary>
    internal override int ScrollX => _scrollX;

    /// <summary>The number of lines that fit entirely in the view (at least one).</summary>
    internal int VisibleLineCount => Math.Max(1, _textArea.Height / Math.Max(1, LineHeight));

    /// <summary>The widest line, for the horizontal scroll range.</summary>
    internal override int ContentWidth => (int)Math.Ceiling(_maxLineWidth) + CaretWidth;

    /// <summary>The largest <see cref="FirstVisibleLine"/>.</summary>
    internal int MaxFirstLine => _multiline ? Math.Max(0, _lines.Count - VisibleLineCount) : 0;

    /// <summary>The largest <see cref="ScrollX"/> the scroll bar offers.</summary>
    internal override int MaxScrollX => IsWrapping ? 0 : Math.Max(0, ContentWidth - _textArea.Width);

    private void ClampScroll()
    {
        _firstLine = Math.Clamp(_firstLine, 0, MaxFirstLine);
        if (IsWrapping)
        {
            _scrollX = 0;
        }
        else if (_scrollX > Math.Max(MaxScrollX, 0) && !CaretBeyondContent())
        {
            _scrollX = Math.Max(MaxScrollX, 0);
        }
    }

    // The single-line jump scrolling can leave the view past the end of the content while the caret is there.
    private bool CaretBeyondContent() => !_multiline && _scrollX > 0 && GetPositionFromIndex(_caret).X >= _textArea.X;

    /// <summary>Scrolls to a line and horizontal offset (EM_LINESCROLL / WM_VSCROLL / WM_HSCROLL).</summary>
    internal override void ScrollTo(int firstLine, int scrollX)
    {
        int line = Math.Clamp(firstLine, 0, MaxFirstLine);
        int x = IsWrapping ? 0 : Math.Clamp(scrollX, 0, Math.Max(MaxScrollX, 0));
        if (line != _firstLine || x != _scrollX)
        {
            _firstLine = line;
            _scrollX = x;
            OnScrollChanged();
        }
    }

    /// <summary>Scrolls the view so that the caret is visible (EM_SCROLLCARET).</summary>
    internal override void EnsureCaretVisible()
    {
        if (_textArea.Width <= 0 || _textArea.Height <= 0)
        {
            return;
        }

        int firstLine = _firstLine;
        int scrollX = _scrollX;

        if (_multiline)
        {
            int caretLine = CaretLine;
            int visible = VisibleLineCount;
            if (caretLine < firstLine)
            {
                firstLine = caretLine;
            }
            else if (caretLine >= firstLine + visible)
            {
                firstLine = caretLine - visible + 1;
            }

            firstLine = Math.Clamp(firstLine, 0, MaxFirstLine);
        }

        if (!IsWrapping)
        {
            int caretX = (int)Math.Round(XOf(CaretLine, _caret));
            int width = _textArea.Width;
            if (caretX < scrollX)
            {
                // Like EDIT: jump back by a quarter of the view.
                scrollX = Math.Max(0, caretX - (_multiline ? 0 : width / 4));
            }
            else if (caretX + CaretWidth > scrollX + width)
            {
                // Like EDIT: jump forward so that the caret is three quarters into the view.
                scrollX = _multiline ? caretX + CaretWidth - width : Math.Max(0, caretX - width * 3 / 4);
            }

            if (!_multiline && _alignment != HorizontalAlignment.Left && _maxLineWidth + CaretWidth <= width)
            {
                scrollX = 0;
            }
        }
        else
        {
            scrollX = 0;
        }

        if (firstLine != _firstLine || scrollX != _scrollX)
        {
            _firstLine = firstLine;
            _scrollX = scrollX;
            OnScrollChanged();
        }
    }
}
