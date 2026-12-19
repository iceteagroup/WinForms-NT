// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>
///  A window moved to a monitor of another density (WM_DPICHANGED on Win32, the scale change of the other backends):
///  after <see cref="Platform.IPlatformWindowSink.OnScaleChanged"/> the window must look exactly like the same form
///  created at the new scale (back buffer reallocated, everything repainted, the layout in logical units unchanged).
/// </summary>
public class DpiChangeTests : HeadlessTest
{
    private static Form CreateForm()
    {
        Form form = new()
        {
            Text = "DPI change",
            StartPosition = FormStartPosition.Manual,
            Location = new Point(20, 20),
            ClientSize = new Size(320, 220),
        };
        form.Controls.Add(new Button { Text = "Button", Bounds = new Rectangle(10, 10, 90, 28) });
        form.Controls.Add(new CheckBox { Text = "Check", Checked = true, Bounds = new Rectangle(10, 50, 120, 24) });
        form.Controls.Add(new Label { Text = "Label text", Bounds = new Rectangle(10, 84, 150, 20) });
        ListBox list = new() { Bounds = new Rectangle(170, 10, 140, 100) };
        for (int i = 0; i < 20; i++)
        {
            list.Items.Add($"Item {i}");
        }

        form.Controls.Add(list);
        Panel panel = new() { Bounds = new Rectangle(10, 120, 300, 90), AutoScroll = true, BorderStyle = BorderStyle.FixedSingle };
        panel.Controls.Add(new Label { Text = "Scrolled content", AutoSize = true, Location = new Point(5, 5) });
        panel.Controls.Add(new Panel { Bounds = new Rectangle(0, 0, 10, 400) });
        form.Controls.Add(panel);
        return form;
    }

    [Theory]
    [InlineData(1f, 1.5f)]
    [InlineData(1f, 1.25f)]
    [InlineData(1.5f, 2f)]
    [InlineData(2f, 1f)]
    [InlineData(1.75f, 1.25f)]
    public void ScaleChange_RendersLikeAFormCreatedAtTheNewScale(float from, float to)
    {
        Bitmap moved;
        Rectangle movedBounds;
        Size movedClient;
        Platform.WindowScale = from;
        using (Form form = CreateForm())
        {
            form.Show();
            DoEvents();
            Rectangle bounds = form.Bounds;
            Size client = form.ClientSize;

            WindowOf(form).SetScale(to);
            DoEvents();
            Assert.Equal(bounds, form.Bounds);
            Assert.Equal(client, form.ClientSize);
            moved = new Bitmap(Snapshot(form, $"DpiChange_{from}_to_{to}"));
            movedBounds = form.Bounds;
            movedClient = form.ClientSize;
        }

        DoEvents();
        Platform.WindowScale = to;
        using Form fresh = CreateForm();
        fresh.Show();
        DoEvents();
        Bitmap expected = Snapshot(fresh, $"DpiChange_{to}_fresh");
        Assert.Equal(movedBounds, fresh.Bounds);
        Assert.Equal(movedClient, fresh.ClientSize);
        Assert.Equal(expected.Size, moved.Size);

        // The anti-aliased rounded corners of the frame (Window.CornerRadius) are drawn over what the last paint left
        // there and may differ by a shade: they are not compared.
        Rectangle frame = NTFormChrome.GetFrame(fresh);
        int corner = (int)Math.Ceiling((NTTheme.GetMetric("Window.CornerRadius", 0) + 2) * to);
        Rectangle device = Rectangle.FromLTRB((int)(frame.Left * to), (int)(frame.Top * to), (int)Math.Ceiling(frame.Right * to), (int)Math.Ceiling(frame.Bottom * to));
        bool InCorner(int x, int y) => (x < device.Left + corner || x >= device.Right - corner) && (y < device.Top + corner || y >= device.Bottom - corner);
        int differences = 0;
        List<Point> where = [];
        for (int y = 0; y < expected.Height; y++)
        {
            for (int x = 0; x < expected.Width; x++)
            {
                if (!InCorner(x, y) && expected.GetPixel(x, y).ToArgb() != moved.GetPixel(x, y).ToArgb())
                {
                    differences++;
                    where.Add(new Point(x, y));
                }
            }
        }

        moved.Dispose();
        Assert.True(differences == 0, $"{differences} pixels differ from a form created at {to}: {string.Join(" ", where.Take(20))}");
    }

    private static (Form Form, WebBrowser Browser) CreateWebForm()
    {
        // A tool bar above the browser and a label over its corner: the visible region is not a rectangle.
        Form form = new()
        {
            Text = "DPI change",
            StartPosition = FormStartPosition.Manual,
            Location = new Point(20, 20),
            ClientSize = new Size(400, 300),
        };
        WebBrowser browser = new() { Dock = DockStyle.Fill };
        form.Controls.Add(browser);
        form.Controls.Add(new ToolStrip { Items = { new ToolStripButton("DevTools") } });
        Label overlay = new() { Text = "Overlay", Bounds = new Rectangle(300, 250, 90, 40) };
        form.Controls.Add(overlay);
        overlay.BringToFront();
        return (form, browser);
    }

    /// <summary>
    ///  The native web view follows a scale change at once (WM_DPICHANGED arrives inside the modal move loop of Windows):
    ///  its bounds and visible region are given again with the same logical values, which the hosts convert with the new
    ///  scale, so it lands where the web view of a form created at the new scale lands. Before, the placement was cached
    ///  on the logical values and never given again: the Edge view kept its old pixel bounds (over the tool bar, with
    ///  the rest of the control empty).
    /// </summary>
    [Theory]
    [InlineData(1f, 1.5f)]
    [InlineData(1.5f, 1f)]
    [InlineData(1.25f, 2f)]
    public void ScaleChange_PlacesTheWebViewsAgainAtTheNewScale(float from, float to)
    {
        Platform.ResetWebViews();
        Platform.WindowScale = from;
        WebViewClipLayout moved;
        (Form form, WebBrowser browser) = CreateWebForm();
        using Form other = new() { StartPosition = FormStartPosition.Manual, Location = new Point(500, 20), ClientSize = new Size(200, 200) };
        using WebBrowser otherBrowser = new() { Dock = DockStyle.Fill };
        other.Controls.Add(otherBrowser);
        using (form)
        {
            form.Show();
            other.Show();
            DoEvents();
            HeadlessWebView view = Assert.IsType<HeadlessWebView>(browser.NTWebView);
            HeadlessWebView otherView = Assert.IsType<HeadlessWebView>(otherBrowser.NTWebView);
            Rectangle bounds = view.Bounds;
            Rectangle[]? clip = view.Clip;
            Assert.NotNull(clip);
            Assert.Equal(from, view.BoundsScale);
            Assert.Equal(from, view.ClipScale);
            int placements = view.Log.Count(l => l.StartsWith("SetBounds", StringComparison.Ordinal));
            int otherPlacements = otherView.Log.Count;

            // No layout and paint round in between, as inside the modal move loop.
            WindowOf(form).SetScale(to);
            Assert.Equal(to, view.BoundsScale);
            Assert.Equal(to, view.ClipScale);
            Assert.Equal(bounds, view.Bounds);
            Assert.Equal(clip, view.Clip);
            Assert.Equal(placements + 1, view.Log.Count(l => l.StartsWith("SetBounds", StringComparison.Ordinal)));
            Assert.Equal(otherPlacements, otherView.Log.Count);

            // The next rounds give nothing more: the placement is cached at the new scale.
            DoEvents();
            Assert.Equal(placements + 1, view.Log.Count(l => l.StartsWith("SetBounds", StringComparison.Ordinal)));
            moved = WebViewClipLayout.Compute(view.Bounds, view.Clip, view.BoundsScale);
            Assert.NotEqual(WebViewClipLayout.Compute(bounds, clip, from).Container, moved.Container);
        }

        other.Close();
        DoEvents();
        Platform.WindowScale = to;
        (Form fresh, WebBrowser freshBrowser) = CreateWebForm();
        using (fresh)
        {
            fresh.Show();
            DoEvents();
            HeadlessWebView view = Assert.IsType<HeadlessWebView>(freshBrowser.NTWebView);
            WebViewClipLayout expected = WebViewClipLayout.Compute(view.Bounds, view.Clip, view.BoundsScale);
            Assert.Equal(expected.Container, moved.Container);
            Assert.Equal(expected.Content, moved.Content);
            Assert.Equal(expected.Mask, moved.Mask);
        }
    }
}
