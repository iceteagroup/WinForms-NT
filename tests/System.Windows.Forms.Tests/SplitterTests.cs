// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

public class SplitterTests : HeadlessTest
{
    private static Form CreateForm(int width = 300, int height = 200)
        => new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(width, height), StartPosition = FormStartPosition.Manual, BackColor = Color.White };

    [Fact]
    public void Splitter_DraggingResizesTheTarget()
    {
        using Form form = CreateForm();
        Panel fill = new() { Dock = DockStyle.Fill, BackColor = Color.LightBlue };
        Splitter splitter = new() { Dock = DockStyle.Left, BackColor = Color.Gray };
        Panel left = new() { Dock = DockStyle.Left, Width = 100, BackColor = Color.LightGreen };
        form.Controls.AddRange([fill, splitter, left]);
        form.Show();
        DoEvents();

        Assert.Equal(new Rectangle(100, 0, 3, 200), splitter.Bounds);
        Assert.Equal(Cursors.VSplit, splitter.Cursor);

        List<string> log = [];
        splitter.SplitterMoving += (s, e) => log.Add($"moving {e.SplitX}");
        splitter.SplitterMoved += (s, e) => log.Add($"moved {e.SplitX}");

        WindowOf(form).MouseMove(101, 50);
        Assert.Same(Cursors.VSplit, Cursor.Current);
        WindowOf(form).MouseDown(101, 50);
        Color before = Color.LightBlue;
        WindowOf(form).MouseMove(151, 50);

        // The drag feedback is a halftone-inverted bar at the new position: every other pixel inverted.
        Bitmap surface = WindowOf(form).Surface!;
        Color p1 = surface.GetPixel(150, 60);
        Color p2 = surface.GetPixel(151, 60);
        Assert.NotEqual(p1.ToArgb(), p2.ToArgb());
        Assert.True(p1.ToArgb() == (before.ToArgb() ^ 0xFFFFFF) || p2.ToArgb() == (before.ToArgb() ^ 0xFFFFFF));
        Snapshot(form, "Splitter_Dragging");

        WindowOf(form).MouseUp(151, 50);
        DoEvents();
        Assert.Equal(150, left.Width);
        Assert.Equal(new Rectangle(150, 0, 3, 200), splitter.Bounds);
        Assert.Equal(153, fill.Left);
        Assert.Equal(150, splitter.SplitPosition);
        Assert.Contains("moving 150", log);

        // Like Windows Forms, SplitterMoved reports the middle of the target (Left + target width / 2).
        Assert.Equal("moved 225", log[^1]);

        // The feedback was erased.
        Bitmap after = Snapshot(form, "Splitter_AfterDrag");
        Assert.Equal(Color.LightBlue.ToArgb(), after.GetPixel(200, 60).ToArgb());
        Assert.Equal(Color.LightBlue.ToArgb(), after.GetPixel(201, 60).ToArgb());
    }

    [Fact]
    public void Splitter_RespectsMinSizeAndMinExtra()
    {
        using Form form = CreateForm();
        Panel fill = new() { Dock = DockStyle.Fill };
        Splitter splitter = new() { Dock = DockStyle.Top, MinSize = 30, MinExtra = 50 };
        Panel top = new() { Dock = DockStyle.Top, Height = 80 };
        form.Controls.AddRange([fill, splitter, top]);
        form.Show();
        DoEvents();
        Assert.Equal(Cursors.HSplit, splitter.Cursor);

        WindowOf(form).MouseDown(100, 81);
        WindowOf(form).MouseMove(100, 5);
        WindowOf(form).MouseUp(100, 5);
        DoEvents();
        Assert.Equal(30, top.Height);

        WindowOf(form).MouseDown(100, 31);
        WindowOf(form).MouseMove(100, 199);
        WindowOf(form).MouseUp(100, 199);
        DoEvents();

        // ClientHeight - other docked controls (the splitter) - MinExtra.
        Assert.Equal(200 - 3 - 50, top.Height);
    }

    [Fact]
    public void Splitter_BorderStyle_IsPaintedInTheNonClientArea()
    {
        using Form form = CreateForm(100, 100);
        Splitter splitter = new() { Dock = DockStyle.Left, Width = 8, BorderStyle = BorderStyle.FixedSingle };
        form.Controls.Add(splitter);
        form.Show();
        Assert.Equal(new Size(6, 98), splitter.ClientSize);
        Bitmap surface = Snapshot(form, "Splitter_Border");
        Assert.Equal(NTTheme.Resolve(SystemColors.WindowFrame).ToArgb(), surface.GetPixel(0, 50).ToArgb());
    }

    private static (Form Form, SplitContainer Split) CreateSplitContainer(Orientation orientation = Orientation.Vertical, int? distance = 50)
    {
        Form form = CreateForm();
        SplitContainer split = new() { Dock = DockStyle.Fill, Orientation = orientation };
        split.Panel1.BackColor = Color.LightGreen;
        split.Panel2.BackColor = Color.LightBlue;
        form.Controls.Add(split);
        form.Show();
        DoEvents();
        if (distance is int d)
        {
            split.SplitterDistance = d;
            DoEvents();
        }

        return (form, split);
    }

    [Fact]
    public void SplitContainer_Defaults()
    {
        (Form form, SplitContainer split) = CreateSplitContainer(distance: null);
        using (form)
        {
            // The default 150x100 container has its splitter at 50: the ratio is kept when it is resized.
            Assert.Equal(100, split.SplitterDistance);
            Assert.Equal(4, split.SplitterWidth);
            Assert.Equal(new Rectangle(0, 0, 100, 200), split.Panel1.Bounds);
            Assert.Equal(new Rectangle(104, 0, 196, 200), split.Panel2.Bounds);
            Assert.Equal(new Rectangle(100, 0, 4, 200), split.SplitterRectangle);
            Snapshot(form, "SplitContainer_Default");
        }
    }

    [Fact]
    public void SplitContainer_MouseDrag_MovesTheSplitter()
    {
        (Form form, SplitContainer split) = CreateSplitContainer();
        using (form)
        {
            List<string> log = [];
            split.SplitterMoving += (s, e) => log.Add($"moving {e.SplitX}");
            split.SplitterMoved += (s, e) => log.Add($"moved {e.SplitX}");

            WindowOf(form).MouseMove(52, 100);
            Assert.Same(Cursors.VSplit, Cursor.Current);
            WindowOf(form).MouseMove(150, 100);
            Assert.NotSame(Cursors.VSplit, Cursor.Current);

            WindowOf(form).MouseMove(52, 100);
            WindowOf(form).MouseDown(52, 100);
            WindowOf(form).MouseMove(102, 100);
            Assert.Same(Cursors.VSplit, Cursor.Current);
            Snapshot(form, "SplitContainer_Dragging");
            WindowOf(form).MouseUp(102, 100);
            DoEvents();

            Assert.Equal(100, split.SplitterDistance);
            Assert.Equal(100, split.Panel1.Width);
            Assert.Equal(104, split.Panel2.Left);
            Assert.Contains("moving 100", log);
            Assert.Equal("moved 100", log[^1]);

            Bitmap after = Snapshot(form, "SplitContainer_AfterDrag");
            Assert.Equal(Color.LightBlue.ToArgb(), after.GetPixel(105, 60).ToArgb());
            Assert.Equal(Color.LightBlue.ToArgb(), after.GetPixel(106, 60).ToArgb());
        }
    }

    [Fact]
    public void SplitContainer_Horizontal_Drag()
    {
        (Form form, SplitContainer split) = CreateSplitContainer(Orientation.Horizontal);
        using (form)
        {
            Assert.Equal(new Rectangle(0, 0, 300, 50), split.Panel1.Bounds);
            WindowOf(form).MouseMove(100, 52);
            Assert.Same(Cursors.HSplit, Cursor.Current);
            WindowOf(form).MouseDown(100, 52);
            WindowOf(form).MouseMove(100, 122);
            WindowOf(form).MouseUp(100, 122);
            DoEvents();
            Assert.Equal(120, split.SplitterDistance);
            Assert.Equal(120, split.Panel1.Height);
        }
    }

    [Fact]
    public void SplitContainer_Keyboard_MovesTheFocusedSplitter()
    {
        (Form form, SplitContainer split) = CreateSplitContainer();
        using (form)
        {
            split.SplitterIncrement = 10;
            WindowOf(form).Click(52, 100);
            Assert.True(split.Focused);

            WindowOf(form).KeyPress(Keys.Right);
            DoEvents();
            Assert.Equal(60, split.SplitterDistance);
            WindowOf(form).KeyPress(Keys.Right);
            WindowOf(form).KeyPress(Keys.Down);
            DoEvents();
            Assert.Equal(80, split.SplitterDistance);
            WindowOf(form).KeyPress(Keys.Left);
            DoEvents();
            Assert.Equal(70, split.SplitterDistance);

            // The focus rectangle is drawn on the splitter.
            Snapshot(form, "SplitContainer_Focused");
        }
    }

    [Fact]
    public void SplitContainer_CollapseAndFixedPanel()
    {
        (Form form, SplitContainer split) = CreateSplitContainer();
        using (form)
        {
            split.Panel1Collapsed = true;
            DoEvents();
            Assert.False(split.Panel1.Visible);
            Assert.Equal(new Rectangle(0, 0, 300, 200), split.Panel2.Bounds);

            split.Panel1Collapsed = false;
            split.Panel2Collapsed = true;
            DoEvents();
            Assert.Equal(new Rectangle(0, 0, 300, 200), split.Panel1.Bounds);
            split.Panel2Collapsed = false;

            split.FixedPanel = FixedPanel.Panel1;
            form.ClientSize = new Size(400, 200);
            DoEvents();
            Assert.Equal(50, split.SplitterDistance);

            split.FixedPanel = FixedPanel.Panel2;
            form.ClientSize = new Size(500, 200);
            DoEvents();
            Assert.Equal(150, split.SplitterDistance);
            Assert.Equal(346, split.Panel2.Width);

            split.FixedPanel = FixedPanel.None;
            form.ClientSize = new Size(240, 200);
            DoEvents();

            // The ratio was recorded when the distance was last set with FixedPanel.None (50 / 300).
            Assert.Equal(40, split.SplitterDistance);
        }
    }

    [Fact]
    public void SplitContainer_IsSplitterFixed_IgnoresDrag()
    {
        (Form form, SplitContainer split) = CreateSplitContainer();
        using (form)
        {
            split.IsSplitterFixed = true;
            WindowOf(form).MouseMove(52, 100);
            Assert.NotSame(Cursors.VSplit, Cursor.Current);
            WindowOf(form).MouseDown(52, 100);
            WindowOf(form).MouseMove(102, 100);
            WindowOf(form).MouseUp(102, 100);
            Assert.Equal(50, split.SplitterDistance);
        }
    }

    [Fact]
    public void Panel2MinSize_OfHorizontalSplitContainer_IsComparedWithTheHeightOfPanel2()
    {
        using Form form = new() { ClientSize = new Size(200, 500) };
        SplitContainer split = new() { Orientation = Orientation.Horizontal, Dock = DockStyle.Fill };
        form.Controls.Add(split);
        form.Show();
        DoEvents();
        split.SplitterDistance = 200;
        int panel2Height = split.Panel2.Height;
        Assert.True(panel2Height > split.Panel2.Width);

        // Higher than Panel2 is wide, but Panel2 is high enough.
        split.Panel2MinSize = panel2Height - 10;
        Assert.Equal(200, split.SplitterDistance);

        split.Panel2MinSize = panel2Height + 50;
        Assert.True(split.Panel2.Height >= panel2Height + 50, split.Panel2.Size.ToString());
    }
}
