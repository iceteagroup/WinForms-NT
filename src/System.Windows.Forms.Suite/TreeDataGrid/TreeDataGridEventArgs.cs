// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;

namespace System.Windows.Forms.Suite;

/// <summary>A cell is about to be drawn, measured or read to someone.</summary>
public class TreeDataGridCellFormattingEventArgs : TreeDataGridRowEventArgs
{
    internal TreeDataGridCellFormattingEventArgs(TreeDataGridRow row, TreeDataGridColumn column, string text) : base(row) => (Column, Text) = (column, text);

    /// <summary>The column.</summary>
    public TreeDataGridColumn Column { get; }

    /// <summary>The value in the item.</summary>
    public object? Value => Column.Definition.GetValue(Row);

    /// <summary>The text.</summary>
    public string Text { get; set; }

    /// <summary>The color of the text, empty for the usual one.</summary>
    public Color ForeColor { get; set; }

    /// <summary>The background, empty for the usual one. A selected cell mixes it with the color of the selection.</summary>
    public Color BackColor { get; set; }

    /// <summary>The font, null for the usual one.</summary>
    public Font? Font { get; set; }

    /// <summary>A picture before the text, null for none.</summary>
    public Image? Image { get; set; }
}

/// <summary>A cell is drawn.</summary>
public class TreeDataGridCellPaintingEventArgs : HandledEventArgs
{
    internal TreeDataGridCellPaintingEventArgs(Graphics graphics, TreeDataGridRow row, TreeDataGridColumn column, Rectangle bounds, Rectangle content, bool selected, Color foreColor)
        => (Graphics, Row, Column, Bounds, ContentBounds, IsSelected, ForeColor) = (graphics, row, column, bounds, content, selected, foreColor);

    /// <summary>What to draw on. The background is drawn already.</summary>
    public Graphics Graphics { get; }

    /// <summary>The row.</summary>
    public TreeDataGridRow Row { get; }

    /// <summary>The item that the row shows.</summary>
    public object Item => Row.Item;

    /// <summary>The column.</summary>
    public TreeDataGridColumn Column { get; }

    /// <summary>The whole cell.</summary>
    public Rectangle Bounds { get; }

    /// <summary>Where the text would be: without the arrow of the hierarchy, which is drawn already.</summary>
    public Rectangle ContentBounds { get; }

    /// <summary>Whether the cell is selected, alone or with its row.</summary>
    public bool IsSelected { get; }

    /// <summary>The color that the text would have.</summary>
    public Color ForeColor { get; }
}

/// <summary>A header is drawn.</summary>
public class TreeDataGridHeaderPaintingEventArgs : HandledEventArgs
{
    internal TreeDataGridHeaderPaintingEventArgs(Graphics graphics, TreeDataGridColumn column, Rectangle bounds, ListSortDirection? direction, Color foreColor)
        => (Graphics, Column, Bounds, SortDirection, ForeColor) = (graphics, column, bounds, direction, foreColor);

    /// <summary>What to draw on. The background is drawn already.</summary>
    public Graphics Graphics { get; }

    /// <summary>The column.</summary>
    public TreeDataGridColumn Column { get; }

    /// <summary>The whole header.</summary>
    public Rectangle Bounds { get; }

    /// <summary>The direction in which the rows are ordered by the column, null when they aren't.</summary>
    public ListSortDirection? SortDirection { get; }

    /// <summary>The color that the text would have.</summary>
    public Color ForeColor { get; }
}

/// <summary>The control of a template column begins or ends to show a cell.</summary>
public class TreeDataGridCellControlEventArgs : TreeDataGridRowEventArgs
{
    internal TreeDataGridCellControlEventArgs(TreeDataGridRow row, TreeDataGridColumn column, Control control) : base(row) => (Column, Control) = (column, control);

    /// <summary>The column.</summary>
    public TreeDataGridColumn Column { get; }

    /// <summary>The control.</summary>
    public Control Control { get; }
}

/// <summary>What is at a point of a <see cref="TreeDataGrid"/>.</summary>
public enum TreeDataGridHitTestArea
{
    /// <summary>Nothing.</summary>
    None,

    /// <summary>The header of a column.</summary>
    Header,

    /// <summary>The edge of a header, with which the width of the column is changed.</summary>
    ColumnResizeGrip,

    /// <summary>A row, beside its cells.</summary>
    Row,

    /// <summary>A cell.</summary>
    Cell,

    /// <summary>The arrow that opens and closes a row.</summary>
    Expander,

    /// <summary>The box of a check box column.</summary>
    CheckBox,
}

/// <summary>What is at a point of a <see cref="TreeDataGrid"/>.</summary>
/// <param name="Area">The part.</param>
/// <param name="Row">The row, null for a header or nothing.</param>
/// <param name="Column">The column, null beside all.</param>
public readonly record struct TreeDataGridHitTestInfo(TreeDataGridHitTestArea Area, TreeDataGridRow? Row, TreeDataGridColumn? Column);
