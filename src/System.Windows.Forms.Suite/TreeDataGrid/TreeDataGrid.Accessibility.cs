// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Forms.Automation;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms.Suite;

// What a screen reader and an agent see: a table with a row of headers, and rows that can be opened.
public partial class TreeDataGrid : IAutomationActions, IAutomationData
{
    private readonly TreeDataGridAutomation _automation;
    private readonly ConditionalWeakTable<TreeDataGridRow, RowObject> _rowObjects = [];
    private HeadersObject? _headersObject;
    private (TreeDataGridRow?, TreeDataGridColumnDefinition?) _notified;

    /// <inheritdoc/>
    protected override AccessibleObject CreateAccessibilityInstance() => new GridObject(this);

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => _automation.GetActions();

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => _automation.Invoke(action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit) => _automation.GetData(offset, limit);

    private RowObject ObjectOf(TreeDataGridRow row) => _rowObjects.GetValue(row, r => new RowObject(this, r));

    /// <summary>Another row or cell has the keyboard.</summary>
    private void NotifyFocus()
    {
        (TreeDataGridRow?, TreeDataGridColumnDefinition?) now = (_controller.Current, SelectionUnit == TreeDataGridSelectionUnit.Cell ? _controller.CurrentColumn : null);
        if (Focused && IsHandleCreated && now != _notified && now.Item1 is { } row)
        {
            _notified = now;
            AccessibilityNotifyClients(AccessibleEvents.Focus, row.Index + (_headersVisible ? 1 : 0));
        }
    }

    private void NotifySelection()
    {
        if (IsHandleCreated)
        {
            AccessibilityNotifyClients(AccessibleEvents.Selection, Math.Max(0, (_controller.Current?.Index ?? 0) + (_headersVisible ? 1 : 0)));
        }
    }

    private sealed class GridObject(TreeDataGrid grid) : ControlAccessibleObject(grid)
    {
        public override AccessibleRole Role => grid.AccessibleRole != AccessibleRole.Default ? grid.AccessibleRole : AccessibleRole.Table;

        private int Headers => grid._headersVisible ? 1 : 0;

        public override int GetChildCount() => grid._source.Rows.Count + Headers;

        public override AccessibleObject? GetChild(int index)
        {
            if (index == 0 && Headers == 1)
            {
                return grid._headersObject ??= new HeadersObject(grid);
            }

            index -= Headers;
            return index >= 0 && index < grid._source.Rows.Count ? grid.ObjectOf(grid._source.Rows[index]) : null;
        }

        public override AccessibleObject? GetFocused()
        {
            if (grid._editor is { ContainsFocus: true } editor)
            {
                return editor.AccessibilityObject;
            }

            if (!grid.Focused || grid._controller.Current is not { } row)
            {
                return base.GetFocused();
            }

            RowObject found = grid.ObjectOf(row);
            return grid.SelectionUnit == TreeDataGridSelectionUnit.Cell ? found.GetChild(grid.VisibleColumns.FindIndex(c => c.Definition == grid._controller.CurrentColumn)) ?? found : found;
        }

        public override AccessibleObject? GetSelected() => grid.SelectedRows is [.., { Index: >= 0 } row] ? grid.ObjectOf(row) : null;

        public override AccessibleObject? HitTest(int x, int y)
        {
            TreeDataGridHitTestInfo hit = grid.HitTest(grid.PointToClient(new Point(x, y)));
            int column = hit.Column is null ? -1 : grid.VisibleColumns.IndexOf(hit.Column);
            return hit.Row is { } row ? grid.ObjectOf(row).GetChild(column) ?? grid.ObjectOf(row)
                : hit.Column is not null ? GetChild(0)?.GetChild(column) : base.HitTest(x, y);
        }

        public override AccessibleStates State => base.State | (grid.SelectionMode == TreeDataGridSelectionMode.Multiple ? AccessibleStates.MultiSelectable : 0);

        internal override (int Rows, int Columns) NTTableSize => (grid._source.Rows.Count, grid.VisibleColumns.Count);

        internal override PlatformTableSelectionModes NTTableSelectionModes => grid.SelectionMode switch
        {
            TreeDataGridSelectionMode.None => PlatformTableSelectionModes.None,
            TreeDataGridSelectionMode.Single => PlatformTableSelectionModes.Rows,
            _ => PlatformTableSelectionModes.Rows | PlatformTableSelectionModes.Multiple,
        };

        internal override (IReadOnlyList<int> Rows, IReadOnlyList<int> Columns)? NTTableSelection
            => ([.. grid.SelectedRows.Where(r => r.Index >= 0 && (r.Cells is null || r.Cells.Count == grid.VisibleColumns.Count)).Select(r => r.Index).Order()], []);

        internal override bool NTSelectTableRow(int row, PlatformSelectionChange change)
        {
            if (row < 0 || row >= grid._source.Rows.Count || grid.SelectionMode == TreeDataGridSelectionMode.None)
            {
                return false;
            }

            TreeDataGridRow target = grid._source.Rows[row];
            if (change == PlatformSelectionChange.Replace)
            {
                grid._source.SelectRows([target]);
            }
            else
            {
                target.IsSelected = change != PlatformSelectionChange.Remove;
            }

            return true;
        }

        internal override IEnumerable<int>? NTRealizedChildren
        {
            get
            {
                int count = grid._source.Rows.Count;
                if (count <= PlatformAccessibilityTree.VirtualizationThreshold)
                {
                    return null;
                }

                grid.EnsureLayout();
                return Enumerable.Range(0, Headers).Concat(NTRealizedRange(grid._firstRow, grid._lastRow, count, Headers));
            }
        }

        internal override bool NTRealizeCell(int row, int column)
        {
            if (row < 0 || row >= grid._source.Rows.Count)
            {
                return false;
            }

            grid.ScrollTo(grid._source.Rows[row], column >= 0 && column < grid.VisibleColumns.Count ? grid.VisibleColumns[column] : null);
            return true;
        }
    }

    private sealed class HeadersObject(TreeDataGrid grid) : NTItemAccessibleObject(grid)
    {
        private readonly ConditionalWeakTable<TreeDataGridColumn, HeaderObject> _headers = [];

        public override AccessibleRole Role => AccessibleRole.Row;

        public override string? Name { get => SuiteText.Get("Grid_Headers"); set { } }

        public override AccessibleStates State => AccessibleStates.ReadOnly;

        protected override Rectangle ClientBounds
        {
            get
            {
                grid.EnsureLayout();
                return grid.HeaderBounds;
            }
        }

        public override int GetChildCount() => grid.VisibleColumns.Count;

        public override AccessibleObject? GetChild(int index)
            => index >= 0 && index < grid.VisibleColumns.Count ? _headers.GetValue(grid.VisibleColumns[index], c => new HeaderObject(grid, c, this)) : null;
    }

    private sealed class HeaderObject(TreeDataGrid grid, TreeDataGridColumn column, HeadersObject parent) : NTItemAccessibleObject(grid)
    {
        public override AccessibleObject? Parent => parent;

        public override AccessibleRole Role => AccessibleRole.ColumnHeader;

        public override string? Name { get => column.Definition.HeaderText; set { } }

        public override string? Value
        {
            get => grid._controller.DirectionOf(column.Definition) switch
            {
                ListSortDirection.Ascending => SuiteText.Get("Grid_Ascending"),
                ListSortDirection.Descending => SuiteText.Get("Grid_Descending"),
                _ => null,
            };
            set { }
        }

        public override string? DefaultAction => grid.CanUserSortColumns && column.Definition.CanSort ? SuiteText.Get("Grid_Sort") : null;

        public override void DoDefaultAction() => grid._controller.ClickHeader(column.Definition, default);

        public override AccessibleStates State => AccessibleStates.None;

        protected override Rectangle ClientBounds => grid.GetHeaderBounds(column);

        internal override (int Row, int Column) NTCellPosition => (-1, grid.VisibleColumns.IndexOf(column));

        internal override bool NTScrollIntoView()
        {
            grid.ScrollTo(null, column);
            return true;
        }
    }

    private sealed class RowObject(TreeDataGrid grid, TreeDataGridRow row) : NTItemAccessibleObject(grid)
    {
        private readonly ConditionalWeakTable<TreeDataGridColumn, CellObject> _cells = [];

        public override AccessibleRole Role => AccessibleRole.Row;

        /// <summary>The first text, by which a row is recognized.</summary>
        public override string? Name
        {
            get => grid.VisibleColumns.FirstOrDefault(c => c is TreeDataGridTextColumn) is { } first ? grid.Format(row, first).Text
                : grid.VisibleColumns.FirstOrDefault(c => c.Definition.TextSearchSelector is not null)?.Definition.TextSearchSelector!(row.Item) ?? row.Item.ToString();
            set { }
        }

        public override string? Value { get => grid._source.IsHierarchical ? SuiteText.Format("Grid_Level", row.Level + 1) : null; set { } }

        protected override Rectangle ClientBounds => grid.GetRowBounds(row);

        public override AccessibleStates State
        {
            get
            {
                if (row.Index < 0)
                {
                    return AccessibleStates.Unavailable | AccessibleStates.Offscreen;
                }

                AccessibleStates states = BaseStates(row.IsSelected, grid._controller.Current == row && grid.SelectionUnit == TreeDataGridSelectionUnit.Row);
                if (row.HasChildren)
                {
                    states |= row.ShowsChildren ? AccessibleStates.Expanded : AccessibleStates.Collapsed;
                }

                if (grid.SelectionMode == TreeDataGridSelectionMode.Multiple)
                {
                    states |= AccessibleStates.MultiSelectable;
                }

                return grid.GetRowBounds(row).IsEmpty ? states | AccessibleStates.Offscreen : states;
            }
        }

        public override string? DefaultAction => !row.HasChildren ? null : row.ShowsChildren ? SuiteText.Get("Grid_Collapse") : SuiteText.Get("Grid_Expand");

        public override void DoDefaultAction() => grid._controller.Toggle(row);

        public override int GetChildCount() => grid.VisibleColumns.Count;

        public override AccessibleObject? GetChild(int index)
            => index >= 0 && index < grid.VisibleColumns.Count ? _cells.GetValue(grid.VisibleColumns[index], c => new CellObject(grid, row, c, this)) : null;

        public override void Select(AccessibleSelection flags)
        {
            if ((flags & AccessibleSelection.TakeFocus) != 0)
            {
                grid.Focus();
            }

            if ((flags & AccessibleSelection.RemoveSelection) != 0)
            {
                row.IsSelected = false;
            }
            else if ((flags & AccessibleSelection.AddSelection) != 0)
            {
                row.IsSelected = true;
            }
            else
            {
                grid._source.SelectRows([row]);
            }
        }

        internal override bool NTPerform(PlatformAccessibleAction action, string? text, double value)
        {
            switch (action)
            {
                case PlatformAccessibleAction.Expand when row.HasChildren:
                    return row.ShowsChildren || grid._controller.Toggle(row);
                case PlatformAccessibleAction.Collapse when row.HasChildren:
                    return !row.ShowsChildren || grid._controller.Toggle(row);
                default:
                    return base.NTPerform(action, text, value);
            }
        }

        internal override bool NTScrollIntoView() => grid.Show(row);

        internal override (int Index, int Count) NTItemPosition => (row.SourceIndex, row.Owner.Rows.Count);
    }

    private sealed class CellObject(TreeDataGrid grid, TreeDataGridRow row, TreeDataGridColumn column, RowObject parent) : NTItemAccessibleObject(grid)
    {
        private bool IsCheckBox => column is TreeDataGridCheckBoxColumn;

        private bool CanEdit => !grid.IsReadOnly && column.Definition.CanEdit(row.Item);

        public override AccessibleObject? Parent => parent;

        public override AccessibleRole Role => IsCheckBox ? AccessibleRole.CheckButton : column is TreeDataGridRowHeaderColumn ? AccessibleRole.RowHeader : AccessibleRole.Cell;

        public override string? Name { get => column.Definition.HeaderText; set { } }

        public override string? Value
        {
            get => IsCheckBox ? null : column is TreeDataGridTemplateColumn ? column.Definition.TextSearchSelector?.Invoke(row.Item) ?? (column.Definition.Accessor is null ? null : column.Definition.GetText(row)) : grid.Format(row, column).Text;
            set
            {
                if (CanEdit && column is TreeDataGridTextColumn)
                {
                    grid._controller.Write(new TreeDataGridCellInfo(row, column.Definition), value);
                }
            }
        }

        protected override Rectangle ClientBounds => grid.GetCellBounds(row, column);

        public override AccessibleStates State
        {
            get
            {
                AccessibleStates states = BaseStates(row.Index >= 0 && grid._source.IsCellSelected(row, column.Definition),
                    grid.SelectionUnit == TreeDataGridSelectionUnit.Cell && grid._controller.Current == row && grid._controller.CurrentColumn == column.Definition);
                if (IsCheckBox)
                {
                    states |= column.Definition.GetValue(row) switch { true => AccessibleStates.Checked, null => AccessibleStates.Mixed, _ => 0 };
                }

                if (!column.Definition.IsEnabledFor(row.Item))
                {
                    states |= AccessibleStates.Unavailable;
                }

                if (!CanEdit)
                {
                    states |= AccessibleStates.ReadOnly;
                }

                return grid.GetCellBounds(row, column).IsEmpty ? states | AccessibleStates.Offscreen : states;
            }
        }

        private Control? Content => grid._editor is { } editor && grid._edited == new TreeDataGridCellInfo(row, column.Definition) ? editor : grid._cells.GetValueOrDefault((row, column));

        public override int GetChildCount() => Content is null ? 0 : 1;

        public override AccessibleObject? GetChild(int index) => index == 0 ? Content?.AccessibilityObject : null;

        public override string? DefaultAction => CanEdit ? SuiteText.Get(IsCheckBox ? "Grid_Toggle" : "Grid_Edit") : null;

        public override void DoDefaultAction()
        {
            TreeDataGridCellInfo cell = new(row, column.Definition);
            if (IsCheckBox)
            {
                grid._controller.ToggleCheck(cell);
            }
            else if (CanEdit)
            {
                grid.Focus();
                grid._controller.BeginEdit(cell);
            }
        }

        public override void Select(AccessibleSelection flags)
        {
            if ((flags & AccessibleSelection.TakeFocus) != 0)
            {
                grid.Focus();
            }

            if (row.Index >= 0)
            {
                grid._source.UserSelect(row, column.Definition, toggle: (flags & AccessibleSelection.AddSelection) != 0 && !grid._source.IsCellSelected(row, column.Definition), extend: false);
            }
        }

        internal override (int Row, int Column) NTCellPosition => row.Index < 0 ? (-1, -1) : (row.Index, grid.VisibleColumns.IndexOf(column));

        internal override PlatformAccessibleActions NTGetActions(AccessibleRole role, AccessibleStates states, string? defaultAction)
            => base.NTGetActions(role, states, defaultAction) | (IsCheckBox && CanEdit ? PlatformAccessibleActions.Toggle : 0);

        internal override bool NTPerform(PlatformAccessibleAction action, string? text, double value)
        {
            if (action == PlatformAccessibleAction.Toggle && IsCheckBox)
            {
                return grid._controller.ToggleCheck(new TreeDataGridCellInfo(row, column.Definition));
            }

            return base.NTPerform(action, text, value);
        }

        internal override bool NTScrollIntoView()
        {
            bool shows = grid.Show(row);
            grid.ScrollTo(null, column);
            return shows;
        }
    }
}
