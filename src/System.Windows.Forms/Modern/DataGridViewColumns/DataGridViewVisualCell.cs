// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Drawing;

namespace System.Windows.Forms;

// The modern DataGridView columns of Wisej.NET 4.2 (Modern/DataGridViewColumns). In Wisej each column builds a data
// object that the wisej.web.datagrid.cellRenderer.NewControlsCell JavaScript renderer turns into HTML; here the cell
// paints the same layout with System.Drawing (Paint), hit-tests its parts (avatar, chip, close button, action
// buttons) and raises the column events on click or Enter/Space/Delete/Alt+Down, like the renderer's roles.

/// <summary>
/// The base class of the cells of the modern DataGridView columns (subtitle, chip, avatar, meter, sparkline and
/// actions). The owning column paints the cell and handles its interactive parts.
/// </summary>
public abstract class DataGridViewVisualCell : DataGridViewCell
{
    /// <summary>Gets the data type of the cell value: <see cref="object"/> unless the column sets one.</summary>
    public override Type ValueType => base.ValueType ?? typeof(object);

    /// <summary>The cells display text: the formatted value is a string.</summary>
    public override Type FormattedValueType => typeof(string);

    /// <summary>Visual cells are read-only: no editing control.</summary>
    public override Type EditType => null;

    internal IGridVisualColumn VisualColumn => OwningColumn as IGridVisualColumn;

    /// <inheritdoc/>
    protected override object GetFormattedValue(object value, int rowIndex, ref DataGridViewCellStyle cellStyle, TypeConverter valueTypeConverter, TypeConverter formattedValueTypeConverter, DataGridViewDataErrorContexts context)
    {
        if (value is null || value == DBNull.Value || (value is IEnumerable && value is not string))
            return "";

        if (!string.IsNullOrEmpty(cellStyle?.Format) && value is IFormattable formattable)
            return formattable.ToString(cellStyle.Format, cellStyle.FormatProvider ?? CultureInfo.CurrentCulture);

        return Convert.ToString(value, cellStyle?.FormatProvider ?? CultureInfo.CurrentCulture) ?? "";
    }

    /// <inheritdoc/>
    protected override void Paint(Graphics graphics, Rectangle clipBounds, Rectangle cellBounds, int rowIndex, DataGridViewElementStates cellState, object value, object formattedValue, string errorText, DataGridViewCellStyle cellStyle, DataGridViewAdvancedBorderStyle advancedBorderStyle, DataGridViewPaintParts paintParts)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        ArgumentNullException.ThrowIfNull(cellStyle);

        Rectangle borders = BorderWidths(advancedBorderStyle);
        Rectangle inner = new(cellBounds.X + borders.X, cellBounds.Y + borders.Y, cellBounds.Width - borders.X - borders.Width, cellBounds.Height - borders.Y - borders.Height);
        bool selected = (cellState & DataGridViewElementStates.Selected) != 0;

        if ((paintParts & DataGridViewPaintParts.Background) != 0)
        {
            Color back = selected && (paintParts & DataGridViewPaintParts.SelectionBackground) != 0 ? cellStyle.SelectionBackColor : cellStyle.BackColor;
            if (back.A > 0)
            {
                using SolidBrush brush = new(NTTheme.Resolve(back));
                graphics.FillRectangle(brush, inner);
            }
        }

        if ((paintParts & DataGridViewPaintParts.Border) != 0)
            PaintBorder(graphics, clipBounds, cellBounds, cellStyle, advancedBorderStyle);

        if ((paintParts & DataGridViewPaintParts.ContentForeground) == 0 || VisualColumn is not IGridVisualColumn column)
            return;

        Rectangle content = Deflate(inner, cellStyle.Padding);
        if (content.Width <= 0 || content.Height <= 0)
            return;

        GraphicsState state = graphics.Save();
        try
        {
            graphics.SetClip(inner, CombineMode.Intersect);
            column.Paint(new GridVisualContext(this, rowIndex, content, cellStyle, selected, formattedValue as string ?? "", value, graphics));
        }
        finally
        {
            graphics.Restore(state);
        }
    }

    /// <inheritdoc/>
    protected override void OnMouseClick(DataGridViewCellMouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button != MouseButtons.Left || DataGridView is not { Enabled: true } || VisualColumn is not IGridVisualColumn column)
            return;

        string role = HitTest(e.RowIndex, new Point(e.X, e.Y));
        if (role is not null)
            column.Activate(this, e.RowIndex, role);
    }

    /// <inheritdoc/>
    protected override void OnMouseMove(DataGridViewCellMouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (DataGridView is not DataGridView grid)
            return;

        // The hand cursor over the interactive parts (as the HTML buttons of the web renderer).
        Cursor cursor = HitTest(e.RowIndex, new Point(e.X, e.Y)) is null ? Cursors.Default : Cursors.Hand;
        if (grid.Cursor != cursor)
            grid.Cursor = cursor;

        SetHotRow(grid, e.RowIndex);
    }

    /// <inheritdoc/>
    protected override void OnMouseLeave(int rowIndex)
    {
        base.OnMouseLeave(rowIndex);
        if (DataGridView is DataGridView grid)
        {
            if (grid.Cursor == Cursors.Hand)
                grid.Cursor = Cursors.Default;

            SetHotRow(grid, -1);
        }
    }

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e, int rowIndex)
    {
        base.OnKeyDown(e, rowIndex);
        if (DataGridView is not { Enabled: true } || VisualColumn is not IGridVisualColumn column)
            return;

        string role = e.KeyCode switch
        {
            Keys.Enter or Keys.Space when e.Modifiers == Keys.None => "default",
            Keys.Delete when e.Modifiers == Keys.None => "close",
            Keys.Down when e.Alt && !e.Control && !e.Shift => "overflow",
            _ => null
        };

        if (role is not null && column.Activate(this, rowIndex, role))
            e.Handled = true;
    }

    // The row under the mouse (actions shown on hover).
    private static readonly ConditionalWeakTableBox s_hotRows = new();

    private static void SetHotRow(DataGridView grid, int rowIndex)
    {
        int old = s_hotRows.Get(grid);
        if (old == rowIndex)
            return;

        s_hotRows.Set(grid, rowIndex);
        foreach (DataGridViewColumn column in grid.Columns)
        {
            if (column is DataGridViewActionsColumn { ShowOnHover: true })
            {
                if (old >= 0 && old < grid.RowCount)
                    grid.InvalidateCell(column.Index, old);

                if (rowIndex >= 0 && rowIndex < grid.RowCount)
                    grid.InvalidateCell(column.Index, rowIndex);
            }
        }
    }

    internal static int HotRow(DataGridView grid) => s_hotRows.Get(grid);

    /// <summary>The interactive part at a point of the cell (cell coordinates), or null.</summary>
    internal string HitTest(int rowIndex, Point point)
    {
        if (DataGridView is not DataGridView grid || VisualColumn is not IGridVisualColumn column || rowIndex < 0 || ColumnIndex < 0)
            return null;

        Rectangle bounds = grid.GetCellDisplayRectangle(ColumnIndex, rowIndex, cutOverflow: false);
        if (bounds.IsEmpty)
            return null;

        DataGridViewCellStyle style = GetInheritedStyle(null, rowIndex, includeColors: false);
        Rectangle content = Deflate(new Rectangle(0, 0, bounds.Width - 1, bounds.Height - 1), style.Padding);
        object value = GetValue(rowIndex);
        string text = GetFormattedValue(value, rowIndex, ref style, null, null, DataGridViewDataErrorContexts.Display) as string ?? "";
        return column.HitTest(new GridVisualContext(this, rowIndex, content, style, false, text, value, null), point);
    }

    private static Rectangle Deflate(Rectangle r, Padding padding) =>
        new(r.X + padding.Left, r.Y + padding.Top, r.Width - padding.Horizontal, r.Height - padding.Vertical);

    private sealed class ConditionalWeakTableBox
    {
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<DataGridView, StrongBox<int>> _table = new();

        public int Get(DataGridView grid) => _table.TryGetValue(grid, out StrongBox<int> box) ? box.Value : -1;

        public void Set(DataGridView grid, int value) => _table.GetValue(grid, _ => new StrongBox<int>(-1)).Value = value;
    }

    private sealed class StrongBox<T>
    {
        public StrongBox(T value) => Value = value;

        public T Value;
    }
}

/// <summary>
/// Provides data for the events of the modern DataGridView columns (avatar, chip and action clicks).
/// </summary>
public class DataGridViewVisualCellEventArgs : DataGridViewCellEventArgs
{
    internal DataGridViewVisualCellEventArgs(DataGridViewVisualCell cell, int rowIndex, CardAction action = null) : base(cell.ColumnIndex, rowIndex)
    {
        DataBoundItem = GridVisualData.Item(cell, rowIndex);
        Value = rowIndex >= 0 ? cell.DataGridView?.Rows.SharedRow(rowIndex).Cells[cell.ColumnIndex].GetValueInternal(rowIndex) : cell.Value;
        Action = action;
    }

    /// <summary>Gets the data-bound item of the row.</summary>
    public object DataBoundItem { get; }

    /// <summary>Gets the value of the cell.</summary>
    public object Value { get; }

    /// <summary>Gets the action that was clicked (actions column), or null.</summary>
    public CardAction Action { get; }
}

/// <summary>What a column needs to paint or hit-test one of its cells.</summary>
internal sealed class GridVisualContext
{
    internal GridVisualContext(DataGridViewVisualCell cell, int rowIndex, Rectangle bounds, DataGridViewCellStyle style, bool selected, string text, object value, Graphics graphics)
    {
        Cell = cell;
        RowIndex = rowIndex;
        Bounds = bounds;
        Style = style;
        Selected = selected;
        Text = text;
        Value = value;
        Graphics = graphics;
    }

    public DataGridViewVisualCell Cell { get; }
    public int RowIndex { get; }
    public Rectangle Bounds { get; }
    public DataGridViewCellStyle Style { get; }
    public bool Selected { get; }
    public string Text { get; }
    public object Value { get; }

    /// <summary>The graphics when painting; null when hit-testing.</summary>
    public Graphics Graphics { get; }

    public bool Enabled => Cell.DataGridView?.Enabled ?? true;

    public bool RightToLeft => Cell.DataGridView?.RightToLeft == System.Windows.Forms.RightToLeft.Yes;

    public Font Font => Style.Font ?? Cell.DataGridView?.Font ?? Control.DefaultFont;

    public Color ForeColor => Selected && !Style.SelectionForeColor.IsEmpty ? Style.SelectionForeColor : Style.ForeColor.IsEmpty ? GridVisualPaint.TextColor : Style.ForeColor;

    public object Member(string path) => GridVisualData.Member(Cell, RowIndex, path);
}

internal interface IGridVisualColumn
{
    void Paint(GridVisualContext context);

    string HitTest(GridVisualContext context, Point point);

    bool Activate(DataGridViewVisualCell cell, int rowIndex, string role);
}

/// <summary>Values of the bound item and conversions (GridVisualData of Wisej).</summary>
internal static class GridVisualData
{
    internal static object Item(DataGridViewVisualCell cell, int rowIndex)
    {
        DataGridView grid = cell.DataGridView;
        if (grid?.DataConnection?.CurrencyManager is CurrencyManager manager && rowIndex >= 0 && rowIndex != grid.NewRowIndex && rowIndex < manager.Count)
            return manager[rowIndex];

        return null;
    }

    internal static object Member(DataGridViewVisualCell cell, int rowIndex, string path)
    {
        if (string.IsNullOrEmpty(path))
            return null;

        object value = Item(cell, rowIndex);
        if (value is null)
        {
            DataGridView grid = cell.DataGridView;
            DataGridViewColumn column = null;
            if (grid is not null)
            {
                foreach (DataGridViewColumn c in grid.Columns)
                {
                    if (c.Name == path || c.DataPropertyName == path)
                    {
                        column = c;
                        break;
                    }
                }
            }

            return column is null || rowIndex < 0 ? null : grid.Rows.SharedRow(rowIndex).Cells[column.Index].GetValueInternal(rowIndex);
        }

        foreach (string part in path.Split('.'))
        {
            if (value is null || value == DBNull.Value)
                return null;

            value = value is IDictionary dictionary ? dictionary[part] : TypeDescriptor.GetProperties(value).Find(part, true)?.GetValue(value);
        }

        return value == DBNull.Value ? null : value;
    }

    internal static string Text(object value) => Convert.ToString(value, CultureInfo.CurrentCulture) ?? "";

    internal static double Number(object value, double fallback = 0)
    {
        try
        {
            double n = value is null || value == DBNull.Value ? fallback : Convert.ToDouble(value, CultureInfo.CurrentCulture);
            return double.IsFinite(n) ? n : fallback;
        }
        catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException)
        {
            return fallback;
        }
    }

    internal static T Tone<T>(object value, T fallback) where T : struct, Enum
    {
        if (value is T typed && Enum.IsDefined(typed))
            return typed;

        // Tones of other enums (ChipTone.Success for a SparklineTone column...) map by name.
        return Enum.TryParse(Text(value), true, out T parsed) && Enum.IsDefined(parsed) ? parsed : fallback;
    }

    internal static void ValidateEnum<T>(T value) where T : struct, Enum
    {
        if (!Enum.IsDefined(value))
            throw new InvalidEnumArgumentException(nameof(value), Convert.ToInt32(value, CultureInfo.InvariantCulture), typeof(T));
    }

    internal static void Changed(DataGridViewColumn column)
    {
        if (column.DataGridView is DataGridView grid && column.Index >= 0)
            grid.InvalidateColumn(column.Index);
    }
}

/// <summary>Colors, fonts and primitives of the cells (DataGridViewVisualCell.mixin.theme).</summary>
internal static class GridVisualPaint
{
    internal static Color Neutral => ModernTheme.Get("DataGridViewVisualCell.Neutral", "#8390A8", "#9AA4B5");
    internal static Color Primary => ModernTheme.Get("DataGridViewVisualCell.Primary", "#4F46E5", "#8B85FF");
    internal static Color Success => ModernTheme.Get("DataGridViewVisualCell.Success", "#00AD62", "#34C98A");
    internal static Color Warning => ModernTheme.Get("DataGridViewVisualCell.Warning", "#F48B22", "#F7A55A");
    internal static Color Danger => ModernTheme.Get("DataGridViewVisualCell.Danger", "#EF3340", "#FF6B76");
    internal static Color Border => ModernTheme.Get("DataGridViewVisualCell.Border", "#DFE4EF", "#3A3F4E");
    internal static Color Track => ModernTheme.Get("DataGridViewVisualCell.Track", "#E3E7EF", "#3A3F4E");
    internal static Color TextColor => ModernTheme.Get("DataGridViewVisualCell.Text", "#14213A", "#E6E9F0");
    internal static Color ActionBack => ModernTheme.Get("DataGridViewVisualCell.ActionBack", "#FFFFFF", "#252935");

    /// <summary>The color of a tone name (neutral, primary, success, warning, danger).</summary>
    internal static Color Tone(string tone) => tone switch
    {
        "Primary" => Primary,
        "Success" => Success,
        "Warning" => Warning,
        "Danger" => Danger,
        _ => Neutral
    };

    /// <summary>The soft background of a tone (chips).</summary>
    internal static Color Soft(string tone) => tone switch
    {
        "Primary" => ModernTheme.Get("DataGridViewVisualCell.SoftPrimary", "#EEEDFF", "#2D2A5A"),
        "Success" => ModernTheme.Get("DataGridViewVisualCell.SoftSuccess", "#E0F5EB", "#163D2D"),
        "Warning" => ModernTheme.Get("DataGridViewVisualCell.SoftWarning", "#FFF1DF", "#45301A"),
        "Danger" => ModernTheme.Get("DataGridViewVisualCell.SoftDanger", "#FFE6EA", "#4A1F26"),
        _ => ModernTheme.Get("DataGridViewVisualCell.SoftNeutral", "#EEF0F5", "#2E3340")
    };

    private static readonly (string Back, string Fore, string DarkBack, string DarkFore)[] s_avatarColors =
    [
        ("#DCE3FF", "#4F46E5", "#2D2A5A", "#B5B1FF"),
        ("#D6F3EF", "#007D82", "#163B3A", "#5FD3CB"),
        ("#FFF0D9", "#AF6000", "#45301A", "#F7B76A"),
        ("#F6DEF1", "#A13182", "#40213A", "#E68CCB"),
        ("#E8ECF4", "#5D697D", "#2E3340", "#B3BCCB"),
    ];

    /// <summary>The background and text colors of an avatar color index (0-4).</summary>
    internal static (Color Back, Color Fore) Avatar(int index)
    {
        var c = s_avatarColors[Math.Clamp(index, 0, s_avatarColors.Length - 1)];
        return (ModernTheme.Get("DataGridViewVisualCell.Avatar" + index + "Back", c.Back, c.DarkBack),
            ModernTheme.Get("DataGridViewVisualCell.Avatar" + index + "Fore", c.Fore, c.DarkFore));
    }

    /// <summary>The second line font ("newcontrols-grid-detail"): the theme font "DataGridViewVisualCell.Detail" or 11 px monospace.</summary>
    internal static Font DetailFont => ThemeFont("DataGridViewVisualCell.Detail") ?? VisualPaint.MonoFont(11);

    /// <summary>The chip font ("newcontrols-grid-chip"): the theme font "DataGridViewVisualCell.Chip" or 12 px UI font.</summary>
    internal static Font ChipFont => ThemeFont("DataGridViewVisualCell.Chip") ?? VisualPaint.UIFont(12);

    private static readonly Dictionary<string, Font> s_themeFonts = new();

    /// <summary>
    /// A font of the theme's "fonts" map: "Family, 9pt", "Family, 12px", optionally ", Bold" / ", Italic"; several
    /// families can be listed with "|" (the first installed one is used).
    /// </summary>
    internal static Font ThemeFont(string name)
    {
        string spec = NTTheme.Current.GetFontSpec(name);
        if (string.IsNullOrWhiteSpace(spec))
            return null;

        lock (s_themeFonts)
        {
            if (s_themeFonts.TryGetValue(spec, out Font cached))
                return cached;

            Font font = null;
            try
            {
                string[] parts = spec.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                float pixels = 12;
                FontStyle style = FontStyle.Regular;
                foreach (string part in parts.AsSpan(1))
                {
                    if (part.EndsWith("px", StringComparison.OrdinalIgnoreCase))
                        pixels = float.Parse(part[..^2], CultureInfo.InvariantCulture);
                    else if (part.EndsWith("pt", StringComparison.OrdinalIgnoreCase))
                        pixels = float.Parse(part[..^2], CultureInfo.InvariantCulture) * 96f / 72f;
                    else if (Enum.TryParse(part, true, out FontStyle s))
                        style |= s;
                }

                string family = parts.Length > 0 ? parts[0] : "";
                font = family.Length == 0 || family.Equals("Segoe UI", StringComparison.OrdinalIgnoreCase)
                    ? VisualPaint.UIFont(pixels, style)
                    : family.Equals("monospace", StringComparison.OrdinalIgnoreCase) ? VisualPaint.MonoFont(pixels, style)
                    : new Font(family.Split('|')[0].Trim(), pixels * 0.75f, style, GraphicsUnit.Point);
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException or OverflowException)
            {
                font = null;
            }

            s_themeFonts[spec] = font;
            return font;
        }
    }

    internal const TextFormatFlags TextFlags = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter;

    internal static Size Measure(string text, Font font) =>
        string.IsNullOrEmpty(text) ? new Size(0, font.Height) : TextRenderer.MeasureText(text, font, new Size(int.MaxValue, int.MaxValue), TextFlags);

    internal static void Text(Graphics g, string text, Font font, Rectangle bounds, Color color, bool rtl, bool center = false)
    {
        if (string.IsNullOrEmpty(text) || bounds.Width <= 0)
            return;

        TextFormatFlags flags = TextFlags | (center ? TextFormatFlags.HorizontalCenter : rtl ? TextFormatFlags.Right : TextFormatFlags.Left);
        TextRenderer.DrawText(g, text, font, bounds, color, flags);
    }

    /// <summary>
    /// A text line with a detail line below it ("stack": gap 3), vertically centered in <paramref name="bounds"/>.
    /// </summary>
    internal static void Stack(GridVisualContext c, Rectangle bounds, string text, string detail, Font font, Font detailFont, Color detailColor)
    {
        int h1 = font.Height, h2 = string.IsNullOrEmpty(detail) ? 0 : detailFont.Height;
        int total = h1 + (h2 > 0 ? 3 + h2 : 0);
        int y = bounds.Y + (bounds.Height - total) / 2;
        Text(c.Graphics, text, font, new Rectangle(bounds.X, y, bounds.Width, h1), c.ForeColor, c.RightToLeft);
        if (h2 > 0)
            Text(c.Graphics, detail, detailFont, new Rectangle(bounds.X, y + h1 + 3, bounds.Width, h2), detailColor, c.RightToLeft);
    }

    /// <summary>Mirrors a rectangle inside the content bounds for right-to-left grids.</summary>
    internal static Rectangle Mirror(GridVisualContext c, Rectangle r) =>
        c.RightToLeft ? new Rectangle(c.Bounds.Right - (r.Right - c.Bounds.X), r.Y, r.Width, r.Height) : r;
}
