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
        if (visual.UsesLayer)
        {
            PaintFromLayer(child, visual, g, matrix, local, clip);
        }
        else
        {
            PaintTransformed(child, visual, g, origin, matrix, visible, clip);
        }
    }

    private static void PaintFromLayer(Control child, NTControlVisual visual, Graphics g, Matrix3x2 matrix, Rectangle local, Rectangle clip)
    {
        float scale = CurrentDeviceScale;
        float previousScale = t_deviceScale;
        PointF previousSnap = t_snap;
        Bitmap layer = visual.EnsureLayer(scale, (lg, dirty) => PaintTree(child, lg, Point.Empty, dirty, scale));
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
