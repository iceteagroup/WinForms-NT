// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>Editing, the selection API, undo, clipboard and coordinates of the rich text box.</summary>
public class RichTextBoxEditingTests : HeadlessTest
{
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
    public void Typing_InheritsTheFormatAtTheCaret()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.Text = "ab";
            box.Select(0, 1);
            box.SelectionFont = new Font(box.Font, FontStyle.Bold);
            box.Select(1, 0);
            WindowOf(form).Type("X");
            Assert.Equal("aXb", box.Text);
            box.Select(1, 1);
            Assert.True(box.SelectionFont!.Bold);
            box.Select(2, 1);
            Assert.False(box.SelectionFont!.Bold);

            // A format set on an empty selection applies to the next typed text.
            box.Select(3, 0);
            box.SelectionColor = Color.Red;
            WindowOf(form).Type("r");
            box.Select(3, 1);
            Assert.Equal(Color.Red, box.SelectionColor);
            Assert.Equal("aXbr", box.Text);
        }
    }

    [Fact]
    public void Enter_SplitsAndBackspace_MergesParagraphs()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.Text = "hello";
            box.Select(0, 5);
            box.SelectionAlignment = HorizontalAlignment.Center;
            box.Select(2, 0);
            WindowOf(form).KeyPress(Keys.Enter);
            Assert.Equal("he\nllo", box.Text);
            Assert.Equal(["he", "llo"], box.Lines);
            Assert.Equal(3, box.SelectionStart);
            box.Select(4, 0);
            Assert.Equal(HorizontalAlignment.Center, box.SelectionAlignment);

            box.Select(3, 0);
            WindowOf(form).KeyPress(Keys.Back);
            Assert.Equal("hello", box.Text);
            Assert.Equal(2, box.SelectionStart);

            box.Select(2, 0);
            WindowOf(form).KeyPress(Keys.Delete);
            Assert.Equal("helo", box.Text);
        }
    }

    [Fact]
    public void UndoRedo_TextAndFormatting()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            WindowOf(form).Type("abc def");
            Assert.True(box.CanUndo);
            Assert.Equal(SR.RichTextBox_IDTyping, box.UndoActionName);

            box.Select(0, 3);
            box.SelectionFont = new Font(box.Font, FontStyle.Italic);
            Assert.Equal(SR.RichTextBox_IDUnknown, box.UndoActionName);
            box.Undo();
            box.Select(0, 3);
            Assert.False(box.SelectionFont!.Italic);
            Assert.True(box.CanRedo);
            box.Redo();
            box.Select(0, 3);
            Assert.True(box.SelectionFont!.Italic);

            box.Undo();
            box.Undo();
            Assert.Equal(string.Empty, box.Text);
            box.Redo();
            Assert.Equal("abc def", box.Text);

            box.Select(0, 4);
            WindowOf(form).KeyPress(Keys.Delete);
            Assert.Equal("def", box.Text);
            Assert.Equal(SR.RichTextBox_IDDelete, box.UndoActionName);
            box.Undo();
            Assert.Equal("abc def", box.Text);
            Assert.Equal(0, box.SelectionStart);
            Assert.Equal(4, box.SelectionLength);
        }
    }

    [Fact]
    public void SelectionProperties_AreEmptyOnMixedSelections()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.Text = "one two\nthree";
            box.Select(0, 3);
            box.SelectionColor = Color.Blue;
            box.SelectionFont = new Font("Courier New", 14, FontStyle.Bold);
            box.SelectionBackColor = Color.Yellow;
            box.SelectionCharOffset = 4;
            box.SelectionProtected = true;

            box.Select(0, 7);
            Assert.Equal(Color.Empty, box.SelectionColor);
            Assert.Equal(Color.Empty, box.SelectionBackColor);
            Assert.Null(box.SelectionFont);
            Assert.Equal(0, box.SelectionCharOffset);
            Assert.False(box.SelectionProtected);

            box.Select(0, 3);
            Assert.Equal(Color.Blue, box.SelectionColor);
            Assert.Equal(Color.Yellow, box.SelectionBackColor);
            Assert.Equal(14f, box.SelectionFont!.SizeInPoints);
            Assert.True(box.SelectionFont.Bold);
            Assert.Equal(4, box.SelectionCharOffset);
            Assert.True(box.SelectionProtected);

            // Paragraph properties.
            box.Select(0, 1);
            box.SelectionIndent = 20;
            box.SelectionHangingIndent = 10;
            box.SelectionRightIndent = 5;
            box.SelectionTabs = [40, 80];
            box.SelectionAlignment = HorizontalAlignment.Right;
            Assert.Equal(20, box.SelectionIndent);
            Assert.Equal(10, box.SelectionHangingIndent);
            Assert.Equal(5, box.SelectionRightIndent);
            Assert.Equal([40, 80], box.SelectionTabs);
            box.Select(0, box.TextLength);
            Assert.Equal(0, box.SelectionIndent);
            Assert.Equal(0, box.SelectionHangingIndent);
            Assert.Equal(HorizontalAlignment.Left, box.SelectionAlignment);
            Assert.Empty(box.SelectionTabs);

            box.SelectionBullet = true;
            Assert.True(box.SelectionBullet);
            box.Select(9, 0);
            Assert.True(box.SelectionBullet);
            box.SelectionBullet = false;
            Assert.False(box.SelectionBullet);
            box.Select(0, box.TextLength);
            Assert.False(box.SelectionBullet);
        }
    }

    [Fact]
    public void ProtectedText_CannotBeChangedByTheUser()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.Text = "safe text";
            box.Select(0, 4);
            box.SelectionProtected = true;
            int raised = 0;
            box.Protected += (s, e) => raised++;
            box.Select(1, 0);
            WindowOf(form).Type("x");
            Assert.Equal("safe text", box.Text);
            Assert.True(raised > 0);

            box.Select(5, 0);
            WindowOf(form).Type("y");
            Assert.Equal("safe ytext", box.Text);
        }
    }

    [Fact]
    public void Rtf_SelectedRtf_And_TextRoundTrip()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.Rtf = RichTextBoxRenderingTests.SampleRtf;
            string text = box.Text;
            Assert.StartsWith("Rich Text\nPlain, bold", text, StringComparison.Ordinal);
            Assert.Contains("\uFFF9\nCell A\aCell B\a\uFFFB\n\uFFF9\nCell C\aCell D\a\uFFFB\n", text, StringComparison.Ordinal);

            string rtf = box.Rtf!;
            using RichTextBox other = new() { Rtf = rtf };
            Assert.Equal(text, other.Text);
            Assert.Equal(rtf, other.Rtf);

            int bold = text.IndexOf("bold", StringComparison.Ordinal);
            box.Select(bold, 4);
            string selected = box.SelectedRtf;
            Assert.Contains("\\b", selected, StringComparison.Ordinal);
            box.Select(0, 0);
            box.SelectedRtf = selected;
            Assert.StartsWith("boldRich", box.Text, StringComparison.Ordinal);
            box.Select(0, 4);
            Assert.True(box.SelectionFont!.Bold);
        }
    }

    [Fact]
    public void Clipboard_CopyPasteKeepsFormatting()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.Text = "red and plain";
            box.Select(0, 3);
            box.SelectionColor = Color.Red;
            box.Select(0, 7);
            box.Copy();
            Assert.True(Clipboard.ContainsData(DataFormats.Rtf));
            Assert.Equal("red and", Clipboard.GetText());
            Assert.True(box.CanPaste(DataFormats.GetFormat(DataFormats.Rtf)));

            box.Select(box.TextLength, 0);
            box.Paste();
            Assert.Equal("red and plainred and", box.Text);
            box.Select(13, 3);
            Assert.Equal(Color.Red, box.SelectionColor);

            box.Select(0, 4);
            box.Cut();
            Assert.Equal("and plainred and", box.Text);
            Assert.Equal(SR.RichTextBox_IDCut, box.UndoActionName);

            box.Select(0, 0);
            box.Paste(DataFormats.GetFormat(DataFormats.Text));
            Assert.Equal("red and plainred and", box.Text);
            box.Select(0, 3);
            Assert.NotEqual(Color.Red, box.SelectionColor);
        }
    }

    [Fact]
    public void Coordinates_And_Lines()
    {
        (Form form, RichTextBox box) = Create(200, 120);
        using (form)
        {
            box.Text = "first line\nsecond line that is long enough to wrap in the box\nthird";
            Assert.True(box.Lines.Length == 3);
            int second = box.GetFirstCharIndexFromLine(1);
            Assert.Equal(11, second);
            Assert.Equal(1, box.GetLineFromCharIndex(12));
            Assert.Equal(0, box.GetLineFromCharIndex(3));

            // The long paragraph wraps: more visual lines than paragraphs.
            int lastLine = box.GetLineFromCharIndex(box.TextLength);
            Assert.True(lastLine >= 3);

            Point p = box.GetPositionFromCharIndex(12);
            Assert.True(p.Y > box.GetPositionFromCharIndex(0).Y);
            Assert.Equal(12, box.GetCharIndexFromPosition(new Point(p.X + 1, p.Y + 2)));
            Assert.Equal(0, box.GetCharIndexFromPosition(new Point(0, 0)));
            Point end = box.GetPositionFromCharIndex(box.TextLength);
            Assert.True(end.Y > p.Y, $"end {end} p {p}");
            Assert.Equal(box.GetFirstCharIndexFromLine(lastLine), box.GetCharIndexFromPosition(new Point(1, end.Y + 2)));
        }
    }

    [Fact]
    public void Keyboard_Navigation_And_Shortcuts()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.Text = "one two three\nfour";
            box.Select(0, 0);
            HeadlessWindow window = WindowOf(form);
            window.KeyPress(Keys.Control | Keys.Right);
            Assert.Equal(4, box.SelectionStart);
            window.KeyPress(Keys.Shift | Keys.End);
            Assert.Equal("two three", box.SelectedText);
            window.KeyPress(Keys.Control | Keys.B);
            Assert.True(box.SelectionFont!.Bold);
            window.KeyPress(Keys.Control | Keys.E);
            Assert.Equal(HorizontalAlignment.Center, box.SelectionAlignment);
            window.KeyPress(Keys.Control | Keys.R);
            Assert.Equal(HorizontalAlignment.Right, box.SelectionAlignment);
            window.KeyPress(Keys.Control | Keys.L);
            Assert.Equal(HorizontalAlignment.Left, box.SelectionAlignment);
            window.KeyPress(Keys.Control | Keys.Shift | Keys.L);
            Assert.True(box.SelectionBullet);
            window.KeyPress(Keys.Control | Keys.Down);
            Assert.Equal(14, box.SelectionStart);
            window.KeyPress(Keys.Control | Keys.End);
            Assert.Equal(box.TextLength, box.SelectionStart);
            window.KeyPress(Keys.Control | Keys.Home);
            Assert.Equal(0, box.SelectionStart);

            box.RichTextShortcutsEnabled = false;
            box.Select(0, 3);
            window.KeyPress(Keys.Control | Keys.E);
            Assert.NotEqual(HorizontalAlignment.Center, box.SelectionAlignment);
        }
    }

    [Fact]
    public void Links_RaiseLinkClicked()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.Text = "visit https://example.com/ now";
            string? clicked = null;
            box.LinkClicked += (s, e) => clicked = e.LinkText;
            Point p = box.GetPositionFromCharIndex(10);
            WindowOf(form).Click(box.Left + p.X + 2, box.Top + p.Y + 4);
            Assert.Equal("https://example.com/", clicked);

            clicked = null;
            box.DetectUrls = false;
            WindowOf(form).Click(box.Left + p.X + 2, box.Top + p.Y + 4);
            Assert.Null(clicked);
        }
    }

    [Fact]
    public void Html_Property_ReadsAndWrites()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.Html = "<p>Hello <b>world</b></p><ul><li>item</li></ul><script>x</script>";
            Assert.Equal("Hello world\nitem", box.Text);
            box.Select(6, 5);
            Assert.True(box.SelectionFont!.Bold);
            Assert.Equal("<b>world</b>", box.SelectedHtml.Replace("<p style=\"margin:0\">", string.Empty).Replace("</p>", string.Empty));
            Assert.Contains("<ul>", box.Html, StringComparison.Ordinal);
            int changed = 0;
            box.HtmlChanged += (s, e) => changed++;
            box.SelectedText = "there";
            Assert.True(changed > 0);
            Assert.Contains("there", box.Html, StringComparison.Ordinal);
            Assert.Equal("Hello there\nitem", box.Text);
        }
    }

    [Fact]
    public void Ime_CompositionTakesTheFormatAtTheCaret()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.Text = "ab";
            box.Select(0, 1);
            box.SelectionColor = Color.Green;
            box.Select(1, 0);
            WindowOf(form).Sink.OnTextComposition("ni", 2, 0);
            Assert.Equal("ni", box.NTRich.Composition);
            Assert.Equal("ab", box.Text);
            Snapshot(form, "RichTextBox_Composition");

            WindowOf(form).Sink.OnTextComposition(string.Empty, 0, 0);
            WindowOf(form).Sink.OnTextInput("\u4f60");
            Assert.Equal("a\u4f60b", box.Text);
            box.Select(1, 1);
            Assert.Equal(Color.Green, box.SelectionColor);
        }
    }

    [Fact]
    public void Undo_MergesTypingAndBreaksOnEnter()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            WindowOf(form).Type("one");
            WindowOf(form).KeyPress(Keys.Enter);
            WindowOf(form).Type("two");
            Assert.Equal("one\ntwo", box.Text);
            box.Undo();
            Assert.Equal("one\n", box.Text);
            box.Undo();
            Assert.Equal("one", box.Text);
            box.Undo();
            Assert.Equal(string.Empty, box.Text);
            Assert.False(box.CanUndo);
            box.Redo();
            box.Redo();
            box.Redo();
            Assert.Equal("one\ntwo", box.Text);
        }
    }

    [Fact]
    public void DragDrop_MovesTheSelectionInsideTheBox()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.EnableAutoDragDrop = true;
            box.Text = "move this word";
            box.Select(5, 5);
            NTRichTextEditor editor = box.NTRich;
            DataObject data = editor.CreateDataObject();

            // A drop at the end of the text (the box is its own drag source).
            typeof(RichTextBox).GetField("_ntDragSource", Reflection.BindingFlags.NonPublic | Reflection.BindingFlags.Instance)!.SetValue(box, ((int, int)?)(5, 10));
            Point end = box.PointToScreen(box.GetPositionFromCharIndex(box.TextLength));
            DragEventArgs drop = new(data, 0, end.X + 1, end.Y + 2, DragDropEffects.Copy | DragDropEffects.Move, DragDropEffects.Move);
            box.GetType().GetMethod("OnDragDrop", Reflection.BindingFlags.NonPublic | Reflection.BindingFlags.Instance)!.Invoke(box, [drop]);
            Assert.Equal("move wordthis ", box.Text);
            Assert.Equal(DragDropEffects.Move, drop.Effect);
        }
    }

    [Fact]
    public void ZoomAndRightMargin_ChangeTheLayout()
    {
        (Form form, RichTextBox box) = Create(300, 120);
        using (form)
        {
            box.Text = "some words that wrap when the zoom is large";
            int width = box.GetPositionFromCharIndex(box.TextLength).X;
            box.ZoomFactor = 2;
            Assert.True(box.GetPositionFromCharIndex(5).X > box.GetPositionFromCharIndex(0).X);
            Assert.True(box.GetLineFromCharIndex(box.TextLength) >= 1);
            box.ZoomFactor = 1;
            Assert.Equal(width, box.GetPositionFromCharIndex(box.TextLength).X);

            box.RightMargin = 60;
            Assert.True(box.GetLineFromCharIndex(box.TextLength) >= 2);
            box.RightMargin = 0;
            box.WordWrap = false;
            box.Text = new string('x', 200);
            Assert.Equal(0, box.GetLineFromCharIndex(box.TextLength));
        }
    }

    [Theory]
    [InlineData(1234)]
    [InlineData(7)]
    [InlineData(99)]
    [InlineData(2024)]
    public void RandomEdits_KeepTheDocumentConsistent_AndUndoRestoresIt(int seed)
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.Rtf = RichTextBoxRenderingTests.SampleRtf;
            box.ClearUndo();
            Random random = new(seed);
            List<string> history = [box.Text];
            string[] pieces = ["a", "word ", "\n", "x\ny", "\t", " "];
            for (int step = 0; step < 150; step++)
            {
                int length = box.TextLength;
                int start = random.Next(length + 1);
                int count = random.Next(Math.Min(12, length - start) + 1);
                box.Select(start, count);
                switch (random.Next(12))
                {
                    case 9:
                        box.ExecuteCommand(RichTextBoxCommand.InsertTable, "2x2");
                        break;
                    case 10:
                        box.Cut();
                        box.Select(random.Next(box.TextLength + 1), 0);
                        box.Paste();
                        break;
                    case 11:
                        box.ExecuteCommand(RichTextBoxCommand.FormatBlock, random.Next(2) == 0 ? "h2" : "p");
                        break;
                    case 0:
                        box.ExecuteCommand(RichTextBoxCommand.InsertText, pieces[random.Next(pieces.Length)]);
                        break;
                    case 1:
                        WindowOf(form).KeyPress(Keys.Delete);
                        break;
                    case 2:
                        WindowOf(form).KeyPress(Keys.Back);
                        break;
                    case 3:
                        WindowOf(form).KeyPress(Keys.Enter);
                        break;
                    case 4:
                        box.SelectionFont = new Font(box.Font, random.Next(2) == 0 ? FontStyle.Bold : FontStyle.Italic);
                        break;
                    case 5:
                        box.SelectionBullet = random.Next(2) == 0;
                        break;
                    case 6:
                        box.SelectedRtf = box.SelectedRtf;
                        break;
                    case 7:
                        box.ExecuteCommand(RichTextBoxCommand.InsertHtml, "<b>h</b><p>p</p>");
                        break;
                    default:
                        WindowOf(form).Type("ab");
                        break;
                }

                // The document is consistent: its text, its length and its lines agree.
                Assert.Equal(box.Text.Length, box.TextLength);
                Assert.True(box.GetLineFromCharIndex(box.TextLength) >= 0);
                Assert.True(box.GetPositionFromCharIndex(box.TextLength).Y >= 0 || box.TextLength == 0);
                if (step % 50 == 0)
                {
                    DoEvents();
                    using RichTextBox copy = new() { Rtf = box.Rtf };
                    Assert.True(box.Text == copy.Text, $"step {step}\n{Escape(box.Text)}\n{Escape(copy.Text)}\n{box.Rtf}");
                }
            }

            // Undo everything: back to the first text.
            int guard = 0;
            while (box.CanUndo && guard++ < 1000)
            {
                box.Undo();
            }

            Assert.Equal(history[0], box.Text);
        }
    }

    private static string Escape(string text) => text.Replace("\n", "\\n").Replace("\t", "\\t").Replace("\v", "\\v").Replace("\uFFFC", "<obj>");
}
