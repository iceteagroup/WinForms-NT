// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;

namespace System.Windows.Forms.Suite;

// Where everything is: the columns, the rows in view, and the controls of template columns.
public partial class TreeDataGrid
{
    private const int CellPadding = 6;
    private const int ExpanderWidth = 18;

    private readonly PlanningScrollBar _vScroll;
    private readonly PlanningScrollBar _hScroll;
    private readonly TreeDataGridRowHeights _heights = new();
    private readonly HashSet<TreeDataGridRow> _measured = [];
    private readonly HashSet<TreeDataGridRow> _stale = [];
    private readonly Dictionary<TreeDataGridRow, TreeDataGridItemWatch> _inView = [];
    private readonly Dictionary<(TreeDataGridRow Row, TreeDataGridColumn Column), Control> _cells = [];
    private readonly Dictionary<TreeDataGridColumn, Stack<Control>> _spare = [];
    private List<TreeDataGridColumn>? _visible;
    private Rectangle _body;
    private double _scrolledX;
    private double _wrapWidths;
    private int _firstRow;
    private int _lastRow = -1;
    private int _frozenWidth;
    private bool _dirty = true;
    private bool _layingOut;
    private bool _posted;

    /// <summary>The columns that show.</summary>
    internal List<TreeDataGridColumn> VisibleColumns
    {
        get
        {
            if (_visible is null)
            {
                if (Columns.Count == 0 && _generated.Count != _source.Columns.Count)
                {
                    foreach (TreeDataGridColumnDefinition definition in _source.Columns)
                    {
                        TreeDataGridColumn column = TreeDataGridColumn.From(definition);
                        column.Grid = this;
                        _generated.Add(column);
                    }
                }

                _visible = [.. (Columns.Count > 0 ? (IEnumerable<TreeDataGridColumn>)Columns : _generated).Where(c => c.Visible)];
                foreach (TreeDataGridColumn column in _visible.OfType<TreeDataGridTemplateColumn>())
                {
                    column.Definition.HasEditor = ((TreeDataGridTemplateColumn)column).CellEditingTemplate is not null;
                }
            }

            return _visible;
        }
    }

    internal void OnColumnsChanged()
    {
        _generated.ForEach(OnColumnLeft);
        _generated.Clear();
        EndWatches();
        _visible = null;
        ForgetSizes();
        _controller.CheckEdit();
    }

    internal void OnColumnLeft(TreeDataGridColumn column)
    {
        column.Grid = null;
        DropControls(column);
    }

    internal void OnColumnChanged(TreeDataGridColumn column, string? property = null)
    {
        switch (property)
        {
            case nameof(TreeDataGridColumnDefinition.Width) or nameof(TreeDataGridColumnDefinition.MinWidth) or nameof(TreeDataGridColumnDefinition.MaxWidth):
                if (column.Width.IsAuto)
                {
                    ForgetSizes(column);
                }

                InvalidateLayout();
                return;
            case nameof(TreeDataGridColumnDefinition.IsVisible) or nameof(TreeDataGridColumnDefinition.Accessor):
                EndWatches();
                break;
            case nameof(TreeDataGridTemplateColumn.CellTemplate):
                DropControls(column);
                break;
        }

        _visible = null;
        ForgetSizes(column);
        _controller.CheckEdit();
    }

    /// <summary>The sizes of all cells, or those of a column, have to be measured again.</summary>
    private void ForgetSizes(ITreeDataGridViewColumn? only = null)
    {
        foreach (TreeDataGridColumn column in VisibleColumns)
        {
            if (only is null || only == column)
            {
                ((ITreeDataGridViewColumn)column).NaturalWidth = 0;
            }
        }

        _measured.Clear();
        InvalidateLayout();
    }

    /// <summary>Something has another place. It is found once, before the next painting.</summary>
    private void InvalidateLayout()
    {
        _dirty = true;
        Invalidate();
        if (!_posted && IsHandleCreated && !IsDisposed)
        {
            _posted = true;
            BeginInvoke(() =>
            {
                _posted = false;
                if (!IsDisposed)
                {
                    EnsureLayout();
                }
            });
        }
    }

    private Size _checkBoxSize;

    private Size CheckBoxSize
    {
        get
        {
            if (_checkBoxSize.IsEmpty)
            {
                using Bitmap bitmap = new(1, 1);
                using Graphics g = Graphics.FromImage(bitmap);
                _checkBoxSize = CheckBoxRenderer.GetGlyphSize(g, VisualStyles.CheckBoxState.UncheckedNormal);
            }

            return _checkBoxSize;
        }
    }

    private bool IsRtl => RightToLeft == RightToLeft.Yes;

    private int BorderWidth => _borderStyle switch { BorderStyle.None => 0, BorderStyle.Fixed3D => 2, _ => 1 };

    private int ActualHeaderHeight => !_headersVisible ? 0 : _headerHeight > 0 ? _headerHeight : Font.Height + 12;

    private int DefaultRowHeight => _rowHeight > 0 ? _rowHeight : Math.Max(Font.Height, 14) + 9;

    /// <summary>The place of the headers.</summary>
    private Rectangle HeaderBounds => new(_body.X, _body.Y - ActualHeaderHeight, _body.Width, ActualHeaderHeight);

    internal void EnsureLayout()
    {
        if (!_dirty || _layingOut || IsDisposed)
        {
            return;
        }

        _layingOut = true;
        _dirty = false;
        try
        {
            Arrange();
            Realize();
            PlaceEditor();
        }
        finally
        {
            _layingOut = false;
        }
    }

    private void Arrange()
    {
        IReadOnlyList<TreeDataGridRow> rows = _source.Rows;
        List<TreeDataGridColumn> columns = VisibleColumns;
        bool uniform = _rowHeight > 0 || !columns.Exists(c => c.Definition.WrapsText || c is TreeDataGridTemplateColumn { CellTemplate.SizesRow: true });
        bool sameRows = rows.Count == _heights.Count;
        _heights.Update(rows, DefaultRowHeight, uniform);
        foreach (ITreeDataGridViewColumn column in columns)
        {
            if (column.NaturalWidth == 0 && column.Definition.Width.IsAuto)
            {
                column.NaturalWidth = MeasureHeader(column);
            }
        }

        Rectangle client = ClientRectangle;
        client.Inflate(-BorderWidth, -BorderWidth);
        int top = Math.Min(client.Height, ActualHeaderHeight), bar = PlanningScrollBar.Thickness;
        double moved = 0;
        for (int pass = 0; pass < 6; pass++)
        {
            bool vertical = false, horizontal = false;
            double width = 0;
            for (int i = 0; i < 3; i++)
            {
                vertical = _heights.Total > client.Height - top - (horizontal ? bar : 0);
                int room = client.Width - (vertical ? bar : 0);
                width = TreeDataGridColumnLayout.Arrange(columns, Math.Max(0, room), _columnFitting, Math.Min(_frozen, Math.Max(0, columns.Count - 1)));
                bool was = horizontal;
                horizontal = Math.Floor(width) > room;
                if (was == horizontal)
                {
                    break;
                }
            }

            Rectangle body = new(client.X + (vertical && IsRtl ? bar : 0), client.Y + top, Math.Max(0, client.Width - (vertical ? bar : 0)), Math.Max(0, client.Height - top - (horizontal ? bar : 0)));
            _body = body;
            _frozenWidth = (int)Math.Round(columns.Sum(c => ((ITreeDataGridViewColumn)c).IsFrozen ? ((ITreeDataGridViewColumn)c).ActualWidth : 0));
            _vScroll.SmallChange = (int)_heights.Default;
            _vScroll.SetRange(vertical ? (int)Math.Min(int.MaxValue / 2, Math.Ceiling(_heights.Total)) : 0, body.Height);
            _vScroll.Bounds = vertical ? new Rectangle(IsRtl ? client.X : client.Right - bar, body.Y, bar, body.Height) : Rectangle.Empty;
            _hScroll.SetRange(horizontal ? (int)Math.Ceiling(width) : 0, body.Width);
            _hScroll.Bounds = horizontal ? new Rectangle(body.X, body.Bottom, body.Width, bar) : Rectangle.Empty;
            _scrolledX = Math.Clamp(_scrolledX, 0, _hScroll.MaxValue);
            _hScroll.Value = (int)(IsRtl ? _hScroll.MaxValue - _scrolledX : _scrolledX);
            if (moved != 0)
            {
                _vScroll.Value += (int)Math.Round(moved);
                moved = 0;
            }

            double wraps = uniform ? 0 : columns.Aggregate(0.0, (sum, c) => sum * 31 + (c.Definition.WrapsText || c is TreeDataGridTemplateColumn ? ((ITreeDataGridViewColumn)c).ActualWidth : 0));
            if (wraps != _wrapWidths)
            {
                _wrapWidths = wraps;
                _measured.Clear();
            }

            if (!Measure(rows, columns, uniform, sameRows, ref moved))
            {
                break;
            }
        }
    }

    /// <summary>Measures the rows in view that weren't yet. True when a size is another one now.</summary>
    private bool Measure(IReadOnlyList<TreeDataGridRow> rows, List<TreeDataGridColumn> columns, bool uniform, bool sameRows, ref double moved)
    {
        int before = _firstRow;
        (_firstRow, _lastRow) = (Math.Max(0, _heights.RowAt(_vScroll.Value)), -1);
        bool changed = false;
        if (rows.Count == 0 || columns.Count == 0)
        {
            return false;
        }

        double y = _heights.TopOf(_firstRow) - _vScroll.Value;
        for (int i = _firstRow; i < rows.Count && y < _body.Height; i++)
        {
            _lastRow = i;
            if (_measured.Add(rows[i]))
            {
                foreach (TreeDataGridColumn column in columns)
                {
                    if (column.Width.IsAuto && MeasureCell(rows[i], column) is int width && width > ((ITreeDataGridViewColumn)column).NaturalWidth)
                    {
                        ((ITreeDataGridViewColumn)column).NaturalWidth = width;
                        changed = true;
                    }
                }

                if (!uniform)
                {
                    double more = _heights.Set(i, MeasureHeight(rows[i], columns));
                    changed |= more != 0;
                    if (sameRows && i < before)
                    {
                        // Scrolling up: what is in view stays where it is.
                        moved += more;
                    }
                }
            }

            y += _heights.HeightOf(i);
        }

        return changed;
    }

    /// <summary>What a cell needs beside its content: the levels and the arrow.</summary>
    private int IndentOf(TreeDataGridRow row, TreeDataGridColumn column)
        => (_source.IsHierarchical && column.Definition == _controller.ExpanderColumn ? row.Level * _indent + ExpanderWidth : 0)
            + (LeadWidth > 0 && column == LeadColumn ? LeadWidth : 0);

    /// <summary>The column that <see cref="LeadWidth"/> is in: the one with the arrows, or the first.</summary>
    private TreeDataGridColumn? LeadColumn
    {
        get
        {
            TreeDataGridColumnDefinition? expander = _controller.ExpanderColumn;
            return VisibleColumns.Find(c => expander is null ? c.Definition.HasCells : c.Definition == expander);
        }
    }

    /// <summary>The size at which some rows, from the first on, and all columns are in view without scrolling.</summary>
    internal Size SizeFor(int rows, int measuredRows = 60)
    {
        int width = 0;
        foreach (TreeDataGridColumn column in VisibleColumns)
        {
            double wanted = column.Definition.MinWidth;
            if (column.Width is { IsAuto: false, IsStar: false })
            {
                wanted = Math.Max(wanted, column.Width.Value);
            }
            else
            {
                wanted = Math.Max(wanted, _headersVisible ? MeasureHeader(column) : 0);
                foreach (TreeDataGridRow row in _source.ShownRows.Take(measuredRows))
                {
                    wanted = Math.Max(wanted, MeasureCell(row, column));
                }
            }

            width += (int)Math.Ceiling(Math.Min(wanted, column.Definition.MaxWidth));
        }

        bool scrolls = rows < _source.ShownRows.Count;
        return new Size(width + (scrolls ? PlanningScrollBar.Thickness : 0) + (BorderWidth * 2), ActualHeaderHeight + (Math.Max(1, rows) * DefaultRowHeight) + (BorderWidth * 2));
    }

    private int MeasureCell(TreeDataGridRow row, TreeDataGridColumn column)
    {
        int indent = IndentOf(row, column);
        switch (column)
        {
            case TreeDataGridCheckBoxColumn:
                return indent + CheckBoxSize.Width + CellPadding * 2;
            case TreeDataGridTemplateColumn { CellTemplate: { } template }:
                return indent + ControlOf(row, column, template).GetPreferredSize(Size.Empty).Width + template.Padding.Horizontal;
            case TreeDataGridTemplateColumn:
                return 0;
            default:
                TreeDataGridCellFormattingEventArgs e = Format(row, column);
                Size size = e.Text.Contains('\n') ? VisualPaint.MeasureWrapped(e.Text, e.Font ?? column.Font ?? Font, int.MaxValue / 4) : VisualPaint.Measure(e.Text, e.Font ?? column.Font ?? Font);
                return indent + size.Width + CellPadding * 2 + 1 + (e.Image is { } image ? image.Width + 4 : 0);
        }
    }

    private int MeasureHeight(TreeDataGridRow row, List<TreeDataGridColumn> columns)
    {
        int height = DefaultRowHeight;
        foreach (TreeDataGridColumn column in columns)
        {
            int width = (int)((ITreeDataGridViewColumn)column).ActualWidth - IndentOf(row, column);
            if (column is TreeDataGridTemplateColumn { CellTemplate: { SizesRow: true } template })
            {
                height = Math.Max(height, ControlOf(row, column, template).GetPreferredSize(new Size(Math.Max(1, width - template.Padding.Horizontal), 0)).Height + template.Padding.Vertical + 1);
            }
            else if (column.Definition.WrapsText)
            {
                TreeDataGridCellFormattingEventArgs e = Format(row, column);
                height = Math.Max(height, VisualPaint.MeasureWrapped(e.Text, e.Font ?? column.Font ?? Font, width - CellPadding * 2 - (e.Image is { } image ? image.Width + 4 : 0)).Height + 9);
            }
        }

        return height;
    }

    private int MeasureHeader(ITreeDataGridViewColumn column)
        => VisualPaint.Measure(column.Definition.HeaderText, HeaderFont).Width + CellPadding * 2 + 1 + (column.Definition.CanSort ? 16 : 0);

    // ---- Places ----

    private Rectangle ColumnBounds(ITreeDataGridViewColumn column, int y, int height)
    {
        double start = column.IsFrozen ? column.Offset : column.Offset - _scrolledX;
        int from = (int)Math.Round(start), to = (int)Math.Round(start + column.ActualWidth);
        return new Rectangle(IsRtl ? _body.Right - to : _body.X + from, y, to - from, height);
    }

    /// <summary>What of the scrolled columns can be seen: not what is below frozen ones.</summary>
    private Rectangle ScrolledPart(int y, int height) => new(IsRtl ? _body.X : _body.X + _frozenWidth, y, Math.Max(0, _body.Width - _frozenWidth), height);

    private int TopOf(int row) => _body.Y + (int)Math.Round(_heights.TopOf(row) - _vScroll.Value);

    private Rectangle RowBounds(int row)
    {
        int top = TopOf(row);
        return new Rectangle(_body.X, top, _body.Width, TopOf(row + 1) - top);
    }

    /// <summary>The place of a row, empty when it isn't in view.</summary>
    public Rectangle GetRowBounds(TreeDataGridRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        EnsureLayout();
        return row.Source == _source && row.Index >= 0 && row.Index < _heights.Count ? Rectangle.Intersect(RowBounds(row.Index), _body) : Rectangle.Empty;
    }

    /// <summary>The place of a cell, empty when it isn't in view.</summary>
    public Rectangle GetCellBounds(TreeDataGridRow row, TreeDataGridColumn column)
    {
        ArgumentNullException.ThrowIfNull(column);
        Rectangle line = GetRowBounds(row);
        if (line.IsEmpty || !VisibleColumns.Contains(column))
        {
            return Rectangle.Empty;
        }

        Rectangle cell = ColumnBounds(column, line.Y, line.Height);
        return Rectangle.Intersect(cell, ((ITreeDataGridViewColumn)column).IsFrozen ? line : ScrolledPart(line.Y, line.Height));
    }

    /// <summary>The place of the header of a column, empty when it isn't in view.</summary>
    public Rectangle GetHeaderBounds(TreeDataGridColumn column)
    {
        ArgumentNullException.ThrowIfNull(column);
        EnsureLayout();
        Rectangle headers = HeaderBounds;
        return !_headersVisible || !VisibleColumns.Contains(column) ? Rectangle.Empty
            : Rectangle.Intersect(ColumnBounds(column, headers.Y, headers.Height), ((ITreeDataGridViewColumn)column).IsFrozen ? headers : ScrolledPart(headers.Y, headers.Height));
    }

    /// <summary>What is at a point of the grid.</summary>
    public TreeDataGridHitTestInfo HitTest(Point point)
    {
        EnsureLayout();
        Rectangle headers = HeaderBounds;
        TreeDataGridColumn? column = ColumnAt(point.X);
        if (headers.Contains(point))
        {
            return GripAt(point) is { } grip ? new(TreeDataGridHitTestArea.ColumnResizeGrip, null, grip) : new(TreeDataGridHitTestArea.Header, null, column);
        }

        if (!_body.Contains(point) || _heights.Count == 0 || point.Y - _body.Y + _vScroll.Value >= _heights.Total)
        {
            return default;
        }

        int index = _heights.RowAt(point.Y - _body.Y + _vScroll.Value);
        TreeDataGridRow row = _source.Rows[index];
        TreeDataGridHitTestArea area = TreeDataGridHitTestArea.Row;
        if (column is not null)
        {
            area = TreeDataGridHitTestArea.Cell;
            Rectangle cell = ColumnBounds(column, TopOf(index), (int)_heights.HeightOf(index));
            if (column.Definition == _controller.ExpanderColumn && row.HasChildren && ExpanderBounds(row, cell).Contains(point))
            {
                area = TreeDataGridHitTestArea.Expander;
            }
            else if (column is TreeDataGridCheckBoxColumn && Rectangle.Inflate(CheckBoxBounds(column, ContentOf(row, column, cell)), 3, 3).Contains(point))
            {
                area = TreeDataGridHitTestArea.CheckBox;
            }
        }

        return new(area, row, column);
    }

    private TreeDataGridColumn? ColumnAt(int x)
    {
        TreeDataGridColumn? under = null;
        foreach (TreeDataGridColumn column in VisibleColumns)
        {
            Rectangle bounds = ColumnBounds(column, 0, 1);
            if (x >= bounds.X && x < bounds.Right)
            {
                if (((ITreeDataGridViewColumn)column).IsFrozen)
                {
                    return column;
                }

                under ??= column;
            }
        }

        return under;
    }

    /// <summary>The column whose edge is at a point of the headers.</summary>
    private TreeDataGridColumn? GripAt(Point point)
    {
        if (!CanUserResizeColumns)
        {
            return null;
        }

        TreeDataGridColumn? found = null;
        foreach (TreeDataGridColumn column in VisibleColumns)
        {
            Rectangle bounds = ColumnBounds(column, 0, 1);
            int edge = IsRtl ? bounds.X : bounds.Right;
            if (column.CanUserResize && Math.Abs(point.X - edge) <= 4 && (((ITreeDataGridViewColumn)column).IsFrozen || ScrolledPart(0, 1) is { } part && edge >= part.X - 1 && edge <= part.Right + 1))
            {
                // (the last one, so that a narrow one can be widened again)
                found = column;
            }
        }

        return found;
    }

    private Rectangle ExpanderBounds(TreeDataGridRow row, Rectangle cell)
    {
        int start = row.Level * _indent + 2;
        return new Rectangle(IsRtl ? cell.Right - start - ExpanderWidth : cell.X + start, cell.Y, ExpanderWidth, Math.Min(cell.Height, DefaultRowHeight));
    }

    /// <summary>A cell without the levels and the arrow.</summary>
    private Rectangle ContentOf(TreeDataGridRow row, TreeDataGridColumn column, Rectangle cell)
    {
        int indent = Math.Min(cell.Width, IndentOf(row, column));
        return new Rectangle(IsRtl ? cell.X : cell.X + indent, cell.Y, cell.Width - indent, cell.Height);
    }

    private Rectangle CheckBoxBounds(TreeDataGridColumn column, Rectangle content)
    {
        Size size = CheckBoxSize;
        int room = content.Width - size.Width - CellPadding * 2;
        int start = CellPadding + column.TextAlignment switch { TreeDataGridTextAlignment.Center => room / 2, TreeDataGridTextAlignment.End => room, _ => 0 };
        return new Rectangle(IsRtl ? content.Right - start - size.Width : content.X + start, content.Y + (Math.Min(content.Height, DefaultRowHeight) - size.Height) / 2, size.Width, size.Height);
    }

    // ---- Scrolling ----

    int ITreeDataGridView.PageRows
    {
        get
        {
            EnsureLayout();
            return Math.Max(1, (int)(_body.Height / Math.Max(1, _heights.IsUniform ? _heights.Default : _heights.Total / Math.Max(1, _heights.Count))) - 1);
        }
    }

    void ITreeDataGridView.ScrollTo(TreeDataGridRow? row, ITreeDataGridViewColumn? column) => ScrollTo(row, column);

    private void ScrollTo(TreeDataGridRow? row, ITreeDataGridViewColumn? column)
    {
        // A row that was never in view gets its height only there: it can take another step or two.
        for (int i = 0; i < 8; i++)
        {
            EnsureLayout();
            if (row is not { Index: >= 0 and int index } || index >= _heights.Count)
            {
                break;
            }

            int top = (int)Math.Round(_heights.TopOf(index)), bottom = (int)Math.Round(_heights.TopOf(index + 1)), now = _vScroll.Value;
            if (top < now)
            {
                _vScroll.Value = top;
            }
            else if (bottom > now + _body.Height)
            {
                _vScroll.Value = Math.Min(top, bottom - _body.Height);
            }

            if (_vScroll.Value == now)
            {
                break;
            }
        }

        if (column is { IsFrozen: false })
        {
            double start = column.Offset - _frozenWidth, room = _body.Width - _frozenWidth;
            double to = start < _scrolledX ? start : column.Offset + column.ActualWidth > _scrolledX + _body.Width ? Math.Min(start, start + column.ActualWidth - room) : _scrolledX;
            ScrollToX(to);
        }
    }

    private void ScrollToX(double x)
    {
        x = Math.Clamp(x, 0, _hScroll.MaxValue);
        _hScroll.Value = (int)Math.Round(IsRtl ? _hScroll.MaxValue - x : x);
    }

    private void OnScrolled()
    {
        if (!_layingOut)
        {
            _scrolledX = IsRtl ? _hScroll.MaxValue - _hScroll.Value : _hScroll.Value;
            InvalidateLayout();
        }
    }

    /// <inheritdoc/>
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        InvalidateLayout();
    }

    /// <inheritdoc/>
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        InvalidateLayout();
    }

    /// <inheritdoc/>
    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        DropHeaderFont();
        ForgetSizes();
    }

    /// <inheritdoc/>
    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        InvalidateLayout();
    }

    /// <inheritdoc/>
    protected override void OnSystemColorsChanged(EventArgs e)
    {
        base.OnSystemColorsChanged(e);
        _checkBoxSize = default;
        ForgetSizes();
    }

    // ---- The rows in view and their controls ----

    /// <summary>Follows the items in view, and gives their template cells controls.</summary>
    private void Realize()
    {
        IReadOnlyList<TreeDataGridRow> rows = _source.Rows;
        HashSet<TreeDataGridRow> now = [];
        for (int i = _firstRow; i <= _lastRow && i < rows.Count; i++)
        {
            now.Add(rows[i]);
        }

        foreach (TreeDataGridRow row in _inView.Keys.Where(r => !now.Contains(r)).ToList())
        {
            LeaveView(row);
        }

        // The controls that aren't needed go first, so that they are used for the others.
        List<TreeDataGridColumn> templates = VisibleColumns.FindAll(c => c is TreeDataGridTemplateColumn { CellTemplate: not null });
        Rectangle part = ScrolledPart(0, 1);
        templates.RemoveAll(c => !((ITreeDataGridViewColumn)c).IsFrozen && !ColumnBounds(c, 0, 1).IntersectsWith(part));
        foreach ((TreeDataGridRow Row, TreeDataGridColumn Column) key in _cells.Keys.Where(k => !now.Contains(k.Row) || !templates.Contains(k.Column)).ToList())
        {
            Release(key.Row, key.Column);
        }

        List<string[]>? paths = null;
        foreach (TreeDataGridRow row in now)
        {
            if (!_inView.ContainsKey(row))
            {
                paths ??= [.. VisibleColumns.Select(c => c.Definition.Accessor?.Segments ?? []).Where(p => p.Length > 0)];
                _inView[row] = new TreeDataGridItemWatch(row, paths, all: true, static (source, changed, property) => source.RowContentChanged(changed, property));
                RowPrepared?.Invoke(this, new TreeDataGridRowEventArgs(row));
            }

            foreach (TreeDataGridColumn column in templates)
            {
                TreeDataGridCellTemplate template = ((TreeDataGridTemplateColumn)column).CellTemplate!;
                bool had = _cells.ContainsKey((row, column));
                Control control = ControlOf(row, column, template);
                if (had && _stale.Contains(row))
                {
                    template.Bind(control, row);
                }

                PlaceControl(control, row, column, template.Padding, template.KeepsSize);
            }
        }

        _stale.Clear();
    }

    private void PlaceControl(Control control, TreeDataGridRow row, TreeDataGridColumn column, Padding padding, bool keepsSize)
    {
        Rectangle cell = ColumnBounds(column, TopOf(row.Index), RowBounds(row.Index).Height);
        Rectangle content = ContentOf(row, column, cell);
        Rectangle bounds = new(content.X + padding.Left, content.Y + padding.Top, Math.Max(0, content.Width - padding.Horizontal), Math.Max(0, content.Height - padding.Vertical));
        if (keepsSize)
        {
            Size size = control.GetPreferredSize(Size.Empty);
            int room = bounds.Width - size.Width;
            int start = column.TextAlignment switch { TreeDataGridTextAlignment.Center => room / 2, TreeDataGridTextAlignment.End => room, _ => 0 };
            bounds = new Rectangle(IsRtl ? bounds.Right - start - size.Width : bounds.X + start, bounds.Y + (bounds.Height - size.Height) / 2, size.Width, size.Height);
        }

        if (control.Bounds != bounds)
        {
            control.Bounds = bounds;
        }

        // Headers and frozen columns are above it.
        Rectangle seen = Rectangle.Intersect(((ITreeDataGridViewColumn)column).IsFrozen ? _body : ScrolledPart(_body.Y, _body.Height), bounds);
        if (seen == bounds)
        {
            if (control.Region is not null)
            {
                control.Region = null;
            }
        }
        else
        {
            control.Region = new Region(new Rectangle(seen.X - bounds.X, seen.Y - bounds.Y, seen.Width, seen.Height));
        }

        control.Enabled = column.Definition.IsEnabledFor(row.Item);
        control.Visible = true;
    }

    private Control ControlOf(TreeDataGridRow row, TreeDataGridColumn column, TreeDataGridCellTemplate template)
    {
        if (_cells.TryGetValue((row, column), out Control? control))
        {
            return control;
        }

        if (!_spare.TryGetValue(column, out Stack<Control>? spare) || !spare.TryPop(out control))
        {
            control = template.Create() ?? throw new InvalidOperationException("The template made no control.");
            control.Visible = false;
            Controls.Add(control);
            Hook(control, control, template);
        }

        _cells[(row, column)] = control;
        template.Bind(control, row);
        CellPrepared?.Invoke(this, new TreeDataGridCellControlEventArgs(row, column, control));
        return control;
    }

    private void Release(TreeDataGridRow row, TreeDataGridColumn column)
    {
        if (_cells.Remove((row, column), out Control? control))
        {
            if (control.ContainsFocus)
            {
                Focus();
            }

            control.Visible = false;
            if (!_spare.TryGetValue(column, out Stack<Control>? spare))
            {
                _spare[column] = spare = [];
            }

            spare.Push(control);
            CellClearing?.Invoke(this, new TreeDataGridCellControlEventArgs(row, column, control));
        }
    }

    private void LeaveView(TreeDataGridRow row)
    {
        if (_inView.Remove(row, out TreeDataGridItemWatch? watch))
        {
            watch.End();
            RowClearing?.Invoke(this, new TreeDataGridRowEventArgs(row));
        }
    }

    private void EndWatches()
    {
        foreach (TreeDataGridRow row in _inView.Keys.ToList())
        {
            LeaveView(row);
        }
    }

    private void DropControls(TreeDataGridColumn column)
    {
        foreach ((TreeDataGridRow Row, TreeDataGridColumn Column) key in _cells.Keys.Where(k => k.Column == column).ToList())
        {
            Release(key.Row, key.Column);
        }

        if (_spare.Remove(column, out Stack<Control>? spare))
        {
            foreach (Control control in spare)
            {
                control.Dispose();
            }
        }
    }

    private void DisposeView()
    {
        EndWatches();
        DropHeaderFont();
        _dragTimer?.Dispose();
        _toolTip?.Dispose();
    }

    /// <summary>
    ///  A control in a cell: with the focus in it its row is selected, and what only shows something (a label, a picture) lets
    ///  the grid have the mouse.
    /// </summary>
    private void Hook(Control control, Control cell, TreeDataGridCellTemplate template)
    {
        control.Enter += (_, _) => SelectRowOf(cell);
        bool passive = !control.CanSelect && control is not (ButtonBase or TextBoxBase or ListControl or TrackBar or UpDownBase or LinkLabel);
        if (passive)
        {
            control.MouseDown += (s, e) => PressThrough(s, e, template);
            control.MouseMove += (s, e) => OnMouseMove(Translate(s, e));
            control.MouseUp += (s, e) => OnMouseUp(Translate(s, e));
        }

        foreach (Control child in control.Controls)
        {
            Hook(child, cell, template);
        }

        control.ControlAdded += (_, e) => Hook(e.Control!, cell, template);
    }

    private void SelectRowOf(Control cell)
    {
        foreach (((TreeDataGridRow row, TreeDataGridColumn column), Control control) in _cells)
        {
            if (control == cell)
            {
                if (!_source.IsCellSelected(row, column.Definition))
                {
                    _source.UserSelect(row, column.Definition, toggle: false, extend: false);
                }

                return;
            }
        }
    }

    private MouseEventArgs Translate(object? sender, MouseEventArgs e)
    {
        Point p = PointToClient(((Control)sender!).PointToScreen(e.Location));
        return new MouseEventArgs(e.Button, e.Clicks, p.X, p.Y, e.Delta);
    }
}
