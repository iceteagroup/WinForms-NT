// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

/// <summary>The document native keyboards edit (the iOS UITextInput bridge), for the plain and the rich text engines.</summary>
public class NTTextInputDocumentTests : HeadlessTest
{
    private static (Form Form, T Box) Create<T>(T box)
        where T : Control
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ClientSize = new Size(320, 220) };
        box.Bounds = new Rectangle(10, 10, 300, 200);
        form.Controls.Add(box);
        form.Show();
        box.Focus();
        DoEvents();
        return (form, box);
    }

    [Fact]
    public void RichTextBox_IsATarget_WithItsRichEngine()
    {
        (Form form, RichTextBox box) = Create(new RichTextBox());
        using (form)
        {
            (Control? control, NTTextEngine? engine) = NTTextInputDocument.Target(box);
            Assert.Same(box, control);
            Assert.IsType<NTRichTextEditor>(engine);
            Assert.Null(NTTextInputDocument.Target(new Button()).Engine);
            Assert.IsType<NTTextEditor>(NTTextInputDocument.Target(new TextBox()).Engine);

            // The keyboard's text has the indexes of Text: line breaks are line feeds, cell marks tabs.
            box.Rtf = "{\\rtf1\\ansi one\\line two\\par\\trowd\\cellx1000\\cellx2000\\pard\\intbl A\\cell B\\cell\\row\\pard end\\par}";
            string text = NTTextInputDocument.Snapshot(engine!, string.Empty, -1, 0, 0).Text;
            Assert.Equal(box.TextLength, text.Length);
            Assert.Equal("one\ntwo\n​\nA\tB\t​\nend", text);

            // New lines typed on the keyboard are paragraph marks.
            Assert.Equal("a\nb", NTTextInputDocument.WithLineBreaks(engine, "a\r\nb"));
            Assert.Equal("a\r\nb", NTTextInputDocument.WithLineBreaks(new TextBox { Multiline = true }.NTEngine, "a\nb"));
        }
    }

    [Fact]
    public void Snapshot_KeepsTheMarkedTextAtTheCaret()
    {
        (Form form, RichTextBox box) = Create(new RichTextBox());
        using (form)
        {
            box.Text = "hello world";
            box.Select(5, 0);
            NTTextEngine engine = box.NTEngine;

            // No composition: the engine's text and selection.
            var plain = NTTextInputDocument.Snapshot(engine, string.Empty, -1, 0, 0);
            Assert.Equal(("hello world", 5, 0, -1, 0), plain);

            // The composition the keyboard set, with its cursor after the second character.
            engine.SetComposition("ab", 2);
            var marked = NTTextInputDocument.Snapshot(engine, "ab", 5, 7, 0);
            Assert.Equal(("helloab world", 7, 0, 5, 2), marked);

            // Another composition (not the keyboard's): the engine's state.
            Assert.Equal(-1, NTTextInputDocument.Snapshot(engine, "xy", 5, 7, 0).MarkedStart);

            // Indexes: in the marked text they map to the caret with an offset; after it they are shifted.
            Assert.Equal((5, 0f), NTTextInputDocument.ToEngine(engine, 5, 5, 2));
            (int index, float offset) = NTTextInputDocument.ToEngine(engine, 6, 5, 2);
            Assert.Equal(5, index);
            Assert.True(offset > 0);
            Assert.Equal((6, 0f), NTTextInputDocument.ToEngine(engine, 8, 5, 2));
            Assert.Equal(8, NTTextInputDocument.FromEngine(6, 5, 2, 13));
            Assert.Equal(3, NTTextInputDocument.FromEngine(3, 5, 2, 13));

            // Caret rectangles follow the rich layout, in the marked text too.
            Rectangle atCaret = NTTextInputDocument.CaretRectangle(engine, 5, 5, 2);
            Rectangle inMarked = NTTextInputDocument.CaretRectangle(engine, 7, 5, 2);
            Assert.Equal(box.GetPositionFromCharIndex(5), atCaret.Location);
            Assert.True(inMarked.X > atCaret.X);
            Assert.Equal(atCaret.Y, inMarked.Y);
            Point w = box.GetPositionFromCharIndex(6);
            Assert.Equal(8, NTTextInputDocument.IndexAt(engine, new Point(w.X + 1, w.Y + 2), 5, 2, 13));
            engine.EndComposition();
        }
    }

    [Fact]
    public void CaretRectangle_HasTheHeightOfTheRichLine()
    {
        (Form form, RichTextBox box) = Create(new RichTextBox());
        using (form)
        {
            box.Rtf = "{\\rtf1\\ansi small\\par\\fs72 big\\par}";
            NTTextEngine engine = box.NTEngine;
            Rectangle small = NTTextInputDocument.CaretRectangle(engine, 1, -1, 0);
            Rectangle big = NTTextInputDocument.CaretRectangle(engine, 7, -1, 0);
            Assert.True(big.Height > small.Height * 2);
            Assert.Equal(box.GetPositionFromCharIndex(7), big.Location);
        }
    }

    [Fact]
    public void PasswordBox_ShowsTheMask()
    {
        (Form form, TextBox box) = Create(new TextBox { PasswordChar = '*', Text = "secret" });
        using (form)
        {
            NTTextEngine engine = box.NTEngine;
            Assert.True(engine.IsPassword);
            Assert.Equal("******", NTTextInputDocument.Snapshot(engine, string.Empty, -1, 0, 0).Text);
            Assert.Equal(box.GetPositionFromCharIndex(2), NTTextInputDocument.CaretRectangle(engine, 2, -1, 0).Location);
        }
    }
}
