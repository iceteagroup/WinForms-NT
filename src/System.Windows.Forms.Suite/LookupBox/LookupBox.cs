// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace System.Windows.Forms.Suite;

/// <summary>
///  A field that takes one or several items of a list: the list drops down with columns or as a tree, and what the user writes
///  searches in it. It keeps a value whose item isn't in the list (yet), and stays fast with hundreds of thousands of items.
/// </summary>
/// <remarks>
///  <para>
///   <see cref="ItemsSource"/> has the items, <see cref="DisplayMemberPath"/> says what the field shows of one, and
///   <see cref="ValueMemberPath"/> what <see cref="SelectedValue"/> is. With <see cref="SearchProvider"/> the items come from a
///   server while the user writes.
///  </para>
///  <para>
///   Keys: Down, F4 or Alt+Down open the list, the arrows move in it, Enter takes an item, Tab takes the one that was searched for
///   and goes on, Escape leaves all as it was. With several items Enter checks and the list stays open; Left goes to the tokens,
///   Delete and Backspace take one away.
///  </para>
/// </remarks>
[ToolboxItem(true)]
[ToolboxBitmap(typeof(LookupBox), "LookupBox.png")]
[DefaultProperty(nameof(ItemsSource))]
[DefaultEvent(nameof(SelectionChanged))]
[DefaultBindingProperty(nameof(SelectedValue))]
[LookupBindingProperties(nameof(ItemsSource), nameof(DisplayMemberPath), nameof(ValueMemberPath), nameof(SelectedValue))]
[Description("A field that takes one or several items of a list with columns or of a tree, which is searched while the user writes.")]
public partial class LookupBox : ContainerControl
{
    /// <summary>A selected item, or a value whose item wasn't found yet.</summary>
    private sealed class Entry
    {
        internal object? Item;
        internal object? Value;
        internal bool IsFromValue;
        internal INotifyPropertyChanged? Watched;
    }

    private static readonly object s_noValue = new();

    private readonly HashSet<object> _keys = [];
    private readonly LookupGrid _grid;
    private readonly LookupEdit _box;
    private List<Entry> _entries = [];
    private object? _itemsSource;
    private string _displayMemberPath = string.Empty;
    private string _valueMemberPath = string.Empty;
    private TreeDataGridAccessor? _display;
    private TreeDataGridAccessor? _value;
    private Func<object, string?>? _displaySelector;
    private Func<object, bool>? _filter;
    private LookupSelectionMode _mode;
    private LookupSelectionDisplay _selectionDisplay;
    private LookupSearchMode _searchMode;
    private string _placeholder = string.Empty;
    private int _maxTokenLines = 1;
    private int _maxSelection;
    private bool _showClear;
    private bool _readOnly;
    private bool _lost;
    private bool _renewed;
    private bool _posted;

    /// <summary>Creates an empty field.</summary>
    public LookupBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.FixedHeight, true);
        SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick | ControlStyles.UseTextForAccessibility, false);
        _grid = new LookupGrid(this);
        _grid.Source.Columns.Add(new TreeDataGridColumnDefinition(TreeDataGridColumnKind.Text)
        {
            Accessor = TreeDataGridAccessor.FromDelegate<object, string>(TextOf),
            Width = TreeDataGridLength.Star(),
        });
        _grid.Source.RowsChanged += OnRowsChanged;
        _grid.Source.RowChanged += OnRowChanged;
        _box = new LookupEdit(this);
        Controls.Add(_box);
        ArrangeField();
    }

    // ---- The items ----

    /// <summary>The items to choose from: a list, a DataTable, a BindingSource. Lists that tell of their changes are followed.</summary>
    [Category("Data")]
    [DefaultValue(null)]
    [RefreshProperties(RefreshProperties.Repaint)]
    [AttributeProvider(typeof(IListSource))]
    [Description("The items to choose from: a list, a DataTable, a BindingSource.")]
    public object? ItemsSource
    {
        get => _itemsSource;
        set
        {
            if (value is not (null or IEnumerable or IListSource))
            {
                throw new ArgumentException("Items are a list, a table or a BindingSource.", nameof(value));
            }

            if (ReferenceEquals(value, _itemsSource))
            {
                return;
            }

            _itemsSource = value;
            _renewed = true;
            if (SearchProvider is null)
            {
                SetItems(value);
            }

            Refind();
        }
    }

    private void SetItems(object? items) => _grid.Source.Items = items as IEnumerable ?? (items as IListSource)?.GetList();

    /// <summary>The property of an item that the field shows, also of an object in the item: <c>Customer.Name</c>. Empty for the first column, or the item itself.</summary>
    [Category("Data")]
    [DefaultValue("")]
    [Description("The property of an item that the field shows, also of an object in the item: Customer.Name. Empty for the first column, or the item itself.")]
    [AllowNull]
    public string DisplayMemberPath
    {
        get => _displayMemberPath;
        set
        {
            _displayMemberPath = value ?? string.Empty;
            _display = _displayMemberPath.Length == 0 ? null : TreeDataGridAccessor.FromPath(_displayMemberPath);
            OnTextsChanged();
        }
    }

    /// <summary>Makes the text of an item, null for <see cref="DisplayMemberPath"/>.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<object, string?>? DisplaySelector
    {
        get => _displaySelector;
        set
        {
            _displaySelector = value;
            OnTextsChanged();
        }
    }

    /// <summary>The property of an item that <see cref="SelectedValue"/> has. Empty for the item itself.</summary>
    [Category("Data")]
    [DefaultValue("")]
    [Description("The property of an item that SelectedValue has. Empty for the item itself.")]
    [AllowNull]
    public string ValueMemberPath
    {
        get => _valueMemberPath;
        set
        {
            _valueMemberPath = value ?? string.Empty;
            _value = _valueMemberPath.Length == 0 ? null : TreeDataGridAccessor.FromPath(_valueMemberPath);
            foreach (Entry entry in _entries)
            {
                if (entry.IsFromValue)
                {
                    // It was given before the property was known.
                    entry.Item = _value is null ? entry.Value : null;
                }
                else
                {
                    entry.Value = ValueOf(entry.Item!);
                }
            }

            NoteKeys();
            Refind();
        }
    }

    /// <summary>The property of an item that has its children, empty for a list without a hierarchy.</summary>
    [Category("Data")]
    [DefaultValue("")]
    [Description("The property of an item that has its children, empty for a list without a hierarchy.")]
    [AllowNull]
    public string ChildrenMemberPath
    {
        get => _grid.ChildrenMemberPath;
        set
        {
            _grid.ChildrenMemberPath = value;
            Refind();
        }
    }

    /// <summary>The columns of the list. Without any it has one, with the texts that the field shows.</summary>
    [Category("Data")]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    [MergableProperty(false)]
    [Description("The columns of the list. Without any it has one, with the texts that the field shows.")]
    public TreeDataGridColumnCollection Columns => _grid.Columns;

    /// <summary>Whether the headers of <see cref="Columns"/> show.</summary>
    [Category("Appearance")]
    [DefaultValue(true)]
    [Description("Whether the headers of the columns show.")]
    public bool ColumnHeadersVisible { get; set; } = true;

    /// <summary>Which items the list has, null for all: those that go with what other fields say.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<object, bool>? Filter
    {
        get => _filter;
        set
        {
            _filter = value;
            ApplySearch();
        }
    }

    /// <summary>Says for each item whether the user can take it, null for all.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<object, bool>? IsEnabledSelector { get; set; }

    /// <summary>The text of an item.</summary>
    public string GetItemText(object item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return TextOf(item);
    }

    private string TextOf(object item)
    {
        if (_displaySelector is not null)
        {
            return _displaySelector(item) ?? string.Empty;
        }

        if (_display is null)
        {
            foreach (TreeDataGridColumn column in Columns)
            {
                if (column is TreeDataGridTextColumn && column.Definition.Accessor is not null)
                {
                    return column.Definition.GetItemText(item);
                }
            }
        }

        return Convert.ToString(_display is null ? item : _display.GetValue(item), CultureInfo.CurrentCulture) ?? string.Empty;
    }

    private object? ValueOf(object item) => _value is null ? item : _value.GetValue(item);

    /// <summary>What two values are compared by: a number of a table is the same as that of a list, whatever its type.</summary>
    private static object KeyOf(object? value) => value switch
    {
        null or DBNull => s_noValue,
        byte or sbyte or short or ushort or int or uint or long or ulong => Convert.ToDecimal(value, CultureInfo.InvariantCulture),
        _ => value,
    };

    private object KeyOfItem(object item) => _value is null ? item : KeyOf(_value.GetValue(item));

    /// <summary>All items, also those below others.</summary>
    private IEnumerable<object> AllItems()
    {
        Stack<IEnumerator> open = new();
        if (_grid.Source.Items is not { } top)
        {
            yield break;
        }

        open.Push(top.GetEnumerator());
        while (open.TryPeek(out IEnumerator? level))
        {
            if (!level.MoveNext())
            {
                open.Pop();
                (level as IDisposable)?.Dispose();
                continue;
            }

            if (level.Current is not { } item)
            {
                continue;
            }

            yield return item;
            if (_grid.Source.ChildrenSelector?.Invoke(item) is { } children)
            {
                open.Push(children.GetEnumerator());
            }
        }
    }

    // ---- The selection ----

    /// <summary>Whether the field takes one item or several.</summary>
    [Category("Behavior")]
    [DefaultValue(LookupSelectionMode.Single)]
    [RefreshProperties(RefreshProperties.All)]
    [Description("Whether the field takes one item or several.")]
    public LookupSelectionMode SelectionMode
    {
        get => _mode;
        set
        {
            if (_mode == value)
            {
                return;
            }

            DroppedDown = false;
            StopSearch();
            _mode = value;
            Write(string.Empty);
            _grid.ColumnsAreOld();
            if (value == LookupSelectionMode.Single && _entries.Count > 1)
            {
                Change([_entries[0]], byUser: false);
            }

            ShowSelection();
        }
    }

    /// <summary>The most items that the user can take, 0 for any number.</summary>
    [Category("Behavior")]
    [DefaultValue(0)]
    [Description("The most items that the user can take, 0 for any number.")]
    public int MaxSelectionCount
    {
        get => _maxSelection;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _maxSelection = value;
        }
    }

    /// <summary>
    ///  The item, the first of several, null for none. It is null too while the list doesn't have the item of
    ///  <see cref="SelectedValue"/>. An item that isn't in the list can be set.
    /// </summary>
    [Browsable(false)]
    [Bindable(true)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public object? SelectedItem
    {
        get
        {
            FindItems();
            return _entries.Count == 0 ? null : _entries[0].Item;
        }
        set => Change(value is null or DBNull ? [] : [EntryOf(value)], byUser: false);
    }

    /// <summary>
    ///  The <see cref="ValueMemberPath"/> of the item, null for none. A value stays when the list doesn't have its item: it can be
    ///  set before the list, and a record isn't changed by a list that is too short.
    /// </summary>
    [Browsable(false)]
    [Bindable(true)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public object? SelectedValue
    {
        get => _entries.Count == 0 ? null : _entries[0].Value;
        set => Change(value is null or DBNull ? [] : [EntryOfValue(value)], byUser: false);
    }

    /// <summary>The items, in the order in which they were taken. Setting it selects these and no others.</summary>
    [Browsable(false)]
    [Bindable(true)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IReadOnlyList<object> SelectedItems
    {
        get
        {
            FindItems();
            return [.. _entries.Where(e => e.Item is not null).Select(e => e.Item!)];
        }
        set => Change([.. (value ?? []).Where(i => i is not (null or DBNull)).Select(EntryOf)], byUser: false);
    }

    /// <summary>The <see cref="ValueMemberPath"/> of all items, in the order in which they were taken.</summary>
    [Browsable(false)]
    [Bindable(true)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IReadOnlyList<object?> SelectedValues
    {
        get => [.. _entries.Select(e => e.Value)];
        set => Change([.. (value ?? []).Where(v => v is not (null or DBNull)).Select(v => EntryOfValue(v!))], byUser: false);
    }

    /// <summary>Whether an item is selected.</summary>
    public bool IsSelected(object item) => item is not null && _keys.Contains(KeyOfItem(item));

    /// <summary>Selects nothing.</summary>
    public void ClearSelection() => Change([], byUser: false);

    private Entry EntryOf(object item) => new() { Item = item, Value = ValueOf(item) };

    private Entry EntryOfValue(object value) => new() { Value = value, IsFromValue = true, Item = _value is null ? value : null };

    private object KeyOf(Entry entry) => _value is null ? entry.Item ?? s_noValue : KeyOf(entry.Value);

    private void NoteKeys()
    {
        _keys.Clear();
        foreach (Entry entry in _entries)
        {
            _keys.Add(KeyOf(entry));
        }
    }

    private void Change(List<Entry> entries, bool byUser)
    {
        if (_mode == LookupSelectionMode.Single && entries.Count > 1)
        {
            entries.RemoveRange(1, entries.Count - 1);
        }

        // Each one once.
        HashSet<object> seen = [];
        entries.RemoveAll(e => !seen.Add(KeyOf(e)));
        bool same = entries.Count == _entries.Count && !entries.Where((e, i) => !Equals(KeyOf(e), KeyOf(_entries[i]))).Any();
        if (same && entries.Count > 0 && entries.Zip(_entries).All(p => p.First.Item is null || ReferenceEquals(p.First.Item, p.Second.Item)))
        {
            StopSearch();
            ShowSelection();
            return;
        }

        HashSet<Entry> kept = [.. entries];
        foreach (Entry entry in _entries)
        {
            if (!kept.Contains(entry))
            {
                Unwatch(entry);
            }
        }

        _entries = entries;
        _currentToken = -1;
        NoteKeys();
        _lost = _entries.Exists(e => e.Item is null);
        StopSearch(keepText: byUser && _mode == LookupSelectionMode.Multiple);
        ShowSelection();
        if (same)
        {
            // Another object for the same value.
            return;
        }

        OnSelectionChanged(EventArgs.Empty);
        if (byUser)
        {
            OnSelectionChangeCommitted(EventArgs.Empty);
        }
    }

    private void Unwatch(Entry entry)
    {
        if (entry.Watched is { } watched)
        {
            watched.PropertyChanged -= OnSelectedItemChanged;
            entry.Watched = null;
        }
    }

    /// <summary>An item in the field has another text now.</summary>
    private void OnSelectedItemChanged(object? sender, PropertyChangedEventArgs e) => OnOwnThread(ShowSelection);

    private void OnOwnThread(Action action)
    {
        if (IsHandleCreated && !IsDisposed && InvokeRequired)
        {
            BeginInvoke(action);
        }
        else
        {
            action();
        }
    }

    /// <summary>The list has other items: those of the values are looked for again, once, when they are needed.</summary>
    private void Refind()
    {
        _lost |= _renewed || _entries.Exists(e => e.Item is null);
        if (!_lost || _entries.Count == 0)
        {
            _renewed = false;
            return;
        }

        if (!IsHandleCreated)
        {
            ShowSelection();
        }
        else if (!_posted)
        {
            _posted = true;
            BeginInvoke(() =>
            {
                _posted = false;
                if (!IsDisposed)
                {
                    ShowSelection();
                }
            });
        }
    }

    private void FindItems()
    {
        if (!_lost)
        {
            return;
        }

        _lost = false;
        bool all = _renewed;
        _renewed = false;
        if (_value is null || _entries.Count == 0)
        {
            return;
        }

        Dictionary<object, Entry> wanted = [];
        foreach (Entry entry in _entries)
        {
            if (all || entry.Item is null)
            {
                wanted.TryAdd(KeyOf(entry), entry);
            }
        }

        foreach (object item in AllItems())
        {
            if (wanted.Count == 0)
            {
                break;
            }

            if (wanted.Remove(KeyOfItem(item), out Entry? entry))
            {
                if (entry.Item != item)
                {
                    Unwatch(entry);
                }

                entry.Item = item;
            }
        }
    }

    private void OnRowsChanged(object? sender, EventArgs e)
    {
        if (!_applying)
        {
            _texts = null;
            _byText = null;
            _allState = null;
            if (_entries.Exists(static entry => entry.Item is null))
            {
                Refind();
            }

            _dropDown?.OnListChanged();
        }
    }

    private void OnRowChanged(object? sender, TreeDataGridRowEventArgs e)
    {
        _texts?.Remove(e.Item);
        _byText = null;
    }

    private void OnTextsChanged()
    {
        _texts = null;
        _grid.ColumnsAreOld();
        ShowSelection();
    }

    private string TextOf(Entry entry)
        => entry.Item is { } item ? TextOf(item)
            // Before there is a list nobody can say what the value means.
            : _grid.Source.Rows.Count > 0 || SearchProvider is not null ? Convert.ToString(entry.Value, CultureInfo.CurrentCulture) ?? string.Empty : string.Empty;

    /// <summary>The field shows what is selected.</summary>
    private void ShowSelection()
    {
        FindItems();
        if (_mode == LookupSelectionMode.Single && !_searching)
        {
            Write(_entries.Count == 0 ? string.Empty : TextOf(_entries[0]));
        }

        // (many can be selected with one click: only those are followed that the field can show)
        for (int i = 0; i < _entries.Count && i < 100; i++)
        {
            Entry entry = _entries[i];
            if (entry.Watched is null && entry.Item is INotifyPropertyChanged item)
            {
                item.PropertyChanged += OnSelectedItemChanged;
                entry.Watched = item;
            }
        }

        _allState = null;
        ArrangeField();
        Invalidate();
        _dropDown?.Invalidate(invalidateChildren: true);
        if (Text != _shownText)
        {
            _shownText = Text;
            OnTextChanged(EventArgs.Empty);
        }
    }

    private string _shownText = string.Empty;

    /// <summary>
    ///  The text of what is selected, with commas between several. Setting it selects the item with this text; without one nothing
    ///  changes.
    /// </summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [AllowNull]
    public override string Text
    {
        get
        {
            FindItems();
            return _entries.Count switch { 0 => string.Empty, 1 => TextOf(_entries[0]), _ => string.Join(", ", _entries.Select(TextOf)) };
        }
        set
        {
            if (string.IsNullOrEmpty(value))
            {
                ClearSelection();
            }
            else if (FindByText(value) is { } item)
            {
                SelectedItem = item;
            }
        }
    }

    // ---- Behavior and look ----

    /// <summary>Which items are found for what the user writes.</summary>
    [Category("Behavior")]
    [DefaultValue(LookupSearchMode.Words)]
    [Description("Which items are found for what the user writes.")]
    public LookupSearchMode SearchMode
    {
        get => _searchMode;
        set
        {
            _searchMode = value;
            SyncBox();
        }
    }

    /// <summary>
    ///  Finds the items for what the user writes, on a server or in a database, in place of <see cref="ItemsSource"/>. It is asked
    ///  with an empty text when the list opens. The token is cancelled when the user goes on writing.
    /// </summary>
    [Browsable(false)]
    [DefaultValue(null)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<string, CancellationToken, Task<IEnumerable>>? SearchProvider { get; set; }

    /// <summary>How long the user stops writing before <see cref="SearchProvider"/> is asked, in milliseconds.</summary>
    [Category("Behavior")]
    [DefaultValue(250)]
    [Description("How long the user stops writing before the search provider is asked, in milliseconds.")]
    public int SearchDelay
    {
        get => _searchDelay;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _searchDelay = value;
        }
    }

    private int _searchDelay = 250;

    /// <summary>Whether the user can write what isn't in the list: <see cref="NewItemRequested"/> makes the item for it.</summary>
    [Category("Behavior")]
    [DefaultValue(false)]
    [Description("Whether the user can write what isn't in the list: NewItemRequested makes the item for it.")]
    public bool AllowNewItems { get; set; }

    /// <summary>Whether the user can select nothing.</summary>
    [Category("Behavior")]
    [DefaultValue(true)]
    [Description("Whether the user can select nothing.")]
    public bool AllowClear { get; set; } = true;

    /// <summary>Characters that end an item while several are written or pasted. The end of a line and a tab always do.</summary>
    [Category("Behavior")]
    [DefaultValue(";")]
    [Description("Characters that end an item while several are written or pasted. The end of a line and a tab always do.")]
    [AllowNull]
    public string Separators { get => _separators; set => _separators = value ?? string.Empty; }

    private string _separators = ";";

    /// <summary>Whether the user can't change what is selected.</summary>
    [Category("Behavior")]
    [DefaultValue(false)]
    [Description("Whether the user can't change what is selected.")]
    public bool ReadOnly
    {
        get => _readOnly;
        set
        {
            _readOnly = value;
            if (value)
            {
                DroppedDown = false;
            }

            SyncBox();
        }
    }

    /// <summary>How several items are shown.</summary>
    [Category("Appearance")]
    [DefaultValue(LookupSelectionDisplay.Tokens)]
    [Description("How several items are shown.")]
    public LookupSelectionDisplay SelectionDisplay
    {
        get => _selectionDisplay;
        set
        {
            _selectionDisplay = value;
            ShowSelection();
        }
    }

    /// <summary>How many lines of tokens there can be. The field gets as high as it needs; what has no place is counted at the end.</summary>
    [Category("Appearance")]
    [DefaultValue(1)]
    [Description("How many lines of tokens there can be. The field gets as high as it needs.")]
    public int MaxTokenLines
    {
        get => _maxTokenLines;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maxTokenLines = value;
            ShowSelection();
        }
    }

    /// <summary>What the field shows when nothing is selected.</summary>
    [Category("Appearance")]
    [DefaultValue("")]
    [Localizable(true)]
    [Description("What the field shows when nothing is selected.")]
    [AllowNull]
    public string PlaceholderText
    {
        get => _placeholder;
        set
        {
            _placeholder = value ?? string.Empty;
            ShowSelection();
        }
    }

    /// <summary>Whether there is a button that selects nothing.</summary>
    [Category("Appearance")]
    [DefaultValue(false)]
    [Description("Whether there is a button that selects nothing.")]
    public bool ShowClearButton
    {
        get => _showClear;
        set
        {
            _showClear = value;
            ShowSelection();
        }
    }

    /// <summary>How many rows the list shows without scrolling.</summary>
    [Category("Behavior")]
    [DefaultValue(10)]
    [Description("How many rows the list shows without scrolling.")]
    public int MaxDropDownItems
    {
        get => _maxDropDownItems;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maxDropDownItems = value;
        }
    }

    private int _maxDropDownItems = 10;

    /// <summary>The width of the list, 0 for what its columns need. It is never narrower than the field.</summary>
    [Category("Behavior")]
    [DefaultValue(0)]
    [Description("The width of the list, 0 for what its columns need. It is never narrower than the field.")]
    public int DropDownWidth
    {
        get => _dropDownWidth;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _dropDownWidth = value;
        }
    }

    private int _dropDownWidth;

    /// <summary>Whether the user can give the list another size. It keeps it while the application runs.</summary>
    [Category("Behavior")]
    [DefaultValue(false)]
    [Description("Whether the user can give the list another size.")]
    public bool DropDownResizable { get; set; }

    // ---- Events ----

    /// <summary>Something else is selected.</summary>
    [Category("Behavior")]
    [Description("Something else is selected.")]
    public event EventHandler? SelectionChanged;

    /// <summary>The user selected something else. It isn't raised for what the application does.</summary>
    [Category("Behavior")]
    [Description("The user selected something else.")]
    public event EventHandler? SelectionChangeCommitted;

    /// <summary><see cref="SelectedItem"/> is another one.</summary>
    [Browsable(false)]
    public event EventHandler? SelectedItemChanged;

    /// <summary><see cref="SelectedValue"/> is another one.</summary>
    [Browsable(false)]
    public event EventHandler? SelectedValueChanged;

    /// <summary><see cref="SelectedItems"/> are others.</summary>
    [Browsable(false)]
    public event EventHandler? SelectedItemsChanged;

    /// <summary><see cref="SelectedValues"/> are others.</summary>
    [Browsable(false)]
    public event EventHandler? SelectedValuesChanged;

    /// <summary>The list opens. The application can still give it its items.</summary>
    [Category("Behavior")]
    [Description("The list opens. The application can still give it its items.")]
    public event EventHandler? DropDown;

    /// <summary>The list has closed.</summary>
    [Category("Behavior")]
    [Description("The list has closed.")]
    public event EventHandler? DropDownClosed;

    /// <summary>The user wrote what isn't in the list, with <see cref="AllowNewItems"/>.</summary>
    [Category("Behavior")]
    [Description("The user wrote what isn't in the list, with AllowNewItems.")]
    public event EventHandler<LookupNewItemEventArgs>? NewItemRequested;

    /// <summary>Raises <see cref="SelectionChanged"/> and the events of the properties.</summary>
    protected virtual void OnSelectionChanged(EventArgs e)
    {
        SelectedItemChanged?.Invoke(this, e);
        SelectedValueChanged?.Invoke(this, e);
        SelectedItemsChanged?.Invoke(this, e);
        SelectedValuesChanged?.Invoke(this, e);
        SelectionChanged?.Invoke(this, e);
        if (IsHandleCreated)
        {
            AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        }
    }

    /// <summary>Raises <see cref="SelectionChangeCommitted"/>.</summary>
    protected virtual void OnSelectionChangeCommitted(EventArgs e) => SelectionChangeCommitted?.Invoke(this, e);

    /// <summary>Raises <see cref="DropDown"/>.</summary>
    protected virtual void OnDropDown(EventArgs e) => DropDown?.Invoke(this, e);

    /// <summary>Raises <see cref="DropDownClosed"/>.</summary>
    protected virtual void OnDropDownClosed(EventArgs e) => DropDownClosed?.Invoke(this, e);

    /// <summary>Raises <see cref="NewItemRequested"/>.</summary>
    protected virtual void OnNewItemRequested(LookupNewItemEventArgs e) => NewItemRequested?.Invoke(this, e);

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CloseList(settle: false);
            StopProvider();
            _entries.ForEach(Unwatch);
            _delay?.Dispose();
            _dropDown?.Dispose();
            _grid.Dispose();
        }

        base.Dispose(disposing);
    }
}
