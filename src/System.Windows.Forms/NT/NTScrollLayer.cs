// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>When a scrolled control gets a <see cref="NTScrollLayer"/>.</summary>
internal enum NTScrollLayerMode
{
    /// <summary>Never: scrolling always paints the uncovered strip.</summary>
    Off,

    /// <summary>The control dragged or flung with a finger (<see cref="NTTopLevelWindow.TouchPan"/>). The default.</summary>
    Touch,

    /// <summary>Every <see cref="ScrollableControl"/> that scrolls by moving pixels (desktop tests and measurements).</summary>
    Always,
}

/// <summary>
///  The pre-painted scroll margin ("slack") of the control being scrolled: its content painted into a bitmap of its own,
///  the viewport plus about one viewport before and after it on the axes it scrolls, at idle time. A scroll step still
///  moves the pixels of the back buffer (<see cref="NTTopLevelWindow.ScrollSurface"/>), but the uncovered strip is
///  copied from the layer instead of being painted, so an expensive control (a chart) entering the viewport costs a
///  copy, not a paint, during a drag or a fling.
/// </summary>
/// <remarks>
///  <para>
///   The layer only holds the content of the scrolled control (its client area and its children). Whatever is drawn
///   over it (overlay scroll indicators, the window corners, siblings above it) is painted after the copy by the normal
///   painting of the strip: <see cref="NTPainter"/> calls <see cref="TryCompose"/> where it would paint the client area
///   and the children of the owner, so the layer is composed at the place of the owner in the z-order.
///  </para>
///  <para>
///   Coordinates. The layer is a piece of the "reference surface": the back buffer as it would be, infinitely large,
///   with the content of the owner at the offset it had when the layer was created (<see cref="_refOffset"/>, the
///   surface position of the content origin, in logical units). <see cref="_bounds"/> is the layer in device pixels of
///   that surface. A surface device pixel maps to the reference surface by the difference of the rounded device offsets
///   (<see cref="DeviceShift"/>), the same rule <see cref="NTTopLevelWindow.ScrollSurface"/> uses to move pixels, so a
///   copy from the layer lands where moved pixels land. At a fractional scale the content of the owner is painted at the
///   rounded device position of its origin (<see cref="NTPainter"/>, ScrollSnap), on the surface and in every band of
///   the layer (painted with the content origin at <see cref="_refOffset"/>), so the copy is exactly what a repaint
///   draws.
///  </para>
///  <para>
///   Painting. A band of the layer outside the viewport is painted by placing the owner's display rectangle (and its
///   children) at a virtual scroll position that shows the band, painting the owner's tree into the layer, and
///   restoring the positions; no event is raised. Invalidations raised meanwhile are replayed afterwards. Bands are
///   painted at idle (<see cref="PaintIdle"/>), the nearest to the viewport first, within a time budget.
///  </para>
///  <para>
///   Invalidation. An invalidation inside the owner's subtree (even outside the viewport, where the window would drop
///   it) marks the matching part of the layer; one from outside the subtree marks the part of the visible client area it
///   covers, or the whole layer when it covers all of it (a theme change, <see cref="NTTopLevelWindow.InvalidateAll"/>).
///   Invalidations that do not change content (the strips of a scroll, overlay indicators, window corners) are not
///   counted. A part of the layer that is invalid is painted normally until it is painted again at idle.
///  </para>
///  <para>
///   Lifetime. One layer at a time. It is released when the owner has not scrolled for <see cref="ReleaseDelay"/>, when
///   the pixels cannot be moved (<see cref="Control.NTScrollChildren"/> falls back to a full repaint), and when the scale,
///   the client size or the display size of the owner change.
///  </para>
/// </remarks>
internal sealed class NTScrollLayer
{
    private static NTScrollLayer? s_current;

    // Milliseconds per pixel of the bands painted lately (a moving average): the size of the next band.
    private static double s_bandCost;

    // The bitmap of the last layer released, reused by the next layer of the same size (a drag after a drag) instead of
    // allocating megabytes at the start of a gesture; dropped after SpareLifetime without a layer.
    private static Bitmap? s_spare;
    private static NTTimer? s_spareTimer;

    /// <summary>Milliseconds the bitmap of a released layer is kept for the next layer.</summary>
    internal static int SpareLifetime { get; set; } = 30_000;

    [ThreadStatic]
    private static bool t_touchPanning;

    // Set with t_touchPanning while a mouse wheel or touchpad step is delivered (BeginWheel): a smaller margin.
    [ThreadStatic]
    private static bool t_wheel;

    [ThreadStatic]
    private static int t_suppressed;

    // Not null while a band of the layer is painted: the invalidations raised meanwhile, replayed afterwards.
    [ThreadStatic]
    private static List<Action>? t_deferred;

    // The window paint in progress (NTTopLevelWindow.PaintRectangle): the graphics, its back buffer and device clip.
    [ThreadStatic]
    private static Graphics? t_surfaceGraphics;

    [ThreadStatic]
    private static Bitmap? t_surface;

    [ThreadStatic]
    private static Rectangle t_surfaceClip;

    // Set while the window paints what is pending before it moves pixels (the scroll position is already the new one).
    [ThreadStatic]
    private static int t_composeDisabled;

    private readonly ScrollableControl _owner;
    private readonly NTTopLevelWindow _window;
    private readonly float _scale;
    private readonly Size _clientSize;
    private readonly Size _displaySize;
    private readonly Point _refOffset;
    private readonly Point _refDevice;
    private readonly bool _horizontal;
    private readonly bool _vertical;
    private readonly List<Rectangle> _invalid = [];
    private readonly NTTimer _releaseTimer;
    private float _margin;
    private Rectangle _bounds;
    private Bitmap _bitmap;

    // The visible client area is still to be taken from the back buffer (SeedFromSurface), at the first idle pass: by
    // then the back buffer is current (no paint pending), including where the scroll step that created the layer moved
    // the pixels of overlay indicators.
    private bool _seed;

    private const int MaxInvalidRects = 32;

    static NTScrollLayer()
    {
        Mode = Environment.GetEnvironmentVariable("WINFORMS_NT_SCROLL_LAYER")?.Trim().ToLowerInvariant() switch
        {
            "off" or "0" or "false" => NTScrollLayerMode.Off,
            "always" or "on" or "1" or "true" => NTScrollLayerMode.Always,
            _ => NTScrollLayerMode.Touch,
        };
        GpuComposition = Environment.GetEnvironmentVariable("WINFORMS_NT_SCROLL_COMPOSE")?.Trim().ToLowerInvariant() is not ("off" or "0" or "false");
    }

    private NTScrollLayer(ScrollableControl owner, NTTopLevelWindow window, float scale)
    {
        _owner = owner;
        _window = window;
        _scale = scale;
        _clientSize = owner.ClientSize;
        _displaySize = owner.NTDisplayRectangle.Size;
        _horizontal = _displaySize.Width > _clientSize.Width;
        _vertical = _displaySize.Height > _clientSize.Height;
        _refOffset = ContentOffset(owner);
        _refDevice = RoundDevice(_refOffset, scale);
        _margin = t_wheel ? WheelMarginViewports : MarginViewports;
        _bitmap = null!;
        _releaseTimer = new NTTimer(() =>
        {
            if (s_current == this)
            {
                Release();
            }
        })
        { Interval = ReleaseDelay };
    }

    // ---------------------------------------------------------------------------------------------------------
    // Settings and statistics
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>When a layer is used (environment variable <c>WINFORMS_NT_SCROLL_LAYER</c>: touch, always, off).</summary>
    internal static NTScrollLayerMode Mode { get; set; }

    /// <summary>Milliseconds without a scroll step after which the layer is released.</summary>
    internal static int ReleaseDelay { get; set; } = 2000;

    /// <summary>The margin painted before and after the viewport on each scrolled axis, in viewports.</summary>
    internal static float MarginViewports { get; set; } = 1f;

    /// <summary>
    ///  The margin of a layer made for the mouse wheel or a touchpad (<see cref="BeginWheel"/>), in viewports: a step
    ///  uncovers a few lines, not the viewport a fling covers, and the layer is the largest memory a scroll takes (about
    ///  18 MB at 1920×1080 with a margin of one viewport). A finger drag on that layer widens it to <see cref="MarginViewports"/>.
    /// </summary>
    internal static float WheelMarginViewports { get; set; } = 0.25f;

    /// <summary>The largest layer, in viewports (the margins shrink to fit, for instance when both axes scroll).</summary>
    internal static float MaxViewports { get; set; } = 3f;

    /// <summary>The largest layer in bytes (32-bit pixels): about three phone screens.</summary>
    internal static long MaxBytes { get; set; } = 40L * 1024 * 1024;

    /// <summary>The time spent painting the layer in one idle pass (at least one band is painted).</summary>
    internal static int IdleBudgetMilliseconds { get; set; } = 6;

    /// <summary>
    ///  Whether the platform window composes the layer with the GPU when it can (<see cref="IPlatformLayerComposition"/>;
    ///  environment variable <c>WINFORMS_NT_SCROLL_COMPOSE=off</c> disables it).
    /// </summary>
    internal static bool GpuComposition { get; set; }

    /// <summary>The layer in use, if any.</summary>
    internal static NTScrollLayer? Current => s_current;

    /// <summary>Strips (or parts of the scrolled area) copied from the layer instead of painted.</summary>
    internal static int ComposedCount { get; set; }

    /// <summary>Strips that had to be painted because the layer did not cover them (not painted yet, invalid, outside).</summary>
    internal static int MissedCount { get; set; }

    /// <summary>Parts of the viewport the layer took from the back buffer (<see cref="AbsorbSurface"/>).</summary>
    internal static int AbsorbedCount { get; set; }

    /// <summary>Bands painted into a layer.</summary>
    internal static int BandCount { get; set; }

    /// <summary>The longest band paint since this was reset, in milliseconds (frame statistics).</summary>
    internal static double BandMaxMilliseconds { get; set; }

    internal ScrollableControl Owner => _owner;

    internal NTTopLevelWindow Window => _window;

    /// <summary>The platform window's compositor, when the layer is composed with the GPU.</summary>
    private IPlatformLayerComposition? Host
        => GpuComposition && _window.Window is IPlatformLayerComposition { ComposesLayers: true } host ? host : null;

    /// <summary>The layer in device pixels of the reference surface.</summary>
    internal Rectangle Bounds => _bounds;

    /// <summary>The layer pixels (for tests).</summary>
    internal Bitmap Bitmap => _bitmap;

    /// <summary>Whether a part of the layer still has to be painted.</summary>
    internal bool IsComplete => _invalid.Count == 0;

    /// <summary>Whether idle time should be spent painting the layer.</summary>
    internal static bool HasIdleWork => s_current is { } layer && layer._invalid.Count > 0 && !layer._owner.NTIsUpdating;

    /// <summary>Whether a band of the layer is being painted (the owner and its children are at a virtual position).</summary>
    internal static bool IsPaintingLayer => t_deferred is not null;

    // ---------------------------------------------------------------------------------------------------------
    // Creation and release
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>A finger drag or fling is being delivered (<see cref="NTTopLevelWindow.TouchPan"/>).</summary>
    internal static TouchPanScope BeginTouchPan() => new(wheel: false);

    /// <summary>
    ///  A mouse wheel or touchpad step is being delivered, which gets a layer as a finger does (the browser and remote
    ///  backends), with a margin of <see cref="WheelMarginViewports"/>.
    /// </summary>
    internal static TouchPanScope BeginWheel() => new(wheel: true);

    internal readonly ref struct TouchPanScope
    {
        private readonly bool _previous;
        private readonly bool _previousWheel;

        internal TouchPanScope(bool wheel)
        {
            _previous = t_touchPanning;
            _previousWheel = t_wheel;
            t_touchPanning = true;
            t_wheel = wheel;
        }

        public void Dispose()
        {
            t_touchPanning = _previous;
            t_wheel = _previousWheel;
        }
    }

    /// <summary>Invalidations that do not change the content (overlay indicators): the layer ignores them.</summary>
    internal static SuppressScope Suppress() => new(0);

    internal readonly ref struct SuppressScope
    {
        internal SuppressScope(int unused) => t_suppressed++;

        public void Dispose() => t_suppressed--;
    }

    /// <summary>
    ///  Called after <paramref name="control"/> scrolled its content (<see cref="Control.NTScrollChildren"/>);
    ///  <paramref name="moved"/> tells whether the pixels were moved. Creates, keeps (recentred) or releases the layer.
    /// </summary>
    internal static void OnScrolled(Control control, bool moved)
    {
        NTScrollLayer? current = s_current;
        if (current is not null && current._owner != control && moved && current._owner.IsDescendant(control)
            && !(Mode == NTScrollLayerMode.Touch && t_touchPanning))
        {
            // A scrollable control inside the owner moved its own pixels (not dragged: a dragged one takes the layer):
            // its area of the layer is out of date.
            OnInvalidated(control, new Rectangle(control.NTClientOriginOnSurface, control.ClientSize), whole: false, inParent: false);
            return;
        }

        if (current is not null && current._owner == control)
        {
            if (!moved || Mode == NTScrollLayerMode.Off || !current.IsUsable())
            {
                Release();
                return;
            }

            if (t_touchPanning && !t_wheel && current._margin < MarginViewports)
            {
                // A finger on a layer made for the wheel: the margin of a fling.
                current._margin = MarginViewports;
            }

            current.Recenter();
            current.RestartReleaseTimer();
            return;
        }

        if (!moved
            || control is not ScrollableControl scrollable
            || Mode == NTScrollLayerMode.Off
            || (Mode == NTScrollLayerMode.Touch && !t_touchPanning)
            || !CanHaveLayer(scrollable, out NTTopLevelWindow? window))
        {
            return;
        }

        Release();
        NTScrollLayer layer = new(scrollable, window, window.SurfaceScale);
        Rectangle bounds = layer.DesiredBounds();
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        layer._bounds = bounds;
        layer._bitmap = TakeSpare(bounds.Size) ?? new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
        layer._invalid.Add(bounds);
        s_current = layer;
        layer._seed = true;
        layer.RestartReleaseTimer();
        NTWindowManager.RequestPaint();
    }

    /// <summary>
    ///  A new layer takes the visible client area from the back buffer, which shows it already, instead of painting it
    ///  again: only the margins are left to paint, and the platform can compose the layer from the first idle pass (on a
    ///  slow device, painting the viewport again took several idle passes at the start of every drag). Called at idle,
    ///  when no paint is pending. What the back buffer does not show right stays to be painted: what is drawn over the
    ///  owner (overlay indicators), and at a fractional scale the pixels on the edge of the area.
    /// </summary>
    private void SeedFromSurface()
    {
        if (_window.Surface is not { } surface)
        {
            return;
        }

        Rectangle clip = CenterRect(_owner.NTVisibleClientOnSurface, _scale);
        clip.Intersect(new Rectangle(Point.Empty, surface.Size));
        if (_scale != (int)_scale)
        {
            clip.Inflate(-1, -1);
        }

        Point shift = DeviceShift();
        Rectangle source = clip;
        source.Offset(-shift.X, -shift.Y);
        source.Intersect(_bounds);
        if (IsVoid(source))
        {
            return;
        }

        Rectangle surfaceRect = source;
        surfaceRect.Offset(shift);
        CopyPixels(surface, surfaceRect, _bitmap, new Point(source.X - _bounds.X, source.Y - _bounds.Y));
        RemoveInvalid(source);
        foreach (Rectangle dirty in _window.DirtyRectangles)
        {
            InvalidateSurface(dirty);
        }

        if (_owner.NTOverlayScrollBars is { } bars)
        {
            foreach (NTScrollBar bar in bars)
            {
                Rectangle strip = bar.OverlayStrip;
                if (!strip.IsEmpty)
                {
                    strip.Location = _owner.NTClientToSurface(strip.Location);
                    InvalidateSurface(strip);
                }
            }
        }

        Host?.UpdateLayer(_bitmap, new Rectangle(source.X - _bounds.X, source.Y - _bounds.Y, source.Width, source.Height));
    }

    /// <summary>Releases the layer (its memory) if there is one.</summary>
    /// <summary>
    ///  An animation started on <paramref name="control"/> (System.Windows.Forms.Animation): its frames invalidate the
    ///  window without telling the layer, so the layer of the same window goes (a scroll repaints meanwhile).
    /// </summary>
    internal static void OnAnimationStarted(Control control)
    {
        if (s_current is { } layer && layer._window == control.NTTopLevel)
        {
            Release();
        }
    }

    internal static void Release()
    {
        if (s_current is { } layer)
        {
            s_current = null;
            layer._releaseTimer.Stop();
            layer._invalid.Clear();
            layer._window.OnScrollLayerReleased();
            layer.Host?.ReleaseLayer();
            KeepSpare(layer._bitmap);
        }
    }

    /// <summary>The spare bitmap when it has <paramref name="size"/> (its pixels are stale: the new layer is all invalid).</summary>
    private static Bitmap? TakeSpare(Size size)
    {
        Bitmap? spare = s_spare;
        s_spare = null;
        s_spareTimer?.Stop();
        if (spare is not null && spare.Size != size)
        {
            spare.Dispose();
            spare = null;
        }

        return spare;
    }

    private static void KeepSpare(Bitmap? bitmap)
    {
        if (bitmap is null)
        {
            return;
        }

        s_spare?.Dispose();
        s_spare = bitmap;
        s_spareTimer ??= new NTTimer(() =>
        {
            s_spareTimer?.Stop();
            s_spare?.Dispose();
            s_spare = null;
        });
        s_spareTimer.Interval = SpareLifetime;
        s_spareTimer.Stop();
        s_spareTimer.Start();
    }

    /// <summary>Releases the layer of <paramref name="window"/> (disposed, new scale).</summary>
    internal static void ReleaseFor(NTTopLevelWindow window)
    {
        if (s_current?._window == window)
        {
            Release();
        }
    }

    private void RestartReleaseTimer()
    {
        _releaseTimer.Interval = ReleaseDelay;
        _releaseTimer.Stop();
        _releaseTimer.Start();
    }

    private static bool CanHaveLayer(ScrollableControl control, [NotNullWhen(true)] out NTTopLevelWindow? window)
    {
        window = control.NTTopLevel;
        if (window is null || window.IsDisposed || window.Surface is null || window.SurfaceScale != window.DeviceScale)
        {
            return false;
        }

        Size client = control.ClientSize;
        Size display = control.NTDisplayRectangle.Size;
        return client.Width >= 8 && client.Height >= 8
            && (display.Width > client.Width || display.Height > client.Height)
            && IsLayerable(control);
    }

    /// <summary>What the layer cannot represent: mirroring, child windows, regions (the pixels are not moved then anyway).</summary>
    private static bool IsLayerable(Control control)
    {
        if (control.NTChildWindows is { Count: > 0 } || control.NTPaintsAfterChildren)
        {
            return false;
        }

        for (Control? c = control; c is not null; c = c.ParentInternal)
        {
            if (c.NTIsMirrored || c.Region is not null)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Whether the layer still describes the owner (same window, scale, sizes); otherwise it must be released.</summary>
    private bool IsUsable()
        => !_owner.IsDisposed
            && _owner.IsHandleCreated
            && _owner.NTIsVisibleOnScreen
            && _owner.NTTopLevel == _window
            && !_window.IsDisposed
            && _window.Window.Visible
            && _window.SurfaceScale == _scale
            && _window.DeviceScale == _scale
            && _owner.ClientSize == _clientSize
            && _owner.NTDisplayRectangle.Size == _displaySize
            && _owner.BackColor.A == 255
            && _owner.BackgroundImage is null
            && IsLayerable(_owner);

    // ---------------------------------------------------------------------------------------------------------
    // Geometry
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The surface position (logical) of the content origin of <paramref name="owner"/> (its display rectangle).</summary>
    private static Point ContentOffset(ScrollableControl owner) => owner.NTClientToSurface(owner.NTDisplayRectangle.Location);

    private static Point RoundDevice(Point logical, float scale)
        => new((int)Math.Round(logical.X * scale), (int)Math.Round(logical.Y * scale));

    /// <summary>Surface device pixel minus reference device pixel, for the current scroll position.</summary>
    private Point DeviceShift()
    {
        Point device = RoundDevice(ContentOffset(_owner), _scale);
        return new Point(device.X - _refDevice.X, device.Y - _refDevice.Y);
    }

    /// <summary>The logical offset from the current surface to the reference surface.</summary>
    private Size LogicalShift()
    {
        Point offset = ContentOffset(_owner);
        return new Size(_refOffset.X - offset.X, _refOffset.Y - offset.Y);
    }

    /// <summary>
    ///  The size in device pixels used for the viewport in <see cref="DesiredBounds"/>: the largest the client area can
    ///  cover, whatever the scroll position (the rounding of its edges adds at most a pixel on each axis).
    /// </summary>
    private Size StableViewportSize()
        => new((int)Math.Ceiling((_clientSize.Width * _scale) - 0.001f) + 1, (int)Math.Ceiling((_clientSize.Height * _scale) - 0.001f) + 1);

    /// <summary>The device pixels the whole client area of the owner (not clipped by its ancestors) paints, on the reference surface.</summary>
    private Rectangle ViewportRef()
    {
        Rectangle client = new(_owner.NTClientOriginOnSurface, _clientSize);
        Size shift = LogicalShift();
        client.Offset(shift.Width, shift.Height);
        return CenterRect(client, _scale);
    }

    /// <summary>
    ///  The device pixels a clip or a fill of the logical <paramref name="rect"/> covers at <paramref name="scale"/>:
    ///  SDM rasterizes clips and aliased fills by pixel centers (a pixel is in when its center is, top and left edges
    ///  inclusive). Everything a control paints within its client area is clipped to these pixels, and it paints all of
    ///  them (an opaque background), so at a fractional scale the pixels on the edge of the area belong to the control
    ///  or to what is around it, never to both.
    /// </summary>
    internal static Rectangle CenterRect(Rectangle rect, float scale)
        => scale == 1f
            ? rect
            : Rectangle.FromLTRB(Center(rect.Left, scale), Center(rect.Top, scale), Center(rect.Right, scale), Center(rect.Bottom, scale));

    /// <summary>The first device pixel whose center is at or after the logical coordinate <paramref name="value"/>.</summary>
    private static int Center(int value, float scale) => (int)Math.Ceiling((value * scale) - 0.5f);

    /// <summary>
    ///  The layer wanted around the current viewport: the viewport plus its margin (<see cref="MarginViewports"/>, or
    ///  <see cref="WheelMarginViewports"/> for the wheel) on each side of
    ///  each scrolled axis, shrunk to the size limits and kept inside the content (shifted, not cut, at its ends).
    /// </summary>
    private Rectangle DesiredBounds()
    {
        // The size comes from the client size, not from the viewport's device pixels: at a fractional scale those vary
        // by one with the scroll position (717 or 718 rows at 2.625), the margins (multiples of the viewport) by more,
        // and a layer whose wanted size changed was reallocated and copied (~20 ms on a phone) at almost every move.
        Rectangle viewport = ViewportRef();
        Size stable = StableViewportSize();
        if (_horizontal)
        {
            viewport.Width = stable.Width;
        }

        if (_vertical)
        {
            viewport.Height = stable.Height;
        }

        // An axis that does not scroll keeps exactly the pixels the client area covers (it never moves there): a band
        // covers them whole.
        double viewportPixels = (double)viewport.Width * viewport.Height;
        if (viewportPixels <= 0)
        {
            return Rectangle.Empty;
        }

        double ratio = Math.Min(MaxViewports, MaxBytes / 4.0 / viewportPixels);
        if (ratio < 1.25)
        {
            return Rectangle.Empty;
        }

        double k = _margin;
        k = _horizontal && _vertical ? Math.Min(k, (Math.Sqrt(ratio) - 1) / 2) : Math.Min(k, (ratio - 1) / 2);
        int marginX = _horizontal ? (int)(viewport.Width * k) : 0;
        int marginY = _vertical ? (int)(viewport.Height * k) : 0;
        Rectangle content = NTTopLevelWindow.ToDeviceRectangle(new Rectangle(_refOffset, _displaySize), _scale);
        (int left, int right) = Span(viewport.Left, viewport.Right, marginX, content.Left, content.Right);
        (int top, int bottom) = Span(viewport.Top, viewport.Bottom, marginY, content.Top, content.Bottom);
        return Rectangle.FromLTRB(left, top, right, bottom);

        static (int Start, int End) Span(int start, int end, int margin, int contentStart, int contentEnd)
        {
            if (margin <= 0)
            {
                return (start, end);
            }

            int size = end - start + (2 * margin);
            int lo = Math.Min(start, contentStart);
            int hi = Math.Max(end, contentEnd);
            int s = start - margin;
            if (s + size > hi)
            {
                s = hi - size;
            }

            if (s < lo)
            {
                s = lo;
            }

            return (s, Math.Min(hi, s + size));
        }
    }

    /// <summary>Moves the layer with the viewport when the viewport came within half a margin of its edge.</summary>
    private void Recenter()
    {
        Rectangle desired = DesiredBounds();
        if (desired.Width <= 0 || desired.Height <= 0)
        {
            Release();
            return;
        }

        if (desired == _bounds)
        {
            return;
        }

        Rectangle viewport = ViewportRef();
        int thresholdX = Math.Max(1, (int)(viewport.Width * _margin / 2));
        int thresholdY = Math.Max(1, (int)(viewport.Height * _margin / 2));
        bool far = Math.Abs(desired.X - _bounds.X) >= thresholdX || Math.Abs(desired.Y - _bounds.Y) >= thresholdY
            || !_bounds.Contains(viewport) || desired.Size != _bounds.Size;
        if (far)
        {
            MoveTo(desired);
        }
    }

    /// <summary>Moves the layer to <paramref name="bounds"/>, keeping the pixels of the overlap.</summary>
    private void MoveTo(Rectangle bounds)
    {
        Rectangle old = _bounds;
        Rectangle overlap = Rectangle.Intersect(old, bounds);
        if (bounds.Size == old.Size)
        {
            if (!IsVoid(overlap))
            {
                NTTopLevelWindow.MovePixels(_bitmap, new Rectangle(Point.Empty, old.Size), old.X - bounds.X, old.Y - bounds.Y);
                Host?.ScrollLayer(old.X - bounds.X, old.Y - bounds.Y);
            }
        }
        else
        {
            Bitmap bitmap = new(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
            if (!IsVoid(overlap))
            {
                CopyPixels(_bitmap, new Rectangle(overlap.X - old.X, overlap.Y - old.Y, overlap.Width, overlap.Height), bitmap, new Point(overlap.X - bounds.X, overlap.Y - bounds.Y));
            }

            _bitmap.Dispose();
            _bitmap = bitmap;
            Host?.UpdateLayer(_bitmap, new Rectangle(Point.Empty, bounds.Size));
        }

        _bounds = bounds;
        List<Rectangle> invalid = [.. _invalid];
        _invalid.Clear();
        foreach (Rectangle rect in invalid)
        {
            AddInvalid(rect);
        }

        foreach (Rectangle piece in Subtract(bounds, overlap))
        {
            AddInvalid(piece);
        }

        NTWindowManager.RequestPaint();
    }

    // ---------------------------------------------------------------------------------------------------------
    // Invalid area (reference device coordinates)
    // ---------------------------------------------------------------------------------------------------------

    private void AddInvalid(Rectangle rect)
    {
        rect.Intersect(_bounds);
        if (IsVoid(rect))
        {
            return;
        }

        for (int i = _invalid.Count - 1; i >= 0; i--)
        {
            if (_invalid[i].Contains(rect))
            {
                return;
            }

            if (rect.Contains(_invalid[i]))
            {
                _invalid.RemoveAt(i);
            }
        }

        _invalid.Add(rect);
        if (_invalid.Count > MaxInvalidRects)
        {
            Rectangle union = _invalid[0];
            foreach (Rectangle r in _invalid)
            {
                union = Rectangle.Union(union, r);
            }

            _invalid.Clear();
            _invalid.Add(union);
        }

        NTWindowManager.RequestPaint();
    }

    private void RemoveInvalid(Rectangle rect)
    {
        for (int i = _invalid.Count - 1; i >= 0; i--)
        {
            Rectangle r = _invalid[i];
            if (r.IntersectsWith(rect))
            {
                _invalid.RemoveAt(i);
                _invalid.AddRange(Subtract(r, rect));
            }
        }
    }

    private bool IsValid(Rectangle rect)
    {
        if (!_bounds.Contains(rect))
        {
            return false;
        }

        foreach (Rectangle r in _invalid)
        {
            if (r.IntersectsWith(rect))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Marks the whole layer to be painted again.</summary>
    private void InvalidateAll()
    {
        _invalid.Clear();
        _invalid.Add(_bounds);
        NTWindowManager.RequestPaint();
    }

    /// <summary>Marks the layer under a logical rectangle of the current surface.</summary>
    private void InvalidateSurface(Rectangle surfaceRect)
    {
        if (IsVoid(surfaceRect))
        {
            return;
        }

        Size shift = LogicalShift();
        surfaceRect.Offset(shift.Width, shift.Height);
        Rectangle device = NTTopLevelWindow.ToDeviceRectangle(surfaceRect, _scale);
        if (_scale != (int)_scale)
        {
            device.Inflate(1, 1);
        }

        AddInvalid(device);
    }

    /// <summary>
    ///  An invalidation of <paramref name="control"/> (<paramref name="inParent"/>: of its bounds in its parent) at
    ///  <paramref name="surfaceRect"/> (logical surface coordinates, not clipped by the ancestors).
    ///  <paramref name="whole"/>: the whole control was invalidated.
    /// </summary>
    internal static void OnInvalidated(Control control, Rectangle surfaceRect, bool whole, bool inParent)
    {
        if (s_current is not { } layer || t_suppressed > 0 || control.NTTopLevel != layer._window)
        {
            return;
        }

        ScrollableControl owner = layer._owner;
        Control? subject = inParent ? control.ParentInternal : control;
        if (subject is null || (inParent && control == owner))
        {
            // The owner moved inside its parent: its content did not change (a resize releases the layer).
            return;
        }

        if (subject == owner && !inParent)
        {
            if (whole)
            {
                layer.InvalidateAll();
            }
            else
            {
                layer.InvalidateSurface(Rectangle.Intersect(surfaceRect, new Rectangle(owner.NTClientOriginOnSurface, owner.ClientSize)));
            }

            return;
        }

        if (subject == owner || owner.IsDescendant(subject))
        {
            // Inside the owner: clip by the ancestors up to (not including) the owner, whose content extends beyond its
            // viewport.
            int reach = inParent ? control.NTHaloReach : 0;
            for (Control? c = control.ParentInternal; c is not null && c != owner && !IsVoid(surfaceRect); c = c.ParentInternal)
            {
                surfaceRect.Intersect(Rectangle.Inflate(new Rectangle(c.NTClientOriginOnSurface, c.ClientSize), reach, reach));
            }

            layer.InvalidateSurface(surfaceRect);
            return;
        }

        // Outside the owner (an ancestor, a sibling): what it covers of the visible client area.
        Rectangle visible = owner.NTVisibleClientOnSurface;
        Rectangle covered = Rectangle.Intersect(surfaceRect, visible);
        if (IsVoid(covered))
        {
            return;
        }

        if (covered == visible)
        {
            layer.InvalidateAll();
        }
        else
        {
            layer.InvalidateSurface(covered);
        }
    }

    /// <summary>The whole window was invalidated (theme, colors, exposure): the content may have changed everywhere.</summary>
    internal static void OnWindowInvalidated(NTTopLevelWindow window)
    {
        if (s_current is { } layer && layer._window == window && t_suppressed == 0 && !IsPaintingLayer)
        {
            layer.InvalidateAll();
        }
    }

    /// <summary>While a band is painted, queues an invalidation to replay once the positions are restored.</summary>
    internal static bool Defer(Action invalidation)
    {
        if (t_deferred is { } deferred)
        {
            deferred.Add(invalidation);
            return true;
        }

        return false;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Painting the layer
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Paints bands of the layer for up to <see cref="IdleBudgetMilliseconds"/> (at least one band).</summary>
    internal static void PaintIdle()
    {
        if (s_current is not { } layer || layer._invalid.Count == 0 || IsPaintingLayer)
        {
            return;
        }

        if (!layer.IsUsable())
        {
            Release();
            return;
        }

        if (layer._owner.NTIsUpdating)
        {
            return;
        }

        if (layer._seed)
        {
            layer._seed = false;
            layer.SeedFromSurface();
        }

        long start = Stopwatch.GetTimestamp();
        do
        {
            layer.PaintNextBand();
        }
        while (s_current == layer && layer._invalid.Count > 0 && Stopwatch.GetElapsedTime(start).TotalMilliseconds < IdleBudgetMilliseconds);
    }

    /// <summary>Paints the whole layer now (tests and measurements).</summary>
    internal void PaintAll()
    {
        if (!IsUsable())
        {
            Release();
            return;
        }

        while (s_current == this && _invalid.Count > 0 && !_owner.NTIsUpdating)
        {
            PaintNextBand();
        }
    }

    /// <summary>Paints the invalid band nearest to the viewport.</summary>
    private void PaintNextBand()
    {
        Rectangle viewport = ViewportRef();
        Rectangle best = _invalid[0];
        long bestDistance = long.MaxValue;
        foreach (Rectangle r in _invalid)
        {
            long dx = Math.Max(0, Math.Max(r.Left - viewport.Right, viewport.Left - r.Right));
            long dy = Math.Max(0, Math.Max(r.Top - viewport.Bottom, viewport.Top - r.Bottom));
            long distance = (dx * dx) + (dy * dy);
            if (distance < bestDistance)
            {
                best = r;
                bestDistance = distance;
            }
        }

        // A band fits inside the client area, with a logical pixel to spare on each side, and is at most half a viewport
        // high (or wide): an idle pass stays short.
        // On an axis that does not scroll the client area does not move: a band covers the layer's whole width (or
        // height). With the logical pixel to spare there too, a strip of a few pixels along the edge was left for a
        // band of its own after every band, and the viewport stayed incomplete meanwhile.
        int maxWidth = _horizontal ? Math.Max(1, (int)Math.Floor((_clientSize.Width - 2) * _scale)) : int.MaxValue;
        int maxHeight = _vertical ? Math.Max(1, (int)Math.Floor((_clientSize.Height - 2) * _scale)) : int.MaxValue;
        if (_vertical)
        {
            maxHeight = Math.Min(maxHeight, Math.Max((int)(32 * _scale), viewport.Height / 2));
        }

        if (_horizontal)
        {
            maxWidth = Math.Min(maxWidth, Math.Max((int)(32 * _scale), viewport.Width / 2));
        }

        // The band also fits the idle budget at the speed measured on the previous bands: a band is painted whole, so
        // on a slow device a half-viewport band blocked the UI thread for several frames during a fling.
        if (s_bandCost > 0)
        {
            double pixels = IdleBudgetMilliseconds * 0.75 / s_bandCost;
            int minimum = (int)(16 * _scale);
            if (_vertical)
            {
                maxHeight = Math.Min(maxHeight, Math.Max(minimum, (int)(pixels / Math.Max(1, Math.Min(best.Width, maxWidth)))));
            }
            else if (_horizontal)
            {
                maxWidth = Math.Min(maxWidth, Math.Max(minimum, (int)(pixels / Math.Max(1, Math.Min(best.Height, maxHeight)))));
            }
        }

        Rectangle band = new(
            Nearest(best.Left, best.Right, maxWidth, viewport.Left, viewport.Right),
            Nearest(best.Top, best.Bottom, maxHeight, viewport.Top, viewport.Bottom),
            Math.Min(best.Width, maxWidth),
            Math.Min(best.Height, maxHeight));
        long start = Stopwatch.GetTimestamp();
        PaintBand(band);
        double elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        BandMaxMilliseconds = Math.Max(BandMaxMilliseconds, elapsed);
        double cost = elapsed / Math.Max(1L, (long)band.Width * band.Height);
        // Up at once, down slowly: one expensive band (a chart entering the margin) shrinks the next ones right away.
        s_bandCost = cost >= s_bandCost ? cost : ((s_bandCost * 3) + cost) / 4;

        // The part of a range of length size in [start, end) nearest to the viewport [viewStart, viewEnd).
        static int Nearest(int start, int end, int size, int viewStart, int viewEnd)
        {
            if (end - start <= size)
            {
                return start;
            }

            if (start >= viewEnd)
            {
                return start;
            }

            if (end <= viewStart)
            {
                return end - size;
            }

            return Math.Clamp(viewStart, start, end - size);
        }
    }

    /// <summary>
    ///  Paints <paramref name="band"/> (reference device pixels) of the layer: the owner's display rectangle and children
    ///  are placed at a virtual scroll position that brings the band into the client area, the owner's tree is painted
    ///  into the layer, and the positions are restored.
    /// </summary>
    private void PaintBand(Rectangle band)
    {
        float scale = _scale;
        Rectangle logical = NTTopLevelWindow.FromDeviceRectangle(band, scale);
        Size client = _clientSize;

        // The client origin of the owner on the reference surface now, and where it must be for the band to be among
        // the pixels its client area paints.
        Size shift = LogicalShift();
        Point clientNow = _owner.NTClientOriginOnSurface;
        clientNow.Offset(shift.Width, shift.Height);
        Point virtualClient = new(
            Place(band.Left, band.Right, client.Width, clientNow.X, scale),
            Place(band.Top, band.Bottom, client.Height, clientNow.Y, scale));

        // The display rectangle location that puts the content origin at _refOffset with the client at virtualClient.
        Point display = _owner.NTDisplayRectangle.Location;
        Point virtualDisplay = new(_refOffset.X - virtualClient.X, _refOffset.Y - virtualClient.Y);
        int dx = virtualDisplay.X - display.X;
        int dy = virtualDisplay.Y - display.Y;

        Rectangle clientRect = new(virtualClient, client);
        Rectangle clip = Rectangle.Intersect(logical, clientRect);
        Rectangle window = _owner.NTClientRectangleInWindow;
        Point origin = new(virtualClient.X - window.X, virtualClient.Y - window.Y);

        List<Action> deferred = [];
        t_deferred = deferred;
        _owner.NTShiftForScrollLayer(dx, dy);
        try
        {
            using Graphics g = Graphics.FromImage(_bitmap);
            g.SetClip(new Rectangle(band.X - _bounds.X, band.Y - _bounds.Y, band.Width, band.Height));
            g.TranslateTransform(-_bounds.X, -_bounds.Y);
            g.ScaleTransform(scale, scale);
            g.BeginContainer();
            g.CompositingMode = CompositingMode.SourceCopy;
            using (SolidBrush back = new(_owner.BackColor))
            {
                g.FillRectangle(back, clientRect);
            }

            g.CompositingMode = CompositingMode.SourceOver;
            NTPainter.PaintTree(_owner, g, origin, clip, scale);
        }
        finally
        {
            _owner.NTShiftForScrollLayer(-dx, -dy);
            t_deferred = null;
        }

        BandCount++;
        RemoveInvalid(band);
        Host?.UpdateLayer(_bitmap, new Rectangle(band.X - _bounds.X, band.Y - _bounds.Y, band.Width, band.Height));
        foreach (Action invalidation in deferred)
        {
            invalidation();
        }

        // A logical position for a client area of the given size whose pixels include the device range [start, end),
        // as near as possible to the current position (no move when the band is in view).
        static int Place(int start, int end, int size, int current, float scale)
        {
            if (Fits(current))
            {
                return current;
            }

            int lo = (int)Math.Floor(end / scale) - size - 2;
            int hi = (int)Math.Ceiling(start / scale) + 2;
            int best = hi;
            long bestDistance = long.MaxValue;
            for (int c = lo; c <= hi; c++)
            {
                long distance = Math.Abs((long)c - current);
                if (distance < bestDistance && Fits(c))
                {
                    best = c;
                    bestDistance = distance;
                }
            }

            Debug.Assert(bestDistance != long.MaxValue, "The band is larger than the client area.");
            return best;

            bool Fits(int c) => Center(c, scale) <= start && Center(c + size, scale) >= end;
        }
    }

    /// <summary>
    ///  Before a frame is presented with nothing pending (the back buffer is current): takes the parts of the visible
    ///  client area the layer misses from the back buffer, which has just painted them (a fling that went past the
    ///  pre-painted margin, an invalidated control), so that the platform can keep composing the layer. Without it a
    ///  frame where the layer missed a strip stopped the composition, and the whole area was presented again (several
    ///  milliseconds on a slow device) until bands were painted at idle. What is drawn over the owner (overlay
    ///  indicators) and, at a fractional scale, the pixels on the edge of the area are left to paint.
    /// </summary>
    internal void AbsorbSurface()
    {
        if (_invalid.Count == 0 || Host is not { } host || _seed || IsPaintingLayer || _owner.NTIsUpdating
            || _window.HasPendingPaint || _window.Surface is not { } surface || !IsUsable())
        {
            return;
        }

        Rectangle clip = CenterRect(_owner.NTVisibleClientOnSurface, _scale);
        clip.Intersect(new Rectangle(Point.Empty, surface.Size));
        if (_scale != (int)_scale)
        {
            clip.Inflate(-1, -1);
        }

        Point shift = DeviceShift();
        Rectangle source = clip;
        source.Offset(-shift.X, -shift.Y);
        source.Intersect(_bounds);
        if (IsVoid(source))
        {
            return;
        }

        List<Rectangle> pieces = [];
        foreach (Rectangle r in _invalid)
        {
            Rectangle piece = Rectangle.Intersect(r, source);
            if (!IsVoid(piece))
            {
                pieces.Add(piece);
            }
        }

        if (pieces.Count == 0)
        {
            return;
        }

        if (_owner.NTOverlayScrollBars is { } bars)
        {
            foreach (NTScrollBar bar in bars)
            {
                Rectangle strip = bar.OverlayStrip;
                if (strip.IsEmpty)
                {
                    continue;
                }

                strip.Location = _owner.NTClientToSurface(strip.Location);
                Rectangle device = NTTopLevelWindow.ToDeviceRectangle(strip, _scale);
                device.Inflate(1, 1);
                device.Offset(-shift.X, -shift.Y);
                List<Rectangle> outside = [];
                foreach (Rectangle piece in pieces)
                {
                    outside.AddRange(Subtract(piece, device));
                }

                pieces = outside;
            }
        }

        foreach (Rectangle piece in pieces)
        {
            if (IsVoid(piece))
            {
                continue;
            }

            Rectangle surfaceRect = piece;
            surfaceRect.Offset(shift);
            CopyPixels(surface, surfaceRect, _bitmap, new Point(piece.X - _bounds.X, piece.Y - _bounds.Y));
            RemoveInvalid(piece);
            host.UpdateLayer(_bitmap, new Rectangle(piece.X - _bounds.X, piece.Y - _bounds.Y, piece.Width, piece.Height));
            AbsorbedCount++;
        }
    }

    /// <summary>
    ///  Whether the platform can show the visible client area of the owner from the layer (<see cref="GpuComposition"/>):
    ///  the layer holds all of its pixels. <paramref name="origin"/> is where the layer's pixel (0, 0) goes on the surface,
    ///  <paramref name="clip"/> the surface pixels the owner's client area covers, <paramref name="above"/> the surface
    ///  pixels drawn over the owner within it (its overlay scroll indicators).
    /// </summary>
    internal bool TryGetComposition(out Point origin, out Rectangle clip, out Rectangle above)
    {
        origin = Point.Empty;
        above = Rectangle.Empty;
        clip = Rectangle.Empty;
        if (Host is null || IsPaintingLayer || _owner.NTIsUpdating || _window.Surface is not { } surface || !IsUsable())
        {
            return false;
        }

        clip = CenterRect(_owner.NTVisibleClientOnSurface, _scale);
        clip.Intersect(new Rectangle(Point.Empty, surface.Size));
        if (IsVoid(clip))
        {
            return false;
        }

        Point shift = DeviceShift();
        Rectangle source = clip;
        source.Offset(-shift.X, -shift.Y);
        if (!IsValid(source))
        {
            return false;
        }

        origin = new Point(_bounds.X + shift.X, _bounds.Y + shift.Y);
        if (_owner.NTOverlayScrollBars is { } bars)
        {
            foreach (NTScrollBar bar in bars)
            {
                Rectangle strip = bar.OverlayStrip;
                if (!strip.IsEmpty)
                {
                    strip.Location = _owner.NTClientToSurface(strip.Location);
                    Rectangle device = NTTopLevelWindow.ToDeviceRectangle(strip, _scale);
                    device.Inflate(1, 1);
                    device.Intersect(clip);
                    above = above.IsEmpty ? device : device.IsEmpty ? above : Rectangle.Union(above, device);
                }
            }
        }

        return true;
    }

    /// <summary>Whether <paramref name="control"/> is the owner of a band being painted (its overlay indicators are left out).</summary>
    internal static bool IsPaintingLayerOf(Control control) => t_deferred is not null && s_current?._owner == control;

    // ---------------------------------------------------------------------------------------------------------
    // Composing into the back buffer
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Disables <see cref="TryCompose"/> while the window paints what is pending before it moves pixels
    ///  (<see cref="NTTopLevelWindow.ScrollSurface"/>): the scroll position is already the new one, the pixels not yet.
    /// </summary>
    internal static ComposeDisabledScope DisableCompose() => new(0);

    internal readonly ref struct ComposeDisabledScope
    {
        internal ComposeDisabledScope(int unused) => t_composeDisabled++;

        public void Dispose() => t_composeDisabled--;
    }

    /// <summary>Marks the window paint in progress, so that <see cref="TryCompose"/> can copy into its back buffer.</summary>
    internal static void BeginSurfacePaint(Graphics g, Bitmap surface, Rectangle deviceClip)
    {
        t_surfaceGraphics = g;
        t_surface = surface;
        t_surfaceClip = deviceClip;
    }

    internal static void EndSurfacePaint()
    {
        t_surfaceGraphics = null;
        t_surface = null;
    }

    /// <summary>
    ///  A copy of the pixels of <paramref name="area"/> (logical units) painted so far, when <paramref name="g"/> is the
    ///  graphics of the window paint in progress; null otherwise.
    /// </summary>
    internal static Bitmap? CopySurface(Graphics g, Rectangle area, float scale)
    {
        if (t_surface is not { } surface || t_surfaceGraphics != g)
        {
            return null;
        }

        Rectangle device = Rectangle.Intersect(NTTopLevelWindow.ToDeviceRectangle(area, scale), new Rectangle(Point.Empty, surface.Size));
        if (device.Width <= 0 || device.Height <= 0)
        {
            return null;
        }

        Bitmap copy = new(device.Width, device.Height, PixelFormat.Format32bppArgb);
        CopyPixels(surface, device, copy, Point.Empty);
        return copy;
    }

    /// <summary>Whether <paramref name="control"/> is the owner of the layer (checked before <see cref="TryCompose"/>).</summary>
    internal static bool IsOwner(Control control) => s_current is { } layer && layer._owner == control;

    /// <summary>
    ///  Called by <see cref="NTPainter"/> where it would paint the client area and the children of the owner,
    ///  <paramref name="clientVisible"/> (logical surface coordinates). When the layer holds the device pixels that
    ///  painting would cover (<see cref="CenterRect"/>, within the device clip of the window paint), copies them into the
    ///  back buffer and returns <see langword="true"/>; otherwise returns <see langword="false"/> and the painter paints
    ///  as usual.
    /// </summary>
    internal static bool TryCompose(Control control, Graphics g, Rectangle clientVisible)
    {
        if (s_current is not { } layer || layer._owner != control || t_surfaceGraphics != g || t_surface is not { } surface
            || IsPaintingLayer || t_composeDisabled > 0)
        {
            return false;
        }

        if (!layer.IsUsable())
        {
            Release();
            return false;
        }

        Rectangle copy = CenterRect(clientVisible, layer._scale);
        copy.Intersect(t_surfaceClip);
        copy.Intersect(new Rectangle(Point.Empty, surface.Size));
        if (IsVoid(copy))
        {
            // The owner covers no pixel of the area being painted.
            return true;
        }

        Point shift = layer.DeviceShift();
        Rectangle source = copy;
        source.Offset(-shift.X, -shift.Y);
        if (!layer.IsValid(source))
        {
            MissedCount++;
            return false;
        }

        source.Offset(-layer._bounds.X, -layer._bounds.Y);
        CopyPixels(layer._bitmap, source, surface, copy.Location);
        ComposedCount++;
        return true;
    }

    /// <summary>Copies the pixels of <paramref name="sourceRect"/> of <paramref name="source"/> to <paramref name="target"/> at <paramref name="targetPoint"/>.</summary>
    internal static unsafe void CopyPixels(Bitmap source, Rectangle sourceRect, Bitmap target, Point targetPoint)
    {
        if (WindowPresenter.CanPresent(source) || WindowPresenter.CanPresent(target))
        {
            // Locking would copy the pixels that the GPU holds to memory.
            using Graphics g = Graphics.FromImage(target);
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(source, new Rectangle(targetPoint, sourceRect.Size), sourceRect, GraphicsUnit.Pixel);
            return;
        }

        BitmapData from = source.LockBits(sourceRect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            BitmapData to = target.LockBits(new Rectangle(targetPoint, sourceRect.Size), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                long bytes = sourceRect.Width * 4L;
                for (int y = 0; y < sourceRect.Height; y++)
                {
                    Buffer.MemoryCopy((byte*)from.Scan0 + ((long)y * from.Stride), (byte*)to.Scan0 + ((long)y * to.Stride), bytes, bytes);
                }
            }
            finally
            {
                target.UnlockBits(to);
            }
        }
        finally
        {
            source.UnlockBits(from);
        }
    }

    /// <summary><paramref name="a"/> minus <paramref name="b"/>, as up to four rectangles.</summary>
    private static List<Rectangle> Subtract(Rectangle a, Rectangle b)
    {
        Rectangle i = Rectangle.Intersect(a, b);
        if (IsVoid(i))
        {
            return IsVoid(a) ? [] : [a];
        }

        List<Rectangle> pieces = new(4);
        if (i.Top > a.Top)
        {
            pieces.Add(Rectangle.FromLTRB(a.Left, a.Top, a.Right, i.Top));
        }

        if (i.Bottom < a.Bottom)
        {
            pieces.Add(Rectangle.FromLTRB(a.Left, i.Bottom, a.Right, a.Bottom));
        }

        if (i.Left > a.Left)
        {
            pieces.Add(Rectangle.FromLTRB(a.Left, i.Top, i.Left, i.Bottom));
        }

        if (i.Right < a.Right)
        {
            pieces.Add(Rectangle.FromLTRB(i.Right, i.Top, a.Right, i.Bottom));
        }

        return pieces;
    }

    private static bool IsVoid(Rectangle rect) => rect.Width <= 0 || rect.Height <= 0;
}
