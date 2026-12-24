// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

public class ScrollBarTests : HeadlessTest
{
    private static (Form Form, T Bar, List<ScrollEventArgs> Events) Create<T>(Rectangle bounds) where T : ScrollBar, new()
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(300, 200), StartPosition = FormStartPosition.Manual };
        T bar = new() { Bounds = bounds };
        List<ScrollEventArgs> events = [];
        bar.Scroll += (s, e) => events.Add(e);
        form.Controls.Add(bar);
        form.Show();
        DoEvents();
        return (form, bar, events);
    }

    [Fact]
    public void Defaults_MatchWindowsForms()
    {
        using VScrollBar v = new();
        using HScrollBar h = new();
        Assert.Equal(new Size(SystemInformation.VerticalScrollBarWidth, 80), v.Size);
        Assert.Equal(new Size(80, SystemInformation.HorizontalScrollBarHeight), h.Size);
        Assert.False(v.TabStop);
        Assert.Equal((0, 100, 1, 10, 0), (v.Minimum, v.Maximum, v.SmallChange, v.LargeChange, v.Value));
    }

    [Fact]
    public void ClickOnArrows_ScrollsBySmallChange_AndEndsWithEndScroll()
    {
        (Form form, VScrollBar bar, List<ScrollEventArgs> events) = Create<VScrollBar>(new Rectangle(10, 10, 17, 150));
        using (form)
        {
            int valueChanged = 0;
            bar.ValueChanged += (s, e) => valueChanged++;

            // Down arrow (the bottom 17 pixels).
            WindowOf(form).Click(18, 10 + 150 - 5);
            Assert.Equal(1, bar.Value);
            Assert.Equal(1, valueChanged);
            Assert.Equal([ScrollEventType.SmallIncrement, ScrollEventType.EndScroll], events.Select(e => e.Type));
            Assert.Equal((0, 1), (events[0].OldValue, events[0].NewValue));
            Assert.Equal(ScrollOrientation.VerticalScroll, events[0].ScrollOrientation);

            events.Clear();
            WindowOf(form).Click(18, 15);
            Assert.Equal(0, bar.Value);
            Assert.Equal([ScrollEventType.SmallDecrement, ScrollEventType.EndScroll], events.Select(e => e.Type));
        }
    }

    [Fact]
    public void ClickOnTrack_ScrollsByLargeChange_AndStopsAtMaximumMinusLargeChange()
    {
        (Form form, HScrollBar bar, List<ScrollEventArgs> events) = Create<HScrollBar>(new Rectangle(10, 10, 200, 17));
        using (form)
        {
            bar.Maximum = 30;
            bar.LargeChange = 10;
            WindowOf(form).Click(10 + 150, 18);
            Assert.Equal(10, bar.Value);
            Assert.Equal(ScrollEventType.LargeIncrement, events[0].Type);
            Assert.Equal(ScrollOrientation.HorizontalScroll, events[0].ScrollOrientation);

            WindowOf(form).Click(10 + 150, 18);
            WindowOf(form).Click(10 + 180, 18);
            WindowOf(form).Click(10 + 180, 18);

            // Maximum - LargeChange + 1.
            Assert.Equal(21, bar.Value);
        }
    }

    [Fact]
    public void DraggingTheThumb_RaisesThumbTrack_ThenThumbPosition()
    {
        (Form form, VScrollBar bar, List<ScrollEventArgs> events) = Create<VScrollBar>(new Rectangle(10, 10, 17, 134));
        using (form)
        {
            // Track: 134 - 2 * 17 = 100 pixels; range 0..100 with a page of 10: the thumb is 9 pixels (min 8).
            HeadlessWindowExtensions.Move(WindowOf(form), 18, 10 + 17 + 3);
            WindowOf(form).MouseDown(18, 10 + 17 + 3);
            Assert.Empty(events);
            WindowOf(form).MouseMove(18, 10 + 17 + 3 + 45);
            Assert.Equal(ScrollEventType.ThumbTrack, events[^1].Type);
            int tracked = bar.Value;
            Assert.InRange(tracked, 40, 60);
            Assert.Equal(tracked, events[^1].NewValue);

            WindowOf(form).MouseMove(18, 10 + 134 + 20);
            Assert.Equal(91, bar.Value);

            WindowOf(form).MouseUp(18, 10 + 134 + 20);
            Assert.Equal(ScrollEventType.ThumbPosition, events[^2].Type);
            Assert.Equal(91, events[^2].NewValue);
            Assert.Equal(ScrollEventType.EndScroll, events[^1].Type);
            Assert.Equal(91, bar.Value);
        }
    }

    [Fact]
    public void ScrollHandler_CanChangeTheNewValue()
    {
        (Form form, VScrollBar bar, List<ScrollEventArgs> events) = Create<VScrollBar>(new Rectangle(10, 10, 17, 150));
        using (form)
        {
            bar.Scroll += (s, e) =>
            {
                if (e.Type == ScrollEventType.SmallIncrement)
                {
                    e.NewValue = 42;
                }
            };

            WindowOf(form).Click(18, 155);
            Assert.Equal(42, bar.Value);
        }
    }

    [Fact]
    public void Keyboard_ScrollsWhenFocused()
    {
        (Form form, HScrollBar bar, List<ScrollEventArgs> events) = Create<HScrollBar>(new Rectangle(10, 10, 200, 17));
        using (form)
        {
            bar.TabStop = true;
            bar.Focus();
            Assert.True(bar.Focused);

            WindowOf(form).KeyPress(Keys.Right);
            Assert.Equal(1, bar.Value);
            Assert.Equal([ScrollEventType.SmallIncrement, ScrollEventType.EndScroll], events.Select(e => e.Type));

            WindowOf(form).KeyPress(Keys.Down);
            Assert.Equal(2, bar.Value);
            WindowOf(form).KeyPress(Keys.PageDown);
            Assert.Equal(12, bar.Value);
            WindowOf(form).KeyPress(Keys.End);
            Assert.Equal(91, bar.Value);
            Assert.Equal(ScrollEventType.Last, events[^2].Type);
            WindowOf(form).KeyPress(Keys.PageUp);
            Assert.Equal(81, bar.Value);
            WindowOf(form).KeyPress(Keys.Left);
            Assert.Equal(80, bar.Value);
            WindowOf(form).KeyPress(Keys.Home);
            Assert.Equal(0, bar.Value);
            Assert.Equal(ScrollEventType.First, events[^2].Type);
        }
    }

    [Fact]
    public void Click_DoesNotFocusWhenNotTabStop()
    {
        (Form form, VScrollBar bar, _) = Create<VScrollBar>(new Rectangle(10, 10, 17, 150));
        using (form)
        {
            WindowOf(form).Click(18, 155);
            Assert.False(bar.Focused);

            bar.TabStop = true;
            WindowOf(form).Click(18, 155);
            Assert.True(bar.Focused);
        }
    }

    [Fact]
    public void Wheel_ScrollsBySmallChange()
    {
        (Form form, VScrollBar bar, List<ScrollEventArgs> events) = Create<VScrollBar>(new Rectangle(10, 10, 17, 150));
        using (form)
        {
            bar.Value = 50;
            WindowOf(form).Wheel(18, 80, -240);
            Assert.Equal(52, bar.Value);
            Assert.Equal([ScrollEventType.SmallIncrement, ScrollEventType.SmallIncrement, ScrollEventType.EndScroll], events.Select(e => e.Type));
        }
    }

    [Fact]
    public void ThumbDrag_AfterTheValueChangedByTheWheel_StartsFromTheThumbWhereItIs()
    {
        // The thumb was dragged to the end, then the wheel scrolled back to the top: the next press on the thumb (now at
        // the top) must not use the track position of the old drag (the thumb jumped back to the end at the first move).
        (Form form, VScrollBar bar, List<ScrollEventArgs> events) = Create<VScrollBar>(new Rectangle(10, 10, 17, 134));
        using (form)
        {
            WindowOf(form).MouseDown(18, 10 + 17 + 3);
            WindowOf(form).MouseMove(18, 10 + 134 + 20);
            WindowOf(form).MouseUp(18, 10 + 134 + 20);
            Assert.Equal(91, bar.Value);

            for (int i = 0; i < 40 && bar.Value > 0; i++)
            {
                WindowOf(form).Wheel(18, 80, 120 * 10);
            }

            Assert.Equal(0, bar.Value);
            events.Clear();

            // Press in the middle of the thumb at the top, move by 2 pixels: the thumb follows the mouse by 2 pixels.
            WindowOf(form).MouseDown(18, 10 + 17 + 4);
            WindowOf(form).MouseMove(18, 10 + 17 + 6);
            Assert.InRange(bar.Value, 1, 3);
            WindowOf(form).MouseMove(18, 10 + 17 + 4);
            Assert.Equal(0, bar.Value);
            WindowOf(form).MouseUp(18, 10 + 17 + 4);
            Assert.Equal(0, bar.Value);
            Assert.DoesNotContain(events, e => e.NewValue > 3);
        }
    }

    [Fact]
    public void WindowScrollBarThumb_AfterWheelScrolling_DoesNotJump()
    {
        // The scroll bar of an AutoScroll panel: wheel, then press on the thumb and move a little.
        Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(300, 200), StartPosition = FormStartPosition.Manual };
        Panel panel = new() { Bounds = new Rectangle(0, 0, 300, 200), AutoScroll = true };
        panel.Controls.Add(new Panel { Bounds = new Rectangle(0, 0, 100, 2000) });
        form.Controls.Add(panel);
        using (form)
        {
            form.Show();
            DoEvents();
            HeadlessWindow window = WindowOf(form);
            int x = 300 - 8;

            // A first drag of the thumb down, released.
            window.MouseDown(x, 17 + 4);
            window.MouseMove(x, 17 + 4 + 60);
            window.MouseUp(x, 17 + 4 + 60);
            DoEvents();
            int afterDrag = -panel.AutoScrollPosition.Y;
            Assert.True(afterDrag > 500, $"dragged to {afterDrag}");

            // The wheel back to the top.
            for (int i = 0; i < 60 && panel.AutoScrollPosition.Y != 0; i++)
            {
                window.Wheel(150, 100, 120);
                DoEvents();
            }

            Assert.Equal(0, panel.AutoScrollPosition.Y);

            // The thumb is at the top again: a press on it and a move of 3 pixels scroll by about 3 track pixels.
            window.MouseDown(x, 17 + 4);
            window.MouseMove(x, 17 + 4 + 3);
            DoEvents();
            int moved = -panel.AutoScrollPosition.Y;
            window.MouseUp(x, 17 + 4 + 3);
            DoEvents();
            Assert.InRange(moved, 1, 80);
            Assert.InRange(-panel.AutoScrollPosition.Y, 1, 80);
        }
    }

    [Fact]
    public void Paint_LooksLikeWindows11_ThinUntilTheMouseIsOverTheBar()
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(220, 140), StartPosition = FormStartPosition.Manual, BackColor = Color.White };
        VScrollBar v = new() { Bounds = new Rectangle(10, 10, 17, 120), LargeChange = 40, Value = 0 };
        HScrollBar h = new() { Bounds = new Rectangle(40, 10, 170, 17), Maximum = 20, Value = 5 };
        HScrollBar disabled = new() { Bounds = new Rectangle(40, 40, 170, 17), Enabled = false };
        form.Controls.AddRange([v, h, disabled]);
        using (form)
        {
            form.Show();
            Bitmap surface = new(Snapshot(form, "ScrollBar_Paint"));
            int track = NTTheme.Get("ScrollBar.Fluent.TrackCollapsed").ToArgb();
            int thumb = NTTheme.Get("ScrollBar.Fluent.Thumb").ToArgb();
            int arrow = NTTheme.Get("ScrollBar.Fluent.Arrow").ToArgb();
            Rectangle thumbBounds = v.NTEngine.ThumbBounds;
            thumbBounds.Offset(v.Location);

            // Collapsed: no arrows, a 2 pixel line in the middle of the thumb rectangle, the track elsewhere.
            static int Count(Bitmap b, Rectangle r, int color) => Enumerable.Range(r.X, r.Width).Sum(x => Enumerable.Range(r.Y, r.Height).Count(y => b.GetPixel(x, y).ToArgb() == color));
            Assert.Equal(0, Count(surface, new Rectangle(10, 10, 17, 17), arrow));
            int thinRow = Count(surface, new Rectangle(10, thumbBounds.Y + thumbBounds.Height / 2, 17, 1), thumb);
            Assert.Equal(2, thinRow);
            Assert.Equal(track, surface.GetPixel(12, 80).ToArgb());

            // The disabled bar shows the track only.
            Assert.Equal(0, Count(surface, new Rectangle(40, 40, 170, 17), thumb));

            // The mouse over the bar: the arrows appear and the thumb is 6 pixels wide.
            WindowOf(form).MouseMove(18, 80);
            DoEvents();
            Bitmap hovered = new(Snapshot(form, "ScrollBar_Paint_Hover"));
            Assert.True(Count(hovered, new Rectangle(10, 10, 17, 17), arrow) > 4, "the up arrow is shown");
            Assert.Equal(6, Count(hovered, new Rectangle(10, thumbBounds.Y + thumbBounds.Height / 2, 17, 1), thumb));

            // Back to thin when the mouse leaves.
            WindowOf(form).MouseMove(150, 120);
            DoEvents();
            Assert.Equal(2, Count(new Bitmap(Snapshot(form, "ScrollBar_Paint_Left")), new Rectangle(10, thumbBounds.Y + thumbBounds.Height / 2, 17, 1), thumb));
        }
    }

    [Fact]
    public void Paint_ClassicTheme_LooksLikeWindows10()
    {
        Application.SetTheme("react-light");
        Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(220, 140), StartPosition = FormStartPosition.Manual, BackColor = Color.White };
        VScrollBar v = new() { Bounds = new Rectangle(10, 10, 17, 120), Value = 30 };
        form.Controls.Add(v);
        using (form)
        {
            form.Show();
            Bitmap surface = Snapshot(form, "ScrollBar_Paint_Classic");
            Assert.Equal(NTTheme.Get("ScrollBar.Track").ToArgb(), surface.GetPixel(18, 30).ToArgb());
            Rectangle thumb = new(11, 10 + 17 + (120 - 34 - 8) * 30 / 91, 15, 8);
            Assert.Equal(NTTheme.Get("ScrollBar.Thumb").ToArgb(), surface.GetPixel(18, thumb.Y + 3).ToArgb());
        }
    }

    /// <summary>
    ///  The square between a control's two scroll bars has the color of their tracks, so it does not stand out from
    ///  them: the Windows 11 themes have a track color of their own for the thin bars.
    /// </summary>
    [Theory]
    [InlineData("windows11-dark", "ScrollBar.Fluent.TrackCollapsed")]
    [InlineData("windows11-light", "ScrollBar.Fluent.TrackCollapsed")]
    [InlineData("react-light", "ScrollBar.Track")]
    public void Corner_BetweenTheBars_HasTheColorOfTheirTracks(string theme, string track)
    {
        Application.SetTheme(theme);
        ListBox list = new() { HorizontalScrollbar = true, HorizontalExtent = 500, ScrollAlwaysVisible = true, IntegralHeight = false };
        list.Items.AddRange([.. Enumerable.Range(0, 30).Select(i => $"Item {i}")]);
        TreeView tree = new();
        ListView view = new() { View = View.Details };
        view.Columns.Add("Name", 500);
        for (int i = 0; i < 30; i++)
        {
            tree.Nodes.Add($"Node {i} with a text that is much longer than the control is wide");
            view.Items.Add($"Item {i}");
        }

        Control[] controls =
        [
            new TextBox { Multiline = true, WordWrap = false, ScrollBars = ScrollBars.Both },
            new Panel { AutoScroll = true, AutoScrollMinSize = new Size(500, 500) },
            list,
            tree,
            view,
        ];
        using Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(controls.Length * 130, 120), StartPosition = FormStartPosition.Manual };
        for (int i = 0; i < controls.Length; i++)
        {
            controls[i].Bounds = new Rectangle(i * 130, 0, 120, 110);
            form.Controls.Add(controls[i]);
        }

        form.Show();
        DoEvents();
        Bitmap surface = Snapshot(form, "ScrollBar_Corner_" + theme);
        int expected = NTTheme.Get(track).ToArgb();
        Assert.All(controls, c => Assert.True(expected == surface.GetPixel(c.Right - 9, c.Bottom - 9).ToArgb(), $"{c.GetType().Name}: {surface.GetPixel(c.Right - 9, c.Bottom - 9)}"));
    }
}
