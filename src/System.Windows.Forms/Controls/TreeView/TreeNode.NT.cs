// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

// The parts of TreeNode that talked to the native tree-view item (HTREEITEM, TVM_* messages): the item state now
// lives in the node and in its TreeView (see TreeView.NT.cs, which replaces SysTreeView32).
public partial class TreeNode
{
    /// <summary>The TVITEM fields that changed (what UpdateNode sent with TVM_SETITEM).</summary>
    [Flags]
    private enum TVITEM_MASK
    {
        TVIF_TEXT = 0x0001,
        TVIF_IMAGE = 0x0002,
        TVIF_PARAM = 0x0004,
        TVIF_STATE = 0x0008,
        TVIF_HANDLE = 0x0010,
        TVIF_SELECTEDIMAGE = 0x0020,
    }

    // Managed HTREEITEM values: unique per process, never reused.
    private static nint s_nextItemHandle;

    // TVIS_EXPANDED of the realized item.
    private bool _ntExpanded;

    // The row of the node in the flattened list of visible rows (valid when _ntRowVersion matches the TreeView's).
    internal int _ntRow;
    internal int _ntRowVersion;

    // Cached label width (-1 = not measured) and the font it was measured with.
    internal int _ntTextWidth = -1;
    internal Font? _ntTextWidthFont;

    /// <summary>The expanded state of the realized item (TVIS_EXPANDED).</summary>
    internal bool NTExpandedState
    {
        get => _ntExpanded;
        set => _ntExpanded = value;
    }

    /// <summary>
    ///  The bounding rectangle for the node (text area only). The coordinates
    ///  are relative to the upper left corner of the TreeView control.
    /// </summary>
    [Browsable(false)]
    public Rectangle Bounds
    {
        get
        {
            TreeView? tv = TreeView;
            if (tv is null || tv.IsDisposed)
            {
                return Rectangle.Empty;
            }

            // TVM_GETITEMRECT: the message creates the handle (and the items).
            if (!tv.IsHandleCreated)
            {
                _ = tv.Handle;
            }

            if (HTREEITEMInternal == 0)
            {
                return Rectangle.Empty;
            }

            return tv.NTGetNodeBounds(this, textOnly: true);
        }
    }

    /// <summary>
    ///  The bounding rectangle for the node (full row). The coordinates
    ///  are relative to the upper left corner of the TreeView control.
    /// </summary>
    internal Rectangle RowBounds
    {
        get
        {
            TreeView? tv = TreeView;
            if (tv is null || tv.IsDisposed)
            {
                return Rectangle.Empty;
            }

            // TVM_GETITEMRECT: the message creates the handle (and the items).
            if (!tv.IsHandleCreated)
            {
                _ = tv.Handle;
            }

            if (HTREEITEMInternal == 0)
            {
                return Rectangle.Empty;
            }

            return tv.NTGetNodeBounds(this, textOnly: false);
        }
    }

    // Checked does sanity checking and fires Before/AfterCheck events, then forwards to this
    // property to get/set the actual checked value.
    internal bool CheckedInternal
    {
        get => CheckedStateInternal;
        set
        {
            CheckedStateInternal = value;
            if (HTREEITEMInternal == 0)
            {
                return;
            }

            TreeView? tv = TreeView;
            if (tv is null || !tv.IsHandleCreated || tv.IsDisposed)
            {
                return;
            }

            tv.NTInvalidateNode(this);
        }
    }

    /// <summary>
    ///  The HTREEITEM handle associated with this node. If the handle
    ///  has not yet been created, this will force handle creation.
    /// </summary>
    [Browsable(false)]
    public IntPtr Handle => HTREEITEM;

    internal nint HTREEITEMInternal { get; private set; }

    internal nint HTREEITEM
    {
        get
        {
            if (HTREEITEMInternal == 0 && TreeView is not null)
            {
                TreeView.CreateControl(); // force handle creation
            }

            return HTREEITEMInternal;
        }
    }

    /// <summary>
    ///  Specifies whether this node is in the expanded state.
    /// </summary>
    [Browsable(false)]
    public bool IsExpanded => HTREEITEMInternal == 0 ? _expandOnRealization : _ntExpanded;

    /// <summary>
    ///  Specifies whether this node is in the selected state.
    /// </summary>
    [Browsable(false)]
    public bool IsSelected => HTREEITEMInternal != 0 && TreeView is { } tv && tv._ntCaret == this;

    /// <summary>
    ///  Specifies whether this node is visible.
    /// </summary>
    [Browsable(false)]
    public bool IsVisible
    {
        get
        {
            if (HTREEITEMInternal == 0)
            {
                return false;
            }

            TreeView tv = TreeView!;
            if (tv.IsDisposed)
            {
                return false;
            }

            Rectangle rc = tv.NTGetNodeBounds(this, textOnly: true);
            if (rc.IsEmpty)
            {
                return false;
            }

            Size size = tv.ClientSize;
            return rc.Bottom > 0 && rc.Right > 0 && rc.Top < size.Height && rc.Left < size.Width;
        }
    }

    /// <summary>
    ///  The next visible node. It may be a child, sibling,
    ///  or a node from another branch.
    /// </summary>
    [Browsable(false)]
    public TreeNode? NextVisibleNode
    {
        get
        {
            // TVGN_NEXTVISIBLE can only be sent if the specified node is visible.
            // So before sending, we check if this node is visible. If not, we find the first visible parent.
            TreeView? tv = TreeView;
            if (tv is null || tv.IsDisposed)
            {
                return null;
            }

            TreeNode? node = FirstVisibleParent;
            return node is null ? null : tv.NTGetVisibleNeighbor(node, 1);
        }
    }

    /// <summary>
    ///  The next visible node. It may be a parent, sibling,
    ///  or a node from another branch.
    /// </summary>
    [Browsable(false)]
    public TreeNode? PrevVisibleNode
    {
        get
        {
            // TVGN_PREVIOUSVISIBLE can only be sent if the specified node is visible.
            // So before sending, we check if this node is visible. If not, we find the first visible parent.
            TreeNode? node = FirstVisibleParent;
            TreeView? tv = TreeView;
            if (node is null || tv is null || tv.IsDisposed)
            {
                return null;
            }

            return tv.NTGetVisibleNeighbor(node, -1);
        }
    }

    /// <summary>
    ///  Initiate editing of the node's label.
    ///  Only effective if LabelEdit property is true.
    /// </summary>
    public void BeginEdit()
    {
        if (HTREEITEMInternal != 0)
        {
            TreeView tv = TreeView!;
            if (!tv.LabelEdit)
            {
                throw new InvalidOperationException(SR.TreeNodeBeginEditFailed);
            }

            if (!tv.Focused)
            {
                tv.Focus();
            }

            // TVM_EDITLABEL
            tv.NTBeginEdit(this);
        }
    }

    /// <summary>
    ///  Windows TreeView doesn't send the proper notifications on collapse, so we do it manually.
    /// </summary>
    private void DoCollapse(TreeView tv)
    {
        if (_ntExpanded && HTREEITEMInternal != 0)
        {
            TreeViewCancelEventArgs e = new(this, false, TreeViewAction.Collapse);
            tv.OnBeforeCollapse(e);
            if (!e.Cancel)
            {
                // TVM_EXPAND(TVE_COLLAPSE)
                tv.NTSetExpanded(this, false);
                tv.OnAfterCollapse(new TreeViewEventArgs(this));
            }
        }
    }

    /// <summary>
    ///  Terminate the editing of any tree view item's label.
    /// </summary>
    public void EndEdit(bool cancel)
    {
        TreeView? tv = TreeView;
        if (tv is null || tv.IsDisposed)
        {
            return;
        }

        // TVM_ENDEDITLABELNOW
        tv.NTEndEdit(cancel);
    }

    /// <summary>
    ///  Ensure that the node is visible, expanding nodes and scrolling the
    ///  TreeView control as necessary.
    /// </summary>
    public void EnsureVisible()
    {
        TreeView? tv = TreeView;
        if (tv is null || tv.IsDisposed)
        {
            return;
        }

        // TVM_ENSUREVISIBLE (forces the handle creation like SendMessage did).
        if (HTREEITEM != 0)
        {
            tv.NTEnsureVisible(this);
        }
    }

    /// <summary>
    ///  Expand the node.
    /// </summary>
    public void Expand()
    {
        TreeView? tv = TreeView;
        if (tv is null || !tv.IsHandleCreated)
        {
            _expandOnRealization = true;
            return;
        }

        if (!IsExpanded)
        {
            // TVM_EXPAND(TVE_EXPAND): TVN_ITEMEXPANDING/TVN_ITEMEXPANDED.
            tv.NTExpand(this);
        }

        _expandOnRealization = false;
    }

    internal void Realize(bool insertFirst)
    {
        TreeView? tv = TreeView;
        if (tv is null || !tv.IsHandleCreated || tv.IsDisposed)
        {
            return;
        }

        if (_parent is not null)
        {
            // Never realize the virtual root
            if (tv.InvokeRequired)
            {
                throw new InvalidOperationException(SR.InvalidCrossThreadControlCall);
            }

            // TVM_INSERTITEM
            if (HTREEITEMInternal == 0)
            {
                HTREEITEMInternal = ++s_nextItemHandle;
                tv._nodesByHandle[HTREEITEMInternal] = this;
            }

            _ntExpanded = false;
            tv.NTOnNodeInserted(this);
        }

        for (int i = _childCount - 1; i >= 0; i--)
        {
            _children[i].Realize(true);
        }

        // If node expansion was requested before the handle was created,
        // we can expand it now.
        if (_expandOnRealization)
        {
            Expand();
        }

        // If node collapse was requested before the handle was created,
        // we can expand it now.
        if (_collapseOnRealization)
        {
            Collapse();
        }
    }

    /// <summary>Forgets the item of a destroyed control, remembering its expanded state for the next realization.</summary>
    internal void NTUnrealize()
    {
        if (HTREEITEMInternal != 0)
        {
            _expandOnRealization = _ntExpanded;
        }

        HTREEITEMInternal = 0;
        _ntExpanded = false;
        for (int i = 0; i < _childCount; i++)
        {
            // TreeNodeCollection.AddRange fills the slots from the last one: they can be empty while it runs.
            _children[i]?.NTUnrealize();
        }
    }

    /// <summary>
    ///  Tell the TreeView to refresh this node
    /// </summary>
    private void UpdateNode(TVITEM_MASK mask)
    {
        if (HTREEITEMInternal == 0)
        {
            return;
        }

        TreeView tv = TreeView!;
        if (tv.IsDisposed)
        {
            return;
        }

        // TVM_SETITEM
        tv.NTOnNodeChanged(this, (mask & TVITEM_MASK.TVIF_TEXT) != 0);
    }

    internal void UpdateImage()
    {
        TreeView tv = TreeView!;
        if (tv.IsDisposed)
        {
            return;
        }

        tv.NTInvalidateNode(this);
    }
}
