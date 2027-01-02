// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using System.Windows.Forms.Animation;

namespace System.Windows.Forms;

internal static partial class NTPainter
{
    /// <summary>
    ///  Paints an animated child (<see cref="NTControlVisual"/>) at its place in the z-order: from its layer (its subtree
    ///  painted at the device scale, repainted only where invalid) with the transform, the opacity and the clip while an
    ///  animation runs, or, for values held after the end, the normal painting through the transform.
    /// </summary>
    /// <param name="child">The animated control.</param>
    /// <param name="visual">Its visual state.</param>
    /// <param name="g">The graphics being painted (logical units).</param>
    /// <param name="origin">The untransformed position of the control's window in <paramref name="g"/>.</param>
    /// <param name="clip">The area being painted, in <paramref name="g"/>.</param>
    private static void PaintAnimated(Control child, NTControlVisual visual, Graphics g, Point origin, Rectangle clip)
    {
        if (visual.IsInvisible || child.Width <= 0 || child.Height <= 0)
        {
            return;
        }

        if (visual.IsIdentity && !visual.UsesLayer)
        {
            if (child.NTPane is { } still)
            {
                PaintMaterial(child, still, g, origin, clip);
            }

            PaintTree(child, g, origin, clip);
            return;
        }

        Matrix3x2 matrix = visual.Matrix(origin);
        Rectangle local = visual.ClipRectangle();
        if (IsVoid(local))
        {
            return;
        }

        Rectangle bounds = NTControlVisual.TransformBounds(matrix, new RectangleF(origin.X + local.X, origin.Y + local.Y, local.Width, local.Height), origin);
        Rectangle visible = Rectangle.Intersect(bounds, clip);
        if (IsVoid(visible))
        {
            return;
        }

        // The pre-painted scroll margin copies surface pixels: not under a transform.
        using NTScrollLayer.ComposeDisabledScope noCompose = NTScrollLayer.DisableCompose();
        if (child.NTPane is { } pane)
        {
            PaintAnimatedMaterial(child, pane, visual, g, matrix, clip);
        }

        if (visual.UsesLayer)
        {
            PaintFromLayer(child, visual, g, matrix, local, clip);
        }
        else
        {
            PaintTransformed(child, visual, g, origin, matrix, visible, clip);
        }
    }

    /// <summary>
    ///  The glass of an animated control, on the picture behind it and not in the layer: where the control is now, and
    ///  mixed with that picture when it is fading.
    /// </summary>
    private static void PaintAnimatedMaterial(Control child, NTMaterialPane pane, NTControlVisual visual, Graphics g, Matrix3x2 matrix, Rectangle clip)
    {
        Rectangle whole = new(Point.Empty, child.Size);
        Rectangle area = NTControlVisual.TransformBounds(matrix, Rectangle.Inflate(whole, pane.Reach, pane.Reach), PointF.Empty);
        area.Intersect(clip);
        if (IsVoid(area))
        {
            return;
        }

        bool behind = t_paintingLayer == 0 && matrix.M12 == 0 && matrix.M21 == 0;
        Bitmap? before = null;
        if (visual.Opacity < 1)
        {
            before = NTScrollLayer.CopySurface(g, area, CurrentDeviceScale);
        }

        g.ResetTransform();
        g.ResetClip();
        g.SetClip(area);
        GraphicsState state = g.Save();
        using (Matrix transform = new(matrix.M11, matrix.M12, matrix.M21, matrix.M22, matrix.M31, matrix.M32))
        {
            g.MultiplyTransform(transform);
        }

        if (visual.HasClip)
        {
            g.SetClip(visual.ClipRectangle(), CombineMode.Intersect);
        }

        pane.Paint(g, whole, behind);
        g.Restore(state);
        if (before is null)
        {
            return;
        }

        using (before)
        using (ImageAttributes attributes = NTControlVisual.OpacityAttributes(1 - visual.Opacity))
        {
            Rectangle device = NTTopLevelWindow.ToDeviceRectangle(area, CurrentDeviceScale);
            float scale = CurrentDeviceScale;
            RectangleF destination = new(device.X / scale, device.Y / scale, before.Width / scale, before.Height / scale);
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(
                before,
                [destination.Location, new PointF(destination.Right, destination.Y), new PointF(destination.X, destination.Bottom)],
                new RectangleF(0, 0, before.Width, before.Height),
                GraphicsUnit.Pixel,
                attributes);
            g.PixelOffsetMode = PixelOffsetMode.Default;
            g.InterpolationMode = InterpolationMode.Default;
        }
    }

    private static void PaintFromLayer(Control child, NTControlVisual visual, Graphics g, Matrix3x2 matrix, Rectangle local, Rectangle clip)
    {
        float scale = CurrentDeviceScale;
        float previousScale = t_deviceScale;
        PointF previousSnap = t_snap;
        Bitmap layer;
        t_paintingLayer++;
        try
        {
            layer = visual.EnsureLayer(scale, (lg, dirty) => PaintTree(child, lg, Point.Empty, dirty, scale));
        }
        finally
        {
            t_paintingLayer--;
        }

        t_deviceScale = previousScale;
        t_snap = previousSnap;

        // The visible part of the layer, at its transformed place (the three points of the parallelogram).
        PointF[] destination =
        [
            Transform(local.Left, local.Top),
            Transform(local.Right, local.Top),
            Transform(local.Left, local.Bottom),
        ];
        RectangleF source = new(local.X * scale, local.Y * scale, local.Width * scale, local.Height * scale);
        source.Intersect(new RectangleF(0, 0, layer.Width, layer.Height));

        g.ResetTransform();
        g.ResetClip();
        g.SetClip(clip);
        g.CompositingMode = CompositingMode.SourceOver;
        InterpolationMode interpolation = g.InterpolationMode;
        PixelOffsetMode pixelOffset = g.PixelOffsetMode;
        g.InterpolationMode = visual.IsWholeTranslation ? InterpolationMode.NearestNeighbor : InterpolationMode.Bilinear;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        try
        {
            if (visual.Opacity < 1)
            {
                using ImageAttributes attributes = NTControlVisual.OpacityAttributes(visual.Opacity);
                g.DrawImage(layer, destination, source, GraphicsUnit.Pixel, attributes);
            }
            else
            {
                g.DrawImage(layer, destination, source, GraphicsUnit.Pixel);
            }
        }
        finally
        {
            g.InterpolationMode = interpolation;
            g.PixelOffsetMode = pixelOffset;
        }

        PointF Transform(float x, float y)
        {
            Vector2 p = Vector2.Transform(new Vector2(x, y), matrix);
            return new PointF(p.X, p.Y);
        }
    }

    /// <summary>Values held after the end, opaque and unclipped: the normal painting through the transform, no layer.</summary>
    private static void PaintTransformed(Control child, NTControlVisual visual, Graphics g, Point origin, Matrix3x2 matrix, Rectangle visible, Rectangle clip)
    {
        // matrix maps the window coordinates of the control; the tree is painted with the window at origin.
        Matrix3x2 surface = Matrix3x2.CreateTranslation(-origin.X, -origin.Y) * matrix;
        if (!Matrix3x2.Invert(surface, out Matrix3x2 inverse))
        {
            return;
        }

        // The area to paint, in the untransformed coordinates the tree is painted in.
        Rectangle untransformed = NTControlVisual.TransformBounds(inverse, visible, PointF.Empty);
        untransformed.Intersect(new Rectangle(origin, child.Size));
        if (IsVoid(untransformed))
        {
            return;
        }

        g.ResetTransform();
        g.ResetClip();
        g.SetClip(clip);
        using (Matrix transform = new(surface.M11, surface.M12, surface.M21, surface.M22, surface.M31, surface.M32))
        {
            g.MultiplyTransform(transform);
        }

        GraphicsContainer container = g.BeginContainer();
        try
        {
            PaintTree(child, g, origin, untransformed);
        }
        finally
        {
            g.EndContainer(container);
        }
    }
}
