// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>
///  Paints a control tree into a <see cref="Graphics"/>: the replacement for WM_NCPAINT/WM_ERASEBKGND/WM_PAINT.
///  Parents paint before their children and children paint bottom to top (the last control of
///  <see cref="Control.Controls"/> first), so overlapping and transparent controls compose naturally.
/// </summary>
/// <remarks>
///  A mirrored control (<see cref="Control.IsMirrored"/>, right-to-left layout) paints its own content (non-client
///  area, client area, after-children pass and overlay scroll indicators) left to right into a scratch buffer, which is
///  flipped horizontally pixel by pixel and composed onto the surface: shapes, borders and scroll bars land exactly
///  where WS_EX_LAYOUTRTL puts them (a geometric mirror transform would shift strokes by one pixel). Text and images are
///  pre-reflected by <see cref="NTMirror.CounterMirror"/> so that they read left to right after the flip. The children
///  of a mirrored control are placed from the right edge of its client area and paint normally on the surface.
/// </remarks>
internal static partial class NTPainter
{
    /// <summary>Surface pixels per logical unit of the graphics being painted (see <see cref="NTTopLevelWindow.DeviceScale"/>).</summary>
    [ThreadStatic]
    private static float t_deviceScale;

    /// <summary>
    ///  Whether a mirrored control is being painted (left to right into a buffer that is then flipped): ClearType text
    ///  takes the opposite subpixel order there (NTTextRendering).
    /// </summary>
    internal static bool PaintingMirrored => t_paintingMirrored > 0;

    [ThreadStatic]
    private static int t_paintingMirrored;

    [ThreadStatic]
    private static Bitmap? t_mirrorBuffer;

    /// <summary>The sub-pixel translation (logical units) applied to the children being painted (see <see cref="ScrollSnap"/>).</summary>
    [ThreadStatic]
    private static PointF t_snap;

    /// <summary>
    ///  The font smoothing of the window being painted when its platform window has its own (a window of a native
    ///  backend in a process whose platform is another, such as a designer's dialog); null otherwise.
    /// </summary>
    [ThreadStatic]
    private static IPlatformTextSmoothing? t_textSmoothing;

    internal static IPlatformTextSmoothing? CurrentTextSmoothing => t_textSmoothing;

    /// <summary>The device scale of the graphics being painted (1 outside a paint).</summary>
    internal static float CurrentDeviceScale => t_deviceScale > 0 ? t_deviceScale : 1f;

    /// <summary>The scroll snap translation (logical units) applied outside the current container (see <see cref="ScrollSnap"/>).</summary>
    internal static PointF CurrentSnap => t_snap;

    /// <summary>Runs <paramref name="paint"/> with <see cref="CurrentDeviceScale"/> set (painting outside a tree: window overlays).</summary>
    internal static void WithDeviceScale(float deviceScale, Action paint)
    {
        float previous = t_deviceScale;
        PointF previousSnap = t_snap;
        t_deviceScale = deviceScale;
        t_snap = PointF.Empty;
        try
        {
            paint();
        }
        finally
        {
            t_deviceScale = previous;
            t_snap = previousSnap;
        }
    }

    /// <summary>
    ///  Paints <paramref name="control"/> and its children. <paramref name="origin"/> is the position of the control's
    ///  window (top-left of its non-client area) in device coordinates; <paramref name="clip"/> is in device
    ///  coordinates. <paramref name="deviceScale"/> is the scale of <paramref name="g"/> (surface pixels per unit).
    /// </summary>
    internal static void PaintTree(Control control, Graphics g, Point origin, Rectangle clip, float deviceScale)
    {
        float previous = t_deviceScale;
        PointF previousSnap = t_snap;
        IPlatformTextSmoothing? previousSmoothing = t_textSmoothing;
        t_deviceScale = deviceScale;
        t_snap = PointF.Empty;
        t_textSmoothing = control.NTTopLevel?.Window as IPlatformTextSmoothing;

        // The theme of the part being painted (Application.SetTheme(Control, ...)): the theme of the control or of what
        // it belongs to; the controls inside with their own theme switch to it below.
        using NTTheme.Scope scope = NTTheme.Enter(control);
        try
        {
            PaintTree(control, g, origin, clip);
        }
        finally
        {
            t_deviceScale = previous;
            t_snap = previousSnap;
            t_textSmoothing = previousSmoothing;
        }
    }

    /// <summary>
    ///  Themes with inset fields: the shadows of the field over its content (not into a scroll layer, which moves).
    /// </summary>
    private static void PaintWell(Control control, Graphics g, Point origin, Rectangle visible, Region? region)
    {
        if (control.NTIsWell && NTBorders.HasWells && !NTScrollLayer.IsPaintingLayerOf(control))
        {
            SetState(g, visible, region, origin);
            control.NTPaintWell(g);
        }
    }

    private static void PaintTree(Control control, Graphics g, Point origin, Rectangle clip)
    {
        if (!control.Visible && !control.NTPaintingHidden)
        {
            return;
        }

        using NTTheme.Scope scope = NTTheme.HasControlThemes && NTTheme.GetControlTheme(control) is { } theme ? NTTheme.Enter(theme) : default;

        Rectangle bounds = new(origin, control.Size);
        Rectangle visible = Rectangle.Intersect(bounds, clip);
        if (IsVoid(visible) || control.NTIsUpdating)
        {
            return;
        }

        Region? region = control.Region;
        bool mirrored = control.NTIsMirrored;

        // Non-client area: borders, scrollbars, form caption. (Logical window coordinates.)
        Rectangle client = control.NTClientRectangleInWindow;
        Rectangle clientDevice = mirrored
            ? new(origin.X + control.Width - client.Right, origin.Y + client.Y, client.Width, client.Height)
            : new(origin.X + client.X, origin.Y + client.Y, client.Width, client.Height);
        Rectangle clientVisible = Rectangle.Intersect(visible, clientDevice);

        if (mirrored)
        {
            PaintMirrored(control, g, origin, visible, clientVisible, region, client, afterChildren: false);
            if (IsVoid(clientVisible))
            {
                PaintWell(control, g, origin, visible, region);
                return;
            }

            PaintChildren(control, g, clientDevice, clientVisible, mirrored);
        }
        else
        {
            if (client != new Rectangle(Point.Empty, control.Size))
            {
                SetState(g, visible, region, origin);
                Paint(control, () => control.NTPaintNonClient(g));
            }

            if (IsVoid(clientVisible))
            {
                PaintWell(control, g, origin, visible, region);
                return;
            }

            // The control being scrolled with a pre-painted margin: its content is copied from the layer when it has it.
            if (!NTScrollLayer.IsOwner(control) || !NTScrollLayer.TryCompose(control, g, clientVisible))
            {
                PaintClientAndChildren(control, g, origin, client, clientDevice, clientVisible, region);
            }
        }

        PaintWell(control, g, origin, visible, region);

        bool overlay = control.NTOverlayScrollBars is { Count: > 0 } && Application.NTUsesOverlayScrollBars
            && !NTScrollLayer.IsPaintingLayerOf(control);
        if (mirrored)
        {
            if (control.NTPaintsAfterChildren || overlay)
            {
                PaintMirrored(control, g, origin, visible, clientVisible, region, client, afterChildren: true);
            }

            return;
        }

        // Some controls paint over their children (focus adorners, drag feedback...).
        if (control.NTPaintsAfterChildren)
        {
            SetState(g, clientVisible, region, origin);
            g.TranslateTransform(client.X, client.Y);
            Rectangle clipInClient = new(clientVisible.X - clientDevice.X, clientVisible.Y - clientDevice.Y, clientVisible.Width, clientVisible.Height);
            using PaintEventArgs e = new(g, clipInClient);
            Paint(control, () => control.NTPaintAfterChildren(e));
        }

        // Overlay scroll indicators (mobile scroll bars), above the content and the children.
        if (overlay)
        {
            SetState(g, clientVisible, region, origin);
            g.TranslateTransform(client.X, client.Y);
            PaintOverlayScrollBars(control, g);
        }
    }

    /// <summary>Paints the client area of a control that is not mirrored, then its children, within <paramref name="clientVisible"/>.</summary>
    private static void PaintClientAndChildren(Control control, Graphics g, Point origin, Rectangle client, Rectangle clientDevice, Rectangle clientVisible, Region? region)
    {
        SetState(g, clientVisible, region, origin);
        g.TranslateTransform(client.X, client.Y);
        Rectangle clipInClient = new(clientVisible.X - clientDevice.X, clientVisible.Y - clientDevice.Y, clientVisible.Width, clientVisible.Height);
        using (PaintEventArgs e = new(g, clipInClient))
        {
            Paint(control, () => control.NTPaintClient(e));
        }

        if (ScrollSnap(control, clientDevice) is not { } snap)
        {
            PaintChildren(control, g, clientDevice, clientVisible, mirrored: false);
            return;
        }

        // The children of a scrolled control at a fractional scale, moved by less than a device pixel so that the
        // content lands on the device pixel grid (see ScrollSnap). The clip of the client area is set outside the
        // container, where it is not moved: the children cover exactly the pixels of the client area they did before.
        // Inside, their clips are moved with them, so the area they are clipped to is a logical pixel larger.
        SetState(g, clientVisible, region, origin);
        g.ResetTransform();
        g.TranslateTransform(snap.X - t_snap.X, snap.Y - t_snap.Y);
        GraphicsContainer container = g.BeginContainer();
        PointF previousSnap = t_snap;
        t_snap = snap;
        try
        {
            PaintChildren(control, g, clientDevice, Rectangle.Inflate(clientVisible, 1, 1), mirrored: false);
        }
        finally
        {
            t_snap = previousSnap;
            g.EndContainer(container);
        }
    }

    /// <summary>
    ///  The translation (logical units, from the surface) that puts the content of <paramref name="control"/>, a
    ///  <see cref="ScrollableControl"/> that scrolls, at a whole device pixel at a fractional device scale; null when
    ///  there is none. Scrolling moves the pixels already drawn by the difference of the rounded device positions of the
    ///  content (<see cref="NTTopLevelWindow.ScrollSurface"/>): content painted at its exact (fractional) device position
    ///  was up to a device pixel away from the pixels moved next to it, so the strips uncovered by a slow scroll (one
    ///  logical pixel at a time) were painted at a different sub-pixel phase each, and text built from them came out
    ///  with repeated or missing rows. Painted at the rounded position, a repaint and moved pixels are the same.
    /// </summary>
    private static PointF? ScrollSnap(Control control, Rectangle clientDevice)
    {
        float scale = t_deviceScale;
        if (scale <= 0 || scale == MathF.Floor(scale) || control is not ScrollableControl scrollable)
        {
            return null;
        }

        Rectangle display = scrollable.NTDisplayRectangle;
        Size client = scrollable.ClientSize;

        // A control that does not scroll keeps a display rectangle that means nothing (its default size, 200 x 100 for a
        // panel made smaller since): its children stay at their exact position, or a row of its background showed
        // between them and what is next to it.
        bool horizontal = display.X != 0 || (display.Width > client.Width && (scrollable.AutoScroll || scrollable.HorizontalScroll.Visible));
        bool vertical = display.Y != 0 || (display.Height > client.Height && (scrollable.AutoScroll || scrollable.VerticalScroll.Visible));
        if (!horizontal && !vertical)
        {
            return null;
        }

        // The content origin in the coordinates being painted (the surface, or the reference surface of the scroll
        // layer: NTScrollLayer.PaintBand paints the content of its owner at the same position whatever the band).
        Point content = scrollable.NTPlacedContentLocation(display.Location);
        float x = horizontal ? Snap(clientDevice.X + content.X, scale) : 0;
        float y = vertical ? Snap(clientDevice.Y + content.Y, scale) : 0;
        PointF snap = new(x + (horizontal ? 0 : t_snap.X), y + (vertical ? 0 : t_snap.Y));
        return snap == t_snap ? null : snap;

        // The rounding of NTTopLevelWindow.ScrollSurface (and NTScrollLayer), so that the positions agree exactly.
        static float Snap(int logical, float scale)
        {
            float exact = logical * scale;
            return (float)((Math.Round(exact) - exact) / scale);
        }
    }

    /// <summary>Paints the children of a control (bottom to top), then its child windows, within <paramref name="clientVisible"/>.</summary>
    private static void PaintChildren(Control control, Graphics g, Rectangle clientDevice, Rectangle clientVisible, bool mirrored)
    {
        if (control.ChildControls is { } children && children.Count > 0)
        {
            if (NTHalo.MaxReach > 0)
            {
                PaintHalos(control, g, clientDevice, inner: null, clientVisible, mirrored);
            }

            for (int i = children.Count - 1; i >= 0; i--)
            {
                Control child = children[i];
                if (!child.Visible || child.NTIsObscured)
                {
                    continue;
                }

                if (child.NTVisual is { } visual)
                {
                    // An animated child: composed with its opacity, transform and clip (NTPainter.Animation.cs).
                    PaintAnimated(child, visual, g, ChildOrigin(clientDevice, child, mirrored), clientVisible);
                    continue;
                }

                if (child.NTPane is { } pane)
                {
                    PaintMaterial(child, pane, g, ChildOrigin(clientDevice, child, mirrored), clientVisible);
                }

                PaintTree(child, g, ChildOrigin(clientDevice, child, mirrored), clientVisible);
            }
        }

        // Child windows that are not in Controls (NativeWindow children such as the ErrorProvider window), on top.
        if (control.NTChildWindows is { } windows)
        {
            for (int i = 0; i < windows.Count; i++)
            {
                Control window = windows[i];
                if (window.Visible)
                {
                    PaintTree(window, g, ChildOrigin(clientDevice, window, mirrored), clientVisible);
                }
            }
        }
    }

    /// <summary>More than 0 while the tree is painted into a layer, which does not have the picture behind it.</summary>
    [ThreadStatic]
    private static int t_paintingLayer;

    /// <summary>Draws the glass of a control (or the solid surface in its place) on what is painted so far; its shadow is around it.</summary>
    private static void PaintMaterial(Control child, NTMaterialPane pane, Graphics g, Point origin, Rectangle clip)
    {
        if (child.Width <= 0 || child.Height <= 0 || !Rectangle.Inflate(new Rectangle(origin, child.Size), pane.Reach, pane.Reach).IntersectsWith(clip))
        {
            return;
        }

        SetState(g, clip, region: null, origin);
        pane.Paint(g, new Rectangle(Point.Empty, child.Size), behind: t_paintingLayer == 0);
    }

    /// <summary>
    ///  Paints the shadows raised controls cast on their surroundings (<see cref="Control.NTHalo"/>), below the children.
    ///  The ones that leave a container (a row of buttons without padding) continue on what is around the container, when
    ///  it has the same surface: then <paramref name="inner"/> is the part of the container that shows.
    /// </summary>
    private static void PaintHalos(Control container, Graphics g, Rectangle containerDevice, Rectangle? inner, Rectangle clientVisible, bool mirrored)
    {
        Control.ControlCollection children = container.ChildControls!;
        for (int i = children.Count - 1; i >= 0; i--)
        {
            Control child = children[i];
            if (!child.Visible || child.NTVisual is not null || (NTTheme.HasControlThemes && NTTheme.GetControlTheme(child) is not null))
            {
                continue;
            }

            Rectangle bounds = new(ChildOrigin(containerDevice, child, mirrored), child.Size);
            if (child.NTHalo is { } halo)
            {
                // Out of a container only when the control is wholly in it (it may be scrolled).
                Rectangle reached = Rectangle.Inflate(bounds, halo.Reach, halo.Reach);
                if (reached.IntersectsWith(clientVisible) && (inner is not { } area || (area.Contains(bounds) && !area.Contains(reached))))
                {
                    // Not under the control, which draws its own part of them.
                    SetState(g, clientVisible, region: null, bounds.Location);
                    g.ExcludeClip(new Rectangle(Point.Empty, child.Size));
                    halo.Paint(g);
                }

                continue;
            }

            if (child.ChildControls is { Count: > 0 } && child.ClientSize == child.Size && child.BackColor == container.BackColor)
            {
                PaintHalos(child, g, bounds, inner is { } outer ? Rectangle.Intersect(outer, bounds) : bounds, clientVisible, child.NTIsMirrored);
            }
        }
    }

    /// <summary>The surface position of a child window: measured from the right edge of a mirrored parent's client area.</summary>
    private static Point ChildOrigin(Rectangle parentClientDevice, Control child, bool parentMirrored)
        => parentMirrored
            ? new Point(parentClientDevice.Right - child.Left - child.Width, parentClientDevice.Y + child.Top)
            : new Point(parentClientDevice.X + child.Left, parentClientDevice.Y + child.Top);

    private static void PaintOverlayScrollBars(Control control, Graphics g)
    {
        IReadOnlyList<NTScrollBar> bars = control.NTOverlayScrollBars!;
        for (int i = 0; i < bars.Count; i++)
        {
            NTScrollBar bar = bars[i];
            Paint(control, () => bar.PaintOverlay(g));
        }
    }

    /// <summary>
    ///  Paints the own content of a mirrored control (or, with <paramref name="afterChildren"/>, its after-children pass
    ///  and overlay scroll indicators) left to right into the scratch buffer, flips the painted pixels horizontally and
    ///  composes them onto <paramref name="g"/>.
    /// </summary>
    private static void PaintMirrored(Control control, Graphics g, Point origin, Rectangle visible, Rectangle clientVisible, Region? region, Rectangle client, bool afterChildren)
    {
        Rectangle area = afterChildren ? clientVisible : visible;
        if (IsVoid(area))
        {
            return;
        }

        int width = control.Width;
        float scale = t_deviceScale > 0 ? t_deviceScale : 1f;

        // The physical rectangles in the logical (window) coordinates of the control: x mirrored.
        Rectangle logicalVisible = Mirror(area, origin, width);
        Rectangle logicalClientVisible = Mirror(clientVisible, origin, width);
        Size bufferSize = NTTopLevelWindow.ToDeviceSize(new Size(Math.Max(1, width), Math.Max(1, control.Height)), scale);
        Bitmap buffer = EnsureMirrorBuffer(bufferSize);

        // Taken while in use: a nested paint (DrawToBitmap from a paint handler) gets its own buffer.
        t_mirrorBuffer = null;
        t_paintingMirrored++;
        try
        {
            PaintMirrored(control, g, origin, area, logicalVisible, logicalClientVisible, region, client, afterChildren, buffer, bufferSize, scale);
        }
        finally
        {
            t_paintingMirrored--;
            if (t_mirrorBuffer is null)
            {
                t_mirrorBuffer = buffer;
            }
            else
            {
                buffer.Dispose();
            }
        }
    }

    private static void PaintMirrored(
        Control control,
        Graphics g,
        Point origin,
        Rectangle area,
        Rectangle logicalVisible,
        Rectangle logicalClientVisible,
        Region? region,
        Rectangle client,
        bool afterChildren,
        Bitmap buffer,
        Size bufferSize,
        float scale)
    {
        int width = control.Width;
        Rectangle deviceArea = NTTopLevelWindow.ToDeviceRectangle(logicalVisible, scale);
        deviceArea.Intersect(new Rectangle(Point.Empty, bufferSize));
        if (IsVoid(deviceArea))
        {
            return;
        }

        using (Graphics bg = NTTopLevelWindow.CreateScaledGraphics(buffer, scale, deviceArea))
        {
            bg.SetClip(logicalVisible);
            bg.CompositingMode = CompositingMode.SourceCopy;
            bg.Clear(Color.Transparent);
            bg.CompositingMode = CompositingMode.SourceOver;
            using NTMirror.FlippedScope flipped = NTMirror.BeginFlipped(bg);
            if (!afterChildren)
            {
                if (client != new Rectangle(Point.Empty, control.Size))
                {
                    SetState(bg, logicalVisible, region, Point.Empty);
                    Paint(control, () => control.NTPaintNonClient(bg));
                }

                if (!IsVoid(logicalClientVisible))
                {
                    SetState(bg, logicalClientVisible, region, Point.Empty);
                    bg.TranslateTransform(client.X, client.Y);
                    Rectangle clipInClient = new(logicalClientVisible.X - client.X, logicalClientVisible.Y - client.Y, logicalClientVisible.Width, logicalClientVisible.Height);
                    using PaintEventArgs e = new(bg, clipInClient);
                    Paint(control, () => control.NTPaintClient(e));
                }
            }
            else
            {
                if (control.NTPaintsAfterChildren)
                {
                    SetState(bg, logicalClientVisible, region, Point.Empty);
                    bg.TranslateTransform(client.X, client.Y);
                    Rectangle clipInClient = new(logicalClientVisible.X - client.X, logicalClientVisible.Y - client.Y, logicalClientVisible.Width, logicalClientVisible.Height);
                    using PaintEventArgs e = new(bg, clipInClient);
                    Paint(control, () => control.NTPaintAfterChildren(e));
                }

                if (control.NTOverlayScrollBars is { Count: > 0 } && Application.NTUsesOverlayScrollBars)
                {
                    SetState(bg, logicalClientVisible, region, Point.Empty);
                    bg.TranslateTransform(client.X, client.Y);
                    PaintOverlayScrollBars(control, bg);
                }
            }
        }

        FlipRows(buffer, deviceArea);

        // Compose: the flipped pixels of deviceArea belong at the mirrored device columns of the control.
        using Region? mirroredRegion = region is null ? null : MirrorRegion(region, width);
        SetState(g, area, mirroredRegion, origin);
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        RectangleF destination = new(
            (bufferSize.Width - deviceArea.Right) / scale,
            deviceArea.Y / scale,
            deviceArea.Width / scale,
            deviceArea.Height / scale);
        g.DrawImage(buffer, destination, deviceArea, GraphicsUnit.Pixel);
        g.PixelOffsetMode = PixelOffsetMode.Default;
        g.InterpolationMode = InterpolationMode.Default;
    }

    /// <summary>Maps a physical surface rectangle to the logical window coordinates of a mirrored control at <paramref name="origin"/>.</summary>
    private static Rectangle Mirror(Rectangle surfaceRect, Point origin, int width)
        => IsVoid(surfaceRect)
            ? Rectangle.Empty
            : new Rectangle(origin.X + width - surfaceRect.Right, surfaceRect.Y - origin.Y, surfaceRect.Width, surfaceRect.Height);

    /// <summary>The window region of a mirrored control in physical coordinates (relative to its window).</summary>
    private static Region MirrorRegion(Region region, int width)
    {
        Region mirrored = region.Clone();
        using Matrix matrix = new(-1, 0, 0, 1, width, 0);
        mirrored.Transform(matrix);
        return mirrored;
    }

    private static Bitmap EnsureMirrorBuffer(Size size)
    {
        Bitmap? buffer = t_mirrorBuffer;
        if (buffer is null || buffer.Width < size.Width || buffer.Height < size.Height)
        {
            Size grown = buffer is null ? size : new Size(Math.Max(buffer.Width, size.Width), Math.Max(buffer.Height, size.Height));
            buffer?.Dispose();
            t_mirrorBuffer = null;
            buffer = new Bitmap(grown.Width, grown.Height, PixelFormat.Format32bppArgb);
            t_mirrorBuffer = buffer;
        }

        return buffer;
    }

    /// <summary>Reverses the pixels of each row of <paramref name="area"/> in place.</summary>
    private static unsafe void FlipRows(Bitmap buffer, Rectangle area)
    {
        BitmapData data = buffer.LockBits(area, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < area.Height; y++)
            {
                new Span<int>((byte*)data.Scan0 + (long)y * data.Stride, area.Width).Reverse();
            }
        }
        finally
        {
            buffer.UnlockBits(data);
        }
    }

    private static void SetState(Graphics g, Rectangle deviceClip, Region? region, Point origin)
    {
        g.ResetTransform();
        g.ResetClip();
        g.SetClip(deviceClip);
        if (region is not null)
        {
            using Region translated = region.Clone();
            translated.Translate(origin.X, origin.Y);
            g.SetClip(translated, CombineMode.Intersect);
        }

        g.TranslateTransform(origin.X, origin.Y);
        g.PageUnit = GraphicsUnit.Pixel;
        g.SmoothingMode = SmoothingMode.None;
        g.PixelOffsetMode = PixelOffsetMode.Default;
        g.CompositingMode = CompositingMode.SourceOver;
        // SDM's grid-fit hinting snaps glyph advances to whole pixels (uneven spacing): paint with plain anti-aliasing
        // (TextRenderer, the text of the controls, hints small text at unhinted positions: NTTextRendering), or with
        // ClearType where the text of the controls is ClearType (GDI+ draws SystemDefault text with the desktop's
        // ClearType too): the text of controls with UseCompatibleTextRendering and of Paint handlers.
        NTTextRendering.ApplyPaintDefaults(g);
    }

    private static void Paint(Control control, Action paint)
    {
        if (control.NTPaintFailed)
        {
            return;
        }

        try
        {
            paint();
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            // Like Windows Forms: the control is drawn with a red cross from now on and the exception reported.
            control.NTPaintFailed = true;
            control.Invalidate();
            Application.OnThreadException(ex);
        }
    }

    /// <summary>Draws the red cross that replaces a control whose painting failed.</summary>
    internal static void PaintException(Graphics g, Rectangle bounds)
    {
        using Pen pen = new(Color.Red, 2);
        g.FillRectangle(Brushes.White, bounds);
        g.DrawRectangle(pen, bounds.X + 1, bounds.Y + 1, bounds.Width - 2, bounds.Height - 2);
        g.DrawLine(pen, bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
        g.DrawLine(pen, bounds.Left, bounds.Bottom, bounds.Right, bounds.Top);
    }

    /// <summary>
    ///  Whether a rectangle covers no pixel. <see cref="Rectangle.IsEmpty"/> is only true for (0, 0, 0, 0): the
    ///  intersection of rectangles that touch has a zero width or height at a non-zero location, and painting it raised
    ///  Paint with an empty clip (a child under its parent's scroll bar was painted whenever the scroll bar was).
    /// </summary>
    private static bool IsVoid(Rectangle rect) => rect.Width <= 0 || rect.Height <= 0;
}
