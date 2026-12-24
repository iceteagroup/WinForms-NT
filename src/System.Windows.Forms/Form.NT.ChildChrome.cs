// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

// Moving and resizing a form that is not a top-level window (an MDI child in the Windows mode, a form with
// TopLevel = false in a container) with the mouse. A top-level form is moved and resized by the platform from the
// answer of its hit test (WM_NCHITTEST: HTCAPTION, HTLEFT...); a child form has no native window, so its caption and
// borders are dragged here, in process, as DefMDIChildProc's move/size loop does on Windows.
public partial class Form
{
    private PlatformHitTest _ntChildDrag;

    /// <summary>Whether the user dragged this minimized MDI child: it stays where it was put (MdiClient.NTArrangeMinimized).</summary>
    internal bool NTMinimizedMoved { get; set; }

    /// <summary>The order of this minimized MDI child among the others in the slots (MdiClient.NTArrangeMinimized).</summary>
    internal int NTMinimizedSlot { get; set; } = int.MaxValue;
    private Point _ntChildDragStart;
    private Rectangle _ntChildDragBounds;

    /// <summary>Whether the caption and borders of this form are dragged in process (see the file comment).</summary>
    private bool NTDragsChildChrome => !TopLevel && !NTIsMdiTab && FormBorderStyle != FormBorderStyle.None;

    /// <summary>Whether this child form is being moved or resized with the mouse.</summary>
    internal bool NTIsChildDragging => _ntChildDrag != PlatformHitTest.Client;

    /// <summary>
    ///  As Windows: the frame of a maximized MDI child lies outside the MDI client, so that only its client area shows
    ///  (its caption buttons are merged into the menu strip of the container by <see cref="MdiControlStrip"/>).
    /// </summary>
    internal Rectangle NTMaximizedMdiChildBounds(Size mdiClientSize)
    {
        Padding nc = NTFormChrome.GetPadding(this);
        return new Rectangle(-nc.Left, -nc.Top, mdiClientSize.Width + nc.Horizontal, mdiClientSize.Height + nc.Vertical);
    }

    /// <summary>Starts moving or resizing on a press of the left button on the caption or a border; returns whether it did.</summary>
    private bool NTBeginChildDrag(Point windowLocation, MouseButtons button, int clicks)
    {
        if (!NTDragsChildChrome || button != MouseButtons.Left || clicks != 1)
        {
            return false;
        }

        // The borders first: the top resize edge overlaps the caption.
        PlatformHitTest hit = NTFormChrome.HitTest(this, windowLocation);
        switch (hit)
        {
            case PlatformHitTest.Caption when WindowState != FormWindowState.Maximized:
            case PlatformHitTest.Left or PlatformHitTest.Right or PlatformHitTest.Top or PlatformHitTest.Bottom
                or PlatformHitTest.TopLeft or PlatformHitTest.TopRight or PlatformHitTest.BottomLeft or PlatformHitTest.BottomRight
                when WindowState == FormWindowState.Normal:
                break;
            default:
                return false;
        }

        _ntChildDrag = hit;
        _ntChildDragStart = NTSystemMenu.WindowToScreen(this, windowLocation);
        _ntChildDragBounds = Bounds;
        Capture = true;
        return true;
    }

    private void NTContinueChildDrag(Point windowLocation)
    {
        Point screen = NTSystemMenu.WindowToScreen(this, windowLocation);
        int dx = screen.X - _ntChildDragStart.X;
        int dy = screen.Y - _ntChildDragStart.Y;
        Rectangle start = _ntChildDragBounds;
        if (_ntChildDrag == PlatformHitTest.Caption)
        {
            NTSetBoundsOfWindowState(new Rectangle(new Point(start.X + dx, start.Y + dy), Size));
            if (WindowState == FormWindowState.Minimized && (dx != 0 || dy != 0))
            {
                NTMinimizedMoved = true;
            }

            return;
        }

        Size min = new(Math.Max(MinimumSize.Width, NTMinimumChildTrackWidth()), Math.Max(MinimumSize.Height, NTFormChrome.GetPadding(this).Vertical));
        Size max = MaximumSize;
        int left = start.Left, top = start.Top, right = start.Right, bottom = start.Bottom;
        if (_ntChildDrag is PlatformHitTest.Left or PlatformHitTest.TopLeft or PlatformHitTest.BottomLeft)
        {
            left = Math.Min(start.Left + dx, right - min.Width);
            if (max.Width > 0)
            {
                left = Math.Max(left, right - max.Width);
            }
        }
        else if (_ntChildDrag is PlatformHitTest.Right or PlatformHitTest.TopRight or PlatformHitTest.BottomRight)
        {
            right = Math.Max(start.Right + dx, left + min.Width);
            if (max.Width > 0)
            {
                right = Math.Min(right, left + max.Width);
            }
        }

        if (_ntChildDrag is PlatformHitTest.Top or PlatformHitTest.TopLeft or PlatformHitTest.TopRight)
        {
            top = Math.Min(start.Top + dy, bottom - min.Height);
            if (max.Height > 0)
            {
                top = Math.Max(top, bottom - max.Height);
            }
        }
        else if (_ntChildDrag is PlatformHitTest.Bottom or PlatformHitTest.BottomLeft or PlatformHitTest.BottomRight)
        {
            bottom = Math.Max(start.Bottom + dy, top + min.Height);
            if (max.Height > 0)
            {
                bottom = Math.Min(bottom, top + max.Height);
            }
        }

        Bounds = Rectangle.FromLTRB(left, top, right, bottom);
    }

    /// <summary>The smallest width that keeps the caption buttons and a little of the title.</summary>
    private int NTMinimumChildTrackWidth()
    {
        Padding nc = NTFormChrome.GetPadding(this);
        int buttons = 0;
        foreach ((NTFormChrome.Part _, Rectangle bounds) in NTFormChrome.GetButtons(this))
        {
            buttons += bounds.Width;
        }

        return nc.Horizontal + buttons + 32;
    }

    private void NTEndChildDrag()
    {
        if (_ntChildDrag == PlatformHitTest.Client)
        {
            return;
        }

        _ntChildDrag = PlatformHitTest.Client;
        Capture = false;
        if (WindowState == FormWindowState.Normal)
        {
            _ntRestoreBounds = Bounds;
        }
    }

    /// <summary>The resize cursors over the borders of a child form (top-level forms get them from the platform).</summary>
    internal override Cursor? NTGetNonClientCursor(Point windowLocation)
    {
        if (!NTDragsChildChrome)
        {
            return base.NTGetNonClientCursor(windowLocation);
        }

        PlatformHitTest hit = _ntChildDrag != PlatformHitTest.Client ? _ntChildDrag
            : WindowState == FormWindowState.Normal ? NTFormChrome.HitTest(this, windowLocation)
            : PlatformHitTest.Client;
        return hit switch
        {
            PlatformHitTest.Left or PlatformHitTest.Right => Cursors.SizeWE,
            PlatformHitTest.Top or PlatformHitTest.Bottom => Cursors.SizeNS,
            PlatformHitTest.TopLeft or PlatformHitTest.BottomRight => Cursors.SizeNWSE,
            PlatformHitTest.TopRight or PlatformHitTest.BottomLeft => Cursors.SizeNESW,
            _ => base.NTGetNonClientCursor(windowLocation),
        };
    }

    /// <summary>
    ///  WM_MOUSEACTIVATE of an MDI child (DefMDIChildProc): a press anywhere in an inactive MDI child, on its frame or
    ///  in its content, activates it and brings it to the front before the press is handled.
    /// </summary>
    internal static void NTActivateMdiChildOnPress(Control? target)
    {
        for (Control? c = target; c is not null; c = c.ParentInternal)
        {
            if (c is Form { IsMdiChild: true } child && !child.NTIsMdiTab)
            {
                if (child.MdiParentInternal.ActiveMdiChildInternal != child || child.ParentInternal?.Controls.GetChildIndex(child, throwException: false) != 0)
                {
                    child.Activate();
                }

                return;
            }
        }
    }
}
