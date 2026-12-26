// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms;

namespace WinFormsScrollProbe;

/// <summary>
///  The application of tests/remote/scroll.js: three columns and two rows of controls that scroll, in the order the test
///  names them (SCROLL_PROBE_SET=text: the text boxes).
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
        Control[] controls = Environment.GetEnvironmentVariable("SCROLL_PROBE_SET") == "text" ? [CreateText(new TextBox { WordWrap = false }), CreateText(new RichTextBox()), CreateText(new TextBox())] : [CreatePanel(), CreateList(), CreateTree(), CreateListView(), CreateGrid(), CreateVariableList()];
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
}
