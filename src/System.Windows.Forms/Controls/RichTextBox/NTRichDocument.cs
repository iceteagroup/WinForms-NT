// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Text;

namespace System.Windows.Forms;

/// <summary>The alignment of a rich text paragraph (RichEdit PFA_xxx).</summary>
internal enum NTRichAlignment
{
    Left,
    Center,
    Right,
    Justify,
}

/// <summary>The numbering of a rich text paragraph (RichEdit PFN_xxx).</summary>
internal enum NTRichNumbering
{
    None,
    Bullet,
    Decimal,
    LowerAlpha,
    UpperAlpha,
    LowerRoman,
    UpperRoman,
}

/// <summary>Superscript and subscript (CFE_SUPERSCRIPT / CFE_SUBSCRIPT).</summary>
internal enum NTRichScript
{
    None,
    Superscript,
    Subscript,
}

/// <summary>
///  The character formatting of a run (RichEdit CHARFORMAT2). Immutable: a change makes a new format. Colors are
///  normalized to ARGB values; <see cref="Color.Empty"/> is the automatic color (the control's colors).
/// </summary>
internal sealed record NTCharFormat
{
    internal const FontStyle StyleMask = FontStyle.Bold | FontStyle.Italic | FontStyle.Underline | FontStyle.Strikeout;

    private readonly Color _foreColor;
    private readonly Color _backColor;
    private readonly FontStyle _style;

    public string FontFamily { get; init; } = "Microsoft Sans Serif";

    /// <summary>The size in points.</summary>
    public float Size { get; init; } = 8.25f;

    public FontStyle Style
    {
        get => _style;
        init => _style = value & StyleMask;
    }

    public Color ForeColor
    {
        get => _foreColor;
        init => _foreColor = Normalize(value);
    }

    public Color BackColor
    {
        get => _backColor;
        init => _backColor = Normalize(value);
    }

    /// <summary>The baseline offset in pixels, positive up (SelectionCharOffset, RTF \up and \dn).</summary>
    public int Offset { get; init; }

    public NTRichScript Script { get; init; }

    public bool Protected { get; init; }

    /// <summary>The address of a hyperlink (RTF HYPERLINK field, HTML a href), or <see langword="null"/>.</summary>
    public string? Link { get; init; }

    /// <summary>Hidden text (CFE_HIDDEN, RTF \v): part of the text, not displayed.</summary>
    public bool Hidden { get; init; }

    /// <summary>The character style of the RTF stylesheet (\csN), 0 for none.</summary>
    public int CharStyle { get; init; }

    public bool Bold => (_style & FontStyle.Bold) != 0;

    public bool Italic => (_style & FontStyle.Italic) != 0;

    public bool Underline => (_style & FontStyle.Underline) != 0;

    public bool Strikeout => (_style & FontStyle.Strikeout) != 0;

    internal static Color Normalize(Color color) => color.IsEmpty || color.A == 0 ? Color.Empty : Color.FromArgb(color.ToArgb());

    internal static NTCharFormat FromFont(Font font) => new()
    {
        FontFamily = font.Name,
        Size = font.SizeInPoints,
        Style = font.Style,
    };

    /// <summary>The same format with the font of <paramref name="font"/> (family, size and style).</summary>
    internal NTCharFormat WithFont(Font font) => this with { FontFamily = font.Name, Size = font.SizeInPoints, Style = font.Style };

    internal NTCharFormat WithStyle(FontStyle style, bool on) => this with { Style = on ? _style | style : _style & ~style };
}

/// <summary>A table: a run of paragraphs whose <see cref="NTParaFormat.Cell"/> refers to it.</summary>
internal sealed class NTRichTable
{
    // The identifiers of the rows added by editing (the readers number the rows from 0).
    private int _nextRow = 1 << 20;

    public NTRichTable(int[] columnWidths) => ColumnWidths = columnWidths;

    /// <summary>The width of each column in pixels.</summary>
    public int[] ColumnWidths { get; }

    public bool Borders { get; init; } = true;

    public int ColumnCount => ColumnWidths.Length;

    /// <summary>A row identifier no row of the table has.</summary>
    public int NewRowId() => _nextRow++;

    /// <summary>A table with the same borders and other column widths.</summary>
    public NTRichTable WithColumnWidths(int[] widths) => new(widths) { Borders = Borders, _nextRow = _nextRow };
}

/// <summary>
///  The position of a cell paragraph in its table. <see cref="Row"/> identifies the row (the cells of a row have the
///  same one, two rows have different ones); <see cref="Column"/> is the index of the first column of the cell. A cell
///  is one or more consecutive paragraphs with the same table, row and column.
/// </summary>
internal sealed record NTRichTableCell(NTRichTable Table, int Row, int Column, int ColumnSpan = 1)
{
    /// <summary>Whether two cell paragraphs are in the same row.</summary>
    public bool SameRow(NTRichTableCell? other) => other is not null && ReferenceEquals(Table, other.Table) && Row == other.Row;

    /// <summary>Whether two cell paragraphs are in the same cell.</summary>
    public bool SameCell(NTRichTableCell? other) => SameRow(other) && Column == other!.Column;
}

/// <summary>
///  The paragraph formatting (RichEdit PARAFORMAT2). Indents and spacing are in pixels at 96 DPI (15 twips).
///  <see cref="LeftIndent"/> is the indent of the lines after the first (RTF \li) and <see cref="FirstLineIndent"/>
///  the indent of the first line relative to it (RTF \fi, negative for a hanging indent).
/// </summary>
internal sealed record NTParaFormat
{
    private readonly int[] _tabs = [];

    public NTRichAlignment Alignment { get; init; }

    public int LeftIndent { get; init; }

    public int FirstLineIndent { get; init; }

    public int RightIndent { get; init; }

    public int SpaceBefore { get; init; }

    public int SpaceAfter { get; init; }

    /// <summary>The line spacing as a multiple of the single spacing (1, 1.5, 2...).</summary>
    public float LineSpacing { get; init; } = 1;

    /// <summary>
    ///  A line height in pixels (RTF \slN\slmult0, RichEdit bLineSpacingRule 3 and 4): at least this height, or exactly
    ///  it when <see cref="LineHeightExact"/>; 0 when the spacing is <see cref="LineSpacing"/>.
    /// </summary>
    public int LineHeight { get; init; }

    public bool LineHeightExact { get; init; }

    /// <summary>The paragraph style of the RTF stylesheet (\sN), 0 for Normal.</summary>
    public int Style { get; init; }

    /// <summary>The tab stops in pixels, ascending.</summary>
    public int[] Tabs
    {
        get => _tabs;
        init => _tabs = value is null || value.Length == 0 ? [] : [.. value];
    }

    public NTRichNumbering Numbering { get; init; }

    public int NumberingStart { get; init; } = 1;

    /// <summary>The nesting level of a list item (0 for the outer list).</summary>
    public int ListLevel { get; init; }

    public bool RightToLeft { get; init; }

    /// <summary>The HTML block element of the paragraph: h1, h2, h3, blockquote, pre, or <see langword="null"/>.</summary>
    public string? Block { get; init; }

    /// <summary>A horizontal rule (HTML hr): an empty paragraph with a bottom border.</summary>
    public bool Rule { get; init; }

    public NTRichTableCell? Cell { get; init; }

    /// <summary>The first line's indent (WinForms SelectionIndent, RichEdit dxStartIndent).</summary>
    public int StartIndent => LeftIndent + FirstLineIndent;

    /// <summary>The indent of the other lines relative to the first one (WinForms SelectionHangingIndent, dxOffset).</summary>
    public int HangingIndent => -FirstLineIndent;

    public bool Equals(NTParaFormat? other)
        => other is not null && Alignment == other.Alignment && LeftIndent == other.LeftIndent
            && FirstLineIndent == other.FirstLineIndent && RightIndent == other.RightIndent && SpaceBefore == other.SpaceBefore
            && SpaceAfter == other.SpaceAfter && LineSpacing == other.LineSpacing && LineHeight == other.LineHeight
            && LineHeightExact == other.LineHeightExact && Style == other.Style && _tabs.AsSpan().SequenceEqual(other._tabs)
            && Numbering == other.Numbering && NumberingStart == other.NumberingStart && ListLevel == other.ListLevel
            && RightToLeft == other.RightToLeft && Block == other.Block && Rule == other.Rule && Equals(Cell, other.Cell);

    public override int GetHashCode() => HashCode.Combine(Alignment, LeftIndent, FirstLineIndent, RightIndent, Numbering, Cell);
}

/// <summary>A PNG or JPEG picture embedded in the text (an object character, U+FFFC).</summary>
internal sealed class NTRichPicture
{
    private Image? _image;
    private bool _decoded;

    public NTRichPicture(byte[] data, string type, int width, int height)
    {
        Data = data;
        Type = type;
        Width = width;
        Height = height;
    }

    public byte[] Data { get; }

    /// <summary>"png" or "jpeg".</summary>
    public string Type { get; }

    /// <summary>The displayed width in pixels at 96 DPI.</summary>
    public int Width { get; }

    public int Height { get; }

    public string DataUri => "data:image/" + Type + ";base64," + Convert.ToBase64String(Data);

    /// <summary>The decoded picture, or <see langword="null"/> when the data cannot be decoded.</summary>
    public Image? Image
    {
        get
        {
            if (!_decoded)
            {
                _decoded = true;
                try
                {
                    _image = Image.FromStream(new MemoryStream(Data));
                }
                catch (Exception ex) when (ex is ArgumentException or ExternalException or NotSupportedException or OutOfMemoryException)
                {
                    _image = null;
                }
            }

            return _image;
        }
    }

    /// <summary>A picture from PNG or JPEG data, sized from its header (or <paramref name="width"/>/<paramref name="height"/>).</summary>
    internal static NTRichPicture? FromData(byte[] data, int width = 0, int height = 0)
    {
        string? type = data.Length > 8 && data[0] == 0x89 && data[1] == 0x50 ? "png" : data.Length > 3 && data[0] == 0xFF && data[1] == 0xD8 ? "jpeg" : null;
        if (type is null)
        {
            return null;
        }

        RichTextConverter.ImageSize(data, out int pixelWidth, out int pixelHeight);
        if (width <= 0 && height <= 0)
        {
            width = pixelWidth;
            height = pixelHeight;
        }
        else if (width <= 0)
        {
            width = pixelHeight > 0 ? (int)Math.Round((double)height * pixelWidth / pixelHeight) : height;
        }
        else if (height <= 0)
        {
            height = pixelWidth > 0 ? (int)Math.Round((double)width * pixelHeight / pixelWidth) : width;
        }

        return new NTRichPicture(data, type, Math.Max(1, width), Math.Max(1, height));
    }

    /// <summary>A picture from an image (saved as PNG).</summary>
    internal static NTRichPicture FromImage(Image image)
    {
        using MemoryStream stream = new();
        image.Save(stream, Drawing.Imaging.ImageFormat.Png);
        return new NTRichPicture(stream.ToArray(), "png", image.Width, image.Height);
    }
}

/// <summary>
///  A run of text with one character format. Immutable. A picture is a run of one object character (U+FFFC); a line
///  break inside a paragraph is the character '\v' (RichEdit's representation of RTF \line and HTML br).
/// </summary>
internal sealed class NTRichRun
{
    internal const char ObjectChar = '￼';
    internal const char LineBreakChar = '\v';

    public NTRichRun(string text, NTCharFormat format, NTRichPicture? picture = null)
    {
        Text = text;
        Format = format;
        Picture = picture;
    }

    public string Text { get; }

    public NTCharFormat Format { get; }

    public NTRichPicture? Picture { get; }

    public int Length => Text.Length;

    internal static NTRichRun ForPicture(NTRichPicture picture, NTCharFormat format) => new(ObjectChar.ToString(), format, picture);

    internal NTRichRun WithText(string text) => new(text, Format, Picture);

    internal NTRichRun WithFormat(NTCharFormat format) => new(Text, format, Picture);
}

/// <summary>A paragraph: runs, the paragraph format, and the character format of its paragraph mark.</summary>
internal sealed class NTRichParagraph
{
    private string? _text;

    public NTRichParagraph(NTParaFormat format, NTCharFormat markFormat)
    {
        Format = format;
        MarkFormat = markFormat;
    }

    public List<NTRichRun> Runs { get; } = [];

    public NTParaFormat Format { get; set; }

    /// <summary>The format of the paragraph mark: the format typed text gets in an empty paragraph.</summary>
    public NTCharFormat MarkFormat { get; set; }

    /// <summary>Incremented on every change (the layout of the paragraph is cached against it).</summary>
    public int Version { get; private set; }

    public string Text
    {
        get
        {
            if (_text is null)
            {
                if (Runs.Count == 1)
                {
                    _text = Runs[0].Text;
                }
                else
                {
                    StringBuilder text = new();
                    foreach (NTRichRun run in Runs)
                    {
                        text.Append(run.Text);
                    }

                    _text = text.ToString();
                }
            }

            return _text;
        }
    }

    public int Length => Text.Length;

    public bool IsCell => Format.Cell is not null;

    /// <summary>To call after changing <see cref="Runs"/> directly.</summary>
    public void Changed()
    {
        _text = null;
        Version++;
    }

    public NTRichParagraph Clone()
    {
        NTRichParagraph clone = new(Format, MarkFormat);
        clone.Runs.AddRange(Runs);
        return clone;
    }

    /// <summary>Merges adjacent runs with the same format and removes empty runs.</summary>
    public void Normalize()
    {
        for (int i = Runs.Count - 1; i >= 0; i--)
        {
            NTRichRun run = Runs[i];
            if (run.Length == 0)
            {
                Runs.RemoveAt(i);
                continue;
            }

            if (i > 0 && run.Picture is null && Runs[i - 1].Picture is null && Runs[i - 1].Format.Equals(run.Format))
            {
                Runs[i - 1] = Runs[i - 1].WithText(Runs[i - 1].Text + run.Text);
                Runs.RemoveAt(i);
            }
        }

        Changed();
    }

    /// <summary>The index of the run that contains the character at <paramref name="offset"/>, and the offset in it.</summary>
    public (int Run, int Offset) Locate(int offset)
    {
        for (int i = 0; i < Runs.Count; i++)
        {
            int length = Runs[i].Length;
            if (offset < length)
            {
                return (i, offset);
            }

            offset -= length;
        }

        return (Runs.Count, 0);
    }

    /// <summary>Splits the run at <paramref name="offset"/> so that a run starts there; returns the index of that run.</summary>
    public int SplitAt(int offset)
    {
        (int run, int inRun) = Locate(offset);
        if (inRun == 0)
        {
            return run;
        }

        NTRichRun original = Runs[run];
        Runs[run] = original.WithText(original.Text[..inRun]);
        Runs.Insert(run + 1, original.WithText(original.Text[inRun..]));
        return run + 1;
    }

    /// <summary>The format of the character at <paramref name="offset"/> (the mark format past the end).</summary>
    public NTCharFormat FormatAt(int offset)
    {
        (int run, _) = Locate(offset);
        return run < Runs.Count ? Runs[run].Format : MarkFormat;
    }

    /// <summary>The runs (and parts of runs) between two offsets.</summary>
    public IEnumerable<NTRichRun> Slice(int start, int end)
    {
        int position = 0;
        foreach (NTRichRun run in Runs)
        {
            int runEnd = position + run.Length;
            if (runEnd > start && position < end)
            {
                int s = Math.Max(start, position) - position;
                int e = Math.Min(end, runEnd) - position;
                yield return s == 0 && e == run.Length ? run : run.WithText(run.Text[s..e]);
            }

            position = runEnd;
            if (position >= end)
            {
                yield break;
            }
        }
    }
}

/// <summary>
///  The document of a rich text box: paragraphs of runs. The text (<see cref="Text"/>) is the text of the paragraphs
///  separated by '\n' (RichEdit's paragraph mark), with RichEdit's table structure characters (RichEdit 4.1 and later):
///  a row starts with U+FFF9 and a paragraph mark, each cell ends with a cell mark ('\a', which replaces the paragraph
///  mark of its last paragraph), and the row ends with U+FFFB and a paragraph mark. Indexes are UTF-16 indexes in that
///  text, like RichEdit character positions; an index in the row marks belongs to the nearest cell paragraph.
/// </summary>
internal sealed class NTRichDocument
{
    /// <summary>The start of a table row (STARTGROUP), followed by a paragraph mark.</summary>
    internal const char RowStartChar = '\uFFF9';

    /// <summary>The end of a table cell (CELL).</summary>
    internal const char CellChar = '\a';

    /// <summary>The end of a table row (ENDGROUP), followed by a paragraph mark.</summary>
    internal const char RowEndChar = '\uFFFB';

    private const string RowStart = "\uFFF9\n";
    private const string RowEnd = "\a\uFFFB\n";

    private int[]? _starts;
    private int[]? _regions;
    private int _length;
    private string? _text;

    public NTRichDocument(NTCharFormat defaultFormat, NTParaFormat? paraFormat = null)
    {
        DefaultFormat = defaultFormat;
        Paragraphs.Add(new NTRichParagraph(paraFormat ?? new NTParaFormat(), defaultFormat));
    }

    public List<NTRichParagraph> Paragraphs { get; } = [];

    /// <summary>The format of new text where there is no other (the control's font and colors).</summary>
    public NTCharFormat DefaultFormat { get; set; }

    /// <summary>The RTF stylesheet group read with the document (written back as it was), or <see langword="null"/>.</summary>
    public string? StyleSheetRtf { get; set; }

    /// <summary>
    ///  Document-level RTF destinations the model does not represent (headers, footers, the information group,
    ///  unknown \* destinations), kept as read to be written back: the control word and the whole group.
    /// </summary>
    public List<(string Keyword, string Rtf)> PreservedRtf { get; } = [];

    public int Length
    {
        get
        {
            _ = Starts;
            return _length;
        }
    }

    public string Text
    {
        get
        {
            if (_text is null)
            {
                StringBuilder text = new();
                for (int p = 0; p < Paragraphs.Count; p++)
                {
                    text.Append(PrefixLength(p) > 0 ? RowStart : string.Empty);
                    text.Append(Paragraphs[p].Text);
                    text.Append(SeparatorAfter(p));
                }

                _text = text.ToString();
            }

            return _text;
        }
    }

    private int[] Starts
    {
        get
        {
            if (_starts is null || _starts.Length != Paragraphs.Count)
            {
                int[] starts = new int[Paragraphs.Count];
                int[] regions = new int[Paragraphs.Count];
                int position = 0;
                for (int p = 0; p < Paragraphs.Count; p++)
                {
                    regions[p] = position;
                    position += PrefixLength(p);
                    starts[p] = position;
                    position += Paragraphs[p].Length + SeparatorAfter(p).Length;
                }

                _regions = regions;
                _length = position;
                _starts = starts;
            }

            return _starts;
        }
    }

    private int[] Regions
    {
        get
        {
            _ = Starts;
            return _regions!;
        }
    }

    /// <summary>To call after changing paragraphs or runs directly.</summary>
    public void Changed()
    {
        _starts = null;
        _regions = null;
        _text = null;
    }

    /// <summary>Whether paragraph <paramref name="paragraph"/> is the first of a table row (it follows the row start mark).</summary>
    public bool IsRowStart(int paragraph)
        => Paragraphs[paragraph].Format.Cell is { } cell && !(paragraph > 0 && cell.SameRow(Paragraphs[paragraph - 1].Format.Cell));

    /// <summary>Whether paragraph <paramref name="paragraph"/> is the last of a table row (the row end mark follows it).</summary>
    public bool IsRowEnd(int paragraph)
        => Paragraphs[paragraph].Format.Cell is { } cell && !(paragraph + 1 < Paragraphs.Count && cell.SameRow(Paragraphs[paragraph + 1].Format.Cell));

    /// <summary>Whether paragraph <paramref name="paragraph"/> is the last of its table cell (a cell mark follows it).</summary>
    public bool IsCellEnd(int paragraph)
        => Paragraphs[paragraph].Format.Cell is { } cell && !(paragraph + 1 < Paragraphs.Count && cell.SameCell(Paragraphs[paragraph + 1].Format.Cell));

    /// <summary>Whether two paragraphs are in the same table cell.</summary>
    public bool SameCell(int a, int b) => Paragraphs[a].Format.Cell is { } cell && cell.SameCell(Paragraphs[b].Format.Cell);

    /// <summary>The number of characters before the text of a paragraph that belong to it (the row start mark).</summary>
    public int PrefixLength(int paragraph) => IsRowStart(paragraph) ? RowStart.Length : 0;

    /// <summary>The characters after a paragraph: a paragraph mark, a cell mark, or a cell mark and the row end mark.</summary>
    public string SeparatorAfter(int paragraph)
    {
        if (Paragraphs[paragraph].IsCell)
        {
            return IsRowEnd(paragraph) ? RowEnd : IsCellEnd(paragraph) ? "\a" : "\n";
        }

        return paragraph < Paragraphs.Count - 1 ? "\n" : string.Empty;
    }

    public int ParagraphStart(int paragraph) => Starts[paragraph];

    public int ParagraphEnd(int paragraph) => Starts[paragraph] + Paragraphs[paragraph].Length;

    /// <summary>The first index that belongs to a paragraph (its row start mark, if any).</summary>
    public int RegionStart(int paragraph) => Regions[paragraph];

    /// <summary>The index after the separator of a paragraph.</summary>
    public int RegionEnd(int paragraph) => paragraph + 1 < Paragraphs.Count ? Regions[paragraph + 1] : Length;

    /// <summary>The paragraph that contains <paramref name="index"/> (a separator belongs to the paragraph before it, a row start mark to the paragraph after it).</summary>
    public int ParagraphOf(int index)
    {
        int[] starts = Regions;
        int lo = 0;
        int hi = starts.Length - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (starts[mid] <= index)
            {
                lo = mid;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return lo;
    }

    public (int Paragraph, int Offset) Locate(int index)
    {
        index = Math.Clamp(index, 0, Length);
        int p = ParagraphOf(index);
        return (p, Math.Clamp(index - Starts[p], 0, Paragraphs[p].Length));
    }

    /// <summary>The index of a valid caret position nearest to <paramref name="index"/> (not inside the table marks).</summary>
    public int CaretIndex(int index)
    {
        (int p, int offset) = Locate(index);
        return Starts[p] + offset;
    }

    /// <summary>The first and last paragraph of the table row that contains paragraph <paramref name="p"/>.</summary>
    public (int First, int Last) RowRange(int p)
    {
        int first = p;
        while (!IsRowStart(first))
        {
            first--;
        }

        int last = p;
        while (!IsRowEnd(last))
        {
            last++;
        }

        return (first, last);
    }

    /// <summary>The first and last paragraph of the table cell that contains paragraph <paramref name="p"/>.</summary>
    public (int First, int Last) CellRange(int p)
    {
        int first = p;
        while (first > 0 && SameCell(first - 1, p))
        {
            first--;
        }

        int last = p;
        while (last + 1 < Paragraphs.Count && SameCell(last + 1, p))
        {
            last++;
        }

        return (first, last);
    }

    /// <summary>The format typed text gets at <paramref name="index"/>: the character before it, else the one after.</summary>
    public NTCharFormat InsertionFormat(int index)
    {
        (int p, int offset) = Locate(index);
        NTRichParagraph paragraph = Paragraphs[p];
        if (paragraph.Length == 0)
        {
            return paragraph.MarkFormat;
        }

        NTCharFormat format = offset > 0 ? paragraph.FormatAt(offset - 1) : paragraph.FormatAt(0);

        // Typing after a link or a picture does not extend them, nor after hidden text.
        return format.Link is null && !format.Hidden ? format : format with { Link = null, Hidden = false };
    }

    /// <summary>The character formats of the text between two indexes (at least one: the insertion format when empty).</summary>
    public IEnumerable<NTCharFormat> FormatsIn(int start, int end)
    {
        if (end <= start)
        {
            yield return InsertionFormat(start);
            yield break;
        }

        (int ps, int os) = Locate(start);
        (int pe, int oe) = Locate(end);
        for (int p = ps; p <= pe; p++)
        {
            NTRichParagraph paragraph = Paragraphs[p];
            int s = p == ps ? os : 0;
            int e = p == pe ? oe : paragraph.Length;
            bool any = false;
            foreach (NTRichRun run in paragraph.Slice(s, e))
            {
                any = true;
                yield return run.Format;
            }

            if (!any && p != pe && s == paragraph.Length && paragraph.Length == 0)
            {
                yield return paragraph.MarkFormat;
            }
        }
    }

    // --------------------------------------------------------------------------------------------------------------
    // Fragments
    // --------------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Copies the text between two indexes as a document: N separators give N + 1 paragraphs, the last one open (it
    ///  does not end with a paragraph mark). Table cells are kept as a table only when whole rows are copied.
    /// </summary>
    public NTRichDocument Extract(int start, int end)
    {
        start = Math.Clamp(start, 0, Length);
        end = Math.Clamp(end, start, Length);
        (int ps, int os) = Locate(start);
        (int pe, int oe) = Locate(end);
        NTRichDocument fragment = new(DefaultFormat) { StyleSheetRtf = StyleSheetRtf };
        fragment.Paragraphs.Clear();

        // The rows of a table copied whole (from their row start mark to their row end mark) stay a table.
        Dictionary<NTRichTable, NTRichTable> tables = [];
        for (int p = ps; p <= pe; p++)
        {
            NTRichParagraph source = Paragraphs[p];
            NTParaFormat format = source.Format;
            if (format.Cell is { } cell)
            {
                if (p < pe && RowInside(p, start, end))
                {
                    if (!tables.TryGetValue(cell.Table, out NTRichTable? copy))
                    {
                        copy = new NTRichTable((int[])cell.Table.ColumnWidths.Clone()) { Borders = cell.Table.Borders };
                        tables[cell.Table] = copy;
                    }

                    format = format with { Cell = cell with { Table = copy } };
                }
                else
                {
                    format = format with { Cell = null };
                }
            }

            NTRichParagraph paragraph = new(format, source.MarkFormat);
            int s = p == ps ? os : 0;
            int e = p == pe ? oe : source.Length;
            paragraph.Runs.AddRange(source.Slice(s, e));
            paragraph.Changed();
            fragment.Paragraphs.Add(paragraph);
        }

        fragment.Changed();
        return fragment;
    }

    /// <summary>
    ///  Replaces the text between two indexes with a fragment (or deletes it when <paramref name="fragment"/> is
    ///  <see langword="null"/>). Returns the index after the inserted text.
    /// </summary>
    public int Replace(int start, int end, NTRichDocument? fragment)
    {
        start = Math.Clamp(start, 0, Length);
        end = Math.Clamp(end, start, Length);
        if (end > start)
        {
            Delete(start, end);
        }

        if (fragment is null)
        {
            return start;
        }

        return Insert(start, fragment);
    }

    /// <summary>The paragraphs a replacement of the text between two indexes changes (for the undo snapshot).</summary>
    public (int First, int Last) AffectedParagraphs(int start, int end)
    {
        (int ps, _) = Locate(start);
        (int pe, _) = Locate(Math.Max(start, end));
        return (ps, pe);
    }

    private void Delete(int start, int end)
    {
        (int ps, int os) = Locate(start);
        (int pe, int oe) = Locate(end);
        if (ps == pe)
        {
            RemoveText(Paragraphs[ps], os, oe);
            Changed();
            return;
        }

        // Within paragraphs outside tables, or within one cell, paragraphs are merged.
        bool crossesCells = false;
        for (int p = ps; p <= pe; p++)
        {
            if (Paragraphs[p].IsCell != Paragraphs[ps].IsCell || (Paragraphs[p].IsCell && !SameCell(p, ps)))
            {
                crossesCells = true;
                break;
            }
        }

        if (!crossesCells)
        {
            NTRichParagraph first = Paragraphs[ps];
            NTRichParagraph last = Paragraphs[pe];
            RemoveText(first, os, first.Length);
            RemoveText(last, 0, oe);
            if (os == 0 && first.Length == 0)
            {
                // The deletion starts at the start of a paragraph: the result keeps the format of the last one.
                first.Format = last.Format;
                first.MarkFormat = last.MarkFormat;
            }

            first.Runs.AddRange(last.Runs);
            first.Normalize();
            Paragraphs.RemoveRange(ps + 1, pe - ps);
            Changed();
            return;
        }

        // Across table cells: rows entirely inside the range (with their row marks) are removed, the text of the other
        // cells is cleared (the paragraphs of a cell are merged), and the paragraphs outside tables are merged as usual.
        List<NTRichParagraph> kept = [];
        for (int p = ps; p <= pe; p++)
        {
            NTRichParagraph paragraph = Paragraphs[p];
            int s = p == ps ? os : 0;
            int e = p == pe ? oe : paragraph.Length;
            if (paragraph.Format.Cell is { } cell)
            {
                if (RowInside(p, start, end))
                {
                    continue;
                }

                RemoveText(paragraph, s, e);
                if (p > ps && kept.Count > 0 && cell.SameCell(kept[^1].Format.Cell))
                {
                    kept[^1].Runs.AddRange(paragraph.Runs);
                    kept[^1].Normalize();
                    continue;
                }

                kept.Add(paragraph);
                continue;
            }

            RemoveText(paragraph, s, e);
            if (p == ps)
            {
                kept.Add(paragraph);
            }
            else if (p == pe)
            {
                if (kept.Count == 1 && ReferenceEquals(kept[0], Paragraphs[ps]) && !kept[0].IsCell)
                {
                    kept[0].Runs.AddRange(paragraph.Runs);
                    kept[0].Normalize();
                }
                else
                {
                    kept.Add(paragraph);
                }
            }

            // A paragraph strictly inside the range is removed with its paragraph mark.
        }

        Paragraphs.RemoveRange(ps, pe - ps + 1);
        Paragraphs.InsertRange(ps, kept);
        if (Paragraphs.Count == 0)
        {
            Paragraphs.Add(new NTRichParagraph(new NTParaFormat(), DefaultFormat));
        }

        EnsureFinalParagraph();
        Changed();
    }

    /// <summary>Whether the row of paragraph <paramref name="p"/> is entirely between two indexes, with its row marks.</summary>
    private bool RowInside(int p, int start, int end)
    {
        (int first, int last) = RowRange(p);
        return RegionStart(first) >= start && RegionEnd(last) <= end;
    }

    /// <summary>The first and last paragraph of the table that contains paragraph <paramref name="p"/>.</summary>
    public (int First, int Last)? TableRange(int p)
    {
        if (Paragraphs[p].Format.Cell is not { } cell)
        {
            return null;
        }

        int first = p;
        while (first > 0 && Paragraphs[first - 1].Format.Cell?.Table == cell.Table)
        {
            first--;
        }

        int last = p;
        while (last < Paragraphs.Count - 1 && Paragraphs[last + 1].Format.Cell?.Table == cell.Table)
        {
            last++;
        }

        return (first, last);
    }

    /// <summary>A document always ends with a paragraph outside a table (RichEdit's final paragraph).</summary>
    public void EnsureFinalParagraph()
    {
        if (Paragraphs.Count == 0 || Paragraphs[^1].IsCell)
        {
            NTCharFormat mark = Paragraphs.Count == 0 ? DefaultFormat : Paragraphs[^1].MarkFormat;
            Paragraphs.Add(new NTRichParagraph(new NTParaFormat(), mark));
            Changed();
        }
    }

    private static void RemoveText(NTRichParagraph paragraph, int start, int end)
    {
        if (end <= start)
        {
            return;
        }

        if (start == 0 && end >= paragraph.Length && paragraph.Runs.Count > 0)
        {
            paragraph.MarkFormat = paragraph.Runs[0].Format.Link is null ? paragraph.Runs[0].Format : paragraph.Runs[0].Format with { Link = null };
        }

        int first = paragraph.SplitAt(start);
        int last = paragraph.SplitAt(end);
        paragraph.Runs.RemoveRange(first, last - first);
        paragraph.Normalize();
    }

    private int Insert(int index, NTRichDocument fragment)
    {
        (int p, int offset) = Locate(index);
        index = ParagraphStart(p) + offset;
        NTRichParagraph target = Paragraphs[p];
        List<NTRichParagraph> pieces = fragment.Paragraphs;
        if (pieces.Count == 0)
        {
            return index;
        }

        if (target.Format.Cell is { } targetCell && pieces.Count > 1)
        {
            // Into a table cell: the paragraphs become paragraphs of the cell (a table is flattened: no nested tables).
            pieces = [.. pieces.Select(piece =>
            {
                NTRichParagraph copy = piece.Clone();
                copy.Format = piece.Format with { Cell = targetCell };
                return copy;
            })];
        }
        else if (pieces.Count > 1 && pieces[0].IsCell && offset > 0)
        {
            // A table inserted in the middle of a paragraph: the text before it stays a paragraph of its own.
            pieces = [new NTRichParagraph(target.Format, target.MarkFormat), .. pieces];
        }

        if (pieces.Count == 1)
        {
            // One paragraph: the runs go into the paragraph.
            List<NTRichRun> runs = [.. pieces[0].Runs];
            int at = target.SplitAt(offset);
            target.Runs.InsertRange(at, runs);
            int length = 0;
            foreach (NTRichRun run in runs)
            {
                length += run.Length;
            }

            if (target.Length == length && runs.Count > 0)
            {
                target.MarkFormat = runs[^1].Format with { Link = null };
            }

            target.Normalize();
            Changed();
            return index + length;
        }

        // Several paragraphs: the target is split; its head takes the first piece (and its paragraph mark, so its
        // format), the middle pieces are inserted, and the last (open) piece goes before the tail, which keeps the
        // target's format.
        int split = target.SplitAt(offset);
        NTRichParagraph tail = new(target.Format, target.MarkFormat);
        tail.Runs.AddRange(target.Runs.GetRange(split, target.Runs.Count - split));
        target.Runs.RemoveRange(split, target.Runs.Count - split);

        NTRichParagraph firstPiece = pieces[0];
        target.Runs.AddRange(firstPiece.Runs);
        target.Format = firstPiece.Format;
        target.MarkFormat = firstPiece.MarkFormat;
        target.Normalize();

        List<NTRichParagraph> inserted = [];
        for (int i = 1; i < pieces.Count - 1; i++)
        {
            NTRichParagraph copy = pieces[i].Clone();
            copy.Changed();
            inserted.Add(copy);
        }

        NTRichParagraph lastPiece = pieces[^1];
        tail.Runs.InsertRange(0, lastPiece.Runs);
        if (tail.Runs.Count == lastPiece.Runs.Count && lastPiece.Runs.Count > 0)
        {
            tail.MarkFormat = lastPiece.Runs[^1].Format with { Link = null };
        }
        else if (lastPiece.Runs.Count == 0 && tail.Runs.Count == 0)
        {
            tail.MarkFormat = target.MarkFormat;
        }

        tail.Normalize();
        inserted.Add(tail);
        Paragraphs.InsertRange(p + 1, inserted);
        EnsureFinalParagraph();
        Changed();

        // After the last piece: in the paragraph that was the tail.
        int last = p + pieces.Count - 1;
        return ParagraphStart(last) + lastPiece.Length;
    }

    /// <summary>
    ///  The text without the table structure characters: a tab between the cells of a row and a paragraph mark after
    ///  it (plain text for the clipboard and text files).
    /// </summary>
    public string PlainText(int start = 0, int end = -1)
    {
        string text = Text;
        end = end < 0 ? text.Length : Math.Min(end, text.Length);
        StringBuilder plain = new(end - start);
        for (int i = start; i < end; i++)
        {
            char c = text[i];
            if (c == RowStartChar && i + 1 < text.Length && text[i + 1] == '\n')
            {
                i++;
            }
            else if (c == CellChar && i + 1 < text.Length && text[i + 1] == RowEndChar)
            {
                plain.Append('\n');
                i += 2;
            }
            else if (c == CellChar)
            {
                plain.Append('\t');
            }
            else
            {
                plain.Append(c);
            }
        }

        return plain.ToString();
    }

    // --------------------------------------------------------------------------------------------------------------
    // Formatting
    // --------------------------------------------------------------------------------------------------------------

    /// <summary>Changes the character format of the text between two indexes.</summary>
    public void FormatCharacters(int start, int end, Func<NTCharFormat, NTCharFormat> change)
    {
        (int ps, int os) = Locate(start);
        (int pe, int oe) = Locate(end);
        for (int p = ps; p <= pe; p++)
        {
            NTRichParagraph paragraph = Paragraphs[p];
            int s = p == ps ? os : 0;
            int e = p == pe ? oe : paragraph.Length;
            if (e > s)
            {
                int first = paragraph.SplitAt(s);
                int last = paragraph.SplitAt(e);
                for (int r = first; r < last; r++)
                {
                    paragraph.Runs[r] = paragraph.Runs[r].WithFormat(change(paragraph.Runs[r].Format));
                }
            }

            // The paragraph mark is formatted when the selection covers it (or the paragraph is empty).
            if (p < pe || paragraph.Length == 0 || (s == 0 && e == paragraph.Length && p == pe && end > start))
            {
                paragraph.MarkFormat = change(paragraph.MarkFormat);
            }

            paragraph.Normalize();
        }

        Changed();
    }

    /// <summary>Changes the format of the paragraphs between two paragraph indexes.</summary>
    public void FormatParagraphs(int first, int last, Func<NTParaFormat, NTParaFormat> change)
    {
        for (int p = first; p <= last; p++)
        {
            NTRichParagraph paragraph = Paragraphs[p];
            NTParaFormat format = change(paragraph.Format);
            if (!format.Equals(paragraph.Format))
            {
                paragraph.Format = format;
                paragraph.Changed();
            }
        }

        Changed();
    }

    /// <summary>Changes every run, paragraph mark and the default format (the control's font or colors changed).</summary>
    public void FormatAll(Func<NTCharFormat, NTCharFormat> change)
    {
        DefaultFormat = change(DefaultFormat);
        foreach (NTRichParagraph paragraph in Paragraphs)
        {
            for (int r = 0; r < paragraph.Runs.Count; r++)
            {
                paragraph.Runs[r] = paragraph.Runs[r].WithFormat(change(paragraph.Runs[r].Format));
            }

            paragraph.MarkFormat = change(paragraph.MarkFormat);
            paragraph.Normalize();
        }

        Changed();
    }

    /// <summary>A document with the plain text: one paragraph per line ("\n", "\r\n" or "\r"), in one format.</summary>
    public static NTRichDocument FromText(string text, NTCharFormat format, NTParaFormat? paraFormat = null)
    {
        NTRichDocument document = new(format, paraFormat);
        document.Paragraphs.Clear();
        string normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
        foreach (string line in normalized.Split('\n'))
        {
            NTRichParagraph paragraph = new(paraFormat ?? new NTParaFormat(), format);
            if (line.Length > 0)
            {
                paragraph.Runs.Add(new NTRichRun(line, format));
            }

            paragraph.Changed();
            document.Paragraphs.Add(paragraph);
        }

        document.Changed();
        return document;
    }
}
