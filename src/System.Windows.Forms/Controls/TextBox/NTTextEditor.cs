// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  The managed replacement of the Windows EDIT control: a plain text editing engine (single-line or multi-line)
///  with selection, caret navigation, word wrap, scrolling, undo/redo, clipboard and IME composition display.
/// </summary>
/// <remarks>
///  <para>
///   The engine is independent of <see cref="Control"/>: a host (<see cref="TextBoxBase"/>) forwards input, paints it
///   with <see cref="Paint"/> and is notified through callbacks. Positions are UTF-16 indexes, like EDIT. Lines are
///   visual lines (after word wrap), like the EM_LINEFROMCHAR/EM_LINEINDEX messages.
///  </para>
///  <para>
///   Text is measured with per-character advance widths (cached per font) and drawn in runs placed at the same
///   positions, so caret positions, hit testing and drawing agree. Layout is incremental: an edit only re-measures
///   the paragraphs it touches.
///  </para>
/// </remarks>
internal sealed partial class NTTextEditor : NTTextEngine
{
    private string _text = string.Empty;
    private int _anchor;
    private int _caret;

    // When the caret is at the boundary between two wrapped lines: whether it shows at the end of the first one.
    private bool _caretAtLineEnd;

    // The x position (content coordinates) Up/Down try to keep.
    private float _desiredX = -1;

    // ------------------------------------------------------------------------------------------------------------
    // Configuration
    // ------------------------------------------------------------------------------------------------------------

    private Font _font = Control.DefaultFont;
    private bool _multiline;
    private bool _wordWrap = true;
    private char _passwordChar;
    private HorizontalAlignment _alignment;
    private Rectangle _textArea;

    internal override Font Font
    {
        get => _font;
        set
        {
            if (!ReferenceEquals(_font, value))
            {
                _font = value;
                _metrics = null;
                _bidiCache.Clear();
                RelayoutAll();
            }
        }
    }

    private bool _clearType;

    internal override bool ClearTypeText
    {
        get => _clearType;
        set
        {
            if (_clearType != value)
            {
                _clearType = value;
                _metrics = null;
                _bidiCache.Clear();
                RelayoutAll();
            }
        }
    }

    internal override bool Multiline
    {
        get => _multiline;
        set
        {
            if (_multiline != value)
            {
                _multiline = value;
                _firstLine = 0;
                _scrollX = 0;
                RelayoutAll();
            }
        }
    }

    /// <summary>Whether long lines wrap (multi-line only).</summary>
    internal override bool WordWrap
    {
        get => _wordWrap;
        set
        {
            if (_wordWrap != value)
            {
                _wordWrap = value;
                _scrollX = 0;
                RelayoutAll();
            }
        }
    }

    /// <summary>The character displayed instead of the text, or '\0'.</summary>
    internal char PasswordChar
    {
        get => _passwordChar;
        set
        {
            if (_passwordChar != value)
            {
                _passwordChar = value;
                RelayoutAll();
            }
        }
    }

    internal override bool IsPassword => _passwordChar != '\0';

    internal override string InputText => IsPassword ? new string(_passwordChar, TextLength) : Text;

    internal override string InputLineBreak => NewLine;

    internal HorizontalAlignment Alignment
    {
        get => _alignment;
        set
        {
            if (_alignment != value)
            {
                _alignment = value;
                EnsureCaretVisible();
                Invalidate();
            }
        }
    }

    internal CharacterCasing CharacterCasing { get; set; }

    /// <summary>Whether typed characters replace the following characters.</summary>
    internal bool OverwriteMode { get; set; }

    /// <summary>The line break Enter inserts in multi-line mode (CR LF for EDIT, LF for RichEdit).</summary>
    internal string NewLine { get; set; } = "\r\n";

    /// <summary>The formatting rectangle (EM_GETRECT) in client coordinates.</summary>
    internal override Rectangle TextArea
    {
        get => _textArea;
        set
        {
            if (_textArea == value)
            {
                return;
            }

            bool widthChanged = _textArea.Width != value.Width;
            _textArea = value;
            if (widthChanged && IsWrapping)
            {
                RelayoutAll();
            }
            else
            {
                ClampScroll();
                OnScrollChanged();
            }
        }
    }

    private bool IsWrapping => _multiline && _wordWrap;

    // ------------------------------------------------------------------------------------------------------------
    // Text and selection
    // ------------------------------------------------------------------------------------------------------------

    internal override string Text => _text;

    internal override int TextLength => _text.Length;

    internal override int SelectionStart => Math.Min(_anchor, _caret);

    internal override int SelectionLength => Math.Abs(_caret - _anchor);

    /// <summary>The caret position (the active end of the selection).</summary>
    internal override int CaretIndex => _caret;

    /// <summary>The fixed end of the selection.</summary>
    internal int AnchorIndex => _anchor;

    internal string SelectedText => _text.Substring(SelectionStart, SelectionLength);

    /// <summary>Replaces the whole text (WM_SETTEXT): the caret goes to the start, the undo history is cleared.</summary>
    internal override void SetText(string? text)
    {
        text ??= string.Empty;
        text = ApplyCasing(text);
        _text = text;
        _anchor = _caret = 0;
        _caretAtLineEnd = false;
        _desiredX = -1;
        _firstLine = 0;
        _scrollX = 0;
        ClearUndo();
        EndComposition();
        RelayoutAll();
        OnSelectionChanged();
    }

    /// <summary>Selects text (EM_SETSEL). <paramref name="caret"/> is the active end.</summary>
    internal override void Select(int anchor, int caret)
    {
        anchor = SnapIndex(Math.Clamp(anchor, 0, _text.Length));
        caret = SnapIndex(Math.Clamp(caret, 0, _text.Length));
        SetSelectionCore(anchor, caret, keepDesiredX: false);
        BreakUndoMerge();
    }

    private void SetSelectionCore(int anchor, int caret, bool keepDesiredX, bool atLineEnd = false)
    {
        bool changed = anchor != _anchor || caret != _caret || atLineEnd != _caretAtLineEnd;
        _anchor = anchor;
        _caret = caret;
        _caretAtLineEnd = atLineEnd;
        if (!keepDesiredX)
        {
            _desiredX = -1;
        }

        if (changed)
        {
            _undoMergeBroken = true;
            Invalidate();
            OnSelectionChanged();
        }
    }

    /// <summary>Moves an index out of the middle of a surrogate pair or a CR LF pair.</summary>
    private int SnapIndex(int index)
    {
        if (index > 0 && index < _text.Length)
        {
            if (char.IsLowSurrogate(_text[index]) && char.IsHighSurrogate(_text[index - 1]))
            {
                return index - 1;
            }

            if (_text[index] == '\n' && _text[index - 1] == '\r')
            {
                return index - 1;
            }
        }

        return index;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Editing
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Replaces <paramref name="length"/> characters at <paramref name="start"/> (EM_REPLACESEL-like primitive used by
    ///  the API): no casing or length limit, the change can be undone, the caret goes after the inserted text.
    /// </summary>
    internal override void Replace(int start, int length, string text, bool canUndo = true)
    {
        start = Math.Clamp(start, 0, _text.Length);
        length = Math.Clamp(length, 0, _text.Length - start);
        ReplaceCore(start, length, text ?? string.Empty, canUndo ? UndoKind.Other : UndoKind.None, userInput: false);
    }

    /// <summary>Replaces the selection with text typed or pasted by the user (casing, length limit and line filter apply).</summary>
    internal bool InsertUserText(string text, bool typing)
    {
        if (ReadOnly)
        {
            Beep();
            return false;
        }

        text = ApplyCasing(text);
        if (!_multiline)
        {
            // A single-line edit control keeps the first line of pasted text.
            int newLine = text.AsSpan().IndexOfAny('\r', '\n');
            if (newLine >= 0)
            {
                text = text[..newLine];
            }
        }

        text = text.Replace("\0", string.Empty);

        int start = SelectionStart;
        int length = SelectionLength;
        if (typing && OverwriteMode && length == 0 && start < _text.Length && !IsLineBreak(_text[start]))
        {
            length = NextCharIndex(start) - start;
        }

        int available = MaxLength - (_text.Length - length);
        if (text.Length > Math.Max(0, available))
        {
            text = text[..Math.Max(0, available)];
            RaiseMaxTextReached();
            Beep();
            if (text.Length == 0 && length == 0)
            {
                return false;
            }
        }

        if (text.Length == 0 && length == 0)
        {
            return false;
        }

        ReplaceCore(start, length, text, typing ? UndoKind.Typing : UndoKind.Other, userInput: true);
        return true;
    }

    private string ApplyCasing(string text) => CharacterCasing switch
    {
        CharacterCasing.Upper => text.ToUpper(Globalization.CultureInfo.CurrentCulture),
        CharacterCasing.Lower => text.ToLower(Globalization.CultureInfo.CurrentCulture),
        _ => text,
    };

    private void ReplaceCore(int start, int length, string text, UndoKind kind, bool userInput)
    {
        if (length == 0 && text.Length == 0)
        {
            return;
        }

        string removed = _text.Substring(start, length);
        if (kind != UndoKind.None)
        {
            RecordUndo(start, removed, text, kind);
        }

        _text = string.Concat(_text.AsSpan(0, start), text, _text.AsSpan(start + length));
        RelayoutRange(start, length, text.Length);

        int caret = start + text.Length;
        _anchor = _caret = caret;
        _caretAtLineEnd = false;
        _desiredX = -1;
        if (userInput || kind != UndoKind.None)
        {
            Modified = true;
        }

        EnsureCaretVisible();
        Invalidate();
        OnSelectionChanged();
        RaiseTextChanged();
    }

    /// <summary>Deletes the selection, or the character before the caret (Backspace).</summary>
    internal bool Backspace()
    {
        if (ReadOnly)
        {
            Beep();
            return false;
        }

        if (SelectionLength > 0)
        {
            ReplaceCore(SelectionStart, SelectionLength, string.Empty, UndoKind.Other, userInput: true);
            return true;
        }

        if (_caret == 0)
        {
            return false;
        }

        int previous = PreviousCharIndex(_caret);
        ReplaceCore(previous, _caret - previous, string.Empty, UndoKind.Backspace, userInput: true);
        return true;
    }

    /// <summary>Deletes the selection, or the character after the caret (Delete).</summary>
    internal override bool Delete()
    {
        if (ReadOnly)
        {
            Beep();
            return false;
        }

        if (SelectionLength > 0)
        {
            ReplaceCore(SelectionStart, SelectionLength, string.Empty, UndoKind.Other, userInput: true);
            return true;
        }

        if (_caret >= _text.Length)
        {
            return false;
        }

        int next = NextCharIndex(_caret);
        ReplaceCore(_caret, next - _caret, string.Empty, UndoKind.Delete, userInput: true);
        return true;
    }

    /// <summary>Deletes from the caret to the start of the next word (Ctrl+Delete).</summary>
    internal bool DeleteWordForward()
    {
        if (ReadOnly)
        {
            Beep();
            return false;
        }

        if (SelectionLength > 0)
        {
            return Delete();
        }

        int end = NextWordStart(_caret);
        if (end <= _caret)
        {
            return false;
        }

        ReplaceCore(_caret, end - _caret, string.Empty, UndoKind.Other, userInput: true);
        return true;
    }

    /// <summary>Deletes from the start of the previous word to the caret (Ctrl+Backspace).</summary>
    internal bool DeleteWordBackward()
    {
        if (ReadOnly)
        {
            Beep();
            return false;
        }

        if (SelectionLength > 0)
        {
            return Backspace();
        }

        int start = PreviousWordStart(_caret);
        if (start >= _caret)
        {
            return false;
        }

        ReplaceCore(start, _caret - start, string.Empty, UndoKind.Other, userInput: true);
        return true;
    }

    internal override void SelectAll() => SetSelectionCore(0, _text.Length, keepDesiredX: false);

    // ------------------------------------------------------------------------------------------------------------
    // Clipboard
    // ------------------------------------------------------------------------------------------------------------

    internal bool CanCopy => SelectionLength > 0 && !IsPassword;

    /// <summary>Copies the selection to the clipboard (WM_COPY). Password text is never copied.</summary>
    internal override void Copy()
    {
        if (CanCopy)
        {
            Clipboard.SetText(SelectedText);
        }
    }

    /// <summary>Cuts the selection to the clipboard (WM_CUT).</summary>
    internal override void Cut()
    {
        if (!CanCopy)
        {
            return;
        }

        if (ReadOnly)
        {
            Beep();
            return;
        }

        Clipboard.SetText(SelectedText);
        ReplaceCore(SelectionStart, SelectionLength, string.Empty, UndoKind.Other, userInput: true);
    }

    /// <summary>Replaces the selection with the clipboard text (WM_PASTE).</summary>
    internal override void Paste()
    {
        if (ReadOnly)
        {
            Beep();
            return;
        }

        string text = Clipboard.GetText();
        if (!string.IsNullOrEmpty(text))
        {
            BreakUndoMerge();
            InsertUserText(text, typing: false);
            BreakUndoMerge();
        }
    }

    internal override bool PasteText(string text) => InsertUserText(text, typing: false);

    // ------------------------------------------------------------------------------------------------------------
    // Character navigation helpers
    // ------------------------------------------------------------------------------------------------------------

    internal static bool IsLineBreak(char c) => c is '\r' or '\n';

    /// <summary>The index after the character at <paramref name="index"/> (surrogate pairs and CR LF are one unit).</summary>
    internal int NextCharIndex(int index)
    {
        if (index >= _text.Length)
        {
            return _text.Length;
        }

        char c = _text[index];
        if (index + 1 < _text.Length)
        {
            char next = _text[index + 1];
            if ((c == '\r' && next == '\n') || (char.IsHighSurrogate(c) && char.IsLowSurrogate(next)))
            {
                return index + 2;
            }
        }

        return index + 1;
    }

    /// <summary>The index of the character before <paramref name="index"/>.</summary>
    internal int PreviousCharIndex(int index)
    {
        if (index <= 0)
        {
            return 0;
        }

        if (index >= 2)
        {
            char c = _text[index - 1];
            char previous = _text[index - 2];
            if ((c == '\n' && previous == '\r') || (char.IsLowSurrogate(c) && char.IsHighSurrogate(previous)))
            {
                return index - 2;
            }
        }

        return index - 1;
    }

    private static int CharClass(char c)
    {
        if (IsLineBreak(c))
        {
            return 3;
        }

        if (char.IsWhiteSpace(c))
        {
            return 0;
        }

        return char.IsLetterOrDigit(c) || c == '_' || char.IsSurrogate(c)
            || char.GetUnicodeCategory(c) is Globalization.UnicodeCategory.NonSpacingMark or Globalization.UnicodeCategory.SpacingCombiningMark
            ? 1
            : 2;
    }

    /// <summary>The start of the next word (Ctrl+Right).</summary>
    internal int NextWordStart(int index)
    {
        int n = _text.Length;
        if (IsPassword)
        {
            return n;
        }

        if (index >= n)
        {
            return n;
        }

        int i = index;
        int cls = CharClass(_text[i]);
        if (cls == 3)
        {
            i = NextCharIndex(i);
        }
        else if (cls != 0)
        {
            while (i < n && CharClass(_text[i]) == cls)
            {
                i++;
            }
        }

        while (i < n && CharClass(_text[i]) == 0)
        {
            i++;
        }

        return i;
    }

    /// <summary>The start of the word before the caret (Ctrl+Left).</summary>
    internal int PreviousWordStart(int index)
    {
        if (IsPassword || index <= 0)
        {
            return 0;
        }

        int i = index;
        while (i > 0 && CharClass(_text[i - 1]) == 0)
        {
            i--;
        }

        if (i == 0)
        {
            return 0;
        }

        int cls = CharClass(_text[i - 1]);
        if (cls == 3)
        {
            return i == index ? PreviousCharIndex(i) : i;
        }

        while (i > 0 && CharClass(_text[i - 1]) == cls)
        {
            i--;
        }

        return i;
    }

    /// <summary>The word (run of characters of the same class) at <paramref name="index"/>, for double clicks.</summary>
    internal override (int Start, int End) GetWordAt(int index)
    {
        int n = _text.Length;
        if (n == 0)
        {
            return (0, 0);
        }

        if (IsPassword)
        {
            return (0, n);
        }

        int i = Math.Min(index, n - 1);
        if (IsLineBreak(_text[i]) && i > 0 && !IsLineBreak(_text[i - 1]))
        {
            // Double click past the end of a line: the last word of the line.
            i--;
        }

        int cls = CharClass(_text[i]);
        if (cls == 3)
        {
            return (index, index);
        }

        int start = i;
        int end = i + 1;
        while (start > 0 && CharClass(_text[start - 1]) == cls)
        {
            start--;
        }

        while (end < n && CharClass(_text[end]) == cls)
        {
            end++;
        }

        if (cls == 1)
        {
            // Like EDIT, a word includes the spaces that follow it.
            while (end < n && CharClass(_text[end]) == 0)
            {
                end++;
            }
        }

        return (start, end);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Notifications
    // ------------------------------------------------------------------------------------------------------------

    private void OnSelectionChanged() => RaiseSelectionChanged();

    private void OnScrollChanged()
    {
        RaiseScrollChanged();
        Invalidate();
    }

    private static void Beep()
    {
        if (NTPlatform.IsInitialized)
        {
            NTPlatform.Current.Beep();
        }
    }
}
