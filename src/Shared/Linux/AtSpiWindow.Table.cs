// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Linux.DBus;
using static System.Windows.Forms.Platform.Linux.AtSpiApplication;

namespace System.Windows.Forms.Platform.Linux;

// The org.a11y.atspi.Table interface of the tables (a DataGridView, a month of a MonthCalendar, the property grid's
// view) and org.a11y.atspi.TableCell of their cells, from PlatformAccessibilityTable: Orca reads a cell with its row,
// column and headers, and moves by row and column.
internal sealed partial class AtSpiWindow
{
    internal const string ITable = "org.a11y.atspi.Table";
    internal const string ITableCell = "org.a11y.atspi.TableCell";

    private bool WriteTableProperty(string @interface, string name, PlatformAccessibleNode node, DBusWriter w)
    {
        switch (@interface, name)
        {
            case (ITable, "NRows"):
                w.WriteVariantInt32(Math.Max(0, node.TableSize.Rows));
                return true;
            case (ITable, "NColumns"):
                w.WriteVariantInt32(Math.Max(0, node.TableSize.Columns));
                return true;
            case (ITable, "Caption"):
            case (ITable, "Summary"):
                (string bus, string path) none = _app.NullReference;
                w.WriteVariant("(so)", x => x.WriteObjectReference(none.bus, none.path));
                return true;
            case (ITable, "NSelectedRows"):
                w.WriteVariantInt32(SelectedRows(node).Count);
                return true;
            case (ITable, "NSelectedColumns"):
                w.WriteVariantInt32(node.SelectedColumns.Count);
                return true;
            case (ITableCell, "ColumnSpan"):
                w.WriteVariantInt32(node.CellSpan.ColumnSpan);
                return true;
            case (ITableCell, "RowSpan"):
                w.WriteVariantInt32(node.CellSpan.RowSpan);
                return true;
            case (ITableCell, "Position"):
                w.WriteVariant("(ii)", x =>
                {
                    x.BeginStruct();
                    x.WriteInt32(node.CellPosition.Row);
                    x.WriteInt32(node.CellPosition.Column);
                });
                return true;
            case (ITableCell, "Table"):
                (string bus, string path) table = Ref(PlatformAccessibilityTable.ContainingTable(node));
                w.WriteVariant("(so)", x => x.WriteObjectReference(table.bus, table.path));
                return true;
            default:
                return false;
        }
    }

    // The selected rows: those of the table (all its rows, realized or not), else the selected rows of the snapshot.
    private static IReadOnlyList<int> SelectedRows(PlatformAccessibleNode table)
    {
        if (table.SelectedRows.Count > 0 || table.TableSelectionModes != PlatformTableSelectionModes.None)
        {
            return table.SelectedRows;
        }

        List<int> rows = [];
        foreach (PlatformAccessibleNode row in PlatformAccessibilityTable.GetRows(table))
        {
            if (row.IsSelected)
            {
                rows.Add(PlatformAccessibilityTable.RowIndex(row));
            }
        }

        return rows;
    }

    private DBusMessage ReplyReferences(DBusMessage call, IEnumerable<PlatformAccessibleNode> nodes)
        => Reply(call, "a(so)", w =>
        {
            DBusWriter.ArrayStart array = w.BeginArray(8);
            foreach (PlatformAccessibleNode node in nodes)
            {
                w.WriteObjectReference(_app.BusName, PathOf(node));
            }

            w.EndArray(array);
        });

    private DBusMessage? HandleTable(DBusMessage call, DBusReader args, PlatformAccessibleNode node)
    {
        int columns = Math.Max(1, node.TableSize.Columns);
        switch (call.Member)
        {
            case "GetAccessibleAt":
            {
                int row = args.ReadInt32();
                int column = args.ReadInt32();

                // A cell of a row that is not in the snapshot (a large grid) is realized: its row scrolls into view.
                return _app.ReplyReference(call, Ref(PlatformAccessibilityTable.GetCell(node, row, column) ?? Tree?.RealizeCell(node.Id, row, column)));
            }

            case "GetIndexAt":
            {
                int row = args.ReadInt32();
                int column = args.ReadInt32();
                return Reply(call, "i", w => w.WriteInt32(row < 0 || column < 0 ? -1 : row * columns + column));
            }

            case "GetRowAtIndex":
            {
                int index = args.ReadInt32();
                return Reply(call, "i", w => w.WriteInt32(index < 0 ? -1 : index / columns));
            }

            case "GetColumnAtIndex":
            {
                int index = args.ReadInt32();
                return Reply(call, "i", w => w.WriteInt32(index < 0 ? -1 : index % columns));
            }

            case "GetRowDescription":
            {
                int row = args.ReadInt32();
                string? name = PlatformAccessibilityTable.GetRowHeaders(node).FirstOrDefault(h => h.CellPosition.Row == row)?.Name;
                return Reply(call, "s", w => w.WriteString(name ?? string.Empty));
            }

            case "GetColumnDescription":
            {
                int column = args.ReadInt32();
                string? name = PlatformAccessibilityTable.GetColumnHeaders(node).FirstOrDefault(h => h.CellPosition.Column == column)?.Name;
                return Reply(call, "s", w => w.WriteString(name ?? string.Empty));
            }

            case "GetRowExtentAt":
            case "GetColumnExtentAt":
            {
                int row = args.ReadInt32();
                int column = args.ReadInt32();
                (int rowSpan, int columnSpan) = PlatformAccessibilityTable.GetCell(node, row, column)?.CellSpan ?? (1, 1);
                int extent = call.Member == "GetRowExtentAt" ? rowSpan : columnSpan;
                return Reply(call, "i", w => w.WriteInt32(extent));
            }
            case "GetRowHeader":
            {
                int row = args.ReadInt32();
                return _app.ReplyReference(call, Ref(PlatformAccessibilityTable.GetRowHeaders(node).FirstOrDefault(h => h.CellPosition.Row == row)));
            }

            case "GetColumnHeader":
            {
                int column = args.ReadInt32();
                return _app.ReplyReference(call, Ref(PlatformAccessibilityTable.GetColumnHeaders(node).FirstOrDefault(h => h.CellPosition.Column == column)));
            }

            case "GetSelectedRows":
                return Reply(call, "ai", w =>
                {
                    DBusWriter.ArrayStart array = w.BeginArray(4);
                    foreach (int row in SelectedRows(node))
                    {
                        w.WriteInt32(row);
                    }

                    w.EndArray(array);
                });
            case "GetSelectedColumns":
                return Reply(call, "ai", w =>
                {
                    DBusWriter.ArrayStart array = w.BeginArray(4);
                    foreach (int column in node.SelectedColumns)
                    {
                        w.WriteInt32(column);
                    }

                    w.EndArray(array);
                });
            case "IsRowSelected":
            {
                int row = args.ReadInt32();
                return Reply(call, "b", w => w.WriteBoolean(SelectedRows(node).Contains(row)));
            }

            case "IsColumnSelected":
            {
                int column = args.ReadInt32();
                return Reply(call, "b", w => w.WriteBoolean(node.SelectedColumns.Contains(column)));
            }
            case "IsSelected":
            {
                int row = args.ReadInt32();
                int column = args.ReadInt32();
                bool selected = SelectedRows(node).Contains(row) || node.SelectedColumns.Contains(column)
                    || PlatformAccessibilityTable.GetCell(node, row, column)?.IsSelected == true;
                return Reply(call, "b", w => w.WriteBoolean(selected));
            }

            case "AddRowSelection":
            case "AddColumnSelection":
            case "RemoveRowSelection":
            case "RemoveColumnSelection":
            {
                // Whole rows and columns, as the table allows (Orca's "select row"; multiple selection adds).
                int index = args.ReadInt32();
                PlatformSelectionChange change = call.Member.StartsWith("Remove", StringComparison.Ordinal)
                    ? PlatformSelectionChange.Remove
                    : (node.TableSelectionModes & PlatformTableSelectionModes.Multiple) != 0 ? PlatformSelectionChange.Add : PlatformSelectionChange.Replace;
                bool done = Tree is { } tree && (call.Member.EndsWith("RowSelection", StringComparison.Ordinal)
                    ? tree.SelectTableRow(node.Id, index, change)
                    : tree.SelectTableColumn(node.Id, index, change));
                return Reply(call, "b", w => w.WriteBoolean(done));
            }
            case "GetRowColumnExtentsAtIndex":
            {
                int index = args.ReadInt32();
                return Reply(call, "biiiib", w =>
                {
                    w.WriteBoolean(index >= 0);
                    w.WriteInt32(index < 0 ? -1 : index / columns);
                    w.WriteInt32(index < 0 ? -1 : index % columns);
                    (int rowSpan, int columnSpan) = index < 0 ? (1, 1) : PlatformAccessibilityTable.GetCell(node, index / columns, index % columns)?.CellSpan ?? (1, 1);
                    w.WriteInt32(rowSpan);
                    w.WriteInt32(columnSpan);
                    w.WriteBoolean(index >= 0 && PlatformAccessibilityTable.GetCell(node, index / columns, index % columns)?.IsSelected == true);
                });
            }

            default:
                return null;
        }
    }

    private DBusMessage? HandleTableCell(DBusMessage call, DBusReader args, PlatformAccessibleNode node)
    {
        switch (call.Member)
        {
            case "GetColumnHeaderCells":
                return ReplyReferences(call, PlatformAccessibilityTable.GetColumnHeader(node) is { } column ? [column] : []);
            case "GetRowHeaderCells":
                return ReplyReferences(call, PlatformAccessibilityTable.GetRowHeader(node) is { } row ? [row] : []);
            case "GetRowColumnSpan":
                return Reply(call, "iiii", w =>
                {
                    w.WriteInt32(node.CellPosition.Row);
                    w.WriteInt32(node.CellPosition.Column);
                    w.WriteInt32(node.CellSpan.RowSpan);
                    w.WriteInt32(node.CellSpan.ColumnSpan);
                });
            default:
                return null;
        }
    }
}
