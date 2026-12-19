// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

// The relations of the accessible objects for the platform accessibility bridge (PlatformAccessibleNode.Relations):
// labelled by (the label before a control in the tab order, as upstream's UI Automation LabeledBy), member of (the
// radio buttons of a container), controller for (a combo box and its list, a tab and its page).
public partial class AccessibleObject
{
    /// <summary>The relations of the object to other objects (on the UI thread); <see langword="null"/> for none.</summary>
    internal virtual IEnumerable<(PlatformAccessibleRelationType Type, AccessibleObject Target)>? NTRelations => null;
}

internal static partial class NTAccessibilityRelations
{
    /// <summary>The relations of a control's accessible object.</summary>
    internal static List<(PlatformAccessibleRelationType Type, AccessibleObject Target)>? Of(Control owner, AccessibleObject self, bool usesOwnText)
    {
        List<(PlatformAccessibleRelationType, AccessibleObject)>? relations = null;

        // Labelled by the label before the control in the tab order (the label that gives a text box its name).
        if (!usesOwnText && LabelOf(owner) is { } label)
        {
            (relations ??= []).Add((PlatformAccessibleRelationType.LabelledBy, label.AccessibilityObject));
        }

        // The radio buttons of a container are a group.
        if (owner is RadioButton && owner.ParentInternal is { } parent)
        {
            foreach (Control sibling in parent.Controls)
            {
                if (sibling is RadioButton && sibling.Visible)
                {
                    (relations ??= []).Add((PlatformAccessibleRelationType.MemberOf, sibling.AccessibilityObject));
                }
            }
        }

        // A combo box controls its list (the items a screen reader selects without opening it).
        if (owner is ComboBox)
        {
            int count = self.GetChildCount();
            for (int i = 0; i < count; i++)
            {
                if (self.GetChild(i) is { Role: AccessibleRole.List } list)
                {
                    (relations ??= []).Add((PlatformAccessibleRelationType.ControllerFor, list));
                }
            }
        }

        return relations;
    }

    /// <summary>
    ///  The label of a control: the previous control in the tab order when it is a visible label and the control does
    ///  not take its name from its own text (the caller checks that; upstream's PreviousLabel, used for the name and UI Automation's LabeledBy).
    /// </summary>
    internal static Label? LabelOf(Control owner)
    {
        if (owner is Label || owner.ParentInternal is not { } parent)
        {
            return null;
        }

        return parent.GetNextControl(owner, forward: false) is Label { Visible: true } label && label.AccessibilityObject.Role == AccessibleRole.StaticText
            ? label
            : null;
    }
}
