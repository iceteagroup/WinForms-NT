// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;

namespace System.Windows.Forms;

// Right-to-left support of the windowless controls: the extended window styles that Windows derived from RightToLeft
// and RightToLeftLayout (WS_EX_RTLREADING, WS_EX_RIGHT, WS_EX_LEFTSCROLLBAR, WS_EX_LAYOUTRTL) are computed from
// CreateParams as upstream and cached in the control state. See docs/ARCHITECTURE.md (Right to left).
public partial class Control
{
    internal const int WS_EX_RIGHT = 0x00001000;
    internal const int WS_EX_RTLREADING = 0x00002000;
    internal const int WS_EX_LEFTSCROLLBAR = 0x00004000;
    internal const int WS_EX_NOINHERITLAYOUT = 0x00100000;
    internal const int WS_EX_LAYOUTRTL = 0x00400000;

    private bool _ntLeftScrollBar;

    /// <summary>
    ///  Whether the control's window is mirrored (WS_EX_LAYOUTRTL, set by <c>RightToLeftLayout</c> with
    ///  <see cref="RightToLeft.Yes"/> on the controls that support it): its x axis grows from the right edge, so its
    ///  content and the locations of its children are mirrored. Mirroring is not inherited by the children
    ///  (WS_EX_NOINHERITLAYOUT): they are placed mirrored but paint left to right.
    /// </summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRCategory(nameof(SR.CatLayout))]
    [SRDescription(nameof(SR.IsMirroredDescr))]
    public bool IsMirrored
    {
        get
        {
            if (!IsHandleCreated)
            {
                NTUpdateRightToLeftStyles();
            }

            return GetState(States.Mirrored);
        }
    }

    /// <summary>The cached <see cref="IsMirrored"/> state, without recomputing the styles (painting, hit testing).</summary>
    internal bool NTIsMirrored => GetState(States.Mirrored);

    /// <summary>
    ///  Whether the vertical scroll bar is on the (logical) left: WS_EX_LEFTSCROLLBAR, set for
    ///  <see cref="RightToLeft.Yes"/> on controls that are not mirrored.
    /// </summary>
    internal bool NTLeftScrollBar => _ntLeftScrollBar;

    /// <summary>
    ///  Reads the right-to-left extended styles of <see cref="CreateParams"/>. Returns whether they changed.
    /// </summary>
    private bool NTUpdateRightToLeftStyles()
    {
#pragma warning disable WFNT0001 // CreateParams is kept for compatibility; its RTL extended styles are honored.
        int exStyle = CreateParams.ExStyle;
#pragma warning restore WFNT0001
        bool mirrored = (exStyle & WS_EX_LAYOUTRTL) != 0;
        bool leftScrollBar = (exStyle & WS_EX_LEFTSCROLLBAR) != 0;
        if (mirrored == GetState(States.Mirrored) && leftScrollBar == _ntLeftScrollBar)
        {
            return false;
        }

        SetState(States.Mirrored, mirrored);
        _ntLeftScrollBar = leftScrollBar;
        if (mirrored)
        {
            NTMirror.OnMirroredControl();
        }

        return true;
    }

    /// <summary>
    ///  The styles of a realized control may have changed (RecreateHandle, UpdateStyles): updates the mirroring and the
    ///  scroll bar side, then the non-client area and the painting.
    /// </summary>
    internal void NTRefreshRightToLeftStyles()
    {
        if (!IsHandleCreated || !NTUpdateRightToLeftStyles())
        {
            return;
        }

        NTOnRightToLeftStylesChanged();
        NTUpdateNonClient();
        if (ParentInternal is { } parent)
        {
            parent.Invalidate(true);
        }
        else
        {
            Invalidate(true);
        }
    }

    /// <summary>The mirroring or the scroll bar side changed (controls with a cached layout recompute it).</summary>
    internal virtual void NTOnRightToLeftStylesChanged()
    {
    }

    /// <summary>The extended styles WS_EX_RTLREADING, WS_EX_RIGHT and WS_EX_LEFTSCROLLBAR for RightToLeft.Yes.</summary>
    internal int NTRightToLeftExStyle => RightToLeft == RightToLeft.Yes ? WS_EX_RTLREADING | WS_EX_RIGHT | WS_EX_LEFTSCROLLBAR : 0;

    /// <summary>
    ///  Applies RightToLeftLayout to extended styles, as the upstream CreateParams of the mirrored controls: with
    ///  <see cref="RightToLeft.Yes"/> and <paramref name="rightToLeftLayout"/>, WS_EX_LAYOUTRTL (and
    ///  WS_EX_NOINHERITLAYOUT) replaces the reading order, alignment and left scroll bar styles.
    /// </summary>
    internal int NTApplyRightToLeftLayout(int exStyle, bool rightToLeftLayout)
    {
        if (rightToLeftLayout && RightToLeft == RightToLeft.Yes)
        {
            exStyle |= WS_EX_LAYOUTRTL | WS_EX_NOINHERITLAYOUT;
            exStyle &= ~(WS_EX_RTLREADING | WS_EX_RIGHT | WS_EX_LEFTSCROLLBAR);
        }

        return exStyle;
    }

    /// <summary>
    ///  Adds the width of the vertical scroll bar to a non-client padding, on the side WS_EX_LEFTSCROLLBAR selects.
    /// </summary>
    internal Padding NTAddVerticalScrollBar(Padding padding, int width)
    {
        if (_ntLeftScrollBar)
        {
            padding.Left += width;
        }
        else
        {
            padding.Right += width;
        }

        return padding;
    }

    /// <summary>The bounds of a vertical scroll bar of <paramref name="width"/> in <paramref name="inner"/>, on the WS_EX_LEFTSCROLLBAR side.</summary>
    internal System.Drawing.Rectangle NTVerticalScrollBarBounds(System.Drawing.Rectangle inner, int width, int height)
        => new(_ntLeftScrollBar ? inner.Left : inner.Right - width, inner.Top, width, height);
}
