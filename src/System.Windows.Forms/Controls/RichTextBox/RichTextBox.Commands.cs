// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Globalization;

namespace System.Windows.Forms;

// WinForms-NT extension from the Wisej.NET RichTextBox: the editing commands of the toolbar (ExecuteCommand).
public partial class RichTextBox
{
    // The limits of InsertTable.
    private const int NTMaxTableRows = 100;
    private const int NTMaxTableColumns = 30;

    // The indent step of Indent and Outdent outside lists, and of a list level.
    private const int NTIndentStep = 40;
    private const int NTListIndentStep = 24;

    /// <summary>
    ///  WinForms-NT: applies an editing command to the current selection, as the toolbar does.
    /// </summary>
    /// <param name="command">The command.</param>
    /// <param name="argument">
    ///  The command's argument: a CSS color, an address, an HTML fragment, plain text, a block tag, a font name, a size in
    ///  points or a table size ("3x4"). See <see cref="RichTextBoxCommand"/>.
    /// </param>
    /// <remarks>
    ///  <para>
    ///   Like the user, a command cannot edit a read-only or disabled editor (<see cref="RichTextBoxCommand.SelectAll"/>
    ///   still works). An unsafe address, a font name with quotes or semicolons and a size that is not a number are ignored.
    ///  </para>
    /// </remarks>
    public void ExecuteCommand(RichTextBoxCommand command, string? argument = null)
    {
        if (!Enum.IsDefined(command))
        {
            throw new InvalidEnumArgumentException(nameof(command), (int)command, typeof(RichTextBoxCommand));
        }

        NTRichTextEditor editor = NTRich;
        if (command == RichTextBoxCommand.SelectAll)
        {
            editor.SelectAll();
            return;
        }

        if (ReadOnly || !Enabled)
        {
            return;
        }

        switch (command)
        {
            case RichTextBoxCommand.Undo:
                editor.Undo();
                break;
            case RichTextBoxCommand.Redo:
                editor.Redo();
                break;
            case RichTextBoxCommand.Bold:
                editor.ToggleStyle(FontStyle.Bold);
                break;
            case RichTextBoxCommand.Italic:
                editor.ToggleStyle(FontStyle.Italic);
                break;
            case RichTextBoxCommand.Underline:
                editor.ToggleStyle(FontStyle.Underline);
                break;
            case RichTextBoxCommand.Strikethrough:
                editor.ToggleStyle(FontStyle.Strikeout);
                break;
            case RichTextBoxCommand.Superscript:
            case RichTextBoxCommand.Subscript:
                NTRichScript script = command == RichTextBoxCommand.Superscript ? NTRichScript.Superscript : NTRichScript.Subscript;
                bool all = editor.SelectionCharFormats().All(f => f.Script == script);
                editor.FormatSelection(f => f with { Script = all ? NTRichScript.None : script });
                break;
            case RichTextBoxCommand.ForeColor:
                {
                    Color color = NTParseCommandColor(argument);
                    editor.FormatSelection(f => f with { ForeColor = color });
                    break;
                }

            case RichTextBoxCommand.BackColor:
                {
                    Color color = NTParseCommandColor(argument);
                    editor.FormatSelection(f => f with { BackColor = color });
                    break;
                }

            case RichTextBoxCommand.BulletedList:
            case RichTextBoxCommand.NumberedList:
                {
                    NTRichNumbering numbering = command == RichTextBoxCommand.BulletedList ? NTRichNumbering.Bullet : NTRichNumbering.Decimal;
                    bool isList = NTCommonParagraph(f => f.Numbering == numbering) is (true, true);
                    editor.FormatSelectionParagraphs(f => editor.WithNumbering(f, isList ? NTRichNumbering.None : numbering));
                    break;
                }

            case RichTextBoxCommand.Indent:
                editor.FormatSelectionParagraphs(f => f.Numbering != NTRichNumbering.None
                    ? f with { ListLevel = Math.Min(8, f.ListLevel + 1), LeftIndent = f.LeftIndent + NTListIndentStep }
                    : f with { LeftIndent = f.LeftIndent + NTIndentStep });
                break;
            case RichTextBoxCommand.Outdent:
                editor.FormatSelectionParagraphs(f => f.Numbering != NTRichNumbering.None
                    ? f.ListLevel > 0
                        ? f with { ListLevel = f.ListLevel - 1, LeftIndent = Math.Max(-f.FirstLineIndent, f.LeftIndent - NTListIndentStep) }
                        : editor.WithNumbering(f, NTRichNumbering.None)
                    : f with { LeftIndent = Math.Max(Math.Max(0, -f.FirstLineIndent), f.LeftIndent - NTIndentStep) });
                break;
            case RichTextBoxCommand.AlignLeft:
                editor.FormatSelectionParagraphs(f => f with { Alignment = NTRichAlignment.Left });
                break;
            case RichTextBoxCommand.AlignCenter:
                editor.FormatSelectionParagraphs(f => f with { Alignment = NTRichAlignment.Center });
                break;
            case RichTextBoxCommand.AlignRight:
                editor.FormatSelectionParagraphs(f => f with { Alignment = NTRichAlignment.Right });
                break;
            case RichTextBoxCommand.Justify:
                editor.FormatSelectionParagraphs(f => f with { Alignment = NTRichAlignment.Justify });
                break;
            case RichTextBoxCommand.FormatBlock:
                NTFormatBlock(argument);
                break;
            case RichTextBoxCommand.CreateLink:
                NTCreateLink(argument);
                break;
            case RichTextBoxCommand.Unlink:
                NTUnlink();
                break;
            case RichTextBoxCommand.RemoveFormat:
                {
                    NTCharFormat plain = editor.BaseFormat;
                    editor.FormatSelection(f => plain with { Link = f.Link, Protected = f.Protected });
                    break;
                }

            case RichTextBoxCommand.InsertHtml:
                {
                    editor.InsertUserFragment(NTHtmlFragment(argument), NTUndoNames.Unknown);
                    break;
                }

            case RichTextBoxCommand.InsertText:
                editor.InsertUserText(NTNormalizeLineBreaks(argument), typing: false);
                break;
            case RichTextBoxCommand.FontName:
                if (NTIsFontName(argument))
                {
                    string family = argument!.Trim();
                    editor.FormatSelection(f => f with { FontFamily = family });
                }

                break;
            case RichTextBoxCommand.FontSize:
                if (double.TryParse(argument, NumberStyles.Float, CultureInfo.InvariantCulture, out double points) && points >= 1 && points <= 1638)
                {
                    float size = (float)points;
                    editor.FormatSelection(f => f with { Size = size });
                }

                break;
            case RichTextBoxCommand.InsertTable:
                {
                    string[] parts = (argument ?? string.Empty).Split('x', 'X');
                    if (parts.Length == 2 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int rows)
                        && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int columns) && rows >= 1 && columns >= 1)
                    {
                        NTInsertTable(Math.Min(rows, NTMaxTableRows), Math.Min(columns, NTMaxTableColumns));
                    }

                    break;
                }

            // The table of the caret (nothing outside a table).
            case RichTextBoxCommand.InsertRowAbove:
                editor.InsertRow(below: false);
                break;
            case RichTextBoxCommand.InsertRowBelow:
                editor.InsertRow(below: true);
                break;
            case RichTextBoxCommand.InsertColumnLeft:
                editor.InsertColumn(right: false);
                break;
            case RichTextBoxCommand.InsertColumnRight:
                editor.InsertColumn(right: true);
                break;
            case RichTextBoxCommand.DeleteRow:
                editor.DeleteRow();
                break;
            case RichTextBoxCommand.DeleteColumn:
                editor.DeleteColumn();
                break;
            case RichTextBoxCommand.DeleteTable:
                editor.DeleteTable();
                break;
        }
    }

    /// <summary>
    ///  An HTML fragment to insert: sanitized, without its final paragraph mark, and with one space kept at each end
    ///  (" <b>x</b>" inserted after a word needs its space, which sanitizing trims).
    /// </summary>
    private NTRichDocument NTHtmlFragment(string? html)
    {
        NTRichTextEditor editor = NTRich;
        NTCharFormat format = editor.Document.InsertionFormat(editor.SelectionStart);
        NTRichDocument fragment = RichTextConverter.HtmlToDocument(html ?? string.Empty, format with { Link = null });
        NTTrimFinalParagraph(fragment);
        if (!string.IsNullOrEmpty(html) && fragment.Length > 0)
        {
            NTRichParagraph first = fragment.Paragraphs[0];
            NTRichParagraph last = fragment.Paragraphs[^1];
            if (char.IsWhiteSpace(html[0]) && first.Runs.Count > 0 && !first.Text.StartsWith(' '))
            {
                first.Runs.Insert(0, new NTRichRun(" ", first.Runs[0].Format));
                first.Normalize();
            }

            if (char.IsWhiteSpace(html[^1]) && last.Runs.Count > 0 && !last.Text.EndsWith(' '))
            {
                last.Runs.Add(new NTRichRun(" ", last.Runs[^1].Format));
                last.Normalize();
            }

            fragment.Changed();
        }

        return fragment;
    }

    /// <summary>A font name that cannot be misread (no quotes, semicolons, braces or brackets).</summary>
    private static bool NTIsFontName(string? name)
        => !string.IsNullOrWhiteSpace(name) && name.Length <= 100 && name.IndexOfAny(['\'', '"', ';', '{', '}', '<', '>', '\\', '(', ')']) < 0;

    /// <summary>A CSS color argument; transparent, empty or unknown is the automatic color.</summary>
    private static Color NTParseCommandColor(string? argument) => RichTextConverter.ParseCssColor(argument!) ?? Color.Empty;

    // The character format of the block elements (as the HTML reader gives it).
    private static (float Size, bool Bold)? NTHeadingFormat(string? block) => block switch
    {
        "h1" => (24, true),
        "h2" => (18, true),
        "h3" => (14, true),
        _ => null,
    };

    private const string NTCodeFont = "Courier New";

    /// <summary>Changes the block element of the selected paragraphs (paragraph, headings, quote, code).</summary>
    private void NTFormatBlock(string? tag)
    {
        tag = tag?.Trim().ToLowerInvariant();
        if (tag is not ("p" or "h1" or "h2" or "h3" or "blockquote" or "pre"))
        {
            return;
        }

        NTRichTextEditor editor = NTRich;
        (int first, int last) = editor.SelectionParagraphs();
        NTRichDocument document = editor.Document;
        int start = document.ParagraphStart(first);
        int end = document.ParagraphEnd(last);
        string? block = tag == "p" ? null : tag;

        // The character format: the heading or code style is removed, the new one applied, to the whole paragraphs.
        NTCharFormat baseFormat = editor.BaseFormat;
        Func<NTCharFormat, NTCharFormat> characters = f =>
        {
            NTCharFormat result = f;
            foreach (string? old in (ReadOnlySpan<string?>)["h1", "h2", "h3"])
            {
                if (NTHeadingFormat(old) is { } heading && result.Size == heading.Size && result.Bold)
                {
                    result = result.WithStyle(FontStyle.Bold, baseFormat.Bold) with { Size = baseFormat.Size };
                }
            }

            if (string.Equals(result.FontFamily, NTCodeFont, StringComparison.OrdinalIgnoreCase) && block != "pre")
            {
                result = result with { FontFamily = baseFormat.FontFamily };
            }

            if (NTHeadingFormat(block) is { } style)
            {
                result = result.WithStyle(FontStyle.Bold, style.Bold) with { Size = style.Size };
            }
            else if (block == "pre")
            {
                result = result with { FontFamily = NTCodeFont };
            }

            return result;
        };

        int anchor = editor.AnchorIndex;
        int caret = editor.CaretIndex;
        editor.Select(start, end);
        editor.FormatSelection(characters);
        editor.FormatSelectionParagraphs(f =>
        {
            int left = f.LeftIndent;
            if (f.Block == "blockquote" && block != "blockquote")
            {
                left = Math.Max(0, left - NTIndentStep);
            }
            else if (f.Block != "blockquote" && block == "blockquote")
            {
                left += NTIndentStep;
            }

            return f with { Block = block, LeftIndent = left, SpaceAfter = NTHeadingFormat(block) is null ? (NTHeadingFormat(f.Block) is null ? f.SpaceAfter : 0) : 8 };
        });
        editor.Select(anchor, caret);
    }

    private void NTCreateLink(string? address)
    {
        string? url = RichTextConverter.SafeUrl(address!, false);
        if (url is null)
        {
            return;
        }

        NTRichTextEditor editor = NTRich;
        if (editor.SelectionLength == 0)
        {
            // Without a selection, the address is inserted as the link's text.
            int start = editor.SelectionStart;
            NTCharFormat format = editor.Document.InsertionFormat(start) with { Link = url };
            NTRichDocument fragment = new(editor.BaseFormat);
            fragment.Paragraphs[0].Runs.Add(new NTRichRun(url, format));
            fragment.Paragraphs[0].Changed();
            fragment.Changed();
            editor.InsertUserFragment(fragment, NTUndoNames.Unknown);
            return;
        }

        editor.FormatSelection(f => f with { Link = url });
    }

    private void NTUnlink()
    {
        NTRichTextEditor editor = NTRich;
        if (editor.SelectionLength == 0)
        {
            // The link at the caret.
            (int p, int offset) = editor.Document.Locate(editor.CaretIndex);
            NTRichParagraph paragraph = editor.Document.Paragraphs[p];
            string? link = offset < paragraph.Length ? paragraph.FormatAt(offset).Link : null;
            link ??= offset > 0 ? paragraph.FormatAt(offset - 1).Link : null;
            if (link is null)
            {
                return;
            }

            int s = offset;
            int e = offset;
            while (s > 0 && paragraph.FormatAt(s - 1).Link == link)
            {
                s--;
            }

            while (e < paragraph.Length && paragraph.FormatAt(e).Link == link)
            {
                e++;
            }

            int start = editor.Document.ParagraphStart(p);
            int caret = editor.CaretIndex;
            editor.Select(start + s, start + e);
            editor.FormatSelection(f => f with { Link = null });
            editor.Select(caret, caret);
            return;
        }

        editor.FormatSelection(f => f with { Link = null });
    }

    /// <summary>Inserts an empty table of <paramref name="rows"/> by <paramref name="columns"/> at the caret.</summary>
    private void NTInsertTable(int rows, int columns)
    {
        NTRichTextEditor editor = NTRich;
        NTRichDocument document = editor.Document;
        (int p, int offset) = document.Locate(editor.SelectionStart);
        if (document.Paragraphs[p].IsCell)
        {
            return;
        }

        int available = Math.Max(columns * 24, editor.TextArea.Width - 8);
        int width = Math.Max(24, Math.Min(160, available / columns));
        NTRichTable table = new(Enumerable.Repeat(width, columns).ToArray());
        NTCharFormat format = editor.Document.InsertionFormat(editor.SelectionStart) with { Link = null };
        NTRichDocument fragment = new(editor.BaseFormat);
        fragment.Paragraphs.Clear();
        NTParaFormat current = document.Paragraphs[p].Format;
        if (offset > 0)
        {
            // The text before the caret stays a paragraph of its own.
            fragment.Paragraphs.Add(new NTRichParagraph(current, format));
        }

        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < columns; c++)
            {
                fragment.Paragraphs.Add(new NTRichParagraph(new NTParaFormat { Cell = new NTRichTableCell(table, r, c) }, format));
            }
        }

        fragment.Paragraphs.Add(new NTRichParagraph(current, format));
        fragment.Changed();
        int first = p + (offset > 0 ? 1 : 0);
        if (editor.InsertUserFragment(fragment, NTUndoNames.Unknown))
        {
            // The caret goes into the first cell.
            int start = document.ParagraphStart(first);
            editor.Select(start, start);
        }
    }

    /// <summary>WinForms-NT: inserts a picture at the caret (PNG and JPEG are kept as they are, other images as PNG).</summary>
    internal void NTInsertPicture(byte[] data)
    {
        NTRichPicture? picture = NTRichPicture.FromData(data);
        if (picture is null)
        {
            using Image image = Image.FromStream(new MemoryStream(data));
            picture = NTRichPicture.FromImage(image);
        }

        NTRichTextEditor editor = NTRich;

        // A picture wider than the view is scaled down to fit.
        int maxWidth = Math.Max(16, editor.TextArea.Width - 8);
        if (picture.Width > maxWidth)
        {
            picture = new NTRichPicture(picture.Data, picture.Type, maxWidth, Math.Max(1, (int)Math.Round((double)picture.Height * maxWidth / picture.Width)));
        }

        NTCharFormat format = editor.Document.InsertionFormat(editor.SelectionStart) with { Link = null };
        NTRichDocument fragment = new(editor.BaseFormat);
        fragment.Paragraphs[0].Runs.Add(NTRichRun.ForPicture(picture, format));
        fragment.Paragraphs[0].Changed();
        fragment.Changed();
        editor.InsertUserFragment(fragment, NTUndoNames.Unknown);
    }
}
