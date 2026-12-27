// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// The window scroll bars of ScrollableControl, drawn in the non-client area by NTScrollBar
// (Windows Forms used the native WS_HSCROLL/WS_VSCROLL scroll bars).
public partial class ScrollableControl
{
    private NTScrollBar? _ntVScrollBar;
    private NTScrollBar? _ntHScrollBar;
    private NTScrollBar? _ntMouseBar;

    /// <summary>Whether the vertical window scroll bar is shown (the WS_VSCROLL style).</summary>
    internal bool NTShowsVScroll => VScroll || (_verticalScroll?._visible ?? false);

    /// <summary>Whether the horizontal window scroll bar is shown (the WS_HSCROLL style).</summary>
    internal bool NTShowsHScroll => HScroll || (_horizontalScroll?._visible ?? false);

    /// <summary>
    ///  The scroll position (how far the content is scrolled, logical units) and its largest value on each axis, as the
    ///  wheel moves them (<see cref="OnMouseWheel"/>: one unit of wheel delta is one pixel).
    /// </summary>
    internal (Point Position, Size Max) NTScrollState
    {
        get
        {
            Rectangle client = ClientRectangle;
            return (new Point(-_displayRect.X, -_displayRect.Y),
                new Size(Math.Max(0, _displayRect.Width - client.Width), Math.Max(0, _displayRect.Height - client.Height)));
        }
    }

    /// <summary>The non-client area: the border (<see cref="NTBorderPadding"/>) plus the scroll bars.</summary>
    internal override Padding NTNonClientPadding
    {
        get
        {
            Padding padding = NTBorderPadding;
            if (NTShowsVScroll)
            {
                padding = NTAddVerticalScrollBar(padding, SystemInformation.VerticalScrollBarWidth);
            }

            if (NTShowsHScroll)
            {
                padding.Bottom += SystemInformation.HorizontalScrollBarHeight;
            }

            return padding;
        }
    }

    /// <summary>The display rectangle as it is (its location is the scroll position), without padding or defaults.</summary>
    internal Rectangle NTDisplayRectangle => _displayRect;

    /// <summary>
    ///  Places the display rectangle and the children (<paramref name="dx"/>, <paramref name="dy"/>) away, as a scroll
    ///  would, without any event or invalidation: the virtual scroll position at which a band of the scroll layer is
    ///  painted (<see cref="NTScrollLayer"/>), undone right after with the opposite offsets.
    /// </summary>
    internal void NTShiftForScrollLayer(int dx, int dy)
    {
        if (dx == 0 && dy == 0)
        {
            return;
        }

        _displayRect.X += dx;
        _displayRect.Y += dy;
        for (int i = 0; i < Controls.Count; i++)
        {
            Controls[i]?.NTShiftWithoutEvents(dx, dy);
        }
    }

    /// <summary>
    ///  Called after the content was scrolled (the display rectangle moved, and the children with it), whatever
    ///  scrolled it: a scroll bar, the wheel, a touch pan, AutoScrollPosition, a control scrolled into view.
    /// </summary>
    internal virtual void NTOnDisplayScrolled()
    {
    }

    /// <summary>The border of the control (overridden by panels, forms...).</summary>
    internal virtual Padding NTBorderPadding => Padding.Empty;

    internal override NTScrollBar? NTAccessibleScrollBar(bool vertical)
        => vertical ? (NTShowsVScroll ? _ntVScrollBar : null) : (NTShowsHScroll ? _ntHScrollBar : null);

    internal override IEnumerable<(NTScrollBar Bar, Point Origin)> NTDragBars
    {
        get
        {
            Point origin = NTWindowOriginOnSurface;
            if (NTShowsVScroll)
            {
                yield return (VBar, origin);
            }

            if (NTShowsHScroll)
            {
                yield return (HBar, origin);
            }
        }
    }

    private NTScrollBar VBar => _ntVScrollBar ??= CreateBar(vertical: true);

    private NTScrollBar HBar => _ntHScrollBar ??= CreateBar(vertical: false);

    private NTScrollBar CreateBar(bool vertical)
    {
        NTScrollBar bar = new(vertical, rect => NTInvalidateWindowRect(rect));
        bar.AttachOverlay(this, vertical ? () => NTShowsVScroll : () => NTShowsHScroll);
        bar.Scroll += (type, position) =>
        {
            if (vertical)
            {
                WmVScroll(type, position);
            }
            else
            {
                WmHScroll(type, position);
            }
        };

        return bar;
    }

    /// <summary>Repaints a scroll bar (its rectangle in window coordinates), not the whole control.</summary>
    private void NTInvalidateWindowRect(Rectangle rect)
    {
        if (rect.IsEmpty)
        {
            NTInvalidateNonClient();
        }
        else
        {
            NTInvalidateWindow(rect);
        }
    }

    /// <summary>Lays out the scroll bars in the non-client area (window coordinates).</summary>
    private void NTLayoutScrollBars()
    {
        Padding border = NTBorderPadding;
        Rectangle inner = new(border.Left, border.Top, Width - border.Horizontal, Height - border.Vertical);
        int vWidth = SystemInformation.VerticalScrollBarWidth;
        int hHeight = SystemInformation.HorizontalScrollBarHeight;
        bool v = NTShowsVScroll;
        bool h = NTShowsHScroll;
        if (v)
        {
            VBar.Bounds = NTVerticalScrollBarBounds(inner, vWidth, Math.Max(0, inner.Height - (h ? hHeight : 0)));
        }

        if (h)
        {
            HBar.Bounds = new Rectangle(inner.Left + (v && NTLeftScrollBar ? vWidth : 0), inner.Bottom - hHeight, Math.Max(0, inner.Width - (v ? vWidth : 0)), hHeight);
        }
    }

    /// <summary>Equivalent of SetScrollInfo: updates the range/page/position of a window scroll bar.</summary>
    internal void NTSetScrollInfo(bool vertical, int minimum, int maximum, int pageSize, int value)
    {
        NTScrollBar bar = vertical ? VBar : HBar;
        bar.Minimum = minimum;
        bar.Maximum = maximum;
        bar.PageSize = pageSize;
        if (!bar.IsTracking)
        {
            bar.Value = value;
        }
    }

    internal void NTUpdateScrollBarEnabled(ScrollProperties properties, bool enabled)
        => (properties is VScrollProperties ? VBar : HBar).Enabled = enabled;

    internal override void NTPaintNonClient(Graphics g)
    {
        NTPaintBorder(g);
        bool v = NTShowsVScroll;
        bool h = NTShowsHScroll;
        if (!v && !h)
        {
            return;
        }

        NTLayoutScrollBars();
        if (v)
        {
            VBar.Paint(g);
        }

        if (h)
        {
            HBar.Paint(g);
        }

        if (v && h)
        {
            // The square between the two scroll bars.
            Rectangle corner = new(VBar.Bounds.X, HBar.Bounds.Y, VBar.Bounds.Width, HBar.Bounds.Height);
            NTScrollBar.PaintCorner(g, corner);
        }
    }

    /// <summary>Paints the border in the non-client area (overridden by controls with a border).</summary>
    internal virtual void NTPaintBorder(Graphics g)
    {
    }

    private NTScrollBar? NTBarAt(Point windowLocation)
    {
        NTLayoutScrollBars();
        if (NTShowsVScroll && VBar.Bounds.Contains(windowLocation))
        {
            return VBar;
        }

        if (NTShowsHScroll && HBar.Bounds.Contains(windowLocation))
        {
            return HBar;
        }

        return null;
    }

    internal override void NTOnNonClientMouseMove(Point windowLocation)
    {
        if (_ntMouseBar is { IsTracking: true } tracking)
        {
            tracking.OnMouseMove(windowLocation);
            return;
        }

        NTScrollBar? bar = NTBarAt(windowLocation);
        if (bar != _ntMouseBar)
        {
            _ntMouseBar?.OnMouseLeave();
            _ntMouseBar = bar;
        }

        bar?.OnMouseMove(windowLocation);
    }

    internal override void NTOnNonClientMouseDown(Point windowLocation, MouseButtons button, int clicks)
    {
        NTScrollBar? bar = NTBarAt(windowLocation);
        if (bar is null)
        {
            base.NTOnNonClientMouseDown(windowLocation, button, clicks);
            return;
        }

        _ntMouseBar = bar;
        Capture = true;
        bar.OnMouseDown(windowLocation, button);
    }

    internal override void NTOnNonClientMouseUp(Point windowLocation, MouseButtons button)
    {
        _ntMouseBar?.OnMouseUp(windowLocation, button);
        Capture = false;
    }

    internal override void NTOnMouseMove(Point location)
    {
        if (_ntMouseBar is not null && !_ntMouseBar.IsTracking)
        {
            _ntMouseBar.OnMouseLeave();
            _ntMouseBar = null;
        }

        base.NTOnMouseMove(location);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _ntMouseBar?.OnMouseLeave();
        _ntMouseBar = null;
        base.OnMouseLeave(e);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture && _ntMouseBar is { IsTracking: true } bar)
        {
            bar.Cancel();
        }

        base.OnMouseCaptureChanged(e);
    }

    internal override bool NTHandlesMouseWheel => NTShowsVScroll || NTShowsHScroll;

    /// <summary>
    ///  From the display rectangle on an axis with a window scroll bar. On an axis without one: what a scroll bar child
    ///  says, else <see langword="false"/> when the other axis scrolls (scroll chaining does not use the wheel's
    ///  fallback of Windows Forms, which turns a vertical wheel into a horizontal scroll when only the horizontal bar
    ///  is shown: a vertical pan on a horizontal strip goes to the parent), else <see langword="null"/>.
    /// </summary>
    internal override bool? NTCanScrollFurther(bool vertical, bool forward)
    {
        if (vertical ? NTShowsVScroll : NTShowsHScroll)
        {
            Rectangle client = ClientRectangle;
            int position = vertical ? -_displayRect.Y : -_displayRect.X;
            int max = vertical ? _displayRect.Height - client.Height : _displayRect.Width - client.Width;
            return forward ? position < max : position > 0;
        }

        return base.NTCanScrollFurther(vertical, forward) ?? ((vertical ? NTShowsHScroll : NTShowsVScroll) ? false : null);
    }

    /// <summary>WM_MOUSEHWHEEL (and horizontal touch panning): scrolls horizontally by the delta in pixels.</summary>
    internal override bool NTOnMouseWheel(Point location, int deltaX, int deltaY)
    {
        if (deltaY != 0 || deltaX == 0)
        {
            return base.NTOnMouseWheel(location, deltaX, deltaY);
        }

        if (!HScroll)
        {
            return false;
        }

        Rectangle client = ClientRectangle;
        int pos = -_displayRect.X;
        int maxPos = -(client.Width - _displayRect.Width);
        pos = Math.Min(Math.Max(pos + deltaX, 0), Math.Max(0, maxPos));
        SetDisplayRectLocation(-pos, _displayRect.Y);
        SyncScrollbars(AutoScroll);
        return true;
    }
}
