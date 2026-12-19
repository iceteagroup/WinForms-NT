// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>Hidden text, stylesheets, preserved destinations and exact/at-least line spacing (RTF and HTML).</summary>
public class RichTextBoxRtfFidelityTests : HeadlessTest
{
    private static readonly NTCharFormat s_default = new() { FontFamily = "Microsoft Sans Serif", Size = 8.25f };

    private static (Form Form, RichTextBox Box) Create(int width = 300, int height = 200)
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ClientSize = new Size(width + 20, height + 20) };
        RichTextBox box = new() { Location = new Point(10, 10), Size = new Size(width, height) };
        form.Controls.Add(box);
        form.Show();
        box.Focus();
        DoEvents();
        return (form, box);
    }

    [Fact]
    public void HiddenText_IsInTheTextButNotDisplayed()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            // As RichEdit: hidden text is part of Text.
            box.Rtf = @"{\rtf1\ansi{Sample for {\v HIDDEN }text}}";
            Assert.Equal("Sample for HIDDEN text", box.Text);
            int hidden = box.Text.IndexOf("HIDDEN", StringComparison.Ordinal);
            int after = hidden + "HIDDEN ".Length;

            // It takes no room: the text after it starts where it starts.
            Assert.Equal(box.GetPositionFromCharIndex(hidden).X, box.GetPositionFromCharIndex(after).X);

            // The caret moves over it as over one position.
            box.Select(hidden, 0);
            WindowOf(form).KeyPress(Keys.Right);
            Assert.Equal(after + 1, box.SelectionStart);
            WindowOf(form).KeyPress(Keys.Left);
            WindowOf(form).KeyPress(Keys.Left);
            Assert.Equal(hidden - 1, box.SelectionStart);

            // Typing next to it is visible text.
            box.Select(after, 0);
            WindowOf(form).Type("X");
            Assert.Equal("Sample for HIDDEN Xtext", box.Text);
            Assert.True(box.GetPositionFromCharIndex(after + 1).X > box.GetPositionFromCharIndex(after).X);

            // Written back with \v.
            string rtf = box.Rtf;
            Assert.Contains(@"\v HIDDEN \v0", rtf, StringComparison.Ordinal);
            box.Rtf = rtf;
            Assert.Equal("Sample for HIDDEN Xtext", box.Text);
            Assert.True(box.NTRich.Document.Paragraphs[0].FormatAt(hidden).Hidden);
            Assert.False(box.NTRich.Document.Paragraphs[0].FormatAt(after).Hidden);
        }
    }

    [Fact]
    public void HiddenText_InHtml()
    {
        NTRichDocument document = RichTextConverter.RtfToDocument(@"{\rtf1\ansi visible {\v secret} end\par}", s_default);
        string html = RichTextConverter.DocumentToHtml(document);
        Assert.Contains("display:none", html, StringComparison.Ordinal);
        NTRichDocument back = RichTextConverter.HtmlToDocument(RichTextConverter.Sanitize(html), s_default);
        Assert.Equal("visible secret end", back.Paragraphs[0].Text);
        Assert.True(back.Paragraphs[0].FormatAt(8).Hidden);
        Assert.False(back.Paragraphs[0].FormatAt(0).Hidden);

        // Other display values are not kept by the sanitizer.
        Assert.DoesNotContain("display", RichTextConverter.Sanitize("<p style=\"display:block\">x</p>"), StringComparison.Ordinal);
    }

    [Fact]
    public void StyleSheet_AndStyleReferences_RoundTrip()
    {
        const string Rtf = "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0 Arial;}}"
            + "{\\stylesheet{\\s0 Normal;}{\\s1\\b\\fs32 heading 1;}{\\*\\cs10 Default Paragraph Font;}{\\*\\cs15\\i Emphasis;}}"
            + "\\pard\\s1\\b\\fs32 Title\\par"
            + "\\pard\\plain Body {\\cs15\\i stressed} end\\par}";
        NTRichDocument document = RichTextConverter.RtfToDocument(Rtf, s_default);
        Assert.Equal("Title\nBody stressed end", document.Text);
        Assert.Equal(1, document.Paragraphs[0].Format.Style);
        Assert.Equal(0, document.Paragraphs[1].Format.Style);
        Assert.Equal(15, document.Paragraphs[1].FormatAt(5).CharStyle);
        Assert.Equal(0, document.Paragraphs[1].FormatAt(0).CharStyle);
        Assert.Equal(0, document.Paragraphs[1].FormatAt(14).CharStyle);

        string written = RichTextConverter.DocumentToRtf(document);
        Assert.Contains("{\\stylesheet{\\s0 Normal;}{\\s1\\b\\fs32 heading 1;}", written, StringComparison.Ordinal);
        Assert.Contains("\\pard\\s1", written, StringComparison.Ordinal);
        Assert.Contains("\\cs15", written, StringComparison.Ordinal);

        NTRichDocument again = RichTextConverter.RtfToDocument(written, s_default);
        Assert.Equal(document.Text, again.Text);
        Assert.Equal(1, again.Paragraphs[0].Format.Style);
        Assert.Equal(15, again.Paragraphs[1].FormatAt(5).CharStyle);
        Assert.True(again.Paragraphs[1].FormatAt(5).Italic);
        Assert.Equal(0, again.Paragraphs[1].FormatAt(14).CharStyle);
        Assert.False(again.Paragraphs[1].FormatAt(14).Italic);
        Assert.Equal(document.StyleSheetRtf, again.StyleSheetRtf);
    }

    [Fact]
    public void HeadersFootersAndUnknownDestinations_ArePreserved()
    {
        const string Rtf = "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0 Arial;}}{\\info{\\title The title}{\\author Someone}}"
            + "{\\*\\customtable{\\entry 1}}\\paperw12240"
            + "{\\header \\pard\\qc Page header\\par}{\\footerf \\pard First footer\\par}"
            + "\\pard Body{\\*\\unknownInline dropped} text\\par}";
        NTRichDocument document = RichTextConverter.RtfToDocument(Rtf, s_default);
        Assert.Equal("Body text", document.Text);
        Assert.Equal(["info", "customtable", "header", "footerf"], document.PreservedRtf.Select(p => p.Keyword));

        string written = RichTextConverter.DocumentToRtf(document);
        Assert.Contains("{\\info{\\title The title}{\\author Someone}}", written, StringComparison.Ordinal);
        Assert.Contains("{\\*\\customtable{\\entry 1}}", written, StringComparison.Ordinal);
        Assert.Contains("{\\header \\pard\\qc Page header\\par}", written, StringComparison.Ordinal);
        Assert.Contains("{\\footerf \\pard First footer\\par}", written, StringComparison.Ordinal);
        Assert.DoesNotContain("unknownInline", written, StringComparison.Ordinal);

        // The header comes before the text, and reading the result keeps the same text and destinations.
        Assert.True(written.IndexOf("Page header", StringComparison.Ordinal) < written.IndexOf("Body", StringComparison.Ordinal));
        NTRichDocument again = RichTextConverter.RtfToDocument(written, s_default);
        Assert.Equal("Body text", again.Text);
        Assert.Equal(document.PreservedRtf, again.PreservedRtf);

        // A selection does not carry the headers.
        Assert.DoesNotContain("Page header", RichTextConverter.DocumentToRtf(document.Extract(0, 4), selection: true), StringComparison.Ordinal);

        // Through the control.
        using RichTextBox box = new() { Rtf = Rtf };
        Assert.Contains("Page header", box.Rtf, StringComparison.Ordinal);
        box.Text = "plain";
        Assert.DoesNotContain("Page header", box.Rtf, StringComparison.Ordinal);
    }

    [Fact]
    public void ExactAndAtLeastLineSpacing_LayoutAndRtf()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.Rtf = "{\\rtf1\\ansi\\pard a\\par\\pard b\\par"
                + "\\pard\\sl-600\\slmult0 exact\\par"      // exactly 40 px
                + "\\pard\\sl600\\slmult0 least\\par"       // at least 40 px
                + "\\pard\\sl60\\slmult0 small\\par"        // at least 4 px: the natural height
                + "\\pard\\sl-90\\slmult0 tight\\par"       // exactly 6 px
                + "\\pard end\\par}";
            NTRichDocument document = box.NTRich.Document;
            Assert.Equal(40, document.Paragraphs[2].Format.LineHeight);
            Assert.True(document.Paragraphs[2].Format.LineHeightExact);
            Assert.Equal(40, document.Paragraphs[3].Format.LineHeight);
            Assert.False(document.Paragraphs[3].Format.LineHeightExact);

            int Top(int paragraph) => box.GetPositionFromCharIndex(document.ParagraphStart(paragraph)).Y;
            int single = Top(1) - Top(0);
            Assert.Equal(40, Top(3) - Top(2));
            Assert.Equal(40, Top(4) - Top(3));
            Assert.Equal(single, Top(5) - Top(4));
            Assert.Equal(6, Top(6) - Top(5));

            string rtf = box.Rtf;
            Assert.Contains("\\sl-600\\slmult0", rtf, StringComparison.Ordinal);
            Assert.Contains("\\sl600\\slmult0", rtf, StringComparison.Ordinal);

            // HTML: an exact height is a length.
            string html = box.Html;
            Assert.Contains("line-height:40px", html, StringComparison.Ordinal);
            NTRichDocument fromHtml = RichTextConverter.HtmlToDocument(html, s_default);
            Assert.Equal(40, fromHtml.Paragraphs[2].Format.LineHeight);
            Assert.True(fromHtml.Paragraphs[2].Format.LineHeightExact);
            Assert.Equal(1.5f, RichTextConverter.HtmlToDocument("<p style=\"line-height:150%\">x</p>", s_default).Paragraphs[0].Format.LineSpacing);
            Assert.Equal(2f, RichTextConverter.HtmlToDocument("<p style=\"line-height:2\">x</p>", s_default).Paragraphs[0].Format.LineSpacing);
        }
    }
}
