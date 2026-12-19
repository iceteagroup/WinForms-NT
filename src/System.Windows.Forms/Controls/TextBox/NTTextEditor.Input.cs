// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// Keyboard, mouse and IME input: what the EDIT window procedure did for WM_KEYDOWN, WM_CHAR, WM_xBUTTONxxx and
// WM_IME_COMPOSITION.
internal sealed partial class NTTextEditor
{
    private bool _mouseSelecting;
    private bool _wordSelecting;
    private int _wordAnchorStart;
    private int _wordAnchorEnd;
    private Point _lastMouse;

    // ------------------------------------------------------------------------------------------------------------
    // Keyboard
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  The default handling of a key down (navigation, Delete, Insert shortcuts). Returns whether the key was handled.
    /// </summary>
    internal override bool HandleKeyDown(Keys keyData, bool shortcutsEnabled = true)
    {
        Keys key = keyData & Keys.KeyCode;
        bool shift = (keyData & Keys.Shift) != 0;
        bool control = (keyData & Keys.Control) != 0;
        if ((keyData & Keys.Alt) != 0)
        {
            return false;
        }

        switch (key)
        {
            case Keys.Left:
                // In a right-to-left box the text reads from the right: Left goes forward.
                MoveHorizontal(forward: _rightToLeft, shift, control);
                return true;
            case Keys.Right:
                MoveHorizontal(forward: !_rightToLeft, shift, control);
                return true;
            case Keys.Up:
                if (!_multiline)
                {
                    MoveHorizontal(forward: false, shift, control);
                }
                else if (control)
                {
                    ScrollTo(_firstLine - 1, _scrollX);
                }
                else
                {
                    MoveVertical(-1, shift);
                }

                return true;
            case Keys.Down:
                if (!_multiline)
                {
                    MoveHorizontal(forward: true, shift, control);
                }
                else if (control)
                {
                    ScrollTo(_firstLine + 1, _scrollX);
                }
                else
                {
                    MoveVertical(1, shift);
                }

                return true;
            case Keys.Home:
                MoveTo(control ? 0 : _lines[CaretLine].Start, shift, atLineEnd: false);
                return true;
            case Keys.End:
                if (control)
                {
                    MoveTo(_text.Length, shift, atLineEnd: false);
                }
                else
                {
                    Line line = _lines[CaretLine];
                    MoveTo(line.ContentEnd, shift, atLineEnd: line.IsSoftWrapped);
                }

                return true;
            case Keys.PageUp:
            case Keys.PageDown:
                if (_multiline)
                {
                    int lines = VisibleLineCount * (key == Keys.PageUp ? -1 : 1);
                    ScrollTo(_firstLine + lines, _scrollX);
                    MoveVertical(lines, shift);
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

                return false;
        }

        return false;
    }

    /// <summary>
    ///  The default handling of a character (WM_CHAR): text, Backspace, Enter, Tab and the Ctrl+letter shortcuts.
    ///  Returns whether the character was handled.
    /// </summary>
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

                InsertUserText(NewLine, typing: true);
                return true;
            case '\t':
                if (!_multiline)
                {
                    return false;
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
            // Other control characters are ignored.
            return false;
        }

        InsertUserText(c.ToString(), typing: true);
        return true;
    }

    private void MoveHorizontal(bool forward, bool shift, bool control)
    {
        int caret = _caret;
        if (!shift && SelectionLength > 0 && !control)
        {
            // Collapse the selection to its start or end.
            MoveTo(forward ? SelectionEnd : SelectionStart, extend: false, atLineEnd: false);
            return;
        }

        int target = control
            ? (forward ? NextWordStart(caret) : PreviousWordStart(caret))
            : (forward ? NextCharIndex(caret) : PreviousCharIndex(caret));
        MoveTo(target, shift, atLineEnd: false);
    }

    private void MoveVertical(int lines, bool shift)
    {
        int line = CaretLine;
        float x = _desiredX >= 0 ? _desiredX : XOf(line, _caret);
        int target = Math.Clamp(line + lines, 0, _lines.Count - 1);
        int index = _caret;
        bool atLineEnd = _caretAtLineEnd;
        if (target != line)
        {
            // Like EDIT, Up on the first line and Down on the last line keep the caret where it is.
            index = IndexFromX(target, x, out atLineEnd);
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

    /// <summary>A left button press at a client point: places the caret, extends (Shift) or selects a word (double click).</summary>
    internal override void MouseDown(Point point, int clicks, bool shift)
    {
        _lastMouse = point;
        int index = GetIndexFromPosition(point, out bool atLineEnd);
        _mouseSelecting = true;
        _wordSelecting = false;
        if (clicks >= 2)
        {
            (int start, int end) = GetWordAt(index);
            _wordSelecting = true;
            _wordAnchorStart = start;
            _wordAnchorEnd = end;
            SetSelectionCore(start, end, keepDesiredX: false);
        }
        else
        {
            SetSelectionCore(shift ? _anchor : index, index, keepDesiredX: false, atLineEnd);
        }

        EnsureCaretVisible();
    }

    /// <summary>The mouse moved while the button is down: extends the selection (scrolling when outside the view).</summary>
    internal override void MouseMove(Point point)
    {
        if (!_mouseSelecting)
        {
            return;
        }

        _lastMouse = point;
        Point clamped = point;
        if (_multiline)
        {
            // Outside the view vertically: scroll one line toward the mouse.
            if (point.Y < _textArea.Y && _firstLine > 0)
            {
                ScrollTo(_firstLine - 1, _scrollX);
            }
            else if (point.Y >= _textArea.Bottom && _firstLine < MaxFirstLine)
            {
                ScrollTo(_firstLine + 1, _scrollX);
            }

            clamped.Y = Math.Clamp(point.Y, _textArea.Y, Math.Max(_textArea.Y, _textArea.Bottom - 1));
        }

        int index = GetIndexFromPosition(clamped, out bool atLineEnd);
        if (_wordSelecting)
        {
            (int start, int end) = GetWordAt(index);
            if (index < _wordAnchorStart)
            {
                SetSelectionCore(_wordAnchorEnd, start, keepDesiredX: false);
            }
            else
            {
                SetSelectionCore(_wordAnchorStart, Math.Max(end, _wordAnchorEnd), keepDesiredX: false);
            }
        }
        else
        {
            SetSelectionCore(_anchor, index, keepDesiredX: false, atLineEnd);
        }

        EnsureCaretVisible();
    }

    /// <summary>Whether a mouse selection is in progress and the mouse is outside the view (the host repeats <see cref="DragScroll"/>).</summary>
    internal override bool NeedsDragScroll => _mouseSelecting && !_textArea.Contains(_lastMouse);

    /// <summary>Repeats the selection extension while the mouse is held outside the view.</summary>
    internal override void DragScroll() => MouseMove(_lastMouse);

    internal override void MouseUp() => _mouseSelecting = false;

    internal override bool IsMouseSelecting => _mouseSelecting;

    // ------------------------------------------------------------------------------------------------------------
    // IME composition
    // ------------------------------------------------------------------------------------------------------------

    private string _composition = string.Empty;
    private int _compositionCursor;
    private int _compositionSelection;

    /// <summary>The IME composition string in progress (displayed at the caret, not yet part of the text).</summary>
    internal override string Composition => _composition;

    /// <summary>
    ///  Sets the composition string, its cursor and the length of its target clause (the part being converted, from the
    ///  cursor: drawn with a thick underline).
    /// </summary>
    internal override void SetComposition(string text, int cursor, int selectionLength = 0)
    {
        text ??= string.Empty;
        if (text.Length > 0 && SelectionLength > 0 && _composition.Length == 0 && !ReadOnly)
        {
            // Composition replaces the selection: remove it first, as EDIT does.
            ReplaceCore(SelectionStart, SelectionLength, string.Empty, UndoKind.Other, userInput: true);
        }

        _composition = text;
        _compositionCursor = Math.Clamp(cursor, 0, text.Length);
        _compositionSelection = Math.Clamp(selectionLength, 0, text.Length - _compositionCursor);
        Invalidate();
        OnSelectionChanged();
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

    /// <summary>The caret rectangle including the composition cursor, for the IME candidate window.</summary>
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
        float x = 0;
        for (int i = 0; i < length && i < _composition.Length; i++)
        {
            x += Metrics.GetAdvance(_composition[i]);
        }

        return x;
    }
}
