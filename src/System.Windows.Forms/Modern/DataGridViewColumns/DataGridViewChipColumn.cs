// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// Represents a read-only column that shows the cell text as a chip (status pill) whose tone comes from the bound
/// item (<see cref="ToneMember"/>) or from <see cref="ToneMap"/>.
/// </summary>
/// <example>
/// <code>
/// var status = new DataGridViewChipColumn { DataPropertyName = "Status", ShowDot = true };
/// status.ToneMap["Shipped"] = ChipTone.Success;
/// status.ToneMap["Overdue"] = ChipTone.Danger;
/// </code>
/// </example>
[ToolboxItem(true), DesignTimeVisible(false)]
public class DataGridViewChipColumn : DataGridViewColumn, IGridVisualColumn
{
    private string closeText;
    private ChipVariant variant = ChipVariant.Soft;
    private bool showDot;
    private string toneMember = "";
    private bool closable;
    private readonly GridToneMap toneMap;

    /// <summary>Initializes a new chip column.</summary>
    public DataGridViewChipColumn() : base(new DataGridViewChipCell())
    {
        ReadOnly = true;
        toneMap = new GridToneMap(() => GridVisualData.Changed(this));
    }

    /// <summary>Occurs when a chip is clicked (or Enter/Space on the cell).</summary>
    [Category("Action"), Description("Occurs when a chip is clicked.")]
    public event EventHandler<DataGridViewVisualCellEventArgs> ChipClick;

    /// <summary>Raises <see cref="ChipClick"/>.</summary>
    protected virtual void OnChipClick(DataGridViewVisualCellEventArgs e) => ChipClick?.Invoke(this, e);

    /// <summary>Occurs when the close button of a closable chip is clicked (or Delete on the cell).</summary>
    [Category("Action"), Description("Occurs when the close button of a chip is clicked.")]
    public event EventHandler<DataGridViewVisualCellEventArgs> ChipClosed;

    /// <summary>Raises <see cref="ChipClosed"/>.</summary>
    protected virtual void OnChipClosed(DataGridViewVisualCellEventArgs e) => ChipClosed?.Invoke(this, e);

    /// <summary>Gets or sets the template used to create new cells.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override DataGridViewCell CellTemplate
    {
        get => base.CellTemplate;
        set
        {
            if (value is not DataGridViewChipCell)
                throw new InvalidCastException("A DataGridViewChipCell template is required.");

            base.CellTemplate = value;
        }
    }

    /// <summary>Gets or sets the chip style: soft (tinted), filled or outline.</summary>
    [DefaultValue(ChipVariant.Soft), Category("Appearance"), Description("Chip style: soft, filled or outline.")]
    public ChipVariant Variant
    {
        get => variant;
        set
        {
            GridVisualData.ValidateEnum(value);
            if (variant == value)
                return;

            variant = value;
            GridVisualData.Changed(this);
        }
    }

    /// <summary>Gets or sets whether a dot in the tone color precedes the text.</summary>
    [DefaultValue(false), Category("Appearance"), Description("Whether a dot precedes the text.")]
    public bool ShowDot
    {
        get => showDot;
        set
        {
            if (showDot == value)
                return;

            showDot = value;
            GridVisualData.Changed(this);
        }
    }

    /// <summary>Gets or sets the property path of the bound item that holds the tone (a ChipTone or its name).</summary>
    [DefaultValue(""), Category("Data"), Description("Property path of the bound item that holds the tone.")]
    public string ToneMember
    {
        get => toneMember;
        set
        {
            value ??= "";
            if (toneMember == value)
                return;

            toneMember = value;
            GridVisualData.Changed(this);
        }
    }

    /// <summary>Gets or sets whether chips show a close button (raising <see cref="ChipClosed"/>).</summary>
    [DefaultValue(false), Category("Appearance"), Description("Whether chips show a close button.")]
    public bool Closable
    {
        get => closable;
        set
        {
            if (closable == value)
                return;

            closable = value;
            GridVisualData.Changed(this);
        }
    }

    /// <summary>Gets the tones of cell texts (case insensitive), used when <see cref="ToneMember"/> gives none.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IDictionary<string, ChipTone> ToneMap => toneMap;

    /// <summary>Gets or sets the accessible text of the close button ("{0}" is the chip text).</summary>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Accessible text of the close button.")]
    public string CloseText
    {
        get => closeText;
        set
        {
            if (closeText == value)
                return;

            closeText = value;
            GridVisualData.Changed(this);
        }
    }

    /// <inheritdoc/>
    public override object Clone()
    {
        var clone = (DataGridViewChipColumn)base.Clone();
        clone.Variant = Variant;
        clone.ShowDot = ShowDot;
        clone.ToneMember = ToneMember;
        clone.Closable = Closable;
        foreach (var pair in ToneMap)
            clone.ToneMap.Add(pair.Key, pair.Value);

        clone.CloseText = CloseText;
        return clone;
    }

    /// <summary>The tone of a cell: <see cref="ToneMember"/>, else <see cref="ToneMap"/>, else neutral.</summary>
    internal ChipTone ToneOf(GridVisualContext c)
    {
        ChipTone tone = ToneMap.TryGetValue(GridVisualData.Text(c.Value), out ChipTone mapped) ? mapped : ChipTone.Neutral;
        return GridVisualData.Tone(c.Member(ToneMember), tone);
    }

    // Layout of the chip: the pill and the close button (or empty rectangles).
    private (Rectangle Chip, Rectangle Close) Layout(GridVisualContext c)
    {
        if (string.IsNullOrEmpty(c.Text))
            return (Rectangle.Empty, Rectangle.Empty);

        Font font = GridVisualPaint.ChipFont;
        int text = GridVisualPaint.Measure(c.Text, font).Width;
        int close = Closable ? GridVisualPaint.Measure("×", font).Width : 0;
        int width = 16 + 2 + (ShowDot ? 11 : 0) + text + (Closable ? 5 + close : 0);
        int height = font.Height + 6 + 2;
        width = Math.Min(width, c.Bounds.Width);
        Rectangle chip = GridVisualPaint.Mirror(c, new Rectangle(c.Bounds.X, c.Bounds.Y + (c.Bounds.Height - height) / 2, width, height));
        Rectangle closeBounds = Closable
            ? GridVisualPaint.Mirror(c, new Rectangle(c.Bounds.X + width - 9 - close - 2, chip.Y, close + 6, height))
            : Rectangle.Empty;
        return (chip, closeBounds);
    }

    void IGridVisualColumn.Paint(GridVisualContext c)
    {
        (Rectangle chip, Rectangle close) = Layout(c);
        if (chip.IsEmpty)
            return;

        string tone = ToneOf(c).ToString();
        Color toneColor = GridVisualPaint.Tone(tone);
        (Color back, Color fore, Color border) = Variant switch
        {
            ChipVariant.Filled => (toneColor, Color.White, Color.Empty),
            ChipVariant.Outline => (Color.Empty, toneColor, toneColor),
            _ => (GridVisualPaint.Soft(tone), toneColor, Color.Empty)
        };

        if (!c.Enabled)
        {
            back = VisualPaint.Alpha(back, 0.5);
            fore = VisualPaint.Alpha(fore, 0.5);
        }

        Graphics g = c.Graphics;
        float radius = chip.Height / 2f;
        if (back.A > 0)
            VisualPaint.FillRound(g, back, chip, radius);

        if (border.A > 0)
            VisualPaint.StrokeRound(g, border, new RectangleF(chip.X + 0.5f, chip.Y + 0.5f, chip.Width - 1, chip.Height - 1), radius - 0.5f);

        Font font = GridVisualPaint.ChipFont;
        int x = chip.X + 9;
        int right = (Closable ? (c.RightToLeft ? chip.Right - 9 : close.X) : chip.Right - 9);
        if (c.RightToLeft && Closable)
            x = close.Right + 3;

        if (ShowDot)
        {
            VisualPaint.FillEllipse(g, fore, new RectangleF(c.RightToLeft ? right - 6 : x, chip.Y + (chip.Height - 6) / 2f, 6, 6));
            if (c.RightToLeft)
                right -= 11;
            else
                x += 11;
        }

        GridVisualPaint.Text(g, c.Text, font, new Rectangle(x, chip.Y, Math.Max(0, right - x), chip.Height), fore, c.RightToLeft);
        if (Closable)
            GridVisualPaint.Text(g, "×", font, close, fore, false, center: true);
    }

    string IGridVisualColumn.HitTest(GridVisualContext c, Point point)
    {
        (Rectangle chip, Rectangle close) = Layout(c);
        return !close.IsEmpty && close.Contains(point) ? "close" : chip.Contains(point) ? "chip" : null;
    }

    bool IGridVisualColumn.Activate(DataGridViewVisualCell cell, int rowIndex, string role)
    {
        switch (role)
        {
            case "chip" or "default":
                OnChipClick(new DataGridViewVisualCellEventArgs(cell, rowIndex));
                return true;

            case "close" when Closable:
                OnChipClosed(new DataGridViewVisualCellEventArgs(cell, rowIndex));
                return true;

            default:
                return false;
        }
    }
}

/// <summary>The cell of a <see cref="DataGridViewChipColumn"/>.</summary>
public class DataGridViewChipCell : DataGridViewVisualCell
{
}

/// <summary>The case-insensitive text-to-tone map of a chip column; changes repaint the column.</summary>
internal sealed class GridToneMap : IDictionary<string, ChipTone>
{
    private readonly Dictionary<string, ChipTone> values = new(StringComparer.OrdinalIgnoreCase);
    private readonly Action changed;

    internal GridToneMap(Action changed) => this.changed = changed;

    public ChipTone this[string key]
    {
        get => values[key];
        set
        {
            GridVisualData.ValidateEnum(value);
            if (values.TryGetValue(key, out ChipTone old) && old == value)
                return;

            values[key] = value;
            changed();
        }
    }

    public ICollection<string> Keys => values.Keys;
    public ICollection<ChipTone> Values => values.Values;
    public int Count => values.Count;
    public bool IsReadOnly => false;

    public void Add(string key, ChipTone value)
    {
        GridVisualData.ValidateEnum(value);
        values.Add(key, value);
        changed();
    }

    public void Add(KeyValuePair<string, ChipTone> item) => Add(item.Key, item.Value);

    public void Clear()
    {
        if (values.Count == 0)
            return;

        values.Clear();
        changed();
    }

    public bool Contains(KeyValuePair<string, ChipTone> item) => ((ICollection<KeyValuePair<string, ChipTone>>)values).Contains(item);
    public bool ContainsKey(string key) => values.ContainsKey(key);
    public void CopyTo(KeyValuePair<string, ChipTone>[] array, int arrayIndex) => ((ICollection<KeyValuePair<string, ChipTone>>)values).CopyTo(array, arrayIndex);
    public IEnumerator<KeyValuePair<string, ChipTone>> GetEnumerator() => values.GetEnumerator();

    public bool Remove(string key)
    {
        bool removed = values.Remove(key);
        if (removed)
            changed();

        return removed;
    }

    public bool Remove(KeyValuePair<string, ChipTone> item) => Contains(item) && Remove(item.Key);
    public bool TryGetValue(string key, out ChipTone value) => values.TryGetValue(key, out value);
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
