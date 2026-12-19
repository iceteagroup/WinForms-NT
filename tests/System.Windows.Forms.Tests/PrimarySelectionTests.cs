// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The PRIMARY selection of X11 in the text boxes (<see cref="NTPrimarySelection"/>; the headless platform pretends to
///  have one): selecting owns it, a middle click pastes it at the click point.
/// </summary>
public class PrimarySelectionTests : HeadlessTest
{
    public PrimarySelectionTests() => Platform.HasPrimarySelection = true;

    private static Form ShowForm(params Control[] controls)
    {
        Form form = new()
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            ClientSize = new Size(320, 240),
        };

        form.Controls.AddRange(controls);
        form.Show();
        DoEvents();
        return form;
    }

    private static HeadlessWindow W(Form form) => WindowOf(form);

    // A point in the form at the character index of a text box.
    private static Point At(Form form, TextBoxBase box, int index)
    {
        Point origin = form.PointToClient(box.PointToScreen(Point.Empty));
        Point p = box.GetPositionFromCharIndex(index);
        return new Point(origin.X + p.X + 1, origin.Y + p.Y + 5);
    }

    private static void MiddleClick(Form form, Point p) => W(form).Click(p.X, p.Y, MouseButtons.Middle);

    [Fact]
    public void MouseSelection_OwnsPrimary_OnceAtTheEnd()
    {
        TextBox box = new() { Location = new Point(10, 10), Width = 250, Text = "alpha beta gamma" };
        using Form form = ShowForm(box);
        box.Focus();
        box.Select(0, 0);
        Platform.PrimarySelectionText = null;
        Point six = At(form, box, 6);
        Point eleven = At(form, box, 11);
        W(form).MouseDown(six.X, six.Y);
        W(form).MouseMove(eleven.X, eleven.Y);
        Assert.Null(Platform.PrimarySelectionText);
        W(form).MouseUp(eleven.X, eleven.Y);
        Assert.Equal("beta ", Platform.PrimarySelectionText);

        // Keyboard selection owns it at once.
        box.Select(0, 0);
        W(form).KeyPress(Keys.Shift | Keys.End);
        Assert.Equal("alpha beta gamma", Platform.PrimarySelectionText);
    }

    [Fact]
    public void Password_DoesNotOwnPrimary()
    {
        TextBox box = new() { Location = new Point(10, 10), Width = 250, Text = "secret", UseSystemPasswordChar = true };
        using Form form = ShowForm(box);
        box.Focus();
        box.SelectAll();
        DoEvents();
        Assert.Null(Platform.PrimarySelectionText);
    }

    [Fact]
    public void UnfocusedSelection_DoesNotOwnPrimary()
    {
        TextBox other = new() { Location = new Point(10, 40), Width = 250 };
        TextBox box = new() { Location = new Point(10, 10), Width = 250, Text = "alpha" };
        using Form form = ShowForm(box, other);
        other.Focus();
        Platform.PrimarySelectionText = null;
        box.Select(0, 3);
        Assert.Null(Platform.PrimarySelectionText);
    }

    [Fact]
    public void MiddleClick_PastesAtTheClickPoint_AndFocuses()
    {
        TextBox other = new() { Location = new Point(10, 40), Width = 250 };
        TextBox box = new() { Location = new Point(10, 10), Width = 250, Text = "alpha gamma" };
        using Form form = ShowForm(box, other);
        other.Focus();
        DoEvents();
        Platform.PrimarySelectionText = "beta ";
        MiddleClick(form, At(form, box, 6));
        Assert.True(box.Focused);
        Assert.Equal("alpha beta gamma", box.Text);
        Assert.Equal(11, box.SelectionStart);
        Assert.Equal(0, box.SelectionLength);
        Assert.True(box.CanUndo);
        box.Undo();
        Assert.Equal("alpha gamma", box.Text);
    }

    [Fact]
    public void MiddleClick_InsideTheSelection_ReplacesIt()
    {
        TextBox box = new() { Location = new Point(10, 10), Width = 250, Text = "alpha XXXX gamma" };
        using Form form = ShowForm(box);
        box.Focus();
        box.Select(6, 4);
        Platform.PrimarySelectionText = "beta";
        MiddleClick(form, At(form, box, 8));
        Assert.Equal("alpha beta gamma", box.Text);
    }

    [Fact]
    public void MiddleClick_SingleLine_KeepsTheFirstLine_ReadOnlyAndDisabledDoNotPaste()
    {
        TextBox box = new() { Location = new Point(10, 10), Width = 250, Text = "ab" };
        TextBox readOnly = new() { Location = new Point(10, 40), Width = 250, Text = "ro", ReadOnly = true };
        TextBox disabled = new() { Location = new Point(10, 70), Width = 250, Text = "off", Enabled = false };
        using Form form = ShowForm(box, readOnly, disabled);
        box.Select(0, 0);
        Platform.PrimarySelectionText = "one\ntwo";
        MiddleClick(form, At(form, box, 1));
        Assert.Equal("aoneb", box.Text);

        MiddleClick(form, At(form, readOnly, 1));
        Assert.Equal("ro", readOnly.Text);
        MiddleClick(form, At(form, disabled, 1));
        Assert.Equal("off", disabled.Text);
    }

    [Fact]
    public void MiddleClick_WithoutPrimarySelection_DoesNothing()
    {
        Platform.HasPrimarySelection = false;
        TextBox box = new() { Location = new Point(10, 10), Width = 250, Text = "ab" };
        using Form form = ShowForm(box);
        Platform.PrimarySelectionText = "x";
        MiddleClick(form, At(form, box, 1));
        Assert.Equal("ab", box.Text);
    }

    [Fact]
    public void MaskedTextBox_PastesThroughTheMask()
    {
        MaskedTextBox box = new() { Location = new Point(10, 10), Width = 250, Mask = "000-000" };
        using Form form = ShowForm(box);
        Platform.PrimarySelectionText = "12a345";
        MiddleClick(form, At(form, box, 0));
        Assert.Equal("123-45", box.Text);
    }

    [Fact]
    public void RichTextBox_SelectsAndPastes()
    {
        RichTextBox box = new() { Location = new Point(10, 10), Size = new Size(250, 80), Text = "alpha gamma" };
        using Form form = ShowForm(box);
        box.Focus();
        box.Select(0, 5);
        Assert.Equal("alpha", Platform.PrimarySelectionText);
        Platform.PrimarySelectionText = "beta ";
        MiddleClick(form, At(form, box, 6));
        Assert.Equal("alpha beta gamma", box.Text);
    }

    [Fact]
    public void RichTextBox_Unfocused_Pastes()
    {
        TextBox other = new() { Location = new Point(10, 120), Width = 250 };
        RichTextBox box = new() { Location = new Point(10, 10), Size = new Size(250, 80), Text = "rich text" };
        using Form form = ShowForm(other, box);
        other.Focus();
        Platform.PrimarySelectionText = "beta ";
        MiddleClick(form, At(form, box, 0));
        Assert.True(box.Focused);
        Assert.Equal("beta rich text", box.Text);
    }

    [Fact]
    public void ComboBox_Unfocused_Pastes()
    {
        TextBox other = new() { Location = new Point(10, 120), Width = 250 };
        ComboBox combo = new() { Location = new Point(10, 10), Width = 200, Text = "combo" };
        using Form form = ShowForm(other, combo);
        other.Focus();
        Platform.PrimarySelectionText = "beta ";
        Point origin = form.PointToClient(combo.PointToScreen(Point.Empty));
        MiddleClick(form, new Point(origin.X + 6, origin.Y + combo.Height / 2));
        Assert.True(combo.Focused);
        Assert.Equal("beta combo", combo.Text);
    }

    [Fact]
    public void NumericUpDown_PastesIntoItsEditField()
    {
        NumericUpDown upDown = new() { Location = new Point(10, 10), Width = 120, Maximum = 100000 };
        using Form form = ShowForm(upDown);
        TextBox edit = (TextBox)upDown.Controls[1];
        edit.Select(0, 0);
        Platform.PrimarySelectionText = "42";
        MiddleClick(form, At(form, edit, 0));
        Assert.Equal("420", upDown.Text);
    }

    [Fact]
    public void ComboBox_EditField_SelectsAndPastes()
    {
        ComboBox combo = new() { Location = new Point(10, 10), Width = 200, Text = "alpha gamma" };
        using Form form = ShowForm(combo);
        combo.Focus();
        combo.Select(0, 5);
        Assert.Equal("alpha", Platform.PrimarySelectionText);

        Platform.PrimarySelectionText = "beta ";
        combo.Select(0, 0);
        Point origin = form.PointToClient(combo.PointToScreen(Point.Empty));
        Point p = combo.NTEditor.GetPositionFromIndex(6);
        MiddleClick(form, new Point(origin.X + p.X + 1, origin.Y + p.Y + 4));
        Assert.Equal("alpha beta gamma", combo.Text);
    }
}
