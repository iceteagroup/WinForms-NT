// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.Diagnostics;
using System.Windows.Forms.Platform.Headless;
using Xunit.Abstractions;

namespace System.Windows.Forms.Tests;

public class TreeViewTests : HeadlessTest
{
    private readonly ITestOutputHelper _output;

    public TreeViewTests(ITestOutputHelper output) => _output = output;

    private static (Form Form, TreeView Tree) Create(Action<TreeView>? configure = null, Size? size = null)
    {
        Form form = new()
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            ClientSize = new Size(320, 300),
        };

        TreeView tree = new() { Location = new Point(10, 10), Size = size ?? new Size(240, 200) };
        configure?.Invoke(tree);
        form.Controls.Add(tree);
        form.Show();
        tree.Focus();
        DoEvents();
        return (form, tree);
    }

    private static HeadlessWindow W(Form form) => WindowOf(form);

    /// <summary>A client point of the tree in the coordinates of the form surface.</summary>
    private static Point S(TreeView tree, Point client)
    {
        Point origin = tree.NTClientOriginOnSurface;
        return new Point(origin.X + client.X, origin.Y + client.Y);
    }

    private static Point LabelCenter(TreeNode node)
    {
        Rectangle r = node.Bounds;
        return new Point(r.X + (r.Width / 2), r.Y + (r.Height / 2));
    }

    private static void Click(Form form, TreeView tree, Point client, MouseButtons button = MouseButtons.Left)
    {
        Point p = S(tree, client);
        W(form).Click(p.X, p.Y, button);
        DoEvents();
    }

    private static void Press(Form form, Keys keys)
    {
        W(form).KeyPress(keys);
        DoEvents();
    }

    private static TreeNode[] Populate(TreeView tree, int roots = 3, int children = 3)
    {
        TreeNode[] result = new TreeNode[roots];
        for (int i = 0; i < roots; i++)
        {
            TreeNode root = new($"Root {i}") { Name = $"r{i}" };
            for (int j = 0; j < children; j++)
            {
                root.Nodes.Add(new TreeNode($"Child {i}.{j}") { Name = $"c{i}{j}" });
            }

            tree.Nodes.Add(root);
            result[i] = root;
        }

        return result;
    }

    internal static ImageList CreateImages()
    {
        ImageList list = new() { ImageSize = new Size(16, 16), ColorDepth = ColorDepth.Depth32Bit };
        list.Images.Add("folder", DrawIcon(Color.FromArgb(0xE8, 0xB4, 0x3C), folder: true, open: false));
        list.Images.Add("open", DrawIcon(Color.FromArgb(0xF2, 0xC8, 0x5B), folder: true, open: true));
        list.Images.Add("file", DrawIcon(Color.FromArgb(0x4A, 0x86, 0xC8), folder: false, open: false));
        return list;
    }

    private static Bitmap DrawIcon(Color color, bool folder, bool open)
    {
        Bitmap bitmap = new(16, 16);
        using Graphics g = Graphics.FromImage(bitmap);
        g.Clear(Color.Transparent);
        using SolidBrush brush = new(color);
        using Pen pen = new(ControlPaint.Dark(color));
        if (folder)
        {
            g.FillRectangle(brush, 1, 3, 6, 3);
            g.FillRectangle(brush, 1, 5, 14, 9);
            g.DrawRectangle(pen, 1, 5, 13, 8);
            if (open)
            {
                using SolidBrush light = new(ControlPaint.Light(color));
                g.FillRectangle(light, 3, 8, 12, 6);
            }
        }
        else
        {
            g.FillRectangle(Brushes.White, 3, 1, 10, 14);
            g.DrawRectangle(pen, 3, 1, 9, 13);
            g.FillRectangle(brush, 5, 4, 6, 1);
            g.FillRectangle(brush, 5, 7, 6, 1);
            g.FillRectangle(brush, 5, 10, 4, 1);
        }

        return bitmap;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Defaults and properties
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Defaults_MatchWindowsForms()
    {
        using TreeView tree = new();
        Assert.Equal(19, tree.Indent);
        Assert.Equal(Control.DefaultFont.Height + 3, tree.ItemHeight);
        Assert.Equal(new Size(121, 97), tree.Size);
        Assert.True(tree.ShowLines);
        Assert.True(tree.ShowPlusMinus);
        Assert.True(tree.ShowRootLines);
        Assert.True(tree.HideSelection);
        Assert.True(tree.Scrollable);
        Assert.False(tree.CheckBoxes);
        Assert.Equal(BorderStyle.Fixed3D, tree.BorderStyle);
        Assert.Equal("\\", tree.PathSeparator);
        Assert.Equal(SystemColors.Window, tree.BackColor);
        Assert.Equal(0, tree.VisibleCount);
        Assert.Null(tree.SelectedNode);
        Assert.False(tree.IsHandleCreated);
    }

    [Fact]
    public void Nodes_Paths_Navigation()
    {
        using TreeView tree = new();
        TreeNode[] roots = Populate(tree);
        Assert.Equal(3, tree.GetNodeCount(false));
        Assert.Equal(12, tree.GetNodeCount(true));
        Assert.Equal("Root 1\\Child 1.2", roots[1].Nodes[2].FullPath);
        Assert.Equal(1, roots[1].Nodes[2].Level);
        Assert.Same(roots[1], roots[1].Nodes[2].Parent);
        Assert.Same(roots[2], roots[1].NextNode);
        Assert.Same(roots[0], roots[1].PrevNode);
        Assert.Same(roots[1].Nodes[2], tree.Nodes.Find("c12", searchAllChildren: true).Single());
        Assert.Throws<ArgumentException>(() => roots[0].Nodes[0].Nodes.Add(roots[0]));
    }

    [Fact]
    public void ExpandBeforeHandle_IsRealizedWithEvents()
    {
        TreeView? created = null;
        List<string> log = [];
        (Form form, TreeView tree) = Create(t =>
        {
            created = t;
            TreeNode[] roots = Populate(t);
            roots[1].Expand();
            Assert.True(roots[1].IsExpanded);
            t.BeforeExpand += (s, e) => log.Add($"before {e.Node!.Text} {e.Action}");
            t.AfterExpand += (s, e) => log.Add($"after {e.Node!.Text} {e.Action}");
        });

        using (form)
        {
            Assert.True(tree.Nodes[1].IsExpanded);
            Assert.Equal(["before Root 1 Expand", "after Root 1 Expand"], log);
            Assert.Equal(6, tree.VisibleRowsForTest());
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Layout and hit testing
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Layout_IndentItemHeightAndBounds()
    {
        (Form form, TreeView tree) = Create(t => Populate(t));
        using (form)
        {
            int itemHeight = tree.ItemHeight;
            Assert.Equal(18, itemHeight);
            TreeNode root = tree.Nodes[0];
            root.Expand();
            Rectangle rootBounds = root.Bounds;
            Rectangle childBounds = root.Nodes[0].Bounds;

            // Root lines: the root label starts after one indent; a child one indent further.
            Assert.Equal(19, rootBounds.X);
            Assert.Equal(0, rootBounds.Y);
            Assert.Equal(itemHeight, rootBounds.Height);
            Assert.Equal(19 + 19, childBounds.X);
            Assert.Equal(itemHeight, childBounds.Y);
            Assert.Equal(new Rectangle(0, itemHeight, tree.ClientSize.Width, itemHeight), root.Nodes[0].RowBounds);

            // Without root lines the roots start at the left edge.
            tree.ShowRootLines = false;
            Assert.Equal(0, root.Bounds.X);
            Assert.Equal(19, root.Nodes[0].Bounds.X);
            tree.ShowRootLines = true;

            tree.Indent = 30;
            Assert.Equal(30, root.Bounds.X);
            Assert.Equal(60, root.Nodes[0].Bounds.X);

            // Images and check boxes take room before the label.
            tree.Indent = 19;
            tree.ImageList = CreateImages();
            Assert.Equal(19 + 16 + 3, root.Bounds.X);
            tree.CheckBoxes = true;
            Assert.Equal(19 + 16 + 16 + 3, root.Bounds.X);

            // Collapsed children have no bounds.
            root.Collapse();
            Assert.True(root.Nodes[0].Bounds.IsEmpty);
            Assert.False(root.Nodes[0].IsVisible);
            Assert.True(root.IsVisible);
        }
    }

    [Fact]
    public void HitTest_ReportsTheParts()
    {
        (Form form, TreeView tree) = Create(t =>
        {
            Populate(t);
            t.ImageList = CreateImages();
            t.CheckBoxes = true;
        });

        using (form)
        {
            TreeNode root = tree.Nodes[0];
            int y = 5;
            Assert.Equal(TreeViewHitTestLocations.PlusMinus, tree.HitTest(9, y).Location);
            Assert.Equal(TreeViewHitTestLocations.StateImage, tree.HitTest(19 + 8, y).Location);
            Assert.Equal(TreeViewHitTestLocations.Image, tree.HitTest(19 + 16 + 8, y).Location);
            Assert.Equal(TreeViewHitTestLocations.Label, tree.HitTest(root.Bounds.X + 5, y).Location);
            Assert.Equal(TreeViewHitTestLocations.RightOfLabel, tree.HitTest(root.Bounds.Right + 5, y).Location);
            Assert.Same(root, tree.HitTest(root.Bounds.Right + 5, y).Node);
            Assert.Same(root, tree.GetNodeAt(2, y));
            Assert.Same(tree.Nodes[2], tree.GetNodeAt(50, (2 * tree.ItemHeight) + 2));
            Assert.Equal(TreeViewHitTestLocations.None, tree.HitTest(50, 150).Location);
            Assert.Null(tree.GetNodeAt(50, 150));
            Assert.Equal(TreeViewHitTestLocations.BelowClientArea, tree.HitTest(50, 1000).Location);
            Assert.Equal(TreeViewHitTestLocations.LeftOfClientArea, tree.HitTest(-5, 5).Location);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Expand and collapse
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void ExpandCollapse_Events_Cancel_AndSelectionMovesToTheCollapsedNode()
    {
        (Form form, TreeView tree) = Create(t => Populate(t));
        using (form)
        {
            List<string> log = [];
            tree.BeforeExpand += (s, e) => log.Add($"BE {e.Node!.Text} {e.Action}");
            tree.AfterExpand += (s, e) => log.Add($"AE {e.Node!.Text} {e.Action}");
            tree.BeforeCollapse += (s, e) => log.Add($"BC {e.Node!.Text} {e.Action}");
            tree.AfterCollapse += (s, e) => log.Add($"AC {e.Node!.Text} {e.Action}");

            TreeNode root = tree.Nodes[0];
            root.Expand();
            Assert.True(root.IsExpanded);
            tree.SelectedNode = root.Nodes[1];
            root.Collapse();
            Assert.False(root.IsExpanded);
            Assert.Same(root, tree.SelectedNode);
            Assert.Equal(["BE Root 0 Expand", "AE Root 0 Expand", "BC Root 0 Collapse", "AC Root 0 Unknown"], log);

            // A node without children cannot be expanded.
            log.Clear();
            root.Nodes[0].Expand();
            Assert.False(root.Nodes[0].IsExpanded);
            Assert.Empty(log);

            // Cancel.
            tree.BeforeExpand += (s, e) => e.Cancel = e.Node == tree.Nodes[2];
            tree.Nodes[2].Expand();
            Assert.False(tree.Nodes[2].IsExpanded);

            // Expand all / collapse all.
            tree.ExpandAll();
            Assert.True(tree.Nodes[0].IsExpanded && tree.Nodes[1].IsExpanded);
            tree.CollapseAll();
            Assert.False(tree.Nodes[0].IsExpanded || tree.Nodes[1].IsExpanded);

            // Toggle
            tree.Nodes[1].Toggle();
            Assert.True(tree.Nodes[1].IsExpanded);
            tree.Nodes[1].Toggle();
            Assert.False(tree.Nodes[1].IsExpanded);
        }
    }

    [Fact]
    public void Mouse_ClickOnGlyph_And_DoubleClickOnLabel_Toggle()
    {
        (Form form, TreeView tree) = Create(t => Populate(t));
        using (form)
        {
            TreeNode root = tree.Nodes[0];
            int half = tree.ItemHeight / 2;
            Click(form, tree, new Point(9, half));
            Assert.True(root.IsExpanded);
            tree.SelectedNode = tree.Nodes[2];
            Click(form, tree, new Point(9, half));
            Assert.False(root.IsExpanded);
            Assert.Same(tree.Nodes[2], tree.SelectedNode); // clicking the glyph does not select

            List<string> clicks = [];
            tree.NodeMouseDoubleClick += (s, e) => clicks.Add($"dbl {e.Node.Text} {e.Clicks}");
            tree.NodeMouseClick += (s, e) => clicks.Add($"click {e.Node.Text} {e.Button}");
            Point p = S(tree, LabelCenter(tree.Nodes[1]));
            W(form).DoubleClick(p.X, p.Y);
            DoEvents();
            Assert.True(tree.Nodes[1].IsExpanded);
            Assert.Same(tree.Nodes[1], tree.SelectedNode);
            Assert.Equal(["click Root 1 Left", "dbl Root 1 2"], clicks);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Selection
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Selection_Events_Actions_AndCancel()
    {
        (Form form, TreeView tree) = Create(t => Populate(t));
        using (form)
        {
            // The control selected the first node when it got the focus.
            Assert.Same(tree.Nodes[0], tree.SelectedNode);
            Assert.True(tree.Nodes[0].IsSelected);

            List<string> log = [];
            tree.BeforeSelect += (s, e) => log.Add($"BS {e.Node!.Text} {e.Action}");
            tree.AfterSelect += (s, e) => log.Add($"AS {e.Node!.Text} {e.Action}");

            tree.SelectedNode = tree.Nodes[2];
            Assert.Equal(["BS Root 2 Unknown", "AS Root 2 Unknown"], log);

            log.Clear();
            Press(form, Keys.Up);
            Assert.Same(tree.Nodes[1], tree.SelectedNode);
            Assert.Equal(["BS Root 1 ByKeyboard", "AS Root 1 ByKeyboard"], log);

            log.Clear();
            Click(form, tree, LabelCenter(tree.Nodes[0]));
            Assert.Same(tree.Nodes[0], tree.SelectedNode);
            Assert.Equal(["BS Root 0 ByMouse", "AS Root 0 ByMouse"], log);

            // Selecting the selected node does nothing.
            log.Clear();
            tree.SelectedNode = tree.Nodes[0];
            Assert.Empty(log);

            // Cancel.
            tree.BeforeSelect += (s, e) => e.Cancel = e.Node == tree.Nodes[2];
            Click(form, tree, LabelCenter(tree.Nodes[2]));
            Assert.Same(tree.Nodes[0], tree.SelectedNode);

            // Selecting a hidden node expands its parent.
            tree.SelectedNode = tree.Nodes[1].Nodes[2];
            Assert.True(tree.Nodes[1].IsExpanded);
            Assert.True(tree.Nodes[1].Nodes[2].IsSelected);

            tree.SelectedNode = null;
            Assert.Null(tree.SelectedNode);
        }
    }

    [Fact]
    public void RightClick_DoesNotSelect_RaisesNodeMouseClick()
    {
        (Form form, TreeView tree) = Create(t => Populate(t));
        using (form)
        {
            TreeNodeMouseClickEventArgs? args = null;
            tree.NodeMouseClick += (s, e) => args = e;
            Click(form, tree, LabelCenter(tree.Nodes[2]), MouseButtons.Right);
            Assert.Same(tree.Nodes[0], tree.SelectedNode);
            Assert.NotNull(args);
            Assert.Same(tree.Nodes[2], args!.Node);
            Assert.Equal(MouseButtons.Right, args.Button);
        }
    }

    [Fact]
    public void RightClick_ShowsTheNodeContextMenu_WithTheNodeHighlighted()
    {
        ContextMenuStrip nodeMenu = new();
        nodeMenu.Items.Add("&Rename");
        ContextMenuStrip treeMenu = new();
        treeMenu.Items.Add("&Refresh");
        (Form form, TreeView tree) = Create(t =>
        {
            Populate(t);
            t.ContextMenuStrip = treeMenu;
            t.Nodes[1].ContextMenuStrip = nodeMenu;
        });

        using (form)
        {
            Click(form, tree, LabelCenter(tree.Nodes[1]), MouseButtons.Right);
            Assert.True(nodeMenu.Visible);
            Assert.False(treeMenu.Visible);
            Assert.Same(tree.Nodes[1], tree.NTDropHighlight);
            Assert.Same(tree.Nodes[0], tree.SelectedNode);
            Snapshot(form, "treeview-contextmenu");

            W(form).KeyPress(Keys.Escape);
            DoEvents();
            Assert.False(nodeMenu.Visible);
            Assert.Null(tree.NTDropHighlight);

            // A node without a menu shows the control's menu.
            Click(form, tree, LabelCenter(tree.Nodes[2]), MouseButtons.Right);
            Assert.True(treeMenu.Visible);
            W(form).KeyPress(Keys.Escape);
            DoEvents();

            // Shift+F10 shows the menu of the selected node.
            tree.Focus();
            tree.SelectedNode = tree.Nodes[1];
            W(form).KeyPress(Keys.F10 | Keys.Shift);
            DoEvents();
            Assert.True(nodeMenu.Visible);
            W(form).KeyPress(Keys.Escape);
            DoEvents();
        }
    }

    [Fact]
    public void RemovingTheSelectedNode_SelectsAnother()
    {
        (Form form, TreeView tree) = Create(t => Populate(t));
        using (form)
        {
            tree.SelectedNode = tree.Nodes[1];
            tree.Nodes[1].Remove();
            Assert.Same(tree.Nodes[1], tree.SelectedNode);
            Assert.Equal("Root 2", tree.SelectedNode!.Text);

            tree.Nodes.Clear();
            Assert.Null(tree.SelectedNode);
            Assert.Null(tree.TopNode);
        }
    }

    [Fact]
    public void HideSelection_And_SelectedNodeBeforeHandle()
    {
        using TreeView tree = new();
        Populate(tree);
        tree.SelectedNode = tree.Nodes[2];
        Assert.Same(tree.Nodes[2], tree.SelectedNode);
        Assert.False(tree.Nodes[2].IsSelected);

        using Form form = new() { ClientSize = new Size(200, 200) };
        form.Controls.Add(tree);
        form.Show();
        DoEvents();
        Assert.Same(tree.Nodes[2], tree.SelectedNode);
        Assert.True(tree.Nodes[2].IsSelected);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Keyboard
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Keyboard_NavigatesAcrossLevels()
    {
        (Form form, TreeView tree) = Create(t => Populate(t));
        using (form)
        {
            Assert.Same(tree.Nodes[0], tree.SelectedNode);
            Press(form, Keys.Right);
            Assert.True(tree.Nodes[0].IsExpanded);
            Assert.Same(tree.Nodes[0], tree.SelectedNode);
            Press(form, Keys.Right);
            Assert.Same(tree.Nodes[0].Nodes[0], tree.SelectedNode);
            Press(form, Keys.Down);
            Press(form, Keys.Down);
            Assert.Same(tree.Nodes[0].Nodes[2], tree.SelectedNode);
            Press(form, Keys.Down);
            Assert.Same(tree.Nodes[1], tree.SelectedNode);
            Press(form, Keys.Up);
            Assert.Same(tree.Nodes[0].Nodes[2], tree.SelectedNode);
            Press(form, Keys.Left);
            Assert.Same(tree.Nodes[0], tree.SelectedNode);
            Press(form, Keys.Left);
            Assert.False(tree.Nodes[0].IsExpanded);
            Press(form, Keys.End);
            Assert.Same(tree.Nodes[2], tree.SelectedNode);
            Press(form, Keys.Add);
            Assert.True(tree.Nodes[2].IsExpanded);
            Press(form, Keys.Subtract);
            Assert.False(tree.Nodes[2].IsExpanded);
            Press(form, Keys.Home);
            Assert.Same(tree.Nodes[0], tree.SelectedNode);
            Press(form, Keys.Multiply);
            Assert.True(tree.Nodes[0].IsExpanded);
            Press(form, Keys.Down);
            Press(form, Keys.Back);
            Assert.Same(tree.Nodes[0], tree.SelectedNode);
            Press(form, Keys.PageDown);
            Assert.Same(tree.Nodes[2], tree.SelectedNode);
            Press(form, Keys.PageUp);
            Assert.Same(tree.Nodes[0], tree.SelectedNode);
        }
    }

    [Fact]
    public void Keyboard_TypeAhead()
    {
        (Form form, TreeView tree) = Create(t =>
        {
            foreach (string s in new[] { "Apple", "Banana", "Blueberry", "Cherry", "Bean" })
            {
                t.Nodes.Add(s);
            }
        });

        using (form)
        {
            W(form).Type("b");
            DoEvents();
            Assert.Equal("Banana", tree.SelectedNode!.Text);
            W(form).Type("l");
            DoEvents();
            Assert.Equal("Blueberry", tree.SelectedNode!.Text);

            // Repeating the first character cycles through the matches.
            TreeView.NTSearchTimeout = 0;
            try
            {
                // Longer than a tick of the clock: Environment.TickCount moves in 15.6 ms steps on Windows.
                Thread.Sleep(40);
                W(form).Type("b");
                DoEvents();
                Assert.Equal("Bean", tree.SelectedNode!.Text);
                Thread.Sleep(40);
                W(form).Type("c");
                DoEvents();
                Assert.Equal("Cherry", tree.SelectedNode!.Text);
            }
            finally
            {
                TreeView.NTSearchTimeout = 1000;
            }
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Check boxes
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void CheckBoxes_MouseAndKeyboard()
    {
        (Form form, TreeView tree) = Create(t =>
        {
            t.CheckBoxes = true;
            Populate(t);
        });

        using (form)
        {
            List<string> log = [];
            tree.BeforeCheck += (s, e) => log.Add($"BC {e.Node!.Text} {e.Action}");
            tree.AfterCheck += (s, e) => log.Add($"AC {e.Node!.Text} {e.Action} {e.Node.Checked}");

            int half = tree.ItemHeight / 2;
            Click(form, tree, new Point(19 + 8, tree.ItemHeight + half));
            Assert.True(tree.Nodes[1].Checked);
            Assert.Same(tree.Nodes[0], tree.SelectedNode); // checking does not select
            Assert.Equal(["BC Root 1 ByMouse", "AC Root 1 ByMouse True"], log);

            log.Clear();
            Press(form, Keys.Space);
            Assert.True(tree.Nodes[0].Checked);
            Assert.Equal(["BC Root 0 ByKeyboard", "AC Root 0 ByKeyboard True"], log);

            log.Clear();
            tree.Nodes[2].Checked = true;
            Assert.Equal(["BC Root 2 Unknown", "AC Root 2 Unknown True"], log);

            tree.BeforeCheck += (s, e) => e.Cancel = true;
            Click(form, tree, new Point(19 + 8, tree.ItemHeight + half));
            Assert.True(tree.Nodes[1].Checked);

            // Turning the check boxes off clears the states.
            tree.CheckBoxes = false;
            Assert.False(tree.Nodes[0].Checked);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Label editing
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void LabelEdit_CommitAndCancel()
    {
        (Form form, TreeView tree) = Create(t =>
        {
            t.LabelEdit = true;
            Populate(t);
        });

        using (form)
        {
            List<string> log = [];
            tree.BeforeLabelEdit += (s, e) => log.Add($"before {e.Node!.Text}");
            tree.AfterLabelEdit += (s, e) => log.Add($"after {e.Node!.Text} -> {e.Label ?? "(null)"} {e.CancelEdit}");

            Press(form, Keys.F2);
            Assert.True(tree.Nodes[0].IsEditing);
            TextBox box = tree.NTEditBox!;
            Assert.NotNull(box);
            Assert.True(box.Focused);
            Assert.Equal("Root 0", box.Text);
            Assert.Equal(tree.Nodes[0].Bounds.X, box.Left);

            W(form).Type("Renamed");
            Snapshot(form, "treeview-labeledit");
            Press(form, Keys.Enter);
            Assert.False(tree.Nodes[0].IsEditing);
            Assert.Null(tree.NTEditBox);
            Assert.Equal("Renamed", tree.Nodes[0].Text);
            Assert.True(tree.Focused);
            Assert.Equal(["before Root 0", "after Root 0 -> Renamed False"], log);

            // Escape cancels.
            log.Clear();
            tree.Nodes[1].BeginEdit();
            W(form).Type("Nope");
            Press(form, Keys.Escape);
            Assert.Equal("Root 1", tree.Nodes[1].Text);
            Assert.Equal(["before Root 1", "after Root 1 -> (null) False"], log);

            // AfterLabelEdit can reject the text.
            tree.AfterLabelEdit += (s, e) => e.CancelEdit = e.Label == "Bad";
            tree.Nodes[2].BeginEdit();
            W(form).Type("Bad");
            tree.Nodes[2].EndEdit(cancel: false);
            Assert.Equal("Root 2", tree.Nodes[2].Text);

            // BeforeLabelEdit can prevent editing.
            tree.BeforeLabelEdit += (s, e) => e.CancelEdit = true;
            tree.Nodes[2].BeginEdit();
            Assert.False(tree.Nodes[2].IsEditing);

            tree.LabelEdit = false;
            Assert.Throws<InvalidOperationException>(() => tree.Nodes[2].BeginEdit());
        }
    }

    [Fact]
    public void LabelEdit_ClickOnSelectedLabelStartsEditing()
    {
        (Form form, TreeView tree) = Create(t =>
        {
            t.LabelEdit = true;
            Populate(t);
        });

        using (form)
        {
            Click(form, tree, LabelCenter(tree.Nodes[0]));
            Thread.Sleep(SystemInformation.DoubleClickTime + 50);
            DoEvents();
            Assert.True(tree.Nodes[0].IsEditing);

            // Clicking elsewhere commits.
            Click(form, tree, LabelCenter(tree.Nodes[2]));
            Assert.False(tree.Nodes[0].IsEditing);
            Assert.Same(tree.Nodes[2], tree.SelectedNode);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Sorting and updates
    // ---------------------------------------------------------------------------------------------------------

    private sealed class ReverseSorter : IComparer
    {
        public int Compare(object? x, object? y) => string.Compare(((TreeNode)y!).Text, ((TreeNode)x!).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Sorting()
    {
        (Form form, TreeView tree) = Create(t =>
        {
            foreach (string s in new[] { "delta", "alpha", "charlie", "bravo" })
            {
                t.Nodes.Add(s).Nodes.AddRange([new TreeNode("z"), new TreeNode("y")]);
            }
        });

        using (form)
        {
            tree.Nodes[0].Expand();
            tree.Sort();
            Assert.Equal(["alpha", "bravo", "charlie", "delta"], tree.Nodes.Cast<TreeNode>().Select(n => n.Text));
            Assert.Equal(["y", "z"], tree.Nodes[0].Nodes.Cast<TreeNode>().Select(n => n.Text));

            // Sorted inserts.
            tree.Nodes.Add("beta");
            Assert.Equal("beta", tree.Nodes[1].Text);

            tree.TreeViewNodeSorter = new ReverseSorter();
            Assert.Equal(["delta", "charlie", "bravo", "beta", "alpha"], tree.Nodes.Cast<TreeNode>().Select(n => n.Text));

            // The rows follow the new order.
            Assert.True(tree.Nodes[0].Bounds.Y < tree.Nodes[1].Bounds.Y);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Scrolling
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Scrolling_EnsureVisible_TopNode_Wheel()
    {
        (Form form, TreeView tree) = Create(t =>
        {
            for (int i = 0; i < 100; i++)
            {
                t.Nodes.Add($"Node {i}");
            }
        }, new Size(200, 150));

        using (form)
        {
            int visible = tree.VisibleCount;
            Assert.Equal(tree.ClientSize.Height / tree.ItemHeight, visible);
            Assert.True(tree.ClientSize.Width < 200 - 4, "the vertical scroll bar takes room");
            Assert.Same(tree.Nodes[0], tree.TopNode);

            tree.Nodes[50].EnsureVisible();
            Assert.True(tree.Nodes[50].IsVisible);
            Assert.Same(tree.Nodes[50 - visible + 1], tree.TopNode);

            tree.TopNode = tree.Nodes[10];
            Assert.Same(tree.Nodes[10], tree.TopNode);
            Assert.Equal(0, tree.Nodes[10].Bounds.Y);

            Point p = S(tree, new Point(50, 20));
            W(form).Wheel(p.X, p.Y, -120);
            DoEvents();
            Assert.Same(tree.Nodes[10 + SystemInformation.MouseWheelScrollLines], tree.TopNode);

            tree.TopNode = tree.Nodes[99];
            Assert.Same(tree.Nodes[100 - visible], tree.TopNode);

            // Keyboard navigation scrolls the selection into view.
            tree.SelectedNode = tree.Nodes[0];
            Assert.Same(tree.Nodes[0], tree.TopNode);
            Press(form, Keys.End);
            Assert.True(tree.Nodes[99].IsVisible);
            Press(form, Keys.PageUp);
            Assert.Same(tree.TopNode, tree.SelectedNode);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Owner draw, drag, hover, tooltips
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void OwnerDraw_DrawsOnlyVisibleRows()
    {
        List<(TreeNode Node, Rectangle Bounds, TreeNodeStates State)> drawn = [];
        (Form form, TreeView tree) = Create(t =>
        {
            for (int i = 0; i < 1000; i++)
            {
                t.Nodes.Add($"Node {i}");
            }

            t.DrawMode = TreeViewDrawMode.OwnerDrawAll;
            t.DrawNode += (s, e) =>
            {
                drawn.Add((e.Node!, e.Bounds, e.State));
                e.Graphics.FillRectangle(Brushes.LightGreen, e.Bounds);
                e.DrawDefault = e.Node!.Index % 2 == 0;
            };
        }, new Size(200, 150));

        using (form)
        {
            Snapshot(form, "treeview-ownerdrawall");
            Assert.NotEmpty(drawn);
            Assert.True(drawn.Count <= 3 * (tree.VisibleCount + 1), $"{drawn.Count} rows drawn");
            (TreeNode node, Rectangle bounds, TreeNodeStates state) = drawn.First(d => d.Node == tree.Nodes[0]);
            Assert.Equal(new Rectangle(0, 0, tree.ClientSize.Width, tree.ItemHeight), bounds);
            Assert.True(state.HasFlag(TreeNodeStates.Selected) && state.HasFlag(TreeNodeStates.Focused));

            drawn.Clear();
            tree.DrawMode = TreeViewDrawMode.OwnerDrawText;
            DoEvents();
            Snapshot(form, "treeview-ownerdrawtext");
            (_, Rectangle textBounds, _) = drawn.First(d => d.Node == tree.Nodes[1]);
            Assert.Equal(tree.Nodes[1].Bounds.X - 1, textBounds.X);
        }
    }

    [Fact]
    public void ItemDrag_AndDropOnAnotherNode()
    {
        (Form form, TreeView tree) = Create(t =>
        {
            Populate(t);
            t.AllowDrop = true;
        });

        using (form)
        {
            ItemDragEventArgs? drag = null;
            TreeNode? dropTarget = null;
            DragDropEffects result = DragDropEffects.None;
            HeadlessWindow window = W(form);
            Point target = S(tree, LabelCenter(tree.Nodes[2]));
            tree.ItemDrag += (s, e) =>
            {
                drag = e;

                // Finish the drag from the modal drag loop: move over the target and release the button.
                tree.BeginInvoke(() =>
                {
                    window.MouseMove(target.X, target.Y);
                    window.MouseMove(target.X + 1, target.Y);
                    window.MouseUp(target.X + 1, target.Y);
                });

                result = tree.DoDragDrop(e.Item!, DragDropEffects.Move);
            };

            tree.DragEnter += (s, e) => e.Effect = DragDropEffects.Move;
            tree.DragOver += (s, e) => e.Effect = DragDropEffects.Move;
            tree.DragDrop += (s, e) =>
            {
                Point client = tree.PointToClient(new Point(e.X, e.Y));
                dropTarget = tree.GetNodeAt(client);
                TreeNode moved = (TreeNode)e.Data!.GetData(typeof(TreeNode))!;
                moved.Remove();
                dropTarget!.Nodes.Add(moved);
            };

            TreeNode dragged = tree.Nodes[0];
            Point start = S(tree, LabelCenter(dragged));
            window.MouseDown(start.X, start.Y);
            window.MouseMove(start.X + 10, start.Y + 10);
            DoEvents();

            Assert.NotNull(drag);
            Assert.Same(dragged, drag!.Item);
            Assert.Equal(MouseButtons.Left, drag.Button);
            Assert.Equal(DragDropEffects.Move, result);
            Assert.Equal("Root 2", dropTarget!.Text);
            Assert.Same(dropTarget, dragged.Parent);
            Assert.Equal(2, tree.Nodes.Count);
        }
    }

    [Fact]
    public void NodeMouseHover_And_NodeToolTips()
    {
        (Form form, TreeView tree) = Create(t =>
        {
            Populate(t);
            t.ShowNodeToolTips = true;
            t.Nodes[1].ToolTipText = "The second root";
        });

        using (form)
        {
            List<TreeNode> hovered = [];
            tree.NodeMouseHover += (s, e) => hovered.Add(e.Node);
            Point p = S(tree, LabelCenter(tree.Nodes[1]));
            W(form).MouseMove(p.X, p.Y);
            Thread.Sleep(SystemInformation.MouseHoverTime + 50);
            DoEvents();
            Assert.Equal([tree.Nodes[1]], hovered);
            Assert.Same(tree.Nodes[1], tree.NTToolTipNode);
            Assert.True(tree.NTNodeToolTip!.NTTipWindow!.Visible);
            Snapshot(tree.NTNodeToolTip.NTTipWindow, "treeview-tooltip");

            Point q = S(tree, LabelCenter(tree.Nodes[0]));
            W(form).MouseMove(q.X, q.Y);
            DoEvents();
            Assert.Null(tree.NTToolTipNode);
        }
    }

    [Fact]
    public void HotTracking_FullRowSelect_NodeColorsAndFonts()
    {
        (Form form, TreeView tree) = Create(t =>
        {
            Populate(t);
            t.HotTracking = true;
            t.FullRowSelect = true;
            t.ShowLines = false;
            t.HideSelection = false;
            t.Nodes[1].ForeColor = Color.DarkRed;
            t.Nodes[1].BackColor = Color.LightYellow;
            t.Nodes[2].NodeFont = new Font(Control.DefaultFont, FontStyle.Bold);
            t.Nodes[0].Expand();
        });

        using (form)
        {
            List<(TreeNode Node, TreeNodeStates State)> states = [];
            tree.DrawMode = TreeViewDrawMode.OwnerDrawAll;
            tree.DrawNode += (s, e) =>
            {
                states.Add((e.Node!, e.State));
                e.DrawDefault = true;
            };

            Point p = S(tree, new Point(tree.ClientSize.Width - 10, (tree.ItemHeight * 4) + 3));
            W(form).MouseMove(p.X, p.Y);
            DoEvents();
            Assert.Contains(states, d => d.Node == tree.Nodes[1] && d.State.HasFlag(TreeNodeStates.Hot));

            // Full row select: a click right of the label selects.
            W(form).Click(p.X, p.Y);
            DoEvents();
            Assert.Same(tree.Nodes[1], tree.SelectedNode);
            Snapshot(form, "treeview-hottracking-fullrow");

            // The label is measured with the node font (and a 2 pixel margin on each side).
            Size bold = TextRenderer.MeasureText(tree.Nodes[2].Text, tree.Nodes[2].NodeFont, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            Assert.Equal(bold.Width + 4, tree.Nodes[2].Bounds.Width);

            // Losing the focus keeps the selection visible (HideSelection = false).
            Button other = new() { Location = new Point(10, 260) };
            form.Controls.Add(other);
            other.Focus();
            DoEvents();
            Snapshot(form, "treeview-unfocused-selection");
            Assert.Contains(states, d => d.Node == tree.Nodes[1] && d.State.HasFlag(TreeNodeStates.Selected) && !d.State.HasFlag(TreeNodeStates.Focused));
        }
    }

    /// <summary>
    ///  FullRowSelect: the selection spans the row and the +/- button, the check box and the image are drawn over it
    ///  (painted after them, the opaque theme selection hid them on the selected row), focused or not.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FullRowSelect_SelectedRow_KeepsItsButtonCheckBoxAndImage(bool focused)
    {
        Application.SetTheme("windows11-light");
        (Form form, TreeView tree) = Create(t =>
        {
            Populate(t);
            t.CheckBoxes = true;
            t.FullRowSelect = true;
            t.ShowLines = false;
            t.HideSelection = false;
            t.ItemHeight = 20;
            t.ImageList = CreateImages();
            t.ImageIndex = t.SelectedImageIndex = 2;
        });

        using (form)
        {
            tree.SelectedNode = tree.Nodes[1];
            if (!focused)
            {
                Button other = new() { Location = new Point(10, 260) };
                form.Controls.Add(other);
                other.Focus();
            }

            DoEvents();
            Bitmap surface = Snapshot(form, $"treeview-fullrow-selected-{(focused ? "focused" : "unfocused")}");

            // The glyphs: the pixels left of the label that differ from the row's own background (its right end).
            int Glyphs(TreeNode node)
            {
                Rectangle label = node.Bounds;
                Point left = S(tree, new Point(0, label.Y));
                Point right = S(tree, new Point(tree.ClientSize.Width - 2, label.Y + (label.Height / 2)));
                Color back = surface.GetPixel(right.X, right.Y);
                int count = 0;
                for (int y = left.Y + 1; y < left.Y + label.Height - 1; y++)
                {
                    for (int x = left.X; x < left.X + label.X; x++)
                    {
                        Color c = surface.GetPixel(x, y);
                        if (Math.Abs(c.R - back.R) + Math.Abs(c.G - back.G) + Math.Abs(c.B - back.B) > 90)
                        {
                            count++;
                        }
                    }
                }

                return count;
            }

            int unselected = Glyphs(tree.Nodes[0]);
            int selected = Glyphs(tree.Nodes[1]);
            Assert.True(unselected > 40, $"{unselected} glyph pixels on an unselected row");
            Assert.True(selected >= unselected * 0.8, $"{selected} glyph pixels on the selected row, {unselected} on an unselected row");
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // The complex scenario: 10,000 nodes
    // ---------------------------------------------------------------------------------------------------------

    private const int Roots = 10;
    private const int Branches = 20;
    private const int Leaves = 49;

    /// <summary>10 roots x 20 folders x 49 files = 10,000 nodes on 3 levels.</summary>
    private static TreeNode[] BuildBigTree()
    {
        TreeNode[] roots = new TreeNode[Roots];
        for (int r = 0; r < Roots; r++)
        {
            TreeNode root = new($"Project {r:D2}", 0, 1) { Name = $"p{r}" };
            for (int b = 0; b < Branches; b++)
            {
                TreeNode branch = new($"Folder {r:D2}.{b:D2}", 0, 1);
                TreeNode[] files = new TreeNode[Leaves];
                for (int l = 0; l < Leaves; l++)
                {
                    files[l] = new TreeNode($"file-{r:D2}-{b:D2}-{l:D2}.cs", 2, 2);
                }

                branch.Nodes.AddRange(files);
                root.Nodes.Add(branch);
            }

            roots[r] = root;
        }

        return roots;
    }

    [Fact]
    public void Complex_TenThousandNodes()
    {
        (Form form, TreeView tree) = Create(t =>
        {
            t.ImageList = CreateImages();
            t.CheckBoxes = true;
            t.LabelEdit = true;
            t.HideSelection = false;
        }, new Size(300, 280));

        using (form)
        {
            Stopwatch sw = Stopwatch.StartNew();

            // Bulk insert.
            TreeNode[] roots = BuildBigTree();
            long build = sw.ElapsedMilliseconds;
            sw.Restart();
            tree.BeginUpdate();
            tree.Nodes.AddRange(roots);
            tree.EndUpdate();
            long insert = sw.ElapsedMilliseconds;
            Assert.Equal(Roots * (1 + (Branches * (1 + Leaves))), tree.GetNodeCount(includeSubTrees: true));
            Assert.Equal(10_010, tree.GetNodeCount(includeSubTrees: true));

            sw.Restart();
            DoEvents();
            long firstPaint = sw.ElapsedMilliseconds;

            // Expand all: 10,210 rows.
            sw.Restart();
            tree.BeginUpdate();
            tree.ExpandAll();
            tree.EndUpdate();
            DoEvents();
            long expandAll = sw.ElapsedMilliseconds;
            Assert.Equal(10_010, tree.VisibleRowsForTest());

            // Scrolling with EnsureVisible.
            TreeNode last = roots[^1].LastNode!.LastNode!;
            sw.Restart();
            last.EnsureVisible();
            DoEvents();
            long ensureVisible = sw.ElapsedMilliseconds;
            Assert.True(last.IsVisible);
            Assert.Same(last, tree.GetNodeAt(last.Bounds.X + 2, last.Bounds.Y + 2));
            TreeNode middle = roots[5].Nodes[10].Nodes[20];
            middle.EnsureVisible();
            Assert.True(middle.IsVisible);
            Assert.Equal(TreeViewHitTestLocations.Label, tree.HitTest(middle.Bounds.X + 3, middle.Bounds.Y + 3).Location);

            // Keyboard navigation across levels.
            tree.SelectedNode = middle;
            Press(form, Keys.Left);
            Assert.Same(roots[5].Nodes[10], tree.SelectedNode);
            Press(form, Keys.Left);
            Assert.False(roots[5].Nodes[10].IsExpanded);
            Press(form, Keys.Down);
            Assert.Same(roots[5].Nodes[11], tree.SelectedNode);
            Press(form, Keys.Right);
            Press(form, Keys.Right);
            Assert.Same(roots[5].Nodes[11].Nodes[0], tree.SelectedNode);
            sw.Restart();
            Press(form, Keys.End);
            Press(form, Keys.Home);
            for (int i = 0; i < 20; i++)
            {
                Press(form, Keys.PageDown);
            }

            long keyboard = sw.ElapsedMilliseconds;
            Assert.True(tree.SelectedNode!.IsVisible);

            // Type-ahead jumps to the next visible match.
            Press(form, Keys.Home);
            W(form).Type("Pro");
            DoEvents();
            Assert.Same(roots[1], tree.SelectedNode);

            // Collapse all, expand one branch.
            sw.Restart();
            tree.CollapseAll();
            DoEvents();
            long collapseAll = sw.ElapsedMilliseconds;
            Assert.Equal(Roots, tree.VisibleRowsForTest());
            roots[0].Expand();
            roots[0].Nodes[0].Expand();
            roots[0].Nodes[1].Expand();

            // Check boxes and label edit.
            roots[0].Nodes[0].Nodes[1].Checked = true;
            roots[0].Nodes[1].Checked = true;
            tree.SelectedNode = roots[0].Nodes[0].Nodes[2];
            tree.SelectedNode.BeginEdit();
            W(form).Type("renamed");
            Press(form, Keys.Enter);
            Assert.Equal("renamed", roots[0].Nodes[0].Nodes[2].Text);
            tree.SelectedNode.BeginEdit();
            W(form).Type("cancelled");
            Press(form, Keys.Escape);
            Assert.Equal("renamed", roots[0].Nodes[0].Nodes[2].Text);

            // Sorting 10,000 nodes.
            sw.Restart();
            tree.TreeViewNodeSorter = new ReverseSorter();
            long sort = sw.ElapsedMilliseconds;
            Assert.Equal("Project 09", tree.Nodes[0].Text);
            tree.Sorted = false;
            tree.TreeViewNodeSorter = null;
            tree.BeginUpdate();
            tree.Nodes.Clear();
            tree.Nodes.AddRange(BuildBigTree());
            tree.EndUpdate();
            roots = [.. tree.Nodes.Cast<TreeNode>()];
            roots[0].Expand();
            roots[0].Nodes[0].Expand();
            roots[0].Nodes[1].Expand();
            roots[0].Nodes[0].Nodes[1].Checked = true;
            roots[0].Nodes[1].Checked = true;
            roots[0].Nodes[0].Nodes[2].Text = "renamed.cs";
            tree.SelectedNode = roots[0].Nodes[0].Nodes[2];
            tree.TopNode = roots[0];

            // Paint timing with 10,000 expanded rows.
            tree.ExpandAll();
            tree.TopNode = roots[0];
            DoEvents();
            sw.Restart();
            for (int i = 0; i < 10; i++)
            {
                tree.Invalidate();
                DoEvents();
            }

            long paint = sw.ElapsedMilliseconds / 10;
            tree.CollapseAll();
            roots[0].Expand();
            roots[0].Nodes[0].Expand();
            roots[0].Nodes[1].Expand();
            tree.SelectedNode = roots[0].Nodes[0].Nodes[2];
            tree.TopNode = roots[0];
            Press(form, Keys.Down);
            Press(form, Keys.Up);
            DoEvents();

            _output.WriteLine($"build {build} ms, insert {insert} ms, first paint {firstPaint} ms, expand all {expandAll} ms, ensure visible {ensureVisible} ms, 22 keys {keyboard} ms, collapse all {collapseAll} ms, sort {sort} ms, paint {paint} ms");
            Assert.True(insert < 2000, $"bulk insert took {insert} ms");
            Assert.True(expandAll < 3000, $"expand all took {expandAll} ms");
            Assert.True(paint < 500, $"paint took {paint} ms");

            // Snapshots in several themes.
            foreach (string theme in new[] { "windows11-light", "windows11-dark", "classic", "macos-light" })
            {
                Application.SetTheme(theme);
                DoEvents();
                Snapshot(form, $"treeview-complex-{theme}");
            }

            Application.ResetTheme();

            // Classic lines with visual styles off.
            tree.CheckBoxes = false;
            tree.ImageList = null;
            Application.SetTheme("classic");
            DoEvents();
            Snapshot(form, "treeview-complex-classic-lines");
            Application.ResetTheme();
        }
    }

    [Fact]
    public void NodeSetByIndex_InNodeWithoutTreeView_ReplacesTheNode()
    {
        TreeNode parent = new("parent");
        TreeNode first = parent.Nodes.Add("first");
        parent.Nodes.Add("second");
        TreeNode replacement = new("replacement");

        parent.Nodes[0] = replacement;

        Assert.Equal(["replacement", "second"], parent.Nodes.Cast<TreeNode>().Select(n => n.Text));
        Assert.Same(parent, replacement.Parent);
        Assert.Null(first.Parent);

        // The same node again: nothing to do.
        parent.Nodes[0] = replacement;
        Assert.Equal(2, parent.Nodes.Count);
        Assert.Same(replacement, parent.Nodes[0]);
    }

    private static void AssertNodes(TreeNode parent, params string[] expected)
    {
        Assert.Equal(expected, parent.Nodes.Cast<TreeNode>().Select(n => n.Text));
        Assert.All(parent.Nodes.Cast<TreeNode>(), n => Assert.Same(parent, n.Parent));
        Assert.Equal(Enumerable.Range(0, expected.Length), parent.Nodes.Cast<TreeNode>().Select(n => n.Index));
    }

    [Fact]
    public void NodeSetByIndex_ToAnotherNodeOfTheSameParent_WithoutTreeView_ExchangesThem()
    {
        TreeNode parent = new("parent");
        parent.Nodes.AddRange([new TreeNode("a"), new TreeNode("b"), new TreeNode("c"), new TreeNode("d")]);
        TreeNodeCollection nodes = parent.Nodes;

        nodes[0] = nodes[3];
        AssertNodes(parent, "d", "b", "c", "a");

        // The usual ways to swap: with a tuple and with a variable.
        (nodes[0], nodes[3]) = (nodes[3], nodes[0]);
        AssertNodes(parent, "a", "b", "c", "d");
        TreeNode saved = nodes[1];
        nodes[1] = nodes[2];
        nodes[2] = saved;
        AssertNodes(parent, "a", "c", "b", "d");

        // A rotation.
        (nodes[0], nodes[1], nodes[2]) = (nodes[1], nodes[2], nodes[0]);
        AssertNodes(parent, "c", "b", "a", "d");

        // The nodes work in a tree view afterwards.
        using TreeView tree = new();
        tree.Nodes.Add(parent);
        tree.CreateControl();
        AssertNodes(parent, "c", "b", "a", "d");
    }

    [Fact]
    public void NodeSetByIndex_ToItsParent_WithoutTreeView_ThrowsAndChangesNothing()
    {
        TreeNode parent = new("parent");
        parent.Nodes.Add("a");

        Assert.Throws<ArgumentException>(() => parent.Nodes[0] = parent);
        AssertNodes(parent, "a");
    }
}

internal static class TreeViewTestExtensions
{
    internal static void CheckInvariants(this TreeView tree, string where)
    {
        Check(tree.Nodes);
        void Check(TreeNodeCollection nodes)
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i] is null)
                {
                    throw new InvalidOperationException($"{where}: null child {i}/{nodes.Count}");
                }

                Check(nodes[i].Nodes);
            }
        }
    }

    /// <summary>The number of visible rows (the expanded part of the tree).</summary>
    internal static int VisibleRowsForTest(this TreeView tree)
    {
        int count = 0;
        for (TreeNode? node = tree.Nodes.Count > 0 ? tree.Nodes[0] : null; node is not null; node = node.NextVisibleNode)
        {
            count++;
        }

        return count;
    }
}
