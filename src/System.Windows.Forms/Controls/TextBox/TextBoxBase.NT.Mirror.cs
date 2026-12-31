// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

// The browser's own text selection on a phone or tablet (NativeUI.TextSelection, WebAssembly and remote): while a text
// box has the focus, the page keeps an invisible text field over it with the same text, selection, font and scroll
// position (IPlatformTextMirror). The browser's long press, selection handles and edit menu (Cut, Copy, Paste, Select
// all) work on that field; its edits and selection come back here and are applied as the user's (typed text goes
// through KeyPress, deletions through WM_CLEAR), and the box sends its state back after each change.
// While assistive technologies are served in the page, the field is there on every device: they read the box from it.
public abstract partial class TextBoxBase
{
    private bool _ntApplyingMirror;
    private bool _ntMirrorShown;

    /// <summary>The window's text field mirror, when this box is mirrored: a plain text box, not a password.</summary>
    private IPlatformTextMirror? NTTextMirror
        => Focused && !PasswordProtect && _ntEditor is NTTextEditor
            && NTTopLevel?.Window is IPlatformTextMirror mirror && NTPlatform.IsInitialized
            && NTPlatform.Current.Browser is { } page
            && (page.NeedsTextMirror || (page.IsTouchUserInterface && NativeUI.TextSelection == NativeUIMode.Native))
            ? mirror
            : null;

    /// <summary>Sends the state of the box to the page's text field (or removes the field).</summary>
    internal void NTUpdateTextMirror()
    {
        if (_ntApplyingMirror || !IsHandleCreated || NTTopLevel is not { } window)
        {
            return;
        }

        if (NTTextMirror is not { } mirror)
        {
            NTHideTextMirror();
            return;
        }

        NTTextEngine engine = NTEngine;
        Rectangle area = engine.TextArea;
        int lineHeight = engine.LineHeightAt(0);
        int scrollY = engine.VerticalScrollPosition * lineHeight;

        // The origin of the text when it is not scrolled (alignment, the first line's top).
        Point first = engine.GetPositionFromIndex(0);
        int originX = first.X + engine.ScrollX;
        int originY = first.Y + scrollY;
        Rectangle content = Rectangle.FromLTRB(Math.Min(originX, area.Right), Math.Min(originY, area.Bottom), area.Right, area.Bottom);
        Rectangle surface = NTClientToSurface(content);
        Font font = engine.Font;
        bool backward = engine.CaretIndex == engine.SelectionStart && engine.SelectionLength > 0;
        mirror.SetTextMirror(new PlatformTextMirror(
            surface,
            engine.Text.Replace("\r\n", "\n", StringComparison.Ordinal),
            ToMirrorIndex(engine.Text, engine.SelectionStart),
            ToMirrorIndex(engine.Text, engine.SelectionEnd),
            backward,
            engine.Multiline,
            engine.WordWrap,
            ReadOnly,
            engine.RightToLeft,
            font.FontFamily.Name,
            font.SizeInPoints * 96f / 72f,
            lineHeight,
            engine.ScrollX,
            scrollY,
            window.TextMirrorAck));
        _ntMirrorShown = true;
    }

    /// <summary>Removes the page's text field (the box lost the focus).</summary>
    private void NTHideTextMirror()
    {
        if (_ntMirrorShown)
        {
            _ntMirrorShown = false;
            (NTTopLevel?.Window as IPlatformTextMirror)?.SetTextMirror(null);
        }
    }

    /// <summary>
    ///  An edit of the page's text field: a typed character through KeyPress, Enter as the key, longer text as a paste,
    ///  deleted text through WM_CLEAR.
    /// </summary>
    internal void NTApplyMirrorEdit(int start, int end, string text)
    {
        NTTextEngine engine = NTEngine;
        _ntApplyingMirror = true;
        try
        {
            start = FromMirrorIndex(engine.Text, start);
            end = Math.Max(start, FromMirrorIndex(engine.Text, end));
            engine.Select(start, end);
            if (!ReadOnly)
            {
                if (end > start)
                {
                    NTClearCore();
                }

                if (text is "\n" or "\r\n")
                {
                    // The Enter key of an on-screen keyboard: the key, as a hardware keyboard sends it.
                    if (!NTKeyboard.ProcessKeyDown(this, Keys.Enter, alt: false, out bool suppress) && !suppress)
                    {
                        NTKeyboard.ProcessChar(this, '\r', sysChar: false);
                    }

                    NTKeyboard.ProcessKeyUp(this, Keys.Enter);
                }
                else if (text.Length == 1)
                {
                    // Typed: KeyPress, as for a key.
                    NTKeyboard.ProcessChar(this, text[0], sysChar: false);
                }
                else if (text.Length > 1)
                {
                    // Pasted (the browser's Paste), or a word the keyboard completed.
                    NTPasteText(text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal));
                }
            }
        }
        finally
        {
            _ntApplyingMirror = false;
        }

        NTUpdateTextMirror();
    }

    /// <summary>A selection made in the page's text field (a tap, a long press, the handles).</summary>
    internal void NTApplyMirrorSelect(int anchor, int caret)
    {
        NTTextEngine engine = NTEngine;
        _ntApplyingMirror = true;
        try
        {
            engine.Select(FromMirrorIndex(engine.Text, anchor), FromMirrorIndex(engine.Text, caret));
        }
        finally
        {
            _ntApplyingMirror = false;
        }

        NTUpdateTextMirror();
    }

    /// <summary>The page's text field was scrolled (a drag in a multiline box): the box scrolls with it.</summary>
    internal void NTApplyMirrorScroll(int x, int y)
    {
        NTTextEngine engine = NTEngine;
        int lineHeight = Math.Max(1, engine.LineHeightAt(0));
        _ntApplyingMirror = true;
        try
        {
            engine.ScrollTo((int)Math.Round(y / (double)lineHeight), x);
        }
        finally
        {
            _ntApplyingMirror = false;
        }
    }

    // The page's text field has "\n" where the box has "\r\n" (a textarea's value never keeps a carriage return).

    /// <summary>The index in the page's text of index <paramref name="index"/> of the box's text.</summary>
    private static int ToMirrorIndex(string text, int index)
    {
        index = Math.Clamp(index, 0, text.Length);
        int pairs = 0;
        for (int i = 0; i < index; i++)
        {
            if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
            {
                pairs++;
            }
        }

        return index - pairs;
    }

    /// <summary>The index in the box's text of index <paramref name="index"/> of the page's text.</summary>
    private static int FromMirrorIndex(string text, int index)
    {
        int i = 0;
        for (int m = 0; m < index && i < text.Length; m++)
        {
            i += text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ? 2 : 1;
        }

        return i;
    }
}
