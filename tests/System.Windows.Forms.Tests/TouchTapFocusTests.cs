// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>On touch platforms a tap outside the text editor ends the editing (the on-screen keyboard closes).</summary>
public class TouchTapFocusTests : HeadlessTest
{
    private sealed class Fixture : IDisposable
    {
        private readonly PlatformMetrics _metrics;

        public Fixture(bool touch)
        {
            _metrics = Platform.Metrics;
            Platform.Metrics = new PlatformMetrics { MousePresent = !touch, MouseWheelPresent = !touch };
            Form = new Form { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(0, 0, 400, 400), FormBorderStyle = FormBorderStyle.None };
            Panel = new Panel { Bounds = new Rectangle(0, 0, 400, 400) };
            TextBox = new TextBox { Bounds = new Rectangle(10, 10, 200, 24) };
            Label = new Label { Text = "Label", Bounds = new Rectangle(10, 50, 120, 24) };
            Button = new Button { Text = "Button", Bounds = new Rectangle(10, 90, 120, 30) };
            Combo = new ComboBox { Bounds = new Rectangle(10, 140, 200, 24), DropDownStyle = ComboBoxStyle.DropDown };
            Panel.Controls.AddRange([TextBox, Label, Button, Combo]);
            Form.Controls.Add(Panel);
            Form.Show();
            DoEvents();
            TextBox.Leave += (s, e) => Leaves++;
        }

        public Form Form { get; }

        public Panel Panel { get; }

        public TextBox TextBox { get; }

        public Label Label { get; }

        public Button Button { get; }

        public ComboBox Combo { get; }

        public int Leaves { get; private set; }

        public HeadlessWindow Window => WindowOf(Form);

        /// <summary>A tap (press and release) at a point of <paramref name="control"/>'s client area.</summary>
        public void Tap(Control control, Point client)
        {
            Point screen = control.PointToScreen(client);
            Point window = new(screen.X - Form.Left, screen.Y - Form.Top);
            Window.Sink.OnMouseDown(window, MouseButtons.Left, 1);
            Window.Sink.OnMouseUp(window, MouseButtons.Left);
            DoEvents();
        }

        public void Edit(Control editor)
        {
            editor.Focus();
            DoEvents();
            Assert.True(editor.ContainsFocus);
            Assert.True(Window.TextEditing);
        }

        public void Dispose()
        {
            Form.Dispose();
            Platform.Metrics = _metrics;
        }
    }

    [Fact]
    public void TapOnTheEmptyAreaOfAContainer_EndsTheEditing()
    {
        using Fixture f = new(touch: true);
        f.Edit(f.TextBox);
        f.Tap(f.Panel, new Point(300, 300));
        Assert.False(f.TextBox.Focused);
        Assert.False(f.Window.TextEditing);
        Assert.Equal(1, f.Leaves);
    }

    [Fact]
    public void TapOnALabel_EndsTheEditing()
    {
        using Fixture f = new(touch: true);
        f.Edit(f.TextBox);
        f.Tap(f.Label, new Point(5, 5));
        Assert.False(f.TextBox.Focused);
        Assert.False(f.Window.TextEditing);
    }

    [Fact]
    public void TapOnTheEditor_KeepsTheEditing()
    {
        using Fixture f = new(touch: true);
        f.Edit(f.TextBox);
        f.Tap(f.TextBox, new Point(20, 8));
        Assert.True(f.TextBox.Focused);
        Assert.True(f.Window.TextEditing);
        Assert.Equal(0, f.Leaves);
    }

    [Fact]
    public void TapOnTheButtonOfAComboBox_KeepsTheEditing()
    {
        using Fixture f = new(touch: true);
        f.Edit(f.Combo);
        f.Tap(f.Combo, new Point(f.Combo.Width - 6, 8));
        Assert.True(f.Combo.ContainsFocus);
    }

    [Fact]
    public void TapOnAButton_MovesTheFocusToIt()
    {
        using Fixture f = new(touch: true);
        f.Edit(f.TextBox);
        f.Tap(f.Button, new Point(10, 10));
        Assert.True(f.Button.Focused);
        Assert.False(f.Window.TextEditing);
    }

    [Fact]
    public void ClickOnTheEmptyAreaWithAMouse_KeepsTheFocus()
    {
        using Fixture f = new(touch: false);
        f.TextBox.Focus();
        DoEvents();
        f.Tap(f.Panel, new Point(300, 300));
        Assert.True(f.TextBox.Focused);
        Assert.Equal(0, f.Leaves);
    }
}
