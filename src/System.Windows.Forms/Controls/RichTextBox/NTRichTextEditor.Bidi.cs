// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// Bidirectional text: a line that contains right-to-left characters (Hebrew, Arabic...), or any line of a right-to-left
// paragraph, is reordered across its formatted runs with the rules of NTTextEditor.Bidi.cs (strong characters keep their
// direction, numbers are left to right, neutrals between two characters of the same direction take it, the others the
// paragraph direction), then the levels are reversed (rule L2 of the Unicode bidirectional algorithm). The caret, the
// hit testing and the selection use the visual position of each character; Left and Right move the caret visually on
// such lines, as RichEdit does.
internal sealed partial class NTRichTextEditor
{
    // A wide box for drawing a right-to-left segment from its left edge (Far is the left side in that direction).
    private const float BidiBoxWidth = 100_000f;

    private static readonly StringFormat s_rtlDrawFormat = CreateRtlDrawFormat();

    /// <summary>The visual layout of a bidirectional line (character offsets are relative to the line).</summary>
    private sealed class BidiLine
    {
        /// <summary>The left and right edges of each character, relative to the paragraph box.</summary>
        public required float[] Left;
        public required float[] Right;

        /// <summary>Whether each character is laid out right to left (an odd embedding level).</summary>
        public required bool[] RightToLeft;

        /// <summary>The characters in visual order, left to right.</summary>
        public required int[] Visual;

        /// <summary>Whether the paragraph direction is right to left.</summary>
        public required bool ParagraphRightToLeft;
    }

    private static StringFormat CreateRtlDrawFormat()
    {
        StringFormat format = (StringFormat)NTTextEditor.DrawFormat.Clone();
        format.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
        format.Alignment = StringAlignment.Far;
        return format;
    }

    /// <summary>Whether a paragraph is laid out right to left (RightToLeft, or an RTL paragraph).</summary>
    private bool IsRightToLeftParagraph(NTParaFormat format) => _rightToLeft || format.RightToLeft;

    /// <summary>Lays out a line visually when it needs the bidirectional algorithm (sets <c>line.Bidi</c>).</summary>
    private void LayoutBidi(Line line, string text, NTParaFormat format)
    {
        line.Bidi = null;
        if (line.Length == 0)
        {
            return;
        }

        bool rtl = IsRightToLeftParagraph(format);
        if (!rtl)
        {
            bool any = false;
            for (int i = line.Start; i < line.ContentEnd && !any; i++)
            {
                any = NTTextEditor.IsRightToLeftChar(text[i]);
            }

            if (!any)
            {
                return;
            }
        }

        int length = line.Length;
        int[] levels = ResolveLevels(text, line.Start, length, rtl);

        // Rule L2: from the highest level down to the lowest odd one, reverse every run at that level or higher.
        int[] visual = new int[length];
        for (int i = 0; i < length; i++)
        {
            visual[i] = i;
        }

        int max = 0;
        int minOdd = int.MaxValue;
        foreach (int level in levels)
        {
            max = Math.Max(max, level);
            if ((level & 1) != 0)
            {
                minOdd = Math.Min(minOdd, level);
            }
        }

        for (int level = max; level >= Math.Min(minOdd, max + 1) && level > 0; level--)
        {
            int i = 0;
            while (i < length)
            {
                if (levels[visual[i]] < level)
                {
                    i++;
                    continue;
                }

                int j = i;
                while (j < length && levels[visual[j]] >= level)
                {
                    j++;
                }

                Array.Reverse(visual, i, j - i);
                i = j;
            }
        }

        // A surrogate pair stays in logical order.
        for (int v = 0; v + 1 < length; v++)
        {
            if (char.IsLowSurrogate(text[line.Start + visual[v]]) && visual[v + 1] == visual[v] - 1)
            {
                (visual[v], visual[v + 1]) = (visual[v + 1], visual[v]);
                v++;
            }
        }

        // The widths of the logical layout (alignment, justification and tabs included), placed in visual order. The
        // trailing spaces of a right-to-left line go to its left, outside the aligned text.
        float trailing = 0;
        for (int i = length - 1; i >= 0 && text[line.Start + i] == ' '; i--)
        {
            trailing += line.X[i + 1] - line.X[i];
        }

        float[] left = new float[length];
        float[] right = new float[length];
        bool[] rtlChars = new bool[length];
        float x = line.X[0] - (rtl ? trailing : 0);
        foreach (int i in visual)
        {
            left[i] = x;
            x += line.X[i + 1] - line.X[i];
            right[i] = x;
            rtlChars[i] = (levels[i] & 1) != 0;
        }

        line.Bidi = new BidiLine { Left = left, Right = right, RightToLeft = rtlChars, Visual = visual, ParagraphRightToLeft = rtl };
    }

    /// <summary>The embedding level of each character of a line (0/1 in a left-to-right paragraph, 1/2 in a right-to-left one).</summary>
    private static int[] ResolveLevels(string text, int start, int length, bool rtl)
    {
        // 1 = right to left, -1 = left to right, 2 = a number, 0 = neutral.
        int[] types = new int[length];
        for (int i = 0; i < length; i++)
        {
            char c = text[start + i];
            types[i] = NTTextEditor.IsRightToLeftChar(c) ? 1 : char.IsDigit(c) ? 2 : char.IsLetter(c) || char.IsSurrogate(c) ? -1 : 0;
        }

        int ltrLevel = rtl ? 2 : 0;
        int paragraphLevel = rtl ? 1 : 0;
        int[] levels = new int[length];
        int previousStrong = rtl ? 1 : -1;
        for (int i = 0; i < length; i++)
        {
            switch (types[i])
            {
                case 1:
                    levels[i] = 1;
                    previousStrong = 1;
                    break;
                case -1:
                    levels[i] = ltrLevel;
                    previousStrong = -1;
                    break;
                case 2:
                    // Numbers are left to right, one level above right-to-left text around them.
                    levels[i] = rtl || previousStrong == 1 ? 2 : 0;
                    break;
                default:
                    // Neutrals: the direction of the text on both sides (numbers count as right to left), else the paragraph's.
                    int before = 0;
                    for (int j = i - 1; j >= 0 && before == 0; j--)
                    {
                        before = types[j] == 2 ? 1 : types[j];
                    }

                    int after = 0;
                    for (int j = i + 1; j < length && after == 0; j++)
                    {
                        after = types[j] == 2 ? 1 : types[j];
                    }

                    levels[i] = before != 0 && before == after && text[start + i] != '\t' ? (before > 0 ? 1 : ltrLevel) : paragraphLevel;
                    break;
            }
        }

        // Rule L1: the trailing white space takes the paragraph level.
        for (int i = length - 1; i >= 0 && char.IsWhiteSpace(text[start + i]); i--)
        {
            levels[i] = paragraphLevel;
        }

        return levels;
    }

    /// <summary>The x of the caret before character <paramref name="offset"/> of a line (relative to the paragraph box).</summary>
    private static float CaretX(Line line, int offset)
    {
        offset = Math.Clamp(offset, 0, line.Length);
        if (line.Bidi is not { } bidi)
        {
            return line.X[offset];
        }

        // Between characters of two directions, the caret stays with the one in the paragraph direction.
        bool rtl = bidi.ParagraphRightToLeft;
        if (offset < line.Length)
        {
            int previous = offset - 1;
            if (previous >= 0 && bidi.RightToLeft[previous] == rtl && bidi.RightToLeft[offset] != rtl)
            {
                // The trailing edge of the character before the caret.
                return rtl ? bidi.Left[previous] : bidi.Right[previous];
            }

            // The leading edge of the character after the caret.
            return bidi.RightToLeft[offset] ? bidi.Right[offset] : bidi.Left[offset];
        }

        // At the end of the line: the trailing edge of the last character, or the end of the line in the paragraph direction.
        int last = line.Length - 1;
        if (bidi.RightToLeft[last] == rtl)
        {
            return rtl ? bidi.Left[last] : bidi.Right[last];
        }

        return rtl ? bidi.Left.Min() : bidi.Right.Max();
    }

    /// <summary>The left and right edges of character <paramref name="offset"/> of a line (relative to the paragraph box).</summary>
    private static (float Left, float Right) CharEdges(Line line, int offset)
        => line.Bidi is { } bidi ? (bidi.Left[offset], bidi.Right[offset]) : (line.X[offset], line.X[offset + 1]);

    /// <summary>The caret offset nearest to <paramref name="x"/> in a bidirectional line.</summary>
    private static int BidiIndexFromX(Line line, BidiLine bidi, string text, float x)
    {
        int best = -1;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < line.Length; i++)
        {
            if (bidi.Right[i] <= bidi.Left[i])
            {
                continue;
            }

            float distance = x < bidi.Left[i] ? bidi.Left[i] - x : x >= bidi.Right[i] ? x - bidi.Right[i] : 0;
            if (distance < bestDistance)
            {
                best = i;
                bestDistance = distance;
                if (distance == 0)
                {
                    break;
                }
            }
        }

        if (best < 0)
        {
            return 0;
        }

        // The first half of a character (in its reading direction) puts the caret before it.
        float center = (bidi.Left[best] + bidi.Right[best]) / 2;
        bool before = bidi.RightToLeft[best] ? x >= center : x < center;
        int offset = best + (before ? 0 : 1);
        if (offset < line.Length && char.IsLowSurrogate(text[line.Start + offset]))
        {
            offset++;
        }

        return offset;
    }

    /// <summary>
    ///  Left or Right on a bidirectional line: the caret goes to the nearest position on that side; past the end of the
    ///  line it goes to the next or previous line in reading order. Returns false when the caret's line is not bidirectional.
    /// </summary>
    private bool MoveVisually(bool left, bool extend)
    {
        EnsureLayout();
        (ParaLayout layout, int l) = LineAt(_caret, _caretAtLineEnd);
        Line line = layout.Lines[l];
        if (line.Bidi is null)
        {
            return false;
        }

        string text = layout.Paragraph.Text;
        int offset = Math.Clamp(_caret - layout.Start - line.Start, 0, line.Length);
        float x = CaretX(line, offset);
        int best = -1;
        float bestDistance = 0;
        for (int k = 0; k <= line.Length; k++)
        {
            if (k == offset || (k < line.Length && char.IsLowSurrogate(text[line.Start + k])))
            {
                continue;
            }

            // The nearest position on that side (of two at the same place, the nearest in the text).
            float distance = left ? x - CaretX(line, k) : CaretX(line, k) - x;
            if (distance > 0.01f && (best < 0 || distance < bestDistance - 0.01f
                || (Math.Abs(distance - bestDistance) <= 0.01f && Math.Abs(k - offset) < Math.Abs(best - offset))))
            {
                best = k;
                bestDistance = distance;
            }
        }

        if (best >= 0)
        {
            MoveTo(layout.Start + line.Start + best, extend, atLineEnd: best == line.Length && line.SoftWrapped);
            return true;
        }

        // Past the visual end of the line: the next line when that is the reading direction, else the previous one.
        bool forward = left == IsRightToLeftParagraph(layout.Paragraph.Format);
        if (forward)
        {
            int index = line.SoftWrapped ? layout.Start + line.End : NextCaretIndex(layout.Start + line.ContentEnd);
            MoveTo(index, extend, atLineEnd: false);
        }
        else
        {
            int start = layout.Start + line.Start;
            if (l > 0 && layout.Lines[l - 1].SoftWrapped)
            {
                MoveTo(start, extend, atLineEnd: true);
            }
            else
            {
                MoveTo(PreviousCaretIndex(start), extend, atLineEnd: false);
            }
        }

        return true;
    }

    /// <summary>Paints the backgrounds, the selection and the text of a bidirectional line in visual order.</summary>
    private void PaintBidiLine(Graphics g, ParaLayout layout, Line line, string text, float baseX, float lineTop, Color foreColor, int selStart, int selEnd)
    {
        BidiLine bidi = line.Bidi!;
        NTRichParagraph paragraph = layout.Paragraph;
        NTCharFormat[] formats = new NTCharFormat[line.Length];
        NTRichPicture?[] pictures = new NTRichPicture?[line.Length];
        int offset = 0;
        foreach (NTRichRun run in paragraph.Runs)
        {
            for (int i = 0; i < run.Length; i++)
            {
                int k = offset + i - line.Start;
                if (k >= 0 && k < line.Length)
                {
                    formats[k] = run.Format;
                    pictures[k] = run.Picture;
                }
            }

            offset += run.Length;
        }

        bool Selected(int i) => layout.Start + line.Start + i >= selStart && layout.Start + line.Start + i < selEnd;

        // Backgrounds and the selection, character by character.
        for (int i = 0; i < line.Length; i++)
        {
            float width = bidi.Right[i] - bidi.Left[i];
            if (width <= 0 || formats[i].Hidden)
            {
                continue;
            }

            if (Selected(i))
            {
                g.FillRectangle(NTThemeBrushes.Brush(SystemColors.Highlight), baseX + bidi.Left[i], lineTop, width, line.Height);
            }
            else if (!formats[i].BackColor.IsEmpty)
            {
                g.FillRectangle(NTThemeBrushes.Brush(formats[i].BackColor), baseX + bidi.Left[i], lineTop, width, line.Height);
            }
        }

        // The text: segments of characters that are contiguous both visually and logically, in one format and direction.
        int v = 0;
        int[] visual = bidi.Visual;
        while (v < visual.Length)
        {
            int first = visual[v];
            NTCharFormat format = formats[first];
            bool rtl = bidi.RightToLeft[first];
            bool selected = Selected(first);
            bool url = InUrl(layout, line.Start + first, out _);
            int w = v + 1;
            while (w < visual.Length)
            {
                int next = visual[w];
                int previous = visual[w - 1];
                if (next != previous + (rtl ? -1 : 1) || !ReferenceEquals(formats[next], format) || bidi.RightToLeft[next] != rtl
                    || Selected(next) != selected || InUrl(layout, line.Start + next, out _) != url || pictures[next] is not null
                    || pictures[previous] is not null || text[line.Start + next] == '\t')
                {
                    break;
                }

                w++;
            }

            int lo = Math.Min(visual[v], visual[w - 1]);
            int hi = Math.Max(visual[v], visual[w - 1]);
            float x1 = baseX + bidi.Left[visual[v]];
            float x2 = baseX + bidi.Right[visual[w - 1]];
            if (format.Hidden || text[line.Start + first] == '\t')
            {
                v = w;
                continue;
            }

            if (pictures[first] is { } picture)
            {
                float h = picture.Height * _zoom;
                RectangleF bounds = new(x1, lineTop + line.Ascent - h - format.Offset * _zoom, picture.Width * _zoom, h);
                if (picture.Image is { } image)
                {
                    g.DrawImage(image, bounds);
                }

                if (selected)
                {
                    using SolidBrush tint = new(Color.FromArgb(96, NTTheme.Resolve(SystemColors.Highlight)));
                    g.FillRectangle(tint, bounds);
                }

                v = w;
                continue;
            }

            bool link = format.Link is not null || url;
            FontInfo info = FontOf(url && format.Link is null ? format with { Link = string.Empty } : format);
            Color color = selected ? SystemColors.HighlightText : !format.ForeColor.IsEmpty ? format.ForeColor : link ? LinkColor : foreColor;
            float y = lineTop + line.Ascent - info.Ascent - Raise(format);
            string part = text.Substring(line.Start + lo, hi - lo + 1).Replace(' ', ' ');
            if (part.Trim().Length > 0)
            {
                Brush brush = NTThemeBrushes.Brush(color);
                if (rtl)
                {
                    // Shaped and reversed by the drawing: laid out right to left from the left edge of the segment.
                    g.DrawString(part, info.Font, brush, new RectangleF(x1, y, BidiBoxWidth, info.Height * 2), s_rtlDrawFormat);
                }
                else
                {
                    g.DrawString(part, info.Font, brush, x1, y, NTTextEditor.DrawFormat);
                }
            }

            if (format.Strikeout)
            {
                float strikeY = y + info.Ascent - (float)Math.Round(info.EmPixels * 0.28f);
                float thickness = Math.Max(1, (float)Math.Round(info.EmPixels / 14));
                g.FillRectangle(NTThemeBrushes.Brush(color), x1, strikeY, x2 - x1, thickness);
            }

            v = w;
        }
    }
}
