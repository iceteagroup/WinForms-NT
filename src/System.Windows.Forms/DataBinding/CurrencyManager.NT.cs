// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

public partial class CurrencyManager
{
    internal override bool IsUsed
        => base.IsUsed || _onItemChanged is not null || _onListChanged is not null || _onMetaDataChangedHandler is not null;

    /// <summary>
    ///  Whether the list has reported that items were added, removed or moved, and nothing else: the other items are the
    ///  same as before.
    /// </summary>
    internal bool IsMovingItems { get; private set; }

    /// <summary>
    ///  Puts an edited item of a value type back in the list, which has a copy of it.
    /// </summary>
    internal void StoreValueItem(int index, object? item)
    {
        if (item is ValueType && index >= 0 && index < _list.Count && !_list.IsReadOnly)
        {
            _list[index] = item;
        }
    }
}
