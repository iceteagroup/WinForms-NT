// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;

namespace System.Windows.Forms;

/// <summary>
///  Turns the changes of a list that raises <see cref="INotifyCollectionChanged.CollectionChanged"/> (such as an
///  <see cref="Collections.ObjectModel.ObservableCollection{T}"/>), and those of its items, into the ListChanged
///  events that data binding works with, as a <see cref="BindingList{T}"/> raises them.
/// </summary>
/// <remarks>
///  <para>
///   The list and its items don't keep the tracker, and so the bound controls, alive: they reference a
///   <see cref="Subscription"/>, which has a weak reference to the tracker.
///  </para>
///  <para>
///   The changes that another thread makes to a list bound on the user interface thread are reported on the user
///   interface thread: applications that fill the list on a worker thread must not have their controls updated there.
///  </para>
/// </remarks>
internal sealed class CollectionChangeTracker : IDisposable
{
    /// <summary>
    ///  The event of a change that has no ListChanged event of its own. Unlike other resets, it doesn't ask to read the
    ///  values of the current item again.
    /// </summary>
    internal static readonly ListChangedEventArgs Reset = new(ListChangedType.Reset, -1);

    private readonly IList _list;
    private readonly ListChangedEventHandler _listChanged;
    private readonly Subscription _subscription;
    private readonly Thread _thread = Thread.CurrentThread;
    private int _resetPending;
    private bool _disposed;

    private CollectionChangeTracker(IList list, INotifyCollectionChanged source, ListChangedEventHandler listChanged)
    {
        _list = list;
        _listChanged = listChanged;
        _subscription = new Subscription(this, list, source);
    }

    /// <summary>
    ///  Starts to track <paramref name="list"/>, or returns <see langword="null"/> when it raises no CollectionChanged
    ///  event or is an <see cref="IBindingList"/>, which has its own event.
    /// </summary>
    public static CollectionChangeTracker? Create(IList? list, ListChangedEventHandler listChanged)
        => list is INotifyCollectionChanged source and not IBindingList
            ? new CollectionChangeTracker(list, source, listChanged)
            : null;

    /// <summary>An item whose changes are not reported, because the owner of the tracker listens to it itself.</summary>
    public object? IgnoredItem { get; set; }

    public void Dispose()
    {
        _disposed = true;
        _subscription.Detach();
    }

    private void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        if (!IsOnOtherThread)
        {
            // With a reset on its way, the listeners don't know the current indexes.
            _listChanged(_list, IsResetPending ? Reset : ToListChanged(e));
        }
        else if (Interlocked.Exchange(ref _resetPending, 1) == 0)
        {
            // The list may have changed again when this runs, so the index of the change would be of no use.
            NTDispatcher.Post(() =>
            {
                Volatile.Write(ref _resetPending, 0);
                if (!_disposed)
                {
                    _listChanged(_list, Reset);
                }
            });
        }
    }

    private void OnItemChanged(object item)
    {
        if (IsOnOtherThread)
        {
            NTDispatcher.Post(() => RaiseItemChanged(item));
        }
        else
        {
            RaiseItemChanged(item);
        }
    }

    private void RaiseItemChanged(object item)
    {
        if (_disposed || IsResetPending || ReferenceEquals(item, IgnoredItem))
        {
            return;
        }

        // By reference: items such as records may be equal to each other. An item can be in the list more than once.
        for (int i = 0; i < _list.Count; i++)
        {
            if (ReferenceEquals(_list[i], item))
            {
                _listChanged(_list, new ListChangedEventArgs(ListChangedType.ItemChanged, i));
            }
        }
    }

    private bool IsResetPending => Volatile.Read(ref _resetPending) != 0;

    private bool IsOnOtherThread => !NTDispatcher.IsUIThread && _thread == NTDispatcher.UIThread;

    private static ListChangedEventArgs ToListChanged(NotifyCollectionChangedEventArgs e) => e.Action switch
    {
        NotifyCollectionChangedAction.Add when e is { NewItems.Count: 1, NewStartingIndex: >= 0 }
            => new(ListChangedType.ItemAdded, e.NewStartingIndex),
        NotifyCollectionChangedAction.Remove when e is { OldItems.Count: 1, OldStartingIndex: >= 0 }
            => new(ListChangedType.ItemDeleted, e.OldStartingIndex),
        NotifyCollectionChangedAction.Replace when e is { NewItems.Count: 1, OldItems.Count: 1, NewStartingIndex: >= 0 }
            => new(ListChangedType.ItemChanged, e.NewStartingIndex),
        NotifyCollectionChangedAction.Move when e is { NewItems.Count: 1, NewStartingIndex: >= 0, OldStartingIndex: >= 0 }
            => new(ListChangedType.ItemMoved, e.NewStartingIndex, e.OldStartingIndex),

        // Several items at once (ListChanged has no such event), or an unknown index.
        _ => Reset,
    };

    /// <summary>What the list and its items reference.</summary>
    private sealed class Subscription
    {
        private readonly WeakReference<CollectionChangeTracker> _tracker;
        private readonly IList _list;
        private readonly INotifyCollectionChanged _source;

        // The items listened to, and how many times each one is in the list.
        private readonly Dictionary<INotifyPropertyChanged, int> _items = new(ReferenceEqualityComparer.Instance);

        public Subscription(CollectionChangeTracker tracker, IList list, INotifyCollectionChanged source)
        {
            _tracker = new(tracker);
            _list = list;
            _source = source;
            source.CollectionChanged += Source_CollectionChanged;
            AddItems(list);
        }

        public void Detach()
        {
            _source.CollectionChanged -= Source_CollectionChanged;
            RemoveAllItems();
        }

        private void Source_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (!_tracker.TryGetTarget(out CollectionChangeTracker? tracker))
            {
                Detach();
                return;
            }

            if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                RemoveAllItems();
                AddItems(_list);
            }
            else if (e.Action != NotifyCollectionChangedAction.Move)
            {
                RemoveItems(e.OldItems);
                AddItems(e.NewItems);
            }

            tracker.OnCollectionChanged(e);
        }

        private void Item_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (!_tracker.TryGetTarget(out CollectionChangeTracker? tracker))
            {
                Detach();
            }
            else if (sender is not null)
            {
                tracker.OnItemChanged(sender);
            }
        }

        private void AddItems(IList? items)
        {
            if (items is null)
            {
                return;
            }

            lock (_items)
            {
                foreach (object? item in items)
                {
                    if (item is INotifyPropertyChanged notify)
                    {
                        if (!_items.TryGetValue(notify, out int count))
                        {
                            notify.PropertyChanged += Item_PropertyChanged;
                        }

                        _items[notify] = count + 1;
                    }
                }
            }
        }

        private void RemoveItems(IList? items)
        {
            if (items is null)
            {
                return;
            }

            lock (_items)
            {
                foreach (object? item in items)
                {
                    if (item is INotifyPropertyChanged notify && _items.TryGetValue(notify, out int count))
                    {
                        if (count > 1)
                        {
                            _items[notify] = count - 1;
                        }
                        else
                        {
                            _items.Remove(notify);
                            notify.PropertyChanged -= Item_PropertyChanged;
                        }
                    }
                }
            }
        }

        private void RemoveAllItems()
        {
            lock (_items)
            {
                foreach (INotifyPropertyChanged item in _items.Keys)
                {
                    item.PropertyChanged -= Item_PropertyChanged;
                }

                _items.Clear();
            }
        }
    }
}
