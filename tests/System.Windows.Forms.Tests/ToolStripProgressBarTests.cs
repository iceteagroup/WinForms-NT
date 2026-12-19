// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

public class ToolStripProgressBarTests : HeadlessTest
{
    [Fact]
    public void ProgressBarItem_HostsAProgressBar_AndPaintsTheValue()
    {
        using Form form = new() { ClientSize = new Size(320, 80), FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual };
        StatusStrip status = new();
        ToolStripProgressBar progress = new() { Minimum = 0, Maximum = 100, Value = 60, Size = new Size(150, 16) };
        status.Items.Add(new ToolStripStatusLabel("Loading"));
        status.Items.Add(progress);
        form.Controls.Add(status);
        form.Show();

        Assert.IsAssignableFrom<ProgressBar>(progress.ProgressBar);
        Assert.Equal(60, progress.ProgressBar.Value);
        progress.Increment(15);
        Assert.Equal(75, progress.Value);

        Bitmap surface = Snapshot(form, "ToolStripProgressBar");

        // The filled part uses the theme's progress fill (green in windows11-light).
        Rectangle bounds = progress.Bounds;
        Point fill = new(status.Left + bounds.Left + 10, status.Top + bounds.Top + bounds.Height / 2);
        Color color = surface.GetPixel(fill.X, fill.Y);
        Assert.True(color.G > color.R && color.G > color.B, $"Fill color: {color}");
    }
}
