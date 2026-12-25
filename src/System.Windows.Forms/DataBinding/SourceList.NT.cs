// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace System.Windows.Forms;

/// <summary>
///  The list that data binding works with when the source is a sequence but not an <see cref="IList"/>: a set, a
///  dictionary, a queue, the result of a query, or a type that implements only <see cref="IList{T}"/> or
///  <see cref="IReadOnlyList{T}"/>.
/// </summary>
/// <remarks>
///  <para>
///   It is a copy of the source. When the source raises <see cref="INotifyCollectionChanged.CollectionChanged"/>, the
///   copy follows it. When the source is a writable <see cref="IList{T}"/>, changes to the copy are made in the source
///   too.
///  </para>
/// </remarks>
internal static class SourceList
{
    /// <summary>Whether a control can show the items of <paramref name="source"/> through <see cref="Create"/>.</summary>
    public static bool IsSupported([NotNullWhen(true)] object? source)
        => source is IEnumerable and not (string or IList or IListSource);

    /// <summary>As <see cref="IsSupported"/>, for a type.</summary>
    public static bool IsSequence(Type type)
        => typeof(IEnumerable).IsAssignableFrom(type) && type != typeof(string)
            && !typeof(IListSource).IsAssignableFrom(type) && GetGenericArgument(type, typeof(IList<>)) is null
            && !typeof(IList).IsAssignableFrom(type);

    /// <summary>
    ///  Creates the list of <paramref name="source"/>.
    /// </summary>
    /// <param name="source">The sequence.</param>
    /// <param name="forControl">
    ///  <see langword="true"/> when a control shows the source itself, <see langword="false"/> for a
    ///  <see cref="BindingSource"/>, which has always made a copy: the type of its list depends on the items.
    /// </param>
    /// <returns>
    ///  The list; <see langword="null"/> when the source of a <see cref="BindingSource"/> is empty and may just be an
    ///  object that can be enumerated.
    /// </returns>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "As BindingSource.CreateBindingList.")]
    [UnconditionalSuppressMessage("Trimming", "IL2055", Justification = "As BindingSource.CreateBindingList.")]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "As BindingSource.CreateBindingList.")]
    public static IList? Create(IEnumerable source, bool forControl)
    {
        List<object?> items = [];
        foreach (object? item in source)
        {
            items.Add(item);
        }

        Type? declaredType = GetDeclaredItemType(source.GetType());
        if (items.Count == 0 && !forControl && (declaredType is null || !IsCollection(source)))
        {
            return null;
        }

        INotifyCollectionChanged? live = source as INotifyCollectionChanged;
        Type itemType;
        if (live is not null || (forControl && declaredType is not null && declaredType != typeof(object)))
        {
            // Items of any type that the source accepts can be added later.
            itemType = declaredType ?? typeof(object);
        }
        else
        {
            itemType = GetCommonType(items) ?? declaredType ?? typeof(object);
        }

        SourceWriter? writer = null;
        Type? writableType = GetGenericArgument(source.GetType(), typeof(IList<>));
        if (writableType is not null)
        {
            writer = (SourceWriter)Activator.CreateInstance(typeof(SourceWriter<>).MakeGenericType(writableType), source)!;
            if (writer.IsReadOnly)
            {
                writer = null;
            }
        }

        if (!forControl && live is null && writer is null)
        {
            var copy = (IList)Activator.CreateInstance(typeof(BindingList<>).MakeGenericType(itemType))!;
            foreach (object? item in items)
            {
                copy.Add(item);
            }

            return copy;
        }

        var list = (ISourceList)Activator.CreateInstance(typeof(SourceList<>).MakeGenericType(itemType))!;
        list.Initialize(source, items, live, writer, forControl);
        return (IList)list;
    }

    // An empty sequence is a list without rows if it is clear that it is a collection, or a query or an iterator.
    private static bool IsCollection(IEnumerable source)
    {
        Type type = source.GetType();
        return source is ICollection or IQueryable or INotifyCollectionChanged
            || type.Namespace == "System.Linq"
            || type.Namespace?.StartsWith("System.Collections", StringComparison.Ordinal) == true
            || type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false)
            || GetGenericArgument(type, typeof(ICollection<>)) is not null
            || GetGenericArgument(type, typeof(IReadOnlyCollection<>)) is not null;
    }

    /// <summary>
    ///  Gets the type of the items that <paramref name="sequenceType"/> declares, or <see langword="null"/>.
    /// </summary>
    public static Type? GetDeclaredItemType(Type sequenceType)
        => GetGenericArgument(sequenceType, typeof(IList<>))
            ?? GetGenericArgument(sequenceType, typeof(IReadOnlyList<>))
            ?? GetGenericArgument(sequenceType, typeof(IEnumerable<>));

    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "An interface that is trimmed isn't used.")]
    private static Type? GetGenericArgument(Type type, Type definition)
    {
        if (type.IsGenericType && type.GetGenericTypeDefinition() == definition)
        {
            return type.GetGenericArguments()[0];
        }

        foreach (Type implemented in type.GetInterfaces())
        {
            if (implemented.IsGenericType && implemented.GetGenericTypeDefinition() == definition)
            {
                return implemented.GetGenericArguments()[0];
            }
        }

        return null;
    }

    // The type of the first item, if all the items are of that type.
    private static Type? GetCommonType(List<object?> items)
    {
        Type? type = null;
        bool hasNull = false;
        foreach (object? item in items)
        {
            if (item is null)
            {
                hasNull = true;
            }
            else if (type is null)
            {
                type = item.GetType();
            }
            else if (!type.IsInstanceOfType(item))
            {
                return null;
            }
        }

        return type is { IsValueType: true } && hasNull ? null : type;
    }
}

/// <summary>What the bound components need to know of a <see cref="SourceList{T}"/>.</summary>
internal interface ISourceList
{
    void Initialize(IEnumerable source, List<object?> items, INotifyCollectionChanged? live, SourceWriter? writer, bool forControl);

    /// <summary>Whether changes to this list are made in the source too.</summary>
    bool IsWritable { get; }

    /// <summary>Stops following the source.</summary>
    void Detach();

    /// <summary>
    ///  Stops following the source and the items: they no longer reference the list.
    /// </summary>
    void Release();

    /// <summary>Reads the source again without an event, if changes to this list are made there too.</summary>
    void Reload();
}

/// <summary>Writes to an <see cref="IList{T}"/> without its type.</summary>
internal abstract class SourceWriter
{
    public abstract bool IsReadOnly { get; }
    public abstract void Insert(int index, object? item);
    public abstract void RemoveAt(int index);
    public abstract void Set(int index, object? item);
    public abstract void Clear();
}

internal sealed class SourceWriter<TSource>(IList<TSource> source) : SourceWriter
{
    public override bool IsReadOnly => source.IsReadOnly;
    public override void Insert(int index, object? item) => source.Insert(index, (TSource)item!);
    public override void RemoveAt(int index) => source.RemoveAt(index);
    public override void Set(int index, object? item) => source[index] = (TSource)item!;
    public override void Clear() => source.Clear();
}

/// <inheritdoc cref="SourceList"/>
internal sealed class SourceList<T> : BindingList<T>, ISourceList
{
    private readonly Queue<NotifyCollectionChangedEventArgs> _changes = new();
    private readonly Thread _thread = Thread.CurrentThread;
    private IEnumerable _source = Array.Empty<T>();
    private SourceWriter? _writer;
    private Subscription? _subscription;
    private bool _reading;
    private bool _writing;

    public void Initialize(IEnumerable source, List<object?> items, INotifyCollectionChanged? live, SourceWriter? writer, bool forControl)
    {
        _source = source;
        Read(items);
        _writer = writer;
        if (forControl && writer is null)
        {
            // A row added to the copy would be lost.
            AllowNew = false;
            AllowRemove = false;
        }

        if (live is not null)
        {
            _subscription = new Subscription(this, live);
        }
    }

    public bool IsWritable => _writer is not null;

    public void Detach()
    {
        _subscription?.Detach();
        _subscription = null;
    }

    public void Release()
    {
        Detach();
        RaiseListChangedEvents = false;
        _writer = null;
        ClearItems();
    }

    public void Reload()
    {
        if (_writer is null)
        {
            return;
        }

        bool raiseEvents = RaiseListChangedEvents;
        RaiseListChangedEvents = false;
        try
        {
            Read(_source);
        }
        finally
        {
            RaiseListChangedEvents = raiseEvents;
        }
    }

    protected override void InsertItem(int index, T item)
    {
        Write(writer => writer.Insert(index, item));
        base.InsertItem(index, item);
    }

    protected override void RemoveItem(int index)
    {
        // The base class refuses with AllowRemove unset, also what the source has already removed.
        bool allowRemove = AllowRemove;
        bool raiseEvents = RaiseListChangedEvents;
        if (!_reading)
        {
            Write(writer => writer.RemoveAt(index));
            base.RemoveItem(index);
        }
        else if (allowRemove)
        {
            base.RemoveItem(index);
        }
        else
        {
            RaiseListChangedEvents = false;
            AllowRemove = true;
            try
            {
                base.RemoveItem(index);
            }
            finally
            {
                AllowRemove = false;
                RaiseListChangedEvents = raiseEvents;
            }

            OnListChangedIfRaised(new ListChangedEventArgs(ListChangedType.ItemDeleted, index));
        }
    }

    protected override void SetItem(int index, T item)
    {
        Write(writer => writer.Set(index, item));
        base.SetItem(index, item);
    }

    protected override void ClearItems()
    {
        Write(writer => writer.Clear());
        base.ClearItems();
    }

    private void OnListChangedIfRaised(ListChangedEventArgs e)
    {
        if (RaiseListChangedEvents)
        {
            OnListChanged(e);
        }
    }

    private void Write(Action<SourceWriter> write)
    {
        if (_writer is null || _reading)
        {
            return;
        }

        // The event that the source raises for this change is not a change to follow.
        _writing = true;
        try
        {
            write(_writer);
        }
        finally
        {
            _writing = false;
        }
    }

    private void Read(IEnumerable items)
    {
        // Before the current items go: reading them may fail.
        List<T> newItems = [];
        foreach (object? item in items)
        {
            newItems.Add((T)item!);
        }

        bool raiseEvents = RaiseListChangedEvents;
        bool reading = _reading;
        RaiseListChangedEvents = false;
        _reading = true;
        try
        {
            base.ClearItems();
            foreach (T item in newItems)
            {
                base.InsertItem(Count, item);
            }
        }
        finally
        {
            _reading = reading;
            RaiseListChangedEvents = raiseEvents;
        }

        OnListChangedIfRaised(CollectionChangeTracker.Reset);
    }

    private void Source_CollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        if (_writing)
        {
            return;
        }

        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            // Read here, on the thread that changes the source, so that it doesn't change meanwhile.
            List<object?> items = [];
            foreach (object? item in _source)
            {
                items.Add(item);
            }

            e = new ResetEventArgs(items);
        }

        // The changes of a worker thread are made in the copy on the user interface thread, in the same order.
        bool post = !NTDispatcher.IsUIThread && _thread == NTDispatcher.UIThread;
        bool first;
        lock (_changes)
        {
            first = _changes.Count == 0;
            _changes.Enqueue(e);
        }

        if (!post)
        {
            ApplyChanges();
        }
        else if (first)
        {
            NTDispatcher.Post(ApplyChanges);
        }
    }

    private void ApplyChanges()
    {
        while (true)
        {
            NotifyCollectionChangedEventArgs? e;
            lock (_changes)
            {
                if (!_changes.TryDequeue(out e))
                {
                    return;
                }
            }

            if (_subscription is null)
            {
                continue;
            }

            _reading = true;
            try
            {
                Apply(e);
            }
            finally
            {
                _reading = false;
            }
        }
    }

    private void Apply(NotifyCollectionChangedEventArgs e)
    {
        if (e is ResetEventArgs reset)
        {
            Read(reset.Items);
            return;
        }

        if (e.Action == NotifyCollectionChangedAction.Move)
        {
            if (e is { OldItems.Count: 1, OldStartingIndex: >= 0, NewStartingIndex: >= 0 }
                && e.OldStartingIndex < Count && e.NewStartingIndex < Count)
            {
                bool raiseEvents = RaiseListChangedEvents;
                RaiseListChangedEvents = false;
                try
                {
                    T item = this[e.OldStartingIndex];
                    RemoveItem(e.OldStartingIndex);
                    base.InsertItem(e.NewStartingIndex, item);
                }
                finally
                {
                    RaiseListChangedEvents = raiseEvents;
                }

                OnListChangedIfRaised(new ListChangedEventArgs(ListChangedType.ItemMoved, e.NewStartingIndex, e.OldStartingIndex));
                return;
            }

            Read(_source);
            return;
        }

        if (e is { Action: NotifyCollectionChangedAction.Replace, OldItems.Count: 1, NewItems.Count: 1 })
        {
            int index = FindOldItem(e, 0);
            if (index >= 0)
            {
                base.SetItem(index, (T)e.NewItems[0]!);
                return;
            }
        }

        // Several items: each one has its own event.
        for (int i = (e.OldItems?.Count ?? 0) - 1; i >= 0; i--)
        {
            int index = FindOldItem(e, i);
            if (index >= 0)
            {
                RemoveItem(index);
            }
        }

        for (int i = 0; i < (e.NewItems?.Count ?? 0); i++)
        {
            // Sets and dictionaries have no index.
            int index = e.NewStartingIndex < 0 ? Count : Math.Min(e.NewStartingIndex + i, Count);
            base.InsertItem(index, (T)e.NewItems![i]!);
        }
    }

    private int FindOldItem(NotifyCollectionChangedEventArgs e, int offset)
    {
        T item = (T)e.OldItems![offset]!;
        int index = e.OldStartingIndex + offset;
        return e.OldStartingIndex >= 0 && index < Count && EqualityComparer<T>.Default.Equals(this[index], item)
            ? index
            : IndexOf(item);
    }

    /// <summary>A reset, with the items that the source had then.</summary>
    private sealed class ResetEventArgs(List<object?> items) : NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset)
    {
        public List<object?> Items { get; } = items;
    }

    /// <summary>What the source references, so that it doesn't keep the bound controls alive.</summary>
    private sealed class Subscription
    {
        private readonly WeakReference<SourceList<T>> _list;
        private readonly INotifyCollectionChanged _source;

        public Subscription(SourceList<T> list, INotifyCollectionChanged source)
        {
            _list = new(list);
            _source = source;
            source.CollectionChanged += Source_CollectionChanged;
        }

        public void Detach() => _source.CollectionChanged -= Source_CollectionChanged;

        private void Source_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (_list.TryGetTarget(out SourceList<T>? list))
            {
                list.Source_CollectionChanged(e);
            }
            else
            {
                Detach();
            }
        }
    }
}
