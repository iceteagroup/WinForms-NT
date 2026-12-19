// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>Right-to-left and mixed-direction rich text: visual caret positions, hit testing, caret movement, selection.</summary>
public class RichTextBoxBidiTests : HeadlessTest
{
    // "abc " + Hebrew alef bet gimel + " def"
    private const string Mixed = "abc אבג def";

    private static (Form Form, RichTextBox Box) Create(int width = 400, int height = 200)
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ClientSize = new Size(width + 20, height + 20) };
        RichTextBox box = new() { Location = new Point(10, 10), Size = new Size(width, height) };
        form.Controls.Add(box);
        form.Show();
        box.Focus();
        DoEvents();
        return (form, box);
    }

    private static int X(RichTextBox box, int index) => box.GetPositionFromCharIndex(index).X;

    [Fact]
    public void MixedLine_IsLaidOutInVisualOrder_AcrossRuns()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.Text = Mixed;

            // The Hebrew word in another format: the reordering crosses the runs.
            box.Select(5, 1);
            box.SelectionFont = new Font(box.Font, FontStyle.Bold);

            // The Hebrew characters are reversed: the caret between the first two is right of the one between the last two;
            // at the ends of the word, the caret stays with the left-to-right text (after "abc ", before " def").
            Assert.True(X(box, 5) > X(box, 6));
            Assert.True(X(box, 3) < X(box, 4));
            Assert.True(X(box, 4) < X(box, 6));
            Assert.True(X(box, 7) > X(box, 5));
            Assert.True(X(box, 8) > X(box, 7));

            // Hit testing: the right half of the first Hebrew character puts the caret before it, its left half after it.
            int y = box.GetPositionFromCharIndex(0).Y + 3;
            int alefRight = X(box, 7);
            int alefLeft = X(box, 5);
            Assert.Equal(4, box.GetCharIndexFromPosition(new Point(alefRight - 1, y)));
            Assert.Equal(5, box.GetCharIndexFromPosition(new Point(alefLeft + 1, y)));
        }
    }

    [Fact]
    public void ArrowKeys_MoveVisually_OnMixedLines()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.Text = Mixed + "\nnext";
            HeadlessWindow window = WindowOf(form);
            box.Select(0, 0);
            List<int> visited = [0];
            int x = X(box, 0);
            for (int i = 0; i < Mixed.Length; i++)
            {
                window.KeyPress(Keys.Right);
                Assert.True(X(box, box.SelectionStart) > x, $"step {i}: {box.SelectionStart}");
                x = X(box, box.SelectionStart);
                visited.Add(box.SelectionStart);
            }

            // Every position of the line was visited once, the Hebrew word from its end to its start.
            Assert.Equal(Mixed.Length + 1, visited.Distinct().Count());
            Assert.True(visited.IndexOf(4) < visited.IndexOf(6) && visited.IndexOf(6) < visited.IndexOf(5) && visited.IndexOf(5) < visited.IndexOf(7));

            // Past the visual end: the next line.
            window.KeyPress(Keys.Right);
            Assert.Equal(Mixed.Length + 1, box.SelectionStart);
            window.KeyPress(Keys.Left);
            Assert.Equal(visited[^1], box.SelectionStart);

            // Shift extends the logical selection.
            box.Select(3, 0);
            window.KeyPress(Keys.Shift | Keys.Right);
            window.KeyPress(Keys.Shift | Keys.Right);
            Assert.Equal(3, box.SelectionStart);
            Assert.True(box.SelectionLength > 0);
        }
    }

    [Fact]
    public void RightToLeftParagraph_StartsAtTheRight()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.Text = "שלום world";
            int rightEdge = X(box, 0);
            Assert.True(X(box, 1) < rightEdge);
            box.RightToLeft = RightToLeft.Yes;
            DoEvents();

            // Right aligned; the first (Hebrew) character is at the right end, the Latin word at the left.
            Assert.True(X(box, 0) > 300);
            Assert.True(X(box, 1) < X(box, 0));
            Assert.True(X(box, 5) < X(box, 4));
            Assert.True(X(box, 6) < X(box, 9));
            Assert.True(X(box, 10) < X(box, 6));

            // Left moves forward in reading order (to the left) and Home goes to the start of the line, at the right.
            HeadlessWindow window = WindowOf(form);
            box.Select(0, 0);
            window.KeyPress(Keys.Left);
            Assert.Equal(1, box.SelectionStart);
            window.KeyPress(Keys.End);
            Assert.Equal(box.TextLength, box.SelectionStart);
            window.KeyPress(Keys.Home);
            Assert.Equal(0, box.SelectionStart);

            // An RTL paragraph in RTF.
            using RichTextBox rtf = new() { Rtf = "{\\rtf1\\ansi\\pard\\rtlpar abc\\par}" };
            Assert.True(rtf.NTRich.Document.Paragraphs[0].Format.RightToLeft);
        }
    }

    [Fact]
    public void RightToLeftParagraph_HasItsIndentsAndMarkerAtTheRight()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.Rtf = "{\\rtf1\\ansi\\pard\\rtlpar \\u1513?\\u1500?\\par\\pard\\rtlpar\\li720 \\u1513?\\u1500?\\par"
                + "\\pard\\rtlpar{\\*\\pn\\pnlvlblt{\\pntxtb\\'B7}}\\fi-360\\li360 \\u1513?\\u1500?\\par}";
            NTRichDocument document = box.NTRich.Document;
            int plain = X(box, document.ParagraphStart(0));
            int indented = X(box, document.ParagraphStart(1));
            Assert.Equal(48, plain - indented);
            Assert.Equal(NTRichNumbering.Bullet, document.Paragraphs[2].Format.Numbering);
            Assert.True(X(box, document.ParagraphStart(2)) < plain - 10);
        }
    }

    [Fact]
    public void Selection_IsHighlightedOnTheVisualCharacters()
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ClientSize = new Size(420, 120) };
        RichTextBox box = new() { Location = new Point(10, 10), Size = new Size(400, 100), BorderStyle = BorderStyle.None, Font = new Font(Control.DefaultFont.FontFamily, 14) };
        form.Controls.Add(box);
        using (form)
        {
            form.Show();
            box.Text = Mixed;

            // "c" and the first Hebrew character: two separate places on the screen.
            box.Select(2, 3);
            box.Focus();
            DoEvents();
            using Bitmap shot = Snapshot(form, "RichTextBox_Bidi");
            Color highlight = NTTheme.Resolve(SystemColors.Highlight);
            bool Highlighted(int x)
            {
                Point p = form.PointToClient(box.PointToScreen(new Point(x, box.GetPositionFromCharIndex(0).Y + 4)));
                return shot.GetPixel(p.X, p.Y).ToArgb() == highlight.ToArgb();
            }

            // Alef is between the carets of positions 5 (its left) and 7 (its right); bet is left of it.
            Assert.True(Highlighted((X(box, 5) + X(box, 7)) / 2));
            Assert.False(Highlighted((X(box, 6) + X(box, 5)) / 2));
            Assert.True(Highlighted((X(box, 2) + X(box, 3)) / 2));
            Assert.False(Highlighted((X(box, 0) + X(box, 1)) / 2));
        }
    }
}
