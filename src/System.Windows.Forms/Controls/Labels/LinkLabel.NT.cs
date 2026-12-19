// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;

namespace System.Windows.Forms;

// What the window procedure of LinkLabel did with WM_SETCURSOR, and the differences of painting into the surface
// of the top-level window (the Graphics has the translation and the clip of the control).
public partial class LinkLabel
{
    private static readonly Matrix NTIdentity = new();

    /// <summary>The clip of the paint (the window): link clips are set inside it.</summary>
    private Region? _ntPaintClip;

    /// <summary>
    ///  <c>Graphics.Clip = region</c> on Windows: the window clip of the device context still applies. WinForms-NT
    ///  paints into the surface of the top-level window, so the clip of the paint is kept.
    /// </summary>
    private void NTSetClip(Graphics g, Region region)
    {
        if (_ntPaintClip is { } paintClip)
        {
            g.Clip = paintClip;
            g.IntersectClip(region);
        }
        else
        {
            g.Clip = region;
        }
    }

    /// <summary>WM_SETCURSOR: the hand cursor over a link (<see cref="OverrideCursor"/>).</summary>
    internal override Cursor NTCurrentCursor => OverrideCursor ?? Cursor;

    /// <summary>Shows the current cursor at once when the mouse is over the label or the label has the capture.</summary>
    private void NTApplyCursor()
    {
        if (NTTopLevel is { } window && (Capture || ClientRectangle.Contains(PointToClient(MousePosition))))
        {
            window.SetCursor(Application.UseWaitCursor || UseWaitCursor ? Cursors.WaitCursor : NTCurrentCursor);
        }
    }
}
