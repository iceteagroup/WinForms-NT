// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Numerics;

namespace System.Windows.Forms.Animation;

/// <summary>
///  The visual animation state of one control: the opacity, translation, scale, rotation and clip that the keyframe
///  players running on it compose (a later animation overrides the properties of an earlier one, as in CSS), and the
///  offscreen layer it is composed from while they run.
/// </summary>
/// <remarks>
///  <para>
///   A child control is painted by <see cref="NTPainter"/> at its place in the z-order: while an animation runs, from
///   its layer (its subtree painted once at the device scale, then only where it is invalidated) drawn with the
///   transform, the opacity and the clip; a transform held after the end (a forwards fill) is applied to the normal
///   painting without a layer. Every frame invalidates the union of the old and the new transformed bounds only.
///  </para>
///  <para>
///   A top-level control (a form, a menu, a tooltip) has no parent to be composed in: its window does it
///   (<see cref="NTTopLevelWindow.SetAnimationPresentation"/>): the opacity of the platform window, the translation as
///   a move of the platform window, scale and rotation by presenting the surface transformed inside the window when the
///   window has per-pixel alpha.
///  </para>
/// </remarks>
internal sealed class NTControlVisual
{
    private static readonly List<NTControlVisual> s_all = [];
    private static readonly List<NTControlVisual> s_dirty = [];
    private static int s_committing;

    private readonly List<(NTAnimationPlayer Player, AnimationValues Values)> _entries = [];
    private Bitmap? _layer;
    private float _layerScale;
    private Rectangle _layerDirty;
    private Rectangle _lastBounds;
    private bool _hasLastBounds;

    private NTControlVisual(Control control) => Control = control;

    /// <summary>How many controls have a visual state (a fast check for the hooks of painting, invalidation and hit testing).</summary>
    internal static int ActiveCount => s_all.Count;

    /// <summary>The number of layers painted into (tests).</summary>
    internal static int LayerPaintCount { get; set; }

    internal Control Control { get; }

    internal float Opacity { get; private set; } = 1;

    /// <summary>The translation in logical pixels (pixels and the fraction of the size added).</summary>
    internal PointF Translate { get; private set; }

    internal SizeF Scale { get; private set; } = new(1, 1);

    /// <summary>Degrees, clockwise.</summary>
    internal float Rotate { get; private set; }

    internal PointF Origin { get; private set; } = new(0.5f, 0.5f);

    /// <summary>The visible part, relative to the size; (0, 0, 1, 1) when there is no clip.</summary>
    internal RectangleF Clip { get; private set; } = new(0, 0, 1, 1);

    /// <summary>Whether a player on the control is running (as opposed to values held after the end).</summary>
    internal bool IsRunning
    {
        get
        {
            foreach ((NTAnimationPlayer player, _) in _entries)
            {
                if (player.IsPlaying)
                {
                    return true;
                }
            }

            return false;
        }
    }

    internal bool HasClip => Clip != new RectangleF(0, 0, 1, 1);

    internal bool HasTransform => Translate != PointF.Empty || Scale != new SizeF(1, 1) || Rotate != 0;

    /// <summary>Whether nothing is changed: painted as usual.</summary>
    internal bool IsIdentity => Opacity >= 1 && !HasTransform && !HasClip;

    /// <summary>Whether the transform is a translation by whole logical pixels only (composed pixel for pixel).</summary>
    internal bool IsWholeTranslation => Scale == new SizeF(1, 1) && Rotate == 0
        && Translate.X == MathF.Round(Translate.X) && Translate.Y == MathF.Round(Translate.Y);

    /// <summary>Whether the control is composed from its layer: while it animates, or for a held partial opacity or clip.</summary>
    internal bool UsesLayer => IsRunning || (Opacity > 0 && Opacity < 1) || HasClip;

    /// <summary>The layer (tests).</summary>
    internal Bitmap? Layer => _layer;

    /// <summary>Whether the control takes no input: fully transparent.</summary>
    internal bool IsInvisible => Opacity <= 0.001f;

    internal static NTControlVisual? Of(Control control) => control.NTVisual;

    /// <summary>Sets the values of <paramref name="player"/> (null: it has no effect now) and schedules the update.</summary>
    internal static void SetValues(Control control, NTAnimationPlayer player, AnimationValues? values)
    {
        NTControlVisual? visual = control.NTVisual;
        if (values is not { } v)
        {
            if (visual is not null)
            {
                visual.RemoveEntry(player);
            }

            return;
        }

        if (visual is null)
        {
            visual = new NTControlVisual(control);
            control.NTVisual = visual;
            s_all.Add(visual);
            s_nativeViewsChanged = true;
            NTScrollLayer.OnAnimationStarted(control);
            if (control.ParentInternal is not null && control.Visible && control.NTTopLevel is not null)
            {
                // Where the control was painted untransformed: repainted by the first frame.
                visual._lastBounds = MapInvalidation(control, new Rectangle(control.NTWindowOriginOnSurface, control.Size), includeSelf: false);
                visual._hasLastBounds = !visual._lastBounds.IsEmpty;
            }
        }

        int index = visual._entries.FindIndex(e => e.Player == player);
        if (index >= 0)
        {
            visual._entries[index] = (player, v);
        }
        else
        {
            visual._entries.Add((player, v));
        }

        visual.MarkChanged();
    }

    /// <summary>Removes the values of <paramref name="player"/> from its control.</summary>
    internal static void Remove(Control control, NTAnimationPlayer player) => control.NTVisual?.RemoveEntry(player);

    /// <summary>The player stopped running but keeps its values (a forwards fill): the layer may go.</summary>
    internal static void OnHeld(Control control) => control.NTVisual?.MarkChanged();

    private void RemoveEntry(NTAnimationPlayer player)
    {
        if (_entries.RemoveAll(e => e.Player == player) > 0)
        {
            MarkChanged();
        }
    }

    private void MarkChanged()
    {
        if (!s_dirty.Contains(this))
        {
            s_dirty.Add(this);
        }

        if (s_committing == 0 && !NTAnimationClock.IsTicking)
        {
            CommitAll();
        }
    }

    /// <summary>Applies the values set since the last frame: invalidates the old and new bounds, or updates the window.</summary>
    internal static void CommitAll()
    {
        if (s_dirty.Count == 0)
        {
            NotifyNativeViews();
            return;
        }

        s_committing++;
        try
        {
            NTControlVisual[] dirty = [.. s_dirty];
            s_dirty.Clear();
            foreach (NTControlVisual visual in dirty)
            {
                visual.Commit();
            }
        }
        finally
        {
            s_committing--;
        }

        NotifyNativeViews();
    }

    private static bool s_nativeViewsChanged;

    /// <summary>An animated control appeared or went: the native child views (web views) hide or show again.</summary>
    internal static void NotifyNativeViews()
    {
        if (s_nativeViewsChanged && s_committing == 0)
        {
            s_nativeViewsChanged = false;
            NTWebViewSite.OnAnimationsChanged();
        }
    }

    /// <summary>
    ///  Whether a native child view in <paramref name="control"/> cannot stay live: an ancestor (or the control) is
    ///  composed with a transform, an opacity or a clip, or its window presents a scale or a rotation. The opacity and
    ///  the translation of a top-level window apply to its native children too: they stay live.
    /// </summary>
    internal static bool IsTransformedForNativeViews(Control control)
    {
        Control c = control;
        for (; c.ParentInternal is { } parent; c = parent)
        {
            if (c.NTVisual is { } visual && (visual.IsRunning || !visual.IsIdentity))
            {
                return true;
            }
        }

        return c.NTOwnWindow?.PresentationTransform is not null;
    }

    /// <summary>Only for tests: drops every visual state.</summary>
    internal static void ResetAll()
    {
        foreach (NTControlVisual visual in s_all.ToArray())
        {
            visual.Detach();
        }

        s_all.Clear();
        s_dirty.Clear();
    }

    private void Recompose()
    {
        float opacity = 1;
        PointF translate = PointF.Empty;
        SizeF scale = new(1, 1);
        float rotate = 0;
        PointF origin = new(0.5f, 0.5f);
        RectangleF clip = new(0, 0, 1, 1);
        Size size = Control.Size;

        // Later animations override earlier ones, or add to them (Animation.Composition).
        AnimationValues composed = default;
        bool parentMirrored = Control.ParentInternal?.NTIsMirrored == true;
        bool rightToLeft = parentMirrored || Control.RightToLeft == RightToLeft.Yes;
        foreach ((NTAnimationPlayer player, AnimationValues values) in _entries)
        {
            // Right-to-left: a physical animation is mirrored in a mirrored container (its x axis runs from the right),
            // a flow-relative one (slide-in-start...) whenever the text runs from the right.
            bool mirror = player.Animation?.FlowRelative == true ? rightToLeft : parentMirrored;
            AnimationValues entry = mirror ? values.MirroredHorizontally() : values;
            composed = AnimationValues.Compose(composed, entry, player.Animation?.Composition ?? AnimationComposition.Replace);
        }

        AnimationValues v = composed;
        if (v.Opacity is { } o)
        {
            opacity = (float)Math.Clamp(o, 0, 1);
        }

        if (v.Translate is not null || v.TranslateRelative is not null)
        {
            PointF px = v.Translate ?? PointF.Empty;
            PointF rel = v.TranslateRelative ?? PointF.Empty;
            translate = new PointF(px.X + (rel.X * size.Width), px.Y + (rel.Y * size.Height));
        }

        if (v.Scale is { } s)
        {
            scale = s;
        }

        if (v.Rotate is { } r)
        {
            rotate = (float)r;
        }

        if (v.Origin is { } or)
        {
            origin = or;
        }

        if (v.Clip is { } c)
        {
            clip = RectangleF.Intersect(c, new RectangleF(0, 0, 1, 1));
        }

        Opacity = opacity;
        Translate = translate;
        Scale = scale;
        Rotate = rotate;
        Origin = origin;
        Clip = clip;
    }

    private void Commit()
    {
        if (Control.IsDisposed)
        {
            Detach();
            return;
        }

        Recompose();
        bool done = _entries.Count == 0 || (IsIdentity && !IsRunning);
        if (Control.ParentInternal is null)
        {
            // A top-level control: its window composes it.
            if (Control.NTOwnWindow is { } window)
            {
                if (done)
                {
                    window.SetAnimationPresentation(1, Point.Empty, null);
                }
                else
                {
                    window.SetAnimationPresentation(Opacity, new Point((int)MathF.Round(Translate.X), (int)MathF.Round(Translate.Y)),
                        Scale != new SizeF(1, 1) || Rotate != 0 ? WindowTransform() : null);
                }
            }

            if (done)
            {
                Detach();
            }

            return;
        }

        Rectangle bounds = done ? Rectangle.Empty : CurrentBounds();
        if (Control.NTTopLevel is { } top)
        {
            if (_hasLastBounds)
            {
                top.Invalidate(_lastBounds);
            }

            if (!bounds.IsEmpty)
            {
                top.Invalidate(bounds);
            }
            else if (done && Control.Visible)
            {
                // Painted as usual again.
                top.Invalidate(MapInvalidation(Control, new Rectangle(Control.NTWindowOriginOnSurface, Control.Size), includeSelf: false));
            }
        }

        _lastBounds = bounds;
        _hasLastBounds = !bounds.IsEmpty;
        if (done)
        {
            Detach();
            return;
        }

        if (!UsesLayer)
        {
            ReleaseLayer();
        }
    }

    /// <summary>The surface area the control covers now (transformed, clipped by its ancestors and their visuals).</summary>
    private Rectangle CurrentBounds()
    {
        if (!Control.Visible || IsInvisible)
        {
            return Rectangle.Empty;
        }

        Point origin = Control.NTWindowOriginOnSurface;
        Rectangle local = ClipRectangle();
        Rectangle transformed = TransformBounds(Matrix(origin), new RectangleF(local.X + origin.X, local.Y + origin.Y, local.Width, local.Height), origin);
        if (Control.NTPane is { IsActive: true } pane)
        {
            // With the shadow around it.
            int reach = (int)MathF.Ceiling(pane.Reach * Math.Max(1, Math.Max(MathF.Abs(Scale.Width), MathF.Abs(Scale.Height))));
            transformed.Inflate(reach, reach);
        }

        return MapInvalidation(Control, transformed, includeSelf: false);
    }

    /// <summary>The visible part of the control (window coordinates of the control).</summary>
    internal Rectangle ClipRectangle() => ClipRectangle(Clip);

    /// <summary>The part <paramref name="clip"/> (relative) of the control (window coordinates of the control).</summary>
    private Rectangle ClipRectangle(RectangleF clip)
    {
        Size size = Control.Size;
        if (clip == new RectangleF(0, 0, 1, 1))
        {
            return new Rectangle(Point.Empty, size);
        }

        int left = (int)MathF.Round(clip.Left * size.Width);
        int top = (int)MathF.Round(clip.Top * size.Height);
        int right = (int)MathF.Round(clip.Right * size.Width);
        int bottom = (int)MathF.Round(clip.Bottom * size.Height);
        return Rectangle.FromLTRB(left, top, Math.Max(left, right), Math.Max(top, bottom));
    }

    private void Detach()
    {
        ReleaseLayer();
        _entries.Clear();
        s_nativeViewsChanged |= s_all.Remove(this);
        s_dirty.Remove(this);
        if (Control.NTVisual == this)
        {
            Control.NTVisual = null;
        }
    }

    internal void ReleaseLayer()
    {
        _layer?.Dispose();
        _layer = null;
        _layerDirty = Rectangle.Empty;
    }

    /// <summary>
    ///  The transform from the window coordinates of the control to the surface (logical units), with the window of the
    ///  control at <paramref name="windowOrigin"/>: p' = origin + translate + o + R S (p - o), o the transform origin.
    /// </summary>
    internal Matrix3x2 Matrix(PointF windowOrigin) => Matrix(windowOrigin, mirrored: false);

    /// <summary>
    ///  The transform of <see cref="Matrix(PointF)"/>, or, with <paramref name="mirrored"/>, the same transform seen in
    ///  mirrored coordinates (the x axis running from the right: the client coordinates of a mirrored parent).
    /// </summary>
    private Matrix3x2 Matrix(PointF windowOrigin, bool mirrored)
    {
        Size size = Control.Size;
        float originX = mirrored ? 1 - Origin.X : Origin.X;
        float translateX = mirrored ? -Translate.X : Translate.X;
        float rotate = mirrored ? -Rotate : Rotate;
        Vector2 o = new(originX * size.Width, Origin.Y * size.Height);
        return Matrix3x2.CreateTranslation(-o)
            * Matrix3x2.CreateScale(Scale.Width, Scale.Height)
            * Matrix3x2.CreateRotation(rotate * MathF.PI / 180)
            * Matrix3x2.CreateTranslation(new Vector2(windowOrigin.X + translateX, windowOrigin.Y + Translate.Y) + o);
    }

    /// <summary>The transform of a top-level control in the coordinates of its own surface (logical units), without the translation.</summary>
    private Matrix3x2 WindowTransform()
    {
        Size size = Control.Size;
        Vector2 o = new(Origin.X * size.Width, Origin.Y * size.Height);
        return Matrix3x2.CreateTranslation(-o)
            * Matrix3x2.CreateScale(Scale.Width, Scale.Height)
            * Matrix3x2.CreateRotation(Rotate * MathF.PI / 180)
            * Matrix3x2.CreateTranslation(o);
    }

    /// <summary>The whole pixels covering <paramref name="surfaceRect"/> (untransformed surface coordinates of a control at <paramref name="origin"/>) once transformed.</summary>
    internal static Rectangle TransformBounds(Matrix3x2 matrix, RectangleF surfaceRect, PointF origin)
    {
        if (surfaceRect.Width <= 0 || surfaceRect.Height <= 0)
        {
            return Rectangle.Empty;
        }

        Span<Vector2> corners =
        [
            new(surfaceRect.Left - origin.X, surfaceRect.Top - origin.Y),
            new(surfaceRect.Right - origin.X, surfaceRect.Top - origin.Y),
            new(surfaceRect.Left - origin.X, surfaceRect.Bottom - origin.Y),
            new(surfaceRect.Right - origin.X, surfaceRect.Bottom - origin.Y),
        ];
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        foreach (Vector2 corner in corners)
        {
            Vector2 p = Vector2.Transform(corner, matrix);
            minX = MathF.Min(minX, p.X);
            minY = MathF.Min(minY, p.Y);
            maxX = MathF.Max(maxX, p.X);
            maxY = MathF.Max(maxY, p.Y);
        }

        // Whole pixels, one more around anything that is not a whole translation (the filtered edges).
        bool exact = matrix.M11 == 1 && matrix.M22 == 1 && matrix.M12 == 0 && matrix.M21 == 0
            && matrix.M31 == MathF.Round(matrix.M31) && matrix.M32 == MathF.Round(matrix.M32);
        Rectangle bounds = Rectangle.FromLTRB((int)MathF.Floor(minX), (int)MathF.Floor(minY), (int)MathF.Ceiling(maxX), (int)MathF.Ceiling(maxY));
        return exact ? bounds : Rectangle.Inflate(bounds, 1, 1);
    }

    /// <summary>
    ///  Maps an invalid area of <paramref name="control"/> (untransformed surface coordinates) to the surface area that
    ///  must be repainted: through the layer of the control itself (<paramref name="includeSelf"/>) and of its animated
    ///  ancestors, which are marked invalid there, and clipped by the client areas of the ancestors.
    /// </summary>
    internal static Rectangle MapInvalidation(Control control, Rectangle surfaceRect, bool includeSelf)
    {
        Rectangle rect = surfaceRect;
        Control current = control;
        if (includeSelf && current.NTVisual is { } self && current.ParentInternal is not null)
        {
            rect = self.MapThrough(rect);
        }

        while (current.ParentInternal is { } parent && !rect.IsEmpty)
        {
            rect.Intersect(new Rectangle(parent.NTClientOriginOnSurface, parent.ClientSize));
            if (parent.NTVisual is { } visual && parent.ParentInternal is not null && !rect.IsEmpty)
            {
                rect = visual.MapThrough(rect);
            }

            current = parent;
        }

        return rect;
    }

    /// <summary>Marks <paramref name="surfaceRect"/> (inside the control, untransformed) invalid in the layer and returns where it is on the surface.</summary>
    private Rectangle MapThrough(Rectangle surfaceRect)
    {
        Point origin = Control.NTWindowOriginOnSurface;
        Rectangle local = surfaceRect;
        local.Offset(-origin.X, -origin.Y);
        local.Intersect(new Rectangle(Point.Empty, Control.Size));
        if (local.IsEmpty)
        {
            return Rectangle.Empty;
        }

        if (_layer is not null)
        {
            _layerDirty = _layerDirty.IsEmpty ? local : Rectangle.Union(_layerDirty, local);
        }

        if (IsInvisible)
        {
            return Rectangle.Empty;
        }

        local.Intersect(ClipRectangle());
        return local.IsEmpty
            ? Rectangle.Empty
            : TransformBounds(Matrix(origin), new RectangleF(local.X + origin.X, local.Y + origin.Y, local.Width, local.Height), origin);
    }

    /// <summary>Marks the layers of the controls of <paramref name="window"/> invalid (theme changes, a full repaint).</summary>
    internal static void OnWindowInvalidated(NTTopLevelWindow window)
    {
        foreach (NTControlVisual visual in s_all)
        {
            if (visual._layer is not null && visual.Control.NTTopLevel == window)
            {
                visual._layerDirty = new Rectangle(Point.Empty, visual.Control.Size);
            }
        }
    }

    /// <summary>
    ///  Whether a scroll in <paramref name="control"/> must repaint instead of moving pixels: an animation runs in its
    ///  window, or a transformed control outside it may be drawn over the area.
    /// </summary>
    internal static bool BlocksPixelScroll(Control control)
    {
        NTTopLevelWindow? window = control.NTTopLevel;
        foreach (NTControlVisual visual in s_all)
        {
            if (visual.Control.NTTopLevel != window || visual.Control.ParentInternal is null)
            {
                continue;
            }

            if (visual.IsRunning)
            {
                return true;
            }

            bool inside = false;
            for (Control? c = visual.Control.ParentInternal; c is not null; c = c.ParentInternal)
            {
                if (c == control)
                {
                    inside = true;
                    break;
                }
            }

            if (!inside)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///  Maps a point of the parent's client area (as the hit test sees it) to the untransformed client coordinates of
    ///  the parent: where the point is on the control before the transform. <see langword="null"/> when the point is
    ///  outside the visible (clipped) part.
    /// </summary>
    internal Point? InverseMapParentPoint(Point parentClientPoint)
    {
        // In a mirrored parent, the client coordinates run from the right: the transform (and the clip) seen mirrored.
        bool mirrored = Control.ParentInternal?.NTIsMirrored == true;
        Point location = Control.Location;
        Matrix3x2 matrix = Matrix(location, mirrored);
        if (!Matrix3x2.Invert(matrix, out Matrix3x2 inverse))
        {
            return null;
        }

        Vector2 local = Vector2.Transform(new Vector2(parentClientPoint.X + 0.5f, parentClientPoint.Y + 0.5f), inverse);
        Point p = new((int)MathF.Floor(local.X), (int)MathF.Floor(local.Y));
        RectangleF clip = mirrored ? new RectangleF(1 - Clip.Right, Clip.Y, Clip.Width, Clip.Height) : Clip;
        if (!ClipRectangle(clip).Contains(p))
        {
            return null;
        }

        return new Point(location.X + p.X, location.Y + p.Y);
    }

    /// <summary>
    ///  Maps a surface point to the untransformed surface coordinates of <paramref name="control"/>: through the inverse
    ///  transforms of its animated ancestors and of itself, outermost first (the coordinates of mouse events).
    /// </summary>
    internal static Point UntransformSurfacePoint(Control control, Point surfacePoint)
    {
        List<NTControlVisual>? chain = null;
        for (Control? c = control; c is not null; c = c.ParentInternal)
        {
            if (c.NTVisual is { } visual && c.ParentInternal is not null && !visual.IsIdentity)
            {
                (chain ??= []).Add(visual);
            }
        }

        if (chain is null)
        {
            return surfacePoint;
        }

        Vector2 p = new(surfacePoint.X + 0.5f, surfacePoint.Y + 0.5f);
        for (int i = chain.Count - 1; i >= 0; i--)
        {
            NTControlVisual visual = chain[i];
            Point origin = visual.Control.NTWindowOriginOnSurface;
            if (Matrix3x2.Invert(visual.Matrix(origin), out Matrix3x2 inverse))
            {
                Vector2 local = Vector2.Transform(p, inverse);
                p = new Vector2(local.X + origin.X, local.Y + origin.Y);
            }
        }

        return new Point((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y));
    }

    /// <summary>The inverse of <see cref="UntransformSurfacePoint"/>: where an untransformed surface point of <paramref name="control"/> is drawn.</summary>
    internal static Point TransformSurfacePoint(Control control, Point surfacePoint)
    {
        Vector2 p = new(surfacePoint.X + 0.5f, surfacePoint.Y + 0.5f);
        for (Control? c = control; c is not null; c = c.ParentInternal)
        {
            if (c.NTVisual is { } visual && c.ParentInternal is not null && !visual.IsIdentity)
            {
                Point origin = c.NTWindowOriginOnSurface;
                p = Vector2.Transform(new Vector2(p.X - origin.X, p.Y - origin.Y), visual.Matrix(origin));
            }
        }

        return new Point((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y));
    }

    // ---------------------------------------------------------------------------------------------------------
    // Painting
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  The layer of the control at <paramref name="scale"/>, painted where it is invalid (the whole of it when it is new).
    ///  <paramref name="paint"/> paints the control's tree into a graphics in the window coordinates of the control.
    /// </summary>
    internal Bitmap EnsureLayer(float scale, Action<Graphics, Rectangle> paint)
    {
        Size size = NTTopLevelWindow.ToDeviceSize(new Size(Math.Max(1, Control.Width), Math.Max(1, Control.Height)), scale);
        if (_layer is null || _layer.Size != size || _layerScale != scale)
        {
            _layer?.Dispose();
            _layer = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
            _layerScale = scale;
            _layerDirty = new Rectangle(Point.Empty, Control.Size);
        }

        Rectangle dirty = Rectangle.Intersect(_layerDirty, new Rectangle(Point.Empty, Control.Size));
        _layerDirty = Rectangle.Empty;
        if (dirty.Width > 0 && dirty.Height > 0)
        {
            Rectangle deviceDirty = NTTopLevelWindow.ToDeviceRectangle(dirty, scale);
            deviceDirty.Intersect(new Rectangle(Point.Empty, size));
            if (scale != 1f)
            {
                dirty = Rectangle.Intersect(NTTopLevelWindow.FromDeviceRectangle(deviceDirty, scale), new Rectangle(Point.Empty, Control.Size));
            }

            using Graphics g = NTTopLevelWindow.CreateScaledGraphics(_layer, scale, deviceDirty);
            g.SetClip(dirty);
            g.Clear(Color.Transparent);
            LayerPaintCount++;
            paint(g, dirty);
        }

        return _layer;
    }

    /// <summary>An <see cref="ImageAttributes"/> that multiplies the alpha by <paramref name="opacity"/>.</summary>
    internal static ImageAttributes OpacityAttributes(float opacity)
    {
        ImageAttributes attributes = new();
        attributes.SetColorMatrix(new ColorMatrix { Matrix33 = opacity });
        return attributes;
    }
}
