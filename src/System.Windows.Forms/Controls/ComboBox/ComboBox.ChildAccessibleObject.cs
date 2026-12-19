// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms;

public partial class ComboBox
{
    /// <summary>
    ///  The accessible object of a child window of the combo box (the edit field or the list). WinForms-NT has no
    ///  child windows: the handle is ignored and the name is the name of the combo box.
    /// </summary>
    public class ChildAccessibleObject : AccessibleObject
    {
        private readonly ComboBox _owner;

        public ChildAccessibleObject(ComboBox owner, IntPtr handle)
        {
            ArgumentNullException.ThrowIfNull(owner);
            _owner = owner;
        }

        public override string? Name => _owner.AccessibilityObject.Name;
    }
}
