// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

public class LayoutPanelTests : HeadlessTest
{
    private static Form CreateForm(int width = 300, int height = 200)
        => new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(width, height), StartPosition = FormStartPosition.Manual, BackColor = Color.White };

    private static TableLayoutPanel CreateTable(TableLayoutPanelCellBorderStyle border = TableLayoutPanelCellBorderStyle.None)
    {
        TableLayoutPanel table = new()
        {
            Bounds = new Rectangle(0, 0, 200, 100),
            ColumnCount = 2,
            RowCount = 2,
            CellBorderStyle = border,
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 50));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        return table;
    }

    /// <summary>
    ///  A user control in a form with another font than the designer's (dotnet/winforms#3007): the form scales the user
    ///  control, whose children were scaled in its constructor. They must follow its new size by their anchors.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnchoredInAUserControl_FollowsTheScalingOfTheForm(bool inPanel)
    {
        using Form form = new();
        form.SuspendLayout();
        AnchorUserControl userControl = new(inPanel) { Location = new Point(12, 12), Size = new Size(250, 200) };
        form.AutoScaleDimensions = new SizeF(6, 13);
        form.AutoScaleMode = AutoScaleMode.Font;
        form.ClientSize = new Size(400, 300);
        form.Controls.Add(userControl);
        form.ResumeLayout(false);
        form.Show();
        DoEvents();

        Assert.True(userControl.Width > 250, $"{userControl.Size} was not scaled");
        Assert.Equal(userControl.ClientSize, userControl.Filling.Size);
        Assert.Equal(userControl.Width, userControl.Corner.Right, tolerance: 1);
        Assert.Equal(userControl.Height, userControl.Corner.Bottom, tolerance: 1);
    }

    private sealed class AnchorUserControl : UserControl
    {
        internal Panel Filling { get; } = new() { Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right | AnchorStyles.Bottom, Size = new Size(250, 200) };
        internal Panel Corner { get; } = new() { Anchor = AnchorStyles.Right | AnchorStyles.Bottom, Bounds = new Rectangle(200, 160, 50, 40) };

        internal AnchorUserControl(bool inPanel)
        {
            SuspendLayout();
            AutoScaleDimensions = new SizeF(6, 13);
            AutoScaleMode = AutoScaleMode.Font;
            Size = new Size(250, 200);
            (inPanel ? Filling : (Control)this).Controls.Add(Corner);
            Controls.Add(Filling);
            ResumeLayout(false);
        }
    }

    [Fact]
    public void TableLayoutPanel_AbsoluteAndPercentStyles()
    {
        using Form form = CreateForm();
        TableLayoutPanel table = CreateTable();
        Panel a = new() { Dock = DockStyle.Fill, BackColor = Color.Red };
        Panel b = new() { Dock = DockStyle.Fill, BackColor = Color.Blue };
        Panel c = new() { Size = new Size(20, 10), BackColor = Color.Green };
        table.Controls.Add(a, 0, 0);
        table.Controls.Add(b, 1, 1);
        table.Controls.Add(c, 1, 0);
        form.Controls.Add(table);
        form.Show();
        DoEvents();

        // Cells minus the default margins (3).
        Assert.Equal(new Rectangle(3, 3, 44, 24), a.Bounds);
        Assert.Equal(new Rectangle(53, 33, 144, 64), b.Bounds);

        // Anchored top-left: keeps its size at the top-left of the cell.
        Assert.Equal(new Rectangle(53, 3, 20, 10), c.Bounds);
        Assert.Equal(new TableLayoutPanelCellPosition(1, 0), table.GetPositionFromControl(c));
        Assert.Equal([50, 150], table.GetColumnWidths());
        Assert.Equal([30, 70], table.GetRowHeights());

        // Percent columns share the remaining space.
        table.ColumnCount = 3;
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        DoEvents();
        Assert.Equal([50, 75, 75], table.GetColumnWidths());
        Snapshot(form, "TableLayoutPanel_Styles");
    }

    [Fact]
    public void TableLayoutPanel_SpansAndAnchors()
    {
        using Form form = CreateForm();
        TableLayoutPanel table = new() { Bounds = new Rectangle(0, 0, 200, 100), ColumnCount = 2, RowCount = 2 };
        for (int i = 0; i < 2; i++)
        {
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        }

        Panel wide = new() { Dock = DockStyle.Fill };
        Panel right = new() { Size = new Size(20, 10), Anchor = AnchorStyles.Right | AnchorStyles.Bottom, Margin = Padding.Empty };
        Panel center = new() { Size = new Size(20, 10), Anchor = AnchorStyles.None, Margin = Padding.Empty };
        table.Controls.Add(wide, 0, 0);
        table.SetColumnSpan(wide, 2);
        table.Controls.Add(right, 0, 1);
        table.Controls.Add(center, 1, 1);
        form.Controls.Add(table);
        form.Show();
        DoEvents();

        Assert.Equal(new Rectangle(3, 3, 194, 44), wide.Bounds);
        Assert.Equal(new Rectangle(80, 90, 20, 10), right.Bounds);
        Assert.Equal(new Rectangle(140, 70, 20, 10), center.Bounds);

        table.SetRowSpan(center, 1);
        table.SetColumnSpan(wide, 1);
        DoEvents();
        Assert.Equal(new Rectangle(3, 3, 94, 44), wide.Bounds);
    }

    [Fact]
    public void TableLayoutPanel_GrowStyle()
    {
        using TableLayoutPanel rows = new() { ColumnCount = 2, RowCount = 1, GrowStyle = TableLayoutPanelGrowStyle.AddRows };
        for (int i = 0; i < 5; i++)
        {
            rows.Controls.Add(new Panel());
        }

        rows.PerformLayout();
        Assert.Equal(new TableLayoutPanelCellPosition(0, 2), rows.GetPositionFromControl(rows.Controls[4]));
        Assert.Equal(3, rows.GetRowHeights().Length);

        using TableLayoutPanel columns = new() { ColumnCount = 1, RowCount = 2, GrowStyle = TableLayoutPanelGrowStyle.AddColumns };
        for (int i = 0; i < 5; i++)
        {
            columns.Controls.Add(new Panel());
        }

        columns.PerformLayout();
        Assert.Equal(new TableLayoutPanelCellPosition(1, 1), columns.GetPositionFromControl(columns.Controls[4]));
        Assert.Equal(3, columns.GetColumnWidths().Length);

        using TableLayoutPanel fixedSize = new() { ColumnCount = 1, RowCount = 1, GrowStyle = TableLayoutPanelGrowStyle.FixedSize };
        fixedSize.Controls.Add(new Panel());
        Assert.Throws<ArgumentException>(() => fixedSize.Controls.Add(new Panel()));
    }

    [Fact]
    public void TableLayoutPanel_AutoSize_GrowsWithTheContent()
    {
        using Form form = CreateForm();
        TableLayoutPanel table = new()
        {
            Location = new Point(10, 10),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(new Panel { Size = new Size(40, 20) }, 0, 0);
        table.Controls.Add(new Panel { Size = new Size(60, 30) }, 1, 0);
        form.Controls.Add(table);
        form.Show();
        DoEvents();

        Assert.Equal(new Size(40 + 6 + 60 + 6, 30 + 6), table.Size);
        Assert.Equal([46, 66], table.GetColumnWidths());
    }

    [Fact]
    public void TableLayoutPanel_CellBorders_AndCellPaint()
    {
        using Form form = CreateForm();
        TableLayoutPanel table = CreateTable(TableLayoutPanelCellBorderStyle.Single);
        Panel a = new() { Dock = DockStyle.Fill, BackColor = Color.Red };
        table.Controls.Add(a, 0, 0);
        List<(int Column, int Row, Rectangle Bounds)> cells = [];
        table.CellPaint += (s, e) =>
        {
            cells.Add((e.Column, e.Row, e.CellBounds));
            if (e.Column == 1 && e.Row == 1)
            {
                e.Graphics.FillRectangle(Brushes.Yellow, e.CellBounds);
            }
        };

        form.Controls.Add(table);
        form.Show();
        Bitmap s = Snapshot(form, "TableLayoutPanel_CellBorder");

        // A single border takes one pixel around and between the cells.
        Assert.Equal(new Rectangle(4, 4, 44, 24), a.Bounds);
        Assert.Equal(4, cells.Count);
        Assert.Contains((0, 0, new Rectangle(1, 1, 50, 30)), cells);
        Assert.Contains((1, 1, new Rectangle(52, 32, 147, 67)), cells);

        int border = NTTheme.Resolve(SystemColors.ControlDark).ToArgb();
        Assert.Equal(border, s.GetPixel(0, 50).ToArgb());
        Assert.Equal(border, s.GetPixel(51, 50).ToArgb());
        Assert.Equal(border, s.GetPixel(100, 31).ToArgb());
        Assert.Equal(border, s.GetPixel(199, 50).ToArgb());
        Assert.Equal(Color.Yellow.ToArgb(), s.GetPixel(100, 60).ToArgb());

        foreach (TableLayoutPanelCellBorderStyle style in Enum.GetValues<TableLayoutPanelCellBorderStyle>())
        {
            table.CellBorderStyle = style;
            Snapshot(form, $"TableLayoutPanel_CellBorder_{style}");
        }
    }

    [Fact]
    public void FlowLayoutPanel_WrapsAndBreaks()
    {
        using Form form = CreateForm();
        FlowLayoutPanel flow = new() { Bounds = new Rectangle(0, 0, 100, 200) };
        Panel[] panels = [.. Enumerable.Range(0, 4).Select(i => new Panel { Size = new Size(40, 20) })];
        flow.Controls.AddRange(panels);
        form.Controls.Add(flow);
        form.Show();
        DoEvents();

        // 3 + 40 + 3 + 3 + 40 + 3 = 92 <= 100: two per row.
        Assert.Equal(new Point(3, 3), panels[0].Location);
        Assert.Equal(new Point(49, 3), panels[1].Location);
        Assert.Equal(new Point(3, 29), panels[2].Location);
        Assert.Equal(new Point(49, 29), panels[3].Location);

        flow.SetFlowBreak(panels[0], true);
        DoEvents();
        Assert.Equal(new Point(3, 29), panels[1].Location);
        Assert.Equal(new Point(49, 29), panels[2].Location);
        Assert.Equal(new Point(3, 55), panels[3].Location);
        flow.SetFlowBreak(panels[0], false);

        flow.WrapContents = false;
        DoEvents();
        Assert.Equal(new Point(141, 3), panels[3].Location);

        flow.WrapContents = true;
        flow.FlowDirection = FlowDirection.TopDown;
        flow.Height = 60;
        DoEvents();
        Assert.Equal(new Point(3, 3), panels[0].Location);
        Assert.Equal(new Point(3, 29), panels[1].Location);
        Assert.Equal(new Point(49, 3), panels[2].Location);

        flow.FlowDirection = FlowDirection.RightToLeft;
        flow.Height = 200;
        DoEvents();
        Assert.Equal(new Point(100 - 43, 3), panels[0].Location);

        flow.FlowDirection = FlowDirection.BottomUp;
        DoEvents();
        Assert.Equal(new Point(3, 200 - 23), panels[0].Location);
        Snapshot(form, "FlowLayoutPanel");
    }

    [Fact]
    public void FlowLayoutPanel_AutoSize()
    {
        using Form form = CreateForm();
        FlowLayoutPanel flow = new() { Location = new Point(5, 5), AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        flow.Controls.Add(new Panel { Size = new Size(40, 20) });
        flow.Controls.Add(new Panel { Size = new Size(30, 50) });
        form.Controls.Add(flow);
        form.Show();
        DoEvents();

        Assert.Equal(new Size(46 + 36, 56), flow.Size);
    }

    [Fact]
    public void FlowLayoutPanel_AutoScroll_HidesTheScrollBarWhenItGrowsToFitItsContent()
    {
        // Narrow, the wrapping flow stacks its tiles in one tall column and needs a vertical scroll bar. Grown to fit
        // them in a few rows, the scroll range must follow: the layout of the old display rectangle (tall) was the one
        // the scroll bars were adjusted to, and the scroll bar stayed with a range of the one-column height.
        using Form form = CreateForm(900, 600);
        FlowLayoutPanel flow = new() { AutoScroll = true, WrapContents = true, Bounds = new Rectangle(0, 0, 80, 72) };
        for (int i = 0; i < 12; i++)
        {
            flow.Controls.Add(new Label { Size = new Size(90, 50), Margin = new Padding(6) });
        }

        form.Controls.Add(flow);
        form.Show();
        DoEvents();
        Assert.True(flow.VerticalScroll.Visible);

        flow.Size = new Size(672, 426);
        DoEvents();
        Assert.False(flow.VerticalScroll.Visible);
        Assert.False(flow.HorizontalScroll.Visible);
        Assert.Equal(flow.ClientSize, flow.DisplayRectangle.Size);
        Assert.Equal(6, flow.Controls[6].Left);
        Assert.True(flow.Controls[^1].Bottom < 426);
    }

    [Fact]
    public void DockedControls_InAContainerTooSmall_BeforeItIsShown_ThenLaidOutWhenShown()
    {
        // A panel of the default size (not shown yet) whose top and bottom docked bars take more than its height: the
        // right docked list gets a negative height, as in Windows Forms for a control without a window (a debug
        // assertion of DefaultLayout failed, which ends debug builds of applications). Shown in a large form, all fit.
        Panel panel = new();
        ListBox list = new() { Dock = DockStyle.Right, Width = 120, IntegralHeight = false };
        Panel bottom = new() { Dock = DockStyle.Bottom, Height = 70 };
        FlowLayoutPanel top = new() { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
        for (int i = 0; i < 8; i++)
        {
            top.Controls.Add(new Button { Text = "Button " + i, Size = new Size(90, 26) });
        }

        panel.Controls.Add(new Label { Dock = DockStyle.Fill });
        panel.Controls.Add(list);
        panel.Controls.Add(bottom);
        panel.Controls.Add(top);
        Assert.True(list.Height < 0);

        using Form form = CreateForm(900, 500);
        panel.Dock = DockStyle.Fill;
        form.Controls.Add(panel);
        form.Show();
        DoEvents();
        Assert.Equal(500 - top.Height - bottom.Height, list.Height);
        Assert.Equal(new Point(900 - 120, top.Height), list.Location);
    }

    [Theory]
    [InlineData(150, 300, 100)]
    [InlineData(50, 290, 55)]
    [InlineData(0, 290, 5)]
    public void AnchoredOnTwoSides_SqueezedToNothing_KeepsItsDistances(int near, int far, int small)
    {
        using Form form = new() { ClientSize = new Size(300, 300) };
        Control vertical = new() { Bounds = Rectangle.FromLTRB(10, near, 20, far), Anchor = AnchorStyles.Top | AnchorStyles.Bottom };
        Control horizontal = new() { Bounds = Rectangle.FromLTRB(near, 10, far, 20), Anchor = AnchorStyles.Left | AnchorStyles.Right };
        form.Controls.AddRange([vertical, horizontal]);
        form.Show();
        Rectangle verticalBounds = vertical.Bounds;
        Rectangle horizontalBounds = horizontal.Bounds;

        form.MinimumSize = new Size(1, 1);
        form.FormBorderStyle = FormBorderStyle.None;
        form.ClientSize = new Size(small, small);
        Assert.Equal(0, vertical.Height);
        Assert.Equal(0, horizontal.Width);

        // Another control makes the container look at the anchors again.
        form.Controls.Add(new Control());
        form.SuspendLayout();
        form.Controls.Add(new Control());
        form.ResumeLayout(performLayout: false);
        form.PerformLayout();

        form.ClientSize = new Size(300, 300);
        Assert.Equal(verticalBounds, vertical.Bounds);
        Assert.Equal(horizontalBounds, horizontal.Bounds);
    }
}
