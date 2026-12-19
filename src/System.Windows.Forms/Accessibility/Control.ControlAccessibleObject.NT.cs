// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

public partial class Control
{
    // The answers the native window of the control gave in Windows Forms (OLEACC: the value of an edit, a combo box or
    // a trackbar, the focus on Select(TakeFocus)), and the platform actions (see AccessibleObject.NT.cs).
    public partial class ControlAccessibleObject
    {
        public override string? Value
        {
            get => Owner is { } owner && NTAccessibility.DefaultValue(owner) is { } value ? value : base.Value;
            set
            {
                if (Owner is not { } owner || !NTAccessibility.TrySetValue(owner, value))
                {
                    base.Value = value;
                }
            }
        }

        public override void Select(AccessibleSelection flags)
        {
            if (Owner is { } owner && (flags & AccessibleSelection.TakeFocus) != 0 && owner.CanFocus)
            {
                owner.Focus();
            }
        }

        internal override PlatformAccessibleActions NTGetActions(AccessibleRole role, AccessibleStates states, string? defaultAction)
        {
            PlatformAccessibleActions actions = base.NTGetActions(role, states, defaultAction);
            if (Owner is not { } owner || (states & AccessibleStates.Unavailable) != 0)
            {
                return actions;
            }

            if (NTAccessibility.CanSetValue(owner) && owner is not (TrackBar or ScrollBar))
            {
                actions |= PlatformAccessibleActions.SetValue;
            }

            if (owner is RadioButton)
            {
                actions |= PlatformAccessibleActions.Select;
            }

            if (NTAccessibility.HasScrollingContainer(owner))
            {
                actions |= PlatformAccessibleActions.ScrollIntoView;
            }

            return actions;
        }

        internal override bool NTPerform(PlatformAccessibleAction action, string? text, double value)
        {
            if (Owner is not { } owner)
            {
                return false;
            }

            switch (action)
            {
                case PlatformAccessibleAction.Focus:
                    return owner.CanFocus && owner.Focus();
                case PlatformAccessibleAction.Select when owner is RadioButton:
                    DoDefaultAction();
                    return true;
                case PlatformAccessibleAction.Select:
                    return owner.CanFocus && owner.Focus();
                case PlatformAccessibleAction.SetValue:
                    return NTAccessibility.TrySetValue(owner, text);
                case PlatformAccessibleAction.Expand when owner is ComboBox comboBox:
                    comboBox.DroppedDown = true;
                    return true;
                case PlatformAccessibleAction.Collapse when owner is ComboBox comboBox:
                    comboBox.DroppedDown = false;
                    return true;
                case PlatformAccessibleAction.SetRangeValue:
                    return NTAccessibility.TrySetRangeValue(owner, value);
                case PlatformAccessibleAction.ScrollForward:
                case PlatformAccessibleAction.ScrollBackward:
                case PlatformAccessibleAction.ScrollLineForward:
                case PlatformAccessibleAction.ScrollLineBackward:
                case PlatformAccessibleAction.ScrollLeft:
                case PlatformAccessibleAction.ScrollRight:
                    return NTAccessibility.TryScroll(owner, action);
                case PlatformAccessibleAction.ScrollIntoView:
                    return NTAccessibility.ScrollIntoView(owner);
                default:
                    return base.NTPerform(action, text, value);
            }
        }

        internal override PlatformAccessibleRange? NTRange => Owner is { } owner ? NTAccessibility.Range(owner) : null;

        internal override PlatformAccessibleScroll? NTScroll => Owner is { } owner ? NTAccessibility.Scroll(owner) : null;

        internal override (int Start, int Length)? NTTextSelection
            => Owner is TextBoxBase { NTPasswordProtect: false } textBox ? (textBox.SelectionStart, textBox.SelectionLength) : null;

        internal override NTAccessibleTextSource? NTTextSource
            => Owner is TextBoxBase { IsHandleCreated: true } textBox
                ? new NTAccessibleTextSource(textBox, textBox.NTEngine, textBox.NTPasswordProtect, textBox.ReadOnly)
                : null;
    }
}
