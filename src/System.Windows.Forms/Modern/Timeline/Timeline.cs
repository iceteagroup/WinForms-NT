// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace System.Windows.Forms
{

    /// <summary>
    /// Displays an ordered vertical activity feed with markers, time, detail, and optional hosted content.
    /// </summary>
    /// <remarks>
    /// Item order is preserved. MaxItems limits display without deleting data. Bound lists own collection structure.
    /// </remarks>
    /// <example>
    /// <code>
    /// <![CDATA[
    ///    var timeline = new Timeline { Grouping = TimelineGrouping.ByDay, TimeFormat = "HH:mm" };
    ///    timeline.Items.Add(new TimelineItem(DateTime.Now, "Deployment finished")
    ///    {
    ///        Description = "All nodes are healthy.",
    ///        Tone = TimelineTone.Success,
    ///        Content = new Button { Text = "View details", Height = 32 }
    ///    });
    ///    timeline.ItemClick += (sender, e) => MessageBox.Show(e.Item.Title);
    ///    this.Controls.Add(timeline);
    /// ]]>
    /// </code>
    /// </example>
    [ToolboxItem(true)]
    [DefaultProperty(nameof(Items)), DefaultEvent(nameof(ItemClick))]
    [ComplexBindingProperties(nameof(DataSource), nameof(DataMember))]
    [Description("Vertical activity feed with bindable items, day headings, and live prepend.")]
    [Category("Modern")]
    public partial class Timeline : Control
    {
        private static readonly object s_itemClickEvent = new();
        private static readonly object s_loadMoreEvent = new();
        private static readonly object s_dataSourceChangedEvent = new();

        #region Constructors

        /// <summary>
        /// Initializes an empty timeline with a 100-row display limit.
        /// </summary>
        public Timeline()
        {
            Items = new TimelineItemCollection(this);
            Items.Changed += ItemsChanged;
            InitializeView();
        }

        #endregion

        #region Events

        /// <summary>
        /// Occurs when an item header is clicked or activated with Enter or Space.
        /// </summary>
        [Category("Action"), Description("Occurs when an activity header is activated, with its item, index and original source record.")]
        public event EventHandler<TimelineItemEventArgs> ItemClick
        {
            add => Events.AddHandler(s_itemClickEvent, value);
            remove => Events.RemoveHandler(s_itemClickEvent, value);
        }

        /// <summary>
        /// Occurs when the user requests older activities through the Load more button.
        /// </summary>
        /// <remarks>
        /// Append older data and, when exhausted, set HasMoreItems to false. Loading and source paging are application responsibilities.
        /// </remarks>
        /// <example>
        /// <code>
        /// <![CDATA[
        ///    timeline.LoadMore += (sender, e) =>
        ///    {
        ///        // In a real application, retrieve the next page from your data source here.
        ///        timeline.Items.Add(new TimelineItem(DateTime.Today.AddDays(-1), "Older activity"));
        ///        timeline.HasMoreItems = false; // This example has no further pages.
        ///    };
        /// ]]>
        /// </code>
        /// </example>
        [Category("Action"), Description("Requests older activities. Append data in the handler; set HasMoreItems to false when exhausted.")]
        public event EventHandler LoadMore
        {
            add => Events.AddHandler(s_loadMoreEvent, value);
            remove => Events.RemoveHandler(s_loadMoreEvent, value);
        }

        /// <summary>
        /// Occurs after DataSource changes and its items are rebuilt.
        /// </summary>
        [Category("Property Changed"), Description("Occurs after a new DataSource is applied.")]
        public event EventHandler DataSourceChanged
        {
            add => Events.AddHandler(s_dataSourceChangedEvent, value);
            remove => Events.RemoveHandler(s_dataSourceChangedEvent, value);
        }

        /// <summary>
        /// Raises ItemClick for a current displayed activity.
        /// </summary>
        /// <param name="e">Clicked item and source information.</param>
        protected virtual void OnItemClick(TimelineItemEventArgs e) => ((EventHandler<TimelineItemEventArgs>)Events[s_itemClickEvent])?.Invoke(this, e);

        /// <summary>
        /// Raises LoadMore.
        /// </summary>
        /// <param name="e">Event data.</param>
        protected virtual void OnLoadMore(EventArgs e) => ((EventHandler)Events[s_loadMoreEvent])?.Invoke(this, e);

        /// <summary>
        /// Raises DataSourceChanged.
        /// </summary>
        /// <param name="e">Event data.</param>
        protected virtual void OnDataSourceChanged(EventArgs e) => ((EventHandler)Events[s_dataSourceChangedEvent])?.Invoke(this, e);

        #endregion

        #region Properties

        /// <summary>
        /// Gets the ordered activity entries. Structural changes are prohibited while DataSource is set.
        /// </summary>
        [Category("Data"), MergableProperty(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
        [Description("Ordered activities. Edit the source list instead while DataSource is assigned.")]
        [Design.DesignerActionList]
        public TimelineItemCollection Items { get; }

        /// <summary>
        /// Gets or sets an IList, IListSource, BindingSource, or an object resolved through DataMember.
        /// </summary>
        /// <remarks>
        /// <see cref="IBindingList" /> and collection/item notifications refresh automatically.
        /// Call <see cref="RefreshData" /> after structural changes to a plain list. Perform source updates
        /// in the owning Wisej session using the application's usual session update mechanism.
        /// While bound, modify source records instead of <see cref="Items" />. Editing a generated item
        /// does not write back to the source and is overwritten by the next refresh.
        /// </remarks>
        /// <example>
        /// <code>
        /// <![CDATA[
        ///    var records = new System.ComponentModel.BindingList<TimelineItem>();
        ///    timeline.DataSource = records; // Conventional names Time, Title, Description, etc. are used.
        ///    records.Add(new TimelineItem(DateTime.Now, "Connected"));
        ///    records[0].Description = "Connection verified."; // Item notifications refresh the view.
        /// ]]>
        /// </code>
        /// </example>
        [Category("Data"), DefaultValue(null), AttributeProvider(typeof(IListSource))]
        [RefreshProperties(RefreshProperties.All)]
        [Description("List-based data source. Supports BindingSource, DataTable, binding lists and observable lists.")]
        public object DataSource
        {
            get => dataSource;
            set
            {
                if (ReferenceEquals(dataSource, value)) return;
                var list = ResolveList(value, dataMember);
                var next = BuildItems(list);
                UnwireSource();
                dataSource = value;
                boundList = list;
                Items.ReplaceAll(next);
                WireSource();
                OnDataSourceChanged(EventArgs.Empty);
            }
        }

        /// <summary>
        /// Gets or sets the list path within DataSource. Empty uses the source itself.
        /// </summary>
        [Category("Data"), DefaultValue("")]
        [Description("Optional list path within DataSource, such as a table name in a DataSet.")]
        public string DataMember
        {
            get => dataMember;
            set
            {
                value ??= "";
                if (dataMember == value) return;
                var list = ResolveList(dataSource, value);
                var next = BuildItems(list);
                dataMember = value;
                if (dataSource == null) return;
                UnwireSource();
                boundList = list;
                Items.ReplaceAll(next);
                WireSource();
            }
        }

        /// <summary>
        /// Gets or sets the timestamp property name. Empty looks for Time.
        /// </summary>
        [Category("Data"), DefaultValue(""), Description("Timestamp property name. Empty uses Time when present.")]
        public string TimeMember { get => GetMember(0); set => SetMember(0, value); }

        /// <summary>
        /// Gets or sets the title property name. Empty looks for Title.
        /// </summary>
        /// <example>
        /// <code>
        /// <![CDATA[
        ///    timeline.TimeMember = "OccurredAt";
        ///    timeline.TitleMember = "Message";
        ///    timeline.DescriptionMember = "Detail";
        ///    // Set DataSource to a list whose records expose these properties.
        /// ]]>
        /// </code>
        /// </example>
        [Category("Data"), DefaultValue(""), Description("Title property name. Empty uses Title when present.")]
        public string TitleMember { get => GetMember(1); set => SetMember(1, value); }

        /// <summary>
        /// Gets or sets the description property name. Empty looks for Description.
        /// </summary>
        [Category("Data"), DefaultValue(""), Description("Detail property name. Empty uses Description when present.")]
        public string DescriptionMember { get => GetMember(2); set => SetMember(2, value); }

        /// <summary>
        /// Gets or sets the icon source property name. Empty looks for Icon.
        /// </summary>
        [Category("Data"), DefaultValue(""), Description("Icon source property name. Empty uses Icon when present.")]
        public string IconMember { get => GetMember(3); set => SetMember(3, value); }

        /// <summary>
        /// Gets or sets the tone property name. Empty looks for Tone.
        /// </summary>
        [Category("Data"), DefaultValue(""), Description("Tone property name. Accepts TimelineTone values or their names; empty looks for Tone.")]
        public string ToneMember { get => GetMember(4); set => SetMember(4, value); }

        /// <summary>
        /// Gets or sets the application tag property name. Empty looks for Tag.
        /// </summary>
        [Category("Data"), DefaultValue(""), Description("Server-only application data property name. Empty uses Tag when present.")]
        public string TagMember { get => GetMember(5); set => SetMember(5, value); }

        /// <summary>
        /// Gets or sets the hosted control property name. Empty looks for Content.
        /// </summary>
        [Category("Data"), DefaultValue(""), Description("Wisej control property name. Empty uses Content when present.")]
        public string ContentMember { get => GetMember(6); set => SetMember(6, value); }

        /// <summary>
        /// Gets or sets timestamp placement. The default is Left, mirrored in RTL.
        /// </summary>
        [Category("Appearance"), DefaultValue(TimelineTimePosition.Left), Description("Displays timestamps in a leading column, inline above the title, or hidden.")]
        public TimelineTimePosition TimePosition
        {
            get => timePosition;
            set { ValidateEnum(value); if (timePosition == value) return; timePosition = value; ViewChanged(); }
        }

        /// <summary>
        /// Gets or sets a .NET timestamp format. The default is HH:mm; formatting uses the current culture.
        /// </summary>
        /// <exception cref="FormatException">The format is invalid.</exception>
        [Category("Appearance"), DefaultValue("HH:mm"), Localizable(true), Description(".NET date/time format, evaluated on the server using the current culture.")]
        public string TimeFormat
        {
            get => timeFormat;
            set
            {
                ModernCompatibilityExtensions.ThrowIfNull(value, nameof(value));
                _ = DateTime.Now.ToString(value, CultureInfo.CurrentCulture);
                if (timeFormat == value) return;
                timeFormat = value;
                ViewChanged();
            }
        }

        /// <summary>
        /// Gets or sets whether adjacent items in a group are connected. The default is true.
        /// </summary>
        [Category("Appearance"), DefaultValue(true), Description("Draws a connector between neighboring activities within each day group.")]
        public bool ShowConnector
        {
            get => showConnector;
            set { if (showConnector == value) return; showConnector = value; ViewChanged(); }
        }

        /// <summary>
        /// Gets or sets date grouping. The default is None. ByDay never reorders entries.
        /// </summary>
        [Category("Appearance"), DefaultValue(TimelineGrouping.None), Description("Adds a date heading whenever consecutive activities change day, preserving item order.")]
        public TimelineGrouping Grouping
        {
            get => grouping;
            set { ValidateEnum(value); if (grouping == value) return; grouping = value; ViewChanged(); }
        }

        /// <summary>
        /// Gets or sets the positive maximum number of displayed items. The default is 100.
        /// </summary>
        /// <remarks>
        /// This is a display limit; the collection and bound source are not truncated.
        /// </remarks>
        [Category("Behavior"), DefaultValue(100), Description("Maximum displayed rows. Does not delete items or truncate the data source.")]
        public int MaxItems
        {
            get => maxItems;
            set { if (value < 1) throw new ArgumentOutOfRangeException(nameof(value)); if (maxItems == value) return; maxItems = value; ViewChanged(); }
        }

        /// <summary>
        /// Gets or sets whether more data can be requested. The default is true.
        /// </summary>
        /// <remarks>
        /// The button is shown when this property is true. Handle LoadMore or override OnLoadMore to supply older items.
        /// </remarks>
        [Category("Behavior"), DefaultValue(true), Description("Shows the Load more button when true, independently of attached event handlers.")]
        public bool HasMoreItems
        {
            get => hasMoreItems;
            set { if (hasMoreItems == value) return; hasMoreItems = value; ViewChanged(); }
        }

        /// <summary>
        /// Gets or sets the localized load-more button caption.
        /// </summary>
        /// <remarks>
        /// Null uses the built-in text for the current UI culture. An empty string suppresses the text.
        /// </remarks>
        [Category("Appearance"), DefaultValue(null), Localizable(true), Description("Overrides LoadMoreText. Null uses the built-in localized text; an empty string suppresses the text.")]
        public string LoadMoreText
        {
            get => loadMoreText;
            set { if (loadMoreText == value) return; loadMoreText = value; ViewChanged(); }
        }

        /// <summary>
        /// Gets the default timeline size of 420 by 280 pixels.
        /// </summary>
        protected override Size DefaultSize => new Size(420, 280);

        #endregion

        #region Methods

        /// <summary>
        /// Inserts an unbound item at the start. While bound, insert into the source list instead.
        /// </summary>
        /// <param name="item">Non-null activity not already owned by a collection.</param>
        /// <example>
        /// <code>
        /// <![CDATA[
        ///    timeline.Prepend(new TimelineItem(DateTime.Now, "New activity"));
        ///    // When bound, insert into the source instead of modifying Items:
        ///    var records = new System.ComponentModel.BindingList<TimelineItem>();
        ///    timeline.DataSource = records;
        ///    records.Insert(0, new TimelineItem(DateTime.Now, "New bound activity"));
        /// ]]>
        /// </code>
        /// </example>
        public void Prepend(TimelineItem item) => Items.Insert(0, item);

        /// <summary>
        /// Rebuilds items from the current source, for plain lists without change notifications.
        /// </summary>
        /// <example>
        /// <code>
        /// <![CDATA[
        ///    var records = new System.Collections.Generic.List<TimelineItem>();
        ///    timeline.DataSource = records;
        ///    records.Add(new TimelineItem(DateTime.Now, "Added to a plain list"));
        ///    timeline.RefreshData(); // List<T> does not notify when its structure changes.
        /// ]]>
        /// </code>
        /// </example>
        public void RefreshData()
        {
            if (dataSource == null) return;
            var list = ResolveList(dataSource, dataMember);
            var next = BuildItems(list);
            UnwireSource();
            boundList = list;
            Items.ReplaceAll(next);
            WireSource();
        }

        /// <summary>
        /// Unsubscribes from source and item notifications, then disposes hosted controls through Control.
        /// </summary>
        /// <param name="disposing">Whether managed resources should be released.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                UnwireSource();
                Items.Changed -= ItemsChanged;
                Items.Release();
                hosted.Clear();
            }
            base.Dispose(disposing);
        }

        #endregion

        #region Implementation

        private TimelineTimePosition timePosition;

        private TimelineGrouping grouping;

        private string timeFormat = "HH:mm", loadMoreText = null;

        private bool showConnector = true, hasMoreItems = true;

        private int maxItems = 100, revision;

        private object dataSource;

        private string dataMember = "";

        private readonly string[] members = new string[7];

        private IList boundList;

        private readonly List<INotifyPropertyChanged> observedRecords = new List<INotifyPropertyChanged>();

        private readonly HashSet<Control> hosted = new HashSet<Control>();

        private bool ShouldSerializeItems() => DataSource == null && Items.Count > 0;

        private void ItemsChanged(object sender, EventArgs e)
        {
            var contents = Items.Where(x => x.Content != null).Select(x => x.Content).ToHashSet();
            foreach (var control in hosted.Where(x => !contents.Contains(x)).ToArray())
            {
                Controls.Remove(control);
                hosted.Remove(control);
            }
            foreach (var control in contents)
                if (hosted.Add(control)) Controls.Add(control);
            ViewChanged();
        }

        private void ViewChanged() { revision = unchecked(revision + 1); UpdateView(); }

        private string GetMember(int index) => members[index] ?? "";

        private void SetMember(int index, string value)
        {
            value ??= "";
            if (GetMember(index) == value) return;
            string old = members[index];
            members[index] = value;
            try { RefreshData(); }
            catch { members[index] = old; throw; }
        }

        private static IList ResolveList(object source, string member)
        {
            if (source == null) return null;
            return ListBindingHelper.GetList(source, member) as IList ??
                throw new ArgumentException("DataSource and DataMember must resolve to an IList.", nameof(source));
        }

        private List<TimelineItem> BuildItems(IList list)
        {
            var result = new List<TimelineItem>();
            if (list == null) return result;
            string[] defaults = { "Time", "Title", "Description", "Icon", "Tone", "Tag", "Content" };
            var old = Items.Where(x => x.DataItem != null).GroupBy(x => x.DataItem, ModernReferenceEqualityComparer.Instance)
                .ToDictionary(g => g.Key, g => new Queue<TimelineItem>(g), ModernReferenceEqualityComparer.Instance);
            var contents = new HashSet<Control>();
            foreach (object record in list)
            {
                if (record == null) throw new ArgumentException("DataSource cannot contain null records.");
                var properties = TypeDescriptor.GetProperties(record);
                object Read(int index)
                {
                    string name = GetMember(index);
                    var property = properties.Find(name.Length == 0 ? defaults[index] : name, true);
                    if (property == null && name.Length != 0) throw new ArgumentException("Data member not found: " + name);
                    object value = property?.GetValue(record);
                    return value == DBNull.Value ? null : value;
                }
                object time = Read(0), tone = Read(4), content = Read(6);
                if (content != null && content is not Control) throw new ArgumentException("ContentMember must resolve to a Wisej control.");
                var item = new TimelineItem
                {
                    Time = time == null ? null : time is DateTimeOffset offset ? offset.DateTime : Convert.ToDateTime(time, CultureInfo.CurrentCulture),
                    Title = Convert.ToString(Read(1), CultureInfo.CurrentCulture),
                    Description = Convert.ToString(Read(2), CultureInfo.CurrentCulture),
                    Icon = Convert.ToString(Read(3), CultureInfo.CurrentCulture),
                    Tone = tone == null ? TimelineTone.Primary : ModernCompatibilityExtensions.ParseEnum<TimelineTone>(Convert.ToString(tone, CultureInfo.InvariantCulture), true),
                    Tag = Read(5), Content = (Control)content, DataItem = record
                };
                if (old.TryGetValue(record, out var matches) && matches.Count > 0) item.Key = matches.Dequeue().Key;
                if (item.Content != null)
                {
                    if (!contents.Add(item.Content)) throw new ArgumentException("Bound content controls cannot be shared by multiple records.");
                    if (item.Content.IsDisposed || ReferenceEquals(item.Content, this) || item.Content.Contains(this) ||
                        (item.Content.Parent != null && !ReferenceEquals(item.Content.Parent, this)))
                        throw new ArgumentException("Bound content must be an available control without another parent.");
                }
                result.Add(item);
            }
            return result;
        }

        private void WireSource()
        {
            if (dataSource is IComponent component) component.Disposed += SourceDisposed;
            if (boundList is IBindingList binding) binding.ListChanged += SourceListChanged;
            else
            {
                if (boundList is INotifyCollectionChanged observable) observable.CollectionChanged += SourceCollectionChanged;
                if (boundList != null)
                    foreach (var record in boundList.OfType<INotifyPropertyChanged>().Distinct<INotifyPropertyChanged>(ModernReferenceEqualityComparer.Instance))
                    {
                        observedRecords.Add(record);
                        record.PropertyChanged += SourceItemChanged;
                    }
            }
        }

        private void UnwireSource()
        {
            if (dataSource is IComponent component) component.Disposed -= SourceDisposed;
            if (boundList is IBindingList binding) binding.ListChanged -= SourceListChanged;
            else if (boundList is INotifyCollectionChanged observable) observable.CollectionChanged -= SourceCollectionChanged;
            foreach (var record in observedRecords) record.PropertyChanged -= SourceItemChanged;
            observedRecords.Clear();
        }

        private void SourceDisposed(object sender, EventArgs e) => DataSource = null;

        private void SourceListChanged(object sender, ListChangedEventArgs e) => RefreshData();

        private void SourceCollectionChanged(object sender, NotifyCollectionChangedEventArgs e) => RefreshData();

        private void SourceItemChanged(object sender, PropertyChangedEventArgs e) => RefreshData();

        private static void ValidateEnum<T>(T value) where T : struct, Enum
        {
            if (!value.IsDefined()) throw new InvalidEnumArgumentException(nameof(value), Convert.ToInt32(value), typeof(T));
        }

        // Resolves a current, displayed item before raising ItemClick (the web widget's "itemClick" event).
        private void ProcessItemClick(TimelineItem item)
        {
            if (!Enabled)
                return;

            for (int i = 0; i < Math.Min(MaxItems, Items.Count); i++)
            {
                if (ReferenceEquals(Items[i], item))
                {
                    OnItemClick(new TimelineItemEventArgs(Items[i], i, Items[i].DataItem));
                    break;
                }
            }
        }

        // Acknowledges the paging request before invoking application code (the web widget's "loadMore" event).
        private void ProcessLoadMore()
        {
            if (!Enabled || !HasMoreItems)
                return;

            ViewChanged(); // Acknowledges requests even when no data is added.
            OnLoadMore(EventArgs.Empty);
        }

        #endregion


    }
}
