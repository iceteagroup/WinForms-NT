// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Design;
using System.Globalization;

namespace System.Windows.Forms.Design;

/// <summary>
///  Edits a <see cref="LinkArea"/> (<see cref="LinkLabel.LinkArea"/>) in a dialog: the label's text, where the part
///  selected with the mouse or with Shift and the arrow keys becomes the link, and the start and the length as
///  numbers that follow the selection and set it. A click or a move of the caret selects nothing and leaves the link
///  as it is. The numbers count text elements (a letter with its combining marks, an emoji), as the link label does.
///  Cancel keeps the value. WinForms-NT: written for this assembly.
/// </summary>
internal sealed class LinkAreaEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: true);

    private static async Task<object?> NTEditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value, bool nonBlocking)
    {
        if (value is not LinkArea area)
        {
            return value;
        }

        // The text the area is a part of: the Text of the label edited.
        string? text = null;
        if (context?.Instance is { } instance and not object[])
        {
            text = TypeDescriptor.GetProperties(instance)[nameof(Control.Text)]?.GetValue(instance) as string;
        }

        using LinkAreaDialog dialog = new(text, area);
        DialogResult result = await NTEditorAsync.ShowDialog(NTEditorUI.Service(provider), dialog, nonBlocking).ConfigureAwait(true);
        return result == DialogResult.OK ? dialog.Value : value;
    }
}

/// <summary>The Link Area dialog of <see cref="LinkAreaEditor"/>.</summary>
internal sealed class LinkAreaDialog : Form
{
    private readonly TextBox _text;
    private readonly NumericUpDown _start;
    private readonly NumericUpDown _length;

    /// <summary>The character index each text element of the text starts at; empty when the text is not known.</summary>
    private readonly int[] _elements;
    private readonly int _textLength;
    private bool _showing;

    /// <param name="text">The label's text, or <see langword="null"/> when it is not known: then only the numbers are edited.</param>
    /// <param name="area">The area to start with.</param>
    public LinkAreaDialog(string? text, LinkArea area)
    {
        const int M = NTEditorUI.Margin;
        NTEditorUI.Dialog(this, SR.NTLinkAreaEditor_Title, new Size(420, 250), sizable: true);
        int width = ClientSize.Width - 2 * M;
        bool hasText = !string.IsNullOrEmpty(text);
        _elements = hasText ? StringInfo.ParseCombiningCharacters(text!) : [];
        _textLength = text?.Length ?? 0;
        Label prompt = NTEditorUI.Label(hasText ? SR.NTLinkAreaEditor_Instruction : SR.NTLinkAreaEditor_NoText, M, M, width);
        prompt.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _text = new TextBox
        {
            Name = "text",
            Multiline = true,
            ReadOnly = true,
            HideSelection = false,
            WordWrap = true,
            ScrollBars = ScrollBars.Vertical,
            Bounds = new Rectangle(M, M + NTEditorUI.LabelHeight + 2, width, 116),
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
            Text = text ?? "",
            Enabled = hasText,
            BackColor = SystemColors.Window,
            AccessibleName = NTEditorUI.Plain(SR.NTLinkAreaEditor_Instruction),
        };

        int row = _text.Bottom + NTEditorUI.Gap;
        int max = hasText ? _elements.Length : short.MaxValue;
        int startWidth = NTEditorUI.LabelWidthFor(56, SR.NTLinkAreaEditor_Start);
        int lengthWidth = NTEditorUI.LabelWidthFor(56, SR.NTLinkAreaEditor_Length);
        Label startLabel = NTEditorUI.FieldLabel(SR.NTLinkAreaEditor_Start, M, row, startWidth);
        _start = new NumericUpDown { Name = "start", Bounds = new Rectangle(startLabel.Right, row, 70, NTEditorUI.FieldHeight), Minimum = 0, Maximum = max };
        Label lengthLabel = NTEditorUI.FieldLabel(SR.NTLinkAreaEditor_Length, _start.Right + 2 * NTEditorUI.Gap, row, lengthWidth);
        _length = new NumericUpDown { Name = "length", Bounds = new Rectangle(lengthLabel.Right, row, 70, NTEditorUI.FieldHeight), Minimum = 0, Maximum = max };
        foreach (Control control in new Control[] { startLabel, _start, lengthLabel, _length })
        {
            control.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        }

        // Each label is followed by its field in the tab order: its access key goes there.
        Controls.AddRange([prompt, _text, startLabel, _start, lengthLabel, _length]);
        NTEditorUI.OkCancel(this);

        Value = area;
        _start.ValueChanged += (_, _) => NumbersChanged();
        _length.ValueChanged += (_, _) => NumbersChanged();
        _text.MouseUp += (_, _) => SelectionChanged();
        _text.KeyUp += (_, _) => SelectionChanged();
    }

    /// <summary>The area chosen: the start and the length in text elements, inside the text when it is known.</summary>
    public LinkArea Value
    {
        get => new((int)_start.Value, (int)_length.Value);
        internal set
        {
            _showing = true;
            try
            {
                int start = (int)Math.Clamp(value.Start, _start.Minimum, _start.Maximum);
                int length = (int)Math.Clamp(value.Length, 0, _text.Enabled ? _elements.Length - start : (int)_length.Maximum);
                _start.Value = start;
                _length.Value = length;
                if (_text.Enabled)
                {
                    int from = CharIndex(start);
                    _text.Select(from, CharIndex(start + length) - from);
                }
            }
            finally
            {
                _showing = false;
            }
        }
    }

    /// <summary>Selects characters of the text, as the mouse or the keyboard does.</summary>
    internal void SelectText(int start, int length)
    {
        _text.Select(start, length);
        SelectionChanged();
    }

    /// <summary>The character index the text element <paramref name="element"/> starts at; the end of the text beyond the last.</summary>
    private int CharIndex(int element) => element < _elements.Length ? _elements[element] : _textLength;

    /// <summary>The text element the character at <paramref name="index"/> is in; with <paramref name="end"/>, the element an end at that index reaches.</summary>
    private int Element(int index, bool end)
    {
        int element = 0;
        while (element < _elements.Length && (end ? _elements[element] < index : CharIndex(element + 1) <= index))
        {
            element++;
        }

        return element;
    }

    private void SelectionChanged()
    {
        // A click or a move of the caret selects nothing: the link stays; only a selection sets it.
        if (_showing || !_text.Enabled || _text.SelectionLength == 0)
        {
            return;
        }

        int start = Element(_text.SelectionStart, end: false);
        int end = Element(_text.SelectionStart + _text.SelectionLength, end: true);
        Value = new LinkArea(start, Math.Max(0, end - start));
    }

    private void NumbersChanged()
    {
        if (!_showing)
        {
            Value = new LinkArea((int)_start.Value, (int)_length.Value);
        }
    }
}
