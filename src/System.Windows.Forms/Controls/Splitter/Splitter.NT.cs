// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// The window border of the splitter (WS_BORDER/WS_EX_CLIENTEDGE), drawn in the non-client area.
public partial class Splitter
{
    /// <summary>A finger drags the splitter (touch platforms do not turn the drag into a scroll).</summary>
    internal override bool NTIsTouchDragged => true;

    internal override Padding NTNonClientPadding => NTBorders.GetPadding(_borderStyle);

    internal override void NTPaintNonClient(Graphics g)
        => NTBorders.Paint(g, new Rectangle(Point.Empty, Size), _borderStyle);
}
