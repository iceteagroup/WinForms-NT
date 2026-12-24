// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// The window border of the picture box (WS_BORDER/WS_EX_CLIENTEDGE), drawn in the non-client area.
public partial class PictureBox
{
    internal override Padding NTNonClientPadding => NTBorders.GetPadding(_borderStyle);

    internal override void NTPaintNonClient(Graphics g)
        => NTBorders.Paint(g, new Rectangle(Point.Empty, Size), _borderStyle);
}
