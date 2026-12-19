// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;

namespace System.Windows.Forms.Tests;

/// <summary>
///  A pinch's Ctrl+wheel notches (NTTouchInput) go to the nearest control that zooms with them; a control that would
///  only scroll does not get them (a pinch never scrolls), while a wheel still scrolls it.
/// </summary>
public class PinchTests : HeadlessTest
{
    private static (Form Form, Panel Panel, IPlatformWindowSink Sink) CreateForm(Control inside)
    {
        Form form = new() { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(0, 0, 300, 200), FormBorderStyle = FormBorderStyle.None };
        Panel panel = new() { Dock = DockStyle.Fill, AutoScroll = true };
        panel.Controls.Add(new Label { Bounds = new Rectangle(0, 0, 100, 900), Text = "Tall" });
        panel.Controls.Add(inside);
        form.Controls.Add(panel);
        form.Show();
        DoEvents();
        return (form, panel, (IPlatformWindowSink)form.NTOwnWindow!);
    }

    [Fact]
    public void APinch_OverAControlThatOnlyScrolls_DoesNotScrollIt_AWheelDoes()
    {
        (Form form, Panel panel, IPlatformWindowSink sink) = CreateForm(new Label { Bounds = new Rectangle(150, 0, 50, 50) });
        using (form)
        {
            panel.AutoScrollPosition = new Point(0, 300);
            int before = -panel.AutoScrollPosition.Y;
            NTTouchInput.PinchNotch(sink, new Point(50, 50), 120);
            Assert.Equal(before, -panel.AutoScrollPosition.Y);

            sink.OnMouseWheel(new Point(50, 50), 0, 120);
            Assert.NotEqual(before, -panel.AutoScrollPosition.Y);
        }
    }

    [Fact]
    public void APinch_GoesToTheNearestControlWithAWheelHandler_UnderTheFingers()
    {
        Label zoomer = new() { Bounds = new Rectangle(150, 20, 100, 100) };
        (Form form, Panel panel, IPlatformWindowSink sink) = CreateForm(zoomer);
        using (form)
        {
            List<int> deltas = [];
            zoomer.MouseWheel += (s, e) => deltas.Add(e.Delta);
            int before = -panel.AutoScrollPosition.Y;
            NTTouchInput.PinchNotch(sink, new Point(180, 50), 120);
            NTTouchInput.PinchNotch(sink, new Point(180, 50), -120);
            Assert.Equal([120, -120], deltas);
            Assert.Equal(before, -panel.AutoScrollPosition.Y);
        }
    }

    [Fact]
    public void ZoomingControls_TakeAPinch()
    {
        Assert.True(new OrgChart().NTTakesPinch);
        Assert.True(new GanttView().NTTakesPinch);
        Assert.True(new MapView().NTTakesPinch);
        Assert.False(new Panel().NTTakesPinch);
        Assert.False(new ListBox().NTTakesPinch);
    }
}
