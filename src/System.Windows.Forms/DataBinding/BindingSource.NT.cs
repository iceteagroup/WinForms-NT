// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;

namespace System.Windows.Forms;

public partial class BindingSource
{
    private readonly Lock _changesLock = new();
    private List<object>? _changedItems;
    private bool _listChangePosted;
    private bool _changesPosted;

    /// <summary>
    ///  Gets or sets whether changes that another thread makes to the items or to the list are reported to the bound
    ///  controls on the user interface thread.
    /// </summary>
    /// <value>
    ///  The default is <see langword="false"/>: <see cref="ListChanged"/> is raised on the thread of the change, and the
    ///  controls are updated there, which is not safe.
    /// </value>
    /// <remarks>
    ///  <para>
    ///   With <see langword="true"/>, a property that a worker thread sets updates the controls a little later; many
    ///   changes to the same item in a row update them once. Changes made on the user interface thread are reported at
    ///   once, as always.
    ///  </para>
    ///  <para>
    ///   A <see cref="BindingList{T}"/> is not made for changes to the list itself on one thread while another one reads
    ///   it: add and remove its items on the user interface thread, or change an
    ///   <see cref="Collections.ObjectModel.ObservableCollection{T}"/>, whose changes are always reported there, under a lock.
    ///  </para>
    /// </remarks>
    [Category("Behavior")]
    [DefaultValue(false)]
    [Description("Whether changes made by other threads are reported to the bound controls on the user interface thread.")]
    public bool RaiseEventsOnUIThread { get; set; }

    private bool IsOnOtherThread => RaiseEventsOnUIThread && !NTDispatcher.IsUIThread;

    // Of a list: the index may be another one when the user interface thread gets there, so the item is remembered.
    private bool PostToUIThread(ListChangedEventArgs e)
    {
        if (!IsOnOtherThread)
        {
            return false;
        }

        object? item = null;
        if (e.ListChangedType == ListChangedType.ItemChanged)
        {
            try
            {
                item = _innerList[e.NewIndex];
            }
            catch (ArgumentOutOfRangeException)
            {
                // Removed meanwhile.
            }
        }

        PostChange(item);
        return true;
    }

    private bool PostToUIThread(object? item)
    {
        if (!IsOnOtherThread)
        {
            return false;
        }

        PostChange(item);
        return true;
    }

    private void PostChange(object? item)
    {
        lock (_changesLock)
        {
            if (item is null or ValueType)
            {
                _listChangePosted = true;
            }
            else
            {
                _changedItems ??= [];
                if (!_changedItems.Exists(changed => ReferenceEquals(changed, item)))
                {
                    _changedItems.Add(item);
                }
            }

            if (_changesPosted)
            {
                return;
            }

            _changesPosted = true;
        }

        NTDispatcher.Post(ReportChanges);
    }

    private void ReportChanges()
    {
        List<object>? items;
        bool isListChanged;
        lock (_changesLock)
        {
            items = _changedItems;
            isListChanged = _listChangePosted;
            _changedItems = null;
            _listChangePosted = false;
            _changesPosted = false;
        }

        if (_state.HasFlag(BindingSourceStates.DisposedOrFinalized) || _innerList is null)
        {
            return;
        }

        if (isListChanged)
        {
            InnerList_ListChanged(_innerList, CollectionChangeTracker.Reset);
        }

        foreach (object item in items ?? [])
        {
            for (int i = 0; i < _innerList.Count; i++)
            {
                if (ReferenceEquals(_innerList[i], item))
                {
                    InnerList_ListChanged(_innerList, new ListChangedEventArgs(ListChangedType.ItemChanged, i));
                }
            }
        }
    }

    /// <summary>The type of the items, also when the list is empty.</summary>
    internal Type ItemType
    {
        get
        {
            _ = List;
            return _itemType ?? typeof(object);
        }
    }

    /// <summary>
    ///  Binds to the items of <paramref name="source"/>, which are added as they arrive.
    /// </summary>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <param name="source">The items.</param>
    /// <param name="cancellationToken">Stops the load. The items that have arrived stay.</param>
    /// <returns>A task that completes when all the items have been added.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <remarks>
    ///  <para>
    ///   Call it on the user interface thread. <see cref="DataSource"/> becomes a new <see cref="BindingList{T}"/> at
    ///   once, and <see cref="DataMember"/> is cleared. The load also stops when <see cref="DataSource"/> is set to
    ///   something else meanwhile, such as by another load, or when this component is disposed; the task then completes
    ///   without an error.
    ///  </para>
    /// </remarks>
    public async Task LoadAsync<[DynamicallyAccessedMembers(
        DynamicallyAccessedMemberTypes.PublicParameterlessConstructor
        | DynamicallyAccessedMemberTypes.PublicProperties)] T>(
        IAsyncEnumerable<T> source,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();

        BindingList<T> list = [];
        DataMember = string.Empty;
        DataSource = list;

        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        void Stop(object? sender, EventArgs e)
        {
            if (_dataSource != list)
            {
                stop.Cancel();
            }
        }

        DataSourceChanged += Stop;
        Disposed += Stop;
        try
        {
            await foreach (T item in source.WithCancellation(stop.Token))
            {
                stop.Token.ThrowIfCancellationRequested();
                list.Add(item);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            // Nobody waits for the rest.
        }
        finally
        {
            DataSourceChanged -= Stop;
            Disposed -= Stop;
        }
    }
}
