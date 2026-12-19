// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace System.Windows.Forms;

// Painting: text runs placed at the measured advance positions, the selection, the IME composition and the caret.
internal sealed partial class NTTextEditor
{
    /// <summary>
    ///  Paints the visible lines. The background must already be painted. Colors may be system colors (they are
    ///  resolved through <see cref="NTTheme"/>).
    /// </summary>
    internal override void Paint(Graphics g, Rectangle clip, Color foreColor, Color backColor, bool showSelection, bool showCaret)
    {
        // ClearType text over an opaque background (the selection: HighlightText blended per channel over Highlight).
        TextPaintState text = BeginTextPaint(g, backColor);
        try
        {
            int lineHeight = LineHeight;
            int selStart = SelectionStart;
            int selEnd = SelectionEnd;
            showSelection &= selEnd > selStart;
            Brush foreBrush = NTThemeBrushes.Brush(foreColor);
            Brush selectedBrush = NTThemeBrushes.Brush(SystemColors.HighlightText);
            Brush selectionBack = NTThemeBrushes.Brush(SystemColors.Highlight);

            for (int l = _multiline ? _firstLine : 0; l < _lines.Count; l++)
            {
                int y = LineTop(l);
                if (y >= clip.Bottom)
                {
                    break;
                }

                if (y + lineHeight <= clip.Top)
                {
                    continue;
                }

                Line line = _lines[l];
                float baseX = _textArea.X - _scrollX + AlignmentOffset(line);
                if (UsesBidi(line))
                {
                    PaintBidiLine(g, line, baseX, y, lineHeight, foreBrush, selectedBrush, selectionBack, showSelection ? selStart : -1, showSelection ? selEnd : -1);
                    if (!_multiline)
                    {
                        break;
                    }

                    continue;
                }

                if (showSelection && selStart < line.ContentEnd && selEnd > line.Start)
                {
                    int s = Math.Max(selStart, line.Start);
                    int e = Math.Min(selEnd, line.ContentEnd);
                    float x1 = baseX + MeasureRange(line.Start, line.Start, s);
                    float x2 = x1 + MeasureRange(line.Start, s, e);
                    int left = (int)Math.Round(x1);
                    int right = (int)Math.Round(x2);
                    if (right > left)
                    {
                        g.FillRectangle(selectionBack, left, y, right - left, lineHeight);
                    }
                }

                PaintLineText(g, line, baseX, y, clip, foreBrush, selectedBrush, showSelection ? selStart : -1, showSelection ? selEnd : -1);

                if (!_multiline)
                {
                    break;
                }
            }

            if (_composition.Length > 0)
            {
                PaintComposition(g, foreColor, backColor, showCaret);
            }
            else if (showCaret && SelectionLength == 0)
            {
                Rectangle caret = CaretBounds;
                if (caret.IntersectsWith(clip))
                {
                    PaintCaret(g, caret, foreColor, backColor);
                }
            }
        }
        finally
        {
            EndTextPaint(g, text);
        }
    }

    private void PaintLineText(Graphics g, in Line line, float baseX, int y, Rectangle clip, Brush fore, Brush selected, int selStart, int selEnd)
    {
        // Characters entirely outside the clip are skipped (long single lines); glyphs can overhang by a few pixels.
        float margin = LineHeight;
        float left = clip.Left - baseX - margin;
        float right = clip.Right - baseX + margin;

        float x = 0;
        int runStart = -1;
        float runX = 0;
        bool runSelected = false;
        int i = line.Start;
        int end = line.ContentEnd;
        while (i < end)
        {
            char c = _text[i];
            float advance = AdvanceAt(i, x);
            if (x > right)
            {
                break;
            }

            bool isSelected = i >= selStart && i < selEnd;
            bool drawable = c >= ' ' && c != '\x7f' && x + advance >= left;
            bool lowSurrogate = char.IsLowSurrogate(c) && i > line.Start && char.IsHighSurrogate(_text[i - 1]);
            if (runStart >= 0 && !lowSurrogate && (!drawable || isSelected != runSelected))
            {
                DrawRun(g, runStart, i, baseX + runX, y, runSelected ? selected : fore);
                runStart = -1;
            }

            if (drawable && runStart < 0 && !lowSurrogate)
            {
                runStart = i;
                runX = x;
                runSelected = isSelected;
            }

            x += advance;
            i++;
        }

        if (runStart >= 0)
        {
            DrawRun(g, runStart, i, baseX + runX, y, runSelected ? selected : fore);
        }
    }

    private void DrawRun(Graphics g, int start, int end, float x, int y, Brush brush)
    {
        string text;
        if (_passwordChar != '\0')
        {
            int count = 0;
            for (int i = start; i < end; i++)
            {
                if (!(char.IsLowSurrogate(_text[i]) && i > start && char.IsHighSurrogate(_text[i - 1])))
                {
                    count++;
                }
            }

            text = new string(_passwordChar, count);
        }
        else
        {
            text = _text.Substring(start, end - start);
        }

        g.DrawString(text, _font, brush, x, y, DrawFormat);
    }

    /// <summary>The caret: an inverted bar like the Windows caret (which XORs the pixels).</summary>
    private static void PaintCaret(Graphics g, Rectangle caret, Color foreColor, Color backColor)
    {
        Color back = NTTheme.Resolve(backColor);
        Color color = back.A == 0 ? NTTheme.Resolve(foreColor) : Color.FromArgb(255, 255 - back.R, 255 - back.G, 255 - back.B);
        using SolidBrush brush = new(color);
        g.FillRectangle(brush, caret);
    }

    private void PaintComposition(Graphics g, Color foreColor, Color backColor, bool showCaret)
    {
        Rectangle caret = CaretBounds;
        int width = (int)Math.Ceiling(MeasureComposition(_composition.Length));
        Rectangle area = new(caret.X, caret.Y, width + CaretWidth, caret.Height);
        g.FillRectangle(NTThemeBrushes.Brush(backColor.A == 0 ? SystemColors.Window : backColor), area);
        g.DrawString(_composition, _font, NTThemeBrushes.Brush(foreColor), caret.X, caret.Y, DrawFormat);

        // The composition string is underlined (dotted, like the Windows IME default).
        using Pen pen = new(NTTheme.Resolve(foreColor)) { DashStyle = DashStyle.Dot };
        int underline = caret.Bottom - 2;
        g.DrawLine(pen, caret.X, underline, caret.X + width - 1, underline);
        if (_compositionSelection > 0)
        {
            // The target clause (the part being converted): a thick underline.
            int start = caret.X + (int)Math.Round(MeasureComposition(_compositionCursor));
            int end = caret.X + (int)Math.Round(MeasureComposition(_compositionCursor + _compositionSelection));
            using SolidBrush brush = new(NTTheme.Resolve(foreColor));
            g.FillRectangle(brush, start, underline - 1, Math.Max(1, end - start - 1), 2);
        }

        if (showCaret)
        {
            Rectangle compositionCaret = CompositionCaretBounds;
            PaintCaret(g, compositionCaret, foreColor, backColor);
        }
    }
}
