// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

public class TrackBarTests : HeadlessTest
{
    private static Form CreateForm()
        => new()
        {
            FormBorderStyle = FormBorderStyle.None,
            ClientSize = new Size(360, 200),
            StartPosition = FormStartPosition.Manual,
            Location = new Point(100, 100),
        };

    private sealed class Events
    {
        public int Scroll;
        public int ValueChanged;

        public Events(TrackBar bar)
        {
            bar.Scroll += (s, e) => Scroll++;
            bar.ValueChanged += (s, e) => ValueChanged++;
        }
    }

    [Fact]
    public void Defaults_AndAutoSize()
    {
        using TrackBar bar = new();
        Assert.Equal(new Size(104, 45), bar.Size);
        Assert.Equal((0, 10, 0, 1, 5, 1), (bar.Minimum, bar.Maximum, bar.Value, bar.SmallChange, bar.LargeChange, bar.TickFrequency));
        Assert.Equal(TickStyle.BottomRight, bar.TickStyle);

        bar.Height = 100;
        Assert.Equal(45, bar.Height);
        bar.AutoSize = false;
        bar.Height = 80;
        Assert.Equal(80, bar.Height);

        using Form form = CreateForm();
        TrackBar vertical = new() { Location = new Point(10, 10) };
        form.Controls.Add(vertical);
        form.Show();
        vertical.Orientation = Orientation.Vertical;
        Assert.Equal(new Size(45, 104), vertical.Size);
    }

    [Fact]
    public void Keyboard_MovesTheThumb_AndRaisesScroll()
    {
        using Form form = CreateForm();
        TrackBar bar = new() { Location = new Point(10, 10), Width = 200 };
        form.Controls.Add(bar);
        form.Show();
        bar.Focus();
        DoEvents();
        Events events = new(bar);
        HeadlessWindow window = WindowOf(form);

        window.KeyPress(Keys.Right);
        Assert.Equal(1, bar.Value);
        Assert.Equal((1, 1), (events.Scroll, events.ValueChanged));

        window.KeyPress(Keys.PageDown);
        Assert.Equal(6, bar.Value);
        window.KeyPress(Keys.End);
        Assert.Equal(10, bar.Value);
        window.KeyPress(Keys.Right);
        Assert.Equal(10, bar.Value);
        Assert.Equal(3, events.Scroll);
        window.KeyPress(Keys.Up);
        Assert.Equal(9, bar.Value);
        window.KeyPress(Keys.PageUp);
        Assert.Equal(4, bar.Value);
        window.KeyPress(Keys.Home);
        Assert.Equal(0, bar.Value);
        Assert.True(bar.Focused);

        // Setting Value raises ValueChanged but not Scroll.
        int scroll = events.Scroll;
        bar.Value = 7;
        Assert.Equal(scroll, events.Scroll);
        Assert.Equal(7, bar.NTPosition);
    }

    [Fact]
    public void Vertical_IsReflected_UpIncreasesTheValue()
    {
        using Form form = CreateForm();
        TrackBar bar = new() { Location = new Point(10, 10), Orientation = Orientation.Vertical, Height = 150 };
        form.Controls.Add(bar);
        form.Show();
        bar.Focus();
        DoEvents();

        Assert.Equal(10, bar.NTPosition);
        WindowOf(form).KeyPress(Keys.Up);
        Assert.Equal(1, bar.Value);
        Assert.Equal(9, bar.NTPosition);

        // The thumb of the maximum is at the top.
        bar.Value = bar.Maximum;
        Assert.True(bar.NTThumbRectangle.Top < 20, bar.NTThumbRectangle.ToString());
    }

    [Fact]
    public void Mouse_DragsTheThumb_AndPagesOnTheChannel()
    {
        using Form form = CreateForm();
        TrackBar bar = new() { Location = new Point(10, 10), Width = 220 };
        form.Controls.Add(bar);
        form.Show();
        DoEvents();
        Events events = new(bar);
        HeadlessWindow window = WindowOf(form);

        // A click right of the thumb: one page.
        Rectangle thumb = bar.NTThumbRectangle;
        window.MouseDown(10 + 150, 10 + thumb.Top + 5);
        window.MouseUp(10 + 150, 10 + thumb.Top + 5);
        DoEvents();
        Assert.Equal(5, bar.Value);
        Assert.True(bar.Focused);
        Assert.Equal(1, events.Scroll);

        // Drag the thumb to the end.
        thumb = bar.NTThumbRectangle;
        Point grab = new(10 + thumb.X + thumb.Width / 2, 10 + thumb.Y + thumb.Height / 2);
        window.MouseDown(grab.X, grab.Y);
        Snapshot(form, "TrackBar_Pressed");
        window.MouseMove(grab.X + 30, grab.Y);
        Assert.InRange(bar.Value, 6, 8);
        window.MouseMove(grab.X + 300, grab.Y + 40);
        Assert.Equal(10, bar.Value);
        window.MouseUp(grab.X + 300, grab.Y + 40);
        Assert.True(events.Scroll >= 3);
        Assert.Equal(10, bar.Value);

        // Back to the start.
        thumb = bar.NTThumbRectangle;
        grab = new(10 + thumb.X + thumb.Width / 2, 10 + thumb.Y + thumb.Height / 2);
        window.MouseDown(grab.X, grab.Y);
        window.MouseMove(0, grab.Y);
        window.MouseUp(0, grab.Y);
        Assert.Equal(0, bar.Value);
    }

    private static void Pump(int milliseconds)
    {
        long end = Environment.TickCount64 + milliseconds;
        while (Environment.TickCount64 < end)
        {
            Thread.Sleep(20);
            DoEvents();
        }
    }

    [Fact]
    public void PageClick_RepeatsWhileThePointerIsDown()
    {
        using Form form = CreateForm();
        TrackBar bar = new() { Location = new Point(10, 10), Width = 300, Maximum = 100, LargeChange = 10 };
        form.Controls.Add(bar);
        form.Show();
        DoEvents();
        HeadlessWindow window = WindowOf(form);

        Rectangle thumb = bar.NTThumbRectangle;
        window.MouseDown(10 + 250, 10 + thumb.Top + 5);
        Assert.Equal(10, bar.Value);
        Pump(700);
        Assert.True(bar.Value > 10, bar.Value.ToString());

        // It stops when the thumb reaches the pointer.
        Pump(1500);
        window.MouseUp(10 + 250, 10 + thumb.Top + 5);
        Rectangle final = bar.NTThumbRectangle;
        Assert.True(250 >= final.Left - 30 && 250 <= final.Right + 30, $"{bar.Value} {final}");
        Assert.True(bar.Value < 100);
    }

    private static void SetModernRendering(bool? value)
    {
        Reflection.FieldInfo cache = typeof(Primitives.LocalAppContextSwitches).GetField("s_trackBarModernRendering", Reflection.BindingFlags.Static | Reflection.BindingFlags.NonPublic)!;
        cache.SetValue(null, value is null ? 0 : value.Value ? 1 : -1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Ticks_FollowTickStyle_AndFrequency(bool modernRendering)
    {
        SetModernRendering(modernRendering);
        try
        {
            using Form form = CreateForm();
            TrackBar bar = new() { Width = 200 };
            form.Controls.Add(bar);
            form.Show();
            Assert.True(bar.NTAutoTicks);

            // TrackBarModernRendering: with a range larger than half the size, the ticks are computed by the control
            // (TBM_SETTIC) instead of TBS_AUTOTICKS so that they do not merge into a line.
            bar.Maximum = 1000;
            Assert.Equal(!modernRendering, bar.NTAutoTicks);
            if (modernRendering)
            {
                Assert.NotEmpty(bar.NTTics);
                Assert.True(bar.NTTics.Count <= 100);

                bar.TickFrequency = 250;
                Assert.Equal([250, 500], bar.NTTics);
            }

            bar.Maximum = 10;
            Assert.True(bar.NTAutoTicks);
        }
        finally
        {
            SetModernRendering(null);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Paints_Orientations_And_TickStyles(bool dark)
    {
        Application.SetColorMode(dark ? SystemColorMode.Dark : SystemColorMode.Classic);
        try
        {
            using Form form = CreateForm();
            TrackBar bottom = new() { Location = new Point(10, 10), Width = 150, Value = 3 };
            TrackBar top = new() { Location = new Point(10, 60), Width = 150, Value = 5, TickStyle = TickStyle.TopLeft };
            TrackBar both = new() { Location = new Point(10, 110), Width = 150, Value = 8, TickStyle = TickStyle.Both, Enabled = false };
            TrackBar none = new() { Location = new Point(10, 160), Width = 150, Value = 10, TickStyle = TickStyle.None, AutoSize = false, Height = 30 };
            TrackBar vertical = new() { Location = new Point(200, 10), Orientation = Orientation.Vertical, Height = 180, Value = 7 };
            TrackBar verticalLeft = new() { Location = new Point(260, 10), Orientation = Orientation.Vertical, Height = 180, Value = 2, TickStyle = TickStyle.Both };
            form.Controls.AddRange([bottom, top, both, none, vertical, verticalLeft]);
            form.Show();
            bottom.Focus();
            Bitmap s = Snapshot(form, dark ? "TrackBar_Dark" : "TrackBar_Light");

            int thumbColor = NTTheme.Get("TrackBar.Thumb").ToArgb();
            int tick = NTTheme.Get("TrackBar.Tick").ToArgb();
            int track = NTTheme.Get("TrackBar.Track").ToArgb();

            Rectangle t = bottom.NTThumbRectangle;
            Assert.Equal(thumbColor, s.GetPixel(10 + t.X + t.Width / 2, 10 + t.Y + 6).ToArgb());

            Rectangle channel = bottom.NTChannelRectangle;
            Assert.Equal(track, s.GetPixel(10 + channel.X + 3 * channel.Width / 4, 10 + channel.Y + 2).ToArgb());

            // The first tick (at the minimum) under the thumb, below the channel.
            int ticks = 0;
            for (int y = 10 + t.Bottom; y < 10 + t.Bottom + 8; y++)
            {
                for (int x = 10 + channel.X; x < 10 + channel.X + 8; x++)
                {
                    if (s.GetPixel(x, y).ToArgb() == tick)
                    {
                        ticks++;
                    }
                }
            }

            Assert.True(ticks >= 3, ticks.ToString());

            // A disabled trackbar uses the disabled thumb.
            Rectangle bt = both.NTThumbRectangle;
            Assert.Equal(NTTheme.Get("TrackBar.ThumbDisabled").ToArgb(), s.GetPixel(10 + bt.X + bt.Width / 2, 110 + bt.Y + bt.Height / 2).ToArgb());
        }
        finally
        {
            Application.SetColorMode(SystemColorMode.Classic);
        }
    }

    [Fact]
    public void MouseWheel_ChangesTheValue()
    {
        using Form form = CreateForm();
        TrackBar bar = new() { Location = new Point(10, 10), Width = 200 };
        form.Controls.Add(bar);
        form.Show();
        DoEvents();

        WindowOf(form).Wheel(50, 20, 120);
        Assert.Equal(SystemInformation.MouseWheelScrollLines, bar.Value);
    }
}
