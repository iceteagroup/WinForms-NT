// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.Platform;

/// <summary>
///  Optional capability of an <see cref="IPlatformWindow"/>: shows the scroll layer of the control being dragged or
///  flung with a finger (the content of the scrolled control painted ahead of the viewport) with the GPU. While the
///  layer is composed, a scroll step costs the platform a move of the layer on the screen instead of a copy of the
///  whole scrolled area: WinForms-NT stops presenting the pixels of the scrolled area and tells the platform where to
///  draw the layer instead.
/// </summary>
/// <remarks>
///  <para>
///   All calls happen on the UI thread. The layer is a bitmap separate from the surface; its pixels change only through
///   <see cref="UpdateLayer"/> and <see cref="ScrollLayer"/>, and the platform must apply those changes, the
///   composition (<see cref="SetLayerComposition"/>) and the surface pixels of <see cref="IPlatformWindow.Present"/> in
///   the order of the calls, between two frames, so that a frame never shows a layer moved for a composition that was not.
///  </para>
///  <para>
///   Coordinates are surface pixels (device pixels of the window) and layer pixels.
///  </para>
/// </remarks>
public interface IPlatformLayerComposition
{
    /// <summary>Whether the window composes the scroll layer now (the default); <see langword="false"/> presents as usual.</summary>
    bool ComposesLayers => true;

    /// <summary>
    ///  The pixels of <paramref name="changed"/> (layer pixels) of <paramref name="layer"/> changed: the platform copies
    ///  them to its own copy of the layer, created or replaced (and copied whole) when the size of
    ///  <paramref name="layer"/> changed. <paramref name="layer"/> is a 32bpp ARGB bitmap like the surface.
    /// </summary>
    void UpdateLayer(Bitmap layer, Rectangle changed);

    /// <summary>
    ///  The pixels of the layer moved by (<paramref name="dx"/>, <paramref name="dy"/>) inside it (the layer followed the
    ///  viewport): the platform moves the pixels of its copy the same way. What is uncovered is updated later.
    /// </summary>
    void ScrollLayer(int dx, int dy);

    /// <summary>
    ///  With the surface pixels presented next (or at once when none are): <paramref name="show"/> draws the layer with its
    ///  pixel (0, 0) at <paramref name="origin"/> (surface pixels), clipped to <paramref name="clip"/>, over the surface,
    ///  and the surface again over it within <paramref name="above"/> (what is drawn over the scrolled control: overlay
    ///  scroll indicators). <see langword="false"/> stops drawing the layer; the surface pixels under
    ///  <paramref name="clip"/> are presented again at the same time.
    /// </summary>
    void SetLayerComposition(bool show, Point origin, Rectangle clip, Rectangle above);

    /// <summary>The layer is no longer used: the platform releases its copy.</summary>
    void ReleaseLayer();
}
