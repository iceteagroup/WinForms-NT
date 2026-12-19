// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// The public accessible objects of the ToolStrip family, on the WinForms-NT accessibility model (MSAA-like
// properties only, no UI Automation providers). The internal per-item accessible objects of Windows Forms
// (MenuStripAccessibleObject, ToolStripButtonAccessibleObject...) are folded into these.

public partial class ToolStrip
{
    protected override AccessibleObject CreateAccessibilityInstance() => new ToolStripAccessibleObject(this);

    /// <summary>Releases the accessible objects of the items (and of their drop-down items) with the tool strip's (upstream).</summary>
    internal override void ReleaseUiaProvider(global::Windows.Win32.Foundation.HWND handle)
    {
        foreach (ToolStripItem item in Items)
        {
            item.NTReleaseAccessibilityObject();
        }

        base.ReleaseUiaProvider(handle);
    }

    public class ToolStripAccessibleObject : ControlAccessibleObject
    {
        private readonly ToolStrip _owningToolStrip;

        public ToolStripAccessibleObject(ToolStrip owner)
            : base(owner)
        {
            _owningToolStrip = owner;
        }

        public override AccessibleObject? HitTest(int x, int y)
        {
            Point clientHit = _owningToolStrip.PointToClient(new Point(x, y));
            ToolStripItem? item = _owningToolStrip.GetItemAt(clientHit);
            return item is not null && item.AccessibilityObject is not null ? item.AccessibilityObject : base.HitTest(x, y);
        }

        public override AccessibleObject? GetChild(int index)
        {
            if (index < 0)
            {
                return null;
            }

            ToolStripItemCollection items = _owningToolStrip.DisplayedItems;
            if (index < items.Count)
            {
                return items[index].AccessibilityObject;
            }

            index -= items.Count;
            if (_owningToolStrip.CanOverflow && _owningToolStrip.OverflowButton.Visible && index == 0)
            {
                return _owningToolStrip.OverflowButton.AccessibilityObject;
            }

            return null;
        }

        public override int GetChildCount()
        {
            int count = _owningToolStrip.DisplayedItems.Count;
            if (_owningToolStrip.CanOverflow && _owningToolStrip.OverflowButton.Visible)
            {
                count++;
            }

            return count;
        }

        public override AccessibleRole Role
        {
            get
            {
                AccessibleRole role = Owner?.AccessibleRole ?? AccessibleRole.Default;
                if (role != AccessibleRole.Default)
                {
                    return role;
                }

                return _owningToolStrip switch
                {
                    MenuStrip => AccessibleRole.MenuBar,
                    StatusStrip => AccessibleRole.StatusBar,
                    _ => AccessibleRole.ToolBar,
                };
            }
        }
    }
}

public partial class ToolStripDropDown
{
    protected override AccessibleObject CreateAccessibilityInstance() => new ToolStripDropDownAccessibleObject(this);

    public class ToolStripDropDownAccessibleObject : ToolStripAccessibleObject
    {
        private readonly ToolStripDropDown _owner;

        public ToolStripDropDownAccessibleObject(ToolStripDropDown owner)
            : base(owner)
        {
            _owner = owner;
        }

        public override string? Name
        {
            get
            {
                string? name = Owner?.AccessibleName;
                if (name is not null)
                {
                    return name;
                }

                return _owner.OwnerItem?.AccessibilityObject.Name ?? base.Name;
            }
            set => base.Name = value;
        }

        public override AccessibleRole Role
        {
            get
            {
                AccessibleRole role = Owner?.AccessibleRole ?? AccessibleRole.Default;
                return role != AccessibleRole.Default ? role : AccessibleRole.MenuPopup;
            }
        }
    }
}

public abstract partial class ToolStripItem
{
    public class ToolStripItemAccessibleObject : AccessibleObject
    {
        private readonly ToolStripItem _ownerItem;
        private AccessibleStates _additionalState;

        public ToolStripItemAccessibleObject(ToolStripItem ownerItem)
        {
            _ownerItem = ownerItem.OrThrowIfNull();
        }

        internal ToolStripItem Owner => _ownerItem;

        public override string DefaultAction
            => _ownerItem.AccessibleDefaultActionDescription ?? SR.AccessibleActionPress;

        public override string? Description => _ownerItem.AccessibleDescription ?? base.Description;

        public override string? Help => base.Help;

        public override string KeyboardShortcut
        {
            get
            {
                // This really is the Mnemonic - NOT the shortcut. E.g. in notepad Edit->Replace is Control+H
                // but the KeyboardShortcut comes up as the mnemonic 'r'.
                char mnemonic = WindowsFormsUtils.GetMnemonic(_ownerItem.Text, false);
                if (_ownerItem.IsOnDropDown)
                {
                    // no ALT on dropdown
                    return mnemonic == '\0' ? string.Empty : mnemonic.ToString();
                }

                return mnemonic == '\0' ? string.Empty : $"Alt+{mnemonic}";
            }
        }

        public override string? Name
        {
            get
            {
                string? name = _ownerItem.AccessibleName;
                if (name is not null)
                {
                    return name;
                }

                string? baseName = base.Name;
                if (baseName is null || baseName.Length == 0)
                {
                    return WindowsFormsUtils.TextWithoutMnemonics(_ownerItem.Text);
                }

                return baseName;
            }
            set => _ownerItem.AccessibleName = value;
        }

        public override AccessibleRole Role
        {
            get
            {
                AccessibleRole role = _ownerItem.AccessibleRole;
                if (role != AccessibleRole.Default)
                {
                    return role;
                }

                return _ownerItem switch
                {
                    ToolStripMenuItem => AccessibleRole.MenuItem,
                    ToolStripSplitButton or ToolStripDropDownButton or ToolStripOverflowButton => AccessibleRole.ButtonDropDown,
                    ToolStripSeparator => AccessibleRole.Separator,
                    ToolStripStatusLabel or ToolStripLabel { IsLink: false } => AccessibleRole.StaticText,
                    ToolStripLabel => AccessibleRole.Link,
                    ToolStripGrip => AccessibleRole.Grip,
                    ToolStripButton { CheckOnClick: true } or ToolStripButton { Checked: true } => AccessibleRole.CheckButton,
                    _ => AccessibleRole.PushButton,
                };
            }
        }

        public override AccessibleStates State
        {
            get
            {
                if (!_ownerItem.CanSelect)
                {
                    return base.State | _additionalState;
                }

                if (!_ownerItem.Enabled)
                {
                    if (_ownerItem.Selected && _ownerItem is ToolStripMenuItem)
                    {
                        return AccessibleStates.Unavailable | _additionalState | AccessibleStates.Focused;
                    }

                    // Disabled menu items that are selected must have focus state so that Narrator can announce them.
                    return AccessibleStates.Unavailable | _additionalState;
                }

                AccessibleStates state = AccessibleStates.Focusable | _additionalState;
                if (_ownerItem.Selected || _ownerItem.Pressed)
                {
                    state |= AccessibleStates.Focused | AccessibleStates.HotTracked;
                }

                if (_ownerItem.Pressed)
                {
                    state |= AccessibleStates.Pressed;
                }

                if (_ownerItem is ToolStripButton { Checked: true } or ToolStripMenuItem { Checked: true })
                {
                    state |= AccessibleStates.Checked;
                }

                if (_ownerItem is ToolStripDropDownItem { HasDropDownItems: true } dropDownItem)
                {
                    state |= dropDownItem.DropDown.Visible ? AccessibleStates.Expanded : AccessibleStates.Collapsed;
                }

                return state;
            }
        }

        public override Rectangle Bounds
        {
            get
            {
                Rectangle bounds = _ownerItem.Bounds;
                if (_ownerItem.ParentInternal is { IsHandleCreated: true } parent)
                {
                    return new Rectangle(parent.PointToScreen(bounds.Location), bounds.Size);
                }

                return Rectangle.Empty;
            }
        }

        public override AccessibleObject? Parent
            => _ownerItem.Parent?.AccessibilityObject ?? base.Parent;

        public void AddState(AccessibleStates state)
        {
            if (state == AccessibleStates.None)
            {
                _additionalState = state;
            }
            else
            {
                _additionalState |= state;
            }
        }

        public override void DoDefaultAction()
        {
            // Make sure the item is still there.
            _ownerItem?.PerformClick();
        }

        public override int GetHelpTopic(out string? fileName) => base.GetHelpTopic(out fileName);

        public override AccessibleObject? Navigate(AccessibleNavigation navigationDirection)
        {
            ToolStripItem? target = null;
            ToolStrip? parent = _ownerItem.ParentInternal;
            if (parent is null)
            {
                return null;
            }

            int index = parent.DisplayedItems.IndexOf(_ownerItem);
            bool forward = navigationDirection is AccessibleNavigation.Next or AccessibleNavigation.Down or AccessibleNavigation.Right;
            bool backward = navigationDirection is AccessibleNavigation.Previous or AccessibleNavigation.Up or AccessibleNavigation.Left;
            if (navigationDirection == AccessibleNavigation.FirstChild || navigationDirection == AccessibleNavigation.LastChild)
            {
                if (_ownerItem is ToolStripDropDownItem { HasDropDownItems: true } dropDownItem)
                {
                    ToolStripItemCollection items = dropDownItem.DropDown.DisplayedItems;
                    if (items.Count > 0)
                    {
                        target = navigationDirection == AccessibleNavigation.FirstChild ? items[0] : items[^1];
                    }
                }
            }
            else if (forward && index >= 0 && index + 1 < parent.DisplayedItems.Count)
            {
                target = parent.DisplayedItems[index + 1];
            }
            else if (backward && index > 0)
            {
                target = parent.DisplayedItems[index - 1];
            }

            return target?.AccessibilityObject;
        }

        public override string ToString()
            => $"ToolStripItemAccessibleObject: Owner = {_ownerItem}";
    }
}

public class ToolStripDropDownItemAccessibleObject : ToolStripItem.ToolStripItemAccessibleObject
{
    private readonly ToolStripDropDownItem _owner;

    public ToolStripDropDownItemAccessibleObject(ToolStripDropDownItem item)
        : base(item)
    {
        _owner = item;
    }

    public override AccessibleRole Role
    {
        get
        {
            AccessibleRole role = Owner.AccessibleRole;
            if (role != AccessibleRole.Default)
            {
                return role;
            }

            return Owner is ToolStripMenuItem ? AccessibleRole.MenuItem : AccessibleRole.ButtonDropDown;
        }
    }

    public override void DoDefaultAction()
    {
        if (_owner is not null && _owner.HasDropDownItems)
        {
            _owner.ShowDropDown();
        }
        else
        {
            base.DoDefaultAction();
        }
    }

    public override AccessibleObject? GetChild(int index)
    {
        if (_owner is null || !_owner.HasDropDownItems)
        {
            return null;
        }

        return _owner.DropDown.AccessibilityObject.GetChild(index);
    }

    public override int GetChildCount()
    {
        if (_owner is null || !_owner.HasDropDownItems)
        {
            return -1;
        }

        // Do not expose child items when the submenu is collapsed to prevent Narrator from announcing
        // invisible menu items.
        if (_owner.DropDown.LayoutRequired)
        {
            Layout.LayoutTransaction.DoLayout(_owner.DropDown, _owner.DropDown, Layout.PropertyNames.Items);
        }

        return _owner.DropDown.AccessibilityObject.GetChildCount();
    }
}

public partial class ToolStripSplitButton
{
    public class ToolStripSplitButtonAccessibleObject : ToolStripDropDownItemAccessibleObject
    {
        private readonly ToolStripSplitButton _owner;

        public ToolStripSplitButtonAccessibleObject(ToolStripSplitButton item)
            : base(item)
        {
            _owner = item;
        }

        public override void DoDefaultAction() => _owner.PerformButtonClick();
    }
}

public partial class ToolStripControlHost
{
    public class ToolStripHostedControlAccessibleObject : Control.ControlAccessibleObject
    {
        private readonly Control _toolStripHostedControl;
        private readonly ToolStripControlHost? _toolStripControlHost;

        public ToolStripHostedControlAccessibleObject(Control toolStripHostedControl, ToolStripControlHost? toolStripControlHost)
            : base(toolStripHostedControl)
        {
            _toolStripHostedControl = toolStripHostedControl;
            _toolStripControlHost = toolStripControlHost;
        }

        public override AccessibleObject? Parent
            => _toolStripControlHost?.Owner?.AccessibilityObject ?? base.Parent;

        public override string? Name => _toolStripHostedControl.AccessibleName ?? base.Name;
    }
}
