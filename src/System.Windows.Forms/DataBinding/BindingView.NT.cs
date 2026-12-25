// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.ComponentModel;
using System.Globalization;

namespace System.Windows.Forms;

/// <summary>
///  A view of a list that can be sorted, filtered and searched: what a <see cref="Data.DataView"/> is for a table, for a
///  list of objects.
/// </summary>
/// <typeparam name="T">The type of the items.</typeparam>
/// <remarks>
///  <para>
///   Bind to the view instead of the list. Clicks on the column headers of a <see cref="DataGridView"/> then sort, and
///   <see cref="BindingSource.Sort"/>, <see cref="BindingSource.Filter"/> and
///   <see cref="BindingSource.Find(string, object)"/> work:
///  </para>
///  <code>
///   var view = new BindingView&lt;Customer&gt;(customers);
///   dataGridView1.DataSource = view;
///   view.Filter = "City = 'Rome' AND Orders > 10";     // or
///   view.ItemFilter = customer => customer.Orders > 10;
///  </code>
///  <para>
///   The order of the list doesn't change. Items added to or removed from the view are added to or removed from the list.
///   The view follows a list that raises <see cref="IBindingList.ListChanged"/> or
///   <see cref="Collections.Specialized.INotifyCollectionChanged.CollectionChanged"/>, and puts an item that changes in
///   its new place. After changes to another list, call <see cref="Refresh"/>.
///  </para>
/// </remarks>
[DebuggerDisplay("Count = {Count}")]
public class BindingView<[DynamicallyAccessedMembers(
    DynamicallyAccessedMemberTypes.PublicParameterlessConstructor | DynamicallyAccessedMemberTypes.PublicProperties)] T>
    : IBindingListView, IList<T>, ICancelAddNew, IRaiseItemChangedEvents, IDisposable
{
    private readonly IEnumerable<T> _source;
    private readonly IList _list;

    // The items in the order of the list, and those shown, in the order of the view.
    private readonly List<Entry> _entries = [];
    private readonly List<Entry> _view = [];

    private readonly CollectionChangeTracker? _tracker;
    private readonly Subscription? _subscription;
    private readonly bool _isNotified;
    private ListSortDescriptionCollection _sorts = new();
    private string? _filter;
    private BindingFilter? _parsedFilter;
    private Predicate<T>? _itemFilter;
    private Entry? _newEntry;
    private bool _addingNew;
    private bool _disposed;

    /// <summary>Initializes a view of a new <see cref="BindingList{T}"/>.</summary>
    public BindingView()
        : this(new BindingList<T>())
    {
    }

    /// <summary>Initializes a view of <paramref name="source"/>.</summary>
    /// <param name="source">
    ///  The list. The items of a sequence that is not an <see cref="IList"/> are copied, as a control does; the view
    ///  follows the sequence if it raises CollectionChanged.
    /// </param>
    public BindingView(IEnumerable<T> source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _source = source;
        _list = source as IList ?? SourceList.Create(source, forControl: true)!;
        if (_list is IBindingList { SupportsChangeNotification: true } bindingList)
        {
            _isNotified = true;
            _subscription = new Subscription(this, bindingList);
        }
        else
        {
            _tracker = CollectionChangeTracker.Create(_list, List_ListChanged);
            _isNotified = _tracker is not null;
        }

        Rebuild();
    }

    /// <summary>Occurs when the view, or an item in it, changes.</summary>
    public event ListChangedEventHandler? ListChanged;

    /// <summary>
    ///  Occurs before <see cref="AddNew"/> creates an item, if the list doesn't create its items itself.
    /// </summary>
    public event AddingNewEventHandler? AddingNew;

    /// <summary>Gets the list that this is a view of.</summary>
    public IEnumerable<T> Source => _source;

    /// <summary>Gets the number of items that the view shows.</summary>
    public int Count => _view.Count;

    /// <summary>Gets or sets the item at an index of the view.</summary>
    /// <param name="index">The index in the view.</param>
    public T this[int index]
    {
        get => _view[index].Item;
        set
        {
            int listIndex = GetListIndex(index);
            _list[listIndex] = value;
            Notify(ListChangedType.ItemChanged, listIndex);
        }
    }

    /// <summary>
    ///  Gets or sets the items to show, as an expression in the syntax of <see cref="Data.DataColumn.Expression"/>, such
    ///  as <c>Name LIKE 'A%' AND Age &gt;= 18</c>. <see langword="null"/> or an empty string shows all of them.
    /// </summary>
    /// <value>
    ///  The names are those of the properties of the items; a path goes in brackets, such as <c>[Address.City]</c>. The
    ///  value of an enumeration is its name, as text.
    /// </value>
    /// <exception cref="Data.InvalidExpressionException">The expression is not valid.</exception>
    /// <exception cref="ArgumentException">The items don't have one of the properties.</exception>
    public string? Filter
    {
        get => _filter;

        [RequiresUnreferencedCode(TrimmingConstants.BindingListViewFilterMessage)]
        set
        {
            if (_filter == value)
            {
                return;
            }

            _parsedFilter = string.IsNullOrWhiteSpace(value)
                ? null
                : new BindingFilter(value, ListBindingHelper.GetListItemProperties(_list), GetItemType());
            _filter = value;
            Rebuild();
        }
    }

    /// <summary>
    ///  Gets or sets the method that tells whether to show an item; <see langword="null"/> shows all of them. With
    ///  <see cref="Filter"/> too, an item is shown if both allow it.
    /// </summary>
    /// <remarks>
    ///  <para>When the result changes for another reason than a change of the item, call <see cref="Refresh"/>.</para>
    /// </remarks>
    public Predicate<T>? ItemFilter
    {
        get => _itemFilter;
        set
        {
            if (_itemFilter != value)
            {
                _itemFilter = value;
                Rebuild();
            }
        }
    }

    /// <summary>Shows all the items: removes <see cref="Filter"/> and <see cref="ItemFilter"/>.</summary>
    public void RemoveFilter()
    {
        if (_filter is not null || _itemFilter is not null)
        {
            _filter = null;
            _parsedFilter = null;
            _itemFilter = null;
            Rebuild();
        }
    }

    /// <summary>Gets whether the view is sorted.</summary>
    public bool IsSorted => _sorts.Count > 0;

    /// <summary>Gets the properties that the view is sorted by.</summary>
    public ListSortDescriptionCollection SortDescriptions => _sorts;

    /// <summary>Gets the first property that the view is sorted by.</summary>
    public PropertyDescriptor? SortProperty => IsSorted ? _sorts[0]!.PropertyDescriptor : null;

    /// <summary>Gets the direction of <see cref="SortProperty"/>.</summary>
    public ListSortDirection SortDirection => IsSorted ? _sorts[0]!.SortDirection : ListSortDirection.Ascending;

    /// <summary>Sorts the view by a property.</summary>
    /// <param name="propertyName">The name of the property, or a path such as <c>Address.City</c>.</param>
    /// <param name="direction">The direction.</param>
    /// <exception cref="ArgumentException">The items don't have this property.</exception>
    public void ApplySort(string propertyName, ListSortDirection direction = ListSortDirection.Ascending)
        => ApplySort(GetProperty(propertyName), direction);

    /// <summary>Sorts the view by a property.</summary>
    /// <param name="property">The property.</param>
    /// <param name="direction">The direction.</param>
    public void ApplySort(PropertyDescriptor property, ListSortDirection direction)
    {
        ArgumentNullException.ThrowIfNull(property);
        ApplySort(new ListSortDescriptionCollection([new ListSortDescription(property, direction)]));
    }

    /// <summary>Sorts the view by several properties. Items with equal values stay in the order of the list.</summary>
    /// <param name="sorts">The properties and their directions.</param>
    public void ApplySort(ListSortDescriptionCollection sorts)
    {
        ArgumentNullException.ThrowIfNull(sorts);
        _sorts = sorts;
        Rebuild();
    }

    /// <summary>Shows the items in the order of the list.</summary>
    public void RemoveSort()
    {
        if (IsSorted)
        {
            _sorts = new();
            Rebuild();
        }
    }

    /// <summary>Finds the first item with a value.</summary>
    /// <param name="propertyName">The name of the property, or a path such as <c>Address.City</c>.</param>
    /// <param name="key">The value.</param>
    /// <returns>The index in the view, or -1.</returns>
    /// <exception cref="ArgumentException">The items don't have this property.</exception>
    public int Find(string propertyName, object? key) => FindCore(GetProperty(propertyName), key);

    /// <summary>Filters and sorts the items again, after changes that the list and the items don't report.</summary>
    public void Refresh()
    {
        if (_list is ISourceList sourceList)
        {
            sourceList.Reload();
        }

        Rebuild();
    }

    /// <summary>
    ///  Adds a new item, at the end of the view until <see cref="EndNew"/> puts it in its place.
    /// </summary>
    /// <returns>The item.</returns>
    /// <exception cref="InvalidOperationException">The list takes no new items.</exception>
    public T AddNew()
    {
        if (!AllowNew)
        {
            throw new InvalidOperationException(SR.BindingSourceBindingListWrapperAddToReadOnlyList);
        }

        EndPendingNew();
        _addingNew = true;
        try
        {
            if (_list is IBindingList bindingList)
            {
                object? added = bindingList.AddNew();
                if (!_isNotified)
                {
                    Notify(ListChangedType.ItemAdded, _list.Count - 1);
                }

                return (T)added!;
            }

            AddingNewEventArgs e = new();
            AddingNew?.Invoke(this, e);
            T item = e.NewObject is T created ? created : Activator.CreateInstance<T>();
            int index = _list.Add(item);
            Notify(ListChangedType.ItemAdded, index);
            return item;
        }
        finally
        {
            _addingNew = false;
        }
    }

    /// <summary>Removes the item that <see cref="AddNew"/> added, if it is not committed yet.</summary>
    /// <param name="itemIndex">The index of the item in the view.</param>
    public void CancelNew(int itemIndex)
    {
        if (_newEntry is null || itemIndex < 0 || itemIndex >= Count || _view[itemIndex] != _newEntry)
        {
            return;
        }

        int listIndex = _entries.IndexOf(_newEntry);
        _newEntry = null;
        if (_list is ICancelAddNew cancelAddNew)
        {
            cancelAddNew.CancelNew(listIndex);
        }
        else
        {
            _list.RemoveAt(listIndex);
            Notify(ListChangedType.ItemDeleted, listIndex);
        }
    }

    /// <summary>
    ///  Commits the item that <see cref="AddNew"/> added. An item whose edit ends goes to its new place in the view.
    /// </summary>
    /// <param name="itemIndex">The index of the item in the view.</param>
    public void EndNew(int itemIndex)
    {
        if (itemIndex < 0 || itemIndex >= Count)
        {
            return;
        }

        Entry entry = _view[itemIndex];
        bool isNew = entry == _newEntry;
        if (isNew)
        {
            _newEntry = null;
            (_list as ICancelAddNew)?.EndNew(_entries.IndexOf(entry));
        }

        if (isNew || !RaisesItemChangedEvents)
        {
            PlaceAgain(entry, isChanged: false);
        }
    }

    /// <summary>Gets whether <see cref="AddNew"/> can add an item.</summary>
    public bool AllowNew => _list is IBindingList bindingList
        ? bindingList.AllowNew
        : !_list.IsReadOnly && !_list.IsFixedSize
            && (AddingNew is not null || typeof(T).IsValueType || typeof(T).GetConstructor(Type.EmptyTypes) is not null);

    /// <summary>Gets whether the items can be edited.</summary>
    public bool AllowEdit => _list is IBindingList bindingList ? bindingList.AllowEdit : !_list.IsReadOnly;

    /// <summary>Gets whether items can be removed.</summary>
    public bool AllowRemove => _list is IBindingList bindingList
        ? bindingList.AllowRemove
        : !_list.IsReadOnly && !_list.IsFixedSize;

    /// <summary>
    ///  Gets whether the changes of the properties of the items raise <see cref="ListChanged"/>.
    /// </summary>
    public bool RaisesItemChangedEvents => _list switch
    {
        IRaiseItemChangedEvents raises => raises.RaisesItemChangedEvents,
        IBindingList => true,
        _ => _tracker is not null && typeof(INotifyPropertyChanged).IsAssignableFrom(typeof(T)),
    };

    /// <summary>Adds an item to the list. The view shows it in its place, if the filter allows it.</summary>
    /// <param name="item">The item.</param>
    public void Add(T item) => ((IList)this).Add(item);

    /// <summary>
    ///  Inserts an item in the list, before the item that is at an index of the view.
    /// </summary>
    /// <param name="index">The index in the view. In a sorted view, the item goes to its own place.</param>
    /// <param name="item">The item.</param>
    public void Insert(int index, T item)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, Count);
        int listIndex = index == Count ? _list.Count : GetListIndex(index);
        _list.Insert(listIndex, item);
        Notify(ListChangedType.ItemAdded, listIndex);
    }

    /// <summary>Removes an item that the view shows from the list.</summary>
    /// <param name="item">The item.</param>
    /// <returns>Whether the view had the item.</returns>
    public bool Remove(T item)
    {
        int index = IndexOf(item);
        if (index >= 0)
        {
            RemoveAt(index);
        }

        return index >= 0;
    }

    /// <summary>Removes the item at an index of the view from the list.</summary>
    /// <param name="index">The index in the view.</param>
    public void RemoveAt(int index)
    {
        int listIndex = GetListIndex(index);
        _list.RemoveAt(listIndex);
        Notify(ListChangedType.ItemDeleted, listIndex);
    }

    /// <summary>
    ///  Removes the items that the view shows from the list. The items that the filter hides stay.
    /// </summary>
    public void Clear()
    {
        if (_view.Count == _entries.Count)
        {
            _list.Clear();
            Notify(ListChangedType.Reset, -1);
            return;
        }

        for (int i = Count - 1; i >= 0; i--)
        {
            RemoveAt(i);
        }
    }

    /// <summary>Gets the index of an item in the view, or -1.</summary>
    /// <param name="item">The item.</param>
    public int IndexOf(T item) => _view.FindIndex(entry => EqualityComparer<T>.Default.Equals(entry.Item, item));

    /// <summary>Gets whether the view shows an item.</summary>
    /// <param name="item">The item.</param>
    public bool Contains(T item) => IndexOf(item) >= 0;

    /// <summary>Copies the items to an array, in the order of the view.</summary>
    /// <param name="array">The array.</param>
    /// <param name="arrayIndex">The index of the first item in the array.</param>
    public void CopyTo(T[] array, int arrayIndex) => ((ICollection)this).CopyTo(array, arrayIndex);

    /// <summary>Enumerates the items in the order of the view.</summary>
    public IEnumerator<T> GetEnumerator() => _view.Select(entry => entry.Item).GetEnumerator();

    /// <summary>Stops following the list.</summary>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc cref="Dispose()"/>
    /// <param name="disposing">Whether <see cref="Dispose()"/> was called.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _subscription?.Detach();
            _tracker?.Dispose();
            if (_list != _source)
            {
                (_list as ISourceList)?.Release();
            }
        }
    }

    /// <summary>Raises <see cref="ListChanged"/>.</summary>
    /// <param name="e">The change.</param>
    protected virtual void OnListChanged(ListChangedEventArgs e) => ListChanged?.Invoke(this, e);

    bool ICollection<T>.IsReadOnly => _list.IsReadOnly;
    bool IList.IsReadOnly => _list.IsReadOnly;
    bool IList.IsFixedSize => _list.IsFixedSize;
    bool ICollection.IsSynchronized => false;
    object ICollection.SyncRoot => _list.SyncRoot;
    bool IBindingList.SupportsChangeNotification => true;
    bool IBindingList.SupportsSearching => true;
    bool IBindingList.SupportsSorting => true;
    bool IBindingListView.SupportsAdvancedSorting => true;
    bool IBindingListView.SupportsFiltering => true;

    object? IList.this[int index]
    {
        get => this[index];
        set => this[index] = (T)value!;
    }

    int IList.Add(object? value)
    {
        int listIndex = _list.Add((T)value!);
        Notify(ListChangedType.ItemAdded, listIndex);
        return listIndex >= 0 && listIndex < _entries.Count ? _view.IndexOf(_entries[listIndex]) : -1;
    }

    bool IList.Contains(object? value) => ((IList)this).IndexOf(value) >= 0;
    int IList.IndexOf(object? value) => value is T or null ? IndexOf((T)value!) : -1;
    void IList.Insert(int index, object? value) => Insert(index, (T)value!);

    void IList.Remove(object? value)
    {
        if (value is T or null)
        {
            Remove((T)value!);
        }
    }

    void ICollection.CopyTo(Array array, int index)
    {
        ArgumentNullException.ThrowIfNull(array);
        foreach (Entry entry in _view)
        {
            array.SetValue(entry.Item, index++);
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    object? IBindingList.AddNew() => AddNew();
    int IBindingList.Find(PropertyDescriptor property, object key) => FindCore(property, key);
    void IBindingList.AddIndex(PropertyDescriptor property) { }
    void IBindingList.RemoveIndex(PropertyDescriptor property) { }

    private int FindCore(PropertyDescriptor property, object? key)
    {
        ArgumentNullException.ThrowIfNull(property);
        return _view.FindIndex(entry => Equals(property.GetValue(entry.Item), key));
    }

    private Type GetItemType() => typeof(T) == typeof(object) ? ItemMembers.GetItemType(_list) ?? typeof(T) : typeof(T);

    private PropertyDescriptor GetProperty(string name)
        => ItemMembers.Find(ListBindingHelper.GetListItemProperties(_list), GetItemType(), name)
            ?? throw new ArgumentException(string.Format(SR.DataSourceDataMemberPropNotFound, name));

    private int GetListIndex(int index) => _entries.IndexOf(_view[index]);

    private void EndPendingNew()
    {
        if (_newEntry is not null)
        {
            EndNew(_view.IndexOf(_newEntry));
        }
    }

    // A change made through the view: a list with events has reported it already.
    private void Notify(ListChangedType type, int listIndex)
    {
        if (!_isNotified)
        {
            List_ListChanged(_list, new ListChangedEventArgs(type, listIndex));
        }
    }

    private void List_ListChanged(object? sender, ListChangedEventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        switch (e.ListChangedType)
        {
            case ListChangedType.ItemAdded when _list.Count == _entries.Count + 1 && IsListIndex(e.NewIndex):
                Entry added = new((T)_list[e.NewIndex]!);
                _entries.Insert(e.NewIndex, added);
                if (_addingNew)
                {
                    _newEntry = added;
                }

                if (_addingNew || IsShown(added))
                {
                    InsertInView(added);
                    OnListChanged(new ListChangedEventArgs(ListChangedType.ItemAdded, _view.IndexOf(added)));
                }

                break;

            case ListChangedType.ItemDeleted when _list.Count == _entries.Count - 1 && e.NewIndex >= 0 && e.NewIndex < _entries.Count:
                Entry deleted = _entries[e.NewIndex];
                _entries.RemoveAt(e.NewIndex);
                RemoveFromView(deleted);
                break;

            case ListChangedType.ItemChanged when _list.Count == _entries.Count && IsListIndex(e.NewIndex):
                Entry changed = _entries[e.NewIndex];
                changed.Item = (T)_list[e.NewIndex]!;
                PlaceAgain(changed, isChanged: true, e.PropertyDescriptor);
                break;

            case ListChangedType.ItemMoved when _list.Count == _entries.Count && IsListIndex(e.NewIndex) && IsListIndex(e.OldIndex):
                Entry moved = _entries[e.OldIndex];
                _entries.RemoveAt(e.OldIndex);
                _entries.Insert(e.NewIndex, moved);
                PlaceAgain(moved, isChanged: false);
                break;

            case ListChangedType.PropertyDescriptorAdded or ListChangedType.PropertyDescriptorChanged or ListChangedType.PropertyDescriptorDeleted:
                OnListChanged(new ListChangedEventArgs(e.ListChangedType, e.PropertyDescriptor));
                break;

            case ListChangedType.ItemAdded when _list.Count == _entries.Count:
                // DataView reports a new row again when it is committed.
                break;

            default:
                Rebuild(e);
                break;
        }
    }

    private bool IsListIndex(int index) => index >= 0 && index < _list.Count;

    private bool IsShown(Entry entry)
        => (_itemFilter is null || _itemFilter(entry.Item)) && (_parsedFilter is null || _parsedFilter.Matches(entry.Item));

    private void Rebuild(ListChangedEventArgs? e = null)
    {
        Entry? newEntry = _newEntry;
        T? newItem = newEntry is null ? default : newEntry.Item;
        _newEntry = null;
        _entries.Clear();
        _view.Clear();
        int order = 0;
        foreach (object? item in _list)
        {
            Entry entry = new((T)item!) { Order = order++ };
            _entries.Add(entry);
            if (newEntry is not null && !typeof(T).IsValueType && ReferenceEquals(item, newItem))
            {
                _newEntry = entry;
                newEntry = null;
            }
            else if (IsShown(entry))
            {
                entry.Keys = GetKeys(entry.Item);
                _view.Add(entry);
            }
        }

        if (IsSorted)
        {
            _view.Sort((left, right) => Compare(left, right) is var result and not 0 ? result : left.Order - right.Order);
        }

        if (_newEntry is not null)
        {
            _view.Add(_newEntry);
        }

        OnListChanged(e is { ListChangedType: ListChangedType.Reset } ? e : new ListChangedEventArgs(ListChangedType.Reset, -1));
    }

    private void RemoveFromView(Entry entry)
    {
        if (entry == _newEntry)
        {
            _newEntry = null;
        }

        int index = _view.IndexOf(entry);
        if (index >= 0)
        {
            _view.RemoveAt(index);
            OnListChanged(new ListChangedEventArgs(ListChangedType.ItemDeleted, index));
        }
    }

    private void PlaceAgain(Entry entry, bool isChanged, PropertyDescriptor? property = null)
    {
        int oldIndex = _view.IndexOf(entry);
        if (entry == _newEntry)
        {
            // Until it is committed, it stays where it is.
            OnListChanged(new ListChangedEventArgs(ListChangedType.ItemChanged, oldIndex, property));
            return;
        }

        if (!IsShown(entry))
        {
            RemoveFromView(entry);
            return;
        }

        if (oldIndex >= 0)
        {
            _view.RemoveAt(oldIndex);
        }

        int index = InsertInView(entry);
        if (oldIndex < 0)
        {
            OnListChanged(new ListChangedEventArgs(ListChangedType.ItemAdded, index));
            return;
        }

        if (index != oldIndex)
        {
            OnListChanged(new ListChangedEventArgs(ListChangedType.ItemMoved, index, oldIndex));
        }

        if (isChanged)
        {
            OnListChanged(new ListChangedEventArgs(ListChangedType.ItemChanged, _view.IndexOf(entry), property));
        }
    }

    private int InsertInView(Entry entry)
    {
        int count = _view.Count - (_newEntry is not null && _newEntry != entry && _view.Count > 0 && _view[^1] == _newEntry ? 1 : 0);
        int index = count;
        entry.Keys = GetKeys(entry.Item);
        if (entry != _newEntry)
        {
            // Equal items stay in the order of the list. Most items are added at its end.
            int listIndex = -1;
            int low = 0;
            while (low < index)
            {
                int middle = (low + index) / 2;
                int result = Compare(entry, _view[middle]);
                if (result == 0)
                {
                    if (listIndex < 0)
                    {
                        listIndex = _entries.LastIndexOf(entry);
                    }

                    result = listIndex == _entries.Count - 1 ? 1 : listIndex - _entries.IndexOf(_view[middle]);
                }

                if (result < 0)
                {
                    index = middle;
                }
                else
                {
                    low = middle + 1;
                }
            }
        }

        _view.Insert(index, entry);
        return index;
    }

    private object?[] GetKeys(T item)
    {
        if (!IsSorted)
        {
            return [];
        }

        object?[] keys = new object?[_sorts.Count];
        for (int i = 0; i < keys.Length; i++)
        {
            keys[i] = _sorts[i]!.PropertyDescriptor?.GetValue(item);
        }

        return keys;
    }

    private int Compare(Entry left, Entry right)
    {
        for (int i = 0; i < left.Keys.Length; i++)
        {
            int result = CompareValues(left.Keys[i], right.Keys[i]);
            if (result != 0)
            {
                return _sorts[i]!.SortDirection == ListSortDirection.Descending ? -result : result;
            }
        }

        return 0;
    }

    private static int CompareValues(object? left, object? right)
    {
        bool leftIsNull = left is null or DBNull;
        bool rightIsNull = right is null or DBNull;
        if (leftIsNull || rightIsNull)
        {
            return leftIsNull == rightIsNull ? 0 : leftIsNull ? -1 : 1;
        }

        if (left is not string && left is IComparable comparable && left.GetType() == right!.GetType())
        {
            return Math.Sign(comparable.CompareTo(right));
        }

        return Math.Sign(string.Compare(left!.ToString(), right!.ToString(), ignoreCase: true, CultureInfo.CurrentCulture));
    }

    /// <summary>An item of the list. The same item can be in the list more than once.</summary>
    private sealed class Entry(T item)
    {
        public T Item { get; set; } = item;
        public object?[] Keys { get; set; } = [];
        public int Order { get; set; }
    }

    /// <summary>What the list references, so that it doesn't keep the view and the bound controls alive.</summary>
    private sealed class Subscription
    {
        private readonly WeakReference<BindingView<T>> _view;
        private readonly IBindingList _list;

        public Subscription(BindingView<T> view, IBindingList list)
        {
            _view = new(view);
            _list = list;
            list.ListChanged += List_ListChanged;
        }

        public void Detach() => _list.ListChanged -= List_ListChanged;

        private void List_ListChanged(object? sender, ListChangedEventArgs e)
        {
            if (_view.TryGetTarget(out BindingView<T>? view))
            {
                view.List_ListChanged(sender, e);
            }
            else
            {
                Detach();
            }
        }
    }
}
