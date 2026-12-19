// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using NorthwindDashboard;
using NorthwindDashboard.Data;
using Xunit.Abstractions;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The pre-painted scroll margin (<see cref="NTScrollLayer"/>): the strips uncovered by a scroll are copied from a layer
///  painted at idle. The frames must be the same as a full repaint, whatever happens during the scroll.
/// </summary>
public class ScrollLayerTests : HeadlessTest, IDisposable
{
    private readonly ITestOutputHelper _output;
    private readonly NTScrollLayerMode _mode = NTScrollLayer.Mode;
    private readonly int _budget = NTScrollLayer.IdleBudgetMilliseconds;
    private readonly int _releaseDelay = NTScrollLayer.ReleaseDelay;

    public ScrollLayerTests(ITestOutputHelper output)
    {
        _output = output;
        NTScrollLayer.Release();
        NTScrollLayer.Mode = NTScrollLayerMode.Always;
        NTScrollLayer.IdleBudgetMilliseconds = 10_000;
        NTScrollLayer.ComposedCount = 0;
        NTScrollLayer.MissedCount = 0;
        NTScrollLayer.BandCount = 0;
    }

    void IDisposable.Dispose()
    {
        NTScrollLayer.Release();
        NTScrollLayer.Mode = _mode;
        NTScrollLayer.IdleBudgetMilliseconds = _budget;
        NTScrollLayer.ReleaseDelay = _releaseDelay;
        Dispose();
    }

    /// <summary>A panel that scrolls vertically only: the layer is the viewport plus one viewport above and below.</summary>
    private static (Form Form, Panel Panel, List<Control> Children) CreateVerticalScroller()
    {
        Form form = new()
        {
            StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(0, 0, 420, 360),
            FormBorderStyle = FormBorderStyle.None,
        };
        Panel panel = new()
        {
            AutoScroll = true,
            Bounds = new Rectangle(10, 10, 300, 240),
            BackColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
        };
        List<Control> children = [];
        for (int i = 0; i < 40; i++)
        {
            Control child = (i % 4) switch
            {
                0 => new Label { Text = $"Label {i} with some text", AutoSize = false, Bounds = new Rectangle(8 + (i % 3) * 7, 8 + i * 34, 200, 26), BackColor = Color.FromArgb(255, 230 - i * 3, 240, 255) },
                1 => new Button { Text = $"Button {i}", Bounds = new Rectangle(20, 8 + i * 34, 150, 28) },
                2 => new CheckBox { Text = $"Option {i}", Bounds = new Rectangle(30, 8 + i * 34, 180, 26), Checked = i % 3 == 0 },
                _ => new Panel { Bounds = new Rectangle(40 + i, 8 + i * 34, 200, 24), BackColor = Color.FromArgb(255, 60 + i * 4, 120, 200 - i * 3) },
            };
            children.Add(child);
            panel.Controls.Add(child);
        }

        form.Controls.Add(panel);
        form.Controls.Add(new Label { Text = "Outside", Bounds = new Rectangle(320, 10, 90, 30) });
        return (form, panel, children);
    }

    private static NTScrollLayer CompleteLayer(Control owner)
    {
        NTScrollLayer layer = NTScrollLayer.Current ?? throw new InvalidOperationException("No scroll layer.");
        Assert.Same(owner, layer.Owner);
        layer.PaintAll();
        Assert.True(layer.IsComplete);
        return layer;
    }

    /// <summary>
    ///  The share of pixels that differ by more than 48 from every repainted pixel of the same column within one row (the
    ///  tolerance of a fractional scale, see <see cref="ScrollPixelsTests.Scroll_AtAFractionalScale_StaysWithinAPixel"/>).
    /// </summary>
    private static double MismatchRatio(Bitmap scrolled, Bitmap repainted)
    {
        Assert.Equal(scrolled.Size, repainted.Size);
        int mismatches = 0;
        for (int y = 1; y < scrolled.Height - 1; y++)
        {
            for (int x = 0; x < scrolled.Width; x++)
            {
                Color p = scrolled.GetPixel(x, y);
                int best = int.MaxValue;
                for (int dy = -1; dy <= 1; dy++)
                {
                    Color q = repainted.GetPixel(x, y + dy);
                    best = Math.Min(best, Math.Max(Math.Abs(p.R - q.R), Math.Max(Math.Abs(p.G - q.G), Math.Abs(p.B - q.B))));
                }

                if (best > 48)
                {
                    mismatches++;
                }
            }
        }

        return mismatches / (double)(scrolled.Width * scrolled.Height);
    }

    private void AssertSameAsFullRepaint(Form form)
    {
        using Bitmap scrolled = ScrollPixelsTests.Frame(form);
        using Bitmap repainted = ScrollPixelsTests.FullRepaint(form);
        int difference = ScrollPixelsTests.MaxDifference(scrolled, repainted, out Point at);
        Assert.True(difference == 0, $"pixel {at} differs by {difference} from a full repaint (composed {NTScrollLayer.ComposedCount}, missed {NTScrollLayer.MissedCount})");
    }

    [Theory]
    [InlineData(1f, false, RightToLeft.No)]
    [InlineData(2f, false, RightToLeft.No)]
    [InlineData(1f, true, RightToLeft.No)]
    [InlineData(2f, true, RightToLeft.No)]
    [InlineData(1f, false, RightToLeft.Yes)]
    public void Layer_ScrollSteps_MatchAFullRepaint(float scale, bool overlay, RightToLeft rtl)
    {
        Platform.WindowScale = scale;
        Platform.PrefersOverlayScrollBars = overlay;
        (Form form, Panel panel, _) = CreateVerticalScroller();
        panel.RightToLeft = rtl;
        using (form)
        {
            form.Show();
            DoEvents();
            panel.AutoScrollPosition = new Point(0, 10);
            DoEvents();
            NTScrollLayer layer = CompleteLayer(panel);
            Assert.True(layer.Bounds.Height > 2 * layer.Bounds.Width, $"{layer.Bounds}");

            NTScrollLayer.ComposedCount = 0;
            foreach (int y in new[] { 30, 64, 100, 170, 120, 40, 0, 200, 260, 330, 300 })
            {
                panel.AutoScrollPosition = new Point(0, y);
                DoEvents();
            }

            Assert.Same(panel, NTScrollLayer.Current?.Owner);
            Assert.True(NTScrollLayer.ComposedCount > 0, "the uncovered strips were not copied from the layer");
            AssertSameAsFullRepaint(form);
        }
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(2f)]
    public void Layer_BothAxes_MatchesAFullRepaint(float scale)
    {
        Platform.WindowScale = scale;
        (Form form, Panel panel, _) = ScrollPixelsTests.CreateScroller();
        using (form)
        {
            form.Show();
            DoEvents();
            panel.AutoScrollPosition = new Point(5, 10);
            DoEvents();
            CompleteLayer(panel);
            NTScrollLayer.ComposedCount = 0;
            foreach (Point p in new Point[] { new(20, 10), new(40, 30), new(60, 64), new(30, 90), new(0, 120), new(70, 100), new(90, 140), new(10, 200) })
            {
                panel.AutoScrollPosition = p;
                DoEvents();
            }

            Assert.True(NTScrollLayer.ComposedCount > 0);
            AssertSameAsFullRepaint(form);
        }
    }

    [Fact]
    public void Layer_InvalidationsAndMovesInsideTheControl_UpdateTheLayer()
    {
        (Form form, Panel panel, List<Control> children) = CreateVerticalScroller();
        using (form)
        {
            form.Show();
            DoEvents();
            panel.AutoScrollPosition = new Point(0, 10);
            DoEvents();
            NTScrollLayer layer = CompleteLayer(panel);

            // Changes below the viewport, inside the pre-painted margin (the viewport is about 238 pixels high), and in
            // the viewport.
            children[8].BackColor = Color.Red;
            children[9].Text = "Changed while out of view";
            children[10].Location = new Point(children[10].Left + 30, children[10].Top + 5);
            children[11].Visible = false;
            children[3].BackColor = Color.Gold;
            panel.Controls.Add(new Label { Text = "Added", BackColor = Color.LightGreen, Bounds = new Rectangle(150, 330 - 10, 100, 20) });
            Assert.False(layer.IsComplete);

            // Scroll down step by step, the layer is painted again at idle between the steps.
            NTScrollLayer.ComposedCount = 0;
            for (int y = 20; y <= 300; y += 20)
            {
                panel.AutoScrollPosition = new Point(0, y);
                DoEvents();
            }

            Assert.True(NTScrollLayer.ComposedCount > 0);
            AssertSameAsFullRepaint(form);

            // A change during the scroll, then back up past it.
            children[6].Text = "Changed during the scroll";
            for (int y = 280; y >= 0; y -= 35)
            {
                panel.AutoScrollPosition = new Point(0, y);
                DoEvents();
            }

            AssertSameAsFullRepaint(form);
        }
    }

    [Fact]
    public void Layer_ChangesPendingAtTheScrollStep_AreCorrect()
    {
        (Form form, Panel panel, List<Control> children) = CreateVerticalScroller();
        using (form)
        {
            form.Show();
            DoEvents();
            panel.AutoScrollPosition = new Point(0, 10);
            DoEvents();
            CompleteLayer(panel);

            // Each step follows a change and an uncovered strip that are still waiting to be painted: the window paints
            // them before it moves the pixels, while the scroll position is already the new one.
            NTScrollLayer.ComposedCount = 0;
            for (int i = 0; i < 10; i++)
            {
                children[(i % 5) + 1].BackColor = Color.FromArgb(255, 25 * i, 255 - (20 * i), 90);
                panel.AutoScrollPosition = new Point(0, 20 + (i * 17));
                panel.AutoScrollPosition = new Point(0, 26 + (i * 17));
                DoEvents();
            }

            Assert.True(NTScrollLayer.ComposedCount > 0);
            AssertSameAsFullRepaint(form);
        }
    }

    [Fact]
    public void Layer_NestedScrollableControl_ScrollingItsOwnPixels_UpdatesTheLayer()
    {
        (Form form, Panel panel, _) = CreateVerticalScroller();
        using (form)
        {
            Panel nested = new() { AutoScroll = true, BackColor = Color.Beige, Bounds = new Rectangle(220, 60, 70, 300) };
            for (int i = 0; i < 12; i++)
            {
                nested.Controls.Add(new Label { Text = $"N{i}", AutoSize = false, BackColor = Color.FromArgb(255, 20 * i, 100, 160), Bounds = new Rectangle(4, 4 + (i * 40), 50, 30) });
            }

            panel.Controls.Add(nested);
            nested.BringToFront();
            form.Show();
            DoEvents();
            panel.AutoScrollPosition = new Point(0, 10);
            DoEvents();
            CompleteLayer(panel);

            // The nested panel scrolls (programmatically: the layer stays with the outer panel), then the outer one.
            foreach (int y in new[] { 30, 90, 150 })
            {
                nested.AutoScrollPosition = new Point(0, y);
                DoEvents();
            }

            Assert.Same(panel, NTScrollLayer.Current?.Owner);
            foreach (int y in new[] { 40, 90, 140, 60, 0 })
            {
                panel.AutoScrollPosition = new Point(0, y);
                DoEvents();
            }

            AssertSameAsFullRepaint(form);
        }
    }

    [Fact]
    public void Layer_InvalidatedWhileBeingPainted_IsCorrect()
    {
        (Form form, Panel panel, List<Control> children) = CreateVerticalScroller();
        using (form)
        {
            // A child that changes itself while it is painted (an animation): its invalidation is replayed after the band.
            int paints = 0;
            children[9].Paint += (s, e) =>
            {
                if (++paints < 4)
                {
                    children[9].BackColor = Color.FromArgb(255, 40 * paints, 200, 100);
                }
            };

            form.Show();
            DoEvents();
            panel.AutoScrollPosition = new Point(0, 10);
            DoEvents();
            NTScrollLayer.Current!.PaintAll();
            for (int y = 20; y <= 260; y += 30)
            {
                panel.AutoScrollPosition = new Point(0, y);
                DoEvents();
            }

            AssertSameAsFullRepaint(form);
        }
    }

    [Fact]
    public void Layer_ScrollingPastThePaintedArea_PaintsTheStrips()
    {
        (Form form, Panel panel, _) = CreateVerticalScroller();
        using (form)
        {
            form.Show();
            DoEvents();
            NTTopLevelWindow window = form.NTOwnWindow!;
            panel.AutoScrollPosition = new Point(0, 10);
            window.Paint();
            CompleteLayer(panel);

            // Steps faster than the idle painting: the strips beyond the layer are painted as before.
            NTScrollLayer.MissedCount = 0;
            NTScrollLayer.ComposedCount = 0;
            foreach (int y in new[] { 120, 230, 340, 450, 560, 670, 780, 890 })
            {
                panel.AutoScrollPosition = new Point(0, y);
                window.Paint();
            }

            Assert.True(NTScrollLayer.ComposedCount > 0, "the first steps were inside the layer");
            Assert.True(NTScrollLayer.MissedCount > 0, "the last steps were beyond the layer");
            AssertSameAsFullRepaint(form);

            // The layer followed the viewport; with idle time again, the steps are copied.
            DoEvents();
            NTScrollLayer.ComposedCount = 0;
            NTScrollLayer.MissedCount = 0;
            foreach (int y in new[] { 860, 830, 800, 950, 1000 })
            {
                panel.AutoScrollPosition = new Point(0, y);
                DoEvents();
            }

            Assert.True(NTScrollLayer.ComposedCount > 0);
            Assert.Equal(0, NTScrollLayer.MissedCount);
            AssertSameAsFullRepaint(form);
        }
    }

    [Theory]
    [InlineData(1.5f)]
    [InlineData(2.625f)]
    public void Layer_AtAFractionalScale_StaysWithinAPixel(float scale)
    {
        Platform.WindowScale = scale;
        Platform.PrefersOverlayScrollBars = true;
        (Form form, Panel panel, List<Control> children) = CreateVerticalScroller();
        using (form)
        {
            form.Show();
            DoEvents();
            panel.AutoScrollPosition = new Point(0, 1);
            DoEvents();
            CompleteLayer(panel);
            NTScrollLayer.ComposedCount = 0;
            for (int y = 4; y <= 400; y += 7)
            {
                panel.AutoScrollPosition = new Point(0, y);
                DoEvents();
                if (y == 200)
                {
                    children[15].Text = "Changed";
                }
            }

            Assert.True(NTScrollLayer.ComposedCount > 0);
            using Bitmap scrolled = ScrollPixelsTests.Frame(form);
            using Bitmap repainted = ScrollPixelsTests.FullRepaint(form);
            double ratio = MismatchRatio(scrolled, repainted);
            Assert.True(ratio < 0.005, $"{ratio:P2} of the pixels differ from a full repaint");
        }
    }

    [Fact]
    public void Layer_UnderAnOverlappingSibling_IsNotUsed()
    {
        (Form form, Panel panel, _) = CreateVerticalScroller();
        using (form)
        {
            Label cover = new() { Text = "Cover", Bounds = new Rectangle(100, 100, 120, 40), BackColor = Color.Orange };
            form.Controls.Add(cover);
            cover.BringToFront();
            form.Show();
            DoEvents();
            panel.AutoScrollPosition = new Point(0, 12);
            DoEvents();
            Assert.Null(NTScrollLayer.Current);
            AssertSameAsFullRepaint(form);

            // A sibling brought over the control while it has a layer: the pixels cannot move, the layer is released.
            cover.SendToBack();
            panel.AutoScrollPosition = new Point(0, 30);
            DoEvents();
            Assert.Same(panel, NTScrollLayer.Current?.Owner);
            cover.BringToFront();
            panel.AutoScrollPosition = new Point(0, 50);
            DoEvents();
            Assert.Null(NTScrollLayer.Current);
            AssertSameAsFullRepaint(form);
        }
    }

    [Fact]
    public void Layer_IsReleased_WhenTheControlIsResized()
    {
        (Form form, Panel panel, _) = CreateVerticalScroller();
        using (form)
        {
            form.Show();
            DoEvents();
            panel.AutoScrollPosition = new Point(0, 10);
            DoEvents();
            CompleteLayer(panel);
            panel.Height -= 37;
            DoEvents();
            panel.AutoScrollPosition = new Point(0, 60);
            DoEvents();
            NTScrollLayer? layer = NTScrollLayer.Current;
            Assert.True(layer is null || layer.Owner == panel);
            for (int y = 80; y < 300; y += 25)
            {
                panel.AutoScrollPosition = new Point(0, y);
                DoEvents();
            }

            AssertSameAsFullRepaint(form);
        }
    }

    [Fact]
    public void Layer_TouchMode_OnlyForTheDraggedControl_ReleasedWhenScrollingStops()
    {
        NTScrollLayer.Mode = NTScrollLayerMode.Touch;
        NTScrollLayer.ReleaseDelay = 50;
        (Form form, Panel panel, _) = CreateVerticalScroller();
        using (form)
        {
            form.Show();
            DoEvents();
            panel.AutoScrollPosition = new Point(0, 10);
            DoEvents();
            Assert.Null(NTScrollLayer.Current);

            NTTopLevelWindow window = form.NTOwnWindow!;
            Point inPanel = new(100, 100);
            Assert.Same(panel, window.GetTouchPanTarget(inPanel));
            window.TouchPan(panel, inPanel, 0, -20);
            DoEvents();
            Assert.Same(panel, NTScrollLayer.Current?.Owner);
            for (int i = 0; i < 8; i++)
            {
                window.TouchPan(panel, inPanel, 0, -15);
                DoEvents();
            }

            Assert.True(NTScrollLayer.ComposedCount > 0);
            AssertSameAsFullRepaint(form);

            Stopwatch watch = Stopwatch.StartNew();
            while (NTScrollLayer.Current is not null && watch.ElapsedMilliseconds < 2000)
            {
                Thread.Sleep(10);
                DoEvents();
            }

            Assert.Null(NTScrollLayer.Current);
        }
    }

    [Fact]
    public void Layer_Wheel_HasAQuarterViewportMargin_AFingerWidensIt()
    {
        NTScrollLayer.Mode = NTScrollLayerMode.Touch;
        (Form form, Panel panel, _) = CreateVerticalScroller();
        using (form)
        {
            form.Show();
            DoEvents();
            int viewport = panel.ClientSize.Height;
            panel.AutoScrollPosition = new Point(0, 380);
            DoEvents();
            Assert.Null(NTScrollLayer.Current);

            // The mouse wheel (the browser and remote backends): the viewport and a quarter of it above and below.
            using (NTScrollLayer.BeginWheel())
            {
                panel.AutoScrollPosition = new Point(0, 400);
            }

            DoEvents();
            NTScrollLayer layer = NTScrollLayer.Current ?? throw new InvalidOperationException("No scroll layer.");
            Assert.Same(panel, layer.Owner);
            Assert.InRange(layer.Bounds.Height, (int)(viewport * 1.5) - 4, (int)(viewport * 1.5) + 4);
            for (int y = 420; y < 520; y += 20)
            {
                using (NTScrollLayer.BeginWheel())
                {
                    panel.AutoScrollPosition = new Point(0, y);
                }

                DoEvents();
            }

            Assert.Same(layer, NTScrollLayer.Current);
            AssertSameAsFullRepaint(form);

            // A finger on it: the margin of a fling, a viewport above and below.
            NTTopLevelWindow window = form.NTOwnWindow!;
            window.TouchPan(panel, new Point(100, 100), 0, -20);
            DoEvents();
            Assert.Same(layer, NTScrollLayer.Current);
            Assert.InRange(layer.Bounds.Height, (viewport * 3) - 4, (viewport * 3) + 4);
            AssertSameAsFullRepaint(form);
        }
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Measurements
    // -----------------------------------------------------------------------------------------------------------------

    private static (double Average, double Median) Stats(List<double> values)
    {
        List<double> sorted = [.. values.Order()];
        return (values.Average(), sorted[sorted.Count / 2]);
    }

    /// <summary>
    ///  Timed scroll steps of <paramref name="view"/>: the scroll and the paint of the frame. With the layer, the layer is
    ///  completed between the steps (the idle time between frames), timed apart.
    /// </summary>
    private (List<double> Steps, double IdleTotal) MeasureSteps(Form form, ScrollableControl view, int stepSize, int steps, bool layer)
    {
        NTTopLevelWindow window = form.NTOwnWindow!;
        NTScrollLayer.Mode = layer ? NTScrollLayerMode.Always : NTScrollLayerMode.Off;
        NTScrollLayer.Release();
        view.AutoScrollPosition = new Point(0, 0);
        DoEvents();
        List<double> times = [];
        double idle = 0;
        int y = 0;
        for (int i = 0; i < steps; i++)
        {
            if (layer && NTScrollLayer.Current is { } current)
            {
                long idleStart = Stopwatch.GetTimestamp();
                current.PaintAll();
                idle += Stopwatch.GetElapsedTime(idleStart).TotalMilliseconds;
            }

            y += stepSize;
            long start = Stopwatch.GetTimestamp();
            view.AutoScrollPosition = new Point(0, y);
            window.Paint();
            times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }

        return (times, idle);
    }

    /// <summary>
    ///  A fling at 60 frames per second from rest (the velocity decays by 0.95 per frame, like the start of NTFling): each
    ///  frame is a timed scroll step, and with the layer the rest of the 16 ms frame goes to its idle painting.
    /// </summary>
    private static (List<double> Steps, int Composed, int Missed) Fling(Form form, ScrollableControl view, double velocity, bool layer)
    {
        NTTopLevelWindow window = form.NTOwnWindow!;
        NTScrollLayer.Mode = layer ? NTScrollLayerMode.Always : NTScrollLayerMode.Off;
        NTScrollLayer.Release();
        view.AutoScrollPosition = new Point(0, 0);
        DoEvents();
        NTScrollLayer.Release();
        NTScrollLayer.ComposedCount = 0;
        NTScrollLayer.MissedCount = 0;
        List<double> times = [];
        double position = 0;
        try
        {
            while (velocity >= 1)
            {
                position += velocity;
                velocity *= 0.95;
                long start = Stopwatch.GetTimestamp();
                view.AutoScrollPosition = new Point(0, (int)position);
                window.Paint();
                double step = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                times.Add(step);
                if (layer)
                {
                    NTScrollLayer.IdleBudgetMilliseconds = (int)Math.Max(0, 16 - step);
                    if (NTScrollLayer.IdleBudgetMilliseconds > 0)
                    {
                        NTScrollLayer.PaintIdle();
                    }
                }
            }
        }
        finally
        {
            NTScrollLayer.IdleBudgetMilliseconds = 10_000;
        }

        return (times, NTScrollLayer.ComposedCount, NTScrollLayer.MissedCount);
    }

    private void ReportFling(string name, Form form, ScrollableControl view, double velocity)
    {
        Fling(form, view, velocity, layer: false);
        (List<double> strip, _, _) = Fling(form, view, velocity, layer: false);
        (List<double> slack, int composed, int missed) = Fling(form, view, velocity, layer: true);
        string report = $"{name}, fling from {velocity} px per frame ({strip.Count} frames): "
            + $"strip painting {strip.Average():F2} ms per step (median {Stats(strip).Median:F2}, max {strip.Max():F2}); "
            + $"with the layer and the rest of each 16 ms frame for its idle painting {slack.Average():F2} ms per step "
            + $"(median {Stats(slack).Median:F2}, max {slack.Max():F2}); composed {composed}, missed {missed}";
        _output.WriteLine(report);
        Console.WriteLine(report);
    }

    private void Report(string name, Form form, ScrollableControl view, int stepSize, int steps)
    {
        // Warm up both paths (JIT, glyph caches).
        MeasureSteps(form, view, stepSize, 6, layer: false);
        MeasureSteps(form, view, stepSize, 6, layer: true);

        (List<double> strip, _) = MeasureSteps(form, view, stepSize, steps, layer: false);
        NTScrollLayer.ComposedCount = 0;
        NTScrollLayer.MissedCount = 0;
        NTScrollLayer.BandCount = 0;
        (List<double> slack, double idle) = MeasureSteps(form, view, stepSize, steps, layer: true);
        (double stripAverage, double stripMedian) = Stats(strip);
        (double slackAverage, double slackMedian) = Stats(slack);
        string report = $"{name}: {steps} steps of {stepSize} px at scale {Platform.WindowScale}: "
            + $"strip painting {stripAverage:F2} ms per step (median {stripMedian:F2}, max {strip.Max():F2}); "
            + $"with the layer {slackAverage:F2} ms per step (median {slackMedian:F2}, max {slack.Max():F2}), "
            + $"layer painting at idle {idle / steps:F2} ms per step ({NTScrollLayer.BandCount} bands); "
            + $"composed {NTScrollLayer.ComposedCount}, missed {NTScrollLayer.MissedCount}; "
            + $"layer {NTScrollLayer.Current?.Bounds.Size}";
        _output.WriteLine(report);
        Console.WriteLine(report);
        Assert.True(NTScrollLayer.ComposedCount > 0);
    }

    [Fact]
    public void Measure_ScrollStep_ChartsOnAPhone()
    {
        Platform.WindowScale = 2.625f;
        Platform.PrefersOverlayScrollBars = true;
        using Form form = new()
        {
            StartPosition = FormStartPosition.Manual,
            FormBorderStyle = FormBorderStyle.None,
            Bounds = new Rectangle(0, 0, 412, 915),
        };
        Panel panel = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.White };
        ChartType[] types = [ChartType.Line, ChartType.Column, ChartType.Area, ChartType.Pie, ChartType.Donut, ChartType.Bar];
        for (int i = 0; i < 14; i++)
        {
            ChartType type = types[i % types.Length];
            ChartView chart = new()
            {
                Title = $"{type} chart {i + 1}",
                Bounds = new Rectangle(12, 12 + i * 282, 388, 270),
                DataSource = Enumerable.Range(0, 12).Select(m => new { Month = $"M{m + 1}", Current = 40d + ((m * 37 + i * 11) % 60), Target = 50d + ((m * 23 + i * 7) % 45) }).ToArray(),
            };
            chart.Series.Add(new ChartSeries { Name = "Current", ChartType = type, ValueMember = "Current", CategoryMember = "Month" });
            if (type is not ChartType.Pie and not ChartType.Donut)
            {
                chart.Series.Add(new ChartSeries { Name = "Target", ChartType = type, ValueMember = "Target", CategoryMember = "Month", Tone = ChartTone.Success });
            }

            panel.Controls.Add(chart);
        }

        form.Controls.Add(panel);
        form.Show();
        DoEvents();
        Report("Charts", form, panel, stepSize: 24, steps: 80);
        Report("Charts", form, panel, stepSize: 64, steps: 45);
        ReportFling("Charts", form, panel, velocity: 80);

        // The frame after the scroll with the layer is the same as a full repaint (within the fractional-scale tolerance).
        using Bitmap scrolled = ScrollPixelsTests.Frame(form);
        using Bitmap repainted = ScrollPixelsTests.FullRepaint(form);
        double ratio = MismatchRatio(scrolled, repainted);
        Assert.True(ratio < 0.005, $"{ratio:P2} of the pixels differ from a full repaint");
    }

    [Fact]
    public void Measure_ScrollStep_NorthwindOverviewOnAPhone()
    {
        Platform.WindowScale = 2.625f;
        Platform.PrefersOverlayScrollBars = true;
        using MainPage page = new() { StartPosition = FormStartPosition.Manual, Location = new Point(0, 0) };
        page.ClientSize = new Size(412, 915);
        page.Show();
        DoEvents();
        try
        {
            page.ShowView(DashboardArea.Overview);
            DoEvents();
            ScrollableControl view = page.CurrentView;
            int steps = Math.Min(60, Math.Max(10, (view.DisplayRectangle.Height - view.ClientSize.Height) / 24 - 1));
            Report("Northwind overview", page, view, stepSize: 24, steps: steps);
            int range = view.DisplayRectangle.Height - view.ClientSize.Height;
            ReportFling("Northwind overview", page, view, velocity: Math.Min(80, Math.Floor(range * 0.05 * 0.9)));
        }
        finally
        {
            NTScrollLayer.Release();
            page.ClientSize = new Size(1600, 1000);
            DoEvents();
        }
    }

    /// <summary>
    ///  At a fractional scale the viewport covers one device pixel more or less depending on the scroll position (and the
    ///  margins, multiples of it, more): the layer must keep its size anyway. A layer whose wanted size followed the
    ///  viewport was reallocated and copied at almost every move (~20 ms a step on a phone, in landscape in particular).
    ///  Phone scales in portrait and landscape shapes, scrolled through the whole range by uneven steps.
    /// </summary>
    [Theory]
    [InlineData(1.5f, 300, 240)]
    [InlineData(1.75f, 300, 240)]
    [InlineData(2.625f, 300, 240)]
    [InlineData(2.625f, 400, 110)]
    [InlineData(2.75f, 400, 110)]
    [InlineData(3f, 300, 240)]
    [InlineData(3.5f, 400, 110)]
    public void Layer_ScrollingAtAFractionalScale_KeepsItsSize(float scale, int width, int height)
    {
        Platform.WindowScale = scale;
        (Form form, Panel panel, _) = CreateVerticalScroller();
        panel.Size = new Size(width, height);
        using (form)
        {
            form.Show();
            DoEvents();
            panel.AutoScrollPosition = new Point(0, 1);
            DoEvents();
            NTScrollLayer layer = CompleteLayer(panel);
            Size size = layer.Bounds.Size;
            int max = panel.DisplayRectangle.Height - panel.ClientSize.Height;
            int step = 0;
            for (int y = 1; y < max; y += 1 + (step++ % 7))
            {
                panel.AutoScrollPosition = new Point(0, y);
                DoEvents();
                Assert.Same(layer, NTScrollLayer.Current);
                Assert.True(layer.Bounds.Size == size, $"the layer went from {size} to {layer.Bounds.Size} at {y}");
            }
        }
    }

    /// <summary>
    ///  What is invalid in the scrolled area when it scrolls moves with the pixels (repainted where it lands, at idle)
    ///  instead of being painted before the move: the frame must be the same as a full repaint.
    /// </summary>
    [Theory]
    [InlineData(1f)]
    [InlineData(2f)]
    public void Scroll_WithPendingInvalidations_MatchesAFullRepaint(float scale)
    {
        Platform.WindowScale = scale;
        NTScrollLayer.Mode = NTScrollLayerMode.Off;
        (Form form, Panel panel, List<Control> children) = CreateVerticalScroller();
        using (form)
        {
            form.Show();
            DoEvents();
            for (int y = 7; y <= 210; y += 29)
            {
                // Changes inside and across the viewport, then several scrolls before the next paint.
                children[(y / 29) + 1].BackColor = Color.FromArgb(255, (y * 3) % 256, 90, 160);
                children[(y / 29) + 3].Text = $"Changed at {y}";
                panel.AutoScrollPosition = new Point(0, y);
                panel.AutoScrollPosition = new Point(0, y + 11);
                panel.AutoScrollPosition = new Point(0, y + 5);
                DoEvents();
                AssertSameAsFullRepaint(form);
            }
        }
    }

    /// <summary>
    ///  The back buffer after a full repaint. While the layer is composed, the presented surface is not updated under the
    ///  scrolled area (the layer shows it), so the reference is what the window paints, not what it presents.
    /// </summary>
    private static Bitmap BackBufferRepaint(Form form)
    {
        NTTopLevelWindow window = form.NTOwnWindow!;
        window.InvalidateAll();
        window.Paint();
        return (Bitmap)window.Surface!.Clone();
    }

    /// <summary>
    ///  The scroll layer composed by the platform (<see cref="IPlatformLayerComposition"/>, as the Android GPU path): what
    ///  the screen shows (the presented surface, the layer at its origin clipped to the scrolled area, the overlay
    ///  indicators over it) must be the same as a full repaint after every step, at integer and fractional scales, with
    ///  overlay indicators, and when the layer moves along with the viewport.
    /// </summary>
    [Theory]
    [InlineData(1f, false)]
    [InlineData(2f, false)]
    [InlineData(2f, true)]
    [InlineData(2.625f, true)]
    public void Composition_ScrollSteps_ShowWhatAFullRepaintShows(float scale, bool overlay)
    {
        Platform.WindowScale = scale;
        Platform.PrefersOverlayScrollBars = overlay;
        Platform.LayerComposition = true;
        try
        {
            (Form form, Panel panel, _) = CreateVerticalScroller();
            using (form)
            {
                form.Show();
                DoEvents();
                panel.AutoScrollPosition = new Point(0, 4);
                DoEvents();
                CompleteLayer(panel);
                Platform.Headless.HeadlessWindow window = (Platform.Headless.HeadlessWindow)form.NTTopLevel!.Window;
                int max = panel.DisplayRectangle.Height - panel.ClientSize.Height;
                int checks = 0;
                foreach (int y in new[] { 9, 30, 64, 100, 170, 120, 40, 0, 200, 260, 330, 300, max, max - 37, 150 })
                {
                    panel.AutoScrollPosition = new Point(0, Math.Min(y, max));
                    DoEvents();
                    NTScrollLayer.Current?.PaintAll();
                    DoEvents();
                    using Bitmap shown = window.ComposedFrame();
                    using Bitmap repainted = BackBufferRepaint(form);
                    if (scale == (int)scale)
                    {
                        int difference = ScrollPixelsTests.MaxDifference(shown, repainted, out Point at);
                        Assert.True(difference == 0, $"at {y}: pixel {at} differs by {difference} from a full repaint");
                    }
                    else
                    {
                        double ratio = MismatchRatio(shown, repainted);
                        Assert.True(ratio < 0.002, $"at {y}: {ratio:P2} of the pixels differ from a full repaint");
                    }

                    checks++;
                }

                Assert.True(window.ComposedFrames > 0, "the layer was never composed");
                _output.WriteLine($"{checks} steps, {window.ComposedFrames} composed presents");
            }
        }
        finally
        {
            Platform.LayerComposition = false;
        }
    }
}
