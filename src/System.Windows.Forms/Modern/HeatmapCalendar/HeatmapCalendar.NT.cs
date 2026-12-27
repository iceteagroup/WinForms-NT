// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Drawing;

namespace System.Windows.Forms;

// Painting and input of HeatmapCalendar (wisej.web.HeatmapCalendar.js, HeatmapCalendar.mixin.theme): week columns of
// seven day rows (Monday first) with month and day labels, intensity bands relative to the largest value and a
// legend. Clicking a day raises CellClick, dragging selects a range (RangeSelected), hovering raises CellHover and
// shows the ToolTipFormat tip. Keyboard: arrows move the active day, Shift extends the range, Enter/Space click.
// When the calendar is wider than the control it scrolls horizontally (mouse wheel, keyboard follows the active day).
public partial class HeatmapCalendar
{
    private const int CellGap = 3;

    private int _hover = -1;
    private int _active;
    private int _anchor = -1;
    private int _end = -1;
    private bool _dragging;
    private bool _pointerFocus;
    private int _scrollX;
    private VisualToolTip? _toolTip;

    private void InitializeNT()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
        BackColor = Color.Transparent;
    }

    private void ResetInteraction()
    {
        _hover = -1;
        _anchor = _end = -1;
        _dragging = false;
        _active = Math.Min(_active, Math.Max(0, (values?.Length ?? 1) - 1));
        _toolTip?.Hide();
    }

    internal static Color ToneColor(MeterTone tone) => tone switch
    {
        MeterTone.Neutral => ModernTheme.Get("HeatmapCalendar.Neutral", "#94A3B8", "#8A96AB"),
        MeterTone.Primary => ModernTheme.Get("HeatmapCalendar.Primary", "#4F46E5", "#7C75FF"),
        MeterTone.Warning => ModernTheme.Get("HeatmapCalendar.Warning", "#F59A23", "#F5A83F"),
        MeterTone.Danger => ModernTheme.Get("HeatmapCalendar.Danger", "#EF3340", "#F25C6A"),
        _ => ModernTheme.Get("HeatmapCalendar.Success", "#00AE60", "#22C77F"),
    };

    /// <summary>The day-of-week offset of the first date (Monday = 0).</summary>
    private int Offset => ((int)startDate.DayOfWeek + 6) % 7;

    /// <summary>The layout of the calendar (wisej.web.HeatmapCalendar.js _geometry).</summary>
    internal readonly record struct Geometry(int Size, int Step, int Columns, int Left, int Top, int Width, int Height);

    internal Geometry GetGeometry()
    {
        int size = CellSize, step = size + CellGap;
        int columns = (int)Math.Ceiling((Offset + values.Length) / 7.0);
        int side = ShowDayLabels ? 38 : 4;
        bool rtl = RightToLeft == RightToLeft.Yes;
        int top = ShowMonthLabels ? 24 : 4;
        return new Geometry(size, step, columns, rtl ? 4 : side, top, Math.Max((Levels + 4) * step, side + columns * step + 4), top + step * 7 + size + 16);
    }

    /// <summary>The intensity band of a value (0 for none).</summary>
    internal int Level(double value, double maximum)
    {
        if (!(value > 0) || !(maximum > 0))
        {
            return 0;
        }

        return Math.Min(Levels - 1, Math.Max(1, (int)Math.Ceiling(value / maximum * (Levels - 1))));
    }

    /// <summary>The position of a day cell in calendar coordinates (before scrolling).</summary>
    internal Point CellPosition(int index, Geometry g)
    {
        int position = index + Offset, column = position / 7;
        if (RightToLeft == RightToLeft.Yes)
        {
            column = g.Columns - column - 1;
        }

        return new Point(g.Left + column * g.Step, g.Top + position % 7 * g.Step);
    }

    /// <summary>The day index under a client point, or -1.</summary>
    internal int HitIndex(Point client)
    {
        Geometry g = GetGeometry();
        int x = client.X + _scrollX - g.Left, y = client.Y - g.Top;
        if (x < 0 || y < 0 || x >= g.Columns * g.Step || y >= 7 * g.Step || x % g.Step >= g.Size || y % g.Step >= g.Size)
        {
            return -1;
        }

        int column = x / g.Step;
        if (RightToLeft == RightToLeft.Yes)
        {
            column = g.Columns - column - 1;
        }

        int index = column * 7 + y / g.Step - Offset;
        return index >= 0 && index < values.Length ? index : -1;
    }

    /// <summary>The client bounds of a day cell.</summary>
    internal Rectangle CellBounds(int index)
    {
        Geometry g = GetGeometry();
        Point p = CellPosition(index, g);
        return new Rectangle(p.X - _scrollX, p.Y, g.Size, g.Size);
    }

    internal string CellToolTip(int index) => VisualText.Format(ToolTipFormat, startDate.AddDays(index), values[index]);

    private int MaxScroll => Math.Max(0, GetGeometry().Width - ClientSize.Width);

    private void ScrollTo(int x)
    {
        x = Math.Clamp(x, 0, MaxScroll);
        if (x != _scrollX)
        {
            _scrollX = x;
            Invalidate();
        }
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        Geometry g = GetGeometry();
        return new Size(g.Width, g.Height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        _scrollX = Math.Clamp(_scrollX, 0, MaxScroll);
        VisualPaint.WithOpacity(e.Graphics, ClientSize, Enabled ? 1 : 0.5, PaintCalendar);
    }

    private void PaintCalendar(Graphics graphics)
    {
        VisualPaint.Smooth(graphics);
        Geometry g = GetGeometry();
        bool rtl = RightToLeft == RightToLeft.Yes;
        Color color = ToneColor(Tone);
        Color empty = ModernTheme.Get("HeatmapCalendar.Empty", "#E9EDF5", "#2C313C");
        Color label = ModernTheme.Get("HeatmapCalendar.Label", "#8390A8", "#8D99AE");
        Color selection = ModernTheme.Get("HeatmapCalendar.Selection", "#4F46E5", "#8B85FF");
        Font font = VisualPaint.MonoFont(10);
        double maximum = values.Length > 0 ? values.Max() : 0;
        float radius = Math.Min(CellRadius, g.Size / 2f);

        System.Drawing.Drawing2D.GraphicsState state = graphics.Save();
        graphics.TranslateTransform(-_scrollX, 0);

        if (ShowMonthLabels)
        {
            int lastColumn = -10;
            for (int i = 0; i < values.Length; i++)
            {
                if (i != 0 && startDate.AddDays(i).Day != 1)
                {
                    continue;
                }

                int column = (i + Offset) / 7;
                if (column - lastColumn < (int)Math.Ceiling(32.0 / g.Step))
                {
                    continue;
                }

                lastColumn = column;
                Point p = CellPosition(i, g);
                string text = startDate.AddDays(i).ToString("MMM", CultureInfo.CurrentCulture).ToUpper(CultureInfo.CurrentCulture);
                VisualPaint.TextAt(graphics, text, font, rtl ? p.X + g.Size : p.X, 14, label, rtl ? StringAlignment.Far : StringAlignment.Near);
            }
        }

        if (ShowDayLabels)
        {
            DayOfWeek[] days = [DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Friday];
            for (int i = 0; i < days.Length; i++)
            {
                string text = CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedDayName(days[i]);
                VisualPaint.TextAt(graphics, text, font, rtl ? g.Width - 2 : g.Left - 6, g.Top + i * 2 * g.Step + g.Size - 2, label, StringAlignment.Far);
            }
        }

        int from = Math.Min(_anchor, _end), to = Math.Max(_anchor, _end);
        // The active day is outlined while focused by the keyboard or after a click (not on the initial focus).
        bool focused = Focused && (ShowFocusCues || _pointerFocus);
        for (int i = 0; i < values.Length; i++)
        {
            Point p = CellPosition(i, g);
            RectangleF cell = new(p.X, p.Y, g.Size, g.Size);
            VisualPaint.FillRound(graphics, empty, cell, radius);
            int level = Level(values[i], maximum);
            if (level > 0)
            {
                VisualPaint.FillRound(graphics, VisualPaint.Alpha(color, 0.2 + 0.8 * level / (Levels - 1)), cell, radius);
            }

            bool active = i == _active && focused, selected = from >= 0 && i >= from && i <= to;
            if (active || selected)
            {
                VisualPaint.StrokeRound(graphics, selection, RectangleF.Inflate(cell, active ? 2 : 1, active ? 2 : 1), Math.Min(CellRadius + 1, g.Size / 2f), active ? 2 : 1);
            }
        }

        // Legend: "0", one swatch per band, the maximum.
        int legendX = Math.Max(g.Left, g.Width - Levels * g.Step - 44), legendY = g.Top + g.Step * 7 + 8;
        VisualPaint.TextAt(graphics, "0", font, legendX - 6, legendY + 9, label, StringAlignment.Far);
        for (int band = 0; band < Levels; band++)
        {
            RectangleF swatch = new(legendX + band * g.Step, legendY, g.Size, g.Size);
            VisualPaint.FillRound(graphics, empty, swatch, 2);
            if (band > 0)
            {
                VisualPaint.FillRound(graphics, VisualPaint.Alpha(color, 0.2 + 0.8 * band / (Levels - 1)), swatch, 2);
            }
        }

        VisualPaint.TextAt(graphics, Compact(maximum), font, legendX + Levels * g.Step + 3, legendY + 9, label);
        graphics.Restore(state);

        // A thin overlay scroll indicator when the calendar is wider than the control.
        int max = MaxScroll;
        if (max > 0)
        {
            VisualPaint.FillRound(graphics, VisualPaint.Alpha(label, 0.5), ScrollThumb(g, max), 1.5f);
        }
    }

    private RectangleF ScrollThumb(Geometry g, int max)
    {
        float track = ClientSize.Width - 8, thumb = Math.Max(24, track * ClientSize.Width / g.Width);
        return new RectangleF(4 + (track - thumb) * _scrollX / max, ClientSize.Height - 5, thumb, 3);
    }

    /// <summary>A compact number ("22", "1.5K", "3M"), like Intl.NumberFormat with notation "compact".</summary>
    internal static string Compact(double value)
    {
        (double divisor, string suffix) = Math.Abs(value) switch
        {
            >= 1e12 => (1e12, "T"),
            >= 1e9 => (1e9, "B"),
            >= 1e6 => (1e6, "M"),
            >= 1e3 => (1e3, "K"),
            _ => (1, ""),
        };

        double scaled = value / divisor;
        return (suffix.Length == 0 && Math.Abs(scaled) >= 100 ? Math.Round(scaled) : Math.Round(scaled, 1)).ToString("0.#", CultureInfo.CurrentCulture) + suffix;
    }

    private void RaiseCellClick(int index)
    {
        if (Enabled && index >= 0 && index < values.Length)
        {
            OnCellClick(new HeatmapCellEventArgs(startDate.AddDays(index), values[index]));
        }
    }

    private void RaiseRange(int first, int last)
    {
        if (Enabled && first >= 0 && last >= 0 && first < values.Length && last < values.Length)
        {
            OnRangeSelected(new HeatmapRangeEventArgs(startDate.AddDays(Math.Min(first, last)), startDate.AddDays(Math.Max(first, last))));
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        _toolTip?.Hide();
        if (!Enabled || e.Button != MouseButtons.Left)
        {
            return;
        }

        int index = HitIndex(e.Location);
        if (index < 0)
        {
            return;
        }

        Focus();
        _pointerFocus = true;
        _active = _anchor = _end = index;
        _dragging = true;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!Enabled)
        {
            return;
        }

        int index = HitIndex(e.Location);
        _toolTip ??= new VisualToolTip(this);
        _toolTip.Update(index >= 0 && !_dragging ? CellToolTip(index) : null, e.Location);
        if (index < 0)
        {
            _hover = -1;
            return;
        }

        if (index != _hover)
        {
            _hover = index;
            OnCellHover(new HeatmapCellEventArgs(startDate.AddDays(index), values[index]));
        }

        if (_dragging && index != _end)
        {
            _active = _end = index;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_dragging)
        {
            return;
        }

        _dragging = false;
        if (!Enabled)
        {
            return;
        }

        if (_anchor == _end)
        {
            RaiseCellClick(_end);
        }
        else
        {
            RaiseRange(_anchor, _end);
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture)
        {
            _dragging = false;
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = -1;
        _toolTip?.Hide();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (MaxScroll > 0)
        {
            ScrollTo(_scrollX - _wheel.Take(e.Delta, GetGeometry().Step * 3));
            // The wheel scrolled the weeks: the page or panel around the calendar does not scroll as well.
            if (e is HandledMouseEventArgs handled)
            {
                handled.Handled = true;
            }
        }
    }

    private WheelPixels _wheel;
    private WheelPixels _wheelX;

    /// <summary>
    ///  Scroll chaining (<see cref="Control.NTCanScrollFurther"/>): the weeks scroll sideways with the vertical wheel
    ///  (down towards the latest), the horizontal wheel of a touchpad and a sideways swipe; once they are at that end,
    ///  the movement goes to the page or panel around the calendar. A vertical swipe always scrolls the page.
    /// </summary>
    internal override bool? NTCanScrollFurther(bool vertical, bool forward)
        => MaxScroll > 0 && !(vertical && NTTopLevelWindow.IsTouchMovement) && (forward ? _scrollX < MaxScroll : _scrollX > 0);

    internal override NTScrollArea NTScrollArea
    {
        get
        {
            Geometry g = GetGeometry();
            int max = MaxScroll;
            return new(ClientRectangle, new Point(_scrollX, 0), new Point(max, 0), 0)
            {
                WheelX = g.Step * 3,
                TurnsWheel = true,
                Fixed = max > 0 ? [Rectangle.Ceiling(ScrollThumb(g, max))] : [],
            };
        }
    }

    /// <summary>The horizontal wheel (a touchpad, a sideways swipe) scrolls the weeks: positive towards the right.</summary>
    internal override bool NTOnMouseWheel(Point location, int deltaX, int deltaY)
    {
        if (deltaY != 0 || deltaX == 0)
        {
            return base.NTOnMouseWheel(location, deltaX, deltaY);
        }

        if (MaxScroll <= 0)
        {
            return false;
        }

        // A finger moves the weeks as far as it moved; a touchpad or a tilted wheel as the vertical wheel does.
        ScrollTo(_scrollX + (NTTopLevelWindow.IsTouchMovement ? deltaX : _wheelX.Take(deltaX, GetGeometry().Step * 3)));
        return true;
    }

    protected override bool IsInputKey(Keys keyData)
        => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.Enter or Keys.Space
            || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int count = values.Length;
        if (e.Handled || !Enabled || count == 0)
        {
            return;
        }

        bool rtl = RightToLeft == RightToLeft.Yes;
        int index = _active, old = index;
        switch (e.KeyCode)
        {
            case Keys.Enter:
            case Keys.Space:
                RaiseCellClick(index);
                e.Handled = true;
                return;
            case Keys.Left: index += rtl ? 7 : -7; break;
            case Keys.Right: index += rtl ? -7 : 7; break;
            case Keys.Up: index--; break;
            case Keys.Down: index++; break;
            case Keys.Home: index = 0; break;
            case Keys.End: index = count - 1; break;
            default: return;
        }

        e.Handled = true;
        _active = Math.Clamp(index, 0, count - 1);
        if (e.Shift)
        {
            if (_anchor < 0) _anchor = old;
            _end = _active;
            RaiseRange(_anchor, _end);
        }
        else
        {
            _anchor = _end = -1;
        }

        Point p = CellPosition(_active, GetGeometry());
        if (p.X - _scrollX < 40 || p.X - _scrollX > ClientSize.Width - 40)
        {
            ScrollTo(p.X - 40);
        }

        Invalidate();
    }

    /// <summary>The active (keyboard) day index, for tests.</summary>
    internal int ActiveIndex => _active;

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        _pointerFocus = false;
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
    }

    private void DisposeNT()
    {
        _toolTip?.Dispose();
        _toolTip = null;
    }
}
