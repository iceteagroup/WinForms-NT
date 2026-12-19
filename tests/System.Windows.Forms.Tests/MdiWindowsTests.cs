// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>
///  MDI children shown as overlapping windows (<see cref="MdiDisplayMode.Windows"/>): their frames on the surface of
///  the container (no transparent pixels), the maximized child, and moving, resizing and activating them with the mouse.
/// </summary>
public class MdiWindowsTests : HeadlessTest
{
    public MdiWindowsTests()
    {
        ToolStripManager.NTResetForTests();
    }

    private static Form CreateParent()
    {
        Form parent = new()
        {
            ClientSize = new Size(640, 420),
            StartPosition = FormStartPosition.Manual,
            Location = new Point(60, 60),
            Text = "MDI",
            IsMdiContainer = true,
        };
        MenuStrip menu = new();
        menu.Items.Add(new ToolStripMenuItem("&File"));
        parent.MainMenuStrip = menu;
        parent.Controls.Add(menu);
        return parent;
    }

    private static Form AddChild(Form parent, string text, Point location)
    {
        Form child = new()
        {
            MdiParent = parent,
            Text = text,
            StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(location, new Size(260, 180)),
        };
        child.Controls.Add(new TextBox { Multiline = true, Dock = DockStyle.Fill, Text = text, ScrollBars = ScrollBars.Vertical });
        child.Show();
        return child;
    }

    private static MdiClient ClientOf(Form parent) => parent.Controls.OfType<MdiClient>().Single();

    /// <summary>The surface point of a point in the window (non-client) coordinates of an MDI child.</summary>
    private static Point OnSurface(Form parent, Form child, Point windowPoint)
    {
        Point screen = NTSystemMenu.WindowToScreen(child, windowPoint);
        return new Point(screen.X - parent.Left, screen.Y - parent.Top);
    }

    private static void Drag(Form parent, Point from, Point to)
    {
        HeadlessWindow window = WindowOf(parent);
        window.MouseMove(from.X, from.Y);
        window.MouseDown(from.X, from.Y);
        for (int i = 1; i <= 4; i++)
        {
            window.MouseMove(from.X + (to.X - from.X) * i / 4, from.Y + (to.Y - from.Y) * i / 4);
        }

        window.MouseUp(to.X, to.Y);
        DoEvents();
    }

    /// <summary>The pixels with an alpha below 255 inside the visible frame of a top-level form.</summary>
    private static List<Point> TransparentPixelsInsideFrame(Form form)
    {
        Bitmap surface = WindowOf(form).Surface!;
        float scale = surface.Width / (float)form.Width;
        Rectangle frame = NTFormChrome.GetFrame(form);

        // The corners may be rounded by the theme: leave out a square of the corner radius at each corner.
        int radius = NTTheme.GetMetric("Window.CornerRadius", 0) + 1;
        List<Point> found = [];
        int left = (int)Math.Ceiling(frame.Left * scale), top = (int)Math.Ceiling(frame.Top * scale);
        int right = (int)Math.Floor(frame.Right * scale), bottom = (int)Math.Floor(frame.Bottom * scale);
        int corner = (int)Math.Ceiling(radius * scale);
        for (int y = top; y < bottom; y++)
        {
            for (int x = left; x < right; x++)
            {
                bool inCorner = (x < left + corner || x >= right - corner) && (y < top + corner || y >= bottom - corner);
                if (!inCorner && surface.GetPixel(x, y).A != 255)
                {
                    found.Add(new Point(x, y));
                }
            }
        }

        return found;
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    public void FloatingChildren_LeaveNoTransparentPixelsInTheContainer(float scale)
    {
        Platform.WindowScale = scale;
        using Form parent = CreateParent();
        parent.Show();
        for (int i = 0; i < 4; i++)
        {
            AddChild(parent, $"Document {i + 1}", new Point(24 * i, 24 * i));
        }

        DoEvents();
        Snapshot(parent, $"MdiWindows_Floating_{scale}");

        // The invisible resize margins of the children were cleared to transparent pixels on the surface of the
        // container: holes through the whole window down to the desktop.
        List<Point> holes = TransparentPixelsInsideFrame(parent);
        Assert.True(holes.Count == 0, $"{holes.Count} transparent pixels inside the frame: {string.Join(", ", holes.Take(12))}");
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    public void MaximizedChild_ShowsOnlyItsClientArea_AndLeavesNoHoles(float scale)
    {
        Platform.WindowScale = scale;
        using Form parent = CreateParent();
        parent.Show();
        AddChild(parent, "One", new Point(10, 10));
        Form two = AddChild(parent, "Two", new Point(40, 40));
        two.WindowState = FormWindowState.Maximized;
        DoEvents();
        Snapshot(parent, $"MdiWindows_Maximized_{scale}");

        // As Windows: the frame of the maximized child is outside the MDI client.
        MdiClient client = ClientOf(parent);
        Assert.Equal(client.RectangleToScreen(client.ClientRectangle), two.RectangleToScreen(two.ClientRectangle));
        Assert.Empty(TransparentPixelsInsideFrame(parent));

        // It follows the size of the container.
        parent.Width += 50;
        DoEvents();
        Assert.Equal(client.RectangleToScreen(client.ClientRectangle), two.RectangleToScreen(two.ClientRectangle));

        two.WindowState = FormWindowState.Normal;
        DoEvents();
        Assert.Equal(new Rectangle(40, 40, 260, 180), two.Bounds);
    }

    [Fact]
    public void ShownChild_IsActive_AndOnTop()
    {
        using Form parent = CreateParent();
        parent.Show();
        Form one = AddChild(parent, "One", new Point(10, 10));
        Form two = AddChild(parent, "Two", new Point(40, 40));
        DoEvents();
        Assert.Same(two, parent.ActiveMdiChild);
        Assert.Equal(0, ClientOf(parent).Controls.GetChildIndex(two));
        Assert.True(ClientOf(parent).Controls.GetChildIndex(one) > 0);
    }

    [Fact]
    public void CaptionDrag_MovesTheChild()
    {
        using Form parent = CreateParent();
        parent.Show();
        Form child = AddChild(parent, "One", new Point(20, 30));
        DoEvents();

        Rectangle caption = NTFormChrome.GetCaptionRectangle(child);
        Point grab = OnSurface(parent, child, new Point(caption.X + 60, caption.Y + caption.Height / 2));
        Drag(parent, grab, grab + new Size(37, 23));
        Assert.Equal(new Point(57, 53), child.Location);
        Assert.Equal(new Size(260, 180), child.Size);
        Assert.False(WindowOf(parent).MouseCaptured);

        // The new position is the one restored after maximizing.
        child.WindowState = FormWindowState.Maximized;
        child.WindowState = FormWindowState.Normal;
        Assert.Equal(new Rectangle(57, 53, 260, 180), child.Bounds);
    }

    [Fact]
    public void BorderDrag_ResizesTheChild_WithinItsMinimumSize()
    {
        using Form parent = CreateParent();
        parent.Show();
        Form child = AddChild(parent, "One", new Point(20, 30));
        child.MinimumSize = new Size(200, 120);
        DoEvents();

        Rectangle frame = NTFormChrome.GetFrame(child);

        // The right border (the invisible margin outside the visible border counts, as on Windows).
        Point right = OnSurface(parent, child, new Point(frame.Right + 2, frame.Y + 80));
        Assert.Equal(Cursors.SizeWE, child.NTGetNonClientCursor(new Point(frame.Right + 2, frame.Y + 80)));
        Drag(parent, right, right + new Size(40, 0));
        Assert.Equal(new Rectangle(20, 30, 300, 180), child.Bounds);

        // The bottom-left corner.
        frame = NTFormChrome.GetFrame(child);
        Point corner = OnSurface(parent, child, new Point(frame.X - 2, frame.Bottom + 2));
        Drag(parent, corner, corner + new Size(-10, 30));
        Assert.Equal(new Rectangle(10, 30, 310, 210), child.Bounds);

        // The top edge, beyond the minimum size.
        frame = NTFormChrome.GetFrame(child);
        Point top = OnSurface(parent, child, new Point(frame.X + 100, frame.Y + 1));
        Drag(parent, top, top + new Size(0, 200));
        Assert.Equal(120, child.Height);
        Assert.Equal(30 + 210 - 120, child.Top);
    }

    [Fact]
    public void PressInAnInactiveChild_ActivatesIt_AndBringsItToTheFront()
    {
        using Form parent = CreateParent();
        parent.Show();
        Form one = AddChild(parent, "One", new Point(10, 10));
        Form two = AddChild(parent, "Two", new Point(300, 200));
        DoEvents();
        Assert.Same(two, parent.ActiveMdiChild);

        // The content of the inactive child.
        Point inside = OnSurface(parent, one, new Point(60, 80));
        WindowOf(parent).Click(inside.X, inside.Y);
        DoEvents();
        Assert.Same(one, parent.ActiveMdiChild);
        Assert.Equal(0, ClientOf(parent).Controls.GetChildIndex(one));

        // The caption of the other one.
        Rectangle caption = NTFormChrome.GetCaptionRectangle(two);
        Point onCaption = OnSurface(parent, two, new Point(caption.X + 40, caption.Y + 10));
        WindowOf(parent).Click(onCaption.X, onCaption.Y);
        DoEvents();
        Assert.Same(two, parent.ActiveMdiChild);
        Assert.Equal(0, ClientOf(parent).Controls.GetChildIndex(two));
    }

    [Fact]
    public void CaptionButtons_OfAnInactiveChild_Work()
    {
        using Form parent = CreateParent();
        parent.Show();
        Form one = AddChild(parent, "One", new Point(10, 10));
        Form two = AddChild(parent, "Two", new Point(300, 150));
        DoEvents();

        Rectangle maximize = NTFormChrome.GetButtons(one).Single(b => b.Part == NTFormChrome.Part.Maximize).Bounds;
        Point p = OnSurface(parent, one, new Point(maximize.X + maximize.Width / 2, maximize.Y + maximize.Height / 2));
        WindowOf(parent).Click(p.X, p.Y);
        DoEvents();
        Assert.Equal(FormWindowState.Maximized, one.WindowState);
        Assert.Same(one, parent.ActiveMdiChild);

        one.WindowState = FormWindowState.Normal;
        DoEvents();
        Rectangle close = NTFormChrome.GetButtons(two).Single(b => b.Part == NTFormChrome.Part.Close).Bounds;
        p = OnSurface(parent, two, new Point(close.X + close.Width / 2, close.Y + close.Height / 2));
        WindowOf(parent).Click(p.X, p.Y);
        DoEvents();
        Assert.True(two.IsDisposed || !two.Visible);
        Assert.Single(parent.MdiChildren);
    }
}
