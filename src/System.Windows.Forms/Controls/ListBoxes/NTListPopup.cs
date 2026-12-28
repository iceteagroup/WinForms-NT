// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  A popup window that shows a <see cref="NTListBox"/> with a one pixel border: the dropdown list of a combo box
///  (the ComboLBox window of Windows) and the suggestion list of AutoComplete. The items hot-track the mouse and a
///  click on an item raises <see cref="ItemClicked"/>. The popup never takes the focus: the keyboard stays in the
///  owner, which forwards the navigation keys to <see cref="List"/>.
/// </summary>
internal sealed class NTListPopup : Control
{
    private readonly Action<Graphics, int, Rectangle, DrawItemState> _drawItem;
    private NTListBox _list;
    private bool _pressed;

    internal NTListPopup(NTListBox list, Action<Graphics, int, Rectangle, DrawItemState> drawItem)
    {
        _drawItem = drawItem;
        _list = list;
        SetStyle(ControlStyles.Selectable, false);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque, true);
        Attach(list);
    }

    /// <summary>The list shown by the popup.</summary>
    internal NTListBox List
    {
        get => _list;
        set
        {
            if (_list != value)
            {
                Detach(_list);
                _list = value;
                Attach(value);
                SyncListSize();
                NTUpdateNonClient();
            }
        }
    }

    /// <summary>The background of the list (the owner's BackColor).</summary>
    internal Color ListBackColor { get; set; } = SystemColors.Window;

    /// <summary>A mouse button was released on an item.</summary>
    internal event Action<int>? ItemClicked;

    /// <summary>The popup manager asked the popup to close (click outside, application deactivated...).</summary>
    internal event Action<NTPopupCloseReason>? CloseRequested;

    private void Attach(NTListBox list)
    {
        list.Invalidated += OnListInvalidated;
        list.ScrollBarsChanged += NTInvalidateNonClient;
        list.ScrollBarVisibilityChanged += NTUpdateNonClient;
        list.HotTracking = true;
        list.FollowsHostScrollBarSide = true;
        list.SetOverlayHost(this);
    }

    /// <summary>The scroll bar metrics may have changed (scroll bar mode): lay out the list again.</summary>
    internal override void NTOnMetricsChanged() => _list.Refresh();

    private void Detach(NTListBox list)
    {
        list.Invalidated -= OnListInvalidated;
        list.ScrollBarsChanged -= NTInvalidateNonClient;
        list.ScrollBarVisibilityChanged -= NTUpdateNonClient;
    }

    private void OnListInvalidated(Rectangle? rect)
    {
        if (rect is { } r)
        {
            Invalidate(r);
        }
        else
        {
            Invalidate();
        }
    }

    /// <summary>The size of a popup whose client area (without scroll bars) has the given size.</summary>
    internal static Size SizeFromListSize(Size size) => new(size.Width + 2, size.Height + 2);

    private void SyncListSize() => _list.Size = new Size(Math.Max(0, Width - 2), Math.Max(0, Height - 2));

    protected override void OnSizeChanged(EventArgs e)
    {
        SyncListSize();
        base.OnSizeChanged(e);
    }

    internal override Padding NTNonClientPadding
    {
        get
        {
            Padding padding = new(1);
            if (_list.VScrollShown)
            {
                padding = NTAddVerticalScrollBar(padding, SystemInformation.VerticalScrollBarWidth);
            }

            if (_list.HScrollShown)
            {
                padding.Bottom += SystemInformation.HorizontalScrollBarHeight;
            }

            return padding;
        }
    }

    internal override void NTPaintNonClient(Graphics g)
    {
        // Windows 11 (theme metric "Menu.Fluent"): the light border of the menus instead of the dark WindowFrame line.
        Color border = NTFluentMenu.IsEnabled ? NTTheme.Get("Menu.Border") : SystemColors.WindowFrame;
        g.DrawRectangle(NTThemeBrushes.Pen(border), 0, 0, Width - 1, Height - 1);
        Drawing.Drawing2D.GraphicsState state = g.Save();
        g.TranslateTransform(1, 1);
        _list.PaintScrollBars(g);
        g.Restore(state);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        _list.Paint(e.Graphics, e.ClipRectangle, ListBackColor, _drawItem);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Mouse
    // ------------------------------------------------------------------------------------------------------------

    private static Point ToList(Point windowLocation) => new(windowLocation.X - 1, windowLocation.Y - 1);

    internal override void NTOnNonClientMouseMove(Point windowLocation) => _list.ScrollBarMouseMove(ToList(windowLocation));

    internal override void NTOnNonClientMouseDown(Point windowLocation, MouseButtons button, int clicks)
    {
        if (_list.ScrollBarMouseDown(ToList(windowLocation), button))
        {
            Capture = true;
        }
    }

    internal override void NTOnNonClientMouseUp(Point windowLocation, MouseButtons button)
    {
        _list.ScrollBarMouseUp(ToList(windowLocation), button);
        Capture = false;
    }

    internal override void NTOnMouseDown(Point location, MouseButtons button, int clicks)
    {
        if (button == MouseButtons.Left)
        {
            _pressed = true;
            _list.MouseMove(location, buttonDown: false);
        }

        base.NTOnMouseDown(location, button, clicks);
    }

    internal override void NTOnMouseMove(Point location)
    {
        _list.ScrollBarMouseLeave();
        TrackMouse(location, (MouseButtons & MouseButtons.Left) != 0 && _pressed);
        base.NTOnMouseMove(location);
    }

    /// <summary>Hot tracking: selects the item under the mouse (also called by the owner while it has the capture).</summary>
    internal void TrackMouse(Point location, bool buttonDown)
    {
        if (ClientRectangle.Contains(location))
        {
            _list.MouseMove(location, buttonDown: false);
        }
    }

    internal override void NTOnMouseUp(Point location, MouseButtons button)
    {
        bool pressed = _pressed;
        _pressed = false;
        base.NTOnMouseUp(location, button);
        if (button == MouseButtons.Left && pressed)
        {
            ReleaseOn(location);
        }
    }

    /// <summary>A button was released at <paramref name="location"/> (client coordinates): chooses the item there.</summary>
    internal bool ReleaseOn(Point location)
    {
        if (!ClientRectangle.Contains(location) || _list.Count == 0)
        {
            return false;
        }

        int index = _list.ItemFromPoint(location, out bool outside);
        if (outside)
        {
            return false;
        }

        ItemClicked?.Invoke(index);
        return true;
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture)
        {
            _list.CancelScrollBar();
        }

        base.OnMouseCaptureChanged(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _list.ScrollBarMouseLeave();
        base.OnMouseLeave(e);
    }

    internal override bool NTHandlesMouseWheel => true;

    internal override bool? NTCanScrollFurther(bool vertical, bool forward)
        => vertical && !_list.MultiColumn && (forward ? _list.TopIndex < _list.MaxTopIndex : _list.TopIndex > 0);

    internal override int NTTouchLineHeight(bool vertical) => vertical ? _list.GetItemHeight(_list.TopIndex) : 0;

    internal override IEnumerable<(NTScrollBar Bar, Point Origin)> NTDragBars
    {
        get
        {
            Point origin = NTClientOriginOnSurface;
            if ((_list.AccessibleScrollBar(true)) is { } vertical)
            {
                yield return (vertical, origin);
            }

            if ((_list.AccessibleScrollBar(false)) is { } horizontal)
            {
                yield return (horizontal, origin);
            }
        }
    }

    // The keys go to the combo box, not to the list.
    internal override NTScrollArea? NTScrollArea => _list.ScrollArea() is { } area ? area with { Keys = null } : null;

    internal override bool NTOnMouseWheel(Point location, int deltaX, int deltaY)
    {
        _list.MouseWheel(deltaY);
        return true;
    }

    internal override void NTOnPopupCloseRequested(NTPopupCloseReason reason)
    {
        if (CloseRequested is { } handler)
        {
            handler(reason);
        }
        else
        {
            base.NTOnPopupCloseRequested(reason);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Detach(_list);
        }

        base.Dispose(disposing);
    }
}
