// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>Tables: RichEdit's row and cell marks in Text, editing in cells, rows and columns, column resizing.</summary>
public class RichTextBoxTableTests : HeadlessTest
{
    // RichEdit's table structure: a row starts with U+FFF9 and a paragraph mark, a cell ends with \a, a row ends with
    // \a U+FFFB and a paragraph mark.
    private const string R = "￹\n";
    private const string E = "\a￻\n";

    private const string TableRtf = "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0 Arial;}}\\pard before\\par"
        + "\\trowd\\cellx1500\\cellx3000 \\pard\\intbl A\\cell B\\cell\\row "
        + "\\trowd\\cellx1500\\cellx3000 \\pard\\intbl C\\cell D\\cell\\row "
        + "\\pard after\\par}";

    private static (Form Form, RichTextBox Box) Create(int width = 400, int height = 300)
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ClientSize = new Size(width + 20, height + 20) };
        RichTextBox box = new() { Location = new Point(10, 10), Size = new Size(width, height), AcceptsTab = true };
        form.Controls.Add(box);
        form.Show();
        box.Focus();
        DoEvents();
        return (form, box);
    }

    [Fact]
    public void Text_HasRichEditTableMarks()
    {
        using RichTextBox box = new() { Rtf = TableRtf };
        Assert.Equal("before\n" + R + "A\aB" + E + R + "C\aD" + E + "after", box.Text);

        // Indexes are positions in that text, like RichEdit's.
        int b = box.Text.IndexOf('B');
        box.Select(b, 1);
        Assert.Equal("B", box.SelectedText);
        Assert.Equal(box.Text.IndexOf("after", StringComparison.Ordinal), box.Find("after"));

        // An empty selection is not left inside the marks.
        box.Select(box.Text.IndexOf('￹'), 0);
        Assert.Equal(box.Text.IndexOf('A'), box.SelectionStart);

        // The upstream RichEdit test.
        using RichTextBox upstream = new() { Rtf = "{\\rtf1\\ansi\\deff0\\trowd\\pard\\intbl Test\\cell Example\\cell Meow\\cell Woof\\cell \\row}" };
        Assert.Equal(2, upstream.Find("Test"));
        Assert.Equal(7, upstream.Find("Example"));
        Assert.Equal(15, upstream.Find("Meow"));
        Assert.Equal(20, upstream.Find("Woof"));
    }

    [Fact]
    public void Caret_MovesOverTheMarks()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.Rtf = TableRtf;
            HeadlessWindow window = WindowOf(form);
            string text = box.Text;
            box.Select(text.IndexOf('A') + 1, 0);
            window.KeyPress(Keys.Right);
            Assert.Equal(text.IndexOf('B'), box.SelectionStart);
            window.KeyPress(Keys.End);
            window.KeyPress(Keys.Right);
            Assert.Equal(text.IndexOf('C'), box.SelectionStart);
            window.KeyPress(Keys.Left);
            Assert.Equal(text.IndexOf('B') + 1, box.SelectionStart);
            box.Select(text.IndexOf('D') + 1, 0);
            window.KeyPress(Keys.Right);
            Assert.Equal(text.IndexOf("after", StringComparison.Ordinal), box.SelectionStart);
            window.KeyPress(Keys.Left);
            Assert.Equal(text.IndexOf('D') + 1, box.SelectionStart);
            box.Select(text.IndexOf('A'), 0);
            window.KeyPress(Keys.Left);
            Assert.Equal("before".Length, box.SelectionStart);

            // Backspace at the start of a cell and Delete at its end do not merge cells.
            box.Select(text.IndexOf('B'), 0);
            window.KeyPress(Keys.Back);
            Assert.Equal(text, box.Text);
            Assert.Equal(text.IndexOf('A') + 1, box.SelectionStart);
            window.KeyPress(Keys.Delete);
            Assert.Equal(text, box.Text);
        }
    }

    [Fact]
    public void Enter_AddsAParagraphToTheCell_AndRtfKeepsIt()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.Rtf = TableRtf;
            HeadlessWindow window = WindowOf(form);
            box.Select(box.Text.IndexOf('A') + 1, 0);
            window.KeyPress(Keys.Enter);
            window.Type("second");
            Assert.Equal("before\n" + R + "A\nsecond\aB" + E + R + "C\aD" + E + "after", box.Text);

            // Typing at the end of the last cell stays in the cell.
            box.Select(box.Text.IndexOf('D') + 1, 0);
            window.Type("!");
            Assert.Contains("D!" + E + "after", box.Text, StringComparison.Ordinal);

            // The two paragraphs are one cell: the second one is below the first.
            int a = box.Text.IndexOf('A');
            int second = box.Text.IndexOf("second", StringComparison.Ordinal);
            Assert.Equal(box.GetPositionFromCharIndex(a).X, box.GetPositionFromCharIndex(second).X);
            Assert.True(box.GetPositionFromCharIndex(second).Y > box.GetPositionFromCharIndex(a).Y);
            Assert.True(box.GetPositionFromCharIndex(box.Text.IndexOf('C')).Y > box.GetPositionFromCharIndex(second).Y);

            // RTF: \par inside the cell.
            string rtf = box.Rtf!;
            Assert.Contains("A\\par", rtf, StringComparison.Ordinal);
            using RichTextBox other = new() { Rtf = rtf };
            Assert.Equal(box.Text, other.Text);
            Assert.True(other.NTRich.Document.SameCell(1, 2));

            // HTML: paragraphs in the cell.
            using RichTextBox fromHtml = new() { Html = box.Html };
            Assert.Equal(box.Text.Replace("before\n", string.Empty).Replace("after", string.Empty), fromHtml.Text.Replace("before\n", string.Empty).Replace("after", string.Empty));

            // Backspace at the start of the second paragraph merges it into the first one (same cell).
            box.Select(box.Text.IndexOf("second", StringComparison.Ordinal), 0);
            window.KeyPress(Keys.Back);
            Assert.StartsWith("before\n" + R + "Asecond\aB", box.Text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Tab_MovesBetweenCells_AndAddsARowAtTheEnd()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.Rtf = TableRtf;
            HeadlessWindow window = WindowOf(form);
            box.Select(box.Text.IndexOf('A'), 0);
            window.KeyPress(Keys.Tab);
            Assert.Equal("B", box.SelectedText);
            window.KeyPress(Keys.Tab);
            Assert.Equal("C", box.SelectedText);
            window.KeyPress(Keys.Shift | Keys.Tab);
            Assert.Equal("B", box.SelectedText);

            box.Select(box.Text.IndexOf('D'), 0);
            window.KeyPress(Keys.Tab);
            Assert.Equal("before\n" + R + "A\aB" + E + R + "C\aD" + E + R + "\a" + E + "after", box.Text);
            Assert.Equal(box.Text.LastIndexOf('￹') + 2, box.SelectionStart);
            window.Type("x");
            Assert.Contains(R + "x\a" + E, box.Text, StringComparison.Ordinal);

            box.Undo();
            box.Undo();
            Assert.Equal("before\n" + R + "A\aB" + E + R + "C\aD" + E + "after", box.Text);
        }
    }

    [Fact]
    public void RowsAndColumns_InsertAndDelete()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.Rtf = TableRtf;
            string original = box.Text;
            box.Select(box.Text.IndexOf('A'), 0);
            box.ExecuteCommand(RichTextBoxCommand.InsertRowBelow);
            Assert.Equal("before\n" + R + "A\aB" + E + R + "\a" + E + R + "C\aD" + E + "after", box.Text);
            Assert.Equal(box.Text.IndexOf(R + "\a", StringComparison.Ordinal) + 2, box.SelectionStart);
            box.ExecuteCommand(RichTextBoxCommand.DeleteRow);
            Assert.Equal(original, box.Text);

            box.Select(box.Text.IndexOf('C'), 0);
            box.ExecuteCommand(RichTextBoxCommand.InsertRowAbove);
            Assert.Equal("before\n" + R + "A\aB" + E + R + "\a" + E + R + "C\aD" + E + "after", box.Text);
            box.Undo();
            Assert.Equal(original, box.Text);

            box.Select(box.Text.IndexOf('A'), 0);
            box.ExecuteCommand(RichTextBoxCommand.InsertColumnRight);
            Assert.Equal("before\n" + R + "A\a\aB" + E + R + "C\a\aD" + E + "after", box.Text);
            NTRichTable table = box.NTRich.Document.Paragraphs[1].Format.Cell!.Table;
            Assert.Equal(3, table.ColumnCount);
            Assert.Equal([1, 2], box.NTRich.Document.Paragraphs.Where(p => p.Format.Cell?.Row == 0).Select(p => p.Format.Cell!.Column).Skip(1));
            box.ExecuteCommand(RichTextBoxCommand.InsertColumnLeft);
            Assert.Equal("before\n" + R + "A\a\a\aB" + E + R + "C\a\a\aD" + E + "after", box.Text);
            box.ExecuteCommand(RichTextBoxCommand.DeleteColumn);
            box.ExecuteCommand(RichTextBoxCommand.DeleteColumn);
            Assert.Equal(original, box.Text);
            Assert.Equal(2, box.NTRich.Document.Paragraphs[1].Format.Cell!.Table.ColumnCount);

            // The RTF of the edited table.
            box.Select(box.Text.IndexOf('B'), 0);
            box.ExecuteCommand(RichTextBoxCommand.InsertColumnRight);
            using (RichTextBox copy = new() { Rtf = box.Rtf })
            {
                Assert.Equal(box.Text, copy.Text);
                Assert.Equal(3, copy.NTRich.Document.Paragraphs[1].Format.Cell!.Table.ColumnCount);
            }

            box.ExecuteCommand(RichTextBoxCommand.DeleteTable);
            Assert.Equal("before\nafter", box.Text);
            box.Undo();
            Assert.Equal("before\n" + R + "A\aB\a" + E + R + "C\aD\a" + E + "after", box.Text);

            // Outside a table the commands do nothing.
            box.Select(0, 0);
            box.ExecuteCommand(RichTextBoxCommand.InsertRowBelow);
            box.ExecuteCommand(RichTextBoxCommand.DeleteColumn);
            Assert.Equal("before\n" + R + "A\aB\a" + E + R + "C\aD\a" + E + "after", box.Text);
        }
    }

    [Fact]
    public void WholeRows_AreDeletedAndCopiedAsRows()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.Rtf = TableRtf;
            string text = box.Text;

            // The first row with its marks.
            int start = text.IndexOf('￹');
            int end = text.IndexOf(E, StringComparison.Ordinal) + E.Length;
            box.Select(start, end - start);
            NTRichDocument fragment = box.NTRich.GetSelectedFragment();
            Assert.True(fragment.Paragraphs[0].IsCell);
            Assert.Equal(R + "A\aB" + E, fragment.Text);
            Assert.Equal("A\tB\n", fragment.PlainText());

            WindowOf(form).KeyPress(Keys.Delete);
            Assert.Equal("before\n" + R + "C\aD" + E + "after", box.Text);

            // Pasted back as a row at the start of a paragraph.
            box.Select(0, 0);
            box.NTRich.InsertUserFragment(fragment, NTUndoNames.Paste);
            Assert.Equal(R + "A\aB" + E + "before\n" + R + "C\aD" + E + "after", box.Text);

            // A selection across cells clears their text.
            box.Rtf = TableRtf;
            text = box.Text;
            box.Select(text.IndexOf('A'), text.IndexOf('D') - text.IndexOf('A'));
            WindowOf(form).KeyPress(Keys.Delete);
            Assert.Equal("before\n" + R + "\a" + E + R + "\aD" + E + "after", box.Text);
        }
    }

    [Fact]
    public void Html_KeepsCellParagraphsAndColumnWidths()
    {
        NTCharFormat format = new() { FontFamily = "Arial", Size = 10 };
        NTRichDocument document = RichTextConverter.RtfToDocument(
            "{\\rtf1\\ansi\\trowd\\cellx1500\\cellx4500\\pard\\intbl one\\par two\\cell B\\cell\\row\\pard end\\par}", format);
        Assert.Equal(R + "one\ntwo\aB" + E + "end", document.Text);
        string html = RichTextConverter.DocumentToHtml(document);
        Assert.Contains("width:100px", html, StringComparison.Ordinal);
        Assert.Contains("width:200px", html, StringComparison.Ordinal);
        NTRichDocument back = RichTextConverter.HtmlToDocument(html, format);
        Assert.Equal(document.Text, back.Text);
        Assert.Equal([100, 200], back.Paragraphs[0].Format.Cell!.Table.ColumnWidths);
        Assert.True(back.SameCell(0, 1));
    }

    [Fact]
    public void ColumnBorder_DragResizesTheColumn()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.Rtf = TableRtf;
            NTRichTextEditor editor = box.NTRich;
            Assert.Equal([100, 100], editor.Document.Paragraphs[1].Format.Cell!.Table.ColumnWidths);
            Point a = box.GetPositionFromCharIndex(box.Text.IndexOf('A'));
            Point b = box.GetPositionFromCharIndex(box.Text.IndexOf('B'));

            // The border between the columns, between the text of A and B.
            int border = b.X - 5;
            Point inBox = new(border, a.Y + 2);
            Assert.NotNull(editor.ColumnBorderAt(inBox));
            Assert.Null(editor.ColumnBorderAt(new Point(a.X + 20, a.Y + 2)));

            Point Window(Point p) => form.PointToClient(box.PointToScreen(p));
            HeadlessWindow window = WindowOf(form);
            Point from = Window(inBox);
            window.MouseMove(from.X, from.Y);
            Assert.Equal(Cursors.VSplit, box.NTCurrentCursor);
            window.MouseDown(from.X, from.Y);
            window.MouseMove(from.X + 40, from.Y);
            window.MouseUp(from.X + 40, from.Y);
            Assert.Equal([140, 100], editor.Document.Paragraphs[1].Format.Cell!.Table.ColumnWidths);
            Assert.Equal(b.X + 40, box.GetPositionFromCharIndex(box.Text.IndexOf('B')).X);

            // One undo step; the RTF has the new width.
            Assert.Contains("\\cellx2100", box.Rtf, StringComparison.Ordinal);
            box.Undo();
            Assert.Equal([100, 100], editor.Document.Paragraphs[1].Format.Cell!.Table.ColumnWidths);
        }
    }

    [Fact]
    public void Toolbar_TableMenu_RunsTheCommands()
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ClientSize = new Size(700, 300) };
        RichTextBox box = new() { Location = new Point(10, 10), Size = new Size(680, 280), ShowToolbar = true };
        form.Controls.Add(box);
        form.Show();
        DoEvents();
        using (form)
        {
            box.Rtf = TableRtf;
            box.Select(box.Text.IndexOf('A'), 0);
            ToolStripDropDownButton table = (ToolStripDropDownButton)box.NTToolbar!.ItemOf("InsertTable")!;
            ToolStripItem insertRow = table.DropDown.Items["InsertRowBelow"]!;
            Assert.Equal(SR.RichTextBoxToolbar_InsertRowBelow, insertRow.Text);
            insertRow.PerformClick();
            Assert.Equal("before\n" + R + "A\aB" + E + R + "\a" + E + R + "C\aD" + E + "after", box.Text);
            table.DropDown.Items["DeleteTable"]!.PerformClick();
            Assert.Equal("before\nafter", box.Text);
        }
    }
}
