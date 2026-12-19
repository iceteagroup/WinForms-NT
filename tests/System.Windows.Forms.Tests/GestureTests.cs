// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The touch gestures of controls (docs/TOUCH-GESTURES.md, "Events" and "Recognition"): raised by the core's recognizer
///  (<see cref="NTTouchInput"/>) before the fingers are turned into mouse and wheel input; a handler that sets Handled in
///  the Began phase takes the gesture.
/// </summary>
public class GestureTests : HeadlessTest
{
    /// <summary>A backend window stand-in: its pointer calls go to the form's sink.</summary>
    private sealed class FormWindow(Form form) : INTTouchWindow
    {
        public IPlatformWindowSink Sink => form.NTTopLevel!;

        public bool IsClosed => form.IsDisposed;

        public bool Visible => form.Visible;

        public void PointerEnter(PointF position) => Sink.OnMouseMove(Point.Truncate(position));

        public void PointerMotion(PointF position) => Sink.OnMouseMove(Point.Truncate(position));

        public void PointerButton(PointF position, MouseButtons button, bool down, int clicks)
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

        public void PointerLeave() => Sink.OnMouseLeave();
    }

    private static Form CreateForm(params Control[] controls)
    {
        Form form = new()
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(100, 100),
            ClientSize = new Size(400, 400),
        };
        form.Controls.AddRange(controls);
        form.Show();
        DoEvents();
        return form;
    }

    private static NTTouchInput Touch() => new(() => Platform.Metrics, _ => { });

    private static ListBox CreateList()
    {
        ListBox list = new() { Bounds = new Rectangle(10, 150, 200, 200), IntegralHeight = false };
        for (int i = 0; i < 100; i++)
        {
            list.Items.Add($"Item {i}");
        }

        return list;
    }

    // A finger from a point to another in steps of 10 ms; returns the time of the last step.
    private static double Drag(NTTouchInput touch, FormWindow window, PointF from, PointF to, double time, int steps = 10, bool lift = true)
    {
        touch.Down(window, 0, from, time);
        for (int i = 1; i <= steps; i++)
        {
            time += 10;
            touch.Move(0, new PointF(from.X + ((to.X - from.X) * i / steps), from.Y + ((to.Y - from.Y) * i / steps)), time);
        }

        if (lift)
        {
            touch.Up(0, time);
        }

        DoEvents();
        return time;
    }

    [Fact]
    public void LongPress_Handled_TakesThePress_NoClick()
    {
        Button button = new() { Bounds = new Rectangle(10, 10, 120, 40), Text = "Hold" };
        Form form = CreateForm(button);
        using (form)
        {
            List<GesturePhase> phases = [];
            int clicks = 0;
            button.Click += (_, _) => clicks++;
            button.LongPress += (_, e) =>
            {
                phases.Add(e.Phase);
                e.Handled = true;
                Assert.Equal(new Point(30, 20), e.Location);
            };

            NTTouchInput touch = Touch();
            FormWindow window = new(form);
            touch.Down(window, 0, new PointF(40, 30), 1000);
            touch.LongPressHeld();
            touch.Up(0, 1600);
            DoEvents();

            Assert.Equal([GesturePhase.Began, GesturePhase.Ended], phases);
            Assert.Equal(0, clicks);
        }
    }

    [Fact]
    public void LongPress_NotHandled_TheTapStillClicks_AndMovingAwayCancelsAHandledOne()
    {
        Button button = new() { Bounds = new Rectangle(10, 10, 120, 40), Text = "Hold" };
        Form form = CreateForm(button);
        using (form)
        {
            int clicks = 0;
            bool take = false;
            List<GesturePhase> phases = [];
            button.Click += (_, _) => clicks++;
            button.LongPress += (_, e) =>
            {
                phases.Add(e.Phase);
                e.Handled = take;
            };

            NTTouchInput touch = Touch();
            FormWindow window = new(form);
            touch.Down(window, 0, new PointF(40, 30), 1000);
            touch.LongPressHeld();
            touch.Up(0, 1100);
            DoEvents();
            Assert.Equal(1, clicks);
            Assert.Equal([GesturePhase.Began], phases);

            phases.Clear();
            take = true;
            touch.Down(window, 0, new PointF(40, 30), 3000);
            touch.LongPressHeld();
            touch.Move(0, new PointF(90, 30), 3600);
            touch.Up(0, 3700);
            DoEvents();
            Assert.Equal([GesturePhase.Began, GesturePhase.Canceled], phases);
            Assert.Equal(1, clicks);
        }
    }

    [Fact]
    public void Pan_Handled_GetsTheMovement_NotTheMouse()
    {
        Panel canvas = new() { Bounds = new Rectangle(10, 10, 300, 300) };
        Form form = CreateForm(canvas);
        using (form)
        {
            List<PanEventArgs> pans = [];
            int mouseDowns = 0;
            canvas.MouseDown += (_, _) => mouseDowns++;
            canvas.Pan += (_, e) =>
            {
                pans.Add(e);
                e.Handled = true;
            };

            NTTouchInput touch = Touch();
            Drag(touch, new FormWindow(form), new PointF(50, 50), new PointF(150, 50), 1000);

            Assert.Equal(GesturePhase.Began, pans[0].Phase);
            Assert.True(pans.Skip(1).Take(pans.Count - 2).All(p => p.Phase == GesturePhase.Changed));
            Assert.Equal(GesturePhase.Ended, pans[^1].Phase);
            Assert.Equal(new Point(100, 0), pans[^1].Translation);
            Assert.Equal(100, pans.Sum(p => p.Delta.X));
            Assert.True(pans[^1].Velocity.X > 0.5f);
            Assert.Equal(0, mouseDowns);
        }
    }

    [Fact]
    public void Pan_NotHandled_ScrollsAsBefore()
    {
        ListBox list = CreateList();
        Form form = CreateForm(list);
        using (form)
        {
            int began = 0;
            list.Pan += (_, e) => began += e.Phase == GesturePhase.Began ? 1 : 0;
            NTTouchInput touch = Touch();
            Drag(touch, new FormWindow(form), new PointF(100, 330), new PointF(100, 180), 1000, steps: 30);
            Assert.Equal(1, began);
            Assert.True(list.TopIndex > 5, $"TopIndex {list.TopIndex}");
        }
    }

    [Fact]
    public void Swipe_SidewaysOnAVerticalList_IsASwipe_ASlowDragIsNot()
    {
        ListBox list = CreateList();
        Form form = CreateForm(list);
        using (form)
        {
            List<SwipeEventArgs> swipes = [];
            list.Swipe += (_, e) => swipes.Add(e);
            NTTouchInput touch = Touch();
            FormWindow window = new(form);

            Drag(touch, window, new PointF(180, 250), new PointF(60, 255), 1000, steps: 8);
            SwipeEventArgs swipe = Assert.Single(swipes);
            Assert.Equal(SwipeDirection.Left, swipe.Direction);
            Assert.True(swipe.Distance >= 100);
            Assert.True(swipe.Velocity > 0.3f);
            Assert.Equal(0, list.TopIndex);

            // Slow: 120 pixels in 1.2 seconds.
            swipes.Clear();
            Drag(touch, window, new PointF(180, 250), new PointF(60, 250), 5000, steps: 120);
            Assert.Empty(swipes);

            // Vertical on a vertical list scrolls it: no swipe.
            Drag(touch, window, new PointF(100, 330), new PointF(100, 190), 9000, steps: 8);
            Assert.Empty(swipes);
        }
    }

    [Fact]
    public void Swipe_OverAButton_BubblesToTheParentThatHandlesIt()
    {
        Button button = new() { Bounds = new Rectangle(10, 10, 300, 60), Text = "Wide" };
        Panel panel = new() { Bounds = new Rectangle(0, 0, 400, 400) };
        panel.Controls.Add(button);
        Form form = CreateForm(panel);
        using (form)
        {
            SwipeDirection? direction = null;
            panel.Swipe += (_, e) =>
            {
                direction = e.Direction;
                e.Handled = true;
            };

            Drag(Touch(), new FormWindow(form), new PointF(40, 40), new PointF(250, 40), 1000, steps: 8);
            Assert.Equal(SwipeDirection.Right, direction);
        }
    }

    [Fact]
    public void Pinch_Handled_ScalesAndRotates_NoWheelNotches()
    {
        Panel canvas = new() { Bounds = new Rectangle(0, 0, 400, 400) };
        Form form = CreateForm(canvas);
        using (form)
        {
            List<PinchEventArgs> pinches = [];
            List<RotateEventArgs> rotations = [];
            int wheels = 0;
            canvas.MouseWheel += (_, _) => wheels++;
            canvas.Pinch += (_, e) =>
            {
                pinches.Add(e);
                e.Handled = true;
            };
            canvas.Rotate += (_, e) =>
            {
                rotations.Add(e);
                e.Handled = true;
            };

            NTTouchInput touch = Touch();
            FormWindow window = new(form);
            touch.Down(window, 0, new PointF(150, 200), 1000);
            touch.Down(window, 1, new PointF(250, 200), 1010);
            for (int i = 1; i <= 10; i++)
            {
                // Apart to twice the distance, turning by 90 degrees about the center (200, 200).
                double angle = Math.PI / 2 * i / 10;
                double r = 50 * (1 + (i / 10.0));
                touch.Move(0, new PointF((float)(200 - (r * Math.Cos(angle))), (float)(200 - (r * Math.Sin(angle)))), 1010 + (i * 10));
                touch.Move(1, new PointF((float)(200 + (r * Math.Cos(angle))), (float)(200 + (r * Math.Sin(angle)))), 1015 + (i * 10));
            }

            touch.Up(1, 1200);
            touch.Up(0, 1210);
            DoEvents();

            Assert.Equal(GesturePhase.Began, pinches[0].Phase);
            Assert.Equal(GesturePhase.Ended, pinches[^1].Phase);
            Assert.InRange(pinches[^1].Scale, 1.6f, 2.1f);
            Assert.Equal(new Point(200, 200), pinches[^1].Center);
            Assert.Equal(GesturePhase.Ended, rotations[^1].Phase);
            Assert.InRange(rotations[^1].Angle, 75f, 95f);
            Assert.Equal(0, wheels);
        }
    }

    [Fact]
    public void TouchDown_Handled_TakesTheWholeTouch()
    {
        Button button = new() { Bounds = new Rectangle(10, 10, 200, 200), Text = "Sign here" };
        Form form = CreateForm(button);
        using (form)
        {
            List<string> seen = [];
            int clicks = 0;
            button.Click += (_, _) => clicks++;
            button.TouchDown += (_, e) =>
            {
                seen.Add($"down {e.Id} {e.IsPrimary}");
                e.Handled = true;
            };
            button.TouchMove += (_, e) => seen.Add($"move {e.Id} {e.Location}");
            button.TouchUp += (_, e) => seen.Add($"up {e.Id}");

            NTTouchInput touch = Touch();
            FormWindow window = new(form);
            touch.Down(window, 0, new PointF(30, 30), 1000);
            touch.Down(window, 7, new PointF(80, 30), 1010);
            touch.Move(0, new PointF(60, 60), 1020);
            touch.Up(7, 1030);
            touch.Up(0, 1040);
            DoEvents();

            Assert.Equal(["down 0 True", "down 7 False", "move 0 {X=50,Y=50}", "up 7", "up 0"], seen);
            Assert.Equal(0, clicks);
            Assert.False(touch.IsActive);
        }
    }

    [Fact]
    public void EdgeSwipe_FromTheLeftEdgeOfTheScreen_GoesToTheForm()
    {
        Button button = new() { Bounds = new Rectangle(0, 0, 200, 100), Text = "At the edge" };
        Form form = CreateForm(button);
        form.Location = Point.Empty;
        DoEvents();
        using (form)
        {
            SwipeDirection? direction = null;
            int clicks = 0;
            button.Click += (_, _) => clicks++;
            form.EdgeSwipe += (_, e) => direction = e.Direction;

            NTTouchInput touch = Touch();
            FormWindow window = new(form);
            Drag(touch, window, new PointF(5, 50), new PointF(150, 52), 1000, steps: 8);
            Assert.Equal(SwipeDirection.Right, direction);
            Assert.Equal(0, clicks);

            // Away from the edge: the button as before.
            direction = null;
            touch.Down(window, 0, new PointF(100, 50), 5000);
            touch.Up(0, 5050);
            DoEvents();
            Assert.Null(direction);
            Assert.Equal(1, clicks);
        }
    }

    [Fact]
    public void PullToRefresh_HoldsTheContentUntilTheRefreshCompletes()
    {
        bool supported = NTOverscroll.Supported;
        NTOverscroll.Supported = true;
        try
        {
            ListBox list = CreateList();
            list.PullToRefresh = true;
            Form form = CreateForm(list);
            using (form)
            {
                TaskCompletionSource done = new();
                int refreshes = 0;
                list.RefreshRequested += (_, e) =>
                {
                    refreshes++;
                    e.Deferral = done.Task;
                };

                NTTouchInput touch = Touch();
                FormWindow window = new(form);

                // A short pull springs back without a refresh.
                Drag(touch, window, new PointF(100, 160), new PointF(100, 200), 1000);
                Assert.Equal(0, refreshes);

                // Far enough: the refresh, the content held down until it completes.
                NTOverscroll.Cancel(form.NTTopLevel!);
                Drag(touch, window, new PointF(100, 160), new PointF(100, 360), 5000, steps: 20);
                DoEvents();
                Assert.Equal(1, refreshes);
                Assert.True(NTOverscroll.Current?.IsRefreshing);

                done.SetResult();
                for (int i = 0; i < 50 && NTOverscroll.Current?.IsRefreshing == true; i++)
                {
                    Thread.Sleep(10);
                    DoEvents();
                }

                Assert.False(NTOverscroll.Current?.IsRefreshing ?? false);
                NTOverscroll.Cancel(form.NTTopLevel!);
            }
        }
        finally
        {
            NTOverscroll.Supported = supported;
        }
    }

    [Fact]
    public void TabControl_ASwipeOverAPage_GoesToTheNextPage()
    {
        TabControl tabs = new() { Bounds = new Rectangle(0, 0, 400, 400) };
        tabs.TabPages.Add("One");
        tabs.TabPages.Add("Two");
        tabs.TabPages[0].Controls.Add(new Button { Bounds = new Rectangle(20, 20, 200, 60), Text = "On the page" });
        Form form = CreateForm(tabs);
        using (form)
        {
            NTTouchInput touch = Touch();
            FormWindow window = new(form);
            Drag(touch, window, new PointF(300, 200), new PointF(100, 205), 1000, steps: 8);
            Assert.Equal(1, tabs.SelectedIndex);
            Drag(touch, window, new PointF(100, 200), new PointF(300, 205), 3000, steps: 8);
            Assert.Equal(0, tabs.SelectedIndex);
        }
    }

    [Fact]
    public void RowSwipes_OnAListViewItem_AndADataGridViewRow()
    {
        ListView view = new() { Bounds = new Rectangle(0, 0, 200, 300), View = View.Details, FullRowSelect = true };
        view.Columns.Add("Name", 180);
        for (int i = 0; i < 5; i++)
        {
            view.Items.Add($"Item {i}");
        }

        DataGridView grid = new() { Bounds = new Rectangle(200, 0, 200, 300), AllowUserToAddRows = false, RowHeadersVisible = false };
        grid.Columns.Add("Name", "Name");
        for (int i = 0; i < 5; i++)
        {
            grid.Rows.Add($"Row {i}");
        }

        Form form = CreateForm(view, grid);
        using (form)
        {
            ListViewItemSwipedEventArgs? item = null;
            DataGridViewRowSwipedEventArgs? row = null;
            view.ItemSwiped += (_, e) => item = e;
            grid.RowSwiped += (_, e) => row = e;

            Rectangle second = view.Items[1].Bounds;
            int y = second.Y + (second.Height / 2);
            NTTouchInput touch = Touch();
            FormWindow window = new(form);
            Drag(touch, window, new PointF(170, y), new PointF(40, y), 1000, steps: 8);
            Assert.Same(view.Items[1], item?.Item);
            Assert.Equal(SwipeDirection.Left, item?.Direction);

            Rectangle cell = grid.GetRowDisplayRectangle(2, false);
            y = cell.Y + (cell.Height / 2);
            Drag(touch, window, new PointF(220, y), new PointF(380, y), 3000, steps: 8);
            Assert.Equal(2, row?.RowIndex);
            Assert.Equal(SwipeDirection.Right, row?.Direction);
        }
    }

    [Fact]
    public void OrgChart_ZoomsWithAPinch_Smoothly()
    {
        OrgChart chart = new() { Bounds = new Rectangle(0, 0, 400, 400) };
        Form form = CreateForm(chart);
        using (form)
        {
            float before = chart.ZoomFactor;
            int wheels = 0;
            chart.MouseWheel += (_, _) => wheels++;
            NTTouchInput touch = Touch();
            FormWindow window = new(form);
            touch.Down(window, 0, new PointF(180, 200), 1000);
            touch.Down(window, 1, new PointF(220, 200), 1010);
            List<float> zooms = [];
            for (int i = 1; i <= 10; i++)
            {
                touch.Move(0, new PointF(180 - (i * 4), 200), 1010 + (i * 10));
                touch.Move(1, new PointF(220 + (i * 4), 200), 1015 + (i * 10));
                zooms.Add(chart.ZoomFactor);
            }

            touch.Up(0, 1200);
            touch.Up(1, 1210);
            DoEvents();

            // Twice as far apart: about twice the zoom (within the chart's limits), in many small steps.
            Assert.True(chart.ZoomFactor > before * 1.5f, $"{before} -> {chart.ZoomFactor}");
            Assert.True(zooms.Distinct().Count() > 4);
            Assert.Equal(0, wheels);
        }
    }
}
