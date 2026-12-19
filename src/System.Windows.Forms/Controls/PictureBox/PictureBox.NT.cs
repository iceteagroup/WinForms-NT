// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// The window border of the picture box (WS_BORDER/WS_EX_CLIENTEDGE), drawn in the non-client area.
public partial class PictureBox
{
    internal override Padding NTNonClientPadding => NTBorders.GetPadding(_borderStyle);

    internal override void NTPaintNonClient(Graphics g)
        => NTBorders.Paint(g, new Rectangle(Point.Empty, Size), _borderStyle);

    /// <summary>
    ///  ScaleHelper.GetIconResourceAsDefaultSizeBitmap: the image of the icon resource that best matches the system
    ///  icon size (the resources only have a 16x16 image).
    /// </summary>
    private static Bitmap NTGetIconResourceAsDefaultSizeBitmap(string resource)
    {
        using Stream stream = typeof(PictureBox).Module.Assembly.GetManifestResourceStream(typeof(PictureBox), resource)
            ?? throw new ArgumentException(string.Format(SR.ResourceNotFound, typeof(PictureBox), resource));
        using Icon icon = new(stream, SystemInformation.IconSize);
        return icon.ToBitmap();
    }
}
