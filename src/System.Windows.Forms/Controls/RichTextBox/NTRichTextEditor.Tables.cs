// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// Tables: the caret around RichEdit's table marks, moving between cells (Tab), inserting and deleting rows and columns,
// and resizing columns by dragging their borders.
internal sealed partial class NTRichTextEditor
{
    // The distance from a column border that starts a resize, in pixels.
    private const int ColumnBorderGrip = 3;

    // The narrowest column a resize leaves, in pixels.
    private const int MinColumnWidth = 12;

    /// <summary>A column being resized: the preview widths are used by the layout until the drag ends.</summary>
    private sealed class ColumnResize
    {
        public required NTRichTable Table;
        public required int Column;
        public required int[] Widths;
        public required float StartX;
        public required int StartWidth;
        public required float Scale;
        public required int Paragraph;
    }

    private ColumnResize? _columnResize;

    // ------------------------------------------------------------------------------------------------------------
    // The caret and the table marks
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The caret position after <paramref name="index"/> (Right): the table marks are passed over.</summary>
    internal int NextCaretIndex(int index)
    {
        (int p, int offset) = _document.Locate(index);
        int start = _document.ParagraphStart(p);
        if (index < start)
        {
            return start;
        }

        if (offset < _document.Paragraphs[p].Length)
        {
            return NextCharIndex(index);
        }

        return p + 1 < _document.Paragraphs.Count ? _document.ParagraphStart(p + 1) : _document.Length;
    }

    /// <summary>The caret position before <paramref name="index"/> (Left): the table marks are passed over.</summary>
    internal int PreviousCaretIndex(int index)
    {
        (int p, int offset) = _document.Locate(index);
        int end = _document.ParagraphEnd(p);
        if (index > end)
        {
            return end;
        }

        if (offset > 0)
        {
            return PreviousCharIndex(index);
        }

        return p > 0 ? _document.ParagraphEnd(p - 1) : 0;
    }

    /// <summary>A position in the table marks moved to the next (or previous) caret position.</summary>
    private int NormalizeCaret(int index, bool forward)
    {
        (int p, _) = _document.Locate(index);
        if (index > _document.ParagraphEnd(p))
        {
            return forward ? (p + 1 < _document.Paragraphs.Count ? _document.ParagraphStart(p + 1) : _document.Length) : _document.ParagraphEnd(p);
        }

        if (index < _document.ParagraphStart(p))
        {
            return forward || p == 0 ? _document.ParagraphStart(p) : _document.ParagraphEnd(p - 1);
        }

        return index;
    }

    /// <summary>The table cell paragraph of the caret, or -1.</summary>
    private int CaretCellParagraph()
    {
        (int p, _) = _document.Locate(_caret);
        return _document.Paragraphs[p].IsCell ? p : -1;
    }

    /// <summary>Whether the caret is in a table.</summary>
    internal bool IsInTable => CaretCellParagraph() >= 0;

    // ------------------------------------------------------------------------------------------------------------
    // Moving between cells
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Tab in a table: selects the content of the next cell (Shift: the previous one); Tab in the last cell adds a row.
    ///  Returns false when the caret is not in a table.
    /// </summary>
    internal bool MoveToNextCell(bool backward)
    {
        int p = CaretCellParagraph();
        if (p < 0)
        {
            return false;
        }

        (int first, int last) = _document.CellRange(p);
        NTRichTable table = _document.Paragraphs[p].Format.Cell!.Table;
        int target = backward ? first - 1 : last + 1;
        if (target >= 0 && target < _document.Paragraphs.Count && _document.Paragraphs[target].Format.Cell?.Table == table)
        {
            SelectCell(target);
            return true;
        }

        if (!backward && !ReadOnly)
        {
            // The last cell: a new row.
            InsertRow(below: true);
        }

        return true;
    }

    /// <summary>Selects the content of the cell of paragraph <paramref name="p"/>.</summary>
    private void SelectCell(int p)
    {
        (int first, int last) = _document.CellRange(p);
        SetSelectionCore(_document.ParagraphStart(first), _document.ParagraphEnd(last), keepDesiredX: false);
        EnsureCaretVisible();
    }

    // ------------------------------------------------------------------------------------------------------------
    // Rows and columns
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>Inserts an empty row above or below the row of the caret; the caret goes to its first cell.</summary>
    internal bool InsertRow(bool below)
    {
        int p = CaretCellParagraph();
        if (p < 0 || !CanEditTables())
        {
            return false;
        }

        (int first, int last) = _document.RowRange(p);
        NTRichTable table = _document.Paragraphs[p].Format.Cell!.Table;
        int rowId = table.NewRowId();
        List<NTRichParagraph> row = [];
        List<NTRichParagraph> replacement = [];
        for (int q = first; q <= last; q++)
        {
            NTRichParagraph source = _document.Paragraphs[q];
            replacement.Add(source);
            if (q == first || !_document.SameCell(q - 1, q))
            {
                NTParaFormat format = source.Format with { Cell = source.Format.Cell! with { Row = rowId }, Numbering = NTRichNumbering.None };
                row.Add(new NTRichParagraph(format, EmptyMarkFormat(source)));
            }
        }

        int caretParagraph = below ? first + replacement.Count : first;
        replacement.InsertRange(below ? replacement.Count : 0, row);
        ReplaceParagraphs(first, last, replacement, caretParagraph, 0);
        return true;
    }

    /// <summary>Deletes the row of the caret (the table when it is its only row).</summary>
    internal bool DeleteRow()
    {
        int p = CaretCellParagraph();
        if (p < 0 || !CanEditTables())
        {
            return false;
        }

        (int first, int last) = _document.RowRange(p);
        ReplaceParagraphs(first, last, [], first, 0);
        return true;
    }

    /// <summary>Deletes the table of the caret.</summary>
    internal bool DeleteTable()
    {
        int p = CaretCellParagraph();
        if (p < 0 || !CanEditTables())
        {
            return false;
        }

        (int first, int last) = _document.TableRange(p)!.Value;
        ReplaceParagraphs(first, last, [], first, 0);
        return true;
    }

    /// <summary>Inserts an empty column left or right of the cell of the caret.</summary>
    internal bool InsertColumn(bool right)
    {
        int p = CaretCellParagraph();
        if (p < 0 || !CanEditTables())
        {
            return false;
        }

        NTRichTableCell caretCell = _document.Paragraphs[p].Format.Cell!;
        NTRichTable table = caretCell.Table;
        (int first, int last) = _document.TableRange(p)!.Value;
        int column = right ? caretCell.Column + caretCell.ColumnSpan : caretCell.Column;
        column = Math.Clamp(column, 0, table.ColumnCount);
        List<int> widths = [.. table.ColumnWidths];
        widths.Insert(column, table.ColumnWidths[Math.Clamp(caretCell.Column, 0, table.ColumnCount - 1)]);
        NTRichTable newTable = table.WithColumnWidths([.. widths]);

        List<NTRichParagraph> replacement = [];
        int caretParagraph = first;
        int q = first;
        while (q <= last)
        {
            (int rowFirst, int rowLast) = _document.RowRange(q);
            NTRichTableCell rowCell = _document.Paragraphs[rowFirst].Format.Cell!;
            bool inserted = false;
            bool covered = false;
            for (int r = rowFirst; r <= rowLast; r++)
            {
                NTRichParagraph source = _document.Paragraphs[r];
                NTRichTableCell cell = source.Format.Cell!;
                if (cell.Column < column && cell.Column + cell.ColumnSpan > column)
                {
                    // A cell spanning over the new column spans it too.
                    covered = true;
                }

                if (!inserted && !covered && cell.Column >= column)
                {
                    replacement.Add(NewCellParagraph(source, newTable, rowCell.Row, column));
                    if (rowFirst <= p && p <= rowLast)
                    {
                        caretParagraph = first + replacement.Count - 1;
                    }

                    inserted = true;
                }

                NTRichTableCell moved = cell.Column >= column
                    ? cell with { Table = newTable, Column = cell.Column + 1 }
                    : covered && cell.Column < column && cell.Column + cell.ColumnSpan > column
                        ? cell with { Table = newTable, ColumnSpan = cell.ColumnSpan + 1 }
                        : cell with { Table = newTable };
                replacement.Add(WithCell(source, moved));
            }

            if (!inserted && !covered)
            {
                // After the last cell of the row.
                replacement.Add(NewCellParagraph(_document.Paragraphs[rowLast], newTable, rowCell.Row, column));
                if (rowFirst <= p && p <= rowLast)
                {
                    caretParagraph = first + replacement.Count - 1;
                }
            }

            q = rowLast + 1;
        }

        ReplaceParagraphs(first, last, replacement, caretParagraph, 0);
        return true;
    }

    /// <summary>Deletes the column of the caret (the table when it is its only column).</summary>
    internal bool DeleteColumn()
    {
        int p = CaretCellParagraph();
        if (p < 0 || !CanEditTables())
        {
            return false;
        }

        NTRichTableCell caretCell = _document.Paragraphs[p].Format.Cell!;
        NTRichTable table = caretCell.Table;
        if (table.ColumnCount <= 1)
        {
            return DeleteTable();
        }

        (int first, int last) = _document.TableRange(p)!.Value;
        int column = Math.Clamp(caretCell.Column, 0, table.ColumnCount - 1);
        List<int> widths = [.. table.ColumnWidths];
        widths.RemoveAt(column);
        NTRichTable newTable = table.WithColumnWidths([.. widths]);
        (int caretRowFirst, _) = _document.RowRange(p);
        List<NTRichParagraph> replacement = [];
        int caretParagraph = -1;
        for (int q = first; q <= last; q++)
        {
            NTRichParagraph source = _document.Paragraphs[q];
            NTRichTableCell cell = source.Format.Cell!;
            NTRichTableCell? moved = cell.Column > column
                ? cell with { Table = newTable, Column = cell.Column - 1 }
                : cell.Column + cell.ColumnSpan <= column
                    ? cell with { Table = newTable }
                    : cell.ColumnSpan > 1
                        ? cell with { Table = newTable, ColumnSpan = cell.ColumnSpan - 1 }
                        : null;
            if (moved is null)
            {
                continue;
            }

            if (q >= caretRowFirst && cell.SameRow(caretCell) && !(q > first && cell.SameCell(_document.Paragraphs[q - 1].Format.Cell)))
            {
                // The caret goes to the cell that takes the place of the deleted one (or the last one of the row).
                if (caretParagraph < 0 || replacement[caretParagraph - first].Format.Cell!.Column < column)
                {
                    caretParagraph = first + replacement.Count;
                }
            }

            replacement.Add(WithCell(source, moved));
        }

        // A row left without cells is removed with them (its row marks).
        ReplaceParagraphs(first, last, replacement, caretParagraph < 0 ? first : caretParagraph, 0);
        return true;
    }

    private bool CanEditTables()
    {
        if (ReadOnly)
        {
            Beep();
            return false;
        }

        return true;
    }

    private static NTCharFormat EmptyMarkFormat(NTRichParagraph source)
        => (source.Runs.Count > 0 ? source.Runs[0].Format : source.MarkFormat) with { Link = null, Hidden = false };

    private static NTRichParagraph NewCellParagraph(NTRichParagraph neighbor, NTRichTable table, int row, int column)
        => new(new NTParaFormat { Cell = new NTRichTableCell(table, row, column) }, EmptyMarkFormat(neighbor));

    private static NTRichParagraph WithCell(NTRichParagraph source, NTRichTableCell cell)
    {
        NTRichParagraph copy = source.Clone();
        copy.Format = source.Format with { Cell = cell };
        copy.Changed();
        return copy;
    }

    /// <summary>
    ///  Replaces paragraphs (a table operation) as one undo step; the caret goes to <paramref name="caretOffset"/> in
    ///  paragraph <paramref name="caretParagraph"/> of the result.
    /// </summary>
    private void ReplaceParagraphs(int first, int last, List<NTRichParagraph> replacement, int caretParagraph, int caretOffset)
    {
        List<NTRichParagraph>? before = Snapshot(first, last);
        int anchorBefore = _anchor;
        int caretBefore = _caret;
        _document.Paragraphs.RemoveRange(first, last - first + 1);
        _document.Paragraphs.InsertRange(first, replacement);
        _document.Changed();
        caretParagraph = Math.Clamp(caretParagraph, 0, _document.Paragraphs.Count - 1);
        int caret = _document.ParagraphStart(caretParagraph) + Math.Clamp(caretOffset, 0, _document.Paragraphs[caretParagraph].Length);
        if (before is not null)
        {
            BreakUndoMerge();
            RecordUndo(first, before, replacement.Count, anchorBefore, caretBefore, caret, UndoKind.Other, NTUndoNames.Unknown, 0, 0, null);
        }

        _anchor = _caret = caret;
        _caretAtLineEnd = false;
        _desiredX = -1;
        _insertionFormat = null;
        Modified = true;
        InvalidateLayout();
        EnsureCaretVisible();
        Invalidate();
        RaiseSelectionChanged();
        RaiseTextChanged();
    }

    // ------------------------------------------------------------------------------------------------------------
    // Column resizing
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  The right border of a table column at a client point (a drag there resizes the column): the paragraph of a cell
    ///  of that border and the column; or null.
    /// </summary>
    internal (int Paragraph, int Column)? ColumnBorderAt(Point point)
    {
        if (ReadOnly || !_textArea.Contains(point))
        {
            return null;
        }

        EnsureLayout();
        float x = point.X - _textArea.X + _scrollX;
        float y = point.Y - _textArea.Y + _scrollY;
        for (int i = 0; i < _layouts.Count; i++)
        {
            ParaLayout layout = _layouts[i];
            RectangleF bounds = layout.CellBounds;
            if (bounds.IsEmpty || !layout.FirstInCell || y < bounds.Top || y >= bounds.Bottom)
            {
                continue;
            }

            if (Math.Abs(x - bounds.Right) <= ColumnBorderGrip && layout.Paragraph.Format.Cell is { } cell)
            {
                return (_document.Paragraphs.IndexOf(layout.Paragraph), cell.Column + cell.ColumnSpan - 1);
            }
        }

        return null;
    }

    /// <summary>Starts resizing a column when a client point is on a column border.</summary>
    internal bool BeginColumnResize(Point point)
    {
        if (ColumnBorderAt(point) is not var (paragraph, column) || _document.Paragraphs[paragraph].Format.Cell is not { } cell)
        {
            return false;
        }

        NTRichTable table = cell.Table;
        float[] columnX = ColumnPositions(table, LayoutWidth);
        float drawn = columnX[column + 1] - columnX[column];
        float scale = table.ColumnWidths[column] > 0 && drawn > 0 ? drawn / table.ColumnWidths[column] : _zoom;
        _columnResize = new ColumnResize
        {
            Table = table,
            Column = column,
            Widths = (int[])table.ColumnWidths.Clone(),
            StartX = point.X,
            StartWidth = table.ColumnWidths[column],
            Scale = Math.Max(0.01f, scale),
            Paragraph = paragraph,
        };

        return true;
    }

    internal bool IsResizingColumn => _columnResize is not null;

    /// <summary>Follows the mouse while a column is resized (the layout shows the new width).</summary>
    internal void UpdateColumnResize(Point point)
    {
        if (_columnResize is not { } resize)
        {
            return;
        }

        int width = Math.Max(MinColumnWidth, (int)Math.Round(resize.StartWidth + (point.X - resize.StartX) / resize.Scale));
        if (resize.Widths[resize.Column] != width)
        {
            resize.Widths[resize.Column] = width;
            InvalidateLayout();
        }
    }

    /// <summary>Ends a column resize: the table gets the new widths (one undo step).</summary>
    internal void EndColumnResize()
    {
        if (_columnResize is not { } resize)
        {
            return;
        }

        _columnResize = null;
        InvalidateLayout();
        if (resize.Widths.AsSpan().SequenceEqual(resize.Table.ColumnWidths) || resize.Paragraph >= _document.Paragraphs.Count
            || _document.TableRange(resize.Paragraph) is not var (first, last) || _document.Paragraphs[first].Format.Cell?.Table != resize.Table)
        {
            return;
        }

        SetColumnWidths(first, last, resize.Widths);
    }

    /// <summary>Gives the table of paragraphs <paramref name="first"/> to <paramref name="last"/> new column widths.</summary>
    internal void SetColumnWidths(int first, int last, int[] widths)
    {
        NTRichTable table = _document.Paragraphs[first].Format.Cell!.Table.WithColumnWidths((int[])widths.Clone());
        int anchor = _anchor;
        int caret = _caret;
        ChangeParagraphs(first, last, f => f.Cell is { } cell ? f with { Cell = cell with { Table = table } } : f, NTUndoNames.Unknown);
        _anchor = anchor;
        _caret = caret;
    }
}
