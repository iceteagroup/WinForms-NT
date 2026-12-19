// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// Keyboard, mouse and IME input: what the RichEdit window procedure did for WM_KEYDOWN, WM_CHAR, WM_xBUTTONxxx and
// WM_IME_COMPOSITION, with the RichEdit formatting shortcuts.
internal sealed partial class NTRichTextEditor
{
    private bool _mouseSelecting;
    private int _selectUnit;
    private int _unitAnchorStart;
    private int _unitAnchorEnd;
    private Point _lastMouse;

    // ------------------------------------------------------------------------------------------------------------
    // Keyboard
    // ------------------------------------------------------------------------------------------------------------

    internal override bool HandleKeyDown(Keys keyData, bool shortcutsEnabled = true)
    {
        Keys key = keyData & Keys.KeyCode;
        bool shift = (keyData & Keys.Shift) != 0;
        bool control = (keyData & Keys.Control) != 0;
        if ((keyData & Keys.Alt) != 0)
        {
            return false;
        }

        if (control && RichShortcutsEnabled && HandleFormattingShortcut(key, shift))
        {
            return true;
        }

        switch (key)
        {
            case Keys.Left:
                if (control || (!shift && SelectionLength > 0) || !MoveVisually(left: true, shift))
                {
                    MoveHorizontal(forward: _rightToLeft, shift, control);
                }

                return true;
            case Keys.Right:
                if (control || (!shift && SelectionLength > 0) || !MoveVisually(left: false, shift))
                {
                    MoveHorizontal(forward: !_rightToLeft, shift, control);
                }

                return true;
            case Keys.Up:
                if (control)
                {
                    MoveTo(ParagraphBoundary(_caret, forward: false), shift, atLineEnd: false);
                }
                else
                {
                    MoveVertical(-1, shift);
                }

                return true;
            case Keys.Down:
                if (control)
                {
                    MoveTo(ParagraphBoundary(_caret, forward: true), shift, atLineEnd: false);
                }
                else
                {
                    MoveVertical(1, shift);
                }

                return true;
            case Keys.Home:
                if (control)
                {
                    MoveTo(0, shift, atLineEnd: false);
                }
                else
                {
                    (ParaLayout layout, int l) = LineAt(_caret, _caretAtLineEnd);
                    MoveTo(layout.Start + layout.Lines[l].Start, shift, atLineEnd: false);
                }

                return true;
            case Keys.End:
                if (control)
                {
                    MoveTo(_document.Length, shift, atLineEnd: false);
                }
                else
                {
                    (ParaLayout layout, int l) = LineAt(_caret, _caretAtLineEnd);
                    Line line = layout.Lines[l];
                    MoveTo(layout.Start + line.ContentEnd, shift, atLineEnd: line.SoftWrapped);
                }

                return true;
            case Keys.PageUp:
            case Keys.PageDown:
                if (_multiline)
                {
                    int page = Math.Max(1, _textArea.Height - VerticalScrollLine);
                    int direction = key == Keys.PageUp ? -1 : 1;
                    Rectangle caret = CaretBounds;
                    ScrollTo(_scrollY + direction * page, _scrollX);
                    Point target = new(_desiredX >= 0 ? (int)Math.Round(ClientX(_desiredX)) : caret.X, caret.Y + caret.Height / 2 + direction * page);
                    target.Y = Math.Clamp(target.Y, _textArea.Y - _scrollY, _textArea.Y + ContentHeight - _scrollY);
                    int index = GetIndexFromPosition(target, out bool atLineEnd);
                    float desired = _desiredX >= 0 ? _desiredX : caret.X - _textArea.X + _scrollX;
                    SetSelectionCore(shift ? _anchor : index, index, keepDesiredX: true, atLineEnd);
                    _desiredX = desired;
                    EnsureCaretVisible();
                }

                return true;
            case Keys.Delete:
                if (shift && !control)
                {
                    if (shortcutsEnabled)
                    {
                        Cut();
                    }
                }
                else if (control)
                {
                    if (shortcutsEnabled)
                    {
                        DeleteWordForward();
                    }
                }
                else
                {
                    Delete();
                }

                return true;
            case Keys.Back when control:
                if (shortcutsEnabled)
                {
                    DeleteWordBackward();
                }

                return true;
            case Keys.Insert:
                if (shortcutsEnabled && control && !shift)
                {
                    Copy();
                    return true;
                }

                if (shortcutsEnabled && shift && !control)
                {
                    Paste();
                    return true;
                }

                if (!control && !shift)
                {
                    OverwriteMode = !OverwriteMode;
                    Invalidate();
                    return true;
                }

                return false;
        }

        return false;
    }

    /// <summary>The RichEdit formatting shortcuts (Ctrl+B, Ctrl+L, Ctrl+1, Ctrl+Shift+L...).</summary>
    private bool HandleFormattingShortcut(Keys key, bool shift)
    {
        if (ReadOnly && key is not (Keys.A or Keys.C))
        {
            return key is Keys.B or Keys.I or Keys.U or Keys.L or Keys.E or Keys.R or Keys.J or Keys.D1 or Keys.D2 or Keys.D5
                || (shift && key is Keys.OemPeriod or Keys.Oemcomma or Keys.Oemplus);
        }

        switch (key)
        {
            case Keys.B when !shift:
                ToggleStyle(FontStyle.Bold);
                return true;
            case Keys.I when !shift:
                ToggleStyle(FontStyle.Italic);
                return true;
            case Keys.U when !shift:
                ToggleStyle(FontStyle.Underline);
                return true;
            case Keys.L when shift:
                FormatSelectionParagraphs(f => WithNumbering(f, NextNumbering(f.Numbering)));
                return true;
            case Keys.L:
                FormatSelectionParagraphs(f => f with { Alignment = NTRichAlignment.Left });
                return true;
            case Keys.E when !shift:
                FormatSelectionParagraphs(f => f with { Alignment = NTRichAlignment.Center });
                return true;
            case Keys.R when !shift:
                FormatSelectionParagraphs(f => f with { Alignment = NTRichAlignment.Right });
                return true;
            case Keys.J when !shift:
                FormatSelectionParagraphs(f => f with { Alignment = NTRichAlignment.Justify });
                return true;
            case Keys.D1 when !shift:
                FormatSelectionParagraphs(f => f with { LineSpacing = 1 });
                return true;
            case Keys.D2 when !shift:
                FormatSelectionParagraphs(f => f with { LineSpacing = 2 });
                return true;
            case Keys.D5 when !shift:
                FormatSelectionParagraphs(f => f with { LineSpacing = 1.5f });
                return true;
            case Keys.OemPeriod when shift:
                FormatSelection(f => f with { Size = GrowFontSize(f.Size, 1) });
                return true;
            case Keys.Oemcomma when shift:
                FormatSelection(f => f with { Size = GrowFontSize(f.Size, -1) });
                return true;
            case Keys.Oemplus:
                NTRichScript script = shift ? NTRichScript.Superscript : NTRichScript.Subscript;
                bool all = SelectionCharFormats().All(f => f.Script == script);
                FormatSelection(f => f with { Script = all ? NTRichScript.None : script });
                return true;
        }

        return false;
    }

    private static readonly float[] s_fontSizes = [8, 9, 10, 11, 12, 14, 16, 18, 20, 22, 24, 26, 28, 36, 48, 72];

    /// <summary>The next font size of the standard list (Ctrl+Shift+&gt; and &lt;).</summary>
    internal static float GrowFontSize(float size, int direction)
    {
        if (direction > 0)
        {
            foreach (float s in s_fontSizes)
            {
                if (s > size)
                {
                    return s;
                }
            }

            return Math.Min(1638, (float)Math.Round(size + 10));
        }

        for (int i = s_fontSizes.Length - 1; i >= 0; i--)
        {
            if (s_fontSizes[i] < size)
            {
                return s_fontSizes[i];
            }
        }

        return Math.Max(1, size - 1);
    }

    /// <summary>Bold, italic, underline or strikeout on the selection: on unless all of it already has it.</summary>
    internal void ToggleStyle(FontStyle style)
    {
        bool all = SelectionCharFormats().All(f => (f.Style & style) != 0);
        FormatSelection(f => f.WithStyle(style, !all));
    }

    private static NTRichNumbering NextNumbering(NTRichNumbering numbering) => numbering switch
    {
        NTRichNumbering.None => NTRichNumbering.Bullet,
        NTRichNumbering.Bullet => NTRichNumbering.Decimal,
        NTRichNumbering.Decimal => NTRichNumbering.LowerAlpha,
        NTRichNumbering.LowerAlpha => NTRichNumbering.UpperAlpha,
        NTRichNumbering.UpperAlpha => NTRichNumbering.LowerRoman,
        NTRichNumbering.LowerRoman => NTRichNumbering.UpperRoman,
        _ => NTRichNumbering.None,
    };

    /// <summary>A paragraph format with a numbering: a list gets a hanging indent (removed with the numbering).</summary>
    internal NTParaFormat WithNumbering(NTParaFormat format, NTRichNumbering numbering)
    {
        if (numbering == NTRichNumbering.None)
        {
            if (format.Numbering == NTRichNumbering.None)
            {
                return format;
            }

            int hanging = Math.Max(0, -format.FirstLineIndent);
            return format with { Numbering = NTRichNumbering.None, NumberingStart = 1, LeftIndent = Math.Max(0, format.LeftIndent - hanging), FirstLineIndent = 0 };
        }

        if (format.Numbering != NTRichNumbering.None)
        {
            return format with { Numbering = numbering };
        }

        int indent = BulletIndent > 0 ? BulletIndent : HtmlListIndent;
        return format with
        {
            Numbering = numbering,
            NumberingStart = 1,
            LeftIndent = format.StartIndent + indent,
            FirstLineIndent = -indent,
        };
    }

    // The hanging indent of a list item (RTF \li360\fi-360).
    private const int HtmlListIndent = 24;

    /// <summary>The start of the next paragraph, or of this one (Ctrl+Down / Ctrl+Up).</summary>
    private int ParagraphBoundary(int index, bool forward)
    {
        (int p, int offset) = _document.Locate(index);
        if (forward)
        {
            return p + 1 < _document.Paragraphs.Count ? _document.ParagraphStart(p + 1) : _document.Length;
        }

        if (offset > 0)
        {
            return _document.ParagraphStart(p);
        }

        return p > 0 ? _document.ParagraphStart(p - 1) : 0;
    }

    internal override bool HandleChar(char c, bool shortcutsEnabled = true)
    {
        switch (c)
        {
            case '\b':
                Backspace();
                return true;
            case '\r':
            case '\n':
                if (!_multiline)
                {
                    return false;
                }

                NewParagraph(lineBreak: (Control.ModifierKeys & Keys.Shift) != 0);
                return true;
            case '\t':
                // In a table: the next (Shift: previous) cell; a tab character with Ctrl.
                if ((Control.ModifierKeys & Keys.Control) == 0 && MoveToNextCell(backward: (Control.ModifierKeys & Keys.Shift) != 0))
                {
                    return true;
                }

                InsertUserText("\t", typing: true);
                return true;
            case '\x01': // Ctrl+A
                if (shortcutsEnabled)
                {
                    SelectAll();
                }

                return true;
            case '\x03': // Ctrl+C
                if (shortcutsEnabled)
                {
                    Copy();
                }

                return true;
            case '\x16': // Ctrl+V
                if (shortcutsEnabled)
                {
                    Paste();
                }

                return true;
            case '\x18': // Ctrl+X
                if (shortcutsEnabled)
                {
                    Cut();
                }

                return true;
            case '\x1a': // Ctrl+Z
                if (shortcutsEnabled && !ReadOnly)
                {
                    Undo();
                }

                return true;
            case '\x19': // Ctrl+Y
                if (shortcutsEnabled && !ReadOnly)
                {
                    Redo();
                }

                return true;
        }

        if (c < ' ' || c == '\x7f')
        {
            // Other control characters (Ctrl+B, Ctrl+L...) are not text.
            return c < ' ';
        }

        InsertUserText(c.ToString(), typing: true);
        return true;
    }

    private void MoveHorizontal(bool forward, bool shift, bool control)
    {
        if (!shift && SelectionLength > 0 && !control)
        {
            MoveTo(forward ? SelectionEnd : SelectionStart, extend: false, atLineEnd: false);
            return;
        }

        int target = control
            ? NormalizeCaret(forward ? NextWordStart(_caret) : PreviousWordStart(_caret), forward)
            : (forward ? NextCaretIndex(SkipHidden(_caret, forward: true)) : PreviousCaretIndex(SkipHidden(_caret, forward: false)));
        MoveTo(target, shift, atLineEnd: false);
    }

    /// <summary>The index past the hidden text that starts (or ends, backward) at <paramref name="index"/>.</summary>
    private int SkipHidden(int index, bool forward)
    {
        int length = _document.Length;
        if (forward)
        {
            while (index < length && IsHiddenAt(index))
            {
                index++;
            }
        }
        else
        {
            while (index > 0 && IsHiddenAt(index - 1))
            {
                index--;
            }
        }

        return index;
    }

    /// <summary>Whether the character at <paramref name="index"/> is hidden text.</summary>
    private bool IsHiddenAt(int index)
    {
        (int p, int offset) = _document.Locate(index);
        NTRichParagraph paragraph = _document.Paragraphs[p];
        return offset < paragraph.Length && paragraph.FormatAt(offset).Hidden;
    }

    private void MoveVertical(int lines, bool shift)
    {
        EnsureLayout();
        (ParaLayout layout, int l) = LineAt(_caret, _caretAtLineEnd);
        int global = layout.FirstLine + l;
        Line line = layout.Lines[l];
        int offset = Math.Clamp(_caret - layout.Start - line.Start, 0, line.Length);
        float x = _desiredX >= 0 ? _desiredX : layout.X + CaretX(line, offset);
        int target = Math.Clamp(global + lines, 0, _lineCount - 1);
        int index = _caret;
        bool atLineEnd = _caretAtLineEnd;
        if (target != global)
        {
            ParaLayout targetLayout = LayoutOfLine(target);
            index = targetLayout.Start + IndexFromX(targetLayout, target - targetLayout.FirstLine, x - targetLayout.X, out atLineEnd);
        }
        else if (lines < 0)
        {
            index = 0;
            atLineEnd = false;
        }
        else
        {
            index = _document.Length;
            atLineEnd = false;
        }

        SetSelectionCore(shift ? _anchor : index, index, keepDesiredX: true, atLineEnd);
        _desiredX = x;
        EnsureCaretVisible();
    }

    private void MoveTo(int index, bool extend, bool atLineEnd)
    {
        SetSelectionCore(extend ? _anchor : index, index, keepDesiredX: false, atLineEnd);
        EnsureCaretVisible();
    }

    // ------------------------------------------------------------------------------------------------------------
    // Mouse
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  A left button press: places the caret, extends the selection (Shift), selects a word (double click) or a
    ///  paragraph (triple click).
    /// </summary>
    internal override void MouseDown(Point point, int clicks, bool shift)
    {
        _lastMouse = point;
        if (clicks == 1 && !shift && BeginColumnResize(point))
        {
            return;
        }

        int index = GetIndexFromPosition(point, out bool atLineEnd);
        _mouseSelecting = true;
        _selectUnit = 0;
        if (clicks >= 3)
        {
            (int p, _) = _document.Locate(index);
            int start = _document.ParagraphStart(p);
            int end = Math.Min(_document.Length, _document.ParagraphEnd(p) + 1);
            _selectUnit = 2;
            _unitAnchorStart = start;
            _unitAnchorEnd = end;
            SetSelectionCore(start, end, keepDesiredX: false);
        }
        else if (clicks == 2)
        {
            (int start, int end) = GetWordAt(index);
            _selectUnit = 1;
            _unitAnchorStart = start;
            _unitAnchorEnd = end;
            SetSelectionCore(start, end, keepDesiredX: false);
        }
        else
        {
            SetSelectionCore(shift ? _anchor : index, index, keepDesiredX: false, atLineEnd);
        }

        EnsureCaretVisible();
    }

    /// <summary>Selects whole lines from a click in the selection margin (or a line and the next ones while dragging).</summary>
    internal void SelectLineAt(Point point, bool shift)
    {
        _lastMouse = point;
        int index = GetIndexFromPosition(new Point(_textArea.X, point.Y));
        int line = LineIndexOf(index);
        int start = GetLineStart(line);
        int end = line + 1 < _lineCount ? GetLineStart(line + 1) : _document.Length;
        _mouseSelecting = true;
        _selectUnit = 3;
        _unitAnchorStart = start;
        _unitAnchorEnd = end;
        if (shift)
        {
            SetSelectionCore(Math.Min(_anchor, start), Math.Max(_caret, end), keepDesiredX: false);
        }
        else
        {
            SetSelectionCore(start, end, keepDesiredX: false);
        }
    }

    internal override void MouseMove(Point point)
    {
        if (_columnResize is not null)
        {
            UpdateColumnResize(point);
            return;
        }

        if (!_mouseSelecting)
        {
            return;
        }

        _lastMouse = point;
        Point clamped = point;
        if (_multiline)
        {
            int step = VerticalScrollLine;
            if (point.Y < _textArea.Y && _scrollY > 0)
            {
                ScrollTo(_scrollY - step, _scrollX);
            }
            else if (point.Y >= _textArea.Bottom && _scrollY < VerticalScrollMaxPosition)
            {
                ScrollTo(_scrollY + step, _scrollX);
            }

            clamped.Y = Math.Clamp(point.Y, _textArea.Y, Math.Max(_textArea.Y, _textArea.Bottom - 1));
        }

        int index = GetIndexFromPosition(clamped, out bool atLineEnd);
        int unit = _selectUnit;
        if (unit == 0 && AutoWordSelection && index != _anchor)
        {
            // AutoWordSelection: once the selection leaves the word of the anchor, it extends by whole words.
            (int ws, int we) = GetWordAt(_anchor);
            if (index < ws || index > we)
            {
                (int s, int e) = GetWordAt(index);
                if (index < _anchor)
                {
                    SetSelectionCore(we > _anchor ? we : _anchor, s, keepDesiredX: false);
                }
                else
                {
                    SetSelectionCore(ws < _anchor ? ws : _anchor, e, keepDesiredX: false);
                }

                EnsureCaretVisible();
                return;
            }
        }

        if (unit != 0)
        {
            (int start, int end) = unit switch
            {
                1 => GetWordAt(index),
                2 => ParagraphRange(index),
                _ => LineRange(index),
            };

            if (index < _unitAnchorStart)
            {
                SetSelectionCore(_unitAnchorEnd, start, keepDesiredX: false);
            }
            else
            {
                SetSelectionCore(_unitAnchorStart, Math.Max(end, _unitAnchorEnd), keepDesiredX: false);
            }
        }
        else
        {
            SetSelectionCore(_anchor, index, keepDesiredX: false, atLineEnd);
        }

        EnsureCaretVisible();
    }

    private (int Start, int End) ParagraphRange(int index)
    {
        (int p, _) = _document.Locate(index);
        return (_document.ParagraphStart(p), Math.Min(_document.Length, _document.ParagraphEnd(p) + 1));
    }

    private (int Start, int End) LineRange(int index)
    {
        int line = LineIndexOf(index);
        return (GetLineStart(line), line + 1 < _lineCount ? GetLineStart(line + 1) : _document.Length);
    }

    internal override bool NeedsDragScroll => _mouseSelecting && !_textArea.Contains(_lastMouse);

    internal override void DragScroll() => MouseMove(_lastMouse);

    internal override void MouseUp()
    {
        _mouseSelecting = false;
        EndColumnResize();
    }

    internal override bool IsMouseSelecting => _mouseSelecting || _columnResize is not null;

    /// <summary>Whether a client point is over the selected text (a drag of the selection starts there).</summary>
    internal bool IsInSelection(Point point)
    {
        if (SelectionLength == 0 || !_textArea.Contains(point))
        {
            return false;
        }

        int index = GetIndexFromPosition(point);
        if (index < SelectionStart || index >= SelectionEnd)
        {
            return false;
        }

        Rectangle start = Rectangle.Empty;
        Point position = GetPositionFromIndex(index);
        Point next = GetPositionFromIndex(Math.Min(index + 1, _document.Length));
        start = new Rectangle(Math.Min(position.X, next.X) - 2, position.Y, Math.Abs(next.X - position.X) + 4, CaretBounds.Height + 4);
        return start.Contains(point) || (point.X >= position.X - 8 && point.X <= next.X + 8);
    }

    // ------------------------------------------------------------------------------------------------------------
    // IME composition
    // ------------------------------------------------------------------------------------------------------------

    private string _composition = string.Empty;
    private int _compositionCursor;
    private int _compositionSelection;

    /// <summary>The IME composition string in progress (displayed at the caret, not yet part of the text).</summary>
    internal override string Composition => _composition;

    internal override void SetComposition(string text, int cursor, int selectionLength = 0)
    {
        text ??= string.Empty;
        if (text.Length > 0 && SelectionLength > 0 && _composition.Length == 0 && !ReadOnly)
        {
            // Composition replaces the selection: remove it first, as RichEdit does.
            ReplaceCore(SelectionStart, SelectionEnd, null, UndoKind.Other, NTUndoNames.Typing, userInput: true);
        }

        _composition = text;
        _compositionCursor = Math.Clamp(cursor, 0, text.Length);
        _compositionSelection = Math.Clamp(selectionLength, 0, text.Length - _compositionCursor);
        Invalidate();
        RaiseSelectionChanged();
    }

    internal override void EndComposition()
    {
        if (_composition.Length > 0)
        {
            _composition = string.Empty;
            _compositionCursor = 0;
            _compositionSelection = 0;
            Invalidate();
        }
    }

    internal override Rectangle CompositionCaretBounds
    {
        get
        {
            Rectangle caret = CaretBounds;
            if (_composition.Length > 0)
            {
                caret.X += (int)Math.Round(MeasureComposition(_compositionCursor));
            }

            return caret;
        }
    }

    /// <summary>The width of the first <paramref name="length"/> characters of the composition string.</summary>
    internal override float MeasureComposition(int length)
    {
        FontInfo info = FontOf(_insertionFormat ?? _document.InsertionFormat(_caret));
        float x = 0;
        for (int i = 0; i < length && i < _composition.Length; i++)
        {
            x += info.Metrics.GetAdvance(_composition[i]);
        }

        return x;
    }
}
