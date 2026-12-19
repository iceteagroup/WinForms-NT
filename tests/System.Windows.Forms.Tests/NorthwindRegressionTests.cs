// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;

namespace System.Windows.Forms.Tests;

/// <summary>Bugs found while building the Northwind dashboard sample.</summary>
public class NorthwindRegressionTests : HeadlessTest
{
    [Fact]
    public void MapView_LowZoomWithoutTiles_PaintsQuickly()
    {
        using Form form = new() { ClientSize = new Size(600, 400), StartPosition = FormStartPosition.Manual };
        MapView map = new() { Dock = DockStyle.Fill, Zoom = 1 };
        form.Controls.Add(map);
        Stopwatch watch = Stopwatch.StartNew();
        form.Show();
        DoEvents();
        map.Zoom = 2;
        DoEvents();
        Assert.True(watch.ElapsedMilliseconds < 5000, $"Painting took {watch.ElapsedMilliseconds} ms.");
    }

    [Fact]
    public void DataGridView_ThemeChange_WhileShown_DoesNotThrow()
    {
        using Form form = new() { ClientSize = new Size(300, 200), StartPosition = FormStartPosition.Manual };
        DataGridView grid = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3 };
        form.Controls.Add(grid);
        form.Show();
        DoEvents();

        Application.SetTheme("windows11-dark");
        DoEvents();
        Application.SetTheme("classic");
        DoEvents();
        Application.ResetTheme();
        DoEvents();
    }

    [Fact]
    public void DataGridView_FillColumn_MinimumWidthAfterAutoSizeMode_InDesignerOrder()
    {
        using Form form = new() { ClientSize = new Size(300, 200), StartPosition = FormStartPosition.Manual };
        DataGridView grid = new();
        ((System.ComponentModel.ISupportInitialize)grid).BeginInit();
        form.SuspendLayout();
        DataGridViewTextBoxColumn column = new() { AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, HeaderText = "Name" };
        column.MinimumWidth = 120;
        grid.Columns.Add(column);
        grid.Dock = DockStyle.Fill;
        form.Controls.Add(grid);
        ((System.ComponentModel.ISupportInitialize)grid).EndInit();
        form.ResumeLayout(false);
        form.Show();
        DoEvents();

        Assert.True(column.Width >= 120);
    }
}
