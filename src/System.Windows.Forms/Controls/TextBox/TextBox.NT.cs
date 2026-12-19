// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

// The EDIT styles of TextBox (ES_PASSWORD, ES_UPPERCASE/LOWERCASE, ES_LEFT/CENTER/RIGHT, WS_HSCROLL/WS_VSCROLL)
// applied to the managed editing engine, and the placeholder text.
public partial class TextBox
{
    /// <summary>The character EDIT shows for ES_PASSWORD (a black circle).</summary>
    internal const char SystemPasswordChar = '●';

    // A middle click focuses the text box to paste PRIMARY: the first focus must not select all the text (the paste would
    // replace it) whether or not the button is still down when the focus arrives.
    private protected override void NTSuppressSelectOnFocus() => _selectionSet = true;

    private protected override void NTSyncEditor()
    {
        base.NTSyncEditor();
        NTTextEditor editor = NTEditor;
        editor.PasswordChar = _useSystemPasswordChar ? SystemPasswordChar : _passwordChar;
        editor.CharacterCasing = _characterCasing;
        editor.Alignment = RtlTranslateHorizontal(_textAlign);
    }

    private protected override (bool Horizontal, bool Vertical) NTScrollBarsShown
    {
        get
        {
            if (!Multiline)
            {
                return (false, false);
            }

            // Don't show horizontal scroll bars which won't do anything (same rule as CreateParams on Windows).
            bool horizontal = (_scrollBars & ScrollBars.Horizontal) == ScrollBars.Horizontal
                && _textAlign == HorizontalAlignment.Left
                && !WordWrap;
            bool vertical = (_scrollBars & ScrollBars.Vertical) == ScrollBars.Vertical;
            return (horizontal, vertical);
        }
    }

    private protected override void NTPaintText(PaintEventArgs e)
    {
        base.NTPaintText(e);
        if (ShouldRenderPlaceHolderText())
        {
            DrawPlaceholderText(e.Graphics);
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // AutoComplete (SHAutoComplete on the EDIT window)
    // ------------------------------------------------------------------------------------------------------------

    private NTAutoComplete? _ntAutoComplete;

    /// <summary>The AutoComplete object, when AutoComplete is enabled.</summary>
    internal NTAutoComplete? NTAutoComplete => _ntAutoComplete;

    private void NTSetAutoComplete()
    {
        if (AutoCompleteMode == AutoCompleteMode.None || AutoCompleteSource == AutoCompleteSource.None)
        {
            NTResetAutoComplete();
            return;
        }

        _ntAutoComplete ??= new NTAutoComplete(this, () => NTEditor);
        _ntAutoComplete.Mode = AutoCompleteMode;
        _ntAutoComplete.Source = AutoCompleteSource;
        _ntAutoComplete.Strings = AutoCompleteSource == AutoCompleteSource.CustomSource
            ? () => AutoCompleteCustomSource.Cast<string?>()
            : null;
    }

    private void NTResetAutoComplete()
    {
        if (_ntAutoComplete is { } autoComplete)
        {
            autoComplete.Close();
            autoComplete.Mode = AutoCompleteMode.None;
        }
    }

    private protected override void NTOnUserTextChanged()
    {
        if (_ntAutoComplete is { IsUpdating: false } autoComplete && !Multiline && _passwordChar == 0 && !_useSystemPasswordChar)
        {
            autoComplete.OnUserTextChanged();
        }
    }

    internal override void NTDefaultKeyDown(KeyEventArgs e)
    {
        if (_ntAutoComplete is { } autoComplete && autoComplete.HandleKeyDown(e.KeyData))
        {
            return;
        }

        base.NTDefaultKeyDown(e);
    }

    internal override void NTObserveKeyDown(Keys keyData)
    {
        // Enter accepts the text: the URL history and the most recently used list record it.
        if (keyData == Keys.Return && _ntAutoComplete is { } autoComplete && !Multiline && _passwordChar == 0 && !_useSystemPasswordChar)
        {
            autoComplete.OnTextAccepted(Text);
        }
    }

    internal override void NTOnKillFocus()
    {
        _ntAutoComplete?.Close();
        base.NTOnKillFocus();
    }

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        NTOnStyleChanged();
    }
}
