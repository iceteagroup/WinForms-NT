// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  The managed replacement of the RichEdit control: a rich text editing engine over an <see cref="NTRichDocument"/>,
///  with layout (mixed fonts, word wrap, alignment, indents, lists, tables, pictures), painting, caret navigation,
///  selection, typing, clipboard (RTF, HTML, text), IME composition and multi-level undo/redo.
/// </summary>
/// <remarks>
///  <para>
///   Positions are indexes in <see cref="Text"/>, the plain text of the document: paragraphs end with '\n' (one
///   character, like RichEdit), a line break inside a paragraph is '\v' and a picture is U+FFFC. Lines are visual
///   lines. The vertical scroll position is in pixels.
///  </para>
/// </remarks>
internal sealed partial class NTRichTextEditor : NTTextEngine
{
    private NTRichDocument _document;
    private int _anchor;
    private int _caret;

    // When the caret is at the boundary between two wrapped lines: whether it shows at the end of the first one.
    private bool _caretAtLineEnd;

    // The x position (content coordinates) Up/Down try to keep.
    private float _desiredX = -1;

    // The format set while the selection was empty: the format of the next typed text (RichEdit's insertion format).
    private NTCharFormat? _insertionFormat;

    private Font _font = Control.DefaultFont;
    private bool _multiline = true;
    private bool _wordWrap = true;
    private bool _rightToLeft;
    private Rectangle _textArea;
    private float _zoom = 1;
    private int _rightMargin;
    private bool _detectUrls = true;

    public NTRichTextEditor()
    {
        RegisterFamily(_font);
        _document = new NTRichDocument(NTCharFormat.FromFont(_font));
    }

    // ------------------------------------------------------------------------------------------------------------
    // Host notifications
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>A link was clicked: the address (or the text of a detected URL), its start and length.</summary>
    internal event Action<string, int, int>? LinkClicked;

    /// <summary>The user tried to change protected text (EN_PROTECTED): the change was refused.</summary>
    internal event Action? ProtectedChangeRefused;

    /// <summary>The formatting changed but not the text.</summary>
    internal event Action? FormatChanged;

    /// <summary>The size of the content changed (EN_REQUESTRESIZE): the content rectangle in pixels.</summary>
    internal event Action<Rectangle>? ContentsResized;

    // ------------------------------------------------------------------------------------------------------------
    // Configuration
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The control's font: the default format of the text. Changing it changes the font of all the text.</summary>
    internal override Font Font
    {
        get => _font;
        set
        {
            if (ReferenceEquals(_font, value))
            {
                return;
            }

            if (_font.Equals(value))
            {
                // The same font (a new instance of the ambient font): the text keeps its formatting.
                _font = value;
                return;
            }

            bool initial = _document.Length == 0 && _document.Paragraphs.Count == 1;
            RegisterFamily(value);
            if (NTFonts.HasTextSettings(_font) || NTFonts.HasTextSettings(value))
            {
                // The fonts of the layout take these settings.
                _fonts.Clear();
            }

            _font = value;
            _document.FormatAll(f => f.WithFont(value));
            _insertionFormat = null;
            if (initial)
            {
                _document.DefaultFormat = NTCharFormat.FromFont(value) with { ForeColor = _document.DefaultFormat.ForeColor };
            }

            InvalidateLayout();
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
                InvalidateLayout();
            }
        }
    }

    internal override bool WordWrap
    {
        get => _wordWrap;
        set
        {
            if (_wordWrap != value)
            {
                _wordWrap = value;
                _scrollX = 0;
                InvalidateLayout();
            }
        }
    }

    internal override bool RightToLeft
    {
        get => _rightToLeft;
        set
        {
            if (_rightToLeft != value)
            {
                _rightToLeft = value;
                InvalidateLayout();
            }
        }
    }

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
            if (widthChanged)
            {
                InvalidateLayout();
            }
            else
            {
                ClampScroll();
                OnScrollChanged();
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
                _fonts.Clear();
                InvalidateLayout();
            }
        }
    }

    /// <summary>The zoom factor (EM_SETZOOM): fonts, pictures and indents are scaled.</summary>
    internal float Zoom
    {
        get => _zoom;
        set
        {
            if (_zoom != value)
            {
                _zoom = value;
                _fonts.Clear();
                InvalidateLayout();
            }
        }
    }

    /// <summary>The width of the lines in pixels (RichTextBox.RightMargin); 0: the width of the view.</summary>
    internal int RightMargin
    {
        get => _rightMargin;
        set
        {
            if (_rightMargin != value)
            {
                _rightMargin = value;
                InvalidateLayout();
            }
        }
    }

    /// <summary>Whether URLs in the text are shown and clicked as links (EM_AUTOURLDETECT).</summary>
    internal bool DetectUrls
    {
        get => _detectUrls;
        set
        {
            if (_detectUrls != value)
            {
                _detectUrls = value;
                InvalidateLayout();
            }
        }
    }

    /// <summary>Whether the rich text shortcuts (Ctrl+B, Ctrl+L, Ctrl+1...) are enabled.</summary>
    internal bool RichShortcutsEnabled { get; set; } = true;

    /// <summary>Whether a mouse selection extends by whole words (RichTextBox.AutoWordSelection).</summary>
    internal bool AutoWordSelection { get; set; }

    /// <summary>The hanging indent of a paragraph that gets a bullet (RichTextBox.BulletIndent).</summary>
    internal int BulletIndent { get; set; }

    /// <summary>Whether typed characters replace the following characters (Insert toggles it).</summary>
    internal bool OverwriteMode { get; set; }

    /// <summary>The text color of the automatic color.</summary>
    internal Color DefaultForeColor { get; set; } = SystemColors.WindowText;

    internal NTRichDocument Document => _document;

    // ------------------------------------------------------------------------------------------------------------
    // Text and selection
    // ------------------------------------------------------------------------------------------------------------

    internal override string Text => _document.Text;

    /// <summary>
    ///  The text for native keyboards, with the same indexes: line breaks are line feeds, a cell mark is a tab and the
    ///  row marks are zero-width spaces (they are not text the keyboard should correct).
    /// </summary>
    internal override string InputText => string.Create(_document.Length, _document.Text, static (span, text) =>
    {
        for (int i = 0; i < span.Length; i++)
        {
            span[i] = text[i] switch
            {
                NTRichRun.LineBreakChar => '\n',
                NTRichDocument.CellChar => '\t',
                NTRichDocument.RowStartChar or NTRichDocument.RowEndChar => '\u200B',
                char c => c,
            };
        }
    });

    internal override int TextLength => _document.Length;

    internal override int SelectionStart => Math.Min(_anchor, _caret);

    internal override int SelectionLength => Math.Abs(_caret - _anchor);

    internal override int CaretIndex => _caret;

    internal int AnchorIndex => _anchor;

    internal string SelectedText => Text.Substring(SelectionStart, SelectionLength);

    /// <summary>Replaces the whole text (WM_SETTEXT). Text that starts with "{\rtf" is read as RTF, like RichEdit does.</summary>
    internal override void SetText(string? text)
    {
        text ??= string.Empty;
        NTRichDocument document = text.StartsWith("{\\rtf", StringComparison.Ordinal)
            ? RichTextConverter.RtfToDocument(text, BaseFormat)
            : NTRichDocument.FromText(text, BaseFormat);
        SetDocument(document);
    }

    /// <summary>The default character format: the control's font and the automatic color.</summary>
    internal NTCharFormat BaseFormat => NTCharFormat.FromFont(_font);

    /// <summary>Replaces the whole document: the caret goes to the start, the undo history is cleared.</summary>
    internal void SetDocument(NTRichDocument document)
    {
        _document = document;
        _document.DefaultFormat = BaseFormat;
        _anchor = _caret = 0;
        _caretAtLineEnd = false;
        _desiredX = -1;
        _insertionFormat = null;
        _scrollY = 0;
        _scrollX = 0;
        ClearUndo();
        EndComposition();
        InvalidateLayout();
        Invalidate();
        RaiseSelectionChanged();
        RaiseTextChanged();
    }

    internal override void Select(int anchor, int caret)
    {
        int length = _document.Length;
        SetSelectionCore(Math.Clamp(anchor, 0, length), Math.Clamp(caret, 0, length), keepDesiredX: false);
        BreakUndoMerge();
    }

    private void SetSelectionCore(int anchor, int caret, bool keepDesiredX, bool atLineEnd = false)
    {
        anchor = SnapIndex(anchor);
        caret = SnapIndex(caret);
        if (anchor == caret)
        {
            // An empty selection is not inside the table marks.
            anchor = caret = _document.CaretIndex(caret);
        }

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
            _insertionFormat = null;
            _undoMergeBroken = true;
            Invalidate();
            RaiseSelectionChanged();
        }
    }

    /// <summary>Moves an index out of the middle of a surrogate pair.</summary>
    private int SnapIndex(int index)
    {
        string text = Text;
        if (index > 0 && index < text.Length && char.IsLowSurrogate(text[index]) && char.IsHighSurrogate(text[index - 1]))
        {
            return index - 1;
        }

        return index;
    }

    internal override void SelectAll() => SetSelectionCore(0, _document.Length, keepDesiredX: false);

    // ------------------------------------------------------------------------------------------------------------
    // Editing
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>Replaces characters with plain text in the insertion format (EM_REPLACESEL).</summary>
    internal override void Replace(int start, int length, string text, bool canUndo = true)
    {
        int textLength = _document.Length;
        start = Math.Clamp(start, 0, textLength);
        length = Math.Clamp(length, 0, textLength - start);
        NTCharFormat format = start == SelectionStart && _insertionFormat is not null ? _insertionFormat : FormatForReplacing(start, length);
        ReplaceCore(start, start + length, TextFragment(text ?? string.Empty, format), canUndo ? UndoKind.Other : UndoKind.None, NTUndoNames.Unknown, userInput: false);
    }

    /// <summary>Replaces characters with a rich fragment (pasting, SelectedRtf, InsertHtml).</summary>
    internal void ReplaceRich(int start, int end, NTRichDocument fragment, bool canUndo, string undoName = NTUndoNames.Unknown, bool userInput = false)
        => ReplaceCore(start, end, fragment, canUndo ? UndoKind.Other : UndoKind.None, undoName, userInput);

    /// <summary>The format of text replacing a range: the first replaced character, or the format at the position.</summary>
    private NTCharFormat FormatForReplacing(int start, int length)
    {
        NTCharFormat format;
        if (length > 0)
        {
            (int p, int offset) = _document.Locate(start);
            NTRichParagraph paragraph = _document.Paragraphs[p];
            format = offset < paragraph.Length ? paragraph.FormatAt(offset) : _document.InsertionFormat(start);
        }
        else
        {
            format = _document.InsertionFormat(start);
        }

        return format.Link is null ? format : format with { Link = null };
    }

    /// <summary>A fragment with plain text: '\r\n', '\r' and '\n' are paragraph marks.</summary>
    private NTRichDocument TextFragment(string text, NTCharFormat format)
    {
        NTRichDocument fragment = NTRichDocument.FromText(text, format);
        (int p, _) = _document.Locate(SelectionStart);
        NTParaFormat paragraphFormat = _document.Paragraphs[p].Format with { Cell = null };
        foreach (NTRichParagraph paragraph in fragment.Paragraphs)
        {
            paragraph.Format = paragraphFormat;
        }

        return fragment;
    }

    /// <summary>
    ///  The primitive of every text change: replaces the text between two indexes, records the undo step, moves the
    ///  caret after the new text and notifies.
    /// </summary>
    private bool ReplaceCore(int start, int end, NTRichDocument? fragment, UndoKind kind, string undoName, bool userInput)
    {
        if (fragment is not null && fragment.Length == 0 && fragment.Paragraphs.Count <= 1 && !(fragment.Paragraphs.Count == 1 && fragment.Paragraphs[0].Runs.Count > 0))
        {
            fragment = null;
        }

        if (end <= start && fragment is null)
        {
            return false;
        }

        if (userInput && IsProtected(start, end))
        {
            ProtectedChangeRefused?.Invoke();
            Beep();
            return false;
        }

        (int first, int last) = _document.AffectedParagraphs(start, end);
        List<NTRichParagraph>? before = null;
        int countBefore = _document.Paragraphs.Count;
        if (kind != UndoKind.None)
        {
            before = Snapshot(first, last);
        }

        int anchorBefore = _anchor;
        int caretBefore = _caret;
        int caret = _document.Replace(start, end, fragment);
        int afterCount = last - first + 1 + (_document.Paragraphs.Count - countBefore);

        if (before is not null)
        {
            RecordUndo(first, before, afterCount, anchorBefore, caretBefore, caret, kind, undoName, start, end, fragment);
        }
        else if (kind == UndoKind.None)
        {
            ClearUndo();
        }

        _anchor = _caret = caret;
        _caretAtLineEnd = false;
        _desiredX = -1;
        _insertionFormat = null;
        if (userInput || kind != UndoKind.None)
        {
            Modified = true;
        }

        InvalidateLayout();
        EnsureCaretVisible();
        Invalidate();
        RaiseSelectionChanged();
        RaiseTextChanged();
        return true;
    }

    /// <summary>Whether a change of the text between two indexes touches protected text.</summary>
    internal bool IsProtected(int start, int end)
    {
        if (end > start)
        {
            foreach (NTCharFormat format in _document.FormatsIn(start, end))
            {
                if (format.Protected)
                {
                    return true;
                }
            }

            return false;
        }

        // An insertion inside protected text (between two protected characters).
        (int p, int offset) = _document.Locate(start);
        NTRichParagraph paragraph = _document.Paragraphs[p];
        return offset > 0 && offset < paragraph.Length && paragraph.FormatAt(offset - 1).Protected && paragraph.FormatAt(offset).Protected;
    }

    /// <summary>Replaces the selection with text typed or pasted by the user (length limit, read-only and protection apply).</summary>
    internal bool InsertUserText(string text, bool typing)
    {
        if (ReadOnly)
        {
            Beep();
            return false;
        }

        text = text.Replace("\0", string.Empty);
        int start = SelectionStart;
        int length = SelectionLength;
        if (typing && OverwriteMode && length == 0 && start < _document.Length && Text[start] is not ('\n' or '\t' or NTRichDocument.CellChar or NTRichRun.LineBreakChar))
        {
            length = 1;
        }

        NTCharFormat format = _insertionFormat ?? FormatForReplacing(start, length);
        NTRichDocument fragment = TextFragment(text, format);
        if (!LimitLength(ref fragment, length))
        {
            return false;
        }

        return ReplaceCore(start, start + length, fragment, typing ? UndoKind.Typing : UndoKind.Other, typing ? NTUndoNames.Typing : NTUndoNames.Unknown, userInput: true);
    }

    /// <summary>Cuts a fragment to the length the user can still enter (MaxLength).</summary>
    private bool LimitLength(ref NTRichDocument fragment, int replacedLength)
    {
        int available = MaxLength - (_document.Length - replacedLength);
        if (fragment.Length <= Math.Max(0, available))
        {
            return true;
        }

        RaiseMaxTextReached();
        Beep();
        if (available <= 0)
        {
            return false;
        }

        fragment = fragment.Extract(0, available);
        return true;
    }

    /// <summary>Inserts a rich fragment typed or pasted by the user in place of the selection.</summary>
    internal bool InsertUserFragment(NTRichDocument fragment, string undoName)
    {
        if (ReadOnly)
        {
            Beep();
            return false;
        }

        if (!LimitLength(ref fragment, SelectionLength))
        {
            return false;
        }

        BreakUndoMerge();
        bool done = ReplaceCore(SelectionStart, SelectionEnd, fragment, UndoKind.Other, undoName, userInput: true);
        BreakUndoMerge();
        return done;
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
            return ReplaceCore(SelectionStart, SelectionEnd, null, UndoKind.Other, NTUndoNames.Delete, userInput: true);
        }

        if (_caret == 0)
        {
            return false;
        }

        (int p, int offset) = _document.Locate(_caret);
        NTRichParagraph paragraph = _document.Paragraphs[p];
        if (offset == 0)
        {
            // At the start of a list item: the numbering goes first (like word processors).
            if (paragraph.Format.Numbering != NTRichNumbering.None)
            {
                ChangeParagraphs(p, p, f => f with { Numbering = NTRichNumbering.None }, NTUndoNames.Unknown);
                return true;
            }

            // Cells are not merged with the paragraph before them, nor a paragraph with a cell; the paragraphs of a cell are.
            if (p > 0 && (paragraph.IsCell || _document.Paragraphs[p - 1].IsCell) && !_document.SameCell(p - 1, p))
            {
                MoveTo(PreviousCaretIndex(_caret), extend: false, atLineEnd: false);
                return true;
            }
        }

        int previous = PreviousCharIndex(_caret);
        return ReplaceCore(previous, _caret, null, UndoKind.Backspace, NTUndoNames.Delete, userInput: true);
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
            return ReplaceCore(SelectionStart, SelectionEnd, null, UndoKind.Other, NTUndoNames.Delete, userInput: true);
        }

        if (_caret >= _document.Length)
        {
            return false;
        }

        (int p, int offset) = _document.Locate(_caret);
        if (offset == _document.Paragraphs[p].Length && p + 1 < _document.Paragraphs.Count
            && (_document.Paragraphs[p].IsCell || _document.Paragraphs[p + 1].IsCell) && !_document.SameCell(p, p + 1))
        {
            return false;
        }

        int next = NextCharIndex(_caret);
        return ReplaceCore(_caret, next, null, UndoKind.Delete, NTUndoNames.Delete, userInput: true);
    }

    internal bool DeleteWordForward()
    {
        if (SelectionLength > 0)
        {
            return Delete();
        }

        int end = NextWordStart(_caret);
        return end > _caret && !ReadOnly && ReplaceCore(_caret, end, null, UndoKind.Other, NTUndoNames.Delete, userInput: true);
    }

    internal bool DeleteWordBackward()
    {
        if (SelectionLength > 0)
        {
            return Backspace();
        }

        int start = PreviousWordStart(_caret);
        return start < _caret && !ReadOnly && ReplaceCore(start, _caret, null, UndoKind.Other, NTUndoNames.Delete, userInput: true);
    }

    /// <summary>Enter: splits the paragraph (a line break in a table cell or with Shift).</summary>
    internal bool NewParagraph(bool lineBreak)
    {
        if (ReadOnly)
        {
            Beep();
            return false;
        }

        (int p, int offset) = _document.Locate(SelectionStart);
        NTRichParagraph paragraph = _document.Paragraphs[p];
        if (!_multiline)
        {
            return false;
        }

        if (lineBreak)
        {
            return InsertUserText(NTRichRun.LineBreakChar.ToString(), typing: true);
        }

        // Enter in an empty list item ends the list.
        if (SelectionLength == 0 && paragraph.Length == 0 && paragraph.Format.Numbering != NTRichNumbering.None)
        {
            ChangeParagraphs(p, p, f => f with { Numbering = NTRichNumbering.None, LeftIndent = Math.Max(0, f.LeftIndent - Math.Max(0, -f.FirstLineIndent)), FirstLineIndent = 0 }, NTUndoNames.Unknown);
            return true;
        }

        NTCharFormat format = _insertionFormat ?? FormatForReplacing(SelectionStart, SelectionLength);
        NTRichDocument fragment = new(_document.DefaultFormat);
        fragment.Paragraphs.Clear();
        NTParaFormat paraFormat = paragraph.Format;
        fragment.Paragraphs.Add(new NTRichParagraph(paraFormat, format));
        fragment.Paragraphs.Add(new NTRichParagraph(paraFormat, format));
        fragment.Changed();
        if (!LimitLength(ref fragment, SelectionLength))
        {
            return false;
        }

        // A new paragraph is an undo step of its own.
        BreakUndoMerge();
        bool done = ReplaceCore(SelectionStart, SelectionEnd, fragment, UndoKind.Other, NTUndoNames.Typing, userInput: true);
        if (done)
        {
            // The new paragraph starts with the format of the text before the break.
            _insertionFormat = format with { Link = null };
            (int np, _) = _document.Locate(_caret);
            if (_document.Paragraphs[np].Length == 0)
            {
                _document.Paragraphs[np].MarkFormat = _insertionFormat;
            }
        }

        return done;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Formatting
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The character formats of the selection (or the insertion format when it is empty).</summary>
    internal IEnumerable<NTCharFormat> SelectionCharFormats()
    {
        if (SelectionLength == 0)
        {
            return [_insertionFormat ?? _document.InsertionFormat(_caret)];
        }

        return _document.FormatsIn(SelectionStart, SelectionEnd);
    }

    /// <summary>The paragraphs of the selection.</summary>
    internal (int First, int Last) SelectionParagraphs()
    {
        int start = SelectionStart;
        int end = SelectionEnd;
        (int first, _) = _document.Locate(start);
        (int last, int offset) = _document.Locate(end);
        if (end > start && offset == 0 && last > first)
        {
            // A selection that ends with a paragraph mark does not include the next paragraph.
            last--;
        }

        return (first, last);
    }

    /// <summary>Changes the character format of the selection (or the insertion format when it is empty).</summary>
    internal void FormatSelection(Func<NTCharFormat, NTCharFormat> change)
    {
        if (SelectionLength == 0)
        {
            NTCharFormat format = change(_insertionFormat ?? _document.InsertionFormat(_caret));
            (int p, _) = _document.Locate(_caret);
            NTRichParagraph paragraph = _document.Paragraphs[p];
            if (paragraph.Length == 0)
            {
                paragraph.MarkFormat = format;
                paragraph.Changed();
                InvalidateLayout();
            }

            _insertionFormat = format;
            Invalidate();
            return;
        }

        int start = SelectionStart;
        int end = SelectionEnd;
        (int first, int last) = _document.AffectedParagraphs(start, end);
        List<NTRichParagraph>? before = Snapshot(first, last);
        _document.FormatCharacters(start, end, change);
        if (before is not null)
        {
            RecordUndo(first, before, last - first + 1, _anchor, _caret, _caret, UndoKind.Other, NTUndoNames.Unknown, start, end, null);
            _undo[^1].AnchorAfter = _anchor;
            _undo[^1].RestoreSelection = true;
        }

        Modified = true;
        InvalidateLayout();
        Invalidate();
        RaiseSelectionChanged();
        FormatChanged?.Invoke();
    }

    /// <summary>Changes the format of the paragraphs of the selection.</summary>
    internal void FormatSelectionParagraphs(Func<NTParaFormat, NTParaFormat> change)
    {
        (int first, int last) = SelectionParagraphs();
        ChangeParagraphs(first, last, change, NTUndoNames.Unknown);
    }

    private void ChangeParagraphs(int first, int last, Func<NTParaFormat, NTParaFormat> change, string undoName)
    {
        List<NTRichParagraph>? before = Snapshot(first, last);
        _document.FormatParagraphs(first, last, change);
        if (before is not null)
        {
            RecordUndo(first, before, last - first + 1, _anchor, _caret, _caret, UndoKind.Other, undoName, 0, 0, null);
            _undo[^1].AnchorAfter = _anchor;
            _undo[^1].RestoreSelection = true;
        }

        Modified = true;
        InvalidateLayout();
        EnsureCaretVisible();
        Invalidate();
        RaiseSelectionChanged();
        FormatChanged?.Invoke();
    }

    /// <summary>Changes the format of every character (the control's colors changed).</summary>
    internal void FormatAll(Func<NTCharFormat, NTCharFormat> change)
    {
        _document.FormatAll(change);
        _insertionFormat = null;
        InvalidateLayout();
        Invalidate();
        FormatChanged?.Invoke();
    }

    // ------------------------------------------------------------------------------------------------------------
    // Rich text in and out
    // ------------------------------------------------------------------------------------------------------------

    internal string GetRtf() => RichTextConverter.DocumentToRtf(_document);

    internal string GetSelectedRtf() => RichTextConverter.DocumentToRtf(_document.Extract(SelectionStart, SelectionEnd), selection: true);

    internal string GetHtml() => RichTextConverter.DocumentToHtml(_document);

    internal string GetSelectedHtml() => SelectionLength == 0 ? string.Empty : RichTextConverter.DocumentToHtml(_document.Extract(SelectionStart, SelectionEnd));

    /// <summary>The selection as a fragment.</summary>
    internal NTRichDocument GetSelectedFragment() => _document.Extract(SelectionStart, SelectionEnd);

    // ------------------------------------------------------------------------------------------------------------
    // Clipboard
    // ------------------------------------------------------------------------------------------------------------

    internal bool CanCopy => SelectionLength > 0;

    /// <summary>The selection as a data object: RTF, HTML and text (WM_COPY of RichEdit).</summary>
    internal DataObject CreateDataObject()
    {
        NTRichDocument fragment = GetSelectedFragment();
        DataObject data = new();
        data.SetData(DataFormats.Rtf, RichTextConverter.DocumentToRtf(fragment, selection: true));
        data.SetData(DataFormats.Html, NTCfHtml.Wrap(RichTextConverter.DocumentToHtml(fragment)));
        string text = fragment.PlainText().Replace("\n", "\r\n").Replace(NTRichRun.LineBreakChar.ToString(), "\r\n");
        data.SetData(DataFormats.UnicodeText, text);
        data.SetData(DataFormats.Text, text);
        return data;
    }

    internal override void Copy()
    {
        if (CanCopy)
        {
            Clipboard.SetDataObject(CreateDataObject());
        }
    }

    internal override void Cut()
    {
        if (!CanCopy)
        {
            return;
        }

        if (ReadOnly || IsProtected(SelectionStart, SelectionEnd))
        {
            if (!ReadOnly)
            {
                ProtectedChangeRefused?.Invoke();
            }

            Beep();
            return;
        }

        Clipboard.SetDataObject(CreateDataObject());
        ReplaceCore(SelectionStart, SelectionEnd, null, UndoKind.Other, NTUndoNames.Cut, userInput: true);
    }

    internal override void Paste() => PasteFormat(null);

    internal override bool PasteText(string text) => InsertUserText(text, typing: false);

    /// <summary>Pastes the clipboard: RTF, then HTML, then text, then a picture; or only <paramref name="format"/>.</summary>
    internal void PasteFormat(string? format)
    {
        if (ReadOnly)
        {
            Beep();
            return;
        }

        if (Clipboard.GetDataObject() is not { } data)
        {
            return;
        }

        if (ReadFragment(data, format) is { } fragment)
        {
            InsertUserFragment(fragment, NTUndoNames.Paste);
        }
    }

    /// <summary>The rich fragment of a data object (clipboard or drag and drop).</summary>
    internal NTRichDocument? ReadFragment(IDataObject data, string? only = null)
    {
        NTCharFormat format = _insertionFormat ?? FormatForReplacing(SelectionStart, SelectionLength);
        if ((only is null || only == DataFormats.Rtf) && data.GetData(DataFormats.Rtf, autoConvert: false) is string rtf
            && rtf.TrimStart().StartsWith("{\\rtf", StringComparison.Ordinal))
        {
            try
            {
                return RichTextConverter.RtfToDocument(rtf, format);
            }
            catch (ArgumentException)
            {
            }
        }

        if ((only is null || only == DataFormats.Html) && data.GetData(DataFormats.Html, autoConvert: false) is string html)
        {
            return RichTextConverter.HtmlToDocument(NTCfHtml.Unwrap(html), format);
        }

        if (only is null || only == DataFormats.Text || only == DataFormats.UnicodeText || only == DataFormats.StringFormat)
        {
            if ((data.GetData(DataFormats.UnicodeText, autoConvert: true) ?? data.GetData(DataFormats.Text, autoConvert: true)) is string text && text.Length > 0)
            {
                return TextFragment(text, format);
            }
        }

        if ((only is null || only == DataFormats.Bitmap) && data.GetData(DataFormats.Bitmap, autoConvert: true) is Image image)
        {
            NTRichDocument fragment = new(format);
            fragment.Paragraphs[0].Runs.Add(NTRichRun.ForPicture(NTRichPicture.FromImage(image), format));
            fragment.Paragraphs[0].Changed();
            fragment.Changed();
            return fragment;
        }

        return null;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Character navigation helpers
    // ------------------------------------------------------------------------------------------------------------

    internal int NextCharIndex(int index)
    {
        string text = Text;
        if (index >= text.Length)
        {
            return text.Length;
        }

        return index + 1 < text.Length && char.IsHighSurrogate(text[index]) && char.IsLowSurrogate(text[index + 1]) ? index + 2 : index + 1;
    }

    internal int PreviousCharIndex(int index)
    {
        string text = Text;
        if (index <= 0)
        {
            return 0;
        }

        return index >= 2 && char.IsLowSurrogate(text[index - 1]) && char.IsHighSurrogate(text[index - 2]) ? index - 2 : index - 1;
    }

    private static bool IsBreak(char c) => c is '\n' or '\r' or NTRichRun.LineBreakChar or NTRichDocument.CellChar or NTRichDocument.RowStartChar or NTRichDocument.RowEndChar;

    private static int CharClass(char c)
    {
        if (IsBreak(c))
        {
            return 3;
        }

        if (char.IsWhiteSpace(c))
        {
            return 0;
        }

        if (c == NTRichRun.ObjectChar)
        {
            return 4;
        }

        return char.IsLetterOrDigit(c) || c == '_' || char.IsSurrogate(c)
            || char.GetUnicodeCategory(c) is Globalization.UnicodeCategory.NonSpacingMark or Globalization.UnicodeCategory.SpacingCombiningMark
            ? 1
            : 2;
    }

    /// <summary>The start of the next word (Ctrl+Right).</summary>
    internal int NextWordStart(int index)
    {
        string text = Text;
        int n = text.Length;
        if (index >= n)
        {
            return n;
        }

        int i = index;
        int cls = CharClass(text[i]);
        if (cls is 3 or 4)
        {
            i++;
        }
        else if (cls != 0)
        {
            while (i < n && CharClass(text[i]) == cls)
            {
                i++;
            }
        }

        while (i < n && CharClass(text[i]) == 0)
        {
            i++;
        }

        return i;
    }

    /// <summary>The start of the word before the caret (Ctrl+Left).</summary>
    internal int PreviousWordStart(int index)
    {
        string text = Text;
        if (index <= 0)
        {
            return 0;
        }

        int i = index;
        while (i > 0 && CharClass(text[i - 1]) == 0)
        {
            i--;
        }

        if (i == 0)
        {
            return 0;
        }

        int cls = CharClass(text[i - 1]);
        if (cls is 3 or 4)
        {
            return i == index ? i - 1 : i;
        }

        while (i > 0 && CharClass(text[i - 1]) == cls)
        {
            i--;
        }

        return i;
    }

    /// <summary>The word at <paramref name="index"/> with the spaces that follow it, for double clicks.</summary>
    internal override (int Start, int End) GetWordAt(int index)
    {
        string text = Text;
        int n = text.Length;
        if (n == 0)
        {
            return (0, 0);
        }

        int i = Math.Min(index, n - 1);
        if (IsBreak(text[i]) && i > 0 && !IsBreak(text[i - 1]))
        {
            i--;
        }

        int cls = CharClass(text[i]);
        if (cls == 3)
        {
            return (index, index);
        }

        if (cls == 4)
        {
            return (i, i + 1);
        }

        int start = i;
        int end = i + 1;
        while (start > 0 && CharClass(text[start - 1]) == cls)
        {
            start--;
        }

        while (end < n && CharClass(text[end]) == cls)
        {
            end++;
        }

        if (cls == 1)
        {
            while (end < n && CharClass(text[end]) == 0)
            {
                end++;
            }
        }

        return (start, end);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Notifications
    // ------------------------------------------------------------------------------------------------------------

    private void OnScrollChanged()
    {
        RaiseScrollChanged();
        Invalidate();
    }

    internal void RaiseLinkClicked(string link, int start, int length) => LinkClicked?.Invoke(link, start, length);

    private static void Beep()
    {
        if (NTPlatform.IsInitialized)
        {
            NTPlatform.Current.Beep();
        }
    }
}

/// <summary>The undo action names of RichEdit (EM_GETUNDONAME), as WinForms reports them.</summary>
internal static class NTUndoNames
{
    internal const string Unknown = "Unknown";
    internal const string Typing = "Typing";
    internal const string Delete = "Delete";
    internal const string DragDrop = "DragDrop";
    internal const string Cut = "Cut";
    internal const string Paste = "Paste";

    /// <summary>The localized name WinForms returns for an action.</summary>
    internal static string Localize(string name) => name switch
    {
        Typing => SR.RichTextBox_IDTyping,
        Delete => SR.RichTextBox_IDDelete,
        DragDrop => SR.RichTextBox_IDDragDrop,
        Cut => SR.RichTextBox_IDCut,
        Paste => SR.RichTextBox_IDPaste,
        _ => SR.RichTextBox_IDUnknown,
    };
}

/// <summary>The CF_HTML clipboard format: an HTML fragment with its header of offsets.</summary>
internal static class NTCfHtml
{
    private const string Header = "Version:0.9\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";
    private const string StartMarker = "<!--StartFragment-->";
    private const string EndMarker = "<!--EndFragment-->";

    /// <summary>The CF_HTML text of a fragment (offsets are UTF-8 byte offsets).</summary>
    internal static string Wrap(string fragment)
    {
        string prefix = "<html><body>" + StartMarker;
        string suffix = EndMarker + "</body></html>";
        int headerLength = string.Format(Globalization.CultureInfo.InvariantCulture, Header, 0, 0, 0, 0).Length;
        int startHtml = headerLength;
        int startFragment = startHtml + Text.Encoding.UTF8.GetByteCount(prefix);
        int endFragment = startFragment + Text.Encoding.UTF8.GetByteCount(fragment);
        int endHtml = endFragment + Text.Encoding.UTF8.GetByteCount(suffix);
        return string.Format(Globalization.CultureInfo.InvariantCulture, Header, startHtml, endHtml, startFragment, endFragment) + prefix + fragment + suffix;
    }

    /// <summary>The fragment of CF_HTML text (or the text itself when it has no header).</summary>
    internal static string Unwrap(string html)
    {
        int start = html.IndexOf(StartMarker, StringComparison.OrdinalIgnoreCase);
        int end = html.IndexOf(EndMarker, StringComparison.OrdinalIgnoreCase);
        if (start >= 0 && end > start)
        {
            return html.Substring(start + StartMarker.Length, end - start - StartMarker.Length);
        }

        int body = html.IndexOf("<html", StringComparison.OrdinalIgnoreCase);
        if (body > 0 && html.StartsWith("Version:", StringComparison.Ordinal))
        {
            return html[body..];
        }

        return html;
    }
}
