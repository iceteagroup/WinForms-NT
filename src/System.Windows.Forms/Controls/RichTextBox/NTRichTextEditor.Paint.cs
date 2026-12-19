// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace System.Windows.Forms;

// Painting: run backgrounds, the selection, text runs at their measured positions, pictures, list markers, table
// borders, rules, the IME composition and the caret.
internal sealed partial class NTRichTextEditor
{
    /// <summary>The color of links that have no color of their own.</summary>
    internal static Color LinkColor => SystemColors.HotTrack;

    internal override void Paint(Graphics g, Rectangle clip, Color foreColor, Color backColor, bool showSelection, bool showCaret)
    {
        TextPaintState text = BeginTextPaint(g, backColor);
        EnsureLayout();
        GraphicsState state = g.Save();
        try
        {
            g.IntersectClip(_textArea);
            int selStart = SelectionStart;
            int selEnd = SelectionEnd;
            showSelection &= selEnd > selStart;
            RectangleF visible = RectangleF.Intersect(clip, _textArea);
            foreach (ParaLayout layout in _layouts)
            {
                float top = ClientY(layout.CellBounds.IsEmpty ? layout.Y : layout.CellBounds.Y);
                float bottom = ClientY(layout.CellBounds.IsEmpty ? layout.Y + layout.Height : layout.CellBounds.Bottom);
                if (bottom < visible.Top)
                {
                    continue;
                }

                if (top > visible.Bottom)
                {
                    if (layout.CellBounds.IsEmpty)
                    {
                        break;
                    }

                    continue;
                }

                PaintParagraph(g, layout, visible, foreColor, showSelection ? selStart : -1, showSelection ? selEnd : -1);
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
            g.Restore(state);
            EndTextPaint(g, text);
        }
    }

    private void PaintParagraph(Graphics g, ParaLayout layout, RectangleF visible, Color foreColor, int selStart, int selEnd)
    {
        NTRichParagraph paragraph = layout.Paragraph;
        string text = paragraph.Text;
        float baseX = ClientX(layout.X);
        float baseY = ClientY(layout.Y + layout.SpaceBefore);

        if (!layout.CellBounds.IsEmpty && layout.FirstInCell && paragraph.Format.Cell is { } cell && cell.Table.Borders)
        {
            RectangleF bounds = layout.CellBounds;
            Pen border = NTThemeBrushes.Pen(SystemColors.ControlDark);
            g.DrawRectangle(border, ClientX(bounds.X), ClientY(bounds.Y), bounds.Width, bounds.Height);
        }

        if (paragraph.Format.Rule && paragraph.Length == 0 && layout.Lines.Count > 0)
        {
            float y = baseY + layout.Lines[0].Height / 2;
            g.DrawLine(NTThemeBrushes.Pen(SystemColors.ControlDark), baseX, y, baseX + layout.Width - paragraph.Format.RightIndent * _zoom, y);
        }

        if (layout.Marker is { } marker && layout.MarkerFont is { } markerFont && layout.Lines.Count > 0)
        {
            Line first = layout.Lines[0];
            NTCharFormat markerFormat = layout.MarkerFormat!;
            Color color = markerFormat.ForeColor.IsEmpty ? foreColor : markerFormat.ForeColor;
            g.DrawString(marker, markerFont.Font, NTThemeBrushes.Brush(color), baseX + layout.MarkerX, baseY + first.Top + first.Ascent - markerFont.Ascent, NTTextEditor.DrawFormat);
        }

        foreach (Line line in layout.Lines)
        {
            float lineTop = baseY + line.Top;
            if (lineTop > visible.Bottom || lineTop + line.Height < visible.Top)
            {
                continue;
            }

            int docStart = layout.Start + line.Start;
            if (line.Bidi is not null)
            {
                PaintBidiLine(g, layout, line, text, baseX, lineTop, foreColor, selStart, selEnd);
                continue;
            }

            // Run backgrounds.
            int offset = 0;
            foreach (NTRichRun run in paragraph.Runs)
            {
                int runEnd = offset + run.Length;
                if (!run.Format.BackColor.IsEmpty && !run.Format.Hidden && runEnd > line.Start && offset < line.ContentEnd)
                {
                    int s = Math.Max(offset, line.Start) - line.Start;
                    int e = Math.Min(runEnd, line.ContentEnd) - line.Start;
                    float x1 = baseX + line.X[s];
                    float x2 = baseX + line.X[e];
                    g.FillRectangle(NTThemeBrushes.Brush(run.Format.BackColor), x1, lineTop, x2 - x1, line.Height);
                }

                offset = runEnd;
            }

            // Selection.
            if (selStart >= 0 && selStart < layout.Start + line.End + (line == layout.Lines[^1] ? 1 : 0) && selEnd > docStart)
            {
                int s = Math.Clamp(selStart - docStart, 0, line.Length);
                int e = Math.Clamp(selEnd - docStart, 0, line.Length);
                float x1 = baseX + line.X[s];
                float x2 = baseX + line.X[e];

                // A selected line break or paragraph mark shows as a small block.
                bool breakSelected = selEnd > layout.Start + line.ContentEnd && !line.SoftWrapped;
                if (breakSelected)
                {
                    x2 += 4 * _zoom;
                }

                if (x2 > x1)
                {
                    g.FillRectangle(NTThemeBrushes.Brush(SystemColors.Highlight), x1, lineTop, x2 - x1, line.Height);
                }
            }

            PaintLineText(g, layout, line, text, baseX, lineTop, foreColor, selStart, selEnd);
        }
    }

    private void PaintLineText(Graphics g, ParaLayout layout, Line line, string text, float baseX, float lineTop, Color foreColor, int selStart, int selEnd)
    {
        NTRichParagraph paragraph = layout.Paragraph;
        bool justified = paragraph.Format.Alignment == NTRichAlignment.Justify && line.SoftWrapped;
        int offset = 0;
        foreach (NTRichRun run in paragraph.Runs)
        {
            int runEnd = offset + run.Length;
            if (runEnd <= line.Start || offset >= line.ContentEnd)
            {
                offset = runEnd;
                if (offset >= line.ContentEnd)
                {
                    break;
                }

                continue;
            }

            int s = Math.Max(offset, line.Start);
            int e = Math.Min(runEnd, line.ContentEnd);
            if (run.Format.Hidden)
            {
                offset = runEnd;
                continue;
            }

            if (run.Picture is { } picture)
            {
                float x = baseX + line.X[s - line.Start];
                float h = picture.Height * _zoom;
                float y = lineTop + line.Ascent - h - run.Format.Offset * _zoom;
                RectangleF bounds = new(x, y, picture.Width * _zoom, h);
                if (picture.Image is { } image)
                {
                    g.DrawImage(image, bounds);
                }
                else
                {
                    g.DrawRectangle(NTThemeBrushes.Pen(SystemColors.ControlDark), bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);
                }

                int docIndex = layout.Start + s;
                if (docIndex >= selStart && docIndex < selEnd)
                {
                    using SolidBrush tint = new(Color.FromArgb(96, NTTheme.Resolve(SystemColors.Highlight)));
                    g.FillRectangle(tint, bounds);
                }

                offset = runEnd;
                continue;
            }

            // Split the part of the run on the line at the selection, the detected URLs, tabs and line breaks.
            int i = s;
            while (i < e)
            {
                bool selected = layout.Start + i >= selStart && layout.Start + i < selEnd;
                bool url = InUrl(layout, i, out int urlBoundary);
                int j = i + 1;
                while (j < e)
                {
                    bool jSelected = layout.Start + j >= selStart && layout.Start + j < selEnd;
                    if (jSelected != selected || text[j] == '\t' || text[i] == '\t' || j == urlBoundary || (justified && text[j - 1] == ' '))
                    {
                        break;
                    }

                    j++;
                }

                if (text[i] != '\t')
                {
                    NTCharFormat format = run.Format;
                    bool link = format.Link is not null || url;
                    FontInfo info = FontOf(url && format.Link is null ? format with { Link = string.Empty } : format);
                    Color color = selected
                        ? SystemColors.HighlightText
                        : !format.ForeColor.IsEmpty ? format.ForeColor : link ? LinkColor : foreColor;
                    float x = baseX + line.X[i - line.Start];
                    float y = lineTop + line.Ascent - info.Ascent - Raise(format);
                    string part = text[i..j].Replace(' ', ' ');
                    if (part.Length > 0 && !(part.Length == 1 && part[0] == ' '))
                    {
                        g.DrawString(part, info.Font, NTThemeBrushes.Brush(color), x, y, NTTextEditor.DrawFormat);
                    }

                    if (format.Strikeout)
                    {
                        // The strikeout line, through the middle of the lowercase letters.
                        float x2 = baseX + line.X[j - line.Start];
                        float strikeY = y + info.Ascent - (float)Math.Round(info.EmPixels * 0.28f);
                        float thickness = Math.Max(1, (float)Math.Round(info.EmPixels / 14));
                        g.FillRectangle(NTThemeBrushes.Brush(color), x, strikeY, x2 - x, thickness);
                    }
                }

                i = j;
            }

            offset = runEnd;
        }
    }

    /// <summary>Whether a paragraph offset is in a detected URL; <paramref name="boundary"/> is where that changes.</summary>
    private static bool InUrl(ParaLayout layout, int offset, out int boundary)
    {
        boundary = int.MaxValue;
        if (layout.Urls is not { } urls)
        {
            return false;
        }

        foreach ((int start, int end) in urls)
        {
            if (offset >= start && offset < end)
            {
                boundary = end;
                return true;
            }

            if (start > offset)
            {
                boundary = Math.Min(boundary, start);
            }
        }

        return false;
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
        FontInfo info = FontOf(_insertionFormat ?? _document.InsertionFormat(_caret));
        int width = (int)Math.Ceiling(MeasureComposition(_composition.Length));
        Rectangle area = new(caret.X, caret.Y, width + CaretWidth, caret.Height);
        g.FillRectangle(NTThemeBrushes.Brush(backColor.A == 0 ? SystemColors.Window : backColor), area);
        g.DrawString(_composition, info.Font, NTThemeBrushes.Brush(foreColor), caret.X, caret.Y, NTTextEditor.DrawFormat);

        using Pen pen = new(NTTheme.Resolve(foreColor)) { DashStyle = DashStyle.Dot };
        int underline = caret.Bottom - 2;
        g.DrawLine(pen, caret.X, underline, caret.X + width - 1, underline);
        if (_compositionSelection > 0)
        {
            int start = caret.X + (int)Math.Round(MeasureComposition(_compositionCursor));
            int end = caret.X + (int)Math.Round(MeasureComposition(_compositionCursor + _compositionSelection));
            using SolidBrush brush = new(NTTheme.Resolve(foreColor));
            g.FillRectangle(brush, start, underline - 1, Math.Max(1, end - start - 1), 2);
        }

        if (showCaret)
        {
            PaintCaret(g, CompositionCaretBounds, foreColor, backColor);
        }
    }
}
