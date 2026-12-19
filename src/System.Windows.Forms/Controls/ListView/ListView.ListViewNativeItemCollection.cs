// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Collections;

namespace System.Windows.Forms;

public partial class ListView
{
    // Overrides ListViewItemCollection methods and properties to automatically update
    // the list view. NT: the items are kept by the managed list view (ListView._listViewItems, in display order).
    internal class ListViewNativeItemCollection : ListViewItemCollection.IInnerList
    {
        private readonly ListView _owner;

        public ListViewNativeItemCollection(ListView owner)
        {
            _owner = owner;
        }

        public int Count
        {
            get
            {
                _owner.ApplyUpdateCachedItems();
                return _owner.VirtualMode ? _owner.VirtualListSize : _owner._itemCount;
            }
        }

        public bool OwnerIsVirtualListView => _owner.VirtualMode;

        public bool OwnerIsDesignMode => _owner.DesignMode;

        public ListViewItem this[int displayIndex]
        {
            get => GetItemByIndexInternal(displayIndex, throwInVirtualMode: true)!;
            set
            {
                _owner.ApplyUpdateCachedItems();
                if (_owner.VirtualMode)
                {
                    throw new InvalidOperationException(SR.ListViewCantModifyTheItemCollInAVirtualListView);
                }

                ArgumentOutOfRangeException.ThrowIfNegative(displayIndex);
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(displayIndex, _owner._itemCount);

                if (_owner.ExpectingMouseUp)
                {
                    _owner.ItemCollectionChangedInMouseDown = true;
                }

                RemoveAt(displayIndex);
                Insert(displayIndex, value);
            }
        }

        public ListViewItem? GetItemByIndex(int index) =>
            GetItemByIndexInternal(index, throwInVirtualMode: false);

        private ListViewItem? GetItemByIndexInternal(int index, [NotNullWhen(true)] bool throwInVirtualMode)
        {
            _owner.ApplyUpdateCachedItems();

            if (_owner.VirtualMode)
            {
                // If we are showing virtual items, we need to get the item from the user.
                RetrieveVirtualItemEventArgs rVI = new(index);
                _owner.OnRetrieveVirtualItem(rVI);
                if (rVI.Item is null)
                {
                    return !throwInVirtualMode ? null : throw new InvalidOperationException(SR.ListViewVirtualItemRequired);
                }

                rVI.Item.SetItemIndex(_owner, index);
                return rVI.Item;
            }

            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _owner._itemCount);
            return _owner._listViewItems[index];
        }

        public ListViewItem Add(ListViewItem value)
        {
            if (_owner.VirtualMode)
            {
                throw new InvalidOperationException(SR.ListViewCantAddItemsToAVirtualListView);
            }

            _owner.InsertItems(_owner._itemCount, [value], true);

            if (_owner.ExpectingMouseUp)
            {
                _owner.ItemCollectionChangedInMouseDown = true;
            }

            return value;
        }

        public void AddRange(params ListViewItem[] values)
        {
            ArgumentNullException.ThrowIfNull(values);

            if (_owner.VirtualMode)
            {
                throw new InvalidOperationException(SR.ListViewCantAddItemsToAVirtualListView);
            }

            IComparer? comparer = _owner._listItemSorter;
            _owner._listItemSorter = null;

            try
            {
                _owner.BeginUpdate();
                _owner.InsertItems(_owner._itemCount, values, true);
            }
            finally
            {
                _owner._listItemSorter = comparer;
                _owner.EndUpdate();
            }

            if (_owner.ExpectingMouseUp)
            {
                _owner.ItemCollectionChangedInMouseDown = true;
            }

            if (comparer is not null ||
                ((_owner.Sorting != SortOrder.None) && !_owner.VirtualMode))
            {
                _owner._ntSortPending = true;
            }
        }

        public void Clear()
        {
            if (_owner._itemCount <= 0)
            {
                return;
            }

            _owner.ApplyUpdateCachedItems();

            List<ListViewItem> items = _owner._listViewItems;
            for (int i = 0; i < items.Count; i++)
            {
                items[i].UnHost(i, true);
            }

            items.Clear();
            _owner._listItemsTable.Clear();
            _owner._itemCount = 0;
            _owner.NTOnItemsCleared();

            if (_owner.ExpectingMouseUp)
            {
                _owner.ItemCollectionChangedInMouseDown = true;
            }
        }

        public bool Contains(ListViewItem item)
        {
            _owner.ApplyUpdateCachedItems();
            return item is not null && item._listView == _owner && !_owner.VirtualMode
                && _owner._listItemsTable.TryGetValue(item._id, out ListViewItem? itemOut) && itemOut == item;
        }

        public ListViewItem Insert(int index, ListViewItem item)
        {
            int count = _owner.VirtualMode ? Count : _owner._itemCount;

            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(index, count);

            if (_owner.VirtualMode)
            {
                throw new InvalidOperationException(SR.ListViewCantAddItemsToAVirtualListView);
            }

            _owner.ApplyUpdateCachedItems();
            _owner.InsertItems(index, [item], true);

            if (_owner.ExpectingMouseUp)
            {
                _owner.ItemCollectionChangedInMouseDown = true;
            }

            return item;
        }

        public int IndexOf(ListViewItem item)
        {
            Debug.Assert(!_owner.VirtualMode, "in virtual mode, this function does not make any sense");
            if (item is null || item._listView != _owner)
            {
                return -1;
            }

            _owner.ApplyUpdateCachedItems();
            return _owner.GetDisplayIndex(item, item._lastIndexHint);
        }

        public void Remove(ListViewItem item)
        {
            if (_owner.VirtualMode)
            {
                throw new InvalidOperationException(SR.ListViewCantRemoveItemsFromAVirtualListView);
            }

            int index = IndexOf(item);
            if (index != -1)
            {
                RemoveAt(index);
            }
        }

        public void RemoveAt(int index)
        {
            if (_owner.VirtualMode)
            {
                throw new InvalidOperationException(SR.ListViewCantRemoveItemsFromAVirtualListView);
            }

            _owner.ApplyUpdateCachedItems();
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _owner._itemCount);

            ListViewItem item = _owner._listViewItems[index];
            int itemID = item._id;
            bool wasSelected = item.StateSelected;

            _owner.NTOnItemRemoving(index);
            item.UnHost(index, true);

            _owner._listViewItems.RemoveAt(index);
            _owner._itemCount--;
            _owner._listItemsTable.Remove(itemID);
            _owner.NTOnItemRemoved(index, wasSelected);

            if (_owner.ExpectingMouseUp)
            {
                _owner.ItemCollectionChangedInMouseDown = true;
            }
        }

        public void CopyTo(Array dest, int index)
        {
            if (_owner._itemCount > 0)
            {
                for (int displayIndex = 0; displayIndex < Count; ++displayIndex)
                {
                    dest.SetValue(this[displayIndex], index++);
                }
            }
        }

        public IEnumerator GetEnumerator()
        {
            ListViewItem[] items = new ListViewItem[_owner._itemCount];
            CopyTo(items, 0);

            return items.GetEnumerator();
        }
    }
}
