// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;
using System.Windows.Forms.Platform.Linux;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The text attributes of the text elements (fonts, colors, styles: <see cref="PlatformTextAttributes"/>), their AT-SPI2
///  form, code point offsets and scrolling a range into view.
/// </summary>
public class AccessibilityTextAttributeTests : HeadlessTest
{
    private static (Form Form, PlatformAccessibilityTree Tree) Show(params Control[] controls)
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(400, 300), Text = "Attributes" };
        form.Controls.AddRange(controls);
        form.Show();
        DoEvents();
        HeadlessAccessibility bridge = WindowOf(form).Accessibility;
        PlatformAccessibilityTree tree = bridge.Activate();
        DoEvents();
        return (form, tree);
    }

    private static PlatformAccessibleNode NodeOf(PlatformAccessibilityTree tree, Control control)
        => tree.Nodes.Single(n => ReferenceEquals(n.Object, control.AccessibilityObject));

    [Fact]
    public void TextBox_HasOneRunInItsFontAndColors()
    {
        using TextBox box = new()
        {
            Bounds = new Rectangle(10, 10, 200, 24),
            Text = "Uniform text",
            Font = new Font("Arial", 12f, FontStyle.Italic | FontStyle.Underline),
            ForeColor = Color.Navy,
            BackColor = Color.LightYellow,
        };
        (Form form, PlatformAccessibilityTree tree) = Show(box);
        using (form)
        {
            PlatformAccessibleText text = NodeOf(tree, box).Text!;
            Assert.False(text.HasFormatting);
            PlatformTextAttributes a = text.GetAttributes(3);
            Assert.Same(text.DefaultAttributes, a);
            Assert.Equal(box.Font.Name, a.FontName);
            Assert.Equal(12f, a.FontSize);
            Assert.Equal(400, a.FontWeight);
            Assert.True(a.IsItalic);
            Assert.True(a.IsUnderline);
            Assert.False(a.IsStrikethrough);
            Assert.Equal(Color.Navy.ToArgb(), a.ForeColor.ToArgb());
            Assert.Equal(Color.LightYellow.ToArgb(), a.BackColor.ToArgb());
            Assert.Equal(new PlatformTextRun(0, text.Length, a), text.GetRun(5));
            Assert.True(text.TryGetUniform(0, text.Length, x => x.FontSize, out float size));
            Assert.Equal(12f, size);
        }
    }

    [Fact]
    public void RichTextBox_HasARunPerFormat()
    {
        using RichTextBox rich = new() { Bounds = new Rectangle(10, 10, 300, 100), Font = new Font("Arial", 10f), Text = "plain bold red\nsecond" };
        rich.Select(6, 4);
        using Font serif = new("Times New Roman", 14f, FontStyle.Bold | FontStyle.Strikeout);
        rich.SelectionFont = serif;
        rich.Select(11, 3);
        rich.SelectionColor = Color.Red;
        rich.SelectionBackColor = Color.Yellow;
        rich.Select(0, 0);
        (Form form, PlatformAccessibilityTree tree) = Show(rich);
        using (form)
        {
            PlatformAccessibleText text = NodeOf(tree, rich).Text!;
            Assert.True(text.HasFormatting);

            PlatformTextRun plain = text.GetRun(2);
            Assert.Equal((0, 6), (plain.Start, plain.End));
            Assert.Equal(rich.Font.Name, plain.Attributes.FontName);
            Assert.Equal(400, plain.Attributes.FontWeight);

            PlatformTextRun bold = text.GetRun(7);
            Assert.Equal((6, 10), (bold.Start, bold.End));
            Assert.Equal(serif.Name, bold.Attributes.FontName);
            Assert.Equal(14f, bold.Attributes.FontSize);
            Assert.True(bold.Attributes.IsBold);
            Assert.True(bold.Attributes.IsStrikethrough);

            PlatformTextRun red = text.GetRun(12);
            Assert.Equal((11, 14), (red.Start, red.End));
            Assert.Equal(Color.Red.ToArgb(), red.Attributes.ForeColor.ToArgb());
            Assert.Equal(Color.Yellow.ToArgb(), red.Attributes.BackColor.ToArgb());
            Assert.Equal(rich.ForeColor.ToArgb(), plain.Attributes.ForeColor.ToArgb());

            // A range over several runs is mixed; FindAttribute finds the bold run.
            Assert.False(text.TryGetUniform(0, 10, x => x.FontWeight, out _));
            Assert.True(text.TryGetUniform(6, 10, x => x.FontWeight, out int weight));
            Assert.Equal(700, weight);
            Assert.Equal((6, 10), text.FindAttribute(0, text.Length, x => x.FontWeight, 700, backward: false));
            Assert.Equal((11, 14), text.FindAttribute(0, text.Length, x => x.ForeColor.ToArgb(), Color.Red.ToArgb(), backward: true));
            Assert.Null(text.FindAttribute(0, 5, x => x.IsBold, true, backward: false));

            // AT-SPI2: the attributes of a run, and only the differences from the defaults.
            Dictionary<string, string> all = AtSpiText.Attributes(bold.Attributes);
            Assert.Equal(serif.Name, all["family-name"]);
            Assert.Equal("14", all["size"]);
            Assert.Equal("700", all["weight"]);
            Assert.Equal("true", all["strikethrough"]);
            Assert.Equal("normal", all["style"]);
            Dictionary<string, string> redOnly = AtSpiText.Attributes(red.Attributes, text.DefaultAttributes);
            Assert.Equal("255,0,0", redOnly["fg-color"]);
            Assert.Equal("255,255,0", redOnly["bg-color"]);
            Assert.False(redOnly.ContainsKey("family-name"));
        }
    }

    [Fact]
    public void PasswordBox_HasNoFormatting()
    {
        using TextBox box = new() { Bounds = new Rectangle(10, 10, 200, 24), Text = "secret", UseSystemPasswordChar = true };
        (Form form, PlatformAccessibilityTree tree) = Show(box);
        using (form)
        {
            PlatformAccessibleText text = NodeOf(tree, box).Text!;
            Assert.True(text.IsPassword);
            Assert.Empty(text.Runs);
        }
    }

    [Fact]
    public void Runs_AreNormalized()
    {
        PlatformTextAttributes a = new() { FontName = "A", FontSize = 10 };
        PlatformTextAttributes b = a with { FontWeight = 700 };
        PlatformAccessibleText text = new("abcdefgh", 0, 0, 0)
        {
            DefaultAttributes = a,
            Runs = [new(0, 2, a), new(2, 2, a), new(5, 10, b)],
        };

        // Adjacent equal runs merge; a run past the end is clipped; the gap has the defaults.
        Assert.Equal([new PlatformTextRun(0, 4, a), new PlatformTextRun(5, 3, b)], text.Runs);
        Assert.Equal(new PlatformTextRun(4, 1, a), text.GetRun(4));
        Assert.Equal(new PlatformTextRun(5, 3, b), text.GetRun(8)); // the end of the text: the last character's run
        Assert.Equal([(0, 4), (4, 1), (5, 2)], text.GetRuns(0, 7).Select(r => (r.Start, r.Length)));
    }

    [Fact]
    public void CodePoints()
    {
        string s = "a\U0001F600b\U0001F601";
        PlatformAccessibleText text = new(s, 0, 0, 0);
        Assert.True(text.HasSurrogatePairs);
        Assert.Equal(4, text.CodePointLength);
        Assert.Equal(2, text.ToCodePoints(3)); // after the first emoji
        Assert.Equal(1, text.ToCodePoints(2)); // inside the pair: its start
        Assert.Equal(3, text.FromCodePoints(2));
        Assert.Equal(s.Length, text.FromCodePoints(10));

        // The AT-SPI2 offsets: characters, and -1 (the end) kept.
        Assert.Equal(4, AtSpiText.CodePointCount(s));
        Assert.Equal(3, AtSpiText.ToCodePoints(s, 4));
        Assert.Equal(4, AtSpiText.ToUtf16(s, 3));
        Assert.Equal(-1, AtSpiText.ToUtf16(s, -1));
        Assert.Equal(("b", 2, 3), AtSpiText.ToCodePoints(s, AtSpiText.TextAtOffset(s, AtSpiText.ToUtf16(s, 2), AtSpiText.BoundaryChar)));
        Assert.Equal(("\U0001F601", 3, 4), AtSpiText.ToCodePoints(s, AtSpiText.TextAtOffset(s, AtSpiText.ToUtf16(s, 3), AtSpiText.BoundaryChar)));
        Assert.Equal(5, AtSpiText.ToCodePoints("plain", 5));
    }

    [Fact]
    public void ScrollTextIntoView_ScrollsWithoutMovingTheCaret()
    {
        using TextBox box = new()
        {
            Bounds = new Rectangle(10, 10, 200, 60),
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            Text = string.Join("\r\n", Enumerable.Range(1, 40).Select(i => $"Line {i}")),
        };
        (Form form, PlatformAccessibilityTree tree) = Show(box);
        using (form)
        {
            box.Select(0, 0);
            DoEvents();
            int line30 = box.GetFirstCharIndexFromLine(29);
            PlatformAccessibleNode node = NodeOf(tree, box);
            Assert.True(tree.ScrollTextIntoView(node.Id, line30, 7, alignToTop: true));
            DoEvents();
            Assert.Equal(0, box.SelectionStart);
            Assert.Equal(29, box.NTEngine.LineIndexOf(box.NTEngine.GetIndexFromPosition(new Point(box.NTEngine.TextArea.Left, box.NTEngine.TextArea.Top))));

            // Aligned to the bottom: the line of the end is the last visible one.
            Assert.True(tree.ScrollTextIntoView(node.Id, box.GetFirstCharIndexFromLine(5), 3, alignToTop: false));
            DoEvents();
            Rectangle area = box.NTEngine.TextArea;
            int line5 = box.GetFirstCharIndexFromLine(5);
            Point position = box.NTEngine.GetPositionFromIndex(line5);
            int height = box.NTEngine.LineHeightAt(line5);
            Assert.InRange(position.Y, area.Top, area.Bottom - height); // fully visible
            Assert.True(position.Y + 2 * height > area.Bottom); // the last fully visible line
            PlatformAccessibleText text = NodeOf(tree, box).Text!;
            Assert.InRange(box.GetFirstCharIndexFromLine(5), text.VisibleRange.Start, text.VisibleRange.Start + text.VisibleRange.Length);
        }
    }
}
