// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  The frame controls and edges of <see cref="ControlPaint"/> (DrawFrameControl and DrawEdge) drawn with the parts of
///  the current theme, so that buttons, check boxes, scroll buttons, borders... drawn by <see cref="ControlPaint"/>
///  look like the rest of the theme.
/// </summary>
/// <remarks>
///  <para>
///   <see cref="NTClassic"/> keeps the classic drawing (Windows 2000 3D frames, in the theme's system colors). It is
///   used when visual styles are not rendered (<see cref="Application.RenderWithVisualStyles"/> is
///   <see langword="false"/>: <see cref="Application.VisualStyleState"/> without the client area), as on Windows,
///   and by themes that ask for it with the metric <c>ControlPaint.Classic</c> (the built-in <c>classic</c> theme),
///   which keeps the Windows classic look pixel for pixel.
///  </para>
/// </remarks>
internal static class NTThemedFrames
{
    /// <summary>The theme metric that selects the classic (DrawFrameControl/DrawEdge) look in a theme.</summary>
    internal const string ClassicMetric = "ControlPaint.Classic";

    private const int BDR_RAISEDOUTER = 0x1;
    private const int BDR_SUNKENOUTER = 0x2;
    private const int BDR_RAISEDINNER = 0x4;
    private const int BDR_SUNKENINNER = 0x8;
    private const int BF_LEFT = 0x1;
    private const int BF_TOP = 0x2;
    private const int BF_RIGHT = 0x4;
    private const int BF_BOTTOM = 0x8;
    private const int BF_DIAGONAL = 0x10;
    private const int BF_MIDDLE = 0x800;
    private const int BF_FLAT = 0x4000;
    private const int BF_MONO = 0x8000;

    /// <summary>
    ///  Whether <see cref="ControlPaint"/> draws with the theme parts: visual styles are rendered and the theme does
    ///  not select the classic look.
    /// </summary>
    internal static bool UseTheme => Application.RenderWithVisualStyles && NTTheme.GetMetric(ClassicMetric, 0) == 0;

    /// <summary>
    ///  Draws a frame control (DrawFrameControl) with the theme parts. Returns <see langword="false"/> for the kinds
    ///  drawn by <see cref="NTClassic"/> in every theme (menu glyphs, which already use the theme colors).
    /// </summary>
    internal static bool DrawFrameControl(Graphics g, Rectangle rect, DFC_TYPE kind, DFCS_STATE state)
    {
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return true;
        }

        bool pushed = (state & DFCS_STATE.DFCS_PUSHED) != 0;
        bool inactive = (state & DFCS_STATE.DFCS_INACTIVE) != 0;
        bool isChecked = (state & DFCS_STATE.DFCS_CHECKED) != 0;
        bool hot = (state & DFCS_STATE.DFCS_HOT) != 0;

        // The four states of most parts: normal, hot, pressed, disabled.
        int common = inactive ? 4 : pushed ? 3 : hot ? 2 : 1;
        switch (kind)
        {
            case DFC_TYPE.DFC_BUTTON:
                DrawButton(g, rect, state, common, isChecked, inactive);
                return true;

            case DFC_TYPE.DFC_SCROLL:
                DFCS_STATE part = (DFCS_STATE)((uint)state & 0x1F);
                switch (part)
                {
                    case DFCS_STATE.DFCS_SCROLLSIZEGRIP:
                    case DFCS_STATE.DFCS_SCROLLSIZEGRIPRIGHT:
                        DrawSizeGrip(g, rect);
                        return true;
                    case DFCS_STATE.DFCS_SCROLLCOMBOBOX:
                        DrawComboButton(g, rect, common);
                        return true;
                }

                int first = part switch
                {
                    DFCS_STATE.DFCS_SCROLLUP => 1,
                    DFCS_STATE.DFCS_SCROLLDOWN => 5,
                    DFCS_STATE.DFCS_SCROLLLEFT => 9,
                    _ => 13,
                };

                NTVisualStyles.DrawBackground(g, "SCROLLBAR", 1, first + common - 1, rect);
                return true;

            case DFC_TYPE.DFC_CAPTION:
                int captionPart = (DFCS_STATE)((uint)state & 0xFF) switch
                {
                    DFCS_STATE.DFCS_CAPTIONMIN => 15,
                    DFCS_STATE.DFCS_CAPTIONMAX => 17,
                    DFCS_STATE.DFCS_CAPTIONRESTORE => 21,
                    DFCS_STATE.DFCS_CAPTIONHELP => 23,
                    _ => 18,
                };

                NTVisualStyles.DrawBackground(g, "WINDOW", captionPart, common, rect);
                return true;

            default:
                return false;
        }
    }

    private static void DrawButton(Graphics g, Rectangle rect, DFCS_STATE state, int common, bool isChecked, bool inactive)
    {
        if ((state & DFCS_STATE.DFCS_BUTTONPUSH) != 0)
        {
            // A checked push button (a toggle) is drawn pressed, as DrawFrameControl does.
            NTVisualStyles.DrawBackground(g, "BUTTON", 1, isChecked && !inactive ? 3 : common, rect);
            return;
        }

        if ((state & (DFCS_STATE.DFCS_BUTTONRADIO | DFCS_STATE.DFCS_BUTTONRADIOIMAGE | DFCS_STATE.DFCS_BUTTONRADIOMASK)) != 0)
        {
            // RBS_UNCHECKEDNORMAL..RBS_UNCHECKEDDISABLED = 1..4, RBS_CHECKEDNORMAL..RBS_CHECKEDDISABLED = 5..8.
            NTVisualStyles.DrawBackground(g, "BUTTON", 2, (isChecked ? 4 : 0) + common, Square(rect));
            return;
        }

        // CBS_UNCHECKED* = 1..4, CBS_CHECKED* = 5..8, CBS_MIXED* = 9..12. DFCS_BUTTON3STATE draws the mixed state
        // when checked (ControlPaint.DrawMixedCheckBox), an unchecked box otherwise.
        bool mixed = (state & DFCS_STATE.DFCS_BUTTON3STATE) != 0 && isChecked;
        int first = mixed ? 8 : isChecked ? 4 : 0;
        NTVisualStyles.DrawBackground(g, "BUTTON", 3, first + common, Square(rect));
    }

    /// <summary>The square glyph box centered in <paramref name="rect"/> (check boxes and radio buttons).</summary>
    private static Rectangle Square(Rectangle rect)
    {
        int size = Math.Min(rect.Width, rect.Height);
        return new Rectangle(rect.X + (rect.Width - size) / 2, rect.Y + (rect.Height - size) / 2, size, size);
    }

    /// <summary>The drop down button of a combo box: a push button with the theme's drop down glyph.</summary>
    internal static void DrawComboButton(Graphics g, Rectangle rect, int common)
    {
        NTVisualStyles.DrawBackground(g, "BUTTON", 1, common, rect);
        NTVisualStyles.DrawBackground(g, "COMBOBOX", 1, common, rect);
    }

    /// <summary>The size grip (the status bar gripper part).</summary>
    internal static void DrawSizeGrip(Graphics g, Rectangle rect)
    {
        // The gripper glyph has a fixed size in the bottom right corner.
        NTVisualStyles.DrawBackground(g, "STATUS", 3, 1, rect);
    }

    /// <summary>
    ///  The size grip of a status strip. Returns <see langword="false"/> when the theme asks for the dots of Windows
    ///  (<c>"glyph": "sizeGrip"</c>): the renderer draws them in its own colors.
    /// </summary>
    internal static bool DrawStatusStripGrip(Graphics g, Rectangle rect, bool rightToLeft)
    {
        NTPartStyle style = NTTheme.Current.GetPart("STATUS", 3, 1);
        if (style.Glyph is null or NTGlyph.SizeGrip && string.IsNullOrEmpty(style.Image))
        {
            return false;
        }

        if (!rightToLeft)
        {
            DrawSizeGrip(g, rect);
            return true;
        }

        Drawing.Drawing2D.GraphicsState state = g.Save();
        g.TranslateTransform((2 * rect.X) + rect.Width - 1, 0);
        g.ScaleTransform(-1, 1);
        DrawSizeGrip(g, rect);
        g.Restore(state);
        return true;
    }

    /// <summary>
    ///  DrawEdge with the theme: the 3D edges become one pixel lines in the theme's border colors (sunken edges like
    ///  text boxes, raised edges like buttons, etched and bump edges like group boxes).
    /// </summary>
    internal static void DrawEdge(Graphics g, Rectangle rect, int edge, int flags)
    {
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return;
        }

        if ((flags & BF_DIAGONAL) != 0)
        {
            NTClassic.DrawEdge(g, rect, edge, flags);
            return;
        }

        bool sunken = (edge & (BDR_SUNKENOUTER | BDR_SUNKENINNER)) != 0;
        bool raised = (edge & (BDR_RAISEDOUTER | BDR_RAISEDINNER)) != 0;
        Color color = (flags & BF_MONO) != 0 ? NTTheme.Get(KnownColor.WindowFrame)
            : (flags & BF_FLAT) != 0 ? NTTheme.ControlBorder
            : sunken && raised ? NTTheme.Get("GroupBox.Border")
            : sunken ? NTTheme.ControlBorder
            : raised ? NTTheme.Get("Button.Border")
            : Color.Empty;

        if ((flags & BF_MIDDLE) != 0)
        {
            Color middle = (flags & (BF_MONO | BF_FLAT)) != 0 ? NTTheme.Get(KnownColor.Window) : NTTheme.Get(KnownColor.Control);
            g.FillRectangle(NTThemeBrushes.Brush(middle), rect);
        }

        if (color.IsEmpty)
        {
            return;
        }

        SolidBrush brush = NTThemeBrushes.Brush(color);
        if ((flags & BF_LEFT) != 0)
        {
            g.FillRectangle(brush, rect.Left, rect.Top, 1, rect.Height);
        }

        if ((flags & BF_TOP) != 0)
        {
            g.FillRectangle(brush, rect.Left, rect.Top, rect.Width, 1);
        }

        if ((flags & BF_RIGHT) != 0)
        {
            g.FillRectangle(brush, rect.Right - 1, rect.Top, 1, rect.Height);
        }

        if ((flags & BF_BOTTOM) != 0)
        {
            g.FillRectangle(brush, rect.Left, rect.Bottom - 1, rect.Width, 1);
        }
    }
}
