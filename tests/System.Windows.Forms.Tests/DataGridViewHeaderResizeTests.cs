// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>Dragging the edges of the headers stops at their minimum size.</summary>
public class DataGridViewHeaderResizeTests : HeadlessTest
{
    [Theory]
    [InlineData(RightToLeft.No)]
    [InlineData(RightToLeft.Yes)]
    public void HeadersDraggedBelowTheirMinimum_StopThere(RightToLeft rightToLeft)
    {
        using Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(300, 200) };
        DataGridView grid = new() { Dock = DockStyle.Fill, RightToLeft = rightToLeft, BorderStyle = BorderStyle.None, ColumnHeadersHeight = 30, RowHeadersWidth = 40 };
        grid.Columns.Add("a", "a");
        grid.Rows.Add("x");
        form.Controls.Add(grid);
        form.Show();
        DoEvents();

        bool mirrored = rightToLeft == RightToLeft.Yes;
        Drag(form, new Point(mirrored ? 260 : 39, 15), new Point(mirrored ? 299 : 0, 15));
        Assert.Equal(4, grid.RowHeadersWidth);

        Drag(form, new Point(mirrored ? 240 : 60, 29), new Point(mirrored ? 240 : 60, 0));
        Assert.Equal(4, grid.ColumnHeadersHeight);

        // They can be dragged larger again.
        Drag(form, new Point(mirrored ? 240 : 60, 3), new Point(mirrored ? 240 : 60, 23));
        Assert.InRange(grid.ColumnHeadersHeight, 23, 25);
    }

    private static void Drag(Form form, Point from, Point to)
    {
        HeadlessWindow window = WindowOf(form);
        window.MouseMove(from.X, from.Y);
        window.MouseDown(from.X, from.Y);
        window.MouseMove(to.X, to.Y);
        window.MouseUp(to.X, to.Y);
        DoEvents();
    }
}
