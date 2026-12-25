// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;

namespace System.Windows.Forms;

public partial class DataGridView
{
    internal partial class DataGridViewDataConnection
    {
        private const int MinimumErrorCapacity = 128;

        private DataErrorListener? _errorListener;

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
