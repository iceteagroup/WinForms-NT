// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  A vertical scroll bar in the non-client area of a workflow control that paints a scrolling list (the web widgets
///  wrap their content in a qx scroll container). The control forwards its non-client members to it and lays out its
///  content in <see cref="ViewportWidth"/>; <see cref="Value"/> is the scroll offset.
/// </summary>
internal sealed class WorkflowScrollBar
{
    private const int LineStep = 24;

    private readonly Control _owner;
    private readonly NTScrollBar _bar;
    private bool _visible;
    private int _contentHeight;
    private int _value;

    internal WorkflowScrollBar(Control owner)
    {
        _owner = owner;
        _bar = new NTScrollBar(vertical: true, _ => owner.NTInvalidateNonClient());
        _bar.Scroll += OnScroll;

        // Overlay scroll bars: no non-client space; the indicator runs along the right edge of the client area, inside
        // the insets of card-like controls.
        _bar.AttachOverlay(owner, () => _visible, () =>
        {
            Size client = owner.ClientSize;
            return owner.NTLeftScrollBar
                ? new Rectangle(Inset.Right, Inset.Top, Math.Max(0, client.Width - Inset.Right), Math.Max(0, client.Height - Inset.Vertical))
                : new Rectangle(0, Inset.Top, Math.Max(0, client.Width - Inset.Right), Math.Max(0, client.Height - Inset.Vertical));
        });
    }

    /// <summary>Raised after <see cref="Value"/> changed.</summary>
    internal event Action? ValueChanged;

    internal bool Visible => _visible;

    internal int Value => _value;

    internal static int Width => SystemInformation.VerticalScrollBarWidth;

    /// <summary>
    ///  Space around the scroll bar inside the control's bounds: card-like controls (rounded border) keep the bar
    ///  inside their border and paint the card under it in the non-client area.
    /// </summary>
    internal Padding Inset { get; set; }

    /// <summary>The non-client space of the bar: on the left with WS_EX_LEFTSCROLLBAR (RightToLeft.Yes).</summary>
    internal Padding Padding => !_visible || Width <= 0 ? Padding.Empty
        : _owner.NTLeftScrollBar ? new Padding(Width + Inset.Horizontal, 0, 0, 0)
        : new Padding(0, 0, Width + Inset.Horizontal, 0);

    /// <summary>The height of the visible area (the control's client height).</summary>
    private int Viewport => Math.Max(1, _owner.ClientSize.Height);

    /// <summary>Whether the content can scroll further (scroll chaining, <see cref="Control.NTCanScrollFurther"/>).</summary>
    internal bool CanScrollFurther(bool vertical, bool forward) => vertical && _visible && (forward ? _value < MaxValue : _value > 0);

    internal int MaxValue => Math.Max(0, _contentHeight - Viewport);

    /// <summary>
    ///  Sets the height of the content. Returns <see langword="true"/> when the scroll bar appeared or disappeared:
    ///  the client width changed and the owner must lay out again.
    /// </summary>
    internal bool SetContentHeight(int contentHeight)
    {
        _contentHeight = Math.Max(0, contentHeight);
        bool visible = _contentHeight > _owner.Height && _owner.Width > Width * 2;
        bool changed = visible != _visible;
        if (changed)
        {
            _visible = visible;
            _owner.NTUpdateNonClient();
        }

        Sync();
        SetValue(_value);
        return changed;
    }

    private void Sync()
    {
        _bar.Minimum = 0;
        _bar.Maximum = Math.Max(0, _contentHeight - 1);
        _bar.PageSize = Viewport;
        _bar.Value = Math.Min(_value, MaxValue);
        _bar.Enabled = _owner.Enabled;
    }

    internal void SetValue(int value)
    {
        value = Math.Clamp(value, 0, MaxValue);
        if (value == _value)
        {
            _bar.Value = value;
            return;
        }

        _value = value;
        _bar.Value = value;
        _owner.Invalidate();
        _owner.NTInvalidateNonClient();
        ValueChanged?.Invoke();
    }

    /// <summary>Scrolls the content rectangle (content coordinates) into view.</summary>
    internal void EnsureVisible(Rectangle content)
    {
        if (content.Top < _value)
        {
            SetValue(content.Top - 4);
        }
        else if (content.Bottom > _value + Viewport)
        {
            SetValue(content.Bottom - Viewport + 4);
        }
    }

    private void OnScroll(ScrollEventType type, int position)
    {
        switch (type)
        {
            case ScrollEventType.SmallDecrement: SetValue(_value - LineStep); break;
            case ScrollEventType.SmallIncrement: SetValue(_value + LineStep); break;
            case ScrollEventType.LargeDecrement: SetValue(_value - Viewport); break;
            case ScrollEventType.LargeIncrement: SetValue(_value + Viewport); break;
            case ScrollEventType.ThumbTrack:
            case ScrollEventType.ThumbPosition: SetValue(position); break;
            case ScrollEventType.First: SetValue(0); break;
            case ScrollEventType.Last: SetValue(MaxValue); break;
        }
    }

    internal bool OnMouseWheel(MouseEventArgs e)
    {
        if (!_visible || e.Delta == 0)
        {
            return false;
        }

        // A finger (NTTopLevelWindow.TouchPan) moves the content by its own pixels; a wheel notch by two lines.
        SetValue(_value - (NTTopLevelWindow.IsTouchMovement ? e.Delta : _wheel.Take(e.Delta, LineStep * 2)));
        return true;
    }

    private WheelPixels _wheel;

    /// <summary>How the control scrolls (<see cref="Control.NTScrollArea"/>): its client area, with this bar.</summary>
    internal NTScrollArea ScrollArea
    {
        get
        {
            const int Radius = 10;
            Size client = _owner.ClientSize;
            int edge = client.Width - (2 * Radius);
            return new(new Rectangle(Point.Empty, client), new Point(0, _value), new Point(0, _visible ? MaxValue : 0), 0)
            {
                Wheel = LineStep * 2,
                // The border of a card-like control, between its rounded corners.
                Fixed = Inset == Padding.Empty || edge <= 0 ? []
                    : [new Rectangle(Radius, 0, edge, 1), new Rectangle(Radius, client.Height - 1, edge, 1)],
            };
        }
    }

    /// <summary>The bar the user can drag (<see cref="Control.NTDragBars"/>).</summary>
    internal IEnumerable<(NTScrollBar Bar, Point Origin)> DragBars
    {
        get
        {
            if (_visible)
            {
                Layout();
                yield return (_bar, _owner.NTWindowOriginOnSurface);
            }
        }
    }

    private void Layout()
    {
        int width = Width;
        // On the left, the insets are mirrored (the margin from the edge is Inset.Right on both sides).
        int x = _owner.NTLeftScrollBar ? Inset.Right : _owner.Width - width - Inset.Right;
        _bar.Bounds = new Rectangle(x, Inset.Top, width, Math.Max(0, _owner.Height - Inset.Vertical));
    }

    internal void Paint(Graphics g)
    {
        if (_visible)
        {
            Layout();
            Sync();
            _bar.Paint(g);
        }
    }

    internal bool Contains(Point windowLocation)
    {
        Layout();
        return _visible && _bar.Bounds.Contains(windowLocation);
    }

    internal void OnNonClientMouseMove(Point windowLocation)
    {
        if (!_visible)
        {
            return;
        }

        Layout();
        if (_bar.IsTracking || _bar.Bounds.Contains(windowLocation))
        {
            _bar.OnMouseMove(windowLocation);
        }
        else
        {
            _bar.OnMouseLeave();
        }
    }

    internal bool OnNonClientMouseDown(Point windowLocation, MouseButtons button)
    {
        if (!Contains(windowLocation))
        {
            return false;
        }

        _owner.Capture = true;
        _bar.OnMouseDown(windowLocation, button);
        return true;
    }

    internal void OnNonClientMouseUp(Point windowLocation, MouseButtons button)
    {
        _bar.OnMouseUp(windowLocation, button);
        _owner.Capture = false;
    }

    internal void OnMouseLeave() => _bar.OnMouseLeave();

    internal void OnCaptureLost()
    {
        if (_bar.IsTracking)
        {
            _bar.Cancel();
        }
    }
}
