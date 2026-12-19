// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// The native SCROLLBAR control, replaced by a managed NTScrollBar filling the client area. The native control
// reported the user's requests with WM_HSCROLL/WM_VSCROLL (reflected to WmReflectScroll); NTScrollBar reports
// the same ScrollEventType requests, so DoScroll (the value computation of Windows Forms) is kept.
public abstract partial class ScrollBar
{
    /// <summary>A finger drags the thumb (touch platforms do not turn the drag into a scroll).</summary>
    internal override bool NTIsTouchDragged => true;

    private NTScrollBar? _ntBar;
    private int _ntTrackPosition;
    private NTTimer? _ntFocusTimer;
    private bool _ntFocusBlink;

    private NTScrollBar NTBar
    {
        get
        {
            if (_ntBar is null)
            {
                _ntBar = new NTScrollBar(_scrollOrientation == ScrollOrientation.VerticalScroll, Invalidate);
                _ntBar.Scroll += NTOnBarScroll;
                _ntBar.Bounds = ClientRectangle;
            }

            return _ntBar;
        }
    }

    /// <summary>
    ///  The managed scroll bar engine (range, page, position). A control that uses scroll bar controls as its own
    ///  scroll bars (DataGridView) attaches it to itself for the overlay presentation (<see cref="NTScrollBar.AttachOverlay"/>).
    /// </summary>
    internal NTScrollBar NTEngine => NTBar;

    /// <summary>Moves the thumb to <paramref name="value"/> as the user would (Scroll events), for accessibility clients.</summary>
    internal void NTScrollTo(int value)
    {
        if (value == Value)
        {
            return;
        }

        _ntTrackPosition = value;
        DoScroll(ScrollEventType.ThumbPosition);
        DoScroll(ScrollEventType.EndScroll);
    }

    private void NTOnBarScroll(ScrollEventType type, int position)
    {
        _ntTrackPosition = position;
        DoScroll(type);
    }

    /// <summary>Equivalent of SetScrollInfo(SB_CTL): pushes the range, page and position to the managed bar.</summary>
    protected void UpdateScrollInfo()
    {
        if (!IsHandleCreated || !Enabled)
        {
            return;
        }

        NTScrollBar bar = NTBar;
        bar.Minimum = _minimum;
        bar.Maximum = _maximum;
        bar.PageSize = LargeChange;

        // Reflect the scrollbar position horizontally on an Rtl system.
        bar.Value = RightToLeft == RightToLeft.Yes ? ReflectPosition(_value) : _value;
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        _ntFocusTimer?.Stop();
        base.OnHandleDestroyed(e);
    }

    protected override void OnResize(EventArgs e)
    {
        if (_ntBar is not null)
        {
            _ntBar.Bounds = ClientRectangle;
        }

        base.OnResize(e);
    }

    protected override void OnClientSizeChanged(EventArgs e)
    {
        if (_ntBar is not null)
        {
            _ntBar.Bounds = ClientRectangle;
        }

        base.OnClientSizeChanged(e);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Painting
    // ---------------------------------------------------------------------------------------------------------

    protected override void OnPaintBackground(PaintEventArgs pevent)
    {
        // The native control painted itself entirely (WM_ERASEBKGND was ignored).
        NTScrollBar bar = NTBar;
        bar.Bounds = ClientRectangle;
        bar.Enabled = Enabled;
        bar.Paint(pevent.Graphics);

        if (Focused && _ntFocusBlink && bar.ThumbBounds is { IsEmpty: false } thumb)
        {
            // A focused native scroll bar blinks its thumb at the caret blink rate.
            Rectangle inner = bar.Vertical ? Rectangle.Inflate(thumb, -1, 0) : Rectangle.Inflate(thumb, 0, -1);
            pevent.Graphics.FillRectangle(NTThemeBrushes.Brush(NTTheme.Resolve(SystemColors.ControlDarkDark)), inner);
        }
    }

    protected override void OnGotFocus(EventArgs e)
    {
        _ntFocusBlink = true;
        _ntFocusTimer ??= new NTTimer(() =>
        {
            _ntFocusBlink = !_ntFocusBlink;
            Invalidate();
        });

        int blink = SystemInformation.CaretBlinkTime;
        if (blink > 0)
        {
            _ntFocusTimer.Interval = blink;
            _ntFocusTimer.Start();
        }

        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        _ntFocusTimer?.Stop();
        _ntFocusBlink = false;
        Invalidate();
        base.OnLostFocus(e);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Mouse
    // ---------------------------------------------------------------------------------------------------------

    internal override void NTOnMouseDown(Point location, MouseButtons button, int clicks)
    {
        // The native scroll bar only takes the focus when it is a tab stop.
        bool selectable = GetStyle(ControlStyles.Selectable);
        if (!TabStop)
        {
            SetStyle(ControlStyles.Selectable, false);
        }

        try
        {
            base.NTOnMouseDown(location, button, clicks);
        }
        finally
        {
            SetStyle(ControlStyles.Selectable, selectable);
        }

        if (Enabled && !IsDisposed)
        {
            NTBar.OnMouseDown(location, button);
        }
    }

    internal override void NTOnMouseMove(Point location)
    {
        if (Enabled)
        {
            NTBar.OnMouseMove(location);
        }

        base.NTOnMouseMove(location);
    }

    internal override void NTOnMouseUp(Point location, MouseButtons button)
    {
        _ntBar?.OnMouseUp(location, button);
        base.NTOnMouseUp(location, button);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _ntBar?.OnMouseLeave();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture && _ntBar is { IsTracking: true } bar)
        {
            bar.Cancel();
        }

        base.OnMouseCaptureChanged(e);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Keyboard (what the native control did on WM_KEYDOWN/WM_KEYUP)
    // ---------------------------------------------------------------------------------------------------------

    internal override NTDialogCodes NTDialogCode => NTDialogCodes.WantArrows;

    private static ScrollEventType? NTKeyToScroll(Keys key) => key switch
    {
        Keys.Up or Keys.Left => ScrollEventType.SmallDecrement,
        Keys.Down or Keys.Right => ScrollEventType.SmallIncrement,
        Keys.PageUp => ScrollEventType.LargeDecrement,
        Keys.PageDown => ScrollEventType.LargeIncrement,
        Keys.Home => ScrollEventType.First,
        Keys.End => ScrollEventType.Last,
        _ => null,
    };

    internal override void NTDefaultKeyDown(KeyEventArgs e)
    {
        if (Enabled && e.Modifiers == Keys.None && NTKeyToScroll(e.KeyCode) is { } type && NTBar.IsActive)
        {
            DoScroll(type);
            e.Handled = true;
            return;
        }

        base.NTDefaultKeyDown(e);
    }

    internal override void NTDefaultKeyUp(KeyEventArgs e)
    {
        if (Enabled && e.Modifiers == Keys.None && NTKeyToScroll(e.KeyCode) is not null && NTBar.IsActive)
        {
            DoScroll(ScrollEventType.EndScroll);
            e.Handled = true;
            return;
        }

        base.NTDefaultKeyUp(e);
    }
}
