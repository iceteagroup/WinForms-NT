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
    /// Displays a data-bound, fixed-height virtual window of ActionCard controls.
    /// </summary>
    /// <remarks>
    /// Only WindowSize cards exist at once; scrolling disposes outgoing cards and creates incoming cards.
    /// This virtualizes controls, not source data: the full IList remains available on the server.
    /// Use CardCreated to attach actions and content, storing persistent state in the source record.
    /// Content created for a card is disposed with that card when it leaves the window.
    /// </remarks>
    /// <example>
    /// <code>
    /// <![CDATA[
    ///    var list = new ActionCardList { Dock = DockStyle.Fill, ItemHeight = 108 };
    ///    list.DisplayMembers.Title = "Name";
    ///    list.CardCreated += (sender, e) =>
    ///    {
    ///        e.Card.Actions.Add(new CardAction { Name = "open", Text = "Open" });
    ///        e.Card.ActionClick += (s, a) => MessageBox.Show(e.DataItem.ToString());
    ///    };
    ///    list.DataSource = jobs; // IList, BindingList, DataTable, or BindingSource.
    ///    this.Controls.Add(list);
    /// ]]>
    /// </code>
    /// </example>
    [ToolboxItem(true)]
    [DefaultProperty(nameof(DataSource)), DefaultEvent(nameof(ItemClick))]
    [ComplexBindingProperties(nameof(DataSource), nameof(DataMember))]
    [Description("Displays a data-bound virtual window of fixed-height ActionCards.")]
    [Category("Modern")]
    public partial class ActionCardList : Control
    {
        private static readonly object s_cardCreatedEvent = new();
        private static readonly object s_itemClickEvent = new();
        private static readonly object s_dataSourceChangedEvent = new();

        #region Constructors

        /// <summary>
        /// Initializes an empty virtual list with a 32-card window.
        /// </summary>
        public ActionCardList()
        {
            DisplayMembers = new ActionCardDisplayMembers();
            DisplayMembers.PropertyChanged += MappingChanged;
            InitializeView();
        }

        #endregion

        #region Events

        /// <summary>
        /// Occurs after a card is created and mapped, before it enters the displayed window.
        /// </summary>
        /// <remarks>
        /// Add commands, content, and event handlers here. Do not retain the transient card after it leaves the
        /// window. Changing the source from this callback is not supported.
        /// </remarks>
        [Category("Data"), Description("Occurs when a transient card has been created and mapped.")]
        public event EventHandler<ActionCardListItemEventArgs> CardCreated
        {
            add => Events.AddHandler(s_cardCreatedEvent, value);
            remove => Events.RemoveHandler(s_cardCreatedEvent, value);
        }

        /// <summary>
        /// Occurs when a materialized card header is invoked.
        /// </summary>
        [Category("Action"), Description("Occurs when a visible card header is invoked.")]
        public event EventHandler<ActionCardListItemEventArgs> ItemClick
        {
            add => Events.AddHandler(s_itemClickEvent, value);
            remove => Events.RemoveHandler(s_itemClickEvent, value);
        }

        /// <summary>
        /// Occurs after DataSource changes.
        /// </summary>
        [Category("Property Changed"), Description("Occurs after DataSource changes.")]
        public event EventHandler DataSourceChanged
        {
            add => Events.AddHandler(s_dataSourceChangedEvent, value);
            remove => Events.RemoveHandler(s_dataSourceChangedEvent, value);
        }

        /// <summary>
        /// Raises CardCreated independently of event subscriptions.
        /// </summary>
        /// <param name="e">New card and source record.</param>
        protected virtual void OnCardCreated(ActionCardListItemEventArgs e) => ((EventHandler<ActionCardListItemEventArgs>)Events[s_cardCreatedEvent])?.Invoke(this, e);

        /// <summary>
        /// Raises ItemClick.
        /// </summary>
        /// <param name="e">Clicked card and source record.</param>
        protected virtual void OnItemClick(ActionCardListItemEventArgs e) => ((EventHandler<ActionCardListItemEventArgs>)Events[s_itemClickEvent])?.Invoke(this, e);

        /// <summary>
        /// Raises DataSourceChanged.
        /// </summary>
        /// <param name="e">Event data.</param>
        protected virtual void OnDataSourceChanged(EventArgs e) => ((EventHandler)Events[s_dataSourceChangedEvent])?.Invoke(this, e);

        #endregion

        #region Properties

        /// <summary>
        /// Gets or sets the source list, list source, BindingSource, or object resolved through DataMember.
        /// </summary>
        /// <remarks>
        /// Binding-list and collection notifications rebuild the current window. Plain lists require RefreshData.
        /// Source notifications must occur in the owning Wisej session. No data is sent beyond the materialized window.
        /// </remarks>
        [Category("Data"), DefaultValue(null), AttributeProvider(typeof(IListSource))]
        [Description("The data source resolved to an IList.")]
        [Design.DesignerActionList]
        public object DataSource
        {
            get => dataSource;
            set
            {
                if (ReferenceEquals(dataSource, value)) return;
                EnsureNotBuilding();
                var next = ResolveList(value, DataMember);
                var cards = BuildWindow(next, 0);
                UnwireSource();
                dataSource = value;
                boundList = next;
                WireSource();
                CommitWindow(cards, 0, true);
                OnDataSourceChanged(EventArgs.Empty);
            }
        }

        /// <summary>
        /// Gets or sets the list-valued member resolved from DataSource. Empty uses the source directly.
        /// </summary>
        [Category("Data"), DefaultValue("")]
        [Description("The list-valued member of DataSource.")]
        public string DataMember
        {
            get => dataMember;
            set
            {
                value ??= "";
                if (dataMember == value) return;
                EnsureNotBuilding();
                var next = ResolveList(DataSource, value);
                var cards = BuildWindow(next, 0);
                UnwireSource();
                dataMember = value;
                boundList = next;
                WireSource();
                CommitWindow(cards, 0, true);
            }
        }

        /// <summary>
        /// Gets the source property mappings. Set mappings before DataSource when possible.
        /// </summary>
        [Category("Data"), MergableProperty(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
        [Description("The source property mappings used by generated cards.")]
        public ActionCardDisplayMembers DisplayMembers { get; }

        /// <summary>
        /// Gets or sets each card's fixed height in pixels. The default is 108.
        /// </summary>
        /// <remarks>
        /// Fixed geometry permits accurate virtual scrolling. Choose a height that contains all card text and content.
        /// </remarks>
        [Category("Appearance"), DefaultValue(108)]
        [Description("The fixed card height in pixels.")]
        public int ItemHeight
        {
            get => itemHeight;
            set
            {
                if (value < 32 || value > 4096) throw new ArgumentOutOfRangeException(nameof(value), "Height must be between 32 and 4096 pixels.");
                if (itemHeight == value) return;
                itemHeight = value;
                foreach (var card in cards.Values) card.Height = value;
                InvalidateView();
            }
        }

        /// <summary>
        /// Gets or sets the gap between cards in pixels. The default is 8.
        /// </summary>
        [Category("Appearance"), DefaultValue(8)]
        [Description("The gap between cards in pixels.")]
        public int ItemSpacing
        {
            get => itemSpacing;
            set
            {
                if (value < 0 || value > 256) throw new ArgumentOutOfRangeException(nameof(value));
                if (itemSpacing == value) return;
                itemSpacing = value;
                InvalidateView();
            }
        }

        /// <summary>
        /// Gets or sets the maximum number of materialized cards, from 1 through 200. The default is 32.
        /// </summary>
        /// <remarks>
        /// The window must cover the viewport plus several offscreen rows. Increasing it reduces scroll requests
        /// at the cost of more server controls and DOM widgets; it never changes the source collection.
        /// </remarks>
        [Category("Behavior"), DefaultValue(32)]
        [Description("The maximum number of materialized cards, from 1 through 200.")]
        public int WindowSize
        {
            get => windowSize;
            set
            {
                if (value < 1 || value > 200) throw new ArgumentOutOfRangeException(nameof(value));
                if (windowSize == value) return;
                EnsureNotBuilding();
                int old = windowSize;
                windowSize = value;
                try { RefreshData(); }
                catch { windowSize = old; throw; }
            }
        }

        /// <summary>
        /// Gets the current number of source records.
        /// </summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int ItemCount => boundList?.Count ?? 0;

        /// <summary>
        /// Gets the current number of instantiated cards, never exceeding WindowSize.
        /// </summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int MaterializedCount => cards.Count;

        /// <summary>
        /// Gets the default list size.
        /// </summary>
        protected override Size DefaultSize => new Size(540, 420);

        #endregion

        #region Methods

        /// <summary>
        /// Rebuilds the current window after a plain source list or its records change.
        /// </summary>
        /// <remarks>
        /// Existing cards and content are disposed, and CardCreated runs for the refreshed window.
        /// The current scroll position is retained and clamped when the source becomes shorter.
        /// </remarks>
        public void RefreshData()
        {
            EnsureNotBuilding();
            var next = ResolveList(DataSource, DataMember);
            int start = ClampStart(windowStart, next?.Count ?? 0);
            var replacement = BuildWindow(next, start);
            UnwireSource();
            boundList = next;
            WireSource();
            CommitWindow(replacement, start, true);
        }

        /// <summary>
        /// Detaches source notifications and disposes the materialized card window.
        /// </summary>
        /// <param name="disposing">Whether managed resources are released.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                UnwireSource();
                DisplayMembers.PropertyChanged -= MappingChanged;
                cards.Clear();
            }
            base.Dispose(disposing);
        }

        #endregion

        #region Implementation

        private object dataSource;
        private IList boundList;
        private string dataMember = "";
        private int itemHeight = 108, itemSpacing = 8, windowSize = 32, windowStart, revision, lastRequest;
        private bool building;
        private Dictionary<int, ActionCard> cards = new Dictionary<int, ActionCard>();
        private readonly List<INotifyPropertyChanged> observedRecords = new List<INotifyPropertyChanged>();

        private static IList ResolveList(object source, string member)
        {
            if (source == null) return null;
            var list = ListBindingHelper.GetList(source, member);
            return list as IList ?? throw new ArgumentException("DataSource must resolve to an IList.");
        }

        private int ClampStart(int start, int count) => Math.Max(0, Math.Min(start, Math.Max(0, count - WindowSize)));
        private void EnsureNotBuilding() { if (building) throw new InvalidOperationException("Do not change the list while CardCreated is running."); }
        private void InvalidateView() { unchecked { revision++; } lastRequest = 0; UpdateView(); }
        private void MappingChanged(object sender, PropertyChangedEventArgs e) => RefreshData();
        private void SourceChanged(object sender, ListChangedEventArgs e) => RefreshData();
        private void CollectionChanged(object sender, NotifyCollectionChangedEventArgs e) => RefreshData();
        private void RecordChanged(object sender, PropertyChangedEventArgs e) => RefreshData();
        private void SourceDisposed(object sender, EventArgs e) { DataSource = null; }

        private Dictionary<int, ActionCard> BuildWindow(IList source, int start)
        {
            var result = new Dictionary<int, ActionCard>();
            building = true;
            try
            {
                int count = source?.Count ?? 0;
                for (int i = start; i < Math.Min(count, start + WindowSize); i++)
                {
                    object record = source[i] ?? throw new ArgumentException("DataSource cannot contain null records.");
                    var card = new ActionCard { Height = ItemHeight, TabIndex = i - start + 1, Record = record };
                    result.Add(i, card);
                    MapCard(card, record);
                    var args = new ActionCardListItemEventArgs(card, i, record);
                    card.Click += (s, e) => { if (!IsDisposed && !card.IsDisposed && cards.TryGetValue(args.Index, out var current) && ReferenceEquals(current, card)) OnItemClick(args); };
                    OnCardCreated(args);
                }
                return result;
            }
            catch { foreach (var card in result.Values) card.Dispose(); throw; }
            finally { building = false; }
        }

        private void MapCard(ActionCard card, object record)
        {
            var properties = TypeDescriptor.GetProperties(record);
            object Read(string name, string conventional)
            {
                var property = properties.Find(string.IsNullOrEmpty(name) ? conventional : name, true);
                if (property == null && name.Length != 0) throw new ArgumentException("Data member not found: " + name);
                object value = property?.GetValue(record);
                return value == DBNull.Value ? null : value;
            }
            card.Title = Convert.ToString(Read(DisplayMembers.Title, "Title"), CultureInfo.CurrentCulture);
            card.Description = Convert.ToString(Read(DisplayMembers.Description, "Description"), CultureInfo.CurrentCulture);
            card.Meta = Convert.ToString(Read(DisplayMembers.Meta, "Meta"), CultureInfo.CurrentCulture);
            card.Icon = Convert.ToString(Read(DisplayMembers.Icon, "Icon"), CultureInfo.CurrentCulture);
            card.Badge = Convert.ToString(Read(DisplayMembers.Badge, "Badge"), CultureInfo.CurrentCulture);
            object iconTone = Read(DisplayMembers.IconTone, "IconTone"), badgeTone = Read(DisplayMembers.BadgeTone, "BadgeTone");
            if (iconTone != null) card.IconTone = ModernCompatibilityExtensions.ParseEnum<ActionCardTone>(Convert.ToString(iconTone, CultureInfo.InvariantCulture), true);
            if (badgeTone != null) card.BadgeTone = ModernCompatibilityExtensions.ParseEnum<ActionCardTone>(Convert.ToString(badgeTone, CultureInfo.InvariantCulture), true);
        }

        private void CommitWindow(Dictionary<int, ActionCard> next, int start, bool invalidate)
        {
            var old = cards;
            cards = next;
            windowStart = start;
            foreach (var card in old.Values)
                if (!next.ContainsValue(card)) { Controls.Remove(card); card.Dispose(); }
            foreach (var pair in next)
            {
                pair.Value.TabIndex = pair.Key - start + 1;
                if (!ReferenceEquals(pair.Value.Parent, this)) Controls.Add(pair.Value);
            }
            if (invalidate) InvalidateView(); else UpdateView();
        }

        private void WireSource()
        {
            if (dataSource is IComponent component) component.Disposed += SourceDisposed;
            if (boundList is IBindingList binding) binding.ListChanged += SourceChanged;
            else
            {
                if (boundList is INotifyCollectionChanged observable) observable.CollectionChanged += CollectionChanged;
                if (boundList != null)
                    foreach (var record in boundList.OfType<INotifyPropertyChanged>().Distinct<INotifyPropertyChanged>(ModernReferenceEqualityComparer.Instance))
                    {
                        observedRecords.Add(record);
                        record.PropertyChanged += RecordChanged;
                    }
            }
        }

        private void UnwireSource()
        {
            if (dataSource is IComponent component) component.Disposed -= SourceDisposed;
            if (boundList is IBindingList binding) binding.ListChanged -= SourceChanged;
            if (boundList is INotifyCollectionChanged observable) observable.CollectionChanged -= CollectionChanged;
            foreach (var record in observedRecords) record.PropertyChanged -= RecordChanged;
            observedRecords.Clear();
        }

        // The web widget's "rangeChanged" event: the scroll position needs the window to start at another record.
        private void ProcessRange(int start)
        {
            int request = lastRequest + 1;
            if (!Enabled || IsDisposed || building || start < 0 || (start >= ItemCount && !(start == 0 && ItemCount == 0)))
                return;
            start = ClampStart(start, ItemCount);
            if (start == windowStart) { lastRequest = request; UpdateView(); return; }
            // Build only missing cards, keeping overlapping controls and their local state alive.
            var next = new Dictionary<int, ActionCard>();
            var created = new List<ActionCard>();
            building = true;
            try
            {
                for (int i = start; i < Math.Min(ItemCount, start + WindowSize); i++)
                {
                    if (!cards.TryGetValue(i, out var card))
                    {
                        object record = boundList[i] ?? throw new ArgumentException("DataSource cannot contain null records.");
                        card = new ActionCard { Height = ItemHeight, Record = record };
                        created.Add(card);
                        MapCard(card, record);
                        var eventArgs = new ActionCardListItemEventArgs(card, i, record);
                        card.Click += (s, a) => { if (!IsDisposed && !eventArgs.Card.IsDisposed && cards.TryGetValue(eventArgs.Index, out var current) && ReferenceEquals(current, eventArgs.Card)) OnItemClick(eventArgs); };
                        OnCardCreated(eventArgs);
                    }
                    next.Add(i, card);
                }
            }
            catch { foreach (var card in created) card.Dispose(); throw; }
            finally { building = false; }
            lastRequest = request;
            CommitWindow(next, start, false);
        }

        #endregion


    }
}
