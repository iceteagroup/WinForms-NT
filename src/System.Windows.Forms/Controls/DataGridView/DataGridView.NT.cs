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

    // The part of the selected cells of a row; the states are those of the items of a list view (LISS_*).
    private const string NTThemeClass = "DATAGRIDVIEW";
    private const int NTPartRow = 1;
    private const int NTRowSelected = 3;

    /// <summary>Themes with inset fields draw the grid as a well; its border has the same width either way.</summary>
    internal override bool NTIsWell => BorderStyle != BorderStyle.None && Application.RenderWithVisualStyles;

    /// <summary>
    ///  Draws the background of a selected cell as the theme part DATAGRIDVIEW/1, when the theme has it and the cell the
    ///  default selection colors: selected cells next to each other in a row are one shape, without the grid lines. The
    ///  cell paints its content over it.
    /// </summary>
    internal void NTPaintSelectedCell(DataGridViewCell cell, Graphics g, Rectangle bounds, int rowIndex, DataGridViewElementStates cellState,
        ref DataGridViewCellStyle style, ref DataGridViewPaintParts parts)
    {
        const DataGridViewPaintParts Needed = DataGridViewPaintParts.Background | DataGridViewPaintParts.SelectionBackground;
        if (rowIndex < 0 || cell.ColumnIndex < 0 || (cellState & DataGridViewElementStates.Selected) == 0 || (parts & Needed) != Needed
            || !NTVisualStyles.IsStyled(NTThemeClass, NTPartRow, NTRowSelected)
            || style.SelectionBackColor != DefaultSelectionBackBrush.Color
            || (EditingControl is not null && _ptCurrentCell.X == cell.ColumnIndex && _ptCurrentCell.Y == rowIndex))
        {
            return;
        }

        bool joinsPrevious = IsSelected(Columns.GetPreviousColumn(cell.OwningColumn!, DataGridViewElementStates.Visible, DataGridViewElementStates.None));
        bool joinsNext = IsSelected(Columns.GetNextColumn(cell.OwningColumn!, DataGridViewElementStates.Visible, DataGridViewElementStates.None));
        if (RightToLeftInternal)
        {
            (joinsPrevious, joinsNext) = (joinsNext, joinsPrevious);
        }

        g.FillRectangle(NTThemeBrushes.Brush(style.BackColor), bounds);
        NTVisualStyles.DrawCellOfRow(g, NTThemeClass, NTPartRow, NTRowSelected, bounds, joinsPrevious, joinsNext);

        // (a copy: the style may be one the application gave to CellFormatting)
        style = new DataGridViewCellStyle(style) { SelectionBackColor = Color.Transparent };
        if (style.SelectionForeColor == DefaultSelectionForeBrush.Color
            && NTVisualStyles.GetColor(NTThemeClass, NTPartRow, NTRowSelected, VisualStyles.ColorProperty.TextColor) is { } text)
        {
            style.SelectionForeColor = text;
        }

        parts &= ~DataGridViewPaintParts.Border;

        bool IsSelected(DataGridViewColumn? column)
            => column is not null && IsSharedCellSelected(Rows.SharedRow(rowIndex).Cells[column.Index], rowIndex);
    }

    /// <summary>The cells next to a cell that was selected or deselected begin or end the shape of the selection.</summary>
    private void NTInvalidateJoinedCells(DataGridViewCell cell)
    {
        if (cell.OwningColumn is null || !NTVisualStyles.IsStyled(NTThemeClass, NTPartRow, NTRowSelected))
        {
            return;
        }

        foreach (DataGridViewColumn? column in (ReadOnlySpan<DataGridViewColumn?>)
            [
                Columns.GetPreviousColumn(cell.OwningColumn, DataGridViewElementStates.Visible, DataGridViewElementStates.None),
                Columns.GetNextColumn(cell.OwningColumn, DataGridViewElementStates.Visible, DataGridViewElementStates.None),
            ])
        {
            if (column is not null)
            {
                InvalidateCellPrivate(column.Index, cell.RowIndex);
            }
        }
    }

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

    /// <summary>A finger covers a row to scroll it: the content follows the finger.</summary>
    internal override int NTTouchLineHeight(bool vertical)
        => vertical && DisplayedBandsInfo.FirstDisplayedScrollingRow is >= 0 and var row ? Rows.SharedRow(row).GetHeight(row) : 0;

    // Above this many rows, some of them hidden, counting the rows above the first one shown costs too much for each frame.
    private const int MaxCountedRows = 5000;

    internal override IEnumerable<(NTScrollBar Bar, Point Origin)> NTDragBars
    {
        get
        {
            foreach (ScrollBar bar in new ScrollBar[] { _vertScrollBar, _horizScrollBar })
            {
                if (bar.Visible && bar.Enabled)
                {
                    yield return (bar.NTEngine, bar.NTClientOriginOnSurface);
                }
            }
        }
    }

    internal override NTScrollArea? NTScrollArea
    {
        get
        {
            int first = DisplayedBandsInfo.FirstDisplayedScrollingRow;
            bool vertical = _vertScrollBar.Visible && _vertScrollBar.Enabled && first >= 0;
            bool horizontal = _horizScrollBar.Visible && _horizScrollBar.Enabled;
            if (!(vertical || horizontal) || _layout._dirty || RightToLeftInternal)
            {
                return null;
            }

            int visibleRows = Rows.GetRowCount(DataGridViewElementStates.Visible);
            bool allVisible = visibleRows == Rows.Count;
            if (vertical && !allVisible && Rows.Count > MaxCountedRows)
            {
                return null;
            }

            const DataGridViewElementStates Frozen = DataGridViewElementStates.Visible | DataGridViewElementStates.Frozen;
            int frozenHeight = Rows.GetRowsHeight(Frozen);
            int frozenWidth = Columns.GetColumnsWidth(Frozen);
            Rectangle data = _layout.Data;
            Rectangle cells = Rectangle.FromLTRB(Math.Min(data.Left + frozenWidth, data.Right), Math.Min(data.Top + frozenHeight, data.Bottom), data.Right, data.Bottom);
            if (cells.Width <= 0 || cells.Height <= 0)
            {
                return null;
            }

            // The headers move with the cells on one axis, as the frozen rows and columns do.
            List<(Rectangle Bounds, bool Horizontal, bool Vertical)> parts = [(cells, horizontal, vertical)];
            Rectangle bounds = data;
            if (frozenWidth > 0)
            {
                parts.Add((new Rectangle(data.Left, cells.Top, frozenWidth, cells.Height), false, vertical));
            }

            if (frozenHeight > 0)
            {
                parts.Add((new Rectangle(cells.Left, data.Top, cells.Width, frozenHeight), horizontal, false));
            }

            if (_layout.ColumnHeadersVisible)
            {
                Rectangle headers = _layout.ColumnHeaders;
                parts.Add((new Rectangle(cells.Left, headers.Top, cells.Width, headers.Height + _filterRowHeight), horizontal, false));
                bounds = Rectangle.Union(bounds, headers);
            }

            if (_layout.RowHeadersVisible)
            {
                Rectangle headers = _layout.RowHeaders;
                parts.Add((new Rectangle(headers.Left, cells.Top, headers.Width, cells.Height), false, vertical));
                bounds = Rectangle.Union(bounds, headers);
            }

            int HeightOf(int row) => Rows.SharedRow(row).GetHeight(row);
            int frozenRows = Rows.GetRowCount(Frozen);
            int position = 0;
            int max = 0;
            int line = Math.Max(1, vertical ? HeightOf(first) : 0);
            (int[] Before, int[] After) distances = ([], []);
            if (vertical)
            {
                // The rows of the last page: the wheel stops when they fill the area.
                int fitting = 0;
                int height = 0;
                for (int row = Rows.GetLastRow(DataGridViewElementStates.Visible); row >= 0 && (height += HeightOf(row)) <= cells.Height;
                    row = Rows.GetPreviousRow(row, DataGridViewElementStates.Visible, DataGridViewElementStates.Frozen))
                {
                    fitting++;
                }

                int above = first;
                for (int row = 0; !allVisible && row < first; row++)
                {
                    above -= (Rows.GetRowState(row) & DataGridViewElementStates.Visible) == 0 ? 1 : 0;
                }

                position = above - frozenRows;
                max = Math.Max(position, visibleRows - frozenRows - Math.Max(1, fitting));
                int[] shown = allVisible ? [] : NTRowsAround(first);
                distances = NTScrollArea.Distances(line, n =>
                {
                    int row = allVisible ? first + n : n + NTScrollArea.KnownRows is >= 0 and var i && i < shown.Length ? shown[i] : -1;
                    return row >= frozenRows && row < Rows.Count ? HeightOf(row) : null;
                });
            }

            int lines = SystemInformation.MouseWheelScrollLines;
            return new NTScrollArea(
                bounds,
                new Point(HorizontalScrollingOffset, position),
                new Point(horizontal ? Math.Max(0, _horizScrollBar.Maximum - _horizScrollBar.LargeChange + 1) : 0, max),
                line)
            {
                // Pages per notch (-1) scroll by height: the server alone knows.
                Wheel = Math.Max(0, lines),
                WheelX = 120,
                KeepsWheelRest = true,
                Keys = vertical ? NTGridKeys(first, cells.Height) : null,
                Before = distances.Before,
                After = distances.After,
                Parts = [.. parts],
            };
        }
    }

    // The keys of the current row, in a grid with no hidden rows: the arrows move it a row, and Home and End go to the
    // first and the last row with Control (alone they go to the first and the last column).
    private NTScrollKeys? NTGridKeys(int first, int height)
    {
        if (!Focused || CurrentCell is not { RowIndex: var current } || current < 0 || Rows.GetRowCount(DataGridViewElementStates.Visible) != Rows.Count)
        {
            return null;
        }

        // The rows entirely in view from the first one.
        int visible = 0;
        for (int row = first, used = 0; row < Rows.Count && (used += Rows.SharedRow(row).GetHeight(row)) <= height; row++)
        {
            visible++;
        }

        // A page key scrolls the grid by all the rows in view.
        return NTScrollKeys.Of(current, first, Math.Max(1, visible), 1, NTScrollEnds.WithControl) is { } keys ? keys with { Page = Math.Max(1, visible) } : null;
    }

    /// <summary>The visible scrolling rows around one, at index <see cref="NTScrollArea.KnownRows"/> (-1: none).</summary>
    private int[] NTRowsAround(int first)
    {
        const int Known = NTScrollArea.KnownRows;
        int[] rows = new int[(2 * Known) + 1];
        Array.Fill(rows, -1);
        rows[Known] = first;
        for (int i = Known - 1; i >= 0 && rows[i + 1] >= 0; i--)
        {
            rows[i] = Rows.GetPreviousRow(rows[i + 1], DataGridViewElementStates.Visible, DataGridViewElementStates.Frozen);
        }

        for (int i = Known + 1; i < rows.Length && rows[i - 1] >= 0; i++)
        {
            rows[i] = Rows.GetNextRow(rows[i - 1], DataGridViewElementStates.Visible);
        }

        return rows;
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
            if (!NTFilterMouseDown(location, button))
            {
                base.NTOnMouseDown(location, button, clicks);
            }
        }
        finally
        {
            _dataGridViewOper[OperationInMouseDown] = false;
        }
    }

    internal override void NTOnMouseUp(Point location, MouseButtons button)
    {
        if (button != MouseButtons.Left || !NTFilterMouseUp())
        {
            base.NTOnMouseUp(location, button);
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
