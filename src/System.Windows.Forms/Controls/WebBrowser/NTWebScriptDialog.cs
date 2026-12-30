// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>
///  <c>alert</c>, <c>confirm</c>, <c>prompt</c> and the question before a page is left, of an engine that leaves them to
///  the control (<see cref="IPlatformOffscreenWebView.ScriptDialogRequested"/>).
/// </summary>
internal static class NTWebScriptDialog
{
    // As Internet Explorer's, which the WebBrowser of Windows Forms shows.
    private const string Caption = "Message from webpage";

    /// <summary>Shows the dialog and returns whether it was accepted, with the text of a prompt.</summary>
    internal static bool Show(Control owner, WebViewScriptDialogEventArgs e, out string text)
    {
        text = string.Empty;
        switch (e.Kind)
        {
            case WebViewScriptDialogKind.Alert:
                MessageBox.Show(owner, e.Message, Caption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return true;
            case WebViewScriptDialogKind.Prompt:
                return ShowPrompt(owner, e, out text);
            case WebViewScriptDialogKind.BeforeUnload:
                string question = string.IsNullOrEmpty(e.Message) ? "Leave this page? Changes you made may not be saved." : e.Message;
                return MessageBox.Show(owner, question, Caption, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;
            default:
                return MessageBox.Show(owner, e.Message, Caption, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;
        }
    }

    private static bool ShowPrompt(Control owner, WebViewScriptDialogEventArgs e, out string text)
    {
        using Form form = new()
        {
            Text = Caption,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(9),
        };
        Label message = new() { Text = e.Message, UseMnemonic = false, AutoSize = true, MaximumSize = new Size(380, 0), Margin = new Padding(3, 3, 3, 6) };
        TextBox input = new() { Name = "PromptText", Text = e.DefaultText, Width = 380 };
        Button ok = new() { Name = "PromptOK", Text = SR.NTDialog_OK, DialogResult = DialogResult.OK };
        Button cancel = new() { Name = "PromptCancel", Text = SR.NTDialog_Cancel, DialogResult = DialogResult.Cancel };
        FlowLayoutPanel buttons = new() { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, Margin = new Padding(0, 6, 0, 0) };
        buttons.Controls.AddRange([cancel, ok]);
        TableLayoutPanel layout = new() { AutoSize = true, ColumnCount = 1 };
        layout.Controls.Add(message);
        layout.Controls.Add(input);
        layout.Controls.Add(buttons);
        form.Controls.Add(layout);
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        bool accepted = form.ShowDialog(owner) == DialogResult.OK;
        text = accepted ? input.Text : string.Empty;
        return accepted;
    }
}
