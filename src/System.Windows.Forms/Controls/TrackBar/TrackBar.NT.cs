// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.VisualStyles;

namespace System.Windows.Forms;

// The native TRACKBAR_CLASS control (comctl32): the position, the tics, the layout, the themed painting (TRACKBAR
// parts), the mouse (thumb drag, page clicks with auto-repeat) and the keyboard. Changes are reported like the
// WM_HSCROLL/WM_VSCROLL notifications the control sent to its parent (reflected to TrackBar.WndProc).
public partial class TrackBar
{
    /// <summary>A finger drags the thumb (touch platforms do not turn the drag into a scroll).</summary>
    internal override bool NTIsTouchDragged => true;

    private const string ThemeClass = "TRACKBAR";
    private const int PartTrack = 1;
    private const int PartTrackVert = 2;
    private const int PartThumb = 3;
    private const int PartThumbBottom = 4;
    private const int PartThumbTop = 5;
    private const int PartThumbVert = 6;
    private const int PartThumbLeft = 7;
    private const int PartThumbRight = 8;
    private const int PartTics = 9;
    private const int PartTicsVert = 10;

    // TB_* notification codes.
    private const int TB_LINEUP = 0;
    private const int TB_LINEDOWN = 1;
    private const int TB_PAGEUP = 2;
    private const int TB_PAGEDOWN = 3;
    private const int TB_THUMBPOSITION = 4;
    private const int TB_THUMBTRACK = 5;
    private const int TB_TOP = 6;
    private const int TB_BOTTOM = 7;
    private const int TB_ENDTRACK = 8;

    private const int ChannelThickness = 4;
    private const int TicLength = 3;
    private const int PageRepeatDelay = 400;
    private const int PageRepeatInterval = 100;

    private int _ntPosition;
    private readonly List<int> _ntTics = [];
    private bool _ntDragging;
    private int _ntDragOffset;
    private bool _ntThumbHot;
    private int _ntPageDirection;
    private Point _ntPagePoint;
    private NTTimer? _ntPageTimer;
    private bool _ntMouseLeaveHooked;

    /// <summary>The comctl32 position (TBM_GETPOS): <see cref="Value"/> before the vertical/RTL reflection.</summary>
    internal int NTPosition => _ntPosition;

    /// <summary>The explicit tics (TBM_SETTIC) when the tics are not drawn automatically (TBS_AUTOTICKS).</summary>
    internal IReadOnlyList<int> NTTics => _ntTics;

    internal bool NTAutoTicks => _autoDrawTicks;

    internal override NTDialogCodes NTDialogCode => NTDialogCodes.WantArrows;

    /// <summary>TBM_SETPOS.</summary>
    private void NTSetPosition(int position)
    {
        position = Math.Clamp(position, _minimum, Math.Max(_minimum, _maximum));
        if (_ntPosition != position)
        {
            _ntPosition = position;
            Invalidate();
        }
    }

    /// <summary>The WM_HSCROLL/WM_VSCROLL notification reflected to the TrackBar (TrackBar.WndProc).</summary>
    private void NTNotifyScroll(int code)
    {
        switch (code)
        {
            case TB_LINEUP:
            case TB_LINEDOWN:
            case TB_PAGEUP:
            case TB_PAGEDOWN:
            case TB_THUMBTRACK:
            case TB_TOP:
            case TB_BOTTOM:
            case TB_ENDTRACK:
                if (_value != Value)
                {
                    OnScroll(EventArgs.Empty);
                    OnValueChanged(EventArgs.Empty);
                }

                break;
        }
    }

    /// <summary>Moves the thumb as the user asked and notifies the change.</summary>
    private void NTMoveTo(int position, int code)
    {
        NTSetPosition(position);
        NTNotifyScroll(code);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Layout (comctl32 TrackBar: channel, thumb, tics)
    // ------------------------------------------------------------------------------------------------------------

    private bool NTVertical => _orientation == Orientation.Vertical;

    private bool NTHasTicks => _tickStyle != TickStyle.None;

    /// <summary>The thumb length across the channel (uThumbLen) and its thickness along the channel.</summary>
    private (int Length, int Thickness) NTThumbSize
    {
        get
        {
            Size size = NTVisualStyles.GetPartSize(ThemeClass, PartThumbBottom, 1, null, ThemeSizeType.True);
            int length = size.Height > 0 ? Math.Max(size.Width, size.Height) : 21;
            return (length, (length / 2) | 1);
        }
    }

    /// <summary>The channel rectangle (along the X axis for a horizontal track bar).</summary>
    internal Rectangle NTChannelRectangle
    {
        get
        {
            (int length, _) = NTThumbSize;
            int offsetEdge = length / 4 + 3;
            int across = length / 2 - 1;
            if (NTHasTicks && _tickStyle == TickStyle.Both)
            {
                across += 9;
            }
            else if (NTHasTicks && _tickStyle == TickStyle.TopLeft)
            {
                across += 10;
            }

            Size client = ClientSize;
            return NTVertical
                ? new Rectangle(across, offsetEdge, ChannelThickness, Math.Max(0, client.Height - 2 * offsetEdge))
                : new Rectangle(offsetEdge, across, Math.Max(0, client.Width - 2 * offsetEdge), ChannelThickness);
        }
    }

    /// <summary>The thumb rectangle at a position.</summary>
    private Rectangle NTThumbRectangleAt(int position)
    {
        (int length, int thickness) = NTThumbSize;
        Rectangle channel = NTChannelRectangle;
        int range = Math.Max(1, _maximum - _minimum);
        int across = NTHasTicks && _tickStyle is TickStyle.Both or TickStyle.TopLeft ? 10 : 2;
        if (NTVertical)
        {
            int travel = channel.Height - thickness;
            int y = channel.Top + (int)((long)travel * (position - _minimum) / range);
            return new Rectangle(across, y, length, thickness);
        }
        else
        {
            int travel = channel.Width - thickness;
            int x = channel.Left + (int)((long)travel * (position - _minimum) / range);
            return new Rectangle(x, across, thickness, length);
        }
    }

    internal Rectangle NTThumbRectangle => NTThumbRectangleAt(_ntPosition);

    /// <summary>The position under a point of the channel axis (the thumb leading edge at <paramref name="place"/>).</summary>
    private int NTPositionFromPlace(int place)
    {
        (_, int thickness) = NTThumbSize;
        Rectangle channel = NTChannelRectangle;
        int start = NTVertical ? channel.Top : channel.Left;
        int travel = (NTVertical ? channel.Height : channel.Width) - thickness;
        if (travel <= 0)
        {
            return _minimum;
        }

        long range = (long)_maximum - _minimum;
        double position = _minimum + (double)range * (place - start) / travel;
        return (int)Math.Clamp(Math.Round(position, MidpointRounding.AwayFromZero), _minimum, _maximum);
    }

    /// <summary>The positions of the tics to draw: the edges, then the automatic or explicit tics.</summary>
    private IEnumerable<(int Position, bool Edge)> NTTicPositions()
    {
        yield return (_minimum, true);
        yield return (_maximum, true);
        if (_autoDrawTicks)
        {
            int frequency = Math.Max(1, _tickFrequency);
            long range = (long)_maximum - _minimum;
            for (long i = frequency; i < range; i += frequency)
            {
                yield return ((int)(_minimum + i), false);
            }
        }
        else
        {
            foreach (int tic in _ntTics)
            {
                if (tic > _minimum && tic < _maximum)
                {
                    yield return (tic, false);
                }
            }
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Painting
    // ------------------------------------------------------------------------------------------------------------

    private int NTThumbPart => (NTVertical, _tickStyle) switch
    {
        (false, TickStyle.BottomRight) => PartThumbBottom,
        (false, TickStyle.TopLeft) => PartThumbTop,
        (false, _) => PartThumb,
        (true, TickStyle.BottomRight) => PartThumbRight,
        (true, TickStyle.TopLeft) => PartThumbLeft,
        (true, _) => PartThumbVert,
    };

    /// <summary>
    ///  Themes with a "TrackBar.Active" palette color (Material, iOS) fill the channel between the minimum and the
    ///  thumb with it (the active track), in the shape of the track part.
    /// </summary>
    private void NTPaintActiveTrack(Graphics g)
    {
        NTThemeDefinition theme = NTTheme.Current;
        if (theme.GetColor("TrackBar.Active", Color.Empty).IsEmpty || !Enabled)
        {
            return;
        }

        Rectangle channel = NTChannelRectangle;
        Rectangle start = NTThumbRectangleAt(_minimum);
        Rectangle thumb = NTThumbRectangle;
        Rectangle active = NTVertical
            ? Rectangle.FromLTRB(channel.X, Math.Min(start.Top, thumb.Top + thumb.Height / 2), channel.Right, Math.Max(start.Bottom, thumb.Top + thumb.Height / 2))
            : Rectangle.FromLTRB(Math.Min(start.Left, thumb.Left + thumb.Width / 2), channel.Y, Math.Max(start.Right, thumb.Left + thumb.Width / 2), channel.Bottom);
        active.Intersect(channel);
        if (active.Width <= 0 || active.Height <= 0)
        {
            return;
        }

        NTPartStyle track = theme.GetPart(ThemeClass, NTVertical ? PartTrackVert : PartTrack, 1)
            .MergeWith(new NTPartStyle { Fill = "@TrackBar.Active", Border = string.Empty, Layers = [] });
        NTThemePainter.Draw(g, theme, track, active);
    }

    private int NTThumbState => !Enabled ? 5 : _ntDragging ? 3 : _ntThumbHot ? 2 : Focused ? 4 : 1;

    internal override bool NTPaintNativeClient(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Rectangle client = ClientRectangle;
        g.FillRectangle(NTThemeBrushes.Brush(BackColor), client);

        NTVisualStyles.DrawBackground(g, ThemeClass, NTVertical ? PartTrackVert : PartTrack, 1, NTChannelRectangle);
        NTPaintActiveTrack(g);

        if (NTHasTicks)
        {
            NTPaintTics(g);
        }

        NTVisualStyles.DrawBackground(g, ThemeClass, NTThumbPart, NTThumbState, NTThumbRectangle);

        if (Focused && ShowFocusCues)
        {
            ControlPaint.DrawFocusRectangle(g, client, ForeColor, BackColor);
        }

        return true;
    }

    private void NTPaintTics(Graphics g)
    {
        (int length, _) = NTThumbSize;
        int offsetThumb = length / 4;
        Rectangle channel = NTChannelRectangle;
        Rectangle thumb = NTThumbRectangleAt(_minimum);
        int range = Math.Max(1, _maximum - _minimum);
        int part = NTVertical ? PartTicsVert : PartTics;

        // The tics run from offsetThumb inside the channel ends, beside the thumb (2 pixels away).
        int start = (NTVertical ? channel.Top : channel.Left) + offsetThumb;
        int end = (NTVertical ? channel.Bottom : channel.Right) - offsetThumb - 1;
        int extent = end - start;

        foreach ((int position, bool edge) in NTTicPositions())
        {
            int along = start + (int)((long)extent * (position - _minimum) / range);
            int ticLength = edge ? TicLength + 1 : TicLength;
            if (_tickStyle is TickStyle.TopLeft or TickStyle.Both)
            {
                int near = (NTVertical ? thumb.Left : thumb.Top) - 2;
                NTPaintTic(g, part, along, near - ticLength + 1, ticLength);
            }

            if (_tickStyle is TickStyle.BottomRight or TickStyle.Both)
            {
                int far = (NTVertical ? thumb.Right : thumb.Bottom) + 2;
                NTPaintTic(g, part, along, far, ticLength);
            }
        }
    }

    private void NTPaintTic(Graphics g, int part, int along, int across, int length)
    {
        Rectangle tic = NTVertical ? new Rectangle(across, along, length, 1) : new Rectangle(along, across, 1, length);
        NTVisualStyles.DrawBackground(g, ThemeClass, part, 1, tic);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Mouse
    // ------------------------------------------------------------------------------------------------------------

    private int NTAxis(Point p) => NTVertical ? p.Y : p.X;

    internal override void NTOnMouseDown(Point location, MouseButtons button, int clicks)
    {
        NTHookMouseLeave();
        if (button == MouseButtons.Left && Enabled)
        {
            Rectangle thumb = NTThumbRectangle;
            if (thumb.Contains(location))
            {
                _ntDragging = true;
                _ntDragOffset = NTAxis(location) - NTAxis(thumb.Location);
                Invalidate();
            }
            else if (ClientRectangle.Contains(location))
            {
                _ntPagePoint = location;
                _ntPageDirection = NTAxis(location) < NTAxis(thumb.Location) ? -1 : 1;
                NTPageStep();
                _ntPageTimer ??= new NTTimer(NTOnPageTimer);
                _ntPageTimer.Interval = PageRepeatDelay;
                _ntPageTimer.Start();
            }
        }

        base.NTOnMouseDown(location, button, clicks);
    }

    internal override void NTOnMouseMove(Point location)
    {
        NTHookMouseLeave();
        if (_ntDragging)
        {
            int position = NTPositionFromPlace(NTAxis(location) - _ntDragOffset);
            if (position != _ntPosition)
            {
                NTMoveTo(position, TB_THUMBTRACK);
            }
        }
        else if (_ntPageDirection != 0)
        {
            _ntPagePoint = location;
        }

        bool hot = NTThumbRectangle.Contains(location);
        if (hot != _ntThumbHot)
        {
            _ntThumbHot = hot;
            Invalidate();
        }

        base.NTOnMouseMove(location);
    }

    internal override void NTOnMouseUp(Point location, MouseButtons button)
    {
        if (button == MouseButtons.Left)
        {
            if (_ntDragging)
            {
                _ntDragging = false;
                Invalidate();
                NTNotifyScroll(TB_THUMBPOSITION);
                NTNotifyScroll(TB_ENDTRACK);
            }
            else if (_ntPageDirection != 0)
            {
                NTStopPaging();
                NTNotifyScroll(TB_ENDTRACK);
            }
        }

        base.NTOnMouseUp(location, button);
    }

    private void NTHookMouseLeave()
    {
        if (!_ntMouseLeaveHooked)
        {
            _ntMouseLeaveHooked = true;
            MouseLeave += (sender, e) =>
            {
                if (_ntThumbHot)
                {
                    _ntThumbHot = false;
                    Invalidate();
                }
            };
        }
    }

    /// <summary>A page step toward the pressed point; stops when the thumb reaches it.</summary>
    private void NTPageStep()
    {
        Rectangle thumb = NTThumbRectangle;
        int place = NTAxis(_ntPagePoint);
        int thumbStart = NTAxis(thumb.Location);
        int thumbEnd = thumbStart + (NTVertical ? thumb.Height : thumb.Width);
        if ((_ntPageDirection < 0 && place >= thumbStart) || (_ntPageDirection > 0 && place < thumbEnd))
        {
            // The thumb is under the mouse: no more paging.
            _ntPageTimer?.Stop();
            return;
        }

        if (_ntPageDirection < 0)
        {
            NTMoveTo(_ntPosition - _largeChange, TB_PAGEUP);
        }
        else
        {
            NTMoveTo(_ntPosition + _largeChange, TB_PAGEDOWN);
        }
    }

    private void NTOnPageTimer()
    {
        if (_ntPageDirection == 0 || IsDisposed || !IsHandleCreated || (MouseButtons & MouseButtons.Left) == 0)
        {
            NTStopPaging();
            return;
        }

        if (_ntPageTimer is not null)
        {
            _ntPageTimer.Interval = PageRepeatInterval;
        }

        NTPageStep();
    }

    private void NTStopPaging()
    {
        _ntPageDirection = 0;
        _ntPageTimer?.Stop();
    }

    // ------------------------------------------------------------------------------------------------------------
    // Keyboard
    // ------------------------------------------------------------------------------------------------------------

    internal override void NTDefaultKeyDown(KeyEventArgs e)
    {
        if (!Enabled || (e.Modifiers & Keys.Alt) != 0)
        {
            base.NTDefaultKeyDown(e);
            return;
        }

        switch (e.KeyCode)
        {
            case Keys.Left:
            case Keys.Up:
                NTMoveTo(_ntPosition - _smallChange, TB_LINEUP);
                break;
            case Keys.Right:
            case Keys.Down:
                NTMoveTo(_ntPosition + _smallChange, TB_LINEDOWN);
                break;
            case Keys.PageUp:
                NTMoveTo(_ntPosition - _largeChange, TB_PAGEUP);
                break;
            case Keys.PageDown:
                NTMoveTo(_ntPosition + _largeChange, TB_PAGEDOWN);
                break;
            case Keys.Home:
                NTMoveTo(_minimum, TB_TOP);
                break;
            case Keys.End:
                NTMoveTo(_maximum, TB_BOTTOM);
                break;
            default:
                base.NTDefaultKeyDown(e);
                break;
        }
    }

    internal override void NTOnSetFocus()
    {
        base.NTOnSetFocus();
        Invalidate();
    }

    internal override void NTOnKillFocus()
    {
        base.NTOnKillFocus();
        Invalidate();
    }
}
