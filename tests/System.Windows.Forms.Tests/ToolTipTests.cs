// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

public class ToolTipTests : HeadlessTest
{
    private static void Wait(int milliseconds)
    {
        Thread.Sleep(milliseconds);
        DoEvents();
    }

    private static (Form Form, Panel Tool) CreateForm()
    {
        Form form = new() { ClientSize = new Size(300, 200), FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new Point(100, 100) };
        Panel tool = new() { Bounds = new Rectangle(20, 20, 100, 40), BackColor = Color.LightBlue };
        form.Controls.Add(tool);
        form.Show();
        DoEvents();
        return (form, tool);
    }

    [Fact]
    public void MouseTip_ShowsAfterDelay_AndHidesOnLeave()
    {
        (Form form, Panel tool) = CreateForm();
        using (form)
        using (ToolTip toolTip = new() { InitialDelay = 60 })
        {
            toolTip.SetToolTip(tool, "Hello tooltip");
            Assert.Equal("Hello tooltip", toolTip.GetToolTip(tool));

            HeadlessWindow window = WindowOf(form);
            window.MouseMove(50, 30);
            DoEvents();
            Assert.Null(toolTip.NTCurrentTool);

            Wait(120);
            Control tip = toolTip.NTTipWindow!;
            Assert.True(tip.Visible);
            Assert.Equal(tool, toolTip.NTCurrentTool);

            HeadlessWindow tipWindow = WindowOf(tip);
            Assert.Equal(PlatformWindowKind.Tooltip, tipWindow.Options.Kind);
            Assert.Same(window, tipWindow.Options.Owner);
            Assert.True(tipWindow.Visible);
            Assert.False(tipWindow.Active);

            // Below the cursor (screen 150,130).
            Assert.Equal(150, tipWindow.Bounds.X);
            Assert.True(tipWindow.Bounds.Y > 130);
            Assert.True(tipWindow.Bounds.Width > 60);

            Bitmap surface = Snapshot(tip, "ToolTip_Standard");
            Assert.Equal(Color.FromArgb(0x76, 0x76, 0x76).ToArgb(), surface.GetPixel(0, 5).ToArgb()); // border
            Assert.Equal(Color.White.ToArgb(), surface.GetPixel(2, 2).ToArgb());

            // Leaving the tool hides the tip.
            window.MouseMove(200, 150);
            DoEvents();
            Assert.False(tip.Visible);
            Assert.False(tipWindow.Visible);
            Assert.Null(toolTip.NTCurrentTool);
        }
    }

    [Fact]
    public void MouseTip_HidesOnMouseDown_AndAutoPop()
    {
        (Form form, Panel tool) = CreateForm();
        using (form)
        using (ToolTip toolTip = new() { InitialDelay = 30 })
        {
            toolTip.SetToolTip(tool, "Tip");
            toolTip.AutoPopDelay = 100;
            HeadlessWindow window = WindowOf(form);
            window.MouseMove(50, 30);
            Wait(80);
            Assert.True(toolTip.NTTipWindow!.Visible);

            window.MouseDown(50, 30);
            window.MouseUp(50, 30);
            DoEvents();
            Assert.False(toolTip.NTTipWindow.Visible);

            // Not shown again until the mouse leaves the tool.
            window.MouseMove(52, 31);
            Wait(80);
            Assert.False(toolTip.NTTipWindow.Visible);

            window.MouseMove(200, 150);
            window.MouseMove(50, 30);
            Wait(80);
            Assert.True(toolTip.NTTipWindow.Visible);

            // AutoPop hides it.
            Wait(150);
            Assert.False(toolTip.NTTipWindow.Visible);
        }
    }

    [Fact]
    public void Show_AtPoint_WithBalloonTitleAndIcon_ThenHide()
    {
        (Form form, Panel tool) = CreateForm();
        using (form)
        using (ToolTip toolTip = new() { IsBalloon = true, ToolTipTitle = "Title", ToolTipIcon = ToolTipIcon.Info })
        {
            int popups = 0;
            toolTip.Popup += (s, e) =>
            {
                popups++;
                Assert.Same(tool, e.AssociatedControl);
                Assert.True(e.IsBalloon);
            };

            toolTip.Show("A balloon tooltip\nwith two lines", tool, new Point(30, 30));
            DoEvents();
            Control tip = toolTip.NTTipWindow!;
            Assert.True(tip.Visible);
            Assert.Equal(1, popups);

            // The stem tip is at the point (tool at 120,120 on screen).
            HeadlessWindow tipWindow = WindowOf(tip);
            Assert.Equal(150, tipWindow.Bounds.Y);
            Bitmap surface = Snapshot(tip, "ToolTip_Balloon");
            Assert.Equal(0, surface.GetPixel(0, 0).A); // transparent outside the balloon

            toolTip.Hide(tool);
            DoEvents();
            Assert.False(tip.Visible);
            Assert.Equal(string.Empty, toolTip.GetToolTip(tool)); // non-auto tips are removed when popped
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Show_Balloon_WithSquareCorners(bool nearScreenBottom)
    {
        // The balloon of the classic theme has a corner radius of 0: showing it threw an ArgumentException.
        Application.SetTheme("classic");
        try
        {
            (Form form, Panel tool) = CreateForm();
            using (form)
            using (ToolTip toolTip = new() { IsBalloon = true, ToolTipTitle = "Title", ToolTipIcon = ToolTipIcon.Info })
            {
                if (nearScreenBottom)
                {
                    // No room below the point: the stem is at the bottom of the balloon.
                    form.Top = Screen.PrimaryScreen!.WorkingArea.Bottom - 60;
                    DoEvents();
                }

                Point point = new(30, 30);
                int y = tool.PointToScreen(point).Y;
                toolTip.Show("A balloon tooltip\nwith two lines", tool, point);
                DoEvents();
                Control tip = toolTip.NTTipWindow!;
                Assert.True(tip.Visible);
                Rectangle bounds = WindowOf(tip).Bounds;
                Assert.Equal(y, nearScreenBottom ? bounds.Bottom : bounds.Y);

                // Square corners on the side without the stem, transparent beside the stem.
                Bitmap surface = Snapshot(tip, nearScreenBottom ? "ToolTip_Balloon_Classic_Above" : "ToolTip_Balloon_Classic");
                int square = nearScreenBottom ? 0 : surface.Height - 1;
                Assert.Equal(255, surface.GetPixel(0, square).A);
                Assert.Equal(255, surface.GetPixel(surface.Width - 1, square).A);
                Assert.Equal(0, surface.GetPixel(0, surface.Height - 1 - square).A);
            }
        }
        finally
        {
            Application.ResetTheme();
        }
    }

    [Fact]
    public void Show_WithDuration_HidesItself_AndPopupCancel()
    {
        (Form form, Panel tool) = CreateForm();
        using (form)
        using (ToolTip toolTip = new())
        {
            toolTip.Show("Timed", tool, 10, 10, 60);
            DoEvents();
            Assert.True(toolTip.NTTipWindow!.Visible);
            Wait(150);
            Assert.False(toolTip.NTTipWindow.Visible);

            toolTip.Popup += (s, e) => e.Cancel = true;
            toolTip.Show("Cancelled", tool, 10, 10);
            DoEvents();
            Assert.False(toolTip.NTTipWindow.Visible);
        }
    }

    [Fact]
    public void OwnerDraw_RaisesDraw()
    {
        (Form form, Panel tool) = CreateForm();
        using (form)
        using (ToolTip toolTip = new() { OwnerDraw = true })
        {
            string? drawn = null;
            toolTip.Draw += (s, e) =>
            {
                drawn = e.ToolTipText;
                e.Graphics.Clear(Color.Red);
            };

            toolTip.Show("Owner drawn", tool, 0, 0);
            Bitmap surface = Snapshot(toolTip.NTTipWindow!, "ToolTip_OwnerDraw");
            Assert.Equal("Owner drawn", drawn);
            Assert.Equal(Color.Red.ToArgb(), surface.GetPixel(3, 3).ToArgb());
        }
    }

    [Fact]
    public void DisabledControl_StillShowsItsTip()
    {
        (Form form, Panel tool) = CreateForm();
        using (form)
        using (ToolTip toolTip = new() { InitialDelay = 20 })
        {
            tool.Enabled = false;
            toolTip.SetToolTip(tool, "Disabled");
            WindowOf(form).MouseMove(40, 40);
            Wait(80);
            Assert.True(toolTip.NTTipWindow!.Visible);
        }
    }

    [Fact]
    public void UpDownBase_ForwardsTheCaptionToTheEditAndTheButtons_MouseTipOverTheEdit()
    {
        using Form form = new() { ClientSize = new Size(300, 200), FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new Point(100, 100) };
        NumericUpDown upDown = new() { Location = new Point(20, 20), Width = 100 };
        form.Controls.Add(upDown);
        form.Show();
        DoEvents();
        using ToolTip toolTip = new() { InitialDelay = 30 };

        toolTip.SetToolTip(upDown, "Quantity");
        Assert.Equal("Quantity", toolTip.GetToolTip(upDown._upDownEdit));
        Assert.Equal("Quantity", toolTip.GetToolTip(upDown._upDownButtons));

        toolTip.SetToolTip(upDown, "Amount");
        Assert.Equal("Amount", toolTip.GetToolTip(upDown._upDownEdit));

        WindowOf(form).MouseMove(40, 30);
        Wait(80);
        Assert.Same(upDown._upDownEdit, toolTip.NTCurrentTool);

        toolTip.SetToolTip(upDown, null);
        Assert.Equal(string.Empty, toolTip.GetToolTip(upDown._upDownEdit));
        Assert.Equal(string.Empty, toolTip.GetToolTip(upDown._upDownButtons));
    }

    [Fact]
    public void SplitContainer_ToolRectangle_IsTheSplitter()
    {
        using Form form = new() { ClientSize = new Size(300, 200), FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new Point(100, 100) };
        SplitContainer split = new() { Bounds = new Rectangle(10, 10, 280, 180), SplitterDistance = 100 };
        form.Controls.Add(split);
        form.Show();
        DoEvents();

        Rectangle splitter = split.SplitterRectangle;
        Point origin = split.PointToScreen(Point.Empty);
        Assert.Equal(new Rectangle(origin.X + splitter.X, origin.Y + splitter.Y, splitter.Width, splitter.Height), split.GetToolNativeScreenRectangle());
    }
}
