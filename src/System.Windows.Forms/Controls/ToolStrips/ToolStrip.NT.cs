// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

// The native parts of ToolStrip (WndProc: WM_SETFOCUS/WM_KILLFOCUS, the OLE drop target registration).
public partial class ToolStrip
{
    private bool _ntInDropTargetManager;

    /// <summary>Set by the ToolStripDropTargetManager when it would have registered the OLE drop target.</summary>
    internal bool NTDropTargetRegistered { get; set; }

    internal override bool NTAcceptsDrop => AllowDrop || NTDropTargetRegistered;

    // WM_SETFOCUS
    internal override void NTOnSetFocus()
    {
        Control? previousControl = NTWindowManager.PreviousFocusedControl;
        SnapFocus(previousControl);

        if (IsDropDown)
        {
            // Designer SmartTag panels are hosted in ToolStripDropDown. Keep these
            // participating in modal menu tracking regardless of previous focus.
            ToolStripManager.ModalMenuFilter.SetActiveToolStrip(this);
        }

        // Only activate ModalMenuFilter when focus transfers between ToolStrips (to fix #12916).
        // Do NOT activate on generic Tab focus (#14489).
        else if (previousControl is ToolStrip || previousControl?.Parent is ToolStrip)
        {
            ToolStripManager.ModalMenuFilter.SetActiveToolStrip(this);
        }

        base.NTOnSetFocus();
    }

    // WM_KILLFOCUS
    internal override void NTOnKillFocus()
    {
        // Clear modal menu tracking when focus leaves ToolStrip context so
        // keyboard input is not incorrectly routed after tabbing away.
        if (!IsDropDown)
        {
            Control? nextControl = NTWindowManager.FocusedControl;
            if (ToolStripManager.ModalMenuFilter.GetActiveToolStrip() == this
                && nextControl is not ToolStrip
                && nextControl?.Parent is not ToolStrip)
            {
                ToolStripManager.ModalMenuFilter.RemoveActiveToolStrip(this);
                if (ToolStripManager.ModalMenuFilter.GetActiveToolStrip() is null)
                {
                    ToolStripManager.ModalMenuFilter.ExitMenuMode();
                }
            }
        }

        base.NTOnKillFocus();
    }

    // The in-process drag and drop delivers the events to the ToolStrip: route them through the drop target
    // manager (which forwards them to the items, the item reorder target or back to the ToolStrip).
    protected override void OnDragEnter(DragEventArgs drgevent)
    {
        if (RouteDrag())
        {
            try
            {
                DropTargetManager.OnDragEnter(drgevent);
            }
            finally
            {
                _ntInDropTargetManager = false;
            }
        }
        else
        {
            base.OnDragEnter(drgevent);
        }
    }

    protected override void OnDragOver(DragEventArgs drgevent)
    {
        if (RouteDrag())
        {
            try
            {
                DropTargetManager.OnDragOver(drgevent);
            }
            finally
            {
                _ntInDropTargetManager = false;
            }
        }
        else
        {
            base.OnDragOver(drgevent);
        }
    }

    protected override void OnDragLeave(EventArgs e)
    {
        if (RouteDrag())
        {
            try
            {
                DropTargetManager.OnDragLeave(e);
            }
            finally
            {
                _ntInDropTargetManager = false;
            }
        }
        else
        {
            base.OnDragLeave(e);
        }
    }

    protected override void OnDragDrop(DragEventArgs drgevent)
    {
        if (RouteDrag())
        {
            try
            {
                DropTargetManager.OnDragDrop(drgevent);
            }
            finally
            {
                _ntInDropTargetManager = false;
            }
        }
        else
        {
            base.OnDragDrop(drgevent);
        }
    }

    private bool RouteDrag()
    {
        if (_ntInDropTargetManager || !NTDropTargetRegistered)
        {
            return false;
        }

        _ntInDropTargetManager = true;
        return true;
    }
}
