// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

/// <summary>The document model and the RTF / HTML conversions of the rich text box.</summary>
public class RichTextConverterTests
{
    private static readonly NTCharFormat s_default = new() { FontFamily = "Microsoft Sans Serif", Size = 8.25f };

    // A document as RichEdit (WordPad) writes it: font and color tables, \pard paragraphs, \pn bullets.
    private const string WordPadRtf =
        "{\\rtf1\\ansi\\ansicpg1252\\deff0\\nouicompat\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 Calibri;}{\\f1\\fnil\\fcharset2 Symbol;}{\\f2\\fswiss\\fcharset0 Arial;}}\r\n"
        + "{\\colortbl ;\\red255\\green0\\blue0;\\red0\\green176\\blue80;}\r\n"
        + "{\\*\\generator Riched20 10.0.19041}\\viewkind4\\uc1 \r\n"
        + "\\pard\\sa200\\sl276\\slmult1\\qc\\b\\f0\\fs32\\lang9 Title\\par\r\n"
        + "\\pard\\sa200\\sl276\\slmult1\\b0\\fs22 Plain \\cf1\\i red italic\\cf0\\i0  and \\ul underlined\\ulnone  and \\strike struck\\strike0 .\\par\r\n"
        + "\\pard{\\pntext\\f1\\'B7\\tab}{\\*\\pn\\pnlvlblt\\pnf1\\pnindent0{\\pntxtb\\'B7}}\\fi-360\\li720\\sa200\\sl276\\slmult1 first\\par\r\n"
        + "{\\pntext\\f1\\'B7\\tab}second\\par\r\n"
        + "\\pard\\li720\\ri720\\sa200\\sl276\\slmult1\\f2\\fs20 Indented \\highlight2 marked\\highlight0  x\\super 2\\nosupersub  H\\sub 2\\nosupersub O \\protect safe\\protect0\\par\r\n"
        + "}\r\n";

    [Fact]
    public void Rtf_WordPadDocument_IsRead()
    {
        NTRichDocument document = RichTextConverter.RtfToDocument(WordPadRtf, s_default);
        Assert.Equal("Title\nPlain red italic and underlined and struck.\nfirst\nsecond\nIndented marked x2 H2O safe", document.Text);

        NTRichParagraph title = document.Paragraphs[0];
        Assert.Equal(NTRichAlignment.Center, title.Format.Alignment);
        Assert.True(title.Runs[0].Format.Bold);
        Assert.Equal(16f, title.Runs[0].Format.Size);
        Assert.Equal("Calibri", title.Runs[0].Format.FontFamily);
        Assert.Equal(13, title.Format.SpaceAfter);

        NTRichParagraph plain = document.Paragraphs[1];
        NTCharFormat red = plain.FormatAt(plain.Text.IndexOf("red", StringComparison.Ordinal));
        Assert.Equal(Color.FromArgb(255, 0, 0).ToArgb(), red.ForeColor.ToArgb());
        Assert.True(red.Italic);
        Assert.False(red.Bold);
        Assert.True(plain.FormatAt(plain.Text.IndexOf("underlined", StringComparison.Ordinal)).Underline);
        Assert.True(plain.FormatAt(plain.Text.IndexOf("struck", StringComparison.Ordinal)).Strikeout);
        Assert.True(plain.FormatAt(0).ForeColor.IsEmpty);

        Assert.Equal(NTRichNumbering.Bullet, document.Paragraphs[2].Format.Numbering);
        Assert.Equal(NTRichNumbering.Bullet, document.Paragraphs[3].Format.Numbering);
        Assert.Equal(48, document.Paragraphs[2].Format.LeftIndent);
        Assert.Equal(-24, document.Paragraphs[2].Format.FirstLineIndent);

        NTRichParagraph last = document.Paragraphs[4];
        Assert.Equal(NTRichNumbering.None, last.Format.Numbering);
        Assert.Equal(48, last.Format.RightIndent);
        Assert.Equal("Arial", last.FormatAt(0).FontFamily);
        Assert.Equal(Color.FromArgb(0, 176, 80).ToArgb(), last.FormatAt(last.Text.IndexOf("marked", StringComparison.Ordinal)).BackColor.ToArgb());
        Assert.Equal(NTRichScript.Superscript, last.FormatAt(last.Text.IndexOf("x2", StringComparison.Ordinal) + 1).Script);
        Assert.Equal(NTRichScript.Subscript, last.FormatAt(last.Text.IndexOf("H2O", StringComparison.Ordinal) + 1).Script);
        Assert.True(last.FormatAt(last.Text.IndexOf("safe", StringComparison.Ordinal)).Protected);
    }

    [Fact]
    public void Rtf_RoundTrip_KeepsTextAndFormatting()
    {
        NTRichDocument document = RichTextConverter.RtfToDocument(WordPadRtf, s_default);
        string rtf = RichTextConverter.DocumentToRtf(document);
        Assert.StartsWith("{\\rtf1\\ansi", rtf, StringComparison.Ordinal);
        NTRichDocument again = RichTextConverter.RtfToDocument(rtf, s_default);
        Assert.Equal(document.Text, again.Text);
        Assert.Equal(document.Paragraphs.Count, again.Paragraphs.Count);
        for (int p = 0; p < document.Paragraphs.Count; p++)
        {
            Assert.Equal(document.Paragraphs[p].Format, again.Paragraphs[p].Format);
            Assert.Equal(document.Paragraphs[p].Runs.Count, again.Paragraphs[p].Runs.Count);
            for (int r = 0; r < document.Paragraphs[p].Runs.Count; r++)
            {
                Assert.Equal(document.Paragraphs[p].Runs[r].Text, again.Paragraphs[p].Runs[r].Text);
                Assert.Equal(document.Paragraphs[p].Runs[r].Format, again.Paragraphs[p].Runs[r].Format);
            }
        }

        // Writing again gives the same RTF.
        Assert.Equal(rtf, RichTextConverter.DocumentToRtf(again));
    }

    [Fact]
    public void Rtf_SpecialCharacters_LinksPicturesAndTables()
    {
        string rtf = "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0 Arial;}}\\f0\\fs20 "
            + "a\\{b\\}c\\\\ \\'e9\\u8364?\\tab x\\line y\\par "
            + "{\\field{\\*\\fldinst{HYPERLINK \"https://example.com/\"}}{\\fldrslt{\\ul\\cf1 site}}} after\\par "
            + "\\trowd\\cellx1440\\cellx2880 \\pard\\intbl A\\cell B\\cell\\row "
            + "\\trowd\\cellx1440\\cellx2880 \\pard\\intbl C\\cell D\\cell\\row "
            + "\\pard end\\par}";
        NTRichDocument document = RichTextConverter.RtfToDocument(rtf, s_default);
        Assert.Equal("a{b}c\\ é€\tx\vy\nsite after\n\uFFF9\nA\aB\a\uFFFB\n\uFFF9\nC\aD\a\uFFFB\nend", document.Text);
        NTRichParagraph link = document.Paragraphs[1];
        Assert.Equal("https://example.com/", link.FormatAt(0).Link);
        Assert.Null(link.FormatAt(5).Link);

        NTRichTableCell cell = document.Paragraphs[2].Format.Cell!;
        Assert.Equal(2, cell.Table.ColumnCount);
        Assert.Equal([96, 96], cell.Table.ColumnWidths);
        Assert.Equal(1, document.Paragraphs[5].Format.Cell!.Row);
        Assert.True(document.IsRowEnd(3));
        Assert.False(document.IsRowEnd(2));
        Assert.True(document.IsRowStart(4));

        string written = RichTextConverter.DocumentToRtf(document);
        NTRichDocument again = RichTextConverter.RtfToDocument(written, s_default);
        Assert.Equal(document.Text, again.Text);
        Assert.Equal("https://example.com/", again.Paragraphs[1].FormatAt(0).Link);
        Assert.NotNull(again.Paragraphs[4].Format.Cell);
    }

    [Fact]
    public void Rtf_Pictures_RoundTrip()
    {
        using Bitmap bitmap = new(4, 3);
        NTRichPicture picture = NTRichPicture.FromImage(bitmap);
        Assert.Equal(4, picture.Width);
        NTRichDocument document = new(s_default);
        document.Paragraphs[0].Runs.Add(new NTRichRun("x", s_default));
        document.Paragraphs[0].Runs.Add(NTRichRun.ForPicture(picture, s_default));
        document.Paragraphs[0].Changed();
        document.Changed();
        Assert.Equal("x￼", document.Text);

        NTRichDocument again = RichTextConverter.RtfToDocument(RichTextConverter.DocumentToRtf(document), s_default);
        Assert.Equal("x￼", again.Text);
        NTRichPicture read = again.Paragraphs[0].Runs[^1].Picture!;
        Assert.Equal((4, 3), (read.Width, read.Height));
        Assert.NotNull(read.Image);

        string html = RichTextConverter.DocumentToHtml(document);
        Assert.Contains("<img src=\"data:image/png;base64,", html, StringComparison.Ordinal);
        Assert.Equal("x￼", RichTextConverter.HtmlToDocument(html, s_default).Text);
    }

    [Fact]
    public void Html_IsSanitizedAndRead()
    {
        string html = "<h1>Head</h1><p style=\"text-align:center\">Some <b>bold</b> <i>it</i> <u>u</u> <s>s</s> "
            + "<span style=\"color:#ff0000;font-size:14pt;font-family:Georgia\">red</span> <a href=\"https://x.org\">link</a>"
            + "<a href=\"javascript:alert(1)\">bad</a><script>alert(2)</script></p>"
            + "<ul><li>one</li><li>two<ol><li>nested</li></ol></li></ul><ol start=\"3\" type=\"a\"><li>c</li></ol>"
            + "<p>line<br>break</p><table><tr><td>1</td><td>2</td></tr></table>";
        NTRichDocument document = RichTextConverter.HtmlToDocument(html, s_default);
        Assert.Equal("Head\nSome bold it u s red linkbad\none\ntwo\nnested\nc\nline\vbreak\n\uFFF9\n1\a2\a\uFFFB\n", document.Text);
        Assert.Equal("h1", document.Paragraphs[0].Format.Block);
        Assert.True(document.Paragraphs[0].FormatAt(0).Bold);
        Assert.Equal(24f, document.Paragraphs[0].FormatAt(0).Size);
        NTRichParagraph p = document.Paragraphs[1];
        Assert.Equal(NTRichAlignment.Center, p.Format.Alignment);
        NTCharFormat red = p.FormatAt(p.Text.IndexOf("red", StringComparison.Ordinal));
        Assert.Equal("Georgia", red.FontFamily);
        Assert.Equal(14f, red.Size);
        Assert.Equal(unchecked((int)0xFFFF0000), red.ForeColor.ToArgb());
        Assert.Equal("https://x.org", p.FormatAt(p.Text.IndexOf("link", StringComparison.Ordinal)).Link);
        Assert.Null(p.FormatAt(p.Text.IndexOf("bad", StringComparison.Ordinal)).Link);

        Assert.Equal(NTRichNumbering.Bullet, document.Paragraphs[2].Format.Numbering);
        Assert.Equal(NTRichNumbering.Decimal, document.Paragraphs[4].Format.Numbering);
        Assert.Equal(1, document.Paragraphs[4].Format.ListLevel);
        Assert.Equal(NTRichNumbering.LowerAlpha, document.Paragraphs[5].Format.Numbering);
        Assert.Equal(3, document.Paragraphs[5].Format.NumberingStart);
        Assert.NotNull(document.Paragraphs[7].Format.Cell);
    }

    [Fact]
    public void Html_RoundTrip_IsStable()
    {
        string html = "<p style=\"margin:0\">Plain <b>bold</b> and <span style=\"color:#00ff00\">green</span></p>"
            + "<ul><li style=\"margin:0\">a</li><li style=\"margin:0\">b</li></ul>"
            + "<p style=\"margin:0;text-align:right;margin-left:20px\"><a href=\"https://a.b/\" target=\"_blank\">x</a></p>";
        NTRichDocument document = RichTextConverter.HtmlToDocument(html, s_default);
        string first = RichTextConverter.DocumentToHtml(document);
        NTRichDocument again = RichTextConverter.HtmlToDocument(first, s_default);
        string second = RichTextConverter.DocumentToHtml(again);
        Assert.Equal(first, second);
        Assert.Equal(document.Text, again.Text);
        Assert.Contains("<b>bold</b>", first, StringComparison.Ordinal);
        Assert.Contains("<ul>", first, StringComparison.Ordinal);
        Assert.Contains("href=\"https://a.b/\"", first, StringComparison.Ordinal);
    }

    [Fact]
    public void Converter_RtfToHtml_And_HtmlToRtf()
    {
        string html = RichTextConverter.RtfToHtml(WordPadRtf);
        Assert.Contains("Title", html, StringComparison.Ordinal);
        Assert.Contains("<ul>", html, StringComparison.Ordinal);
        string rtf = RichTextConverter.HtmlToRtf("<p><b>x</b></p>");
        Assert.Contains("\\b", rtf, StringComparison.Ordinal);
        Assert.Contains(" x\\par", rtf, StringComparison.Ordinal);
        Assert.Equal("a\nb", RichTextConverter.HtmlToText("<p>a</p><p>b</p>"));
        Assert.Equal("<p>a</p><p><br></p>", RichTextConverter.TextToHtml("a\n"));
        Assert.Null(RichTextConverter.SafeUrl("javascript:x", false));
        Assert.Equal("", RichTextConverter.Sanitize("<script>x</script>"));
    }

    [Fact]
    public void Document_ReplaceExtractAndFormat()
    {
        NTRichDocument document = NTRichDocument.FromText("one\ntwo\nthree", s_default);
        Assert.Equal(13, document.Length);
        Assert.Equal((1, 2), document.Locate(6));

        // Delete across paragraphs merges them.
        document.Replace(2, 6, null);
        Assert.Equal("ono\nthree", document.Text);

        // Insert several paragraphs.
        NTRichDocument fragment = NTRichDocument.FromText("X\nY", s_default with { Style = FontStyle.Bold });
        int end = document.Replace(1, 1, fragment);
        Assert.Equal("oX\nYno\nthree", document.Text);
        Assert.Equal(4, end);
        Assert.True(document.Paragraphs[1].FormatAt(0).Bold);
        Assert.False(document.Paragraphs[1].FormatAt(1).Bold);

        NTRichDocument extract = document.Extract(1, 5);
        Assert.Equal("X\nYn", extract.Text);

        document.FormatCharacters(0, 2, f => f with { ForeColor = Color.Red });
        Assert.Equal(Color.FromArgb(255, 0, 0).ToArgb(), document.Paragraphs[0].FormatAt(0).ForeColor.ToArgb());
        document.FormatParagraphs(0, 1, f => f with { Alignment = NTRichAlignment.Right });
        Assert.Equal(NTRichAlignment.Right, document.Paragraphs[1].Format.Alignment);
        Assert.Equal(NTRichAlignment.Left, document.Paragraphs[2].Format.Alignment);
    }
}
