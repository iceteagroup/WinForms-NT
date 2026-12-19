// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The source of mouse events (docs/TOUCH-GESTURES.md, phase 1): what a backend reports (a finger, a mouse, a pen) is on
///  the <see cref="MouseEventArgs"/> the core makes while it dispatches platform input, those the controls make from
///  them too, and in <see cref="Control.LastPointerSource"/>; events raised by code are the mouse's.
/// </summary>
public class PointerSourceTests : HeadlessTest, IDisposable
{
    public PointerSourceTests() => NTPointerInput.Report(PointerSource.Mouse);

    void IDisposable.Dispose()
    {
        NTPointerInput.Report(PointerSource.Mouse);
        Dispose();
    }

    private static (Form Form, Button Button, IPlatformWindowSink Sink) CreateForm()
    {
        Form form = new() { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(0, 0, 300, 200), FormBorderStyle = FormBorderStyle.None };
        Button button = new() { Bounds = new Rectangle(20, 20, 120, 40), Text = "Press" };
        form.Controls.Add(button);
        form.Show();
        DoEvents();
        return (form, button, (IPlatformWindowSink)form.NTOwnWindow!);
    }

    private static void Tap(IPlatformWindowSink sink, Point point)
    {
        sink.OnMouseMove(point);
        sink.OnMouseDown(point, MouseButtons.Left, 1);
        sink.OnMouseUp(point, MouseButtons.Left);
        DoEvents();
    }

    [Theory]
    [InlineData(PointerSource.Touch)]
    [InlineData(PointerSource.Pen)]
    [InlineData(PointerSource.Mouse)]
    public void MouseEvents_CarryTheReportedSource_AndClickSeesIt(PointerSource source)
    {
        (Form form, Button button, IPlatformWindowSink sink) = CreateForm();
        using (form)
        {
            List<PointerSource> seen = [];
            PointerSource? atClick = null;
            button.MouseDown += (s, e) => seen.Add(e.Source);
            button.MouseUp += (s, e) => seen.Add(e.Source);
            button.MouseClick += (s, e) => seen.Add(e.Source);
            button.Click += (s, e) => atClick = Control.LastPointerSource;

            NTPointerInput.Report(source);
            Tap(sink, new Point(60, 40));

            Assert.Equal([source, source, source], seen);
            Assert.Equal(source, atClick);
            Assert.Equal(source, Control.LastPointerSource);
        }
    }

    [Fact]
    public void EventsRaisedByCode_AreTheMouse_EvenAfterAFinger()
    {
        NTPointerInput.Report(PointerSource.Touch);
        Assert.Equal(PointerSource.Mouse, new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0).Source);
        Assert.Equal(PointerSource.Pen, new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0, PointerSource.Pen).Source);
        Assert.Equal(PointerSource.Touch, Control.LastPointerSource);
    }

    [Fact]
    public void ArgumentsMadeByAControl_FromAFingersInput_CarryTheFinger()
    {
        // DataGridViewCellMouseEventArgs is made by the grid from the mouse event it got.
        Form form = new() { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(0, 0, 400, 300), FormBorderStyle = FormBorderStyle.None };
        DataGridView grid = new() { Dock = DockStyle.Fill, AllowUserToAddRows = false, RowHeadersVisible = false };
        grid.Columns.Add("Name", "Name");
        grid.Rows.Add("First");
        grid.Rows.Add("Second");
        form.Controls.Add(grid);
        using (form)
        {
            form.Show();
            DoEvents();
            List<PointerSource> seen = [];
            grid.CellMouseClick += (s, e) => seen.Add(e.Source);
            Rectangle cell = grid.GetCellDisplayRectangle(0, 1, false);
            NTPointerInput.Report(PointerSource.Touch);
            Tap((IPlatformWindowSink)form.NTOwnWindow!, new Point(cell.X + 10, cell.Y + (cell.Height / 2)));
            Assert.Equal([PointerSource.Touch], seen);
        }
    }

    [Fact]
    public void AFingersPan_ScrollsWithWheelEventsOfTheFinger()
    {
        Form form = new() { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(0, 0, 300, 200), FormBorderStyle = FormBorderStyle.None };
        Panel panel = new() { Dock = DockStyle.Fill, AutoScroll = true };
        panel.Controls.Add(new Label { Bounds = new Rectangle(0, 0, 100, 900), Text = "Tall" });
        form.Controls.Add(panel);
        using (form)
        {
            form.Show();
            DoEvents();
            List<PointerSource> seen = [];
            panel.MouseWheel += (s, e) => seen.Add(e.Source);
            NTPointerInput.Report(PointerSource.Touch);
            Assert.True(form.NTOwnWindow!.TouchPan(panel, new Point(50, 50), 0, -40));
            Assert.NotEmpty(seen);
            Assert.All(seen, s => Assert.Equal(PointerSource.Touch, s));

            // The wheel of a mouse.
            seen.Clear();
            NTPointerInput.Report(PointerSource.Mouse);
            ((IPlatformWindowSink)form.NTOwnWindow!).OnMouseWheel(new Point(50, 50), 0, 120);
            Assert.All(seen, s => Assert.Equal(PointerSource.Mouse, s));
        }
    }
}
