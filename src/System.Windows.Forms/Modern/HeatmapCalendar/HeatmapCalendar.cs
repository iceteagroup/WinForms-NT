// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// Displays daily values as a contribution calendar with week columns and seven day rows.
/// </summary>
/// <remarks>
/// Dates retain their calendar date without time-zone conversion. Duplicate dates are summed.
/// Missing dates have zero value. Nonnegative values are divided into Levels intensity bands,
/// including the zero band, relative to the largest value in the displayed range.
/// Bound lists with change notifications refresh automatically; call RefreshData for other sources.
/// </remarks>
/// <example>
/// <code>
/// <![CDATA[
/// var calendar = new HeatmapCalendar { Tone = MeterTone.Success };
/// calendar.SetDateRange(new DateTime(2026, 4, 1), new DateTime(2026, 9, 30));
/// calendar.DataSource = new[] { new { Date = new DateTime(2026, 4, 2), Value = 12d } };
/// calendar.CellClick += (sender, e) => MessageBox.Show($"{e.Date:d}: {e.Value}");
/// this.Controls.Add(calendar);
/// ]]>
/// </code>
/// </example>
[ToolboxItem(true)]
[DefaultProperty(nameof(DataSource)), DefaultEvent(nameof(CellClick))]
[Description("Displays a contribution calendar with daily intensity cells.")]
[Category("Modern")]
public partial class HeatmapCalendar : Control
{
    #region Constructors

    /// <summary>
    /// Initializes a calendar showing the current year with five intensity levels.
    /// </summary>
    public HeatmapCalendar()
    {
        startDate = new DateTime(DateTime.Today.Year, 1, 1);
        endDate = new DateTime(DateTime.Today.Year, 12, 31);
        values = new double[(endDate - startDate).Days + 1];
        InitializeNT();
    }
    #endregion

    #region Events

    private static readonly object s_cellClickEvent = new();
    private static readonly object s_cellHoverEvent = new();
    private static readonly object s_rangeSelectedEvent = new();

    /// <summary>
    /// Occurs when a day is clicked or activated with Enter or Space.
    /// </summary>
    [Category("Action"), Description("Occurs when a day is activated.")]
    public event EventHandler<HeatmapCellEventArgs> CellClick
    {
        add => Events.AddHandler(s_cellClickEvent, value);
        remove => Events.RemoveHandler(s_cellClickEvent, value);
    }

    /// <summary>
    /// Raises the CellClick event with authoritative server data.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnCellClick(HeatmapCellEventArgs e) =>
        ((EventHandler<HeatmapCellEventArgs>)Events[s_cellClickEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs when the pointer enters a different day.
    /// </summary>
    [Category("Action"), Description("Occurs when the pointer enters a different day.")]
    public event EventHandler<HeatmapCellEventArgs> CellHover
    {
        add => Events.AddHandler(s_cellHoverEvent, value);
        remove => Events.RemoveHandler(s_cellHoverEvent, value);
    }

    /// <summary>
    /// Raises the CellHover event with authoritative server data.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnCellHover(HeatmapCellEventArgs e) =>
        ((EventHandler<HeatmapCellEventArgs>)Events[s_cellHoverEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs when a date range is selected by dragging or Shift plus an arrow key.
    /// </summary>
    [Category("Action"), Description("Occurs when an inclusive date range is selected.")]
    public event EventHandler<HeatmapRangeEventArgs> RangeSelected
    {
        add => Events.AddHandler(s_rangeSelectedEvent, value);
        remove => Events.RemoveHandler(s_rangeSelectedEvent, value);
    }

    /// <summary>
    /// Raises the RangeSelected event with authoritative server data.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnRangeSelected(HeatmapRangeEventArgs e) =>
        ((EventHandler<HeatmapRangeEventArgs>)Events[s_rangeSelectedEvent])?.Invoke(this, e);
    #endregion

    #region Properties

    /// <summary>
    /// Gets or sets an enumerable source, IListSource, or BindingSource containing daily records.
    /// </summary>
    /// <remarks>
    /// DateMember and ValueMember default to Date and Value. Date values must be DateTime,
    /// DateTimeOffset, or DateOnly on .NET 6 and later. Null records and dates are ignored; null values count as zero.
    /// Values must be finite and nonnegative. An invalid assignment leaves the previous source intact.
    /// </remarks>
    [DefaultValue(null), Category("Data"), AttributeProvider(typeof(IListSource))]
    [Description("Source of daily records; duplicate dates are summed.")]
    [Design.DesignerActionList]
    public object DataSource
    {
        get => dataSource;
        set
        {
            if (ReferenceEquals(dataSource, value)) return;
            var source = ResolveSource(value);
            var snapshot = BuildValues(source, startDate, endDate);
            UnwireSource();
            dataSource = value;
            boundSource = source;
            values = snapshot;
            WireSource();
            DataChanged();
        }
    }

    /// <summary>
    /// Gets or sets the record property containing the calendar date.
    /// </summary>
    [DefaultValue("Date"), Category("Data"), Description("Record property containing the calendar date.")]
    public string DateMember
    {
        get => dateMember;
        set
        {
            value = string.IsNullOrEmpty(value) ? "Date" : value;
            if (dateMember == value) return;
            string old = dateMember;
            dateMember = value;
            try { RefreshData(); } catch { dateMember = old; throw; }
        }
    }

    /// <summary>
    /// Gets or sets the record property containing the nonnegative numeric value.
    /// </summary>
    [DefaultValue("Value"), Category("Data"), Description("Record property containing the nonnegative numeric value.")]
    public string ValueMember
    {
        get => valueMember;
        set
        {
            value = string.IsNullOrEmpty(value) ? "Value" : value;
            if (valueMember == value) return;
            string old = valueMember;
            valueMember = value;
            try { RefreshData(); } catch { valueMember = old; throw; }
        }
    }

    /// <summary>
    /// Gets or sets the inclusive first date. The default is the first day of the current year.
    /// </summary>
    /// <remarks>
    /// Time and DateTimeKind are discarded. Use SetDateRange to change both endpoints atomically.
    /// Ranges are limited to 3,660 days to keep rendering and interaction bounded.
    /// </remarks>
    [Category("Data"), Description("First displayed calendar date, inclusive.")]
    public DateTime StartDate { get => startDate; set => SetDateRange(value, endDate); }

    /// <summary>
    /// Gets or sets the inclusive last date. The default is the last day of the current year.
    /// </summary>
    /// <remarks>
    /// Time and DateTimeKind are discarded. Use SetDateRange to change both endpoints atomically.
    /// Ranges are limited to 3,660 days to keep rendering and interaction bounded.
    /// </remarks>
    [Category("Data"), Description("Last displayed calendar date, inclusive.")]
    public DateTime EndDate { get => endDate; set => SetDateRange(startDate, value); }

    /// <summary>
    /// Gets or sets the semantic color used for positive values.
    /// </summary>
    [DefaultValue(MeterTone.Success), Category("Appearance"), Description("Semantic color for positive values.")]
    public MeterTone Tone
    {
        get => tone;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(MeterTone));
            if (tone != value) { tone = value; Invalidate(); }
        }
    }

    /// <summary>
    /// Gets or sets the number of intensity bands, including zero, from 2 through 10.
    /// </summary>
    [DefaultValue(5), Category("Appearance"), Description("Number of intensity bands including zero, from 2 through 10.")]
    public int Levels
    {
        get => levels;
        set
        {
            if (value < 2 || value > 10) throw new ArgumentOutOfRangeException(nameof(value));
            if (levels != value) { levels = value; Invalidate(); }
        }
    }

    /// <summary>
    /// Gets or sets the square cell size in pixels, from 4 through 64.
    /// </summary>
    [DefaultValue(12), Category("Appearance"), Description("Square cell size in pixels, from 4 through 64.")]
    public int CellSize
    {
        get => cellSize;
        set
        {
            if (value < 4 || value > 64) throw new ArgumentOutOfRangeException(nameof(value));
            if (cellSize != value) { cellSize = value; Invalidate(); }
        }
    }

    /// <summary>
    /// Gets or sets the cell corner radius in pixels, capped visually at half the cell size.
    /// </summary>
    [DefaultValue(3), Category("Appearance"), Description("Cell corner radius in pixels, visually capped at half the cell size.")]
    public int CellRadius
    {
        get => cellRadius;
        set
        {
            if (value < 0 || value > 32) throw new ArgumentOutOfRangeException(nameof(value));
            if (cellRadius != value) { cellRadius = value; Invalidate(); }
        }
    }

    /// <summary>
    /// Gets or sets whether to display abbreviated month names above week columns.
    /// </summary>
    [DefaultValue(true), Category("Appearance"), Description("Shows abbreviated month labels above the grid.")]
    public bool ShowMonthLabels { get => showMonthLabels; set { if (showMonthLabels != value) { showMonthLabels = value; Invalidate(); } } }

    /// <summary>
    /// Gets or sets whether to display Monday, Wednesday, and Friday labels beside the rows.
    /// </summary>
    [DefaultValue(true), Category("Appearance"), Description("Shows Monday, Wednesday and Friday labels beside the grid.")]
    public bool ShowDayLabels { get => showDayLabels; set { if (showDayLabels != value) { showDayLabels = value; Invalidate(); } } }

    /// <summary>
    /// Gets or sets the composite tooltip format using date {0} and summed value {1}.
    /// </summary>
    /// <remarks>
    /// Formatting uses the current culture. Text is escaped on the client and never interpreted as HTML.
    /// </remarks>
    /// <example>
    /// <code>
    /// <![CDATA[
    /// calendar.ToolTipFormat = "{0:ddd, dd MMM}: {1:N0} deployments";
    /// ]]>
    /// </code>
    /// </example>
    [DefaultValue("{0:d}: {1:N0}"), Category("Appearance"), Description("Composite tooltip format: date {0}, daily sum {1}.")]
    public string ToolTipFormat
    {
        get => toolTipFormat;
        set
        {
            value ??= "";
            _ = string.Format(CultureInfo.CurrentCulture, value, DateTime.Today, 0d);
            if (toolTipFormat != value) { toolTipFormat = value; Invalidate(); }
        }
    }

    /// <summary>
    /// Gets the default calendar size.
    /// </summary>
    protected override Size DefaultSize => new Size(850, 160);
    #endregion

    #region Methods

    /// <summary>
    /// Atomically sets the inclusive date range and rebuilds daily values.
    /// </summary>
    /// <param name="start">First calendar date.</param>
    /// <param name="end">Last calendar date, at most 3,659 days after start.</param>
    /// <exception cref="ArgumentOutOfRangeException">The range is reversed or exceeds 3,660 days.</exception>
    public void SetDateRange(DateTime start, DateTime end)
    {
        start = DateTime.SpecifyKind(start.Date, DateTimeKind.Unspecified);
        end = DateTime.SpecifyKind(end.Date, DateTimeKind.Unspecified);
        if (end < start || (end - start).Days >= 3660) throw new ArgumentOutOfRangeException(nameof(end));
        if (startDate == start && endDate == end) return;
        var snapshot = BuildValues(boundSource, start, end);
        startDate = start;
        endDate = end;
        values = snapshot;
        DataChanged();
    }

    /// <summary>
    /// Re-reads the current source. Call after modifying sources without change notifications.
    /// </summary>
    /// <remarks>
    /// An invalid record causes an exception and preserves the last valid displayed snapshot.
    /// </remarks>
    public void RefreshData()
    {
        var source = ResolveSource(dataSource);
        var snapshot = BuildValues(source, startDate, endDate);
        UnwireSource();
        boundSource = source;
        values = snapshot;
        WireSource();
        DataChanged();
    }

    /// <summary>
    /// Detaches source notifications when the control is disposed.
    /// </summary>
    /// <param name="disposing">Whether managed resources can be released.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing) { UnwireSource(); DisposeNT(); }
        base.Dispose(disposing);
    }
    #endregion

    #region Implementation

    private object dataSource;
    private IList boundSource;
    private readonly List<INotifyPropertyChanged> observedRecords = new List<INotifyPropertyChanged>();
    private string dateMember = "Date", valueMember = "Value", toolTipFormat = "{0:d}: {1:N0}";
    private DateTime startDate, endDate;
    private double[] values;
    private int revision, levels = 5, cellSize = 12, cellRadius = 3;
    private bool showMonthLabels = true, showDayLabels = true;
    private MeterTone tone = MeterTone.Success;

    private bool ShouldSerializeStartDate() => startDate != new DateTime(DateTime.Today.Year, 1, 1);
    private bool ShouldSerializeEndDate() => endDate != new DateTime(DateTime.Today.Year, 12, 31);
    private void ResetStartDate() => StartDate = new DateTime(DateTime.Today.Year, 1, 1);
    private void ResetEndDate() => EndDate = new DateTime(DateTime.Today.Year, 12, 31);
    private void DataChanged() { revision = unchecked(revision + 1); ResetInteraction(); Invalidate(); }

    private static IList ResolveSource(object source)
    {
        if (source == null) return null;
        if (source is IListSource listSource) source = listSource.GetList();
        if (source is IList list) return list;
        if (source is IEnumerable enumerable && source is not string) return enumerable.Cast<object>().ToArray();
        throw new ArgumentException("DataSource must be enumerable or implement IListSource.", nameof(source));
    }

    private static object ReadMember(object record, string name)
    {
        if (record is IDictionary dictionary && dictionary.Contains(name)) return dictionary[name];
        var property = TypeDescriptor.GetProperties(record).Find(name, true);
        if (property == null) throw new ArgumentException("Data member not found: " + name);
        return property.GetValue(record);
    }

    private double[] BuildValues(IList source, DateTime start, DateTime end)
    {
        var result = new double[(end - start).Days + 1];
        if (source == null) return result;
        foreach (object record in source)
        {
            if (record == null) continue;
            object rawDate = ReadMember(record, dateMember);
            if (rawDate == null || rawDate == DBNull.Value) continue;
            DateTime date = rawDate switch
            {
                DateTime time => time.Date,
                DateTimeOffset offset => offset.Date,
#if !NETFRAMEWORK
                DateOnly day => day.ToDateTime(TimeOnly.MinValue),
#endif
#if NETFRAMEWORK
                _ => throw new ArgumentException("DateMember must contain DateTime or DateTimeOffset.")
#else
                _ => throw new ArgumentException("DateMember must contain DateTime, DateTimeOffset, or DateOnly.")
#endif
            };
            if (date < start || date > end) continue;
            object rawValue = ReadMember(record, valueMember);
            double value = rawValue == null || rawValue == DBNull.Value ? 0 : Convert.ToDouble(rawValue, CultureInfo.CurrentCulture);
            if (!double.IsFinite(value) || value < 0) throw new ArgumentOutOfRangeException(nameof(DataSource), "Values must be finite and nonnegative.");
            int index = (date - start).Days;
            result[index] += value;
            if (!double.IsFinite(result[index])) throw new ArgumentOutOfRangeException(nameof(DataSource), "The daily sum must be finite.");
        }
        return result;
    }

    private void WireSource()
    {
        if (dataSource is IComponent component) component.Disposed += SourceDisposed;
        if (boundSource is IBindingList binding) binding.ListChanged += SourceListChanged;
        else
        {
            if (boundSource is INotifyCollectionChanged observable) observable.CollectionChanged += SourceCollectionChanged;
            if (boundSource != null)
                foreach (var record in boundSource.OfType<INotifyPropertyChanged>().Distinct<INotifyPropertyChanged>(ReferenceEqualityComparer.Instance))
                {
                    observedRecords.Add(record);
                    record.PropertyChanged += SourceItemChanged;
                }
        }
    }

    private void UnwireSource()
    {
        if (dataSource is IComponent component) component.Disposed -= SourceDisposed;
        if (boundSource is IBindingList binding) binding.ListChanged -= SourceListChanged;
        else if (boundSource is INotifyCollectionChanged observable) observable.CollectionChanged -= SourceCollectionChanged;
        foreach (var record in observedRecords) record.PropertyChanged -= SourceItemChanged;
        observedRecords.Clear();
    }

    private void SourceDisposed(object sender, EventArgs e) => DataSource = null;
    private void SourceListChanged(object sender, ListChangedEventArgs e) => RefreshData();
    private void SourceCollectionChanged(object sender, NotifyCollectionChangedEventArgs e) => RefreshData();
    private void SourceItemChanged(object sender, PropertyChangedEventArgs e) => RefreshData();

    #endregion

}
