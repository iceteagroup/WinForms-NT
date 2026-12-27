// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Windows.Forms.VisualStyles;
using System.Drawing;

namespace System.Windows.Forms;

// The view of the Timeline: the layout and look of wisej.web.Timeline.js / Timeline.mixin.theme, painted with SDM.
// Hosted content controls are real child controls placed in their rows.
public partial class Timeline
{
    private const int TimeWidth = 64;
    private const int LaneWidth = 20;
    private const int RowGap = 10;

    private sealed class RowView
    {
        public required TimelineItem Item { get; init; }

        public string? Heading { get; init; }

        public Rectangle HeadingBounds { get; set; }

        public string Time { get; init; } = "";

        public Rectangle TimeBounds { get; set; }

        public Rectangle Lane { get; set; }

        public Rectangle Header { get; set; }

        public Rectangle Title { get; set; }

        public Rectangle Description { get; set; }

        public Rectangle Content { get; set; }

        public bool Before { get; init; }

        public bool After { get; init; }

        public Rectangle Row { get; set; }
    }

    private static readonly object s_loadMoreKey = new();

    private WorkflowParts _parts = null!;
    private WorkflowScrollBar _scrollBar = null!;
    private readonly List<RowView> _rows = [];
    private Rectangle _loadMore;
    private bool _layoutValid;
    private bool _inLayout;
    private bool _positioning;

    private void InitializeView()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw
            | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint, true);
        _parts = new WorkflowParts(this);
        _scrollBar = new WorkflowScrollBar(this);
        _scrollBar.ValueChanged += () =>
        {
            _parts.ScrollOffset = _scrollBar.Value;
            PositionContent();
        };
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
    // Colors (Timeline.mixin.theme)
    // ---------------------------------------------------------------------------------------------------------

    private static Color ConnectorColor => WorkflowDraw.C("Timeline.Connector", "#E0E4EE", "#3B4256");

    private static Color TimeColor => WorkflowDraw.C("Timeline.Time", "#8190AC", "#8D99B3");

    private static Color DetailColor => WorkflowDraw.C("Timeline.Detail", "#61718E", "#A3AEC4");

    private static Color TitleColor => ModernTheme.Get("Timeline.Title", ModernTheme.System(KnownColor.WindowText), ModernTheme.System(KnownColor.WindowText));

    internal static Color ToneColor(TimelineTone tone) => tone switch
    {
        TimelineTone.Neutral => WorkflowDraw.C("Timeline.Neutral", "#94A3B8", "#94A3B8"),
        TimelineTone.Success => WorkflowDraw.C("Timeline.Success", "#00AA60", "#10B981"),
        TimelineTone.Warning => WorkflowDraw.C("Timeline.Warning", "#F59A23", "#FBBF24"),
        TimelineTone.Danger => WorkflowDraw.C("Timeline.Danger", "#EF3340", "#EF4444"),
        _ => WorkflowDraw.C("Timeline.Primary", "#4F46E5", "#6366F1"),
    };

    private static Color FocusColor => WorkflowDraw.C("Timeline.Primary", "#4F46E5", "#6366F1");

    // ---------------------------------------------------------------------------------------------------------
    // Layout
    // ---------------------------------------------------------------------------------------------------------

    private void EnsureLayout()
    {
        if (_layoutValid || _inLayout || IsDisposed)
        {
            return;
        }

        _inLayout = true;
        try
        {
            int height = LayoutRows(ClientSize.Width);
            if (_scrollBar.SetContentHeight(height))
            {
                height = LayoutRows(ClientSize.Width);
                _scrollBar.SetContentHeight(height);
            }

            _parts.ScrollOffset = _scrollBar.Value;
            _layoutValid = true;
            PositionContent();
        }
        finally
        {
            _inLayout = false;
        }
    }

    private int LayoutRows(int width)
    {
        _rows.Clear();
        _parts.Clear();
        Font font = Font;
        bool rtl = RightToLeft == RightToLeft.Yes;
        bool grouping = Grouping == TimelineGrouping.ByDay;
        TimelineItem[] items = Items.Take(MaxItems).ToArray();
        int y = 0;
        for (int i = 0; i < items.Length; i++)
        {
            TimelineItem item = items[i];
            string day = item.Time?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";
            bool heading = grouping && (i == 0 || DayOf(items[i - 1]) != day);
            RowView row = new()
            {
                Item = item,
                Heading = heading ? item.Time?.ToString("D", CultureInfo.CurrentCulture) ?? "—" : null,
                Time = item.Time?.ToString(TimeFormat, CultureInfo.CurrentCulture) ?? "",
                Before = i > 0 && (!grouping || DayOf(items[i - 1]) == day),
                After = i < items.Length - 1 && (!grouping || DayOf(items[i + 1]) == day),
            };

            if (heading)
            {
                int h = WorkflowDraw.Measure(row.Heading, font, width).Height;
                row.HeadingBounds = Mirror(new Rectangle(0, y + 10, width, h), width, rtl);
                y += 10 + h + 12;
            }

            int x = 0;
            int top = y;
            bool timeColumn = TimePosition == TimelineTimePosition.Left;
            if (timeColumn)
            {
                int h = WorkflowDraw.Measure(row.Time, font, TimeWidth).Height;
                row.TimeBounds = Mirror(new Rectangle(x, top, TimeWidth, h), width, rtl);
                x += TimeWidth + RowGap;
            }

            row.Lane = Mirror(new Rectangle(x, top, LaneWidth, 0), width, rtl);
            x += LaneWidth + RowGap;
            int bodyWidth = Math.Max(1, width - x);
            int by = top;

            // Header: (inline time) title, description; VBox(2) with a 1 pixel focus border.
            int hy = by + 1;
            if (TimePosition == TimelineTimePosition.Inline && row.Time.Length > 0)
            {
                int h = WorkflowDraw.Measure(row.Time, font, bodyWidth - 2).Height;
                row.TimeBounds = Mirror(new Rectangle(x + 1, hy, bodyWidth - 2, h), width, rtl);
                hy += h + 2;
            }

            Font titleFont = TitleFont;
            int titleHeight = WorkflowDraw.Measure(item.Title, titleFont, bodyWidth - 2).Height;
            row.Title = Mirror(new Rectangle(x + 1, hy, bodyWidth - 2, titleHeight), width, rtl);
            hy += titleHeight;
            if (item.Description.Length > 0)
            {
                int h = WorkflowDraw.Measure(item.Description, font, bodyWidth - 2).Height;
                row.Description = Mirror(new Rectangle(x + 1, hy + 2, bodyWidth - 2, h), width, rtl);
                hy += 2 + h;
            }

            row.Header = Mirror(new Rectangle(x, by, bodyWidth, hy + 1 - by), width, rtl);
            by = hy + 1;
            if (item.Content is { IsDisposed: false } content)
            {
                // Content keeps its width unless it is anchored left and right (or docked), like a stretched web widget.
                bool stretch = content.Dock != DockStyle.None || (content.Anchor & (AnchorStyles.Left | AnchorStyles.Right)) == (AnchorStyles.Left | AnchorStyles.Right);
                row.Content = Mirror(new Rectangle(x, by + 6, stretch ? bodyWidth : Math.Min(bodyWidth, content.Width), content.Height), width, rtl);
                by += 6 + content.Height;
            }

            int bottom = Math.Max(by + 18, row.TimeBounds.IsEmpty ? 0 : row.TimeBounds.Bottom + 18);
            row.Lane = new Rectangle(row.Lane.X, top, LaneWidth, bottom - top);
            row.Row = new Rectangle(0, top, width, bottom - top);
            y = bottom;
            _rows.Add(row);
            TimelineItem target = item;
            _parts.Add(item, row.Header, () => ProcessItemClick(target), radius: 3);
        }

        _loadMore = Rectangle.Empty;
        if (HasMoreItems)
        {
            string text = ControlText.Get("TimelineDefaultLoadMoreText", LoadMoreText);
            Size size = WorkflowDraw.Measure(text, font);
            int w = Math.Min(width, size.Width + 24);
            _loadMore = new Rectangle((width - w) / 2, y + 8, w, Math.Max(26, size.Height + 10));
            y = _loadMore.Bottom + 8;
            _parts.Add(s_loadMoreKey, _loadMore, ProcessLoadMore, radius: 4);
        }

        _parts.Validate();
        return y;

        static string DayOf(TimelineItem item) => item.Time?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";
    }

    private Font TitleFont => Font;

    private static Rectangle Mirror(Rectangle r, int width, bool rtl) => rtl ? new Rectangle(width - r.Right, r.Y, r.Width, r.Height) : r;

    /// <summary>Places the hosted content controls in their rows (scrolled).</summary>
    private void PositionContent()
    {
        if (_positioning)
        {
            return;
        }

        _positioning = true;
        try
        {
            foreach (RowView row in _rows)
            {
                if (row.Item.Content is { IsDisposed: false } content && !row.Content.IsEmpty)
                {
                    Rectangle bounds = row.Content;
                    bounds.Y -= _scrollBar.Value;
                    content.Bounds = bounds;
                }
            }

            // Content beyond MaxItems (or of removed rows) is hidden.
            foreach (Control control in hosted)
            {
                bool shown = _rows.Exists(r => ReferenceEquals(r.Item.Content, control) && !r.Content.IsEmpty);
                if (!shown)
                {
                    control.Bounds = new Rectangle(-control.Width - 10, 0, control.Width, control.Height);
                }
            }
        }
        finally
        {
            _positioning = false;
        }
    }

    protected override void OnControlAdded(ControlEventArgs e)
    {
        e.Control!.Resize += OnContentResize;
        base.OnControlAdded(e);
        UpdateView();
    }

    protected override void OnControlRemoved(ControlEventArgs e)
    {
        e.Control!.Resize -= OnContentResize;
        base.OnControlRemoved(e);
        UpdateView();
    }

    private void OnContentResize(object? sender, EventArgs e)
    {
        if (!_positioning && !_inLayout)
        {
            UpdateView();
        }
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
        Font font = Font;
        foreach (RowView row in _rows)
        {
            if (row.Heading is not null)
            {
                WorkflowDraw.Text(g, row.Heading, font, row.HeadingBounds, WorkflowDraw.Fade(DetailColor, enabled), WorkflowDraw.Wrap);
            }

            if (TimePosition != TimelineTimePosition.Hidden && row.Time.Length > 0)
            {
                WorkflowDraw.Text(g, row.Time, font, row.TimeBounds, WorkflowDraw.Fade(TimeColor, enabled), WorkflowDraw.Wrap);
            }

            // Lane: connector (x 9, 2 wide), then the dot (10x10 at 5,3) or the icon (16x16 at 2,0).
            Rectangle lane = row.Lane;
            if (ShowConnector && (row.Before || row.After))
            {
                int top = row.Before ? lane.Top : lane.Top + 8;
                int bottom = row.After ? lane.Bottom : lane.Top + 16;
                using SolidBrush connector = new(WorkflowDraw.Fade(ConnectorColor, enabled));
                g.FillRectangle(connector, lane.X + 9, top, 2, bottom - top);
            }

            Color tone = WorkflowDraw.Fade(ToneColor(row.Item.Tone), enabled);
            if (WorkflowDraw.Icon(row.Item.Icon) is { } image)
            {
                WorkflowDraw.DrawImage(g, image, new RectangleF(lane.X + 2, lane.Y, 16, 16));
            }
            else
            {
                // A ring of the background color separates the dot from the connector.
                WorkflowDraw.Circle(g, NTTheme.Resolve(BackColor), new RectangleF(lane.X + 3, lane.Y + 1, 14, 14));
                WorkflowDraw.Circle(g, tone, new RectangleF(lane.X + 5, lane.Y + 3, 10, 10));
            }

            if (_parts.IsHot(row.Item))
            {
                WorkflowDraw.Fill(g, WorkflowDraw.Alpha(FocusColor, _parts.IsPressed(row.Item) ? 0.12f : 0.06f), row.Header, 3);
            }

            WorkflowDraw.Text(g, row.Item.Title, TitleFont, row.Title, WorkflowDraw.Fade(TitleColor, enabled), WorkflowDraw.Wrap);
            WorkflowDraw.Text(g, row.Item.Description, font, row.Description, WorkflowDraw.Fade(DetailColor, enabled), WorkflowDraw.Wrap);
            if (_parts.IsFocused(row.Item) && ShowFocusCues)
            {
                WorkflowDraw.Stroke(g, FocusColor, row.Header, 3, 1);
            }
        }

        if (!_loadMore.IsEmpty)
        {
            PushButtonState state = !enabled ? PushButtonState.Disabled
                : _parts.IsPressed(s_loadMoreKey) ? PushButtonState.Pressed
                : _parts.IsHot(s_loadMoreKey) ? PushButtonState.Hot : PushButtonState.Normal;
            ButtonRenderer.DrawButton(g, _loadMore, ControlText.Get("TimelineDefaultLoadMoreText", LoadMoreText), font, _parts.IsFocused(s_loadMoreKey) && ShowFocusCues, state);
        }

        g.Restore(saved);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Input
    // ---------------------------------------------------------------------------------------------------------

    protected override void OnLayout(LayoutEventArgs levent)
    {
        if (!_positioning)
        {
            _layoutValid = false;
            EnsureLayout();
        }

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

    /// <summary>The header bounds of a displayed item in client coordinates (tests, accessibility).</summary>
    internal Rectangle GetItemBounds(int index)
    {
        EnsureLayout();
        Rectangle r = _rows[index].Header;
        r.Y -= _scrollBar.Value;
        return r;
    }

    /// <summary>The bounds of the "Load more" button in client coordinates, empty when hidden.</summary>
    internal Rectangle GetLoadMoreBounds()
    {
        EnsureLayout();
        Rectangle r = _loadMore;
        if (!r.IsEmpty)
        {
            r.Y -= _scrollBar.Value;
        }

        return r;
    }
}
