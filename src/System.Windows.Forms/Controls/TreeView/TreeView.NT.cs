// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms.VisualStyles;

namespace System.Windows.Forms;

// The managed replacement of the native SysTreeView32 control behind TreeView: the item state (selection, expanded
// state, hot item, drop highlight), the layout (a cached flattened list of the visible rows, indent, item height,
// state and normal images, label widths), painting (only the rows in the clip), scrolling with managed scroll bars in
// the non-client area, keyboard and mouse handling, label editing with a TextBox overlay, drag detection, node
// tooltips, and the notifications (TVN_*) that upstream TreeView turned into events.
public partial class TreeView
{
    // Gap between the normal image and the label (MAGIC_INDENT of comctl32).
    private const int ImageGap = 3;

    // Margin on each side of the label text (g_cxLabelMargin).
    private const int LabelMargin = 2;

    // The size of the state image column (16x16 state images, like TreeView.StateImageSize).
    private const int StateImageWidth = 16;

    private const TextFormatFlags LabelFormat = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;

    // TVGN_CARET, TVGN_DROPHILITE and the hot (TVS_TRACKSELECT) item.
    internal TreeNode? _ntCaret;
    private TreeNode? _ntDropHighlight;
    private TreeNode? _ntHotNode;
    private TreeNode? _ntHotButton;

    // The flattened list of the visible rows (the realized nodes whose ancestors are all expanded) and their levels.
    private readonly List<TreeNode> _ntRows = [];
    private readonly List<int> _ntRowLevels = [];
    private bool _ntRowsDirty = true;
    private int _ntRowsVersion;

    // Layout: content width, scroll position (rows / pixels), scroll bars.
    private bool _ntLayoutDirty = true;
    private bool _ntInLayout;
    private bool _ntLayoutPosted;
    private int _ntItemHeight = 1;
    private int _ntContentWidth;
    private int _ntTopRow;
    private int _ntScrollX;
    private bool _ntVBarShown;
    private bool _ntHBarShown;
    private NTScrollBar? _ntVBar;
    private NTScrollBar? _ntHBar;
    private NTScrollBar? _ntMouseBar;

    // Mouse.
    private TreeNode? _ntMouseDownNode;
    private TreeNode? _ntPressNode;
    private Point _ntPressPoint;
    private MouseButtons _ntPressButton;
    private bool _ntEditOnMouseUp;
    private NTTimer? _ntEditTimer;
    private TreeNode? _ntEditTimerNode;

    // Type-ahead search.
    private string _ntSearch = string.Empty;
    private long _ntSearchTicks;

    // NodeMouseHover and node tooltips.
    private TreeNode? _ntMouseNode;
    private NTTimer? _ntHoverTimer;
    private NTTimer? _ntToolTipTimer;
    private ToolTip? _ntNodeToolTip;
    private TreeNode? _ntToolTipNode;

    // Label editing.
    private NTLabelEditBox? _ntEditBox;
    private bool _ntEndingEdit;

    // ------------------------------------------------------------------------------------------------------------
    // Members kept for source compatibility
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>Not used: kept for source compatibility (the tree-view control is managed).</summary>
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override CreateParams CreateParams
    {
        get
        {
            // RightToLeftLayout: WS_EX_LAYOUTRTL (mirrored, see Control.IsMirrored).
            CreateParams cp = base.CreateParams;
            cp.ExStyle = NTApplyRightToLeftLayout(cp.ExStyle, RightToLeftLayout);
            return cp;
        }
    }

    /// <summary>Not supported: kept for source compatibility. Window messages do not exist.</summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void WndProc(ref Message m) => base.WndProc(ref m);

    protected override void CreateHandle() => base.CreateHandle();

    // WinForms-NT: the nodes are exposed by NTTreeViewAccessibleObject (Accessibility/NTItemAccessibleObjects.cs); the
    // UI Automation providers of upstream (TreeViewAccessibleObject, TreeNodeAccessibleObject) are not ported.
    protected override AccessibleObject CreateAccessibilityInstance() => new NTTreeViewAccessibleObject(this);

    // ------------------------------------------------------------------------------------------------------------
    // Properties support
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The smallest indent TVM_SETINDENT accepts.</summary>
    internal int NTMinimumIndent => _imageList is { } imageList ? imageList.ImageSize.Width : ImageGap;

    private int NTIndent => Math.Max(Indent, NTMinimumIndent);

    /// <summary>The item height the control computes (TVM_GETITEMHEIGHT when ItemHeight was not set).</summary>
    internal int NTNaturalItemHeight
    {
        get
        {
            // Without TVS_NONEVENHEIGHT the height is even (rounded down, like comctl32).
            int height = (FontHeight + 3) & ~1;
            if (_imageList is { } imageList)
            {
                height = Math.Max(height, imageList.ImageSize.Height);
            }

            if (CheckBoxes || _stateImageList is { Images.Count: > 0 })
            {
                height = Math.Max(height, StateImageWidth);
            }

            return height;
        }
    }

    /// <summary>A style that the native control read from its window style changed.</summary>
    private void NTOnStyleChanged()
    {
        if (!FullRowSelect || !HotTracking)
        {
            _ntHotNode = null;
        }

        NTInvalidateLayout();
        NTUpdateNonClient();
        Invalidate();
    }

    private void NTOnImagesChanged()
    {
        NTInvalidateLayout();
        Invalidate();
    }

    private void ImageListRecreateHandle(object? sender, EventArgs e) => NTOnImagesChanged();

    private void ImageListChangedHandle(object? sender, EventArgs e) => NTOnImagesChanged();

    private void StateImageListRecreateHandle(object? sender, EventArgs e) => NTOnImagesChanged();

    private void StateImageListChangedHandle(object? sender, EventArgs e) => NTOnImagesChanged();

    /// <summary>The first visible row (TVGN_FIRSTVISIBLE).</summary>
    private TreeNode? NTTopNode
    {
        get
        {
            NTEnsureLayout();
            return _ntTopRow < _ntRows.Count ? _ntRows[_ntTopRow] : null;
        }
    }

    /// <summary>TVM_SELECTITEM(TVGN_FIRSTVISIBLE): scrolls so that the node is at the top, if possible.</summary>
    private void NTSetTopNode(TreeNode? node)
    {
        if (node is null || node.HTREEITEMInternal == 0)
        {
            return;
        }

        NTExpandParents(node);
        NTEnsureLayout();
        int row = NTRowOf(node);
        if (row >= 0)
        {
            NTScrollTo(row, _ntScrollX);
        }
    }

    /// <summary>TVM_GETVISIBLECOUNT: the number of rows that fit entirely in the client area.</summary>
    private int NTVisibleCount
    {
        get
        {
            NTEnsureLayout();
            return ClientSize.Height / _ntItemHeight;
        }
    }

    /// <summary>
    ///  Called by ToolTip to poke in that Tooltip into this ComCtl so that the Native ChildToolTip is not exposed.
    /// </summary>
    internal override void SetToolTip(ToolTip toolTip)
    {
        if (toolTip is null || !ShowNodeToolTips)
        {
            return;
        }

        _controlToolTipText = toolTip.GetToolTip(this);
    }

    internal override bool NTShowsToolTipAt(Point screenPoint)
    {
        // The control's tooltip is not shown over nodes that show their own tip.
        if (ShowNodeToolTips && NTHitTest(PointToClient(screenPoint), out _) is { } node && !string.IsNullOrEmpty(node.ToolTipText))
        {
            return false;
        }

        return base.NTShowsToolTipAt(screenPoint);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Events (the TVN_* notifications) and their UIA parts
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Raises the afterLabelEdit event.
    /// </summary>
    protected virtual void OnAfterLabelEdit(NodeLabelEditEventArgs e) =>
        _onAfterLabelEdit?.Invoke(this, e);

    /// <summary>
    ///  Raises the afterCheck event.
    /// </summary>
    protected virtual void OnAfterCheck(TreeViewEventArgs e) =>
        _onAfterCheck?.Invoke(this, e);

    /// <summary>
    ///  Raises the afterCollapse event.
    /// </summary>
    protected internal virtual void OnAfterCollapse(TreeViewEventArgs e) =>
        _onAfterCollapse?.Invoke(this, e);

    /// <summary>
    ///  Raises the afterExpand event.
    /// </summary>
    protected virtual void OnAfterExpand(TreeViewEventArgs e) =>
        _onAfterExpand?.Invoke(this, e);

    /// <summary>
    ///  Raises the afterSelect event.
    /// </summary>
    protected virtual void OnAfterSelect(TreeViewEventArgs e) =>
        _onAfterSelect?.Invoke(this, e);

    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Advanced)]
    protected virtual void OnRightToLeftLayoutChanged(EventArgs e)
    {
        if (GetAnyDisposingInHierarchy())
        {
            return;
        }

        if (RightToLeft == RightToLeft.Yes)
        {
            RecreateHandle();
        }

        _onRightToLeftLayoutChanged?.Invoke(this, e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        NotifyAboutGotFocus(SelectedNode);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        NotifyAboutLostFocus(SelectedNode);
    }

    /// <summary>
    ///  Generates colors for each item. This can be overridden to provide colors on a per state/per node
    ///  basis, rather than using the ForeColor/BackColor/NodeFont properties on TreeNode.
    /// </summary>
    protected OwnerDrawPropertyBag GetItemRenderStyles(TreeNode? node, int state)
    {
        OwnerDrawPropertyBag retval = new();
        if (node is null || node._propBag is null)
        {
            return retval;
        }

        // we only change colors if we're displaying things normally (CDIS_SELECTED, CDIS_GRAYED, CDIS_HOT, CDIS_DISABLED)
        if ((state & (0x0001 | 0x0002 | 0x0040 | 0x0004)) == 0)
        {
            retval.ForeColor = node._propBag.ForeColor;
            retval.BackColor = node._propBag.BackColor;
        }

        retval.Font = node._propBag.Font;
        return retval;
    }

    /// <summary>
    ///  Defined so that a  tree node can use it
    /// </summary>
    private bool NTRaiseBeforeSelect(TreeNode node, TreeViewAction action)
    {
        // TVN_SELCHANGING
        if (_treeViewState[TREEVIEWSTATE_ignoreSelects])
        {
            return false;
        }

        if (action == TreeViewAction.ByKeyboard)
        {
            NotifyAboutLostFocus(SelectedNode);
        }

        TreeViewCancelEventArgs e = new(node, false, action);
        OnBeforeSelect(e);
        return !e.Cancel;
    }

    private void NTRaiseAfterSelect(TreeNode node, TreeViewAction action)
    {
        // TVN_SELCHANGED: if called from the TreeNodeCollection.Clear() then return.
        if (_nodesCollectionClear)
        {
            return;
        }

        if (action == TreeViewAction.ByKeyboard)
        {
            NotifyAboutGotFocus(node);
        }

        OnAfterSelect(new TreeViewEventArgs(node, action));
    }

    // ------------------------------------------------------------------------------------------------------------
    // Handle creation: realizing the nodes
    // ------------------------------------------------------------------------------------------------------------

    protected override void OnHandleCreated(EventArgs e)
    {
        if (!IsHandleCreated)
        {
            base.OnHandleCreated(e);
            return;
        }

        TreeNode? savedSelectedNode = _selectedNode;
        _selectedNode = null;

        base.OnHandleCreated(e);

        if (_indent != -1)
        {
            _indent = Math.Max(_indent, NTMinimumIndent);
        }

        _ntRowsDirty = true;
        _ntLayoutDirty = true;
        _root.Realize(insertFirst: false);

        if (_topNode is { } top)
        {
            _topNode = null;
            NTSetTopNode(top);
        }

        SelectedNode = savedSelectedNode;
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        _selectedNode = SelectedNode;
        NTEndEdit(cancel: true);
        NTHideNodeToolTip();
        _root.NTUnrealize();
        _nodesByHandle.Clear();
        _ntCaret = null;
        _ntDropHighlight = null;
        _ntHotNode = null;
        _ntHotButton = null;
        _ntPressNode = null;
        _ntMouseDownNode = null;
        _ntMouseNode = null;
        _ntTopRow = 0;
        _ntScrollX = 0;
        _ntRowsDirty = true;
        _ntLayoutDirty = true;
        base.OnHandleDestroyed(e);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Node notifications (TVM_INSERTITEM, TVM_DELETEITEM, TVM_SETITEM)
    // ------------------------------------------------------------------------------------------------------------

    internal void NTOnNodeInserted(TreeNode node)
    {
        NTInvalidateRows();
    }

    /// <summary>A realized node and its subtree are about to be removed (TVM_DELETEITEM).</summary>
    internal void NTOnNodeRemoving(TreeNode node)
    {
        if (_editNode is { } editing && IsInSubtree(editing, node))
        {
            NTEndEdit(cancel: true);
        }

        if (IsInSubtree(_ntHotNode, node))
        {
            _ntHotNode = null;
        }

        if (IsInSubtree(_ntHotButton, node))
        {
            _ntHotButton = null;
        }

        if (IsInSubtree(_ntDropHighlight, node))
        {
            _ntDropHighlight = null;
        }

        if (IsInSubtree(_ntPressNode, node))
        {
            _ntPressNode = null;
        }

        if (IsInSubtree(_ntMouseDownNode, node))
        {
            _ntMouseDownNode = null;
        }

        if (IsInSubtree(_ntMouseNode, node))
        {
            _ntMouseNode = null;
        }

        if (IsInSubtree(_ntToolTipNode, node))
        {
            NTHideNodeToolTip();
        }

        if (IsInSubtree(_ntCaret, node))
        {
            // The control selects another item: the next sibling, the previous one, or the parent.
            TreeNode? parent = node._parent == _root ? null : node._parent;
            TreeNode? replacement = _nodesCollectionClear ? parent : node.NextNode ?? node.PrevNode ?? parent;
            if (_nodesCollectionClear || replacement is null || !NTSelectNode(replacement, TreeViewAction.Unknown, ensureVisible: false))
            {
                Invalidate();
                _ntCaret = _nodesCollectionClear ? replacement : null;
            }
        }
    }

    /// <summary>A realized node was unlinked from its parent.</summary>
    internal void NTOnNodeRemoved(TreeNode node, TreeNode? oldParent)
    {
        // An item without children cannot stay expanded.
        if (oldParent is not null && oldParent != _root && oldParent._childCount == 0)
        {
            oldParent.NTExpandedState = false;
        }

        NTInvalidateRows();
    }

    /// <summary>The text, images or state of a node changed (TVM_SETITEM).</summary>
    internal void NTOnNodeChanged(TreeNode node, bool textChanged)
    {
        if (textChanged)
        {
            node._ntTextWidth = -1;
            NTInvalidateLayout();
        }

        NTInvalidateNode(node);
    }

    private static bool IsInSubtree(TreeNode? candidate, TreeNode root)
    {
        for (TreeNode? n = candidate; n is not null; n = n._parent)
        {
            if (n == root)
            {
                return true;
            }
        }

        return false;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Expanding and collapsing
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>TVM_EXPAND(TVE_EXPAND) from <see cref="TreeNode.Expand"/>.</summary>
    internal void NTExpand(TreeNode node) => NTToggleExpand(node, expand: true);

    /// <summary>Expands or collapses an item with the TVN_ITEMEXPANDING/TVN_ITEMEXPANDED notifications.</summary>
    private bool NTToggleExpand(TreeNode node, bool expand)
    {
        if (node.HTREEITEMInternal == 0 || node.NTExpandedState == expand || (expand && node._childCount == 0))
        {
            return false;
        }

        TreeViewCancelEventArgs e = new(node, false, expand ? TreeViewAction.Expand : TreeViewAction.Collapse);
        if (expand)
        {
            OnBeforeExpand(e);
        }
        else
        {
            OnBeforeCollapse(e);
        }

        if (e.Cancel || node.HTREEITEMInternal == 0 || (expand && node._childCount == 0))
        {
            return false;
        }

        NTSetExpanded(node, expand);
        if (expand)
        {
            OnAfterExpand(new TreeViewEventArgs(node, TreeViewAction.Expand));
        }
        else
        {
            OnAfterCollapse(new TreeViewEventArgs(node, TreeViewAction.Collapse));
        }

        return true;
    }

    /// <summary>Changes the expanded state of an item (no notification).</summary>
    internal void NTSetExpanded(TreeNode node, bool expanded)
    {
        if (node.NTExpandedState == expanded)
        {
            return;
        }

        if (_editNode is not null)
        {
            NTEndEdit(cancel: false);
        }

        int row = NTRowOf(node);
        node.NTExpandedState = expanded;
        NTInvalidateRows(invalidate: false);
        if (row >= 0 && IsHandleCreated)
        {
            int y = (row - _ntTopRow) * _ntItemHeight;
            Size client = ClientSize;
            if (y < client.Height)
            {
                Invalidate(new Rectangle(0, Math.Max(0, y), client.Width, client.Height - Math.Max(0, y)));
            }
        }
        else
        {
            Invalidate();
        }

        // Collapsing an item that contains the selection selects the item.
        if (!expanded && _ntCaret is not null && _ntCaret != node && IsInSubtree(_ntCaret, node))
        {
            if (!NTSelectNode(node, TreeViewAction.Unknown, ensureVisible: false))
            {
                _ntCaret = node;
            }
        }
    }

    /// <summary>Expands the collapsed ancestors of a node (with notifications), as TVM_ENSUREVISIBLE does.</summary>
    private void NTExpandParents(TreeNode node)
    {
        Stack<TreeNode> parents = new();
        for (TreeNode? p = node._parent; p is not null && p != _root; p = p._parent)
        {
            if (!p.NTExpandedState)
            {
                parents.Push(p);
            }
        }

        while (parents.Count > 0)
        {
            NTToggleExpand(parents.Pop(), expand: true);
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Selection
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>TVM_SELECTITEM(TVGN_CARET): returns false when BeforeSelect cancelled the change.</summary>
    internal bool NTSelectNode(TreeNode? node, TreeViewAction action, bool ensureVisible)
    {
        if (node is not null && (node.HTREEITEMInternal == 0 || node.TreeView != this))
        {
            return false;
        }

        if (node == _ntCaret)
        {
            if (node is not null && ensureVisible)
            {
                NTEnsureVisible(node);
            }

            return true;
        }

        if (node is not null && !NTRaiseBeforeSelect(node, action))
        {
            return false;
        }

        if (_editNode is not null)
        {
            NTEndEdit(cancel: false);
        }

        TreeNode? old = _ntCaret;
        _ntCaret = node;
        if (old is not null)
        {
            NTInvalidateNode(old);
        }

        if (node is not null)
        {
            if (ensureVisible)
            {
                NTEnsureVisible(node);
            }

            NTInvalidateNode(node);
            NTRaiseAfterSelect(node, action);
        }

        return true;
    }

    /// <summary>TVGN_DROPHILITE (for tests).</summary>
    internal TreeNode? NTDropHighlight => _ntDropHighlight;

    /// <summary>TVM_SELECTITEM(TVGN_DROPHILITE).</summary>
    private void NTSetDropHighlight(TreeNode? node)
    {
        if (_ntDropHighlight == node)
        {
            return;
        }

        if (_ntDropHighlight is { } old)
        {
            NTInvalidateNode(old);
        }

        _ntDropHighlight = node;
        if (node is not null)
        {
            NTInvalidateNode(node);
        }

        if (_ntCaret is { } caret)
        {
            NTInvalidateNode(caret);
        }
    }

    /// <summary>TVM_ENSUREVISIBLE: expands the parents and scrolls the node into view.</summary>
    internal void NTEnsureVisible(TreeNode node)
    {
        if (node.HTREEITEMInternal == 0)
        {
            return;
        }

        NTExpandParents(node);
        NTEnsureLayout();
        int row = NTRowOf(node);
        if (row < 0)
        {
            return;
        }

        int top = _ntTopRow;
        int fullRows = Math.Max(1, ClientSize.Height / _ntItemHeight);
        if (row < top)
        {
            top = row;
        }
        else if (row >= top + fullRows)
        {
            top = row - fullRows + 1;
        }

        int x = _ntScrollX;
        Rectangle text = NTGetNodeBounds(node, textOnly: true);
        int width = ClientSize.Width;
        if (text.Left < 0)
        {
            x += text.Left;
        }
        else if (text.Right > width && width > 0)
        {
            x += Math.Min(text.Right - width, text.Left);
        }

        NTScrollTo(top, x);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Layout
    // ------------------------------------------------------------------------------------------------------------

    private void NTInvalidateRows(bool invalidate = true)
    {
        _ntRowsDirty = true;
        NTInvalidateLayout(invalidate);
    }

    private void NTInvalidateLayout(bool invalidate = true)
    {
        _ntLayoutDirty = true;
        if (!IsHandleCreated)
        {
            return;
        }

        if (invalidate && !IsUpdating())
        {
            Invalidate();
        }

        if (!_ntLayoutPosted)
        {
            _ntLayoutPosted = true;
            BeginInvoke(NTPostedLayout);
        }
    }

    private void NTPostedLayout()
    {
        _ntLayoutPosted = false;
        if (!IsDisposed && IsHandleCreated && !IsUpdating())
        {
            NTEnsureLayout();
        }
    }

    private void NTEnsureRows()
    {
        if (!_ntRowsDirty)
        {
            return;
        }

        _ntRowsDirty = false;
        _ntRowsVersion++;
        _ntRows.Clear();
        _ntRowLevels.Clear();
        AddRows(_root, 0);

        void AddRows(TreeNode parent, int level)
        {
            TreeNode[] children = parent._children;
            int count = parent._childCount;
            for (int i = 0; i < count; i++)
            {
                // TreeNodeCollection.AddRange fills the slots from the last one: they can be empty while it runs
                // (a node realized meanwhile can expand itself and ask for the rows).
                TreeNode? child = children[i];
                if (child is null || child.HTREEITEMInternal == 0)
                {
                    continue;
                }

                child._ntRow = _ntRows.Count;
                child._ntRowVersion = _ntRowsVersion;
                _ntRows.Add(child);
                _ntRowLevels.Add(level);
                if (child.NTExpandedState && child._childCount > 0)
                {
                    AddRows(child, level + 1);
                }
            }
        }
    }

    /// <summary>The row of a node, or -1 when it is not visible (a collapsed ancestor, or not realized).</summary>
    private int NTRowOf(TreeNode node)
    {
        NTEnsureRows();
        return node.HTREEITEMInternal != 0 && node._ntRowVersion == _ntRowsVersion ? node._ntRow : -1;
    }

    /// <summary>Computes the rows, the content width and the scroll bars when something changed.</summary>
    private void NTEnsureLayout()
    {
        NTEnsureRows();
        if (!_ntLayoutDirty || _ntInLayout)
        {
            return;
        }

        _ntInLayout = true;
        try
        {
            _ntLayoutDirty = false;
            _ntItemHeight = Math.Max(1, ItemHeight);
            _ntContentWidth = NTComputeContentWidth();
            NTUpdateScrollBars();
        }
        finally
        {
            _ntInLayout = false;
        }
    }

    private int NTComputeContentWidth()
    {
        int max = 0;
        int count = _ntRows.Count;
        for (int i = 0; i < count; i++)
        {
            Columns c = NTColumns(_ntRows[i], _ntRowLevels[i], scrollX: 0);
            max = Math.Max(max, c.TextRight);
        }

        return max;
    }

    /// <summary>The horizontal layout of a row (TV_GetItemRect).</summary>
    private readonly struct Columns
    {
        internal Columns(int lines, int state, int image, int text, int textRight, bool hasState)
        {
            Lines = lines;
            State = state;
            Image = image;
            Text = text;
            TextRight = textRight;
            HasState = hasState;
        }

        /// <summary>The left of the column of the item's own lines and +/- button.</summary>
        internal int Lines { get; }

        internal int State { get; }

        internal int Image { get; }

        internal int Text { get; }

        internal int TextRight { get; }

        internal bool HasState { get; }
    }

    private bool NTLinesAtRoot => ShowRootLines && (ShowLines || ShowPlusMinus);

    private Columns NTColumns(TreeNode node, int level, int scrollX)
    {
        int indent = NTIndent;
        int lines = (indent * (NTLinesAtRoot ? level : level - 1)) - scrollX;
        int state = lines + indent;
        bool hasState = NTHasStateImage(node);
        int image = state + (hasState ? StateImageWidth : 0);
        int text = image + (_imageList is { } imageList ? imageList.ImageSize.Width + ImageGap : 0);
        int textRight = text + NTTextWidth(node) + (2 * LabelMargin);
        return new Columns(lines, state, image, text, textRight, hasState);
    }

    private bool NTHasStateImage(TreeNode node)
        => CheckBoxes || (_stateImageList is { Images.Count: > 0 } && node.StateImageIndexer.ActualIndex >= 0);

    private Font NTNodeFont(TreeNode node) => node._propBag?.Font ?? Font;

    private int NTTextWidth(TreeNode node)
    {
        Font font = NTNodeFont(node);
        if (node._ntTextWidth >= 0 && ReferenceEquals(node._ntTextWidthFont, font))
        {
            return node._ntTextWidth;
        }

        string text = node.Text;
        int width = text.Length == 0 ? 0 : TextRenderer.MeasureText(text, font, new Size(int.MaxValue, int.MaxValue), LabelFormat).Width;
        node._ntTextWidth = width;
        node._ntTextWidthFont = font;
        return width;
    }

    /// <summary>TVM_GETITEMRECT: the label (text) rectangle or the whole row, in client coordinates.</summary>
    internal Rectangle NTGetNodeBounds(TreeNode node, bool textOnly)
    {
        NTEnsureLayout();
        int row = NTRowOf(node);
        if (row < 0)
        {
            return Rectangle.Empty;
        }

        int y = (row - _ntTopRow) * _ntItemHeight;
        if (!textOnly)
        {
            return new Rectangle(0, y, ClientSize.Width, _ntItemHeight);
        }

        Columns c = NTColumns(node, _ntRowLevels[row], _ntScrollX);
        return new Rectangle(c.Text, y, c.TextRight - c.Text, _ntItemHeight);
    }

    /// <summary>TVGN_NEXTVISIBLE / TVGN_PREVIOUSVISIBLE.</summary>
    internal TreeNode? NTGetVisibleNeighbor(TreeNode node, int delta)
    {
        int row = NTRowOf(node);
        if (row < 0)
        {
            return null;
        }

        row += delta;
        return row >= 0 && row < _ntRows.Count ? _ntRows[row] : null;
    }

    internal void NTInvalidateNode(TreeNode node)
    {
        if (!IsHandleCreated || IsUpdating())
        {
            return;
        }

        if (_ntRowsDirty || _ntLayoutDirty)
        {
            Invalidate();
            return;
        }

        int row = NTRowOf(node);
        if (row < 0)
        {
            return;
        }

        int y = (row - _ntTopRow) * _ntItemHeight;
        Size client = ClientSize;
        if (y + _ntItemHeight > 0 && y < client.Height)
        {
            Invalidate(new Rectangle(0, y, client.Width, _ntItemHeight));
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Hit testing (TVM_HITTEST)
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Gives the information about which part of the treeNode is at the given point.
    /// </summary>
    public TreeViewHitTestInfo HitTest(Point pt) => HitTest(pt.X, pt.Y);

    /// <summary>
    ///  Gives the information about which part of the treeNode is at the given x, y.
    /// </summary>
    public TreeViewHitTestInfo HitTest(int x, int y)
    {
        TreeNode? node = NTHitTest(new Point(x, y), out TreeViewHitTestLocations location);
        return new TreeViewHitTestInfo(node, location);
    }

    /// <summary>
    ///  Returns the TreeNode at the given location in tree view coordinates.
    /// </summary>
    public TreeNode? GetNodeAt(Point pt) => GetNodeAt(pt.X, pt.Y);

    /// <summary>
    ///  Returns the TreeNode at the given location in tree view coordinates.
    /// </summary>
    public TreeNode? GetNodeAt(int x, int y) => NTHitTest(new Point(x, y), out _);

    private TreeNode? NTHitTest(Point p, out TreeViewHitTestLocations location)
    {
        // TVM_HITTEST: the message creates the handle.
        if (!IsHandleCreated && !IsDisposed)
        {
            CreateHandle();
        }

        if (!IsHandleCreated)
        {
            location = TreeViewHitTestLocations.None;
            return null;
        }

        NTEnsureLayout();
        Size client = ClientSize;
        TreeViewHitTestLocations outside = 0;
        if (p.X < 0)
        {
            outside |= TreeViewHitTestLocations.LeftOfClientArea;
        }
        else if (p.X >= client.Width)
        {
            outside |= TreeViewHitTestLocations.RightOfClientArea;
        }

        if (p.Y < 0)
        {
            outside |= TreeViewHitTestLocations.AboveClientArea;
        }
        else if (p.Y >= client.Height)
        {
            outside |= TreeViewHitTestLocations.BelowClientArea;
        }

        if (outside != 0)
        {
            location = outside;
            return null;
        }

        int row = _ntTopRow + (p.Y / _ntItemHeight);
        if (row >= _ntRows.Count)
        {
            location = TreeViewHitTestLocations.None;
            return null;
        }

        TreeNode node = _ntRows[row];
        int level = _ntRowLevels[row];
        Columns c = NTColumns(node, level, _ntScrollX);
        if (p.X < c.Lines)
        {
            location = TreeViewHitTestLocations.Indent;
        }
        else if (p.X < c.State)
        {
            location = node._childCount > 0 && ShowPlusMinus && (NTLinesAtRoot || level > 0)
                ? TreeViewHitTestLocations.PlusMinus
                : TreeViewHitTestLocations.Indent;
        }
        else if (p.X < c.Image)
        {
            location = TreeViewHitTestLocations.StateImage;
        }
        else if (p.X < c.Text)
        {
            location = TreeViewHitTestLocations.Image;
        }
        else if (p.X < c.TextRight)
        {
            location = TreeViewHitTestLocations.Label;
        }
        else
        {
            location = TreeViewHitTestLocations.RightOfLabel;
        }

        return node;
    }

    private static bool IsOnItem(TreeViewHitTestLocations location)
        => (location & (TreeViewHitTestLocations.Image | TreeViewHitTestLocations.Label | TreeViewHitTestLocations.StateImage)) != 0;

    /// <summary>Whether a click at this location acts on the item (TVHT_ONITEM, or the whole row with full row select).</summary>
    private bool NTIsItemHit(TreeViewHitTestLocations location)
        => (location & (TreeViewHitTestLocations.Image | TreeViewHitTestLocations.Label)) != 0
            || (NTFullRowSelect && (location & (TreeViewHitTestLocations.Indent | TreeViewHitTestLocations.RightOfLabel)) != 0);

    /// <summary>TVS_FULLROWSELECT is ignored with TVS_HASLINES.</summary>
    private bool NTFullRowSelect => FullRowSelect && !ShowLines;

    // ------------------------------------------------------------------------------------------------------------
    // Scrolling
    // ------------------------------------------------------------------------------------------------------------

    private void NTScrollTo(int topRow, int scrollX)
    {
        NTEnsureLayout();
        Size client = ClientSize;
        int fullRows = Math.Max(1, client.Height / _ntItemHeight);
        int maxTop = Math.Max(0, _ntRows.Count - fullRows);
        topRow = Math.Clamp(topRow, 0, maxTop);
        int maxX = Math.Max(0, _ntContentWidth - client.Width);
        scrollX = Math.Clamp(scrollX, 0, maxX);
        if (topRow == _ntTopRow && scrollX == _ntScrollX)
        {
            return;
        }

        if (_editNode is not null)
        {
            NTEndEdit(cancel: false);
        }

        NTHideNodeToolTip();
        _ntTopRow = topRow;
        _ntScrollX = scrollX;
        Invalidate();
        NTSyncScrollBarValues();
    }

    private Padding NTBorderPadding => NTBorders.GetPadding(BorderStyle);

    internal override Padding NTNonClientPadding
    {
        get
        {
            Padding padding = NTBorderPadding;
            if (_ntVBarShown)
            {
                padding = NTAddVerticalScrollBar(padding, SystemInformation.VerticalScrollBarWidth);
            }

            if (_ntHBarShown)
            {
                padding.Bottom += SystemInformation.HorizontalScrollBarHeight;
            }

            return padding;
        }
    }

    /// <summary>The scroll bar metrics may have changed (scroll bar mode): show or hide the bars again.</summary>
    internal override void NTOnMetricsChanged() => NTUpdateScrollBars();

    /// <summary>Shows, hides and sets up the scroll bars (what the native control did with SetScrollInfo).</summary>
    private void NTUpdateScrollBars()
    {
        bool showV = false;
        bool showH = false;
        if (Scrollable && IsHandleCreated)
        {
            Padding border = NTBorderPadding;
            int width = Width - border.Horizontal;
            int height = Height - border.Vertical;
            int vWidth = SystemInformation.VerticalScrollBarWidth;
            int hHeight = SystemInformation.HorizontalScrollBarHeight;
            for (int pass = 0; pass < 2; pass++)
            {
                int clientHeight = height - (showH ? hHeight : 0);
                int clientWidth = width - (showV ? vWidth : 0);
                showV = _ntRows.Count > Math.Max(0, clientHeight) / _ntItemHeight;
                showH = _ntContentWidth > clientWidth;
            }
        }

        if (showV != _ntVBarShown || showH != _ntHBarShown)
        {
            _ntVBarShown = showV;
            _ntHBarShown = showH;
            NTUpdateNonClient();
        }

        Size client = ClientSize;
        int fullRows = Math.Max(1, client.Height / _ntItemHeight);
        _ntTopRow = Math.Clamp(_ntTopRow, 0, Math.Max(0, _ntRows.Count - fullRows));
        _ntScrollX = Math.Clamp(_ntScrollX, 0, Math.Max(0, _ntContentWidth - client.Width));
        NTSyncScrollBarValues();
    }

    private void NTSyncScrollBarValues()
    {
        Size client = ClientSize;
        if (_ntVBarShown)
        {
            NTScrollBar bar = NTVBar;
            bar.Minimum = 0;
            bar.Maximum = Math.Max(0, _ntRows.Count - 1);
            bar.PageSize = Math.Max(1, client.Height / _ntItemHeight);
            bar.Enabled = Enabled;
            if (!bar.IsTracking)
            {
                bar.Value = _ntTopRow;
            }
        }

        if (_ntHBarShown)
        {
            NTScrollBar bar = NTHBar;
            bar.Minimum = 0;
            bar.Maximum = Math.Max(0, _ntContentWidth - 1);
            bar.PageSize = Math.Max(1, client.Width);
            bar.Enabled = Enabled;
            if (!bar.IsTracking)
            {
                bar.Value = _ntScrollX;
            }
        }

        if (_ntVBarShown || _ntHBarShown)
        {
            NTInvalidateNonClient();
        }
    }

    internal override NTScrollBar? NTAccessibleScrollBar(bool vertical) => vertical ? _ntVBar : _ntHBar;

    internal override IEnumerable<(NTScrollBar Bar, Point Origin)> NTDragBars
    {
        get
        {
            Point origin = NTWindowOriginOnSurface;
            if ((_ntVBarShown ? _ntVBar : null) is { } vertical)
            {
                yield return (vertical, origin);
            }

            if ((_ntHBarShown ? _ntHBar : null) is { } horizontal)
            {
                yield return (horizontal, origin);
            }
        }
    }

    private NTScrollBar NTVBar => _ntVBar ??= NTCreateBar(vertical: true);

    private NTScrollBar NTHBar => _ntHBar ??= NTCreateBar(vertical: false);

    private NTScrollBar NTCreateBar(bool vertical)
    {
        NTScrollBar bar = new(vertical, _ => NTInvalidateNonClient());
        bar.AttachOverlay(this, vertical ? () => _ntVBarShown : () => _ntHBarShown);
        bar.Scroll += (type, position) => NTOnScroll(vertical, type, position);
        return bar;
    }

    private void NTLayoutScrollBars()
    {
        Padding border = NTBorderPadding;
        Rectangle inner = new(border.Left, border.Top, Width - border.Horizontal, Height - border.Vertical);
        int vWidth = SystemInformation.VerticalScrollBarWidth;
        int hHeight = SystemInformation.HorizontalScrollBarHeight;
        if (_ntVBarShown)
        {
            NTVBar.Bounds = NTVerticalScrollBarBounds(inner, vWidth, Math.Max(0, inner.Height - (_ntHBarShown ? hHeight : 0)));
        }

        if (_ntHBarShown)
        {
            NTHBar.Bounds = new Rectangle(inner.Left + (_ntVBarShown && NTLeftScrollBar ? vWidth : 0), inner.Bottom - hHeight, Math.Max(0, inner.Width - (_ntVBarShown ? vWidth : 0)), hHeight);
        }
    }

    /// <summary>WM_VSCROLL / WM_HSCROLL.</summary>
    private void NTOnScroll(bool vertical, ScrollEventType type, int position)
    {
        if (vertical)
        {
            int page = Math.Max(1, ClientSize.Height / _ntItemHeight);
            int top = _ntTopRow;
            int target = type switch
            {
                ScrollEventType.SmallDecrement => top - 1,
                ScrollEventType.SmallIncrement => top + 1,
                ScrollEventType.LargeDecrement => top - page,
                ScrollEventType.LargeIncrement => top + page,
                ScrollEventType.ThumbTrack or ScrollEventType.ThumbPosition => position,
                ScrollEventType.First => 0,
                ScrollEventType.Last => int.MaxValue,
                _ => top,
            };

            NTScrollTo(target, _ntScrollX);
        }
        else
        {
            int page = Math.Max(1, ClientSize.Width);
            int small = Math.Max(1, NTIndent);
            int x = _ntScrollX;
            int target = type switch
            {
                ScrollEventType.SmallDecrement => x - small,
                ScrollEventType.SmallIncrement => x + small,
                ScrollEventType.LargeDecrement => x - page,
                ScrollEventType.LargeIncrement => x + page,
                ScrollEventType.ThumbTrack or ScrollEventType.ThumbPosition => position,
                ScrollEventType.First => 0,
                ScrollEventType.Last => int.MaxValue,
                _ => x,
            };

            NTScrollTo(_ntTopRow, target);
            if (DrawMode == TreeViewDrawMode.OwnerDrawAll)
            {
                Invalidate();
            }
        }
    }

    private NTScrollBar? NTBarAt(Point windowLocation)
    {
        NTLayoutScrollBars();
        if (_ntVBarShown && NTVBar.Bounds.Contains(windowLocation))
        {
            return NTVBar;
        }

        if (_ntHBarShown && NTHBar.Bounds.Contains(windowLocation))
        {
            return NTHBar;
        }

        return null;
    }

    internal override void NTOnNonClientMouseMove(Point windowLocation)
    {
        if (_ntMouseBar is { IsTracking: true } tracking)
        {
            tracking.OnMouseMove(windowLocation);
            return;
        }

        NTScrollBar? bar = NTBarAt(windowLocation);
        if (bar != _ntMouseBar)
        {
            _ntMouseBar?.OnMouseLeave();
            _ntMouseBar = bar;
        }

        bar?.OnMouseMove(windowLocation);
    }

    internal override void NTOnNonClientMouseDown(Point windowLocation, MouseButtons button, int clicks)
    {
        NTScrollBar? bar = NTBarAt(windowLocation);
        if (bar is null)
        {
            base.NTOnNonClientMouseDown(windowLocation, button, clicks);
            return;
        }

        if (_editNode is not null)
        {
            NTEndEdit(cancel: false);
        }

        if (CanFocus && !Focused)
        {
            Focus();
        }

        _ntMouseBar = bar;
        Capture = true;
        bar.OnMouseDown(windowLocation, button);
    }

    internal override void NTOnNonClientMouseUp(Point windowLocation, MouseButtons button)
    {
        _ntMouseBar?.OnMouseUp(windowLocation, button);
        Capture = false;
    }

    internal override bool NTHandlesMouseWheel => true;

    internal override bool? NTCanScrollFurther(bool vertical, bool forward)
    {
        NTEnsureLayout();
        Size client = ClientSize;
        if (vertical)
        {
            int maxTop = Math.Max(0, _ntRows.Count - Math.Max(1, client.Height / Math.Max(1, _ntItemHeight)));
            return forward ? _ntTopRow < maxTop : _ntTopRow > 0;
        }

        return forward ? _ntScrollX < Math.Max(0, _ntContentWidth - client.Width) : _ntScrollX > 0;
    }

    internal override int NTTouchLineHeight(bool vertical) => vertical ? Math.Max(1, _ntItemHeight) : 0;

    internal override NTScrollArea? NTScrollArea
    {
        get
        {
            NTEnsureLayout();
            Size client = ClientSize;
            int visible = Math.Max(1, client.Height / _ntItemHeight);
            int lines = SystemInformation.MouseWheelScrollLines;
            Point max = new(Math.Max(0, _ntContentWidth - client.Width), Math.Max(0, _ntRows.Count - visible));
            return !Scrollable || max == Point.Empty ? null
                : new NTScrollArea(ClientRectangle, new Point(_ntScrollX, _ntTopRow), max, _ntItemHeight)
                {
                    Wheel = lines < 0 ? visible : Math.Max(1, lines),
                    WheelX = NTIndent,
                    Keys = !Focused || SelectedNode is null ? null
                        : NTScrollKeys.Of(_ntRows.IndexOf(SelectedNode), _ntTopRow, visible, 1, NTScrollEnds.Alone),
                };
        }
    }

    internal override bool NTOnMouseWheel(Point location, int deltaX, int deltaY)
    {
        bool handled = base.NTOnMouseWheel(location, deltaX, deltaY);
        if (deltaY != 0)
        {
            int lines = SystemInformation.MouseWheelScrollLines;
            int visible = Math.Max(1, ClientSize.Height / _ntItemHeight);
            int delta = lines < 0 ? -visible * Math.Sign(deltaY) : -deltaY * lines / 120;
            if (delta == 0)
            {
                delta = -Math.Sign(deltaY);
            }

            NTScrollTo(_ntTopRow + delta, _ntScrollX);
            return true;
        }

        if (deltaX != 0)
        {
            NTScrollTo(_ntTopRow, _ntScrollX + (NTTopLevelWindow.IsTouchMovement ? deltaX : deltaX * NTIndent / 120));   // a finger: its own pixels
            return true;
        }

        return handled;
    }

    protected override void OnClientSizeChanged(EventArgs e)
    {
        if (!_ntInLayout)
        {
            NTInvalidateLayout();
        }
        else if (DrawMode == TreeViewDrawMode.OwnerDrawAll || NTFullRowSelect)
        {
            Invalidate();
        }

        base.OnClientSizeChanged(e);
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        NTInvalidateLayout();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        NTSyncScrollBarValues();
        Invalidate();
    }

    // ------------------------------------------------------------------------------------------------------------
    // Painting
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>Whether the control draws the Windows 10/11 themed visuals (theme glyphs and item backgrounds).</summary>
    private static bool NTThemed => Application.RenderWithVisualStyles && !NTFormChrome.IsClassic;

    internal override bool NTIsWell => BorderStyle == BorderStyle.Fixed3D && Application.RenderWithVisualStyles;

    internal override void NTPaintNonClient(Graphics g)
    {
        NTEnsureLayout();
        Rectangle bounds = new(Point.Empty, Size);
        Color back = NTTheme.Resolve(BackColor);
        if (BorderStyle == BorderStyle.Fixed3D && Application.RenderWithVisualStyles)
        {
            if (NTBorders.PaintThemedEditBorder(g, bounds, Enabled, focused: false, hot: false, back, Parent?.BackColor ?? SystemColors.Control) == 1)
            {
                NTBorders.FillInsideBorder(g, bounds, back);
            }
        }
        else
        {
            NTBorders.Paint(g, bounds, BorderStyle);
        }

        if (!_ntVBarShown && !_ntHBarShown)
        {
            return;
        }

        NTLayoutScrollBars();
        if (_ntVBarShown)
        {
            NTVBar.Paint(g);
        }

        if (_ntHBarShown)
        {
            NTHBar.Paint(g);
        }

        if (_ntVBarShown && _ntHBarShown)
        {
            Rectangle corner = new(NTVBar.Bounds.X, NTHBar.Bounds.Y, NTVBar.Bounds.Width, NTHBar.Bounds.Height);
            NTScrollBar.PaintCorner(g, corner);
        }
    }

    internal override bool NTPaintNativeClient(PaintEventArgs e)
    {
        NTEnsureLayout();
        Graphics g = e.Graphics;
        Rectangle clip = e.ClipRectangle;
        Color back = NTTheme.Resolve(BackColor);
        g.FillRectangle(NTThemeBrushes.Brush(back), clip);

        int itemHeight = _ntItemHeight;
        int first = _ntTopRow + Math.Max(0, clip.Top / itemHeight);
        int last = Math.Min(_ntRows.Count - 1, _ntTopRow + (Math.Max(0, clip.Bottom - 1) / itemHeight));
        for (int row = first; row <= last; row++)
        {
            int y = (row - _ntTopRow) * itemHeight;
            NTPaintRow(g, row, y, back);
        }

        return true;
    }

    private TreeNodeStates NTGetStates(TreeNode node, out bool selected, out bool hot)
    {
        TreeNodeStates states = 0;
        bool dropping = _ntDropHighlight is not null;
        selected = dropping ? node == _ntDropHighlight : node == _ntCaret && (Focused || !HideSelection || _editNode == node);
        hot = HotTracking && node == _ntHotNode;
        if (selected)
        {
            states |= TreeNodeStates.Selected;
        }

        if (node == _ntCaret && Focused)
        {
            states |= TreeNodeStates.Focused;
        }

        if (hot)
        {
            states |= TreeNodeStates.Hot;
        }

        if (node.CheckedStateInternal && CheckBoxes)
        {
            states |= TreeNodeStates.Checked;
        }

        if (!Enabled)
        {
            states |= TreeNodeStates.Grayed;
        }

        if (ShowKeyboardCues)
        {
            states |= TreeNodeStates.ShowKeyboardCues;
        }

        return states;
    }

    private void NTPaintRow(Graphics g, int row, int y, Color back)
    {
        TreeNode node = _ntRows[row];
        int level = _ntRowLevels[row];
        int itemHeight = _ntItemHeight;
        TreeNodeStates states = NTGetStates(node, out bool selected, out bool hot);

        if (_drawMode == TreeViewDrawMode.OwnerDrawAll)
        {
            int width = ClientSize.Width;
            GraphicsState saved = g.Save();
            DrawTreeNodeEventArgs e = new(g, node, new Rectangle(-_ntScrollX, y, width + _ntScrollX, itemHeight), states);
            OnDrawNode(e);
            g.Restore(saved);
            if (!e.DrawDefault)
            {
                return;
            }
        }

        Columns c = NTColumns(node, level, _ntScrollX);
        bool themed = NTThemed;

        // The selection, hot or node background first: with FullRowSelect it spans the whole row, and the +/- button,
        // the check box and the images are drawn over it, as SysTreeView32 does (painted after them, the opaque
        // selection of the theme hid them on the selected row).
        Rectangle textBounds = new(c.Text, y, c.TextRight - c.Text, itemHeight);
        Rectangle highlight = NTFullRowSelect ? new Rectangle(0, y, Math.Max(ClientSize.Width, c.TextRight), itemHeight) : textBounds;
        Color foreColor = NTPaintItemBackground(g, node, states, selected, hot, highlight, textBounds, themed);

        // Lines (classic look) and the +/- button.
        if (!themed && ShowLines)
        {
            NTPaintLines(g, node, level, c, y);
        }

        if (ShowPlusMinus && node._childCount > 0 && (NTLinesAtRoot || level > 0))
        {
            NTPaintButton(g, node, c, y, themed);
        }

        // State image (check box or StateImageList image).
        if (c.HasState)
        {
            NTPaintStateImage(g, node, c.State, y);
        }

        // Normal image.
        if (_imageList is { } imageList)
        {
            int index = NTImageIndexOf(node, selected: node == _ntCaret);
            if (index >= 0 && index < imageList.Images.Count)
            {
                Size size = imageList.ImageSize;
                imageList.NTDrawIcon(g, c.Image, y + ((itemHeight - size.Height) / 2), index, BackColor);
            }
        }

        // Label.
        if (_drawMode == TreeViewDrawMode.OwnerDrawText)
        {
            NTPaintOwnerDrawText(g, node, states, textBounds);
            return;
        }

        if (_editNode == node && _ntEditBox is not null)
        {
            return;
        }

        Font font = NTNodeFont(node);
        if (hot && !themed && !selected)
        {
            using Font underline = new(font, font.Style | FontStyle.Underline);
            NTDrawLabel(g, node.Text, underline, textBounds, foreColor);
        }
        else
        {
            NTDrawLabel(g, node.Text, font, textBounds, foreColor);
        }

        // The focus rectangle of the caret item (classic look; the theme selection already shows the item).
        if (!themed && node == _ntCaret && Focused && ShowFocusCues && _ntDropHighlight is null)
        {
            ControlPaint.DrawFocusRectangle(g, highlight, foreColor, selected ? NTTheme.Get(KnownColor.Highlight) : back);
        }
    }

    private static void NTDrawLabel(Graphics g, string text, Font font, Rectangle textBounds, Color color)
    {
        Rectangle r = new(textBounds.X + LabelMargin, textBounds.Y, Math.Max(0, textBounds.Width - LabelMargin), textBounds.Height);
        TextRenderer.DrawText(g, text, font, r, color, LabelFormat | TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
    }

    /// <summary>Paints the selection, hot or node background behind the label and returns the text color.</summary>
    private Color NTPaintItemBackground(Graphics g, TreeNode node, TreeNodeStates states, bool selected, bool hot, Rectangle highlight, Rectangle textBounds, bool themed)
    {
        OwnerDrawPropertyBag render = GetItemRenderStyles(node, (int)states);
        Color fore = !Enabled ? NTTheme.Get(KnownColor.GrayText) : NTTheme.Resolve(render.ForeColor.IsEmpty ? ForeColor : render.ForeColor);
        if (!render.BackColor.IsEmpty && !selected)
        {
            g.FillRectangle(NTThemeBrushes.Brush(render.BackColor), textBounds);
        }

        bool focused = Focused || _ntDropHighlight is not null;
        if (themed)
        {
            int state = selected
                ? (hot ? 6 : focused ? 3 : 5)
                : hot ? 2 : 0;
            if (!Enabled && selected)
            {
                state = 5;
            }

            if (state != 0)
            {
                NTVisualStyles.DrawBackground(g, "TREEVIEW", 1, state, highlight);
                if (selected && Enabled && NTVisualStyles.GetColor("TREEVIEW", 1, state, ColorProperty.TextColor) is { } text)
                {
                    fore = text;
                }
            }

            return fore;
        }

        if (selected)
        {
            if (focused && Enabled)
            {
                g.FillRectangle(NTThemeBrushes.Brush(SystemColors.Highlight), highlight);
                return NTTheme.Get(KnownColor.HighlightText);
            }

            g.FillRectangle(NTThemeBrushes.Brush(SystemColors.Control), highlight);
            return Enabled ? NTTheme.Get(KnownColor.ControlText) : fore;
        }

        if (hot && Enabled)
        {
            return NTTheme.Get(KnownColor.HotTrack);
        }

        return fore;
    }

    /// <summary>TreeViewDrawMode.OwnerDrawText: the control draws everything but the text, then raises DrawNode.</summary>
    private void NTPaintOwnerDrawText(Graphics g, TreeNode node, TreeNodeStates states, Rectangle textBounds)
    {
        Font font = NTNodeFont(node);
        Size textSize = TextRenderer.MeasureText(node.Text, Font);
        Point textLoc = new(AppContextSwitches.MoveTreeViewTextLocationOnePixel ? textBounds.X : textBounds.X - 1, textBounds.Y);
        Rectangle bounds = new(textLoc, new Size(textSize.Width, textBounds.Height));

        GraphicsState saved = g.Save();
        DrawTreeNodeEventArgs e = new(g, node, bounds, states);
        OnDrawNode(e);
        g.Restore(saved);

        if (!e.DrawDefault)
        {
            return;
        }

        // Simulate default text drawing here
        TreeNodeStates curState = e.State;
        Color color = ((curState & TreeNodeStates.Selected) == TreeNodeStates.Selected) && Focused
            ? SystemColors.HighlightText
            : node.ForeColor != Color.Empty ? node.ForeColor : ForeColor;

        if ((curState & TreeNodeStates.Selected) == TreeNodeStates.Selected)
        {
            g.FillRectangle(NTThemeBrushes.Brush(SystemColors.Highlight), bounds);
            ControlPaint.DrawFocusRectangle(g, bounds, NTTheme.Resolve(color), NTTheme.Get(KnownColor.Highlight));
            TextRenderer.DrawText(g, node.Text, font, bounds, NTTheme.Resolve(color), TextFormatFlags.Default);
        }
        else
        {
            g.FillRectangle(NTThemeBrushes.Brush(BackColor), bounds);
            TextRenderer.DrawText(g, node.Text, font, bounds, NTTheme.Resolve(color), TextFormatFlags.Default);
        }
    }

    /// <summary>The image of a node: its own index or key, else the TreeView's (TVITEM.iImage/iSelectedImage).</summary>
    private int NTImageIndexOf(TreeNode node, bool selected)
    {
        int index = selected ? node.SelectedImageIndexer.ActualIndex : node.ImageIndexer.ActualIndex;
        if (index is ImageList.Indexer.DefaultIndex or ImageList.Indexer.NoneIndex)
        {
            index = selected ? SelectedImageIndexer.ActualIndex : ImageIndexer.ActualIndex;
        }

        return index;
    }

    private void NTPaintStateImage(Graphics g, TreeNode node, int x, int y)
    {
        int itemHeight = _ntItemHeight;
        if (_stateImageList is { Images.Count: > 0 } stateImages)
        {
            int index = CheckBoxes ? (node.CheckedStateInternal ? 1 : 0) : node.StateImageIndexer.ActualIndex;
            if (index >= 0 && index < stateImages.Images.Count)
            {
                Size size = stateImages.ImageSize;
                int width = Math.Min(size.Width, StateImageWidth);
                int height = Math.Min(size.Height, StateImageWidth);
                stateImages.Draw(g, x + ((StateImageWidth - width) / 2), y + ((itemHeight - height) / 2), width, height, index);
            }

            return;
        }

        if (!CheckBoxes)
        {
            return;
        }

        CheckBoxState state = node.CheckedStateInternal
            ? (Enabled ? CheckBoxState.CheckedNormal : CheckBoxState.CheckedDisabled)
            : (Enabled ? CheckBoxState.UncheckedNormal : CheckBoxState.UncheckedDisabled);
        Size glyph = CheckBoxRenderer.GetGlyphSize(g, state);
        CheckBoxRenderer.DrawCheckBox(g, new Point(x + ((StateImageWidth - glyph.Width) / 2), y + ((itemHeight - glyph.Height) / 2)), state);
    }

    private void NTPaintButton(Graphics g, TreeNode node, Columns c, int y, bool themed)
    {
        int indent = NTIndent;
        int centerX = c.Lines + (indent / 2);
        int centerY = y + (_ntItemHeight / 2);
        bool expanded = node.NTExpandedState;
        if (themed && NTVisualStyles.IsPartDefined("TREEVIEW", 2))
        {
            bool hot = node == _ntHotButton;
            int part = hot ? 4 : 2;
            int state = expanded ? 2 : 1;
            Size size = NTVisualStyles.GetPartSize("TREEVIEW", part, state, null, ThemeSizeType.True);
            if (size.IsEmpty)
            {
                size = new Size(16, 16);
            }

            Rectangle r = new(centerX - (size.Width / 2), centerY - (size.Height / 2), size.Width, size.Height);
            NTVisualStyles.DrawBackground(g, "TREEVIEW", part, state, r);
            return;
        }

        // The classic 9x9 box with a plus or a minus.
        Rectangle box = new(centerX - 4, centerY - 4, 8, 8);
        g.FillRectangle(NTThemeBrushes.Brush(BackColor), box);
        g.DrawRectangle(NTThemeBrushes.Pen(SystemColors.GrayText), box);
        Brush sign = NTThemeBrushes.Brush(Enabled ? SystemColors.WindowText : SystemColors.GrayText);
        g.FillRectangle(sign, centerX - 2, centerY, 5, 1);
        if (!expanded)
        {
            g.FillRectangle(sign, centerX, centerY - 2, 1, 5);
        }
    }

    /// <summary>The dotted lines that connect the items (TVS_HASLINES, TVS_LINESATROOT).</summary>
    private void NTPaintLines(Graphics g, TreeNode node, int level, Columns c, int y)
    {
        bool linesAtRoot = NTLinesAtRoot;
        if (!linesAtRoot && level == 0)
        {
            return;
        }

        int indent = NTIndent;
        int itemHeight = _ntItemHeight;
        int centerY = y + (itemHeight / 2);
        Brush brush = NTThemeBrushes.Brush(_lineColor.IsEmpty ? SystemColors.GrayText : _lineColor);

        // The item's own column: from the top (or the center for the very first root) to the center, down to the
        // bottom when a sibling follows, and the horizontal line to the item.
        int centerX = c.Lines + (indent / 2);
        bool firstRoot = level == 0 && node._index == 0;
        bool hasNext = node._parent is { } parent && node._index < parent._childCount - 1;
        int top = firstRoot ? centerY : y;
        int bottom = hasNext ? y + itemHeight : centerY;
        DottedVertical(g, brush, centerX, top, bottom);
        DottedHorizontal(g, brush, centerX, c.State, centerY);

        // The columns of the ancestors that have a following sibling.
        TreeNode? ancestor = node._parent;
        for (int l = level - 1; l >= 0 && ancestor is not null && ancestor != _root; l--, ancestor = ancestor._parent)
        {
            if (!linesAtRoot && l == 0)
            {
                break;
            }

            if (ancestor._parent is { } ancestorParent && ancestor._index < ancestorParent._childCount - 1)
            {
                int x = (indent * (linesAtRoot ? l : l - 1)) - _ntScrollX + (indent / 2);
                DottedVertical(g, brush, x, y, y + itemHeight);
            }
        }
    }

    private static void DottedVertical(Graphics g, Brush brush, int x, int top, int bottom)
    {
        for (int y = top + ((x + top) & 1); y < bottom; y += 2)
        {
            g.FillRectangle(brush, x, y, 1, 1);
        }
    }

    private static void DottedHorizontal(Graphics g, Brush brush, int left, int right, int y)
    {
        for (int x = left + ((left + y) & 1); x < right; x += 2)
        {
            g.FillRectangle(brush, x, y, 1, 1);
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Keyboard (WM_GETDLGCODE, WM_KEYDOWN, WM_CHAR of SysTreeView32)
    // ------------------------------------------------------------------------------------------------------------

    internal override NTDialogCodes NTDialogCode => NTDialogCodes.WantArrows | NTDialogCodes.WantChars;

    internal override void NTDefaultKeyDown(KeyEventArgs e)
    {
        Keys key = e.KeyCode;
        bool control = e.Control;
        if (e.Alt)
        {
            base.NTDefaultKeyDown(e);
            return;
        }

        NTEnsureLayout();
        TreeNode? caret = _ntCaret;
        int caretRow = caret is null ? -1 : NTRowOf(caret);
        int page = Math.Max(1, ClientSize.Height / _ntItemHeight);
        switch (key)
        {
            case Keys.Up when control:
                NTScrollTo(_ntTopRow - 1, _ntScrollX);
                return;
            case Keys.Down when control:
                NTScrollTo(_ntTopRow + 1, _ntScrollX);
                return;
            case Keys.Left when control:
                NTScrollTo(_ntTopRow, _ntScrollX - NTIndent);
                return;
            case Keys.Right when control:
                NTScrollTo(_ntTopRow, _ntScrollX + NTIndent);
                return;
            case Keys.PageUp when control:
                NTScrollTo(_ntTopRow - page, _ntScrollX);
                return;
            case Keys.PageDown when control:
                NTScrollTo(_ntTopRow + page, _ntScrollX);
                return;
            case Keys.Up:
                NTSelectRow(caretRow < 0 ? 0 : caretRow - 1);
                return;
            case Keys.Down:
                NTSelectRow(caretRow < 0 ? 0 : caretRow + 1);
                return;
            case Keys.Home:
                NTSelectRow(0);
                return;
            case Keys.End:
                NTSelectRow(_ntRows.Count - 1);
                return;
            case Keys.PageUp:
                if (caretRow < 0)
                {
                    NTSelectRow(0);
                }
                else
                {
                    // The first fully visible item, then a page up.
                    NTSelectRow(caretRow != _ntTopRow ? Math.Max(_ntTopRow, 0) : caretRow - (page - 1));
                }

                return;
            case Keys.PageDown:
                if (caretRow < 0)
                {
                    NTSelectRow(0);
                }
                else
                {
                    int lastVisible = Math.Min(_ntRows.Count - 1, _ntTopRow + page - 1);
                    NTSelectRow(caretRow != lastVisible ? lastVisible : caretRow + (page - 1));
                }

                return;
            case Keys.Left:
                if (caret is null)
                {
                    break;
                }

                if (caret.NTExpandedState && caret._childCount > 0)
                {
                    NTToggleExpand(caret, expand: false);
                }
                else if (caret._parent is { } parent && parent != _root)
                {
                    NTSelectNode(parent, TreeViewAction.ByKeyboard, ensureVisible: true);
                }

                return;
            case Keys.Back:
                if (caret?._parent is { } backParent && backParent != _root)
                {
                    NTSelectNode(backParent, TreeViewAction.ByKeyboard, ensureVisible: true);
                }

                return;
            case Keys.Right:
                if (caret is null || caret._childCount == 0)
                {
                    break;
                }

                if (!caret.NTExpandedState)
                {
                    NTToggleExpand(caret, expand: true);
                }
                else
                {
                    NTSelectNode(caret._children[0], TreeViewAction.ByKeyboard, ensureVisible: true);
                }

                return;
            case Keys.Add:
                if (caret is not null)
                {
                    NTToggleExpand(caret, expand: true);
                }

                return;
            case Keys.Subtract:
                if (caret is not null)
                {
                    NTToggleExpand(caret, expand: false);
                }

                return;
            case Keys.Multiply:
                if (caret is not null)
                {
                    NTExpandAllBelow(caret);
                    NTEnsureVisible(caret);
                }

                return;
            case Keys.F2:
                if (LabelEdit && caret is not null)
                {
                    NTBeginEdit(caret);
                }

                return;
        }

        base.NTDefaultKeyDown(e);
    }

    private void NTExpandAllBelow(TreeNode node)
    {
        NTToggleExpand(node, expand: true);
        for (int i = 0; i < node._childCount; i++)
        {
            NTExpandAllBelow(node._children[i]);
        }
    }

    private void NTSelectRow(int row)
    {
        if (_ntRows.Count == 0)
        {
            return;
        }

        row = Math.Clamp(row, 0, _ntRows.Count - 1);
        NTSelectNode(_ntRows[row], TreeViewAction.ByKeyboard, ensureVisible: true);
    }

    /// <summary>WM_CHAR: incremental search among the visible items.</summary>
    internal override void NTDefaultKeyPress(KeyPressEventArgs e)
    {
        char c = e.KeyChar;
        if (char.IsControl(c) || _ntRows.Count == 0)
        {
            base.NTDefaultKeyPress(e);
            return;
        }

        long now = Environment.TickCount64;
        bool newSearch = now - _ntSearchTicks > NTSearchTimeout;
        _ntSearchTicks = now;
        _ntSearch = newSearch ? c.ToString() : _ntSearch + c;

        NTEnsureLayout();
        int count = _ntRows.Count;
        int caretRow = _ntCaret is null ? -1 : NTRowOf(_ntCaret);

        // Typing the same character again cycles through the items that start with it.
        string search = _ntSearch;
        bool sameChar = search.Length > 1 && search.All(ch => char.ToUpperInvariant(ch) == char.ToUpperInvariant(search[0]));
        if (sameChar)
        {
            search = search[..1];
        }

        int start = newSearch || sameChar ? caretRow + 1 : Math.Max(caretRow, 0);
        for (int i = 0; i < count; i++)
        {
            int row = (start + i) % count;
            if (_ntRows[row].Text.StartsWith(search, StringComparison.CurrentCultureIgnoreCase))
            {
                NTSelectNode(_ntRows[row], TreeViewAction.ByKeyboard, ensureVisible: true);
                return;
            }
        }
    }

    /// <summary>The time after which a typed character starts a new incremental search.</summary>
    internal static int NTSearchTimeout { get; set; } = 1000;

    internal override void NTOnContextMenu(Point clientLocation, bool keyboardActivated)
    {
        if (keyboardActivated)
        {
            // Shift+F10: the context menu of the selected node.
            TreeNode? treeNode = SelectedNode;
            if (treeNode?.ContextMenuStrip is { } menu)
            {
                Rectangle bounds = treeNode.Bounds;
                Point client = new(bounds.X, bounds.Y + (bounds.Height / 2));
                if (ClientRectangle.Contains(client))
                {
                    menu.ShowInternal(this, client, isKeyboardActivated: true);
                }

                return;
            }
        }

        base.NTOnContextMenu(clientLocation, keyboardActivated);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Focus
    // ------------------------------------------------------------------------------------------------------------

    internal override void NTOnSetFocus()
    {
        base.NTOnSetFocus();

        // The control selects the first visible item when it gets the focus without a selection.
        if (Focused && _ntCaret is null && !_treeViewState[TREEVIEWSTATE_ignoreSelects])
        {
            NTEnsureLayout();
            if (NTTopNode is { } top)
            {
                NTSelectNode(top, TreeViewAction.Unknown, ensureVisible: false);
            }
        }

        if (_ntCaret is { } caret)
        {
            NTInvalidateNode(caret);
        }
    }

    internal override void NTOnKillFocus()
    {
        base.NTOnKillFocus();
        _ntEditTimer?.Stop();
        if (_ntCaret is { } caret)
        {
            NTInvalidateNode(caret);
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Mouse (WM_xBUTTONDOWN/UP, NM_CLICK, NM_RCLICK, TVN_BEGINDRAG)
    // ------------------------------------------------------------------------------------------------------------

    internal override void NTOnMouseDown(Point location, MouseButtons button, int clicks)
    {
        NTHideNodeToolTip();
        _ntEditTimer?.Stop();
        if (_editNode is not null)
        {
            NTEndEdit(cancel: false);
        }

        _treeViewState[TREEVIEWSTATE_mouseUpFired] = false;
        _downButton = button;
        TreeNode? node = NTHitTest(location, out TreeViewHitTestLocations hit);
        _ntMouseDownNode = node;
        bool hadFocus = Focused;

        if (button == MouseButtons.Left)
        {
            try
            {
                _treeViewState[TREEVIEWSTATE_ignoreSelects] = true;
                if (CanFocus && !Focused)
                {
                    Focus();
                }
            }
            finally
            {
                _treeViewState[TREEVIEWSTATE_ignoreSelects] = false;
            }

            if (clicks >= 2)
            {
                // Just maintain state and fire double click in final mouseUp.
                _treeViewState[TREEVIEWSTATE_doubleclickFired] = true;
            }

            // This gets around the TreeView behavior of temporarily moving the selection
            // highlight to a node when the user clicks on its checkbox.
            if (hit == TreeViewHitTestLocations.StateImage && node is not null)
            {
                // We do not pass the Message to the Control so fire MouseDown.
                OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, location));
                if (!ValidationCancelled && CheckBoxes)
                {
                    bool eventReturn = TreeViewBeforeCheck(node, TreeViewAction.ByMouse);
                    if (!eventReturn)
                    {
                        node.CheckedInternal = !node.CheckedInternal;
                        TreeViewAfterCheck(node, TreeViewAction.ByMouse);
                    }
                }

                Capture = true;
                return;
            }
        }

        // Fire the event before the control's own handling (the native control ran a modal loop in WM_xBUTTONDOWN).
        base.NTOnMouseDown(location, button, clicks);
        if (ValidationCancelled || IsDisposed || node is null)
        {
            return;
        }

        if (button == MouseButtons.Left)
        {
            if (hit == TreeViewHitTestLocations.PlusMinus)
            {
                NTToggleExpand(node, !node.NTExpandedState);
                return;
            }

            if (NTIsItemHit(hit))
            {
                if (clicks >= 2)
                {
                    // Double click on an item toggles it.
                    NTToggleExpand(node, !node.NTExpandedState);
                    return;
                }

                _ntEditOnMouseUp = LabelEdit && hadFocus && node == _ntCaret && hit == TreeViewHitTestLocations.Label;
                NTStartPress(node, location, button);
            }
        }
        else if (button == MouseButtons.Right && NTIsItemHit(hit))
        {
            NTStartPress(node, location, button);
        }
    }

    private void NTStartPress(TreeNode node, Point location, MouseButtons button)
    {
        _ntPressNode = node;
        _ntPressPoint = location;
        _ntPressButton = button;
        NTSetDropHighlight(button == MouseButtons.Right || node != _ntCaret ? node : null);
    }

    internal override void NTOnMouseMove(Point location)
    {
        if (_ntMouseBar is not null && !_ntMouseBar.IsTracking)
        {
            _ntMouseBar.OnMouseLeave();
            _ntMouseBar = null;
        }

        // TVN_BEGINDRAG / TVN_BEGINRDRAG when the mouse leaves the drag rectangle with a button down on an item.
        if (_ntPressNode is { } pressed && (MouseButtons & _ntPressButton) != 0)
        {
            Size drag = SystemInformation.DragSize;
            if (Math.Abs(location.X - _ntPressPoint.X) > drag.Width / 2 || Math.Abs(location.Y - _ntPressPoint.Y) > drag.Height / 2)
            {
                MouseButtons dragButton = _ntPressButton;
                _ntPressNode = null;
                _ntEditOnMouseUp = false;
                NTSetDropHighlight(null);
                OnItemDrag(new ItemDragEventArgs(dragButton, pressed));
            }
        }

        NTUpdateHot(location);
        base.NTOnMouseMove(location);
    }

    private void NTUpdateHot(Point location)
    {
        TreeNode? node = NTHitTest(location, out TreeViewHitTestLocations hit);
        TreeNode? hotNode = HotTracking && node is not null && NTIsItemHit(hit) ? node : null;
        if (hotNode != _ntHotNode)
        {
            if (_ntHotNode is { } oldHot)
            {
                NTInvalidateNode(oldHot);
            }

            _ntHotNode = hotNode;
            if (hotNode is not null)
            {
                NTInvalidateNode(hotNode);
            }
        }

        TreeNode? hotButton = hit == TreeViewHitTestLocations.PlusMinus ? node : null;
        if (hotButton != _ntHotButton)
        {
            if (_ntHotButton is { } oldButton)
            {
                NTInvalidateNode(oldButton);
            }

            _ntHotButton = hotButton;
            if (hotButton is not null)
            {
                NTInvalidateNode(hotButton);
            }
        }

        // NodeMouseHover and node tooltips: the item under the mouse (TVHT_ONITEM).
        TreeNode? mouseNode = node is not null && IsOnItem(hit) ? node : null;
        if (mouseNode != _ntMouseNode)
        {
            _ntMouseNode = mouseNode;
            NTHideNodeToolTip();
            _ntHoverTimer?.Stop();
            _ntToolTipTimer?.Stop();
            if (mouseNode is not null)
            {
                _ntHoverTimer ??= new NTTimer(NTOnHoverTimer);
                _ntHoverTimer.Interval = Math.Max(1, SystemInformation.MouseHoverTime);
                _ntHoverTimer.Start();
                if (NTToolTipTextFor(mouseNode) is not null)
                {
                    _ntToolTipTimer ??= new NTTimer(NTOnToolTipTimer);
                    _ntToolTipTimer.Interval = Math.Max(1, SystemInformation.MouseHoverTime);
                    _ntToolTipTimer.Start();
                }
            }
        }
    }

    internal override void NTOnMouseUp(Point location, MouseButtons button)
    {
        TreeNode? pressed = _ntPressNode;
        _ntPressNode = null;
        NTSetDropHighlight(null);
        bool editOnUp = _ntEditOnMouseUp;
        _ntEditOnMouseUp = false;

        // The native control selected the item when the button went up without a drag.
        if (pressed is not null && button == MouseButtons.Left && !ValidationCancelled)
        {
            NTSelectNode(pressed, TreeViewAction.ByMouse, ensureVisible: true);
            if (editOnUp && pressed == _ntCaret && !_treeViewState[TREEVIEWSTATE_doubleclickFired])
            {
                // A click on the label of the selected item starts editing after the double click time.
                _ntEditTimerNode = pressed;
                _ntEditTimer ??= new NTTimer(NTOnEditTimer);
                _ntEditTimer.Interval = Math.Max(1, SystemInformation.DoubleClickTime);
                _ntEditTimer.Stop();
                _ntEditTimer.Start();
            }
        }

        TreeNode? node = NTHitTest(location, out _);

        // Important for CheckBoxes. Click needs to be fired.
        if (node is not null)
        {
            if (!ValidationCancelled && !_treeViewState[TREEVIEWSTATE_doubleclickFired] && !_treeViewState[TREEVIEWSTATE_mouseUpFired])
            {
                // If the hit-tested node here is the same as the node we hit-tested
                // on mouse down then we will fire our OnNodeMouseClick event.
                if (node == _ntMouseDownNode)
                {
                    OnNodeMouseClick(new TreeNodeMouseClickEventArgs(node, _downButton, 1, location.X, location.Y));
                }

                OnClick(new MouseEventArgs(_downButton, 1, location));
                OnMouseClick(new MouseEventArgs(_downButton, 1, location));
            }

            if (_treeViewState[TREEVIEWSTATE_doubleclickFired])
            {
                _treeViewState[TREEVIEWSTATE_doubleclickFired] = false;
                _ntEditTimer?.Stop();
                if (!ValidationCancelled)
                {
                    OnNodeMouseDoubleClick(new TreeNodeMouseClickEventArgs(node, _downButton, 2, location.X, location.Y));
                    OnDoubleClick(new MouseEventArgs(_downButton, 2, location));
                    OnMouseDoubleClick(new MouseEventArgs(_downButton, 2, location));
                }
            }
        }

        // NM_RCLICK: the context menu of the node, or the control's.
        bool showContextMenu = button == MouseButtons.Right && !IsDisposed && ClientRectangle.Contains(location);

        if (!_treeViewState[TREEVIEWSTATE_mouseUpFired] && !IsDisposed)
        {
            OnMouseUp(new MouseEventArgs(_downButton, 1, location));
        }

        _treeViewState[TREEVIEWSTATE_doubleclickFired] = false;
        _treeViewState[TREEVIEWSTATE_mouseUpFired] = false;
        SetState(States.DoubleClickFired, false);
        SetState(States.MousePressed, false);
        SetState(States.ValidationCancelled, false);
        Capture = false;

        // Always clear our hit-tested node we cached on mouse down
        _ntMouseDownNode = null;

        if (showContextMenu)
        {
            if (node?.ContextMenuStrip is not null)
            {
                ShowContextMenu(node);
            }
            else
            {
                NTOnContextMenu(location, keyboardActivated: false);
            }
        }
    }

    /// <summary>
    ///  Shows the context menu for the <see cref="TreeNode"/>.
    /// </summary>
    private void ShowContextMenu(TreeNode treeNode)
    {
        if (treeNode.ContextMenuStrip is not null)
        {
            ContextMenuStrip menu = treeNode.ContextMenuStrip;

            // Highlight the node (TVGN_DROPHILITE) while the menu is shown.
            NTSetDropHighlight(treeNode);
            menu.Closing += ContextMenuStripClosing;
            menu.ShowInternal(this, PointToClient(MousePosition), isKeyboardActivated: false);
        }
    }

    // Reset the node-highlighting while the contextMenuStrip is being closed so that the
    // treeView reselects the SelectedNode.
    private void ContextMenuStripClosing(object? sender, ToolStripDropDownClosingEventArgs e)
    {
        ContextMenuStrip strip = (ContextMenuStrip)sender!;

        // Unhook the Event.
        strip.Closing -= ContextMenuStripClosing;
        NTSetDropHighlight(null);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture)
        {
            if (_ntPressNode is not null)
            {
                _ntPressNode = null;
                NTSetDropHighlight(null);
            }

            if (_ntMouseBar is { IsTracking: true } bar)
            {
                bar.Cancel();
            }
        }

        base.OnMouseCaptureChanged(e);
    }

    /// <summary>
    ///  We keep track of if we've hovered already so we don't fire multiple hover events
    /// </summary>
    protected override void OnMouseLeave(EventArgs e)
    {
        _hoveredAlready = false;
        _prevHoveredNode = null;
        _ntMouseNode = null;
        _ntHoverTimer?.Stop();
        _ntToolTipTimer?.Stop();
        NTHideNodeToolTip();
        _ntMouseBar?.OnMouseLeave();
        _ntMouseBar = null;
        if (_ntHotNode is { } hot)
        {
            _ntHotNode = null;
            NTInvalidateNode(hot);
        }

        if (_ntHotButton is { } button)
        {
            _ntHotButton = null;
            NTInvalidateNode(button);
        }

        base.OnMouseLeave(e);
    }

    /// <summary>
    ///  In order for the MouseHover event to fire for each item in a TreeView,
    ///  the node the mouse is hovering over is found. Each time a new node is hovered
    ///  over a new event is raised.
    /// </summary>
    protected override void OnMouseHover(EventArgs e)
    {
        TreeNode? tn = NTHitTest(PointToClient(Cursor.Position), out TreeViewHitTestLocations hit);
        if (tn is not null && IsOnItem(hit) && tn != _prevHoveredNode)
        {
            OnNodeMouseHover(new TreeNodeMouseHoverEventArgs(tn));
            _prevHoveredNode = tn;
            NotifyAboutLostFocus(SelectedNode);
        }

        if (!_hoveredAlready)
        {
            base.OnMouseHover(e);
            _hoveredAlready = true;
        }
    }

    private void NTOnHoverTimer()
    {
        _ntHoverTimer?.Stop();
        if (IsDisposed || _ntMouseNode is not { } node || node == _prevHoveredNode)
        {
            return;
        }

        OnNodeMouseHover(new TreeNodeMouseHoverEventArgs(node));
        _prevHoveredNode = node;
    }

    private void NTOnEditTimer()
    {
        _ntEditTimer?.Stop();
        if (_ntEditTimerNode is { } node && node == _ntCaret && LabelEdit && Focused && !IsDisposed)
        {
            NTBeginEdit(node);
        }

        _ntEditTimerNode = null;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Node tooltips (TVS_INFOTIP / label tips)
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>TTN_GETDISPINFO: the node's ToolTipText, or its text when the label is cut by the client area.</summary>
    private string? NTToolTipTextFor(TreeNode node)
    {
        if (ShowNodeToolTips)
        {
            return string.IsNullOrEmpty(node.ToolTipText) ? null : node.ToolTipText;
        }

        Rectangle bounds = NTGetNodeBounds(node, textOnly: true);
        return bounds.Right > ClientSize.Width && !string.IsNullOrEmpty(node.Text) ? node.Text : null;
    }

    private void NTOnToolTipTimer()
    {
        _ntToolTipTimer?.Stop();
        if (IsDisposed || !IsHandleCreated || _ntMouseNode is not { } node || NTToolTipTextFor(node) is not { } text)
        {
            return;
        }

        _ntNodeToolTip ??= new ToolTip();
        _ntToolTipNode = node;
        if (ShowNodeToolTips)
        {
            Point p = PointToClient(Cursor.Position);
            _ntNodeToolTip.Show(text, this, p.X, p.Y + 20);
        }
        else
        {
            // Label tip: over the label, like the native in-place tooltip.
            Rectangle bounds = NTGetNodeBounds(node, textOnly: true);
            _ntNodeToolTip.Show(text, this, bounds.X, bounds.Y);
        }
    }

    /// <summary>Hides the node tooltip.</summary>
    internal void NTHideNodeToolTip()
    {
        if (_ntToolTipNode is null)
        {
            return;
        }

        _ntToolTipNode = null;
        _ntNodeToolTip?.Hide(this);
    }

    /// <summary>The node whose tooltip is shown (for tests).</summary>
    internal TreeNode? NTToolTipNode => _ntToolTipNode;

    /// <summary>The tooltip used for the node tips (for tests).</summary>
    internal ToolTip? NTNodeToolTip => _ntNodeToolTip;

    // ------------------------------------------------------------------------------------------------------------
    // Label editing (TVM_EDITLABEL, TVN_BEGINLABELEDIT, TVN_ENDLABELEDIT)
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The TextBox shown over the label being edited (TVM_GETEDITCONTROL).</summary>
    internal TextBox? NTEditBox => _ntEditBox;

    internal void NTBeginEdit(TreeNode node)
    {
        if (!IsHandleCreated || node.HTREEITEMInternal == 0 || node.TreeView != this)
        {
            return;
        }

        if (_editNode is not null)
        {
            NTEndEdit(cancel: false);
        }

        NTEnsureVisible(node);

        // TVN_BEGINLABELEDIT
        NodeLabelEditEventArgs e = new(node);
        OnBeforeLabelEdit(e);
        if (e.CancelEdit || node.TreeView != this)
        {
            return;
        }

        _editNode = node;
        NTLabelEditBox box = new(this)
        {
            Font = NTNodeFont(node),
            Text = node.Text,
        };

        _ntEditBox = box;
        NTPlaceEditBox();
        Controls.Add(box);
        box.Focus();
        box.SelectAll();
        NTInvalidateNode(node);
    }

    private void NTPlaceEditBox()
    {
        if (_ntEditBox is not { } box || _editNode is not { } node)
        {
            return;
        }

        Rectangle text = NTGetNodeBounds(node, textOnly: true);
        int textWidth = TextRenderer.MeasureText(box.Text + "W", box.Font, new Size(int.MaxValue, int.MaxValue), LabelFormat).Width;
        int width = Math.Max(text.Width, textWidth + 6);
        width = Math.Min(width, Math.Max(text.Width, ClientSize.Width - text.X));

        // The edit control covers the label: its text is where the label's text was.
        box.Bounds = new Rectangle(text.X, text.Y, width, text.Height);
    }

    internal void NTEndEdit(bool cancel)
    {
        if (_ntEditBox is not { } box || _editNode is not { } node || _ntEndingEdit)
        {
            return;
        }

        _ntEndingEdit = true;
        try
        {
            bool hadFocus = box.ContainsFocus;
            string? newText = cancel ? null : box.Text;
            _ntEditBox = null;

            // TVN_ENDLABELEDIT
            _editNode = null;
            string? editedText = null;
            if (newText is not null && newText != node.Text)
            {
                editedText = newText;
            }

            Controls.Remove(box);
            box.Dispose();
            if (hadFocus && CanFocus)
            {
                Focus();
            }

            NodeLabelEditEventArgs e = new(node, editedText);
            OnAfterLabelEdit(e);
            if (newText is not null && !e.CancelEdit && node.TreeView == this)
            {
                node._text = newText;
                node._ntTextWidth = -1;
                NTInvalidateLayout();
            }

            NTInvalidateNode(node);
        }
        finally
        {
            _ntEndingEdit = false;
        }
    }

    /// <summary>The edit control of the label: Enter commits, Escape cancels, losing the focus commits.</summary>
    private sealed class NTLabelEditBox : TextBox
    {
        private readonly TreeView _owner;

        internal NTLabelEditBox(TreeView owner)
        {
            _owner = owner;
            AutoSize = false;
            BorderStyle = BorderStyle.FixedSingle;
        }

        protected override bool IsInputKey(Keys keyData)
            => (keyData & ~Keys.Shift) is Keys.Return or Keys.Escape || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled)
            {
                return;
            }

            if (e.KeyCode is Keys.Return or Keys.Escape)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                _owner.NTEndEdit(cancel: e.KeyCode == Keys.Escape);
            }
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            _owner.NTPlaceEditBox();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            if (!IsDisposed && _owner._ntEditBox == this)
            {
                _owner.NTEndEdit(cancel: false);
            }
        }
    }
}
