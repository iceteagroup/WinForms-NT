// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using static System.Windows.Forms.ControlPaint;

namespace System.Windows.Forms;

// The parts of UpDownBase that relied on window messages and the theme API: focus forwarding (WM_SETFOCUS), the
// themed border and the spin buttons (Windows 10 look).
public abstract partial class UpDownBase
{
    /// <summary>WM_SETFOCUS: the focus goes to the edit.</summary>
    internal override void NTOnSetFocus()
    {
        if (ActiveControl is null)
        {
            SetActiveControl(TextBox);
        }
        else
        {
            FocusActiveControlInternal();
        }
    }

    /// <summary>Whether the mouse is over the control or one of its parts (hot border).</summary>
    private bool NTIsHot => IsHandleCreated && ClientRectangle.Contains(PointToClient(MousePosition));

    /// <summary>The 1 pixel themed border of the spin control, like the TextBox one (hot and focused states).</summary>
    private void NTPaintThemedBorder(Graphics g, Rectangle bounds)
        => NTBorders.PaintThemedEditBorder(g, bounds, Enabled, Focused, NTIsHot, BackColor, Parent?.BackColor ?? SystemColors.Control);

    internal override bool NTIsWell => _borderStyle != BorderStyle.None && !UseSideBySideButtons && Application.RenderWithVisualStyles;

    internal override void NTPaintWell(Graphics g)
        => NTBorders.PaintWell(g, new Rectangle(Point.Empty, Size), Enabled, Focused, NTIsHot, Parent?.BackColor ?? SystemColors.Control);

    protected override void OnMouseEnter(EventArgs e)
    {
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        Invalidate();
        base.OnMouseLeave(e);
    }

    internal partial class UpDownEdit
    {
        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _parent.Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _parent.Invalidate();
        }
    }

    internal partial class UpDownButtons
    {
        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _parent.Invalidate();
        }

        /// <summary>
        ///  NT: the device pixels inside the border, in the surface, where the up-down control last painted it
        ///  (<see cref="NTPaintSpinBlock"/>), and the device scale then.
        /// </summary>
        private Rectangle _ntParentInner;
        private float _ntParentInnerScale;

        /// <summary>
        ///  NT: whether the spin buttons are drawn on whole device pixels (<see cref="NTPaintSpinBlock"/>): themed, the
        ///  classic up and down layout, and a SPIN part of the theme that is a plain rectangle (the windows11 themes; the
        ///  3D edges of the classic theme are drawn in logical units).
        /// </summary>
        private bool NTCanPaintSpinBlock
        {
            get
            {
                if (!Application.RenderWithVisualStyles || UseSideBySideButtons || Application.IsDarkModeEnabled)
                {
                    return false;
                }

                NTPartStyle style = NTVisualStyles.GetStyle("SPIN", 1, 1);
                return style.EdgeStyle is null or NTEdgeStyle.Flat && (style.Radius ?? 0) == 0 && style.Image is null
                    && style.Layers is null && style.Shape is null or NTShape.Rectangle && style.Inset is null;
            }
        }

        /// <summary>
        ///  NT: draws the up and down buttons on whole device pixels, from the inside of the border of the control to the
        ///  edit, and returns whether it did (<see cref="NTCanPaintSpinBlock"/>): the buttons paint the block, and the
        ///  up-down control (<paramref name="byTheParent"/>) the band of it between them and its border, before them.
        /// </summary>
        /// <remarks>
        ///  Windows lays the buttons out in device pixels: they reach the 1 pixel border on three sides, and a row of the
        ///  back color stays under them when their height is odd. Laid out in logical units, the band of the border is
        ///  1.25 to 1.75 device pixels at fractional scales and the border 1: the rest of the band, filled with the back
        ///  color, left white lines between the border and the buttons, and the row under them (its height is odd in
        ///  logical units, 21) was 1.75 device pixels at 175 % where Windows has none (38 device pixels, even).
        /// </remarks>
        internal bool NTPaintSpinBlock(Graphics g, bool byTheParent)
        {
            if (!NTCanPaintSpinBlock)
            {
                return false;
            }

            NTPixelGrid grid = NTPixelGrid.Of(g);
            Point origin = byTheParent ? Location : Point.Empty;
            Rectangle buttons = grid.ToDeviceByCenters(new Rectangle(origin, ClientSize));
            Rectangle inner;
            if (!byTheParent && _ntParentInnerScale == grid.Scale && _ntParentInner.IntersectsWith(buttons))
            {
                // The edges of the border where the up-down control drew it: the buttons are moved by less than a device
                // pixel at a fractional scale (NTPainter.ScrollSnap), and computed here they could be a pixel off.
                inner = _ntParentInner;
            }
            else
            {
                inner = grid.ToDeviceByCenters(new Rectangle(new Point(origin.X - Left, origin.Y - Top), _parent.ClientSize));
                if (_parent.BorderStyle != BorderStyle.None)
                {
                    int stroke = grid.ControlStrokePixels();
                    inner.Inflate(-stroke, -stroke);
                }

                if (byTheParent)
                {
                    _ntParentInner = inner;
                    _ntParentInnerScale = grid.Scale;
                }
            }

            bool onTheLeft = buttons.Left - inner.Left < inner.Right - buttons.Right;
            Rectangle block = onTheLeft
                ? Rectangle.FromLTRB(inner.Left, inner.Top, buttons.Right, inner.Bottom)
                : Rectangle.FromLTRB(buttons.Left, inner.Top, inner.Right, inner.Bottom);
            if (block.Width <= 0 || block.Height < 2)
            {
                return false;
            }

            int half = block.Height / 2;
            NTPaintSpinPart(g, grid, new Rectangle(block.X, block.Y, block.Width, half), up: true, GetButtonState(ButtonID.Up));
            NTPaintSpinPart(g, grid, new Rectangle(block.X, block.Y + half, block.Width, half), up: false, GetButtonState(ButtonID.Down));
            if (block.Height % 2 != 0)
            {
                // An odd height in device pixels: a row of the back color under the buttons, as Windows.
                grid.FillDevice(g, NTThemeBrushes.Brush(_parent.BackColor), new Rectangle(block.X, block.Bottom - 1, block.Width, 1));
            }

            return true;
        }

        /// <summary>One spin button of <see cref="NTPaintSpinBlock"/> at the device rectangle <paramref name="device"/>.</summary>
        private static void NTPaintSpinPart(Graphics g, NTPixelGrid grid, Rectangle device, bool up, ModernControlButtonState state)
        {
            int themeState = state switch
            {
                ModernControlButtonState.Pressed => 3,
                ModernControlButtonState.Hover => 2,
                ModernControlButtonState.Disabled => 4,
                _ => 1,
            };

            NTPartStyle style = NTVisualStyles.GetStyle("SPIN", up ? 1 : 2, themeState);
            NTThemeDefinition theme = NTTheme.Current;
            if (theme.ParseColor(style.Fill) is { A: > 0 } fill)
            {
                grid.FillDevice(g, NTThemeBrushes.Brush(fill), device);
            }

            int borderWidth = style.BorderWidth ?? 1;
            if (theme.ParseColor(style.Border) is { A: > 0 } border && borderWidth > 0)
            {
                int stroke = Math.Min(grid.ControlStrokePixels(borderWidth), Math.Max(1, Math.Min(device.Width, device.Height) / 2));
                grid.DrawFrameDevice(g, NTThemeBrushes.Brush(border), device, stroke);
            }

            if (style.Glyph is { } glyph and not NTGlyph.None)
            {
                // The glyph box in logical units, centered as the theme painter centers it (whole pixels, rounded down).
                RectangleF logical = grid.FromDevice(device);
                int size = style.GlyphSize ?? (int)Math.Min(logical.Width, logical.Height);
                Rectangle box = new(
                    (int)MathF.Floor(logical.X + ((logical.Width - size) / 2f) + 0.001f),
                    (int)MathF.Floor(logical.Y + ((logical.Height - size) / 2f) + 0.001f),
                    size,
                    size);
                NTThemePainter.DrawGlyph(g, glyph, box, theme.ParseColor(style.GlyphColor) ?? theme.GetColor("ControlText", Color.Black), style.GlyphThickness ?? 1f);
            }
        }

        /// <summary>
        ///  NT: the up-down control paints the part of the buttons between them and its border
        ///  (<see cref="NTPaintSpinBlock"/>): it is repainted with them (hot and pressed states).
        /// </summary>
        protected override void OnInvalidated(InvalidateEventArgs e)
        {
            base.OnInvalidated(e);
            if (NTCanPaintSpinBlock && _parent.IsHandleCreated)
            {
                // A repaint, not Invalidate: the up-down control's Invalidated event is the application's, and Windows
                // does not raise it when the buttons repaint (moved by UpDownAlign, Padding, a layout).
                _parent.NTRepaintClient(Rectangle.Inflate(Bounds, 1, 1));
            }
        }

        /// <summary>
        ///  Draws one spin button: the SPIN part of the theme (SPNP_UP/SPNP_DOWN), what
        ///  VisualStyleRenderer(VisualStyleElement.Spin.Up/Down.*) draws (the Windows 10 spin look in the windows11
        ///  themes).
        /// </summary>
        private static void NTDrawSpinButton(Graphics g, Rectangle bounds, bool up, ModernControlButtonState state)
        {
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                return;
            }

            int themeState = state switch
            {
                ModernControlButtonState.Pressed => 3,
                ModernControlButtonState.Hover => 2,
                ModernControlButtonState.Disabled => 4,
                _ => 1,
            };

            NTVisualStyles.DrawBackground(g, "SPIN", up ? 1 : 2, themeState, bounds);
        }
    }
}
