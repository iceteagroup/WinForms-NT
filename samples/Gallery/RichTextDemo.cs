// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace Gallery;

/// <summary>
///  The RichTextBox demo: the managed rich text engine with its optional formatting toolbar (ShowToolbar), RTF and HTML
///  files, links and a status bar that follows the selection.
/// </summary>
internal sealed class RichTextDemo : Form
{
    private const string SampleHtml =
        "<h1>WinForms-NT RichTextBox</h1>"
        + "<p>A managed rich text editor: <b>bold</b>, <i>italic</i>, <u>underline</u>, <s>strikethrough</s>, "
        + "<span style=\"color:#d91d34\">colors</span>, <span style=\"background-color:#fff8c5\">highlights</span>, "
        + "<span style=\"font-family:'Courier New'\">fonts</span> and <span style=\"font-size:16pt\">sizes</span>, "
        + "x<sup>2</sup> and H<sub>2</sub>O.</p>"
        + "<ul><li>Bulleted lists</li><li>with several items</li></ul>"
        + "<ol><li>Numbered lists</li><li>that count by themselves</li></ol>"
        + "<p style=\"text-align:center\">Centered paragraphs, and links such as https://github.com or "
        + "<a href=\"https://wisej.com\">Wisej.NET</a>.</p>"
        + "<table><tr><td>Tables</td><td>with cells</td></tr><tr><td>and rows</td><td>too</td></tr></table>"
        + "<blockquote>Quotes, headings and code blocks come from the toolbar's block format.</blockquote>"
        + "<p>The text is read and written as RTF (WordPad, Word) and HTML.</p>";

    private readonly RichTextBox _editor;
    private readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 22, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(6, 0, 6, 0) };

    public RichTextDemo()
    {
        Text = "RichTextBox";
        ClientSize = new Size(820, 560);
        StartPosition = FormStartPosition.CenterParent;

        _editor = new RichTextBox
        {
            Dock = DockStyle.Fill,
            ShowToolbar = true,
            BorderStyle = BorderStyle.None,
            Html = SampleHtml,
            AcceptsTab = true,
            EnableAutoDragDrop = true,
        };
        _editor.ToolbarButtons.Add(new RichTextBoxToolbarButton("date", toolTipText: "Insert the date") { Text = "Date" });
        _editor.ToolbarButtonClick += (s, e) =>
        {
            if (e.Button.Name == "date")
            {
                _editor.SelectedText = DateTime.Now.ToLongDateString();
            }
        };
        _editor.LinkClicked += (s, e) => _status.Text = $"Link: {e.LinkText}";
        _editor.SelectionChanged += (s, e) => UpdateStatus();
        _editor.TextChanged += (s, e) => UpdateStatus();

        MenuStrip menu = new();
        ToolStripMenuItem file = new("&File");
        file.DropDownItems.Add("&Open...", null, (s, e) => Open());
        file.DropDownItems.Add("Save as &RTF...", null, (s, e) => Save(rtf: true));
        file.DropDownItems.Add("Save as &HTML...", null, (s, e) => Save(rtf: false));
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add("&Close", null, (s, e) => Close());
        ToolStripMenuItem view = new("&View");
        ToolStripMenuItem toolbar = new("&Toolbar") { Checked = true, CheckOnClick = true };
        toolbar.CheckedChanged += (s, e) => _editor.ShowToolbar = toolbar.Checked;
        ToolStripMenuItem margin = new("&Selection margin") { CheckOnClick = true };
        margin.CheckedChanged += (s, e) => _editor.ShowSelectionMargin = margin.Checked;
        ToolStripMenuItem wrap = new("&Word wrap") { Checked = true, CheckOnClick = true };
        wrap.CheckedChanged += (s, e) => _editor.WordWrap = wrap.Checked;
        ToolStripMenuItem zoom = new("&Zoom");
        foreach (float factor in new[] { 0.75f, 1f, 1.25f, 1.5f, 2f })
        {
            zoom.DropDownItems.Add($"{factor:P0}", null, (s, e) => _editor.ZoomFactor = factor);
        }

        view.DropDownItems.AddRange([toolbar, margin, wrap, zoom]);
        menu.Items.AddRange([file, view]);
        MainMenuStrip = menu;

        Controls.Add(_editor);
        Controls.Add(_status);
        Controls.Add(menu);
        UpdateStatus();
    }

    /// <summary>The editor (for the smoke test).</summary>
    internal RichTextBox Editor => _editor;

    private void UpdateStatus()
    {
        int start = _editor.SelectionStart;
        int line = _editor.GetLineFromCharIndex(start);
        Font? font = _editor.SelectionFont;
        _status.Text = $"Line {line + 1}, character {start - _editor.GetFirstCharIndexFromLine(line) + 1}"
            + (_editor.SelectionLength > 0 ? $" ({_editor.SelectionLength} selected)" : string.Empty)
            + (font is not null ? $" — {font.Name} {font.SizeInPoints:0.#} pt" : string.Empty)
            + $" — {_editor.TextLength} characters";
    }

    private async void Open()
    {
        using OpenFileDialog dialog = new() { Filter = "Rich text and HTML|*.rtf;*.html;*.htm|Text|*.txt|All files|*.*" };
        if (await dialog.ShowDialogAsync(this) != DialogResult.OK)
        {
            return;
        }

        string extension = Path.GetExtension(dialog.FileName).ToLowerInvariant();
        if (extension is ".html" or ".htm")
        {
            _editor.Html = File.ReadAllText(dialog.FileName);
        }
        else
        {
            _editor.LoadFile(dialog.FileName, extension == ".rtf" ? RichTextBoxStreamType.RichText : RichTextBoxStreamType.PlainText);
        }
    }

    private async void Save(bool rtf)
    {
        using SaveFileDialog dialog = new() { Filter = rtf ? "Rich text|*.rtf" : "HTML|*.html", DefaultExt = rtf ? "rtf" : "html" };
        if (await dialog.ShowDialogAsync(this) != DialogResult.OK)
        {
            return;
        }

        if (rtf)
        {
            _editor.SaveFile(dialog.FileName, RichTextBoxStreamType.RichText);
        }
        else
        {
            File.WriteAllText(dialog.FileName, "<!DOCTYPE html><html><body>" + _editor.Html + "</body></html>");
        }
    }
}
