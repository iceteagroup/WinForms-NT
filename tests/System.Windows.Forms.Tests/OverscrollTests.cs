// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform.Headless;
using Xunit;

namespace System.Windows.Forms.Tests;

/// <summary>Overscroll (NTOverscroll): the rubber band of a finger dragged past the end of the content.</summary>
[Collection("WinForms")]
public sealed class OverscrollTests : IDisposable
{
    private readonly bool _supported = NTOverscroll.Supported;

    public OverscrollTests()
    {
        NTOverscroll.Supported = true;
        NTScrollLayer.Release();
    }

    public void Dispose()
    {
        NTOverscroll.Supported = _supported;
        NTScrollLayer.Release();
    }

    private static void DoEvents()
    {
        for (int i = 0; i < 5; i++)
        {
            Application.DoEvents();
        }
    }

    /// <summary>A page: a red header, and under it a panel that scrolls (rows of alternating colors on a light background).</summary>
    private static (Form Form, Panel Page) CreatePage()
    {
        Form form = new()
        {
            StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(0, 0, 300, 300),
            FormBorderStyle = FormBorderStyle.None,
        };
        Panel page = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.FromArgb(240, 242, 250) };
        for (int i = 0; i < 20; i++)
        {
            page.Controls.Add(new Label
            {
                AutoSize = false,
                Bounds = new Rectangle(10, 10 + (i * 40), 200, 30),
                BackColor = i % 2 == 0 ? Color.SteelBlue : Color.Goldenrod,
                Text = $"Row {i}",
            });
        }

        form.Controls.Add(page);
        form.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 37, BackColor = Color.Firebrick });
        return (form, page);
    }

    private static Bitmap Presented(Form form) => (Bitmap)((HeadlessWindow)form.NTTopLevel!.Window).Surface!.Clone();

    [Fact]
    public void Pull_ShowsTheContentMoved_TheRestAsItIs_AndSpringsBack()
    {
        (Form form, Panel page) = CreatePage();
        using (form)
        {
            form.Show();
            DoEvents();
            NTTopLevelWindow window = form.NTOwnWindow!;
            using Bitmap before = Presented(form);
            Point inPage = new(100, 120);

            // At the top, the finger moves down: nothing scrolls, the content follows with resistance.
            for (int i = 0; i < 10; i++)
            {
                Assert.True(window.TouchPan(page, inPage, 0, 10));
            }

            DoEvents();
            NTOverscroll overscroll = NTOverscroll.Current ?? throw new InvalidOperationException("No overscroll.");
            Assert.Same(page, overscroll.Owner);
            Assert.True(overscroll.Vertical);
            Assert.InRange(overscroll.Offset, 20, 60); // 100 pixels of finger, about half with the resistance
            Assert.Equal(0, page.AutoScrollPosition.Y);

            int shift = (int)Math.Round(overscroll.Offset);
            int top = page.Top;
            Color background = before.GetPixel(form.ClientSize.Width - 30, top); // the page's background as drawn (its theme)
            using Bitmap pulled = Presented(form);
            for (int x = 0; x < page.ClientSize.Width; x += 7)
            {
                // The header is as it was; the gap has the page's background; the content is moved down (the scroll
                // bar beside it stays).
                for (int y = 0; y < top; y++)
                {
                    Assert.Equal(before.GetPixel(x, y), pulled.GetPixel(x, y));
                }

                for (int y = top; y < top + shift - 1; y++)
                {
                    Assert.Equal(background, pulled.GetPixel(x, y));
                }

                for (int y = top + shift + 1; y < form.ClientSize.Height; y += 3)
                {
                    Assert.Equal(before.GetPixel(x, y - shift), pulled.GetPixel(x, y));
                }
            }

            // The finger goes back up: first the pull is taken back, then the page scrolls.
            for (int i = 0; i < 30; i++)
            {
                window.TouchPan(page, inPage, 0, -10);
            }

            Assert.Null(NTOverscroll.Current);
            Assert.True(page.AutoScrollPosition.Y < 0);

            // Pulled again past the top and lifted: it springs back to the surface as it is.
            page.AutoScrollPosition = Point.Empty;
            DoEvents();
            for (int i = 0; i < 10; i++)
            {
                window.TouchPan(page, inPage, 0, 10);
            }

            Assert.True(window.TouchPanEnd());
            Assert.True(NTOverscroll.Current?.IsSpringing);
            Diagnostics.Stopwatch watch = Diagnostics.Stopwatch.StartNew();
            while (NTOverscroll.Current is not null && watch.ElapsedMilliseconds < 3000)
            {
                Threading.Thread.Sleep(10);
                DoEvents();
            }

            Assert.Null(NTOverscroll.Current);
            using Bitmap after = Presented(form);
            for (int x = 0; x < form.ClientSize.Width; x += 7)
            {
                for (int y = 0; y < form.ClientSize.Height; y += 3)
                {
                    Assert.Equal(before.GetPixel(x, y), after.GetPixel(x, y));
                }
            }
        }
    }

    [Fact]
    public void Fling_ThatReachesTheEnd_IsNotTaken_AndBounces()
    {
        (Form form, Panel page) = CreatePage();
        using (form)
        {
            form.Show();
            DoEvents();
            NTTopLevelWindow window = form.NTOwnWindow!;
            Point inPage = new(100, 120);

            // Fling steps towards the bottom: taken while the page scrolls, not taken at the end, which bounces.
            bool taken = true;
            for (int i = 0; i < 100 && taken; i++)
            {
                taken = window.TouchPan(page, inPage, 0, -40, fling: true);
            }

            Assert.False(taken);
            NTOverscroll overscroll = NTOverscroll.Current ?? throw new InvalidOperationException("No bounce.");
            Assert.True(overscroll.IsSpringing);
            Diagnostics.Stopwatch watch = Diagnostics.Stopwatch.StartNew();
            float farthest = 0;
            while (NTOverscroll.Current is not null && watch.ElapsedMilliseconds < 3000)
            {
                farthest = Math.Min(farthest, overscroll.Offset);
                Threading.Thread.Sleep(5);
                DoEvents();
            }

            // The content went up past the end (a negative offset), then came back.
            Assert.True(farthest < -5, $"farthest {farthest}");
            Assert.Null(NTOverscroll.Current);
        }
    }

    [Fact]
    public void NotSupported_NoPull()
    {
        NTOverscroll.Supported = false;
        (Form form, Panel page) = CreatePage();
        using (form)
        {
            form.Show();
            DoEvents();
            Assert.False(form.NTOwnWindow!.TouchPan(page, new Point(100, 120), 0, 10));
            Assert.Null(NTOverscroll.Current);
        }
    }
}
