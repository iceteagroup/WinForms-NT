// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Suite;

/// <summary>
///  The list of Ctrl+Tab: the panes, the one used last first. It stays while Ctrl is held; the arrow keys and the mouse
///  work too, Escape goes back.
/// </summary>
internal sealed class DockNavigator : Control
{
    private const int RowHeight = 26;
    private const int ColumnWidth = 230;
    private const int HeaderHeight = 30;
    private readonly DockWorkspace _workspace;
    private readonly DockPane? _before;
    private readonly List<DockPane>[] _columns;
    private int _column;
    private int _row;
    private bool _ended;

    internal DockNavigator(DockWorkspace workspace)
    {
        _workspace = workspace;
        _before = workspace.ActivePane;
        SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        IReadOnlyList<DockPane> panes = workspace.RecentPanes;
        _columns = [[.. panes.Where(p => !IsDocument(p))], [.. panes.Where(IsDocument)]];
        _column = _before is { } active && !IsDocument(active) ? 0 : 1;
        if (_columns[_column].Count == 0)
        {
            _column = 1 - _column;
        }

        Font = workspace.Font;
        AccessibleName = SuiteText.Get("Dock_Panes");
        AccessibleRole = AccessibleRole.List;
        Fit();
    }

    private static bool IsDocument(DockPane pane) => pane.Kind == DockPaneKind.Document || pane.Group is { IsDocuments: true };

    private int VisibleRows => Math.Max(1, (Height - HeaderHeight - 8) / RowHeight);

    internal DockPane? Selected => _row >= 0 && _row < _columns[_column].Count ? _columns[_column][_row] : null;

    private void Fit()
    {
        Rectangle area = _workspace.ClientRectangle;
        int columns = _columns.Count(c => c.Count > 0);
        int rows = Math.Max(1, Math.Max(_columns[0].Count, _columns[1].Count));
        Size = new Size(Math.Min(columns * ColumnWidth + 16, Math.Max(80, area.Width)), Math.Min(HeaderHeight + rows * RowHeight + 8, Math.Max(80, area.Height - 20)));
        Location = new Point((area.Width - Width) / 2, (area.Height - Height) / 2);
    }

    internal void Step(bool forward)
    {
        // One list after the other, round and round.
        int count = _columns[0].Count + _columns[1].Count;
        List<DockPane> current = _columns[_column];
        _row += forward ? 1 : -1;
        if (_row >= 0 && _row < current.Count)
        {
            Changed();
            return;
        }

        if (count > current.Count)
        {
            _column = 1 - _column;
        }

        _row = forward ? 0 : _columns[_column].Count - 1;
        Changed();
    }

    private void Changed()
    {
        Invalidate();
        if (Selected is { } pane)
        {
            AccessibilityObject.RaiseAutomationNotification(Automation.AutomationNotificationKind.Other, Automation.AutomationNotificationProcessing.MostRecent, pane.Text);
        }
    }

    protected override bool IsInputKey(Keys keyData) => true;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        e.Handled = true;
        switch (e.KeyCode)
        {
            case Keys.Down:
                Step(forward: true);
                break;
            case Keys.Up:
                Step(forward: false);
                break;
            case Keys.Left or Keys.Right when _columns[1 - _column].Count > 0:
                _column = 1 - _column;
                _row = Math.Min(_row, _columns[_column].Count - 1);
                Changed();
                break;
            case Keys.Home:
                _row = 0;
                Changed();
                break;
            case Keys.End:
                _row = _columns[_column].Count - 1;
                Changed();
                break;
            case Keys.Enter or Keys.Space:
                End(Selected);
                break;
            case Keys.Escape:
                End(_before);
                break;
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.KeyCode is Keys.ControlKey or Keys.LControlKey or Keys.RControlKey)
        {
            End(Selected);
        }
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        End(null);
    }

    private int First(int column) => column == _column ? Math.Max(0, _row - VisibleRows + 1) : 0;

    private (int Column, int Row) At(Point p)
    {
        int x = 8;
        for (int c = 0; c < 2; c++)
        {
            if (_columns[c].Count == 0)
            {
                continue;
            }

            if (p.X >= x && p.X < x + ColumnWidth && p.Y >= HeaderHeight && p.Y < HeaderHeight + VisibleRows * RowHeight)
            {
                int row = First(c) + (p.Y - HeaderHeight) / RowHeight;
                return row < _columns[c].Count ? (c, row) : (-1, -1);
            }

            x += ColumnWidth;
        }

        return (-1, -1);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        (int column, int row) = At(Mirror(e.Location));
        if (column >= 0)
        {
            End(_columns[column][row]);
        }
    }

    private bool Rtl => RightToLeft == RightToLeft.Yes;

    private Point Mirror(Point p) => Rtl ? new Point(Width - 1 - p.X, p.Y) : p;

    private void End(DockPane? pane)
    {
        if (_ended)
        {
            return;
        }

        _ended = true;
        _workspace.CloseNavigator();
        if (pane is not null && pane.Workspace == _workspace)
        {
            _workspace.Activate(pane);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.FillRectangle(NTThemeBrushes.Brush(DockColors.Content), ClientRectangle);
        g.DrawRectangle(NTThemeBrushes.Pen(DockColors.Border), 0, 0, Width - 1, Height - 1);
        int x = 8;
        for (int c = 0; c < 2; c++)
        {
            List<DockPane> panes = _columns[c];
            if (panes.Count == 0)
            {
                continue;
            }

            Rectangle Place(int left, int top, int width, int height) => new(Rtl ? Width - left - width : left, top, width, height);
            HorizontalAlignment align = Rtl ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            VisualPaint.Text(g, SuiteText.Get(c == 0 ? "Dock_Tools" : "Dock_Documents"), Font, Place(x + 8, 4, ColumnWidth - 16, HeaderHeight - 4), DockColors.DimText, align, Rtl);
            int first = First(c);
            for (int i = first; i < panes.Count && i < first + VisibleRows; i++)
            {
                DockPane pane = panes[i];
                int y = HeaderHeight + (i - first) * RowHeight;
                bool selected = c == _column && i == _row;
                Color text = DockColors.Text;
                if (selected)
                {
                    g.FillRectangle(NTThemeBrushes.Brush(NTTheme.Get(KnownColor.Highlight)), Place(x, y, ColumnWidth - 4, RowHeight));
                    text = NTTheme.Get(KnownColor.HighlightText);
                }

                int start = x + 8;
                if (pane.Image is { } image)
                {
                    g.DrawImage(image, Place(start, y + (RowHeight - 16) / 2, 16, 16));
                    start += 21;
                }

                VisualPaint.Text(g, pane.Text, Font, Place(start, y, x + ColumnWidth - 12 - start, RowHeight), text, align, Rtl);
            }

            x += ColumnWidth;
        }
    }
}
