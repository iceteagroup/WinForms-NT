// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

// The window message handling of MaskedTextBox (WndProc on Windows) on top of the managed edit control:
// clipboard and undo messages, focus messages and IME composition.
public partial class MaskedTextBox
{
    // A composition is in progress (WM_IME_STARTCOMPOSITION received, WM_IME_ENDCOMPOSITION not yet).
    private bool _ntComposing;

    private protected override void NTSyncEditor()
    {
        base.NTSyncEditor();
        NTTextEditor editor = NTEditor;
        editor.Alignment = RtlTranslateHorizontal(_textAlign);

        // The caret shows the overwrite mode (the native control showed a block caret through the IME).
        editor.OverwriteMode = !_flagState[s_isNullMask] && IsOverwriteMode;
    }

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        NTSyncEditor();
        Invalidate();
    }

    // WM_COPY / WM_CUT / WM_PASTE / WM_CLEAR: formatted by the mask.
    private protected override void NTCopyCore()
    {
        if (_flagState[s_isNullMask])
        {
            base.NTCopyCore();
            return;
        }

        WmCopy();
    }

    private protected override void NTCutCore()
    {
        if (_flagState[s_isNullMask])
        {
            base.NTCutCore();
            return;
        }

        if (!ReadOnly && WmCopy())
        {
            WmClear();
        }
    }

    private protected override void NTPasteCore()
    {
        if (_flagState[s_isNullMask])
        {
            base.NTPasteCore();
            return;
        }

        WmPaste();
    }

    private protected override void NTPasteText(string text)
    {
        if (_flagState[s_isNullMask])
        {
            base.NTPasteText(text);
            return;
        }

        if (!ReadOnly)
        {
            PasteInt(text);
        }
    }

    private protected override void NTClearCore()
    {
        if (_flagState[s_isNullMask])
        {
            base.NTClearCore();
            return;
        }

        WmClear();
    }

    // EM_UNDO / WM_UNDO are ignored by MaskedTextBox.
    private protected override void NTUndoCore()
    {
    }

    internal override void NTOnSetFocus()
    {
        base.NTOnSetFocus();
        if (!_flagState[s_isNullMask] && Focused)
        {
            WmSetFocus();
        }
    }

    internal override void NTOnKillFocus()
    {
        base.NTOnKillFocus();
        if (!_flagState[s_isNullMask])
        {
            WmKillFocus();
        }
    }

    internal override void NTOnTextComposition(string text, int cursor, int selectionLength)
    {
        if (_flagState[s_isNullMask])
        {
            base.NTOnTextComposition(text, cursor, selectionLength);
            return;
        }

        // With a mask, the composition is not displayed: the committed characters are validated one by one as
        // KeyPress events. A composition that starts is placed at an edit position (WM_IME_STARTCOMPOSITION).
        bool starting = text.Length > 0 && !_ntComposing;
        _ntComposing = text.Length > 0;
        if (starting && !ReadOnly)
        {
            NTImeStartComposition();
        }
    }

    /// <summary>
    ///  WM_IME_STARTCOMPOSITION: moves the caret to the next edit position; without one, the composition is completed
    ///  (ImmNotifyIME) and the input is rejected. Returns whether the composition was rejected.
    /// </summary>
    private bool NTImeStartComposition()
    {
        GetSelectionStartAndLength(out int startPosition, out int selectionLen);
        int startEditPos = _maskedTextProvider.FindEditPositionFrom(startPosition, direction: true);
        if (startEditPos != System.ComponentModel.MaskedTextProvider.InvalidIndex)
        {
            if (selectionLen > 0 && NTIsKoreanInputLanguage)
            {
                // Korean IMEs complete composition when a character has been fully converted: the selected text is
                // deleted before the composition starts.
                int endEditPos = _maskedTextProvider.FindEditPositionFrom(startPosition + selectionLen - 1, direction: false);
                if (endEditPos >= startEditPos)
                {
                    selectionLen = endEditPos - startEditPos + 1;
                    Delete(Keys.Delete, startEditPos, selectionLen);
                }
                else
                {
                    ImeComplete();
                    OnMaskInputRejected(new MaskInputRejectedEventArgs(startPosition, System.ComponentModel.MaskedTextResultHint.UnavailableEditPosition));
                    return true;
                }
            }

            // Update the caret position.
            if (startPosition != startEditPos)
            {
                _caretTestPos = startEditPos;
                SelectionStart = _caretTestPos;
            }

            SelectionLength = 0;
            return false;
        }

        ImeComplete();
        OnMaskInputRejected(new MaskInputRejectedEventArgs(startPosition, System.ComponentModel.MaskedTextResultHint.UnavailableEditPosition));
        return true;
    }
}
