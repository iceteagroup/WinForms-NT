// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Accessibility;

namespace System.Windows.Forms;

// The accessible objects of a combo box, as the native COMBOBOX gave them through OLEACC and the upstream UI Automation
// providers (ComboBoxAccessibleObject, ComboBoxChildEditUiaProvider, ComboBoxChildListUiaProvider,
// ComboBoxItemAccessibleObject): the edit field (DropDown and Simple styles) with its text, the list with the items,
// which can be selected without opening the list. The list is shown (has bounds) while it is dropped down, or always
// for the Simple style.
public partial class ComboBox
{
    // The edit field and its accessible object (upstream's _childEdit and _childEditAccessibleObject).
    private NTChildEditWindow? _childEdit;
    private ComboBoxChildEditUiaProvider? _childEditAccessibleObject;
    private string? _ntLastAccessibleText;

    /// <summary>The accessible object of the edit field.</summary>
    internal ComboBoxChildEditUiaProvider ChildEditAccessibleObject
        => _childEditAccessibleObject ??= new ComboBoxChildEditUiaProvider(this, _childEdit?.HWND ?? HWND.Null);

    /// <summary>Upstream's text events of the edit field, raised when the accessible object exists.</summary>
    private void NTRaiseChildEditEvent(UIA_EVENT_ID eventId)
    {
        if (IsAccessibilityObjectCreated && _childEdit is not null)
        {
            ChildEditAccessibleObject.RaiseAutomationEvent(eventId);
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);

        // The caret moved or the text changed in the edit field.
        NTRaiseChildEditEvent(UIA_EVENT_ID.UIA_Text_TextSelectionChangedEventId);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (IsAccessibilityObjectCreated && _childEdit is not null && ChildEditAccessibleObject.Bounds.Contains(PointToScreen(e.Location)))
        {
            ChildEditAccessibleObject.RaiseAutomationEvent(UIA_EVENT_ID.UIA_Text_TextSelectionChangedEventId);
        }
    }

    /// <summary>The accessible object of a <see cref="ComboBox"/>: its children are the edit field and the list.</summary>
    internal sealed class ComboBoxAccessibleObject : ControlAccessibleObject
    {
        private NTComboBoxListAccessibleObject? _list;

        public ComboBoxAccessibleObject(ComboBox owner) : base(owner)
        {
        }

        private ComboBox? Combo => Owner as ComboBox;

        internal NTComboBoxEditAccessibleObject Edit => Combo!.ChildEditAccessibleObject;

        /// <summary>
        ///  The accessible objects of the items, by entry (upstream's collection: the objects of the removed items are
        ///  dropped with them, an item that is replaced keeps its object).
        /// </summary>
        internal ComboBoxItemAccessibleObjectCollection ItemAccessibleObjects => field ??= new ComboBoxItemAccessibleObjectCollection(Combo!);

        internal NTComboBoxListAccessibleObject List => _list ??= new NTComboBoxListAccessibleObject(Combo!);

        public override int GetChildCount() => Combo is { } combo ? (combo.NTHasEdit ? 2 : 1) : 0;

        public override AccessibleObject? GetChild(int index)
        {
            if (Combo is not { } combo)
            {
                return null;
            }

            if (combo.NTHasEdit)
            {
                return index switch
                {
                    0 => Edit,
                    1 => List,
                    _ => null,
                };
            }

            return index == 0 ? List : null;
        }

        public override AccessibleObject? GetFocused()
        {
            if (Combo is not { Focused: true } combo)
            {
                return base.GetFocused();
            }

            // The list is dropped down: the item under the keyboard; otherwise the edit field.
            if (combo.DroppedDown && combo._ntList is { CurrentSelection: >= 0 } list)
            {
                return List.GetChild(list.CurrentSelection);
            }

            return combo.NTHasEdit ? Edit : this;
        }

        public override AccessibleObject? GetSelected()
            => Combo is { SelectedIndex: >= 0 } combo ? List.GetChild(combo.SelectedIndex) : null;
    }

    /// <summary>
    ///  The edit field of a <see cref="ComboBox"/> (upstream's ComboBoxChildEditUiaProvider; WinForms-NT has no child
    ///  window: the handle is the combo box's).
    /// </summary>
    internal class ComboBoxChildEditUiaProvider : NTComboBoxEditAccessibleObject
    {
        public ComboBoxChildEditUiaProvider(ComboBox owner, HWND childEditControlhandle) : base(owner)
        {
            Handle = childEditControlhandle;
        }

        internal HWND Handle { get; }
    }

    /// <summary>The edit "window" of a combo box (upstream's child native window): its handle is the combo box's.</summary>
    internal sealed class NTChildEditWindow(ComboBox owner)
    {
        internal HWND HWND => owner.IsHandleCreated ? (HWND)owner.Handle : HWND.Null;
    }

    /// <summary>The accessible objects of the items of a combo box, by entry (upstream's ComboBoxItemAccessibleObjectCollection).</summary>
    internal sealed class ComboBoxItemAccessibleObjectCollection : Dictionary<ObjectCollection.Entry, ComboBoxItemAccessibleObject>
    {
        private readonly ComboBox _owner;

        public ComboBoxItemAccessibleObjectCollection(ComboBox owner) => _owner = owner;

        public ComboBoxItemAccessibleObject GetComboBoxItemAccessibleObject(ObjectCollection.Entry key)
        {
            if (!TryGetValue(key, out ComboBoxItemAccessibleObject? value))
            {
                value = new ComboBoxItemAccessibleObject(_owner, key);
                this[key] = value;
            }

            return value;
        }
    }

    /// <summary>The accessible object of an item of a combo box, by its entry (upstream's ComboBoxItemAccessibleObject).</summary>
    internal sealed class ComboBoxItemAccessibleObject : AccessibleObject
    {
        private readonly ComboBox _owner;
        private readonly ObjectCollection.Entry _entry;

        public ComboBoxItemAccessibleObject(ComboBox owningComboBox, ObjectCollection.Entry entry)
        {
            _owner = owningComboBox;
            _entry = entry;
        }

        public override AccessibleObject? Parent => _owner.AccessibilityObject;

        public override AccessibleRole Role => AccessibleRole.ListItem;

        public override string? Name
        {
            get => _owner.GetItemText(_entry.Item);
            set { }
        }
    }

    /// <summary>The edit field of a <see cref="ComboBox"/> (DropDown and Simple styles).</summary>
    internal class NTComboBoxEditAccessibleObject : AccessibleObject
    {
        private readonly ComboBox _owner;

        internal NTComboBoxEditAccessibleObject(ComboBox owner) => _owner = owner;

        public override AccessibleObject? Parent => _owner.AccessibilityObject;

        public override AccessibleRole Role => AccessibleRole.Text;

        public override string? Name
        {
            get => _owner.AccessibilityObject.Name;
            set { }
        }

        public override string? Value
        {
            get => _owner.Text;
            set => _owner.Text = value;
        }

        public override Rectangle Bounds
            => _owner.IsHandleCreated && _owner.Visible ? _owner.RectangleToScreen(_owner.NTEditRectangle) : Rectangle.Empty;

        public override AccessibleStates State
        {
            get
            {
                AccessibleStates states = AccessibleStates.Focusable;
                if (!_owner.Enabled)
                {
                    states |= AccessibleStates.Unavailable;
                }

                if (_owner.Focused)
                {
                    states |= AccessibleStates.Focused;
                }

                return states;
            }
        }

        public override void Select(AccessibleSelection flags)
        {
            if ((flags & AccessibleSelection.TakeFocus) != 0 && _owner.CanFocus)
            {
                _owner.Focus();
            }
        }

        internal override PlatformAccessibleActions NTGetActions(AccessibleRole role, AccessibleStates states, string? defaultAction)
        {
            PlatformAccessibleActions actions = base.NTGetActions(role, states, defaultAction);
            return (states & AccessibleStates.Unavailable) == 0 ? actions | PlatformAccessibleActions.SetValue : actions;
        }

        internal override bool NTPerform(PlatformAccessibleAction action, string? text, double value)
        {
            switch (action)
            {
                case PlatformAccessibleAction.Focus:
                case PlatformAccessibleAction.Select:
                    return _owner.CanFocus && _owner.Focus();
                case PlatformAccessibleAction.SetValue:
                    _owner.Text = text;
                    return true;
                default:
                    return base.NTPerform(action, text, value);
            }
        }

        internal override (int Start, int Length)? NTTextSelection
            => _owner.IsHandleCreated ? (_owner.SelectionStart, _owner.SelectionLength) : null;

        internal override NTAccessibleTextSource? NTTextSource
            => _owner.IsHandleCreated && _owner.NTHasEdit ? new NTAccessibleTextSource(_owner, _owner.NTEditor, isPassword: false, isReadOnly: false) : null;
    }

    /// <summary>The list of a <see cref="ComboBox"/>: its children are the items.</summary>
    internal sealed class NTComboBoxListAccessibleObject : AccessibleObject
    {
        private readonly ComboBox _owner;
        private readonly List<NTComboBoxItemAccessibleObject> _items = [];

        internal NTComboBoxListAccessibleObject(ComboBox owner) => _owner = owner;

        internal ComboBox Owner => _owner;

        public override AccessibleObject? Parent => _owner.AccessibilityObject;

        public override AccessibleRole Role => AccessibleRole.List;

        public override string? Name
        {
            get => _owner.AccessibilityObject.Name;
            set { }
        }

        /// <summary>Whether the list is shown: dropped down, or the list of a simple combo box.</summary>
        internal bool IsShown => _owner.IsHandleCreated && _owner.Visible && (_owner.DropDownStyle == ComboBoxStyle.Simple || _owner.DroppedDown);

        public override Rectangle Bounds
        {
            get
            {
                if (!IsShown)
                {
                    return Rectangle.Empty;
                }

                if (_owner.DropDownStyle == ComboBoxStyle.Simple)
                {
                    return _owner.RectangleToScreen(_owner.NTSimpleListClient);
                }

                return _owner._ntPopup is { IsHandleCreated: true } popup ? popup.RectangleToScreen(popup.ClientRectangle) : Rectangle.Empty;
            }
        }

        public override AccessibleStates State
        {
            get
            {
                AccessibleStates states = AccessibleStates.None;
                if (!_owner.Enabled)
                {
                    states |= AccessibleStates.Unavailable;
                }

                return states;
            }
        }

        public override int GetChildCount() => _owner.Items.Count;

        public override AccessibleObject? GetChild(int index)
        {
            int count = _owner.Items.Count;
            if (index < 0 || index >= count)
            {
                return null;
            }

            if (_items.Count > count)
            {
                _items.RemoveRange(count, _items.Count - count);
            }

            while (_items.Count <= index)
            {
                _items.Add(new NTComboBoxItemAccessibleObject(this, _items.Count));
            }

            return _items[index];
        }

        public override AccessibleObject? GetSelected() => _owner.SelectedIndex >= 0 ? GetChild(_owner.SelectedIndex) : null;

        /// <summary>The rectangle of an item in the client coordinates of the combo box, empty when the list is not shown.</summary>
        internal Rectangle ItemBounds(int index)
        {
            if (!IsShown || _owner._ntList is not { } list || index < 0 || index >= list.Count)
            {
                return Rectangle.Empty;
            }

            Rectangle item = list.GetItemRectangle(index);
            if (item.IsEmpty)
            {
                return Rectangle.Empty;
            }

            Rectangle clientArea = list.ClientRectangle;
            item = Rectangle.Intersect(item, clientArea);
            if (item.IsEmpty)
            {
                return Rectangle.Empty;
            }

            if (_owner.DropDownStyle == ComboBoxStyle.Simple)
            {
                Rectangle listClient = _owner.NTSimpleListClient;
                item.Offset(listClient.Location);
                return item;
            }

            return _owner._ntPopup is { IsHandleCreated: true } popup ? _owner.RectangleToClient(popup.RectangleToScreen(item)) : Rectangle.Empty;
        }

        internal void ScrollIntoView(int index)
        {
            if (IsShown && _owner._ntList is { } list && index >= 0 && index < list.Count)
            {
                list.EnsureVisible(index);
                _owner._ntPopup?.Invalidate();
                _owner.Invalidate();
            }
        }
    }

    /// <summary>An item of a <see cref="ComboBox"/>.</summary>
    internal sealed class NTComboBoxItemAccessibleObject : NTItemAccessibleObject
    {
        private readonly NTComboBoxListAccessibleObject _list;

        internal NTComboBoxItemAccessibleObject(NTComboBoxListAccessibleObject list, int index) : base(list.Owner)
        {
            _list = list;
            Index = index;
        }

        private ComboBox Combo => _list.Owner;

        internal int Index { get; }

        private bool Exists => Index < Combo.Items.Count;

        public override AccessibleObject? Parent => _list;

        public override string? Name
        {
            get => Exists ? Combo.GetItemText(Combo.Items[Index]) : null;
            set { }
        }

        public override AccessibleRole Role => AccessibleRole.ListItem;

        public override string DefaultAction => SR.AccessibleActionDoubleClick;

        protected override Rectangle ClientBounds => Exists ? _list.ItemBounds(Index) : Rectangle.Empty;

        public override AccessibleStates State
        {
            get
            {
                if (!Exists)
                {
                    return AccessibleStates.Unavailable;
                }

                bool focused = Combo.DroppedDown && Combo._ntList is { } list && list.CurrentSelection == Index;
                return BaseStates(Combo.SelectedIndex == Index, focused);
            }
        }

        public override void DoDefaultAction() => Select(AccessibleSelection.TakeSelection);

        public override void Select(AccessibleSelection flags)
        {
            if (!Exists)
            {
                return;
            }

            if ((flags & AccessibleSelection.TakeFocus) != 0 && Combo.CanFocus && !Combo.Focused)
            {
                Combo.Focus();
            }

            if ((flags & (AccessibleSelection.TakeSelection | AccessibleSelection.AddSelection)) != 0)
            {
                Combo.SelectedIndex = Index;
                if (Combo.DroppedDown)
                {
                    Combo._ntList?.SetCurrentSelection(Index);
                }
            }
        }

        internal override PlatformAccessibleActions NTGetActions(AccessibleRole role, AccessibleStates states, string? defaultAction)
            => (states & AccessibleStates.Unavailable) != 0
                ? PlatformAccessibleActions.None
                : PlatformAccessibleActions.Select | PlatformAccessibleActions.Invoke | PlatformAccessibleActions.ScrollIntoView;

        internal override bool NTScrollIntoView()
        {
            _list.ScrollIntoView(Index);
            return _list.IsShown;
        }

        internal override (int Index, int Count) NTItemPosition => (Index, Combo.Items.Count);

        public override string ToString() => $"ComboBoxItem {Index}: {Name}";
    }
}
