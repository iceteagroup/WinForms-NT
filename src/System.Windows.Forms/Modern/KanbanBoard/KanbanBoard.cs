// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// Displays bound records in draggable status lanes with cancellable moves and work-in-progress limits.
/// </summary>
/// <remarks>
/// StatusMember must name a writable property for moves. OrderMember, when specified, is rewritten
/// to consecutive zero-based positions in affected lanes. Without it, moves use a session-local order
/// until the source is replaced. Unmapped records remain in the source but are not displayed.
/// BindingList and collection/property notifications refresh the board; call RefreshData for plain lists.
/// </remarks>
/// <example>
/// <code>
/// <![CDATA[
///	var board = new KanbanBoard { Dock = DockStyle.Fill, StatusMember = "Status", TitleMember = "Title" };
///	board.Columns.Add(new KanbanColumn { Text = "Backlog", Value = "todo" });
///	board.Columns.Add(new KanbanColumn { Text = "In progress", Value = "doing", WipLimit = 3 });
///	board.DataSource = jobs; // An IList or a BindingSource.
///	board.CardMoving += (sender, e) => e.Cancel = !MayMove(e.Item);
///	this.Controls.Add(board);
/// ]]>
/// </code>
/// </example>
[DefaultProperty(nameof(DataSource)), DefaultEvent(nameof(CardClick))]
[ComplexBindingProperties(nameof(DataSource))]
[Description("Bound status board with draggable cards and work limits.")]
[Category("Modern")]
[ToolboxItem(true)]
public partial class KanbanBoard : Control
{

    #region Constructors

    /// <summary>
    /// Creates an empty board with draggable cards and four-column-friendly default geometry.
    /// </summary>
    public KanbanBoard()
    {
        Columns = new KanbanColumnCollection();
        Columns.Changed += ColumnsChanged;
        InitializeNT();
    }

    #endregion

    #region Events

    private static readonly object s_cardClickEvent = new();
    private static readonly object s_cardDoubleClickEvent = new();
    private static readonly object s_cardMovedEvent = new();
    private static readonly object s_cardMovingEvent = new();
    private static readonly object s_wipLimitExceededEvent = new();

    /// <summary>
    /// Occurs before a permitted move is committed. Set Cancel to reject it.
    /// </summary>
    [Category("Action"), Description("Raised before a move; Cancel rejects it.")]
    public event EventHandler<KanbanCardMoveEventArgs> CardMoving
    {
        add => Events.AddHandler(s_cardMovingEvent, value);
        remove => Events.RemoveHandler(s_cardMovingEvent, value);
    }

    /// <summary>
    /// Raises CardMoving for subscribers and derived controls.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnCardMoving(KanbanCardMoveEventArgs e) => ((EventHandler<KanbanCardMoveEventArgs>)Events[s_cardMovingEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs after status and order changes have been committed.
    /// </summary>
    [Category("Action"), Description("Raised after a move is committed.")]
    public event EventHandler<KanbanCardMoveEventArgs> CardMoved
    {
        add => Events.AddHandler(s_cardMovedEvent, value);
        remove => Events.RemoveHandler(s_cardMovedEvent, value);
    }

    /// <summary>
    /// Raises CardMoved for subscribers and derived controls.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnCardMoved(KanbanCardMoveEventArgs e) => ((EventHandler<KanbanCardMoveEventArgs>)Events[s_cardMovedEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs when a card is clicked or activated with Enter or Space.
    /// </summary>
    [Category("Action"), Description("Raised when a card is activated.")]
    public event EventHandler<KanbanCardEventArgs> CardClick
    {
        add => Events.AddHandler(s_cardClickEvent, value);
        remove => Events.RemoveHandler(s_cardClickEvent, value);
    }

    /// <summary>
    /// Raises CardClick for subscribers and derived controls.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnCardClick(KanbanCardEventArgs e) => ((EventHandler<KanbanCardEventArgs>)Events[s_cardClickEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs when a card is double-clicked.
    /// </summary>
    [Category("Action"), Description("Raised when a card is double-clicked.")]
    public event EventHandler<KanbanCardEventArgs> CardDoubleClick
    {
        add => Events.AddHandler(s_cardDoubleClickEvent, value);
        remove => Events.RemoveHandler(s_cardDoubleClickEvent, value);
    }

    /// <summary>
    /// Raises CardDoubleClick for subscribers and derived controls.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnCardDoubleClick(KanbanCardEventArgs e) => ((EventHandler<KanbanCardEventArgs>)Events[s_cardDoubleClickEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs when the destination limit rejects a move. The record is unchanged.
    /// </summary>
    [Category("Action"), Description("Raised when the destination work limit rejects a move.")]
    public event EventHandler<KanbanCardMoveEventArgs> WipLimitExceeded
    {
        add => Events.AddHandler(s_wipLimitExceededEvent, value);
        remove => Events.RemoveHandler(s_wipLimitExceededEvent, value);
    }

    /// <summary>
    /// Raises WipLimitExceeded for subscribers and derived controls.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnWipLimitExceeded(KanbanCardMoveEventArgs e) => ((EventHandler<KanbanCardMoveEventArgs>)Events[s_wipLimitExceededEvent])?.Invoke(this, e);

    #endregion

    #region Properties

    /// <summary>
    /// Gets the ordered status columns. Values must be unique when data is displayed or moved.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content), Category("Data"), Description("Ordered status columns.")]
    public KanbanColumnCollection Columns { get; }

    /// <summary>
    /// Gets or sets the IList, IListSource, DataTable, or BindingSource supplying records.
    /// </summary>
    /// <remarks>
    /// Null clears the board. Records must be non-null reference objects and cannot occur twice.
    /// Replacing the source disposes all custom templates and resets session-local ordering.
    /// </remarks>
    [DefaultValue(null), AttributeProvider(typeof(IListSource)), Category("Data"), Description("List supplying card records.")]
    [Design.DesignerActionList]
    public object DataSource
    {
        get => dataSource;
        set
        {
            if (ReferenceEquals(value, dataSource)) return;
            var next = ResolveList(value);
            ValidateRecords(next);
            UnwireSource();
            dataSource = value; boundList = next; localOrder.Clear();
            WireSource(); RefreshData();
        }
    }

    /// <summary>
    /// Gets or sets a concrete UserControl type with a public parameterless constructor.
    /// </summary>
    /// <remarks>
    /// Null uses built-in cards. Instances are created only for visible cards, owned by the board,
    /// and disposed when no longer visible. Tag receives the record. Implement IKanbanCardTemplate
    /// to receive DataItem during creation and refresh; interactive children handle their own input.
    /// </remarks>
    /// <example>
    /// <code>
    /// <![CDATA[
    ///	board.CardTemplate = typeof(MyJobCard); // UserControl implementing IKanbanCardTemplate.
    /// ]]>
    /// </code>
    /// </example>
    [DefaultValue(null), Category("Appearance"), Description("Optional owned UserControl type for each visible card.")]
    public Type CardTemplate
    {
        get => cardTemplate;
        set
        {
            if (value != null && (!typeof(UserControl).IsAssignableFrom(value) || value.IsAbstract || value.ContainsGenericParameters || value.GetConstructor(Type.EmptyTypes) == null))
                throw new ArgumentException("CardTemplate must be a concrete UserControl with a public parameterless constructor.", nameof(value));
            if (cardTemplate == value) return;
            cardTemplate = value; DisposeTemplates(); InvalidateBoard();
        }
    }

    /// <summary>
    /// Gets or sets the writable property mapped to column Value.
    /// </summary>
    [DefaultValue("Status"), Category("Data"), Description("Writable status property mapped to column Value.")]
    public string StatusMember
    {
        get => statusMember;
        set { value ??= ""; if (statusMember == value) return; statusMember = value; InvalidateBoard(); }
    }

    /// <summary>
    /// Gets or sets the optional writable numeric sort property. Empty retains session-local order.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("Optional writable numeric ordering property.")]
    public string OrderMember
    {
        get => orderMember;
        set { value ??= ""; if (orderMember == value) return; orderMember = value; InvalidateBoard(); }
    }

    /// <summary>
    /// Gets or sets the literal card title property.
    /// </summary>
    [DefaultValue("Title"), Category("Data"), Description("Property supplying the card title.")]
    public string TitleMember
    {
        get => titleMember;
        set { value ??= ""; if (titleMember == value) return; titleMember = value; InvalidateBoard(); }
    }

    /// <summary>
    /// Gets or sets the optional card tag text property.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("Optional property supplying tag text.")]
    public string TagMember
    {
        get => tagMember;
        set { value ??= ""; if (tagMember == value) return; tagMember = value; InvalidateBoard(); }
    }

    /// <summary>
    /// Gets or sets the optional MeterTone name or value property for card tags.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("Optional property supplying the tag MeterTone.")]
    public string TagToneMember
    {
        get => tagToneMember;
        set { value ??= ""; if (tagToneMember == value) return; tagToneMember = value; InvalidateBoard(); }
    }

    /// <summary>
    /// Gets or sets the optional person-name property displayed as initials.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("Optional person-name property rendered as initials.")]
    public string AvatarMember
    {
        get => avatarMember;
        set { value ??= ""; if (avatarMember == value) return; avatarMember = value; InvalidateBoard(); }
    }

    /// <summary>
    /// Gets or sets the optional secondary text property.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("Optional secondary text property.")]
    public string MetaMember
    {
        get => metaMember;
        set { value ??= ""; if (metaMember == value) return; metaMember = value; InvalidateBoard(); }
    }

    /// <summary>
    /// Gets or sets the optional finite percentage property, clamped to zero through 100 for display.
    /// </summary>
    [DefaultValue(""), Category("Data"), Description("Optional percentage property, displayed between zero and 100.")]
    public string ProgressMember
    {
        get => progressMember;
        set { value ??= ""; if (progressMember == value) return; progressMember = value; InvalidateBoard(); }
    }

    /// <summary>
    /// Gets or sets whether browser drag and keyboard move requests are accepted.
    /// </summary>
    /// <remarks>
    /// This card-level setting is independent of Control.AllowDrag, which applies to dragging the board
    /// surface itself. The surface remains non-draggable; programmatic MoveCard calls are still allowed.
    /// </remarks>
    [DefaultValue(true), Category("Behavior"), Description("Allows browser drag and keyboard moves.")]
    public bool AllowDrag
    {
        get => allowDrag;
        set {  if (allowDrag == value) return; allowDrag = value; InvalidateLayout(); }
    }

    /// <summary>
    /// Gets or sets whether cards may be reordered within their current column.
    /// </summary>
    [DefaultValue(true), Category("Behavior"), Description("Allows reordering within the current column.")]
    public bool AllowReorder
    {
        get => allowReorder;
        set {  if (allowReorder == value) return; allowReorder = value; InvalidateLayout(); }
    }

    /// <summary>
    /// Gets or sets the fixed or minimum lane width in pixels.
    /// </summary>
    [DefaultValue(260), Category("Layout"), Description("Fixed or minimum column width in pixels.")]
    public int ColumnWidth
    {
        get => columnWidth;
        set { if (value < 120) throw new ArgumentOutOfRangeException(nameof(value)); if (columnWidth == value) return; columnWidth = value; InvalidateLayout(); }
    }

    /// <summary>
    /// Gets or sets whether columns share available width while retaining ColumnWidth as their minimum.
    /// </summary>
    [DefaultValue(true), Category("Layout"), Description("Columns share available width while retaining their minimum.")]
    public bool AutoSizeColumns
    {
        get => autoSizeColumns;
        set {  if (autoSizeColumns == value) return; autoSizeColumns = value; InvalidateLayout(); }
    }

    /// <summary>
    /// Gets or sets the initial visible cards per column. The More button expands that column.
    /// </summary>
    [DefaultValue(20), Category("Behavior"), Description("Initial visible cards per column before the More action.")]
    public int MaxVisibleCards
    {
        get => maxVisibleCards;
        set { if (value < 1) throw new ArgumentOutOfRangeException(nameof(value)); if (maxVisibleCards == value) return; maxVisibleCards = value; InvalidateBoard(); }
    }

    /// <summary>
    /// Gets or sets the localized override for the "+ {0} more" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// {0} is the hidden card count. Used for the CLDR one category of the current UI culture. Literal braces can be written as <c>{{</c> and <c>}}</c>.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “+ {0} more”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string MoreItemText
    {
        get => moreItemText;
        set
        {
            if (moreItemText == value) return;
            moreItemText = value;
            InvalidateLayout();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "+ {0} more" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// {0} is the hidden card count. Used for the CLDR other category of the current UI culture. Literal braces can be written as <c>{{</c> and <c>}}</c>.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “+ {0} more”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string MoreItemsText
    {
        get => moreItemsText;
        set
        {
            if (moreItemsText == value) return;
            moreItemsText = value;
            InvalidateLayout();
        }
    }

    #endregion

    #region Methods

    /// <summary>
    /// Refreshes the bound list, template records, and browser snapshot after plain-list changes.
    /// </summary>
    public void RefreshData()
    {
        if (moving) return;
        var next = ResolveList(DataSource);
        ValidateRecords(next);
        UnwireSource(); boundList = next; WireSource();
        var current = new HashSet<object>(boundList?.Cast<object>() ?? Enumerable.Empty<object>(), ModernReferenceEqualityComparer.Instance);
        foreach (var record in localOrder.Keys.Where(x => !current.Contains(x)).ToArray()) localOrder.Remove(record);
        foreach (var pair in templates)
            if (pair.Value is IKanbanCardTemplate template) template.DataItem = pair.Key;
        InvalidateBoard();
    }

    /// <summary>
    /// Refreshes the presentation of a source record without replacing the source.
    /// </summary>
    /// <param name="item">Record belonging to DataSource.</param>
    public void RefreshCard(object item)
    {
        RequireItem(item);
        if (templates.TryGetValue(item, out var control) && control is IKanbanCardTemplate template) template.DataItem = item;
        InvalidateBoard();
    }

    /// <summary>
    /// Requests a move, validates the destination, and writes the bound status and optional order.
    /// </summary>
    /// <remarks>
    /// Index is the destination position after removing the moving card; -1 appends. False indicates
    /// cancellation, a disabled destination, a WIP rejection, or a forbidden same-column reorder.
    /// Programmatic moves do not require AllowDrag. Read-only or incompatible data members throw.
    /// Property setter failures attempt to restore prior values; source setters should support rollback.
    /// </remarks>
    /// <example>
    /// <code>
    /// <![CDATA[
    ///	bool accepted = board.MoveCard(job, board.Columns[1], 0);
    /// ]]>
    /// </code>
    /// </example>
    /// <param name="item">Record in DataSource.</param>
    /// <param name="column">Destination owned by this board.</param>
    /// <param name="index">Zero-based position, or -1 to append.</param>
    /// <returns>True when the move is committed or already at that position.</returns>
    public bool MoveCard(object item, KanbanColumn column, int index = -1)
    {
        RequireItem(item);
        if (moving || validating) throw new InvalidOperationException("A move is already in progress.");
        if (!Columns.Contains(column)) throw new ArgumentException("Column does not belong to this board.", nameof(column));
        ValidateColumns();
        var oldColumn = FindColumn(item);
        var destination = Records(column).Where(x => !ReferenceEquals(x, item)).ToList();
        if (index == -1) index = destination.Count;
        if (index < 0 || index > destination.Count) throw new ArgumentOutOfRangeException(nameof(index));
        var args = new KanbanCardMoveEventArgs(item, oldColumn, column, index);
        if (!Enabled || !column.AllowDrop || (ReferenceEquals(oldColumn, column) && !AllowReorder)) return false;
        if (!ReferenceEquals(oldColumn, column) && column.WipLimit > 0 && destination.Count >= column.WipLimit)
        { OnWipLimitExceeded(args); return false; }
        int before = revision;
        validating = true;
        try { OnCardMoving(args); }
        finally { validating = false; }
        if (args.Cancel || before != revision || IsDisposed || !Enabled) return false;
        // Recheck source membership and values: event handlers may mutate a plain list without notifications.
        RequireItem(item);
        if (!ReferenceEquals(FindColumn(item), oldColumn) || !column.AllowDrop) return false;
        destination = Records(column).Where(x => !ReferenceEquals(x, item)).ToList();
        if (index > destination.Count) return false;
        if (!ReferenceEquals(oldColumn, column) && column.WipLimit > 0 && destination.Count >= column.WipLimit)
        { OnWipLimitExceeded(args); return false; }
        destination.Insert(index, item);
        var writes = new List<(object Record, PropertyDescriptor Property, object Old, object New)>();
        var status = Writable(item, StatusMember);
        writes.Add((item, status, status.GetValue(item), ConvertValue(column.Value, status.PropertyType)));
        var source = oldColumn == null || ReferenceEquals(oldColumn, column) ? new List<object>() : Records(oldColumn).Where(x => !ReferenceEquals(x, item)).ToList();
        if (OrderMember.Length != 0)
            foreach (var lane in new[] { source, destination })
                for (int i = 0; i < lane.Count; i++)
                {
                    var property = Writable(lane[i], OrderMember);
                    writes.Add((lane[i], property, property.GetValue(lane[i]), ConvertValue(i, property.PropertyType)));
                }
        moving = true;
        int applied = 0;
        try
        {
            foreach (var write in writes) { applied++; write.Property.SetValue(write.Record, write.New); }
            if (OrderMember.Length == 0)
                foreach (var lane in new[] { source, destination })
                    for (int i = 0; i < lane.Count; i++) localOrder[lane[i]] = i;
        }
        catch
        {
            for (int i = applied - 1; i >= 0; i--)
                try { writes[i].Property.SetValue(writes[i].Record, writes[i].Old); } catch { /* Preserve the original binding error. */ }
            throw;
        }
        finally { moving = false; InvalidateBoard(); }
        OnCardMoved(args);
        return true;
    }

    /// <summary>
    /// Releases source subscriptions and owned custom templates.
    /// </summary>
    /// <param name="disposing">Whether managed resources are released.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing) { Columns.Changed -= ColumnsChanged; UnwireSource(); DisposeTemplates(); _metaFont?.Dispose(); _metaFont = null; }
        base.Dispose(disposing);
    }

    #endregion

    #region Implementation

    private string moreItemText;
    private string moreItemsText;

    private object dataSource;
    private IList boundList;
    private Type cardTemplate;
    private int revision;
    private bool moving, validating, buildingTemplates;
    private readonly Dictionary<object, int> localOrder = new Dictionary<object, int>(ModernReferenceEqualityComparer.Instance);
    private readonly Dictionary<object, UserControl> templates = new Dictionary<object, UserControl>(ModernReferenceEqualityComparer.Instance);
    private readonly HashSet<KanbanColumn> expanded = new HashSet<KanbanColumn>();
    private readonly List<INotifyPropertyChanged> observed = new List<INotifyPropertyChanged>();
    private string statusMember = "Status";
    private string orderMember = "";
    private string titleMember = "Title";
    private string tagMember = "";
    private string tagToneMember = "";
    private string avatarMember = "";
    private string metaMember = "";
    private string progressMember = "";
    private bool allowDrag = true;
    private bool allowReorder = true;
    private int columnWidth = 260;
    private bool autoSizeColumns = true;
    private int maxVisibleCards = 20;

    /// <summary>
    /// Gets the default board dimensions.
    /// </summary>
    protected override Size DefaultSize => new Size(1060, 360);

    private bool ShouldSerializeColumns() => Columns.Count > 0;
    private void InvalidateBoard() { unchecked { revision++; } ReconcileTemplates(); InvalidateLayout(); }
    private static IList ResolveList(object value) => value == null ? null : ListBindingHelper.GetList(value) as IList ?? throw new ArgumentException("DataSource must resolve to an IList.");
    private static void ValidateRecords(IList list)
    {
        if (list == null) return;
        var seen = new HashSet<object>(ModernReferenceEqualityComparer.Instance);
        foreach (object record in list)
            if (record == null || record.GetType().IsValueType || !seen.Add(record)) throw new ArgumentException("Records must be distinct non-null reference objects.");
    }
    private void ValidateColumns()
    {
        if (Columns.Select(c => c.Value).Distinct(StringComparer.Ordinal).Count() != Columns.Count)
            throw new InvalidOperationException("Kanban column values must be unique.");
    }
    private void RequireItem(object item)
    {
        if (item == null || boundList == null || !boundList.Cast<object>().Any(x => ReferenceEquals(x, item)))
            throw new ArgumentException("Item does not belong to DataSource.", nameof(item));
    }
    private static object Read(object item, string member)
    {
        if (member.Length == 0) return null;
        var property = TypeDescriptor.GetProperties(item).Find(member, true) ?? throw new ArgumentException("Data member not found: " + member);
        var value = property.GetValue(item);
        return value == DBNull.Value ? null : value;
    }
    private static PropertyDescriptor Writable(object item, string member)
    {
        var property = TypeDescriptor.GetProperties(item).Find(member, true);
        if (property == null || property.IsReadOnly) throw new InvalidOperationException("A writable data member is required: " + member);
        return property;
    }
    private static object ConvertValue(object value, Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(object) || type.IsInstanceOfType(value)) return value;
        if (type.IsEnum) return Enum.Parse(type, Convert.ToString(value, CultureInfo.InvariantCulture), true);
        return Convert.ChangeType(value, type, CultureInfo.InvariantCulture);
    }
    private KanbanColumn FindColumn(object item)
    {
        var status = Convert.ToString(Read(item, StatusMember), CultureInfo.InvariantCulture);
        return Columns.FirstOrDefault(c => c.Value == status);
    }
    private List<object> Records(KanbanColumn column)
    {
        var records = (boundList?.Cast<object>() ?? Enumerable.Empty<object>()).Where(x => ReferenceEquals(FindColumn(x), column));
        return records.Select((record, index) => new { record, index, order = OrderMember.Length == 0 ? (localOrder.TryGetValue(record, out int order) ? order : index) : Convert.ToDouble(Read(record, OrderMember) ?? 0, CultureInfo.InvariantCulture) })
            .OrderBy(x => x.order).ThenBy(x => x.index).Select(x => x.record).ToList();
    }
    private void ColumnsChanged(object sender, EventArgs e)
    {
        expanded.RemoveWhere(c => !Columns.Contains(c));
        InvalidateBoard();
    }
    private void SourceChanged(object sender, ListChangedEventArgs e) => RefreshData();
    private void CollectionChanged(object sender, NotifyCollectionChangedEventArgs e) => RefreshData();
    private void RecordChanged(object sender, PropertyChangedEventArgs e) => RefreshData();
    private void SourceDisposed(object sender, EventArgs e) { DataSource = null; }
    private void WireSource()
    {
        if (dataSource is IComponent component) component.Disposed += SourceDisposed;
        if (boundList is IBindingList binding) binding.ListChanged += SourceChanged;
        else
        {
            if (boundList is INotifyCollectionChanged notify) notify.CollectionChanged += CollectionChanged;
            if (boundList != null)
                foreach (var record in boundList.OfType<INotifyPropertyChanged>()) { observed.Add(record); record.PropertyChanged += RecordChanged; }
        }
    }
    private void UnwireSource()
    {
        if (dataSource is IComponent component) component.Disposed -= SourceDisposed;
        if (boundList is IBindingList binding) binding.ListChanged -= SourceChanged;
        if (boundList is INotifyCollectionChanged notify) notify.CollectionChanged -= CollectionChanged;
        foreach (var record in observed) record.PropertyChanged -= RecordChanged;
        observed.Clear();
    }
    private void DisposeTemplates()
    {
        foreach (var control in templates.Values) { Controls.Remove(control); control.Dispose(); }
        templates.Clear();
    }
    private void ReconcileTemplates()
    {
        if (buildingTemplates || IsDisposed) return;
        buildingTemplates = true;
        try
        {
            var visible = new HashSet<object>(ModernReferenceEqualityComparer.Instance);
            if (CardTemplate != null && boundList != null)
                foreach (var column in Columns)
                    foreach (var record in Records(column).Take(expanded.Contains(column) ? int.MaxValue : MaxVisibleCards))
                    {
                        visible.Add(record);
                        if (templates.ContainsKey(record)) continue;
                        var template = (UserControl)Activator.CreateInstance(CardTemplate);
                        try
                        {
                            template.Tag = record;
                            if (template is IKanbanCardTemplate bound) bound.DataItem = record;
                            templates.Add(record, template);
                            Controls.Add(template);
                        }
                        catch { templates.Remove(record); template.Dispose(); throw; }
                    }
            foreach (var record in templates.Keys.Where(x => !visible.Contains(x)).ToArray())
            {
                var template = templates[record]; templates.Remove(record);
                Controls.Remove(template); template.Dispose();
            }
        }
        finally { buildingTemplates = false; }
    }
    private int IndexOf(object item)
    {
        for (int i = 0; i < (boundList?.Count ?? 0); i++) if (ReferenceEquals(item, boundList[i])) return i;
        return -1;
    }

    #endregion

}
