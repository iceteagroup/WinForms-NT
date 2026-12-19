// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

// The members the platform accessibility bridge (PlatformAccessibilityTree) reads besides the MSAA-style public API:
// the actions an assistive technology can perform, numeric ranges, scrolling, text selection and item positions. The
// upstream UI Automation providers answer the same questions through UIA patterns (Invoke, Toggle, ExpandCollapse,
// Value, RangeValue, Scroll, SelectionItem, GridItem).
public partial class AccessibleObject
{
    /// <summary>The actions of the object, from its role, its states and its default action (overridden for items and controls).</summary>
    internal virtual PlatformAccessibleActions NTGetActions(AccessibleRole role, AccessibleStates states, string? defaultAction)
    {
        PlatformAccessibleActions actions = PlatformAccessibleActions.None;
        if ((states & AccessibleStates.Unavailable) != 0)
        {
            return actions;
        }

        if ((states & AccessibleStates.Focusable) != 0)
        {
            actions |= PlatformAccessibleActions.Focus;
        }

        if ((states & AccessibleStates.Selectable) != 0)
        {
            actions |= PlatformAccessibleActions.Select;
            if ((states & (AccessibleStates.MultiSelectable | AccessibleStates.ExtSelectable)) != 0)
            {
                actions |= PlatformAccessibleActions.AddToSelection | PlatformAccessibleActions.RemoveFromSelection;
            }
        }

        if (role is AccessibleRole.CheckButton)
        {
            actions |= PlatformAccessibleActions.Toggle;
        }
        else if (role is AccessibleRole.PushButton or AccessibleRole.ButtonDropDown or AccessibleRole.ButtonMenu
            or AccessibleRole.ButtonDropDownGrid or AccessibleRole.MenuItem or AccessibleRole.Link or AccessibleRole.SplitButton
            || (!string.IsNullOrEmpty(defaultAction) && role is not (AccessibleRole.Text or AccessibleRole.ComboBox)))
        {
            actions |= PlatformAccessibleActions.Invoke;
        }

        if ((states & (AccessibleStates.Expanded | AccessibleStates.Collapsed)) != 0)
        {
            actions |= PlatformAccessibleActions.Expand | PlatformAccessibleActions.Collapse;
        }

        if (NTRange is { } range && (states & AccessibleStates.ReadOnly) == 0 && range.Maximum > range.Minimum)
        {
            actions |= PlatformAccessibleActions.SetRangeValue;
        }

        if (NTScroll is { } scroll && (scroll.HorizontallyScrollable || scroll.VerticallyScrollable))
        {
            actions |= PlatformAccessibleActions.ScrollForward | PlatformAccessibleActions.ScrollBackward;
        }

        return actions;
    }

    /// <summary>
    ///  Performs a platform action (on the UI thread). The default implementation maps the actions to the MSAA members:
    ///  <see cref="DoDefaultAction"/>, <see cref="Select"/> and the <see cref="Value"/> setter.
    /// </summary>
    internal virtual bool NTPerform(PlatformAccessibleAction action, string? text, double value)
    {
        switch (action)
        {
            case PlatformAccessibleAction.Invoke:
            case PlatformAccessibleAction.Toggle:
                DoDefaultAction();
                return true;
            case PlatformAccessibleAction.Focus:
                Select(AccessibleSelection.TakeFocus);
                return true;
            case PlatformAccessibleAction.Select:
                Select(AccessibleSelection.TakeFocus | AccessibleSelection.TakeSelection);
                return true;
            case PlatformAccessibleAction.AddToSelection:
                Select(AccessibleSelection.AddSelection);
                return true;
            case PlatformAccessibleAction.RemoveFromSelection:
                Select(AccessibleSelection.RemoveSelection);
                return true;
            case PlatformAccessibleAction.SetValue:
                Value = text;
                return true;
            case PlatformAccessibleAction.Expand:
            case PlatformAccessibleAction.Collapse:
                // An item that expands with its default action (a tree node, a drop-down menu item).
                if ((State & AccessibleStates.Collapsed) != 0 == (action == PlatformAccessibleAction.Expand))
                {
                    DoDefaultAction();
                }

                return true;
            case PlatformAccessibleAction.ScrollIntoView:
                return NTScrollIntoView();
            default:
                return false;
        }
    }

    /// <summary>Scrolls the containers so that the object is visible. Items override it.</summary>
    internal virtual bool NTScrollIntoView() => false;

    /// <summary>The numeric range of the object (a slider, a progress bar, a spin box, a scroll bar).</summary>
    internal virtual PlatformAccessibleRange? NTRange => null;

    /// <summary>The scroll state of a scrollable object.</summary>
    internal virtual PlatformAccessibleScroll? NTScroll => null;

    /// <summary>The text selection of an editable text.</summary>
    internal virtual (int Start, int Length)? NTTextSelection => null;

    /// <summary>The position of an item in its container and the number of items.</summary>
    internal virtual (int Index, int Count) NTItemPosition => (-1, -1);

    /// <summary>The row and column of a grid cell.</summary>
    internal virtual (int Row, int Column) NTCellPosition => (-1, -1);
}
