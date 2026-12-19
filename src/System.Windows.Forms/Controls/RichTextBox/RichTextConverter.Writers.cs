// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;

namespace System.Windows.Forms
{
    internal static partial class RichTextConverter
    {
        /// <summary>
        /// Writes a document (or a fragment of one) as an HTML fragment: paragraphs, lists, tables, links, pictures and
        /// character formatting that differs from the document's default format.
        /// </summary>
        internal static string DocumentToHtml(NTRichDocument document)
        {
            var writer = new HtmlWriter(document);
            return writer.Write();
        }

        /// <summary>
        /// Writes a document as RTF, the way RichEdit writes it (font and color tables, \pard paragraphs, \pn
        /// numbering, HYPERLINK fields, PNG/JPEG pictures, tables).
        /// </summary>
        internal static string DocumentToRtf(NTRichDocument document, bool selection = false)
        {
            var writer = new RtfWriter(document);
            return writer.Write(selection);
        }

        #region HtmlWriter

        private sealed class HtmlWriter
        {
            private readonly NTRichDocument document;
            private readonly StringBuilder sb = new StringBuilder();

            public HtmlWriter(NTRichDocument document)
            {
                this.document = document;
            }

            public string Write()
            {
                var paragraphs = document.Paragraphs;
                // the final empty paragraph after a table is RichEdit's, not content.
                int count = paragraphs.Count;
                if (count > 1 && paragraphs[count - 1].Length == 0 && paragraphs[count - 2].IsCell) count--;
                var openLists = new Stack<string>();
                int i = 0;
                while (i < count)
                {
                    var paragraph = paragraphs[i];
                    var format = paragraph.Format;
                    if (format.Cell != null)
                    {
                        CloseLists(openLists, 0);
                        i = WriteTable(i, count);
                        continue;
                    }
                    if (format.Numbering != NTRichNumbering.None)
                    {
                        int level = 1 + Math.Max(0, Math.Min(8, format.ListLevel));
                        var tag = format.Numbering == NTRichNumbering.Bullet ? "ul" : "ol";
                        while (openLists.Count > level) sb.Append("</li></").Append(openLists.Pop()).Append('>');
                        if (openLists.Count == level && openLists.Peek() != tag)
                            sb.Append("</li></").Append(openLists.Pop()).Append('>');
                        else if (openLists.Count == level) sb.Append("</li>");
                        while (openLists.Count < level)
                        {
                            sb.Append('<').Append(tag);
                            if (tag == "ol" && openLists.Count == level - 1)
                            {
                                string type = format.Numbering switch
                                {
                                    NTRichNumbering.LowerAlpha => "a",
                                    NTRichNumbering.UpperAlpha => "A",
                                    NTRichNumbering.LowerRoman => "i",
                                    NTRichNumbering.UpperRoman => "I",
                                    _ => null,
                                };
                                if (type != null) sb.Append(" type=\"").Append(type).Append('"');
                                if (format.NumberingStart != 1) sb.Append(" start=\"").Append(Inv(format.NumberingStart)).Append('"');
                            }
                            sb.Append('>');
                            openLists.Push(tag);
                        }
                        sb.Append("<li").Append(ParagraphStyle(format, false)).Append('>');
                        WriteRuns(paragraph, document.DefaultFormat);
                        i++;
                        continue;
                    }
                    CloseLists(openLists, 0);
                    if (format.Rule && paragraph.Length == 0)
                    {
                        sb.Append("<hr>");
                        i++;
                        continue;
                    }
                    var tagName = format.Block ?? "p";
                    var baseFormat = BlockFormat(document.DefaultFormat, tagName);
                    sb.Append('<').Append(tagName).Append(ParagraphStyle(format, true)).Append('>');
                    if (!WriteRuns(paragraph, baseFormat)) sb.Append("<br>");
                    sb.Append("</").Append(tagName).Append('>');
                    i++;
                }
                CloseLists(openLists, 0);
                return sb.ToString();
            }

            // the character format a block element gives its text (as the HTML reader reads it).
            private static NTCharFormat BlockFormat(NTCharFormat format, string tag) => tag switch
            {
                "h1" => format.WithStyle(FontStyle.Bold, true) with { Size = 24 },
                "h2" => format.WithStyle(FontStyle.Bold, true) with { Size = 18 },
                "h3" => format.WithStyle(FontStyle.Bold, true) with { Size = 14 },
                "pre" => format with { FontFamily = "Courier New" },
                _ => format,
            };

            private void CloseLists(Stack<string> openLists, int level)
            {
                while (openLists.Count > level) sb.Append("</li></").Append(openLists.Pop()).Append('>');
            }

            private static string ParagraphStyle(NTParaFormat format, bool withIndent)
            {
                var style = new StringBuilder("margin:0");
                switch (format.Alignment)
                {
                    case NTRichAlignment.Center: style.Append(";text-align:center"); break;
                    case NTRichAlignment.Right: style.Append(";text-align:right"); break;
                    case NTRichAlignment.Justify: style.Append(";text-align:justify"); break;
                }
                if (withIndent)
                {
                    // a blockquote without a margin is indented by 40 pixels.
                    int left = format.Block == "blockquote" && format.LeftIndent == 40 ? 0 : format.LeftIndent;
                    if (left > 0) style.Append(";margin-left:").Append(Inv(left)).Append("px");
                    if (format.FirstLineIndent != 0) style.Append(";text-indent:").Append(Inv(format.FirstLineIndent)).Append("px");
                }
                if (format.RightIndent > 0) style.Append(";margin-right:").Append(Inv(format.RightIndent)).Append("px");
                if (format.SpaceBefore > 0) style.Append(";margin-top:").Append(Inv(format.SpaceBefore)).Append("px");
                int defaultAfter = format.Block is "h1" or "h2" or "h3" ? 8 : 0;
                if (format.SpaceAfter != defaultAfter) style.Append(";margin-bottom:").Append(Inv(format.SpaceAfter)).Append("px");
                // an exact or minimum line height is a length (CSS line-height is exact).
                if (format.LineHeight > 0) style.Append(";line-height:").Append(Inv(format.LineHeight)).Append("px");
                else if (format.LineSpacing != 1) style.Append(";line-height:").Append(format.LineSpacing.ToString(CultureInfo.InvariantCulture));
                return " style=\"" + style + "\"";
            }

            private int WriteTable(int index, int count)
            {
                var table = document.Paragraphs[index].Format.Cell.Table;
                sb.Append("<table style=\"border-collapse:collapse\"><tbody><tr>");
                int row = document.Paragraphs[index].Format.Cell.Row;
                while (index < count && document.Paragraphs[index].Format.Cell is { } cell && cell.Table == table)
                {
                    var paragraph = document.Paragraphs[index];
                    if (cell.Row != row)
                    {
                        sb.Append("</tr><tr>");
                        row = cell.Row;
                    }
                    // the paragraphs of the cell.
                    int end = index + 1;
                    while (end < count && cell.SameCell(document.Paragraphs[end].Format.Cell)) end++;
                    sb.Append("<td");
                    if (cell.ColumnSpan > 1) sb.Append(" colspan=\"").Append(Inv(cell.ColumnSpan)).Append('"');
                    sb.Append(" style=\"border:1px solid #c8c8c8;padding:2px 6px");
                    sb.Append(";width:").Append(Inv(table.ColumnWidths.Skip(cell.Column).Take(cell.ColumnSpan).Sum())).Append("px");
                    if (end - index == 1)
                    {
                        switch (paragraph.Format.Alignment)
                        {
                            case NTRichAlignment.Center: sb.Append(";text-align:center"); break;
                            case NTRichAlignment.Right: sb.Append(";text-align:right"); break;
                            case NTRichAlignment.Justify: sb.Append(";text-align:justify"); break;
                        }
                        sb.Append("\">");
                        WriteRuns(paragraph, document.DefaultFormat);
                    }
                    else
                    {
                        sb.Append("\">");
                        for (int p = index; p < end; p++)
                        {
                            var cellParagraph = document.Paragraphs[p];
                            sb.Append("<p").Append(ParagraphStyle(cellParagraph.Format with { Cell = null }, true)).Append('>');
                            if (!WriteRuns(cellParagraph, document.DefaultFormat)) sb.Append("<br>");
                            sb.Append("</p>");
                        }
                    }
                    sb.Append("</td>");
                    index = end;
                }
                sb.Append("</tr></tbody></table>");
                return index;
            }

            private bool WriteRuns(NTRichParagraph paragraph, NTCharFormat baseFormat)
            {
                bool any = false, trailingBreak = false;
                bool lineStart = true, previousEndsWithSpace = false;
                string openLink = null;
                foreach (var run in paragraph.Runs)
                {
                    var link = run.Format.Link;
                    if (link != openLink)
                    {
                        if (openLink != null) sb.Append("</a>");
                        openLink = link;
                        // a bookmark stays in the page.
                        if (link != null) sb.Append("<a href=\"").Append(Encode(link)).Append(link.StartsWith("#", StringComparison.Ordinal) ? "\">" : "\" target=\"_blank\">");
                    }
                    if (run.Picture != null)
                    {
                        trailingBreak = false;
                        sb.Append("<img src=\"").Append(run.Picture.DataUri).Append('"');
                        sb.Append(" style=\"width:").Append(Inv(run.Picture.Width)).Append("px;height:").Append(Inv(run.Picture.Height)).Append("px\"");
                        sb.Append('>');
                        any = true;
                        lineStart = false;
                        continue;
                    }
                    // line breaks inside the run.
                    var parts = run.Text.Split(NTRichRun.LineBreakChar);
                    for (int k = 0; k < parts.Length; k++)
                    {
                        if (k > 0)
                        {
                            sb.Append("<br>");
                            any = lineStart = trailingBreak = true;
                            previousEndsWithSpace = false;
                        }
                        if (parts[k].Length == 0) continue;
                        trailingBreak = false;
                        WriteRun(parts[k], run.Format, baseFormat, lineStart || previousEndsWithSpace);
                        previousEndsWithSpace = parts[k].EndsWith(" ", StringComparison.Ordinal);
                        any = true;
                        lineStart = false;
                    }
                }
                // browsers don't show a final line break: a second one keeps the empty line of the document.
                if (trailingBreak) sb.Append("<br>");
                if (openLink != null) sb.Append("</a>");
                return any;
            }

            private void WriteRun(string text, NTCharFormat format, NTCharFormat baseFormat, bool lineStart)
            {
                var style = new StringBuilder();
                if (!string.Equals(format.FontFamily, baseFormat.FontFamily, StringComparison.OrdinalIgnoreCase))
                    style.Append("font-family:'").Append(format.FontFamily.Replace("'", "").Replace("\"", "")).Append("';");
                if (format.Size != baseFormat.Size)
                    style.Append("font-size:").Append(format.Size.ToString(CultureInfo.InvariantCulture)).Append("pt;");
                if (!format.ForeColor.IsEmpty) style.Append("color:").Append(Css(format.ForeColor)).Append(';');
                if (!format.BackColor.IsEmpty) style.Append("background-color:").Append(Css(format.BackColor)).Append(';');
                if (format.Offset != 0 && format.Script == NTRichScript.None) style.Append("vertical-align:").Append(Inv(format.Offset)).Append("px;");
                if (!format.Bold && baseFormat.Bold) style.Append("font-weight:normal;");
                if (!format.Italic && baseFormat.Italic) style.Append("font-style:normal;");
                if (format.Hidden) style.Append("display:none;");

                var close = new Stack<string>();
                void Open(string tag) { sb.Append('<').Append(tag).Append('>'); close.Push(tag); }
                if (style.Length > 0) { sb.Append("<span style=\"").Append(style.ToString().TrimEnd(';')).Append("\">"); close.Push("span"); }
                if (format.Bold && !baseFormat.Bold) Open("b");
                if (format.Italic && !baseFormat.Italic) Open("i");
                if (format.Underline && !baseFormat.Underline) Open("u");
                if (format.Strikeout && !baseFormat.Strikeout) Open("s");
                if (format.Script == NTRichScript.Superscript) Open("sup");
                if (format.Script == NTRichScript.Subscript) Open("sub");
                AppendPreservedText(sb, text, lineStart);
                while (close.Count > 0) sb.Append("</").Append(close.Pop()).Append('>');
            }

            private static string Css(Color color) => "#" + (color.ToArgb() & 0xffffff).ToString("x6", CultureInfo.InvariantCulture);
        }

        #endregion

        #region RtfWriter

        private sealed class RtfWriter
        {
            private readonly NTRichDocument document;
            private readonly StringBuilder body = new StringBuilder();
            private readonly List<string> fonts = new List<string>();
            private readonly List<Color> colors = new List<Color>();
            private int symbolFont = -1;

            // the character state written so far.
            private struct CharState
            {
                public int Font, HalfPoints, Color, Back, UpDown, Style;
                public bool Bold, Italic, Underline, Strike, Super, Sub, Protected, Hidden;
            }

            private CharState emitted;

            public RtfWriter(NTRichDocument document)
            {
                this.document = document;
            }

            private int FontIndex(string name)
            {
                int index = fonts.FindIndex(f => string.Equals(f, name, StringComparison.OrdinalIgnoreCase));
                if (index >= 0) return index;
                fonts.Add(name);
                return fonts.Count - 1;
            }

            private int ColorIndex(Color color)
            {
                if (color.IsEmpty) return 0;
                int index = colors.FindIndex(c => c.ToArgb() == color.ToArgb());
                if (index < 0)
                {
                    colors.Add(color);
                    index = colors.Count - 1;
                }
                return index + 1;
            }

            public string Write(bool selection)
            {
                var defaultFormat = document.DefaultFormat;
                FontIndex(defaultFormat.FontFamily);
                emitted = new CharState { Font = -1, HalfPoints = -1 };

                var paragraphs = document.Paragraphs;
                int count = paragraphs.Count;
                for (int i = 0; i < count; i++)
                {
                    var paragraph = paragraphs[i];
                    if (paragraph.Format.Cell != null)
                    {
                        i = WriteTable(i, count) - 1;
                        continue;
                    }
                    // a fragment's last paragraph is open: it has no paragraph mark (unless it is the whole document's).
                    bool last = i == count - 1;
                    WriteParagraphFormat(paragraph.Format, false);
                    WriteRuns(paragraph);
                    if (!last || !selection)
                    {
                        if (paragraph.Runs.Count == 0) Emit(paragraph.MarkFormat);
                        body.Append("\\par\r\n");
                    }
                }

                var sb = new StringBuilder();
                sb.Append(@"{\rtf1\ansi\ansicpg1252\deff0\nouicompat\deflang1033{\fonttbl");
                for (int i = 0; i < fonts.Count; i++)
                {
                    sb.Append(@"{\f").Append(Inv(i)).Append(@"\fnil");
                    sb.Append(i == symbolFont ? @"\fcharset2 " : @"\fcharset0 ");
                    sb.Append(EscapeText(fonts[i])).Append(";}");
                }
                sb.Append("}\r\n");
                if (colors.Count > 0)
                {
                    sb.Append(@"{\colortbl ;");
                    foreach (var color in colors)
                        sb.Append(@"\red").Append(Inv(color.R)).Append(@"\green").Append(Inv(color.G)).Append(@"\blue").Append(Inv(color.B)).Append(';');
                    sb.Append("}\r\n");
                }
                // the stylesheet and the destinations read with the document, as they were read.
                if (document.StyleSheetRtf != null) sb.Append(document.StyleSheetRtf).Append("\r\n");
                foreach (var (keyword, group) in document.PreservedRtf)
                {
                    if (!IsHeaderOrFooter(keyword)) sb.Append(group).Append("\r\n");
                }
                sb.Append(@"{\*\generator WinForms-NT;}\viewkind4\uc1 ").Append("\r\n");
                if (!selection)
                {
                    foreach (var (keyword, group) in document.PreservedRtf)
                    {
                        if (IsHeaderOrFooter(keyword)) sb.Append(group).Append("\r\n");
                    }
                }
                sb.Append(body);
                sb.Append("}\r\n");
                return sb.ToString();
            }

            private static bool IsHeaderOrFooter(string keyword) => keyword.StartsWith("header", StringComparison.Ordinal) || keyword.StartsWith("footer", StringComparison.Ordinal);

            private void WriteParagraphFormat(NTParaFormat format, bool inTable)
            {
                body.Append(@"\pard");
                if (format.Style > 0) body.Append(@"\s").Append(Inv(format.Style));
                if (inTable) body.Append(@"\intbl");
                if (format.RightToLeft) body.Append(@"\rtlpar");
                if (format.Rule) body.Append(@"\brdrb\brdrs\brdrw10\brsp20");
                if (format.Numbering != NTRichNumbering.None)
                {
                    if (format.Numbering == NTRichNumbering.Bullet)
                    {
                        if (symbolFont < 0) symbolFont = FontIndex("Symbol");
                        body.Append(@"{\pntext\f").Append(Inv(symbolFont)).Append(@"\'B7\tab}{\*\pn\pnlvlblt\pnf").Append(Inv(symbolFont)).Append(@"\pnindent0{\pntxtb\'B7}}");
                    }
                    else
                    {
                        string type = format.Numbering switch
                        {
                            NTRichNumbering.LowerAlpha => @"\pnlcltr",
                            NTRichNumbering.UpperAlpha => @"\pnucltr",
                            NTRichNumbering.LowerRoman => @"\pnlcrm",
                            NTRichNumbering.UpperRoman => @"\pnucrm",
                            _ => @"\pndec",
                        };
                        body.Append(@"{\*\pn\pnlvlbody\pnf0\pnindent0\pnstart").Append(Inv(format.NumberingStart)).Append(type).Append(@"{\pntxta.}}");
                    }
                    if (format.ListLevel > 0) body.Append(@"\ilvl").Append(Inv(format.ListLevel));
                }
                if (format.FirstLineIndent != 0) body.Append(@"\fi").Append(Inv(Twips(format.FirstLineIndent)));
                if (format.LeftIndent != 0) body.Append(@"\li").Append(Inv(Twips(format.LeftIndent)));
                if (format.RightIndent != 0) body.Append(@"\ri").Append(Inv(Twips(format.RightIndent)));
                if (format.SpaceBefore != 0) body.Append(@"\sb").Append(Inv(Twips(format.SpaceBefore)));
                if (format.SpaceAfter != 0) body.Append(@"\sa").Append(Inv(Twips(format.SpaceAfter)));
                if (format.LineHeight > 0) body.Append(@"\sl").Append(Inv(Twips(format.LineHeight) * (format.LineHeightExact ? -1 : 1))).Append(@"\slmult0");
                else if (format.LineSpacing != 1) body.Append(@"\sl").Append(Inv((int)Math.Round(format.LineSpacing * 240))).Append(@"\slmult1");
                switch (format.Alignment)
                {
                    case NTRichAlignment.Center: body.Append(@"\qc"); break;
                    case NTRichAlignment.Right: body.Append(@"\qr"); break;
                    case NTRichAlignment.Justify: body.Append(@"\qj"); break;
                }
                foreach (int tab in format.Tabs) body.Append(@"\tx").Append(Inv(Twips(tab)));
                // a control word needs a delimiter before the text; a group does not (a space would be text).
                if (body[body.Length - 1] != '}') body.Append(' ');
            }

            private static int Twips(int pixels) => pixels * 15;

            private int WriteTable(int index, int count)
            {
                var table = document.Paragraphs[index].Format.Cell.Table;
                while (index < count && document.Paragraphs[index].Format.Cell is { } first && first.Table == table)
                {
                    // one row.
                    int row = first.Row;
                    int end = index;
                    while (end < count && document.Paragraphs[end].Format.Cell is { } c && c.Table == table && c.Row == row) end++;
                    body.Append(@"\trowd\trgaph108\trleft0");
                    int x = 0;
                    for (int p = index; p < end; p++)
                    {
                        var cell = document.Paragraphs[p].Format.Cell;
                        if (p > index && cell.SameCell(document.Paragraphs[p - 1].Format.Cell)) continue;
                        for (int k = 0; k < cell.ColumnSpan; k++)
                        {
                            int column = Math.Min(table.ColumnCount - 1, cell.Column + k);
                            if (cell.ColumnSpan > 1) body.Append(k == 0 ? @"\clmgf" : @"\clmrg");
                            if (table.Borders) body.Append(@"\clbrdrt\brdrs\brdrw10\clbrdrl\brdrs\brdrw10\clbrdrb\brdrs\brdrw10\clbrdrr\brdrs\brdrw10");
                            x += Twips(table.ColumnWidths[column]);
                            body.Append(@"\cellx").Append(Inv(x));
                        }
                    }
                    body.Append("\r\n");
                    for (int p = index; p < end; p++)
                    {
                        var paragraph = document.Paragraphs[p];
                        WriteParagraphFormat(paragraph.Format with { Cell = null }, true);
                        WriteRuns(paragraph);
                        if (paragraph.Runs.Count == 0) Emit(paragraph.MarkFormat);

                        // a paragraph of a cell before its last one ends with \par.
                        if (p + 1 < end && paragraph.Format.Cell.SameCell(document.Paragraphs[p + 1].Format.Cell))
                        {
                            body.Append("\\par\r\n");
                            continue;
                        }
                        body.Append(@"\cell ");
                        for (int k = 1; k < paragraph.Format.Cell.ColumnSpan; k++) body.Append(@"\pard\intbl\cell ");
                    }
                    body.Append("\\row\r\n");
                    index = end;
                }
                return index;
            }

            private void WriteRuns(NTRichParagraph paragraph)
            {
                string openLink = null;
                CharState beforeLink = default;
                foreach (var run in paragraph.Runs)
                {
                    var link = run.Format.Link;
                    if (link != openLink)
                    {
                        if (openLink != null)
                        {
                            body.Append("}}}");
                            emitted = beforeLink;
                        }
                        openLink = link;
                        if (link != null)
                        {
                            beforeLink = emitted;
                            body.Append(@"{\field{\*\fldinst{HYPERLINK """).Append(EscapeText(link.Replace("\"", "%22"))).Append(@""" }}{\fldrslt{");
                        }
                    }
                    Emit(run.Format);
                    if (run.Picture != null)
                    {
                        WritePicture(run.Picture);
                        continue;
                    }
                    body.Append(EscapeText(run.Text));
                }
                if (openLink != null)
                {
                    body.Append("}}}");
                    emitted = beforeLink;
                }
            }

            private void WritePicture(NTRichPicture picture)
            {
                ImageSize(picture.Data, out int width, out int height);
                body.Append(@"{\pict").Append(picture.Type == "png" ? @"\pngblip" : @"\jpegblip")
                    .Append(@"\picw").Append(Inv(width)).Append(@"\pich").Append(Inv(height))
                    .Append(@"\picwgoal").Append(Inv(Twips(picture.Width))).Append(@"\pichgoal").Append(Inv(Twips(picture.Height))).Append("\r\n");
                var bytes = picture.Data;
                for (int i = 0; i < bytes.Length; i++)
                {
                    body.Append(bytes[i].ToString("x2", CultureInfo.InvariantCulture));
                    if (i % 64 == 63) body.Append("\r\n");
                }
                body.Append('}');
            }

            private void Emit(NTCharFormat format)
            {
                var state = new CharState
                {
                    Font = FontIndex(format.FontFamily),
                    HalfPoints = Math.Max(2, Math.Min(3276, (int)Math.Round(format.Size * 2))),
                    Color = ColorIndex(format.ForeColor),
                    Back = ColorIndex(format.BackColor),
                    // pixels to half-points.
                    UpDown = (int)Math.Round(format.Offset * 1.5),
                    Bold = format.Bold,
                    Italic = format.Italic,
                    Underline = format.Underline,
                    Strike = format.Strikeout,
                    Super = format.Script == NTRichScript.Superscript,
                    Sub = format.Script == NTRichScript.Subscript,
                    Protected = format.Protected,
                    Hidden = format.Hidden,
                    Style = format.CharStyle,
                };
                var e = emitted;
                int before = body.Length;
                if (state.Style != e.Style)
                {
                    if (state.Style > 0) body.Append(@"\cs").Append(Inv(state.Style));
                    else
                    {
                        // no character style: \plain, and the rest of the format again.
                        body.Append(@"\plain");
                        e = new CharState { Font = -1, HalfPoints = -1 };
                    }
                }
                if (state.Color != e.Color) body.Append(@"\cf").Append(Inv(state.Color));
                if (state.Back != e.Back) body.Append(@"\highlight").Append(Inv(state.Back));
                if (state.Bold != e.Bold) body.Append(state.Bold ? @"\b" : @"\b0");
                if (state.Italic != e.Italic) body.Append(state.Italic ? @"\i" : @"\i0");
                if (state.Underline != e.Underline) body.Append(state.Underline ? @"\ul" : @"\ulnone");
                if (state.Strike != e.Strike) body.Append(state.Strike ? @"\strike" : @"\strike0");
                if (state.Font != e.Font) body.Append(@"\f").Append(Inv(state.Font));
                if (state.HalfPoints != e.HalfPoints) body.Append(@"\fs").Append(Inv(state.HalfPoints));
                if (state.UpDown != e.UpDown)
                {
                    if (state.UpDown > 0) body.Append(@"\up").Append(Inv(state.UpDown));
                    else if (state.UpDown < 0) body.Append(@"\dn").Append(Inv(-state.UpDown));
                    else body.Append(e.UpDown > 0 ? @"\up0" : @"\dn0");
                }
                if (state.Super != e.Super || state.Sub != e.Sub)
                    body.Append(state.Super ? @"\super" : state.Sub ? @"\sub" : @"\nosupersub");
                if (state.Protected != e.Protected) body.Append(state.Protected ? @"\protect" : @"\protect0");
                if (state.Hidden != e.Hidden) body.Append(state.Hidden ? @"\v" : @"\v0");
                if (body.Length > before) body.Append(' ');
                emitted = state;
            }

            private static string EscapeText(string text)
            {
                var sb = new StringBuilder(text.Length);
                foreach (char c in text)
                {
                    switch (c)
                    {
                        case '\\': sb.Append(@"\\"); break;
                        case '{': sb.Append(@"\{"); break;
                        case '}': sb.Append(@"\}"); break;
                        case '\t': sb.Append(@"\tab "); break;
                        case '\u00a0': sb.Append(@"\~"); break;
                        case NTRichRun.LineBreakChar:
                        case '\n': sb.Append(@"\line "); break;
                        case '\r': break;
                        default:
                            // other control characters are not text: written raw they would end up in the document.
                            if (c < ' ' || c == '\u007f') break;
                            if (c < 0x80) sb.Append(c);
                            else if (c <= 0xff && c >= 0xa0) sb.Append(@"\'").Append(((int)c).ToString("x2", CultureInfo.InvariantCulture));
                            else
                            {
                                int code = RtfReader.Windows1252.IndexOf(c);
                                if (code >= 0 && c > 0xff) sb.Append(@"\'").Append((code + 0x80).ToString("x2", CultureInfo.InvariantCulture));
                                else sb.Append(@"\u").Append(Inv((short)c)).Append('?');
                            }
                            break;
                    }
                }
                return sb.ToString();
            }
        }

        #endregion
    }
}
