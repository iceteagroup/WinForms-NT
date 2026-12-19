// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace System.Windows.Forms
{
    internal static partial class RichTextConverter
    {
        #region RtfReader

        /// <summary>
        /// Reads an RTF document into paragraphs of formatted runs, then into a document model.
        /// </summary>
        private sealed class RtfReader
        {
            private enum Destination { Normal, Skip, FontTable, ColorTable, FieldInstruction, Picture, ListText, Object, Numbering }

            private sealed class FieldInfo
            {
                public readonly StringBuilder Instruction = new StringBuilder();
            }

            private sealed class PictureInfo
            {
                public string Type;
                public int Width, Height, GoalWidth, GoalHeight, ScaleX = 100, ScaleY = 100;
                public readonly StringBuilder Hex = new StringBuilder();
            }

            private struct State
            {
                public Destination Destination;
                public bool Bold, Italic, Underline, Strike, Super, Sub, Hidden, Deleted, Protected;
                // the styles of the stylesheet (\s, \cs).
                public int ParaStyle, CharStyle;
                // a document-level destination kept as read (written back by the RTF writer).
                public bool Preserve;
                public string PreserveKeyword;
                public int Font, HalfPoints, Color, Back;
                // the baseline offset in half-points (\up, \dn).
                public int UpDown;
                public int SkipCount;
                public FieldInfo Field;
                public string Link;
                public PictureInfo Picture;
                // paragraph formatting.
                public string Align;
                public int LeftIndent, FirstIndent, ListLevel;
                public bool InTable, IsList, HasListLevel;
                // a paragraph border: an empty paragraph with one is a horizontal rule.
                public bool Rule;
                public int RightIndent, SpaceBefore, SpaceAfter, LineSpacing;
                public bool LineMultiple, Rtl;
                public int[] Tabs;
                // the paragraph numbering of \pn (RTF 1.0 lists, written by RichEdit).
                public NTRichNumbering PnNumbering;
                public int PnStart;
            }

            private sealed class Run
            {
                public string Text;
                public State Format;
                public bool LineBreak;
                public NTRichPicture Picture;
            }

            private sealed class Paragraph
            {
                public readonly List<Run> Runs = new List<Run>();
                public State Format;
                public string ListMarker;
                public bool CellEnd, RowEnd;
                // in a table: 1 for the first of merged cells (spanning ColSpan cells), 2 for the cells merged into it.
                public int Merge, ColSpan;
                // the right edges of the cells of the row (\cellx, twips).
                public List<int> CellX;
                // the character format at the paragraph mark.
                public State MarkState;
            }

            private readonly string rtf;
            private int position;
            private State state;
            private readonly Stack<State> stack = new Stack<State>();
            private readonly Dictionary<int, string> fontNames = new Dictionary<int, string>();
            private readonly Dictionary<int, int> fontCharsets = new Dictionary<int, int>();
            private readonly List<int> colorTable = new List<int>();
            private int colorRed, colorGreen, colorBlue;
            private bool colorHasValue;
            private int fontTableIndex = -1;
            private readonly StringBuilder fontName = new StringBuilder();
            private int codePage = 1252;
            private int defaultFont;
            private int pendingSkip;
            private readonly List<byte> pendingBytes = new List<byte>();
            private readonly List<Paragraph> paragraphs = new List<Paragraph>();
            private Paragraph current = new Paragraph();
            private readonly StringBuilder listText = new StringBuilder();
            private readonly StringBuilder text = new StringBuilder();

            // the position of the '{' of each open group, and the destinations kept for the round trip.
            private readonly Stack<int> groupStarts = new Stack<int>();
            private readonly List<(string Keyword, string Rtf)> preserved = new List<(string Keyword, string Rtf)>();
            private string styleSheet;

#if NETCOREAPP
            // enables the Windows code pages of RTF documents (Cyrillic, Central European, Asian, ...).
            static RtfReader() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
#endif

            // whether the characters are the bytes of a file (LoadFile) or text (the Rtf property).
            private readonly bool rawBytes;

            // the format of text without explicit formatting: the control's font.
            private readonly NTCharFormat defaultFormat;
            private readonly int defaultHalfPoints;

            public RtfReader(string rtf, bool rawBytes, NTCharFormat defaultFormat)
            {
                this.rtf = rtf;
                this.rawBytes = rawBytes;
                this.defaultFormat = defaultFormat;
                defaultHalfPoints = Math.Max(2, (int)Math.Round(defaultFormat.Size * 2));
                state.Font = -1;
                state.HalfPoints = defaultHalfPoints;
                state.SkipCount = 1;
            }

            public void Read()
            {
                int length = rtf.Length;

                // whitespace before the document is not content.
                while (position < length && char.IsWhiteSpace(rtf[position])) position++;
                while (position < length)
                {
                    char c = rtf[position];
                    switch (c)
                    {
                        case '{':
                            FlushBytes();
                            groupStarts.Push(position);
                            position++;
                            stack.Push(state);
                            pendingSkip = 0;
                            break;

                        case '}':
                            FlushBytes();
                            position++;
                            EndGroup();
                            // the document ends with its group: what follows (an extra brace, spaces) is not content.
                            if (stack.Count == 0) position = length;
                            break;

                        case '\\':
                            ReadControl();
                            break;

                        case '\r':
                        case '\n':
                            position++;
                            break;

                        default:
                            position++;
                            if (pendingSkip > 0) { FlushBytes(); pendingSkip--; break; }
                            // unescaped 8-bit characters are in the document's code page, like \'xx: always for bytes read
                            // from a file, and for 0x80-0x9f in text, where they would otherwise be control characters.
                            if (c >= 0x80 && c <= 0xff && (rawBytes || c <= 0x9f)) { pendingBytes.Add((byte)c); break; }
                            FlushBytes();
                            AddChar(c);
                            break;
                    }
                }
                FlushBytes();
                FlushText();
                if (current.Runs.Count > 0) EndParagraph();
            }

            private void EndGroup()
            {
                var closing = state;
                FlushText();
                int groupStart = groupStarts.Count > 0 ? groupStarts.Pop() : 0;
                if (stack.Count == 0) return;
                state = stack.Pop();
                pendingSkip = 0;
                if (closing.Preserve && !state.Preserve)
                {
                    // the whole group, as read.
                    var group = rtf.Substring(groupStart, position - groupStart);
                    if (closing.PreserveKeyword == "stylesheet") styleSheet ??= group;
                    else preserved.Add((closing.PreserveKeyword, group));
                }

                switch (closing.Destination)
                {
                    case Destination.FontTable:
                        if (state.Destination != Destination.FontTable) break;
                        StoreFontName();
                        break;
                    case Destination.Picture:
                        if (state.Destination != Destination.Picture && closing.Picture != null) AddPicture(closing.Picture, closing);
                        break;
                    case Destination.Numbering:
                        // the numbering applies to the paragraph, outside the group.
                        if (state.Destination != Destination.Numbering)
                        {
                            state.PnNumbering = closing.PnNumbering;
                            state.PnStart = closing.PnStart;
                            state.IsList = true;
                        }
                        break;
                }
            }

            private void StoreFontName()
            {
                if (fontTableIndex < 0) return;
                var name = fontName.ToString().Trim().TrimEnd(';').Trim();
                if (name.Length > 0 && !fontNames.ContainsKey(fontTableIndex)) fontNames[fontTableIndex] = name;
                fontName.Clear();
            }

            private void ReadControl()
            {
                int length = rtf.Length;
                position++;
                if (position >= length) return;
                char c = rtf[position];

                if (!char.IsLetter(c))
                {
                    position++;
                    switch (c)
                    {
                        case '\'':
                            if (position + 2 <= length && int.TryParse(rtf.Substring(position, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int value))
                            {
                                position += 2;
                                if (pendingSkip > 0) { pendingSkip--; break; }
                                if (state.Destination == Destination.Picture) break;
                                pendingBytes.Add((byte)value);
                            }
                            break;
                        case '\\':
                        case '{':
                        case '}':
                            FlushBytes();
                            if (pendingSkip > 0) { pendingSkip--; break; }
                            AddChar(c);
                            break;
                        case '~':
                            FlushBytes();
                            AddChar('\u00a0');
                            break;
                        case '_':
                            FlushBytes();
                            AddChar('\u2011');
                            break;
                        case '*':
                            FlushBytes();
                            ignorableDestination = true;
                            break;
                        case '\r':
                        case '\n':
                            FlushBytes();
                            ParagraphBreak();
                            break;
                    }
                    return;
                }

                FlushBytes();
                int start = position;
                while (position < length && char.IsLetter(rtf[position])) position++;
                var word = rtf.Substring(start, position - start);
                bool hasParam = false;
                int param = 0;
                if (position < length && (rtf[position] == '-' || char.IsDigit(rtf[position])))
                {
                    int numberStart = position;
                    position++;
                    while (position < length && char.IsDigit(rtf[position])) position++;
                    hasParam = int.TryParse(rtf.Substring(numberStart, position - numberStart), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out param);
                }
                if (position < length && rtf[position] == ' ') position++;

                bool ignorable = ignorableDestination;
                ignorableDestination = false;

                if (word == "bin")
                {
                    // binary data is skipped.
                    position = Math.Min(length, position + Math.Max(0, param));
                    return;
                }
                if (pendingSkip > 0 && word != "u") { pendingSkip--; return; }
                Control(word, hasParam, param, ignorable);
            }

            private bool ignorableDestination;

            private void Control(string word, bool hasParam, int param, bool ignorable)
            {
                // nothing inside a skipped group is content: a field result or a picture in a header would otherwise show in the text.
                // \nestrow is written inside the skipped {\*\nesttableprops}: it still ends a row of the nested table.
                if (state.Destination == Destination.Skip)
                {
                    if (word == "nestrow" && stack.Count > 0 && stack.Peek().Destination == Destination.Normal) { FlushText(); nested = NestedBreak.Line; }
                    return;
                }

                bool on = !hasParam || param != 0;
                switch (word)
                {
                    // document.
                    case "ansicpg": codePage = param; return;
                    case "deff": defaultFont = param; return;
                    case "uc": state.SkipCount = Math.Max(0, param); return;
                    case "u":
                        AddChar((char)(param < 0 ? param + 65536 : param));
                        pendingSkip = state.SkipCount;
                        return;

                    // destinations.
                    case "fonttbl": state.Destination = Destination.FontTable; return;
                    case "colortbl": state.Destination = Destination.ColorTable; colorHasValue = false; return;
                    case "fldinst":
                        FlushText();
                        state.Destination = Destination.FieldInstruction;
                        return;
                    case "fldrslt":
                        FlushText();
                        state.Destination = Destination.Normal;
                        if (state.Field != null) state.Link = ParseHyperlink(state.Field.Instruction.ToString());
                        return;
                    case "field":
                        state.Field = new FieldInfo();
                        return;
                    case "pict":
                        FlushText();
                        state.Destination = Destination.Picture;
                        state.Picture = new PictureInfo();
                        return;
                    case "listtext":
                    case "pntext":
                        FlushText();
                        state.Destination = Destination.ListText;
                        listText.Clear();
                        current.Format.IsList = true;
                        state.IsList = true;
                        return;
                    case "shppict":
                        return;
                    // an embedded object shows its result, the picture or text its program last displayed.
                    case "object":
                        FlushText();
                        state.Destination = Destination.Object;
                        return;
                    case "result":
                        if (state.Destination == Destination.Object) state.Destination = Destination.Normal;
                        return;
                    // the stylesheet, the information group, headers and footers are kept for the round trip.
                    case "stylesheet":
                    case "info":
                    case "header":
                    case "headerl":
                    case "headerr":
                    case "headerf":
                    case "footer":
                    case "footerl":
                    case "footerr":
                    case "footerf":
                        PreserveGroup(word);
                        return;
                    case "nonshppict":
                    case "footnote":
                    case "annotation":
                    case "listtable":
                    case "listoverridetable":
                    case "rsidtbl":
                    case "generator":
                    case "xmlnstbl":
                    case "themedata":
                    case "colorschememapping":
                    case "latentstyles":
                    case "datastore":
                    case "pnseclvl":
                    case "panose":
                    case "falt":
                    case "fname":
                    case "bkmkstart":
                    case "bkmkend":
                        state.Destination = Destination.Skip;
                        return;
                    case "pn":
                        state.Destination = Destination.Numbering;
                        state.PnNumbering = NTRichNumbering.Decimal;
                        state.PnStart = 1;
                        return;
                }

                if (ignorable)
                {
                    // an unknown destination in the header of the document (before the text) is kept for the round trip.
                    if (paragraphs.Count == 0 && current.Runs.Count == 0 && text.Length == 0 && !preserved.Any(p => p.Keyword == word)) PreserveGroup(word);
                    state.Destination = Destination.Skip;
                    return;
                }

                switch (state.Destination)
                {
                    case Destination.FontTable:
                        if (word == "f") { StoreFontName(); fontTableIndex = param; fontName.Clear(); }
                        else if (word == "fcharset" && fontTableIndex >= 0) fontCharsets[fontTableIndex] = param;
                        return;
                    case Destination.ColorTable:
                        if (word == "red") { colorRed = param; colorHasValue = true; }
                        else if (word == "green") { colorGreen = param; colorHasValue = true; }
                        else if (word == "blue") { colorBlue = param; colorHasValue = true; }
                        return;
                    case Destination.Picture:
                        var picture = state.Picture;
                        switch (word)
                        {
                            case "pngblip": picture.Type = "png"; break;
                            case "jpegblip": picture.Type = "jpeg"; break;
                            case "picw": picture.Width = param; break;
                            case "pich": picture.Height = param; break;
                            case "picwgoal": picture.GoalWidth = param; break;
                            case "pichgoal": picture.GoalHeight = param; break;
                            case "picscalex": picture.ScaleX = param; break;
                            case "picscaley": picture.ScaleY = param; break;
                        }
                        return;
                    case Destination.FieldInstruction:
                        // a switch written unescaped (\l instead of \\l) is kept for the field.
                        if (word == "l") state.Field?.Instruction.Append(@" \l ");
                        return;
                    case Destination.Numbering:
                        switch (word)
                        {
                            case "pnlvlblt": state.PnNumbering = NTRichNumbering.Bullet; break;
                            case "pndec": state.PnNumbering = NTRichNumbering.Decimal; break;
                            case "pnlcltr": state.PnNumbering = NTRichNumbering.LowerAlpha; break;
                            case "pnucltr": state.PnNumbering = NTRichNumbering.UpperAlpha; break;
                            case "pnlcrm": state.PnNumbering = NTRichNumbering.LowerRoman; break;
                            case "pnucrm": state.PnNumbering = NTRichNumbering.UpperRoman; break;
                            case "pnstart": state.PnStart = param; break;
                        }
                        return;
                    case Destination.Skip:
                    case Destination.ListText:
                    case Destination.Object:
                        return;
                }

                switch (word)
                {
                    // characters.
                    case "par":
                    case "sect":
                    case "page":
                        ParagraphBreak();
                        return;
                    case "line":
                        FlushText();
                        if (state.Destination == Destination.Normal) current.Runs.Add(new Run { LineBreak = true, Format = state });
                        return;
                    case "tab": AddChar('\t'); return;
                    case "emdash": AddChar('\u2014'); return;
                    case "endash": AddChar('\u2013'); return;
                    case "bullet": AddChar('\u2022'); return;
                    case "lquote": AddChar('\u2018'); return;
                    case "rquote": AddChar('\u2019'); return;
                    case "ldblquote": AddChar('\u201c'); return;
                    case "rdblquote": AddChar('\u201d'); return;
                    case "emspace": AddChar('\u2003'); return;
                    case "enspace": AddChar('\u2002'); return;
                    case "qmspace": AddChar('\u2005'); return;
                    case "zwj": AddChar('\u200d'); return;
                    case "zwnj": AddChar('\u200c'); return;
                    case "ltrmark": AddChar('\u200e'); return;
                    case "rtlmark": AddChar('\u200f'); return;
                    case "cell":
                        FlushText();
                        nested = NestedBreak.None;
                        current.Format.InTable = true;
                        current.CellEnd = true;
                        EndParagraph();
                        cellIndex++;
                        return;
                    case "row":
                        FlushText();
                        nested = NestedBreak.None;
                        if (current.Runs.Count > 0) EndParagraph();
                        if (paragraphs.Count > 0) paragraphs[paragraphs.Count - 1].RowEnd = true;
                        cellIndex = 0;
                        return;
                    // a nested table is written into its cell: a tab between its cells, a line for each of its rows.
                    case "nestcell":
                        FlushText();
                        nested = NestedBreak.Tab;
                        return;
                    case "nestrow":
                        FlushText();
                        nested = NestedBreak.Line;
                        return;

                    // the cells of the row: merged cells are joined.
                    case "trowd": rowMerges = new List<int>(); rowCellX = new List<int>(); pendingMerge = 0; return;
                    case "clmgf": pendingMerge = 1; return;
                    case "clmrg": pendingMerge = 2; return;
                    case "cellx":
                        if (rowMerges == null) rowMerges = new List<int>();
                        rowMerges.Add(pendingMerge);
                        pendingMerge = 0;
                        if (rowCellX == null) rowCellX = new List<int>();
                        rowCellX.Add(param);
                        return;

                    // character formatting.
                    case "plain":
                        FlushText();
                        state.Bold = state.Italic = state.Underline = state.Strike = state.Super = state.Sub = state.Hidden = state.Deleted = state.Protected = false;
                        state.CharStyle = 0;
                        state.Font = -1;
                        state.HalfPoints = defaultHalfPoints;
                        state.Color = state.Back = state.UpDown = 0;
                        return;
                    case "protect": FlushText(); state.Protected = on; return;
                    case "up": FlushText(); state.UpDown = hasParam ? param : 6; return;
                    case "dn": FlushText(); state.UpDown = -(hasParam ? param : 6); return;
                    case "b": FlushText(); state.Bold = on; return;
                    case "i": FlushText(); state.Italic = on; return;
                    case "ul":
                    case "uld":
                    case "uldash":
                    case "uldb":
                    case "ulth":
                    case "ulw":
                    case "ulwave":
                        FlushText(); state.Underline = on; return;
                    case "ulnone": FlushText(); state.Underline = false; return;
                    case "strike":
                    case "striked": FlushText(); state.Strike = on; return;
                    case "super": FlushText(); state.Super = on; state.Sub = false; return;
                    case "sub": FlushText(); state.Sub = on; state.Super = false; return;
                    case "nosupersub": FlushText(); state.Super = state.Sub = false; return;
                    // hidden text is kept (in the text, not displayed); deletions tracked as revisions are dropped.
                    case "v": FlushText(); state.Hidden = on; return;
                    case "deleted": FlushText(); state.Deleted = on; return;
                    case "cs": FlushText(); state.CharStyle = Math.Max(0, param); return;
                    case "s": state.ParaStyle = Math.Max(0, param); return;
                    case "f": FlushText(); state.Font = param; return;
                    case "fs": FlushText(); state.HalfPoints = hasParam && param > 0 ? Math.Min(MaxHalfPoints, param) : defaultHalfPoints; return;
                    case "cf": FlushText(); state.Color = param; return;
                    case "highlight":
                    case "cb":
                    case "chcbpat": FlushText(); state.Back = param; return;

                    // paragraph formatting.
                    case "pard":
                        FlushText();
                        state.Align = null;
                        state.LeftIndent = state.FirstIndent = state.ListLevel = 0;
                        state.InTable = state.IsList = state.HasListLevel = state.Rule = false;
                        state.RightIndent = state.SpaceBefore = state.SpaceAfter = state.LineSpacing = 0;
                        state.LineMultiple = state.Rtl = false;
                        state.Tabs = null;
                        state.PnNumbering = NTRichNumbering.None;
                        state.PnStart = 0;
                        state.ParaStyle = 0;
                        return;
                    case "ri": state.RightIndent = Math.Max(-MaxTwips, Math.Min(MaxTwips, param)); return;
                    case "sb": state.SpaceBefore = Math.Max(0, Math.Min(MaxTwips, param)); return;
                    case "sa": state.SpaceAfter = Math.Max(0, Math.Min(MaxTwips, param)); return;
                    case "sl": state.LineSpacing = Math.Max(-MaxTwips, Math.Min(MaxTwips, param)); return;
                    case "slmult": state.LineMultiple = on; return;
                    case "rtlpar": state.Rtl = true; return;
                    case "ltrpar": state.Rtl = false; return;
                    case "tx":
                        if (param > 0 && param <= MaxTwips && (state.Tabs == null || state.Tabs.Length < 32))
                            state.Tabs = (state.Tabs ?? Array.Empty<int>()).Append(param).Distinct().OrderBy(t => t).ToArray();
                        return;
                    case "brdrt":
                    case "brdrb": state.Rule = true; return;
                    case "ql": state.Align = null; return;
                    case "qc": state.Align = "center"; return;
                    case "qr": state.Align = "right"; return;
                    case "qj": state.Align = "justify"; return;
                    case "li": state.LeftIndent = Math.Max(-MaxTwips, Math.Min(MaxTwips, param)); return;
                    case "fi": state.FirstIndent = Math.Max(-MaxTwips, Math.Min(MaxTwips, param)); return;
                    case "intbl": state.InTable = true; return;
                    case "ilvl": state.ListLevel = param; state.HasListLevel = true; return;
                    case "ls": state.IsList = true; return;
                }
            }

            // keeps the group being read when it is a destination of the document, and skips its content.
            private void PreserveGroup(string word)
            {
                bool documentLevel = stack.Count == 2 && state.Destination == Destination.Normal && !state.Preserve;
                state.Destination = Destination.Skip;
                if (!documentLevel) return;
                state.Preserve = true;
                state.PreserveKeyword = word;
            }

            private static string ParseHyperlink(string instruction)
            {
                // HYPERLINK "address" \l "bookmark": either part can be missing; a bookmark is the fragment of the address.
                const RegexOptions options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
                var match = Regex.Match(instruction, @"HYPERLINK\s+""([^""]*)""", options);
                if (!match.Success) match = Regex.Match(instruction, @"HYPERLINK\s+([^\s\\""]\S*)", options);
                var address = match.Success ? match.Groups[1].Value : "";
                var bookmark = Regex.Match(instruction, @"\\l\s+""([^""]*)""", options);
                if (bookmark.Success && bookmark.Groups[1].Value.Length > 0) address += "#" + bookmark.Groups[1].Value;
                return address.Length > 0 ? address : null;
            }

            private Encoding CurrentEncoding()
            {
                int page = codePage;
                // in the font table, the name is in the charset of the font being defined.
                int font = state.Destination == Destination.FontTable && fontTableIndex >= 0 ? fontTableIndex :
                    state.Font >= 0 ? state.Font : defaultFont;
                if (fontCharsets.TryGetValue(font, out int charset))
                {
                    switch (charset)
                    {
                        case 2: return null; // symbol
                        case 128: page = 932; break;
                        case 129: page = 949; break;
                        case 134: page = 936; break;
                        case 136: page = 950; break;
                        case 161: page = 1253; break;
                        case 162: page = 1254; break;
                        case 163: page = 1258; break;
                        case 177: page = 1255; break;
                        case 178: page = 1256; break;
                        case 186: page = 1257; break;
                        case 204: page = 1251; break;
                        case 222: page = 874; break;
                        case 238: page = 1250; break;
                    }
                }
                try { return Encoding.GetEncoding(page); }
                catch (ArgumentException) { return null; }
                catch (NotSupportedException) { return null; }
            }

            private const int MaxListLevel = 8;

            // the limits of RTF: font sizes of 1-1638 points, indents of 22 inches; pictures are kept up to 32,767 pixels.
            private const int MaxHalfPoints = 3276;
            private const int MaxTwips = 31680;
            private const int MaxPicturePixels = 32767;

            // the characters 0x80 to 0x9f of the Windows-1252 code page.
            internal const string Windows1252 = "\u20ac\u0081\u201a\u0192\u201e\u2026\u2020\u2021\u02c6\u2030\u0160\u2039\u0152\u008d\u017d\u008f" +
                "\u0090\u2018\u2019\u201c\u201d\u2022\u2013\u2014\u02dc\u2122\u0161\u203a\u0153\u009d\u017e\u0178";

            private void FlushBytes()
            {
                if (pendingBytes.Count == 0) return;
                var bytes = pendingBytes.ToArray();
                pendingBytes.Clear();
                var encoding = CurrentEncoding();
                string decoded;
                if (encoding != null) decoded = encoding.GetString(bytes);
                else
                {
                    var chars = new char[bytes.Length];
                    for (int i = 0; i < bytes.Length; i++)
                    {
                        byte b = bytes[i];
                        chars[i] = b >= 0x80 && b <= 0x9f ? Windows1252[b - 0x80] : (char)b;
                        if (b == 0xb7 && fontCharsets.TryGetValue(state.Font, out int cs) && cs == 2) chars[i] = '\u2022';
                    }
                    decoded = new string(chars);
                }
                foreach (char c in decoded) AddChar(c);
            }

            private void AddChar(char c)
            {
                switch (state.Destination)
                {
                    case Destination.Normal:
                        if (state.Deleted) return;
                        ApplyNestedBreak();
                        text.Append(c);
                        return;
                    case Destination.FontTable:
                        if (c == ';') StoreFontName();
                        else fontName.Append(c);
                        return;
                    case Destination.ColorTable:
                        if (c == ';')
                        {
                            colorTable.Add(colorHasValue ? (colorRed << 16) | (colorGreen << 8) | colorBlue : -1);
                            colorRed = colorGreen = colorBlue = 0;
                            colorHasValue = false;
                        }
                        return;
                    case Destination.FieldInstruction:
                        state.Field?.Instruction.Append(c);
                        return;
                    case Destination.Picture:
                        if (Uri.IsHexDigit(c)) state.Picture.Hex.Append(c);
                        return;
                    case Destination.ListText:
                        listText.Append(c);
                        return;
                }
            }

            private enum NestedBreak { None, Tab, Line }

            // what separates the next text in a cell from the cell of a nested table before it.
            private NestedBreak nested;

            // the cell definitions of the current row (0, or 1 and 2 for the first and the next merged cells) and the cell being read.
            private List<int> rowMerges;
            private List<int> rowCellX;
            private int pendingMerge, cellIndex;

            private void ApplyNestedBreak()
            {
                if (nested == NestedBreak.None) return;
                var kind = nested;
                nested = NestedBreak.None;
                if (kind == NestedBreak.Tab) text.Append('\t');
                else ParagraphBreak();
            }

            private void FlushText()
            {
                if (text.Length == 0) return;
                current.Runs.Add(new Run { Text = text.ToString(), Format = state });
                text.Clear();
            }

            private void ParagraphBreak()
            {
                FlushText();
                EndParagraph();
            }

            private void EndParagraph()
            {
                var paragraph = current;
                paragraph.Format.Align = state.Align;
                paragraph.Format.LeftIndent = state.LeftIndent;
                paragraph.Format.FirstIndent = state.FirstIndent;
                paragraph.Format.ListLevel = state.ListLevel;
                paragraph.Format.HasListLevel = state.HasListLevel;
                paragraph.Format.Rule = state.Rule;
                paragraph.Format.RightIndent = state.RightIndent;
                paragraph.Format.SpaceBefore = state.SpaceBefore;
                paragraph.Format.SpaceAfter = state.SpaceAfter;
                paragraph.Format.LineSpacing = state.LineSpacing;
                paragraph.Format.LineMultiple = state.LineMultiple;
                paragraph.Format.Rtl = state.Rtl;
                paragraph.Format.Tabs = state.Tabs;
                paragraph.Format.PnNumbering = state.PnNumbering;
                paragraph.Format.PnStart = state.PnStart;
                paragraph.Format.ParaStyle = state.ParaStyle;
                paragraph.MarkState = state;
                if (state.PnNumbering != NTRichNumbering.None) paragraph.Format.IsList = true;
                paragraph.Format.InTable = paragraph.Format.InTable || state.InTable;
                paragraph.Format.IsList = paragraph.Format.IsList || (state.IsList && listText.Length > 0);
                if (paragraph.Format.IsList) paragraph.ListMarker = listText.ToString().Trim();
                listText.Clear();
                if (paragraph.Format.InTable && rowMerges != null && cellIndex < rowMerges.Count) paragraph.Merge = rowMerges[cellIndex];
                if (paragraph.Format.InTable) paragraph.CellX = rowCellX;
                if (paragraph.Merge == 1)
                {
                    paragraph.ColSpan = 1;
                    for (int k = cellIndex + 1; k < rowMerges.Count && rowMerges[k] == 2; k++) paragraph.ColSpan++;
                }
                paragraphs.Add(paragraph);
                current = new Paragraph();
            }

            private void AddPicture(PictureInfo picture, State format)
            {
                if (picture.Type == null || picture.Hex.Length < 2 || state.Destination != Destination.Normal) return;
                var hex = picture.Hex.ToString();
                var bytes = new byte[hex.Length / 2];
                for (int i = 0; i < bytes.Length; i++)
                    bytes[i] = (byte)((HexValue(hex[i * 2]) << 4) | HexValue(hex[i * 2 + 1]));

                double width = picture.GoalWidth > 0 ? picture.GoalWidth / 15.0 : picture.Width;
                double height = picture.GoalHeight > 0 ? picture.GoalHeight / 15.0 : picture.Height;
                // pictures larger than the limit (or with negative sizes) keep the size of the picture itself.
                width = width * picture.ScaleX / 100;
                height = height * picture.ScaleY / 100;
                if (!(width > 0 && width <= MaxPicturePixels && height > 0 && height <= MaxPicturePixels)) width = height = 0;
                ApplyNestedBreak();
                FlushText();
                var model = NTRichPicture.FromData(bytes, (int)Math.Round(width), (int)Math.Round(height));
                if (model == null) return;
                current.Runs.Add(new Run { Picture = model, Format = format });
            }

            private static int HexValue(char c) => c <= '9' ? c - '0' : (c | 0x20) - 'a' + 10;


            private Color ColorOf(int index)
            {
                // index 0 is the automatic color.
                if (index <= 0 || index >= colorTable.Count) return Color.Empty;
                int rgb = colorTable[index];
                if (rgb < 0) return Color.Empty;
                return Color.FromArgb(255, (rgb >> 16) & 0xff, (rgb >> 8) & 0xff, rgb & 0xff);
            }

            private static int Pixels(int twips) => (int)Math.Round(twips / 15.0);

            private NTCharFormat CharFormat(State format)
            {
                int font = format.Font >= 0 ? format.Font : defaultFont;
                string family = fontNames.TryGetValue(font, out var name) ? name : defaultFormat.FontFamily;
                var style = FontStyle.Regular;
                if (format.Bold) style |= FontStyle.Bold;
                if (format.Italic) style |= FontStyle.Italic;
                if (format.Underline) style |= FontStyle.Underline;
                if (format.Strike) style |= FontStyle.Strikeout;
                return defaultFormat with
                {
                    FontFamily = family,
                    Size = format.HalfPoints / 2f,
                    Style = style,
                    ForeColor = ColorOf(format.Color),
                    BackColor = ColorOf(format.Back),
                    Script = format.Super ? NTRichScript.Superscript : format.Sub ? NTRichScript.Subscript : NTRichScript.None,
                    // half-points to pixels.
                    Offset = (int)Math.Round(format.UpDown * 2 / 3.0),
                    Protected = format.Protected,
                    Link = format.Link,
                    Hidden = format.Hidden,
                    CharStyle = format.CharStyle,
                };
            }

            private NTParaFormat ParaFormat(Paragraph paragraph, int baseIndent)
            {
                var f = paragraph.Format;
                var format = new NTParaFormat
                {
                    Alignment = f.Align switch
                    {
                        "center" => NTRichAlignment.Center,
                        "right" => NTRichAlignment.Right,
                        "justify" => NTRichAlignment.Justify,
                        _ => NTRichAlignment.Left,
                    },
                    LeftIndent = Pixels(f.LeftIndent),
                    FirstLineIndent = Pixels(f.FirstIndent),
                    RightIndent = Pixels(f.RightIndent),
                    SpaceBefore = Pixels(f.SpaceBefore),
                    SpaceAfter = Pixels(f.SpaceAfter),
                    // \slN\slmult1 is a multiple of 240; \slN\slmult0 is a minimum height (N > 0) or an exact one (N < 0).
                    LineSpacing = f.LineMultiple && f.LineSpacing > 0 ? Math.Max(0.5f, Math.Min(10f, f.LineSpacing / 240f)) : 1f,
                    LineHeight = !f.LineMultiple && f.LineSpacing != 0 ? Math.Max(1, Pixels(Math.Abs(f.LineSpacing))) : 0,
                    LineHeightExact = !f.LineMultiple && f.LineSpacing < 0,
                    Style = f.ParaStyle,
                    Tabs = f.Tabs == null ? null : f.Tabs.Select(Pixels).Where(t => t > 0).Distinct().ToArray(),
                    RightToLeft = f.Rtl,
                    Rule = f.Rule && paragraph.Runs.All(r => r.Picture == null && !r.LineBreak && string.IsNullOrWhiteSpace(r.Text)),
                };
                if (f.IsList)
                {
                    var numbering = f.PnNumbering;
                    int start = f.PnStart > 0 ? f.PnStart : 1;
                    if (numbering == NTRichNumbering.None)
                    {
                        if (IsOrderedMarker(paragraph.ListMarker))
                        {
                            MarkerNumber(paragraph.ListMarker, out string type, out long number);
                            numbering = type switch
                            {
                                "a" => NTRichNumbering.LowerAlpha,
                                "A" => NTRichNumbering.UpperAlpha,
                                "i" => NTRichNumbering.LowerRoman,
                                "I" => NTRichNumbering.UpperRoman,
                                _ => NTRichNumbering.Decimal,
                            };
                            start = (int)Math.Max(0, Math.Min(32767, number));
                        }
                        else numbering = NTRichNumbering.Bullet;
                    }
                    long depth = f.HasListLevel ? f.ListLevel : ((long)f.LeftIndent - baseIndent + 180) / 360;
                    format = format with
                    {
                        Numbering = numbering,
                        NumberingStart = start,
                        ListLevel = (int)Math.Min(MaxListLevel, Math.Max(0, depth)),
                    };
                }
                return format;
            }

            private NTRichParagraph MakeParagraph(Paragraph source, NTParaFormat format)
            {
                var paragraph = new NTRichParagraph(format, CharFormat(source.MarkState));
                AddRuns(paragraph, source.Runs);
                if (paragraph.Runs.Count > 0) paragraph.MarkFormat = paragraph.Runs[paragraph.Runs.Count - 1].Format with { Link = null };
                paragraph.Normalize();
                return paragraph;
            }

            private void AddRuns(NTRichParagraph paragraph, List<Run> runs)
            {
                foreach (var run in runs)
                {
                    var format = CharFormat(run.Format);
                    if (run.LineBreak) paragraph.Runs.Add(new NTRichRun(NTRichRun.LineBreakChar.ToString(), format));
                    else if (run.Picture != null) paragraph.Runs.Add(NTRichRun.ForPicture(run.Picture, format));
                    else if (!string.IsNullOrEmpty(run.Text))
                    {
                        // characters RichEdit does not keep in its text.
                        var text = run.Text.Replace("\r", "").Replace("\n", "").Replace(NTRichRun.ObjectChar, ' ');
                        if (text.Length > 0) paragraph.Runs.Add(new NTRichRun(text, format));
                    }
                }
            }

            public NTRichDocument ToDocument()
            {
                var document = new NTRichDocument(defaultFormat);
                document.Paragraphs.Clear();
                int i = 0;
                int baseIndent = 0;
                bool inList = false;
                while (i < paragraphs.Count)
                {
                    var paragraph = paragraphs[i];
                    if (paragraph.Format.InTable)
                    {
                        inList = false;
                        i = ReadTable(document, i);
                        continue;
                    }
                    if (paragraph.Format.IsList && !inList)
                    {
                        // without explicit levels, nesting follows the indent from the first item of the list.
                        baseIndent = paragraph.Format.LeftIndent;
                    }
                    inList = paragraph.Format.IsList;
                    document.Paragraphs.Add(MakeParagraph(paragraph, ParaFormat(paragraph, baseIndent)));
                    i++;
                }
                if (document.Paragraphs.Count == 0) document.Paragraphs.Add(new NTRichParagraph(new NTParaFormat(), defaultFormat));
                document.StyleSheetRtf = styleSheet;
                document.PreservedRtf.AddRange(preserved);
                document.EnsureFinalParagraph();
                document.Changed();
                return document;
            }

            // reads the paragraphs of a table: a cell ends with \cell, a row with \row; a cell can have several
            // paragraphs; merged cells are joined to the first one.
            private int ReadTable(NTRichDocument document, int index)
            {
                var rows = new List<List<(List<Paragraph> Paragraphs, int Span)>>();
                var row = new List<(List<Paragraph> Paragraphs, int Span)>();
                List<int> cellX = null;
                List<Paragraph> cell = null;
                bool merged = false;
                while (index < paragraphs.Count && paragraphs[index].Format.InTable)
                {
                    var paragraph = paragraphs[index++];
                    if (cellX == null && paragraph.CellX != null && paragraph.CellX.Count > 0) cellX = paragraph.CellX;
                    if (cell == null && paragraph.Merge == 2) merged = true;
                    if (merged)
                    {
                        if (paragraph.CellEnd || paragraph.RowEnd) merged = false;
                    }
                    else
                    {
                        cell ??= new List<Paragraph>();
                        cell.Add(paragraph);
                        if (paragraph.CellEnd)
                        {
                            row.Add((cell, Math.Max(1, paragraph.ColSpan)));
                            cell = null;
                        }
                    }
                    if (paragraph.RowEnd)
                    {
                        if (cell != null) { row.Add((cell, 1)); cell = null; }
                        if (row.Count > 0) rows.Add(row);
                        row = new List<(List<Paragraph> Paragraphs, int Span)>();
                    }
                }
                if (cell != null) row.Add((cell, 1));
                if (row.Count > 0) rows.Add(row);
                if (rows.Count == 0) return index;

                int columns = Math.Max(1, rows.Max(r => r.Sum(c => c.Span)));
                var widths = new int[columns];
                for (int c = 0; c < columns; c++)
                {
                    int width = 0;
                    if (cellX != null && c < cellX.Count) width = Pixels(cellX[c] - (c == 0 ? 0 : cellX[c - 1]));
                    widths[c] = width > 4 ? Math.Min(MaxTwips / 15, width) : 96;
                }
                var table = new NTRichTable(widths);
                for (int r = 0; r < rows.Count; r++)
                {
                    int column = 0;
                    for (int c = 0; c < rows[r].Count; c++)
                    {
                        var (cellParagraphs, span) = rows[r][c];
                        span = Math.Max(1, Math.Min(span, columns - Math.Min(column, columns - 1)));
                        var tableCell = new NTRichTableCell(table, r, Math.Min(column, columns - 1), span);
                        foreach (var source in cellParagraphs)
                        {
                            var format = ParaFormat(source, 0) with
                            {
                                Cell = tableCell,
                                Numbering = NTRichNumbering.None,
                                LeftIndent = 0,
                                FirstLineIndent = 0,
                                Rule = false,
                            };
                            var paragraph = new NTRichParagraph(format, CharFormat(source.MarkState));
                            AddRuns(paragraph, source.Runs);
                            if (paragraph.Runs.Count > 0) paragraph.MarkFormat = paragraph.Runs[paragraph.Runs.Count - 1].Format with { Link = null };
                            paragraph.Normalize();
                            document.Paragraphs.Add(paragraph);
                        }
                        column += span;
                    }
                }
                return index;
            }

            // the numbering of a list marker: "3." is decimal 3, "c)" lower-alpha 3, "IV." upper-roman 4. A single i is roman.
            private static void MarkerNumber(string marker, out string type, out long start)
            {
                type = null;
                start = 1;
                var match = Regex.Match(marker ?? "", @"^\(?(-?[0-9]{1,10}|[a-zA-Z]+)[.)]", RegexOptions.CultureInvariant);
                if (!match.Success) return;
                var value = match.Groups[1].Value;
                if (long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long number)) { start = number; return; }
                bool upper = char.IsUpper(value[0]);
                long roman = RomanValue(value);
                if (roman > 0 && (value.Length > 1 || value == "i" || value == "I")) { type = upper ? "I" : "i"; start = roman; return; }
                if (value.Length == 1) { type = upper ? "A" : "a"; start = char.ToLowerInvariant(value[0]) - 'a' + 1; }
            }

            private static long RomanValue(string value)
            {
                long total = 0, previous = 0;
                for (int k = value.Length - 1; k >= 0; k--)
                {
                    int digit = "ivxlcdm".IndexOf(char.ToLowerInvariant(value[k]));
                    if (digit < 0) return 0;
                    long v = new long[] { 1, 5, 10, 50, 100, 500, 1000 }[digit];
                    total += v < previous ? -v : v;
                    previous = Math.Max(previous, v);
                }
                return total;
            }

            private static bool IsOrderedMarker(string marker) =>
                !string.IsNullOrEmpty(marker) && Regex.IsMatch(marker, @"^\(?(-?[0-9]+|[a-zA-Z]|[ivxlcdmIVXLCDM]+)[.)]", RegexOptions.CultureInvariant);
        }

        #endregion
    }
}
