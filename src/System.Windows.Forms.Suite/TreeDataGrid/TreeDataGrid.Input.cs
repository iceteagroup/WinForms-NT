// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Suite;

// The mouse and the keyboard.
public partial class TreeDataGrid
{
    private sealed class Press
    {
        internal required TreeDataGridHitTestInfo Hit;
        internal required Point Origin;
        internal required TreeDataGridModifiers Keys;
        internal int Clicks = 1;
        internal bool WasSelected;
        internal bool SelectsLater;
        internal bool SelectsCells;
        internal double Width;
        internal bool IsPassive;
    }

    private Press? _press;
    private PlanningScrollBar? _scrollTracking;
    private List<TreeDataGridRow>? _dragged;
    private TreeDataGridRowDropEventArgs? _drop;
    private TreeDataGridRow? _hoveredRow;
    private long _hoveredSince;
    private Timer? _dragTimer;
    private ToolTip? _toolTip;
    private (TreeDataGridRow Row, TreeDataGridColumn Column)? _toolTipFor;
    private Cursor? _cursorBefore;
    private bool _showsColumn;

    private static TreeDataGridModifiers Modifiers(Keys keys)
        => new((keys & Keys.Shift) != 0, (keys & Keys.Control) != 0, (keys & Keys.Alt) != 0);

    private PlanningScrollBar? ScrollBarAt(Point p) => _vScroll.Contains(p) ? _vScroll : _hScroll.Contains(p) ? _hScroll : null;

    /// <summary>The mouse on a label or picture in a cell: as on the cell itself.</summary>
    private void PressThrough(object? sender, MouseEventArgs e, TreeDataGridCellTemplate template)
    {
        OnMouseDown(Translate(sender, e));
        if (_press is not null)
        {
            _press.IsPassive = template.IgnoresRowActivation;

            // The control has the capture: it tells of the mouse until the button is up.
            Capture = true;
        }
    }

    /// <inheritdoc/>
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        EnsureLayout();
        HideToolTip();
        if (ScrollBarAt(e.Location) is { } bar)
        {
            _scrollTracking = bar;
            bar.OnMouseDown(e.Location, e.Button);
            Capture = true;
            return;
        }

        if (_dragged is not null)
        {
            CancelDrag();
            return;
        }

        if (!_controller.EndEdit(cancel: false))
        {
            // The text can't become a value: that comes first.
            _editor?.Focus();
            return;
        }

        if (!LeavesFocus && CanFocus && !Focused)
        {
            Focus();
        }

        _showsColumn = false;
        TreeDataGridHitTestInfo hit = HitTest(e.Location);
        TreeDataGridModifiers keys = Modifiers(ModifierKeys);
        if (e.Button == MouseButtons.Right)
        {
            // A menu is for what is selected: that changes only with a click elsewhere.
            if (hit.Row is { } under && !(hit.Column is null ? under.IsSelected : _source.IsCellSelected(under, hit.Column.Definition)))
            {
                _source.UserSelect(under, hit.Column?.Definition, toggle: false, extend: false);
            }

            Invalidate();
            return;
        }

        if (e.Button != MouseButtons.Left || hit.Area == TreeDataGridHitTestArea.None)
        {
            return;
        }

        switch (hit.Area)
        {
            case TreeDataGridHitTestArea.ColumnResizeGrip when e.Clicks == 2:
                // As wide as what is in view.
                ((ITreeDataGridViewColumn)hit.Column!).NaturalWidth = 0;
                hit.Column.Width = TreeDataGridLength.Auto;
                ForgetSizes(hit.Column);
                return;
            case TreeDataGridHitTestArea.Expander:
                _controller.Toggle(hit.Row!);
                return;
        }

        _press = new Press { Hit = hit, Origin = e.Location, Keys = keys, Clicks = e.Clicks >= 2 ? 2 : 1, Width = hit.Column is ITreeDataGridViewColumn pressed ? pressed.ActualWidth : 0 };
        Capture = true;
        if (hit.Row is not { } row)
        {
            return;
        }

        TreeDataGridColumnDefinition? column = hit.Column?.Definition;
        bool whole = column is null or { Kind: TreeDataGridColumnKind.RowHeader };
        _press.WasSelected = column is null ? row.IsSelected : _source.IsCellSelected(row, column);
        if (_press.WasSelected && keys == default && SelectionMode == TreeDataGridSelectionMode.Multiple && _source.SelectedRows.Count > 1 && CanDrag)
        {
            // All of them may be dragged; a click selects only this one.
            _press.SelectsLater = true;
            return;
        }

        Select(row, column, keys, whole);
        _press.SelectsCells = !whole && SelectionUnit == TreeDataGridSelectionUnit.Cell && SelectionMode == TreeDataGridSelectionMode.Multiple && !CanDrag;
    }

    private bool CanDrag => CanUserReorderRows || RowDragStarting is not null;

    private void Select(TreeDataGridRow row, TreeDataGridColumnDefinition? column, TreeDataGridModifiers keys, bool whole)
    {
        _source.UserSelect(row, column, toggle: keys.Command, extend: keys.Shift && SelectionMode == TreeDataGridSelectionMode.Multiple, wholeRow: whole);
        if (row.Index is >= 0 and int index && index < _heights.Count && (TopOf(index) < _body.Y || TopOf(index + 1) > _body.Bottom))
        {
            ScrollTo(row, null);
        }

        Invalidate();
    }

    /// <inheritdoc/>
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_scrollTracking is not null)
        {
            _scrollTracking.OnMouseMove(e.Location);
            return;
        }

        _vScroll.OnMouseMove(e.Location);
        _hScroll.OnMouseMove(e.Location);
        if (_dragged is not null)
        {
            DragTo(e.Location);
            return;
        }

        if (_press is not { } press)
        {
            Hover(e.Location);
            return;
        }

        if (press.Hit.Area == TreeDataGridHitTestArea.ColumnResizeGrip)
        {
            _controller.Resize(press.Hit.Column!, press.Width + (IsRtl ? press.Origin.X - e.X : e.X - press.Origin.X));
            Update();
            return;
        }

        Size slack = SystemInformation.DragSize;
        if (press.Hit.Row is null || (Math.Abs(e.X - press.Origin.X) <= slack.Width && Math.Abs(e.Y - press.Origin.Y) <= slack.Height))
        {
            return;
        }

        if (press.SelectsCells)
        {
            StartTimer();
            SelectTo(e.Location);
        }
        else if (CanDrag && press.Keys == default && press.Clicks == 1)
        {
            StartDrag(press, e.Location);
        }
    }

    private void SelectTo(Point p)
    {
        if (_heights.Count == 0)
        {
            return;
        }

        int index = _heights.RowAt(Math.Clamp(p.Y, _body.Y, Math.Max(_body.Y, _body.Bottom - 1)) - _body.Y + _vScroll.Value);
        TreeDataGridColumn? column = ColumnAt(Math.Clamp(p.X, _body.X, Math.Max(_body.X, _body.Right - 1))) ?? VisibleColumns[^1];
        if (_controller.Current != _source.Rows[index] || _controller.CurrentColumn != column.Definition)
        {
            _source.UserSelect(_source.Rows[index], column.Definition, toggle: false, extend: true);
            Invalidate();
        }
    }

    private void Hover(Point p)
    {
        TreeDataGridHitTestInfo hit = ClientRectangle.Contains(p) && ScrollBarAt(p) is null ? HitTest(p) : default;
        if (hit != _hot)
        {
            _hot = hit;
            _hotRow = hit.Row;
            Invalidate();
            ShowToolTip(hit);
        }

        SetCursor(hit.Area == TreeDataGridHitTestArea.ColumnResizeGrip ? Cursors.VSplit : null);
    }

    /// <summary>Another cursor than that of the application, null for that one.</summary>
    private void SetCursor(Cursor? cursor)
    {
        if (cursor is null)
        {
            if (_cursorBefore is not null)
            {
                Cursor = _cursorBefore;
                _cursorBefore = null;
            }
        }
        else if (Cursor != cursor)
        {
            _cursorBefore ??= Cursor;
            Cursor = cursor;
        }
    }

    /// <summary>The whole text of a cell that is cut off.</summary>
    private void ShowToolTip(TreeDataGridHitTestInfo hit)
    {
        if (!ShowCellToolTips || hit is not { Area: TreeDataGridHitTestArea.Cell, Row: { } row, Column: TreeDataGridTextColumn { WrapsText: false } column } || MeasureCell(row, column) <= ((ITreeDataGridViewColumn)column).ActualWidth + 1)
        {
            HideToolTip();
        }
        else if (_toolTipFor != (row, column))
        {
            _toolTipFor = (row, column);
            _toolTip ??= new ToolTip { ShowAlways = true };
            _toolTip.SetToolTip(this, Format(row, column).Text);
        }
    }

    private void HideToolTip()
    {
        if (_toolTipFor is not null)
        {
            _toolTipFor = null;
            _toolTip?.SetToolTip(this, null);
        }
    }

    /// <inheritdoc/>
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_scrollTracking is not null)
        {
            _scrollTracking.OnMouseUp(e.Location, e.Button);
            _scrollTracking = null;
            Capture = false;
            return;
        }

        if (e.Button != MouseButtons.Left || _press is not { } press)
        {
            return;
        }

        _press = null;
        StopTimer();
        if (_dragged is { } rows)
        {
            TreeDataGridRowDropEventArgs? drop = _drop;
            EndDrag();
            Capture = false;
            if (drop is not null)
            {
                _controller.Drop(rows, drop.TargetRow, drop.Position);
            }

            return;
        }

        Capture = false;
        TreeDataGridHitTestInfo hit = HitTest(e.Location);
        if (press.Hit.Area == TreeDataGridHitTestArea.Header)
        {
            if (hit.Area == TreeDataGridHitTestArea.Header && hit.Column == press.Hit.Column && hit.Column is not null)
            {
                _controller.ClickHeader(hit.Column.Definition, press.Keys);
            }

            return;
        }

        if (press.Hit.Row is not { IsInSource: true } row || hit.Row != row || hit.Column != press.Hit.Column)
        {
            return;
        }

        if (press.SelectsLater)
        {
            Select(row, press.Hit.Column?.Definition, default, press.Hit.Column is null or TreeDataGridRowHeaderColumn);
        }

        if (!press.IsPassive)
        {
            _controller.Click(row, press.Hit.Column?.Definition, press.Keys, press.Clicks, press.WasSelected, press.Hit.Area == TreeDataGridHitTestArea.CheckBox && hit.Area == TreeDataGridHitTestArea.CheckBox);
        }
    }

    /// <inheritdoc/>
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture && MouseButtons != MouseButtons.Left)
        {
            _scrollTracking?.Cancel();
            _scrollTracking = null;
        }
    }

    /// <inheritdoc/>
    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _vScroll.OnMouseLeave();
        _hScroll.OnMouseLeave();
        if (_press is null)
        {
            _hot = default;
            _hotRow = null;
            HideToolTip();
            SetCursor(null);
            Invalidate();
        }
    }

    /// <inheritdoc/>
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        EnsureLayout();
        bool sideways = (ModifierKeys & Keys.Shift) != 0;
        if ((sideways ? _hScroll : _vScroll).OnWheel(e.Delta) && e is HandledMouseEventArgs handled)
        {
            handled.Handled = true;
        }

        if (_dragged is not null)
        {
            DragTo(e.Location);
        }
        else if (_press is null)
        {
            Hover(e.Location);
        }
    }

    internal override bool? NTCanScrollFurther(bool vertical, bool forward)
    {
        EnsureLayout();
        return (vertical ? _vScroll : _hScroll).CanScrollFurther(forward);
    }

    /// <summary>A sideways wheel or swipe scrolls sideways.</summary>
    internal override bool NTOnMouseWheel(Point location, int deltaX, int deltaY)
    {
        if (deltaY != 0 || deltaX == 0)
        {
            return base.NTOnMouseWheel(location, deltaX, deltaY);
        }

        EnsureLayout();
        return _hScroll.OnWheel(-deltaX);
    }

    internal override NTScrollArea NTScrollArea
    {
        get
        {
            EnsureLayout();
            Rectangle headers = HeaderBounds, part = ScrolledPart(_body.Y, _body.Height);
            Rectangle frozen = new(IsRtl ? _body.Right - _frozenWidth : _body.X, _body.Y, _frozenWidth, _body.Height);
            return new(Rectangle.Union(headers, _body), new Point(_hScroll.Value, _vScroll.Value), new Point(_hScroll.MaxValue, _vScroll.MaxValue), 0)
            {
                Wheel = _vScroll.WheelStep,
                WheelX = _hScroll.WheelStep,
                Bars = [_hScroll.Bar, _vScroll.Bar],
                Parts = [(part, true, true), (frozen, false, true), (ScrolledPart(headers.Y, headers.Height), true, false)],
            };
        }
    }

    // ---- Dragging rows ----

    private void StartDrag(Press press, Point p)
    {
        List<TreeDataGridRow> rows = _controller.RowsToDrag(press.Hit.Row!);
        TreeDataGridRowDragStartingEventArgs e = new(rows);
        RowDragStarting?.Invoke(this, e);
        if (e.Cancel || (e.Data is null && !CanUserReorderRows))
        {
            // (not asked again while the button is down)
            _press = null;
            return;
        }

        HideToolTip();
        if (e.Data is { } data)
        {
            _press = null;
            Capture = false;
            DoDragDrop(data, DragDropEffects.All);
            return;
        }

        _dragged = rows;
        StartTimer();
        DragTo(p);
    }

    private void DragTo(Point p)
    {
        TreeDataGridRow? target = null;
        double part = 0;
        if (_heights.Count > 0 && p.Y - _body.Y + _vScroll.Value < _heights.Total)
        {
            double y = Math.Clamp(p.Y, _body.Y, Math.Max(_body.Y, _body.Bottom - 1)) - _body.Y + _vScroll.Value;
            int index = _heights.RowAt(y);
            target = _source.Rows[index];
            part = (y - _heights.TopOf(index)) / _heights.HeightOf(index);
        }

        TreeDataGridRowDropEventArgs drop = Rectangle.Inflate(ClientRectangle, 40, 40).Contains(p)
            ? _controller.PlaceAt(_dragged!, target, part) : new(_dragged!, null, TreeDataGridDropPosition.None);
        if (_hoveredRow != target || drop.Position != TreeDataGridDropPosition.Inside)
        {
            (_hoveredRow, _hoveredSince) = (target, Environment.TickCount64);
        }

        if (_drop is null || _drop.TargetRow != drop.TargetRow || _drop.Position != drop.Position)
        {
            _drop = drop;
            Invalidate();
        }

        SetCursor(drop.Position == TreeDataGridDropPosition.None ? Cursors.No : Cursors.Hand);
    }

    private void StartTimer()
    {
        if (_dragTimer is null)
        {
            _dragTimer = new Timer { Interval = 50 };
            _dragTimer.Tick += (_, _) => DragTick(PointToClient(MousePosition));
        }

        _dragTimer.Start();
    }

    private void StopTimer() => _dragTimer?.Stop();

    /// <summary>Near the edges it scrolls, and a closed row opens when the mouse stays on it.</summary>
    internal void DragTick(Point p)
    {
        if (_dragged is null && _press is not { SelectsCells: true })
        {
            StopTimer();
            return;
        }

        const int Edge = 24;
        int step = p.Y < _body.Y + Edge ? p.Y - _body.Y - Edge : p.Y > _body.Bottom - Edge ? p.Y - _body.Bottom + Edge : 0;
        if (step != 0)
        {
            _vScroll.Value += Math.Clamp(step, -60, 60);
        }

        if (_dragged is null)
        {
            SelectTo(p);
            return;
        }

        if (_hoveredRow is { HasChildren: true, ShowsChildren: false } closed && Environment.TickCount64 - _hoveredSince >= 700)
        {
            _controller.Toggle(closed);
        }

        EnsureLayout();
        DragTo(p);
    }

    private void EndDrag()
    {
        _dragged = null;
        _drop = null;
        _hoveredRow = null;
        StopTimer();
        SetCursor(null);
        Invalidate();
    }

    private void CancelDrag()
    {
        _press = null;
        EndDrag();
        Capture = false;
    }

    // ---- The keyboard ----

    /// <inheritdoc/>
    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) switch
    {
        Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End => true,
        Keys.Enter => (keyData & Keys.Modifiers) == 0 && _controller.Current is not null
            && (RowActivationGestures.HasFlag(TreeDataGridActivationGestures.Enter) || _controller.CurrentColumn?.BeginEditGestures.HasFlag(TreeDataGridEditGestures.Enter) == true),
        Keys.Escape => _dragged is not null || _press is not null,
        _ => base.IsInputKey(keyData),
    };

    private TreeDataGridKey KeyOf(Keys key, bool command) => key switch
    {
        Keys.Up => TreeDataGridKey.Up,
        Keys.Down => TreeDataGridKey.Down,
        Keys.Left => IsRtl ? TreeDataGridKey.Forward : TreeDataGridKey.Backward,
        Keys.Right => IsRtl ? TreeDataGridKey.Backward : TreeDataGridKey.Forward,
        Keys.PageUp => TreeDataGridKey.PageUp,
        Keys.PageDown => TreeDataGridKey.PageDown,
        Keys.Home => TreeDataGridKey.Home,
        Keys.End => TreeDataGridKey.End,
        Keys.Enter => TreeDataGridKey.Enter,
        Keys.Escape => TreeDataGridKey.Escape,
        Keys.Space => TreeDataGridKey.Space,
        Keys.F2 => TreeDataGridKey.F2,
        Keys.F3 => TreeDataGridKey.F3,
        Keys.Tab => TreeDataGridKey.Tab,
        Keys.Add => TreeDataGridKey.Plus,
        Keys.Subtract => TreeDataGridKey.Minus,
        Keys.Oemplus when command => TreeDataGridKey.Plus,
        Keys.OemMinus when command => TreeDataGridKey.Minus,
        Keys.Multiply => TreeDataGridKey.Multiply,
        Keys.A => TreeDataGridKey.A,
        Keys.C or Keys.Insert when command => TreeDataGridKey.C,
        _ => TreeDataGridKey.None,
    };

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled)
        {
            return;
        }

        if (e.KeyCode == Keys.Escape && (_dragged is not null || _press is not null))
        {
            // Nothing has moved yet.
            if (_press?.Hit is { Area: TreeDataGridHitTestArea.ColumnResizeGrip, Column: { } resized })
            {
                resized.Width = Math.Round(_press.Width);
            }

            CancelDrag();
            e.Handled = true;
            return;
        }

        EnsureLayout();
        TreeDataGridKey key = KeyOf(e.KeyCode, e.Control);
        if (key == TreeDataGridKey.None)
        {
            return;
        }

        _showsColumn = e.Control && key is TreeDataGridKey.Forward or TreeDataGridKey.Backward or TreeDataGridKey.Plus or TreeDataGridKey.Minus || key == TreeDataGridKey.F3 || (_showsColumn && key is TreeDataGridKey.Up or TreeDataGridKey.Down);
        if (_controller.KeyDown(key, Modifiers(e.Modifiers)))
        {
            e.Handled = e.SuppressKeyPress = true;
            Invalidate();
            NotifyFocus();
        }
    }

    /// <inheritdoc/>
    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);
        if (!e.Handled && (ModifierKeys & (Keys.Control | Keys.Alt)) is 0 or (Keys.Control | Keys.Alt) && _controller.Type(e.KeyChar.ToString()))
        {
            e.Handled = true;
            NotifyFocus();
        }
    }

    /// <inheritdoc/>
    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
        NotifyFocus();
    }

    /// <inheritdoc/>
    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    /// <inheritdoc/>
    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        if (!Enabled)
        {
            _controller.EndEdit(cancel: true);
            CancelDrag();
        }

        Invalidate();
    }
}
