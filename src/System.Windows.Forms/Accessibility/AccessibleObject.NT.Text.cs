// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

// The text of the text elements (text boxes, the edit field of a combo box) and the table shape of the grids, read by
// the platform accessibility bridge (PlatformAccessibilityTree). The upstream UI Automation providers answer the same
// questions through the Text and Grid/Table patterns (UiaTextProvider, UiaTextRange, the DataGridView and
// MonthCalendar providers).
public partial class AccessibleObject
{
    /// <summary>The text engine behind the object, when it is an editable or read-only text (on the UI thread).</summary>
    internal virtual NTAccessibleTextSource? NTTextSource => null;

    /// <summary>For a table (a grid, a calendar): its number of rows and columns, (-1, -1) when the object is not a table.</summary>
    internal virtual (int Rows, int Columns) NTTableSize => (-1, -1);

    /// <summary>For a cell: the rows and columns it covers (merged cells), (1, 1) otherwise.</summary>
    internal virtual (int RowSpan, int ColumnSpan) NTCellSpan => (1, 1);

    /// <summary>For a table: whether whole rows and columns can be selected (and several at once).</summary>
    internal virtual PlatformTableSelectionModes NTTableSelectionModes => PlatformTableSelectionModes.None;

    /// <summary>For a table: its selected rows and columns (indexes in all its rows and columns), or <see langword="null"/>.</summary>
    internal virtual (IReadOnlyList<int> Rows, IReadOnlyList<int> Columns)? NTTableSelection => null;

    /// <summary>For a table: selects, adds or removes a whole row. Returns whether it could.</summary>
    internal virtual bool NTSelectTableRow(int row, PlatformSelectionChange change) => false;

    /// <summary>For a table: selects, adds or removes a whole column. Returns whether it could.</summary>
    internal virtual bool NTSelectTableColumn(int column, PlatformSelectionChange change) => false;

    /// <summary>
    ///  For a large container (a grid, a list): the indexes of the children the snapshot holds (the rows around the
    ///  view), or <see langword="null"/> for all of them. See <see cref="PlatformAccessibilityTree.VirtualizationThreshold"/>.
    /// </summary>
    internal virtual IEnumerable<int>? NTRealizedChildren => null;

    /// <summary>For a virtualized table: brings the row of a cell into the realized children (scrolls it into view).</summary>
    internal virtual bool NTRealizeCell(int row, int column) => false;

    /// <summary>The children indexes around a range in view: the range with a margin, clipped to the count.</summary>
    internal static IEnumerable<int> NTRealizedRange(int first, int last, int count, int offset = 0)
    {
        int margin = PlatformAccessibilityTree.VirtualizationMargin;
        int start = Math.Max(0, first - margin);
        int end = Math.Min(count - 1, Math.Max(first, last) + margin);
        for (int i = start; i <= end; i++)
        {
            yield return i + offset;
        }
    }

    /// <summary>Selects a range of the text (<see cref="NTTextSource"/>). Returns whether the object has a text.</summary>
    internal virtual bool NTSetTextSelection(int start, int length) => NTTextSource is { } source && source.Select(start, length);
}

/// <summary>
///  The text of a text element for the accessibility bridge: an <see cref="NTTextEngine"/> (the EDIT or RichEdit engine
///  of a text box, the edit field of a combo box) and the control that shows it. Used on the UI thread.
/// </summary>
internal sealed class NTAccessibleTextSource
{
    internal NTAccessibleTextSource(Control owner, NTTextEngine engine, bool isPassword, bool isReadOnly)
    {
        Owner = owner;
        Engine = engine;
        IsPassword = isPassword;
        IsReadOnly = isReadOnly;
    }

    internal Control Owner { get; }

    internal NTTextEngine Engine { get; }

    internal bool IsPassword { get; }

    internal bool IsReadOnly { get; }

    /// <summary>The snapshot of the text (characters, selection, lines, visible part).</summary>
    internal PlatformAccessibleText Snapshot()
    {
        NTTextEngine engine = Engine;

        // The input text has the indexes of the selection; the password engine gives bullets, the rich engine plain
        // line feeds for its line break marks.
        string text = IsPassword ? new string('•', engine.TextLength) : engine.InputText;
        int lineCount = Math.Max(1, engine.LineCount);
        int[] starts = new int[lineCount];
        for (int i = 0; i < lineCount; i++)
        {
            starts[i] = Math.Max(0, engine.GetLineStart(i));
        }

        (int Start, int Length) visible = (0, text.Length);
        Rectangle area = engine.TextArea;
        if (engine.Multiline && area.Width > 0 && area.Height > 0)
        {
            int first = engine.LineIndexOf(engine.GetIndexFromPosition(new Point(area.Left, area.Top)));
            int last = engine.LineIndexOf(engine.GetIndexFromPosition(new Point(area.Left, area.Bottom - 1)));
            int start = first >= 0 && first < lineCount ? starts[first] : 0;
            int end = last + 1 < lineCount && last >= 0 ? starts[last + 1] : text.Length;
            visible = (start, Math.Max(0, end - start));
        }

        PlatformTextAttributes defaults = DefaultAttributes();
        return new PlatformAccessibleText(text, engine.SelectionStart, engine.SelectionLength, engine.CaretIndex, starts,
            engine.Multiline, visible, IsPassword, IsReadOnly)
        {
            DefaultAttributes = defaults,
            Runs = !IsPassword && engine is NTRichTextEditor rich ? RichRuns(rich.Document, defaults, text.Length) : [],
        };
    }

    /// <summary>The font and colors of the control (the format of a text box, the default of a rich text box).</summary>
    internal PlatformTextAttributes DefaultAttributes()
    {
        Color back = Owner.BackColor;
        if (back.A == 0 && Owner.Parent is { } parent)
        {
            back = parent.BackColor;
        }

        return PlatformTextAttributes.FromFont(Owner.Font, Owner.ForeColor, back);
    }

    // The character formats of a rich text box, in the indexes of its text: the runs of each paragraph, the row marks
    // and the separator after a paragraph in the format of its paragraph mark.
    private static List<PlatformTextRun> RichRuns(NTRichDocument document, PlatformTextAttributes defaults, int length)
    {
        List<PlatformTextRun> runs = [];
        Dictionary<NTCharFormat, PlatformTextAttributes> cache = [];
        for (int p = 0; p < document.Paragraphs.Count; p++)
        {
            NTRichParagraph paragraph = document.Paragraphs[p];
            PlatformTextAttributes mark = Convert(paragraph.MarkFormat);
            int regionStart = document.RegionStart(p);
            int start = document.ParagraphStart(p);
            if (start > regionStart)
            {
                runs.Add(new PlatformTextRun(regionStart, start - regionStart, mark));
            }

            int position = start;
            foreach (NTRichRun run in paragraph.Runs)
            {
                runs.Add(new PlatformTextRun(position, run.Length, Convert(run.Format)));
                position += run.Length;
            }

            int regionEnd = document.RegionEnd(p);
            if (regionEnd > position)
            {
                runs.Add(new PlatformTextRun(position, regionEnd - position, mark));
            }

            if (regionEnd >= length)
            {
                break;
            }
        }

        return runs;

        PlatformTextAttributes Convert(NTCharFormat format)
        {
            if (!cache.TryGetValue(format, out PlatformTextAttributes? attributes))
            {
                attributes = new PlatformTextAttributes
                {
                    FontName = format.FontFamily,
                    FontSize = format.Size,
                    FontWeight = format.Bold ? 700 : 400,
                    IsItalic = format.Italic,
                    IsUnderline = format.Underline || format.Link is not null,
                    IsStrikethrough = format.Strikeout,
                    ForeColor = format.ForeColor.IsEmpty ? defaults.ForeColor : PlatformTextAttributes.Opaque(format.ForeColor, defaults.ForeColor),
                    BackColor = format.BackColor.IsEmpty ? defaults.BackColor : PlatformTextAttributes.Opaque(format.BackColor, defaults.BackColor),
                    IsHidden = format.Hidden,
                    BaselineShift = format.Script switch
                    {
                        NTRichScript.Superscript => 1,
                        NTRichScript.Subscript => -1,
                        _ => Math.Sign(format.Offset),
                    },
                    Link = format.Link,
                };
                cache[format] = attributes;
            }

            return attributes;
        }
    }

    /// <summary>Scrolls the text so that a range is visible, without moving the caret (UI Automation's ScrollIntoView).</summary>
    internal bool ScrollIntoView(int start, int length, bool alignToTop)
    {
        if (!Owner.IsHandleCreated)
        {
            return false;
        }

        int textLength = Engine.TextLength;
        start = Math.Clamp(start, 0, textLength);
        int end = Math.Clamp(start + Math.Max(0, length), start, textLength);
        return Engine.ScrollIndexIntoView(alignToTop ? start : end, alignToTop);
    }

    /// <summary>
    ///  The rectangles (screen coordinates, one per visual line) of a range of the text, clipped to the visible text
    ///  area. A degenerate range gives the caret rectangle at its position.
    /// </summary>
    internal Rectangle[] GetBounds(int start, int length)
    {
        NTTextEngine engine = Engine;
        if (!Owner.IsHandleCreated || !Owner.Visible)
        {
            return [];
        }

        PlatformAccessibleText text = Snapshot();
        start = Math.Clamp(start, 0, text.Length);
        int end = Math.Clamp(start + Math.Max(0, length), start, text.Length);
        Rectangle area = engine.TextArea;
        List<Rectangle> rects = [];
        if (end == start)
        {
            Point p = engine.GetPositionFromIndex(start);
            Rectangle caret = new(p.X, p.Y, 1, Math.Max(1, engine.LineHeightAt(start)));
            if (area.IsEmpty || area.IntersectsWith(caret) || caret.IntersectsWith(Rectangle.Inflate(area, 1, 0)))
            {
                rects.Add(Owner.RectangleToScreen(caret));
            }

            return [.. rects];
        }

        int firstLine = text.GetLineOfIndex(start);
        int lastLine = text.GetLineOfIndex(end - 1);
        for (int line = firstLine; line <= lastLine; line++)
        {
            (int lineStart, _) = text.GetLineRange(line);
            int contentEnd = text.GetLineContentEnd(line);
            int s = Math.Max(start, lineStart);
            int e = Math.Min(end, contentEnd);
            Point ps = engine.GetPositionFromIndex(s);
            int height = Math.Max(1, engine.LineHeightAt(s));
            int left = ps.X;
            int right;
            if (e <= s)
            {
                // Only the line break: a narrow rectangle at the end of the line.
                right = left + Math.Max(1, height / 4);
            }
            else
            {
                Point pe = engine.GetPositionFromIndex(e);
                if (pe.Y == ps.Y && e < text.Length || e < contentEnd)
                {
                    right = pe.X;
                }
                else
                {
                    // The end of a wrapped line or of the text: the last character's position plus its width estimated
                    // from the others of the range.
                    Point last = engine.GetPositionFromIndex(e - 1);
                    int width = e - 1 > s ? Math.Max(1, Math.Abs(last.X - left) / (e - 1 - s)) : Math.Max(1, height / 2);
                    right = last.X + width;
                    if (pe.Y == ps.Y && pe.X > last.X)
                    {
                        right = pe.X;
                    }
                }
            }

            Rectangle rect = Rectangle.FromLTRB(Math.Min(left, right), ps.Y, Math.Max(left, right), ps.Y + height);
            if (!area.IsEmpty)
            {
                rect = Rectangle.Intersect(rect, area);
                if (rect.Width <= 0 || rect.Height <= 0)
                {
                    continue;
                }
            }

            rects.Add(Owner.RectangleToScreen(rect));
        }

        return [.. rects];
    }

    /// <summary>The character nearest to a point of the screen, or -1 when the point is not in the control.</summary>
    internal int IndexAt(Point screen)
    {
        if (!Owner.IsHandleCreated)
        {
            return -1;
        }

        Point client = Owner.PointToClient(screen);
        return Owner.ClientRectangle.Contains(client) ? Math.Clamp(Engine.GetIndexFromPosition(client), 0, Engine.TextLength) : -1;
    }

    /// <summary>Selects a range (the caret at its end), and scrolls it into view.</summary>
    internal bool Select(int start, int length)
    {
        int textLength = Engine.TextLength;
        start = Math.Clamp(start, 0, textLength);
        length = Math.Clamp(length, 0, textLength - start);
        switch (Owner)
        {
            case TextBoxBase textBox:
                textBox.Select(start, length);
                if (textBox.IsHandleCreated)
                {
                    textBox.ScrollToCaret();
                }

                return true;
            case ComboBox comboBox:
                comboBox.Select(start, length);
                return true;
            default:
                Engine.Select(start, start + length);
                Owner.Invalidate();
                return true;
        }
    }
}
