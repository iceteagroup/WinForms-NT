// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

extern alias WaylandBackend;

using System.Windows.Forms.Platform;
using WaylandBackend::System.Windows.Forms.Platform.Wayland;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The touch screens of the Wayland backend (<c>wl_touch</c> through <see cref="WaylandTouch"/>): the event path from
///  the first finger to the controls of a form, on the headless platform. No compositor of the tests has a virtual
///  touch device (wlroots has virtual pointers and keyboards only), so the protocol side (the seat's wl_touch handler,
///  which takes the arrival times and the first finger) is not run here.
/// </summary>
public class WaylandTouchTests : HeadlessTest
{
    /// <summary>A Wayland window stand-in: the pointer calls of WaylandWindow, without its chrome (client area only).</summary>
    private sealed class FormWindow(Form form) : IWaylandTouchWindow
    {
        public IPlatformWindowSink Sink => form.NTTopLevel!;

        public bool IsClosed => form.IsDisposed;

        public bool Visible => form.Visible;

        public void OnPointerEnter(PointF position) => Sink.OnMouseMove(Point.Truncate(position));

        public void OnPointerMotion(PointF position) => Sink.OnMouseMove(Point.Truncate(position));

        public void OnPointerButton(PointF position, MouseButtons button, bool down, int clicks)
        {
            if (down)
            {
                Sink.OnMouseDown(Point.Truncate(position), button, clicks);
            }
            else
            {
                Sink.OnMouseUp(Point.Truncate(position), button);
            }
        }

        public void OnPointerLeave() => Sink.OnMouseLeave();
    }

    private static (Form Form, Button Button, ListBox List) CreateForm()
    {
        Form form = new()
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Location = Point.Empty,
            ClientSize = new Size(300, 300),
        };
        Button button = new() { Bounds = new Rectangle(10, 10, 100, 30), Text = "Tap" };
        ListBox list = new() { Bounds = new Rectangle(10, 60, 200, 200), IntegralHeight = false };
        for (int i = 0; i < 100; i++)
        {
            list.Items.Add($"Item {i}");
        }

        form.Controls.Add(button);
        form.Controls.Add(list);
        form.Show();
        DoEvents();
        return (form, button, list);
    }

    [Fact]
    public void Tap_OnAButton_ClicksIt()
    {
        (Form form, Button button, _) = CreateForm();
        using (form)
        {
            int clicks = 0;
            button.Click += (_, _) => clicks++;
            MouseButtons buttons = MouseButtons.None;
            WaylandTouch touch = new(() => Platform.Metrics, b => buttons = b);
            FormWindow window = new(form);
            touch.Down(window, 0, new PointF(40, 20), 1000);
            Assert.Equal(MouseButtons.Left, buttons);
            touch.Up(0, 1080);
            DoEvents();
            Assert.Equal(1, clicks);
            Assert.Equal(MouseButtons.None, buttons);
            Assert.False(touch.IsActive);
        }
    }

    [Fact]
    public void Drag_OnAList_PansIt_AndALiftWhileMovingFlingsIt()
    {
        (Form form, _, ListBox list) = CreateForm();
        using (form)
        {
            WaylandTouch touch = new(() => Platform.Metrics, _ => { });
            FormWindow window = new(form);
            list.SelectedIndex = -1;

            // A finger dragged up by 120 units over 120 ms: the list follows it (no item is selected: not a click).
            touch.Down(window, 3, new PointF(100, 240), 0);
            for (int t = 1; t <= 12; t++)
            {
                touch.Motion(3, new PointF(100, 240 - (t * 10)), t * 10);
            }

            DoEvents();
            int panned = list.TopIndex;
            Assert.True(panned > 0, $"TopIndex {panned}");

            touch.Up(3, 130);
            Assert.True(touch.IsFlinging);
            for (long t = 140; t < 3000 && touch.IsFlinging; t += 16)
            {
                touch.StepFling(t);
            }

            DoEvents();
            Assert.True(list.TopIndex > panned, $"TopIndex {list.TopIndex} after the fling, {panned} before");
            Assert.Equal(-1, list.SelectedIndex);
        }
    }

    [Fact]
    public void TwoFingers_Pinch_AsCtrlWheelNotchesAtTheirMidpoint_TheFirstFingersPanAbandoned()
    {
        (Form form, _, ListBox list) = CreateForm();
        using (form)
        {
            Keys modifiers = Keys.None;
            List<(int Delta, Keys Modifiers)> wheels = [];
            list.MouseWheel += (s, e) => wheels.Add((e.Delta, modifiers));
            WaylandTouch touch = new(() => Platform.Metrics, _ => { }, keys => modifiers = keys);
            FormWindow window = new(form);

            // The fingers 40 units apart, spread to 120 (a factor of 3: six notches of 1.2), then pinched back.
            touch.Down(window, 1, new PointF(80, 120), 0);
            touch.Down(window, 2, new PointF(120, 120), 10);
            for (int t = 1; t <= 10; t++)
            {
                touch.Motion(1, new PointF(80 - (t * 4), 120), 10 + (t * 10));
                touch.Motion(2, new PointF(120 + (t * 4), 120), 10 + (t * 10));
            }

            Assert.Equal(6, wheels.Count(w => w.Delta == 120));
            Assert.All(wheels, w => Assert.Equal(Keys.Control, w.Modifiers));
            Assert.Equal(Keys.None, modifiers);

            // The first finger lifted: nothing more until the second is too; then a tap is a tap again.
            touch.Up(1, 200);
            touch.Motion(2, new PointF(60, 60), 210);
            touch.Up(2, 220);
            Assert.False(touch.IsActive);
            Assert.False(touch.IsFlinging);
        }
    }

    [Fact]
    public void Tap_OnAList_SelectsTheItem_AndACancelledTouchDoesNothing()
    {
        (Form form, _, ListBox list) = CreateForm();
        using (form)
        {
            WaylandTouch touch = new(() => Platform.Metrics, _ => { });
            FormWindow window = new(form);
            list.SelectedIndex = -1;

            // The press on a scrollable list is held back until the finger lifts: a tap is a click on the item.
            touch.Down(window, 1, new PointF(50, 65), 0);
            Assert.Equal(-1, list.SelectedIndex);
            touch.Up(1, 50);
            DoEvents();
            Assert.Equal(0, list.SelectedIndex);

            // The compositor took the touch (a gesture): no click.
            touch.Down(window, 2, new PointF(50, 85), 5000);
            touch.Cancel();
            DoEvents();
            Assert.Equal(0, list.SelectedIndex);
            Assert.False(touch.IsActive);
        }
    }
}
