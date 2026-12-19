// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  Overscroll as a rubber band (iOS, and the browsers of phones): a finger that keeps dragging at the end of the content
///  pulls it past its edge, with a resistance that grows with the distance; lifted, the content springs back; a fling
///  that reaches the end bounces. The content is not scrolled further (its scroll position stays at the end): the window
///  presents the scrolled control's area shifted, with its background in the gap (<see cref="NTTopLevelWindow.SetOverscroll"/>).
/// </summary>
/// <remarks>
///  <para>
///   Driven by <see cref="NTTopLevelWindow.TouchPan"/>: a movement that no control takes (the control and every parent
///   are at their end that way) pulls the outermost control that scrolls on that axis and is at its end; a movement
///   back towards the content first takes back the pull. <see cref="NTTopLevelWindow.TouchPanEnd"/> (the finger lifted)
///   starts the spring. One overscroll at a time, for one window and one axis.
///  </para>
///  <para>
///   A touch backend opts in with <see cref="Supported"/> once it calls <see cref="NTTopLevelWindow.TouchPanEnd"/> when
///   the finger is lifted (else a pull would stay) and stops its fling when <see cref="NTTopLevelWindow.TouchPan"/> says a
///   fling step was not taken (the bounce takes over). <c>WINFORMS_NT_OVERSCROLL=off</c> turns it off.
///  </para>
/// </remarks>
internal sealed class NTOverscroll
{
    // The resistance of the pull (UIScrollView's): the offset for a finger distance x beyond the edge, in a viewport of
    // d pixels, is (1 - 1 / (x * c / d + 1)) * d: about c * x at first, never more than d.
    private const float Resistance = 0.55f;

    // The spring back, critically damped: from offset x0 at speed v0 the offset is (x0 + (v0 + w x0) t) e^(-w t), t in ms.
    // 0.016 per ms: a pull settles in about 300 ms, a bounce peaks about 60 ms after it starts.
    private const double Omega = 0.016;

    // The speed of a fling that bounces, in pixels per millisecond, is at most this (a bounce of about 50 pixels).
    private const double MaxBounceSpeed = 2.2;

    /// <summary>Pull to refresh: a pull shown this far down (logical pixels) when released asks for a refresh...</summary>
    internal const float RefreshThreshold = 64;

    /// <summary>...and the content is held this far down, with the spinner, until the refresh completes.</summary>
    internal const float RefreshHold = 56;

    // The spinner: its diameter (logical pixels) and its turn while refreshing (degrees per millisecond).
    private const float SpinnerSize = 22;
    private const double SpinnerSpeed = 0.36;

    private static NTOverscroll? s_current;

    private readonly NTTopLevelWindow _window;
    private readonly Control _owner;
    private readonly bool _vertical;
    private readonly NTTimer _timer;
    private float _raw;           // the finger's distance beyond the edge (logical pixels; > 0: the content moved down or right)
    private float _offset;        // the offset shown
    private bool _springing;
    private long _springStart;
    private float _springFrom;
    private double _springSpeed;
    private float _springTo;
    private bool _refreshing;
    private long _refreshStart;

    static NTOverscroll()
    {
        Disabled = Environment.GetEnvironmentVariable("WINFORMS_NT_OVERSCROLL")?.Trim().ToLowerInvariant() is "off" or "0" or "false";
    }

    private NTOverscroll(NTTopLevelWindow window, Control owner, bool vertical)
    {
        _window = window;
        _owner = owner;
        _vertical = vertical;
        _timer = new NTTimer(Step) { Interval = 16 };
    }

    /// <summary>Whether the touch backend in use drives overscroll (see the remarks); set by the backend.</summary>
    internal static bool Supported { get; set; }

    /// <summary>WINFORMS_NT_OVERSCROLL=off.</summary>
    internal static bool Disabled { get; set; }

    internal static bool Enabled => Supported && !Disabled;

    /// <summary>The overscroll shown, if any (tests).</summary>
    internal static NTOverscroll? Current => s_current;

    internal Control Owner => _owner;

    internal bool Vertical => _vertical;

    /// <summary>The offset shown, in logical pixels: &gt; 0, the content is moved down (vertical) or right.</summary>
    internal float Offset => _offset;

    /// <summary>Whether the content is springing back (the finger was lifted, or a fling bounced).</summary>
    internal bool IsSpringing => _springing;

    /// <summary>Whether a pull to refresh is running (the content held down with the spinner).</summary>
    internal bool IsRefreshing => _refreshing;

    /// <summary>
    ///  A movement of the finger (<paramref name="shift"/>: the content's movement, logical pixels, &gt; 0 down or right)
    ///  while the content of <paramref name="window"/> is pulled on that axis: the part that takes back the pull, or
    ///  pulls further. Returns what is left for the content to scroll (the movement back beyond the pull).
    /// </summary>
    internal static float TakeMovement(NTTopLevelWindow window, bool vertical, float shift)
    {
        if (s_current is not { } current || current._window != window || current._vertical != vertical || shift == 0)
        {
            return shift;
        }

        current.Grab();
        if (Math.Sign(shift) == Math.Sign(current._raw))
        {
            current.SetRaw(current._raw + shift);
            return 0;
        }

        float back = Math.Min(Math.Abs(shift), Math.Abs(current._raw)) * Math.Sign(shift);
        current.SetRaw(current._raw + back);
        if (current._raw == 0)
        {
            current.End();
        }

        return shift - back;
    }

    /// <summary>A finger movement that no control took: pulls the outermost control at its end on that axis.</summary>
    internal static void Pull(NTTopLevelWindow window, Control target, bool vertical, bool forward, float shift)
    {
        if (!Enabled || shift == 0 || FindOwner(target, vertical, forward) is not { } owner)
        {
            return;
        }

        NTOverscroll overscroll = Take(window, owner, vertical);
        overscroll.Grab();
        overscroll.SetRaw(overscroll._raw + shift);
    }

    /// <summary>
    ///  A fling step that no control took: the content bounces off the end at the fling's speed
    ///  (<paramref name="speed"/>: logical pixels per millisecond, signed as the shift).
    /// </summary>
    internal static void Bounce(NTTopLevelWindow window, Control target, bool vertical, bool forward, double speed)
    {
        if (!Enabled || speed == 0 || FindOwner(target, vertical, forward) is not { } owner)
        {
            return;
        }

        NTOverscroll overscroll = Take(window, owner, vertical);
        if (overscroll._springing && Math.Abs(overscroll._offset) > 0.5f)
        {
            return;
        }

        overscroll.Spring(Math.Clamp(speed, -MaxBounceSpeed, MaxBounceSpeed));
    }

    /// <summary>
    ///  The finger was lifted: a pull springs back, or, pulled far enough on a control with pull to refresh, to where the
    ///  spinner shows while the control refreshes. Returns whether the content was pulled.
    /// </summary>
    internal static bool Release(NTTopLevelWindow window)
    {
        if (s_current is not { } current || current._window != window || current._springing)
        {
            return false;
        }

        if (current._refreshing)
        {
            current.Spring(0, RefreshHold);
            return true;
        }

        if (current.RefreshesWhenPulled && current._offset >= RefreshThreshold)
        {
            current._refreshing = true;
            current._refreshStart = Stopwatch.GetTimestamp();
            current.Spring(0, RefreshHold);
            NTDispatcher.Post(current.RequestRefresh);
            return true;
        }

        current.Spring(0);
        return true;
    }

    private bool RefreshesWhenPulled => _vertical && _owner.NTPullToRefresh && _raw > 0;

    private void RequestRefresh()
    {
        if (!_refreshing || _owner.IsDisposed)
        {
            return;
        }

        RefreshRequestedEventArgs e = new();
        _owner.NTOnRefreshRequested(e);
        e.Track(() =>
        {
            if (_refreshing && s_current == this)
            {
                _refreshing = false;
                Spring(0);
            }
        });
    }

    /// <summary>Ends the overscroll of <paramref name="window"/> at once (disposed, hidden).</summary>
    internal static void Cancel(NTTopLevelWindow window)
    {
        if (s_current is { } current && current._window == window)
        {
            current.End();
        }
    }

    /// <summary>
    ///  The control that shows the overscroll: going up from <paramref name="target"/>, the last (outermost) control that
    ///  scrolls on the axis and is at its end that way, as the page of a browser bounces rather than the list in it.
    /// </summary>
    private static Control? FindOwner(Control target, bool vertical, bool forward)
    {
        if (vertical && !forward)
        {
            // Pulled down at its top: the nearest control with pull to refresh (a short list that cannot scroll too).
            for (Control? c = target; c is not null; c = c.ParentInternal)
            {
                if (!c.IsDisposed && c.Visible && c.NTPullToRefresh && c.NTCanScrollFurther(vertical: true, forward: false) != true)
                {
                    return c;
                }
            }
        }

        Control? owner = null;
        for (Control? c = target; c is not null; c = c.ParentInternal)
        {
            if (c.IsDisposed || !c.Visible)
            {
                continue;
            }

            if (c.NTCanScrollFurther(vertical, forward) == false && c.NTCanScrollFurther(vertical, !forward) == true)
            {
                owner = c;
            }
        }

        return owner;
    }

    private static NTOverscroll Take(NTTopLevelWindow window, Control owner, bool vertical)
    {
        if (s_current is { } current && current._window == window && current._owner == owner && current._vertical == vertical)
        {
            return current;
        }

        s_current?.End();
        s_current = new NTOverscroll(window, owner, vertical);
        return s_current;
    }

    /// <summary>A finger takes the content: a spring in progress stops where it is.</summary>
    private void Grab()
    {
        if (!_springing)
        {
            return;
        }

        _springing = false;
        _timer.Stop();
        _raw = Unrubber(_offset);
    }

    private void SetRaw(float raw)
    {
        _raw = raw;
        Show(Rubber(raw));
    }

    private void Spring(double speed, float to = 0)
    {
        _springing = true;
        _springTo = to;
        _springFrom = _offset;
        _springSpeed = speed;
        _springStart = Stopwatch.GetTimestamp();
        _timer.Stop();
        _timer.Start();
        Step();
    }

    private void Step()
    {
        if (!_springing)
        {
            return;
        }

        if (_owner.IsDisposed || !_owner.Visible || _window.IsDisposed)
        {
            End();
            return;
        }

        double t = Stopwatch.GetElapsedTime(_springStart).TotalMilliseconds;
        double from = _springFrom - _springTo;
        double x = _springTo + ((from + ((_springSpeed + (Omega * from)) * t)) * Math.Exp(-Omega * t));
        if (Math.Abs(x - _springTo) < 0.5 && t > 50)
        {
            if (!_refreshing)
            {
                End();
                return;
            }

            // Held while the refresh runs: the timer keeps turning the spinner.
            x = _springTo;
        }

        // A bounce goes as far as a pull of the same distance would (the rubber's limit).
        float limit = Viewport() * 0.5f;
        Show((float)Math.Clamp(x, -limit, limit));
    }

    private void Show(float offset)
    {
        _offset = offset;
        Rectangle client = _owner.NTVisibleClientOnSurface;
        float scale = _window.SurfaceScale;
        int shift = (int)Math.Round(offset * scale);
        _window.SetOverscroll(
            NTTopLevelWindow.ToDeviceRectangle(client, scale),
            _vertical ? new Point(0, shift) : new Point(shift, 0),
            Background(_owner),
            _vertical && _owner.NTPullToRefresh && offset > 0 ? PaintSpinner : null);
    }

    /// <summary>
    ///  The spinner of pull to refresh, in the gap above the content (device pixels): an arc that grows with the pull
    ///  until the threshold, then turns while the refresh runs.
    /// </summary>
    private void PaintSpinner(Graphics g, Rectangle gap)
    {
        float scale = _window.SurfaceScale;
        float size = SpinnerSize * scale;
        if (gap.Height < size + (4 * scale))
        {
            return;
        }

        float progress = Math.Min(1, _offset / RefreshThreshold);
        float start;
        float sweep;
        if (_refreshing)
        {
            start = (float)(Stopwatch.GetElapsedTime(_refreshStart).TotalMilliseconds * SpinnerSpeed % 360);
            sweep = 270;
        }
        else
        {
            start = -90 + (progress * 180);
            sweep = 30 + (progress * 270);
        }

        RectangleF circle = new(gap.X + ((gap.Width - size) / 2), gap.Bottom - size - ((gap.Height - size) / 2), size, size);
        Color color = SystemColors.Highlight;
        if (!_refreshing && progress < 1)
        {
            color = Color.FromArgb((int)(96 + (159 * progress)), color);
        }

        g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using Pen pen = new(color, 2.5f * scale) { StartCap = Drawing.Drawing2D.LineCap.Round, EndCap = Drawing.Drawing2D.LineCap.Round };
        g.DrawArc(pen, circle, start, sweep);
    }

    private void End()
    {
        _timer.Stop();
        _springing = false;
        _refreshing = false;
        _raw = _offset = 0;
        if (s_current == this)
        {
            s_current = null;
        }

        if (!_window.IsDisposed)
        {
            _window.SetOverscroll(Rectangle.Empty, Point.Empty, Color.Empty);
        }
    }

    private float Viewport() => Math.Max(1, _vertical ? _owner.ClientSize.Height : _owner.ClientSize.Width);

    private float Rubber(float raw)
    {
        float d = Viewport();
        float x = Math.Abs(raw);
        return Math.Sign(raw) * (1 - (1 / ((x * Resistance / d) + 1))) * d;
    }

    private float Unrubber(float offset)
    {
        float d = Viewport();
        float o = Math.Min(Math.Abs(offset), d * 0.99f);
        return Math.Sign(offset) * (d / Resistance) * ((1 / (1 - (o / d))) - 1);
    }

    /// <summary>The color of the gap: the first opaque background going up from the control.</summary>
    private static Color Background(Control control)
    {
        for (Control? c = control; c is not null; c = c.ParentInternal)
        {
            if (c.BackColor.A == 255)
            {
                return c.BackColor;
            }
        }

        return SystemColors.Window;
    }
}
