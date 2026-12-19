// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

public class TextBoxTests : HeadlessTest
{
    private static (Form Form, TextBox Box) Create(Action<TextBox>? configure = null, Size? clientSize = null)
    {
        Form form = new()
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            ClientSize = clientSize ?? new Size(240, 160),
        };

        TextBox box = new() { Location = new Point(10, 10), Width = 200 };
        configure?.Invoke(box);
        form.Controls.Add(box);
        form.Show();
        box.Focus();
        DoEvents();
        return (form, box);
    }

    private static HeadlessWindow W(Form form) => WindowOf(form);

    private static void Press(Form form, Keys keys) => W(form).KeyPress(keys);

    // ---------------------------------------------------------------------------------------------------------
    // Typing and events
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Typing_InsertsText_RaisesTextChangedAndModified()
    {
        (Form form, TextBox box) = Create();
        using (form)
        {
            int textChanged = 0;
            int modifiedChanged = 0;
            List<char> keyPresses = [];
            box.TextChanged += (s, e) => textChanged++;
            box.ModifiedChanged += (s, e) => modifiedChanged++;
            box.KeyPress += (s, e) => keyPresses.Add(e.KeyChar);

            Assert.True(box.Focused);
            W(form).Type("Hello");

            Assert.Equal("Hello", box.Text);
            Assert.Equal(5, box.SelectionStart);
            Assert.Equal(0, box.SelectionLength);
            Assert.Equal(5, textChanged);
            Assert.True(box.Modified);
            Assert.Equal(1, modifiedChanged);
            Assert.Equal("Hello", new string([.. keyPresses]));
        }
    }

    [Fact]
    public void SettingText_DoesNotSetModified_AndRaisesTextChangedOnce()
    {
        (Form form, TextBox box) = Create();
        using (form)
        {
            int textChanged = 0;
            box.TextChanged += (s, e) => textChanged++;
            box.Text = "abc";
            Assert.Equal(1, textChanged);
            Assert.False(box.Modified);
            Assert.Equal(0, box.SelectionStart);
            Assert.False(box.CanUndo);
        }
    }

    [Fact]
    public void KeyPressHandled_SuppressesTheCharacter()
    {
        (Form form, TextBox box) = Create();
        using (form)
        {
            box.KeyPress += (s, e) => e.Handled = !char.IsDigit(e.KeyChar);
            W(form).Type("a1b2");
            Assert.Equal("12", box.Text);
        }
    }

    [Fact]
    public void KeyDownSuppressKeyPress_SuppressesTheCharacter()
    {
        (Form form, TextBox box) = Create();
        using (form)
        {
            box.KeyDown += (s, e) => e.SuppressKeyPress = e.KeyCode == Keys.X;
            W(form).Type("axb");
            Assert.Equal("ab", box.Text);
        }
    }

    [Fact]
    public void Backspace_And_Delete()
    {
        (Form form, TextBox box) = Create(b => b.Text = "abcdef");
        using (form)
        {
            box.Select(3, 0);
            Press(form, Keys.Back);
            Assert.Equal("abdef", box.Text);
            Assert.Equal(2, box.SelectionStart);

            Press(form, Keys.Delete);
            Assert.Equal("abef", box.Text);
            Assert.Equal(2, box.SelectionStart);

            box.Select(1, 2);
            Press(form, Keys.Delete);
            Assert.Equal("af", box.Text);
            Assert.Equal(1, box.SelectionStart);
        }
    }

    [Fact]
    public void CtrlBackspace_DeletesPreviousWord_CtrlDelete_DeletesNextWord()
    {
        (Form form, TextBox box) = Create(b => b.Text = "one two three");
        using (form)
        {
            box.Select(7, 0);
            Press(form, Keys.Control | Keys.Back);
            Assert.Equal("one  three", box.Text);
            Assert.Equal(4, box.SelectionStart);

            box.Select(0, 0);
            Press(form, Keys.Control | Keys.Delete);
            Assert.Equal("three", box.Text);
        }
    }

    [Fact]
    public void MaxLength_LimitsTypedAndPastedText()
    {
        (Form form, TextBox box) = Create(b => b.MaxLength = 5);
        using (form)
        {
            W(form).Type("abcdefgh");
            Assert.Equal("abcde", box.Text);

            box.SelectAll();
            Clipboard.SetText("0123456789");
            Press(form, Keys.Control | Keys.V);
            Assert.Equal("01234", box.Text);

            // Code is not limited.
            box.Text = "0123456789";
            Assert.Equal("0123456789", box.Text);
        }
    }

    [Fact]
    public void ReadOnly_BlocksEditing_ButAllowsNavigationAndCopy()
    {
        (Form form, TextBox box) = Create(b => { b.Text = "hello"; b.ReadOnly = true; });
        using (form)
        {
            box.Select(0, 0);
            W(form).Type("x");
            Press(form, Keys.Back);
            Press(form, Keys.Delete);
            Assert.Equal("hello", box.Text);

            Press(form, Keys.Shift | Keys.End);
            Assert.Equal("hello", box.SelectedText);
            Press(form, Keys.Control | Keys.C);
            Assert.Equal("hello", Clipboard.GetText());
            Press(form, Keys.Control | Keys.X);
            Assert.Equal("hello", box.Text);

            // Read-only text boxes are gray, like Windows.
            Assert.Equal(SystemColors.Control, box.BackColor);
        }
    }

    [Fact]
    public void CharacterCasing_ConvertsTypedAndAssignedText()
    {
        (Form form, TextBox box) = Create(b => b.CharacterCasing = CharacterCasing.Upper);
        using (form)
        {
            W(form).Type("abC");
            Assert.Equal("ABC", box.Text);

            box.CharacterCasing = CharacterCasing.Lower;
            box.Text = "XyZ";
            Assert.Equal("xyz", box.Text);
        }
    }

    [Fact]
    public void SingleLine_IgnoresEnter_AndPastesTheFirstLine()
    {
        (Form form, TextBox box) = Create();
        using (form)
        {
            W(form).Type("ab");
            Press(form, Keys.Enter);
            Assert.Equal("ab", box.Text);

            Clipboard.SetText("line1\r\nline2");
            Press(form, Keys.Control | Keys.V);
            Assert.Equal("abline1", box.Text);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Keyboard selection and navigation
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void ArrowsHomeEnd_MoveTheCaret_ShiftExtends()
    {
        (Form form, TextBox box) = Create(b => b.Text = "hello world");
        using (form)
        {
            box.Select(0, 0);
            Press(form, Keys.Right);
            Press(form, Keys.Right);
            Assert.Equal(2, box.SelectionStart);

            Press(form, Keys.Shift | Keys.Right);
            Press(form, Keys.Shift | Keys.Right);
            Assert.Equal(2, box.SelectionStart);
            Assert.Equal(2, box.SelectionLength);
            Assert.Equal("ll", box.SelectedText);

            // Left collapses the selection to its start.
            Press(form, Keys.Left);
            Assert.Equal(2, box.SelectionStart);
            Assert.Equal(0, box.SelectionLength);

            Press(form, Keys.End);
            Assert.Equal(11, box.SelectionStart);
            Press(form, Keys.Shift | Keys.Home);
            Assert.Equal(0, box.SelectionStart);
            Assert.Equal(11, box.SelectionLength);

            // Shift+Left from a backward selection keeps extending backward from the caret.
            box.Select(5, 0);
            Press(form, Keys.Shift | Keys.Left);
            Press(form, Keys.Shift | Keys.Left);
            Assert.Equal(3, box.SelectionStart);
            Assert.Equal(2, box.SelectionLength);
        }
    }

    [Fact]
    public void CtrlArrows_MoveByWords()
    {
        (Form form, TextBox box) = Create(b => b.Text = "one two, three");
        using (form)
        {
            box.Select(0, 0);
            Press(form, Keys.Control | Keys.Right);
            Assert.Equal(4, box.SelectionStart);
            Press(form, Keys.Control | Keys.Right);
            Assert.Equal(7, box.SelectionStart);
            Press(form, Keys.Control | Keys.Right);
            Assert.Equal(9, box.SelectionStart);
            Press(form, Keys.Control | Keys.Right);
            Assert.Equal(14, box.SelectionStart);

            Press(form, Keys.Control | Keys.Left);
            Assert.Equal(9, box.SelectionStart);
            Press(form, Keys.Control | Keys.Shift | Keys.Left);
            Assert.Equal(7, box.SelectionStart);
            Assert.Equal(2, box.SelectionLength);
        }
    }

    [Fact]
    public void CtrlA_SelectsAll()
    {
        (Form form, TextBox box) = Create(b => b.Text = "select me");
        using (form)
        {
            box.Select(2, 0);
            Press(form, Keys.Control | Keys.A);
            Assert.Equal(0, box.SelectionStart);
            Assert.Equal(9, box.SelectionLength);
        }
    }

    [Fact]
    public void Tab_FocusesTheNextControl_AndSelectsAllOnFirstFocus()
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(240, 100) };
        TextBox first = new() { Location = new Point(10, 10), TabIndex = 0 };
        TextBox second = new() { Location = new Point(10, 40), TabIndex = 1, Text = "second" };
        form.Controls.Add(first);
        form.Controls.Add(second);
        using (form)
        {
            form.Show();
            first.Focus();
            DoEvents();
            Press(form, Keys.Tab);
            Assert.True(second.Focused);
            Assert.Equal(6, second.SelectionLength);
            Assert.Equal(string.Empty, first.Text);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Clipboard and undo
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void CutCopyPaste_UseTheClipboard()
    {
        (Form form, TextBox box) = Create(b => b.Text = "copy paste");
        using (form)
        {
            box.Select(0, 4);
            Press(form, Keys.Control | Keys.C);
            Assert.Equal("copy", Clipboard.GetText());
            Assert.Equal("copy", Platform.Clipboard.GetText());

            box.Select(5, 5);
            Press(form, Keys.Control | Keys.X);
            Assert.Equal("copy ", box.Text);
            Assert.Equal("paste", Clipboard.GetText());

            Press(form, Keys.Control | Keys.V);
            Press(form, Keys.Shift | Keys.Insert);
            Assert.Equal("copy pastepaste", box.Text);

            // API
            box.Select(0, 4);
            box.Cut();
            Assert.Equal(" pastepaste", box.Text);
            box.Select(0, 0);
            box.Paste();
            Assert.Equal("copy pastepaste", box.Text);
            box.Paste("X");
            Assert.Equal("copyX pastepaste", box.Text);
        }
    }

    [Fact]
    public void Clipboard_SeesTextFromOtherApplications()
    {
        Clipboard.SetText("mine");
        Assert.Equal("mine", Clipboard.GetText());

        // Another application changes the platform clipboard.
        Platform.Clipboard.SetText("theirs");
        Assert.Equal("theirs", Clipboard.GetText());
        Assert.True(Clipboard.ContainsText());

        // In-process objects round-trip.
        Clipboard.SetData("my.format", new List<int> { 1, 2 });
        Assert.True(Clipboard.ContainsData("my.format"));
        Assert.True(Clipboard.TryGetData("my.format", out List<int>? data));
        Assert.Equal([1, 2], data);

        Clipboard.Clear();
        Assert.False(Clipboard.ContainsText());
    }

    [Fact]
    public void Password_TextIsNotCopied()
    {
        (Form form, TextBox box) = Create(b => { b.Text = "secret"; b.PasswordChar = '*'; });
        using (form)
        {
            Clipboard.SetText("before");
            box.SelectAll();
            Press(form, Keys.Control | Keys.C);
            Assert.Equal("before", Clipboard.GetText());
            Assert.Equal('*', box.PasswordChar);

            box.UseSystemPasswordChar = true;
            Assert.Equal('●', box.PasswordChar);
        }
    }

    [Fact]
    public void Undo_RevertsTypingAsOneStep_AndRedo()
    {
        (Form form, TextBox box) = Create();
        using (form)
        {
            W(form).Type("hello");
            Press(form, Keys.Space);
            W(form).Type(" world");
            Assert.Equal("hello world", box.Text.Replace("  ", " "));
            string typed = box.Text;
            Assert.True(box.CanUndo);

            Press(form, Keys.Control | Keys.Z);
            Assert.Equal("hello", box.Text.TrimEnd());

            Press(form, Keys.Control | Keys.Z);
            Assert.Equal(string.Empty, box.Text);
            Assert.False(box.CanUndo);

            Press(form, Keys.Control | Keys.Y);
            Press(form, Keys.Control | Keys.Y);
            Assert.Equal(typed, box.Text);

            box.ClearUndo();
            Assert.False(box.CanUndo);
        }
    }

    [Fact]
    public void Undo_RestoresDeletedSelection()
    {
        (Form form, TextBox box) = Create(b => b.Text = "abcdef");
        using (form)
        {
            box.Select(1, 3);
            Press(form, Keys.Delete);
            Assert.Equal("aef", box.Text);
            box.Undo();
            Assert.Equal("abcdef", box.Text);
            Assert.Equal("bcd", box.SelectedText);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Mouse
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Mouse_ClickPlacesCaret_DragSelects_ShiftClickExtends_DoubleClickSelectsWord()
    {
        (Form form, TextBox box) = Create(b => b.Text = "alpha beta gamma");
        using (form)
        {
            Point origin = form.PointToClient(box.PointToScreen(Point.Empty));
            Point PointAt(int index)
            {
                Point p = box.GetPositionFromCharIndex(index);
                return new Point(origin.X + p.X + 1, origin.Y + p.Y + 5);
            }

            Point six = PointAt(6);
            W(form).Click(six.X, six.Y);
            Assert.Equal(6, box.SelectionStart);
            Assert.Equal(0, box.SelectionLength);

            Point eleven = PointAt(11);
            W(form).MouseDown(six.X, six.Y);
            W(form).MouseMove(eleven.X, eleven.Y);
            W(form).MouseUp(eleven.X, eleven.Y);
            Assert.Equal("beta ", box.SelectedText);

            Point one = PointAt(1);
            W(form).Click(one.X, one.Y);
            Platform.ModifierKeys = Keys.Shift;
            W(form).Click(eleven.X, eleven.Y);
            Platform.ModifierKeys = Keys.None;
            Assert.Equal(1, box.SelectionStart);
            Assert.Equal(10, box.SelectionLength);

            Point gamma = PointAt(13);
            W(form).DoubleClick(gamma.X, gamma.Y);
            Assert.Equal("gamma", box.SelectedText);
        }
    }

    [Fact]
    public void ClickAndDoubleClick_EventsAreRaised()
    {
        (Form form, TextBox box) = Create(b => b.Text = "abc");
        using (form)
        {
            List<string> events = [];
            box.Click += (s, e) => events.Add("click");
            box.DoubleClick += (s, e) => events.Add("dblclick");
            box.MouseClick += (s, e) => events.Add("mouseclick");
            Point p = form.PointToClient(box.PointToScreen(new Point(5, 5)));
            W(form).DoubleClick(p.X, p.Y);
            Assert.Equal(["click", "mouseclick", "dblclick"], events);
        }
    }

    [Fact]
    public void GetCharIndexFromPosition_And_GetPositionFromCharIndex_AreConsistent()
    {
        (Form form, TextBox box) = Create(b => b.Text = "consistent text");
        using (form)
        {
            for (int i = 0; i < box.TextLength; i++)
            {
                Point p = box.GetPositionFromCharIndex(i);
                Assert.Equal(i, box.GetCharIndexFromPosition(new Point(p.X + 1, p.Y + 2)));
            }

            Assert.True(box.GetPositionFromCharIndex(1).X > box.GetPositionFromCharIndex(0).X);
            Assert.Equal(Point.Empty, box.GetPositionFromCharIndex(100));
            Assert.Equal('c', box.GetCharFromPosition(box.GetPositionFromCharIndex(0)));
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Multi-line
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Multiline_EnterInsertsNewLine_UpDownMoveBetweenLines()
    {
        (Form form, TextBox box) = Create(b => { b.Multiline = true; b.AcceptsReturn = true; b.Height = 100; });
        using (form)
        {
            W(form).Type("first");
            Press(form, Keys.Enter);
            W(form).Type("second line");
            Press(form, Keys.Enter);
            W(form).Type("3rd");
            Assert.Equal("first\r\nsecond line\r\n3rd", box.Text);
            Assert.Equal(["first", "second line", "3rd"], box.Lines);
            Assert.Equal(3, box.GetLineFromCharIndex(box.TextLength) + 1);
            Assert.Equal(7, box.GetFirstCharIndexFromLine(1));
            Assert.Equal(-1, box.GetFirstCharIndexFromLine(5));

            // Up keeps the column (x position) like EDIT.
            Press(form, Keys.Up);
            Assert.Equal(1, box.GetLineFromCharIndex(box.SelectionStart));
            Assert.InRange(box.SelectionStart, 7 + 2, 7 + 4);
            Assert.Equal(7, box.GetFirstCharIndexOfCurrentLine());

            Press(form, Keys.End);
            Assert.Equal(18, box.SelectionStart);
            Press(form, Keys.Up);
            Assert.Equal(5, box.SelectionStart); // clamped to the end of "first"
            Press(form, Keys.Down);
            Assert.Equal(18, box.SelectionStart); // the desired column is kept

            Press(form, Keys.Control | Keys.End);
            Assert.Equal(box.TextLength, box.SelectionStart);
            Press(form, Keys.Control | Keys.Shift | Keys.Home);
            Assert.Equal(box.TextLength, box.SelectionLength);

            // Left from the start of a line skips the CR LF pair.
            box.Select(7, 0);
            Press(form, Keys.Left);
            Assert.Equal(5, box.SelectionStart);
            Press(form, Keys.Delete);
            Assert.Equal("firstsecond line\r\n3rd", box.Text);
        }
    }

    [Fact]
    public void Multiline_WithoutAcceptsReturn_EnterActivatesTheAcceptButton()
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(240, 160) };
        int accepted = 0;
        AcceptButtonStub accept = new(() => accepted++);
        TextBox box = new() { Multiline = true, Bounds = new Rectangle(10, 10, 200, 80) };
        form.Controls.Add(box);
        form.Controls.Add(accept);
        form.AcceptButton = accept;
        using (form)
        {
            form.Show();
            box.Focus();
            W(form).Type("a");
            Press(form, Keys.Enter);
            Assert.Equal(1, accepted);
            Assert.Equal("a", box.Text);

            box.AcceptsReturn = true;
            Press(form, Keys.Enter);
            Assert.Equal(1, accepted);
            Assert.Equal("a\r\n", box.Text);
        }
    }

    private sealed class AcceptButtonStub : Control, IButtonControl
    {
        private readonly Action _click;

        public AcceptButtonStub(Action click) => _click = click;

        public DialogResult DialogResult { get; set; }

        public void NotifyDefault(bool value)
        {
        }

        public void PerformClick() => _click();
    }

    [Fact]
    public void Multiline_AcceptsTab_InsertsTab_OtherwiseMovesFocus()
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(240, 160) };
        TextBox box = new() { Multiline = true, Bounds = new Rectangle(10, 10, 200, 80), TabIndex = 0 };
        TextBox other = new() { Bounds = new Rectangle(10, 100, 200, 20), TabIndex = 1 };
        form.Controls.Add(box);
        form.Controls.Add(other);
        using (form)
        {
            form.Show();
            box.Focus();
            Press(form, Keys.Tab);
            Assert.True(other.Focused);

            box.Focus();
            box.AcceptsTab = true;
            box.Select(0, 0);
            Press(form, Keys.Tab);
            Assert.True(box.Focused);
            Assert.Equal("\t", box.Text);
        }
    }

    [Fact]
    public void WordWrap_WrapsLongLines_AndLinesAreVisualLines()
    {
        (Form form, TextBox box) = Create(b => { b.Multiline = true; b.Size = new Size(100, 120); });
        using (form)
        {
            box.Text = "the quick brown fox jumps over the lazy dog";
            int lines = box.GetLineFromCharIndex(box.TextLength) + 1;
            Assert.True(lines >= 3, $"expected wrapping, got {lines} lines");

            // A wrapped line starts at a word.
            int second = box.GetFirstCharIndexFromLine(1);
            Assert.Equal(' ', box.Text[second - 1]);

            // Lines (the property) are logical lines.
            Assert.Single(box.Lines);

            box.WordWrap = false;
            Assert.Equal(0, box.GetLineFromCharIndex(box.TextLength));

            Snapshot(form, "TextBox_WordWrapOff");
            box.WordWrap = true;
            Snapshot(form, "TextBox_WordWrap");
        }
    }

    [Fact]
    public void WordWrap_RelayoutIsIncremental_AndConsistentWithFullLayout()
    {
        (Form form, TextBox box) = Create(b => { b.Multiline = true; b.Size = new Size(120, 120); });
        using (form)
        {
            string paragraph = "lorem ipsum dolor sit amet consectetur adipiscing elit sed do eiusmod tempor ";
            box.Text = string.Join("\r\n", Enumerable.Repeat(paragraph, 50));
            box.Select(box.GetFirstCharIndexFromLine(10) + 3, 0);
            W(form).Type("inserted words here");
            Press(form, Keys.Enter);
            Press(form, Keys.Back);
            Press(form, Keys.Back);

            int[] incremental = [.. Enumerable.Range(0, box.GetLineFromCharIndex(box.TextLength) + 1).Select(box.GetFirstCharIndexFromLine)];
            string text = box.Text;
            box.Text = string.Empty;
            box.Text = text;
            int[] full = [.. Enumerable.Range(0, box.GetLineFromCharIndex(box.TextLength) + 1).Select(box.GetFirstCharIndexFromLine)];
            Assert.Equal(full, incremental);
        }
    }

    [Fact]
    public void Multiline_ScrollToCaret_AndScrollBars()
    {
        (Form form, TextBox box) = Create(b => { b.Multiline = true; b.ScrollBars = ScrollBars.Vertical; b.Size = new Size(150, 80); });
        using (form)
        {
            box.Text = string.Join("\r\n", Enumerable.Range(1, 40).Select(i => $"line {i}"));
            Assert.Equal(0, box.NTEditor.FirstVisibleLine);

            box.Select(box.TextLength, 0);
            box.ScrollToCaret();
            Assert.True(box.NTEditor.FirstVisibleLine > 30);

            // The vertical scroll bar is in the non-client area.
            Assert.Equal(SystemInformation.VerticalScrollBarWidth + 4, box.Width - box.ClientSize.Width);

            // Typing at the top scrolls back.
            Press(form, Keys.Control | Keys.Home);
            Assert.Equal(0, box.NTEditor.FirstVisibleLine);

            Press(form, Keys.PageDown);
            Assert.True(box.NTEditor.FirstVisibleLine > 0);
            Assert.True(box.GetLineFromCharIndex(box.SelectionStart) > 0);

            // Mouse wheel scrolls 3 lines per notch.
            int first = box.NTEditor.FirstVisibleLine;
            Point p = form.PointToClient(box.PointToScreen(new Point(20, 20)));
            W(form).Wheel(p.X, p.Y, -120);
            Assert.Equal(first + 3, box.NTEditor.FirstVisibleLine);

            Snapshot(form, "TextBox_MultilineScroll");
        }
    }

    [Fact]
    public void SingleLine_ScrollsHorizontallyToTheCaret()
    {
        (Form form, TextBox box) = Create(b => b.Width = 60);
        using (form)
        {
            W(form).Type("this text is much longer than the box");
            Assert.True(box.NTEditor.ScrollX > 0);
            Rectangle caret = box.NTEditor.CaretBounds;
            Assert.InRange(caret.X, 0, box.ClientSize.Width);

            Press(form, Keys.Home);
            Assert.Equal(0, box.NTEditor.ScrollX);
        }
    }

    [Fact]
    public void TextAlign_RightAndCenter_PositionTheText()
    {
        (Form form, TextBox box) = Create(b => b.Text = "abc");
        using (form)
        {
            int left = box.GetPositionFromCharIndex(0).X;
            box.TextAlign = HorizontalAlignment.Right;
            int right = box.GetPositionFromCharIndex(0).X;
            box.TextAlign = HorizontalAlignment.Center;
            int center = box.GetPositionFromCharIndex(0).X;
            Assert.True(left < center && center < right, $"{left} {center} {right}");
        }
    }

    [Fact]
    public void Lines_SetAndGet()
    {
        (Form form, TextBox box) = Create(b => b.Multiline = true);
        using (form)
        {
            box.Lines = ["a", "b", "c"];
            Assert.Equal("a\r\nb\r\nc", box.Text);
            Assert.Equal(["a", "b", "c"], box.Lines);
        }
    }

    [Fact]
    public void AppendText_AddsAtTheEnd_AndSelectionApi()
    {
        (Form form, TextBox box) = Create(b => b.Text = "abc");
        using (form)
        {
            box.AppendText("def");
            Assert.Equal("abcdef", box.Text);
            Assert.Equal(6, box.SelectionStart);

            box.SelectionStart = 1;
            box.SelectionLength = 2;
            Assert.Equal("bc", box.SelectedText);
            box.SelectedText = "X";
            Assert.Equal("aXdef", box.Text);
            box.DeselectAll();
            Assert.Equal(0, box.SelectionLength);
            box.Select(10, 5);
            Assert.Equal(5, box.SelectionStart);
            Assert.Equal(0, box.SelectionLength);
        }
    }

    [Fact]
    public void Selection_BeforeHandle_IsAppliedWhenCreated()
    {
        using TextBox box = new() { Text = "hello" };
        box.Select(1, 3);
        Assert.Equal(1, box.SelectionStart);
        Assert.Equal(3, box.SelectionLength);
        using Form form = new();
        form.Controls.Add(box);
        form.Show();
        Assert.Equal("ell", box.SelectedText);
    }

    // ---------------------------------------------------------------------------------------------------------
    // IME
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Ime_CompositionIsShownThenCommitted()
    {
        (Form form, TextBox box) = Create(b => b.Text = "ab");
        using (form)
        {
            box.Select(1, 0);
            W(form).Sink.OnTextComposition("ni", 2, 0);
            Assert.Equal("ni", box.NTEditor.Composition);
            Assert.Equal("ab", box.Text);
            Assert.True(W(form).TextInputActive);

            W(form).Sink.OnTextComposition(string.Empty, 0, 0);
            W(form).Sink.OnTextInput("你");
            Assert.Equal("a你b", box.Text);
            Assert.Equal(string.Empty, box.NTEditor.Composition);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Caret and visuals
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Caret_Blinks()
    {
        (Form form, TextBox box) = Create(b => b.Text = "abc");
        using (form)
        {
            Assert.True(box.NTCaretVisible);
            DateTime end = DateTime.UtcNow.AddMilliseconds(SystemInformation.CaretBlinkTime * 3);
            bool sawHidden = false;
            while (DateTime.UtcNow < end && !sawHidden)
            {
                NTDispatcher.RunOnce(TimeSpan.FromMilliseconds(20));
                sawHidden = !box.NTCaretVisible;
            }

            Assert.True(sawHidden);

            // Typing shows the caret again.
            W(form).Type("x");
            Assert.True(box.NTCaretVisible);
        }
    }

    [Fact]
    public void Visuals_MatchWindows10()
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ClientSize = new Size(260, 230), BackColor = SystemColors.Control };
        TextBox normal = new() { Location = new Point(10, 10), Width = 200, Text = "Normal text box" };
        TextBox focused = new() { Location = new Point(10, 40), Width = 200, Text = "Focused, selected" };
        TextBox readOnly = new() { Location = new Point(10, 70), Width = 200, Text = "Read only", ReadOnly = true };
        TextBox disabled = new() { Location = new Point(10, 100), Width = 200, Text = "Disabled", Enabled = false };
        TextBox placeholder = new() { Location = new Point(10, 130), Width = 200, PlaceholderText = "Placeholder" };
        TextBox password = new() { Location = new Point(10, 160), Width = 95, Text = "secret", UseSystemPasswordChar = true };
        TextBox single = new() { Location = new Point(115, 160), Width = 95, Text = "Single", BorderStyle = BorderStyle.FixedSingle };
        TextBox none = new() { Location = new Point(10, 195), Width = 200, Text = "No border", BorderStyle = BorderStyle.None };
        form.Controls.AddRange([normal, focused, readOnly, disabled, placeholder, password, single, none]);
        using (form)
        {
            form.Show();
            focused.Focus();
            focused.Select(9, 8);
            Bitmap surface = Snapshot(form, "TextBox_Visuals");

            // Height of a single-line text box: font height + 7, like Windows.
            Assert.Equal(normal.Font.Height + 7, normal.Height);

            // Fixed3D: 1px themed border, blue when focused.
            Assert.Equal(NTTheme.ControlBorder.ToArgb(), surface.GetPixel(normal.Left + 50, normal.Top).ToArgb());
            Assert.Equal(NTTheme.ControlBorderFocused.ToArgb(), surface.GetPixel(focused.Left + 50, focused.Top).ToArgb());
            Assert.Equal(Color.White.ToArgb(), surface.GetPixel(normal.Left + 1, normal.Top + 1).ToArgb());

            // Read-only and disabled backgrounds are gray.
            Assert.Equal(Color.FromArgb(0xF0, 0xF0, 0xF0).ToArgb(), surface.GetPixel(readOnly.Right - 4, readOnly.Top + 5).ToArgb());
            Assert.Equal(Color.FromArgb(0xF0, 0xF0, 0xF0).ToArgb(), surface.GetPixel(disabled.Right - 4, disabled.Top + 5).ToArgb());

            // The selection is highlighted.
            Point sel = focused.GetPositionFromCharIndex(12);
            Point inSurface = form.PointToClient(focused.PointToScreen(new Point(sel.X + 1, sel.Y + 1)));
            Assert.Equal(NTTheme.Get(KnownColor.Highlight).ToArgb(), surface.GetPixel(inSurface.X, inSurface.Y).ToArgb());

            // Hover changes the border color.
            HeadlessWindowExtensions.Move(W(form), normal.Left + 20, normal.Top + 5);
            surface = Snapshot(form, "TextBox_Hover");
            Assert.Equal(NTTheme.ControlBorderHot.ToArgb(), surface.GetPixel(normal.Left + 50, normal.Top).ToArgb());
        }
    }

    [Fact]
    public void Visuals_Multiline_WithScrollBars()
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ClientSize = new Size(260, 140), BackColor = SystemColors.Control };
        TextBox box = new()
        {
            Location = new Point(10, 10),
            Size = new Size(230, 120),
            Multiline = true,
            ScrollBars = ScrollBars.Both,
            WordWrap = false,
            Text = string.Join("\r\n", Enumerable.Range(1, 12).Select(i => $"Line {i}: The quick brown fox jumps over the lazy dog")),
        };
        form.Controls.Add(box);
        using (form)
        {
            form.Show();
            box.Focus();
            box.Select(0, 0);
            Snapshot(form, "TextBox_MultilineScrollBars");
            Assert.Equal(SystemInformation.HorizontalScrollBarHeight + 4, box.Height - box.ClientSize.Height);
        }
    }

    [Fact]
    public void LargeText_EditsQuickly()
    {
        (Form form, TextBox box) = Create(b => { b.Multiline = true; b.Size = new Size(200, 120); b.MaxLength = 0; });
        using (form)
        {
            box.Text = string.Join("\r\n", Enumerable.Repeat("Some line of text that wraps in a narrow multi-line text box.", 5000));
            box.Select(box.TextLength / 2, 0);
            Diagnostics.Stopwatch watch = Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 200; i++)
            {
                W(form).KeyPress(Keys.A, "a");
            }

            watch.Stop();
            Assert.True(watch.ElapsedMilliseconds < 5000, $"200 keystrokes took {watch.ElapsedMilliseconds} ms");
        }
    }
}
