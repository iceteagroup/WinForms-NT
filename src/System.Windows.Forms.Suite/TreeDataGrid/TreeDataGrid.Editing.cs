// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Suite;

// The editor of a cell: a text box, or the control of a template.
public partial class TreeDataGrid
{
    private Control? _editor;
    private TreeDataGridCellInfo _edited;
    private string? _error;

    bool ITreeDataGridView.OpenEditor(TreeDataGridCellInfo cell, string? text)
    {
        if (_controller.ViewColumn(cell.Column) is not TreeDataGridColumn column)
        {
            return false;
        }

        if (column is TreeDataGridTemplateColumn { CellEditingTemplate: { } template })
        {
            _editor = template.Create();
            template.Bind(_editor, cell.Row);
        }
        else
        {
            TextBox box = new()
            {
                BorderStyle = BorderStyle.None,
                Text = text ?? cell.Column.GetEditText(cell.Row),
                Font = column.Font ?? Font,
                Multiline = cell.Column.WrapsText,
                WordWrap = cell.Column.WrapsText,
                TextAlign = column.TextAlignment switch { TreeDataGridTextAlignment.Center => HorizontalAlignment.Center, TreeDataGridTextAlignment.End => HorizontalAlignment.Right, _ => HorizontalAlignment.Left },
            };
            _editor = box;
        }

        _error = null;
        _edited = cell;
        _editor.AccessibleName ??= column.HeaderText;
        _editor.Leave += OnEditorLeave;
        Controls.Add(_editor);
        _editor.BringToFront();
        _dirty = true;
        EnsureLayout();
        if (Visible)
        {
            _editor.Focus();
        }

        if (_editor is TextBox opened)
        {
            if (text is null)
            {
                opened.SelectAll();
            }
            else
            {
                opened.Select(text.Length, 0);
            }
        }

        Invalidate();
        return true;
    }

    object? ITreeDataGridView.EditorValue => _edited.Column?.Kind == TreeDataGridColumnKind.Template ? null : _editor?.Text;

    void ITreeDataGridView.CloseEditor()
    {
        if (_editor is not { } editor)
        {
            return;
        }

        bool focused = editor.ContainsFocus;
        editor.Leave -= OnEditorLeave;
        _editor = null;
        _error = null;
        if (focused && CanFocus)
        {
            Focus();
        }

        Controls.Remove(editor);
        editor.Dispose();
        _stale.Add(_edited.Row);
        _measured.Remove(_edited.Row);
        InvalidateLayout();
    }

    void ITreeDataGridView.ShowEditorError(string message)
    {
        _error = message;
        if (_editor is not null)
        {
            _editor.AccessibleDescription = message;
        }

        Invalidate();
    }

    private void OnEditorLeave(object? sender, EventArgs e)
    {
        if (_editor is not null)
        {
            _controller.EndEdit(cancel: false);
        }
    }

    private void PlaceEditor()
    {
        if (_editor is null || _controller.ViewColumn(_edited.Column) is not TreeDataGridColumn column || _edited.Row.Index < 0)
        {
            return;
        }

        if (_editor is TextBox box && _edited.Column.Kind != TreeDataGridColumnKind.Template)
        {
            int height = RowBounds(_edited.Row.Index).Height;
            int above = box.Multiline ? 4 : Math.Max(1, (height - 2 - box.PreferredHeight) / 2 - 1);
            PlaceControl(box, _edited.Row, column, new Padding(CellPadding, above, CellPadding, box.Multiline ? 3 : 0), keepsSize: false);
        }
        else
        {
            PlaceControl(_editor, _edited.Row, column, ((TreeDataGridTemplateColumn)column).CellEditingTemplate?.Padding ?? default, keepsSize: false);
        }

        // It covers what shows the value otherwise.
        if (_cells.TryGetValue((_edited.Row, column), out Control? shown))
        {
            shown.Visible = false;
        }
    }

    /// <summary>What is wrong with the text in the editor, below it.</summary>
    private void PaintError(Graphics g)
    {
        if (_editor is null || _controller.ViewColumn(_edited.Column) is not TreeDataGridColumn column || _edited.Row.Index < 0)
        {
            return;
        }

        Rectangle cell = ContentOf(_edited.Row, column, ColumnBounds(column, TopOf(_edited.Row.Index), RowBounds(_edited.Row.Index).Height));
        System.Drawing.Drawing2D.GraphicsState state = g.Save();
        g.IntersectClip(((ITreeDataGridViewColumn)column).IsFrozen ? _body : ScrolledPart(_body.Y, _body.Height));
        Color error = VisualPaint.Mix(Color.Red, NTTheme.Resolve(ForeColor), 0.75);
        if (_edited.Column.Kind != TreeDataGridColumnKind.Template)
        {
            g.FillRectangle(NTThemeBrushes.Brush(NTTheme.Resolve(_editor.BackColor)), cell);
            VisualPaint.StrokeRound(g, _error is null ? NTTheme.Accent : error, new RectangleF(cell.X + 1, cell.Y + 0.5f, cell.Width - 2.5f, cell.Height - 2), 2, 1.5f);
        }

        g.Restore(state);
        if (_error is null)
        {
            return;
        }

        Size size = VisualPaint.MeasureWrapped(_error, Font, Math.Max(120, Math.Min(320, _body.Width - 20)));
        Rectangle bubble = new(Math.Clamp(cell.X, _body.X, Math.Max(_body.X, _body.Right - size.Width - 14)), cell.Bottom + 1, size.Width + 14, size.Height + 8);
        if (bubble.Bottom > _body.Bottom)
        {
            bubble.Y = cell.Y - bubble.Height - 1;
        }

        Color back = NTTheme.Resolve(BackColor);
        VisualPaint.FillRound(g, VisualPaint.Mix(error, back, 0.15), bubble, 3);
        VisualPaint.StrokeRound(g, error, bubble, 3);
        TextRenderer.DrawText(g, _error, Font, Rectangle.Inflate(bubble, -7, -4), error, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | (IsRtl ? TextFormatFlags.RightToLeft | TextFormatFlags.Right : 0));
    }

    /// <summary>Enter, Escape and Tab belong to the editor, before a button of the form gets them.</summary>
    protected override bool ProcessDialogKey(Keys keyData)
    {
        if (_editor is { ContainsFocus: true } && _controller.EditorKey(KeyOf(keyData & Keys.KeyCode, false), Modifiers(keyData & Keys.Modifiers)))
        {
            Invalidate();
            return true;
        }

        return base.ProcessDialogKey(keyData);
    }
}
