// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  A managed scroll bar painted inside the client area of a Planning control (KanbanBoard lanes, GanttView,
///  SchedulerView, OrgChart): wraps <see cref="NTScrollBar"/> and keeps a pixel offset in 0..content-viewport.
/// </summary>
internal sealed class PlanningScrollBar
{
    private readonly NTScrollBar _bar;
    private int _content;
    private int _viewport;
    private int _value;

    internal PlanningScrollBar(bool vertical, Control owner)
    {
        _bar = new NTScrollBar(vertical, owner.Invalidate);
        _bar.Scroll += OnScroll;

        // Overlay scroll bars: the owner lays the bar out with a zero thickness (Thickness is 0) along the edge of the
        // scrolled area; the indicator is drawn inside that edge.
        _bar.AttachOverlay(owner, () => IsNeeded && !Bounds.IsEmpty, () => Bounds);
    }

    /// <summary>Raised when <see cref="Value"/> changes (user or code).</summary>
    internal event Action? ValueChanged;

    /// <summary>The thickness of the bar: the scroll bar metric, 0 with overlay scroll bars (no space reserved).</summary>
    internal static int Thickness => SystemInformation.VerticalScrollBarWidth;

    internal bool Vertical => _bar.Vertical;

    /// <summary>The bar bounds in the owner's client coordinates; empty when hidden.</summary>
    internal Rectangle Bounds
    {
        get => _bar.Bounds;
        set => _bar.Bounds = value;
    }

    /// <summary>Whether the content is larger than the viewport (the bar is needed).</summary>
    internal bool IsNeeded => _content > _viewport && _viewport > 0;

    internal bool IsTracking => _bar.IsTracking;

    /// <summary>The largest offset.</summary>
    internal int MaxValue => Math.Max(0, _content - _viewport);

    /// <summary>The scroll offset in pixels.</summary>
    internal int Value
    {
        get => _value;
        set
        {
            value = Math.Clamp(value, 0, MaxValue);
            if (value != _value)
            {
                _value = value;
                _bar.Value = value;
                ValueChanged?.Invoke();
            }
        }
    }

    /// <summary>The amount scrolled by the arrows and the wheel.</summary>
    internal int SmallChange { get; set; } = 40;

    /// <summary>Sets the content and viewport lengths (clamping the offset).</summary>
    internal void SetRange(int content, int viewport)
    {
        _content = Math.Max(0, content);
        _viewport = Math.Max(0, viewport);
        _bar.Minimum = 0;
        _bar.Maximum = Math.Max(0, _content - 1);
        _bar.PageSize = Math.Max(1, _viewport);
        int clamped = Math.Clamp(_value, 0, MaxValue);
        _bar.Value = clamped;
        if (clamped != _value)
        {
            _value = clamped;
            ValueChanged?.Invoke();
        }
    }

    /// <summary>The pixels a wheel notch scrolls.</summary>
    internal int WheelStep => SmallChange * Math.Max(1, SystemInformation.MouseWheelScrollLines) / 3;

    /// <summary>The bar, for the remote client to drag its thumb (<see cref="NTScrollArea.Bars"/>).</summary>
    internal NTScrollBar Bar => _bar;

    /// <summary>Whether the content can scroll further (scroll chaining, <see cref="Control.NTCanScrollFurther"/>).</summary>
    internal bool CanScrollFurther(bool forward) => IsNeeded && (forward ? _value < MaxValue : _value > 0);

    /// <summary>
    ///  Scrolls by a wheel delta (120 per notch), or with a finger (<see cref="NTTopLevelWindow.TouchPan"/>) by its own
    ///  pixels; returns whether the offset changed.
    /// </summary>
    internal bool OnWheel(int delta)
    {
        int old = _value;
        if (NTTopLevelWindow.IsTouchMovement)
        {
            Value -= delta;
            return old != _value;
        }

        int lines = Math.Max(1, SystemInformation.MouseWheelScrollLines);

        // Small deltas (touchpads) accumulate until they make a pixel.
        if (Math.Sign(delta) != Math.Sign(_wheelRest))
        {
            _wheelRest = 0;
        }

        int units = (delta * SmallChange * lines / 3) + _wheelRest;
        int step = units / 120;
        _wheelRest = units - (step * 120);
        Value -= step;
        return old != _value;
    }

    private int _wheelRest;

    internal bool Contains(Point p) => IsNeeded && Bounds.Contains(p);

    internal void OnMouseDown(Point p, MouseButtons button) => _bar.OnMouseDown(p, button);

    internal void OnMouseMove(Point p) => _bar.OnMouseMove(p);

    internal void OnMouseUp(Point p, MouseButtons button) => _bar.OnMouseUp(p, button);

    internal void OnMouseLeave() => _bar.OnMouseLeave();

    internal void Cancel() => _bar.Cancel();

    /// <summary>The bar is no longer used: removes its overlay indicator from the owner.</summary>
    internal void Detach() => _bar.AttachOverlay(null, null);

    internal void Paint(Graphics g)
    {
        if (IsNeeded && !Bounds.IsEmpty)
        {
            _bar.Paint(g);
        }
    }

    private void OnScroll(ScrollEventType type, int position)
    {
        switch (type)
        {
            case ScrollEventType.SmallDecrement:
                Value -= SmallChange;
                break;
            case ScrollEventType.SmallIncrement:
                Value += SmallChange;
                break;
            case ScrollEventType.LargeDecrement:
                Value -= Math.Max(SmallChange, _viewport - SmallChange);
                break;
            case ScrollEventType.LargeIncrement:
                Value += Math.Max(SmallChange, _viewport - SmallChange);
                break;
            case ScrollEventType.ThumbTrack:
            case ScrollEventType.ThumbPosition:
                Value = position;
                break;
            case ScrollEventType.First:
                Value = 0;
                break;
            case ScrollEventType.Last:
                Value = MaxValue;
                break;
        }
    }
}
