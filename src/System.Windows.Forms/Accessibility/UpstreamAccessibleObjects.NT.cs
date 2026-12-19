// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// The upstream accessible object types that code and tests name (TextBoxBase.TextBoxBaseAccessibleObject with its
// text provider, TextBox.TextBoxAccessibleObject, TreeNode.TreeNodeAccessibleObject, ListViewItem.AccessibilityObject).
// Their UI Automation providers are the platform bridges (docs/ARCHITECTURE.md, Accessibility): the text provider
// gives the text source that PlatformAccessibilityTree snapshots (PlatformAccessibleText).

public abstract partial class TextBoxBase
{
    /// <summary>The accessible object of a text box (upstream: the UI Automation Text and Value provider).</summary>
    internal class TextBoxBaseAccessibleObject : ControlAccessibleObject
    {
        private TextBoxBaseUiaTextProvider? _textProvider;

        public TextBoxBaseAccessibleObject(TextBoxBase owner) : base(owner)
            => _textProvider = new TextBoxBaseUiaTextProvider(owner);

        /// <summary>The text provider, <see langword="null"/> once the owner is disposed.</summary>
        internal TextBoxBaseUiaTextProvider? TextProvider => _textProvider;

        internal void ClearOwnerControl() => _textProvider = null;

        internal override NTAccessibleTextSource? NTTextSource => _textProvider?.Source;
    }

    /// <summary>The text provider of a text box: its text engine and the control that shows it.</summary>
    internal sealed class TextBoxBaseUiaTextProvider
    {
        private readonly TextBoxBase _owner;

        public TextBoxBaseUiaTextProvider(TextBoxBase owner) => _owner = owner;

        /// <summary>The text source of the accessibility snapshots, <see langword="null"/> before the handle exists.</summary>
        internal NTAccessibleTextSource? Source
            => _owner.IsHandleCreated && !_owner.IsDisposed
                ? new NTAccessibleTextSource(_owner, _owner.NTEngine, _owner.NTPasswordProtect, _owner.ReadOnly)
                : null;
    }

    /// <summary>Releases the text provider of the accessible object (Dispose).</summary>
    private void NTReleaseTextProvider()
    {
        if (IsAccessibilityObjectCreated && AccessibilityObject is TextBoxBaseAccessibleObject accessibleObject)
        {
            accessibleObject.ClearOwnerControl();
        }
    }
}

public partial class TextBox
{
    /// <summary>The accessible object of a <see cref="TextBox"/>.</summary>
    internal class TextBoxAccessibleObject : TextBoxBaseAccessibleObject
    {
        public TextBoxAccessibleObject(TextBox owner) : base(owner)
        {
        }
    }
}

public partial class TreeNode
{
    /// <summary>The accessible object of a tree node (the item of the tree view's accessible object).</summary>
    internal sealed class TreeNodeAccessibleObject : TreeView.NTTreeNodeAccessibleObject
    {
        private readonly TreeView _owningTreeView;

        public TreeNodeAccessibleObject(TreeNode owningTreeNode, TreeView owningTreeView) : base(owningTreeView, owningTreeNode)
            => _owningTreeView = owningTreeView;

        /// <summary>The element at a point of the screen: the tree view answers for its nodes.</summary>
        public override AccessibleObject? HitTest(int x, int y)
            => x < 0 || y < 0 ? null : _owningTreeView.AccessibilityObject.HitTest(x, y);
    }
}

public partial class ListViewItem
{
    // Set by tests (upstream's field, through TestAccessor): replaces the accessible object of the item.
#pragma warning disable CS0649 // Never assigned here: the upstream tests set it by reflection.
    private AccessibleObject? _accessibilityObject;
#pragma warning restore CS0649

    /// <summary>The accessible object of the item in its list view.</summary>
    /// <exception cref="InvalidOperationException">The item is not in a list view.</exception>
    internal virtual AccessibleObject AccessibilityObject
    {
        get
        {
            if (_accessibilityObject is { } custom)
            {
                return custom;
            }

            ListView owner = ListView ?? throw new InvalidOperationException(SR.ListViewItemAccessibilityObjectRequiresListView);
            return ListView.ListViewAccessibleObject.ItemObject(owner, this);
        }
    }

    /// <summary>
    ///  The base of upstream's accessible objects of the items (one per view); WinForms-NT's item accessible object is
    ///  <c>ListView.NTListViewItemAccessibleObject</c>, for every view. Kept for the code and tests that derive from it.
    /// </summary>
    internal abstract class ListViewItemBaseAccessibleObject : AccessibleObject
    {
        private protected readonly ListViewItem _owningItem;

        protected ListViewItemBaseAccessibleObject(ListViewItem owningItem)
        {
            ArgumentNullException.ThrowIfNull(owningItem);
            _owningItem = owningItem;
        }

        /// <summary>The view the object is made for.</summary>
        protected abstract View View { get; }

        public override string? Name
        {
            get => _owningItem.Text;
            set { }
        }

        public override AccessibleRole Role => AccessibleRole.ListItem;

        public override AccessibleObject? Parent => _owningItem.ListView?.AccessibilityObject;
    }
}
