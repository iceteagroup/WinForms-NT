// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// The view of the Stepper: the layout and look of wisej.web.Stepper.js / Stepper.mixin.theme, painted with SDM.
public partial class Stepper
{
    private const int MarkerSize = 26;
    private const int HeaderInset = 4; // 3 pixels of padding + the 1 pixel focus border
    private const int Gap = 8;

    private sealed class StepView
    {
        public required Step Step { get; init; }

        public int Index { get; init; }

        public StepState State { get; init; }

        public bool Clickable { get; init; }

        public bool Last { get; init; }

        public bool Numbers { get; init; }

        public Rectangle Item { get; set; }

        public Rectangle Header { get; set; }

        public Rectangle Bar { get; set; }

        public Rectangle Marker { get; set; }

        public Rectangle Title { get; set; }

        public Rectangle Description { get; set; }

        public Rectangle Connector { get; set; }

        /// <summary>
        ///  Horizontal steps: the title and the description are one line each, clipped with an ellipsis when the step
        ///  is narrow (wisej.web.Stepper: white-space nowrap, text-overflow ellipsis) instead of wrapping mid-word.
        /// </summary>
        public bool SingleLine { get; set; }
    }

    private WorkflowParts _parts = null!;
    private WorkflowScrollBar _scrollBar = null!;
    private readonly List<StepView> _views = [];
    private bool _layoutValid;
    private bool _inLayout;

    private void InitializeView()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw
            | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint, true);
        _parts = new WorkflowParts(this);
        _scrollBar = new WorkflowScrollBar(this);
        _scrollBar.ValueChanged += () => _parts.ScrollOffset = _scrollBar.Value;
        _parts.FocusChanged += part => _scrollBar.EnsureVisible(part.Bounds);
        Disposed += (s, e) => _parts.Dispose();
    }

    /// <summary>The Wisej "Update()" (send the state to the browser): lay out and repaint.</summary>
    private void UpdateView()
    {
        _layoutValid = false;
        Invalidate();
    }

    // ---------------------------------------------------------------------------------------------------------
    // Colors (Stepper.mixin.theme)
    // ---------------------------------------------------------------------------------------------------------

    internal static Color PrimaryColor => WorkflowDraw.C("Stepper.Primary", "#4F46E5", "#6366F1");

    internal static Color SuccessColor => WorkflowDraw.C("Stepper.Success", "#00AE60", "#10B981");

    internal static Color ErrorColor => WorkflowDraw.C("Stepper.Error", "#EF3340", "#EF4444");

    internal static Color MutedColor => WorkflowDraw.C("Stepper.Muted", "#8996AE", "#94A3B8");

    internal static Color TrackColor => WorkflowDraw.C("Stepper.Track", "#DFE4ED", "#3B4256");

    internal static Color TextColor => WorkflowDraw.C("Stepper.Text", "#14213A", "#E5E9F2");

    private static Color StateColor(StepState state) => state switch
    {
        StepState.Active => PrimaryColor,
        StepState.Completed => SuccessColor,
        StepState.Error => ErrorColor,
        _ => TrackColor,
    };

    // ---------------------------------------------------------------------------------------------------------
    // Layout
    // ---------------------------------------------------------------------------------------------------------

    private void EnsureLayout()
    {
        if (_layoutValid || _inLayout)
        {
            return;
        }

        _inLayout = true;
        try
        {
            int height = LayoutSteps(ClientSize.Width);
            if (_scrollBar.SetContentHeight(height))
            {
                height = LayoutSteps(ClientSize.Width);
                _scrollBar.SetContentHeight(height);
            }

            _parts.ScrollOffset = _scrollBar.Value;
            _layoutValid = true;
        }
        finally
        {
            _inLayout = false;
        }
    }

    /// <summary>Lays out the steps in <paramref name="width"/> pixels; returns the content height.</summary>
    private int LayoutSteps(int width)
    {
        _views.Clear();
        _parts.Clear();
        Font font = Font;
        bool bars = Appearance == StepperAppearance.Bars;
        bool vertical = Orientation == Orientation.Vertical;
        bool rtl = RightToLeft == RightToLeft.Yes;
        int count = Steps.Count;
        for (int i = 0; i < count; i++)
        {
            Step step = Steps[i];
            _views.Add(new StepView
            {
                Step = step,
                Index = i,
                State = i == ActiveIndex ? StepState.Active : step.State,
                Clickable = AllowStepClick && CanNavigate(i),
                Last = i == count - 1,
                Numbers = Appearance == StepperAppearance.Numbers,
            });
        }

        int contentHeight = 0;
        if (vertical)
        {
            int y = 0;
            foreach (StepView view in _views)
            {
                int itemTop = y;
                int headerHeight = LayoutHeader(view, new Rectangle(0, y, width, 0), font, bars, rtl, horizontalConnector: false, singleLine: false);
                y += headerHeight;
                if (!bars && !view.Last)
                {
                    int x = rtl ? width - 16 - 2 : 16;
                    view.Connector = new Rectangle(x, y + 4, 2, 20);
                    y += 4 + 20;
                }

                view.Item = new Rectangle(0, itemTop, width, y - itemTop);
                y += 4;
            }

            contentHeight = Math.Max(0, y - 4);
        }
        else
        {
            int itemWidth = count == 0 ? 0 : Math.Max(1, (width - Gap * (count - 1)) / count);
            for (int i = 0; i < count; i++)
            {
                StepView view = _views[i];
                int slot = rtl ? count - 1 - i : i;
                int x = slot * (itemWidth + Gap);
                int y = 0;
                if (bars)
                {
                    view.Bar = new Rectangle(x, 0, itemWidth, 4);
                    y = 4 + 6;
                }

                int headerHeight = LayoutHeader(view, new Rectangle(x, y, itemWidth, 0), font, bars, rtl, horizontalConnector: !bars && !view.Last, singleLine: true);
                view.Item = new Rectangle(x, 0, itemWidth, y + headerHeight);
                contentHeight = Math.Max(contentHeight, view.Item.Bottom);
            }
        }

        foreach (StepView view in _views)
        {
            int index = view.Index;
            _parts.Add(view.Step, view.Header, view.Clickable ? () => ProcessStepClick(index) : null, enabled: view.Clickable, radius: 3);
        }

        _parts.Validate();
        return contentHeight;
    }

    /// <summary>Lays out the header (marker, title, description, connector) at the top of <paramref name="bounds"/>.</summary>
    private static int LayoutHeader(StepView view, Rectangle bounds, Font font, bool bars, bool rtl, bool horizontalConnector, bool singleLine)
    {
        view.SingleLine = singleLine;
        Rectangle inner = new(bounds.X + HeaderInset, bounds.Y + HeaderInset, Math.Max(0, bounds.Width - HeaderInset * 2), 0);
        string title = view.Step.Text;
        string description = view.Step.Description;
        int titleHeight;
        int rowHeight;
        if (bars)
        {
            titleHeight = singleLine ? WorkflowDraw.Measure(title, font).Height : WorkflowDraw.Measure(title, font, inner.Width).Height;
            rowHeight = titleHeight;
            view.Title = new Rectangle(inner.X, inner.Y, inner.Width, titleHeight);
            view.Marker = Rectangle.Empty;
        }
        else
        {
            // Columns: marker | title | connector (flex). The description spans the title and connector columns.
            int measured = WorkflowDraw.Measure(title, font).Width + 1;
            int connectorReserve = horizontalConnector ? Gap + 16 : 0;
            if (singleLine && horizontalConnector && measured > inner.Width - MarkerSize - Gap - connectorReserve)
            {
                // Narrow step: the title gets the room, the connector keeps a short stub.
                connectorReserve = 4 + 8;
            }

            int available = Math.Max(0, inner.Width - MarkerSize - Gap - connectorReserve);
            int titleWidth = Math.Min(available, measured);
            titleHeight = singleLine ? WorkflowDraw.Measure(title, font).Height : WorkflowDraw.Measure(title, font, Math.Max(1, titleWidth)).Height;
            rowHeight = Math.Max(MarkerSize, titleHeight);
            int markerX = rtl ? inner.Right - MarkerSize : inner.X;
            view.Marker = new Rectangle(markerX, inner.Y, MarkerSize, MarkerSize);
            int titleX = rtl ? markerX - Gap - titleWidth : markerX + MarkerSize + Gap;
            view.Title = new Rectangle(titleX, inner.Y + (rowHeight - titleHeight) / 2, titleWidth, titleHeight);
            if (horizontalConnector)
            {
                int connectorGap = Math.Min(Gap, connectorReserve - 8);
                int start = rtl ? inner.X : view.Title.Right + connectorGap;
                int end = rtl ? view.Title.Left - connectorGap : inner.Right;
                view.Connector = new Rectangle(start, inner.Y + rowHeight / 2 - 1, Math.Max(0, end - start), 2);
            }
        }

        int height = rowHeight;
        if (!string.IsNullOrEmpty(description))
        {
            int descriptionX = bars ? inner.X : rtl ? inner.X : inner.X + MarkerSize + Gap;
            int descriptionWidth = bars ? inner.Width : Math.Max(1, inner.Width - MarkerSize - Gap);
            int descriptionHeight = singleLine ? WorkflowDraw.Measure(description, font).Height : WorkflowDraw.Measure(description, font, descriptionWidth).Height;
            view.Description = new Rectangle(descriptionX, inner.Y + rowHeight + 4, descriptionWidth, descriptionHeight);
            height += 4 + descriptionHeight;
        }

        view.Header = new Rectangle(bounds.X, bounds.Y, bounds.Width, height + HeaderInset * 2);
        return view.Header.Height;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Painting
    // ---------------------------------------------------------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        EnsureLayout();
        Graphics g = e.Graphics;
        WorkflowDraw.Prepare(g);
        Drawing.Drawing2D.GraphicsState saved = g.Save();
        g.TranslateTransform(0, -_scrollBar.Value);
        bool enabled = Enabled;
        bool bars = Appearance == StepperAppearance.Bars;
        Font font = Font;
        foreach (StepView view in _views)
        {
            Color state = StateColor(view.State);
            if (bars)
            {
                WorkflowDraw.Fill(g, WorkflowDraw.Fade(state, enabled), view.Bar, 2);
            }
            else
            {
                PaintMarker(g, view, enabled);
                if (!view.Connector.IsEmpty)
                {
                    WorkflowDraw.Fill(g, WorkflowDraw.Fade(state, enabled), view.Connector, 1);
                }
            }

            if (_parts.IsHot(view.Step) && view.Clickable)
            {
                WorkflowDraw.Fill(g, WorkflowDraw.Alpha(PrimaryColor, _parts.IsPressed(view.Step) ? 0.14f : 0.07f), view.Header, 3);
            }

            Color titleColor = view.State == StepState.Pending ? MutedColor : TextColor;
            TextFormatFlags titleFlags = view.SingleLine ? WorkflowDraw.SingleLine : WorkflowDraw.Wrap | TextFormatFlags.EndEllipsis;
            TextFormatFlags descriptionFlags = view.SingleLine ? WorkflowDraw.SingleLine & ~TextFormatFlags.VerticalCenter : WorkflowDraw.Wrap;
            WorkflowDraw.Text(g, view.Step.Text, font, view.Title, WorkflowDraw.Fade(titleColor, enabled), titleFlags);
            WorkflowDraw.Text(g, view.Step.Description, font, view.Description, WorkflowDraw.Fade(MutedColor, enabled), descriptionFlags);
            if (_parts.IsFocused(view.Step) && ShowFocusCues)
            {
                WorkflowDraw.Stroke(g, PrimaryColor, view.Header, 3, 1);
            }
        }

        g.Restore(saved);
    }

    private static void PaintMarker(Graphics g, StepView view, bool enabled)
    {
        RectangleF marker = view.Marker;
        Color fill = view.State switch
        {
            StepState.Active => PrimaryColor,
            StepState.Completed => SuccessColor,
            StepState.Error => ErrorColor,
            StepState.Skipped => TrackColor,
            _ => Color.Transparent,
        };
        Color border = view.State switch
        {
            StepState.Active => PrimaryColor,
            StepState.Completed => SuccessColor,
            StepState.Error => ErrorColor,
            _ => TrackColor,
        };
        Color text = view.State is StepState.Pending or StepState.Skipped ? MutedColor : Color.White;
        WorkflowDraw.Circle(g, WorkflowDraw.Fade(fill, enabled), marker);
        WorkflowDraw.Ring(g, WorkflowDraw.Fade(border, enabled), marker, 2);
        text = WorkflowDraw.Fade(text, enabled);
        RectangleF glyph = RectangleF.Inflate(marker, -6, -6);
        if (WorkflowDraw.Icon(view.Step.Icon) is { } image)
        {
            WorkflowDraw.DrawImage(g, image, RectangleF.Inflate(marker, -5, -5));
            return;
        }

        switch (view.State)
        {
            case StepState.Completed:
                WorkflowDraw.Check(g, text, glyph, 2);
                break;
            case StepState.Error:
                WorkflowDraw.Exclamation(g, text, glyph, 2);
                break;
            case StepState.Skipped:
                WorkflowDraw.Dash(g, text, glyph, 2);
                break;
            default:
                // Numbers: the 1-based index; Dots: an empty circle.
                if (view.Numbers)
                {
                    WorkflowDraw.Text(g, (view.Index + 1).ToString(Globalization.CultureInfo.CurrentCulture), WorkflowDraw.Font(12),
                        Rectangle.Round(marker), text, WorkflowDraw.SingleLine | TextFormatFlags.HorizontalCenter);
                }

                break;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Input
    // ---------------------------------------------------------------------------------------------------------

    protected override void OnLayout(LayoutEventArgs levent)
    {
        _layoutValid = false;
        base.OnLayout(levent);
    }

    protected override void OnResize(EventArgs e)
    {
        _layoutValid = false;
        base.OnResize(e);
        Invalidate();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        UpdateView();
        base.OnFontChanged(e);
    }

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        UpdateView();
        base.OnRightToLeftChanged(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        UpdateView();
        base.OnEnabledChanged(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        EnsureLayout();
        _parts.OnMouseMove(e);
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _parts.OnMouseLeave();
        _scrollBar.OnMouseLeave();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        EnsureLayout();
        _parts.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && _parts.HitTest(e.Location) is { Focusable: true } && CanFocus)
        {
            Focus();
        }

        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _parts.OnMouseUp(e);
        base.OnMouseUp(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (!_scrollBar.OnMouseWheel(e))
        {
            base.OnMouseWheel(e);
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture)
        {
            _scrollBar.OnCaptureLost();
        }

        base.OnMouseCaptureChanged(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        EnsureLayout();
        _parts.OnEnter((ModifierKeys & Keys.Shift) != 0);
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override bool IsInputKey(Keys keyData)
        => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        EnsureLayout();
        if (_parts.OnKeyDown(e.KeyData))
        {
            e.Handled = true;
        }

        base.OnKeyDown(e);
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        if ((keyData & (Keys.KeyCode | Keys.Control | Keys.Alt)) == Keys.Tab && Focused)
        {
            EnsureLayout();
            if (_parts.ProcessTab((keyData & Keys.Shift) == 0))
            {
                return true;
            }
        }

        return base.ProcessDialogKey(keyData);
    }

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

    /// <summary>The header bounds of a step in client coordinates (tests, accessibility).</summary>
    internal Rectangle GetStepBounds(int index)
    {
        EnsureLayout();
        Rectangle r = _views[index].Header;
        r.Y -= _scrollBar.Value;
        return r;
    }
}
