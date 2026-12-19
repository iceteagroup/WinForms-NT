// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Runtime.CompilerServices;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

// The accessible objects of the items of the list controls (the items of a native LISTBOX, SysListView32, SysTreeView32
// and SysTabControl32 were exposed by OLEACC's proxies; the upstream UI Automation providers ListBoxItemAccessibleObject,
// ListViewItemBaseAccessibleObject, TreeNodeAccessibleObject and TabAccessibleObject are not ported). They give the
// screen readers the items as children of the control: name, role, states (selected, focused, checked, expanded),
// bounds, the item position, and the actions (select, toggle, expand, scroll into view).

/// <summary>The common part of the item accessible objects: the owner control and the item states.</summary>
internal abstract class NTItemAccessibleObject : AccessibleObject
{
    protected NTItemAccessibleObject(Control owner) => OwnerControl = owner;

    internal Control OwnerControl { get; }

    public override AccessibleObject? Parent => OwnerControl.AccessibilityObject;

    /// <summary>The item rectangle in the client coordinates of the owner, empty when not shown.</summary>
    protected abstract Rectangle ClientBounds { get; }

    public override Rectangle Bounds
    {
        get
        {
            if (!OwnerControl.IsHandleCreated || !OwnerControl.Visible)
            {
                return Rectangle.Empty;
            }

            Rectangle bounds = ClientBounds;
            return bounds.IsEmpty ? Rectangle.Empty : OwnerControl.RectangleToScreen(bounds);
        }
    }

    protected AccessibleStates BaseStates(bool selected, bool focused)
    {
        AccessibleStates states = AccessibleStates.Selectable | AccessibleStates.Focusable;
        if (!OwnerControl.Enabled)
        {
            states |= AccessibleStates.Unavailable;
        }

        if (selected)
        {
            states |= AccessibleStates.Selected;
        }

        if (focused && OwnerControl.Focused)
        {
            states |= AccessibleStates.Focused;
        }

        return states;
    }

    internal override PlatformAccessibleActions NTGetActions(AccessibleRole role, AccessibleStates states, string? defaultAction)
        => base.NTGetActions(role, states, defaultAction) | PlatformAccessibleActions.ScrollIntoView;
}

// ------------------------------------------------------------------------------------------------------------------
// ListBox, CheckedListBox
// ------------------------------------------------------------------------------------------------------------------

public partial class ListBox
{
    /// <summary>The accessible object of a <see cref="ListBox"/>: its children are the items.</summary>
    internal class NTListBoxAccessibleObject : ControlAccessibleObject
    {
        private readonly List<NTListBoxItemAccessibleObject> _items = [];

        public NTListBoxAccessibleObject(ListBox owner) : base(owner)
        {
        }

        private ListBox? List => Owner as ListBox;

        public override int GetChildCount() => List is { } list ? list.Items.Count : 0;

        public override AccessibleObject? GetChild(int index)
        {
            if (List is not { } list || index < 0 || index >= list.Items.Count)
            {
                return null;
            }

            if (_items.Count > list.Items.Count)
            {
                _items.RemoveRange(list.Items.Count, _items.Count - list.Items.Count);
            }

            while (_items.Count <= index)
            {
                _items.Add(CreateItem(list, _items.Count));
            }

            return _items[index];
        }

        private protected virtual NTListBoxItemAccessibleObject CreateItem(ListBox list, int index) => new(list, index);

        public override AccessibleObject? GetFocused()
        {
            if (List is { Focused: true } list && list.FocusedIndex is int focused && focused >= 0)
            {
                return GetChild(focused);
            }

            return base.GetFocused();
        }

        public override AccessibleObject? GetSelected()
            => List is { } list && list.SelectedIndex >= 0 ? GetChild(list.SelectedIndex) : null;

        public override AccessibleStates State
        {
            get
            {
                AccessibleStates states = base.State;
                if (List is { SelectionMode: SelectionMode.MultiSimple or SelectionMode.MultiExtended })
                {
                    states |= AccessibleStates.MultiSelectable;
                }

                return states;
            }
        }
    }

    /// <summary>An item of a <see cref="ListBox"/>.</summary>
    internal class NTListBoxItemAccessibleObject : NTItemAccessibleObject
    {
        public NTListBoxItemAccessibleObject(ListBox owner, int index) : base(owner)
        {
            Owner = owner;
            Index = index;
        }

        internal ListBox Owner { get; }

        internal int Index { get; }

        private bool Exists => Index < Owner.Items.Count;

        public override string? Name
        {
            get => Exists ? Owner.GetItemText(Owner.Items[Index]) : null;
            set { }
        }

        public override AccessibleRole Role => AccessibleRole.ListItem;

        protected override Rectangle ClientBounds => Exists ? Owner.GetItemRectangle(Index) : Rectangle.Empty;

        public override AccessibleStates State
        {
            get
            {
                if (!Exists)
                {
                    return AccessibleStates.Unavailable;
                }

                AccessibleStates states = BaseStates(Owner.GetSelected(Index), Owner.FocusedIndex == Index);
                if (Owner.SelectionMode is SelectionMode.MultiSimple or SelectionMode.MultiExtended)
                {
                    states |= AccessibleStates.MultiSelectable;
                }

                return states;
            }
        }

        public override void DoDefaultAction() => Select(AccessibleSelection.TakeSelection);

        public override void Select(AccessibleSelection flags)
        {
            if (!Exists || Owner.SelectionMode == SelectionMode.None)
            {
                return;
            }

            if ((flags & AccessibleSelection.TakeFocus) != 0)
            {
                Owner.Focus();
                if (Owner.IsHandleCreated)
                {
                    Owner.NTList.CaretIndex = Index;
                }
            }

            if ((flags & AccessibleSelection.TakeSelection) != 0)
            {
                if (Owner.SelectionMode == SelectionMode.One)
                {
                    Owner.SelectedIndex = Index;
                }
                else
                {
                    Owner.ClearSelected();
                    Owner.SetSelected(Index, true);
                }
            }
            else if ((flags & AccessibleSelection.AddSelection) != 0)
            {
                Owner.SetSelected(Index, true);
            }
            else if ((flags & AccessibleSelection.RemoveSelection) != 0 && Owner.SelectionMode != SelectionMode.One)
            {
                Owner.SetSelected(Index, false);
            }
        }

        internal override bool NTScrollIntoView()
        {
            if (!Exists || !Owner.IsHandleCreated)
            {
                return false;
            }

            Owner.NTList.EnsureVisible(Index);
            Owner.Invalidate();
            return true;
        }

        internal override (int Index, int Count) NTItemPosition => (Index, Owner.Items.Count);

        public override string ToString() => $"ListBoxItem {Index}: {Name}";
    }
}

public partial class CheckedListBox
{
    /// <summary>The accessible object of a <see cref="CheckedListBox"/>: its items are check buttons.</summary>
    internal sealed class NTCheckedListBoxAccessibleObject : NTListBoxAccessibleObject
    {
        public NTCheckedListBoxAccessibleObject(CheckedListBox owner) : base(owner)
        {
        }

        private protected override NTListBoxItemAccessibleObject CreateItem(ListBox list, int index)
            => new NTCheckedListBoxItemAccessibleObject((CheckedListBox)list, index);
    }

    internal sealed class NTCheckedListBoxItemAccessibleObject : ListBox.NTListBoxItemAccessibleObject
    {
        public NTCheckedListBoxItemAccessibleObject(CheckedListBox owner, int index) : base(owner, index)
        {
        }

        private CheckedListBox CheckedList => (CheckedListBox)Owner;

        public override AccessibleRole Role => AccessibleRole.CheckButton;

        public override AccessibleStates State
        {
            get
            {
                AccessibleStates states = base.State;
                if (Index < Owner.Items.Count)
                {
                    states |= CheckedList.GetItemCheckState(Index) switch
                    {
                        CheckState.Checked => AccessibleStates.Checked,
                        CheckState.Indeterminate => AccessibleStates.Indeterminate,
                        _ => AccessibleStates.None,
                    };
                }

                return states;
            }
        }

        public override string DefaultAction
            => Index < Owner.Items.Count && CheckedList.GetItemChecked(Index) ? SR.AccessibleActionUncheck : SR.AccessibleActionCheck;

        public override void DoDefaultAction()
        {
            if (Index < Owner.Items.Count)
            {
                CheckedList.SetItemChecked(Index, !CheckedList.GetItemChecked(Index));
            }
        }

        internal override PlatformAccessibleActions NTGetActions(AccessibleRole role, AccessibleStates states, string? defaultAction)
            => (base.NTGetActions(role, states, defaultAction) & ~PlatformAccessibleActions.Invoke) | PlatformAccessibleActions.Toggle;
    }
}

// ------------------------------------------------------------------------------------------------------------------
// ListView
// ------------------------------------------------------------------------------------------------------------------

public partial class ListView
{
    /// <summary>
    ///  The accessible object of a <see cref="ListView"/> (upstream's ListViewAccessibleObject): its children are the
    ///  items (in details view, a row of column headers and the items as rows of sub-item cells).
    /// </summary>
    internal class ListViewAccessibleObject : ControlAccessibleObject
    {
        private static readonly ConditionalWeakTable<ListViewItem, NTListViewItemAccessibleObject> s_items = new();

        internal ListViewAccessibleObject(ListView owner) : base(owner)
        {
        }

        private NTListViewHeaderRowAccessibleObject? _headerRow;

        private ListView? List => Owner as ListView;

        /// <summary>Whether the list is a table: the details view with columns (its items are rows of sub-item cells).</summary>
        internal static bool IsTable(ListView list) => list.View == View.Details && list.Columns.Count > 0;

        // In the details view with a header, the first child is the row of the column headers.
        private static int ItemOffset(ListView list) => IsTable(list) && list.HeaderStyle != ColumnHeaderStyle.None ? 1 : 0;

        public override int GetChildCount() => List is { } list ? list.Items.Count + ItemOffset(list) : 0;

        public override AccessibleObject? GetChild(int index)
        {
            if (List is not { } list || index < 0)
            {
                return null;
            }

            if (ItemOffset(list) == 1)
            {
                if (index == 0)
                {
                    return _headerRow ??= new NTListViewHeaderRowAccessibleObject(list);
                }

                index--;
            }

            return index < list.Items.Count ? ItemObject(list, list.Items[index], index) : null;
        }

        internal override (int Rows, int Columns) NTTableSize
            => List is { } list && IsTable(list) ? (list.Items.Count, list.Columns.Count) : (-1, -1);

        // A large list holds the items around its view (the others are realized on demand, NTRealizeCell).
        internal override IEnumerable<int>? NTRealizedChildren
        {
            get
            {
                if (List is not { } list || list.Items.Count <= PlatformAccessibilityTree.VirtualizationThreshold)
                {
                    return null;
                }

                (int first, int last) = list.NTItemsInView();
                int offset = ItemOffset(list);
                IEnumerable<int> items = NTRealizedRange(Math.Max(0, first), Math.Max(0, last), list.Items.Count, offset);
                return offset == 1 ? items.Prepend(0) : items;
            }
        }

        internal override bool NTRealizeCell(int row, int column)
        {
            if (List is not { } list || row < 0 || row >= list.Items.Count)
            {
                return false;
            }

            list.EnsureVisible(row);
            return true;
        }

        internal override PlatformTableSelectionModes NTTableSelectionModes
            => List is { } list && IsTable(list)
                ? PlatformTableSelectionModes.Rows | (list.MultiSelect ? PlatformTableSelectionModes.Multiple : PlatformTableSelectionModes.None)
                : PlatformTableSelectionModes.None;

        internal override (IReadOnlyList<int> Rows, IReadOnlyList<int> Columns)? NTTableSelection
            => List is { } list && IsTable(list) ? ([.. list.SelectedIndices.Cast<int>().Order()], []) : null;

        internal override bool NTSelectTableRow(int row, PlatformSelectionChange change)
        {
            if (List is not { } list || row < 0 || row >= list.Items.Count)
            {
                return false;
            }

            if (change == PlatformSelectionChange.Replace || !list.MultiSelect && change == PlatformSelectionChange.Add)
            {
                list.SelectedIndices.Clear();
            }

            list.Items[row].Selected = change != PlatformSelectionChange.Remove;
            return true;
        }

        /// <summary>The accessible object of an item (one per item; a new one for the items of a virtual list).</summary>
        internal static AccessibleObject ItemObject(ListView list, ListViewItem item, int index = -1)
            => list.VirtualMode
                ? new NTListViewItemAccessibleObject(list, item, index >= 0 ? index : item.Index)
                : s_items.GetValue(item, i => new NTListViewItemAccessibleObject(list, i, -1));

        public override AccessibleObject? GetFocused()
            => List is { Focused: true, FocusedItem: { } item } list ? GetChild(item.Index + ItemOffset(list)) : base.GetFocused();

        public override AccessibleStates State
            => List is { MultiSelect: true } ? base.State | AccessibleStates.MultiSelectable : base.State;
    }

    /// <summary>An item of a <see cref="ListView"/>.</summary>
    internal sealed class NTListViewItemAccessibleObject : NTItemAccessibleObject
    {
        private readonly ListViewItem _item;
        private readonly int _virtualIndex;

        public NTListViewItemAccessibleObject(ListView owner, ListViewItem item, int virtualIndex) : base(owner)
        {
            List = owner;
            _item = item;
            _virtualIndex = virtualIndex;
        }

        private ListView List { get; }

        private int Index => _virtualIndex >= 0 ? _virtualIndex : _item.Index;

        private bool Exists => Index >= 0 && Index < List.Items.Count;

        public override string? Name
        {
            get => _item.Text;
            set { }
        }

        public override AccessibleRole Role => AccessibleRole.ListItem;

        public override string? Description
        {
            get
            {
                // The sub-items of the details view, read after the name ("Size: 12 KB, Type: Text document").
                if (List.View != View.Details || _item.SubItems.Count <= 1)
                {
                    return null;
                }

                List<string> parts = [];
                for (int i = 1; i < _item.SubItems.Count && i < List.Columns.Count; i++)
                {
                    parts.Add($"{List.Columns[i].Text}: {_item.SubItems[i].Text}");
                }

                return string.Join(", ", parts);
            }
        }

        protected override Rectangle ClientBounds => Exists && List.IsHandleCreated ? List.GetItemRect(Index) : Rectangle.Empty;

        public override AccessibleStates State
        {
            get
            {
                if (!Exists)
                {
                    return AccessibleStates.Unavailable;
                }

                AccessibleStates states = BaseStates(_item.Selected, _item.Focused);
                if (List.MultiSelect)
                {
                    states |= AccessibleStates.MultiSelectable;
                }

                if (List.CheckBoxes && _item.Checked)
                {
                    states |= AccessibleStates.Checked;
                }

                return states;
            }
        }

        public override string? DefaultAction => SR.AccessibleActionDoubleClick;

        public override void DoDefaultAction()
        {
            if (Exists)
            {
                List.NTActivateItemForAccessibility(Index);
            }
        }

        public override void Select(AccessibleSelection flags)
        {
            if (!Exists)
            {
                return;
            }

            if ((flags & AccessibleSelection.TakeFocus) != 0)
            {
                List.Focus();
                _item.Focused = true;
            }

            if ((flags & AccessibleSelection.TakeSelection) != 0)
            {
                List.SelectedIndices.Clear();
                _item.Selected = true;
            }
            else if ((flags & AccessibleSelection.AddSelection) != 0)
            {
                _item.Selected = true;
            }
            else if ((flags & AccessibleSelection.RemoveSelection) != 0)
            {
                _item.Selected = false;
            }
        }

        internal override PlatformAccessibleActions NTGetActions(AccessibleRole role, AccessibleStates states, string? defaultAction)
        {
            PlatformAccessibleActions actions = base.NTGetActions(role, states, defaultAction);
            return List.CheckBoxes ? actions | PlatformAccessibleActions.Toggle : actions;
        }

        internal override bool NTPerform(PlatformAccessibleAction action, string? text, double value)
        {
            if (action == PlatformAccessibleAction.Toggle && List.CheckBoxes && Exists)
            {
                _item.Checked = !_item.Checked;
                return true;
            }

            return base.NTPerform(action, text, value);
        }

        internal override bool NTScrollIntoView()
        {
            if (!Exists)
            {
                return false;
            }

            List.EnsureVisible(Index);
            return true;
        }

        internal override (int Index, int Count) NTItemPosition => (Index, List.Items.Count);

        // In the details view an item is a row: its children are the cells of its sub-items, one per column.
        private NTListViewSubItemAccessibleObject[]? _cells;

        public override int GetChildCount() => Exists && ListViewAccessibleObject.IsTable(List) ? List.Columns.Count : 0;

        public override AccessibleObject? GetChild(int index)
        {
            if (index < 0 || index >= GetChildCount())
            {
                return null;
            }

            if (_cells is null || _cells.Length != List.Columns.Count)
            {
                _cells = new NTListViewSubItemAccessibleObject[List.Columns.Count];
            }

            return _cells[index] ??= new NTListViewSubItemAccessibleObject(List, this, index);
        }

        internal ListViewItem Item => _item;

        internal int ItemIndex => Index;

        public override bool Equals(object? obj)
            => obj is NTListViewItemAccessibleObject other && other.List == List && (_virtualIndex >= 0 ? other._virtualIndex == _virtualIndex : other._item == _item);

        public override int GetHashCode() => _virtualIndex >= 0 ? _virtualIndex : _item.GetHashCode();
    }

    /// <summary>A cell of an item of a <see cref="ListView"/> in details view: the text of a sub-item, under its column header.</summary>
    internal sealed class NTListViewSubItemAccessibleObject : NTItemAccessibleObject
    {
        private readonly NTListViewItemAccessibleObject _row;
        private readonly int _column;

        public NTListViewSubItemAccessibleObject(ListView owner, NTListViewItemAccessibleObject row, int column) : base(owner)
        {
            List = owner;
            _row = row;
            _column = column;
        }

        private ListView List { get; }

        private bool Exists => _row.ItemIndex >= 0 && _row.ItemIndex < List.Items.Count && _column < List.Columns.Count;

        public override AccessibleObject? Parent => _row;

        public override string? Name
        {
            get => Exists && _column < _row.Item.SubItems.Count ? _row.Item.SubItems[_column].Text : string.Empty;
            set { }
        }

        public override AccessibleRole Role => AccessibleRole.Cell;

        protected override Rectangle ClientBounds
            => Exists && List.IsHandleCreated ? List.GetSubItemRect(_row.ItemIndex, _column) : Rectangle.Empty;

        public override AccessibleStates State
        {
            get
            {
                if (!Exists)
                {
                    return AccessibleStates.Unavailable;
                }

                AccessibleStates states = AccessibleStates.ReadOnly | (_row.Item.Selected ? AccessibleStates.Selected : AccessibleStates.None);
                return List.Enabled ? states : states | AccessibleStates.Unavailable;
            }
        }

        internal override PlatformAccessibleActions NTGetActions(AccessibleRole role, AccessibleStates states, string? defaultAction)
            => PlatformAccessibleActions.ScrollIntoView;

        internal override bool NTScrollIntoView()
        {
            if (!Exists)
            {
                return false;
            }

            List.EnsureVisible(_row.ItemIndex);
            return true;
        }

        internal override (int Row, int Column) NTCellPosition => Exists ? (_row.ItemIndex, _column) : (-1, -1);
    }

    /// <summary>The row of the column headers of a <see cref="ListView"/> in details view.</summary>
    internal sealed class NTListViewHeaderRowAccessibleObject : NTItemAccessibleObject
    {
        private NTListViewColumnHeaderAccessibleObject[]? _headers;

        public NTListViewHeaderRowAccessibleObject(ListView owner) : base(owner) => List = owner;

        private ListView List { get; }

        public override AccessibleRole Role => AccessibleRole.Row;

        public override string? Name
        {
            get => null;
            set { }
        }

        public override AccessibleStates State => AccessibleStates.ReadOnly;

        protected override Rectangle ClientBounds
        {
            get
            {
                Rectangle bounds = Rectangle.Empty;
                for (int i = 0; i < List.Columns.Count; i++)
                {
                    Rectangle header = List.NTColumnHeaderRect(i);
                    bounds = bounds.IsEmpty ? header : Rectangle.Union(bounds, header);
                }

                return bounds;
            }
        }

        internal override PlatformAccessibleActions NTGetActions(AccessibleRole role, AccessibleStates states, string? defaultAction)
            => PlatformAccessibleActions.None;

        public override int GetChildCount() => List.Columns.Count;

        public override AccessibleObject? GetChild(int index)
        {
            if (index < 0 || index >= List.Columns.Count)
            {
                return null;
            }

            if (_headers is null || _headers.Length != List.Columns.Count)
            {
                _headers = new NTListViewColumnHeaderAccessibleObject[List.Columns.Count];
            }

            return _headers[index] ??= new NTListViewColumnHeaderAccessibleObject(List, this, index);
        }
    }

    /// <summary>A column header of a <see cref="ListView"/> in details view (a click sorts, as upstream's header items).</summary>
    internal sealed class NTListViewColumnHeaderAccessibleObject : NTItemAccessibleObject
    {
        private readonly AccessibleObject _row;
        private readonly int _column;

        public NTListViewColumnHeaderAccessibleObject(ListView owner, AccessibleObject row, int column) : base(owner)
        {
            List = owner;
            _row = row;
            _column = column;
        }

        private ListView List { get; }

        public override AccessibleObject? Parent => _row;

        public override string? Name
        {
            get => _column < List.Columns.Count ? List.Columns[_column].Text : null;
            set { }
        }

        public override AccessibleRole Role => AccessibleRole.ColumnHeader;

        public override AccessibleStates State => List.Enabled ? AccessibleStates.None : AccessibleStates.Unavailable;

        public override string? DefaultAction => List.HeaderStyle == ColumnHeaderStyle.Clickable ? SR.AccessibleActionClick : null;

        public override void DoDefaultAction()
        {
            if (_column < List.Columns.Count && List.HeaderStyle == ColumnHeaderStyle.Clickable)
            {
                List.NTClickColumnForAccessibility(_column);
            }
        }

        protected override Rectangle ClientBounds => _column < List.Columns.Count ? List.NTColumnHeaderRect(_column) : Rectangle.Empty;

        internal override PlatformAccessibleActions NTGetActions(AccessibleRole role, AccessibleStates states, string? defaultAction)
            => defaultAction is null || (states & AccessibleStates.Unavailable) != 0 ? PlatformAccessibleActions.None : PlatformAccessibleActions.Invoke;

        internal override (int Row, int Column) NTCellPosition => _column < List.Columns.Count ? (-1, _column) : (-1, -1);
    }
}

// ------------------------------------------------------------------------------------------------------------------
// TreeView
// ------------------------------------------------------------------------------------------------------------------

public partial class TreeView
{
    private static readonly ConditionalWeakTable<TreeNode, NTTreeNodeAccessibleObject> s_ntNodeObjects = new();

    internal static NTTreeNodeAccessibleObject NTNodeAccessibleObject(TreeView owner, TreeNode node)
        => s_ntNodeObjects.GetValue(node, n => new TreeNode.TreeNodeAccessibleObject(n, owner));

    /// <summary>The accessible object of a <see cref="TreeView"/>: its children are the root nodes.</summary>
    internal sealed class NTTreeViewAccessibleObject : ControlAccessibleObject
    {
        public NTTreeViewAccessibleObject(TreeView owner) : base(owner)
        {
        }

        private TreeView? Tree => Owner as TreeView;

        public override int GetChildCount() => Tree is { } tree ? tree.Nodes.Count : 0;

        public override AccessibleObject? GetChild(int index)
            => Tree is { } tree && index >= 0 && index < tree.Nodes.Count ? NTNodeAccessibleObject(tree, tree.Nodes[index]) : null;

        public override AccessibleObject? GetFocused()
            => Tree is { Focused: true, SelectedNode: { } node } tree ? NTNodeAccessibleObject(tree, node) : base.GetFocused();

        public override AccessibleObject? GetSelected()
            => Tree is { SelectedNode: { } node } tree ? NTNodeAccessibleObject(tree, node) : null;
    }

    /// <summary>A node of a <see cref="TreeView"/>: its children are its child nodes while it is expanded.</summary>
    internal class NTTreeNodeAccessibleObject : NTItemAccessibleObject
    {
        private readonly TreeNode _node;

        public NTTreeNodeAccessibleObject(TreeView owner, TreeNode node) : base(owner)
        {
            Tree = owner;
            _node = node;
        }

        private TreeView Tree { get; }

        public override AccessibleObject? Parent
            => _node.Parent is { } parent ? NTNodeAccessibleObject(Tree, parent) : Tree.AccessibilityObject;

        public override string? Name
        {
            get => _node.Text;
            set { }
        }

        public override AccessibleRole Role => AccessibleRole.OutlineItem;

        /// <summary>The level of the node, as the native tree view gave it.</summary>
        public override string? Value
        {
            get => _node.Level.ToString(Globalization.CultureInfo.InvariantCulture);
            set { }
        }

        protected override Rectangle ClientBounds => _node.TreeView == Tree && _node.IsVisible ? _node.Bounds : Rectangle.Empty;

        public override AccessibleStates State
        {
            get
            {
                if (_node.TreeView != Tree)
                {
                    return AccessibleStates.Unavailable;
                }

                AccessibleStates states = BaseStates(Tree.SelectedNode == _node, Tree.SelectedNode == _node);
                if (_node.Nodes.Count > 0)
                {
                    states |= _node.IsExpanded ? AccessibleStates.Expanded : AccessibleStates.Collapsed;
                }

                if (Tree.CheckBoxes && _node.Checked)
                {
                    states |= AccessibleStates.Checked;
                }

                return states;
            }
        }

        public override string? DefaultAction
            => _node.Nodes.Count == 0 ? null : _node.IsExpanded ? SR.AccessibleActionCollapse : SR.AccessibleActionExpand;

        public override void DoDefaultAction() => _node.Toggle();

        public override int GetChildCount() => _node.IsExpanded ? _node.Nodes.Count : 0;

        public override AccessibleObject? GetChild(int index)
            => _node.IsExpanded && index >= 0 && index < _node.Nodes.Count ? NTNodeAccessibleObject(Tree, _node.Nodes[index]) : null;

        public override void Select(AccessibleSelection flags)
        {
            if (_node.TreeView != Tree)
            {
                return;
            }

            if ((flags & AccessibleSelection.TakeFocus) != 0)
            {
                Tree.Focus();
            }

            if ((flags & (AccessibleSelection.TakeSelection | AccessibleSelection.TakeFocus | AccessibleSelection.AddSelection)) != 0)
            {
                Tree.SelectedNode = _node;
            }
        }

        internal override PlatformAccessibleActions NTGetActions(AccessibleRole role, AccessibleStates states, string? defaultAction)
        {
            PlatformAccessibleActions actions = base.NTGetActions(role, states, defaultAction) & ~(PlatformAccessibleActions.Invoke | PlatformAccessibleActions.AddToSelection | PlatformAccessibleActions.RemoveFromSelection);
            return Tree.CheckBoxes ? actions | PlatformAccessibleActions.Toggle : actions;
        }

        internal override bool NTPerform(PlatformAccessibleAction action, string? text, double value)
        {
            switch (action)
            {
                case PlatformAccessibleAction.Toggle when Tree.CheckBoxes:
                    _node.Checked = !_node.Checked;
                    return true;
                case PlatformAccessibleAction.Expand:
                    _node.Expand();
                    return true;
                case PlatformAccessibleAction.Collapse:
                    _node.Collapse();
                    return true;
                default:
                    return base.NTPerform(action, text, value);
            }
        }

        internal override bool NTScrollIntoView()
        {
            _node.EnsureVisible();
            return true;
        }

        internal override (int Index, int Count) NTItemPosition
            => (_node.Index, _node.Parent is { } parent ? parent.Nodes.Count : Tree.Nodes.Count);
    }
}

// ------------------------------------------------------------------------------------------------------------------
// TabControl
// ------------------------------------------------------------------------------------------------------------------

public partial class TabControl
{
    /// <summary>The accessible object of a <see cref="TabControl"/>: the tabs, then the selected page.</summary>
    internal sealed class NTTabControlAccessibleObject : ControlAccessibleObject
    {
        private readonly List<NTTabAccessibleObject> _tabs = [];

        public NTTabControlAccessibleObject(TabControl owner) : base(owner)
        {
        }

        private TabControl? Tabs => Owner as TabControl;

        public override AccessibleRole Role
            => Owner is { AccessibleRole: not AccessibleRole.Default } owner ? owner.AccessibleRole : AccessibleRole.PageTabList;

        public override int GetChildCount()
            => Tabs is { } tabs ? tabs.TabPages.Count + (tabs.SelectedTab is { Visible: true } ? 1 : 0) : 0;

        public override AccessibleObject? GetChild(int index)
        {
            if (Tabs is not { } tabs || index < 0)
            {
                return null;
            }

            int count = tabs.TabPages.Count;
            if (index < count)
            {
                if (_tabs.Count > count)
                {
                    _tabs.RemoveRange(count, _tabs.Count - count);
                }

                while (_tabs.Count <= index)
                {
                    _tabs.Add(new NTTabAccessibleObject(tabs, _tabs.Count));
                }

                return _tabs[index];
            }

            return index == count && tabs.SelectedTab is { Visible: true } page ? page.AccessibilityObject : null;
        }

        public override AccessibleObject? GetFocused()
            => Tabs is { Focused: true, SelectedIndex: >= 0 } tabs ? GetChild(tabs.SelectedIndex) : base.GetFocused();

        public override AccessibleObject? GetSelected()
            => Tabs is { SelectedIndex: >= 0 } tabs ? GetChild(tabs.SelectedIndex) : null;
    }

    /// <summary>A tab of a <see cref="TabControl"/>.</summary>
    internal sealed class NTTabAccessibleObject : NTItemAccessibleObject
    {
        public NTTabAccessibleObject(TabControl owner, int index) : base(owner)
        {
            Tabs = owner;
            Index = index;
        }

        private TabControl Tabs { get; }

        private int Index { get; }

        private bool Exists => Index < Tabs.TabPages.Count;

        public override string? Name
        {
            get => Exists ? WindowsFormsUtils.TextWithoutMnemonics(Tabs.TabPages[Index].Text) : null;
            set { }
        }

        public override AccessibleRole Role => AccessibleRole.PageTab;

        protected override Rectangle ClientBounds => Exists && Tabs.IsHandleCreated ? Tabs.GetTabRect(Index) : Rectangle.Empty;

        public override AccessibleStates State
            => Exists ? BaseStates(Tabs.SelectedIndex == Index, Tabs.SelectedIndex == Index) : AccessibleStates.Unavailable;

        public override string? DefaultAction => SR.AccessibleActionClick;

        public override void DoDefaultAction() => Select(AccessibleSelection.TakeSelection);

        public override void Select(AccessibleSelection flags)
        {
            if (!Exists || !Tabs.Enabled)
            {
                return;
            }

            if ((flags & AccessibleSelection.TakeFocus) != 0)
            {
                Tabs.Focus();
            }

            if ((flags & (AccessibleSelection.TakeSelection | AccessibleSelection.TakeFocus | AccessibleSelection.AddSelection)) != 0)
            {
                Tabs.SelectedIndex = Index;
            }
        }

        internal override PlatformAccessibleActions NTGetActions(AccessibleRole role, AccessibleStates states, string? defaultAction)
            => base.NTGetActions(role, states, defaultAction) & ~(PlatformAccessibleActions.AddToSelection | PlatformAccessibleActions.RemoveFromSelection | PlatformAccessibleActions.ScrollIntoView);

        internal override (int Index, int Count) NTItemPosition => (Index, Tabs.TabPages.Count);

        // A tab controls its page (shown while the tab is selected).
        internal override IEnumerable<(PlatformAccessibleRelationType Type, AccessibleObject Target)>? NTRelations
            => Exists && Tabs.TabPages[Index] is { Visible: true } page ? [(PlatformAccessibleRelationType.ControllerFor, page.AccessibilityObject)] : null;
    }
}
