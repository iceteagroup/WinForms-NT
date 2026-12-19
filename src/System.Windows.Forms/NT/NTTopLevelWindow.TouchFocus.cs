// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

// Touch platforms: a tap outside the text editor being edited ends the editing, as in native mobile applications.
internal sealed partial class NTTopLevelWindow
{
    /// <summary>
    ///  On a touch platform (no mouse: Android, iOS), a tap on something that does not take the focus itself (the empty
    ///  area of a form or a container, a label, a picture...) moves the focus away from the text editor that has it, so
    ///  that the on-screen keyboard closes (the editor's Leave, Validating and Validated events run as usual). A tap on
    ///  the editor itself, on one of its parts, or on a control that takes the focus (a button, another editor) is left
    ///  to the normal focus handling.
    /// </summary>
    private void EndTextEditingOnTap(Control target, MouseButtons button)
    {
        if (button != MouseButtons.Left
            || SystemInformation.MousePresent
            || NTWindowManager.FocusedControl is not { } focused
            || focused.NTTopLevel != this
            || !focused.NTAcceptsTextEditing
            || TakesFocusOnTap(target, focused))
        {
            return;
        }

        UnfocusEditor(focused);
    }

    /// <summary>Whether a tap on <paramref name="target"/> keeps or moves the focus by itself.</summary>
    private static bool TakesFocusOnTap(Control target, Control focused)
    {
        // The editor itself, or a part of the composite control it belongs to (the edit field and the buttons of a
        // ComboBox or an UpDown).
        if (target == focused || focused.Contains(target))
        {
            return true;
        }

        for (Control? c = focused.ParentInternal; c is not null; c = c.ParentInternal)
        {
            if (c is ComboBox or UpDownBase && (c == target || c.Contains(target)))
            {
                return true;
            }
        }

        // A control that takes the focus when clicked (the normal handling moves the focus to it).
        for (Control? c = target; c is not null; c = c.ParentInternal)
        {
            if (c.CanSelect && c is not ContainerControl && c is not Panel && c is not GroupBox && c is not TabPage)
            {
                return true;
            }

            if (c is ContainerControl or Panel or GroupBox or TabPage)
            {
                // Containers do not take the focus on a click: the tap is on their empty area.
                return false;
            }
        }

        return false;
    }

    /// <summary>Moves the focus from the editor to its container, which removes the editing state.</summary>
    private static void UnfocusEditor(Control editor)
    {
        ContainerControl? container = editor.GetContainerControl() as ContainerControl;
        if (container is not null && container.ActiveControl is not null)
        {
            container.ActiveControl = null;
        }

        if (editor.ContainsFocus && editor.FindForm() is { } form)
        {
            form.Focus();
        }
    }
}
