// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Design;
using System.Globalization;

namespace System.Windows.Forms.Design;

/// <summary>
///  Edits the nodes of a <see cref="TreeView"/> (or of a node) in the Tree Node Editor: a tree of copies of the nodes
///  with Add Root, Add Child, Delete, the order among siblings and promote and demote (a level up or down), and a property grid for the selected node. OK
///  replaces the nodes of the collection with the edited copies; Cancel leaves it untouched. WinForms-NT: written for
///  this assembly.
/// </summary>
internal sealed class TreeNodeCollectionEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: true);

    private static async Task<object?> NTEditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value, bool nonBlocking)
    {
        if (value is not TreeNodeCollection nodes)
        {
            return value;
        }

        // The tree the nodes belong to: its image lists show the nodes' images in the dialog too.
        TreeView? owner = context?.Instance as TreeView ?? (context?.Instance as TreeNode)?.TreeView ?? (nodes.Count > 0 ? nodes[0].TreeView : null);
        using TreeNodeDialog dialog = new(nodes, owner);
        DialogResult result = await NTEditorAsync.ShowDialog(NTEditorUI.Service(provider), dialog, nonBlocking).ConfigureAwait(true);
        if (result != DialogResult.OK)
        {
            return value;
        }

        TreeNode[] edited = dialog.TakeNodes();
        context?.OnComponentChanging();
        nodes.Clear();
        nodes.AddRange(edited);
        context?.OnComponentChanged();
        return value;
    }
}

/// <summary>The Tree Node Editor dialog of <see cref="TreeNodeCollectionEditor"/>.</summary>
internal sealed class TreeNodeDialog : Form
{
    private readonly TreeView _tree;
    private readonly PropertyGrid _grid;
    private readonly Button _addChild;
    private readonly Button _delete;
    private readonly Button _up;
    private readonly Button _down;
    private readonly Button _promote;
    private readonly Button _demote;
    private readonly ToolTip _tips = new();
    private int _created;

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tips.Dispose();
        }

        base.Dispose(disposing);
    }

    public TreeNodeDialog(TreeNodeCollection nodes, TreeView? owner)
    {
        const int M = NTEditorUI.Margin;
        const int Gap = NTEditorUI.Gap;
        // Classic's layout: the tree under its label with Add Root and Add Child below it, each half as wide as the
        // tree; up, down, promote, demote and delete in a column beside the tree; the properties on the right, down to the row of
        // the two buttons; OK and Cancel in a row of their own. The tree is as wide as the two buttons need in the
        // language shown.
        const int Arrow = 26;
        int addWidth = Math.Max(NTEditorUI.ButtonWidthFor(SR.NTTreeNodeEditor_AddRoot, 131), NTEditorUI.ButtonWidthFor(SR.NTTreeNodeEditor_AddChild, 131));
        int treeWidth = 2 * addWidth + Gap + 6;
        NTEditorUI.Dialog(this, SR.NTTreeNodeEditor_Title, new Size(M + treeWidth + Gap + Arrow + 26 + 274 + M, 366), sizable: true);
        Size client = ClientSize;
        int bottom = client.Height - M - NTEditorUI.ButtonHeight;
        int row = bottom - Gap - 3 - NTEditorUI.ButtonHeight;
        int treeBottom = row - Gap;
        int treeTop = M + NTEditorUI.LabelHeight;

        Label prompt = NTEditorUI.Label(SR.NTTreeNodeEditor_Nodes, M, M, treeWidth);
        _tree = new TreeView
        {
            Name = "nodes",
            HideSelection = false,
            Bounds = new Rectangle(M, treeTop, treeWidth, treeBottom - treeTop),
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left,
            ImageList = owner?.ImageList,
            StateImageList = owner?.StateImageList,
        };
        int step = NTEditorUI.ButtonHeight + Gap;
        _up = NTEditorUI.GlyphButton("up", NTEditorUI.Glyph.Up, SR.NTCollectionEditor_MoveUp, new Rectangle(_tree.Right + Gap, treeTop, Arrow, NTEditorUI.ButtonHeight), () => MoveSelected(-1));
        _down = NTEditorUI.GlyphButton("down", NTEditorUI.Glyph.Down, SR.NTCollectionEditor_MoveDown, new Rectangle(_tree.Right + Gap, treeTop + step, Arrow, NTEditorUI.ButtonHeight), () => MoveSelected(1));
        _promote = NTEditorUI.GlyphButton("promote", NTEditorUI.Glyph.Left, SR.NTTreeNodeEditor_Promote, new Rectangle(_tree.Right + Gap, treeTop + 2 * step, Arrow, NTEditorUI.ButtonHeight), PromoteSelected);
        _demote = NTEditorUI.GlyphButton("demote", NTEditorUI.Glyph.Right, SR.NTTreeNodeEditor_Demote, new Rectangle(_tree.Right + Gap, treeTop + 3 * step, Arrow, NTEditorUI.ButtonHeight), DemoteSelected);
        _delete = NTEditorUI.GlyphButton("delete", NTEditorUI.Glyph.Delete, NTEditorUI.Plain(SR.NTTreeNodeEditor_Delete), new Rectangle(_tree.Right + Gap, treeTop + 4 * step, Arrow, NTEditorUI.ButtonHeight), DeleteSelected);
        _tips.SetToolTip(_up, SR.NTCollectionEditor_MoveUp);
        _tips.SetToolTip(_down, SR.NTCollectionEditor_MoveDown);
        _tips.SetToolTip(_promote, SR.NTTreeNodeEditor_Promote);
        _tips.SetToolTip(_demote, SR.NTTreeNodeEditor_Demote);
        _tips.SetToolTip(_delete, NTEditorUI.Plain(SR.NTTreeNodeEditor_Delete));

        Button addRoot = NTEditorUI.Button("addRoot", SR.NTTreeNodeEditor_AddRoot, new Rectangle(M, row, treeWidth / 2 - 3, NTEditorUI.ButtonHeight), AddRoot);
        _addChild = NTEditorUI.Button("addChild", SR.NTTreeNodeEditor_AddChild, new Rectangle(_tree.Right - (treeWidth / 2 - 3), row, treeWidth / 2 - 3, NTEditorUI.ButtonHeight), AddChild);
        addRoot.Anchor = _addChild.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;

        int gridLeft = _up.Right + 26;
        Label propertiesLabel = NTEditorUI.Label(SR.NTTreeNodeEditor_Properties, gridLeft, M, client.Width - M - gridLeft);
        _grid = new PropertyGrid
        {
            Name = "properties",
            Bounds = new Rectangle(gridLeft, treeTop, client.Width - M - gridLeft, row + NTEditorUI.ButtonHeight - treeTop),
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
        };

        Controls.AddRange([prompt, _tree, _up, _down, _promote, _demote, addRoot, _addChild, _delete, propertiesLabel, _grid]);
        NTEditorUI.OkCancel(this);

        foreach (TreeNode node in nodes)
        {
            _tree.Nodes.Add((TreeNode)node.Clone());
        }

        _created = CountNodes(_tree.Nodes);
        _tree.ExpandAll();
        _tree.AfterSelect += (_, _) => SelectionChanged();
        _tree.KeyDown += (_, e) =>
        {
            if (e.KeyData == Keys.Delete)
            {
                e.Handled = true;
                DeleteSelected();
            }
        };
        _grid.PropertyValueChanged += (_, _) => _tree.Invalidate();
        if (_tree.Nodes.Count > 0)
        {
            _tree.SelectedNode = _tree.Nodes[0];
        }

        SelectionChanged();
    }

    /// <summary>The tree edited (for tests).</summary>
    internal TreeView Tree => _tree;

    /// <summary>
    ///  The edited root nodes, as copies that belong to no tree: they can join another, whatever became of the
    ///  dialog's tree (closed, disposed) in the meantime.
    /// </summary>
    public TreeNode[] TakeNodes()
    {
        return [.. _tree.Nodes.Cast<TreeNode>().Select(node => (TreeNode)node.Clone())];
    }

    private static int CountNodes(TreeNodeCollection nodes)
    {
        int count = nodes.Count;
        foreach (TreeNode node in nodes)
        {
            count += CountNodes(node.Nodes);
        }

        return count;
    }

    /// <summary>A node named Node and a number that no node of the dialog has as its name or its text.</summary>
    private TreeNode NewNode()
    {
        HashSet<string> used = new(StringComparer.OrdinalIgnoreCase);
        CollectNames(_tree.Nodes, used);
        string name;
        do
        {
            name = string.Format(CultureInfo.InvariantCulture, "Node{0}", _created++);
        }
        while (used.Contains(name));

        return new TreeNode(name) { Name = name };
    }

    private static void CollectNames(TreeNodeCollection nodes, HashSet<string> names)
    {
        foreach (TreeNode node in nodes)
        {
            names.Add(node.Name);
            names.Add(node.Text);
            CollectNames(node.Nodes, names);
        }
    }

    private void AddRoot() => Select(_tree.Nodes[_tree.Nodes.Add(NewNode())]);

    private void AddChild()
    {
        if (_tree.SelectedNode is { } parent)
        {
            TreeNode child = NewNode();
            parent.Nodes.Add(child);
            parent.Expand();
            Select(child);
        }
    }

    private void DeleteSelected()
    {
        if (_tree.SelectedNode is not { } node)
        {
            return;
        }

        // The selection goes to the next sibling, else the previous one, else the parent.
        TreeNode? next = node.NextNode ?? node.PrevNode ?? node.Parent;
        node.Remove();
        Select(next);
    }

    private void MoveSelected(int by)
    {
        if (_tree.SelectedNode is not { } node)
        {
            return;
        }

        TreeNodeCollection siblings = node.Parent?.Nodes ?? _tree.Nodes;
        int index = siblings.IndexOf(node);
        int to = index + by;
        if (to < 0 || to >= siblings.Count)
        {
            return;
        }

        siblings.RemoveAt(index);
        siblings.Insert(to, node);
        Select(node);
    }

    /// <summary>Promote: the node leaves its parent and follows it, among the parent's siblings.</summary>
    private void PromoteSelected()
    {
        if (_tree.SelectedNode is not { Parent: { } parent } node)
        {
            return;
        }

        TreeNodeCollection siblings = parent.Parent?.Nodes ?? _tree.Nodes;
        node.Remove();
        siblings.Insert(siblings.IndexOf(parent) + 1, node);
        Select(node);
    }

    /// <summary>Demote: the node becomes the last child of the sibling above it.</summary>
    private void DemoteSelected()
    {
        if (_tree.SelectedNode is not { PrevNode: { } previous } node)
        {
            return;
        }

        node.Remove();
        previous.Nodes.Add(node);
        previous.Expand();
        Select(node);
    }

    private void Select(TreeNode? node)
    {
        _tree.SelectedNode = node;
        SelectionChanged();
    }

    private void SelectionChanged()
    {
        TreeNode? node = _tree.SelectedNode;
        _grid.SelectedObject = node;
        _addChild.Enabled = _delete.Enabled = node is not null;
        TreeNodeCollection? siblings = node is null ? null : node.Parent?.Nodes ?? _tree.Nodes;
        int index = siblings?.IndexOf(node!) ?? -1;
        _up.Enabled = index > 0;
        _down.Enabled = siblings is not null && index < siblings.Count - 1;
        _promote.Enabled = node?.Parent is not null;
        _demote.Enabled = node?.PrevNode is not null;
    }
}
