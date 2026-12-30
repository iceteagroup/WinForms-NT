// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;

namespace System.Windows.Forms.Tests;

public class MaskedTextBoxTests : HeadlessTest
{
    private static (Form Form, MaskedTextBox Box) Create(string mask, Action<MaskedTextBox>? configure = null)
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ClientSize = new Size(240, 80) };
        MaskedTextBox box = mask.Length == 0 ? new() : new(mask);
        box.Location = new Point(10, 10);
        box.Width = 200;
        configure?.Invoke(box);
        form.Controls.Add(box);
        form.Show();
        box.Focus();
        box.Select(0, 0);
        DoEvents();
        return (form, box);
    }

    [Fact]
    public void Typing_FillsTheMask_AndSkipsLiterals()
    {
        (Form form, MaskedTextBox box) = Create("(999) 000-0000");
        using (form)
        {
            int textChanged = 0;
            box.TextChanged += (s, e) => textChanged++;
            WindowOf(form).Type("4255550123");
            Assert.Equal("(425) 555-0123", box.Text);
            Assert.True(box.MaskCompleted);
            Assert.True(box.MaskFull);
            Assert.True(textChanged >= 10);
            Assert.Equal("(425) 555-0123", box.NTEditor.Text);

            box.TextMaskFormat = MaskFormat.ExcludePromptAndLiterals;
            Assert.Equal("4255550123", box.Text);
        }
    }

    [Fact]
    public void InvalidCharacters_AreRejected_WithEvent()
    {
        (Form form, MaskedTextBox box) = Create("00/00/0000");
        using (form)
        {
            List<MaskedTextResultHint> rejected = [];
            box.MaskInputRejected += (s, e) => rejected.Add(e.RejectionHint);
            WindowOf(form).Type("1a2");
            Assert.Equal("12/__/____", box.NTEditor.Text);
            Assert.Single(rejected);
            Assert.Equal(MaskedTextResultHint.DigitExpected, rejected[0]);
            Assert.False(box.MaskCompleted);
        }
    }

    [Fact]
    public void Backspace_And_Delete_RemoveInput_KeepingTheMask()
    {
        (Form form, MaskedTextBox box) = Create("000-000");
        using (form)
        {
            WindowOf(form).Type("123456");
            Assert.Equal("123-456", box.Text);
            WindowOf(form).KeyPress(Keys.Back);
            Assert.Equal("123-45", box.Text);
            Assert.Equal("123-45_", box.NTEditor.Text);

            box.Select(0, 0);
            WindowOf(form).KeyPress(Keys.Delete);
            Assert.Equal("234-5", box.Text);
        }
    }

    [Fact]
    public void InsertKey_TogglesOverwriteMode()
    {
        (Form form, MaskedTextBox box) = Create("00000");
        using (form)
        {
            int changed = 0;
            box.IsOverwriteModeChanged += (s, e) => changed++;
            WindowOf(form).Type("123");
            box.Select(0, 0);
            Assert.False(box.IsOverwriteMode);
            WindowOf(form).Type("9");
            Assert.Equal("9123", box.Text);

            WindowOf(form).KeyPress(Keys.Insert);
            Assert.True(box.IsOverwriteMode);
            Assert.Equal(1, changed);
            Assert.True(box.NTEditor.OverwriteMode);
            WindowOf(form).Type("8");
            Assert.Equal("9823", box.Text);
        }
    }

    [Fact]
    public void CopyAndPaste_UseTheMaskFormat()
    {
        (Form form, MaskedTextBox box) = Create("(999) 000-0000");
        using (form)
        {
            WindowOf(form).Type("4255550123");
            box.SelectAll();
            box.CutCopyMaskFormat = MaskFormat.ExcludePromptAndLiterals;
            WindowOf(form).KeyPress(Keys.Control | Keys.C);
            Assert.Equal("4255550123", Clipboard.GetText());

            box.Text = string.Empty;
            box.Select(0, 0);
            Clipboard.SetText("2065551234");
            WindowOf(form).KeyPress(Keys.Control | Keys.V);
            Assert.Equal("(206) 555-1234", box.Text);
        }
    }

    [Fact]
    public void ValidatingType_RaisesTypeValidationCompleted()
    {
        (Form form, MaskedTextBox box) = Create("00/00/0000", b => b.ValidatingType = typeof(DateTime));
        using (form)
        {
            TypeValidationEventArgs? args = null;
            box.TypeValidationCompleted += (s, e) => args = e;
            box.Culture = Globalization.CultureInfo.InvariantCulture;
            WindowOf(form).Type("12252024");
            Assert.Equal("12/25/2024", box.Text);
            Assert.Equal(new DateTime(2024, 12, 25), box.ValidateText());
            Assert.NotNull(args);
            Assert.True(args!.IsValidInput);
        }
    }

    [Fact]
    public void PasswordChar_HidesTheText()
    {
        (Form form, MaskedTextBox box) = Create("0000", b => b.PasswordChar = '*');
        using (form)
        {
            WindowOf(form).Type("1234");
            Assert.Equal("1234", box.Text);
            Assert.Equal("****", box.NTEditor.Text);

            Clipboard.SetText("before");
            box.SelectAll();
            box.Copy();
            Assert.Equal("before", Clipboard.GetText());
        }
    }

    [Fact]
    public void NoMask_BehavesLikeATextBox()
    {
        (Form form, MaskedTextBox box) = Create(string.Empty);
        using (form)
        {
            WindowOf(form).Type("free text");
            Assert.Equal("free text", box.Text);
            WindowOf(form).KeyPress(Keys.Back);
            Assert.Equal("free tex", box.Text);
        }
    }

    [Fact]
    public void HidePromptOnLeave_HidesThePromptWithoutFocus()
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(240, 80) };
        MaskedTextBox box = new("000-000") { Location = new Point(10, 10), HidePromptOnLeave = true };
        TextBox other = new() { Location = new Point(10, 40) };
        form.Controls.Add(box);
        form.Controls.Add(other);
        using (form)
        {
            form.Show();
            box.Focus();
            box.Select(0, 0);
            WindowOf(form).Type("12");
            Assert.Equal("12_-___", box.NTEditor.Text);
            other.Focus();
            Assert.Equal("12 -", box.NTEditor.Text.TrimEnd());
            Assert.DoesNotContain("_", box.NTEditor.Text);
            box.Focus();
            Assert.Equal("12_-___", box.NTEditor.Text);
        }
    }

    [Fact]
    public void Visuals()
    {
        (Form form, MaskedTextBox box) = Create("(999) 000-0000");
        using (form)
        {
            WindowOf(form).Type("425555");
            Snapshot(form, "MaskedTextBox");
        }
    }

    [Fact]
    public void ImeComposition_WithoutAnEditPosition_IsCompletedAndRejected()
    {
        (Form form, MaskedTextBox box) = Create("00");
        using (form)
        {
            WindowOf(form).Type("12");
            Assert.Equal("12", box.Text);
            List<MaskedTextResultHint> rejected = [];
            box.MaskInputRejected += (_, e) => rejected.Add(e.RejectionHint);

            // The composition starts after the last edit position: ImmNotifyIME(CPS_COMPLETE), then the input is rejected.
            int before = WindowOf(form).CompositionCompletions;
            WindowOf(form).Compose("\u304B");
            Assert.Equal(before + 1, WindowOf(form).CompositionCompletions);
            Assert.Contains(MaskedTextResultHint.UnavailableEditPosition, rejected);
            Assert.Equal("12", box.Text);
        }
    }

    [Fact]
    public void ImeComposition_StartsAtTheNextEditPosition()
    {
        (Form form, MaskedTextBox box) = Create("(&&)");
        using (form)
        {
            box.Select(0, 0);
            WindowOf(form).Compose("\u304B");
            Assert.Equal(1, box.SelectionStart);
            Assert.Equal(0, WindowOf(form).CompositionCompletions);
            WindowOf(form).CommitComposition();
            Assert.Equal("(\u304B )", box.Text.Replace('_', ' '));
        }
    }

    [SkippableFact]
    public void Korean_OneCharacterComposition_CompletedWhenTheMaskIsFull()
    {
        InputLanguage previous = InputLanguage.CurrentInputLanguage;
        InputLanguage.CurrentInputLanguage = InputLanguage.FromCulture(new System.Globalization.CultureInfo("ko-KR"))!;
        try
        {
            if (!Control.NTIsKoreanInputLanguage)
            {
                throw new SkipException("No Korean culture data (invariant globalization).");
            }

            (Form form, MaskedTextBox box) = Create("&&");
            using (form)
            {
                WindowOf(form).Compose("\uAC00");
                WindowOf(form).CommitComposition();
                Assert.Equal(0, WindowOf(form).CompositionCompletions);

                // The second syllable fills the mask: the composition the Korean IME started for the next one ends.
                WindowOf(form).Compose("\uB098");
                WindowOf(form).CommitComposition();
                Assert.Equal("\uAC00\uB098", box.Text);
                Assert.Equal(1, WindowOf(form).CompositionCompletions);
            }
        }
        finally
        {
            InputLanguage.CurrentInputLanguage = previous;
        }
    }
}
