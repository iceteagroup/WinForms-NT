// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

/// <summary>The optional formatting toolbar and ExecuteCommand (from the Wisej.NET RichTextBox).</summary>
public class RichTextBoxToolbarTests : HeadlessTest
{
    private static (Form Form, RichTextBox Box) Create(bool toolbar = true)
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ClientSize = new Size(700, 260) };
        RichTextBox box = new() { Location = new Point(10, 10), Size = new Size(680, 240), ShowToolbar = toolbar };
        form.Controls.Add(box);
        form.Show();
        box.Focus();
        DoEvents();
        return (form, box);
    }

    [Fact]
    public void Toolbar_IsOffByDefault()
    {
        using RichTextBox box = new();
        Assert.False(box.ShowToolbar);
        Assert.Equal(RichTextBoxToolbarItems.All, box.ToolbarItems);
        Assert.Empty(box.Controls);
        Assert.Contains("Arial", box.Fonts);
        Assert.Contains(12f, box.FontSizes);
        box.Fonts = ["Arial", "Bad;Font", "Verdana"];
        Assert.Equal(["Arial", "Verdana"], box.Fonts);
        box.Fonts = null;
        Assert.Contains("Georgia", box.Fonts);
    }

    [Fact]
    public void Toolbar_CaptionsComeFromTheResources()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            NTRichTextToolbar toolbar = (NTRichTextToolbar)box.Controls[0];
            Assert.Equal(SR.RichTextBoxToolbar_Bold, toolbar.ItemOf("Bold")!.ToolTipText);
            Assert.Equal("Bold (Ctrl+B)", toolbar.ItemOf("Bold")!.ToolTipText);
            Assert.Equal(SR.RichTextBoxToolbar_InsertTable, toolbar.ItemOf("InsertTable")!.AccessibleName);
            Assert.Equal(SR.RichTextBoxToolbar_ClearFormatting, toolbar.ItemOf("RemoveFormat")!.ToolTipText);

            // The block items keep invariant names; their captions are localized.
            ToolStripDropDownButton block = (ToolStripDropDownButton)toolbar.ItemOf("BlockFormat")!;
            Assert.Equal(SR.RichTextBoxToolbar_Heading1, block.DropDownItems["Heading 1"]!.Text);
            Assert.Equal(SR.RichTextBoxToolbar_Paragraph, block.Text);
        }
    }

    [Fact]
    public void Toolbar_ShowsAndReflectsTheSelection()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            NTRichTextToolbar toolbar = Assert.IsType<NTRichTextToolbar>(Assert.Single(box.Controls.Cast<Control>()));
            Assert.True(toolbar.Height > 20);

            // The text starts below the toolbar.
            Assert.True(box.GetPositionFromCharIndex(0).Y >= toolbar.Bottom);

            box.Rtf = RichTextBoxRenderingTests.SampleRtf;
            box.Select(box.Text.IndexOf("bold", StringComparison.Ordinal), 4);
            DoEvents();
            Assert.True(((ToolStripButton)toolbar.ItemOf("Bold")!).Checked);
            Assert.False(((ToolStripButton)toolbar.ItemOf("Italic")!).Checked);
            Assert.Equal("Segoe UI", toolbar.ItemOf("FontName")!.Text);
            Assert.Equal("9", toolbar.ItemOf("FontSize")!.Text);
            Assert.True(((ToolStripButton)toolbar.ItemOf("AlignLeft")!).Checked);

            box.Select(0, 4);
            DoEvents();
            Assert.True(((ToolStripButton)toolbar.ItemOf("AlignCenter")!).Checked);

            // A click on a button runs its command.
            box.Select(box.Text.IndexOf("Plain", StringComparison.Ordinal), 5);
            ((ToolStripButton)toolbar.ItemOf("Italic")!).PerformClick();
            Assert.True(box.SelectionFont!.Italic);
            Assert.True(((ToolStripButton)toolbar.ItemOf("Italic")!).Checked);
            Assert.True(toolbar.ItemOf("Undo")!.Enabled);

            Snapshot(form, "RichTextBox_Toolbar");

            box.ReadOnly = true;
            box.Select(0, 1);
            DoEvents();
            Assert.False(toolbar.ItemOf("Bold")!.Enabled);

            box.ShowToolbar = false;
            Assert.Empty(box.Controls);
        }
    }

    [Fact]
    public void ToolbarItems_And_CustomButtons()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.ToolbarItems = RichTextBoxToolbarItems.Bold | RichTextBoxToolbarItems.Italic;
            NTRichTextToolbar toolbar = box.NTToolbar!;
            Assert.Equal(2, toolbar.Items.Count);

            RichTextBoxToolbarButton signature = new("signature", toolTipText: "Insert signature") { Text = "Sign" };
            box.ToolbarButtons.Add(signature);
            Assert.Equal(4, toolbar.Items.Count);
            string? clicked = null;
            box.ToolbarButtonClick += (s, e) => clicked = e.Button.Name;
            ((ToolStripButton)toolbar.ItemOf("Custom.signature")!).PerformClick();
            Assert.Equal("signature", clicked);
            Assert.Same(signature, box.ToolbarButtons["signature"]);
            Assert.Throws<ArgumentException>(() => box.ToolbarButtons.Add(signature));

            box.ToolbarItems = RichTextBoxToolbarItems.None;
            Assert.Single(toolbar.Items);
            box.ToolbarButtons.Clear();
            Assert.Empty(box.Controls);
        }
    }

    [Fact]
    public void ExecuteCommand_FormatsTheSelection()
    {
        (Form form, RichTextBox box) = Create(toolbar: false);
        using (form)
        {
            box.Text = "first\nsecond\nthird";
            box.Select(0, 5);
            box.ExecuteCommand(RichTextBoxCommand.Bold);
            box.ExecuteCommand(RichTextBoxCommand.Underline);
            box.ExecuteCommand(RichTextBoxCommand.ForeColor, "#ff0000");
            box.ExecuteCommand(RichTextBoxCommand.BackColor, "yellow");
            box.ExecuteCommand(RichTextBoxCommand.FontName, "Courier New");
            box.ExecuteCommand(RichTextBoxCommand.FontSize, "14");
            Assert.True(box.SelectionFont!.Bold);
            Assert.True(box.SelectionFont.Underline);
            Assert.Equal("Courier New", box.SelectionFont.Name == "Courier New" ? "Courier New" : box.NTRich.Document.Paragraphs[0].Runs[0].Format.FontFamily);
            Assert.Equal(14f, box.SelectionFont.SizeInPoints);
            Assert.Equal(Color.Red, box.SelectionColor);
            Assert.Equal(Color.Yellow, box.SelectionBackColor);

            box.ExecuteCommand(RichTextBoxCommand.FontName, "Bad;Name");
            box.ExecuteCommand(RichTextBoxCommand.FontSize, "huge");
            Assert.Equal(14f, box.SelectionFont!.SizeInPoints);

            box.ExecuteCommand(RichTextBoxCommand.RemoveFormat);
            Assert.False(box.SelectionFont!.Bold);
            Assert.Equal(box.ForeColor.ToArgb(), box.SelectionColor.ToArgb());

            box.ExecuteCommand(RichTextBoxCommand.AlignCenter);
            Assert.Equal(HorizontalAlignment.Center, box.SelectionAlignment);
            box.ExecuteCommand(RichTextBoxCommand.Justify);
            Assert.Contains("text-align:justify", box.Html, StringComparison.Ordinal);

            box.Select(6, 8);
            box.ExecuteCommand(RichTextBoxCommand.BulletedList);
            Assert.True(box.SelectionBullet);
            Assert.Contains("<ul>", box.Html, StringComparison.Ordinal);
            box.ExecuteCommand(RichTextBoxCommand.NumberedList);
            Assert.Contains("<ol>", box.Html, StringComparison.Ordinal);
            box.ExecuteCommand(RichTextBoxCommand.Indent);
            Assert.Contains("<ol><li", box.Html, StringComparison.Ordinal);
            box.ExecuteCommand(RichTextBoxCommand.Outdent);
            box.ExecuteCommand(RichTextBoxCommand.NumberedList);
            Assert.DoesNotContain("<ol>", box.Html, StringComparison.Ordinal);

            box.Select(0, 5);
            box.ExecuteCommand(RichTextBoxCommand.FormatBlock, "h1");
            Assert.StartsWith("<h1", box.Html, StringComparison.Ordinal);
            Assert.Equal(24f, box.SelectionFont!.SizeInPoints);
            box.ExecuteCommand(RichTextBoxCommand.FormatBlock, "p");
            Assert.Equal(box.Font.SizeInPoints, box.SelectionFont!.SizeInPoints);

            box.ExecuteCommand(RichTextBoxCommand.CreateLink, "javascript:alert(1)");
            Assert.DoesNotContain("href", box.Html, StringComparison.Ordinal);
            box.ExecuteCommand(RichTextBoxCommand.CreateLink, "https://example.com/");
            Assert.Contains("href=\"https://example.com/\"", box.Html, StringComparison.Ordinal);
            box.ExecuteCommand(RichTextBoxCommand.Unlink);
            Assert.DoesNotContain("href", box.Html, StringComparison.Ordinal);

            box.Select(box.TextLength, 0);
            box.ExecuteCommand(RichTextBoxCommand.InsertText, " end");
            Assert.EndsWith("third end", box.Text, StringComparison.Ordinal);
            box.ExecuteCommand(RichTextBoxCommand.InsertHtml, " <b>bold</b><script>x</script>");
            Assert.EndsWith("third end bold", box.Text, StringComparison.Ordinal);

            box.Select(0, 0);
            box.ExecuteCommand(RichTextBoxCommand.InsertTable, "2x3");
            Assert.StartsWith("\uFFF9\n\a\a\a\uFFFB\n\uFFF9\n\a\a\a\uFFFB\nfirst", box.Text, StringComparison.Ordinal);
            Assert.Equal(2, box.SelectionStart);
            Assert.Contains("<table", box.Html, StringComparison.Ordinal);
            box.ExecuteCommand(RichTextBoxCommand.Undo);
            Assert.StartsWith("first", box.Text, StringComparison.Ordinal);
            box.ExecuteCommand(RichTextBoxCommand.Redo);
            Assert.StartsWith("\uFFF9\n\a\a\a\uFFFB\n", box.Text, StringComparison.Ordinal);

            box.ExecuteCommand(RichTextBoxCommand.SelectAll);
            Assert.Equal(box.TextLength, box.SelectionLength);

            box.ReadOnly = true;
            box.Select(0, 0);
            box.ExecuteCommand(RichTextBoxCommand.InsertText, "x");
            Assert.StartsWith("\uFFF9\n\a\a\a\uFFFB\n", box.Text, StringComparison.Ordinal);
            Assert.Throws<System.ComponentModel.InvalidEnumArgumentException>(() => box.ExecuteCommand((RichTextBoxCommand)999));
        }
    }

    [Fact]
    public void Palette_And_TablePicker_RunCommands()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.Text = "color me";
            box.Select(0, 5);
            NTRichTextToolbar toolbar = box.NTToolbar!;
            ToolStripDropDownButton fore = (ToolStripDropDownButton)toolbar.ItemOf("ForeColor")!;
            NTRichColorPalette palette = (NTRichColorPalette)((ToolStripControlHost)fore.DropDown.Items[0]).Control;
            palette.Pick(7);
            Assert.Equal(ColorTranslator.FromHtml("#d91d34").ToArgb(), box.SelectionColor.ToArgb());
            Assert.NotNull(toolbar.LastColor(fore));
            palette.Pick(-1);
            Assert.Equal(box.ForeColor.ToArgb(), box.SelectionColor.ToArgb());

            box.Select(box.TextLength, 0);
            ToolStripDropDownButton table = (ToolStripDropDownButton)toolbar.ItemOf("InsertTable")!;
            NTRichTablePicker picker = (NTRichTablePicker)((ToolStripControlHost)table.DropDown.Items[0]).Control;
            picker.Pick(2, 2);
            Assert.EndsWith("color me\n\uFFF9\n\a\a\uFFFB\n\uFFF9\n\a\a\uFFFB\n", box.Text, StringComparison.Ordinal);
        }
    }
}
