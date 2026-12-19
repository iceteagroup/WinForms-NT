// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

// The main form as the surface the platform gives the application (IPlatform.MainFormIsSurface: the page of the
// browser backend, docs/WASM.md). The form keeps the properties the application set (FormBorderStyle, ControlBox,
// Size, MinimumSize...), but it has no non-client area, its bounds are the surface's, and the user cannot close it.
public partial class Form
{
    private bool _ntFittingSurface;
    private Rectangle _ntSurfaceRestoreBounds;
    private bool _ntSurfaceHideRequested;

    /// <summary>
    ///  Whether this form is the surface of the application: the main form of the running message loop where the
    ///  platform says so (<see cref="Application.NTSurfaceForm"/>). It then has no caption, borders, caption buttons,
    ///  resize edges or system menu, <see cref="WindowChrome"/> is ignored (as on Android and iOS), its bounds are
    ///  those of the surface (<see cref="Control.Bounds"/> set by code are remembered, not applied; MinimumSize and
    ///  MaximumSize do not apply), <see cref="WindowState"/> reports <see cref="FormWindowState.Maximized"/> and
    ///  ignores assignments (it is not minimized), <see cref="Control.Hide"/> and <c>Visible = false</c> are ignored
    ///  (<see cref="Control.Visible"/> stays <see langword="true"/>; a hide asked for meanwhile applies when the form
    ///  stops being the main form), and only code closes it (<see cref="Close()"/>, <see cref="Application.Exit()"/>).
    /// </summary>
    internal bool NTIsSurface => ReferenceEquals(Application.NTSurfaceForm, this) && GetTopLevel();

    /// <summary>The border style the frame is drawn and hit-tested with: none for the surface form.</summary>
    internal FormBorderStyle NTFrameStyle => NTIsSurface ? FormBorderStyle.None : FormBorderStyle;

    /// <summary>The window state set by the application (what <see cref="WindowState"/> reports for a window).</summary>
    private FormWindowState NTStoredWindowState => (FormWindowState)_formState[s_formStateWindowState];

    /// <summary>The form is about to become the surface: a minimized form is restored, its bounds as a window remembered.</summary>
    internal void NTBeforeSurfaceChange()
    {
        if (NTStoredWindowState == FormWindowState.Minimized)
        {
            WindowState = FormWindowState.Normal;
        }

        _ntSurfaceRestoreBounds = NTStoredWindowState == FormWindowState.Normal || _ntRestoreBounds.IsEmpty ? Bounds : _ntRestoreBounds;
    }

    /// <summary>The form became the surface of the application, or stopped being it (the main form changed).</summary>
    internal void NTOnSurfaceChanged(bool surface)
    {
        _chromeHot = NTFormChrome.Part.None;
        _chromePressed = NTFormChrome.Part.None;
        NTTopLevelWindow? window = GetTopLevel() ? NTOwnWindow : null;
        if (surface)
        {
            // Without a window yet, the form takes the surface's bounds and loses its frame when the window is created
            // (CreateHandle): one Resize instead of two.
            if (window is not null)
            {
                window.Window.IsApplicationSurface = true;
                NTFitSurface(window);
                NTUpdateNonClient();
            }
        }
        else
        {
            if (window is not null)
            {
                window.Window.IsApplicationSurface = false;
            }

            NTUpdateNonClient();
            Rectangle bounds = _ntSurfaceRestoreBounds;
            if (!bounds.IsEmpty)
            {
                SetBoundsCore(bounds.X, bounds.Y, bounds.Width, bounds.Height, BoundsSpecified.All);
            }

            FormWindowState state = NTStoredWindowState;
            if (state != FormWindowState.Normal)
            {
                // The state the application set applies again, through the setter (the platform window follows).
                _formState[s_formStateWindowState] = (int)FormWindowState.Normal;
                WindowState = state;
            }

            if (_ntSurfaceHideRequested)
            {
                // Hide() was called while the form was the surface: a window can be hidden.
                _ntSurfaceHideRequested = false;
                Visible = false;
            }
        }

        if (IsHandleCreated)
        {
            PerformLayout();
        }

        NTInvalidateNonClient();
        window?.InvalidateAll();
    }

    /// <summary>The form takes the bounds the platform gave its window (the whole surface).</summary>
    private void NTFitSurface(NTTopLevelWindow window)
    {
        Rectangle bounds = window.Window.Bounds;
        _ntFittingSurface = true;
        try
        {
            SetBoundsCore(bounds.X, bounds.Y, bounds.Width, bounds.Height, BoundsSpecified.All);
        }
        finally
        {
            _ntFittingSurface = false;
        }
    }

    /// <summary>Bounds set by code while the form is the surface: remembered for when it is a window again.</summary>
    private bool NTDeferSurfaceBounds(int x, int y, int width, int height, BoundsSpecified specified)
    {
        if (_ntFittingSurface || !NTIsSurface)
        {
            return false;
        }

        if (_ntSurfaceRestoreBounds.IsEmpty)
        {
            _ntSurfaceRestoreBounds = Bounds;
        }

        if ((specified & BoundsSpecified.X) != 0)
        {
            _ntSurfaceRestoreBounds.X = x;
        }

        if ((specified & BoundsSpecified.Y) != 0)
        {
            _ntSurfaceRestoreBounds.Y = y;
        }

        if ((specified & BoundsSpecified.Width) != 0)
        {
            _ntSurfaceRestoreBounds.Width = width;
        }

        if ((specified & BoundsSpecified.Height) != 0)
        {
            _ntSurfaceRestoreBounds.Height = height;
        }

        // Before its window exists the form has the bounds the application set; the window then brings the surface's.
        return NTOwnWindow is not null;
    }

    /// <summary>MinimumSize and MaximumSize do not apply to the surface form: it is as large as the surface.</summary>
    internal override Rectangle ApplyBoundsConstraints(int suggestedX, int suggestedY, int proposedWidth, int proposedHeight)
        => NTIsSurface
            ? new Rectangle(suggestedX, suggestedY, proposedWidth, proposedHeight)
            : base.ApplyBoundsConstraints(suggestedX, suggestedY, proposedWidth, proposedHeight);

    /// <summary>
    ///  The surface is about to go away at the user's request (the browser tab is being closed or leaves the page):
    ///  raises Closing and FormClosing with <see cref="CloseReason.UserClosing"/> (for the MDI children first, with
    ///  <see cref="CloseReason.MdiFormClosing"/>) without closing the form, and returns whether a handler canceled.
    ///  FormClosed is not raised: the platform decides what happens next.
    /// </summary>
    internal bool NTQuerySurfaceClosing()
    {
        FormClosingEventArgs e = new(CloseReason.UserClosing, false);
        if (IsMdiContainer)
        {
            FormClosingEventArgs fe = new(CloseReason.MdiFormClosing, false);
            foreach (Form mdiChild in MdiChildren)
            {
                if (mdiChild.IsHandleCreated)
                {
#pragma warning disable WFDEV004
                    mdiChild.OnClosing(fe);
#pragma warning restore WFDEV004
                    mdiChild.OnFormClosing(fe);
                    if (fe.Cancel)
                    {
                        e.Cancel = true;
                        break;
                    }
                }
            }
        }

#pragma warning disable WFDEV004
        OnClosing(e);
#pragma warning restore WFDEV004
        OnFormClosing(e);
        return e.Cancel;
    }
}
