// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>Text navigation for screen readers: <see cref="PlatformAccessibleText"/> and the text of the text elements.</summary>
public class AccessibilityTextTests : HeadlessTest
{
    private static (Form Form, PlatformAccessibilityTree Tree, HeadlessAccessibility Bridge) Show(params Control[] controls)
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(400, 300), Text = "Text form" };
        form.Controls.AddRange(controls);
        form.Show();
        DoEvents();
        HeadlessAccessibility bridge = WindowOf(form).Accessibility;
        PlatformAccessibilityTree tree = bridge.Activate();
        DoEvents();
        return (form, tree, bridge);
    }

    private static PlatformAccessibleNode NodeOf(PlatformAccessibilityTree tree, AccessibleObject obj)
        => tree.Nodes.Single(n => ReferenceEquals(n.Object, obj));

    private static string Range(PlatformAccessibleText text, (int Start, int End) range) => text.Text[range.Start..range.End];

    [Fact]
    public void Units_Characters()
    {
        PlatformAccessibleText text = new("a\r\nb\U0001F600c", 0, 0, 0);
        Assert.Equal(1, text.NextBoundary(0, PlatformTextUnit.Character));
        Assert.Equal(3, text.NextBoundary(1, PlatformTextUnit.Character)); // CR LF is one character
        Assert.Equal(6, text.NextBoundary(4, PlatformTextUnit.Character)); // a surrogate pair is one character
        Assert.Equal(4, text.PreviousBoundary(6, PlatformTextUnit.Character));
        Assert.Equal((4, 6), text.GetUnitRange(5, PlatformTextUnit.Character));
    }

    [Fact]
    public void Units_Words()
    {
        PlatformAccessibleText text = new("Hello, world!  don't stop\nnext", 0, 0, 0);
        Assert.Equal("Hello", Range(text, text.GetUnitRange(2, PlatformTextUnit.Word)));
        Assert.Equal(", ", Range(text, text.GetUnitRange(5, PlatformTextUnit.Word))); // a word includes the spaces after it
        Assert.Equal("world", Range(text, text.GetUnitRange(9, PlatformTextUnit.Word)));
        Assert.Equal("don't ", Range(text, text.GetUnitRange(16, PlatformTextUnit.Word)));
        Assert.Equal("Hello", Range(text, text.GetUnitRange(0, PlatformTextUnit.Format))); // Format is read as Word

        // Moving word by word.
        int index = text.Move(0, PlatformTextUnit.Word, 2, out int moved);
        Assert.Equal(2, moved);
        Assert.Equal(7, index); // "world"
        index = text.Move(index, PlatformTextUnit.Word, -1, out moved);
        Assert.Equal(-1, moved);
        Assert.Equal(5, index);

        // Android's segments: the words without the spaces, the punctuation on its own.
        Assert.Equal("Hello", Range(text, text.NextSegment(0, PlatformTextUnit.Word)!.Value));
        Assert.Equal(",", Range(text, text.NextSegment(5, PlatformTextUnit.Word)!.Value));
        Assert.Equal("world", Range(text, text.NextSegment(6, PlatformTextUnit.Word)!.Value));
        Assert.Equal("don't", Range(text, text.NextSegment(13, PlatformTextUnit.Word)!.Value));
        Assert.Equal("next", Range(text, text.NextSegment(25, PlatformTextUnit.Word)!.Value));
        Assert.Null(text.NextSegment(text.Length, PlatformTextUnit.Word));
        Assert.Equal("stop", Range(text, text.PreviousSegment(26, PlatformTextUnit.Word)!.Value));
        Assert.Equal("world", Range(text, text.PreviousSegment(12, PlatformTextUnit.Word)!.Value));
        Assert.Null(text.PreviousSegment(0, PlatformTextUnit.Word));
    }

    [Fact]
    public void Units_LinesAndParagraphs()
    {
        // Two paragraphs; the first is wrapped on two visual lines (starts 0, 6), the second starts at 12.
        PlatformAccessibleText text = new("first second\r\nthird", 0, 0, 0, [6, 14], multiline: true);
        Assert.Equal(3, text.LineCount);
        Assert.Equal(1, text.GetLineOfIndex(8));
        Assert.Equal(2, text.GetLineOfIndex(text.Length));
        Assert.Equal((6, 8), text.GetLineRange(1)); // the line break included
        Assert.Equal(12, text.GetLineContentEnd(1));
        Assert.Equal("second\r\n", Range(text, text.GetUnitRange(9, PlatformTextUnit.Line)));
        Assert.Equal("first second\r\n", Range(text, text.GetUnitRange(9, PlatformTextUnit.Paragraph)));
        Assert.Equal("third", Range(text, text.GetUnitRange(15, PlatformTextUnit.Paragraph)));
        Assert.Equal(14, text.Move(0, PlatformTextUnit.Line, 2, out int moved));
        Assert.Equal(2, moved);
        Assert.Equal(14, text.NextBoundary(0, PlatformTextUnit.Paragraph));
        Assert.Equal((0, text.Length), text.GetUnitRange(3, PlatformTextUnit.Document));
        Assert.Equal((0, text.Length), text.GetUnitRange(3, PlatformTextUnit.Page));

        Assert.Equal("second", Range(text, text.NextSegment(6, PlatformTextUnit.Line)!.Value));
        Assert.Equal("third", Range(text, text.NextSegment(12, PlatformTextUnit.Line)!.Value));
        Assert.Equal("first ", Range(text, text.PreviousSegment(6, PlatformTextUnit.Line)!.Value));
        Assert.Equal("third", Range(text, text.NextSegment(12, PlatformTextUnit.Paragraph)!.Value));
        Assert.Equal("first second", Range(text, text.PreviousSegment(14, PlatformTextUnit.Paragraph)!.Value));
    }

    [Fact]
    public void TextBox_ExposesItsTextLinesAndSelection()
    {
        TextBox textBox = new()
        {
            Multiline = true,
            WordWrap = false,
            Bounds = new Rectangle(10, 10, 200, 120),
            Text = "Hello world\r\nSecond line\r\nThird",
        };
        (Form form, PlatformAccessibilityTree tree, HeadlessAccessibility bridge) = Show(textBox);
        using (form)
        {
            textBox.Select(6, 5);
            DoEvents();
            tree.Refresh();
            PlatformAccessibleNode node = NodeOf(tree, textBox.AccessibilityObject);
            PlatformAccessibleText text = node.Text!;
            Assert.Equal(textBox.Text, text.Text);
            Assert.Equal(3, text.LineCount);
            Assert.Equal(13, text.LineStarts[1]);
            Assert.Equal((6, 5), (text.SelectionStart, text.SelectionLength));
            Assert.Equal("world", text.GetText(text.SelectionStart, text.SelectionLength));
            Assert.True((node.Actions & PlatformAccessibleActions.SetTextSelection) != 0);
            Assert.True(text.IsMultiline);

            // Bounds of a range: one rectangle per line, inside the text box.
            Rectangle[] word = tree.GetTextBounds(node.Id, 6, 5);
            Assert.Single(word);
            Assert.True(node.Bounds.Contains(word[0]), $"{word[0]} in {node.Bounds}");
            Assert.True(word[0].Width > 10);
            Rectangle[] twoLines = tree.GetTextBounds(node.Id, 6, 12);
            Assert.Equal(2, twoLines.Length);
            Assert.True(twoLines[1].Top >= twoLines[0].Bottom - 1);
            Assert.Single(tree.GetTextBounds(node.Id, 3, 0)); // the caret rectangle

            // The character at a point.
            Point inWord = new(word[0].Left + 2, word[0].Top + word[0].Height / 2);
            Assert.Equal(6, tree.GetTextIndexAt(node.Id, inWord));

            // Moving the caret: the selection changes and the event is raised.
            bridge.ClearEvents();
            Assert.True(tree.SetTextSelection(node.Id, 13, 0));
            Assert.Equal(13, textBox.SelectionStart);
            Assert.Equal(0, textBox.SelectionLength);
            Assert.Contains(bridge.Events, e => e.Kind == PlatformAccessibilityEventKind.TextSelectionChanged && e.Node.Id == node.Id);
            Assert.Equal(13, tree.Find(node.Id)!.Text!.Caret);
            Assert.Equal((13, 0), tree.Find(node.Id)!.TextSelection);

            // Typing: the value changes with the previous text.
            bridge.ClearEvents();
            textBox.AppendText("!");
            DoEvents();
            tree.Refresh();
            PlatformAccessibilityEvent changed = Assert.Single(bridge.Events, e => e.Kind == PlatformAccessibilityEventKind.ValueChanged && e.Node.Id == node.Id);
            Assert.Equal("Hello world\r\nSecond line\r\nThird", changed.OldValue);
            Assert.EndsWith("Third!", changed.Node.Text!.Text);
        }
    }

    [Fact]
    public void TextBox_WrappedLinesAndVisibleRange()
    {
        TextBox textBox = new()
        {
            Multiline = true,
            WordWrap = true,
            ScrollBars = ScrollBars.Vertical,
            Bounds = new Rectangle(10, 10, 120, 50),
            Text = string.Join(" ", Enumerable.Repeat("word", 60)),
        };
        (Form form, PlatformAccessibilityTree tree, _) = Show(textBox);
        using (form)
        {
            PlatformAccessibleText text = NodeOf(tree, textBox.AccessibilityObject).Text!;
            Assert.True(text.LineCount > 5, $"{text.LineCount} lines");
            Assert.Equal(textBox.GetFirstCharIndexFromLine(1), text.LineStarts[1]);
            Assert.Equal(0, text.VisibleRange.Start);
            Assert.True(text.VisibleRange.Length > 0 && text.VisibleRange.Length < text.Length, $"visible {text.VisibleRange}");
            Assert.True(text.IsBoundary(text.LineStarts[2], PlatformTextUnit.Line));
        }
    }

    [Fact]
    public void PasswordBox_GivesBulletsAndPositions()
    {
        TextBox password = new() { UseSystemPasswordChar = true, Text = "secret", Bounds = new Rectangle(10, 10, 120, 23) };
        (Form form, PlatformAccessibilityTree tree, _) = Show(password);
        using (form)
        {
            PlatformAccessibleNode node = NodeOf(tree, password.AccessibilityObject);
            Assert.Equal(new string('•', 6), node.Text!.Text);
            Assert.True(node.Text.IsPassword);
            Assert.DoesNotContain("secret", node.Text.Text);
            Assert.Null(node.Value);
        }
    }

    [Fact]
    public void RichTextBoxAndMaskedTextBox_HaveText()
    {
        RichTextBox rich = new() { Bounds = new Rectangle(10, 10, 200, 80), Text = "Rich\nText" };
        MaskedTextBox masked = new() { Mask = "000-000", Bounds = new Rectangle(10, 100, 120, 23), Text = "123456" };
        (Form form, PlatformAccessibilityTree tree, _) = Show(rich, masked);
        using (form)
        {
            PlatformAccessibleText richText = NodeOf(tree, rich.AccessibilityObject).Text!;
            Assert.Equal("Rich\nText", richText.Text);
            Assert.Equal(2, richText.LineCount);
            Assert.Equal("Text", richText.GetText(richText.LineStarts[1], 4));
            Assert.Single(tree.GetTextBounds(NodeOf(tree, rich.AccessibilityObject).Id, 5, 4));

            PlatformAccessibleText maskedText = NodeOf(tree, masked.AccessibilityObject).Text!;
            Assert.Equal("123-456", maskedText.Text);
        }
    }

    [Fact]
    public void NumericUpDown_EditHasText()
    {
        NumericUpDown upDown = new() { Bounds = new Rectangle(10, 10, 120, 23), Maximum = 1000, Value = 42 };
        (Form form, PlatformAccessibilityTree tree, _) = Show(upDown);
        using (form)
        {
            PlatformAccessibleNode edit = tree.Nodes.Single(n => n.Text is not null && n.Parent?.Object == upDown.AccessibilityObject);
            Assert.Equal("42", edit.Text!.Text);
            Assert.True(tree.SetTextSelection(edit.Id, 0, 2));
            Assert.Equal(2, upDown.Controls.OfType<TextBox>().Single().SelectionLength);
        }
    }
}
