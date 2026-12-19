// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

public class InputTests : HeadlessTest
{
    private sealed class Target : Control
    {
        public List<string> Log { get; } = [];

        public Target() => SetStyle(ControlStyles.Selectable | ControlStyles.UserMouse, true);

        protected override void OnMouseDown(MouseEventArgs e) { Log.Add($"down {e.Location}"); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { Log.Add($"up {e.Location}"); base.OnMouseUp(e); }
        protected override void OnClick(EventArgs e) { Log.Add("click"); base.OnClick(e); }
        protected override void OnDoubleClick(EventArgs e) { Log.Add("dblclick"); base.OnDoubleClick(e); }
        protected override void OnMouseEnter(EventArgs e) { Log.Add("enter"); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { Log.Add("leave"); base.OnMouseLeave(e); }
        protected override void OnKeyDown(KeyEventArgs e) { Log.Add($"keydown {e.KeyCode}"); base.OnKeyDown(e); }
        protected override void OnKeyPress(KeyPressEventArgs e) { Log.Add($"keypress {e.KeyChar}"); base.OnKeyPress(e); }
        protected override void OnGotFocus(EventArgs e) { Log.Add("gotfocus"); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Log.Add("lostfocus"); base.OnLostFocus(e); }
    }

    private static (Form Form, Target A, Target B) Create()
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(200, 100) };
        Target a = new() { Bounds = new Rectangle(10, 10, 50, 50), TabIndex = 0 };
        Target b = new() { Bounds = new Rectangle(100, 10, 50, 50), TabIndex = 1 };
        form.Controls.Add(a);
        form.Controls.Add(b);
        form.Show();
        DoEvents();
        return (form, a, b);
    }

    [Fact]
    public void Click_IsRoutedToTheControlUnderTheMouse_InClientCoordinates()
    {
        (Form form, Target a, Target b) = Create();
        using (form)
        {
            WindowOf(form).Click(115, 25);
            Assert.Contains("down {X=15,Y=15}", b.Log);
            Assert.Contains("click", b.Log);
            Assert.DoesNotContain("click", a.Log);
        }
    }

    [Fact]
    public void MouseEnterLeave_AreRaisedWhenMovingBetweenControls()
    {
        (Form form, Target a, Target b) = Create();
        using (form)
        {
            HeadlessWindowExtensions.Move(WindowOf(form), 20, 20);
            HeadlessWindowExtensions.Move(WindowOf(form), 120, 20);
            Assert.Equal(["enter", "leave"], a.Log.Where(l => l is "enter" or "leave"));
            Assert.Equal(["enter"], b.Log.Where(l => l is "enter" or "leave"));
        }
    }

    [Fact]
    public void DoubleClick_IsRaised()
    {
        (Form form, Target a, _) = Create();
        using (form)
        {
            WindowOf(form).DoubleClick(20, 20);
            Assert.Contains("dblclick", a.Log);
        }
    }

    [Fact]
    public void Keyboard_GoesToTheFocusedControl_AndTabMovesTheFocus()
    {
        (Form form, Target a, Target b) = Create();
        using (form)
        {
            a.Focus();
            Assert.True(a.Focused);

            WindowOf(form).KeyPress(Keys.A, "a");
            Assert.Contains("keydown A", a.Log);
            Assert.Contains("keypress a", a.Log);

            WindowOf(form).KeyPress(Keys.Tab);
            Assert.True(b.Focused);
            Assert.Contains("lostfocus", a.Log);
            Assert.Contains("gotfocus", b.Log);
        }
    }

    [Fact]
    public void Invoke_FromAnotherThread_RunsOnTheUIThread()
    {
        (Form form, Target a, _) = Create();
        using (form)
        {
            int uiThread = Environment.CurrentManagedThreadId;
            int calledOn = -1;
            Task task = Task.Run(() => a.Invoke(() => calledOn = Environment.CurrentManagedThreadId));
            while (!task.IsCompleted)
            {
                NTDispatcher.RunOnce(TimeSpan.FromMilliseconds(10));
            }

            Assert.Equal(uiThread, calledOn);
        }
    }

    [Fact]
    public void Timer_Ticks()
    {
        int ticks = 0;
        using Timer timer = new() { Interval = 10 };
        timer.Tick += (s, e) => ticks++;
        timer.Start();
        DateTime end = DateTime.UtcNow.AddSeconds(2);
        while (ticks < 3 && DateTime.UtcNow < end)
        {
            NTDispatcher.RunOnce(TimeSpan.FromMilliseconds(5));
        }

        Assert.True(ticks >= 3);
    }
}

internal static class HeadlessWindowExtensions
{
    internal static void Move(Platform.Headless.HeadlessWindow window, int x, int y) => window.MouseMove(x, y);
}
