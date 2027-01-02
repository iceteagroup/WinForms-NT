// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// WinForms-NT: what the native BUTTON window procedure did for ButtonBase (WM_CAPTURECHANGED, WM_xBUTTONUP...).
public abstract partial class ButtonBase
{
    /// <summary>The identifier passed to the visual style renderers (the HWND of upstream).</summary>
    internal nint HWNDInternal => IsHandleCreated ? HandleInternal : 0;

    /// <summary>The style the button is drawn in: glass (<see cref="Glass"/>) has no flat and popup look.</summary>
    private FlatStyle NTAdapterStyle => NTPane is null ? FlatStyle : FlatStyle.Standard;

    internal override void NTOnMouseUp(Point location, MouseButtons button)
    {
        // WM_LBUTTONUP/WM_MBUTTONUP/WM_RBUTTONUP: the capture is released while the button handles the up.
        try
        {
            SetFlag(FlagInButtonUp, true);
            base.NTOnMouseUp(location, button);
        }
        finally
        {
            SetFlag(FlagInButtonUp, false);
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        // WM_CAPTURECHANGED/WM_CANCELMODE: the button pops up when it loses the capture outside of a button up.
        if (!GetFlag(FlagInButtonUp) && GetFlag(FlagMousePressed))
        {
            SetFlag(FlagMousePressed, false);

            if (GetFlag(FlagMouseDown))
            {
                SetFlag(FlagMouseDown, false);
                Invalidate(DownChangeRectangle);
            }
        }

        base.OnMouseCaptureChanged(e);
    }
}
