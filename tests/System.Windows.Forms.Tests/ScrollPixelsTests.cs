// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;

namespace System.Windows.Forms.Tests;

/// <summary>
///  Scrolling a ScrollableControl moves the pixels already drawn and repaints only the uncovered strip
///  (ScrollWindowEx): the result must be the same as a full repaint, and children that stay visible are not repainted.
/// </summary>
public class ScrollPixelsTests : HeadlessTest
{
    internal static (Form Form, Panel Panel, List<Control> Children) CreateScroller(RightToLeft rtl = RightToLeft.No)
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
            RightToLeft = rtl,
        };
        List<Control> children = [];
        for (int i = 0; i < 30; i++)
        {
            Control child = (i % 3) switch
            {
                0 => new Label { Text = $"Label {i} with some text", AutoSize = false, Bounds = new Rectangle(8 + (i % 4) * 9, 8 + i * 36, 220, 28), BackColor = Color.FromArgb(255, 230 - i * 4, 240, 255) },
                1 => new Button { Text = $"Button {i}", Bounds = new Rectangle(20, 8 + i * 36, 160, 30) },
                _ => new Panel { Bounds = new Rectangle(40 + i, 8 + i * 36, 380, 24), BackColor = Color.FromArgb(255, 60 + i * 5, 120, 200 - i * 4) },
            };
            children.Add(child);
            panel.Controls.Add(child);
        }

        form.Controls.Add(panel);
        form.Controls.Add(new Label { Text = "Outside", Bounds = new Rectangle(320, 10, 90, 30) });
        return (form, panel, children);
    }

    internal static Bitmap Frame(Form form)
    {
        DoEvents();
        return (Bitmap)WindowOf(form).Surface!.Clone();
    }

    internal static Bitmap FullRepaint(Form form)
    {
        NTTopLevelWindow window = form.NTOwnWindow!;
        window.InvalidateAll();
        window.Paint();
        return Frame(form);
    }

    internal static int MaxDifference(Bitmap a, Bitmap b, out Point at)
    {
        Assert.Equal(a.Size, b.Size);
        int max = 0;
        at = Point.Empty;
        for (int y = 0; y < a.Height; y++)
        {
            for (int x = 0; x < a.Width; x++)
            {
                Color p = a.GetPixel(x, y);
                Color q = b.GetPixel(x, y);
                int d = Math.Max(Math.Abs(p.R - q.R), Math.Max(Math.Abs(p.G - q.G), Math.Abs(p.B - q.B)));
                if (d > max)
                {
                    max = d;
                    at = new Point(x, y);
                }
            }
        }

        return max;
    }

    [Theory]
    [InlineData(10, -30)]
    [InlineData(10, 200)]
    [InlineData(-100, 10)]
    [InlineData(300, 10)]
    public void Invalidate_ControlThatOnlyTouchesTheEdge_PaintsNothing(int x, int y)
    {
        // A control scrolled out of the window by exactly its size: the window has none of its pixels.
        using Form form = new() { FormBorderStyle = FormBorderStyle.None, Size = new Size(300, 200) };
        Panel panel = new() { Bounds = new Rectangle(x, y, 100, 30) };
        form.Controls.Add(panel);
        form.Show();
        DoEvents();
        int presents = WindowOf(form).PresentCount;

        panel.Invalidate();
        Assert.False(form.NTOwnWindow!.HasPendingPaint);
        DoEvents();
        Assert.Equal(presents, WindowOf(form).PresentCount);
    }

    [Theory]
    [InlineData(1f, RightToLeft.No)]
    [InlineData(2f, RightToLeft.No)]
    [InlineData(1f, RightToLeft.Yes)]
    public void Scroll_MovedPixels_MatchAFullRepaint(float scale, RightToLeft rtl)
    {
        Platform.WindowScale = scale;
        (Form form, Panel panel, _) = CreateScroller(rtl);
        using (form)
        {
            form.Show();
            DoEvents();

            foreach (int y in new[] { 13, 40, 41, 120, 95, 300, 7, 0 })
            {
                panel.AutoScrollPosition = new Point(17, y);
                DoEvents();
            }

            panel.AutoScrollPosition = new Point(0, 64);
            using Bitmap scrolled = Frame(form);
            using Bitmap repainted = FullRepaint(form);
            Assert.True(MaxDifference(scrolled, repainted, out Point at) == 0, $"pixel {at} differs from a full repaint");
        }
    }

    [Fact]
    public void Scroll_AtAFractionalScale_StaysWithinAPixel()
    {
        Platform.WindowScale = 1.5f;
        (Form form, Panel panel, _) = CreateScroller();
        using (form)
        {
            form.Show();
            DoEvents();
            for (int y = 1; y <= 60; y += 3)
            {
                panel.AutoScrollPosition = new Point(0, y);
                DoEvents();
            }

            using Bitmap scrolled = Frame(form);
            using Bitmap repainted = FullRepaint(form);

            // The content drawn earlier stays within a device pixel of where a repaint draws it: no drift, no garbage.
            // Text moved by a fraction of a pixel is rasterized slightly differently from a fresh repaint (its glyphs
            // land on other device rows), so a few pixels differ; nearly all must match a repainted pixel of the same
            // column within one row.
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

            double ratio = mismatches / (double)(scrolled.Width * scrolled.Height);
            Assert.True(ratio < 0.005, $"{mismatches} pixels ({ratio:P2}) differ from a full repaint");
        }
    }

    [Fact]
    public void Scroll_DoesNotRepaintChildrenThatStayVisible()
    {
        (Form form, Panel panel, List<Control> children) = CreateScroller();
        using (form)
        {
            form.Show();
            DoEvents();
            Dictionary<Control, int> paints = [];
            foreach (Control child in children)
            {
                paints[child] = 0;
                child.Paint += (s, e) => paints[child]++;
            }

            // Child 2 (y 80..104) stays inside the 238-pixel viewport after a 12-pixel scroll; the viewport's last rows
            // are repainted.
            panel.AutoScrollPosition = new Point(0, 12);
            DoEvents();
            Assert.True(paints[children[2]] == 0, string.Join(", ", children.Select((c, i) => $"{i}:{paints[c]}")));
            Assert.Equal(0, paints[children[1]]);
            Assert.True(children.Sum(c => paints[c]) <= 2, $"{children.Sum(c => paints[c])} children repainted");
        }
    }

    [Fact]
    public void Scroll_UnderAnOverlappingSibling_RepaintsEverything()
    {
        (Form form, Panel panel, List<Control> children) = CreateScroller();
        using (form)
        {
            // A label above the panel: moving the panel's pixels would move the label's too.
            Label cover = new() { Text = "Cover", Bounds = new Rectangle(100, 100, 120, 40), BackColor = Color.Orange };
            form.Controls.Add(cover);
            cover.BringToFront();
            form.Show();
            DoEvents();
            int paints = 0;
            children[2].Paint += (s, e) => paints++;
            panel.AutoScrollPosition = new Point(0, 12);
            using Bitmap scrolled = Frame(form);
            Assert.True(paints > 0);
            using Bitmap repainted = FullRepaint(form);
            Assert.Equal(0, MaxDifference(scrolled, repainted, out _));
        }
    }
}
