// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.ComponentModel;

namespace System.Windows.Forms;

public partial class DataGridView
{
    internal partial class DataGridViewDataConnection
    {
        private const int MinimumErrorCapacity = 128;

        private DataErrorListener? _errorListener;
        private readonly List<PropertyDescriptor> _itemMembers = [];
        private PropertyDescriptorCollection? _itemMembersOf;
        private object? _listSourceOwner;
        private IList? _listSource;

        /// <summary>
        ///  Gets what to bind to for <paramref name="dataSource"/>: a list with its items if it is a sequence but not a
        ///  list. With a data member, the source is an object with a list, as always.
        /// </summary>
        private object GetListSource(object dataSource)
        {
            if (DataMember.Length > 0 || !SourceList.IsSupported(dataSource))
            {
                return dataSource;
            }

            if (_listSource is null)
            {
                _listSource = SourceList.Create((IEnumerable)dataSource, forControl: true)!;
                _listSourceOwner = dataSource;
            }

            return _listSource;
        }

        /// <summary>Gets the property of an index that <see cref="BoundColumnIndex"/> returned.</summary>
        internal PropertyDescriptor NTGetProperty(int boundColumnIndex) => GetProperty(boundColumnIndex);

        private PropertyDescriptor GetProperty(int boundColumnIndex)
            => boundColumnIndex < _props!.Count ? _props[boundColumnIndex] : _itemMembers[boundColumnIndex - _props.Count];

        /// <summary>
        ///  Finds a member that has no column of its own. Its index comes after those of the properties.
        /// </summary>
        private int FindItemMember(string dataPropertyName)
        {
            if (string.IsNullOrEmpty(dataPropertyName) || CurrencyManager is null || _props is null)
            {
                return -1;
            }

            if (_itemMembersOf != _props)
            {
                _itemMembers.Clear();
                _itemMembersOf = _props;
            }

            for (int i = 0; i < _itemMembers.Count; i++)
            {
                if (string.Equals(_itemMembers[i].Name, dataPropertyName, StringComparison.OrdinalIgnoreCase))
                {
                    return _props.Count + i;
                }
            }

            if (ItemMembers.Find(_props, ItemMembers.GetItemType(CurrencyManager.List), dataPropertyName) is not { } member)
            {
                return -1;
            }

            _itemMembers.Add(member);
            return _props.Count + _itemMembers.Count - 1;
        }

        /// <summary>
        ///  Whether the list can sort by a column: most lists know their own properties only.
        /// </summary>
        public bool CanSort(DataGridViewColumn column)
            => column.IsDataBound && (column.BoundColumnIndex < _props?.Count || ItemMembers.SupportsMembers(CurrencyManager?.List));

        private void ReleaseListSource(object? unlessOf)
        {
            if (_listSource is not null && _listSourceOwner != unlessOf)
            {
                (_listSource as ISourceList)?.Release();
                _listSource = null;
                _listSourceOwner = null;
            }
        }

        /// <summary>
        ///  Follows the errors of a row that the grid reads them of, to paint them again when they change. The rows
        ///  scrolled away are released from time to time; those on screen ask again when they are painted.
        /// </summary>
        private void ListenToErrors(object? item)
        {
            if (item is not INotifyDataErrorInfo errors || _errorListener?.Contains(errors) == true)
            {
                return;
            }

            _errorListener ??= new DataErrorListener(_owner.Invalidate);
            if (_errorListener.Count >= Math.Max(MinimumErrorCapacity, _owner.DisplayedRowCount(includePartialRow: true) * 2))
            {
                _errorListener.Release();
                _owner.Invalidate();
            }

            _errorListener.Listen(errors);
        }
    }
}
