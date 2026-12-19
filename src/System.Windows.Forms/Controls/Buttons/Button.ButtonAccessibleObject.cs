// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms;

public partial class Button
{
    // WinForms-NT: the UI Automation properties of upstream are not ported (no UIA provider).
    internal class ButtonAccessibleObject(Button owner) : ButtonBaseAccessibleObject(owner)
    {
        public override AccessibleRole Role
            => Owner is { AccessibleRole: not AccessibleRole.Default } owner ? owner.AccessibleRole : AccessibleRole.PushButton;
    }
}
