// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// The IDeviceContext overloads of the Windows Forms API. WinForms-NT draws with System.Drawing.Managed: the device
// context must be a Graphics or wrap one (PaintEventArgs, DrawItemEventArgs); other device contexts throw
// ArgumentException (see NTDeviceContext). The Graphics overloads are kept: they draw the same.
public static partial class TextRenderer
{
    /// <inheritdoc cref="DrawText(Graphics, string, Font, Point, Color)"/>
    public static void DrawText(IDeviceContext dc, string? text, Font? font, Point pt, Color foreColor)
        => DrawText(NTDeviceContext.GetGraphics(dc), text, font, pt, foreColor);

    /// <inheritdoc cref="DrawText(Graphics, ReadOnlySpan{char}, Font, Point, Color)"/>
    public static void DrawText(IDeviceContext dc, ReadOnlySpan<char> text, Font font, Point pt, Color foreColor)
        => DrawText(NTDeviceContext.GetGraphics(dc), text, font, pt, foreColor);

    /// <inheritdoc cref="DrawText(Graphics, string, Font, Point, Color, Color)"/>
    public static void DrawText(IDeviceContext dc, string? text, Font? font, Point pt, Color foreColor, Color backColor)
        => DrawText(NTDeviceContext.GetGraphics(dc), text, font, pt, foreColor, backColor);

    /// <inheritdoc cref="DrawText(Graphics, ReadOnlySpan{char}, Font, Point, Color, Color)"/>
    public static void DrawText(IDeviceContext dc, ReadOnlySpan<char> text, Font font, Point pt, Color foreColor, Color backColor)
        => DrawText(NTDeviceContext.GetGraphics(dc), text, font, pt, foreColor, backColor);

    /// <inheritdoc cref="DrawText(Graphics, string, Font, Point, Color, TextFormatFlags)"/>
    public static void DrawText(IDeviceContext dc, string? text, Font? font, Point pt, Color foreColor, TextFormatFlags flags)
        => DrawText(NTDeviceContext.GetGraphics(dc), text, font, pt, foreColor, flags);

    /// <inheritdoc cref="DrawText(Graphics, ReadOnlySpan{char}, Font, Point, Color, TextFormatFlags)"/>
    public static void DrawText(IDeviceContext dc, ReadOnlySpan<char> text, Font? font, Point pt, Color foreColor, TextFormatFlags flags)
        => DrawText(NTDeviceContext.GetGraphics(dc), text, font, pt, foreColor, flags);

    /// <inheritdoc cref="DrawText(Graphics, string, Font, Point, Color, Color, TextFormatFlags)"/>
    public static void DrawText(IDeviceContext dc, string? text, Font? font, Point pt, Color foreColor, Color backColor, TextFormatFlags flags)
        => DrawText(NTDeviceContext.GetGraphics(dc), text, font, pt, foreColor, backColor, flags);

    /// <inheritdoc cref="DrawText(Graphics, ReadOnlySpan{char}, Font, Point, Color, Color, TextFormatFlags)"/>
    public static void DrawText(IDeviceContext dc, ReadOnlySpan<char> text, Font? font, Point pt, Color foreColor, Color backColor, TextFormatFlags flags)
        => DrawText(NTDeviceContext.GetGraphics(dc), text, font, pt, foreColor, backColor, flags);

    /// <inheritdoc cref="DrawText(Graphics, string, Font, Rectangle, Color)"/>
    public static void DrawText(IDeviceContext dc, string? text, Font? font, Rectangle bounds, Color foreColor)
        => DrawText(NTDeviceContext.GetGraphics(dc), text, font, bounds, foreColor);

    /// <inheritdoc cref="DrawText(Graphics, ReadOnlySpan{char}, Font, Rectangle, Color)"/>
    public static void DrawText(IDeviceContext dc, ReadOnlySpan<char> text, Font? font, Rectangle bounds, Color foreColor)
        => DrawText(NTDeviceContext.GetGraphics(dc), text, font, bounds, foreColor);

    /// <inheritdoc cref="DrawText(Graphics, string, Font, Rectangle, Color, Color)"/>
    public static void DrawText(IDeviceContext dc, string? text, Font? font, Rectangle bounds, Color foreColor, Color backColor)
        => DrawText(NTDeviceContext.GetGraphics(dc), text, font, bounds, foreColor, backColor);

    /// <inheritdoc cref="DrawText(Graphics, ReadOnlySpan{char}, Font, Rectangle, Color, Color)"/>
    public static void DrawText(IDeviceContext dc, ReadOnlySpan<char> text, Font? font, Rectangle bounds, Color foreColor, Color backColor)
        => DrawText(NTDeviceContext.GetGraphics(dc), text, font, bounds, foreColor, backColor);

    /// <inheritdoc cref="DrawText(Graphics, string, Font, Rectangle, Color, TextFormatFlags)"/>
    public static void DrawText(IDeviceContext dc, string? text, Font? font, Rectangle bounds, Color foreColor, TextFormatFlags flags)
        => DrawText(NTDeviceContext.GetGraphics(dc), text, font, bounds, foreColor, flags);

    /// <inheritdoc cref="DrawText(Graphics, ReadOnlySpan{char}, Font, Rectangle, Color, TextFormatFlags)"/>
    public static void DrawText(IDeviceContext dc, ReadOnlySpan<char> text, Font? font, Rectangle bounds, Color foreColor, TextFormatFlags flags)
        => DrawText(NTDeviceContext.GetGraphics(dc), text, font, bounds, foreColor, flags);

    /// <inheritdoc cref="DrawText(Graphics, string, Font, Rectangle, Color, Color, TextFormatFlags)"/>
    public static void DrawText(IDeviceContext dc, string? text, Font? font, Rectangle bounds, Color foreColor, Color backColor, TextFormatFlags flags)
        => DrawText(NTDeviceContext.GetGraphics(dc), text, font, bounds, foreColor, backColor, flags);

    /// <inheritdoc cref="DrawText(Graphics, ReadOnlySpan{char}, Font, Rectangle, Color, Color, TextFormatFlags)"/>
    public static void DrawText(IDeviceContext dc, ReadOnlySpan<char> text, Font? font, Rectangle bounds, Color foreColor, Color backColor, TextFormatFlags flags)
        => DrawText(NTDeviceContext.GetGraphics(dc), text, font, bounds, foreColor, backColor, flags);

    /// <inheritdoc cref="MeasureText(Graphics, string, Font)"/>
    public static Size MeasureText(IDeviceContext dc, string? text, Font? font)
        => MeasureText(NTDeviceContext.GetGraphics(dc), text, font);

    /// <inheritdoc cref="MeasureText(Graphics, ReadOnlySpan{char}, Font)"/>
    public static Size MeasureText(IDeviceContext dc, ReadOnlySpan<char> text, Font? font)
        => MeasureText(NTDeviceContext.GetGraphics(dc), text, font);

    /// <inheritdoc cref="MeasureText(Graphics, string, Font, Size)"/>
    public static Size MeasureText(IDeviceContext dc, string? text, Font? font, Size proposedSize)
        => MeasureText(NTDeviceContext.GetGraphics(dc), text, font, proposedSize);

    /// <inheritdoc cref="MeasureText(Graphics, ReadOnlySpan{char}, Font, Size)"/>
    public static Size MeasureText(IDeviceContext dc, ReadOnlySpan<char> text, Font? font, Size proposedSize)
        => MeasureText(NTDeviceContext.GetGraphics(dc), text, font, proposedSize);

    /// <inheritdoc cref="MeasureText(Graphics, string, Font, Size, TextFormatFlags)"/>
    public static Size MeasureText(IDeviceContext dc, string? text, Font? font, Size proposedSize, TextFormatFlags flags)
        => MeasureText(NTDeviceContext.GetGraphics(dc), text, font, proposedSize, flags);

    /// <inheritdoc cref="MeasureText(Graphics, ReadOnlySpan{char}, Font, Size, TextFormatFlags)"/>
    public static Size MeasureText(IDeviceContext dc, ReadOnlySpan<char> text, Font? font, Size proposedSize, TextFormatFlags flags)
        => MeasureText(NTDeviceContext.GetGraphics(dc), text, font, proposedSize, flags);
}
