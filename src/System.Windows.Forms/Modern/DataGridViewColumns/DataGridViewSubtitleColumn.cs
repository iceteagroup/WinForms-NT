// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// Represents a read-only column that shows the cell text with a second, smaller line read from the bound item.
/// </summary>
/// <example>
/// <code>
/// grid.Columns.Add(new DataGridViewSubtitleColumn { DataPropertyName = "Name", SubtitleMember = "Category" });
/// </code>
/// </example>
[ToolboxItem(true), DesignTimeVisible(false)]
public class DataGridViewSubtitleColumn : DataGridViewColumn, IGridVisualColumn
{
    private string subtitleMember = "";
    private Font subtitleFont;
    private bool monospace;

    /// <summary>Initializes a new subtitle column.</summary>
    public DataGridViewSubtitleColumn() : base(new DataGridViewSubtitleCell())
    {
        ReadOnly = true;
    }

    /// <summary>Gets or sets the template used to create new cells.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override DataGridViewCell CellTemplate
    {
        get => base.CellTemplate;
        set
        {
            if (value is not DataGridViewSubtitleCell)
                throw new InvalidCastException("A DataGridViewSubtitleCell template is required.");

            base.CellTemplate = value;
        }
    }

    /// <summary>Gets or sets the property path of the bound item shown on the second line.</summary>
    [DefaultValue(""), Category("Data"), Description("Property path of the bound item shown on the second line.")]
    public string SubtitleMember
    {
        get => subtitleMember;
        set
        {
            value ??= "";
            if (subtitleMember == value)
                return;

            subtitleMember = value;
            GridVisualData.Changed(this);
        }
    }

    /// <summary>Gets or sets the font of the second line; null uses the theme's detail font.</summary>
    [DefaultValue(null), Category("Appearance"), Description("Font of the second line; null uses the theme's detail font.")]
    public Font SubtitleFont
    {
        get => subtitleFont;
        set
        {
            if (subtitleFont == value)
                return;

            subtitleFont = value;
            GridVisualData.Changed(this);
        }
    }

    /// <summary>Gets or sets whether the main text uses a monospace font (codes, numbers).</summary>
    [DefaultValue(false), Category("Appearance"), Description("Whether the main text uses a monospace font.")]
    public bool Monospace
    {
        get => monospace;
        set
        {
            if (monospace == value)
                return;

            monospace = value;
            GridVisualData.Changed(this);
        }
    }

    /// <inheritdoc/>
    public override object Clone()
    {
        var clone = (DataGridViewSubtitleColumn)base.Clone();
        clone.SubtitleMember = SubtitleMember;
        clone.SubtitleFont = SubtitleFont;
        clone.Monospace = Monospace;
        return clone;
    }

    void IGridVisualColumn.Paint(GridVisualContext c)
    {
        Font font = Monospace ? VisualPaint.MonoFont(VisualPaint.Pixels(c.Font)) : c.Font;
        string subtitle = GridVisualData.Text(c.Member(SubtitleMember));
        GridVisualPaint.Stack(c, c.Bounds, c.Text, subtitle, font, SubtitleFont ?? GridVisualPaint.DetailFont, GridVisualPaint.Neutral);
    }

    string IGridVisualColumn.HitTest(GridVisualContext c, Point point) => null;

    bool IGridVisualColumn.Activate(DataGridViewVisualCell cell, int rowIndex, string role) => false;
}

/// <summary>The cell of a <see cref="DataGridViewSubtitleColumn"/>.</summary>
public class DataGridViewSubtitleCell : DataGridViewVisualCell
{
}
