// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Design;

namespace System.Windows.Forms.Design;

/// <summary>
///  Edits a collection of strings as lines of text in a dialog: <c>string[]</c>, <see cref="Collections.Specialized.StringCollection"/>,
///  and the items of list boxes and combo boxes (each item as its text). WinForms-NT: written for this assembly
///  (Microsoft's StringCollectionEditor and ListControlStringCollectionEditor are in System.Design).
/// </summary>
internal class StringCollectionEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: true);

    private async Task<object?> NTEditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value, bool nonBlocking)
    {
        string[] lines = value switch
        {
            null => [],
            string[] array => array,
            IEnumerable items => [.. items.Cast<object?>().Select(i => i?.ToString() ?? "")],
            _ => [],
        };

        using StringsForm form = new(lines, context?.PropertyDescriptor?.DisplayName);
        DialogResult result = await NTEditorAsync.ShowDialog(provider.GetService(typeof(IWindowsFormsEditorService)) as IWindowsFormsEditorService, form, nonBlocking).ConfigureAwait(true);
        if (result != DialogResult.OK)
        {
            return value;
        }

        string[] edited = form.Strings;
        switch (value)
        {
            case IList { IsReadOnly: false, IsFixedSize: false } list:
                // The collection itself changes (a list box's Items cannot be replaced).
                context?.OnComponentChanging();
                list.Clear();
                foreach (string line in edited)
                {
                    list.Add(line);
                }

                context?.OnComponentChanged();
                return value;
            default:
                return edited;
        }
    }

    /// <summary>The dialog: one string per line.</summary>
    internal sealed class StringsForm : Form
    {
        private readonly TextBox _text;

        public StringsForm(string[] lines, string? title)
        {
            // Classic's measures: 475 by 281, 12 around, the instruction over the text, OK and Cancel at the bottom right;
            // the dialog can be made larger and the text follows.
            const int M = NTEditorUI.Margin;
            NTEditorUI.Dialog(
                this,
                title is null ? SR.NTStringCollectionEditor_Title : $"{title} - {SR.NTStringCollectionEditor_Title}",
                new Size(475, 281),
                sizable: true);
            Size client = ClientSize;
            int textTop = M + NTEditorUI.LabelHeight;
            Label prompt = NTEditorUI.Label(SR.NTStringCollectionEditor_Instruction, M, M, client.Width - 2 * M);
            prompt.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _text = new TextBox
            {
                Multiline = true,
                AcceptsReturn = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                HideSelection = false,
                Bounds = new Rectangle(M, textTop, client.Width - 2 * M, client.Height - M - NTEditorUI.ButtonHeight - NTEditorUI.Gap - textTop),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                Lines = lines,
                Name = "strings",
            };
            Controls.AddRange([prompt, _text]);
            (Button ok, Button cancel) = NTEditorUI.OkCancel(this);
            ok.Text = SR.NTStringCollectionEditor_OK;
            cancel.Text = SR.NTStringCollectionEditor_Cancel;
            AcceptButton = null; // Enter adds a line.
        }

        /// <summary>The lines typed, without a trailing empty line.</summary>
        public string[] Strings
        {
            get
            {
                string[] lines = _text.Lines;
                int count = lines.Length;
                while (count > 0 && lines[count - 1].Length == 0)
                {
                    count--;
                }

                return lines[..count];
            }
        }
    }
}

/// <summary>The string collection editor under the name the items of list boxes, combo boxes and auto-complete sources ask for.</summary>
internal sealed class ListControlStringCollectionEditor : StringCollectionEditor
{
}

/// <summary>The string collection editor under the name string arrays (the lines of a text box) ask for.</summary>
internal sealed class StringArrayEditor : StringCollectionEditor
{
}
