// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.Tests;

/// <summary>
///  Touch pans and flings with scroll chaining (NTTopLevelWindow.TouchPan, shared by the Android, iOS and browser
///  backends) and the chained wheel of the browser backend (NTTopLevelWindow.ChainedMouseWheel): the pan target is the
///  innermost control that can scroll, each axis goes to the nearest control that can still scroll that way, controls
///  that scroll by lines move by the distance of the finger, and a control at its end passes the movement on.
/// </summary>
public class ScrollChainTests : HeadlessTest
{
    private static Form CreateForm(Size clientSize, params Control[] controls)
    {
        Form form = new()
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(0, 0),
            ClientSize = clientSize,
            BackColor = Color.White,
        };
        form.Controls.AddRange(controls);
        form.Show();
        DoEvents();
        return form;
    }

    // An AutoScroll page (300 wide, 1000 tall content) holding a list of 50 items, a horizontal strip and a short list.
    private static (Form Form, Panel Page, ListBox List, Panel Strip, ListBox Short) CreatePage()
    {
        Panel page = new() { Bounds = new Rectangle(0, 0, 300, 400), AutoScroll = true };
        ListBox list = new() { Bounds = new Rectangle(10, 10, 200, 100), IntegralHeight = false };
        for (int i = 0; i < 50; i++)
        {
            list.Items.Add($"Item {i}");
        }

        Panel strip = new() { Bounds = new Rectangle(10, 150, 200, 60), AutoScroll = true };
        strip.Controls.Add(new Label { Bounds = new Rectangle(0, 0, 900, 30) });
        ListBox shortList = new() { Bounds = new Rectangle(10, 250, 200, 100), IntegralHeight = false };
        shortList.Items.AddRange(["One", "Two"]);
        page.Controls.Add(list);
        page.Controls.Add(strip);
        page.Controls.Add(shortList);
        page.Controls.Add(new Label { Bounds = new Rectangle(0, 990, 10, 10) });
        Form form = CreateForm(new Size(300, 400), page);
        return (form, page, list, strip, shortList);
    }

    private static int PageY(Panel page) => -page.AutoScrollPosition.Y;

    [Fact]
    public void PanTarget_IsTheInnermostControlThatCanScroll()
    {
        (Form form, Panel page, ListBox list, Panel strip, ListBox shortList) = CreatePage();
        using (form)
        {
            NTTopLevelWindow window = form.NTOwnWindow!;
            Assert.Same(list, window.GetTouchPanTarget(new Point(50, 50)));
            Assert.Same(strip, window.GetTouchPanTarget(new Point(50, 170)));

            // A list too short to scroll is not a target: its parent is.
            Assert.False(shortList.NTTouchScrolls);
            Assert.Same(page, window.GetTouchPanTarget(new Point(50, 280)));

            Assert.True(list.NTCanScrollFurther(vertical: true, forward: true));
            Assert.False(list.NTCanScrollFurther(vertical: true, forward: false));
            Assert.False(list.NTCanScrollFurther(vertical: false, forward: true));
            Assert.False(strip.NTCanScrollFurther(vertical: true, forward: true));
            Assert.True(strip.NTCanScrollFurther(vertical: false, forward: true));
        }
    }

    [Fact]
    public void Pan_ScrollsAListByTheDistance_ThenChainsToThePageAtItsEnd()
    {
        (Form form, Panel page, ListBox list, _, _) = CreatePage();
        using (form)
        {
            NTTopLevelWindow window = form.NTOwnWindow!;
            int item = list.ItemHeight;
            Point at = new(50, 50);

            // A pan of five items, in small steps: five items, not one per step.
            for (int i = 0; i < 10; i++)
            {
                window.TouchPan(list, at, 0, -item / 2);
            }

            DoEvents();
            Assert.InRange(list.TopIndex, 4, 5);
            Assert.Equal(0, PageY(page));

            // A pan down at the top: the list cannot scroll up, the page is at the top too: nothing moves.
            list.TopIndex = 0;
            window.TouchPan(list, at, 0, 40);
            DoEvents();
            Assert.Equal(0, list.TopIndex);
            Assert.Equal(0, PageY(page));

            // Up to the end of the list; then the page scrolls.
            int max = list.Items.Count - (list.ClientSize.Height / item);
            for (int i = 0; i < 200 && list.TopIndex < max; i++)
            {
                window.TouchPan(list, at, 0, -20);
                Assert.Equal(0, PageY(page));
            }

            Assert.Equal(max, list.TopIndex);
            window.TouchPan(list, at, 0, -30);
            DoEvents();
            Assert.Equal(30, PageY(page));
            Assert.Equal(max, list.TopIndex);

            // Back down: the list scrolls back first (it can), the page stays.
            window.TouchPan(list, at, 0, 3 * item);
            DoEvents();
            Assert.Equal(max - 3, list.TopIndex);
            Assert.Equal(30, PageY(page));
        }
    }

    [Fact]
    public void Pan_PerAxis_AHorizontalStripPassesVerticalPansToThePage()
    {
        (Form form, Panel page, _, Panel strip, ListBox shortList) = CreatePage();
        using (form)
        {
            NTTopLevelWindow window = form.NTOwnWindow!;
            window.TouchPan(strip, new Point(50, 170), 0, -40);
            DoEvents();
            Assert.Equal(40, PageY(page));
            Assert.Equal(0, -strip.AutoScrollPosition.X);

            window.TouchPan(strip, new Point(50, 130), 60, 0);
            DoEvents();
            Assert.Equal(60, -strip.AutoScrollPosition.X);
            Assert.Equal(40, PageY(page));

            // The short list: the page target scrolls.
            Control target = window.GetTouchPanTarget(new Point(50, 240))!;
            Assert.Same(page, target);
            window.TouchPan(target, new Point(50, 240), 0, -25);
            DoEvents();
            Assert.Equal(65, PageY(page));
            Assert.Equal(0, shortList.TopIndex);
        }
    }

    [Fact]
    public void Pan_ChainsFromANestedPanelAndAMultilineTextBox()
    {
        Panel page = new() { Bounds = new Rectangle(0, 0, 300, 300), AutoScroll = true };
        Panel inner = new() { Bounds = new Rectangle(10, 10, 200, 100), AutoScroll = true };
        inner.Controls.Add(new Label { Bounds = new Rectangle(0, 0, 10, 250) });
        TextBox text = new() { Multiline = true, Bounds = new Rectangle(10, 120, 200, 80), Text = string.Join(Environment.NewLine, Enumerable.Range(0, 40)) };
        page.Controls.Add(inner);
        page.Controls.Add(text);
        page.Controls.Add(new Label { Bounds = new Rectangle(0, 790, 10, 10) });
        using Form form = CreateForm(new Size(300, 300), page);
        NTTopLevelWindow window = form.NTOwnWindow!;

        int innerMax = 250 - inner.ClientSize.Height;
        window.TouchPan(inner, new Point(50, 50), 0, -(innerMax + 20));
        DoEvents();
        Assert.Equal(innerMax, -inner.AutoScrollPosition.Y);
        Assert.Equal(0, PageY(page));
        window.TouchPan(inner, new Point(50, 50), 0, -20);
        DoEvents();
        Assert.Equal(20, PageY(page));

        page.AutoScrollPosition = Point.Empty;
        Assert.Same(text, window.GetTouchPanTarget(new Point(50, 150)));
        NTTextEngine engine = text.NTEngine;
        for (int i = 0; i < 100 && engine.VerticalScrollPosition < engine.VerticalScrollMaxPosition; i++)
        {
            window.TouchPan(text, new Point(50, 150), 0, -10);
            Assert.Equal(0, PageY(page));
        }

        Assert.Equal(engine.VerticalScrollMaxPosition, engine.VerticalScrollPosition);
        window.TouchPan(text, new Point(50, 150), 0, -15);
        DoEvents();
        Assert.Equal(15, PageY(page));
    }

    [Fact]
    public void Pan_ChainsFromADataGridViewAtItsEnd()
    {
        Panel page = new() { Bounds = new Rectangle(0, 0, 300, 300), AutoScroll = true };
        DataGridView grid = new() { Bounds = new Rectangle(10, 10, 250, 150), AllowUserToAddRows = false, RowHeadersVisible = false };
        grid.Columns.Add("a", "A");
        for (int i = 0; i < 40; i++)
        {
            grid.Rows.Add($"Row {i}");
        }

        page.Controls.Add(grid);
        page.Controls.Add(new Label { Bounds = new Rectangle(0, 790, 10, 10) });
        using Form form = CreateForm(new Size(300, 300), page);
        NTTopLevelWindow window = form.NTOwnWindow!;
        Assert.Same(grid, window.GetTouchPanTarget(new Point(50, 80)));
        for (int i = 0; i < 300 && grid.NTCanScrollFurther(vertical: true, forward: true) == true; i++)
        {
            window.TouchPan(grid, new Point(50, 80), 0, -20);
            Assert.Equal(0, PageY(page));
        }

        VScrollBar bar = grid.Controls.OfType<VScrollBar>().Single();
        Assert.False(grid.NTCanScrollFurther(vertical: true, forward: true), $"row {grid.FirstDisplayedScrollingRowIndex} bar {bar.Value}/{bar.Maximum}/{bar.LargeChange} visible {bar.Visible}");
        window.TouchPan(grid, new Point(50, 80), 0, -20);
        DoEvents();
        Assert.Equal(20, PageY(page));
    }

    [Fact]
    public void ChainedWheel_PassesTheWheelToThePageAtTheEndOfAList()
    {
        (Form form, Panel page, ListBox list, Panel strip, _) = CreatePage();
        using (form)
        {
            NTTopLevelWindow window = form.NTOwnWindow!;
            int max = list.Items.Count - (list.ClientSize.Height / list.ItemHeight);
            for (int i = 0; i < 100 && list.TopIndex < max; i++)
            {
                window.ChainedMouseWheel(new Point(50, 50), 0, -120);
                Assert.Equal(0, PageY(page));
            }

            Assert.Equal(max, list.TopIndex);
            window.ChainedMouseWheel(new Point(50, 50), 0, -120);
            DoEvents();
            Assert.Equal(120, PageY(page));

            // Over the strip: a vertical wheel scrolls the page, a horizontal one the strip.
            page.AutoScrollPosition = Point.Empty;
            window.ChainedMouseWheel(new Point(50, 170), 0, -50);
            Assert.Equal(50, PageY(page));
            Assert.Equal(0, -strip.AutoScrollPosition.X);
            window.ChainedMouseWheel(new Point(50, 120), 70, 0);
            Assert.Equal(70, -strip.AutoScrollPosition.X);
        }
    }

    [Fact]
    public void DesktopWheel_IsUnchanged_TheListAtItsEndKeepsTheWheel()
    {
        (Form form, Panel page, ListBox list, _, _) = CreatePage();
        using (form)
        {
            list.TopIndex = list.Items.Count;
            int top = list.TopIndex;
            ((Platform.IPlatformWindowSink)form.NTOwnWindow!).OnMouseWheel(new Point(50, 50), 0, -120);
            DoEvents();
            Assert.Equal(top, list.TopIndex);
            Assert.Equal(0, PageY(page));
        }
    }

    [Fact]
    public void CustomControlWithAWheelHandler_StillGetsTheWheel()
    {
        Panel page = new() { Bounds = new Rectangle(0, 0, 300, 300), AutoScroll = true };
        Control custom = new() { Bounds = new Rectangle(10, 10, 100, 100) };
        int deltas = 0;
        custom.MouseWheel += (s, e) =>
        {
            deltas += e.Delta;
            ((HandledMouseEventArgs)e).Handled = true;
        };
        page.Controls.Add(custom);
        page.Controls.Add(new Label { Bounds = new Rectangle(0, 790, 10, 10) });
        using Form form = CreateForm(new Size(300, 300), page);
        form.NTOwnWindow!.ChainedMouseWheel(new Point(50, 50), 0, -120);
        Assert.Equal(-120, deltas);
        Assert.Equal(0, PageY(page));
    }

    [Fact]
    public void HeatmapCalendar_WheelScrollsTheWeeksThenThePage_AVerticalSwipeScrollsThePage()
    {
        // A heat map narrower than its weeks on an AutoScroll page: the vertical wheel scrolls the weeks sideways and not
        // the page as well; at the end of the weeks it scrolls the page. A finger moves the weeks sideways, and a vertical
        // swipe over them scrolls the page.
        Panel page = new() { Bounds = new Rectangle(0, 0, 300, 400), AutoScroll = true };
        HeatmapCalendar calendar = new() { Bounds = new Rectangle(10, 10, 160, 160) };
        calendar.SetDateRange(new DateTime(2026, 1, 1), new DateTime(2026, 12, 31));
        page.Controls.Add(calendar);
        page.Controls.Add(new Label { Bounds = new Rectangle(0, 990, 10, 10) });
        using Form form = CreateForm(new Size(300, 400), page);
        NTTopLevelWindow window = form.NTOwnWindow!;
        Point over = new(80, 80);
        int origin = calendar.CellBounds(0).X;
        int ScrollX() => origin - calendar.CellBounds(0).X;

        window.ChainedMouseWheel(over, 0, -120);
        Assert.True(ScrollX() > 0);
        Assert.Equal(0, PageY(page));

        // Back to the start; then a notch up has nothing to scroll in the weeks or the page.
        window.ChainedMouseWheel(over, 0, 120);
        Assert.Equal(0, ScrollX());
        Assert.False(calendar.NTCanScrollFurther(vertical: true, forward: false));

        // To the end of the weeks, then the page.
        for (int i = 0; i < 200 && calendar.NTCanScrollFurther(vertical: true, forward: true) == true; i++)
        {
            window.ChainedMouseWheel(over, 0, -120);
        }

        Assert.Equal(0, PageY(page));
        int end = ScrollX();
        window.ChainedMouseWheel(over, 0, -120);
        Assert.Equal(end, ScrollX());
        Assert.True(PageY(page) > 0);

        // A finger: sideways it moves the weeks by its distance, vertically it scrolls the page.
        page.AutoScrollPosition = Point.Empty;
        DoEvents();
        window.TouchPan(calendar, over, -30, 0);
        Assert.Equal(end - 30, ScrollX());
        window.TouchPan(calendar, over, 0, -50);
        Assert.Equal(end - 30, ScrollX());
        Assert.Equal(50, PageY(page));
        DoEvents();
        Assert.False(NTTopLevelWindow.IsTouchMovement);
    }

    [Fact]
    public void Gantt_FingerMovesItByItsOwnPixels_AndTheEndPassesOn()
    {
        Panel page = new() { Bounds = new Rectangle(0, 0, 300, 300), AutoScroll = true };
        GanttView gantt = new() { Bounds = new Rectangle(0, 0, 260, 200), TimeScale = GanttTimeScale.Days, TaskListWidth = 120 };
        for (int i = 0; i < 20; i++)
        {
            gantt.Tasks.Add(new GanttTask { Id = $"t{i}", Text = $"Task {i}", Start = new DateTime(2026, 1, 1).AddDays(i), End = new DateTime(2026, 1, 3).AddDays(i) });
        }

        page.Controls.Add(gantt);
        page.Controls.Add(new Label { Bounds = new Rectangle(0, 990, 10, 10) });
        using Form form = CreateForm(new Size(300, 300), page);
        NTTopLevelWindow window = form.NTOwnWindow!;
        Point over = new(190, 120);

        window.TouchPan(gantt, over, 0, -30);
        window.TouchPan(gantt, over, 25, 0);
        Assert.Equal(new Point(25, 30), gantt.NTScrollArea!.Position);

        // The sideways wheel of a touchpad scrolls as Shift+wheel does.
        window.ChainedMouseWheel(over, 120, 0);
        Assert.Equal(new Point(25 + gantt.NTScrollArea.WheelX, 30), gantt.NTScrollArea.Position);
        Assert.Equal(0, PageY(page));

        // At its end the movement goes to the page.
        window.TouchPan(gantt, over, 0, -5000);
        Assert.Equal(gantt.NTScrollArea.Max.Y, gantt.NTScrollArea.Position.Y);
        window.ChainedMouseWheel(over, 0, -120);
        Assert.True(PageY(page) > 0);
    }

    [Fact]
    public void Kanban_LaneScrolls_ThenThePage()
    {
        Panel page = new() { Bounds = new Rectangle(0, 0, 300, 300), AutoScroll = true };
        KanbanBoard board = new() { Bounds = new Rectangle(0, 0, 260, 240), StatusMember = "Status", TitleMember = "Title", ColumnWidth = 200 };
        board.Columns.Add(new KanbanColumn { Text = "Full", Value = "a" });
        board.Columns.Add(new KanbanColumn { Text = "Empty", Value = "b" });
        board.DataSource = Enumerable.Range(0, 20).Select(i => new { Status = "a", Title = $"Card {i}" }).ToList();
        page.Controls.Add(board);
        page.Controls.Add(new Label { Bounds = new Rectangle(0, 990, 10, 10) });
        using Form form = CreateForm(new Size(300, 300), page);
        NTTopLevelWindow window = form.NTOwnWindow!;
        NTScrollArea[] Areas() => [.. board.NTScrollAreas];
        Assert.Equal(2, Areas().Length);   // the board and its full lane
        Rectangle body = Areas()[1].Bounds;
        Point lane = new(body.X + (body.Width / 2), body.Y + (body.Height / 2));

        window.TouchPan(board, lane, 0, -40);
        Assert.Equal(40, Areas()[1].Position.Y);
        Assert.Equal(0, PageY(page));

        // The wheel on a heading scrolls the board sideways; a finger moving up there scrolls the page.
        Point heading = new(lane.X, body.Y - 20);
        window.ChainedMouseWheel(heading, 0, -120);
        Assert.Equal(Areas()[0].WheelX, Areas()[0].Position.X);
        window.TouchPan(board, heading, 0, -10);
        Assert.Equal(10, PageY(page));
        page.AutoScrollPosition = Point.Empty;
        window.ChainedMouseWheel(heading, 0, 120);

        // The lane at its end: the page.
        window.TouchPan(board, lane, 0, -5000);
        Assert.Equal(Areas()[1].Max.Y, Areas()[1].Position.Y);
        window.ChainedMouseWheel(lane, 0, -120);
        Assert.True(PageY(page) > 0);
    }
}
