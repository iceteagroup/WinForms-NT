// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using CoreGraphics;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace System.Windows.Forms.Platform.iOS;

/// <summary>
///  The document that the iOS keyboard edits through <c>UITextInput</c> (<see cref="WinFormsView"/>): a mirror of the
///  focused WinForms text engine (its text, selection and IME composition), the plain text engine of TextBox and
///  ComboBox or the rich text engine of RichTextBox; the mirror is computed by <see cref="NTTextInputDocument"/>.
///  UIKit reads and edits the mirror synchronously; each edit is also queued to the WinForms control with the same contract as the Android backend
///  (committed text is <see cref="IPlatformWindowSink.OnTextInput"/>, marked text is
///  <see cref="IPlatformWindowSink.OnTextComposition"/>, deletions are Backspace keys), so that the control applies it
///  with its own rules (max length, casing, masks, undo). After the queue is drained the mirror is compared with the
///  control again: a difference (a change made by the program, a character the control refused, a tap that moved the
///  caret) is reported to the keyboard through the input delegate.
/// </summary>
/// <remarks>
///  Indexes are UTF-16 offsets in the control's text; while a composition is in progress the marked text is part of
///  the mirror at the caret (WinForms draws it at the caret, outside of its text). Geometry (caret, selection and marked
///  text rectangles, the point under a finger) comes from the control's text layout, in view points. A password box
///  shows its mask characters to the keyboard. A control that edits text without the WinForms text editor (a custom
///  control) gets an empty document: the keyboard still types into it, and the marked text is its only content.
/// </remarks>
internal sealed class IOSTextInput
{
    private readonly IOSPlatform _platform;
    private string _text = string.Empty;
    private int _selectionStart;
    private int _selectionLength;
    private int _markedStart = -1;
    private int _markedLength;
    private int _pending;
    private Control? _source;

    internal IOSTextInput(IOSPlatform platform) => _platform = platform;

    private WinFormsView View => _platform.View;

    /// <summary>The text of the mirror (the control's text, with the marked text at the caret).</summary>
    internal string Text => _text;

    internal int SelectionStart => _selectionStart;

    internal int SelectionLength => _selectionLength;

    /// <summary>The start of the marked text, or -1.</summary>
    internal int MarkedStart => _markedStart;

    internal int MarkedLength => _markedLength;

    internal bool HasMarkedText => _markedStart >= 0;

    /// <summary>The marked text (the IME composition in progress), or an empty string.</summary>
    internal string MarkedText => _markedStart >= 0 ? _text.Substring(_markedStart, _markedLength) : string.Empty;

    /// <summary>The input delegate of the keyboard (<c>UITextInput.inputDelegate</c>).</summary>
    internal NSObject? InputDelegate { get; set; }

    /// <summary>The focused control that edits text, and its text engine (when it uses a WinForms one).</summary>
    private static (Control? Control, NTTextEngine? Editor) Target() => NTTextInputDocument.Target(NTWindowManager.FocusedControl);

    // ---------------------------------------------------------------------------------------------------------
    // WinForms to UIKit
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Compares the mirror with the focused text editor once the queued edits were applied, and tells the keyboard
    ///  about the differences. <paramref name="reset"/>: another control got the focus (the keyboard starts again).
    /// </summary>
    internal void Synchronize(bool reset = false)
    {
        if (_pending > 0)
        {
            return;
        }

        (Control? control, NTTextEngine? editor) = Target();
        if (!reset && control != _source)
        {
            reset = true;
        }

        _source = control;
        string text;
        int start, length;
        int markedStart = -1, markedLength = 0;
        if (editor is null)
        {
            // No WinForms text editor: the document is the marked text only.
            if (reset)
            {
                text = string.Empty;
                start = length = 0;
            }
            else
            {
                return;
            }
        }
        else
        {
            // The composition the keyboard started: the marked text stays in the mirror at the caret.
            (text, start, length, markedStart, markedLength) = NTTextInputDocument.Snapshot(
                editor, MarkedText, reset ? -1 : _markedStart, _selectionStart, _selectionLength);
        }

        bool textChanged = reset || text != _text || markedStart != _markedStart || markedLength != _markedLength;
        bool selectionChanged = reset || start != _selectionStart || length != _selectionLength;
        if (!textChanged && !selectionChanged)
        {
            return;
        }

        IUITextInputDelegate? target = Delegate();
        if (selectionChanged)
        {
            target?.SelectionWillChange(View);
        }

        if (textChanged)
        {
            target?.TextWillChange(View);
        }

        _text = text;
        _selectionStart = Math.Clamp(start, 0, text.Length);
        _selectionLength = Math.Clamp(length, 0, text.Length - _selectionStart);
        _markedStart = markedStart;
        _markedLength = markedLength;
        if (textChanged)
        {
            target?.TextDidChange(View);
        }

        if (selectionChanged)
        {
            target?.SelectionDidChange(View);
        }
    }

    private IUITextInputDelegate? Delegate()
        => InputDelegate is { } value && value.Handle != NativeHandle.Zero
            ? ObjCRuntime.Runtime.GetINativeObject<IUITextInputDelegate>(value.Handle, false)
            : null;

    // ---------------------------------------------------------------------------------------------------------
    // UIKit to WinForms
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Queues <paramref name="edit"/> for the keyboard window; the mirror is compared again once it ran.</summary>
    private void Queue(Action<IPlatformWindowSink> edit)
    {
        _pending++;
        _platform.Post(() =>
        {
            try
            {
                if (_platform.TextInputWindow is { } window)
                {
                    edit(window.Sink);
                }
            }
            finally
            {
                _pending--;
                if (_pending == 0)
                {
                    // After the other events of this turn (a key that the control handles in a posted message).
                    _platform.Post(() => Synchronize());
                }
            }
        });
    }

    /// <summary>Replaces <paramref name="start"/>..<paramref name="length"/> of the mirror; the caret goes after the new text.</summary>
    private void ReplaceMirror(int start, int length, string text)
    {
        start = Math.Clamp(start, 0, _text.Length);
        length = Math.Clamp(length, 0, _text.Length - start);
        _text = _text.Remove(start, length).Insert(start, text);
        _selectionStart = start + text.Length;
        _selectionLength = 0;
    }

    /// <summary>The control's line break for a new line typed in a multiline editor.</summary>
    private static string LineBreak(string text) => NTTextInputDocument.WithLineBreaks(Target().Editor, text);

    /// <summary><c>insertText:</c>: committed text (the end of a composition, a key, a suggestion).</summary>
    internal void InsertText(string text)
    {
        PlatformTextInputOptions options = _platform.TextInputOptions;
        bool returnKey = text == "\n" && !(options.Multiline && options.ReturnKey == SoftKeyboardReturnKey.Default);
        if (_markedStart >= 0)
        {
            ReplaceMirror(_markedStart, _markedLength, returnKey ? string.Empty : LineBreak(text));
            _markedStart = -1;
            _markedLength = 0;
            Queue(sink => sink.OnTextComposition(string.Empty, 0, 0));
        }
        else if (!returnKey)
        {
            ReplaceMirror(_selectionStart, _selectionLength, LineBreak(text));
        }

        _pending++;
        try
        {
            _platform.OnInsertText(text);
        }
        finally
        {
            _platform.Post(() =>
            {
                _pending--;
                if (_pending == 0)
                {
                    _platform.Post(() => Synchronize());
                }
            });
        }
    }

    /// <summary><c>deleteBackward</c>: the delete key.</summary>
    internal void DeleteBackward()
    {
        if (_markedStart >= 0)
        {
            // Keyboards shorten the marked text with setMarkedText; a delete key removes its last character.
            string marked = MarkedText;
            SetMarkedText(marked.Length > 0 ? marked[..^1] : string.Empty, new NSRange(Math.Max(0, marked.Length - 1), 0));
            return;
        }

        if (_selectionLength > 0)
        {
            ReplaceMirror(_selectionStart, _selectionLength, string.Empty);
        }
        else if (_selectionStart > 0)
        {
            int count = 1;
            if (_selectionStart > 1 && ((char.IsLowSurrogate(_text[_selectionStart - 1]) && char.IsHighSurrogate(_text[_selectionStart - 2]))
                || (_text[_selectionStart - 1] == '\n' && _text[_selectionStart - 2] == '\r')))
            {
                count = 2;
            }

            ReplaceMirror(_selectionStart - count, count, string.Empty);
        }

        _pending++;
        _platform.SendKey(Keys.Back);
        _platform.Post(() =>
        {
            _pending--;
            if (_pending == 0)
            {
                _platform.Post(() => Synchronize());
            }
        });
    }

    /// <summary>
    ///  <c>setMarkedText:selectedRange:</c>: the composition of an input method (kana, pinyin, Hangul jamo, a word with
    ///  suggestions), shown underlined by the control at the caret; <paramref name="selected"/> is its cursor and target
    ///  clause. An empty text cancels the composition.
    /// </summary>
    internal void SetMarkedText(string? markedText, NSRange selected)
    {
        markedText ??= string.Empty;
        int start = _markedStart >= 0 ? _markedStart : _selectionStart;
        int length = _markedStart >= 0 ? _markedLength : _selectionLength;
        ReplaceMirror(start, length, markedText);
        int cursor = Math.Clamp((int)selected.Location, 0, markedText.Length);
        int selection = Math.Clamp((int)selected.Length, 0, markedText.Length - cursor);
        if (markedText.Length > 0)
        {
            _markedStart = start;
            _markedLength = markedText.Length;
            _selectionStart = start + cursor;
            _selectionLength = selection;
        }
        else
        {
            _markedStart = -1;
            _markedLength = 0;
        }

        Queue(sink => sink.OnTextComposition(markedText, cursor, selection));
    }

    /// <summary>
    ///  ImmNotifyIME CPS_COMPLETE: the marked text is committed as it is and the keyboard is told that the document
    ///  changed, so that it ends its composition.
    /// </summary>
    internal void CompleteComposition()
    {
        if (_markedStart < 0)
        {
            return;
        }

        IUITextInputDelegate? target = Delegate();
        target?.TextWillChange(View);
        UnmarkText();
        target?.TextDidChange(View);
    }

    /// <summary><c>unmarkText</c>: the marked text is committed as it is.</summary>
    internal void UnmarkText()
    {
        if (_markedStart < 0)
        {
            return;
        }

        string marked = MarkedText;
        _selectionStart = _markedStart + _markedLength;
        _selectionLength = 0;
        _markedStart = -1;
        _markedLength = 0;
        Queue(sink =>
        {
            sink.OnTextComposition(string.Empty, 0, 0);
            if (marked.Length > 0)
            {
                sink.OnTextInput(marked);
            }
        });
    }

    /// <summary>
    ///  <c>replaceRange:withText:</c>: auto-correction, a spelling suggestion, dictation, text replacement. The control
    ///  selects the range and types the text; the caret then goes back where the keyboard expects it.
    /// </summary>
    internal void ReplaceText(int start, int end, string text)
    {
        if (_markedStart >= 0)
        {
            UnmarkText();
        }

        start = Math.Clamp(start, 0, _text.Length);
        end = Math.Clamp(end, start, _text.Length);
        int oldStart = _selectionStart, oldLength = _selectionLength;
        text = LineBreak(text);
        ReplaceMirror(start, end - start, text);

        // A caret after the replaced range moves with the text (the space typed after an auto-corrected word).
        if (oldStart >= end)
        {
            _selectionStart = oldStart + text.Length - (end - start);
            _selectionLength = oldLength;
        }

        int caretStart = _selectionStart, caretLength = _selectionLength;
        Queue(sink =>
        {
            if (Target().Control is not { } control)
            {
                return;
            }

            Select(control, start, end - start);
            if (text.Length > 0)
            {
                sink.OnTextInput(text);
            }
            else if (end > start)
            {
                sink.OnKeyDown(Keys.Back, false);
                sink.OnKeyUp(Keys.Back);
            }

            Select(control, caretStart, caretLength);
        });
    }

    /// <summary><c>setSelectedTextRange:</c>: the keyboard moved the caret (space bar trackpad, a suggestion, the loupe).</summary>
    internal void SetSelection(int start, int length)
    {
        start = Math.Clamp(start, 0, _text.Length);
        length = Math.Clamp(length, 0, _text.Length - start);
        if (start == _selectionStart && length == _selectionLength)
        {
            return;
        }

        _selectionStart = start;
        _selectionLength = length;
        if (_markedStart >= 0)
        {
            if (start >= _markedStart && start + length <= _markedStart + _markedLength)
            {
                // The cursor moves inside the marked text.
                string marked = MarkedText;
                int cursor = start - _markedStart;
                Queue(sink => sink.OnTextComposition(marked, cursor, length));
                return;
            }

            UnmarkText();
            _selectionStart = start;
            _selectionLength = length;
        }

        Queue(sink =>
        {
            if (Target().Control is { } control)
            {
                Select(control, start, length);
            }
        });
    }

    private static void Select(Control control, int start, int length)
    {
        switch (control)
        {
            case TextBoxBase box:
                box.Select(start, length);
                break;
            case ComboBox combo:
                combo.Select(start, length);
                break;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Geometry (view points)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The caret rectangle before the character at <paramref name="index"/> of the mirror.</summary>
    internal CGRect CaretRect(int index)
    {
        (Control? control, NTTextEngine? editor) = Target();
        if (control is null || editor is null || !control.IsHandleCreated)
        {
            // The caret the control reported (IPlatformWindow.SetTextEditing), in window coordinates.
            if (_platform.TextInputWindow is { } window)
            {
                Rectangle caret = window.TextEditingCaret;
                return new CGRect(window.Bounds.X + caret.X, window.Bounds.Y + caret.Y, Math.Max(2, caret.Width), Math.Max(1, caret.Height));
            }

            return CGRect.Empty;
        }

        Rectangle caretRect = NTTextInputDocument.CaretRectangle(editor, Math.Clamp(index, 0, _text.Length), _markedStart, _markedLength);
        Point screen = control.PointToScreen(caretRect.Location);
        return new CGRect(screen.X, screen.Y, caretRect.Width, caretRect.Height);
    }

    /// <summary>The rectangles of <paramref name="start"/>..<paramref name="end"/>, one per line.</summary>
    internal CGRect[] RangeRects(int start, int end)
    {
        start = Math.Clamp(start, 0, _text.Length);
        end = Math.Clamp(end, start, _text.Length);
        CGRect first = CaretRect(start);
        if (end == start)
        {
            return [first];
        }

        System.Collections.Generic.List<CGRect> rects = [];
        CGRect lineStart = first;
        CGRect previous = first;
        for (int i = start + 1; i <= end; i++)
        {
            CGRect rect = CaretRect(i);
            if (rect.Y != lineStart.Y)
            {
                // A new line: the previous one ends at the last character on it.
                rects.Add(new CGRect(lineStart.X, lineStart.Y, Math.Max(2, previous.X - lineStart.X + previous.Width), lineStart.Height));
                lineStart = rect;
            }

            previous = rect;
        }

        rects.Add(new CGRect(lineStart.X, lineStart.Y, Math.Max(2, previous.X - lineStart.X), lineStart.Height));
        return [.. rects];
    }

    /// <summary>The index of the mirror nearest to <paramref name="point"/> (view points).</summary>
    internal int IndexAt(CGPoint point)
    {
        (Control? control, NTTextEngine? editor) = Target();
        if (control is null || editor is null || !control.IsHandleCreated)
        {
            return _selectionStart;
        }

        Point client = control.PointToClient(new Point((int)Math.Round((double)point.X), (int)Math.Round((double)point.Y)));
        return NTTextInputDocument.IndexAt(editor, client, _markedStart, _markedLength, _text.Length);
    }

    /// <summary>The index one line above or below <paramref name="index"/> (<c>positionFromPosition:inDirection:offset:</c>).</summary>
    internal int IndexOnLine(int index, int lines)
    {
        CGRect caret = CaretRect(index);
        if (caret.Height <= 0)
        {
            return index;
        }

        return IndexAt(new CGPoint(caret.X, caret.Y + caret.Height / 2 + lines * caret.Height));
    }

    /// <summary>Whether the focused editor lays out right to left.</summary>
    internal bool RightToLeft => Target().Editor is { RightToLeft: true };

    // ---------------------------------------------------------------------------------------------------------
    // The edit menu (cut, copy, paste, select, select all)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Whether the standard edit action <paramref name="action"/> applies to the focused editor now.</summary>
    internal bool CanPerform(string action)
    {
        (Control? control, NTTextEngine? editor) = Target();
        if (control is null || editor is null || _markedStart >= 0)
        {
            return false;
        }

        bool readOnly = editor.ReadOnly || !control.NTAcceptsTextEditing;
        return action switch
        {
            "cut:" => !readOnly && editor.SelectionLength > 0 && !editor.IsPassword,
            "copy:" => editor.SelectionLength > 0 && !editor.IsPassword,
            "paste:" => !readOnly && UIPasteboard.General.HasStrings,
            "select:" => editor.SelectionLength == 0 && editor.TextLength > 0,
            "selectAll:" => editor.TextLength > 0 && editor.SelectionLength < editor.TextLength,
            _ => false,
        };
    }

    /// <summary>Runs the standard edit action <paramref name="action"/> on the focused editor (queued).</summary>
    internal void Perform(string action)
    {
        _platform.Post(() =>
        {
            (Control? control, NTTextEngine? editor) = Target();
            if (control is null || editor is null)
            {
                return;
            }

            switch (control, action)
            {
                case (TextBoxBase box, "cut:"):
                    box.Cut();
                    break;
                case (TextBoxBase box, "copy:"):
                    box.Copy();
                    break;
                case (TextBoxBase box, "paste:"):
                    box.Paste();
                    break;
                case (_, "select:"):
                    (int start, int end) = editor.GetWordAt(Math.Max(0, editor.CaretIndex - (editor.CaretIndex == editor.TextLength ? 1 : 0)));
                    Select(control, start, end - start);
                    break;
                case (TextBoxBase box, "selectAll:"):
                    box.SelectAll();
                    break;
                case (ComboBox combo, "selectAll:"):
                    combo.SelectAll();
                    break;
                default:
                    // Another text control (an editable ComboBox): its keyboard shortcut.
                    Keys key = action switch { "cut:" => Keys.X, "copy:" => Keys.C, "paste:" => Keys.V, _ => Keys.None };
                    if (key != Keys.None && _platform.TextInputWindow is { } window)
                    {
                        window.Sink.OnKeyDown(key | Keys.Control, false);
                        window.Sink.OnKeyUp(key | Keys.Control);
                    }

                    break;
            }

            Synchronize();
        });
    }
}

/// <summary>A position in the <see cref="IOSTextInput"/> document: a UTF-16 index.</summary>
internal sealed class IOSTextPosition : UITextPosition
{
    internal IOSTextPosition(int index) => Index = index;

    internal int Index { get; }

    internal static int Of(UITextPosition? position, int fallback = 0) => position is IOSTextPosition p ? p.Index : fallback;
}

/// <summary>A range of the <see cref="IOSTextInput"/> document.</summary>
internal sealed class IOSTextRange : UITextRange
{
    private readonly IOSTextPosition _start;
    private readonly IOSTextPosition _end;

    internal IOSTextRange(int start, int end)
    {
        if (end < start)
        {
            (start, end) = (end, start);
        }

        _start = new IOSTextPosition(start);
        _end = new IOSTextPosition(end);
    }

    internal int StartIndex => _start.Index;

    internal int EndIndex => _end.Index;

    public override UITextPosition Start => _start;

    public override UITextPosition End => _end;

    public override bool IsEmpty => _start.Index == _end.Index;
}

/// <summary>A selection rectangle (<c>selectionRectsForRange:</c>).</summary>
internal sealed class IOSSelectionRect : UITextSelectionRect
{
    private readonly CGRect _rect;
    private readonly bool _start;
    private readonly bool _end;
    private readonly bool _rightToLeft;

    internal IOSSelectionRect(CGRect rect, bool start, bool end, bool rightToLeft)
    {
        _rect = rect;
        _start = start;
        _end = end;
        _rightToLeft = rightToLeft;
    }

    public override CGRect Rect => _rect;

    public override NSWritingDirection WritingDirection => _rightToLeft ? NSWritingDirection.RightToLeft : NSWritingDirection.LeftToRight;

    public override bool ContainsStart => _start;

    public override bool ContainsEnd => _end;

    public override bool IsVertical => false;
}
