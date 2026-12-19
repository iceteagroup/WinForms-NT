// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.VisualStyles;

// The IDeviceContext overloads of the Windows Forms API. WinForms-NT draws with System.Drawing.Managed: the device
// context must be a Graphics or wrap one (PaintEventArgs, DrawItemEventArgs); other device contexts throw
// ArgumentException (see NTDeviceContext). The Graphics overloads are kept: they draw the same.
public sealed partial class VisualStyleRenderer
{
    /// <inheritdoc cref="DrawBackground(Graphics, Rectangle)"/>
    public void DrawBackground(IDeviceContext dc, Rectangle bounds)
        => DrawBackground(NTDeviceContext.GetGraphics(dc), bounds);

    /// <inheritdoc cref="DrawBackground(Graphics, Rectangle, Rectangle)"/>
    public void DrawBackground(IDeviceContext dc, Rectangle bounds, Rectangle clipRectangle)
        => DrawBackground(NTDeviceContext.GetGraphics(dc), bounds, clipRectangle);

    /// <inheritdoc cref="DrawEdge(Graphics, Rectangle, Edges, EdgeStyle, EdgeEffects)"/>
    public Rectangle DrawEdge(IDeviceContext dc, Rectangle bounds, Edges edges, EdgeStyle style, EdgeEffects effects)
        => DrawEdge(NTDeviceContext.GetGraphics(dc), bounds, edges, style, effects);

    /// <inheritdoc cref="DrawParentBackground(Graphics, Rectangle, Control)"/>
    public void DrawParentBackground(IDeviceContext dc, Rectangle bounds, Control childControl)
        => DrawParentBackground(NTDeviceContext.GetGraphics(dc), bounds, childControl);

    /// <inheritdoc cref="DrawText(Graphics, Rectangle, string)"/>
    public void DrawText(IDeviceContext dc, Rectangle bounds, string? textToDraw)
        => DrawText(NTDeviceContext.GetGraphics(dc), bounds, textToDraw);

    /// <inheritdoc cref="DrawText(Graphics, Rectangle, string, bool)"/>
    public void DrawText(IDeviceContext dc, Rectangle bounds, string? textToDraw, bool drawDisabled)
        => DrawText(NTDeviceContext.GetGraphics(dc), bounds, textToDraw, drawDisabled);

    /// <inheritdoc cref="DrawText(Graphics, Rectangle, string, bool, TextFormatFlags)"/>
    public void DrawText(IDeviceContext dc, Rectangle bounds, string? textToDraw, bool drawDisabled, TextFormatFlags flags)
        => DrawText(NTDeviceContext.GetGraphics(dc), bounds, textToDraw, drawDisabled, flags);

    /// <inheritdoc cref="GetBackgroundContentRectangle(Graphics, Rectangle)"/>
    public Rectangle GetBackgroundContentRectangle(IDeviceContext dc, Rectangle bounds)
        => GetBackgroundContentRectangle(NTDeviceContext.GetGraphics(dc), bounds);

    /// <inheritdoc cref="GetBackgroundExtent(Graphics, Rectangle)"/>
    public Rectangle GetBackgroundExtent(IDeviceContext dc, Rectangle contentBounds)
        => GetBackgroundExtent(NTDeviceContext.GetGraphics(dc), contentBounds);

    /// <inheritdoc cref="GetBackgroundRegion(Graphics, Rectangle)"/>
    public Region? GetBackgroundRegion(IDeviceContext dc, Rectangle bounds)
        => GetBackgroundRegion(NTDeviceContext.GetGraphics(dc), bounds);

    /// <inheritdoc cref="GetFont(Graphics, FontProperty)"/>
    public Font? GetFont(IDeviceContext dc, FontProperty prop)
        => GetFont(NTDeviceContext.GetGraphics(dc), prop);

    /// <inheritdoc cref="GetPartSize(Graphics, ThemeSizeType)"/>
    public Size GetPartSize(IDeviceContext dc, ThemeSizeType type)
        => GetPartSize(NTDeviceContext.GetGraphics(dc), type);

    /// <inheritdoc cref="GetPartSize(Graphics, Rectangle, ThemeSizeType)"/>
    public Size GetPartSize(IDeviceContext dc, Rectangle bounds, ThemeSizeType type)
        => GetPartSize(NTDeviceContext.GetGraphics(dc), bounds, type);

    /// <inheritdoc cref="GetMargins(Graphics, MarginProperty)"/>
    public Padding GetMargins(IDeviceContext dc, MarginProperty prop)
        => GetMargins(NTDeviceContext.GetGraphics(dc), prop);

    /// <inheritdoc cref="GetTextExtent(Graphics, string, TextFormatFlags)"/>
    public Rectangle GetTextExtent(IDeviceContext dc, string textToDraw, TextFormatFlags flags)
        => GetTextExtent(NTDeviceContext.GetGraphics(dc), textToDraw, flags);

    /// <inheritdoc cref="GetTextExtent(Graphics, Rectangle, string, TextFormatFlags)"/>
    public Rectangle GetTextExtent(IDeviceContext dc, Rectangle bounds, string textToDraw, TextFormatFlags flags)
        => GetTextExtent(NTDeviceContext.GetGraphics(dc), bounds, textToDraw, flags);

    /// <inheritdoc cref="HitTestBackground(Graphics, Rectangle, Point, HitTestOptions)"/>
    public HitTestCode HitTestBackground(IDeviceContext dc, Rectangle backgroundRectangle, Point pt, HitTestOptions options)
        => HitTestBackground(NTDeviceContext.GetGraphics(dc), backgroundRectangle, pt, options);

    /// <inheritdoc cref="HitTestBackground(Graphics, Rectangle, IntPtr, Point, HitTestOptions)"/>
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    public HitTestCode HitTestBackground(IDeviceContext dc, Rectangle backgroundRectangle, IntPtr hRgn, Point pt, HitTestOptions options)
        => HitTestBackground(NTDeviceContext.GetGraphics(dc), backgroundRectangle, hRgn, pt, options);

    /// <inheritdoc cref="GetTextMetrics(Graphics)"/>
    public TextMetrics GetTextMetrics(IDeviceContext dc)
        => GetTextMetrics(NTDeviceContext.GetGraphics(dc));
}
