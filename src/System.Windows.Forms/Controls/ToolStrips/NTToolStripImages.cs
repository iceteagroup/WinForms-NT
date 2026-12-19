// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  The icon resources of the ToolStrip family as bitmaps (the ScaleHelper.GetIconResourceAs* helpers of Windows
///  Forms; WinForms-NT works at 96 DPI).
/// </summary>
internal static class NTToolStripImages
{
    private static readonly Size s_systemIconSize = new(32, 32);

    /// <summary>Gets the icon resource that is closest to <paramref name="size"/> as a bitmap.</summary>
    internal static Bitmap GetIconResourceAsBestMatchBitmap(Type type, string resource, Size size)
    {
        using Stream stream = type.Module.Assembly.GetManifestResourceStream(type, resource)
            ?? throw new ArgumentException(string.Format(SR.ResourceNotFound, type, resource));
        using Icon icon = new(stream, size.IsEmpty ? s_systemIconSize : size);
        return icon.ToBitmap();
    }

    /// <summary>Gets the icon resource as a bitmap of <paramref name="size"/>.</summary>
    internal static Bitmap GetIconResourceAsBitmap(Type type, string resource, Size size)
    {
        if (size.IsEmpty)
        {
            size = s_systemIconSize;
        }

        Bitmap bitmap = GetIconResourceAsBestMatchBitmap(type, resource, size);
        if (bitmap.Size == size)
        {
            return bitmap;
        }

        Bitmap scaled = new(size.Width, size.Height);
        using (Graphics g = Graphics.FromImage(scaled))
        {
            g.InterpolationMode = Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(bitmap, new Rectangle(Point.Empty, size));
        }

        bitmap.Dispose();
        return scaled;
    }

    /// <summary>Gets the icon resource as a bitmap of its default (16x16 for these resources) size.</summary>
    internal static Bitmap GetIconResourceAsDefaultSizeBitmap(Type type, string resource)
        => GetIconResourceAsBestMatchBitmap(type, resource, new Size(16, 16));
}
