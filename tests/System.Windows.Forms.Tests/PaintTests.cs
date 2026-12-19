// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

public class PaintTests : HeadlessTest
{
    private sealed class Box : Control
    {
        public int PaintCount;

        protected override void OnPaint(PaintEventArgs e)
        {
            PaintCount++;
            base.OnPaint(e);
        }
    }

    [Fact]
    public void ChildControls_PaintTheirBackground_AtTheirLocation()
    {
        using Form form = new() { ClientSize = new Size(200, 120), FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual };
        Panel red = new() { BackColor = Color.Red, Bounds = new Rectangle(10, 10, 50, 40) };
        Panel blue = new() { BackColor = Color.Blue, Bounds = new Rectangle(100, 20, 60, 60), BorderStyle = BorderStyle.FixedSingle };
        form.Controls.Add(red);
        form.Controls.Add(blue);
        form.Show();

        Bitmap surface = Snapshot(form, "Paint_Children");
        Assert.Equal(Color.Red.ToArgb(), surface.GetPixel(20, 20).ToArgb());
        Assert.Equal(Color.Blue.ToArgb(), surface.GetPixel(130, 50).ToArgb());

        // Default BackColor (SystemColors.Control) is painted with the Windows 10 palette.
        Assert.Equal(Color.FromArgb(0xF0, 0xF0, 0xF0).ToArgb(), surface.GetPixel(190, 110).ToArgb());
    }

    [Fact]
    public void ZOrder_FirstControlIsOnTop()
    {
        using Form form = new() { ClientSize = new Size(100, 100), FormBorderStyle = FormBorderStyle.None };
        Panel top = new() { BackColor = Color.Green, Bounds = new Rectangle(0, 0, 50, 50) };
        Panel bottom = new() { BackColor = Color.Black, Bounds = new Rectangle(25, 25, 50, 50) };
        form.Controls.Add(top);
        form.Controls.Add(bottom);
        form.Show();

        Bitmap surface = Snapshot(form, "Paint_ZOrder");
        Assert.Equal(Color.Green.ToArgb(), surface.GetPixel(40, 40).ToArgb());

        bottom.BringToFront();
        surface = Snapshot(form, "Paint_ZOrder2");
        Assert.Equal(Color.Black.ToArgb(), surface.GetPixel(40, 40).ToArgb());
    }

    [Fact]
    public void Invalidate_RepaintsOnlyWhenNeeded()
    {
        using Form form = new() { FormBorderStyle = FormBorderStyle.None };
        Box box = new() { Bounds = new Rectangle(0, 0, 30, 30) };
        form.Controls.Add(box);
        form.Show();
        DoEvents();
        int count = box.PaintCount;
        Assert.True(count > 0);

        DoEvents();
        Assert.Equal(count, box.PaintCount);

        box.Invalidate();
        DoEvents();
        Assert.Equal(count + 1, box.PaintCount);
    }

    [Fact]
    public void Dock_FillsTheClientArea()
    {
        using Form form = new() { ClientSize = new Size(200, 100) };
        Panel top = new() { Dock = DockStyle.Top, Height = 20 };
        Panel fill = new() { Dock = DockStyle.Fill };
        form.Controls.Add(fill);
        form.Controls.Add(top);
        form.Show();

        Assert.Equal(new Rectangle(0, 0, 200, 20), top.Bounds);
        Assert.Equal(new Rectangle(0, 20, 200, 80), fill.Bounds);

        form.ClientSize = new Size(300, 150);
        Assert.Equal(new Rectangle(0, 20, 300, 130), fill.Bounds);
    }
}
