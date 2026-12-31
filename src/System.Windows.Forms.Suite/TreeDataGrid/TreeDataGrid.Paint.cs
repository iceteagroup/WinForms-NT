// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Windows.Forms.VisualStyles;

namespace System.Windows.Forms.Suite;

// Drawing: every cell that isn't a control of a template column.
public partial class TreeDataGrid
{
    private Font? _headerFont;
    private TreeDataGridRow? _hotRow;
    private TreeDataGridHitTestInfo _hot;

    private Font HeaderFont => _headerFont ??= new Font(Font, Font.Style | FontStyle.Bold);

    private void DropHeaderFont()
    {
        _headerFont?.Dispose();
        _headerFont = null;
    }

    /// <inheritdoc/>
    [AmbientValue(typeof(Color), "Empty")]
    public override Color BackColor
    {
        get => ShouldSerializeBackColor() ? base.BackColor : SystemColors.Window;
        set => base.BackColor = value;
    }

    /// <inheritdoc/>
    [AmbientValue(typeof(Color), "Empty")]
    public override Color ForeColor
    {
        get => ShouldSerializeForeColor() ? base.ForeColor : SystemColors.WindowText;
        set => base.ForeColor = value;
    }

    /// <summary>The colors of one painting: those of a theme, or mixed from the ones that every theme has.</summary>
    private readonly struct Palette
    {
        internal readonly Color Back, Text, Dim, Line, Border, Header, HeaderText, HeaderHot, Alternating, Selected, SelectedInactive, SelectedText, Accent;

        internal Palette(TreeDataGrid grid)
        {
            Back = NTTheme.Resolve(grid.BackColor);
            Text = NTTheme.Resolve(grid.ForeColor);
            if (!grid.Enabled)
            {
                Text = VisualPaint.Mix(Text, Back, 0.45);
            }

            bool dark = Back.GetBrightness() < 0.5;
            Accent = NTTheme.Accent;
            Dim = Get("DimText", VisualPaint.Mix(Text, Back, 0.7));
            Line = Get("Line", VisualPaint.Mix(Text, Back, dark ? 0.14 : 0.1));
            Border = Get("Border", NTTheme.ControlBorder);
            Header = Get("Header", VisualPaint.Mix(Text, Back, dark ? 0.07 : 0.04));
            HeaderText = Get("HeaderText", VisualPaint.Mix(Text, Back, 0.85));
            HeaderHot = Get("HeaderHot", VisualPaint.Mix(Text, Back, dark ? 0.14 : 0.1));
            Alternating = grid.AlternatingRowColor.IsEmpty ? Get("Alternating", VisualPaint.Mix(Text, Back, dark ? 0.045 : 0.03)) : NTTheme.Resolve(grid.AlternatingRowColor);
            Selected = Get("Selected", VisualPaint.Mix(Accent, Back, dark ? 0.4 : 0.2));
            SelectedInactive = Get("SelectedInactive", VisualPaint.Mix(Text, Back, dark ? 0.18 : 0.12));
            SelectedText = Get("SelectedText", Text);

            static Color Get(string name, Color fallback) => NTTheme.Current.HasColor("TreeDataGrid." + name) ? NTTheme.Get("TreeDataGrid." + name) : fallback;
        }
    }

    private TreeDataGridCellFormattingEventArgs Format(TreeDataGridRow row, TreeDataGridColumn column)
    {
        TreeDataGridCellFormattingEventArgs e = new(row, column, column.Definition.Kind == TreeDataGridColumnKind.RowHeader && column.Definition.Accessor is null ? string.Empty : column.Definition.GetText(row));
        CellFormatting?.Invoke(this, e);
        return e;
    }

    /// <inheritdoc/>
    protected override void OnPaint(PaintEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        EnsureLayout();
        Graphics g = e.Graphics;
        Palette colors = new(this);
        g.FillRectangle(NTThemeBrushes.Brush(colors.Back), ClientRectangle);
        GraphicsState state = g.Save();
        g.IntersectClip(_body);
        for (int i = _firstRow; i <= _lastRow && i < _source.Rows.Count; i++)
        {
            Rectangle bounds = RowBounds(i);
            if (bounds.IntersectsWith(e.ClipRectangle))
            {
                PaintRow(g, colors, _source.Rows[i], i, bounds);
            }
        }

        if (_heights.Count == 0 && _emptyText.Length > 0)
        {
            TextRenderer.DrawText(g, _emptyText, Font, Rectangle.Inflate(_body, -CellPadding * 2, -CellPadding), colors.Dim,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | (IsRtl ? TextFormatFlags.RightToLeft : 0));
        }

        if (_scrolledX > 0 && _frozenWidth > 0)
        {
            int x = IsRtl ? _body.Right - _frozenWidth : _body.X + _frozenWidth - 1;
            g.FillRectangle(NTThemeBrushes.Brush(VisualPaint.Mix(colors.Text, colors.Back, 0.3)), x, _body.Y, 1, _body.Height);
        }

        PaintDrop(g, colors);
        g.Restore(state);
        if (_headersVisible)
        {
            PaintHeaders(g, colors);
        }

        _vScroll.Paint(g);
        _hScroll.Paint(g);
        if (!_vScroll.Bounds.IsEmpty && !_hScroll.Bounds.IsEmpty && _hScroll.Bounds.Height > 0)
        {
            g.FillRectangle(NTThemeBrushes.Brush(NTTheme.ScrollBarTrack), _vScroll.Bounds.X, _hScroll.Bounds.Y, _vScroll.Bounds.Width, _hScroll.Bounds.Height);
        }

        PaintError(g);
        if (_borderStyle != BorderStyle.None)
        {
            Color border = Focused && Enabled ? NTTheme.ControlBorderFocused : colors.Border;
            Rectangle line = ClientRectangle;
            g.DrawRectangle(NTThemeBrushes.Pen(border), line.X, line.Y, line.Width - 1, line.Height - 1);
        }

        base.OnPaint(e);
    }

    private void PaintRow(Graphics g, in Palette colors, TreeDataGridRow row, int index, Rectangle bounds)
    {
        bool active = Focused || LeavesFocus || (IsEditing && ContainsFocus);
        bool rowSelected = _showsSelection && row.IsSelected && SelectionUnit == TreeDataGridSelectionUnit.Row;
        Color selected = active ? colors.Selected : colors.SelectedInactive;
        Color back = _alternatingRows && index % 2 == 1 ? colors.Alternating : colors.Back;
        if (row == _hotRow && Enabled)
        {
            back = VisualPaint.Mix(colors.Text, back, 0.05);
        }

        g.FillRectangle(NTThemeBrushes.Brush(rowSelected ? selected : back), bounds);
        List<TreeDataGridColumn> columns = VisibleColumns;

        // The frozen ones are drawn last, over what has scrolled below them.
        GraphicsState state = g.Save();
        if (_frozenWidth > 0)
        {
            g.IntersectClip(ScrolledPart(bounds.Y, bounds.Height));
        }

        Rectangle part = ScrolledPart(bounds.Y, bounds.Height);
        foreach (TreeDataGridColumn column in columns)
        {
            if (!((ITreeDataGridViewColumn)column).IsFrozen && ColumnBounds(column, bounds.Y, bounds.Height) is var cell && cell.IntersectsWith(part))
            {
                PaintCell(g, colors, row, column, cell, rowSelected ? selected : back, rowSelected, selected);
            }
        }

        g.Restore(state);
        foreach (TreeDataGridColumn column in columns)
        {
            if (((ITreeDataGridViewColumn)column).IsFrozen)
            {
                PaintCell(g, colors, row, column, ColumnBounds(column, bounds.Y, bounds.Height), rowSelected ? selected : back, rowSelected, selected);
            }
        }

        if (_gridLines.HasFlag(TreeDataGridLines.Horizontal))
        {
            g.FillRectangle(NTThemeBrushes.Brush(colors.Line), bounds.X, bounds.Bottom - 1, bounds.Width, 1);
        }

        if (VisualPaint.ShowFocus(this) && row == _controller.Current && SelectionUnit == TreeDataGridSelectionUnit.Row)
        {
            VisualPaint.StrokeRound(g, colors.Accent, new RectangleF(bounds.X + 1, bounds.Y + 0.5f, bounds.Width - 2, bounds.Height - 2), 2, 1);
        }
    }

    private void PaintCell(Graphics g, in Palette colors, TreeDataGridRow row, TreeDataGridColumn column, Rectangle cell, Color back, bool rowSelected, Color selected)
    {
        TreeDataGridColumnDefinition definition = column.Definition;
        TreeDataGridCellFormattingEventArgs e = Format(row, column);
        bool isSelected = rowSelected || (_showsSelection && _source.IsCellSelected(row, definition));
        Color own = !e.BackColor.IsEmpty ? NTTheme.Resolve(e.BackColor) : NTTheme.Resolve(column.BackColor);
        Color fill = isSelected && !rowSelected ? selected
            : !own.IsEmpty ? isSelected ? VisualPaint.Mix(selected, own, 0.6) : own
            : definition.Kind == TreeDataGridColumnKind.RowHeader && !isSelected ? colors.Header
            : back;
        if (fill != back || ((ITreeDataGridViewColumn)column).IsFrozen)
        {
            g.FillRectangle(NTThemeBrushes.Brush(fill), cell);
        }

        Color text = !e.ForeColor.IsEmpty ? NTTheme.Resolve(e.ForeColor) : !column.ForeColor.IsEmpty ? NTTheme.Resolve(column.ForeColor)
            : definition.HasCells ? isSelected ? colors.SelectedText : colors.Text : colors.Dim;
        bool usable = Enabled && definition.IsEnabledFor(row.Item) && IsRowUsable(row);
        if (!usable)
        {
            text = VisualPaint.Mix(text, fill, 0.45);
        }

        if (_source.IsHierarchical && definition == _controller.ExpanderColumn && row.HasChildren)
        {
            Rectangle box = ExpanderBounds(row, cell);
            bool hot = _hot is { Area: TreeDataGridHitTestArea.Expander } && _hot.Row == row;
            NTThemePainter.DrawGlyph(g, row.ShowsChildren ? NTGlyph.ChevronDown : NTGlyph.ChevronRight, new Rectangle(box.X + (box.Width - 8) / 2, box.Y + (box.Height - 8) / 2, 8, 8),
                hot ? text : VisualPaint.Mix(text, fill, 0.7), 1.4f, IsRtl);
        }

        Rectangle content = ContentOf(row, column, cell);
        if (LeadWidth > 0 && column == LeadColumn)
        {
            PaintLead(g, row, new Rectangle(IsRtl ? content.Right : content.X - LeadWidth, content.Y, LeadWidth, content.Height), usable);
        }

        TreeDataGridCellPaintingEventArgs? painting = CellPainting is null ? null : new(g, row, column, cell, content, isSelected, text);
        if (painting is not null)
        {
            CellPainting!.Invoke(this, painting);
        }

        if (painting?.Handled != true)
        {
            if (column is TreeDataGridCheckBoxColumn)
            {
                PaintCheckBox(g, row, column, content, usable);
            }
            else if (column is not TreeDataGridTemplateColumn && content.Width > CellPadding * 2)
            {
                PaintText(g, column, e, Rectangle.Inflate(content, -CellPadding, 0), text);
            }
        }

        if (_gridLines.HasFlag(TreeDataGridLines.Vertical))
        {
            g.FillRectangle(NTThemeBrushes.Brush(colors.Line), IsRtl ? cell.X : cell.Right - 1, cell.Y, 1, cell.Height);
        }

        if (SelectionUnit == TreeDataGridSelectionUnit.Cell && VisualPaint.ShowFocus(this) && row == _controller.Current && definition == _controller.CurrentColumn)
        {
            VisualPaint.StrokeRound(g, colors.Accent, new RectangleF(cell.X + 1, cell.Y + 0.5f, cell.Width - 2.5f, cell.Height - 2), 2, 1.5f);
        }
    }

    private void PaintText(Graphics g, TreeDataGridColumn column, TreeDataGridCellFormattingEventArgs e, Rectangle bounds, Color color)
    {
        if (e.Image is { } image)
        {
            Rectangle place = new(IsRtl ? bounds.Right - image.Width : bounds.X, bounds.Y + Math.Max(0, (Math.Min(bounds.Height, DefaultRowHeight) - image.Height) / 2), image.Width, image.Height);
            g.DrawImage(image, place);
            int taken = Math.Min(bounds.Width, image.Width + 4);
            bounds = new Rectangle(IsRtl ? bounds.X : bounds.X + taken, bounds.Y, bounds.Width - taken, bounds.Height);
        }

        bool wraps = column.Definition.WrapsText;
        TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping | HorizontalFlags(column.TextAlignment);
        flags |= wraps ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
        if (column.Definition.TrimsText)
        {
            flags |= TextFormatFlags.EndEllipsis;
        }

        if (wraps)
        {
            bounds = new Rectangle(bounds.X, bounds.Y + 4, bounds.Width, bounds.Height - 5);
        }
        else if (_gridLines.HasFlag(TreeDataGridLines.Horizontal))
        {
            bounds.Height--;
        }

        if (bounds.Width > 0 && e.Text.Length > 0)
        {
            if (!wraps)
            {
                PaintBelowText(g, column, e.Text, e.Font ?? column.Font ?? Font, bounds, color);
            }

            TextRenderer.DrawText(g, e.Text, e.Font ?? column.Font ?? Font, bounds, color, flags);
        }
    }

    private TextFormatFlags HorizontalFlags(TreeDataGridTextAlignment alignment) => (IsRtl ? TextFormatFlags.RightToLeft : 0) | alignment switch
    {
        TreeDataGridTextAlignment.Center => TextFormatFlags.HorizontalCenter,
        TreeDataGridTextAlignment.End => IsRtl ? TextFormatFlags.Left : TextFormatFlags.Right,
        _ => IsRtl ? TextFormatFlags.Right : TextFormatFlags.Left,
    };

    private void PaintCheckBox(Graphics g, TreeDataGridRow row, TreeDataGridColumn column, Rectangle content, bool usable)
    {
        bool? value = column.Definition.GetValue(row) as bool?;
        ButtonState state = value == true ? ButtonState.Checked : ButtonState.Normal;
        if (!usable)
        {
            state |= ButtonState.Inactive;
        }

        bool hot = _hot is { Area: TreeDataGridHitTestArea.CheckBox } && _hot.Row == row && _hot.Column == column && !IsReadOnly && column.Definition.CanEdit(row.Item);
        CheckBoxRenderer.DrawCheckBox(g, CheckBoxBounds(column, content).Location, CheckBoxRenderer.ConvertFromButtonState(state, isMixed: value is null, hot));
    }

    private void PaintHeaders(Graphics g, in Palette colors)
    {
        Rectangle headers = HeaderBounds;

        // (above the scroll bar too)
        Rectangle line = Rectangle.FromLTRB(BorderWidth, headers.Y, ClientSize.Width - BorderWidth, headers.Bottom);
        g.FillRectangle(NTThemeBrushes.Brush(colors.Header), line);
        GraphicsState state = g.Save();
        g.IntersectClip(ScrolledPart(headers.Y, headers.Height));
        foreach (TreeDataGridColumn column in VisibleColumns)
        {
            if (!((ITreeDataGridViewColumn)column).IsFrozen)
            {
                PaintHeader(g, colors, column, ColumnBounds(column, headers.Y, headers.Height));
            }
        }

        g.Restore(state);
        foreach (TreeDataGridColumn column in VisibleColumns)
        {
            if (((ITreeDataGridViewColumn)column).IsFrozen)
            {
                PaintHeader(g, colors, column, ColumnBounds(column, headers.Y, headers.Height));
            }
        }

        g.FillRectangle(NTThemeBrushes.Brush(colors.Line), line.X, line.Bottom - 1, line.Width, 1);
    }

    private void PaintHeader(Graphics g, in Palette colors, TreeDataGridColumn column, Rectangle bounds)
    {
        if (bounds.Width <= 0 || !bounds.IntersectsWith(ClientRectangle))
        {
            return;
        }

        bool hot = Enabled && CanUserSortColumns && column.Definition.CanSort && _hot.Area == TreeDataGridHitTestArea.Header && _hot.Column == column;
        g.FillRectangle(NTThemeBrushes.Brush(hot ? colors.HeaderHot : colors.Header), bounds);
        ListSortDirection? direction = _controller.DirectionOf(column.Definition);
        TreeDataGridHeaderPaintingEventArgs? painting = HeaderPainting is null ? null : new(g, column, bounds, direction, colors.HeaderText);
        if (painting is not null)
        {
            HeaderPainting!.Invoke(this, painting);
        }

        if (painting?.Handled != true)
        {
            Rectangle text = Rectangle.Inflate(bounds, -CellPadding, 0);
            if (direction is not null)
            {
                int order = _controller.OrderOf(column.Definition);
                int size = 8 + (order > 0 ? 9 : 0);
                Rectangle glyph = new(IsRtl ? text.X + size - 8 : text.Right - size, text.Y + (text.Height - 8) / 2, 8, 8);
                NTThemePainter.DrawGlyph(g, direction == ListSortDirection.Ascending ? NTGlyph.ChevronUp : NTGlyph.ChevronDown, glyph, colors.Accent, 1.6f);
                if (order > 0)
                {
                    VisualPaint.Text(g, order.ToString(Globalization.CultureInfo.CurrentCulture), Font, new Rectangle(IsRtl ? text.X : text.Right - 7, text.Y, 8, text.Height), colors.Dim);
                }

                text = new Rectangle(IsRtl ? text.X + size + 4 : text.X, text.Y, Math.Max(0, text.Width - size - 4), text.Height);
            }

            if (text.Width > 0)
            {
                TextRenderer.DrawText(g, column.HeaderText, HeaderFont, text, colors.HeaderText,
                    TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping | HorizontalFlags(column.TextAlignment));
            }
        }

        g.FillRectangle(NTThemeBrushes.Brush(colors.Line), IsRtl ? bounds.X : bounds.Right - 1, bounds.Y + 5, 1, Math.Max(0, bounds.Height - 10));
        if (VisualPaint.ShowFocus(this) && _showsColumn && column.Definition == _controller.CurrentColumn)
        {
            // The column that the keyboard is on.
            g.FillRectangle(NTThemeBrushes.Brush(colors.Accent), bounds.X, bounds.Bottom - 2, bounds.Width, 2);
        }
    }

    private void PaintDrop(Graphics g, in Palette colors)
    {
        if (_drop is not { Position: not TreeDataGridDropPosition.None } drop)
        {
            return;
        }

        if (drop.Position == TreeDataGridDropPosition.Inside && drop.TargetRow is { Index: >= 0 } into)
        {
            Rectangle row = RowBounds(into.Index);
            g.FillRectangle(NTThemeBrushes.Brush(Color.FromArgb(40, colors.Accent)), row);
            VisualPaint.StrokeRound(g, colors.Accent, new RectangleF(row.X + 1, row.Y, row.Width - 2.5f, row.Height - 1), 3, 2);
            return;
        }

        // The line begins at the level at which the rows will be.
        int level = 0, y = _body.Y + (int)Math.Min(_body.Height - 2, _heights.Total - _vScroll.Value - 1);
        if (drop.TargetRow is { Index: >= 0 } target)
        {
            int after = target.Index;
            while (drop.Position == TreeDataGridDropPosition.After && after + 1 < _source.Rows.Count && _source.Rows[after + 1].IsDescendantOf(target))
            {
                after++;
            }

            (level, y) = (target.Level, drop.Position == TreeDataGridDropPosition.Before ? TopOf(target.Index) : TopOf(after + 1));
        }

        ITreeDataGridViewColumn? column = _source.IsHierarchical ? _controller.ViewColumn(_controller.ExpanderColumn) : null;
        Rectangle cell = column is null ? _body : ColumnBounds(column, 0, 1);
        int start = column is null ? 0 : level * _indent + 4;
        int from = IsRtl ? _body.X : cell.X + start, to = IsRtl ? cell.Right - start : _body.Right;
        y = Math.Clamp(y, _body.Y + 1, _body.Bottom - 2);
        g.FillRectangle(NTThemeBrushes.Brush(colors.Accent), from, y - 1, Math.Max(0, to - from), 2);
        VisualPaint.StrokeRound(g, colors.Accent, new RectangleF((IsRtl ? to : from) - 3, y - 3, 6, 6), 3, 2);
    }
}
