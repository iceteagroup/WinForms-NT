// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Design;
using System.Windows.Forms;
using System.Windows.Forms.Design;

namespace System.ComponentModel.Design;

/// <summary>
///  Edits a string of several lines (a button's or a label's <see cref="Control.Text"/>, a tool tip) in a resizable
///  drop-down: a text box where Enter starts a new line, Ctrl+Enter accepts and Escape cancels (a line below the text
///  says so); closing the
///  drop-down any other way accepts too. WinForms-NT: written for this assembly.
/// </summary>
public sealed class MultilineStringEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.DropDown;

    public override bool IsDropDownResizable => true;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(provider, value, nonBlocking: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(provider, value, nonBlocking: true);

    private static async Task<object?> NTEditValue(IServiceProvider provider, object? value, bool nonBlocking)
    {
        if (NTEditorUI.Service(provider) is not { } service || value is not (null or string))
        {
            return value;
        }

        string original = value as string ?? "";
        using MultilineUI ui = new(original, service);
        await NTEditorAsync.DropDown(service, ui, nonBlocking).ConfigureAwait(true);
        return ui.Canceled || ui.Value == MultilineUI.Normalize(original) ? value : ui.Value;
    }

    /// <summary>The drop-down: the text box and, below it, the keys that close it.</summary>
    internal sealed class MultilineUI : NTEditorDropDown
    {
        private readonly TextBox _text;

        public MultilineUI(string value, IWindowsFormsEditorService? service)
            : base(service)
        {
            Label hint = new()
            {
                Text = SR.NTMultilineStringEditor_Hint,
                Dock = DockStyle.Bottom,
                Height = Font.Height + 8,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(4, 0, 4, 0),
                ForeColor = SystemColors.GrayText,
                BackColor = SystemColors.Control,
            };
            // As wide as the instruction line, in the language shown, and no narrower: a longer translation is not
            // cut, and the resize grip cannot shrink the drop-down past the line.
            int hintWidth = TextRenderer.MeasureText(hint.Text, Font).Width + hint.Padding.Horizontal + 16;
            MinimumSize = new Size(hintWidth, 90);
            Size = new Size(Math.Max(hintWidth, 280), 150);
            _text = new TextBox
            {
                Name = "text",
                Multiline = true,
                AcceptsReturn = true,
                WordWrap = false,
                ScrollBars = ScrollBars.Both,
                BorderStyle = BorderStyle.None,
                Dock = DockStyle.Fill,
                Text = Normalize(value),
                AccessibleName = SR.NTMultilineStringEditor_AccName,
            };
            // The text does not touch the edge of the drop-down.
            Panel frame = new() { Dock = DockStyle.Fill, Padding = new Padding(4, 3, 0, 0), BackColor = SystemColors.Window };
            frame.Controls.Add(_text);
            Controls.Add(frame);
            Controls.Add(hint);
            ActiveControl = _text;
            _text.Select(_text.TextLength, 0);
        }

        /// <summary>The text typed.</summary>
        public string Value
        {
            get => _text.Text;
            internal set => _text.Text = value;
        }

        /// <summary>A text box shows a lone line feed as one line: such line breaks become the platform's.</summary>
        internal static string Normalize(string value)
            => value.Contains('\n') && !value.Contains('\r') ? value.Replace("\n", Environment.NewLine) : value;

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Control | Keys.Enter:
                    Accept();
                    return true;
                case Keys.Escape:
                    Cancel();
                    return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
