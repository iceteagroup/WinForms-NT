// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms;

public abstract partial class UpDownBase
{
    internal sealed class UpDownBaseAccessibleObject : ControlAccessibleObject
    {
        public UpDownBaseAccessibleObject(UpDownBase owner) : base(owner)
        { }

        public override AccessibleObject? GetChild(int index)
        {
            if (Owner is not UpDownBase owner)
            {
                return null;
            }

            return index switch
            {
                // TextBox child
                // WinForms-NT: the objects themselves (upstream returns the native window objects, the parents of the
                // client objects; here the parent of a control's object is the object of its parent control).
                0 => owner.TextBox.AccessibilityObject,
                // Up/down buttons
                1 => owner.UpDownButtonsInternal.AccessibilityObject,
                _ => null,
            };
        }


        public override int GetChildCount() => 2;

        public override AccessibleRole Role => Owner is { AccessibleRole: not AccessibleRole.Default } owner ? owner.AccessibleRole : AccessibleRole.SpinButton;
    }
}
