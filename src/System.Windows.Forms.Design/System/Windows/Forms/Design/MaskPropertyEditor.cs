// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Design;

namespace System.Windows.Forms.Design;

/// <summary>
///  Edits an input mask (<see cref="MaskedTextBox.Mask"/>) in the Input Mask dialog: a list of common masks, the
///  mask itself as text, and a masked text box to try it in. A double click on a mask of the list accepts it. Cancel
///  keeps the value. WinForms-NT: written for this assembly.
/// </summary>
internal sealed class MaskPropertyEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(provider, value, nonBlocking: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(provider, value, nonBlocking: true);

    private static async Task<object?> NTEditValue(IServiceProvider provider, object? value, bool nonBlocking)
    {
        if (value is not (null or string))
        {
            return value;
        }

        using MaskDialog dialog = new(value as string ?? "");
        DialogResult result = await NTEditorAsync.ShowDialog(NTEditorUI.Service(provider), dialog, nonBlocking).ConfigureAwait(true);
        return result == DialogResult.OK ? dialog.Mask : value;
    }
}

/// <summary>The Input Mask dialog of <see cref="MaskPropertyEditor"/>.</summary>
internal sealed class MaskDialog : Form
{
    private readonly ListView _masks;
    private readonly TextBox _mask;
    private readonly MaskedTextBox _preview;
    private readonly Label _error;
    private readonly PictureBox _errorIcon;
    private readonly Bitmap _errorImage;
    private readonly Button _ok;
    private bool _showing;

    public MaskDialog(string mask)
    {
        const int M = NTEditorUI.Margin;
        NTEditorUI.Dialog(this, SR.NTMaskEditor_Title, new Size(460, 440), sizable: true);
        int width = ClientSize.Width - 2 * M;
        Label prompt = NTEditorUI.Label(SR.NTMaskEditor_Instruction, M, M, width);
        prompt.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _masks = new ListView
        {
            Name = "masks",
            View = View.Details,
            FullRowSelect = true,
            HideSelection = false,
            MultiSelect = false,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
            Bounds = new Rectangle(M, M + NTEditorUI.LabelHeight + 2, width, 252),
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
        };
        _masks.Columns.Add(SR.NTMaskEditor_Description, 240);
        _masks.Columns.Add(SR.NTMaskEditor_Mask, width - 240 - SystemInformation.VerticalScrollBarWidth - 4);
        foreach ((string description, string value) in Masks)
        {
            _masks.Items.Add(new ListViewItem([description, value]) { Tag = value });
        }

        _masks.Items.Add(new ListViewItem([SR.NTMaskEditor_Custom, ""]));

        int labelWidth = NTEditorUI.LabelWidthFor(70, SR.NTMaskEditor_MaskLabel, SR.NTMaskEditor_Preview);
        int row = _masks.Bottom + NTEditorUI.Gap;
        Label maskLabel = NTEditorUI.FieldLabel(SR.NTMaskEditor_MaskLabel, M, row, labelWidth);
        _mask = new TextBox { Name = "mask", Bounds = new Rectangle(M + labelWidth, row, width - labelWidth, NTEditorUI.FieldHeight) };
        row += NTEditorUI.FieldHeight + NTEditorUI.Gap;
        Label previewLabel = NTEditorUI.FieldLabel(SR.NTMaskEditor_Preview, M, row, labelWidth);
        _preview = new MaskedTextBox { Name = "preview", Bounds = new Rectangle(M + labelWidth, row, width - labelWidth, NTEditorUI.FieldHeight) };
        row += NTEditorUI.FieldHeight + 4;

        // A mask that is not valid: the error picture of the system and a line in the text color, which reads on
        // every theme (no color of its own).
        _errorImage = SystemIcons.Error.ToBitmap();
        _errorIcon = new PictureBox
        {
            Name = "errorIcon",
            Image = _errorImage,
            SizeMode = PictureBoxSizeMode.Zoom,
            Bounds = new Rectangle(M + labelWidth, row + 2, 16, 16),
            Visible = false,
        };
        _error = new Label
        {
            Name = "error",
            Bounds = new Rectangle(M + labelWidth + 20, row, width - labelWidth - 20, NTEditorUI.LabelHeight),
            TextAlign = ContentAlignment.MiddleLeft,
            Text = SR.NTMaskEditor_Invalid,
            UseMnemonic = false,
            Visible = false,
        };
        foreach (Control control in new Control[] { maskLabel, previewLabel, _errorIcon })
        {
            control.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        }

        foreach (Control control in new Control[] { _mask, _preview, _error })
        {
            control.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        }

        // Each label is followed by its field in the tab order: its access key goes there.
        Controls.AddRange([prompt, _masks, maskLabel, _mask, previewLabel, _preview, _errorIcon, _error]);
        (_ok, _) = NTEditorUI.OkCancel(this);

        _mask.Text = mask;
        MaskChanged();
        _mask.TextChanged += (_, _) => MaskChanged();
        _masks.SelectedIndexChanged += (_, _) => ListChanged();
        _masks.DoubleClick += (_, _) => AcceptRow();
        _masks.Resize += (_, _) => FitColumns();
        FitColumns();
    }

    /// <summary>A double click on a mask of the list: the dialog closes with it, as OK does.</summary>
    internal void AcceptRow()
    {
        if (_ok.Enabled && _masks.SelectedItems.Count > 0)
        {
            DialogResult = DialogResult.OK;
        }
    }

    /// <summary>The columns fill the list at every size of the dialog: the descriptions take what the masks leave.</summary>
    private void FitColumns()
    {
        int width = _masks.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 4;
        if (width > 160 && _masks.Columns.Count == 2)
        {
            _masks.Columns[1].Width = Math.Max(120, width * 2 / 5);
            _masks.Columns[0].Width = width - _masks.Columns[1].Width;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _errorImage.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>The masks offered, each with what it is for.</summary>
    internal static IReadOnlyList<(string Description, string Mask)> Masks =>
    [
        (SR.NTMaskEditor_Numeric, "00000"),
        (SR.NTMaskEditor_Phone, "(999) 000-0000"),
        (SR.NTMaskEditor_PhoneNoArea, "000-0000"),
        (SR.NTMaskEditor_ShortDate, "00/00/0000"),
        (SR.NTMaskEditor_ShortDateTime, "00/00/0000 90:00"),
        (SR.NTMaskEditor_Time12, "90:00 LL"),
        (SR.NTMaskEditor_Time24, "00:00"),
        (SR.NTMaskEditor_SocialSecurity, "000-00-0000"),
        (SR.NTMaskEditor_ZipCode, "00000-9999"),
    ];

    /// <summary>The mask chosen (read after OK).</summary>
    public string Mask => _mask.Text;

    /// <summary>The mask typed changed: the row of the list that has it (or Custom) is selected and the preview takes it.</summary>
    private void MaskChanged()
    {
        if (_showing)
        {
            return;
        }

        _showing = true;
        try
        {
            string mask = _mask.Text;
            int index = _masks.Items.Count - 1;
            for (int i = 0; i < _masks.Items.Count - 1; i++)
            {
                if (_masks.Items[i].Tag as string == mask)
                {
                    index = i;
                    break;
                }
            }

            SelectRow(index);
            ShowPreview(mask);
        }
        finally
        {
            _showing = false;
        }
    }

    /// <summary>Selects one row of the list, and only that one.</summary>
    internal void SelectRow(int index)
    {
        foreach (ListViewItem item in _masks.Items)
        {
            item.Selected = item.Index == index;
        }

        _masks.Items[index].Focused = true;
        _masks.Items[index].EnsureVisible();
    }

    /// <summary>A row was selected: its mask goes to the text box (Custom leaves the text as it is, for typing).</summary>
    private void ListChanged()
    {
        if (_showing || _masks.SelectedItems.Count == 0)
        {
            return;
        }

        if (_masks.SelectedItems[0].Tag is string mask)
        {
            _showing = true;
            try
            {
                _mask.Text = mask;
                ShowPreview(mask);
            }
            finally
            {
                _showing = false;
            }
        }
    }

    private void ShowPreview(string mask)
    {
        bool valid = true;
        try
        {
            _preview.Text = "";
            _preview.Mask = mask;
        }
        catch (ArgumentException)
        {
            valid = false;
        }

        _error.Visible = _errorIcon.Visible = !valid;
        _preview.Enabled = valid;
        _ok.Enabled = valid;
    }
}

/// <summary>
///  Edits the text of a <see cref="MaskedTextBox"/> in a drop-down: a masked text box with the mask, the prompt and
///  the culture of the one edited, so that the text is typed as it will be at run time. Enter accepts, Escape
///  cancels. WinForms-NT: written for this assembly.
/// </summary>
internal sealed class MaskedTextBoxTextEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.DropDown;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: true);

    private static async Task<object?> NTEditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value, bool nonBlocking)
    {
        if (NTEditorUI.Service(provider) is not { } service || value is not (null or string))
        {
            return value;
        }

        using MaskedTextUI ui = new(context?.Instance as MaskedTextBox, value as string ?? "", service);
        await NTEditorAsync.DropDown(service, ui, nonBlocking).ConfigureAwait(true);
        return ui.Canceled ? value : ui.Value;
    }

    /// <summary>The drop-down: one masked text box.</summary>
    internal sealed class MaskedTextUI : NTEditorDropDown
    {
        private readonly MaskedTextBox _text;

        public MaskedTextUI(MaskedTextBox? edited, string value, IWindowsFormsEditorService? service)
            : base(service)
        {
            _text = new MaskedTextBox { Name = "text", AccessibleName = SR.NTMaskedTextEditor_AccName };
            if (edited is not null)
            {
                _text.Culture = edited.Culture;
                _text.PromptChar = edited.PromptChar;
                _text.AsciiOnly = edited.AsciiOnly;
                _text.AllowPromptAsInput = edited.AllowPromptAsInput;
                _text.ResetOnPrompt = edited.ResetOnPrompt;
                _text.ResetOnSpace = edited.ResetOnSpace;
                _text.SkipLiterals = edited.SkipLiterals;
                _text.InsertKeyMode = edited.InsertKeyMode;
                _text.TextMaskFormat = edited.TextMaskFormat;
                _text.Mask = edited.Mask;
            }

            _text.Text = value;
            _text.Bounds = new Rectangle(6, 6, 220, _text.PreferredHeight);
            _text.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Size = new Size(232, _text.Height + 12);
            Controls.Add(_text);
            ActiveControl = _text;
        }

        /// <summary>The text typed, in the format of the masked text box edited (its TextMaskFormat).</summary>
        public string Value
        {
            get => _text.Text;
            internal set => _text.Text = value;
        }
    }
}
