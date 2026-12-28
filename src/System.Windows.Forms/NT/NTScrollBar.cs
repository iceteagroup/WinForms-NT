// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;

namespace System.Windows.Forms;

/// <summary>
///  A managed scroll bar: geometry, painting and mouse interaction. It replaces both the window scroll bars
///  (WS_HSCROLL/WS_VSCROLL) and the native SCROLLBAR control. Like the native one, it does not change its own
///  position: it reports the user's request through <see cref="Scroll"/> (the WM_HSCROLL/WM_VSCROLL equivalent)
///  and the owner updates <see cref="Value"/>.
/// </summary>
/// <remarks>
///  With overlay scroll bars (<see cref="Application.ScrollBarMode"/>), a bar attached to a host control with
///  <see cref="AttachOverlay"/> keeps its state (range, page, position) but paints nothing in the non-client area: the
///  owner reserves no space (the scroll bar metrics are 0) and <see cref="NTPainter"/> draws a thin indicator over the
///  host's client area, above its children (<see cref="PaintOverlay"/>), while the position changes and when the host
///  is first shown or resized; it then fades out. Unattached bars (the HScrollBar/VScrollBar controls) stay classic.
/// </remarks>
internal sealed partial class NTScrollBar
{
    private enum Part
    {
        None,
        DecrementArrow,
        DecrementTrack,
        Thumb,
        IncrementTrack,
        IncrementArrow,
    }

    private readonly Action<Rectangle> _invalidate;
    private Part _hot;
    private Part _pressed;
    private int _dragOffset;
    private int _trackPosition;
    private NTTimer? _repeatTimer;
    private Point _lastMouse;
    private int _minimum;
    private int _maximum = 100;
    private int _pageSize = 10;
    private int _value;
    private bool _enabled = true;
    private Rectangle _bounds;
    private bool _hover;

    internal NTScrollBar(bool vertical, Action<Rectangle> invalidate)
    {
        Vertical = vertical;
        _invalidate = invalidate;
    }

    /// <summary>The user scrolled: (type, position). Position is the track position for thumb events.</summary>
    internal event Action<ScrollEventType, int>? Scroll;

    internal bool Vertical { get; }

    /// <summary>The bounds in the owner's coordinates (set by the owner at layout).</summary>
    internal Rectangle Bounds
    {
        get => _bounds;
        set
        {
            if (_bounds != value)
            {
                _bounds = value;
                Invalidate();
            }
        }
    }

    internal int Minimum
    {
        get => _minimum;
        set => Set(ref _minimum, value);
    }

    internal int Maximum
    {
        get => _maximum;
        set => Set(ref _maximum, value);
    }

    /// <summary>The page (visible part) size, in units of <see cref="Minimum"/>..<see cref="Maximum"/>; 0 for a fixed thumb.</summary>
    internal int PageSize
    {
        get => _pageSize;
        set => Set(ref _pageSize, Math.Max(0, value));
    }

    internal int Value
    {
        get => _value;
        set
        {
            if (_value != value)
            {
                Set(ref _value, value);
                if (IsOverlay)
                {
                    ShowOverlay();
                }
            }
        }
    }

    internal bool Enabled
    {
        get => _enabled;
        set
        {
            if (_enabled != value)
            {
                _enabled = value;
                Invalidate();
            }
        }
    }

    /// <summary>The thumb position while it is dragged (GetScrollInfo SIF_TRACKPOS).</summary>
    internal int TrackPosition => _pressed == Part.Thumb ? _trackPosition : _value;

    internal bool IsTracking => _pressed != Part.None;

    /// <summary>The bounds of the thumb (empty when the bar cannot scroll).</summary>
    internal Rectangle ThumbBounds => GetRectangle(Part.Thumb);

    /// <summary>Where the thumb of a bar that can be dragged runs, and where it is (not an overlay indicator's).</summary>
    internal bool NTTryGetDragParts(out Rectangle track, out Rectangle thumb)
    {
        (int start, int length) = TrackSpan;
        track = Rect(start, length);
        thumb = ThumbBounds;
        return IsActive && !IsOverlay && !thumb.IsEmpty && !_bounds.IsEmpty;
    }

    /// <summary>
    ///  The rectangle of a part, for the accessible objects of the scroll bar: 0 the decrement arrow, 1 the decrement
    ///  track, 2 the thumb, 3 the increment track, 4 the increment arrow.
    /// </summary>
    internal Rectangle GetPartBounds(int part) => part is >= 0 and <= 4 ? GetRectangle((Part)(part + 1)) : Rectangle.Empty;

    /// <summary>The largest value the position can take: Maximum - PageSize + 1.</summary>
    internal int MaxPosition => Math.Max(_minimum, _maximum - Math.Max(_pageSize - 1, 0));

    /// <summary>Whether the bar can scroll (the native bar disables itself when the page covers the range).</summary>
    internal bool IsActive => _enabled && _maximum > _minimum && (_pageSize == 0 || _pageSize <= _maximum - _minimum);

    private void Set(ref int field, int value)
    {
        if (field != value)
        {
            field = value;
            Invalidate();
        }
    }

    private void Invalidate()
    {
        if (!_bounds.IsEmpty)
        {
            _invalidate(_bounds);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Geometry
    // ---------------------------------------------------------------------------------------------------------

    private int Length => Vertical ? _bounds.Height : _bounds.Width;

    private int Thickness => Vertical ? _bounds.Width : _bounds.Height;

    private int ArrowLength => Math.Min(Thickness, Length / 2);

    private (int Start, int Length) TrackSpan
    {
        get
        {
            int arrow = ArrowLength;
            return (arrow, Math.Max(0, Length - 2 * arrow));
        }
    }

    private (int Start, int Length) ThumbSpan
    {
        get
        {
            (int trackStart, int trackLength) = TrackSpan;
            int range = _maximum - _minimum + 1;
            int minThumb = Math.Max(8, Thickness / 2);
            if (!IsActive || trackLength < minThumb)
            {
                return (0, 0);
            }

            int thumb = _pageSize == 0 ? Thickness : (int)Math.Max(minThumb, (long)trackLength * _pageSize / Math.Max(1, range));
            thumb = Math.Min(thumb, trackLength);
            int positions = MaxPosition - _minimum;
            int value = _pressed == Part.Thumb ? _trackPosition : _value;
            int offset = positions <= 0 ? 0 : (int)((long)(trackLength - thumb) * (Math.Clamp(value, _minimum, MaxPosition) - _minimum) / positions);
            return (trackStart + offset, thumb);
        }
    }

    private Rectangle Rect(int start, int length)
        => Vertical
            ? new Rectangle(_bounds.X, _bounds.Y + start, _bounds.Width, length)
            : new Rectangle(_bounds.X + start, _bounds.Y, length, _bounds.Height);

    private Rectangle GetRectangle(Part part)
    {
        (int trackStart, int trackLength) = TrackSpan;
        (int thumbStart, int thumbLength) = ThumbSpan;
        return part switch
        {
            Part.DecrementArrow => Rect(0, ArrowLength),
            Part.IncrementArrow => Rect(Length - ArrowLength, ArrowLength),
            Part.Thumb => thumbLength == 0 ? Rectangle.Empty : Rect(thumbStart, thumbLength),
            Part.DecrementTrack => thumbLength == 0 ? Rect(trackStart, trackLength) : Rect(trackStart, thumbStart - trackStart),
            Part.IncrementTrack => thumbLength == 0 ? Rectangle.Empty : Rect(thumbStart + thumbLength, trackStart + trackLength - thumbStart - thumbLength),
            _ => Rectangle.Empty,
        };
    }

    private Part HitTest(Point p)
    {
        if (!_bounds.Contains(p))
        {
            return Part.None;
        }

        foreach (Part part in (ReadOnlySpan<Part>)[Part.DecrementArrow, Part.IncrementArrow, Part.Thumb, Part.DecrementTrack, Part.IncrementTrack])
        {
            if (GetRectangle(part).Contains(p))
            {
                return part;
            }
        }

        return Part.None;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Mouse
    // ---------------------------------------------------------------------------------------------------------

    internal void OnMouseMove(Point p)
    {
        _lastMouse = p;
        if (_pressed == Part.Thumb)
        {
            (int trackStart, int trackLength) = TrackSpan;
            (_, int thumbLength) = ThumbSpan;
            int along = (Vertical ? p.Y - _bounds.Y : p.X - _bounds.X) - _dragOffset - trackStart;
            int span = trackLength - thumbLength;
            int positions = MaxPosition - _minimum;
            int position = span <= 0 ? _minimum : _minimum + (int)Math.Round((double)Math.Clamp(along, 0, span) * positions / span);

            // Windows snaps the thumb back when the mouse goes too far away from the bar (8 thicknesses across it,
            // 2 along it).
            Rectangle snapArea = Rectangle.Inflate(_bounds, Vertical ? 8 * Thickness : 2 * Thickness, Vertical ? 2 * Thickness : 8 * Thickness);
            if (!snapArea.Contains(p))
            {
                position = _value;
            }

            if (position != _trackPosition)
            {
                _trackPosition = position;
                Invalidate();
                Scroll?.Invoke(ScrollEventType.ThumbTrack, position);
            }

            return;
        }

        Part hot = _enabled ? HitTest(p) : Part.None;
        bool hover = _enabled && _bounds.Contains(p);
        if (hot != _hot || hover != _hover)
        {
            _hot = hot;
            _hover = hover;
            Invalidate();
        }
    }

    internal void OnMouseLeave()
    {
        if (_hot != Part.None || _hover)
        {
            _hot = Part.None;
            _hover = false;
            Invalidate();
        }
    }

    /// <summary>Whether the Windows 11 (Fluent) bar is expanded: the mouse is over it or it is being used.</summary>
    internal bool IsExpanded => _hover || _pressed != Part.None;

    /// <summary>Whether the theme draws Windows 11 (Fluent) scroll bars (metric "ScrollBar.Fluent").</summary>
    internal static bool IsFluent => NTTheme.GetMetric("ScrollBar.Fluent", 0) != 0;

    internal void OnMouseDown(Point p, MouseButtons button)
    {
        if (button != MouseButtons.Left || !IsActive)
        {
            return;
        }

        _lastMouse = p;
        Part part = HitTest(p);
        if (part == Part.None)
        {
            return;
        }

        // The thumb is where the position puts it now: the track position of an earlier drag is stale (the position
        // changed since by the wheel, the arrows, the keyboard or code). ThumbSpan reads the track position while the
        // thumb is pressed, so it is reset before the press is recorded; otherwise the offset of the mouse in the thumb
        // was measured from the thumb of the last drag and the thumb jumped there at the first move.
        _trackPosition = _value;
        if (part == Part.Thumb)
        {
            (int thumbStart, _) = ThumbSpan;
            _dragOffset = (Vertical ? p.Y - _bounds.Y : p.X - _bounds.X) - thumbStart;
        }

        _pressed = part;
        Invalidate();
        if (part == Part.Thumb)
        {
            return;
        }

        Step();
        _repeatTimer ??= new NTTimer(OnRepeat);
        _repeatTimer.Interval = 250 + NTPlatform.Current.Metrics.KeyboardDelay * 250 / 4;
        _repeatTimer.Start();
    }

    internal void OnMouseUp(Point p, MouseButtons button)
    {
        if (button != MouseButtons.Left || _pressed == Part.None)
        {
            return;
        }

        _repeatTimer?.Stop();
        Part pressed = _pressed;
        _pressed = Part.None;
        Invalidate();
        if (pressed == Part.Thumb)
        {
            Scroll?.Invoke(ScrollEventType.ThumbPosition, _trackPosition);
        }

        Scroll?.Invoke(ScrollEventType.EndScroll, _value);
        OnMouseMove(p);
    }

    /// <summary>
    ///  Requests a scroll as a click on an arrow or on the track would (<paramref name="type"/>: a line or a page), then
    ///  ends it: used by accessibility clients (UI Automation's Scroll pattern, TalkBack's scroll actions).
    /// </summary>
    internal void NTRequest(ScrollEventType type)
    {
        if (!IsActive)
        {
            return;
        }

        Scroll?.Invoke(type, _value);
        Scroll?.Invoke(ScrollEventType.EndScroll, _value);
    }

    /// <summary>Stops a drag or auto-repeat (capture lost).</summary>
    internal void Cancel()
    {
        _repeatTimer?.Stop();
        if (_pressed != Part.None)
        {
            _pressed = Part.None;
            Invalidate();
            Scroll?.Invoke(ScrollEventType.EndScroll, _value);
        }
    }

    private void OnRepeat()
    {
        if (_repeatTimer is not null)
        {
            _repeatTimer.Interval = 50;
        }

        if (_pressed is Part.DecrementTrack or Part.IncrementTrack && HitTest(_lastMouse) != _pressed)
        {
            // Paging stops when the thumb reaches the mouse.
            return;
        }

        if (_pressed is Part.DecrementArrow or Part.IncrementArrow && HitTest(_lastMouse) != _pressed)
        {
            return;
        }

        Step();
    }

    private void Step()
    {
        switch (_pressed)
        {
            case Part.DecrementArrow:
                Scroll?.Invoke(ScrollEventType.SmallDecrement, _value);
                break;
            case Part.IncrementArrow:
                Scroll?.Invoke(ScrollEventType.SmallIncrement, _value);
                break;
            case Part.DecrementTrack:
                Scroll?.Invoke(ScrollEventType.LargeDecrement, _value);
                break;
            case Part.IncrementTrack:
                Scroll?.Invoke(ScrollEventType.LargeIncrement, _value);
                break;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Painting
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Paints the scroll bar with the SCROLLBAR parts of the current theme (see <see cref="NTVisualStyles"/>):
    ///  the look is defined by the theme data (Windows 10 by default).
    /// </summary>
    internal void Paint(Graphics g)
    {
        if (_bounds.IsEmpty || IsOverlay)
        {
            return;
        }

        if (IsFluent)
        {
            PaintFluent(g);
            return;
        }

        const string ScrollBarClass = "SCROLLBAR";
        bool active = IsActive;

        // Tracks: 4/5 horizontal lower/upper, 6/7 vertical lower/upper; states normal, hot, pressed, disabled.
        foreach (Part track in (ReadOnlySpan<Part>)[Part.DecrementTrack, Part.IncrementTrack])
        {
            Rectangle r = GetRectangle(track);
            if (r.IsEmpty)
            {
                continue;
            }

            int part = (Vertical ? 6 : 4) + (track == Part.IncrementTrack ? 1 : 0);
            NTVisualStyles.DrawBackground(g, ScrollBarClass, part, StateOf(track, active), r);
        }

        if (!active)
        {
            // An inactive bar shows no thumb: the track covers the whole span.
            (int trackStart, int trackLength) = TrackSpan;
            NTVisualStyles.DrawBackground(g, ScrollBarClass, Vertical ? 6 : 4, 4, Rect(trackStart, trackLength));
        }

        PaintArrow(g, Part.DecrementArrow, active);
        PaintArrow(g, Part.IncrementArrow, active);

        Rectangle thumb = GetRectangle(Part.Thumb);
        if (active && !thumb.IsEmpty)
        {
            // The track under the thumb first: themes may draw a thumb smaller than its rectangle (inset).
            NTVisualStyles.DrawBackground(g, ScrollBarClass, Vertical ? 6 : 4, 1, thumb);

            // 2 horizontal thumb, 3 vertical thumb.
            NTVisualStyles.DrawBackground(g, ScrollBarClass, Vertical ? 3 : 2, StateOf(Part.Thumb, active), thumb);
        }
    }

    /// <summary>
    ///  The Windows 11 scroll bar (WinUI ScrollBar, the Fluent bars of Windows 11 applications) in the space of the classic
    ///  one (the layout keeps SystemInformation.VerticalScrollBarWidth): collapsed, a thin rounded line
    ///  ("ScrollBar.FluentCollapsedThickness", 2) on the track color, without arrows; while the mouse is over the bar or
    ///  it is used, a wider rounded thumb ("ScrollBar.FluentThickness", 6) and small filled arrows. The geometry (thumb
    ///  position and size, arrow areas, hit testing) is the classic one, so nothing moves when the bar expands. Palette
    ///  names ScrollBar.Fluent.*.
    /// </summary>
    private void PaintFluent(Graphics g)
    {
        bool active = IsActive;
        bool expanded = IsExpanded && active;
        NTPixelGrid grid = NTPixelGrid.Of(g);
        RectangleF bounds = grid.Snap(_bounds);
        using (SolidBrush track = new(NTTheme.Current.GetColor(expanded ? "ScrollBar.Fluent.Track" : "ScrollBar.Fluent.TrackCollapsed", NTTheme.Get("ScrollBar.Track"))))
        {
            g.FillRectangle(track, bounds);
        }

        if (expanded)
        {
            foreach (Part arrow in (ReadOnlySpan<Part>)[Part.DecrementArrow, Part.IncrementArrow])
            {
                Rectangle r = GetRectangle(arrow);
                if (r.IsEmpty)
                {
                    continue;
                }

                string color = _pressed == arrow ? "ScrollBar.Fluent.ArrowPressed" : _hot == arrow ? "ScrollBar.Fluent.ArrowHot" : "ScrollBar.Fluent.Arrow";
                ArrowDirection direction = Vertical ? (arrow == Part.DecrementArrow ? ArrowDirection.Up : ArrowDirection.Down)
                    : (arrow == Part.DecrementArrow ? ArrowDirection.Left : ArrowDirection.Right);
                DrawArrowGlyph(g, Rectangle.Inflate(r, -2, -2), direction, NTTheme.Get(color));
            }
        }

        Rectangle thumb = GetRectangle(Part.Thumb);
        if (!active || thumb.IsEmpty)
        {
            return;
        }

        // Across: centered (whole device pixels); along: 2 pixels shorter at each end, fully rounded.
        float thickness = expanded ? NTTheme.GetMetric("ScrollBar.FluentThickness", 6) : NTTheme.GetMetric("ScrollBar.FluentCollapsedThickness", 2);
        float across = grid.Length(Math.Max(1, NTPixelGrid.Round(thickness * grid.Scale)));
        RectangleF t = grid.Snap(thumb);
        RectangleF shape = Vertical
            ? new RectangleF(grid.SnapX(t.X + (t.Width - across) / 2), t.Y + 2, across, Math.Max(across, t.Height - 4))
            : new RectangleF(t.X + 2, grid.SnapY(t.Y + (t.Height - across) / 2), Math.Max(across, t.Width - 4), across);
        string thumbColor = _pressed == Part.Thumb ? "ScrollBar.Fluent.ThumbPressed" : _hot == Part.Thumb ? "ScrollBar.Fluent.ThumbHot" : "ScrollBar.Fluent.Thumb";
        SmoothingMode smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (SolidBrush brush = new(NTTheme.Get(thumbColor)))
        using (GraphicsPath path = NTThemePainter.CreateRoundedRectangle(shape, across / 2))
        {
            g.FillPath(brush, path);
        }

        g.SmoothingMode = smoothing;
    }

    /// <summary>
    ///  Paints the square between a control's two scroll bars in the color of their tracks: the Windows 11 bars have a
    ///  track color of their own, and a square in the classic one would stand out from them.
    /// </summary>
    internal static void PaintCorner(Graphics g, Rectangle corner)
    {
        if (!IsFluent)
        {
            g.FillRectangle(NTThemeBrushes.Brush(NTTheme.ScrollBarTrack), corner);
            return;
        }

        Color track = NTTheme.Current.GetColor("ScrollBar.Fluent.TrackCollapsed", NTTheme.ScrollBarTrack);
        g.FillRectangle(NTThemeBrushes.Brush(track), NTPixelGrid.Of(g).Snap(corner));
    }

    /// <summary>The theme state of a part: 1 normal, 2 hot, 3 pressed, 4 disabled.</summary>
    private int StateOf(Part part, bool active) => !active ? 4 : _pressed == part ? 3 : _hot == part ? 2 : 1;

    private void PaintArrow(Graphics g, Part part, bool active)
    {
        Rectangle r = GetRectangle(part);
        if (r.IsEmpty)
        {
            return;
        }

        // Arrow button states: up 1-4, down 5-8, left 9-12, right 13-16.
        int direction = Vertical ? (part == Part.DecrementArrow ? 0 : 1) : (part == Part.DecrementArrow ? 2 : 3);
        NTVisualStyles.DrawBackground(g, "SCROLLBAR", 1, direction * 4 + StateOf(part, active), r);
    }

    /// <summary>Draws the small filled triangle used by scroll bars, combo boxes and up-down buttons.</summary>
    internal static void DrawArrowGlyph(Graphics g, Rectangle r, ArrowDirection direction, Color color)
    {
        // In device pixels (NTPixelGrid): the apex on the middle of a pixel column/row and the base on a pixel
        // boundary, so that the arrow is symmetric and sharp at every scale.
        NTPixelGrid grid = NTPixelGrid.Of(g);
        float scale = grid.Scale;
        float size = Math.Max(2, NTPixelGrid.Round(Math.Max(2, Math.Min(r.Width, r.Height) / 4) * scale));
        float cx = MathF.Floor((grid.ToDeviceX(r.Left) + grid.ToDeviceX(r.Right)) / 2f + 0.001f);
        float cy = MathF.Floor((grid.ToDeviceY(r.Top) + grid.ToDeviceY(r.Bottom)) / 2f + 0.001f);
        float half = MathF.Floor(size / 2f);
        float tip = size - half + scale;
        PointF[] device = direction switch
        {
            ArrowDirection.Up => [new(cx - size, cy + half), new(cx + size, cy + half), new(cx, cy - tip)],
            ArrowDirection.Down => [new(cx - size, cy - half), new(cx + size, cy - half), new(cx, cy + tip)],
            ArrowDirection.Left => [new(cx + half, cy - size), new(cx + half, cy + size), new(cx - tip, cy)],
            _ => [new(cx - half, cy - size), new(cx - half, cy + size), new(cx + tip, cy)],
        };

        PointF[] points = [.. device.Select(p => grid.FromDevice(p.X, p.Y))];
        SmoothingMode smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.FillPolygon(NTThemeBrushes.Brush(color), points);
        g.SmoothingMode = smoothing;
    }
}
