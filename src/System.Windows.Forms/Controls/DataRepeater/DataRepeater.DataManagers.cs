// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.ComponentModel;

namespace System.Windows.Forms;

// The data managers of the DataRepeater: where the items come from. One per mode: no data (NullDataManager), a
// data source (DataDataManager, over the CurrencyManager of DataSource/DataMember) and the virtual mode
// (VirtualDataManager, where the application supplies the count and the values).
public partial class DataRepeater
{
    /// <summary>
    ///  Manages the data source for the <see cref="DataRepeater"/> control.
    /// </summary>
    internal interface IDataManager
    {
        /// <summary>Returns or sets the number of items in the data source.</summary>
        int Count { get; set; }

        /// <summary>Returns or sets the current position in the data source list.</summary>
        int Position { get; set; }

        /// <summary>Adds a new item to the data source.</summary>
        void AddNew();

        /// <summary>Closes the current data source.</summary>
        void Close();

        /// <summary>Terminates and rolls back the edited values.</summary>
        void CancelCurrentEdit();

        /// <summary>Terminates and commits the edited values.</summary>
        void EndCurrentEdit();

        /// <summary>Removes the item at the specified <paramref name="index"/>.</summary>
        void RemoveAt(int index);

        /// <summary>Fired when the data source list changes.</summary>
        event ListChangedEventHandler ListChanged;

        /// <summary>Fired when the current position in the data source changes.</summary>
        event EventHandler PositionChanged;
    }

    /// <summary>
    ///  Null implementation of the <see cref="IDataManager"/> interface: no data source and no virtual mode.
    /// </summary>
    internal sealed class NullDataManager : IDataManager
    {
        public event EventHandler PositionChanged { add { } remove { } }

        public event ListChangedEventHandler ListChanged { add { } remove { } }

        public int Count
        {
            get => 0;
            set => throw new InvalidOperationException(SR.NTDataRepeaterItemCountNeedsVirtualMode);
        }

        public int Position
        {
            get => -1;
            set => throw new InvalidOperationException(SR.NTDataRepeaterMissingDataManager);
        }

        public void AddNew() => throw new InvalidOperationException(SR.NTDataRepeaterMissingDataManager);

        public void CancelCurrentEdit()
        {
        }

        public void Close()
        {
        }

        public void EndCurrentEdit()
        {
        }

        public void RemoveAt(int index) => throw new InvalidOperationException(SR.NTDataRepeaterMissingDataManager);
    }

    /// <summary>
    ///  The <see cref="IDataManager"/> of a data-bound <see cref="DataRepeater"/>: the <see cref="CurrencyManager"/> of
    ///  its <see cref="DataSource"/> and <see cref="DataMember"/>.
    /// </summary>
    internal sealed class DataDataManager : IDataManager
    {
        private readonly DataRepeater _owner;
        private readonly object _dataSource;
        private CurrencyManager _currencyManager;
        private PropertyDescriptorCollection _properties;
        private bool _initHooked;
        private bool _listChangeRaised;
        private bool _muteCurrentItemChanged;
        private bool _suppress;

        public event EventHandler PositionChanged;

        public event ListChangedEventHandler ListChanged;

        public DataDataManager(DataRepeater owner)
        {
            ArgumentNullException.ThrowIfNull(owner);

            _owner = owner;
            _dataSource = owner.DataSource;

            // A data source that is still being initialized (a BindingSource between BeginInit and EndInit) has no
            // list yet: connect when it is ready.
            if (_dataSource is ISupportInitializeNotification { IsInitialized: false } initializing)
            {
                initializing.Initialized += DataSource_Initialized;
                _initHooked = true;
            }
            else
            {
                Connect();
            }
        }

        private void DataSource_Initialized(object sender, EventArgs e)
        {
            if (_initHooked)
            {
                ((ISupportInitializeNotification)_dataSource).Initialized -= DataSource_Initialized;
                _initHooked = false;
            }

            Connect();
        }

        private void Connect()
        {
            if (_owner.DataManager != this && _owner.DataManager is DataDataManager)
            {
                // Replaced while the data source was initializing.
                return;
            }

            _currencyManager = _owner.BindingContext?[_dataSource, _owner.DataMember] as CurrencyManager;
            if (_currencyManager is not null)
            {
                _properties = _currencyManager.GetItemProperties();
                _currencyManager.ListChanged += Currency_ListChanged;
                _currencyManager.PositionChanged += Currency_PositionChanged;
            }

            _owner.ResetItems(initial: true);
        }

        /// <summary>Whether this manager uses the currency manager of <paramref name="context"/> (or still waits for its data source).</summary>
        public bool IsConnectedTo(BindingContext context)
            => _initHooked || (context is not null && _currencyManager is not null && ReferenceEquals(context[_dataSource, _owner.DataMember], _currencyManager));

        private void Currency_ListChanged(object sender, ListChangedEventArgs e)
        {
            switch (e.ListChangedType)
            {
                case ListChangedType.PropertyDescriptorAdded:
                case ListChangedType.PropertyDescriptorDeleted:
                case ListChangedType.PropertyDescriptorChanged:
                case ListChangedType.Reset:
                    _properties = _currencyManager.GetItemProperties();
                    break;
            }

            if (_suppress)
            {
                return;
            }

            // Committing the edit of the current row reports the row its item already shows. Everything else is
            // passed on: a sorted or filtered view moves or removes the row when its edit is committed.
            if (_muteCurrentItemChanged && e.ListChangedType == ListChangedType.ItemChanged && e.NewIndex == _currencyManager.Position)
            {
                return;
            }

            _listChangeRaised = true;
            ListChanged?.Invoke(this, e);
        }

        private void Currency_PositionChanged(object sender, EventArgs e)
        {
            if (!_suppress)
            {
                PositionChanged?.Invoke(this, e);
            }
        }

        /// <summary>Whether the list reports its changes (an IBindingList that supports it): otherwise only the changes made through the repeater are known.</summary>
        public bool SupportsChangeNotification => _currencyManager?.List is IBindingList { SupportsChangeNotification: true };

        public int Count
        {
            get => _currencyManager?.Count ?? 0;
            set => throw new InvalidOperationException(SR.NTDataRepeaterCannotSetItemCountWhenDataBound);
        }

        public int Position
        {
            get
            {
                if (_currencyManager is null)
                {
                    return -1;
                }

                // A list that does not report its changes can be shorter than the currency manager knows.
                int count = _currencyManager.Count;
                return count == 0 ? -1 : Math.Min(_currencyManager.Position, count - 1);
            }
            set
            {
                if (_currencyManager is not null)
                {
                    _currencyManager.Position = value;
                }
            }
        }

        public void AddNew()
        {
            if (_currencyManager is null)
            {
                return;
            }

            _listChangeRaised = false;
            _currencyManager.AddNew();

            // A list that does not notify its changes (not an IBindingList): report the new item ourselves.
            if (!_listChangeRaised)
            {
                ListChanged?.Invoke(this, new ListChangedEventArgs(ListChangedType.ItemAdded, Count - 1));
                PositionChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public void CancelCurrentEdit() => _currencyManager?.CancelCurrentEdit();

        public void Close()
        {
            if (_initHooked)
            {
                ((ISupportInitializeNotification)_dataSource).Initialized -= DataSource_Initialized;
                _initHooked = false;
            }

            if (_currencyManager is not null)
            {
                _currencyManager.PositionChanged -= Currency_PositionChanged;
                _currencyManager.ListChanged -= Currency_ListChanged;
                _currencyManager = null;
            }
        }

        public void EndCurrentEdit()
        {
            if (_currencyManager is null)
            {
                return;
            }

            _muteCurrentItemChanged = true;
            try
            {
                _currencyManager.EndCurrentEdit();
            }
            finally
            {
                _muteCurrentItemChanged = false;
            }
        }

        public void RemoveAt(int index)
        {
            if (_currencyManager is null)
            {
                return;
            }

            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);

            int position = Position;
            _listChangeRaised = false;
            _currencyManager.RemoveAt(index);

            if (!_listChangeRaised)
            {
                // A list that does not notify its changes: the currency manager still has the old position. The
                // record that was current stays current (the next one when it was the one removed).
                int count = Count;
                int newPosition = count == 0 ? -1 : Math.Clamp(index < position ? position - 1 : position, 0, count - 1);
                _suppress = true;
                try
                {
                    _currencyManager.Refresh();
                    if (newPosition >= 0 && _currencyManager.Position != newPosition)
                    {
                        _currencyManager.Position = newPosition;
                    }
                }
                finally
                {
                    _suppress = false;
                }

                ListChanged?.Invoke(this, new ListChangedEventArgs(ListChangedType.ItemDeleted, index));
                PositionChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>Returns the <see cref="PropertyDescriptor"/> of the field <paramref name="fieldName"/> of the data source, or null.</summary>
        public PropertyDescriptor GetField(string fieldName) => _properties?.Find(fieldName, ignoreCase: true);

        /// <summary>Returns the data row at <paramref name="rowIndex"/>.</summary>
        public object GetRow(int rowIndex) => _currencyManager.List[rowIndex];

        /// <summary>Returns the data row at <paramref name="rowIndex"/>, or null when there is none.</summary>
        public object GetRowOrNull(int rowIndex)
            => _currencyManager is not null && rowIndex >= 0 && rowIndex < _currencyManager.Count ? _currencyManager.List[rowIndex] : null;
    }

    /// <summary>
    ///  The <see cref="IDataManager"/> of the virtual mode: the application sets <see cref="ItemCount"/> and supplies
    ///  the values in <see cref="ItemValueNeeded"/>.
    /// </summary>
    internal sealed class VirtualDataManager : IDataManager
    {
        private readonly DataRepeater _owner;
        private int _count;
        private int _position = -1;

        public event EventHandler PositionChanged;

        public event ListChangedEventHandler ListChanged;

        public VirtualDataManager(DataRepeater owner)
        {
            ArgumentNullException.ThrowIfNull(owner);
            _owner = owner;
        }

        public int Count
        {
            get => _count;
            set
            {
                if (value >= 0 && value != _count)
                {
                    // The current position stays while it exists (more rows were loaded).
                    int position = value == 0 ? -1 : Math.Clamp(_position, 0, value - 1);
                    bool moved = position != _position;
                    _count = value;
                    _position = position;
                    ListChanged?.Invoke(this, new ListChangedEventArgs(ListChangedType.Reset, _position));
                    if (moved)
                    {
                        PositionChanged?.Invoke(this, EventArgs.Empty);
                    }
                }
            }
        }

        public int Position
        {
            get => _position;
            set
            {
                if (value >= 0 && value < _count && value != _position)
                {
                    _position = value;
                    PositionChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public void AddNew()
        {
            _owner.RaiseNewItemNeeded(EventArgs.Empty);

            // The list changes, then the position: one notification each, in that order.
            int index = _count++;
            ListChanged?.Invoke(this, new ListChangedEventArgs(ListChangedType.ItemAdded, index));

            _position = index;
            PositionChanged?.Invoke(this, EventArgs.Empty);
        }

        public void CancelCurrentEdit()
        {
        }

        public void Close()
        {
        }

        public void EndCurrentEdit()
        {
        }

        public void RemoveAt(int index)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _count);

            // The position follows the record that was current; when that record is the one removed, the next one
            // (the previous one at the end of the list) takes its place.
            int position = index < _position ? _position - 1 : Math.Min(_position, _count - 2);
            _count--;
            if (_count == 0)
            {
                position = -1;
            }

            bool moved = position != _position || index == _position;
            _position = Math.Min(_position, _count - 1);
            ListChanged?.Invoke(this, new ListChangedEventArgs(ListChangedType.ItemDeleted, index));

            _position = position;
            if (moved)
            {
                PositionChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }
}
