// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;

namespace System.Windows.Forms;

// The members of ControlPaint that Windows Forms implements with GDI on the screen device context.
public static partial class ControlPaint
{
    private static void DrawFrameControl(Graphics graphics, int x, int y, int width, int height, int kind, DFCS_STATE state, Color foreColor, Color backColor)
        => DrawFrameControl(graphics, x, y, width, height, (DFC_TYPE)kind, state, foreColor, backColor);

    /// <summary>Not supported: there are no GDI bitmaps.</summary>
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    public static IntPtr CreateHBitmap16Bit(Bitmap bitmap, Color background) => throw new PlatformNotSupportedException();

    /// <summary>Not supported: there are no GDI bitmaps.</summary>
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    public static IntPtr CreateHBitmapTransparencyMask(Bitmap bitmap) => throw new PlatformNotSupportedException();

    /// <summary>Not supported: there are no GDI bitmaps.</summary>
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    public static IntPtr CreateHBitmapColorMask(Bitmap bitmap, IntPtr monochromeMask) => throw new PlatformNotSupportedException();

    /// <summary>
    ///  Draws a reversible frame on the screen (used for drag feedback). The frame is drawn by inverting the pixels
    ///  of the application windows it covers; drawing it again at the same place erases it.
    /// </summary>
    public static void DrawReversibleFrame(Rectangle rectangle, Color backColor, FrameStyle style)
    {
        int width = style == FrameStyle.Thick ? 2 : 1;
        NTReversible.InvertFrame(rectangle, width, dashed: style == FrameStyle.Dashed);
    }

    /// <summary>Draws a reversible line on the screen; drawing it again erases it.</summary>
    public static void DrawReversibleLine(Point start, Point end, Color backColor)
        => NTReversible.InvertLine(start, end);

    /// <summary>Fills a reversible rectangle on the screen; filling it again erases it.</summary>
    public static void FillReversibleRectangle(Rectangle rectangle, Color backColor)
        => NTReversible.InvertRectangle(rectangle);

    /// <summary>Draws a string in the style appropriate for disabled items (embossed).</summary>
    public static void DrawStringDisabled(Graphics graphics, string s, Font font, Color color, RectangleF layoutRectangle, StringFormat format)
    {
        ArgumentNullException.ThrowIfNull(graphics);

        // The embossed look needs a light background: high contrast and the dark theme draw flat gray text.
        if (SystemInformation.HighContrast || Application.IsDarkModeEnabled)
        {
            graphics.DrawString(s, font!, NTThemeBrushes.Brush(SystemColors.GrayText), layoutRectangle, format);
            return;
        }

        layoutRectangle.Offset(1, 1);
        using (SolidBrush brush = new(NTTheme.Resolve(LightLight(color))))
        {
            graphics.DrawString(s, font!, brush, layoutRectangle, format);
            layoutRectangle.Offset(-1, -1);
            brush.Color = NTTheme.Resolve(Dark(color));
            graphics.DrawString(s, font!, brush, layoutRectangle, format);
        }
    }

    /// <summary>Draws a string in the style appropriate for disabled items, with the TextRenderer layout.</summary>
    /// <remarks>The device context must be a <see cref="Graphics"/> or wrap one (see <see cref="TextRenderer"/>).</remarks>
    public static void DrawStringDisabled(IDeviceContext dc, string s, Font font, Color color, Rectangle layoutRectangle, TextFormatFlags format)
        => DrawStringDisabled(NTDeviceContext.GetGraphics(dc), s, font, color, layoutRectangle, format);

    /// <summary>Draws a string in the style appropriate for disabled items, with the TextRenderer layout.</summary>
    public static void DrawStringDisabled(Graphics dc, string? s, Font? font, Color color, Rectangle layoutRectangle, TextFormatFlags format)
    {
        ArgumentNullException.ThrowIfNull(dc);
        if (SystemInformation.HighContrast || Application.IsDarkModeEnabled)
        {
            TextRenderer.DrawTextInternal(dc, s, font, layoutRectangle, SystemColors.GrayText, Color.Empty, format);
            return;
        }

        layoutRectangle.Offset(1, 1);
        TextRenderer.DrawTextInternal(dc, s, font, layoutRectangle, LightLight(color), Color.Empty, format);
        layoutRectangle.Offset(-1, -1);
        TextRenderer.DrawTextInternal(dc, s, font, layoutRectangle, Dark(color), Color.Empty, format);
    }
}

/// <summary>Inverts pixels of the window surfaces, for the reversible (XOR) drawing of <see cref="ControlPaint"/>.</summary>
internal static class NTReversible
{
    /// <summary>
    ///  Inverts the pixels of <paramref name="screenRect"/>; with <paramref name="halftone"/>, every other pixel
    ///  (the PATINVERT of a halftone brush, used for splitter feedback).
    /// </summary>
    internal static void InvertRectangle(Rectangle screenRect, bool halftone = false)
    {
        foreach (NTTopLevelWindow window in NTWindowManager.Windows)
        {
            Rectangle bounds = window.Window.Bounds;
            Rectangle area = Rectangle.Intersect(bounds, screenRect);
            if (area.IsEmpty || window.Surface is not { } surface)
            {
                continue;
            }

            area.Offset(-bounds.X, -bounds.Y);
            area = NTTopLevelWindow.ToDeviceRectangle(area, window.SurfaceScale);
            area.Intersect(new Rectangle(Point.Empty, surface.Size));
            if (area.IsEmpty)
            {
                continue;
            }

            Invert(surface, area, halftone);
            window.Window.Present(surface, area);
        }
    }

    internal static void InvertFrame(Rectangle r, int width, bool dashed)
    {
        // Dashed frames are drawn solid: inverting is what makes them visible on any background.
        InvertRectangle(new Rectangle(r.X, r.Y, r.Width, width));
        InvertRectangle(new Rectangle(r.X, r.Bottom - width, r.Width, width));
        InvertRectangle(new Rectangle(r.X, r.Y + width, width, Math.Max(0, r.Height - 2 * width)));
        InvertRectangle(new Rectangle(r.Right - width, r.Y + width, width, Math.Max(0, r.Height - 2 * width)));
    }

    internal static void InvertLine(Point start, Point end)
    {
        if (start.X == end.X)
        {
            InvertRectangle(new Rectangle(start.X, Math.Min(start.Y, end.Y), 1, Math.Abs(end.Y - start.Y)));
        }
        else if (start.Y == end.Y)
        {
            InvertRectangle(new Rectangle(Math.Min(start.X, end.X), start.Y, Math.Abs(end.X - start.X), 1));
        }
        else
        {
            int steps = Math.Max(Math.Abs(end.X - start.X), Math.Abs(end.Y - start.Y));
            for (int i = 0; i < steps; i++)
            {
                InvertRectangle(new Rectangle(start.X + (end.X - start.X) * i / steps, start.Y + (end.Y - start.Y) * i / steps, 1, 1));
            }
        }
    }

    private static unsafe void Invert(Bitmap bitmap, Rectangle area, bool halftone)
    {
        BitmapData data = bitmap.LockBits(area, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < area.Height; y++)
            {
                uint* row = (uint*)((byte*)data.Scan0 + y * data.Stride);
                if (halftone)
                {
                    // The brush pattern is aligned on the surface: pixels where x + y is even.
                    for (int x = (area.X + area.Y + y) & 1; x < area.Width; x += 2)
                    {
                        row[x] ^= 0x00FFFFFF;
                    }
                }
                else
                {
                    for (int x = 0; x < area.Width; x++)
                    {
                        row[x] ^= 0x00FFFFFF;
                    }
                }
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }
}
