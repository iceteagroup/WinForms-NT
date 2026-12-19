// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms.ButtonInternal;

namespace System.Windows.Forms.PropertyGridInternal;

internal sealed partial class DropDownButton : Button
{
    internal class DropDownButtonAdapter : ButtonStandardAdapter
    {
        internal DropDownButtonAdapter(ButtonBase control) : base(control) { }

        private void DDB_Draw3DBorder(PaintEventArgs e, Rectangle r, bool raised)
        {
            if (Control.BackColor != SystemColors.Control && SystemInformation.HighContrast)
            {
                if (raised)
                {
                    Color c = ControlPaint.LightLight(Control.BackColor);
                    ControlPaint.DrawBorder(
                        e.Graphics, r,
                        c, 1, ButtonBorderStyle.Outset,
                        c, 1, ButtonBorderStyle.Outset,
                        c, 2, ButtonBorderStyle.Inset,
                        c, 2, ButtonBorderStyle.Inset);
                }
                else
                {
                    ControlPaint.DrawBorderSimple(e.Graphics, r, ControlPaint.Dark(Control.BackColor));
                }
            }
            else
            {
                if (raised)
                {
                    Color c = ControlPaint.Light(Control.BackColor);
                    ControlPaint.DrawBorder(
                        e.Graphics, r,
                        c, 1, ButtonBorderStyle.Solid,
                        c, 1, ButtonBorderStyle.Solid,
                        Control.BackColor, 2, ButtonBorderStyle.Outset,
                        Control.BackColor, 2, ButtonBorderStyle.Outset);

                    Rectangle inside = r;
                    inside.Offset(1, 1);
                    inside.Width -= 3;
                    inside.Height -= 3;
                    c = ControlPaint.LightLight(Control.BackColor);
                    ControlPaint.DrawBorder(
                        e.Graphics, inside,
                        c, 1, ButtonBorderStyle.Solid,
                        c, 1, ButtonBorderStyle.Solid,
                        c, 1, ButtonBorderStyle.None,
                        c, 1, ButtonBorderStyle.None);
                }
                else
                {
                    ControlPaint.DrawBorderSimple(e.Graphics, r, ControlPaint.Dark(Control.BackColor));
                }
            }
        }

        internal override void PaintUp(PaintEventArgs pevent, CheckState state)
        {
            base.PaintUp(pevent, state);

            // NT: with visual styles, the themed button alone. Upstream also drew a line of the window color down its
            // right edge, over the right border of the button: a white line between the button and the scroll bar.
            if (!Application.RenderWithVisualStyles || Application.IsDarkModeEnabled)
            {
                DDB_Draw3DBorder(pevent, Control.ClientRectangle, raised: true);
            }
        }

        internal override void DrawImageCore(Graphics graphics, Image image, Rectangle imageBounds, Point imageStart, LayoutData layout)
        {
            bool isHighContrastHighlighted = !Control.MouseIsDown && IsHighContrastHighlighted();
            // NT: resolved through the theme, so that dark themes (SetTheme) invert the glyph like SetColorMode(Dark).
            Color backgroundColor = NTTheme.Resolve(isHighContrastHighlighted ? SystemColors.Highlight : Control.BackColor);
            if (Control is DropDownButton { ControlButtonStyle: var style } && (style & ControlPaint.ModernControlButtonStyle.Ellipse) != 0)
            {
                NTDrawEllipsis(graphics, imageBounds, backgroundColor);
                return;
            }

            if (ControlPaint.IsDark(backgroundColor) && image is Bitmap bitmap)
            {
                using Image invertedImage = ControlPaint.CreateBitmapWithInvertedForeColor(bitmap, backgroundColor);
                graphics.DrawImage(invertedImage, imageBounds, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, new ImageAttributes());
            }
            else
            {
                graphics.DrawImage(image, imageBounds, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, new ImageAttributes());
            }
        }

        /// <summary>
        ///  NT: the "..." of the dialog button, three square dots on whole device pixels in the text color, centered on
        ///  the image bounds. Windows shrinks the 16x16 dotdotdot icon to 7x8 with StretchBlt, which keeps three black
        ///  dots; filtered (and then scaled to the device), the shrunk icon was a blurred gray dash.
        /// </summary>
        private void NTDrawEllipsis(Graphics graphics, Rectangle imageBounds, Color backgroundColor)
        {
            Color color = NTTheme.Resolve(Control.Enabled ? SystemColors.ControlText : SystemColors.GrayText);
            if (Control.Enabled && ControlPaint.IsDark(backgroundColor) == ControlPaint.IsDark(color))
            {
                // A custom back color of the same darkness as the text: the icon was inverted on dark backgrounds.
                color = ControlPaint.IsDark(backgroundColor) ? Color.White : Color.Black;
            }

            NTPixelGrid grid = NTPixelGrid.Of(graphics);
            int dot = Math.Max(2, (int)NTPixelGrid.Round(1.5f * grid.Scale));
            int width = 5 * dot;
            float centerX = grid.ToDeviceX(imageBounds.X + (imageBounds.Width / 2f));
            float centerY = grid.ToDeviceY(imageBounds.Y + (imageBounds.Height / 2f));
            float left = NTPixelGrid.Round(centerX - (width / 2f));
            float top = NTPixelGrid.Round(centerY - (dot / 2f));
            Brush brush = NTThemeBrushes.Brush(color);
            for (int i = 0; i < 3; i++)
            {
                grid.FillDevice(graphics, brush, new RectangleF(left + (2 * dot * i), top, dot, dot));
            }
        }
    }
}
