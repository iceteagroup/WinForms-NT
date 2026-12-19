// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// Windows Forms controls can be hosted as ActiveX controls; WinForms-NT does not support ActiveX (COM is
// Windows-only). These members keep the shared Control code unchanged: a control is never an ActiveX control.
public partial class Control
{
    internal bool IsActiveX => false;

    private static Color ActiveXAmbientBackColor => Color.Empty;

    private static Color ActiveXAmbientForeColor => Color.Empty;

    private static Font? ActiveXAmbientFont => null;

    private static bool ActiveXEventsFrozen => false;

    private static Region ActiveXMergeRegion(Region region) => region;

    private static void ActiveXOnFocus(bool focus)
    {
    }

    private static void ActiveXViewChanged()
    {
    }

    private static void OnTopMostActiveXParentChanged(EventArgs e)
    {
    }
}
