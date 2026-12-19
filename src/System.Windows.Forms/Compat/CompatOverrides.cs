// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;

// The overrides that the .NET 10 public API declares on these controls. In Windows Forms they handle window
// messages or native window styles; WinForms-NT has neither, so they only call the base implementation (the
// managed behavior lives elsewhere). Kept so that the public API (and code calling base.X) is the same.

namespace System.Windows.Forms
{
public partial class Button
{
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void WndProc(ref Message m) => base.WndProc(ref m);

}
}

namespace System.Windows.Forms
{
public partial class ButtonBase
{
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void WndProc(ref Message m) => base.WndProc(ref m);

}
}

namespace System.Windows.Forms
{
public partial class CheckBox
{
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected override void OnHandleCreated(EventArgs e) => base.OnHandleCreated(e);

}
}

namespace System.Windows.Forms
{
public partial class ContainerControl
{
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override CreateParams CreateParams => base.CreateParams;

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void WndProc(ref Message m) => base.WndProc(ref m);

}
}

namespace System.Windows.Forms
{
public partial class DataGridView
{
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void WndProc(ref Message m) => base.WndProc(ref m);

}
}

namespace System.Windows.Forms.Design
{
public partial class ComponentEditorPage
{
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override CreateParams CreateParams => base.CreateParams;

}
}

namespace System.Windows.Forms
{
public partial class Form
{
    protected override AccessibleObject CreateAccessibilityInstance() => base.CreateAccessibilityInstance();

    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override CreateParams CreateParams
    {
        get
        {
            // RightToLeftLayout: WS_EX_LAYOUTRTL (mirrored, see Control.IsMirrored).
            CreateParams cp = base.CreateParams;
            cp.ExStyle = NTApplyRightToLeftLayout(cp.ExStyle, RightToLeftLayout);
            return cp;
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void DefWndProc(ref Message m) => base.DefWndProc(ref m);

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void WndProc(ref Message m) => base.WndProc(ref m);

}
}

namespace System.Windows.Forms
{
public partial class GroupBox
{
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override CreateParams CreateParams => base.CreateParams;

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void WndProc(ref Message m) => base.WndProc(ref m);

}
}

namespace System.Windows.Forms
{
public partial class Label
{
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override CreateParams CreateParams => base.CreateParams;

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void WndProc(ref Message m) => base.WndProc(ref m);

}
}

namespace System.Windows.Forms
{
public partial class LinkLabel
{
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void WndProc(ref Message msg) => base.WndProc(ref msg);

}
}

namespace System.Windows.Forms
{
public partial class ListView
{
    protected override void OnBackgroundImageChanged(EventArgs e) => base.OnBackgroundImageChanged(e);

}
}

namespace System.Windows.Forms
{
public partial class MenuStrip
{
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void WndProc(ref Message m) => base.WndProc(ref m);

}
}

namespace System.Windows.Forms
{
public partial class Panel
{
    protected override AccessibleObject CreateAccessibilityInstance() => base.CreateAccessibilityInstance();

    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override CreateParams CreateParams => base.CreateParams;

}
}

namespace System.Windows.Forms
{
public partial class PictureBox
{
    protected override AccessibleObject CreateAccessibilityInstance() => base.CreateAccessibilityInstance();

}
}

namespace System.Windows.Forms
{
public partial class ProgressBar
{
    protected override void CreateHandle() => base.CreateHandle();

    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override CreateParams CreateParams
    {
        get
        {
            // RightToLeftLayout: WS_EX_LAYOUTRTL (mirrored, see Control.IsMirrored).
            CreateParams cp = base.CreateParams;
            cp.ExStyle = NTApplyRightToLeftLayout(cp.ExStyle, RightToLeftLayout);
            return cp;
        }
    }

}
}

namespace System.Windows.Forms
{
public partial class PropertyGrid
{
    protected override AccessibleObject CreateAccessibilityInstance() => base.CreateAccessibilityInstance();

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void WndProc(ref Message m) => base.WndProc(ref m);

}
}

namespace System.Windows.Forms
{
public partial class RadioButton
{
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected override void OnHandleCreated(EventArgs e) => base.OnHandleCreated(e);

}
}

namespace System.Windows.Forms
{
public partial class ScrollBar
{
    // The scroll bar and its parts: ScrollBar.NT.Accessibility.cs.
    protected override AccessibleObject CreateAccessibilityInstance() => new ScrollBarAccessibleObject(this);

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void WndProc(ref Message m) => base.WndProc(ref m);

}
}

namespace System.Windows.Forms
{
public partial class ScrollableControl
{
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override CreateParams CreateParams => base.CreateParams;

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void WndProc(ref Message m) => base.WndProc(ref m);

}
}

namespace System.Windows.Forms
{
public partial class SplitContainer
{
    protected override AccessibleObject CreateAccessibilityInstance() => base.CreateAccessibilityInstance();

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void WndProc(ref Message msg) => base.WndProc(ref msg);

}
}

namespace System.Windows.Forms
{
public partial class Splitter
{
    protected override AccessibleObject CreateAccessibilityInstance() => base.CreateAccessibilityInstance();

}
}

namespace System.Windows.Forms
{
public partial class StatusStrip
{
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void WndProc(ref Message m) => base.WndProc(ref m);

}
}

namespace System.Windows.Forms
{
public partial class ToolStrip
{
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void WndProc(ref Message m) => base.WndProc(ref m);

}
}

namespace System.Windows.Forms
{
public partial class ToolStripDropDown
{
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override CreateParams CreateParams => base.CreateParams;

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void WndProc(ref Message m) => base.WndProc(ref m);

}
}

namespace System.Windows.Forms
{
public partial class TrackBar
{
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override CreateParams CreateParams
    {
        get
        {
            // RightToLeftLayout: WS_EX_LAYOUTRTL (mirrored, see Control.IsMirrored).
            CreateParams cp = base.CreateParams;
            cp.ExStyle = NTApplyRightToLeftLayout(cp.ExStyle, RightToLeftLayout);
            return cp;
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void WndProc(ref Message m) => base.WndProc(ref m);

}
}

namespace System.Windows.Forms
{
public partial class UserControl
{
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override CreateParams CreateParams => base.CreateParams;

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void WndProc(ref Message m) => base.WndProc(ref m);

}
}

namespace System.Windows.Forms
{
public partial class ListView
{
    /// <summary>Applies the colors, image lists and styles to the list view: the managed list view reads them when it paints, so this repaints it.</summary>
    protected void RealizeProperties() => Invalidate();
}

public partial class ToolTip
{
    ~ToolTip()
    {
    }
}
}
