using System.Runtime.CompilerServices;

namespace System.Windows.Forms.Markup;

/// <summary>
///  The size of a grid row or column (a <see cref="TableLayoutPanel"/> row or column style): <see cref="Auto"/>
///  (fits its content), <see cref="Star"/> or <see cref="Stars(double)"/> (a share of the space left) or a number of
///  pixels (an <see cref="int"/> or a <see cref="double"/> converts). With
///  <c>using static System.Windows.Forms.Markup.GridSize;</c>: <c>grid.Columns(Auto, Star, Stars(2), 120)</c>.
/// </summary>
public readonly record struct GridSize(GridSizeKind Kind, double Value)
{
    /// <summary>Fits the content of the row or column.</summary>
    public static GridSize Auto => new(GridSizeKind.Auto, 0);

    /// <summary>One share of the space left by the other rows or columns.</summary>
    public static GridSize Star => new(GridSizeKind.Star, 1);

    /// <summary><paramref name="weight"/> shares of the space left by the other rows or columns.</summary>
    public static GridSize Stars(double weight) => new(GridSizeKind.Star, weight);

    /// <summary>A fixed size, in pixels at 96 DPI.</summary>
    public static GridSize Pixels(double pixels) => new(GridSizeKind.Pixels, pixels);

    /// <summary>A fixed size, in pixels at 96 DPI.</summary>
    public static implicit operator GridSize(int pixels) => Pixels(pixels);

    /// <summary>A fixed size, in pixels at 96 DPI.</summary>
    public static implicit operator GridSize(double pixels) => Pixels(pixels);

    /// <summary>The <see cref="TableLayoutPanel"/> style of a row.</summary>
    public RowStyle ToRowStyle() => Kind switch
    {
        GridSizeKind.Auto => new RowStyle(SizeType.AutoSize),
        GridSizeKind.Star => new RowStyle(SizeType.Percent, (float)Value),
        _ => new RowStyle(SizeType.Absolute, (float)Value),
    };

    /// <summary>The <see cref="TableLayoutPanel"/> style of a column.</summary>
    public ColumnStyle ToColumnStyle() => Kind switch
    {
        GridSizeKind.Auto => new ColumnStyle(SizeType.AutoSize),
        GridSizeKind.Star => new ColumnStyle(SizeType.Percent, (float)Value),
        _ => new ColumnStyle(SizeType.Absolute, (float)Value),
    };
}

/// <summary>How a <see cref="GridSize"/> sizes a row or column.</summary>
public enum GridSizeKind
{
    /// <summary>Fits the content.</summary>
    Auto,

    /// <summary>A share of the space left.</summary>
    Star,

    /// <summary>A fixed number of pixels.</summary>
    Pixels,
}

public static partial class MarkupExtensions
{
    /// <summary>Defines the rows of the grid: one per size (<see cref="TableLayoutPanel.RowCount"/>, <see cref="TableLayoutPanel.RowStyles"/>).</summary>
    public static T Rows<T>(this T grid, params GridSize[] rows) where T : TableLayoutPanel
    {
        grid.RowStyles.Clear();
        foreach (GridSize row in rows)
            grid.RowStyles.Add(row.ToRowStyle());
        grid.RowCount = rows.Length;
        return grid;
    }

    /// <summary>Defines the columns of the grid: one per size (<see cref="TableLayoutPanel.ColumnCount"/>, <see cref="TableLayoutPanel.ColumnStyles"/>).</summary>
    public static T Columns<T>(this T grid, params GridSize[] columns) where T : TableLayoutPanel
    {
        grid.ColumnStyles.Clear();
        foreach (GridSize column in columns)
            grid.ColumnStyles.Add(column.ToColumnStyle());
        grid.ColumnCount = columns.Length;
        return grid;
    }

    // ---- Cells --------------------------------------------------------------------------------------------------
    //
    // A cell is set before the control is in a TableLayoutPanel (markup builds children first): it is kept with the
    // control and applied whenever its parent becomes a TableLayoutPanel.

    private sealed class CellPlacement
    {
        public int? Row, Column, RowSpan, ColumnSpan;
    }

    private static readonly ConditionalWeakTable<Control, CellPlacement> s_cells = new();

    private static T Place<T>(T control, Action<CellPlacement> set) where T : Control
    {
        if (!s_cells.TryGetValue(control, out CellPlacement? cell))
        {
            cell = new CellPlacement();
            s_cells.Add(control, cell);
            control.ParentChanged += static (sender, _) => ApplyCell((Control)sender!);
        }

        set(cell);
        ApplyCell(control);
        return control;
    }

    private static void ApplyCell(Control control)
    {
        if (control.Parent is not TableLayoutPanel grid || !s_cells.TryGetValue(control, out CellPlacement? cell))
            return;
        if (cell.Row is not null || cell.Column is not null)
        {
            TableLayoutPanelCellPosition position = grid.GetCellPosition(control);
            grid.SetCellPosition(control, new TableLayoutPanelCellPosition(cell.Column ?? position.Column, cell.Row ?? position.Row));
        }

        if (cell.RowSpan is { } rowSpan)
            grid.SetRowSpan(control, rowSpan);
        if (cell.ColumnSpan is { } columnSpan)
            grid.SetColumnSpan(control, columnSpan);
    }

    /// <summary>Puts the control in a row of its <see cref="TableLayoutPanel"/> (from 0).</summary>
    public static T Row<T>(this T control, int row) where T : Control => Place(control, c => c.Row = row);

    /// <summary>Puts the control in a row of its <see cref="TableLayoutPanel"/>, spanning <paramref name="span"/> rows.</summary>
    public static T Row<T>(this T control, int row, int span) where T : Control => Place(control, c => { c.Row = row; c.RowSpan = span; });

    /// <summary>Puts the control in a column of its <see cref="TableLayoutPanel"/> (from 0).</summary>
    public static T Column<T>(this T control, int column) where T : Control => Place(control, c => c.Column = column);

    /// <summary>Puts the control in a column of its <see cref="TableLayoutPanel"/>, spanning <paramref name="span"/> columns.</summary>
    public static T Column<T>(this T control, int column, int span) where T : Control => Place(control, c => { c.Column = column; c.ColumnSpan = span; });

    /// <summary>Makes the control span <paramref name="span"/> rows of its <see cref="TableLayoutPanel"/>.</summary>
    public static T RowSpan<T>(this T control, int span) where T : Control => Place(control, c => c.RowSpan = span);

    /// <summary>Makes the control span <paramref name="span"/> columns of its <see cref="TableLayoutPanel"/>.</summary>
    public static T ColumnSpan<T>(this T control, int span) where T : Control => Place(control, c => c.ColumnSpan = span);

    /// <summary>Puts the control in a cell of its <see cref="TableLayoutPanel"/>: row, then column (as in a grid's coordinates).</summary>
    public static T Cell<T>(this T control, int row, int column) where T : Control => Place(control, c => { c.Row = row; c.Column = column; });
}
