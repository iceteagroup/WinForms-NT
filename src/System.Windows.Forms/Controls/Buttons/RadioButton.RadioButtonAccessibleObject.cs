// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms;

public partial class RadioButton
{
    // WinForms-NT: the UI Automation members of upstream (selection item pattern, UIA properties) are not ported.
    public class RadioButtonAccessibleObject(RadioButton owner) : ControlAccessibleObject(owner)
    {
        public override string DefaultAction =>
            Owner is RadioButton { AccessibleDefaultActionDescription: { } description }
                ? description
                : SR.AccessibleActionCheck;

        public override AccessibleRole Role
            => Owner is { AccessibleRole: not AccessibleRole.Default } owner ? owner.AccessibleRole : AccessibleRole.RadioButton;

        public override AccessibleStates State =>
            Owner is RadioButton { Checked: true }
                ? AccessibleStates.Checked | base.State
                : base.State;

        public override void DoDefaultAction()
        {
            if (Owner is RadioButton { IsHandleCreated: true } owner)
            {
                owner.PerformClick();
            }
        }

        public override string? KeyboardShortcut => Owner is RadioButton owner
            ? ButtonBase.ButtonBaseAccessibleObject.GetKeyboardShortcut(
                owner,
                owner.UseMnemonic,
                owner.UseMnemonic && WindowsFormsUtils.ContainsMnemonic(owner.Text) ? null : base.KeyboardShortcut)
            : null;

        public override string? Name
        {
            get
            {
                if (Owner is not RadioButton owner)
                {
                    return null;
                }

                if (owner.AccessibleName is { } name)
                {
                    return name;
                }

                return owner.UseMnemonic ? WindowsFormsUtils.TextWithoutMnemonics(owner.Text) : owner.Text;
            }
            set => base.Name = value;
        }
    }
}
