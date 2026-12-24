// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

public class ProgressBarTests : HeadlessTest
{
    private static Form CreateForm()
        => new()
        {
            FormBorderStyle = FormBorderStyle.None,
            ClientSize = new Size(260, 160),
            StartPosition = FormStartPosition.Manual,
            Location = new Point(100, 100),
        };

    private static void Wait(int milliseconds)
    {
        Thread.Sleep(milliseconds);
        DoEvents();
    }

    [Fact]
    public void Values_Increment_PerformStep()
    {
        using ProgressBar bar = new();
        Assert.Equal(new Size(100, 23), bar.Size);
        Assert.Equal((0, 100, 10, 0), (bar.Minimum, bar.Maximum, bar.Step, bar.Value));

        bar.PerformStep();
        Assert.Equal(10, bar.Value);
        bar.Increment(95);
        Assert.Equal(100, bar.Value);
        bar.Increment(-500);
        Assert.Equal(0, bar.Value);
        Assert.Throws<ArgumentOutOfRangeException>(() => bar.Value = 101);

        bar.Style = ProgressBarStyle.Marquee;
        Assert.Throws<InvalidOperationException>(() => bar.PerformStep());
        Assert.Throws<InvalidOperationException>(() => bar.Increment(1));
    }

    [Fact]
    public void Paints_TheFill_FromTheTheme()
    {
        using Form form = CreateForm();
        ProgressBar blocks = new() { Bounds = new Rectangle(10, 10, 200, 20), Value = 50 };
        ProgressBar continuous = new() { Bounds = new Rectangle(10, 40, 200, 20), Value = 25, Style = ProgressBarStyle.Continuous };
        ProgressBar rtl = new() { Bounds = new Rectangle(10, 70, 200, 20), Value = 25, RightToLeft = RightToLeft.Yes, RightToLeftLayout = true };
        ProgressBar full = new() { Bounds = new Rectangle(10, 100, 200, 20), Value = 100 };
        form.Controls.AddRange([blocks, continuous, rtl, full]);
        form.Show();
        Bitmap s = Snapshot(form, "ProgressBar_Light");

        int fill = NTTheme.Get("Progress.Fill").ToArgb();
        int track = NTTheme.Get("Progress.Track").ToArgb();
        int border = NTTheme.Get("Progress.Border").ToArgb();

        Assert.Equal(border, s.GetPixel(10, 20).ToArgb());
        Assert.Equal(fill, s.GetPixel(15, 20).ToArgb());
        Assert.Equal(fill, s.GetPixel(105, 20).ToArgb());
        Assert.Equal(track, s.GetPixel(115, 20).ToArgb());

        Assert.Equal(fill, s.GetPixel(55, 50).ToArgb());
        Assert.Equal(track, s.GetPixel(65, 50).ToArgb());

        // RightToLeftLayout fills from the right.
        Assert.Equal(track, s.GetPixel(15, 80).ToArgb());
        Assert.Equal(fill, s.GetPixel(205, 80).ToArgb());

        Assert.Equal(fill, s.GetPixel(208, 110).ToArgb());
    }

    [Fact]
    public void Marquee_Animates_AndStops()
    {
        using Form form = CreateForm();
        ProgressBar bar = new() { Bounds = new Rectangle(10, 10, 200, 20), Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 10 };
        form.Controls.Add(bar);
        form.Show();
        DoEvents();

        Assert.True(bar.NTMarqueeRunning);
        int first = bar.NTMarqueeOffset;
        Wait(60);
        int second = bar.NTMarqueeOffset;
        Assert.NotEqual(first, second);
        Bitmap s = Snapshot(form, "ProgressBar_Marquee");
        int fill = NTTheme.Get("Progress.Fill").ToArgb();
        int filled = 0;
        for (int x = 11; x < 209; x++)
        {
            if (s.GetPixel(x, 20).ToArgb() == fill)
            {
                filled++;
            }
        }

        Assert.InRange(filled, 1, 120);

        bar.MarqueeAnimationSpeed = 0;
        Assert.False(bar.NTMarqueeRunning);

        bar.MarqueeAnimationSpeed = 10;
        Assert.True(bar.NTMarqueeRunning);
        bar.Style = ProgressBarStyle.Blocks;
        DoEvents();
        Assert.False(bar.NTMarqueeRunning);
    }

    [Fact]
    public void DarkMode_UsesTheDarkTheme_AndTheApplicationColors()
    {
        Application.SetColorMode(SystemColorMode.Dark);
        try
        {
            using Form form = CreateForm();
            ProgressBar themed = new() { Bounds = new Rectangle(10, 10, 200, 20), Value = 50 };
            ProgressBar colored = new() { Bounds = new Rectangle(10, 40, 200, 20), Value = 50, ForeColor = Color.Orange, Style = ProgressBarStyle.Continuous };
            ProgressBar marquee = new() { Bounds = new Rectangle(10, 70, 200, 20), Style = ProgressBarStyle.Marquee };
            form.Controls.AddRange([themed, colored, marquee]);
            form.Show();
            Bitmap s = Snapshot(form, "ProgressBar_Dark");

            Assert.Equal(NTTheme.Get("Progress.Fill").ToArgb(), s.GetPixel(50, 20).ToArgb());
            Assert.Equal(NTTheme.Get("Progress.Track").ToArgb(), s.GetPixel(150, 20).ToArgb());
            Assert.Equal(Color.Orange.ToArgb(), s.GetPixel(50, 50).ToArgb());
        }
        finally
        {
            Application.SetColorMode(SystemColorMode.Classic);
        }
    }

    /// <summary>
    ///  In dark mode the bar has the BackColor of the application, whether it was set before (designer code) or after
    ///  the control was created (dotnet/winforms#11938).
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BackColor_InDarkMode_IsUsed(bool setAfterShown)
    {
        Application.SetColorMode(SystemColorMode.Dark);
        try
        {
            Assert.Equal(Color.Red.ToArgb(), Track(setAfterShown, Color.Red).ToArgb());
        }
        finally
        {
            Application.SetColorMode(SystemColorMode.Classic);
        }
    }

    [Fact]
    public void BackColor_InDarkMode_NotSet_LeavesTheThemeColor()
    {
        Application.SetColorMode(SystemColorMode.Dark);
        try
        {
            Assert.Equal(NTTheme.Get("Progress.Track").ToArgb(), Track(setAfterShown: false, Color.Empty).ToArgb());

            // Also in a status bar, whose own colors are dark too.
            using Form form = CreateForm();
            ToolStripProgressBar item = new() { AutoSize = false, Size = new Size(150, 16) };
            StatusStrip strip = new() { Items = { item } };
            form.Controls.Add(strip);
            form.Show();
            DoEvents();
            Rectangle bounds = item.ProgressBar.Bounds;
            Point middle = new(strip.Left + bounds.X + (bounds.Width / 2), strip.Top + bounds.Y + (bounds.Height / 2));
            Assert.Equal(NTTheme.Get("Progress.Track").ToArgb(), WindowOf(form).Surface!.GetPixel(middle.X, middle.Y).ToArgb());
        }
        finally
        {
            Application.SetColorMode(SystemColorMode.Classic);
        }
    }

    [Fact]
    public void BackColor_InLightMode_IsNotUsed()
        => Assert.Equal(Track(setAfterShown: false, Color.Empty).ToArgb(), Track(setAfterShown: false, Color.Red).ToArgb());

    private static Color Track(bool setAfterShown, Color backColor)
    {
        using ProgressBar bar = new() { Bounds = new Rectangle(10, 10, 200, 24) };
        if (!setAfterShown && !backColor.IsEmpty)
        {
            bar.BackColor = backColor;
        }

        using Form form = CreateForm();
        form.Controls.Add(bar);
        form.Show();
        DoEvents();
        if (setAfterShown)
        {
            bar.BackColor = backColor;
            DoEvents();
        }

        return WindowOf(form).Surface!.GetPixel(150, 22);
    }
}
