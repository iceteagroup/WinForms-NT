// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms;

public partial class CheckBox
{
    // WinForms-NT: the UI Automation members of upstream (toggle pattern, UIA properties) are not ported.
    public class CheckBoxAccessibleObject(Control owner) : ButtonBaseAccessibleObject((owner is CheckBox)
        ? owner
        : throw new ArgumentException(string.Format(SR.ConstructorArgumentInvalidValueType, nameof(owner), typeof(CheckBox))))
    {
        public override string DefaultAction => Owner is CheckBox owner
            ? owner.AccessibleDefaultActionDescription ?? (owner.Checked ? SR.AccessibleActionUncheck : SR.AccessibleActionCheck)
            : string.Empty;

        public override AccessibleRole Role
            => Owner is { AccessibleRole: not AccessibleRole.Default } owner ? owner.AccessibleRole : AccessibleRole.CheckButton;

        public override AccessibleStates State => Owner is not CheckBox owner
            ? base.State
            : owner.CheckState switch
            {
                CheckState.Checked => AccessibleStates.Checked | base.State,
                CheckState.Indeterminate => AccessibleStates.Indeterminate | base.State,
                _ => base.State
            };

        public override void DoDefaultAction()
        {
            if (Owner is not CheckBox { IsHandleCreated: true } owner)
            {
                return;
            }

            try
            {
                owner.AccObjDoDefaultAction = true;
                base.DoDefaultAction();
            }
            finally
            {
                owner.AccObjDoDefaultAction = false;
            }
        }
    }
}
