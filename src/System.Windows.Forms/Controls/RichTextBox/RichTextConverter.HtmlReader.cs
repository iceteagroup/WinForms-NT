// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace System.Windows.Forms
{
    internal static partial class RichTextConverter
    {
        #region HtmlReader

        /// <summary>
        /// Reads an HTML tree into a document model: paragraphs, runs, lists, tables, links and pictures.
        /// </summary>
        /// <remarks>
        /// The traversal of the Wisej RTF writer (which turned the same tree into RTF): block elements make paragraphs,
        /// inline elements change the character format, white space collapses like in browsers.
        /// </remarks>
        private sealed class HtmlReader
        {
            // the indent of a list level, and the hanging indent of its items (RTF \li360\fi-360).
            internal const int ListIndent = 24;

            private struct ParaState
            {
                public NTRichAlignment Align;
                public int Left;
                public int First;
                public int SpaceAfter;
                public bool Preformatted;
                public string Block;
                // the line height: a multiple (0: single), or an exact height in pixels.
                public float LineSpacing;
                public int LineHeight;
            }

            private sealed class ListFrame
            {
                public bool Ordered;
                public NTRichNumbering Numbering;
                public int Start;
                public bool PendingMarker;
            }

            private readonly NTCharFormat defaultFormat;
            private readonly List<NTRichParagraph> paragraphs = new List<NTRichParagraph>();
            private readonly Stack<ListFrame> lists = new Stack<ListFrame>();

            // the paragraph being written, null between paragraphs.
            private NTRichParagraph current;
            private ParaState para;
            private bool paraHasContent;
            private bool lastTextEndedWithSpace;

            // inside a table cell: blocks become line breaks.
            private int cellDepth;
            private NTRichTableCell cell;

            public HtmlReader(NTCharFormat defaultFormat)
            {
                this.defaultFormat = defaultFormat;
            }

            public void Write(HtmlNode root)
            {
                foreach (var child in root.Children) Write(child, defaultFormat, new ParaState());
                if (paraHasContent) EndParagraph();
            }

            public NTRichDocument ToDocument()
            {
                if (current != null) EndParagraph();
                var document = new NTRichDocument(defaultFormat);
                if (paragraphs.Count > 0)
                {
                    document.Paragraphs.Clear();
                    document.Paragraphs.AddRange(paragraphs);
                }
                foreach (var paragraph in document.Paragraphs) paragraph.Normalize();
                document.EnsureFinalParagraph();
                document.Changed();
                return document;
            }

            private void StartParagraph()
            {
                if (current != null) return;
                var list = lists.Count > 0 ? lists.Peek() : null;
                var format = new NTParaFormat
                {
                    Alignment = para.Align,
                    LeftIndent = Math.Max(0, para.Left + (list != null ? ListIndent * lists.Count : 0)),
                    FirstLineIndent = list != null ? -ListIndent : para.First,
                    SpaceAfter = para.SpaceAfter,
                    Block = para.Block,
                    LineSpacing = para.LineSpacing > 0 ? para.LineSpacing : 1,
                    LineHeight = para.LineHeight,
                    LineHeightExact = para.LineHeight > 0,
                    Cell = cellDepth > 0 ? cell : null,
                };
                if (list != null && list.PendingMarker)
                {
                    list.PendingMarker = false;
                    format = format with { Numbering = list.Numbering, NumberingStart = list.Start, ListLevel = lists.Count - 1 };
                }
                current = new NTRichParagraph(format, defaultFormat);
                paraHasContent = false;
                lastTextEndedWithSpace = false;
            }

            private void EndParagraph()
            {
                if (cellDepth > 0)
                {
                    // inside a cell, a block is a paragraph of the cell.
                    if (paraHasContent)
                    {
                        if (current.Runs.Count > 0) current.MarkFormat = current.Runs[current.Runs.Count - 1].Format with { Link = null };
                        current.Changed();
                        paragraphs.Add(current);
                        current = null;
                    }
                    paraHasContent = false;
                    lastTextEndedWithSpace = true;
                    return;
                }
                if (current == null) StartParagraph();
                if (current.Runs.Count > 0) current.MarkFormat = current.Runs[current.Runs.Count - 1].Format with { Link = null };
                current.Changed();
                paragraphs.Add(current);
                current = null;
                paraHasContent = false;
            }

            private void AddRun(string text, NTCharFormat format)
            {
                StartParagraph();
                current.Runs.Add(new NTRichRun(text, format));
            }

            private void WriteText(string text, NTCharFormat format, bool preformatted)
            {
                if (!preformatted)
                {
                    text = Whitespace.Replace(text, " ");
                    if (!paraHasContent || lastTextEndedWithSpace)
                        text = text.TrimStart(' ');
                }
                else
                {
                    // a preformatted line feed is a line break.
                    text = text.Replace("\r\n", "\n").Replace('\n', NTRichRun.LineBreakChar);
                }
                if (text.Length == 0) return;
                text = text.Replace(' ', ' ');
                AddRun(text, format);
                lastTextEndedWithSpace = text.EndsWith(" ", StringComparison.Ordinal);
                paraHasContent = true;
            }

            private static NTRichNumbering ListType(HtmlNode node)
            {
                if (ParseStyle(node.Attribute("style")).TryGetValue("list-style-type", out var listStyle))
                {
                    switch (listStyle.Trim().ToLowerInvariant())
                    {
                        case "lower-alpha": case "lower-latin": return NTRichNumbering.LowerAlpha;
                        case "upper-alpha": case "upper-latin": return NTRichNumbering.UpperAlpha;
                        case "lower-roman": return NTRichNumbering.LowerRoman;
                        case "upper-roman": return NTRichNumbering.UpperRoman;
                        case "decimal": return NTRichNumbering.Decimal;
                    }
                }
                return node.Attribute("type") switch
                {
                    "a" => NTRichNumbering.LowerAlpha,
                    "A" => NTRichNumbering.UpperAlpha,
                    "i" => NTRichNumbering.LowerRoman,
                    "I" => NTRichNumbering.UpperRoman,
                    _ => NTRichNumbering.Decimal,
                };
            }

            private static Color ToColor(int rgb) => Color.FromArgb(255, (rgb >> 16) & 0xff, (rgb >> 8) & 0xff, rgb & 0xff);

            private static NTCharFormat ApplyCharacterStyle(HtmlNode node, NTCharFormat format)
            {
                switch (node.Tag)
                {
                    case "b":
                    case "strong":
                    case "th": format = format.WithStyle(FontStyle.Bold, true); break;
                    case "i":
                    case "em": format = format.WithStyle(FontStyle.Italic, true); break;
                    case "u":
                    case "ins": format = format.WithStyle(FontStyle.Underline, true); break;
                    case "s":
                    case "strike":
                    case "del": format = format.WithStyle(FontStyle.Strikeout, true); break;
                    case "sup": format = format with { Script = NTRichScript.Superscript }; break;
                    case "sub": format = format with { Script = NTRichScript.Subscript }; break;
                    case "small": format = format with { Size = Math.Max(1, (float)Math.Round(format.Size / 1.2 * 2) / 2) }; break;
                    case "big": format = format with { Size = Math.Min(1638, (float)Math.Round(format.Size * 1.2 * 2) / 2) }; break;
                    case "mark": format = format with { BackColor = ToColor(0xffff00) }; break;
                    case "code":
                    case "pre": format = format with { FontFamily = "Courier New" }; break;
                    case "h1": format = format.WithStyle(FontStyle.Bold, true) with { Size = 24 }; break;
                    case "h2": format = format.WithStyle(FontStyle.Bold, true) with { Size = 18 }; break;
                    case "h3": format = format.WithStyle(FontStyle.Bold, true) with { Size = 14 }; break;
                    case "h4":
                    case "h5":
                    case "h6": format = format.WithStyle(FontStyle.Bold, true); break;
                    case "font":
                        int color = ParseColor(node.Attribute("color"));
                        if (color >= 0) format = format with { ForeColor = ToColor(color) };
                        var face = FirstFontFamily(node.Attribute("face"));
                        if (face != null) format = format with { FontFamily = face };
                        if (int.TryParse(node.Attribute("size"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int size))
                            format = format with { Size = (float)FontElementSizes[Math.Max(1, Math.Min(7, size)) - 1] };
                        break;
                }

                var style = ParseStyle(node.Attribute("style"));
                if (style.Count == 0) return format;
                // hidden text (RTF \v).
                if (style.TryGetValue("display", out var display) && display.Trim().Equals("none", StringComparison.OrdinalIgnoreCase))
                    format = format with { Hidden = true };
                if (style.TryGetValue("font-weight", out var weight))
                    format = format.WithStyle(FontStyle.Bold, weight == "bold" || weight == "bolder" || (int.TryParse(weight, out int w) && w >= 600));
                if (style.TryGetValue("font-style", out var fontStyle))
                    format = format.WithStyle(FontStyle.Italic, fontStyle == "italic" || fontStyle == "oblique");
                string decoration = style.TryGetValue("text-decoration-line", out var line) ? line :
                    style.TryGetValue("text-decoration", out var deco) ? deco : null;
                if (decoration != null)
                {
                    if (decoration.IndexOf("none", StringComparison.OrdinalIgnoreCase) >= 0) format = format.WithStyle(FontStyle.Underline | FontStyle.Strikeout, false);
                    if (decoration.IndexOf("underline", StringComparison.OrdinalIgnoreCase) >= 0) format = format.WithStyle(FontStyle.Underline, true);
                    if (decoration.IndexOf("line-through", StringComparison.OrdinalIgnoreCase) >= 0) format = format.WithStyle(FontStyle.Strikeout, true);
                }
                if (style.TryGetValue("vertical-align", out var valign))
                {
                    if (valign == "super") format = format with { Script = NTRichScript.Superscript };
                    else if (valign == "sub") format = format with { Script = NTRichScript.Subscript };
                    else if (valign == "baseline") format = format with { Script = NTRichScript.None, Offset = 0 };
                    else
                    {
                        // a length moves the baseline (RichEdit's character offset).
                        double px = ParseLength(valign);
                        if (!double.IsNaN(px)) format = format with { Offset = (int)Math.Round(px) };
                    }
                }
                if (style.TryGetValue("color", out var fore))
                {
                    int rgb = ParseColor(fore);
                    if (rgb >= 0) format = format with { ForeColor = ToColor(rgb) };
                }
                if (style.TryGetValue("background-color", out var back) || style.TryGetValue("background", out back))
                {
                    int rgb = ParseColor(back);
                    format = format with { BackColor = rgb >= 0 ? ToColor(rgb) : Color.Empty };
                }
                if (style.TryGetValue("font-size", out var fontSize))
                {
                    double points = ParseFontSizePoints(fontSize, format.Size);
                    if (!double.IsNaN(points) && points > 0) format = format with { Size = (float)Math.Max(1, Math.Min(1638, Math.Round(points * 2) / 2)) };
                }
                if (style.TryGetValue("font-family", out var family))
                {
                    var name = FirstFontFamily(family);
                    if (name != null) format = format with { FontFamily = name };
                }
                return format;
            }

            private static ParaState ApplyParagraphStyle(HtmlNode node, ParaState format)
            {
                var style = ParseStyle(node.Attribute("style"));
                var align = style.TryGetValue("text-align", out var a) ? a : node.Attribute("align");
                if (align != null)
                {
                    align = align.Trim().ToLowerInvariant();
                    format.Align = align switch
                    {
                        "center" => NTRichAlignment.Center,
                        "right" or "end" => NTRichAlignment.Right,
                        "justify" => NTRichAlignment.Justify,
                        _ => NTRichAlignment.Left,
                    };
                }
                double indent = 0;
                foreach (var name in new[] { "margin-left", "padding-left" })
                {
                    if (style.TryGetValue(name, out var value))
                    {
                        double px = ParseLength(value);
                        if (!double.IsNaN(px) && px > 0) indent += px;
                    }
                }
                if (style.TryGetValue("margin", out var margin))
                {
                    var parts = margin.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    double px = ParseLength(parts.Length == 4 ? parts[3] : parts.Length >= 2 ? parts[1] : parts[0]);
                    if (!double.IsNaN(px) && px > 0) indent += px;
                }
                if (node.Tag == "blockquote" && indent == 0) indent = 40;
                if (style.TryGetValue("text-indent", out var textIndent))
                {
                    double px = ParseLength(textIndent);
                    if (!double.IsNaN(px)) format.First = (int)Math.Max(-MaxPixels, Math.Min(MaxPixels, Math.Round(px)));
                }
                format.Left = (int)Math.Min(MaxPixels, format.Left + Math.Round(indent));
                if (style.TryGetValue("line-height", out var lineHeight))
                {
                    // a number or a percentage is a multiple of the single spacing, a length an exact height.
                    lineHeight = lineHeight.Trim().ToLowerInvariant();
                    if (lineHeight == "normal") { format.LineSpacing = 0; format.LineHeight = 0; }
                    else if (double.TryParse(lineHeight, NumberStyles.Float, CultureInfo.InvariantCulture, out double multiple) && multiple > 0)
                    {
                        format.LineSpacing = (float)Math.Max(0.5, Math.Min(10, multiple));
                        format.LineHeight = 0;
                    }
                    else if (lineHeight.EndsWith("%", StringComparison.Ordinal) && double.TryParse(lineHeight.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out double percent) && percent > 0)
                    {
                        format.LineSpacing = (float)Math.Max(0.5, Math.Min(10, percent / 100));
                        format.LineHeight = 0;
                    }
                    else
                    {
                        double px = ParseLength(lineHeight);
                        if (!double.IsNaN(px) && px >= 1)
                        {
                            format.LineHeight = (int)Math.Min(MaxPixels, Math.Round(px));
                            format.LineSpacing = 0;
                        }
                    }
                }
                if (node.Tag == "pre") format.Preformatted = true;
                if (style.TryGetValue("white-space", out var ws)) format.Preformatted = ws.StartsWith("pre", StringComparison.Ordinal);
                if (node.Tag == "h1" || node.Tag == "h2" || node.Tag == "h3") format.SpaceAfter = 8;
                if (node.Tag is "h1" or "h2" or "h3" or "blockquote" or "pre") format.Block = node.Tag;
                return format;
            }

            // indents of 22 inches at most, as in RTF.
            private const int MaxPixels = 2112;

            // the position of each node in its parent, filled one parent at a time: IndexOf for each line break is quadratic.
            private readonly Dictionary<HtmlNode, int> childIndex = new Dictionary<HtmlNode, int>();

            private int IndexInParent(HtmlNode node)
            {
                if (!childIndex.TryGetValue(node, out int index))
                {
                    var children = node.Parent.Children;
                    for (int i = 0; i < children.Count; i++) childIndex[children[i]] = i;
                    index = childIndex[node];
                }
                return index;
            }

            private bool IsTrailingBreak(HtmlNode node)
            {
                // a final line break inside a block is not displayed by browsers, also when it is inside inline elements.
                for (var parent = node.Parent; parent != null; node = parent, parent = parent.Parent)
                {
                    int index = IndexInParent(node);
                    for (int i = index + 1; i < parent.Children.Count; i++)
                    {
                        var sibling = parent.Children[i];
                        if (sibling.Tag != null || sibling.Text.Trim(' ', '\t', '\r', '\n', '\f').Length > 0) return false;
                    }
                    if (parent.IsBlock || parent.Tag == "#root") return true;
                }
                return false;
            }

            private void Write(HtmlNode node, NTCharFormat format, ParaState paraFormat)
            {
                if (node.Tag == null)
                {
                    para = paraFormat;
                    var text = node.Text;
                    // like a final <br>, browsers don't show a final line feed of preformatted text.
                    if (paraFormat.Preformatted && text.EndsWith("\n", StringComparison.Ordinal) && IsTrailingBreak(node))
                        text = text.Substring(0, text.Length - (text.EndsWith("\r\n", StringComparison.Ordinal) ? 2 : 1));
                    WriteText(text, format, paraFormat.Preformatted);
                    return;
                }
                if (DroppedTags.Contains(node.Tag)) return;

                switch (node.Tag)
                {
                    case "br":
                        if (IsTrailingBreak(node)) return;
                        para = paraFormat;
                        AddRun(NTRichRun.LineBreakChar.ToString(), format);
                        paraHasContent = true;
                        lastTextEndedWithSpace = true;
                        return;

                    case "hr":
                        if (paraHasContent) EndParagraph();
                        if (cellDepth > 0) return;
                        para = new ParaState();
                        StartParagraph();
                        current.Format = current.Format with { Rule = true };
                        EndParagraph();
                        return;

                    case "img":
                        para = paraFormat;
                        WriteImage(node, format);
                        return;

                    case "a":
                        WriteLink(node, format, paraFormat);
                        return;

                    case "table":
                        WriteTable(node, format, paraFormat);
                        return;
                }

                format = ApplyCharacterStyle(node, format);

                if (!node.IsBlock)
                {
                    // inline white-space keeps the tabs and spaces of the text, i.e. the tabs of plain text.
                    var inline = paraFormat;
                    if (ParseStyle(node.Attribute("style")).TryGetValue("white-space", out var ws))
                        inline.Preformatted = ws.StartsWith("pre", StringComparison.Ordinal);
                    foreach (var child in node.Children) Write(child, format, inline);
                    return;
                }

                // block elements end the previous paragraph and start their own.
                if (paraHasContent) EndParagraph();
                else if (current != null && cellDepth == 0) EndParagraph();

                var inner = ApplyParagraphStyle(node, paraFormat);
                if (node.Tag == "ul" || node.Tag == "ol")
                {
                    int start = node.Tag == "ol" && int.TryParse(node.Attribute("start"), out int s) ? s : 1;
                    lists.Push(new ListFrame { Ordered = node.Tag == "ol", Numbering = node.Tag == "ol" ? ListType(node) : NTRichNumbering.Bullet, Start = start });
                    foreach (var child in node.Children) Write(child, format, inner);
                    if (paraHasContent) EndParagraph();
                    lists.Pop();
                    return;
                }
                if (node.Tag == "li" && lists.Count > 0) lists.Peek().PendingMarker = true;

                para = inner;
                foreach (var child in node.Children) Write(child, format, inner);

                if (paraHasContent) EndParagraph();
                else if (current != null && cellDepth == 0) EndParagraph();
                else if (!node.Children.Any(c => c.IsBlock) && (node.Tag != "div" || node.Children.Count > 0))
                {
                    // an empty paragraph keeps its line.
                    para = inner;
                    if (cellDepth == 0) { StartParagraph(); current.MarkFormat = format; EndParagraph(); }
                }
                if (node.Tag == "li" && lists.Count > 0) lists.Peek().PendingMarker = false;
            }

            private void WriteLink(HtmlNode node, NTCharFormat format, ParaState paraFormat)
            {
                var href = SafeUrl(node.Attribute("href"), false);
                if (href == null)
                {
                    foreach (var child in node.Children) Write(child, format, paraFormat);
                    return;
                }
                var linkFormat = ApplyCharacterStyle(node, format) with { Link = href };
                para = paraFormat;
                foreach (var child in node.Children) Write(child, linkFormat, paraFormat);
            }

            private void WriteImage(HtmlNode node, NTCharFormat format)
            {
                var src = node.Attribute("src");
                if (src == null || !SafeImageData.IsMatch(src)) return;
                int comma = src.IndexOf(',');
                byte[] bytes;
                try { bytes = Convert.FromBase64String(src.Substring(comma + 1)); }
                catch (FormatException) { return; }

                var style = ParseStyle(node.Attribute("style"));
                double w = ParseLength(style.TryGetValue("width", out var sw) ? sw : node.Attribute("width"));
                double h = ParseLength(style.TryGetValue("height", out var sh) ? sh : node.Attribute("height"));
                var picture = NTRichPicture.FromData(bytes, double.IsNaN(w) ? 0 : (int)Math.Round(w), double.IsNaN(h) ? 0 : (int)Math.Round(h));
                if (picture == null) return;
                StartParagraph();
                current.Runs.Add(NTRichRun.ForPicture(picture, format with { Link = null }));
                paraHasContent = true;
                lastTextEndedWithSpace = false;
            }

            private void WriteTable(HtmlNode table, NTCharFormat format, ParaState paraFormat)
            {
                var rows = new List<HtmlNode>();
                void CollectRows(HtmlNode parent)
                {
                    foreach (var child in parent.Children)
                    {
                        if (child.Tag == "tr") rows.Add(child);
                        else if (child.Tag == "thead" || child.Tag == "tbody" || child.Tag == "tfoot") CollectRows(child);
                    }
                }
                CollectRows(table);

                if (cellDepth > 0)
                {
                    // nested tables are flattened into lines of tab separated cells.
                    foreach (var row in rows)
                    {
                        bool first = true;
                        foreach (var nested in row.Children.Where(c => c.Tag == "td" || c.Tag == "th"))
                        {
                            if (!first) AddRun("\t", format);
                            first = false;
                            foreach (var child in nested.Children) Write(child, ApplyCharacterStyle(nested, format), paraFormat);
                        }
                        AddRun(NTRichRun.LineBreakChar.ToString(), format);
                    }
                    return;
                }

                if (paraHasContent || current != null) EndParagraph();
                int Span(HtmlNode c) =>
                    int.TryParse(c.Attribute("colspan"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? Math.Max(1, Math.Min(63, n)) : 1;
                var cellRows = rows.Select(r => r.Children.Where(c => c.Tag == "td" || c.Tag == "th").ToList()).Where(c => c.Count > 0).ToList();
                if (cellRows.Count == 0) return;
                int columns = Math.Max(1, cellRows.Select(r => r.Sum(Span)).Max());
                var widths = new int[columns];
                for (int c = 0; c < columns; c++) widths[c] = Math.Max(24, 624 / columns);
                // the widths of the cells of one column (style or attribute), as written by the HTML writer.
                foreach (var cellRow in cellRows)
                {
                    int x = 0;
                    foreach (var node in cellRow)
                    {
                        int span = Span(node);
                        if (span == 1 && x < columns)
                        {
                            var cellStyle = ParseStyle(node.Attribute("style"));
                            double width = ParseLength(cellStyle.TryGetValue("width", out var w) ? w : node.Attribute("width"));
                            if (!double.IsNaN(width) && width >= 8 && !(cellStyle.TryGetValue("width", out var pw) && pw.EndsWith("%", StringComparison.Ordinal)))
                                widths[x] = (int)Math.Min(MaxPixels, Math.Round(width));
                        }
                        x += span;
                    }
                }
                var model = new NTRichTable(widths) { Borders = true };
                for (int r = 0; r < cellRows.Count; r++)
                {
                    int column = 0;
                    var cells = cellRows[r];
                    for (int c = 0; c < cells.Count; c++)
                    {
                        var node = cells[c];
                        int span = Math.Min(Span(node), Math.Max(1, columns - column));
                        cell = new NTRichTableCell(model, r, Math.Min(column, columns - 1), span);
                        var cellPara = ApplyParagraphStyle(node, new ParaState());
                        cellDepth++;
                        para = cellPara;
                        current = null;
                        int cellStart = paragraphs.Count;
                        StartParagraph();
                        paraHasContent = false;
                        var cellFormat = ApplyCharacterStyle(node, format);
                        foreach (var child in node.Children) Write(child, cellFormat, cellPara);
                        if (current != null && (paraHasContent || current.Runs.Count > 0 || paragraphs.Count == cellStart))
                        {
                            // a final line break of the cell is not content.
                            while (current.Runs.Count > 0 && current.Runs[current.Runs.Count - 1].Text == NTRichRun.LineBreakChar.ToString())
                                current.Runs.RemoveAt(current.Runs.Count - 1);
                            current.Changed();
                            paragraphs.Add(current);
                        }
                        else if (paragraphs.Count == cellStart)
                        {
                            para = cellPara;
                            StartParagraph();
                            paragraphs.Add(current);
                        }
                        cellDepth--;
                        current = null;
                        paraHasContent = false;
                        column += span;
                    }
                }
                cell = null;
            }
        }

        #endregion
    }
}
