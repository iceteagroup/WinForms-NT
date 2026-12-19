// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>
///  Minimized MDI children of the Windows mode (MdiClient.NT.Icons.cs): 160 pixel caption bars in slots from the bottom
///  left of the client area, left to right then upward, never overlapping; dragged by their caption, restored by a
///  double click or their restore button; packed again when a child is minimized or restored and when the client is
///  resized; painted with their icon, title and three buttons inside the bar.
/// </summary>
public class MdiMinimizedTests : HeadlessTest
{
    public MdiMinimizedTests()
    {
        ToolStripManager.NTResetForTests();
    }

    private static Form CreateParent(Size client)
    {
        Form parent = new()
        {
            ClientSize = client,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(40, 40),
            Text = "MDI",
            IsMdiContainer = true,
        };
        parent.Show();
        return parent;
    }

    private static Form AddChild(Form parent, string text, Point location)
    {
        Form child = new()
        {
            MdiParent = parent,
            Text = text,
            StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(location, new Size(240, 160)),
            Icon = SystemIcons.Application,
        };
        child.Show();
        return child;
    }

    private static MdiClient ClientOf(Form parent) => parent.Controls.OfType<MdiClient>().Single();

    private static Point OnSurface(Form parent, Form child, Point windowPoint)
    {
        Point screen = NTSystemMenu.WindowToScreen(child, windowPoint);
        return new Point(screen.X - parent.Left, screen.Y - parent.Top);
    }

    private static Form[] MinimizeAll(Form parent, int count)
    {
        Form[] children = new Form[count];
        for (int i = 0; i < count; i++)
        {
            children[i] = AddChild(parent, $"Document {i + 1}", new Point(20 * i, 20 * i));
        }

        DoEvents();
        foreach (Form child in children)
        {
            child.WindowState = FormWindowState.Minimized;
        }

        DoEvents();
        return children;
    }

    private static void AssertNoOverlap(IEnumerable<Form> forms)
    {
        Form[] all = [.. forms];
        for (int i = 0; i < all.Length; i++)
        {
            for (int j = i + 1; j < all.Length; j++)
            {
                Assert.False(all[i].Bounds.IntersectsWith(all[j].Bounds), $"{all[i].Text} {all[i].Bounds} overlaps {all[j].Text} {all[j].Bounds}");
            }
        }
    }

    [Theory]
    [InlineData("windows11-light")]
    [InlineData("classic")]
    public void Minimized_AreCaptionBars_InSlotsFromTheBottomLeft_WrappingUpward(string theme)
    {
        Application.SetTheme(theme);
        using Form parent = CreateParent(new Size(400, 300));
        Form[] children = MinimizeAll(parent, 5);
        Size client = ClientOf(parent).ClientSize;
        Size size = NTFormChrome.GetMinimizedMdiChildSize(children[0]);
        Assert.Equal(160, size.Width);
        Assert.InRange(size.Height, 20, 40);

        // Two per row in a client narrower than 3 * 160: rows 0, 0, 1, 1, 2 from the bottom.
        int columns = client.Width / 160;
        for (int i = 0; i < children.Length; i++)
        {
            Rectangle expected = new(i % columns * 160, client.Height - (i / columns + 1) * size.Height, size.Width, size.Height);
            Assert.Equal(expected, children[i].Bounds);
            Assert.Equal(FormWindowState.Minimized, children[i].WindowState);
        }

        AssertNoOverlap(children);

        // No client area: the bar is the caption and the border.
        Assert.Equal(0, children[0].ClientSize.Height);
        Snapshot(parent, $"MdiMinimized_{theme}");
    }

    [Fact]
    public void Restore_PacksTheOthers_AndClientResize_KeepsThemAtTheBottom()
    {
        using Form parent = CreateParent(new Size(600, 320));
        Form[] children = MinimizeAll(parent, 3);
        Size size = children[0].Size;
        int bottom = ClientOf(parent).ClientSize.Height;
        Assert.Equal(new Point(320, bottom - size.Height), children[2].Location);

        children[0].WindowState = FormWindowState.Normal;
        DoEvents();
        Assert.Equal(new Size(240, 160), children[0].Size);
        Assert.Equal(new Point(0, bottom - size.Height), children[1].Location);
        Assert.Equal(new Point(160, bottom - size.Height), children[2].Location);

        parent.ClientSize = new Size(600, 400);
        DoEvents();
        bottom = ClientOf(parent).ClientSize.Height;
        Assert.Equal(new Point(0, bottom - size.Height), children[1].Location);
        Assert.Equal(new Point(160, bottom - size.Height), children[2].Location);

        // Minimized again: the first free slot.
        children[0].WindowState = FormWindowState.Minimized;
        DoEvents();
        Assert.Equal(new Point(0, bottom - size.Height), children[1].Location);
        Assert.Equal(new Point(320, bottom - size.Height), children[0].Location);
    }

    [Fact]
    public void CaptionDrag_MovesAMinimizedChild_ItStays_UntilArrangeIcons()
    {
        using Form parent = CreateParent(new Size(600, 360));
        Form[] children = MinimizeAll(parent, 2);
        Form one = children[0];
        Rectangle caption = NTFormChrome.GetCaptionRectangle(one);
        Point from = OnSurface(parent, one, new Point(caption.X + 40, caption.Y + caption.Height / 2));
        Point to = new(from.X + 150, from.Y - 120);
        HeadlessWindow window = WindowOf(parent);
        window.MouseMove(from.X, from.Y);
        window.MouseDown(from.X, from.Y);
        for (int i = 1; i <= 4; i++)
        {
            window.MouseMove(from.X + (to.X - from.X) * i / 4, from.Y + (to.Y - from.Y) * i / 4);
        }

        window.MouseUp(to.X, to.Y);
        DoEvents();
        int bottom = ClientOf(parent).ClientSize.Height;
        Assert.Equal(new Point(150, bottom - one.Height - 120), one.Location);
        Assert.Equal(FormWindowState.Minimized, one.WindowState);

        // Another child minimized: the free slot at the bottom left, not over the moved one.
        Form three = AddChild(parent, "Document 3", new Point(50, 50));
        DoEvents();
        three.WindowState = FormWindowState.Minimized;
        DoEvents();
        Assert.Equal(new Point(150, bottom - one.Height - 120), one.Location);
        AssertNoOverlap(parent.MdiChildren);
        Assert.Equal(new Point(0, bottom - one.Height), children[1].Location);

        parent.LayoutMdi(MdiLayout.ArrangeIcons);
        DoEvents();
        Assert.Equal(new Point(0, bottom - one.Height), one.Location);
        Assert.Equal(new Point(160, bottom - one.Height), children[1].Location);
        Assert.Equal(new Point(320, bottom - one.Height), three.Location);
    }

    [Fact]
    public void DoubleClick_And_TheRestoreButton_Restore_TheCloseButton_Closes()
    {
        using Form parent = CreateParent(new Size(600, 360));
        Form[] children = MinimizeAll(parent, 3);

        Rectangle caption = NTFormChrome.GetCaptionRectangle(children[0]);
        Point p = OnSurface(parent, children[0], new Point(caption.X + 40, caption.Y + caption.Height / 2));
        WindowOf(parent).DoubleClick(p.X, p.Y);
        DoEvents();
        Assert.Equal(FormWindowState.Normal, children[0].WindowState);
        Assert.Equal(new Size(240, 160), children[0].Size);

        // The minimize button of a minimized child restores it; maximize maximizes it.
        List<(NTFormChrome.Part Part, Rectangle Bounds)> buttons = NTFormChrome.GetButtons(children[1]);
        Assert.Equal(3, buttons.Count);
        Assert.All(buttons, b => Assert.True(new Rectangle(Point.Empty, children[1].Size).Contains(b.Bounds), $"{b.Part} {b.Bounds} outside the bar {children[1].Size}"));
        Rectangle restore = buttons.Single(b => b.Part == NTFormChrome.Part.Minimize).Bounds;
        p = OnSurface(parent, children[1], new Point(restore.X + restore.Width / 2, restore.Y + restore.Height / 2));
        WindowOf(parent).Click(p.X, p.Y);
        DoEvents();
        Assert.Equal(FormWindowState.Normal, children[1].WindowState);

        Rectangle close = NTFormChrome.GetButtons(children[2]).Single(b => b.Part == NTFormChrome.Part.Close).Bounds;
        p = OnSurface(parent, children[2], new Point(close.X + close.Width / 2, close.Y + close.Height / 2));
        WindowOf(parent).Click(p.X, p.Y);
        DoEvents();
        Assert.True(children[2].IsDisposed || !children[2].Visible);
    }

    public static TheoryData<float, string> PaintCases => new()
    {
        { 1f, "windows11-light" },
        { 1.25f, "windows11-light" },
        { 1.5f, "windows11-dark" },
        { 2f, "windows11-light" },
        { 1f, "classic" },
        { 1.5f, "classic" },
    };

    [Theory]
    [MemberData(nameof(PaintCases))]
    public void Painting_TheIconTitleAndButtons_FitTheBar(float scale, string theme)
    {
        Application.SetTheme(theme);
        Platform.WindowScale = scale;
        using Form parent = CreateParent(new Size(520, 300));
        Form[] children = MinimizeAll(parent, 2);
        Bitmap surface = Snapshot(parent, $"MdiMinimized_Paint_{theme}_{scale}");
        Form child = children[0];

        Rectangle icon = NTFormChrome.GetIconRectangle(child);
        List<(NTFormChrome.Part Part, Rectangle Bounds)> buttons = NTFormChrome.GetButtons(child);
        Rectangle leftmost = buttons[^1].Bounds;
        if (!icon.IsEmpty)
        {
            Assert.True(icon.Right <= leftmost.Left - 8, $"the icon {icon} reaches the buttons {leftmost}");
        }

        Rectangle bar = new(Point.Empty, child.Size);
        Assert.All(buttons, b => Assert.True(bar.Contains(b.Bounds), $"{b.Part} {b.Bounds} outside {bar}"));

        // The title: ink between the icon and the buttons.
        Color back = surface.GetPixel(0, 0);
        int titleLeft = icon.IsEmpty ? NTFormChrome.GetCaptionRectangle(child).X + 4 : icon.Right + 2;
        Point a = OnSurface(parent, child, new Point(titleLeft, 0));
        Point b2 = OnSurface(parent, child, new Point(leftmost.Left - 2, child.Height));
        Rectangle caption = NTFormChrome.GetCaptionRectangle(child);
        Point captionCenter = OnSurface(parent, child, new Point(caption.X + caption.Width / 2, caption.Y + caption.Height / 2));
        Color captionBack = surface.GetPixel((int)(OnSurface(parent, child, new Point(titleLeft, caption.Y + 2)).X * scale), (int)(captionCenter.Y * scale));
        int ink = 0;
        for (int y = (int)(a.Y * scale); y < (int)(b2.Y * scale); y++)
        {
            for (int x = (int)(a.X * scale); x < (int)(b2.X * scale); x++)
            {
                Color c = surface.GetPixel(x, y);
                if (Math.Abs(c.R - captionBack.R) + Math.Abs(c.G - captionBack.G) + Math.Abs(c.B - captionBack.B) > 200)
                {
                    ink++;
                }
            }
        }

        Assert.True(ink > 10 * scale, $"no title in the minimized bar ({ink} ink pixels, caption {captionBack}, desktop {back})");

        // The glyph of the first button is the restore glyph: two squares, so more ink than the one line of minimize.
        Rectangle restore = buttons.Single(p => p.Part == NTFormChrome.Part.Minimize).Bounds;
        Point r0 = OnSurface(parent, child, restore.Location);
        int glyph = 0;
        for (int y = (int)(r0.Y * scale) + 1; y < (int)((r0.Y + restore.Height) * scale) - 1; y++)
        {
            int run = 0;
            for (int x = (int)(r0.X * scale) + 1; x < (int)((r0.X + restore.Width) * scale) - 1; x++)
            {
                Color c = surface.GetPixel(x, y);
                if (Math.Abs(c.R - captionBack.R) + Math.Abs(c.G - captionBack.G) + Math.Abs(c.B - captionBack.B) > 150)
                {
                    run++;
                }
            }

            glyph += run > 0 ? 1 : 0;
        }

        Assert.True(glyph >= 4 * scale, $"the restore glyph covers {glyph} rows");
    }
}
