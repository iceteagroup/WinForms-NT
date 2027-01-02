// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>
///  Binds a top-level <see cref="Control"/> (a form, a dropdown, a tooltip...) to an <see cref="IPlatformWindow"/>.
///  It owns the back buffer the whole control tree paints into, tracks the invalid area, and routes the platform
///  input to the controls: this is what the Windows window manager and message loop did for Windows Forms.
/// </summary>
internal sealed partial class NTTopLevelWindow : IPlatformWindowSink, IPlatformTextMirrorSink
{
    private Bitmap? _surface;
    private float _surfaceScale = 1f;
    private bool _textEditing;
    private Rectangle _textEditingCaret;
    private PlatformTextInputOptions? _textInputOptions;
    private Rectangle _dirty;

    // The invalid area as a few rectangles (their bounds are _dirty): the strip uncovered by a scroll and a scroll bar
    // on the other side of the control are painted separately, not as the box around both.
    private readonly List<Rectangle> _dirtyRects = [];
    private const int MaxDirtyRects = 8;

    // Surface pixels changed without painting (moved by ScrollSurface), presented with the next paint.
    private Rectangle _presentPending;

    // The platform draws the scroll layer over the surface (IPlatformLayerComposition): the surface pixels of the
    // scrolled area are not presented meanwhile.
    private bool _composing;
    private Rectangle _composeClip;
    private bool _updatingBounds;
    private Control? _mouseControl;      // the control under the mouse (or with the capture)
    private Point _lastMousePosition = new(int.MinValue, int.MinValue);
    private bool _mouseInside;
    private NTTimer? _hoverTimer;
    private Control? _hoverCandidate;
    private bool _suppressKeyPress;
    private Control? _nonClientMouseControl;
    private Control? _lastMouseDownTarget;

    internal NTTopLevelWindow(Control root, PlatformWindowOptions options)
    {
        Root = root;
        IsTransparent = options.Transparent;
        Window = NTPlatform.Current.CreateWindow(options, this);
        NTWindowManager.Register(this);
        NTAccessibility.OnWindowCreated(this);
    }

    /// <summary>The accessibility tree of the window, when the platform has an accessibility bridge.</summary>
    internal PlatformAccessibilityTree? Accessibility { get; set; }

    /// <summary>The top-level control.</summary>
    internal Control Root { get; }

    /// <summary>Whether the platform window was created with per-pixel transparency.</summary>
    internal bool IsTransparent { get; }

    internal IPlatformWindow Window { get; }

    /// <summary>The control that last had the keyboard focus in this window; restored on activation.</summary>
    internal Control? LastFocused { get; set; }

    internal bool IsActive { get; private set; }

    internal bool IsDisposed { get; private set; }

    /// <summary>Input is blocked because a modal form owned by another window is shown.</summary>
    internal bool ModalBlocked { get; set; }

    internal bool HasPendingPaint => !_dirty.IsEmpty && Window.Visible;

    /// <summary>The invalid area (logical surface coordinates), as the rectangles it is kept as.</summary>
    internal IReadOnlyList<Rectangle> DirtyRectangles => _dirtyRects.Count > 0 ? _dirtyRects : _dirty.IsEmpty ? [] : [_dirty];

    internal Bitmap? Surface => _surface;

    internal bool ShowKeyboardCues { get; set; }

    internal bool ShowFocusCues { get; set; }

    // ---------------------------------------------------------------------------------------------------------
    // Painting
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Marks <paramref name="rect"/> (surface coordinates) as needing to be painted.</summary>
    internal void Invalidate(Rectangle rect)
    {
        rect.Intersect(new Rectangle(Point.Empty, Root.Size));

        // Not IsEmpty: a rectangle that only touches the window's edge intersects it with no width or no height, at a
        // position other than 0, 0.
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return;
        }

        _dirty = _dirty.IsEmpty ? rect : Rectangle.Union(_dirty, rect);
        AddDirtyRect(rect);
        NTWindowManager.RequestPaint();
    }

    /// <summary>
    ///  Adds a rectangle to the invalid area, merged with one it overlaps or touches when the merged rectangle does not
    ///  cover much more than both; beyond <see cref="MaxDirtyRects"/> rectangles, everything becomes one.
    /// </summary>
    private void AddDirtyRect(Rectangle rect)
    {
        while (true)
        {
            bool merged = false;
            for (int i = 0; i < _dirtyRects.Count; i++)
            {
                Rectangle other = _dirtyRects[i];
                if (other.Contains(rect))
                {
                    return;
                }

                Rectangle union = Rectangle.Union(other, rect);
                Rectangle grown = Rectangle.Inflate(other, 1, 1);
                long unionArea = (long)union.Width * union.Height;
                long sum = ((long)other.Width * other.Height) + ((long)rect.Width * rect.Height);
                if (rect.Contains(other) || (grown.IntersectsWith(rect) && unionArea * 4 <= sum * 5))
                {
                    _dirtyRects.RemoveAt(i);
                    rect = union;
                    merged = true;
                    break;
                }
            }

            if (!merged)
            {
                break;
            }
        }

        _dirtyRects.Add(rect);
        if (_dirtyRects.Count > MaxDirtyRects)
        {
            _dirtyRects.Clear();
            _dirtyRects.Add(_dirty);
        }
    }

    private void ClearDirty()
    {
        _dirty = Rectangle.Empty;
        _dirtyRects.Clear();
    }

    internal void InvalidateAll()
    {
        NTScrollLayer.OnWindowInvalidated(this);
        if (Animation.NTControlVisual.ActiveCount > 0)
        {
            Animation.NTControlVisual.OnWindowInvalidated(this);
        }

        Invalidate(new Rectangle(Point.Empty, Root.Size));
    }

    /// <summary>
    ///  The device scale of the back buffer: the platform window's <see cref="IPlatformWindow.Scale"/> (surface pixels
    ///  per logical unit). The control tree keeps working in logical units (96-DPI WinForms pixels); the back buffer is
    ///  the logical size times this scale and is painted through a scale transform, so text and shapes are rasterized
    ///  at the device resolution (crisp on HiDPI screens).
    /// </summary>
    internal float DeviceScale
    {
        get
        {
            float scale = Window.Scale;
            return float.IsFinite(scale) && scale > 0.01f && Math.Abs(scale - 1f) > 0.001f ? scale : 1f;
        }
    }

    /// <summary>The size in surface pixels of <paramref name="size"/> logical units at <paramref name="scale"/>.</summary>
    internal static Size ToDeviceSize(Size size, float scale)
        => scale == 1f ? size : new Size(Math.Max(1, (int)Math.Ceiling(size.Width * scale - 0.001f)), Math.Max(1, (int)Math.Ceiling(size.Height * scale - 0.001f)));

    /// <summary>The surface pixels covered by the logical rectangle <paramref name="rect"/> at <paramref name="scale"/>.</summary>
    internal static Rectangle ToDeviceRectangle(Rectangle rect, float scale)
    {
        if (scale == 1f)
        {
            return rect;
        }

        int left = (int)Math.Floor(rect.Left * scale + 0.001f);
        int top = (int)Math.Floor(rect.Top * scale + 0.001f);
        int right = (int)Math.Ceiling(rect.Right * scale - 0.001f);
        int bottom = (int)Math.Ceiling(rect.Bottom * scale - 0.001f);
        return Rectangle.FromLTRB(left, top, right, bottom);
    }

    /// <summary>
    ///  Prepares a <see cref="Graphics"/> on the back buffer for drawing in logical units: a scale transform by
    ///  <paramref name="scale"/>, then a container, so that <see cref="Graphics.ResetTransform"/> and
    ///  <see cref="Graphics.ResetClip"/> (used by the painter and by applications) go back to logical units.
    /// </summary>
    /// <param name="surface">The back buffer.</param>
    /// <param name="scale">The device scale.</param>
    /// <param name="deviceClip">
    ///  An optional clip in surface pixels, set outside the container. At a fractional scale the edges of a logical
    ///  rectangle fall inside device pixels, where strokes and fills round differently (a repainted area would leave
    ///  one-pixel seams in borders); an outer clip on whole pixels makes every repaint cover exactly the same pixels.
    /// </param>
    internal static Graphics CreateScaledGraphics(Bitmap surface, float scale, Rectangle? deviceClip = null)
    {
        Graphics g = Graphics.FromImage(surface);
        if (scale != 1f)
        {
            if (deviceClip is { } clip)
            {
                g.SetClip(clip);
            }

            g.ScaleTransform(scale, scale);
            g.BeginContainer();
        }

        return g;
    }

    /// <summary>The smallest logical rectangle that covers the surface pixels <paramref name="deviceRect"/>.</summary>
    internal static Rectangle FromDeviceRectangle(Rectangle deviceRect, float scale)
    {
        if (scale == 1f)
        {
            return deviceRect;
        }

        int left = (int)Math.Floor(deviceRect.Left / scale + 0.001f);
        int top = (int)Math.Floor(deviceRect.Top / scale + 0.001f);
        int right = (int)Math.Ceiling(deviceRect.Right / scale - 0.001f);
        int bottom = (int)Math.Ceiling(deviceRect.Bottom / scale - 0.001f);
        return Rectangle.FromLTRB(left, top, right, bottom);
    }

    /// <summary>Set while painting when the shadows a control casts around it changed (<see cref="Control.NTHalo"/>).</summary>
    internal bool HaloChanged { get; set; }

    /// <summary>Paints the invalid area now and presents it.</summary>
    internal void Paint()
    {
        if (IsDisposed || !Window.Visible)
        {
            return;
        }

        if (_dirty.IsEmpty)
        {
            PresentPending();
            return;
        }

        Size size = Root.Size;
        if (size.Width <= 0 || size.Height <= 0)
        {
            ClearDirty();
            return;
        }

        long paintStart = Diagnostics.Stopwatch.GetTimestamp();
        float scale = DeviceScale;
        EnsureSurface(size, scale);
        NTAccessibility.OnPainted(this);
        Rectangle[] rects = NTMaterialPane.Extend(this, _dirtyRects.Count > 0 ? [.. _dirtyRects] : [_dirty]);
        ClearDirty();

        Rectangle deviceDirty = Rectangle.Empty;
        HaloChanged = false;
        PaintRectangles();
        if (HaloChanged && !_dirty.IsEmpty)
        {
            // A control was painted raised or no longer raised: its surroundings show it in the same frame.
            rects = NTMaterialPane.Extend(this, _dirtyRects.Count > 0 ? [.. _dirtyRects] : [_dirty]);
            ClearDirty();
            PaintRectangles();
        }

        void PaintRectangles()
        {
            foreach (Rectangle rect in rects)
            {
                Rectangle painted = PaintRectangle(rect, size, scale);
                deviceDirty = deviceDirty.IsEmpty ? painted : painted.IsEmpty ? deviceDirty : Rectangle.Union(deviceDirty, painted);
            }
        }

        if (!_presentPending.IsEmpty)
        {
            deviceDirty = Rectangle.Union(deviceDirty, _presentPending);
            _presentPending = Rectangle.Empty;
        }

        PresentFrame(deviceDirty);
        ApplicationTelemetry.OnFrame(paintStart, deviceDirty);
    }

    /// <summary>
    ///  Presents <paramref name="deviceDirty"/> (surface pixels). While the platform can draw the scroll layer of a
    ///  control of this window (<see cref="IPlatformLayerComposition"/>), the pixels of the scrolled area are not
    ///  presented (the layer shows them; a scroll step only moves it), except those drawn over the content (overlay
    ///  scroll indicators); when it stops, the scrolled area is presented again.
    /// </summary>
    private void PresentFrame(Rectangle deviceDirty)
    {
        if (_surface is null)
        {
            return;
        }

        if (_presentationTransform is { } transform)
        {
            // A top-level animation scales or rotates the window: the whole surface, transformed.
            PresentTransformed(transform);
            return;
        }

        if (_overscrollShift != Point.Empty)
        {
            PresentOverscrolled(deviceDirty);
            return;
        }

        if (Window is IPlatformLayerComposition { ComposesLayers: true } && NTScrollLayer.Current is { } current && current.Window == this)
        {
            // What the layer misses of the viewport, from the back buffer, which has just painted it.
            current.AbsorbSurface();
        }

        if (Window is IPlatformLayerComposition { ComposesLayers: true } host && NTScrollLayer.Current is { } layer && layer.Window == this
            && layer.TryGetComposition(out Point origin, out Rectangle clip, out Rectangle above))
        {
            if (_composing && clip != _composeClip)
            {
                // The scrolled area changed (it moved, a part was uncovered): what it no longer covers is presented.
                deviceDirty = deviceDirty.IsEmpty ? _composeClip : Rectangle.Union(deviceDirty, _composeClip);
            }

            _composing = true;
            _composeClip = clip;
            foreach (Rectangle part in Subtract(deviceDirty, clip))
            {
                Window.Present(_surface, part);
            }

            if (!above.IsEmpty)
            {
                Window.Present(_surface, above);
            }

            host.SetLayerComposition(true, origin, clip, above);
            return;
        }

        if (_composing)
        {
            StopComposition();
            return;
        }

        if (!deviceDirty.IsEmpty)
        {
            Window.Present(_surface, deviceDirty);
        }

        void StopComposition()
        {
            // The surface is current under the scrolled area (the pixels kept moving and the strips were painted).
            _composing = false;
            Rectangle all = deviceDirty.IsEmpty ? _composeClip : Rectangle.Union(deviceDirty, _composeClip);
            Window.Present(_surface, all);
            ((IPlatformLayerComposition)Window).SetLayerComposition(false, Point.Empty, Rectangle.Empty, Rectangle.Empty);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Overscroll (NTOverscroll)
    // ---------------------------------------------------------------------------------------------------------

    private Rectangle _overscrollClip;
    private Point _overscrollShift;
    private Color _overscrollFill;
    private bool _overscrollCopied;   // the presentation bitmap has all of the surface (a backend may present beyond the area, whole tiles)
    private Action<Graphics, Rectangle>? _overscrollGapPainter;   // draws in the gap (the spinner of pull to refresh)

    /// <summary>
    ///  Shows the area <paramref name="clip"/> (device pixels of the surface: the client area of the control pulled past
    ///  its end) moved by <paramref name="shift"/>, with <paramref name="fill"/> where the content left; an empty
    ///  shift shows the surface as it is again. The surface itself is not changed: only what is presented.
    /// </summary>
    internal void SetOverscroll(Rectangle clip, Point shift, Color fill, Action<Graphics, Rectangle>? paintGap = null)
    {
        _overscrollGapPainter = paintGap;
        Rectangle before = _overscrollClip;
        bool was = _overscrollShift != Point.Empty;
        if (!was)
        {
            _overscrollCopied = false;
        }

        _overscrollClip = shift == Point.Empty ? Rectangle.Empty : clip;
        _overscrollShift = shift;
        if (!was && shift != Point.Empty && _surface is not null)
        {
            // The gap shows what is along the edge the content leaves (a themed background is not BackColor).
            _overscrollFill = EdgeColor(_surface, _overscrollClip, shift) ?? fill;
        }
        if (IsDisposed || _surface is null || !Window.Visible)
        {
            return;
        }

        Rectangle dirty = was ? Rectangle.Union(before, _overscrollClip) : _overscrollClip;
        if (shift == Point.Empty && !was)
        {
            return;
        }

        if (shift == Point.Empty)
        {
            dirty = before;
            if (_presentationTransform is null)
            {
                _presentationBitmap?.Dispose();
                _presentationBitmap = null;
            }
        }

        dirty.Intersect(new Rectangle(Point.Empty, _surface.Size));
        PresentFrame(dirty);
    }

    /// <summary>The most common color along the edge of <paramref name="clip"/> that the content leaves when moved by <paramref name="shift"/>.</summary>
    private static Color? EdgeColor(Bitmap surface, Rectangle clip, Point shift)
    {
        clip.Intersect(new Rectangle(Point.Empty, surface.Size));
        if (clip.IsEmpty)
        {
            return null;
        }

        Dictionary<int, int> counts = [];
        const int Samples = 24;
        for (int i = 0; i < Samples; i++)
        {
            int x;
            int y;
            if (shift.Y != 0)
            {
                x = clip.Left + (int)((i + 0.5) * clip.Width / Samples);
                y = shift.Y > 0 ? clip.Top : clip.Bottom - 1;
            }
            else
            {
                x = shift.X > 0 ? clip.Left : clip.Right - 1;
                y = clip.Top + (int)((i + 0.5) * clip.Height / Samples);
            }

            int argb = surface.GetPixel(x, y).ToArgb();
            counts[argb] = counts.GetValueOrDefault(argb) + 1;
        }

        int best = counts.MaxBy(c => c.Value).Key;
        return Color.FromArgb(best).A == 255 ? Color.FromArgb(best) : null;
    }

    /// <summary>Presents <paramref name="deviceDirty"/> and the overscrolled area, from a copy of the surface where that area is moved.</summary>
    private void PresentOverscrolled(Rectangle deviceDirty)
    {
        Bitmap surface = _surface!;
        if (_composing && Window is IPlatformLayerComposition host)
        {
            // The platform composes no layer while the content is pulled: the area is presented from here.
            _composing = false;
            deviceDirty = deviceDirty.IsEmpty ? _composeClip : Rectangle.Union(deviceDirty, _composeClip);
            host.SetLayerComposition(false, Point.Empty, Rectangle.Empty, Rectangle.Empty);
        }

        if (_presentationBitmap is null || _presentationBitmap.Size != surface.Size)
        {
            _presentationBitmap?.Dispose();
            _presentationBitmap = new Bitmap(surface.Width, surface.Height, PixelFormat.Format32bppArgb);
            _overscrollCopied = false;
        }

        Rectangle clip = Rectangle.Intersect(_overscrollClip, new Rectangle(Point.Empty, surface.Size));
        Rectangle area = deviceDirty.IsEmpty ? clip : Rectangle.Union(deviceDirty, clip);
        if (!_overscrollCopied)
        {
            // The first frame: all of the surface, so that the presentation is right around the area too.
            _overscrollCopied = true;
            NTScrollLayer.CopyPixels(surface, new Rectangle(Point.Empty, surface.Size), _presentationBitmap, Point.Empty);
        }

        area.Intersect(new Rectangle(Point.Empty, surface.Size));
        if (area.IsEmpty)
        {
            return;
        }

        // The area as it is, then the pulled area moved, with the background where the content left.
        NTScrollLayer.CopyPixels(surface, area, _presentationBitmap, area.Location);
        if (!clip.IsEmpty)
        {
            using (Graphics g = Graphics.FromImage(_presentationBitmap))
            using (SolidBrush brush = new(_overscrollFill))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.FillRectangle(brush, clip);
            }

            Rectangle moved = clip;
            moved.Offset(_overscrollShift);
            moved.Intersect(clip);
            if (!moved.IsEmpty)
            {
                Rectangle source = moved;
                source.Offset(-_overscrollShift.X, -_overscrollShift.Y);
                NTScrollLayer.CopyPixels(surface, source, _presentationBitmap, moved.Location);
            }

            if (_overscrollGapPainter is { } paintGap)
            {
                // The gap the content left: above it (moved down), below it (up), left or right of it.
                Point shift = _overscrollShift;
                Rectangle gap = shift.Y > 0 ? new Rectangle(clip.X, clip.Y, clip.Width, Math.Min(shift.Y, clip.Height))
                    : shift.Y < 0 ? new Rectangle(clip.X, Math.Max(clip.Y, clip.Bottom + shift.Y), clip.Width, Math.Min(-shift.Y, clip.Height))
                    : shift.X > 0 ? new Rectangle(clip.X, clip.Y, Math.Min(shift.X, clip.Width), clip.Height)
                    : new Rectangle(Math.Max(clip.X, clip.Right + shift.X), clip.Y, Math.Min(-shift.X, clip.Width), clip.Height);
                if (!gap.IsEmpty)
                {
                    using Graphics g = Graphics.FromImage(_presentationBitmap);
                    g.SetClip(gap);
                    paintGap(g, gap);
                }
            }
        }

        Window.Present(_presentationBitmap, area);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Top-level animations (System.Windows.Forms.Animation, NTControlVisual)
    // ---------------------------------------------------------------------------------------------------------

    private Point _animationOffset;
    private System.Numerics.Matrix3x2? _presentationTransform;
    private Bitmap? _presentationBitmap;
    private double _animationOpacity = 1;

    /// <summary>The translation of a top-level animation (screen units): the platform window is moved by it.</summary>
    internal Point AnimationOffset => _animationOffset;

    /// <summary>The scale and rotation of a top-level animation presented now (logical units of the surface), if any.</summary>
    internal System.Numerics.Matrix3x2? PresentationTransform => _presentationTransform;

    /// <summary>
    ///  Shows the root of the window animated: <paramref name="opacity"/> multiplies the opacity of the platform window
    ///  (the form's <see cref="Form.Opacity"/>), <paramref name="offset"/> moves the platform window without moving the
    ///  form (its <see cref="Control.Bounds"/> stay), and <paramref name="transform"/> (scale and rotation, logical units
    ///  of the surface) presents the surface transformed inside the window, on a transparent background: only for a
    ///  window with per-pixel alpha (<see cref="IsTransparent"/>); others show the opacity and the translation only.
    /// </summary>
    internal void SetAnimationPresentation(double opacity, Point offset, System.Numerics.Matrix3x2? transform)
    {
        if (IsDisposed)
        {
            return;
        }

        if (opacity != _animationOpacity)
        {
            _animationOpacity = opacity;
            double baseOpacity = Root switch
            {
                Form form => form.Opacity,
                ToolStripDropDown dropDown => dropDown.Opacity,
                Animation.NTGhostWindow ghost => ghost.BaseOpacity,
                _ => 1,
            };
            Window.Opacity = Math.Clamp(baseOpacity * opacity, 0, 1);
        }

        if (offset != _animationOffset)
        {
            _animationOffset = offset;
            Rectangle bounds = Root.Bounds;
            bounds.Offset(offset);
            _updatingBounds = true;
            try
            {
                Window.Bounds = bounds;
            }
            finally
            {
                _updatingBounds = false;
            }
        }

        if (!IsTransparent)
        {
            transform = null;
        }

        bool had = _presentationTransform is not null;
        _presentationTransform = transform;
        if (transform is null)
        {
            _presentationBitmap?.Dispose();
            _presentationBitmap = null;
        }

        if (had != transform is not null)
        {
            // Native child views (web views) cannot be scaled or rotated: they show their picture meanwhile.
            NTWebViewSite.OnAnimationsChanged();
        }

        if ((had || transform is not null) && _surface is not null && Window.Visible)
        {
            PresentFrame(new Rectangle(Point.Empty, _surface.Size));
        }
    }

    /// <summary>Presents the whole surface transformed by <paramref name="transform"/> (logical units) on a transparent background.</summary>
    private void PresentTransformed(System.Numerics.Matrix3x2 transform)
    {
        Bitmap surface = _surface!;
        if (_presentationBitmap is null || _presentationBitmap.Size != surface.Size)
        {
            _presentationBitmap?.Dispose();
            _presentationBitmap = new Bitmap(surface.Width, surface.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        }

        float scale = _surfaceScale;
        System.Numerics.Matrix3x2 device = System.Numerics.Matrix3x2.CreateScale(1 / scale) * transform * System.Numerics.Matrix3x2.CreateScale(scale);
        PointF[] destination =
        [
            ToPoint(System.Numerics.Vector2.Transform(System.Numerics.Vector2.Zero, device)),
            ToPoint(System.Numerics.Vector2.Transform(new System.Numerics.Vector2(surface.Width, 0), device)),
            ToPoint(System.Numerics.Vector2.Transform(new System.Numerics.Vector2(0, surface.Height), device)),
        ];
        using (Graphics g = Graphics.FromImage(_presentationBitmap))
        {
            g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
            g.Clear(Color.Transparent);
            g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceOver;
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
            g.DrawImage(surface, destination, new RectangleF(0, 0, surface.Width, surface.Height), GraphicsUnit.Pixel);
        }

        Window.Present(_presentationBitmap, new Rectangle(Point.Empty, surface.Size));

        static PointF ToPoint(System.Numerics.Vector2 v) => new(v.X, v.Y);
    }

    /// <summary>
    ///  A copy of the surface as the window shows it now (the invalid areas painted first), or <see langword="null"/>
    ///  when nothing was painted: the last frame of a closing window, for its ghost (<see cref="Animation.NTGhostWindow"/>).
    /// </summary>
    internal Bitmap? CaptureFrame()
    {
        if (IsDisposed)
        {
            return null;
        }

        Paint();
        return _surface is null ? null : (Bitmap)_surface.Clone();
    }

    /// <summary>The scroll layer was released: the platform stops drawing it, the surface is presented under it.</summary>
    internal void OnScrollLayerReleased()
    {
        if (_composing && Window is IPlatformLayerComposition host && _surface is not null && !IsDisposed)
        {
            _composing = false;
            Window.Present(_surface, _composeClip);
            host.SetLayerComposition(false, Point.Empty, Rectangle.Empty, Rectangle.Empty);
        }
    }

    /// <summary>The parts of <paramref name="a"/> outside <paramref name="b"/> (at most four rectangles).</summary>
    private static List<Rectangle> Subtract(Rectangle a, Rectangle b)
    {
        List<Rectangle> parts = [];
        if (a.IsEmpty)
        {
            return parts;
        }

        Rectangle inside = Rectangle.Intersect(a, b);
        if (inside.IsEmpty)
        {
            parts.Add(a);
            return parts;
        }

        if (inside.Top > a.Top)
        {
            parts.Add(Rectangle.FromLTRB(a.Left, a.Top, a.Right, inside.Top));
        }

        if (inside.Bottom < a.Bottom)
        {
            parts.Add(Rectangle.FromLTRB(a.Left, inside.Bottom, a.Right, a.Bottom));
        }

        if (inside.Left > a.Left)
        {
            parts.Add(Rectangle.FromLTRB(a.Left, inside.Top, inside.Left, inside.Bottom));
        }

        if (inside.Right < a.Right)
        {
            parts.Add(Rectangle.FromLTRB(inside.Right, inside.Top, a.Right, inside.Bottom));
        }

        return parts;
    }

    /// <summary>Paints one invalid rectangle into the back buffer and returns the surface pixels it covers.</summary>
    private Rectangle PaintRectangle(Rectangle dirty, Size size, float scale)
    {
        // At a fractional scale, paint whole surface pixels: the logical area grows to cover them, and the outer clip
        // keeps the painting to those pixels.
        Rectangle deviceDirty = ToDeviceRectangle(dirty, scale);
        deviceDirty.Intersect(new Rectangle(Point.Empty, _surface!.Size));
        if (deviceDirty.IsEmpty)
        {
            return Rectangle.Empty;
        }

        if (scale != 1f)
        {
            dirty = Rectangle.Intersect(FromDeviceRectangle(deviceDirty, scale), new Rectangle(Point.Empty, size));
        }

        using (Graphics g = CreateScaledGraphics(_surface!, scale, deviceDirty))
        {
            if (Root.NTIsTransparentSurface)
            {
                g.SetClip(dirty);
                g.Clear(Color.Transparent);
            }

            NTScrollLayer.BeginSurfacePaint(g, _surface!, deviceDirty);
            try
            {
                NTPainter.PaintTree(Root, g, Point.Empty, dirty, scale);
            }
            finally
            {
                NTScrollLayer.EndSurfacePaint();
            }

            g.ResetTransform();
            g.ResetClip();
            g.SetClip(dirty);
            Graphics overlay = g;
            Rectangle overlayDirty = dirty;
            using NTTheme.Scope scope = NTTheme.Enter(Root);
            NTPainter.WithDeviceScale(scale, () => Root.NTPaintWindowOverlay(overlay, overlayDirty));
        }

        return deviceDirty;
    }

    private void PresentPending()
    {
        if (!_presentPending.IsEmpty && _surface is not null)
        {
            Rectangle pending = _presentPending;
            _presentPending = Rectangle.Empty;
            PresentFrame(pending);
        }
    }

    /// <summary>
    ///  Scrolls part of the back buffer, as ScrollWindowEx does for a native window: the pixels of
    ///  <paramref name="rect"/> (logical surface coordinates) move with the content, from <paramref name="oldOffset"/>
    ///  to <paramref name="newOffset"/> (the logical surface position of the scrolled content before and after), and only
    ///  the uncovered strips are invalidated. Pending paints in the area are painted first, so that what moves is
    ///  current. The surface shift is the difference of the rounded device positions: at a fractional scale the painter
    ///  draws the content of a scrolled control at the rounded device position of its origin (NTPainter.ScrollSnap), so
    ///  the moved pixels are where a full repaint draws them, however many times they move. Returns
    ///  <see langword="false"/> (nothing done) when the back buffer cannot be scrolled: the caller then invalidates.
    /// </summary>
    internal unsafe bool ScrollSurface(Rectangle rect, Point oldOffset, Point newOffset)
    {
        rect.Intersect(new Rectangle(Point.Empty, Root.Size));
        float scale = DeviceScale;
        if (IsDisposed || !Window.Visible || rect.IsEmpty || _surface is null || _surfaceScale != scale
            || _surface.Size != ToDeviceSize(Root.Size, scale))
        {
            return false;
        }

        int shiftX = (int)Math.Round(newOffset.X * scale) - (int)Math.Round(oldOffset.X * scale);
        int shiftY = (int)Math.Round(newOffset.Y * scale) - (int)Math.Round(oldOffset.Y * scale);

        // The surface pixels entirely inside the area (at a fractional scale the edge pixels are shared with the
        // neighbors: they are repainted, not moved).
        Rectangle inner = Rectangle.FromLTRB(
            (int)Math.Ceiling(rect.Left * scale - 0.001f),
            (int)Math.Ceiling(rect.Top * scale - 0.001f),
            (int)Math.Floor(rect.Right * scale + 0.001f),
            (int)Math.Floor(rect.Bottom * scale + 0.001f));
        inner.Intersect(new Rectangle(Point.Empty, _surface.Size));
        if (inner.IsEmpty || Math.Abs(shiftX) >= inner.Width || Math.Abs(shiftY) >= inner.Height)
        {
            return false;
        }

        if (!_dirty.IsEmpty && _dirtyRects.Exists(r => r.IntersectsWith(rect)))
        {
            // What is pending in the area moves with the pixels, as ScrollWindowEx moves the update region: the stale
            // pixels are repainted where they land, at idle (where the scroll layer can supply them), instead of being
            // painted now, inside the scroll step. During a fling the strip uncovered by the previous step is often
            // still pending: painting it here cost ~13 ms a step on a phone, without the scroll layer.
            MoveDirty(rect, new Point(newOffset.X - oldOffset.X, newOffset.Y - oldOffset.Y), scale);
        }

        if (shiftX != 0 || shiftY != 0)
        {
            MovePixels(_surface, inner, shiftX, shiftY);
        }

        // The uncovered strips, and the edges of the area at a fractional scale.
        if (shiftY > 0)
        {
            Invalidate(FromDeviceRectangle(new Rectangle(inner.X, inner.Y, inner.Width, shiftY), scale));
        }
        else if (shiftY < 0)
        {
            Invalidate(FromDeviceRectangle(new Rectangle(inner.X, inner.Bottom + shiftY, inner.Width, -shiftY), scale));
        }

        if (shiftX > 0)
        {
            Invalidate(FromDeviceRectangle(new Rectangle(inner.X, inner.Y, shiftX, inner.Height), scale));
        }
        else if (shiftX < 0)
        {
            Invalidate(FromDeviceRectangle(new Rectangle(inner.Right + shiftX, inner.Y, -shiftX, inner.Height), scale));
        }

        if (scale != 1f)
        {
            Invalidate(new Rectangle(rect.X, rect.Y, rect.Width, 1));
            Invalidate(new Rectangle(rect.X, rect.Bottom - 1, rect.Width, 1));
            Invalidate(new Rectangle(rect.X, rect.Y, 1, rect.Height));
            Invalidate(new Rectangle(rect.Right - 1, rect.Y, 1, rect.Height));
        }

        _presentPending = _presentPending.IsEmpty ? inner : Rectangle.Union(_presentPending, inner);
        NTWindowManager.RequestPaint();
        return true;
    }

    /// <summary>
    ///  The pixels of <paramref name="rect"/> (logical surface coordinates) move by <paramref name="offset"/>: the invalid
    ///  rectangles inside it move with them (the stale pixels are repainted where they land). A rectangle that is only
    ///  partly inside also stays invalid where it is. At a fractional scale the moved rectangles grow by a logical pixel,
    ///  for the rounding of the device shift.
    /// </summary>
    private void MoveDirty(Rectangle rect, Point offset, float scale)
    {
        Rectangle[] rects = _dirtyRects.Count > 0 ? [.. _dirtyRects] : [_dirty];
        ClearDirty();
        int grow = scale == 1f ? 0 : 1;
        foreach (Rectangle r in rects)
        {
            Rectangle inside = Rectangle.Intersect(r, rect);
            if (inside.IsEmpty || !rect.Contains(r))
            {
                AddDirty(r);
            }

            if (!inside.IsEmpty)
            {
                inside.Offset(offset);
                inside.Inflate(grow, grow);
                inside.Intersect(rect);
                if (!inside.IsEmpty)
                {
                    AddDirty(inside);
                }
            }
        }

        void AddDirty(Rectangle r)
        {
            _dirty = _dirty.IsEmpty ? r : Rectangle.Union(_dirty, r);
            AddDirtyRect(r);
        }
    }

    /// <summary>Moves the pixels of <paramref name="area"/> by (<paramref name="dx"/>, <paramref name="dy"/>) inside the area.</summary>
    internal static unsafe void MovePixels(Bitmap surface, Rectangle area, int dx, int dy)
    {
        if (WindowPresenter.TryMovePixels(surface, area, dx, dy))
        {
            // The pixels are on the GPU and stay there.
            return;
        }

        BitmapData data = surface.LockBits(area, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        delegate* unmanaged<void*, void*, nuint, void*> memmove = NativeMemmove;
        try
        {
            int width = area.Width - Math.Abs(dx);
            int height = area.Height - Math.Abs(dy);
            int sourceX = dx > 0 ? 0 : -dx;
            int targetX = dx > 0 ? dx : 0;
            long bytes = width * 4L;
            byte* scan0 = (byte*)data.Scan0;

            // Rows are copied away from the direction of the move, so that no source row is overwritten before it is read.
            for (int i = 0; i < height; i++)
            {
                int row = dy > 0 ? height - 1 - i : i;
                int sourceY = dy > 0 ? row : row - dy;
                int targetY = dy > 0 ? row + dy : row;
                byte* source = scan0 + ((long)sourceY * data.Stride) + (sourceX * 4);
                byte* target = scan0 + ((long)targetY * data.Stride) + (targetX * 4);
                if (memmove != null)
                {
                    memmove(target, source, (nuint)bytes);
                }
                else
                {
                    Buffer.MemoryCopy(source, target, bytes, bytes);
                }
            }
        }
        finally
        {
            surface.UnlockBits(data);
        }
    }

    /// <summary>
    ///  The C library's memmove, when the platform provides it (Android: Mono's JIT runs Buffer.MemoryCopy about ten
    ///  times slower, ~9 ms to move a full-screen back buffer). <see langword="null"/>: Buffer.MemoryCopy.
    /// </summary>
    internal static unsafe delegate* unmanaged<void*, void*, nuint, void*> NativeMemmove;

    /// <summary>(Re)allocates the back buffer for <paramref name="size"/> logical units at <paramref name="scale"/>.</summary>
    private void EnsureSurface(Size size, float scale)
    {
        Size deviceSize = ToDeviceSize(new Size(Math.Max(1, size.Width), Math.Max(1, size.Height)), scale);
        if (_surface is null || _surface.Width != deviceSize.Width || _surface.Height != deviceSize.Height || _surfaceScale != scale)
        {
            _surface?.Dispose();
            _surface = new Bitmap(deviceSize.Width, deviceSize.Height, PixelFormat.Format32bppArgb);
            _surfaceScale = scale;
            _dirty = new Rectangle(Point.Empty, size);
            _dirtyRects.Clear();
            _dirtyRects.Add(_dirty);
            if (_dirty.IsEmpty)
            {
                return;
            }

            NTWindowManager.RequestPaint();
        }
    }

    /// <summary>The scale <see cref="Surface"/> was allocated for.</summary>
    internal float SurfaceScale => _surfaceScale;

    /// <summary>A <see cref="Graphics"/> on the back buffer, for <see cref="Control.CreateGraphics"/>, in logical units.</summary>
    internal Graphics CreateSurfaceGraphics()
    {
        EnsureSurface(Root.Size, DeviceScale);

        // What is drawn directly is presented at the next idle time.
        NTWindowManager.RequestPresent(this);
        return CreateScaledGraphics(_surface!, _surfaceScale);
    }

    internal void PresentAll()
    {
        if (_surface is not null && Window.Visible)
        {
            Window.Present(_surface, new Rectangle(Point.Empty, _surface.Size));
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Window state
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Moves/resizes the platform window to follow the bounds of <see cref="Root"/>.</summary>
    internal void SyncBounds()
    {
        if (_updatingBounds || IsDisposed)
        {
            return;
        }

        Rectangle bounds = Root.Bounds;
        bounds.Offset(_animationOffset);
        if (Window.Bounds != bounds)
        {
            _updatingBounds = true;
            try
            {
                Window.Bounds = bounds;
            }
            finally
            {
                _updatingBounds = false;
            }
        }

        InvalidateAll();
    }

    internal void Dispose()
    {
        if (IsDisposed)
        {
            return;
        }

        IsDisposed = true;
        NTAccessibility.OnWindowDisposed(this);
        NTScrollLayer.ReleaseFor(this);
        NTOverscroll.Cancel(this);
        _hoverTimer?.Stop();
        NTWindowManager.Unregister(this);
        Window.Dispose();
        _surface?.Dispose();
        _presentationBitmap?.Dispose();
        _surface = null;
    }

    void IPlatformWindowSink.OnBoundsChanged(Rectangle bounds)
    {
        if (_updatingBounds || IsDisposed)
        {
            return;
        }

        // A top-level animation moved the platform window: the form stays where it is.
        bounds.Offset(-_animationOffset.X, -_animationOffset.Y);

        Size before = Root.Size;
        _updatingBounds = true;
        try
        {
            Root.NTOnPlatformBoundsChanged(bounds);
        }
        finally
        {
            _updatingBounds = false;
        }

        // A move changes nothing on the surface: the platform moves the window with its content (DWM on Windows, the
        // compositor elsewhere). Repainting the whole form on every position of a drag made the move choppy; only a new
        // size needs a new frame (layout and paint of the resized form).
        if (Root.Size != before)
        {
            InvalidateAll();
            Paint();
        }
    }

    void IPlatformWindowSink.OnWindowStateChanged(FormWindowState state)
    {
        if (!IsDisposed)
        {
            Root.NTOnPlatformWindowStateChanged(state);
        }
    }

    void IPlatformWindowSink.OnVisibilityChanged(bool visible)
    {
        // Queued notifications: the window may have been shown or hidden again since.
        if (IsDisposed || Window.Visible != visible)
        {
            return;
        }

        Root.NTOnPlatformVisibilityChanged(visible);
        if (visible && !IsDisposed)
        {
            InvalidateAll();
            Paint();
        }
    }

    void IPlatformWindowSink.OnActivated(bool active)
    {
        if (IsDisposed || IsActive == active)
        {
            return;
        }

        IsActive = active;
        NTAccessibility.OnActivationChanged(this);
        if (active)
        {
            NTWindowManager.OnWindowActivated(this);
            Window.StartTextInput(Rectangle.Empty);
        }
        else
        {
            NTWindowManager.OnWindowDeactivated(this);
        }
    }

    bool IPlatformWindowSink.OnCloseRequested() => !IsDisposed && !ModalBlocked && Root.NTOnCloseRequested();

    void IPlatformWindowSink.OnExposed()
    {
        InvalidateAll();
        Paint();
    }

    void IPlatformWindowSink.OnScaleChanged(float scale)
    {
        // The back buffer is reallocated at the new scale by the next paint.
        NTScrollLayer.ReleaseFor(this);
        NTOverscroll.Cancel(this);
        // A maximized form's caption may depend on the scale (NTFormChrome.MaximizedWindowsCaption): the non-client area
        // is measured again.
        Root.NTUpdateNonClient();
        InvalidateAll();

        // The native web views of the window are placed again at once, at the new scale (their logical bounds did not
        // change): the next layout and paint round may only come after a modal loop of the platform (see
        // NTWebViewSite.OnScaleChanged).
        if (!IsDisposed)
        {
            NTWebViewSite.OnScaleChanged(Window);
        }
    }

    PlatformHitTest IPlatformWindowSink.HitTest(Point location)
    {
        if (IsDisposed || ModalBlocked)
        {
            return PlatformHitTest.Client;
        }

        PlatformHitTest result = Root.NTIsMirrored
            ? MirrorHitTest(Root.NTHitTestWindow(Root.NTSurfaceToWindow(location)))
            : Root.NTHitTestWindow(location);
        if (result == PlatformHitTest.Client && HitTest(location, out _) is { } child && child != Root)
        {
            // WM_NCHITTEST of child controls (e.g. the StatusStrip sizing grip answers HTBOTTOMRIGHT).
            result = child.NTChildHitTest(child.NTSurfaceToClient(location));
        }

        return result;
    }

    /// <summary>A mirrored window answers its hit test in mirrored coordinates: the left and right edges swap back.</summary>
    private static PlatformHitTest MirrorHitTest(PlatformHitTest hit) => hit switch
    {
        PlatformHitTest.Left => PlatformHitTest.Right,
        PlatformHitTest.Right => PlatformHitTest.Left,
        PlatformHitTest.TopLeft => PlatformHitTest.TopRight,
        PlatformHitTest.TopRight => PlatformHitTest.TopLeft,
        PlatformHitTest.BottomLeft => PlatformHitTest.BottomRight,
        PlatformHitTest.BottomRight => PlatformHitTest.BottomLeft,
        _ => hit,
    };

    void IPlatformWindowSink.OnFilesDropped(Point location, string[] files)
    {
        if (!IsDisposed && !ModalBlocked)
        {
            NTDragDrop.DropFiles(this, location, files);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Hit testing
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Finds the deepest visible control at <paramref name="surfacePoint"/>. <paramref name="inClient"/> tells
    ///  whether the point is in the client area of that control (as opposed to its border or scrollbars).
    /// </summary>
    internal Control? HitTest(Point surfacePoint, out bool inClient)
    {
        inClient = false;
        if (!Root.Visible || !new Rectangle(Point.Empty, Root.Size).Contains(surfacePoint))
        {
            return null;
        }

        // A mirrored root: its window coordinates grow from the right edge.
        Control target = HitTest(Root, Root.NTSurfaceToWindow(surfacePoint), out inClient);

        // The caption band, caption buttons and resize border of forms with a WindowChrome take the input there.
        return Form.NTRouteThroughChrome(target, surfacePoint, ref inClient);
    }

    /// <summary>The deepest visible control at <paramref name="windowPoint"/> (window coordinates of <paramref name="root"/>), without the chrome routing.</summary>
    internal static Control HitTestControl(Control root, Point windowPoint) => HitTest(root, windowPoint, out _);

    private static Control HitTest(Control control, Point point, out bool inClient)
    {
        // point is in the window coordinates of control.
        Rectangle client = control.NTClientRectangleInWindow;
        if (!client.Contains(point))
        {
            inClient = false;
            return control;
        }

        Point clientPoint = new(point.X - client.X, point.Y - client.Y);

        // Child windows that are not in Controls are above the children (see Control.NTAddChildWindow).
        if (control.NTChildWindows is { } windows)
        {
            for (int i = windows.Count - 1; i >= 0; i--)
            {
                Control window = windows[i];
                if (window.Visible && !window.NTIsMouseTransparent && window.Bounds.Contains(clientPoint))
                {
                    Point windowPoint = ChildPoint(control, window, clientPoint);
                    if (window.Region is not { } windowRegion || windowRegion.IsVisible(windowPoint))
                    {
                        return HitTest(window, windowPoint, out inClient);
                    }
                }
            }
        }

        if (control.ChildControls is { } children)
        {
            for (int i = 0; i < children.Count; i++)
            {
                Control child = children[i];
                Point parentPoint = clientPoint;
                if (child.NTVisual is { } visual && child.Visible)
                {
                    // An animated child: hit where it is drawn (the inverse of its transform); invisible, it takes no input.
                    if (visual.IsInvisible || visual.InverseMapParentPoint(clientPoint) is not { } untransformed)
                    {
                        continue;
                    }

                    parentPoint = untransformed;
                }

                if (!child.Visible || !child.Bounds.Contains(parentPoint))
                {
                    continue;
                }

                Point childPoint = ChildPoint(control, child, parentPoint);
                if (child.Region is { } region && !region.IsVisible(childPoint))
                {
                    continue;
                }

                if (child.NTIsMouseTransparent || child.NTIsObscured)
                {
                    continue;
                }

                return HitTest(child, childPoint, out inClient);
            }
        }

        inClient = true;
        return control;
    }

    /// <summary>
    ///  Maps a point in the client coordinates of <paramref name="parent"/> to the window coordinates of
    ///  <paramref name="child"/>: when one of them is mirrored (right-to-left layout) and the other is not, their x axes
    ///  run in opposite directions.
    /// </summary>
    private static Point ChildPoint(Control parent, Control child, Point clientPoint)
    {
        int x = clientPoint.X - child.Left;
        if (parent.NTIsMirrored != child.NTIsMirrored)
        {
            x = child.Width - 1 - x;
        }

        return new Point(x, clientPoint.Y - child.Top);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Mouse
    // ---------------------------------------------------------------------------------------------------------

    void IPlatformWindowSink.OnMouseMove(Point location)
    {
        using NTPointerInput.DispatchScope pointer = NTPointerInput.Dispatch();
        NTSyntheticInput.OnPlatformPointer();
        if (IsDisposed)
        {
            return;
        }

        _mouseInside = true;
        if (location == _lastMousePosition && _mouseControl is not null)
        {
            return;
        }

        _lastMousePosition = location;
        ToolTip.NTOnMouseMove(this, location);
        if (ModalBlocked)
        {
            SetCursor(Cursors.Default);
            return;
        }

        if (NTDragDrop.IsDragging)
        {
            NTDragDrop.OnMouseMove(this, location);
            return;
        }

        if (Application.FilterMouseMessage(Message.WM_MOUSEMOVE, null, location, 0))
        {
            return;
        }

        Control? capture = NTWindowManager.CaptureControl;
        if (capture is not null && capture.NTTopLevel == this)
        {
            UpdateMouseControl(capture);
            if (_nonClientMouseControl == capture)
            {
                capture.NTOnNonClientMouseMove(capture.NTSurfaceToWindow(location));
            }
            else
            {
                capture.NTOnMouseMove(capture.NTSurfaceToClient(location));
            }

            SetCursor(capture);
            return;
        }

        Control? target = HitTest(location, out bool inClient);
        Control? enabledTarget = target is not null && target.NTCanReceiveMouse ? target : null;
        UpdateMouseControl(enabledTarget);
        if (enabledTarget is null)
        {
            SetCursor(Cursors.Default);
            return;
        }

        if (inClient)
        {
            enabledTarget.NTOnMouseMove(enabledTarget.NTSurfaceToClient(location));
            SetCursor(enabledTarget);
        }
        else
        {
            enabledTarget.NTOnNonClientMouseMove(enabledTarget.NTSurfaceToWindow(location));
            SetCursor(enabledTarget.NTGetNonClientCursor(enabledTarget.NTSurfaceToWindow(location)) ?? Cursors.Default);
        }

        RestartHoverTimer(enabledTarget);
    }

    void IPlatformWindowSink.OnMouseDown(Point location, MouseButtons button, int clicks)
    {
        using NTPointerInput.DispatchScope pointer = NTPointerInput.Dispatch();
        if (IsDisposed)
        {
            return;
        }

        if (ModalBlocked)
        {
            NTWindowManager.OnBlockedClick(this);
            return;
        }

        ((IPlatformWindowSink)this).OnMouseMove(location);
        ToolTip.NTOnMouseDown();
        if (NTPopupManager.OnMouseDown(this, location) || IsDisposed)
        {
            // The press closed a popup that swallows it (or this window went away).
            return;
        }

        NTWindowManager.OnMouseDownAnywhere(this, location);
        if (IsDisposed)
        {
            return;
        }

        Control? target;
        bool inClient;
        if (NTWindowManager.CaptureControl is { } capture && capture.NTTopLevel == this)
        {
            target = capture;
            inClient = target.NTClientRectangleInWindow.Contains(target.NTSurfaceToWindow(location));
        }
        else
        {
            // The hit test says whether the point is client: the caption band of a WindowChrome is in the client
            // rectangle of its form but is non-client input.
            target = HitTest(location, out inClient);
        }

        if (target is null || !target.NTCanReceiveMouse)
        {
            return;
        }

        // Windows sends a double click message only when both presses go to the same window.
        if (clicks > 1 && _lastMouseDownTarget != target)
        {
            clicks = 1;
        }

        _lastMouseDownTarget = target;

        if (Application.FilterMouseMessage(MouseDownMessage(button, clicks), target, target.NTSurfaceToClient(location), button))
        {
            return;
        }

        if (!IsActive && Window.Visible && Root.NTCanActivate)
        {
            Window.Activate();
        }

        // A press in an inactive MDI child activates it and brings it to the front (WM_MOUSEACTIVATE).
        Form.NTActivateMdiChildOnPress(target);
        if (IsDisposed || !target.NTCanReceiveMouse)
        {
            return;
        }

        _hoverTimer?.Stop();
        EndTextEditingOnTap(target, button);
        if (inClient)
        {
            _nonClientMouseControl = null;
            target.NTDispatchMouseDown(target.NTSurfaceToClient(location), button, clicks);
        }
        else
        {
            _nonClientMouseControl = target;
            target.NTOnNonClientMouseDown(target.NTSurfaceToWindow(location), button, clicks);
        }
    }

    /// <summary>How many times a mouse button went up in the windows of this thread.</summary>
    [field: ThreadStatic]
    internal static int ReleasesSeen { get; private set; }

    void IPlatformWindowSink.OnMouseUp(Point location, MouseButtons button)
    {
        ReleasesSeen++;
        using NTPointerInput.DispatchScope pointer = NTPointerInput.Dispatch();
        if (IsDisposed || ModalBlocked)
        {
            return;
        }

        if (NTDragDrop.IsDragging)
        {
            NTDragDrop.OnMouseUp(this, location, button);
            return;
        }

        Control? target = NTWindowManager.CaptureControl is { } capture && capture.NTTopLevel == this
            ? capture
            : HitTest(location, out _);
        if (target is null || !target.NTCanReceiveMouse)
        {
            return;
        }

        if (Application.FilterMouseMessage(MouseUpMessage(button), target, target.NTSurfaceToClient(location), button))
        {
            return;
        }

        if (_nonClientMouseControl == target)
        {
            _nonClientMouseControl = null;
            target.NTOnNonClientMouseUp(target.NTSurfaceToWindow(location), button);
        }
        else
        {
            target.NTOnMouseUp(target.NTSurfaceToClient(location), button);
        }

        // The mouse may now be over another control.
        _lastMousePosition = new(int.MinValue, int.MinValue);
        if (!IsDisposed && _mouseInside)
        {
            ((IPlatformWindowSink)this).OnMouseMove(location);
        }
    }

    void IPlatformWindowSink.OnMouseWheel(Point location, int deltaX, int deltaY)
    {
        using NTPointerInput.DispatchScope pointer = NTPointerInput.Dispatch();
        if (IsDisposed || ModalBlocked)
        {
            return;
        }

        // Windows sends the wheel to the focused control; since Windows 10 it goes to the control under the mouse.
        // Windows Forms then bubbles unhandled wheel messages to the parent.
        Control? target = HitTest(location, out _);
        if (target is null)
        {
            return;
        }

        if (Application.FilterMouseMessage(deltaY != 0 ? Message.WM_MOUSEWHEEL : Message.WM_MOUSEHWHEEL, target, target.NTSurfaceToClient(location), 0))
        {
            return;
        }

        // A pinch's notch goes to the nearest control that zooms with it, or nowhere: it does not scroll.
        bool pinch = NTTouchInput.IsPinchNotch;
        for (Control? c = target; c is not null; c = c.ParentInternal)
        {
            if (!c.NTCanReceiveMouse || (pinch && !c.NTTakesPinch))
            {
                continue;
            }

            if (pinch)
            {
                c.NTOnMouseWheel(c.NTSurfaceToClient(location), deltaX, deltaY);
                break;
            }

            if (c.NTOnMouseWheel(c.NTSurfaceToClient(location), deltaX, deltaY))
            {
                break;
            }
        }
    }

    void IPlatformWindowSink.OnMouseLeave()
    {
        using NTPointerInput.DispatchScope pointer = NTPointerInput.Dispatch();
        if (IsDisposed)
        {
            return;
        }

        _mouseInside = false;
        _lastMousePosition = new(int.MinValue, int.MinValue);
        ToolTip.NTOnMouseLeave(this);
        if (NTWindowManager.CaptureControl is null)
        {
            UpdateMouseControl(null);
        }
    }

    private void UpdateMouseControl(Control? control)
    {
        if (_mouseControl == control)
        {
            return;
        }

        Control? old = _mouseControl;
        _mouseControl = control;
        _hoverTimer?.Stop();
        _hoverCandidate = null;
        if (old is not null && !old.IsDisposed)
        {
            old.NTOnMouseLeave();
        }

        control?.NTOnMouseEnter();
    }

    /// <summary>Called when a control is removed from the tree or hidden while the mouse is over it.</summary>
    internal void OnControlRemoved(Control control)
    {
        if (_mouseControl is not null && (_mouseControl == control || control.Contains(_mouseControl)))
        {
            _mouseControl = null;
            _lastMousePosition = new(int.MinValue, int.MinValue);
        }

        if (LastFocused is not null && (LastFocused == control || control.Contains(LastFocused)))
        {
            LastFocused = null;
        }
    }

    private void RestartHoverTimer(Control target)
    {
        if (_hoverCandidate == target && target.NTHoverFired)
        {
            return;
        }

        _hoverCandidate = target;
        _hoverTimer ??= new NTTimer(OnHoverTimer);
        _hoverTimer.Interval = NTPlatform.Current.Metrics.MouseHoverTime;
        _hoverTimer.Start();
    }

    private void OnHoverTimer()
    {
        _hoverTimer?.Stop();
        Control? candidate = _hoverCandidate;
        if (candidate is not null && candidate == _mouseControl && !candidate.IsDisposed && !candidate.NTHoverFired)
        {
            candidate.NTOnMouseHover();
        }
    }

    private void SetCursor(Control control)
    {
        Cursor cursor = Application.UseWaitCursor || control.UseWaitCursor ? Cursors.WaitCursor : control.NTCurrentCursor;
        SetCursor(cursor);
    }

    internal void SetCursor(Cursor cursor)
    {
        NTWindowManager.CurrentCursorInternal = cursor;
        if (NTWindowManager.CursorHidden)
        {
            Window.SetCursor(PlatformCursorShape.Hidden);
        }
        else
        {
            Window.SetCursor(cursor.Shape, cursor.Bitmap, cursor.HotSpot);
        }
    }

    private static int MouseDownMessage(MouseButtons button, int clicks) => button switch
    {
        MouseButtons.Left => clicks > 1 ? Message.WM_LBUTTONDBLCLK : Message.WM_LBUTTONDOWN,
        MouseButtons.Right => clicks > 1 ? Message.WM_RBUTTONDBLCLK : Message.WM_RBUTTONDOWN,
        MouseButtons.Middle => clicks > 1 ? Message.WM_MBUTTONDBLCLK : Message.WM_MBUTTONDOWN,
        _ => Message.WM_XBUTTONDOWN,
    };

    private static int MouseUpMessage(MouseButtons button) => button switch
    {
        MouseButtons.Left => Message.WM_LBUTTONUP,
        MouseButtons.Right => Message.WM_RBUTTONUP,
        MouseButtons.Middle => Message.WM_MBUTTONUP,
        _ => Message.WM_XBUTTONUP,
    };

    // ---------------------------------------------------------------------------------------------------------
    // Keyboard
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The control that receives keyboard input in this window.</summary>
    private Control KeyboardTarget
    {
        get
        {
            Control? focused = NTWindowManager.FocusedControl;
            if (focused is not null && focused.NTTopLevel == this && !focused.IsDisposed)
            {
                return focused;
            }

            // Popups (menus, dropdowns) receive the keyboard while they are open even though they are not active.
            return NTWindowManager.KeyboardPopup?.Root ?? Root;
        }
    }

    void IPlatformWindowSink.OnKeyDown(Keys keyData, bool repeat)
    {
        if (IsDisposed || ModalBlocked)
        {
            return;
        }

        _suppressKeyPress = false;

        // The keyboard move/size loop of the system menu (DefWindowProc's modal loop) takes every key.
        if (NTSystemMenu.Tracking is { } tracking && tracking.ProcessKey(keyData))
        {
            _suppressKeyPress = true;
            return;
        }

        ToolTip.NTOnKeyDown(keyData);
        Control target = NTWindowManager.KeyboardPopup is { } popup && popup != this ? popup.KeyboardTarget : KeyboardTarget;
        bool alt = (keyData & Keys.Alt) != 0;
        bool processed = NTKeyboard.ProcessKeyDown(target, keyData, alt, out bool suppressKeyPress);
        _suppressKeyPress = suppressKeyPress;
        if (processed || NTPopupManager.OnUnhandledKeyDown(keyData))
        {
            _suppressKeyPress = true;
            return;
        }

        // Characters that platforms do not deliver as text input but Windows sends as WM_CHAR / WM_SYSCHAR.
        char c = NTKeyboard.GetControlCharacter(keyData);
        if (c != '\0' && !_suppressKeyPress)
        {
            target = NTWindowManager.KeyboardPopup is { } p2 && p2 != this ? p2.KeyboardTarget : KeyboardTarget;
            NTKeyboard.ProcessChar(target, c, sysChar: false);
        }
        else if (alt && (keyData & Keys.Control) == 0 && !_suppressKeyPress)
        {
            char mnemonic = NTKeyboard.GetMnemonicCharacter(keyData);
            if (mnemonic != '\0')
            {
                NTKeyboard.ProcessChar(KeyboardTarget, mnemonic, sysChar: true);
                _suppressKeyPress = true;
            }
        }
    }

    void IPlatformWindowSink.OnKeyUp(Keys keyData)
    {
        if (IsDisposed || ModalBlocked)
        {
            return;
        }

        Control target = NTWindowManager.KeyboardPopup is { } popup && popup != this ? popup.KeyboardTarget : KeyboardTarget;
        NTKeyboard.ProcessKeyUp(target, keyData);
    }

    void IPlatformWindowSink.OnTextInput(string text)
    {
        if (IsDisposed || ModalBlocked)
        {
            return;
        }

        if (_suppressKeyPress)
        {
            _suppressKeyPress = false;
            return;
        }

        // Alt+key (without AltGr) produces mnemonics (WM_SYSCHAR), already handled on key down.
        Keys modifiers = Control.ModifierKeys;
        if ((modifiers & Keys.Alt) != 0 && (modifiers & Keys.Control) == 0 && !OperatingSystem.IsMacOS())
        {
            return;
        }

        foreach (char c in text)
        {
            Control target = NTWindowManager.KeyboardPopup is { } popup && popup != this ? popup.KeyboardTarget : KeyboardTarget;
            NTKeyboard.ProcessChar(target, c, sysChar: false);
        }
    }

    void IPlatformWindowSink.OnTextComposition(string text, int cursor, int selectionLength)
    {
        if (!IsDisposed && !ModalBlocked)
        {
            KeyboardTarget.NTOnTextComposition(text, cursor, selectionLength);
        }
    }

    /// <summary>
    ///  Called by the focused text editor when it gets the focus and when its caret moves: tells the platform where the
    ///  caret is (IME candidate window) and whether text is being edited (<see cref="IPlatformWindow.SetTextEditing"/>:
    ///  touch platforms show their on-screen keyboard).
    /// </summary>
    internal void UpdateTextInputArea(Rectangle surfaceCaret)
    {
        if (IsActive)
        {
            Window.StartTextInput(surfaceCaret);
        }

        Control? focused = NTWindowManager.FocusedControl;
        bool editing = focused is not null && focused.NTTopLevel == this && focused.NTAcceptsTextEditing;
        if (editing)
        {
            // The kind of on-screen keyboard (number pad, password, return key...), before the keyboard is shown.
            PlatformTextInputOptions options = NTSoftKeyboard.For(focused);
            if (!_textEditing || options != _textInputOptions)
            {
                _textInputOptions = options;
                Window.SetTextInputOptions(options);
            }
        }

        if (editing != _textEditing || (editing && surfaceCaret != _textEditingCaret))
        {
            _textEditing = editing;
            _textEditingCaret = surfaceCaret;
            Window.SetTextEditing(editing, surfaceCaret);
        }
    }

    /// <summary>The edits and selections the browser's text field reported (<see cref="PlatformTextMirror.Ack"/>).</summary>
    internal int TextMirrorAck { get; private set; }

    // The page sends the field's edits to the window that gets the keys, which is not the box's own window when the box
    // is in a popup that has the keyboard (a search box in a drop-down or palette): the box of either, and the count of
    // applied edits goes to the box's window, whose count the page's field compares (TextBoxBase.NTUpdateTextMirror).
    private TextBoxBase? MirrorTarget
        => !IsDisposed && !ModalBlocked && NTWindowManager.FocusedControl is TextBoxBase { IsDisposed: false } box
            && box.NTTopLevel is { } top && (top == this || top == NTWindowManager.KeyboardPopup)
            ? box
            : null;

    void IPlatformTextMirrorSink.OnTextMirrorEdit(int start, int end, string text)
    {
        TextBoxBase? box = MirrorTarget;
        (box?.NTTopLevel ?? this).TextMirrorAck++;
        box?.NTApplyMirrorEdit(start, end, text);
    }

    void IPlatformTextMirrorSink.OnTextMirrorSelect(int anchor, int caret)
    {
        TextBoxBase? box = MirrorTarget;
        (box?.NTTopLevel ?? this).TextMirrorAck++;
        box?.NTApplyMirrorSelect(anchor, caret);
    }

    void IPlatformTextMirrorSink.OnTextMirrorScroll(int x, int y) => MirrorTarget?.NTApplyMirrorScroll(x, y);

    /// <summary>Called by a text editor that loses the focus: text input stops (and the on-screen keyboard can hide).</summary>
    internal void EndTextInput()
    {
        Window.StopTextInput();
        if (_textEditing)
        {
            _textEditing = false;
            _textEditingCaret = Rectangle.Empty;
            Window.SetTextEditing(false, Rectangle.Empty);
        }
    }

    /// <summary>Whether a control that edits text has the focus (see <see cref="IPlatformWindow.SetTextEditing"/>).</summary>
    internal bool IsTextEditing => _textEditing;

    /// <summary>
    ///  Scrolls the auto-scroll containers of the focused control so that it is visible, e.g. after the window shrank
    ///  to make room for an on-screen keyboard.
    /// </summary>
    internal void ScrollFocusedControlIntoView()
    {
        Control? focused = NTWindowManager.FocusedControl;
        if (focused is null || focused.NTTopLevel != this || focused.IsDisposed)
        {
            return;
        }

        for (Control? parent = focused.ParentInternal; parent is not null; parent = parent.ParentInternal)
        {
            if (parent is ScrollableControl { AutoScroll: true } scrollable)
            {
                scrollable.ScrollControlIntoView(focused);
            }
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Activation
    // ---------------------------------------------------------------------------------------------------------

    internal void SetActive(bool active) => IsActive = active;
}
