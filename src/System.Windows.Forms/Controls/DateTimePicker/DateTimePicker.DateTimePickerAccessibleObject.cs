// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms;

public partial class DateTimePicker
{
    // NT: the MSAA part of the upstream accessible object; the UI Automation patterns (toggle, expand/collapse,
    // value) are not available (no UIA provider).
    public class DateTimePickerAccessibleObject : ControlAccessibleObject
    {
        public DateTimePickerAccessibleObject(DateTimePicker owner) : base(owner)
        {
        }

        public override string? KeyboardShortcut
        {
            get
            {
                // The previous label's mnemonic (Win32 DTP does not interpret ampersands in its text).
                if (Owner?.ParentInternal is { } parent && parent.GetNextControl(Owner, forward: false) is Label label)
                {
                    char mnemonic = WindowsFormsUtils.GetMnemonic(label.Text, convertToUpperCase: false);
                    if (mnemonic != '\0')
                    {
                        return $"Alt+{mnemonic}";
                    }
                }

                return null;
            }
        }

        // Note: returns empty string instead of null, because the date value replaces null.
        public override string Name => Owner?.AccessibleName ?? string.Empty;

        public override string Value
        {
            get
            {
                string? baseValue = base.Value;
                return !string.IsNullOrEmpty(baseValue) ? baseValue : Owner?.Text ?? string.Empty;
            }
        }

        public override AccessibleStates State
        {
            get
            {
                AccessibleStates state = base.State;
                if (Owner is DateTimePicker { ShowCheckBox: true, Checked: true })
                {
                    state |= AccessibleStates.Checked;
                }

                return state;
            }
        }

        public override AccessibleRole Role
            => Owner is { AccessibleRole: not AccessibleRole.Default } owner ? owner.AccessibleRole : AccessibleRole.ComboBox;

        public override string DefaultAction
            => Owner is DateTimePicker owner && owner.NTDroppedDown ? SR.AccessibleActionCollapse : SR.AccessibleActionExpand;

        public override void DoDefaultAction()
        {
            if (Owner is DateTimePicker { IsHandleCreated: true } owner)
            {
                if (owner.NTDroppedDown)
                {
                    owner.NTCloseUp();
                }
                else
                {
                    owner.NTDropDown();
                }
            }
        }
    }
}
