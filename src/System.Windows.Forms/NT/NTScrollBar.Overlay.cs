// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;

namespace System.Windows.Forms;

// The overlay (mobile) presentation of NTScrollBar: a thin rounded thumb drawn over the host's content while it
// scrolls, which fades out after a second (see Application.ScrollBarMode and docs/ARCHITECTURE.md).
internal sealed partial class NTScrollBar
{
    /// <summary>The thickness of the overlay indicator (iOS: 3 points, Android: 4 dp).</summary>
    internal const int OverlayThickness = 3;

    /// <summary>The space between the indicator and the edge of the host (and the ends of the track).</summary>
    internal const int OverlayMargin = 2;

    /// <summary>The shortest indicator.</summary>
    private const int OverlayMinLength = 18;

    private const int FadeStepInterval = 30;
    private const float FadeStep = 0.15f;

    private Control? _overlayHost;
    private Func<bool>? _overlayShown;
    private Func<Rectangle>? _overlayTrack;
    private float _overlayOpacity;
    private bool _overlayFading;
    private Size _overlayLastTrack;
    private NTTimer? _overlayTimer;

    /// <summary>How long the indicator stays fully visible after the last scroll, in milliseconds.</summary>
    internal static int OverlayHoldTime { get; set; } = 1000;

    /// <summary>Whether the bar is presented as an overlay indicator (attached, and overlay mode).</summary>
    internal bool IsOverlay => _overlayHost is not null && Application.NTUsesOverlayScrollBars;

    /// <summary>The current opacity of the overlay indicator (0 = hidden).</summary>
    internal float OverlayOpacity => _overlayOpacity;

    /// <summary>
    ///  Attaches the bar to the control over whose client area its overlay indicator is drawn (with overlay scroll
    ///  bars). <paramref name="shown"/> says whether the owner shows the bar; <paramref name="track"/> is the area the
    ///  indicator runs along, in the host's client coordinates (the indicator is drawn inside its right edge, or its
    ///  bottom edge for a horizontal bar); <see langword="null"/> uses the host's client rectangle. Attaching to another
    ///  host moves the bar; a <see langword="null"/> host detaches it.
    /// </summary>
    internal void AttachOverlay(Control? host, Func<bool>? shown, Func<Rectangle>? track = null)
    {
        _overlayHost?.NTOverlayScrollBars?.Remove(this);
        _overlayHost = host;
        _overlayShown = shown;
        _overlayTrack = track;
        _overlayLastTrack = Size.Empty;
        _overlayOpacity = 0;
        if (host is not null)
        {
            (host.NTOverlayScrollBars ??= []).Add(this);
        }
    }

    /// <summary>
    ///  Whether the vertical indicator runs along the left edge: the host has WS_EX_LEFTSCROLLBAR (RightToLeft.Yes).
    ///  A mirrored host (RightToLeftLayout) draws it on its logical right, which the mirror puts on the left.
    /// </summary>
    private bool OverlayOnLeft => _overlayHost?.NTLeftScrollBar == true;

    private bool OverlayShown => _overlayHost is not null && (_overlayShown?.Invoke() ?? true);

    private Rectangle OverlayTrack => _overlayTrack?.Invoke() ?? _overlayHost?.ClientRectangle ?? Rectangle.Empty;

    /// <summary>Shows the indicator at full opacity and restarts the fade-out delay (the content scrolled).</summary>
    internal void ShowOverlay() => ShowOverlay(invalidate: true);

    private void ShowOverlay(bool invalidate)
    {
        if (_overlayHost is not { IsHandleCreated: true } || !IsActive || !OverlayShown)
        {
            return;
        }

        _overlayOpacity = 1;
        _overlayFading = false;
        _overlayTimer ??= new NTTimer(OnOverlayTimer);
        _overlayTimer.Interval = OverlayHoldTime;
        _overlayTimer.Start();
        if (invalidate)
        {
            InvalidateOverlay();
        }
    }

    private void OnOverlayTimer()
    {
        if (_overlayTimer is null)
        {
            return;
        }

        if (!_overlayFading)
        {
            _overlayFading = true;
            _overlayTimer.Interval = FadeStepInterval;
        }

        _overlayOpacity = Math.Max(0, _overlayOpacity - FadeStep);
        if (_overlayOpacity <= 0 || !IsOverlay)
        {
            _overlayOpacity = 0;
            _overlayTimer.Stop();
        }

        InvalidateOverlay();
    }

    /// <summary>
    ///  Repaints the edge strip of the indicator when it is visible: its host's pixels were moved under it by
    ///  (<paramref name="dx"/>, <paramref name="dy"/>) logical pixels (<see cref="Control.NTScrollChildren"/>). The pixels
    ///  of the indicator moved with them, so the strip they were moved to is repainted as well: a horizontal indicator
    ///  moved up by a vertical scroll otherwise left a copy of itself above its strip at every step (a band of repeated
    ///  rows above the bottom edge after a slow fling).
    /// </summary>
    internal void InvalidateOverlayArea(int dx = 0, int dy = 0)
    {
        if (IsOverlay && _overlayOpacity > 0)
        {
            InvalidateOverlay();
            if (dx != 0 || dy != 0)
            {
                InvalidateOverlay(dx, dy);
            }
        }
    }

    /// <summary>
    ///  The strip along the edge of the host where the indicator is drawn, in the host's client coordinates (empty when
    ///  the indicator is not an overlay or is hidden).
    /// </summary>
    internal Rectangle OverlayStrip
    {
        get
        {
            if (!IsOverlay || _overlayOpacity <= 0 || _overlayHost is not { IsHandleCreated: true })
            {
                return Rectangle.Empty;
            }

            Rectangle track = OverlayTrack;
            int width = OverlayThickness + OverlayMargin + 1;
            return Vertical
                ? new Rectangle(OverlayOnLeft ? track.X : track.Right - width, track.Y, width, track.Height)
                : new Rectangle(track.X, track.Bottom - width, track.Width, width);
        }
    }

    private void InvalidateOverlay(int dx = 0, int dy = 0)
    {
        if (_overlayHost is not { IsHandleCreated: true } host)
        {
            return;
        }

        // The strip along the edge where the indicator is drawn.
        Rectangle track = OverlayTrack;
        int width = OverlayThickness + OverlayMargin + 1;
        Rectangle strip = Vertical
            ? new Rectangle(OverlayOnLeft ? track.X : track.Right - width, track.Y, width, track.Height)
            : new Rectangle(track.X, track.Bottom - width, track.Width, width);
        if (dx != 0 || dy != 0)
        {
            // Where the pixels of the strip were moved to; at a fractional scale the move is rounded to whole device
            // pixels, up to a logical pixel away from (dx, dy).
            strip.Offset(dx, dy);
            strip.Inflate(1, 1);
        }

        // The indicator is drawn over the content: the scroll layer of the host keeps its content.
        using NTScrollLayer.SuppressScope suppress = NTScrollLayer.Suppress();
        host.Invalidate(strip);
    }

    /// <summary>The indicator rectangle in the host's client coordinates (empty when there is nothing to show).</summary>
    internal Rectangle OverlayThumbBounds
    {
        get
        {
            if (!IsActive || !OverlayShown)
            {
                return Rectangle.Empty;
            }

            Rectangle track = OverlayTrack;

            // Leave the corner free when the other indicator of the host is shown too (as iOS does).
            int corner = 0;
            if (_overlayHost?.NTOverlayScrollBars is { } bars)
            {
                foreach (NTScrollBar other in bars)
                {
                    if (other != this && other.Vertical != Vertical && other.IsActive && other.OverlayShown)
                    {
                        corner = OverlayThickness + OverlayMargin;
                        break;
                    }
                }
            }

            int length = (Vertical ? track.Height : track.Width) - 2 * OverlayMargin - corner;
            if (length < OverlayMinLength / 2)
            {
                return Rectangle.Empty;
            }

            int range = _maximum - _minimum + 1;
            long proportional = _pageSize == 0 ? OverlayMinLength : (long)length * _pageSize / Math.Max(1, range);
            int thumb = (int)Math.Min(length, Math.Max(OverlayMinLength, proportional));
            int positions = MaxPosition - _minimum;
            int offset = positions <= 0 ? 0 : (int)((long)(length - thumb) * (Math.Clamp(_value, _minimum, MaxPosition) - _minimum) / positions);
            int start = OverlayMargin + offset;
            return Vertical
                ? new Rectangle(OverlayOnLeft ? track.X + OverlayMargin : track.Right - OverlayMargin - OverlayThickness, track.Y + start, OverlayThickness, thumb)
                : new Rectangle(track.X + start, track.Bottom - OverlayMargin - OverlayThickness, thumb, OverlayThickness);
        }
    }

    /// <summary>Whether the overlay indicator is currently drawn.</summary>
    internal bool IsOverlayVisible => IsOverlay && _overlayOpacity > 0 && !OverlayThumbBounds.IsEmpty;

    /// <summary>
    ///  Paints the overlay indicator over the host (<paramref name="g"/> is in the host's client coordinates). The
    ///  first paint and a change of the track size (the host was shown or resized) flash the indicator.
    /// </summary>
    internal void PaintOverlay(Graphics g)
    {
        if (!IsOverlay || !OverlayShown)
        {
            return;
        }

        Size track = OverlayTrack.Size;
        if (track != _overlayLastTrack)
        {
            _overlayLastTrack = track;
            ShowOverlay(invalidate: false);
        }

        Rectangle thumb = _overlayOpacity > 0 ? OverlayThumbBounds : Rectangle.Empty;
        if (thumb.IsEmpty)
        {
            return;
        }

        Color color = OverlayColor;
        color = Color.FromArgb((int)(color.A * Math.Clamp(_overlayOpacity, 0, 1)), color);
        const float D = OverlayThickness;
        using GraphicsPath path = new();
        if (Vertical)
        {
            path.AddArc(thumb.X, thumb.Y, D, D, 180, 180);
            path.AddArc(thumb.X, thumb.Bottom - D, D, D, 0, 180);
        }
        else
        {
            path.AddArc(thumb.Right - D, thumb.Y, D, D, 270, 180);
            path.AddArc(thumb.X, thumb.Y, D, D, 90, 180);
        }

        path.CloseFigure();
        SmoothingMode smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.FillPath(NTThemeBrushes.Brush(color), path);
        g.SmoothingMode = smoothing;
    }

    /// <summary>
    ///  The indicator color: the "ScrollBar.Overlay" palette color of the theme, or the theme's window text color with
    ///  the alpha of the native indicators (dark on light content, light on dark content).
    /// </summary>
    internal static Color OverlayColor
    {
        get
        {
            Color color = NTTheme.Current.GetColor("ScrollBar.Overlay", Color.Empty);
            if (!color.IsEmpty)
            {
                return color;
            }

            Color text = NTTheme.Get(KnownColor.WindowText);
            return Color.FromArgb(NTTheme.IsDark ? 140 : 115, text);
        }
    }
}
