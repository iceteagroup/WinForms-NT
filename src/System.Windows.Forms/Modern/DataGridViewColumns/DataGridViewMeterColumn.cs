// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// Represents a read-only column that shows the numeric cell value as a horizontal bar with an optional caption;
/// the bar color follows <see cref="Thresholds"/>.
/// </summary>
/// <example>
/// <code>
/// var stock = new DataGridViewMeterColumn { DataPropertyName = "Coverage", Maximum = 2, TextMember = "StockText" };
/// stock.Thresholds.Add(new MeterThreshold(0, MeterTone.Danger));
/// stock.Thresholds.Add(new MeterThreshold(1, MeterTone.Success));
/// </code>
/// </example>
[ToolboxItem(true), DesignTimeVisible(false)]
public class DataGridViewMeterColumn : DataGridViewColumn, IGridVisualColumn
{
    private double maximum = 100d;
    private string maximumMember = "";
    private string textMember = "";
    private bool showText = true;
    private int barHeight = 5;

    /// <summary>Initializes a new meter column.</summary>
    public DataGridViewMeterColumn() : base(new DataGridViewMeterCell())
    {
        ReadOnly = true;
        Thresholds.Changed += SettingsChanged;
    }

    /// <summary>Gets or sets the template used to create new cells.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override DataGridViewCell CellTemplate
    {
        get => base.CellTemplate;
        set
        {
            if (value is not DataGridViewMeterCell)
                throw new InvalidCastException("A DataGridViewMeterCell template is required.");

            base.CellTemplate = value;
        }
    }

    /// <summary>Gets or sets the value of a full bar.</summary>
    [DefaultValue(100d), Category("Appearance"), Description("The value of a full bar.")]
    public double Maximum
    {
        get => maximum;
        set
        {
            if (!double.IsFinite(value) || value <= 0)
                throw new ArgumentOutOfRangeException(nameof(value));

            if (maximum == value)
                return;

            maximum = value;
            GridVisualData.Changed(this);
        }
    }

    /// <summary>Gets or sets the property path of a per-row maximum (overrides <see cref="Maximum"/> when positive).</summary>
    [DefaultValue(""), Category("Data"), Description("Property path of a per-row maximum.")]
    public string MaximumMember
    {
        get => maximumMember;
        set
        {
            value ??= "";
            if (maximumMember == value)
                return;

            maximumMember = value;
            GridVisualData.Changed(this);
        }
    }

    /// <summary>Gets or sets the property path of the caption; empty shows "value / maximum".</summary>
    [DefaultValue(""), Category("Data"), Description("Property path of the caption under the bar.")]
    public string TextMember
    {
        get => textMember;
        set
        {
            value ??= "";
            if (textMember == value)
                return;

            textMember = value;
            GridVisualData.Changed(this);
        }
    }

    /// <summary>Gets or sets whether the caption is shown under the bar.</summary>
    [DefaultValue(true), Category("Appearance"), Description("Whether the caption is shown under the bar.")]
    public bool ShowText
    {
        get => showText;
        set
        {
            if (showText == value)
                return;

            showText = value;
            GridVisualData.Changed(this);
        }
    }

    /// <summary>Gets or sets the bar height in pixels (1 to 64).</summary>
    [DefaultValue(5), Category("Appearance"), Description("Bar height in pixels (1 to 64).")]
    public int BarHeight
    {
        get => barHeight;
        set
        {
            if (value < 1 || value > 64)
                throw new ArgumentOutOfRangeException(nameof(value));

            if (barHeight == value)
                return;

            barHeight = value;
            GridVisualData.Changed(this);
        }
    }

    /// <summary>Gets the value thresholds that select the bar tone (the last one whose From is reached).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    public MeterThresholdCollection Thresholds { get; } = new MeterThresholdCollection();

    /// <inheritdoc/>
    public override object Clone()
    {
        var clone = (DataGridViewMeterColumn)base.Clone();
        clone.Maximum = Maximum;
        clone.MaximumMember = MaximumMember;
        clone.TextMember = TextMember;
        clone.ShowText = ShowText;
        clone.BarHeight = BarHeight;
        foreach (var item in Thresholds)
            clone.Thresholds.Add(new MeterThreshold(item.From, item.Tone));

        return clone;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
            Thresholds.Changed -= SettingsChanged;

        base.Dispose(disposing);
    }

    private void SettingsChanged(object sender, EventArgs e) => GridVisualData.Changed(this);

    /// <summary>The tone of a value: the last threshold (by From) whose From is reached, else primary.</summary>
    internal MeterTone ToneOf(double value) =>
        Thresholds.Where(t => t.From <= value).OrderBy(t => t.From).LastOrDefault()?.Tone ?? MeterTone.Primary;

    void IGridVisualColumn.Paint(GridVisualContext c)
    {
        double value = GridVisualData.Number(c.Value);
        double max = GridVisualData.Number(c.Member(MaximumMember), Maximum);
        if (max <= 0)
            max = Maximum;

        string text = !ShowText ? ""
            : TextMember.Length > 0 ? GridVisualData.Text(c.Member(TextMember))
            : string.Format(CultureInfo.CurrentCulture, "{0:N1} / {1:N1}", value, max);
        double ratio = max > 0 && double.IsFinite(value) ? Math.Clamp(value / max, 0, 1) : 0;

        Font detail = GridVisualPaint.DetailFont;
        int bar = BarHeight;
        int total = bar + (text.Length > 0 ? 3 + detail.Height : 0);
        int y = c.Bounds.Y + (c.Bounds.Height - total) / 2;
        Rectangle track = new(c.Bounds.X, y, c.Bounds.Width, bar);
        Graphics g = c.Graphics;
        float radius = Math.Min(3, bar / 2f);
        VisualPaint.FillRound(g, GridVisualPaint.Track, track, radius);
        int fill = (int)Math.Round(track.Width * ratio);
        if (fill > 0)
        {
            Color color = GridVisualPaint.Tone(ToneOf(value).ToString());
            Rectangle filled = GridVisualPaint.Mirror(c, new Rectangle(track.X, track.Y, fill, bar));

            // The fill is clipped by the rounded track (overflow: hidden).
            using var path = VisualPaint.RoundRect(track, radius);
            var state = g.Save();
            g.SetClip(path, System.Drawing.Drawing2D.CombineMode.Intersect);
            using (SolidBrush brush = new(c.Enabled ? color : VisualPaint.Alpha(color, 0.5)))
                g.FillRectangle(brush, filled);

            g.Restore(state);
        }

        if (text.Length > 0)
            GridVisualPaint.Text(g, text, detail, new Rectangle(c.Bounds.X, y + bar + 3, c.Bounds.Width, detail.Height), GridVisualPaint.Neutral, c.RightToLeft);
    }

    string IGridVisualColumn.HitTest(GridVisualContext c, Point point) => null;

    bool IGridVisualColumn.Activate(DataGridViewVisualCell cell, int rowIndex, string role) => false;
}

/// <summary>The cell of a <see cref="DataGridViewMeterColumn"/>.</summary>
public class DataGridViewMeterCell : DataGridViewVisualCell
{
}
