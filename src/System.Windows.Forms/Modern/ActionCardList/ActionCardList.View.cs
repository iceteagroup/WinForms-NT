// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// The view of the ActionCardList (wisej.web.ActionCardList.js): a virtual vertical list. Only a window of
// WindowSize records has ActionCard controls; scrolling asks for the window that covers the visible rows.
public partial class ActionCardList
{
    private WorkflowScrollBar _scrollBar = null!;
    private bool _positioning;

    private void InitializeView()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor
            | ControlStyles.UserPaint, true);
        SetStyle(ControlStyles.Selectable, false);
        _scrollBar = new WorkflowScrollBar(this);
        _scrollBar.ValueChanged += () =>
        {
            PositionCards();
            RequestRange();
        };
    }

    private int Stride => ItemHeight + ItemSpacing;

    private int TotalHeight => Math.Max(0, ItemCount * Stride - (ItemCount > 0 ? ItemSpacing : 0));

    /// <summary>The Wisej "Update()" (send the window to the browser): lay out the cards.</summary>
    private void UpdateView()
    {
        if (IsDisposed)
        {
            return;
        }

        _scrollBar.SetContentHeight(TotalHeight);
        PositionCards();
        Invalidate();
        RequestRange();
    }

    private void PositionCards()
    {
        _positioning = true;
        try
        {
            int width = ClientSize.Width;
            foreach (KeyValuePair<int, ActionCard> pair in cards)
            {
                pair.Value.Bounds = new Rectangle(0, pair.Key * Stride - _scrollBar.Value, width, ItemHeight);
            }
        }
        finally
        {
            _positioning = false;
        }
    }

    /// <summary>The window start the visible rows need (_requiredStart of the web widget), or -1.</summary>
    private int RequiredStart()
    {
        int total = ItemCount;
        int stride = Stride;
        if (total == 0 || stride <= 0)
        {
            return -1;
        }

        int scrollY = _scrollBar.Value;
        int height = ClientSize.Height;
        int first = Math.Max(0, scrollY / stride);
        int last = Math.Min(total - 1, (scrollY + Math.Max(0, height - 1)) / stride);
        int buffer = Math.Min(4, WindowSize / 4);
        int start = Math.Max(0, Math.Min(Math.Max(0, total - WindowSize), first - buffer));
        int end = Math.Min(total, windowStart + WindowSize);
        if (start == windowStart)
        {
            return -1;
        }

        return first < windowStart || last >= end - buffer ? start : -1;
    }

    private void RequestRange()
    {
        if (building || !Enabled || IsDisposed)
        {
            return;
        }

        int start = RequiredStart();
        if (start >= 0)
        {
            ProcessRange(start);
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        UpdateView();
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        if (!_positioning)
        {
            _scrollBar.SetContentHeight(TotalHeight);
            PositionCards();
        }

        base.OnLayout(levent);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        UpdateView();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (!_scrollBar.OnMouseWheel(e))
        {
            base.OnMouseWheel(e);
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _scrollBar.OnMouseLeave();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture)
        {
            _scrollBar.OnCaptureLost();
        }

        base.OnMouseCaptureChanged(e);
    }

    /// <summary>Scrolls so that the card of a record is visible (keyboard focus moving through the cards).</summary>
    protected override void OnControlAdded(ControlEventArgs e)
    {
        base.OnControlAdded(e);
        e.Control!.GotFocus += OnCardGotFocus;
    }

    protected override void OnControlRemoved(ControlEventArgs e)
    {
        e.Control!.GotFocus -= OnCardGotFocus;
        base.OnControlRemoved(e);
    }

    private void OnCardGotFocus(object? sender, EventArgs e)
    {
        foreach (KeyValuePair<int, ActionCard> pair in cards)
        {
            if (ReferenceEquals(pair.Value, sender))
            {
                _scrollBar.EnsureVisible(new Rectangle(0, pair.Key * Stride, 1, ItemHeight));
                break;
            }
        }
    }

    /// <summary>The scroll offset (tests).</summary>
    internal int ScrollOffset
    {
        get => _scrollBar.Value;
        set => _scrollBar.SetValue(value);
    }

    /// <summary>The materialized card of a record, or null (tests).</summary>
    internal ActionCard? GetCard(int index) => cards.TryGetValue(index, out ActionCard? card) ? card : null;

    // ---------------------------------------------------------------------------------------------------------
    // Scroll bar (non-client area)
    // ---------------------------------------------------------------------------------------------------------

    internal override Padding NTNonClientPadding => _scrollBar?.Padding ?? Padding.Empty;

    internal override void NTPaintNonClient(Graphics g) => _scrollBar?.Paint(g);

    internal override void NTOnNonClientMouseMove(Point windowLocation) => _scrollBar.OnNonClientMouseMove(windowLocation);

    internal override void NTOnNonClientMouseDown(Point windowLocation, MouseButtons button, int clicks)
    {
        if (!_scrollBar.OnNonClientMouseDown(windowLocation, button))
        {
            base.NTOnNonClientMouseDown(windowLocation, button, clicks);
        }
    }

    internal override void NTOnNonClientMouseUp(Point windowLocation, MouseButtons button) => _scrollBar.OnNonClientMouseUp(windowLocation, button);

    internal override bool NTHandlesMouseWheel => _scrollBar?.Visible ?? false;

    internal override bool? NTCanScrollFurther(bool vertical, bool forward) => _scrollBar?.CanScrollFurther(vertical, forward) ?? false;

    internal override NTScrollArea? NTScrollArea => _scrollBar?.ScrollArea;

    internal override IEnumerable<(NTScrollBar Bar, Point Origin)> NTDragBars => _scrollBar?.DragBars ?? [];
}
