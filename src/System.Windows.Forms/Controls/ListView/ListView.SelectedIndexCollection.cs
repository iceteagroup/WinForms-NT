// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Collections;
using System.ComponentModel;

namespace System.Windows.Forms;

public partial class ListView
{
    [ListBindable(false)]
    public class SelectedIndexCollection : IList
    {
        private readonly ListView _owner;

        /* C#r: protected */
        public SelectedIndexCollection(ListView owner)
        {
            _owner = owner;
        }

        /// <summary>
        ///  Number of currently selected items.
        /// </summary>
        [Browsable(false)]
        public int Count
        {
            get
            {
                return _owner.NTSelectedCount;
            }
        }

        private int[] IndicesArray
        {
            get
            {
                return _owner.NTSelectedIndices;
            }
        }

        public int this[int index]
        {
            get
            {
                ArgumentOutOfRangeException.ThrowIfNegative(index);
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);

                return _owner.NTSelectedAt(index);
            }
        }

        object? IList.this[int index]
        {
            get
            {
                return this[index];
            }
            set
            {
                throw new NotSupportedException();
            }
        }

        object ICollection.SyncRoot
        {
            get
            {
                return this;
            }
        }

        bool ICollection.IsSynchronized
        {
            get
            {
                return false;
            }
        }

        bool IList.IsFixedSize
        {
            get
            {
                return false;
            }
        }

        public bool IsReadOnly
        {
            get
            {
                return false;
            }
        }

        public bool Contains(int selectedIndex)
        {
            if (selectedIndex < 0 || selectedIndex >= _owner.Items.Count)
            {
                return false;
            }

            return _owner.NTIsSelected(selectedIndex);
        }

        bool IList.Contains(object? selectedIndex)
        {
            if (selectedIndex is int selectedIndexAsInt)
            {
                return Contains(selectedIndexAsInt);
            }
            else
            {
                return false;
            }
        }

        public int IndexOf(int selectedIndex)
        {
            int[] indices = IndicesArray;
            for (int index = 0; index < indices.Length; ++index)
            {
                if (indices[index] == selectedIndex)
                {
                    return index;
                }
            }

            return -1;
        }

        int IList.IndexOf(object? selectedIndex)
        {
            if (selectedIndex is int selectedIndexAsInt)
            {
                return IndexOf(selectedIndexAsInt);
            }
            else
            {
                return -1;
            }
        }

        int IList.Add(object? value)
        {
            if (value is int valueAsInt)
            {
                return Add(valueAsInt);
            }
            else
            {
                throw new ArgumentException(string.Format(SR.InvalidArgument, nameof(value), value), nameof(value));
            }
        }

        void IList.Clear()
        {
            Clear();
        }

        void IList.Insert(int index, object? value)
        {
            throw new NotSupportedException();
        }

        void IList.Remove(object? value)
        {
            if (value is int valueAsInt)
            {
                Remove(valueAsInt);
            }
            else
            {
                throw new ArgumentException(string.Format(SR.InvalidArgument, nameof(value), value), nameof(value));
            }
        }

        void IList.RemoveAt(int index)
        {
            throw new NotSupportedException();
        }

        public int Add(int itemIndex)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(itemIndex);
            if (_owner.VirtualMode)
            {
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(itemIndex, _owner.VirtualListSize);

                _owner.SetItemState(itemIndex, LIST_VIEW_ITEM_STATE_FLAGS.LVIS_SELECTED, LIST_VIEW_ITEM_STATE_FLAGS.LVIS_SELECTED);
                return Count;
            }
            else
            {
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(itemIndex, _owner.Items.Count);

                _owner.Items[itemIndex].Selected = true;
                return Count;
            }
        }

        public void Clear()
        {
            _owner.SetItemState(-1, 0, LIST_VIEW_ITEM_STATE_FLAGS.LVIS_SELECTED);
        }

        public void CopyTo(Array dest, int index)
        {
            if (Count > 0)
            {
                Array.Copy(IndicesArray, 0, dest, index, Count);
            }
        }

        public IEnumerator GetEnumerator()
        {
            int[] indices = IndicesArray;
            if (indices is not null)
            {
                return indices.GetEnumerator();
            }
            else
            {
                return Array.Empty<int>().GetEnumerator();
            }
        }

        public void Remove(int itemIndex)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(itemIndex);
            if (_owner.VirtualMode)
            {
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(itemIndex, _owner.VirtualListSize);

                _owner.SetItemState(itemIndex, 0, LIST_VIEW_ITEM_STATE_FLAGS.LVIS_SELECTED);
            }
            else
            {
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(itemIndex, _owner.Items.Count);

                _owner.Items[itemIndex].Selected = false;
            }
        }
    }
}
