// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform;

/// <summary>What the rows and columns of a table can be selected as (<see cref="PlatformAccessibleNode.TableSelectionModes"/>).</summary>
[Flags]
public enum PlatformTableSelectionModes
{
    None = 0,

    /// <summary>Whole rows can be selected (a DataGridView in a row selection mode, a ListView in details view).</summary>
    Rows = 1 << 0,

    /// <summary>Whole columns can be selected (a DataGridView in a column selection mode).</summary>
    Columns = 1 << 1,

    /// <summary>Several rows, columns or cells can be selected at once.</summary>
    Multiple = 1 << 2,
}

/// <summary>How <see cref="PlatformAccessibilityTree.SelectTableRow"/> and <see cref="PlatformAccessibilityTree.SelectTableColumn"/> change the selection.</summary>
public enum PlatformSelectionChange
{
    /// <summary>The row or column becomes the selection.</summary>
    Replace,

    /// <summary>The row or column is added to the selection.</summary>
    Add,

    /// <summary>The row or column is removed from the selection.</summary>
    Remove,
}

// The table semantics beyond the shape (PlatformAccessibilityTable): spans, the selected rows and columns, the
// selection of whole rows and columns, and the realization of the rows of a virtualized table.
public sealed partial class PlatformAccessibleNode
{
    /// <summary>For a cell: the rows and columns it covers (1, 1 for a cell that is not merged).</summary>
    public (int RowSpan, int ColumnSpan) CellSpan { get; internal set; } = (1, 1);

    /// <summary>For a table: the indexes of its selected rows (in all the rows, realized or not).</summary>
    public IReadOnlyList<int> SelectedRows { get; internal set; } = [];

    /// <summary>For a table: the indexes of its selected columns.</summary>
    public IReadOnlyList<int> SelectedColumns { get; internal set; } = [];

    /// <summary>For a table: whether rows and columns can be selected as a whole, and several at once.</summary>
    public PlatformTableSelectionModes TableSelectionModes { get; internal set; }

    /// <summary>
    ///  Whether only some of the children of the node are in the snapshot (a large grid or list: the rows around the
    ///  view are; the others are realized on demand, <see cref="PlatformAccessibilityTree.RealizeCell"/>).
    /// </summary>
    public bool IsVirtualized { get; internal set; }
}

public sealed partial class PlatformAccessibilityTree
{
    /// <summary>
    ///  The number of rows from which a grid or a list exposes only the rows around its view (the others are realized
    ///  when an assistive technology asks for them), instead of building a node for each row.
    /// </summary>
    public static int VirtualizationThreshold { get; set; } = 200;

    /// <summary>The number of rows realized before and after the rows in view of a virtualized grid or list.</summary>
    public static int VirtualizationMargin { get; set; } = 30;

    // Called by Build for every node (UI thread).
    private static void FillTable(PlatformAccessibleNode node, AccessibleObject obj)
    {
        if (node.IsCell)
        {
            (int rows, int columns) = obj.NTCellSpan;
            node.CellSpan = (Math.Max(1, rows), Math.Max(1, columns));
        }

        if (node.IsTable)
        {
            node.TableSelectionModes = obj.NTTableSelectionModes;
            if (obj.NTTableSelection is { } selection)
            {
                node.SelectedRows = selection.Rows;
                node.SelectedColumns = selection.Columns;
            }
        }
    }

    /// <summary>
    ///  Selects (or adds to, or removes from the selection) a whole row of the table <paramref name="tableId"/>, on the
    ///  UI thread (queued from another thread), then builds a new snapshot. Returns whether the table supports it.
    /// </summary>
    public bool SelectTableRow(int tableId, int row, PlatformSelectionChange change)
        => RunOnTable(tableId, PlatformTableSelectionModes.Rows, obj => obj.NTSelectTableRow(row, change));

    /// <summary>Selects (adds, removes) a whole column of the table <paramref name="tableId"/> (see <see cref="SelectTableRow"/>).</summary>
    public bool SelectTableColumn(int tableId, int column, PlatformSelectionChange change)
        => RunOnTable(tableId, PlatformTableSelectionModes.Columns, obj => obj.NTSelectTableColumn(column, change));

    private bool RunOnTable(int tableId, PlatformTableSelectionModes mode, Func<AccessibleObject, bool> action)
    {
        PlatformAccessibleNode? table = Find(tableId);
        if (table is null || !table.IsTable || (table.TableSelectionModes & mode) == 0)
        {
            return false;
        }

        void Run()
        {
            if (_window.IsDisposed || _window.ModalBlocked)
            {
                return;
            }

            try
            {
                action(table.Object);
            }
            catch (Exception)
            {
            }
            finally
            {
                if (!_window.IsDisposed)
                {
                    MarkDirty(focus: true);
                    Refresh();
                }
            }
        }

        if (NTDispatcher.IsUIThread)
        {
            Run();
        }
        else
        {
            NTDispatcher.Post(Run);
        }

        return true;
    }

    /// <summary>
    ///  The first child of the container <paramref name="containerId"/> after the child <paramref name="startAfterId"/>
    ///  (0: from the first) that <paramref name="match"/> accepts, realized when it is not in the snapshot (scrolled
    ///  into view, then a new snapshot is built): UI Automation's ItemContainer pattern over all the rows of a large
    ///  grid or list. <paramref name="match"/> runs on the UI thread, on the accessible objects of the children.
    /// </summary>
    public PlatformAccessibleNode? FindItem(int containerId, int startAfterId, Func<AccessibleObject, bool> match)
    {
        PlatformAccessibleNode? container = Find(containerId);
        if (container is null)
        {
            return null;
        }

        AccessibleObject obj = container.Object;
        AccessibleObject? startAfter = startAfterId == 0 ? null : Find(startAfterId)?.Object;
        AccessibleObject? found = Invoke(() =>
        {
            if (_window.IsDisposed)
            {
                return null;
            }

            try
            {
                int count = obj.GetChildCount();
                int start = 0;
                if (startAfter is not null)
                {
                    for (int i = 0; i < count; i++)
                    {
                        if (Equals(obj.GetChild(i), startAfter))
                        {
                            start = i + 1;
                            break;
                        }
                    }
                }

                for (int i = start; i < count; i++)
                {
                    if (obj.GetChild(i) is { } child && match(child))
                    {
                        if (!_ids.ContainsKey(child))
                        {
                            child.NTScrollIntoView();
                            MarkDirty();
                            Refresh();
                        }

                        return child;
                    }
                }
            }
            catch (Exception)
            {
            }

            return null;
        }, null);

        if (found is null || _snapshot is not { } snapshot)
        {
            return null;
        }

        return _ids.TryGetValue(found, out int id) && snapshot.ById.TryGetValue(id, out PlatformAccessibleNode? node) ? node : null;
    }

    /// <summary>
    ///  The cell at a row and a column of a table, realized when it is not in the snapshot (a virtualized grid or list
    ///  scrolls the row into view, then a new snapshot is built): what an assistive technology gets when it asks a
    ///  table for a cell (UI Automation's GetItem, AT-SPI2's GetAccessibleAt, macOS's cell for a column and a row).
    ///  Waits for the UI thread from another thread (at most <see cref="UIThreadTimeout"/>). <paramref name="column"/>
    ///  -1 gives the row (the node of the row of a virtualized table).
    /// </summary>
    public PlatformAccessibleNode? RealizeCell(int tableId, int row, int column)
    {
        PlatformAccessibleNode? table = Find(tableId);
        if (table is null || !table.IsTable || row < 0 || row >= table.TableSize.Rows || column >= table.TableSize.Columns)
        {
            return null;
        }

        PlatformAccessibleNode? Lookup(PlatformAccessibleNode t)
            => column >= 0 ? PlatformAccessibilityTable.GetCell(t, row, column) : PlatformAccessibilityTable.GetRow(t, row);

        if (Lookup(table) is { } existing)
        {
            return existing;
        }

        AccessibleObject obj = table.Object;
        bool realized = Invoke(() =>
        {
            if (_window.IsDisposed)
            {
                return false;
            }

            bool done;
            try
            {
                done = obj.NTRealizeCell(row, Math.Max(0, column));
            }
            catch (Exception)
            {
                done = false;
            }

            if (done)
            {
                MarkDirty();
                Refresh();
            }

            return done;
        }, false);

        return realized && Find(tableId) is { } refreshed ? Lookup(refreshed) : null;
    }
}
