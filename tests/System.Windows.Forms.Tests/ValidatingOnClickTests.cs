// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>
///  A click on a control that takes the focus itself on mouse down (text boxes, the date picker, the calendar) while the
///  focused control refuses to be left (<see cref="Control.Validating"/> canceled) raises Validating once per click, as
///  Windows Forms does: the control asked for the focus and the base mouse down must not ask again
///  (docs/issues/validating-raised-twice.md).
/// </summary>
public class ValidatingOnClickTests : HeadlessTest
{
    private static (Form Form, TextBox Refusing) CreateForm(Control target, bool inPanel)
    {
        Form form = new() { ClientSize = new Size(400, 300), FormBorderStyle = FormBorderStyle.None };
        TextBox refusing = new() { Location = new Point(10, 10), Width = 100 };
        form.Controls.Add(refusing);
        target.Location = new Point(10, 50);
        if (inPanel)
        {
            Panel panel = new() { Location = new Point(0, 0), Size = new Size(400, 300) };
            panel.Controls.Add(target);
            form.Controls.Add(panel);
            panel.SendToBack();
        }
        else
        {
            form.Controls.Add(target);
        }

        return (form, refusing);
    }

    public static TheoryData<string, bool> Targets() => new()
    {
        { "TextBox", false },
        { "TextBox", true },
        { "MaskedTextBox", false },
        { "RichTextBox", false },
        { "DateTimePicker", false },
        { "MonthCalendar", false },
        { "ListBox", false },
        { "TreeView", false },
        { "ListView", false },
        { "Button", false },
        { "ComboBox", false },
        { "ComboBoxDropDown", false },
        { "NumericUpDown", false },
    };

    private static Control Create(string kind) => kind switch
    {
        "TextBox" => new TextBox { Width = 100 },
        "MaskedTextBox" => new MaskedTextBox { Width = 100 },
        "RichTextBox" => new RichTextBox { Size = new Size(150, 60) },
        "DateTimePicker" => new DateTimePicker { Width = 150 },
        "MonthCalendar" => new MonthCalendar(),
        "ListBox" => new ListBox { Size = new Size(150, 60), Items = { "one", "two", "three" } },
        "TreeView" => new TreeView { Size = new Size(150, 60), Nodes = { "one", "two" } },
        "ListView" => new ListView { Size = new Size(150, 60), View = View.List, Items = { "one", "two" } },
        "ComboBox" => new ComboBox { Width = 150, DropDownStyle = ComboBoxStyle.DropDownList, Items = { "one", "two" } },
        "ComboBoxDropDown" => new ComboBox { Width = 150, Items = { "one", "two" } },
        "NumericUpDown" => new NumericUpDown { Width = 120 },
        _ => new Button { Text = "Button", Size = new Size(100, 30) },
    };

    [Theory]
    [MemberData(nameof(Targets))]
    public void RefusedClick_RaisesValidatingOncePerClick_AndKeepsTheFocus(string kind, bool inPanel)
    {
        Control target = Create(kind);
        (Form form, TextBox refusing) = CreateForm(target, inPanel);
        using (form)
        {
            form.Show();
            DoEvents();

            int count = 0;
            refusing.Validating += (_, e) =>
            {
                count++;
                e.Cancel = true;
            };
            refusing.Focus();
            DoEvents();
            Assert.True(refusing.Focused);

            HeadlessWindow window = WindowOf(form);
            Point point = target.Parent!.PointToScreen(new Point(target.Left + 12, target.Top + 8));
            point = form.PointToClient(point);
            window.MouseMove(point.X, point.Y);
            window.MouseDown(point.X, point.Y);
            window.MouseUp(point.X, point.Y);
            DoEvents();
            Assert.Equal(1, count);
            Assert.True(refusing.Focused);
            Assert.False(target.Focused);

            // A second click is a second attempt: validated once more.
            window.MouseDown(point.X, point.Y);
            window.MouseUp(point.X, point.Y);
            DoEvents();
            Assert.Equal(2, count);
            Assert.True(refusing.Focused);
        }
    }

    /// <summary>
    ///  A Validating handler that puts the focus back on its control (a common pattern) asks for the focus of another
    ///  control while the press is dispatched: that is not the request of the control that was clicked, which is
    ///  still not asked a second time.
    /// </summary>
    [Theory]
    [InlineData("TextBox")]
    [InlineData("DateTimePicker")]
    [InlineData("ListBox")]
    [InlineData("Button")]
    [InlineData("ComboBox")]
    [InlineData("NumericUpDown")]
    public void RefusedClick_WithAHandlerThatFocusesItsControl_RaisesValidatingOncePerClick(string kind)
    {
        Control target = Create(kind);
        (Form form, TextBox refusing) = CreateForm(target, inPanel: false);
        using (form)
        {
            form.Show();
            DoEvents();

            int count = 0;
            refusing.Validating += (_, e) =>
            {
                count++;
                e.Cancel = true;
                refusing.Focus();
                refusing.SelectAll();
            };
            refusing.Focus();
            DoEvents();

            HeadlessWindow window = WindowOf(form);
            Point point = new(target.Left + 12, target.Top + 8);
            window.MouseMove(point.X, point.Y);
            window.MouseDown(point.X, point.Y);
            window.MouseUp(point.X, point.Y);
            DoEvents();
            Assert.Equal(1, count);
            Assert.True(refusing.Focused);

            window.MouseDown(point.X, point.Y);
            window.MouseUp(point.X, point.Y);
            DoEvents();
            Assert.Equal(2, count);
            Assert.True(refusing.Focused);
        }
    }

    [Fact]
    public void AcceptedClick_FocusesTheTextBox_AndPlacesTheCaretAtTheClick()
    {
        TextBox target = new() { Width = 200, Text = "0123456789" };
        (Form form, TextBox other) = CreateForm(target, inPanel: false);
        using (form)
        {
            form.Show();
            DoEvents();

            int count = 0;
            other.Validating += (_, _) => count++;
            other.Focus();
            DoEvents();

            HeadlessWindow window = WindowOf(form);
            int x = target.Left + target.Width - 4;
            int y = target.Top + 8;
            window.MouseMove(x, y);
            window.MouseDown(x, y);
            window.MouseUp(x, y);
            DoEvents();

            Assert.Equal(1, count);
            Assert.True(target.Focused);

            // The click put the caret at the end of the text (past the last character), not a select-all on focus.
            Assert.Equal(target.Text.Length, target.SelectionStart);
            Assert.Equal(0, target.SelectionLength);
        }
    }
}
