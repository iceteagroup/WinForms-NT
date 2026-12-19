// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform;

/// <summary>
///  The table semantics of a snapshot for the bridges (UI Automation's Grid and Table patterns, the table, row and cell
///  roles of macOS, Android's collection info, the row and column VoiceOver reads): a table is a node with a
///  <see cref="PlatformAccessibleNode.TableSize"/> (a DataGridView, a month of a MonthCalendar); its cells are the
///  descendants with a <see cref="PlatformAccessibleNode.CellPosition"/>; the column headers have the position
///  (-1, column), the row headers (row, -1).
/// </summary>
public static class PlatformAccessibilityTable
{
    private const int MaxDepth = 4;

    /// <summary>The table of a cell, header or row (the nearest ancestor that is a table), or <see langword="null"/>.</summary>
    public static PlatformAccessibleNode? ContainingTable(PlatformAccessibleNode node)
    {
        int depth = 0;
        for (PlatformAccessibleNode? parent = node.Parent; parent is not null && depth <= MaxDepth; parent = parent.Parent, depth++)
        {
            if (parent.IsTable)
            {
                return parent;
            }
        }

        return null;
    }

    /// <summary>The rows, cells and headers of a table, in tree order (cells and nested tables are not entered).</summary>
    public static IEnumerable<PlatformAccessibleNode> Descendants(PlatformAccessibleNode table)
    {
        Stack<(PlatformAccessibleNode Node, int Depth)> stack = new();
        for (int i = table.Children.Count - 1; i >= 0; i--)
        {
            stack.Push((table.Children[i], 1));
        }

        while (stack.Count > 0)
        {
            (PlatformAccessibleNode node, int depth) = stack.Pop();
            yield return node;
            if (depth < MaxDepth && !node.IsTable && !node.IsCell && !node.IsColumnHeader && !node.IsRowHeader)
            {
                for (int i = node.Children.Count - 1; i >= 0; i--)
                {
                    stack.Push((node.Children[i], depth + 1));
                }
            }
        }
    }

    /// <summary>The cell of a table at a row and a column, or <see langword="null"/> (not in the snapshot).</summary>
    public static PlatformAccessibleNode? GetCell(PlatformAccessibleNode table, int row, int column)
    {
        foreach (PlatformAccessibleNode node in Descendants(table))
        {
            if (node.IsCell && node.CellPosition.Row == row && node.CellPosition.Column == column)
            {
                return node;
            }
        }

        return null;
    }

    /// <summary>The column headers of a table, by column.</summary>
    public static List<PlatformAccessibleNode> GetColumnHeaders(PlatformAccessibleNode table)
    {
        List<PlatformAccessibleNode> headers = [];
        foreach (PlatformAccessibleNode node in Descendants(table))
        {
            if (node.IsColumnHeader)
            {
                headers.Add(node);
            }
        }

        headers.Sort((a, b) => a.CellPosition.Column.CompareTo(b.CellPosition.Column));
        return headers;
    }

    /// <summary>The row headers of a table, by row.</summary>
    public static List<PlatformAccessibleNode> GetRowHeaders(PlatformAccessibleNode table)
    {
        List<PlatformAccessibleNode> headers = [];
        foreach (PlatformAccessibleNode node in Descendants(table))
        {
            if (node.IsRowHeader)
            {
                headers.Add(node);
            }
        }

        headers.Sort((a, b) => a.CellPosition.Row.CompareTo(b.CellPosition.Row));
        return headers;
    }

    /// <summary>The rows of a table that hold cells, in order.</summary>
    public static List<PlatformAccessibleNode> GetRows(PlatformAccessibleNode table)
    {
        List<PlatformAccessibleNode> rows = [];
        foreach (PlatformAccessibleNode node in Descendants(table))
        {
            if (IsRow(node) && RowIndex(node) >= 0)
            {
                rows.Add(node);
            }
        }

        return rows;
    }

    /// <summary>
    ///  Whether a node is a row of a table: a row (a DataGridView row), or an item whose children are cells (an item of
    ///  a ListView in details view, whose sub-items are the cells).
    /// </summary>
    public static bool IsRow(PlatformAccessibleNode node)
        => !node.IsCell && (node.Role == AccessibleRole.Row || node.Role is AccessibleRole.ListItem && node.Children.Count > 0 && node.Children[0].IsCell);

    /// <summary>The row of a table at an index (its cells' row), or <see langword="null"/> when it is not in the snapshot.</summary>
    public static PlatformAccessibleNode? GetRow(PlatformAccessibleNode table, int row)
    {
        foreach (PlatformAccessibleNode node in Descendants(table))
        {
            if (IsRow(node) && RowIndex(node) == row)
            {
                return node;
            }
        }

        return null;
    }

    /// <summary>The index of a row: the row of its first cell or row header; -1 for a row without cells (the header row).</summary>
    public static int RowIndex(PlatformAccessibleNode row)
    {
        foreach (PlatformAccessibleNode child in row.Children)
        {
            if (child.IsCell || child.IsRowHeader)
            {
                return child.CellPosition.Row;
            }
        }

        return -1;
    }

    /// <summary>The column header of a cell, or <see langword="null"/>.</summary>
    public static PlatformAccessibleNode? GetColumnHeader(PlatformAccessibleNode cell)
    {
        if (cell.CellPosition.Column < 0 || ContainingTable(cell) is not { } table)
        {
            return null;
        }

        foreach (PlatformAccessibleNode node in Descendants(table))
        {
            if (node.IsColumnHeader && node.CellPosition.Column == cell.CellPosition.Column)
            {
                return node;
            }
        }

        return null;
    }

    /// <summary>The row header of a cell (a sibling in its row), or <see langword="null"/>.</summary>
    public static PlatformAccessibleNode? GetRowHeader(PlatformAccessibleNode cell)
    {
        if (cell.CellPosition.Row < 0 || cell.Parent is not { } row)
        {
            return null;
        }

        foreach (PlatformAccessibleNode sibling in row.Children)
        {
            if (sibling.IsRowHeader && sibling.CellPosition.Row == cell.CellPosition.Row)
            {
                return sibling;
            }
        }

        return null;
    }

    /// <summary>
    ///  The position of a cell or header in its table as VoiceOver on iOS reads it after the value ("row 2, Name"), or
    ///  <see langword="null"/> for the other nodes.
    /// </summary>
    public static string? DescribePosition(PlatformAccessibleNode node)
    {
        Globalization.CultureInfo culture = Globalization.CultureInfo.CurrentCulture;
        if (node.IsCell)
        {
            string column = GetColumnHeader(node) is { Name.Length: > 0 } header
                ? header.Name!
                : string.Format(culture, SR.NTAccColumnNumber, node.CellPosition.Column + 1);
            return string.Format(culture, SR.NTAccCellPosition, node.CellPosition.Row + 1, column);
        }

        if (node.IsColumnHeader)
        {
            return string.Format(culture, SR.NTAccColumnHeaderPosition, node.CellPosition.Column + 1);
        }

        return node.IsRowHeader ? string.Format(culture, SR.NTAccRowHeaderPosition, node.CellPosition.Row + 1) : null;
    }
}
