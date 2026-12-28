// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms;

namespace WinFormsScrollProbe;

/// <summary>
///  The application of tests/remote/scroll.js: three columns and two rows of controls that scroll, in the order the test
///  names them (SCROLL_PROBE_SET=text: the text boxes; modern: the controls of System.Windows.Forms.Modern).
/// </summary>
internal static class Program
{
    [STAThread]
    private static void Main()
    {
        if (Environment.GetEnvironmentVariable("SCROLL_PROBE_DARK") == "1")
        {
            Application.SetColorMode(SystemColorMode.Dark);
        }

        Application.Run(new ProbeForm());
    }
}

internal sealed class ProbeForm : Form
{
    internal ProbeForm()
    {
        Text = "Scroll Probe";
        ClientSize = new Size(1080, 680);
        TableLayoutPanel table = new() { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2 };
        for (int i = 0; i < 3; i++)
        {
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3f));
        }

        table.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        Control[] controls = Environment.GetEnvironmentVariable("SCROLL_PROBE_SET") switch
        {
            "text" => [CreateText(new TextBox { WordWrap = false }), CreateText(new RichTextBox()), CreateText(new TextBox())],
            "modern" => [CreateTimeline(), CreateScheduler(), CreateGantt(), CreateChart(), CreateHeatmap(), CreateBoard()],
            _ => [CreatePanel(), CreateList(), CreateTree(), CreateListView(), CreateGrid(), CreateVariableList()],
        };
        foreach (Control control in controls)
        {
            control.Dock = DockStyle.Fill;
            table.Controls.Add(control);
        }

        Controls.Add(table);
        ActiveControl = controls[1];
    }

    private static string Name(int i) => $"Item {i} {new string('=', i % 19)}";

    private static Panel CreatePanel()
    {
        Panel panel = new() { AutoScroll = true };
        for (int i = 0; i < 100; i++)
        {
            panel.Controls.Add(new Label { Text = Name(i), Location = new Point(8, i * 32), Size = new Size(280, 28), BorderStyle = BorderStyle.FixedSingle });
        }

        return panel;
    }

    private static TextBoxBase CreateText(TextBoxBase box)
    {
        box.Multiline = true;
        box.Text = string.Join(Environment.NewLine, Enumerable.Range(0, 300).Select(Name));
        box.Select(0, 0);
        if (box is TextBox text)
        {
            text.ScrollBars = ScrollBars.Vertical;
        }

        return box;
    }

    private static ListBox CreateList()
    {
        ListBox list = new() { IntegralHeight = false };
        list.Items.AddRange([.. Enumerable.Range(0, 400).Select(Name)]);
        return list;
    }

    private static TreeView CreateTree()
    {
        TreeView tree = new();
        for (int i = 0; i < 40; i++)
        {
            tree.Nodes.Add(new TreeNode(Name(i), [.. Enumerable.Range(0, 9).Select(n => new TreeNode(Name((i * 9) + n)))]));
        }

        tree.ExpandAll();
        tree.Nodes[0].EnsureVisible();
        return tree;
    }

    private static ListView CreateListView()
    {
        ListView list = new() { View = View.Details, FullRowSelect = true };
        list.Columns.Add("Name", 180);
        list.Columns.Add("Value", 120);
        list.Columns.Add("Other", 220);
        for (int i = 0; i < 300; i++)
        {
            list.Items.Add(new ListViewItem([Name(i), $"{i * 37}", $"Other {i}"]));
        }

        return list;
    }

    private static DataGridView CreateGrid()
    {
        DataGridView grid = new() { AllowUserToAddRows = false, RowHeadersWidth = 40 };
        for (int i = 0; i < 8; i++)
        {
            grid.Columns.Add($"c{i}", $"Column {i}");
        }

        for (int i = 0; i < 500; i++)
        {
            grid.Rows.Add([.. Enumerable.Range(0, 8).Select(c => (object)$"{i}.{c} {new string('=', i % 7)}")]);
        }

        grid.Columns[0].Frozen = true;
        return grid;
    }

    private static ListBox CreateVariableList()
    {
        ListBox list = new() { IntegralHeight = false, DrawMode = DrawMode.OwnerDrawVariable };
        list.MeasureItem += (_, e) => e.ItemHeight = 18 + (e.Index % 4 * 9);
        list.DrawItem += (_, e) =>
        {
            e.DrawBackground();
            using SolidBrush brush = new(e.ForeColor);
            e.Graphics.DrawString(Name(e.Index), e.Font!, brush, e.Bounds.X + 2, e.Bounds.Y + 2);
        };
        list.Items.AddRange([.. Enumerable.Range(0, 300).Select(Name)]);
        return list;
    }

    private static readonly DateTime s_monday = new(2026, 11, 9);

    private static Timeline CreateTimeline()
    {
        Timeline timeline = new() { HasMoreItems = false };
        for (int i = 0; i < 100; i++)
        {
            timeline.Items.Add(new TimelineItem(s_monday.AddMinutes(i * 7), Name(i)));
        }

        return timeline;
    }

    private static SchedulerView CreateScheduler()
    {
        SchedulerView scheduler = new() { Date = s_monday, ShowCurrentTime = false };
        for (int i = 0; i < 40; i++)
        {
            DateTime start = s_monday.AddDays(i % 7).AddHours(8 + (i * 5 % 11));
            scheduler.Appointments.Add(new SchedulerAppointment { Id = $"a{i}", Text = Name(i), Start = start, End = start.AddHours(1) });
        }

        return scheduler;
    }

    private static GanttView CreateGantt()
    {
        GanttView gantt = new() { TimeScale = GanttTimeScale.Days, ShowToday = false, TaskListWidth = 120, AllowDrag = false };
        for (int i = 0; i < 60; i++)
        {
            gantt.Tasks.Add(new GanttTask { Id = $"t{i}", Text = Name(i), Start = s_monday.AddDays(i), End = s_monday.AddDays(i + 5), Progress = i });
        }

        return gantt;
    }

    private static OrgChart CreateChart()
    {
        OrgChart chart = new();
        for (int i = 0; i < 85; i++)
        {
            chart.Nodes.Add(new OrgNode { Id = $"n{i}", ParentId = i == 0 ? null : $"n{(i - 1) / 2}", Text = $"Person {i}", SubText = "Role" });
        }

        return chart;
    }

    private static KanbanBoard CreateBoard()
    {
        KanbanBoard board = new() { StatusMember = "Status", TitleMember = "Title", ColumnWidth = 320 };
        for (int i = 0; i < 4; i++)
        {
            board.Columns.Add(new KanbanColumn { Text = $"Column {i}", Value = $"c{i}" });
        }

        board.DataSource = Enumerable.Range(0, 80).Select(i => new Job($"c{i % 4}", Name(i))).ToList();
        return board;
    }

    private static HeatmapCalendar CreateHeatmap()
    {
        HeatmapCalendar calendar = new() { CellSize = 30 };
        calendar.SetDateRange(new DateTime(2026, 1, 1), new DateTime(2026, 12, 31));
        calendar.DataSource = Enumerable.Range(0, 365).Select(i => new { Date = new DateTime(2026, 1, 1).AddDays(i), Value = (double)(i * 7 % 23) }).ToArray();
        return calendar;
    }
}

internal sealed record Job(string Status, string Title);
