// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace System.Windows.Forms;

// What the native window procedure of the DataGridView did (WM_GETDLGCODE, WM_LBUTTONDOWN, WM_CONTEXTMENU,
// ScrollWindow, the XOR feedback of column/row resizing and reordering), reimplemented without native code.
public partial class DataGridView
{
    [ThreadStatic]
    private static Graphics? t_measureGraphics;

    /// <summary>
    ///  Whether the dark mode visuals of the cells apply (link colors, sort glyph, contrasted colors): the dark color
    ///  mode, or a dark theme selected with Application.SetTheme. WinForms-NT implements the .NET 10 behavior: the
    ///  "System.Windows.Forms.DataGridViewDarkModeTheming" switch is on unless the application turns it off (the
    ///  upstream default depends on the target framework of the entry assembly, unknown under test hosts).
    /// </summary>
    internal static bool NTDarkModeTheming => (Application.IsDarkModeEnabled || NTTheme.IsDark) && NTDarkModeThemingSwitch;

    /// <summary>The DataGridViewDarkModeTheming switch: on unless the application turns it off.</summary>
    internal static bool NTDarkModeThemingSwitch
        => !AppContext.TryGetSwitch(AppContextSwitches.DataGridViewDarkModeThemingSwitchName, out bool enabled) || enabled;

    /// <summary>A finger dragged on the grid scrolls it.</summary>
    internal override bool NTTouchScrolls => _vertScrollBar.Visible || _horizScrollBar.Visible;

    /// <summary>
    ///  From the grid's scroll bars, whose last position is <c>Maximum - LargeChange</c> (the grid sets the maximum to
    ///  the whole extent).
    /// </summary>
    internal override bool? NTCanScrollFurther(bool vertical, bool forward)
    {
        ScrollBar bar = vertical ? _vertScrollBar : _horizScrollBar;
        if (!bar.Visible || !bar.Enabled)
        {
            return false;
        }

        return forward ? bar.Value + bar.LargeChange < bar.Maximum : bar.Value > bar.Minimum;
    }

    /// <summary>WM_MOUSEHWHEEL (and horizontal touch panning): scrolls the columns by the delta in pixels.</summary>
    internal override bool NTOnMouseWheel(Point location, int deltaX, int deltaY)
    {
        if (deltaY != 0 || deltaX == 0)
        {
            return base.NTOnMouseWheel(location, deltaX, deltaY);
        }

        if (!_horizScrollBar.Visible || !_horizScrollBar.Enabled)
        {
            return false;
        }

        int offset = Math.Clamp(HorizontalScrollingOffset + deltaX, 0, Math.Max(0, _horizScrollBar.Maximum - _horizScrollBar.LargeChange + 1));
        HorizontalScrollingOffset = offset;
        return true;
    }

    /// <summary>The text of the cell tooltip (tests and diagnostics).</summary>
    internal string NTToolTipText => ToolTipPrivate;

    /// <summary>
    ///  A measuring <see cref="Graphics"/> (replaces <c>GdiCache.GetScreenDCGraphics()</c>): one per thread, on a 1x1
    ///  bitmap, never disposed by the caller (<see cref="MeasureScope.Dispose"/> does nothing).
    /// </summary>
    internal static MeasureScope NTMeasureGraphics()
    {
        if (t_measureGraphics is null)
        {
            Bitmap bitmap = new(1, 1, PixelFormat.Format32bppArgb);
            t_measureGraphics = Graphics.FromImage(bitmap);
            t_measureGraphics.TextRenderingHint = TextRenderingHint.AntiAlias;
        }

        return new MeasureScope(t_measureGraphics);
    }

    internal readonly struct MeasureScope(Graphics graphics) : IDisposable
    {
        public Graphics Graphics { get; } = graphics;

        public static implicit operator Graphics(MeasureScope scope) => scope.Graphics;

        public void Dispose()
        {
        }
    }

    /// <summary>
    ///  The height GDI DrawText measures for text that TextRenderer measured as <paramref name="measuredHeight"/>:
    ///  GDI lines are the text metric height (ascent + descent, 15 pixels for Segoe UI 9pt) while the managed
    ///  measurement uses the line spacing (16). The cell layout of Windows (header sort glyph room, row auto sizing)
    ///  depends on it.
    /// </summary>
    internal static int NTGdiTextHeight(Font font, int measuredHeight)
    {
        if (font.ShouldSerializeLineHeight())
        {
            // The lines are as high as the font says.
            return measuredHeight;
        }

        FontFamily family = font.FontFamily;
        FontStyle style = font.Style;
        float em = family.GetEmHeight(style);
        float pixels = font.SizeInPoints * 96f / 72f;
        int lineSpacing = Math.Max(1, (int)Math.Ceiling(pixels * family.GetLineSpacing(style) / em));
        int textHeight = Math.Max(1, (int)(pixels * (family.GetCellAscent(style) + family.GetCellDescent(style)) / em));
        if (textHeight >= lineSpacing)
        {
            return measuredHeight;
        }

        int lines = Math.Max(1, (int)Math.Round(measuredHeight / (double)lineSpacing));
        return Math.Min(measuredHeight, lines * textHeight + Math.Max(0, measuredHeight - lines * lineSpacing));
    }

    /// <summary>
    ///  Loads an icon resource of the assembly (<c>System.Windows.Forms.&lt;name&gt;</c>) as a bitmap of
    ///  <paramref name="size"/> (the icon's default size when empty), like <c>ScaleHelper.GetIconResourceAsBitmap</c>.
    /// </summary>
    internal static Bitmap NTGetIconResourceAsBitmap(Type type, string name, Size size)
    {
        using Icon icon = size.IsEmpty ? new Icon(type, name) : new Icon(new Icon(type, name), size);
        return icon.ToBitmap();
    }

    /// <summary>
    ///  ControlPaint.EnforceHeaderCellDividerContrast with the theme's window frame color (the upstream helper paints
    ///  with the unresolved system color).
    /// </summary>
    internal static void NTEnforceHeaderCellDividerContrast(Graphics graphics, Rectangle bounds)
    {
        using var pen = SystemColors.WindowFrame.GetCachedPenScope();
        graphics.DrawLine(pen, bounds.Right - 1, bounds.Y - 1, bounds.Right - 1, bounds.Bottom);
    }

    /// <summary>The default data error dialog (MessageBox) when no DataError handler is attached.</summary>
    private static void NTShowDataErrorDialog(string errorText)
        => MessageBox.NTShowOrBegin(null, errorText, SR.DataGridView_ErrorMessageCaption, MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1, 0);

    /// <summary>
    ///  Overlay scroll bars: the scroll bar children get a zero thickness (the layout uses the scroll bar metrics, which
    ///  are 0) and their indicators are drawn by the grid over the data area.
    /// </summary>
    private void NTAttachOverlayScrollBars()
    {
        _vertScrollBar.NTEngine.AttachOverlay(this, () => _vertScrollBar.Visible, () => _layout.Data);
        _horizScrollBar.NTEngine.AttachOverlay(this, () => _horizScrollBar.Visible, () => _layout.Data);
    }

    /// <summary>The scroll bar metrics may have changed (scroll bar mode): lay out the grid again.</summary>
    internal override void NTOnMetricsChanged() => PerformLayout();

    /// <summary>SystemEvents.UserPreferenceChanged (VisualStyle): the theme changed.</summary>
    private void NTOnThemeChanged(object? sender, EventArgs e)
        => OnUserPreferenceChanged(Microsoft.Win32.UserPreferenceCategory.VisualStyle);

    // ---------------------------------------------------------------------------------------------------------------
    // Keyboard
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>WM_GETDLGCODE: arrows and characters, and Tab when <see cref="StandardTab"/> is off.</summary>
    internal override NTDialogCodes NTDialogCode
    {
        get
        {
            NTDialogCodes codes = NTDialogCodes.WantArrows | NTDialogCodes.WantChars;
            Keys modifierKeys = ModifierKeys;
            if (GetTabKeyEffective((modifierKeys & Keys.Shift) == Keys.Shift, (modifierKeys & Keys.Control) == Keys.Control))
            {
                codes |= NTDialogCodes.WantTab;
            }

            return codes;
        }
    }

    /// <summary>
    ///  Replaces <c>SendMessage(EditingControl, msg, wParam, lParam)</c> for key messages: the key goes through the
    ///  target's key events and its default handling.
    /// </summary>
    private static void NTForwardKeyMessage(Control target, ref Message m)
    {
        Message forwarded = Message.Create(target, m.Msg, m.WParam, m.LParam);
        switch (m.Msg)
        {
            case Message.WM_KEYDOWN:
            case Message.WM_SYSKEYDOWN:
                if (!target.ProcessKeyMessage(ref forwarded) && !target.IsDisposed)
                {
                    target.NTDefaultKeyDown(new KeyEventArgs((Keys)forwarded.WParam | ModifierKeys));
                }

                break;
            case Message.WM_CHAR:
                if (!target.ProcessKeyMessage(ref forwarded) && !target.IsDisposed && (char)forwarded.WParam != '\0')
                {
                    target.NTDefaultKeyPress(new KeyPressEventArgs((char)forwarded.WParam));
                }

                break;
        }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Mouse
    // ---------------------------------------------------------------------------------------------------------------

    internal override void NTOnMouseDown(Point location, MouseButtons button, int clicks)
    {
        // WM_LBUTTONDOWN/WM_LBUTTONDBLCLK: if OnEnter is called, it's because of a mouse down event, and not a TAB key.
        if (button != MouseButtons.Left)
        {
            base.NTOnMouseDown(location, button, clicks);
            return;
        }

        _dataGridViewOper[OperationInMouseDown] = true;
        try
        {
            base.NTOnMouseDown(location, button, clicks);
        }
        finally
        {
            _dataGridViewOper[OperationInMouseDown] = false;
        }
    }

    /// <summary>WM_CONTEXTMENU: the context menu of the cell under the mouse.</summary>
    internal override void NTOnContextMenu(Point clientLocation, bool keyboardActivated)
    {
        ContextMenuStrip? contextMenuStrip;
        Point client;
        if (keyboardActivated)
        {
            client = new Point(Width / 2, Height / 2);
            contextMenuStrip = ContextMenuStrip;
        }
        else
        {
            client = clientLocation;
            HitTestInfo hti = HitTest(client.X, client.Y);
            DataGridViewCell? dataGridViewCell = hti.Type switch
            {
                DataGridViewHitTestType.Cell => Rows.SharedRow(hti._row).Cells[hti._col],
                DataGridViewHitTestType.ColumnHeader => Columns[hti._col].HeaderCell,
                DataGridViewHitTestType.RowHeader => Rows.SharedRow(hti._row).HeaderCell,
                DataGridViewHitTestType.TopLeftHeader => TopLeftHeaderCell,
                _ => null,
            };

            contextMenuStrip = dataGridViewCell is not null
                ? dataGridViewCell.GetInheritedContextMenuStrip(hti._row)
                : ContextMenuStrip;
        }

        if (contextMenuStrip is not null && ClientRectangle.Contains(client))
        {
            contextMenuStrip.ShowInternal(this, client, keyboardActivated);
        }
        else
        {
            base.NTOnContextMenu(clientLocation, keyboardActivated);
        }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Scrolling and feedback
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>The area scrolled horizontally (the native code scrolled the window bits of its region rectangles).</summary>
    private Rectangle[]? CreateScrollableRegion(Rectangle scroll)
    {
        _cachedScrollableRegion = scroll.Width > 0 && scroll.Height > 0 ? [scroll] : [];
        return _cachedScrollableRegion;
    }

    /// <summary>ScrollWindow: there is no window to blit, the scrolled areas are repainted.</summary>
    private void ScrollRectangles(Rectangle[]? rects, int change)
    {
        if (rects is null)
        {
            return;
        }

        if (MouseButtons != MouseButtons.None)
        {
            _dataGridViewState1[State1_ScrolledSinceMouseDown] = true;
        }

        foreach (Rectangle rect in rects)
        {
            Invalidate(rect);
        }
    }

    /// <summary>The column reordering feedback: a 3 pixel halftone frame inverted on the screen (PATINVERT).</summary>
    private void DrawShadowRect(Rectangle r)
    {
        const int Thickness = 3;
        if (!IsHandleCreated)
        {
            return;
        }

        Rectangle screen = RectangleToScreen(r);
        NTReversible.InvertRectangle(new Rectangle(screen.X, screen.Y, screen.Width, Thickness), halftone: true);
        NTReversible.InvertRectangle(new Rectangle(screen.X, screen.Bottom - Thickness, screen.Width, Thickness), halftone: true);
        NTReversible.InvertRectangle(new Rectangle(screen.X, screen.Y + Thickness, Thickness, screen.Height - 2 * Thickness), halftone: true);
        NTReversible.InvertRectangle(new Rectangle(screen.Right - Thickness, screen.Y + Thickness, Thickness, screen.Height - 2 * Thickness), halftone: true);
    }

    /// <summary>The column/row resizing feedback: a halftone bar inverted on the screen (PATINVERT).</summary>
    private void DrawSplitBar(Rectangle r)
    {
        if (IsHandleCreated)
        {
            NTReversible.InvertRectangle(RectangleToScreen(r), halftone: true);
        }
    }
}
