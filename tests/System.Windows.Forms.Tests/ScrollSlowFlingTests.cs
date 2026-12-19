// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Xunit.Abstractions;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The end of a fling on a phone: many scroll steps of one to three logical pixels, at integer and fractional device
///  scales, on a long form with a log box docked under the scrolled panel (the Device page of the Android gallery), with
///  overlay scroll indicators. Every frame must match a full repaint (text within the tolerance of a fractional scale):
///  no stale or repeated rows (the copy of the horizontal indicator moved up at every step left a band of repeated rows
///  above the log).
/// </summary>
public class ScrollSlowFlingTests : HeadlessTest, IDisposable
{
    private readonly ITestOutputHelper _output;
    private readonly NTScrollLayerMode _mode = NTScrollLayer.Mode;
    private readonly int _budget = NTScrollLayer.IdleBudgetMilliseconds;

    public ScrollSlowFlingTests(ITestOutputHelper output)
    {
        _output = output;
        NTScrollLayer.Release();
    }

    void IDisposable.Dispose()
    {
        NTScrollLayer.Release();
        NTScrollLayer.Mode = _mode;
        NTScrollLayer.IdleBudgetMilliseconds = _budget;
        Dispose();
    }

    /// <summary>A form like the Device page: a header, a FlowLayoutPanel that scrolls, a log docked at the bottom.</summary>
    private static (Form Form, FlowLayoutPanel Flow, TextBox Log) CreateDevicePage(bool logOverlaps)
    {
        Form form = new()
        {
            StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(0, 0, 385, 600),
            FormBorderStyle = FormBorderStyle.None,
        };
        Panel header = new() { Dock = DockStyle.Top, Height = 48, BackColor = Color.FromArgb(0, 99, 177) };
        header.Controls.Add(new Label { Text = "Device", Dock = DockStyle.Fill, ForeColor = Color.White });
        FlowLayoutPanel flow = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(6) };
        TextBox log = new()
        {
            Dock = logOverlaps ? DockStyle.None : DockStyle.Bottom,
            Height = 110,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Text = string.Join(Environment.NewLine, Enumerable.Range(1, 12).Select(i => $"Log line {i}: something happened")),
        };

        string[] sections = ["Sheets and pickers", "Permissions and location", "Notifications", "Storage", "Keyboards (tap a box)", "Contacts, biometrics, barcodes", "E-mail, SMS, phone, maps", "Status bar"];
        int n = 0;
        foreach (string section in sections)
        {
            Label label = new() { Text = section, AutoSize = true, Font = new Font(form.Font, FontStyle.Bold), Margin = new Padding(4, 10, 4, 2) };
            flow.Controls.Add(label);
            flow.SetFlowBreak(label, true);
            for (int i = 0; i < 4; i++)
            {
                flow.Controls.Add(new Button { Text = $"Action {++n}", Width = 185, Height = 34, Margin = new Padding(4) });
            }

            if (n == 4)
            {
                // The picture box of the page: wider than a narrow phone, so the panel also scrolls horizontally.
                Panel picture = new() { Size = new Size(380, 150), Margin = new Padding(4), BorderStyle = BorderStyle.FixedSingle, BackColor = Color.FromArgb(240, 240, 240) };
                flow.Controls.Add(picture);
                flow.SetFlowBreak(picture, true);
            }

            Label caption = new() { Text = $"Input {n}", Width = 150, Height = 28, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(4) };
            TextBox box = new() { Width = 200, Margin = new Padding(4), Text = $"Value {n}" };
            flow.Controls.Add(caption);
            flow.Controls.Add(box);
            flow.SetFlowBreak(box, true);
        }

        form.Controls.Add(flow);
        form.Controls.Add(log);
        form.Controls.Add(header);
        if (logOverlaps)
        {
            // Over the bottom of the scrolled panel (above it in the z-order).
            log.Bounds = new Rectangle(0, 600 - 110, 385, 110);
            log.BringToFront();
        }

        return (form, flow, log);
    }

    /// <summary>What a full repaint of the window draws now, painted into a bitmap of its own (the window is not touched).</summary>
    private static Bitmap Reference(Form form)
    {
        NTTopLevelWindow window = form.NTOwnWindow!;
        Bitmap surface = window.Surface!;
        float scale = window.DeviceScale;
        Bitmap bitmap = new(surface.Width, surface.Height);
        using (Graphics g = NTTopLevelWindow.CreateScaledGraphics(bitmap, scale, new Rectangle(Point.Empty, bitmap.Size)))
        {
            NTPainter.PaintTree(form, g, Point.Empty, new Rectangle(Point.Empty, form.Size), scale);
        }

        return bitmap;
    }

    private static int[] Pixels(Bitmap bitmap)
    {
        BitmapData data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int[] pixels = new int[bitmap.Width * bitmap.Height];
            for (int y = 0; y < bitmap.Height; y++)
            {
                Marshal.Copy(data.Scan0 + (y * data.Stride), pixels, y * bitmap.Width, bitmap.Width);
            }

            return pixels;
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    private static int Distance(int p, int q)
        => Math.Max(Math.Abs(((p >> 16) & 255) - ((q >> 16) & 255)), Math.Max(Math.Abs(((p >> 8) & 255) - ((q >> 8) & 255)), Math.Abs((p & 255) - (q & 255))));

    /// <summary>
    ///  For each row of <paramref name="frame"/>, the pixels that match no pixel of the same column of the reference within
    ///  one row (tolerance 48): content moved by a fraction of a device pixel is within a row of a repaint.
    /// </summary>
    private static int[] BadPixelsPerRow(Bitmap frame, Bitmap reference)
    {
        int width = frame.Width;
        int height = frame.Height;
        int[] a = Pixels(frame);
        int[] b = Pixels(reference);
        int[] rows = new int[height];
        for (int y = 1; y < height - 1; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int p = a[(y * width) + x];
                if (Distance(p, b[((y - 1) * width) + x]) > 48 && Distance(p, b[(y * width) + x]) > 48 && Distance(p, b[((y + 1) * width) + x]) > 48)
                {
                    rows[y]++;
                }
            }
        }

        return rows;
    }

    // A frame may differ from a repaint by text glyphs drawn from another eighth-of-a-pixel mask (at 2.625 = 21/8 the
    // glyph origins fall on the boundaries of the masks, where the float rounding of moved and repainted positions
    // differs): a part of the pixels of a line of text. A copy of a scroll indicator moved with the content covered most
    // of a row, in a band of rows.
    private const double MaxBadShareOfARow = 1 / 3.0;

    private const double MaxBadShareOfAFrame = 0.005;

    public static TheoryData<float, bool, bool, bool> Cases()
    {
        TheoryData<float, bool, bool, bool> data = [];
        foreach (float scale in new[] { 2.625f, 2.75f, 3f, 1.5f, 1f })
        {
            foreach (bool mode in new[] { false, true })
            {
                data.Add(scale, mode, false, true);
                data.Add(scale, mode, false, false);
            }
        }

        data.Add(2.625f, false, true, true);
        data.Add(2.625f, true, true, true);
        data.Add(3f, true, true, true);
        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void SlowFling_EveryFrame_MatchesAFullRepaint(float scale, bool layer, bool logOverlaps, bool overlay)
    {
        Platform.WindowScale = scale;
        Platform.PrefersOverlayScrollBars = overlay;

        // The layer as on a phone: for the control dragged or flung with a finger.
        NTScrollLayer.Mode = layer ? NTScrollLayerMode.Touch : NTScrollLayerMode.Off;
        NTScrollLayer.ComposedCount = 0;
        (Form form, FlowLayoutPanel flow, _) = CreateDevicePage(logOverlaps);
        using (form)
        {
            form.Show();
            DoEvents();
            NTTopLevelWindow window = form.NTOwnWindow!;
            Point inFlow = new(200, 200);
            Assert.Same(flow, window.GetTouchPanTarget(inFlow));
            Assert.True(flow.HorizontalScroll.Visible && flow.VerticalScroll.Visible);

            // The end of a fling: steps of 12 logical pixels down to 1 (and 0), down then up; some arrive before the
            // window painted, some before the layer had idle time.
            int[] steps = [12, 9, 7, 5, 4, 3, 3, 2, 2, 2, 1, 2, 1, 1, 1, 1, 0, 1, 1, 0, 1, 1, 1, 0, 0, 1, 1, 2, 1, 3, 1, 1, 2, 1, 1];
            Random random = new(42);
            int frame = 0;
            for (int pass = 0; pass < 4; pass++)
            {
                foreach (int step in steps)
                {
                    int delta = pass % 2 == 0 ? -step : step;

                    // A diagonal drag: now and then a horizontal pixel too, so that the horizontal indicator shows along
                    // the bottom edge, just above the log.
                    window.TouchPan(flow, inFlow, frame % 7 == 0 ? (pass % 2 == 0 ? 1 : -1) : 0, delta);
                    frame++;
                    switch (random.Next(4))
                    {
                        case 0:
                            continue;
                        case 1:
                            window.Paint();
                            break;
                        default:
                            DoEvents();
                            break;
                    }

                    using Bitmap presented = (Bitmap)WindowOf(form).Surface!.Clone();
                    using Bitmap reference = Reference(form);
                    int[] rows = BadPixelsPerRow(presented, reference);
                    int worstRow = Array.IndexOf(rows, rows.Max());
                    bool bad = rows[worstRow] > presented.Width * MaxBadShareOfARow || rows.Sum() > presented.Width * presented.Height * MaxBadShareOfAFrame;
                    if (bad)
                    {
                        string directory = Path.Combine(AppContext.BaseDirectory, "screenshots");
                        Directory.CreateDirectory(directory);
                        presented.Save(Path.Combine(directory, $"SlowFling-{scale}-{layer}-{logOverlaps}-{overlay}.png"));
                        reference.Save(Path.Combine(directory, $"SlowFling-{scale}-{layer}-{logOverlaps}-{overlay}-repaint.png"));
                    }

                    Assert.False(bad, $"frame {frame} (step {delta}, scroll {flow.AutoScrollPosition}): {rows.Sum()} pixels differ from a repaint, {rows[worstRow]} in row {worstRow}");
                }
            }

            if (layer && !logOverlaps)
            {
                Assert.True(NTScrollLayer.ComposedCount > 0, "the layer was not used");
            }
        }
    }

    /// <summary>
    ///  Shapes (no text) scrolled by one to three logical pixels at a time at a fractional scale are exactly where a
    ///  repaint draws them: the content of a scrolled control is painted at whole device pixels (NTPainter.ScrollSnap), the
    ///  rule by which its pixels are moved, so the strips uncovered one by one and the pixels moved next to them agree.
    /// </summary>
    [Theory]
    [InlineData(2.625f, false)]
    [InlineData(2.625f, true)]
    [InlineData(2.75f, false)]
    [InlineData(2.75f, true)]
    [InlineData(1.5f, false)]
    [InlineData(1.75f, true)]
    public void SlowScroll_Shapes_AreExactlyWhereARepaintDrawsThem(float scale, bool layer)
    {
        Platform.WindowScale = scale;
        Platform.PrefersOverlayScrollBars = true;
        NTScrollLayer.Mode = layer ? NTScrollLayerMode.Touch : NTScrollLayerMode.Off;
        NTScrollLayer.ComposedCount = 0;
        Form form = new()
        {
            StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(0, 0, 300, 400),
            FormBorderStyle = FormBorderStyle.None,
        };
        Panel panel = new() { Bounds = new Rectangle(7, 11, 270, 290), AutoScroll = true, BackColor = Color.White };
        for (int i = 0; i < 40; i++)
        {
            // Odd sizes and positions: the edges land on every sub-pixel phase.
            panel.Controls.Add(new Panel
            {
                Bounds = new Rectangle(5 + (i % 5) * 3, 3 + i * 23, 120 + i * 3, 13 + i % 4),
                BackColor = Color.FromArgb(255, (i * 53) % 256, (i * 97) % 256, (i * 31) % 256),
                BorderStyle = i % 2 == 0 ? BorderStyle.FixedSingle : BorderStyle.None,
            });
        }

        form.Controls.Add(panel);
        using (form)
        {
            form.Show();
            DoEvents();
            NTTopLevelWindow window = form.NTOwnWindow!;
            Point inPanel = new(100, 100);
            int frame = 0;
            foreach (int step in new[] { -5, -3, -2, -1, -1, -2, -1, -3, -1, -1, -1, -2, -1, -1, 2, 1, 1, 3, 1, 1, 2, 1, -1, -1, -1, -2, -1, -3, -1, -1 })
            {
                window.TouchPan(panel, inPanel, 0, step);
                frame++;
                if (frame % 3 == 0)
                {
                    continue;
                }

                DoEvents();
                using Bitmap presented = (Bitmap)WindowOf(form).Surface!.Clone();
                using Bitmap reference = Reference(form);
                if (layer)
                {
                    // The rows on the edges of the scrolled area are copied from the layer, where they were painted inside
                    // its band, not on the edge of a clip: SDM ends a line (the border of a child) clipped there one row
                    // short, so a repaint misses the pixel of the border that the copy has.
                    Rectangle viewport = NTScrollLayer.CenterRect(panel.NTVisibleClientOnSurface, scale);
                    foreach (int row in new[] { viewport.Top, viewport.Bottom - 1 })
                    {
                        using Graphics g = Graphics.FromImage(presented);
                        g.DrawImage(reference, new Rectangle(0, row, reference.Width, 1), new Rectangle(0, row, reference.Width, 1), GraphicsUnit.Pixel);
                    }
                }

                int difference = ScrollPixelsTests.MaxDifference(presented, reference, out Point at);
                if (difference != 0)
                {
                    string directory = Path.Combine(AppContext.BaseDirectory, "screenshots");
                    Directory.CreateDirectory(directory);
                    presented.Save(Path.Combine(directory, $"SlowScroll-{scale}-{layer}.png"));
                    reference.Save(Path.Combine(directory, $"SlowScroll-{scale}-{layer}-repaint.png"));
                }

                Assert.True(difference == 0, $"frame {frame} (scroll {panel.AutoScrollPosition}): pixel {at} differs by {difference} from a repaint");
            }

            if (layer)
            {
                Assert.True(NTScrollLayer.ComposedCount > 0, "the layer was not used");
            }
        }
    }
}
