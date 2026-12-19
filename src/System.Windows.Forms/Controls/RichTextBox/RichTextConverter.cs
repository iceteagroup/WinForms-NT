// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace System.Windows.Forms
{

    /// <summary>
    /// Converts the content of a <see cref="RichTextBox" /> between the document model, sanitized HTML, RTF and plain text.
    /// </summary>
    /// <remarks>
    /// Ported from the Wisej.NET modern RichTextBox (RichTextConverter): the HTML sanitizer and parser, the plain text
    /// writer, the RTF reader (here it fills a <see cref="NTRichDocument" />) and the HTML reader (from the RTF writer of
    /// Wisej, which walks the same tree). The document is written back as RTF and HTML by the writers of
    /// RichTextConverter.Writers.cs.
    /// </remarks>
    internal static partial class RichTextConverter
    {

        #region Methods

        /// <summary>
        /// Returns the HTML fragment with only the supported elements, attributes, styles and addresses.
        /// </summary>
        internal static string Sanitize(string html)
        {
            if (string.IsNullOrEmpty(html)) return "";
            var sb = new StringBuilder(html.Length);
            foreach (var child in HtmlNode.Parse(html).Children) WriteSanitized(child, sb);
            var result = sb.ToString().Trim();
            return IsBlank(result) ? "" : result;
        }

        /// <summary>
        /// Returns the plain text of an HTML fragment: one line for each paragraph, tabs between table cells.
        /// </summary>
        internal static string HtmlToText(string html)
        {
            if (string.IsNullOrEmpty(html)) return "";
            var writer = new TextWriter();
            writer.Write(HtmlNode.Parse(html));
            return writer.ToString();
        }

        /// <summary>
        /// Returns an HTML fragment with one paragraph for each line of the plain text.
        /// </summary>
        internal static string TextToHtml(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            text = RemoveInvalid(text);
            var sb = new StringBuilder();
            foreach (var line in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            {
                sb.Append("<p>");
                if (line.Length == 0) sb.Append("<br>");
                else AppendPreservedText(sb, line);
                sb.Append("</p>");
            }
            return sb.ToString();
        }

        /// <summary>
        /// Reads an RTF document into a document model.
        /// </summary>
        /// <param name="rtf">The document.</param>
        /// <param name="defaultFormat">The character format of text without explicit formatting (the control's font).</param>
        /// <param name="bytes">Whether each character is a byte of the file: unescaped 8-bit characters are then in the document's code page.</param>
        /// <exception cref="ArgumentException">The value is not an RTF document.</exception>
        internal static NTRichDocument RtfToDocument(string rtf, NTCharFormat defaultFormat, bool bytes = false)
        {
            if (string.IsNullOrEmpty(rtf)) return new NTRichDocument(defaultFormat);
            if (!rtf.TrimStart().StartsWith("{\\rtf", StringComparison.Ordinal))
                throw new ArgumentException("The value is not a valid RTF document.", nameof(rtf));
            var reader = new RtfReader(rtf, bytes, defaultFormat);
            reader.Read();
            return reader.ToDocument();
        }

        /// <summary>
        /// Reads an HTML fragment into a document model; the fragment is sanitized first.
        /// </summary>
        internal static NTRichDocument HtmlToDocument(string html, NTCharFormat defaultFormat)
        {
            var reader = new HtmlReader(defaultFormat);
            reader.Write(HtmlNode.Parse(Sanitize(html ?? "")));
            return reader.ToDocument();
        }

        /// <summary>
        /// Returns the sanitized HTML equivalent of an RTF document.
        /// </summary>
        internal static string RtfToHtml(string rtf, bool bytes = false)
        {
            if (string.IsNullOrEmpty(rtf)) return "";
            var format = new NTCharFormat { FontFamily = HtmlDefaultFont, Size = HtmlDefaultPoints };
            return Sanitize(DocumentToHtml(RtfToDocument(rtf, format, bytes)));
        }

        /// <summary>
        /// Returns an RTF document equivalent to an HTML fragment.
        /// </summary>
        internal static string HtmlToRtf(string html)
        {
            var format = new NTCharFormat { FontFamily = HtmlDefaultFont, Size = HtmlDefaultPoints };
            return DocumentToRtf(HtmlToDocument(html, format));
        }

        // the font of HTML text without a font: the default of the Wisej editor.
        internal const string HtmlDefaultFont = "Segoe UI";
        internal const float HtmlDefaultPoints = 12;

        #endregion

        #region Implementation

        private static readonly HashSet<string> VoidTags = new HashSet<string>(StringComparer.Ordinal) {
            "br", "hr", "img", "input", "meta", "link", "col", "wbr", "area", "base", "source", "param", "embed", "track"
        };

        private static readonly HashSet<string> BlockTags = new HashSet<string>(StringComparer.Ordinal) {
            "p", "div", "h1", "h2", "h3", "h4", "h5", "h6", "ul", "ol", "li", "blockquote", "pre", "hr",
            "table", "thead", "tbody", "tfoot", "tr", "td", "th", "caption", "section", "article", "header",
            "footer", "aside", "nav", "address", "figure", "figcaption", "dl", "dt", "dd", "main", "body", "html"
        };

        // block elements the sanitizer doesn't keep: with text of their own they become a <div>.
        private static readonly HashSet<string> WrappedBlockTags = new HashSet<string>(StringComparer.Ordinal) {
            "section", "article", "header", "footer", "aside", "nav", "address", "figure", "figcaption", "dl", "dt", "dd", "main"
        };

        // block elements that close an open paragraph.
        private static readonly HashSet<string> ParagraphClosingTags = new HashSet<string>(StringComparer.Ordinal) {
            "p", "div", "h1", "h2", "h3", "h4", "h5", "h6", "ul", "ol", "li", "blockquote", "pre", "hr", "table",
            "section", "article", "header", "footer", "aside", "nav", "address", "figure", "figcaption", "dl", "dt", "dd", "main"
        };

        // elements a paragraph is not closed through.
        private static readonly HashSet<string> ParagraphScopeTags = new HashSet<string>(StringComparer.Ordinal) {
            "table", "td", "th", "caption", "button", "object", "applet", "marquee", "template"
        };

        // inline elements that browsers open again after a block element closed them.
        private static readonly HashSet<string> FormattingTags = new HashSet<string>(StringComparer.Ordinal) {
            "a", "b", "big", "code", "em", "font", "i", "s", "small", "strike", "strong", "u"
        };

        private static readonly HashSet<string> AllowedTags =new HashSet<string>(StringComparer.Ordinal) {
            "p", "div", "br", "span", "b", "strong", "i", "em", "u", "ins", "s", "strike", "del", "sub", "sup",
            "font", "a", "ul", "ol", "li", "blockquote", "pre", "code", "h1", "h2", "h3", "h4", "h5", "h6", "hr",
            "img", "table", "thead", "tbody", "tfoot", "tr", "td", "th", "caption", "small", "big", "mark"
        };

        private static readonly HashSet<string> DroppedTags = new HashSet<string>(StringComparer.Ordinal) {
            "script", "style", "iframe", "frame", "frameset", "object", "embed", "applet", "noscript", "template",
            "title", "head", "meta", "link", "base", "svg", "math", "form", "input", "button", "select", "option",
            "textarea", "audio", "video", "canvas", "xml"
        };

        private static readonly HashSet<string> RawTextTags = new HashSet<string>(StringComparer.Ordinal) {
            "script", "style", "textarea", "title", "xml"
        };

        private static readonly HashSet<string> AllowedStyles = new HashSet<string>(StringComparer.Ordinal) {
            "color", "background-color", "font-weight", "font-style", "font-size", "font-family", "text-decoration",
            "text-decoration-line", "text-align", "vertical-align", "margin", "margin-left", "margin-right",
            "margin-top", "margin-bottom", "padding", "padding-left", "padding-right", "padding-top", "padding-bottom",
            "text-indent", "line-height", "display", "width", "height", "border", "border-top", "border-right", "border-bottom",
            "border-left", "border-color", "border-width", "border-style", "border-collapse", "list-style-type", "white-space",
            // the longhands the browser's sanitizer writes for pasted borders.
            "border-top-color", "border-top-width", "border-top-style", "border-right-color", "border-right-width",
            "border-right-style", "border-bottom-color", "border-bottom-width", "border-bottom-style", "border-left-color",
            "border-left-width", "border-left-style"
        };

        private static readonly Dictionary<string, string[]> AllowedAttributes = new Dictionary<string, string[]>(StringComparer.Ordinal) {
            { "a", new[] { "href", "target" } },
            { "img", new[] { "src", "alt", "width", "height" } },
            { "td", new[] { "colspan", "rowspan", "width", "align", "valign" } },
            { "th", new[] { "colspan", "rowspan", "width", "align", "valign" } },
            { "ol", new[] { "start", "type" } },
            { "font", new[] { "color", "face", "size" } },
            { "table", new[] { "border", "cellpadding", "cellspacing", "width" } },
            { "p", new[] { "align" } },
            { "div", new[] { "align" } },
            { "h1", new[] { "align" } }, { "h2", new[] { "align" } }, { "h3", new[] { "align" } },
            { "h4", new[] { "align" } }, { "h5", new[] { "align" } }, { "h6", new[] { "align" } }
        };

        private static readonly Regex UnsafeStyleValue = new Regex(@"url\s*\(|expression|javascript|vbscript|behavior|[<>\\@]",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex SafeImageData = new Regex(@"^data:image/(png|jpe?g|gif|webp|bmp);base64,[A-Za-z0-9+/=\s]+$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex Whitespace = new Regex(@"[ \t\r\n\f]+", RegexOptions.CultureInvariant);

        // whether a sanitized fragment shows nothing: no text, picture, rule or table. Non-breaking spaces are shown,
        // and so are preformatted tabs and empty lines after the first (the text "\t" or "\n").
        private static bool IsBlank(string html)
        {
            if (html.IndexOf("<img", StringComparison.Ordinal) >= 0 || html.IndexOf("<hr", StringComparison.Ordinal) >= 0 ||
                html.IndexOf("<table", StringComparison.Ordinal) >= 0 || html.IndexOf("<li", StringComparison.Ordinal) >= 0 ||
                html.IndexOf("&nbsp;", StringComparison.Ordinal) >= 0) return false;
            return HtmlToText(html).Trim(' ').Length == 0;
        }

        #region Character references

        /// <summary>
        /// Decodes the character references of text or of an attribute value like browsers do, and removes the
        /// characters browsers don't keep: NUL (dropped from text, U+FFFD in attributes) and lone surrogates (U+FFFD).
        /// </summary>
        private static string Decode(string text, bool attribute)
        {
            var sb = new StringBuilder(text.Length);
            int i = 0, length = text.Length;
            while (i < length)
            {
                char c = text[i];
                if (c == '&')
                {
                    int end = AppendReference(sb, text, i, attribute);
                    if (end > i) { i = end; continue; }
                }
                else if (c == '\0')
                {
                    if (attribute) sb.Append('�');
                    i++;
                    continue;
                }
                else if (char.IsSurrogate(c))
                {
                    if (char.IsHighSurrogate(c) && i + 1 < length && char.IsLowSurrogate(text[i + 1])) { sb.Append(c).Append(text[i + 1]); i += 2; }
                    else { sb.Append('�'); i++; }
                    continue;
                }
                sb.Append(c);
                i++;
            }
            return sb.ToString();
        }

        /// <summary>
        /// Removes NUL and replaces lone surrogates in plain text.
        /// </summary>
        private static string RemoveInvalid(string text)
        {
            foreach (char c in text)
            {
                if (c == '\0' || char.IsSurrogate(c)) return Decode(text.Replace("&", "&amp;"), false);
            }
            return text;
        }

        // appends the character reference at the position and returns the position after it; or the same position when there is none.
        private static int AppendReference(StringBuilder sb, string text, int start, bool attribute)
        {
            int i = start + 1, length = text.Length;
            if (i < length && text[i] == '#')
            {
                i++;
                bool hex = i < length && (text[i] == 'x' || text[i] == 'X');
                if (hex) i++;
                int digits = i;
                long value = 0;
                for (; i < length; i++)
                {
                    int digit = text[i] >= '0' && text[i] <= '9' ? text[i] - '0' :
                        hex && text[i] >= 'a' && text[i] <= 'f' ? text[i] - 'a' + 10 :
                        hex && text[i] >= 'A' && text[i] <= 'F' ? text[i] - 'A' + 10 : -1;
                    if (digit < 0) break;
                    if (value <= 0x10ffff) value = value * (hex ? 16 : 10) + digit;
                }
                if (i == digits) return start;
                if (i < length && text[i] == ';') i++;
                AppendCodePoint(sb, value);
                return i;
            }

            int nameStart = i;
            while (i < length && i - nameStart < 32 && text[i] < 0x80 && char.IsLetterOrDigit(text[i])) i++;
            if (i == nameStart) return start;
            var name = text.Substring(nameStart, i - nameStart);
            if (i < length && text[i] == ';')
            {
                var value = NamedReference(name);
                if (value != null) { sb.Append(value); return i + 1; }
            }

            // the old entities are decoded also without ";": the longest one the name starts with.
            for (int n = Math.Min(name.Length, 6); n >= 2; n--)
            {
                var legacy = name.Substring(0, n);
                if (!LegacyEntities.Contains(legacy)) continue;
                int after = nameStart + n;
                // in attributes, "&copy=" and "&copyx" stay as they are, so that query strings survive.
                if (attribute && after < length && (char.IsLetterOrDigit(text[after]) || text[after] == '=')) return start;
                sb.Append(NamedReference(legacy));
                return after;
            }
            return start;
        }

        private static void AppendCodePoint(StringBuilder sb, long value)
        {
            if (value == 0 || value > 0x10ffff || (value >= 0xd800 && value <= 0xdfff)) sb.Append('�');
            else if (value >= 0x80 && value <= 0x9f) sb.Append(RtfReader.Windows1252[(int)value - 0x80]);
            else sb.Append(char.ConvertFromUtf32((int)value));
        }

        private static string NamedReference(string name)
        {
            if (MoreEntities.TryGetValue(name, out var value)) return value;
            var reference = "&" + name + ";";
            var decoded = WebUtility.HtmlDecode(reference);
            return decoded != reference ? decoded : null;
        }

        // entities browsers decode without the closing ";".
        private static readonly HashSet<string> LegacyEntities = new HashSet<string>(StringComparer.Ordinal) {
            "AElig", "AMP", "Aacute", "Acirc", "Agrave", "Aring", "Atilde", "Auml", "COPY", "Ccedil", "ETH", "Eacute", "Ecirc",
            "Egrave", "Euml", "GT", "Iacute", "Icirc", "Igrave", "Iuml", "LT", "Ntilde", "Oacute", "Ocirc", "Ograve", "Oslash",
            "Otilde", "Ouml", "QUOT", "REG", "THORN", "Uacute", "Ucirc", "Ugrave", "Uuml", "Yacute", "aacute", "acirc", "acute",
            "aelig", "agrave", "amp", "aring", "atilde", "auml", "brvbar", "ccedil", "cedil", "cent", "copy", "curren", "deg",
            "divide", "eacute", "ecirc", "egrave", "eth", "euml", "frac12", "frac14", "frac34", "gt", "iacute", "icirc", "iexcl",
            "igrave", "iquest", "iuml", "laquo", "lt", "macr", "micro", "middot", "nbsp", "not", "ntilde", "oacute", "ocirc",
            "ograve", "ordf", "ordm", "oslash", "otilde", "ouml", "para", "plusmn", "pound", "quot", "raquo", "reg", "sect", "shy",
            "sup1", "sup2", "sup3", "szlig", "thorn", "times", "uacute", "ucirc", "ugrave", "uml", "uuml", "yacute", "yen", "yuml"
        };

        // common HTML5 entities that WebUtility.HtmlDecode (HTML 4) doesn't know.
        private static readonly Dictionary<string, string> MoreEntities = new Dictionary<string, string>(StringComparer.Ordinal) {
            { "AMP", "&" }, { "COPY", "©" }, { "GT", ">" }, { "LT", "<" }, { "QUOT", "\"" }, { "REG", "®" },
            { "apos", "'" }, { "Tab", "\t" }, { "NewLine", "\n" }, { "colon", ":" }, { "semi", ";" }, { "comma", "," },
            { "period", "." }, { "excl", "!" }, { "quest", "?" }, { "num", "#" }, { "dollar", "$" }, { "percnt", "%" },
            { "ast", "*" }, { "plus", "+" }, { "equals", "=" }, { "sol", "/" }, { "bsol", "\\" }, { "lpar", "(" }, { "rpar", ")" },
            { "lsqb", "[" }, { "rsqb", "]" }, { "lcub", "{" }, { "rcub", "}" }, { "verbar", "|" }, { "vert", "|" }, { "grave", "`" },
            { "Hat", "^" }, { "lowbar", "_" }, { "commat", "@" }, { "hyphen", "‐" }, { "dash", "‐" },
            { "check", "✓" }, { "checkmark", "✓" }, { "cross", "✗" }, { "star", "☆" }, { "starf", "★" },
            { "bigstar", "★" }, { "phone", "☎" }, { "female", "♀" }, { "male", "♂" }, { "hearts", "♥" },
            { "rarrw", "↝" }, { "half", "½" }, { "frac13", "⅓" }, { "frac23", "⅔" }, { "frac15", "⅕" },
            { "frac18", "⅛" }, { "nbsp", " " }, { "ensp", " " }, { "emsp", " " }, { "thinsp", " " },
            { "ZeroWidthSpace", "​" }, { "NonBreakingSpace", " " }, { "centerdot", "·" }, { "bullet", "•" },
            { "nldr", "‥" }, { "mldr", "…" }, { "lsquor", "‚" }, { "rsquor", "’" }, { "ldquor", "„" },
            { "rdquor", "”" }, { "euro", "€" }, { "trade", "™" }, { "TRADE", "™" }, { "copysr", "℗" },
            { "larr", "←" }, { "rarr", "→" }, { "uarr", "↑" }, { "darr", "↓" }, { "harr", "↔" },
            { "LeftArrow", "←" }, { "RightArrow", "→" }, { "UpArrow", "↑" }, { "DownArrow", "↓" }
        };

        #endregion

        // appends text keeping consecutive spaces and tabs visible.
        private static void AppendPreservedText(StringBuilder sb, string text, bool lineStart = true)
        {
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == ' ' && (i == 0 ? lineStart : text[i - 1] == ' ' || text[i - 1] == '\t'))
                    sb.Append("&nbsp;");
                else if (c == '\t')
                    sb.Append("<span style=\"white-space:pre\">\t</span>");
                else
                    AppendEncoded(sb, c);
            }
        }

        private static void AppendEncoded(StringBuilder sb, char c)
        {
            switch (c)
            {
                case '&': sb.Append("&amp;"); break;
                case '<': sb.Append("&lt;"); break;
                case '>': sb.Append("&gt;"); break;
                case '"': sb.Append("&quot;"); break;
                case '\u00a0': sb.Append("&nbsp;"); break;
                default: sb.Append(c); break;
            }
        }

        // a number as RTF and CSS expect it: StringBuilder.Append(int) writes the culture's minus sign (U+2212 in sv-SE).
        private static string Inv(long value) => value.ToString(CultureInfo.InvariantCulture);

        private static string Encode(string text)
        {
            var sb = new StringBuilder(text.Length);
            foreach (char c in text) AppendEncoded(sb, c);
            return sb.ToString();
        }

        /// <summary>
        /// Returns whether the address is the safe address of a hyperlink in the HTML fragment.
        /// </summary>
        internal static bool ContainsLink(string html, string url)
        {
            if (string.IsNullOrEmpty(html) || url == null) return false;
            var pending = new Stack<HtmlNode>();
            pending.Push(HtmlNode.Parse(html));
            while (pending.Count > 0)
            {
                var node = pending.Pop();
                if (node.Tag == "a" && SafeUrl(node.Attribute("href"), false) == url) return true;
                foreach (var child in node.Children) pending.Push(child);
            }
            return false;
        }

        /// <summary>
        /// Returns the address when it is relative or uses a safe scheme; otherwise null.
        /// </summary>
        internal static string SafeUrl(string url, bool image)
        {
            if (url == null) return null;
            url = url.Trim();
            if (url.Length == 0) return null;
            if (image && SafeImageData.IsMatch(url)) return url;

            // remove control characters and spaces browsers ignore inside schemes.
            var probe = new string(url.Where(c => c > ' ').ToArray()).ToLowerInvariant();
            int colon = probe.IndexOf(':');
            int delimiter = probe.IndexOfAny(new[] { '/', '?', '#' });
            if (colon < 0 || (delimiter >= 0 && delimiter < colon)) return url;
            var scheme = probe.Substring(0, colon);
            if (scheme == "http" || scheme == "https") return url;
            if (!image && (scheme == "mailto" || scheme == "tel" || scheme == "ftp")) return url;
            return null;
        }

        private static string SanitizeStyle(string style)
        {
            if (string.IsNullOrEmpty(style)) return null;
            var sb = new StringBuilder();
            foreach (var declaration in style.Split(';'))
            {
                int colon = declaration.IndexOf(':');
                if (colon <= 0) continue;
                var name = declaration.Substring(0, colon).Trim().ToLowerInvariant();
                var value = declaration.Substring(colon + 1).Trim();
                if (!AllowedStyles.Contains(name) || value.Length == 0 || UnsafeStyleValue.IsMatch(value)) continue;

                // display is kept only to hide text (RTF hidden text).
                if (name == "display" && !value.Equals("none", StringComparison.OrdinalIgnoreCase)) continue;
                if (sb.Length > 0) sb.Append(';');
                sb.Append(name).Append(':').Append(value);
            }
            return sb.Length > 0 ? sb.ToString() : null;
        }

        private static void WriteSanitized(HtmlNode node, StringBuilder sb)
        {
            if (node.Tag == null)
            {
                sb.Append(Encode(node.Text));
                return;
            }
            if (DroppedTags.Contains(node.Tag)) return;

            // an image without a safe source is dropped.
            if (node.Tag == "img" && SafeUrl(node.Attribute("src"), true) == null) return;
            if (!AllowedTags.Contains(node.Tag))
            {
                // unknown or structural elements are unwrapped: only their content is kept. A block element with text
                // of its own becomes a <div>, so that its lines don't run into the ones around it.
                bool wrap = WrappedBlockTags.Contains(node.Tag) && node.Children.Any(child => child.Tag == null
                    ? child.Text.Trim(' ', '\t', '\r', '\n', '\f').Length > 0
                    : !BlockTags.Contains(child.Tag) && !DroppedTags.Contains(child.Tag));
                if (wrap) sb.Append("<div>");
                foreach (var child in node.Children) WriteSanitized(child, sb);
                if (wrap) sb.Append("</div>");
                return;
            }

            sb.Append('<').Append(node.Tag);
            var style = SanitizeStyle(node.Attribute("style"));
            if (style != null) sb.Append(" style=\"").Append(Encode(style)).Append('"');
            if (AllowedAttributes.TryGetValue(node.Tag, out var names))
            {
                foreach (var name in names)
                {
                    var value = node.Attribute(name);
                    if (value == null) continue;
                    if (name == "href" || name == "src")
                    {
                        value = SafeUrl(value, name == "src");
                        if (value == null) continue;
                    }
                    else if (name == "target")
                    {
                        if (!string.Equals(value, "_blank", StringComparison.OrdinalIgnoreCase)) continue;
                        value = "_blank";
                    }
                    else if (UnsafeStyleValue.IsMatch(value)) continue;
                    sb.Append(' ').Append(name).Append("=\"").Append(Encode(value)).Append('"');
                }
            }
            if (node.Tag == "a" && string.Equals(node.Attribute("target"), "_blank", StringComparison.OrdinalIgnoreCase)) sb.Append(" rel=\"noopener noreferrer\"");
            sb.Append('>');
            if (VoidTags.Contains(node.Tag)) return;
            if (node.Tag == "pre")
            {
                // the parser drops a line feed right after <pre>: one that is content is written twice.
                var content = new StringBuilder();
                foreach (var child in node.Children) WriteSanitized(child, content);
                if (content.Length > 0 && (content[0] == '\n' || (content[0] == '\r' && content.Length > 1 && content[1] == '\n'))) sb.Append('\n');
                sb.Append(content);
            }
            else
            {
                foreach (var child in node.Children) WriteSanitized(child, sb);
            }
            sb.Append("</").Append(node.Tag).Append('>');
        }

        #region HtmlNode

        /// <summary>
        /// A tolerant HTML tree: elements with lowercase names, attributes and children, and decoded text.
        /// </summary>
        private sealed class HtmlNode
        {
            public string Tag;
            public string Text;
            public HtmlNode Parent;
            public int Depth;
            public readonly List<HtmlNode> Children = new List<HtmlNode>();

            // the deepest nesting of elements kept by the parser.
            private const int MaxDepth = 256;
            public Dictionary<string, string> Attributes;

            public string Attribute(string name) =>
                Attributes != null && Attributes.TryGetValue(name, out var value) ? value : null;

            public bool IsBlock => Tag != null && BlockTags.Contains(Tag);

            public static HtmlNode Parse(string html)
            {
                var root = new HtmlNode { Tag = "#root" };
                var current = root;
                int i = 0, length = html.Length;
                var text = new StringBuilder();

                // formatting elements closed together with a paragraph: like browsers, they are opened
                // again before the next text or inline element.
                var reopen = new List<HtmlNode>();

                void Reopen()
                {
                    foreach (var formatting in reopen)
                    {
                        if (current.Depth >= MaxDepth) break;
                        var clone = new HtmlNode { Tag = formatting.Tag, Attributes = formatting.Attributes, Parent = current, Depth = current.Depth + 1 };
                        current.Children.Add(clone);
                        current = clone;
                    }
                    reopen.Clear();
                }

                void FlushText()
                {
                    if (text.Length == 0) return;
                    Reopen();
                    current.Children.Add(new HtmlNode { Text = Decode(text.ToString(), false), Parent = current });
                    text.Clear();
                }

                while (i < length)
                {
                    char c = html[i];
                    if (c != '<' || i + 1 >= length)
                    {
                        text.Append(c);
                        i++;
                        continue;
                    }

                    char next = html[i + 1];
                    if (html.Length - i >= 4 && string.CompareOrdinal(html, i, "<!--", 0, 4) == 0)
                    {
                        FlushText();
                        i = CommentEnd(html, i);
                        continue;
                    }
                    if (next == '!' || next == '?')
                    {
                        FlushText();
                        int end = html.IndexOf('>', i);
                        i = end < 0 ? length : end + 1;
                        continue;
                    }
                    if (next == '/')
                    {
                        int end = html.IndexOf('>', i);
                        if (end < 0) { text.Append(html, i, length - i); break; }
                        FlushText();
                        var name = ReadName(html, i + 2);
                        i = end + 1;
                        if (name.Length == 0) continue;
                        // like browsers, </br> is a line break.
                        if (name == "br")
                        {
                            Reopen();
                            current.Children.Add(new HtmlNode { Tag = "br", Parent = current, Depth = current.Depth + 1 });
                            continue;
                        }
                        int pending = reopen.FindLastIndex(f => f.Tag == name);
                        if (pending >= 0) { reopen.RemoveAt(pending); continue; }
                        // </p> closes the open paragraph like a block does; without one, it is an empty paragraph (a line break).
                        if (name == "p")
                        {
                            if (!CloseParagraph(ref current, root, reopen) && current.Depth < MaxDepth)
                                current.Children.Add(new HtmlNode { Tag = "p", Parent = current, Depth = current.Depth + 1 });
                            continue;
                        }
                        for (var open = current; open != root; open = open.Parent)
                        {
                            if (open.Tag == name) { current = open.Parent; break; }
                        }
                        continue;
                    }
                    // like browsers, only an ASCII letter starts a tag: "<é" is text.
                    if (!(next >= 'a' && next <= 'z' || next >= 'A' && next <= 'Z'))
                    {
                        text.Append(c);
                        i++;
                        continue;
                    }

                    FlushText();
                    var tag = ReadName(html, i + 1);
                    i += 1 + tag.Length;
                    var attributes = ReadAttributes(html, ref i, out bool selfClosing);
                    CloseImplicit(ref current, root, tag, reopen);
                    if (tag == "table") reopen.Clear();
                    else if (!BlockTags.Contains(tag)) Reopen();

                    // past the maximum depth, start tags are ignored and their content goes to the current element:
                    // this bounds the recursion of the writers and the search for the element closed by an end tag.
                    bool container = !selfClosing && !VoidTags.Contains(tag) && !RawTextTags.Contains(tag);
                    if (container && current.Depth >= MaxDepth) continue;

                    var element = new HtmlNode { Tag = tag, Attributes = attributes, Parent = current, Depth = current.Depth + 1 };
                    current.Children.Add(element);

                    if (RawTextTags.Contains(tag))
                    {
                        int end = html.IndexOf("</" + tag, i, StringComparison.OrdinalIgnoreCase);
                        if (end < 0) end = length;
                        element.Children.Add(new HtmlNode { Text = html.Substring(i, end - i), Parent = element });
                        int close = end < length ? html.IndexOf('>', end) : -1;
                        i = close < 0 ? length : close + 1;
                        continue;
                    }
                    if (!selfClosing && !VoidTags.Contains(tag)) current = element;

                    // a line feed right after <pre> is not content.
                    if (tag == "pre" && !selfClosing)
                    {
                        if (i < length && html[i] == '\n') i++;
                        else if (i + 1 < length && html[i] == '\r' && html[i + 1] == '\n') i += 2;
                    }
                }
                FlushText();
                return root;
            }

            // closes the elements that the new element ends implicitly.
            private static void CloseImplicit(ref HtmlNode current, HtmlNode root, string tag, List<HtmlNode> reopen)
            {
                string[] closes = null, stops = null;
                switch (tag)
                {
                    case "li": CloseItem(ref current, root, ListItemTags); break;
                    case "dt":
                    case "dd": CloseItem(ref current, root, DefinitionTags); break;
                    case "tr": closes = new[] { "tr", "td", "th" }; stops = new[] { "table", "thead", "tbody", "tfoot" }; break;
                    case "td":
                    case "th": closes = new[] { "td", "th" }; stops = new[] { "tr", "table" }; break;
                    case "thead":
                    case "tbody":
                    case "tfoot": closes = new[] { "thead", "tbody", "tfoot", "tr", "td", "th" }; stops = new[] { "table" }; break;
                }
                if (closes != null)
                {
                    for (var open = current; open != root && Array.IndexOf(stops, open.Tag) < 0; open = open.Parent)
                    {
                        if (Array.IndexOf(closes, open.Tag) >= 0) current = open.Parent;
                    }
                }
                if (ParagraphClosingTags.Contains(tag)) CloseParagraph(ref current, root, reopen);
            }

            // a block element closes the open paragraph also through inline or unknown elements, as browsers do;
            // otherwise the block would stay inside the paragraph here and not in the browser.
            private static bool CloseParagraph(ref HtmlNode current, HtmlNode root, List<HtmlNode> reopen)
            {
                for (var open = current; open != root; open = open.Parent)
                {
                    if (ParagraphScopeTags.Contains(open.Tag)) return false;
                    if (open.Tag != "p") continue;
                    int at = reopen.Count;
                    for (var inline = current; inline != open; inline = inline.Parent)
                    {
                        if (FormattingTags.Contains(inline.Tag)) reopen.Insert(at, inline);
                    }
                    LimitReopen(reopen);
                    current = open.Parent;
                    return true;
                }
                return false;
            }

            // like browsers, at most three identical formatting elements are opened again (the "Noah's Ark" clause),
            // and here at most MaxReopen in all: otherwise every paragraph would open all the ones before it again.
            private const int MaxReopen = 12;

            private static void LimitReopen(List<HtmlNode> reopen)
            {
                var counts = new Dictionary<string, int>(StringComparer.Ordinal);
                int kept = 0;
                for (int k = reopen.Count - 1; k >= 0; k--)
                {
                    var key = reopen[k].FormattingKey;
                    counts.TryGetValue(key, out int count);
                    if (count >= 3 || kept >= MaxReopen) reopen.RemoveAt(k);
                    else { counts[key] = count + 1; kept++; }
                }
            }

            // a new list item (or term or definition) closes the open one, unless a block other than div, p or address is in between.
            private static void CloseItem(ref HtmlNode current, HtmlNode root, HashSet<string> items)
            {
                for (var open = current; open != root; open = open.Parent)
                {
                    if (items.Contains(open.Tag)) { current = open.Parent; return; }
                    if (BlockTags.Contains(open.Tag) && open.Tag != "div" && open.Tag != "p" && open.Tag != "address") return;
                }
            }

            private static readonly HashSet<string> ListItemTags = new HashSet<string>(StringComparer.Ordinal) { "li" };
            private static readonly HashSet<string> DefinitionTags = new HashSet<string>(StringComparer.Ordinal) { "dt", "dd" };

            // the tag and attributes of an element, to compare formatting elements.
            public string FormattingKey =>
                formattingKey ??= Tag + (Attributes == null ? "" : string.Concat(Attributes.OrderBy(a => a.Key, StringComparer.Ordinal).Select(a => " " + a.Key + "=" + a.Value)));

            private string formattingKey;

            // the end of a comment: browsers end it at "-->" or "--!>", and "<!-->" and "<!--->" are empty comments.
            private static int CommentEnd(string html, int start)
            {
                int i = start + 4, length = html.Length;
                if (i < length && html[i] == '>') return i + 1;
                if (i + 1 < length && html[i] == '-' && html[i + 1] == '>') return i + 2;
                for (; i + 2 < length; i++)
                {
                    if (html[i] != '-' || html[i + 1] != '-') continue;
                    if (html[i + 2] == '>') return i + 3;
                    if (html[i + 2] == '!' && i + 3 < length && html[i + 3] == '>') return i + 4;
                }
                return length;
            }

            private static string ReadName(string html, int start)
            {
                int i = start;
                while (i < html.Length && (char.IsLetterOrDigit(html[i]) || html[i] == ':' || html[i] == '-' || html[i] == '_')) i++;
                return html.Substring(start, i - start).ToLowerInvariant();
            }

            private static Dictionary<string, string> ReadAttributes(string html, ref int i, out bool selfClosing)
            {
                selfClosing = false;
                var attributes = new Dictionary<string, string>(StringComparer.Ordinal);
                int length = html.Length;
                while (i < length)
                {
                    while (i < length && char.IsWhiteSpace(html[i])) i++;
                    if (i >= length) break;
                    if (html[i] == '>') { i++; break; }
                    if (html[i] == '/') { selfClosing = true; i++; continue; }

                    int start = i;
                    while (i < length && !char.IsWhiteSpace(html[i]) && html[i] != '=' && html[i] != '>' && html[i] != '/') i++;
                    var name = html.Substring(start, i - start).ToLowerInvariant();
                    if (name.Length == 0) { i++; continue; }
                    while (i < length && char.IsWhiteSpace(html[i])) i++;

                    string value = "";
                    if (i < length && html[i] == '=')
                    {
                        i++;
                        while (i < length && char.IsWhiteSpace(html[i])) i++;
                        if (i < length && (html[i] == '"' || html[i] == '\''))
                        {
                            char quote = html[i++];
                            int end = html.IndexOf(quote, i);
                            if (end < 0) end = length;
                            value = html.Substring(i, end - i);
                            i = Math.Min(length, end + 1);
                        }
                        else
                        {
                            start = i;
                            while (i < length && !char.IsWhiteSpace(html[i]) && html[i] != '>') i++;
                            value = html.Substring(start, i - start);
                        }
                    }
                    if (!attributes.ContainsKey(name)) attributes[name] = Decode(value, true);
                }
                return attributes;
            }
        }

        #endregion

        #region Styles

        // reads the declarations of an inline style.
        private static Dictionary<string, string> ParseStyle(string style)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(style)) return map;
            foreach (var declaration in style.Split(';'))
            {
                int colon = declaration.IndexOf(':');
                if (colon <= 0) continue;
                map[declaration.Substring(0, colon).Trim().ToLowerInvariant()] = declaration.Substring(colon + 1).Trim();
            }
            return map;
        }

        private static readonly Dictionary<string, int> NamedColors = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) {
            { "black", 0x000000 }, { "white", 0xffffff }, { "red", 0xff0000 }, { "green", 0x008000 }, { "blue", 0x0000ff },
            { "yellow", 0xffff00 }, { "orange", 0xffa500 }, { "purple", 0x800080 }, { "gray", 0x808080 }, { "grey", 0x808080 },
            { "silver", 0xc0c0c0 }, { "maroon", 0x800000 }, { "navy", 0x000080 }, { "teal", 0x008080 }, { "olive", 0x808000 },
            { "lime", 0x00ff00 }, { "aqua", 0x00ffff }, { "cyan", 0x00ffff }, { "fuchsia", 0xff00ff }, { "magenta", 0xff00ff },
            { "pink", 0xffc0cb }, { "brown", 0xa52a2a }, { "darkgray", 0xa9a9a9 }, { "lightgray", 0xd3d3d3 },
            { "darkred", 0x8b0000 }, { "darkgreen", 0x006400 }, { "darkblue", 0x00008b }, { "gold", 0xffd700 }
        };

        /// <summary>
        /// Reads a CSS color as 0xRRGGBB; -1 when it is missing, transparent or unknown.
        /// </summary>
        /// <summary>
        /// Reads a CSS color (#rgb, #rrggbb, rgb(), a name); null when it is missing, transparent or unknown.
        /// </summary>
        internal static System.Drawing.Color? ParseCssColor(string value)
        {
            int rgb = ParseColor(value);
            return rgb < 0 ? null : System.Drawing.Color.FromArgb(255, (rgb >> 16) & 0xff, (rgb >> 8) & 0xff, rgb & 0xff);
        }

        private static int ParseColor(string value)
        {
            if (string.IsNullOrEmpty(value)) return -1;
            value = value.Trim().ToLowerInvariant();
            if (value.StartsWith("#", StringComparison.Ordinal))
            {
                var hex = value.Substring(1);
                if (hex.Length == 3 || hex.Length == 4)
                    hex = new string(new[] { hex[0], hex[0], hex[1], hex[1], hex[2], hex[2] });
                if (hex.Length == 8) hex = hex.Substring(0, 6);
                return hex.Length == 6 && int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb) ? rgb : -1;
            }
            if (value.StartsWith("rgb", StringComparison.Ordinal))
            {
                int open = value.IndexOf('('), close = value.IndexOf(')');
                if (open < 0 || close < open) return -1;
                var parts = value.Substring(open + 1, close - open - 1).Split(new[] { ',', ' ', '/' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 3) return -1;
                if (parts.Length > 3 && double.TryParse(parts[3].TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out double alpha) && alpha == 0) return -1;
                int result = 0;
                for (int k = 0; k < 3; k++)
                {
                    var part = parts[k];
                    if (!double.TryParse(part.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out double channel)) return -1;
                    if (part.EndsWith("%", StringComparison.Ordinal)) channel = channel * 255 / 100;
                    result = (result << 8) | (int)Math.Max(0, Math.Min(255, Math.Round(channel)));
                }
                return result;
            }
            return NamedColors.TryGetValue(value, out int named) ? named : -1;
        }

        /// <summary>
        /// Reads a CSS length as pixels; NaN when it is missing or relative to an unknown size.
        /// </summary>
        private static double ParseLength(string value, double emBase = 16)
        {
            if (string.IsNullOrEmpty(value)) return double.NaN;
            value = value.Trim().ToLowerInvariant();
            var match = Regex.Match(value, @"^(-?[0-9]*\.?[0-9]+)\s*(px|pt|em|rem|%|in|cm|mm)?$", RegexOptions.CultureInvariant);
            if (!match.Success) return double.NaN;
            double number = double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            switch (match.Groups[2].Value)
            {
                case "pt": return number * 96 / 72;
                case "em":
                case "rem": return number * emBase;
                case "%": return number * emBase / 100;
                case "in": return number * 96;
                case "cm": return number * 96 / 2.54;
                case "mm": return number * 96 / 25.4;
                default: return number;
            }
        }

        // font sizes in points for the size attribute of the font element and the CSS keywords.
        private static readonly double[] FontElementSizes = { 7.5, 10, 12, 13.5, 18, 24, 36 };

        private static double ParseFontSizePoints(string value, double currentPoints)
        {
            if (string.IsNullOrEmpty(value)) return double.NaN;
            switch (value.Trim().ToLowerInvariant())
            {
                case "xx-small": return 7.5;
                case "x-small": return 7.5;
                case "small": return 10;
                case "medium": return 12;
                case "large": return 13.5;
                case "x-large": return 18;
                case "xx-large": return 24;
                case "xxx-large": return 36;
                case "smaller": return currentPoints / 1.2;
                case "larger": return currentPoints * 1.2;
            }
            double px = ParseLength(value, currentPoints * 96 / 72);
            return double.IsNaN(px) ? double.NaN : px * 72 / 96;
        }

        private static string FirstFontFamily(string value)
        {
            if (string.IsNullOrEmpty(value)) return null;
            var name = value.Split(',')[0].Trim().Trim('"', '\'').Trim();
            if (name.Length == 0) return null;
            switch (name.ToLowerInvariant())
            {
                case "serif": return "Times New Roman";
                case "sans-serif": return "Arial";
                case "monospace": return "Courier New";
                case "inherit":
                case "initial":
                case "system-ui": return null;
            }
            return name;
        }

        #endregion

        #region TextWriter

        /// <summary>
        /// Writes the plain text of an HTML tree.
        /// </summary>
        private sealed class TextWriter
        {
            private readonly StringBuilder sb = new StringBuilder();

            // where the text of the current table cell starts: blocks inside a cell don't break the line at its edges.
            private int cellStart = -1;

            public void Write(HtmlNode node) => Write(node, false);

            private void LineBreak()
            {
                TrimTrailingSpace();
                if (sb.Length > 0 && sb.Length != cellStart && sb[sb.Length - 1] != '\n') sb.Append('\n');
            }

            private void TrimTrailingSpace()
            {
                while (sb.Length > 0 && sb[sb.Length - 1] == ' ') sb.Length--;
            }

            private void Write(HtmlNode node, bool preformatted)
            {
                if (node.Tag == null)
                {
                    var text = node.Text;
                    if (!preformatted)
                    {
                        text = Whitespace.Replace(text, " ");
                        if (sb.Length == 0 || sb[sb.Length - 1] == '\n' || sb[sb.Length - 1] == ' ' || sb[sb.Length - 1] == '\t')
                            text = text.TrimStart(' ');
                    }
                    // preformatted spaces are shown also at the end of a line: written like non-breaking spaces, they are not trimmed.
                    else text = text.Replace(' ', ' ');
                    // non-breaking spaces are kept until the end: they are not trimmed like the collapsible spaces.
                    sb.Append(text);
                    return;
                }
                if (DroppedTags.Contains(node.Tag)) return;
                switch (node.Tag)
                {
                    case "br": TrimTrailingSpace(); sb.Append('\n'); return;
                    case "hr": LineBreak(); return;
                    case "img": return;
                }

                bool block = node.IsBlock && node.Tag != "td" && node.Tag != "th";
                if (block) LineBreak();
                if ((node.Tag == "td" || node.Tag == "th") && node.Parent != null && node.Parent.Children.FirstOrDefault(c => c.Tag == "td" || c.Tag == "th") != node)
                {
                    TrimTrailingSpace();
                    sb.Append('\t');
                }

                bool pre = preformatted || node.Tag == "pre" ||
                    (ParseStyle(node.Attribute("style")).TryGetValue("white-space", out var ws) && ws.StartsWith("pre", StringComparison.Ordinal));
                bool cell = node.Tag == "td" || node.Tag == "th";
                int outerCell = cellStart;
                if (cell) cellStart = sb.Length;
                foreach (var child in node.Children) Write(child, pre);
                if (cell)
                {
                    while (sb.Length > cellStart && sb[sb.Length - 1] == '\n') sb.Length--;
                    cellStart = outerCell;
                }
                if (block) LineBreak();
            }

            public override string ToString()
            {
                // every line ends with "\n" except the last one: a final empty line (an empty paragraph, or two line breaks) is kept.
                TrimTrailingSpace();
                if (sb.Length > 0 && sb[sb.Length - 1] == '\n') sb.Length--;
                return sb.Replace(' ', ' ').ToString();
            }
        }

        #endregion

        #endregion

        /// <summary>
        /// Reads the pixel size from the header of a PNG or JPEG picture.
        /// </summary>
        internal static void ImageSize(byte[] bytes, out int width, out int height)
        {
            width = height = 0;
            if (bytes.Length > 24 && bytes[0] == 0x89 && bytes[1] == 0x50)
            {
                width = (bytes[16] << 24) | (bytes[17] << 16) | (bytes[18] << 8) | bytes[19];
                height = (bytes[20] << 24) | (bytes[21] << 16) | (bytes[22] << 8) | bytes[23];
                return;
            }
            if (bytes.Length > 4 && bytes[0] == 0xff && bytes[1] == 0xd8)
            {
                int i = 2;
                while (i + 9 < bytes.Length)
                {
                    if (bytes[i] != 0xff) { i++; continue; }
                    byte marker = bytes[i + 1];
                    int length = (bytes[i + 2] << 8) | bytes[i + 3];
                    if (marker >= 0xc0 && marker <= 0xcf && marker != 0xc4 && marker != 0xc8 && marker != 0xcc)
                    {
                        height = (bytes[i + 5] << 8) | bytes[i + 6];
                        width = (bytes[i + 7] << 8) | bytes[i + 8];
                        return;
                    }
                    i += 2 + length;
                }
            }
        }
    }
}
