// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms.VisualStyles;

namespace System.Windows.Forms;

// The parts of the filters in the headers: a button in each column header and, below the headers, a row of boxes. The
// boxes are painted; a text box or a check box takes the place of the one that has the focus.
public partial class DataGridView
{
    private const int FilterTypingDelay = 200;

    private bool _showFilterRow;
    private int _filterRowHeight;
    private int _filterHotColumn = -1;
    private bool _filterMouseDown;
    private DataGridViewFilterTextBox? _filterTextBox;
    private DataGridViewFilterCheckBox? _filterCheckBox;
    private DataGridViewColumn? _filterBoxColumn;
    private Timer? _filterTyping;
    private bool _updatingFilterBox;
    private DataGridViewFilterMenu? _filterMenu;
    // The menu that the mouse press being handled closed: its own button does not open it again.
    private DataGridViewColumn? _filterMenuClosedByPress;

    /// <summary>
    ///  Gets or sets whether a row of boxes below the column headers filters the rows while the user types. The boxes take
    ///  <c>berlin</c> (contains; a number or date: equals), <c>=x</c>, <c>&lt;&gt;x</c>, <c>!x</c>, <c>a*</c>,
    ///  <c>&gt;10</c>, <c>10..20</c>, <c>=</c> (blank) and <c>&lt;&gt;</c> (not blank).
    /// </summary>
    /// <remarks><para>The row is a part of the column headers: it needs <see cref="ColumnHeadersVisible"/>.</para></remarks>
    [DefaultValue(false)]
    [SRCategory(nameof(SR.CatAppearance))]
    [Description("Whether a row of boxes below the column headers filters the rows while the user types.")]
    public bool ShowFilterRow
    {
        get => _showFilterRow;
        set
        {
            if (_showFilterRow != value)
            {
                _showFilterRow = value;
                NTEndFilterBox();
                NTOnFilterPartsChanged();
            }
        }
    }

    /// <summary>Opens the filter menu of a column (<see cref="AllowUserToFilterRows"/>).</summary>
    /// <param name="column">The column.</param>
    /// <returns>Whether the menu opened: the column can be filtered and is visible.</returns>
    public bool ShowFilterMenu(DataGridViewColumn column)
    {
        ArgumentNullException.ThrowIfNull(column);
        if (column.DataGridView != this)
        {
            throw new ArgumentException(SR.DataGridView_ColumnDoesNotBelongToDataGridView);
        }

        if (!NTShowsFilterButton(column) || !IsHandleCreated || !Enabled || !ScrollColumnIntoView(column.Index, -1, committed: false, forCurrentCellChange: false))
        {
            return false;
        }

        NTEndFilterBox();
        _filterMenu?.Close();
        DataGridViewFilterMenu menu = new(this, column);
        _filterMenu = menu;
        menu.Closed += (sender, e) =>
        {
            if (_filterMenu == menu)
            {
                _filterMenu = null;
            }

            NTInvalidateHeader(column);
            _filterMenuClosedByPress = e.CloseReason == ToolStripDropDownCloseReason.AppClicked ? column : null;
            // Not while it still handles the key or click that closed it.
            if (IsHandleCreated)
            {
                BeginInvoke(() =>
                {
                    _filterMenuClosedByPress = null;
                    menu.Dispose();
                });
            }
            else
            {
                menu.Dispose();
            }
        };
        NTInvalidateHeader(column);
        Rectangle header = GetCellDisplayRectangle(column.Index, -1, cutOverflow: true);
        Rectangle button = NTFilterButtonBounds(column);
        menu.Show(this, new Point(RightToLeftInternal ? button.Left : button.Right, header.Bottom), RightToLeftInternal ? ToolStripDropDownDirection.BelowRight : ToolStripDropDownDirection.BelowLeft);
        return true;
    }

    /// <summary>The filter menu that is open (tests, automation).</summary>
    internal DataGridViewFilterMenu? NTFilterMenu => _filterMenu;

    /// <summary>The control that edits a box of the filter row (tests, accessibility).</summary>
    internal Control? NTFilterBox => _filterBoxColumn is null ? null : NTIsCheckFilter(_filterBoxColumn) ? _filterCheckBox : _filterTextBox;

    internal DataGridViewColumn? NTFilterBoxColumn => _filterBoxColumn;

    /// <summary>What the filter row adds to the height of the column headers.</summary>
    internal int NTFilterRowHeight => _filterRowHeight;

    internal bool NTIsFilterBox(Control control) => control == _filterTextBox || control == _filterCheckBox;

    private static bool NTIsCheckFilter(DataGridViewColumn column) => column is DataGridViewCheckBoxColumn;

    /// <summary>Whether the user can filter a column, by its menu or by its box.</summary>
    internal static bool NTCanFilter(DataGridViewColumn? column) => column is { CanUserFilter: true } && DataGridViewFilterReader.CanFilter(column);

    internal bool NTShowsFilterButton(DataGridViewColumn? column) => _allowUserToFilterRows && column is { Visible: true } && NTCanFilter(column);

    /// <summary>The space that the filter button takes from the text of a header.</summary>
    internal int NTFilterButtonWidth => LogicalToDeviceUnits(24);

    /// <summary>The filter button in the bounds of a header cell.</summary>
    internal Rectangle NTFilterButtonIn(Rectangle cell)
    {
        int size = LogicalToDeviceUnits(18);
        int margin = LogicalToDeviceUnits(6);
        return new Rectangle(RightToLeftInternal ? cell.X + margin : cell.Right - margin - size, cell.Y + ((cell.Height - size) / 2), size, size);
    }

    /// <summary>The filter button of a column in the grid, empty when it is not displayed.</summary>
    internal Rectangle NTFilterButtonBounds(DataGridViewColumn column)
    {
        if (!NTShowsFilterButton(column) || !_layout.ColumnHeadersVisible)
        {
            return Rectangle.Empty;
        }

        Rectangle header = GetCellDisplayRectangle(column.Index, -1, cutOverflow: false);
        return header.Width < NTFilterButtonWidth ? Rectangle.Empty : NTFilterButtonIn(header);
    }

    /// <summary>The bounds of the filter row, without the part above the row headers.</summary>
    internal Rectangle NTFilterRowBounds => _filterRowHeight == 0 ? Rectangle.Empty
        : new Rectangle(_layout.ColumnHeaders.X, _layout.ColumnHeaders.Bottom, _layout.ColumnHeaders.Width, _filterRowHeight);

    /// <summary>The box of a column in the filter row, empty when it is not displayed.</summary>
    internal Rectangle NTFilterBoxBounds(DataGridViewColumn column)
    {
        Rectangle row = NTFilterRowBounds;
        return row.IsEmpty || !NTCanFilter(column) || GetColumnDisplayRectanglePrivate(column.Index, cutOverflow: true) is not { IsEmpty: false } bounds
            ? Rectangle.Empty : NTFilterBoxIn(bounds, row);
    }

    private Rectangle NTFilterBoxIn(Rectangle bounds, Rectangle row)
    {
        int margin = LogicalToDeviceUnits(3);
        bounds = new Rectangle(bounds.X + margin, row.Y + margin, bounds.Width - (2 * margin) - 1, row.Height - (2 * margin) - 1);
        return bounds.Width < 4 ? Rectangle.Empty : bounds;
    }

    /// <summary>Called by the layout: the height that the filter row takes below the headers.</summary>
    private int NTMeasureFilterRow(int available)
    {
        _filterRowHeight = 0;
        if (_showFilterRow && Columns.Count > 0)
        {
            Font font = DefaultCellStyle.Font ?? Font;
            _filterRowHeight = Math.Min(available, NTFilterTextBox(font).PreferredHeight + (2 * LogicalToDeviceUnits(3)) + 1);
        }

        return _filterRowHeight;
    }

    private DataGridViewFilterTextBox NTFilterTextBox(Font font)
    {
        if (_filterTextBox is null)
        {
            _filterTextBox = new DataGridViewFilterTextBox(this) { Visible = false, TabStop = false, AutoSize = false };
            _filterTextBox.TextChanged += NTOnFilterBoxChanged;
            _filterTextBox.LostFocus += NTOnFilterBoxLostFocus;
            NTAddFilterBox(_filterTextBox);
        }

        if (!_filterTextBox.Font.Equals(font))
        {
            _filterTextBox.Font = font;
        }

        return _filterTextBox;
    }

    // Called by the layout, which must not start another one.
    private void NTAddFilterBox(Control box)
    {
        SuspendLayout();
        try
        {
            Controls.Add(box);
        }
        finally
        {
            ResumeLayout(performLayout: false);
        }
    }

    private DataGridViewFilterCheckBox NTFilterCheckBox()
    {
        if (_filterCheckBox is null)
        {
            _filterCheckBox = new DataGridViewFilterCheckBox(this) { Visible = false, TabStop = false };
            _filterCheckBox.CheckStateChanged += NTOnFilterBoxChanged;
            _filterCheckBox.LostFocus += NTOnFilterBoxLostFocus;
            NTAddFilterBox(_filterCheckBox);
        }

        return _filterCheckBox;
    }

    internal void NTOnFilterPartsChanged()
    {
        if (!_allowUserToFilterRows)
        {
            _filterMenu?.Close();
        }

        // The headers are measured with their buttons.
        OnGlobalAutoSize();
        PerformLayoutPrivate(useRowShortcut: false, computeVisibleRows: true, invalidInAdjustFillingColumns: false, repositionEditingControl: true);
        Invalidate();
    }

    /// <summary>The filters changed: the headers and the boxes show it.</summary>
    private void NTUpdateFilterParts()
    {
        if (!IsHandleCreated)
        {
            return;
        }

        Invalidate(Rectangle.Union(_layout.ColumnHeaders, NTFilterRowBounds.IsEmpty ? _layout.ColumnHeaders : NTFilterRowBounds));
        if (_filterBoxColumn is not null && _filterTyping is not { Enabled: true })
        {
            NTShowFilterBoxText();
        }
    }

    private void NTInvalidateHeader(DataGridViewColumn column)
    {
        if (IsHandleCreated && column.DataGridView == this)
        {
            InvalidateCellPrivate(column.Index, -1);
        }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Painting
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>The funnel in a column header: an outline, filled in the accent color while the column is filtered.</summary>
    internal void NTPaintFilterButton(Graphics g, Rectangle button, DataGridViewColumn column, Color text)
    {
        bool active = NTFilterOf(column) is not null;
        bool open = _filterMenu?.Column == column;
        bool hot = _filterHotColumn == column.Index;
        GraphicsState state = g.Save();
        VisualPaint.Smooth(g);
        if (hot || open)
        {
            VisualPaint.FillRound(g, VisualPaint.Alpha(text, open ? 0.2 : 0.1), button, LogicalToDeviceUnits(4));
        }

        Color color = active ? NTFilterAccent : hot || open ? text : VisualPaint.Alpha(text, 0.65);
        float unit = button.Width / 18f;
        float x = button.X + (3.5f * unit), y = button.Y + (4f * unit);
        PointF[] funnel =
        [
            new(x, y), new(x + (11 * unit), y), new(x + (6.75f * unit), y + (5.25f * unit)), new(x + (6.75f * unit), y + (10 * unit)),
            new(x + (4.25f * unit), y + (8.5f * unit)), new(x + (4.25f * unit), y + (5.25f * unit)),
        ];
        if (active)
        {
            using SolidBrush brush = new(color);
            g.FillPolygon(brush, funnel);
        }

        using (Pen pen = new(color, 1.2f * unit) { LineJoin = LineJoin.Round })
        {
            g.DrawPolygon(pen, funnel);
        }

        g.Restore(state);
    }

    private static Color NTFilterAccent => ModernTheme.Get("DataGridViewFilter.Active", ModernTheme.Palette("Accent"), ModernTheme.Palette("Accent"));

    /// <summary>The text color of the box of a condition that can't be read, such as a number with a mistake.</summary>
    internal static Color NTFilterErrorColor => ModernTheme.Get("DataGridViewFilter.Error", "#C42B1C", "#FF99A4");

    private void NTPaintFilterRow(Graphics g, Rectangle clip)
    {
        Rectangle row = NTFilterRowBounds;
        if (row.IsEmpty)
        {
            return;
        }

        Rectangle all = _layout.RowHeadersVisible ? Rectangle.Union(row, new Rectangle(_layout.TopLeftHeader.X, row.Y, _layout.TopLeftHeader.Width, row.Height)) : row;
        if (!clip.IntersectsWith(all))
        {
            return;
        }

        DataGridViewCellStyle style = DefaultCellStyle;
        Color back = NTTheme.Resolve(style.BackColor);
        using Region before = g.Clip;
        g.SetClip(all, CombineMode.Intersect);
        // Only below the headers that are there: the rest is the background of the grid.
        int width = Math.Min(row.Width, Columns.GetColumnsWidth(DataGridViewElementStates.Visible) - HorizontalScrollingOffset);
        Rectangle columns = new(RightToLeftInternal ? row.Right - width : row.X, row.Y, width, row.Height);
        Rectangle filled = _layout.RowHeadersVisible ? Rectangle.Union(columns, new Rectangle(_layout.TopLeftHeader.X, row.Y, _layout.TopLeftHeader.Width, row.Height)) : columns;
        using (SolidBrush brush = new(back))
        {
            g.FillRectangle(brush, filled);
        }

        using Pen line = new(NTTheme.Resolve(GridColor));
        g.DrawLine(line, filled.X, row.Bottom - 1, filled.Right - 1, row.Bottom - 1);
        g.SetClip(row, CombineMode.Intersect);
        foreach (DataGridViewColumn column in Columns)
        {
            if (column.Visible && column != _filterBoxColumn)
            {
                NTPaintFilterBox(g, column, style, back);
            }
        }

        g.Clip = before;
    }

    private void NTPaintFilterBox(Graphics g, DataGridViewColumn column, DataGridViewCellStyle style, Color back)
    {
        Rectangle shown = NTCanFilter(column) ? GetColumnDisplayRectanglePrivate(column.Index, cutOverflow: false) : Rectangle.Empty;
        if (shown.IsEmpty)
        {
            return;
        }

        // A column that is scrolled out in part is cut, not made narrower.
        Rectangle whole = shown;
        if (column.Index == DisplayedBandsInfo.FirstDisplayedScrollingCol)
        {
            whole.Width += FirstDisplayedScrollingColumnHiddenWidth;
            whole.X -= RightToLeftInternal ? 0 : FirstDisplayedScrollingColumnHiddenWidth;
        }

        Rectangle box = NTFilterBoxIn(whole, NTFilterRowBounds);
        if (box.IsEmpty)
        {
            return;
        }

        using Region before = g.Clip;
        g.SetClip(shown, CombineMode.Intersect);
        NTPaintFilterBox(g, column, box, style, back);
        g.Clip = before;
    }

    private void NTPaintFilterBox(Graphics g, DataGridViewColumn column, Rectangle box, DataGridViewCellStyle style, Color back)
    {
        DataGridViewColumnFilter? filter = NTFilterOf(column);
        if (NTIsCheckFilter(column))
        {
            CheckBoxState state = NTCheckOf(filter) switch
            {
                CheckState.Checked => Enabled ? CheckBoxState.CheckedNormal : CheckBoxState.CheckedDisabled,
                CheckState.Unchecked => Enabled ? CheckBoxState.UncheckedNormal : CheckBoxState.UncheckedDisabled,
                _ => Enabled ? CheckBoxState.MixedNormal : CheckBoxState.MixedDisabled,
            };
            Size glyph = CheckBoxRenderer.GetGlyphSize(g, state);
            CheckBoxRenderer.DrawCheckBox(g, new Point(box.X + ((box.Width - glyph.Width) / 2), box.Y + ((box.Height - glyph.Height) / 2)), state);
            return;
        }

        TextBoxRenderer.DrawTextBox(g, box, Enabled ? TextBoxState.Normal : TextBoxState.Disabled);
        string condition = filter?.Condition ?? "";
        string text = condition.Length > 0 ? condition : NTFilterPlaceholder(filter);
        Color color = NTTheme.Resolve(style.ForeColor);
        if (condition.Length == 0)
        {
            color = VisualPaint.Mix(color, back, 0.6);
        }
        else if (NTIsWrongCondition(column, condition))
        {
            color = NTFilterErrorColor;
        }

        int padding = LogicalToDeviceUnits(4);
        TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping
            | (RightToLeftInternal ? TextFormatFlags.RightToLeft | TextFormatFlags.Right : TextFormatFlags.Left);
        TextRenderer.DrawText(g, text, style.Font ?? Font, Rectangle.Inflate(box, -padding, 0), color, flags);
    }

    /// <summary>What an empty box says: how many values of the column's menu are chosen, or what it is for.</summary>
    internal static string NTFilterPlaceholder(DataGridViewColumnFilter? filter) => filter?.Values is { } values
        ? string.Format(CultureInfo.CurrentCulture, NTFilterText("SelectedText"), values.Count) : NTFilterText("BoxPlaceholder");

    private bool NTIsWrongCondition(DataGridViewColumn column, string condition)
    {
        // Not while it is only half typed.
        string text = condition.Trim();
        return !text.EndsWith("..", StringComparison.Ordinal) && text is not (">" or "<" or ">=" or "<=" or "!")
            && new DataGridViewFilterReader(this, column) is var reader && FilterCondition.Parse(condition, reader.Kind, reader.Culture) is { IsValid: false };
    }

    private static CheckState NTCheckOf(DataGridViewColumnFilter? filter)
        => bool.TryParse(filter?.Condition.TrimStart('='), out bool value) ? value ? CheckState.Checked : CheckState.Unchecked : CheckState.Indeterminate;

    /// <summary>What a filter lets through, for a screen reader and the tool tip.</summary>
    internal static string NTDescribeFilter(DataGridViewColumnFilter? filter)
    {
        string values = filter?.Values is null ? "" : NTFilterPlaceholder(filter);
        string condition = filter?.Condition ?? "";
        return condition.Length == 0 ? values : values.Length == 0 ? condition : $"{condition}, {values}";
    }

    internal static string NTFilterName(DataGridViewColumn column) => string.Format(CultureInfo.CurrentCulture, NTFilterText("ButtonText"), column.HeaderText);

    // ---------------------------------------------------------------------------------------------------------------
    // Mouse
    // ---------------------------------------------------------------------------------------------------------------

    private DataGridViewColumn? NTFilterButtonAt(Point location)
        => _allowUserToFilterRows && _layout.ColumnHeadersVisible && _layout.ColumnHeaders.Contains(location) && GetColumnIndexFromX(location.X, out _) is >= 0 and var index
            && NTFilterButtonBounds(Columns[index]).Contains(location) ? Columns[index] : null;

    /// <summary>A press on a filter button or in the filter row; true: it is not for the headers and cells.</summary>
    private bool NTFilterMouseDown(Point location, MouseButtons button)
    {
        _filterMouseDown = false;
        if (button != MouseButtons.Left || !Enabled)
        {
            return false;
        }

        if (NTFilterButtonAt(location) is { } column)
        {
            _filterMouseDown = true;
            if (_filterMenu?.Column == column || _filterMenuClosedByPress == column)
            {
                _filterMenu?.Close();
                return true;
            }

            if (Focused || Focus())
            {
                ShowFilterMenu(column);
            }

            return true;
        }

        if (!NTFilterRowBounds.Contains(location))
        {
            return false;
        }

        _filterMouseDown = true;
        if (GetColumnIndexFromX(location.X, out _) is >= 0 and var index && NTCanFilter(Columns[index]) && NTBeginFilterBox(Columns[index]) && NTIsCheckFilter(Columns[index]))
        {
            _filterCheckBox!.NTToggle();
        }

        return true;
    }

    private bool NTFilterMouseUp()
    {
        bool ours = _filterMouseDown;
        _filterMouseDown = false;
        return ours;
    }

    private void NTFilterMouseMove(Point? location)
    {
        int hot = location is { } point && NTFilterButtonAt(point) is { } column ? column.Index : -1;
        if (hot != _filterHotColumn)
        {
            int before = _filterHotColumn;
            _filterHotColumn = hot;
            foreach (int index in (ReadOnlySpan<int>)[before, hot])
            {
                if (index >= 0 && index < Columns.Count)
                {
                    NTInvalidateHeader(Columns[index]);
                }
            }
        }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // The box that is edited
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>Gives the box of a column the focus. False: the column has none, or an edit of the cells can't end.</summary>
    internal bool NTBeginFilterBox(DataGridViewColumn column)
    {
        if (_filterRowHeight == 0 || !column.Visible || !NTCanFilter(column) || !IsHandleCreated || !EndEdit())
        {
            return false;
        }

        if (_filterBoxColumn != column)
        {
            NTEndFilterBox();
            if (!ScrollColumnIntoView(column.Index, -1, committed: false, forCurrentCellChange: false))
            {
                return false;
            }

            Control box = NTIsCheckFilter(column) ? NTFilterCheckBox() : NTFilterTextBox(DefaultCellStyle.Font ?? Font);
            _filterBoxColumn = column;
            box.AccessibleName = NTFilterName(column);
            NTShowFilterBoxText();
            NTPlaceFilterBox();
            box.Visible = true;
            Invalidate(NTFilterRowBounds);
        }

        return NTFilterBox!.Focused || NTFilterBox.Focus();
    }

    /// <summary>Applies what is typed and puts the painted box back.</summary>
    private void NTEndFilterBox()
    {
        if (NTFilterBox is not { } box)
        {
            return;
        }

        NTApplyFilterBox();
        _filterBoxColumn = null;
        if (box.ContainsFocus && !_dataGridViewOper[OperationInDispose])
        {
            Focus();
        }

        box.Visible = false;
        Invalidate(NTFilterRowBounds);
    }

    /// <summary>Follows the column when the grid scrolls or its columns change.</summary>
    private void NTPlaceFilterBox()
    {
        if (NTFilterBox is not { } box)
        {
            return;
        }

        if (_filterRowHeight == 0 || _filterBoxColumn is not { Visible: true } column || column.DataGridView != this || !NTCanFilter(column))
        {
            // The box is gone with its column or the headers.
            bool focused = box.ContainsFocus;
            _filterTyping?.Stop();
            _filterBoxColumn = null;
            if (focused)
            {
                Focus();
            }

            box.Visible = false;
            return;
        }

        Rectangle bounds = NTFilterBoxBounds(column);
        if (bounds.IsEmpty)
        {
            // Scrolled away. It keeps the focus and what is typed.
            bounds = new Rectangle(-10_000, NTFilterRowBounds.Y, 1, 1);
        }
        else if (box is DataGridViewFilterCheckBox check)
        {
            Size size = check.GetPreferredSize(Size.Empty);
            bounds = new Rectangle(bounds.X + ((bounds.Width - Math.Min(size.Width, bounds.Width)) / 2), bounds.Y, Math.Min(size.Width, bounds.Width), bounds.Height);
        }

        box.Bounds = bounds;
    }

    private void NTShowFilterBoxText()
    {
        DataGridViewColumnFilter? filter = NTFilterOf(_filterBoxColumn!);
        _updatingFilterBox = true;
        try
        {
            if (NTFilterBox is DataGridViewFilterCheckBox check)
            {
                check.CheckState = NTCheckOf(filter);
            }
            else if (_filterTextBox is { } text)
            {
                text.PlaceholderText = NTFilterPlaceholder(filter);
                if (text.Text != (filter?.Condition ?? ""))
                {
                    text.Text = filter?.Condition ?? "";
                    text.SelectionStart = text.TextLength;
                }

                NTMarkWrongCondition();
            }
        }
        finally
        {
            _updatingFilterBox = false;
        }
    }

    private void NTMarkWrongCondition()
    {
        if (_filterBoxColumn is not null && _filterTextBox is { } box)
        {
            if (NTIsWrongCondition(_filterBoxColumn, box.Text))
            {
                box.ForeColor = NTFilterErrorColor;
            }
            else
            {
                box.ResetForeColor();
            }
        }
    }

    private void NTOnFilterBoxChanged(object? sender, EventArgs e)
    {
        if (_updatingFilterBox || _filterBoxColumn is null)
        {
            return;
        }

        if (_filterTyping is null)
        {
            _filterTyping = new Timer { Interval = FilterTypingDelay };
            _filterTyping.Tick += (s, args) => NTApplyFilterBox();
        }

        _filterTyping.Stop();
        _filterTyping.Start();
        if (sender is DataGridViewFilterCheckBox)
        {
            NTApplyFilterBox();
        }
    }

    private void NTOnFilterBoxLostFocus(object? sender, EventArgs e)
    {
        if (sender == NTFilterBox)
        {
            NTEndFilterBox();
        }
    }

    /// <summary>Filters by what the box has now, if it changed.</summary>
    private void NTApplyFilterBox()
    {
        if (_filterTyping is not { Enabled: true } || _filterBoxColumn is null)
        {
            return;
        }

        _filterTyping.Stop();
        if (_filterBoxColumn.DataGridView != this || _dataGridViewOper[OperationInDispose])
        {
            return;
        }

        string condition = NTFilterBox is DataGridViewFilterCheckBox check
            ? check.CheckState switch { CheckState.Checked => "=" + bool.TrueString, CheckState.Unchecked => "=" + bool.FalseString, _ => "" }
            : _filterTextBox!.Text;
        NTMarkWrongCondition();
        NTSetFilter(_filterBoxColumn, condition, NTFilterOf(_filterBoxColumn)?.Values);
    }

    /// <summary>A key in a box of the filter row; false: the box itself handles it.</summary>
    internal bool NTFilterBoxKey(Keys keyData)
    {
        if (_filterBoxColumn is not { } column)
        {
            return false;
        }

        switch (keyData)
        {
            case Keys.Enter:
                NTApplyFilterBox();
                return true;

            case Keys.Escape when NTFilterBox is DataGridViewFilterTextBox { TextLength: > 0 } text:
                text.Clear();
                NTApplyFilterBox();
                return true;

            case Keys.Escape or Keys.Down:
                NTFilterBoxToRows(column);
                return true;

            case Keys.Up:
                return true;

            case Keys.Tab or (Keys.Shift | Keys.Tab):
                bool forward = keyData == Keys.Tab;
                DataGridViewColumn? next = column;
                do
                {
                    next = forward ? Columns.GetNextColumn(next, DataGridViewElementStates.Visible, DataGridViewElementStates.None)
                        : Columns.GetPreviousColumn(next, DataGridViewElementStates.Visible, DataGridViewElementStates.None);
                }
                while (next is not null && !NTCanFilter(next));

                if (next is not null)
                {
                    NTBeginFilterBox(next);
                }
                else if (forward)
                {
                    NTFilterBoxToRows(null);
                }
                else
                {
                    NTEndFilterBox();
                    Parent?.SelectNextControl(this, forward: false, tabStopOnly: true, nested: true, wrap: true);
                }

                return true;

            case Keys.Control | Keys.Shift | Keys.L:
                ShowFilterMenu(column);
                return true;

            default:
                return false;
        }
    }

    private void NTFilterBoxToRows(DataGridViewColumn? column)
    {
        NTEndFilterBox();
        Focus();
        int row = _ptCurrentCell.Y >= 0 ? _ptCurrentCell.Y : Rows.GetFirstRow(DataGridViewElementStates.Visible);
        column ??= Columns.GetFirstColumn(DataGridViewElementStates.Visible);
        if (row >= 0 && column is not null && _ptCurrentCell != new Point(column.Index, row) && ScrollIntoView(column.Index, row, forCurrentCellChange: true))
        {
            SetAndSelectCurrentCellAddress(column.Index, row, setAnchorCellAddress: true, validateCurrentCell: true, throughMouseClick: false, clearSelection: true, forceCurrentCellSelection: true);
        }
    }

    /// <summary>
    ///  The keys of the grid that reach the filters: Ctrl+Shift+L opens the menu of the current column, Up goes from the
    ///  first row to the filter row.
    /// </summary>
    private bool NTFilterKey(KeyEventArgs e)
    {
        if (e.KeyData == (Keys.Control | Keys.Shift | Keys.L) && _allowUserToFilterRows)
        {
            return (NTCurrentColumn(NTShowsFilterButton) is { } column) && ShowFilterMenu(column);
        }

        return e.KeyData == Keys.Up && _filterRowHeight > 0 && !IsCurrentCellInEditMode
            && (_ptCurrentCell.Y < 0 || _ptCurrentCell.Y == Rows.GetFirstRow(DataGridViewElementStates.Visible))
            && NTCurrentColumn(NTCanFilter) is { } boxed && NTBeginFilterBox(boxed);
    }

    private DataGridViewColumn? NTCurrentColumn(Func<DataGridViewColumn?, bool> can)
        => _ptCurrentCell.X >= 0 && can(Columns[_ptCurrentCell.X]) ? Columns[_ptCurrentCell.X]
            : Columns.Cast<DataGridViewColumn>().Where(c => c.Visible && can(c)).MinBy(c => c.DisplayIndex);

    /// <summary>A key of a filter box that no one handled goes on to the form, not to the cells.</summary>
    internal bool NTFilterBoxDialogKey(Keys keyData) => base.ProcessDialogKey(keyData);

    private void NTDisposeFilter()
    {
        _filterTyping?.Dispose();
        _filterTyping = null;
        _filterMenu?.Dispose();
        _filterMenu = null;
        _filterBoxColumn = null;
        _filterSnapshot = null;
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Accessibility
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>The filter row, the last child of the grid: the rows keep their places.</summary>
    internal sealed class NTFilterRowAccessibleObject(DataGridView owner) : AccessibleObject
    {
        private readonly Dictionary<DataGridViewColumn, AccessibleObject> _boxes = [];

        public override string Name => NTFilterText("RowText");

        public override AccessibleRole Role => AccessibleRole.Row;

        public override AccessibleObject Parent => owner.AccessibilityObject;

        public override Rectangle Bounds => owner.IsHandleCreated && !owner.NTFilterRowBounds.IsEmpty ? owner.RectangleToScreen(owner.NTFilterRowBounds) : Rectangle.Empty;

        private DataGridViewColumn[] Boxes => [.. owner.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible && NTCanFilter(c)).OrderBy(c => c.DisplayIndex)];

        public override int GetChildCount() => Boxes.Length;

        public override AccessibleObject? GetChild(int index)
        {
            DataGridViewColumn[] columns = Boxes;
            if (index < 0 || index >= columns.Length)
            {
                return null;
            }

            foreach (DataGridViewColumn gone in _boxes.Keys.Where(c => c.DataGridView != owner).ToArray())
            {
                _boxes.Remove(gone);
            }

            return owner.NTFilterBox is { } box && owner.NTFilterBoxColumn == columns[index] ? box.AccessibilityObject
                : _boxes.TryGetValue(columns[index], out AccessibleObject? known) ? known
                : _boxes[columns[index]] = new NTFilterBoxAccessibleObject(owner, columns[index], this);
        }
    }

    private sealed class NTFilterBoxAccessibleObject(DataGridView owner, DataGridViewColumn column, AccessibleObject parent) : AccessibleObject
    {
        public override string Name => NTFilterName(column);

        public override AccessibleRole Role => NTIsCheckFilter(column) ? AccessibleRole.CheckButton : AccessibleRole.Text;

        public override AccessibleObject Parent => parent;

        public override string? Description => NTIsCheckFilter(column) ? null : NTFilterPlaceholder(owner.NTFilterOf(column));

        public override string? Value
        {
            get => owner.NTFilterOf(column)?.Condition ?? "";
            set => owner.NTSetFilter(column, value ?? "", owner.NTFilterOf(column)?.Values);
        }

        public override AccessibleStates State
        {
            get
            {
                AccessibleStates state = AccessibleStates.Focusable;
                if (Bounds.IsEmpty)
                {
                    state |= AccessibleStates.Offscreen;
                }

                return !NTIsCheckFilter(column) ? state : state | NTCheckOf(owner.NTFilterOf(column)) switch
                {
                    CheckState.Checked => AccessibleStates.Checked,
                    CheckState.Indeterminate => AccessibleStates.Mixed,
                    _ => AccessibleStates.None,
                };
            }
        }

        public override Rectangle Bounds => owner.IsHandleCreated && column.DataGridView == owner && owner.NTFilterBoxBounds(column) is { IsEmpty: false } box ? owner.RectangleToScreen(box) : Rectangle.Empty;

        public override string DefaultAction => SR.AccessibleActionPress;

        public override void DoDefaultAction()
        {
            if (owner.NTBeginFilterBox(column) && NTIsCheckFilter(column))
            {
                owner._filterCheckBox!.NTToggle();
            }
        }

        public override void Select(AccessibleSelection flags)
        {
            if ((flags & AccessibleSelection.TakeFocus) != 0)
            {
                owner.NTBeginFilterBox(column);
            }
        }
    }

    /// <summary>The filter button in a column header.</summary>
    internal sealed class NTFilterButtonAccessibleObject(DataGridView owner, DataGridViewColumn column, AccessibleObject parent) : AccessibleObject
    {
        public override string Name => NTFilterName(column);

        public override string Description => NTDescribeFilter(owner.NTFilterOf(column));

        public override AccessibleRole Role => AccessibleRole.ButtonDropDown;

        public override AccessibleObject Parent => parent;

        public override AccessibleStates State => AccessibleStates.HasPopup
            | (owner.NTFilterMenu?.Column == column ? AccessibleStates.Expanded : AccessibleStates.Collapsed)
            | (Bounds.IsEmpty ? AccessibleStates.Offscreen : AccessibleStates.None);

        public override Rectangle Bounds => owner.IsHandleCreated && column.DataGridView == owner && owner.NTFilterButtonBounds(column) is { IsEmpty: false } button ? owner.RectangleToScreen(button) : Rectangle.Empty;

        public override string DefaultAction => SR.AccessibleActionPress;

        public override void DoDefaultAction() => owner.ShowFilterMenu(column);
    }
}

/// <summary>The text box in the place of the box of the filter row that has the focus.</summary>
[ToolboxItem(false), DesignTimeVisible(false)]
internal sealed class DataGridViewFilterTextBox(DataGridView grid) : TextBox
{
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) => grid.NTFilterBoxKey(keyData) || base.ProcessCmdKey(ref msg, keyData);

    protected override bool ProcessDialogKey(Keys keyData) => grid.NTFilterBoxDialogKey(keyData);
}

/// <summary>The check box of a check box column in the filter row: all rows, then the checked ones, then the others.</summary>
[ToolboxItem(false), DesignTimeVisible(false)]
internal sealed class DataGridViewFilterCheckBox : CheckBox
{
    private readonly DataGridView _grid;

    internal DataGridViewFilterCheckBox(DataGridView grid)
    {
        _grid = grid;
        ThreeState = true;
        AutoCheck = false;
        BackColor = Color.Transparent;
        CheckState = CheckState.Indeterminate;
        CheckAlign = System.Drawing.ContentAlignment.MiddleCenter;
    }

    internal void NTToggle() => CheckState = CheckState switch
    {
        CheckState.Indeterminate => CheckState.Checked,
        CheckState.Checked => CheckState.Unchecked,
        _ => CheckState.Indeterminate,
    };

    protected override void OnClick(EventArgs e)
    {
        NTToggle();
        base.OnClick(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) => _grid.NTFilterBoxKey(keyData) || base.ProcessCmdKey(ref msg, keyData);

    protected override bool ProcessDialogKey(Keys keyData) => _grid.NTFilterBoxDialogKey(keyData);
}
