// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;

namespace System.Windows.Forms.Tests;

/// <summary>Overlay (mobile) scroll bars: <see cref="Application.ScrollBarMode"/>.</summary>
public class OverlayScrollBarTests : HeadlessTest
{
    private const int Classic = SystemInformation.NTClassicScrollBarSize;

    public OverlayScrollBarTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
    }

    /// <summary>A form with the scrollable controls, all of them with content larger than their viewport.</summary>
    private sealed class Sample
    {
        internal Form Form { get; } = new()
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(10, 10),
            ClientSize = new Size(760, 420),
            Text = "Overlay scroll bars",
        };

        internal Panel Panel { get; } = new() { Bounds = new Rectangle(10, 10, 230, 190), AutoScroll = true, BorderStyle = BorderStyle.FixedSingle };

        internal Button PanelButton { get; } = new() { Text = "Inside the panel", Bounds = new Rectangle(10, 10, 140, 28) };

        internal TextBox TextBox { get; } = new() { Bounds = new Rectangle(250, 10, 240, 190), Multiline = true, ScrollBars = ScrollBars.Vertical };

        internal ListBox ListBox { get; } = new() { Bounds = new Rectangle(500, 10, 250, 190), IntegralHeight = false };

        internal TreeView TreeView { get; } = new() { Bounds = new Rectangle(10, 210, 230, 200) };

        internal DataGridView Grid { get; } = new() { Bounds = new Rectangle(250, 210, 500, 200) };

        internal Sample()
        {
            Panel.Controls.Add(PanelButton);
            for (int i = 0; i < 12; i++)
            {
                Panel.Controls.Add(new CheckBox { Text = $"Option {i + 1}", Bounds = new Rectangle(10, 46 + i * 26, 300, 24) });
            }

            TextBox.Text = string.Join(Environment.NewLine, Enumerable.Range(1, 40).Select(i => $"Line {i}: the quick brown fox jumps over the lazy dog"));
            for (int i = 0; i < 60; i++)
            {
                ListBox.Items.Add($"Item {i + 1}");
            }

            for (int i = 0; i < 8; i++)
            {
                TreeNode node = TreeView.Nodes.Add($"Folder {i + 1}");
                for (int j = 0; j < 4; j++)
                {
                    node.Nodes.Add($"Document {i + 1}.{j + 1}");
                }
            }

            TreeView.ExpandAll();
            Grid.Columns.Add("Id", "Id");
            Grid.Columns.Add("Name", "Name");
            Grid.Columns.Add("City", "City");
            Grid.Columns.Add("Country", "Country");
            Grid.Columns.Add("Amount", "Amount");
            Grid.AllowUserToAddRows = false;
            for (int i = 0; i < 40; i++)
            {
                Grid.Rows.Add(i + 1, $"Customer {i + 1}", "Seattle", "USA", (i * 37.5).ToString("0.00", CultureInfo.InvariantCulture));
            }

            Form.Controls.AddRange([Panel, TextBox, ListBox, TreeView, Grid]);
            Form.Show();
            DoEvents();
        }
    }

    private static VScrollBar GridVBar(DataGridView grid) => grid.Controls.OfType<VScrollBar>().Single();

    private static NTScrollBar VBar(Control control) => control.NTOverlayScrollBars!.First(b => b.Vertical);

    private static void PumpUntil(Func<bool> condition, int timeoutMs = 4000)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (!condition() && watch.ElapsedMilliseconds < timeoutMs)
        {
            NTDispatcher.RunOnce(TimeSpan.FromMilliseconds(20));
        }

        DoEvents();
    }

    private static Point SurfacePoint(Control control, Point client)
    {
        Point origin = control.NTClientOriginOnSurface;
        return new Point(origin.X + client.X, origin.Y + client.Y);
    }

    [Fact]
    public void DefaultMode_IsAuto_AndClassicOnDesktop()
    {
        Assert.Equal(ScrollBarMode.Auto, Application.ScrollBarMode);
        Assert.Equal(Classic, SystemInformation.VerticalScrollBarWidth);
        Assert.Equal(Classic, SystemInformation.HorizontalScrollBarHeight);
        Assert.Throws<System.ComponentModel.InvalidEnumArgumentException>(() => Application.ScrollBarMode = (ScrollBarMode)42);
    }

    [Fact]
    public void AutoMode_FollowsThePlatformPreference()
    {
        Platform.PrefersOverlayScrollBars = true;
        Assert.Equal(0, SystemInformation.VerticalScrollBarWidth);
        Assert.Equal(0, SystemInformation.HorizontalScrollBarHeight);

        Application.ScrollBarMode = ScrollBarMode.Classic;
        Assert.Equal(Classic, SystemInformation.VerticalScrollBarWidth);

        // Widgets sized like a scroll bar keep their size.
        Application.ScrollBarMode = ScrollBarMode.Overlay;
        using VScrollBar v = new();
        Assert.Equal(Classic, v.Width);
    }

    [Fact]
    public void Overlay_ClientSizes_ReserveNoScrollBarSpace()
    {
        Sample classic = new();
        Size panel = classic.Panel.ClientSize;
        Size text = classic.TextBox.ClientSize;
        Size list = classic.ListBox.ClientSize;
        Size tree = classic.TreeView.ClientSize;
        int gridData = classic.Grid.LayoutInfo.Data.Width;
        Assert.True(classic.Panel.VerticalScroll.Visible);
        classic.Form.Dispose();

        Application.ScrollBarMode = ScrollBarMode.Overlay;
        Sample overlay = new();
        using (overlay.Form)
        {
            Assert.True(overlay.Panel.VerticalScroll.Visible, "the panel still scrolls");
            Assert.Equal(panel.Width + Classic, overlay.Panel.ClientSize.Width);
            Assert.Equal(overlay.Panel.Size - new Size(2, 2), overlay.Panel.ClientSize);
            Assert.Equal(text.Width + Classic, overlay.TextBox.ClientSize.Width);
            Assert.Equal(list.Width + Classic, overlay.ListBox.ClientSize.Width);
            Assert.Equal(tree.Width + Classic, overlay.TreeView.ClientSize.Width);
            Assert.Equal(gridData + Classic, overlay.Grid.LayoutInfo.Data.Width);
            Assert.True(GridVBar(overlay.Grid).Visible);
            Assert.Equal(0, GridVBar(overlay.Grid).Width);
        }
    }

    [Fact]
    public void Overlay_IndicatorsFlashWhenShown_AppearOnWheel_AndFadeOut()
    {
        Application.ScrollBarMode = ScrollBarMode.Overlay;
        int hold = NTScrollBar.OverlayHoldTime;
        NTScrollBar.OverlayHoldTime = 300;
        try
        {
            Sample sample = new();
            using (sample.Form)
            {
                Control[] controls = [sample.Panel, sample.TextBox, sample.ListBox, sample.TreeView, sample.Grid];
                foreach (Control control in controls)
                {
                    Assert.True(VBar(control).IsOverlayVisible, $"{control.GetType().Name} flashes its indicator when shown");
                }

                PumpUntil(() => controls.All(c => VBar(c).OverlayOpacity == 0));
                foreach (Control control in controls)
                {
                    Assert.False(VBar(control).IsOverlayVisible, $"{control.GetType().Name} indicator faded out");
                }

                Bitmap before = (Bitmap)WindowOf(sample.Form).Surface!.Clone();
                foreach (Control control in controls)
                {
                    Point p = SurfacePoint(control, new Point(40, 40));
                    WindowOf(sample.Form).Wheel(p.X, p.Y, -120);
                    DoEvents();
                    NTScrollBar bar = VBar(control);
                    Assert.True(bar.IsOverlayVisible, $"{control.GetType().Name} shows its indicator while scrolling");
                    Assert.True(bar.Value > 0, $"{control.GetType().Name} scrolled");

                    // Drawn over the content, inside the right edge.
                    Rectangle thumb = bar.OverlayThumbBounds;
                    Assert.Equal(NTScrollBar.OverlayThickness, thumb.Width);
                    int right = control == sample.Grid ? sample.Grid.LayoutInfo.Data.Right : control.ClientSize.Width;
                    Assert.Equal(right - NTScrollBar.OverlayMargin, thumb.Right);
                    Point center = SurfacePoint(control, new Point(thumb.X + 1, thumb.Y + thumb.Height / 2));
                    Bitmap surface = WindowOf(sample.Form).Surface!;
                    Assert.NotEqual(before.GetPixel(center.X, center.Y).ToArgb(), surface.GetPixel(center.X, center.Y).ToArgb());
                }

                PumpUntil(() => controls.All(c => VBar(c).OverlayOpacity == 0));
                foreach (Control control in controls)
                {
                    Assert.False(VBar(control).IsOverlayVisible, $"{control.GetType().Name} indicator faded out after scrolling");
                }

                // Painting the faded-out indicators restores the content.
                Rectangle panelThumb = VBar(sample.Panel).OverlayThumbBounds;
                Point inPanel = SurfacePoint(sample.Panel, new Point(panelThumb.X + 1, panelThumb.Y + 2));
                Assert.Equal(NTTheme.Resolve(sample.Panel.BackColor).ToArgb() & 0xFFFFFF, WindowOf(sample.Form).Surface!.GetPixel(inPanel.X, inPanel.Y).ToArgb() & 0xFFFFFF);
            }
        }
        finally
        {
            NTScrollBar.OverlayHoldTime = hold;
        }
    }

    [Fact]
    public void Overlay_ClicksAtTheEdge_ReachTheContent()
    {
        Application.ScrollBarMode = ScrollBarMode.Overlay;
        Sample sample = new();
        using (sample.Form)
        {
            Assert.True(VBar(sample.ListBox).IsOverlayVisible);

            // On the indicator of the list box: selects the item.
            int y = sample.ListBox.GetItemRectangle(3).Y + 4;
            Point p = SurfacePoint(sample.ListBox, new Point(sample.ListBox.ClientSize.Width - 3, y));
            WindowOf(sample.Form).Click(p.X, p.Y);
            DoEvents();
            Assert.Equal(3, sample.ListBox.SelectedIndex);
            Assert.Equal(0, VBar(sample.ListBox).Value);

            // A button under the panel's indicator gets the click.
            int clicks = 0;
            Button edge = new() { Text = "Edge", Bounds = new Rectangle(sample.Panel.ClientSize.Width - 60, 10, 60, 28) };
            edge.Click += (s, e) => clicks++;
            sample.Panel.Controls.Add(edge);
            DoEvents();
            p = SurfacePoint(sample.Panel, new Point(sample.Panel.ClientSize.Width - 3, 20));
            WindowOf(sample.Form).Click(p.X, p.Y);
            DoEvents();
            Assert.Equal(1, clicks);
            Assert.Equal(0, sample.Panel.VerticalScroll.Value);

            // The tree view gets the mouse at the edge.
            int treeDowns = 0;
            sample.TreeView.MouseDown += (s, e) => treeDowns++;
            p = SurfacePoint(sample.TreeView, new Point(sample.TreeView.ClientSize.Width - 2, sample.TreeView.Nodes[1].Bounds.Y + 4));
            WindowOf(sample.Form).Click(p.X, p.Y);
            DoEvents();
            Assert.Equal(1, treeDowns);
            Assert.Equal(0, VBar(sample.TreeView).Value);
        }
    }

    [Fact]
    public void ChangingTheMode_AtRunTime_LaysOutAllWindows()
    {
        Sample sample = new();
        using (sample.Form)
        {
            Size panel = sample.Panel.ClientSize;
            Size text = sample.TextBox.ClientSize;
            Size list = sample.ListBox.ClientSize;
            Size tree = sample.TreeView.ClientSize;
            int grid = sample.Grid.LayoutInfo.Data.Width;
            Assert.Equal(Classic, GridVBar(sample.Grid).Width);

            Application.ScrollBarMode = ScrollBarMode.Overlay;
            DoEvents();
            Assert.Equal(panel.Width + Classic, sample.Panel.ClientSize.Width);
            Assert.Equal(text.Width + Classic, sample.TextBox.ClientSize.Width);
            Assert.Equal(list.Width + Classic, sample.ListBox.ClientSize.Width);
            Assert.Equal(tree.Width + Classic, sample.TreeView.ClientSize.Width);
            Assert.Equal(grid + Classic, sample.Grid.LayoutInfo.Data.Width);
            Assert.Equal(0, GridVBar(sample.Grid).Width);
            Assert.True(VBar(sample.Panel).IsOverlayVisible, "the resize flashes the indicators");

            Application.ScrollBarMode = ScrollBarMode.Classic;
            DoEvents();
            Assert.Equal(panel, sample.Panel.ClientSize);
            Assert.Equal(text, sample.TextBox.ClientSize);
            Assert.Equal(list, sample.ListBox.ClientSize);
            Assert.Equal(tree, sample.TreeView.ClientSize);
            Assert.Equal(grid, sample.Grid.LayoutInfo.Data.Width);
            Assert.Equal(Classic, GridVBar(sample.Grid).Width);
            Assert.False(VBar(sample.Panel).IsOverlayVisible);
        }
    }

    [Fact]
    public void Overlay_StandaloneScrollBars_StayClassic()
    {
        Application.ScrollBarMode = ScrollBarMode.Overlay;
        using Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ClientSize = new Size(200, 200) };
        VScrollBar bar = new() { Bounds = new Rectangle(10, 10, Classic, 150) };
        int scrolls = 0;
        bar.Scroll += (s, e) => scrolls++;
        form.Controls.Add(bar);
        form.Show();
        DoEvents();
        WindowOf(form).Click(18, 10 + 150 - 5);
        DoEvents();
        Assert.Equal(1, bar.Value);
        Assert.True(scrolls > 0);
    }

    [Theory]
    [InlineData("react-light")]
    [InlineData("windows11-dark")]
    public void Snapshot_OverlayIndicators(string theme)
    {
        Application.SetTheme(theme);
        Application.ScrollBarMode = ScrollBarMode.Overlay;
        int hold = NTScrollBar.OverlayHoldTime;
        NTScrollBar.OverlayHoldTime = 60000;
        try
        {
            Sample sample = new();
            using (sample.Form)
            {
                sample.Panel.AutoScrollPosition = new Point(0, 60);
                sample.TextBox.Select(sample.TextBox.Text.Length / 2, 0);
                sample.TextBox.ScrollToCaret();
                sample.ListBox.TopIndex = 20;
                sample.TreeView.TopNode = sample.TreeView.Nodes[3];
                sample.Grid.FirstDisplayedScrollingRowIndex = 25;
                DoEvents();
                foreach (Control control in new Control[] { sample.Panel, sample.TextBox, sample.ListBox, sample.TreeView, sample.Grid })
                {
                    Assert.True(VBar(control).IsOverlayVisible);
                }

                Snapshot(sample.Form, $"overlay-scrollbars-{theme}");
            }
        }
        finally
        {
            NTScrollBar.OverlayHoldTime = hold;
        }
    }
}
