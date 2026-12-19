// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

public class RichTextBoxTests : HeadlessTest
{
    private static (Form Form, RichTextBox Box) Create()
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ClientSize = new Size(260, 140) };
        RichTextBox box = new() { Location = new Point(10, 10), Size = new Size(200, 100) };
        form.Controls.Add(box);
        form.Show();
        box.Focus();
        DoEvents();
        return (form, box);
    }

    [Fact]
    public void Defaults_MatchWindowsForms()
    {
        using RichTextBox box = new();
        Assert.True(box.Multiline);
        Assert.Equal(int.MaxValue, box.MaxLength);
        Assert.Equal(RichTextBoxScrollBars.Both, box.ScrollBars);
        Assert.True(box.DetectUrls);
        Assert.Equal(1.0f, box.ZoomFactor);
        Assert.Equal(new Size(100, 96), box.Size);
        Assert.False(box.AutoSize);
        Assert.Equal(RichTextBoxSelectionTypes.Empty, box.SelectionType);
    }

    [Fact]
    public void TypingAndText_UseLineFeeds()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            WindowOf(form).Type("one");
            WindowOf(form).KeyPress(Keys.Enter);
            WindowOf(form).Type("two");
            Assert.Equal("one\ntwo", box.Text);
            Assert.Equal(["one", "two"], box.Lines);

            box.Text = "a\r\nb\rc";
            Assert.Equal("a\nb\nc", box.Text);
        }
    }

    [Fact]
    public void Find_SelectsTheMatch()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.Text = "The cat sat on the Cat mat";
            Assert.Equal(4, box.Find("cat"));
            Assert.Equal("cat", box.SelectedText);
            Assert.Equal(19, box.Find("Cat", 5, RichTextBoxFinds.MatchCase));
            Assert.Equal(19, box.Find("cat", 0, -1, RichTextBoxFinds.Reverse));
            Assert.Equal(-1, box.Find("at", RichTextBoxFinds.WholeWord));
            Assert.Equal(0, box.Find("the", RichTextBoxFinds.WholeWord | RichTextBoxFinds.NoHighlight));
            Assert.Equal(19, box.SelectionStart);
            Assert.Equal(1, box.Find(['h', 'q']));
            Assert.Throws<ArgumentOutOfRangeException>(() => box.Find(['h'], 20, 0));
            Assert.Equal(1, box.Find(['h'], 0, 0));
        }
    }

    [Fact]
    public void Rtf_RoundTripsPlainText_AndIsParsed()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.Rtf = @"{\rtf1\ansi{\fonttbl{\f0 Arial;}}{\colortbl;\red255\green0\blue0;}\f0\fs20 Hello \b bold\b0  w\'f6rld\par Line " + "\\u8364" + @"? two\par}";
            Assert.Equal("Hello bold wörld\nLine € two", box.Text);
            string rtf = box.Rtf!;
            Assert.StartsWith(@"{\rtf1", rtf);

            box.Text = "x{y}\nz";
            RichTextBox other = new() { Rtf = box.Rtf };
            Assert.Equal("x{y}\nz", other.Text);
            other.Dispose();

            Assert.Throws<ArgumentException>(() => box.Rtf = "not rtf");
        }
    }

    [Fact]
    public void LoadAndSaveFile()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            box.Text = "first\nsecond";
            using MemoryStream plain = new();
            box.SaveFile(plain, RichTextBoxStreamType.UnicodePlainText);
            plain.Position = 0;
            using MemoryStream rich = new();
            box.SaveFile(rich, RichTextBoxStreamType.RichText);
            rich.Position = 0;

            box.Text = string.Empty;
            box.LoadFile(plain, RichTextBoxStreamType.UnicodePlainText);
            Assert.Equal("first\nsecond", box.Text);

            box.Text = string.Empty;
            box.LoadFile(rich, RichTextBoxStreamType.RichText);
            Assert.Equal("first\nsecond", box.Text);
        }
    }

    [Fact]
    public void SelectionChanged_And_FormattingProperties()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            int selectionChanged = 0;
            box.SelectionChanged += (s, e) => selectionChanged++;
            box.Text = "formatted";
            box.Select(0, 4);
            Assert.True(selectionChanged > 0);
            Assert.Equal(RichTextBoxSelectionTypes.Text | RichTextBoxSelectionTypes.MultiChar, box.SelectionType);

            box.SelectionColor = Color.Red;
            box.SelectionBackColor = Color.Yellow;
            box.SelectionAlignment = HorizontalAlignment.Center;
            box.SelectionBullet = true;
            box.SelectionIndent = 10;
            box.SelectionTabs = [10, 20];
            using Font bold = new(box.Font, FontStyle.Bold);
            box.SelectionFont = bold;
            Assert.Equal(Color.Red, box.SelectionColor);
            Assert.Equal(Color.Yellow, box.SelectionBackColor);
            Assert.Equal(HorizontalAlignment.Center, box.SelectionAlignment);
            Assert.True(box.SelectionBullet);
            Assert.Equal(10, box.SelectionIndent);
            Assert.Equal([10, 20], box.SelectionTabs);
            Assert.Equal(bold, box.SelectionFont);
            Assert.Throws<ArgumentOutOfRangeException>(() => box.ZoomFactor = 100);
            Assert.Throws<ArgumentOutOfRangeException>(() => box.BulletIndent = -1);
        }
    }

    [Fact]
    public void UndoRedo()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            WindowOf(form).Type("abc");
            Assert.True(box.CanUndo);
            Assert.NotEmpty(box.UndoActionName);
            box.Undo();
            Assert.Equal(string.Empty, box.Text);
            Assert.True(box.CanRedo);
            box.Redo();
            Assert.Equal("abc", box.Text);
        }
    }

    [Fact]
    public void ScrollBars_AppearWhenNeeded()
    {
        (Form form, RichTextBox box) = Create();
        using (form)
        {
            int clientWidth = box.ClientSize.Width;
            box.Text = string.Join("\n", Enumerable.Range(1, 30).Select(i => $"line {i}"));
            Assert.Equal(clientWidth - SystemInformation.VerticalScrollBarWidth, box.ClientSize.Width);
            int vscroll = 0;
            box.VScroll += (s, e) => vscroll++;
            box.Select(box.TextLength, 0);
            box.ScrollToCaret();
            Assert.True(vscroll > 0);
            Snapshot(form, "RichTextBox");

            box.Text = "short";
            Assert.Equal(clientWidth, box.ClientSize.Width);
        }
    }
}
