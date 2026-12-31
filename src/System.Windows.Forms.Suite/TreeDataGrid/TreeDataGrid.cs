// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Windows.Input;

namespace System.Windows.Forms.Suite;

/// <summary>
///  A grid whose rows can have children: a tree with columns, or a flat table. It orders and filters the rows, selects rows or
///  cells, lets the user change values and drag rows to other places, and stays fast with hundreds of thousands of rows.
/// </summary>
/// <remarks>
///  <para>
///   The rows come from <see cref="ItemsSource"/> (a list, a DataTable, a BindingSource) with <see cref="ChildrenMemberPath"/> for the
///   children, or from a <see cref="TreeDataGridSource"/> of a view model, which can also bring the columns.
///  </para>
///  <para>
///   Keys: the arrows move and open rows, letters search, F2 edits, Enter activates, Ctrl+C copies. Ctrl+Left and Ctrl+Right go
///   to another column, F3 orders by it, Ctrl+Plus and Ctrl+Minus change its width. Alt with an arrow moves a row.
///  </para>
/// </remarks>
[ToolboxItem(true)]
[ToolboxBitmap(typeof(TreeDataGrid), "TreeDataGrid.png")]
[DefaultProperty(nameof(Columns))]
[DefaultEvent(nameof(SelectionChanged))]
[Description("A grid whose rows can have children, with sorting, filtering, editing and drag and drop.")]
public partial class TreeDataGrid : Control, ITreeDataGridView
{
    private readonly TreeDataGridController _controller;
    private readonly Func<bool> _mustSwitch;
    private readonly TreeDataGridSource _own = new();
    private readonly List<TreeDataGridColumn> _generated = [];
    private TreeDataGridSource _source;
    private object? _itemsSource;
    private string _childrenMemberPath = string.Empty;
    private string _hasChildrenMemberPath = string.Empty;
    private string _isExpandedMemberPath = string.Empty;
    private TreeDataGridLines _gridLines = TreeDataGridLines.Horizontal;
    private TreeDataGridColumnFitting _columnFitting;
    private BorderStyle _borderStyle = BorderStyle.FixedSingle;
    private Color _alternatingRowColor;
    private string _emptyText = string.Empty;
    private int _rowHeight;
    private int _headerHeight;
    private int _indent = 16;
    private int _frozen;
    private bool _headersVisible = true;
    private bool _alternatingRows;
    private bool _showsSelection = true;
    private bool _readOnly;

    /// <summary>Creates an empty grid.</summary>
    public TreeDataGrid()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw
            | ControlStyles.Selectable | ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, true);
        _controller = new TreeDataGridController(this);
        _automation = new TreeDataGridAutomation(this, _controller);
        _mustSwitch = () => ThreadOwner.IsHandleCreated && ThreadOwner.InvokeRequired;
        _vScroll = new PlanningScrollBar(vertical: true, this);
        _hScroll = new PlanningScrollBar(vertical: false, this) { SmallChange = 40 };
        _vScroll.ValueChanged += OnScrolled;
        _hScroll.ValueChanged += OnScrolled;
        Columns = new TreeDataGridColumnCollection(this);
        _source = _own;
        Attach();
    }

    /// <inheritdoc/>
    protected override Size DefaultSize => new(400, 240);

    // ---- The rows ----

    /// <summary>The items at the top: a list, a DataTable, a BindingSource. Lists that tell of their changes are followed.</summary>
    [Category("Data")]
    [DefaultValue(null)]
    [RefreshProperties(RefreshProperties.Repaint)]
    [AttributeProvider(typeof(IListSource))]
    [Description("The items at the top: a list, a DataTable, a BindingSource.")]
    public object? ItemsSource
    {
        get => _itemsSource;
        set
        {
            if (value is not (null or IEnumerable or IListSource))
            {
                throw new ArgumentException("Items are a list, a table or a BindingSource.", nameof(value));
            }

            _itemsSource = value;
            if (value is not null && _source != _own)
            {
                Source = null;
            }

            _own.Items = value as IEnumerable ?? (value as IListSource)?.GetList();
        }
    }

    /// <summary>
    ///  Rows of a view model, with their order, filter and selection, and columns when <see cref="Columns"/> is empty. Several
    ///  grids can show the same. Null for those of <see cref="ItemsSource"/>; the property always gives the one that is shown.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [AllowNull]
    public TreeDataGridSource Source
    {
        get => _source;
        set
        {
            value ??= _own;
            if (value == _source)
            {
                return;
            }

            _controller.EndEdit(cancel: true);
            Detach();
            _source = value;
            Attach();
            _vScroll.Value = 0;
            OnColumnsChanged();
            SourceChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The property of an item that has its children, empty for rows without a hierarchy.</summary>
    [Category("Data")]
    [DefaultValue("")]
    [Description("The property of an item that has its children, empty for rows without a hierarchy.")]
    [AllowNull]
    public string ChildrenMemberPath
    {
        get => _childrenMemberPath;
        set
        {
            _childrenMemberPath = value ?? string.Empty;
            TreeDataGridAccessor? read = Path(value);
            _own.ChildrenSelector = read is null ? null : item => read.GetValue(item) as IEnumerable;
        }
    }

    /// <summary>The property of an item that says whether it has children, so that they aren't read before it is opened.</summary>
    [Category("Data")]
    [DefaultValue("")]
    [Description("The property of an item that says whether it has children, so that they aren't read before it is opened.")]
    [AllowNull]
    public string HasChildrenMemberPath
    {
        get => _hasChildrenMemberPath;
        set
        {
            _hasChildrenMemberPath = value ?? string.Empty;
            TreeDataGridAccessor? read = Path(value);
            _own.HasChildrenSelector = read is null ? null : item => read.GetValue(item) is true;
        }
    }

    /// <summary>The property of an item that says whether it is expanded, and gets what the user does.</summary>
    [Category("Data")]
    [DefaultValue("")]
    [Description("The property of an item that says whether it is expanded, and gets what the user does.")]
    [AllowNull]
    public string IsExpandedMemberPath
    {
        get => _isExpandedMemberPath;
        set
        {
            _isExpandedMemberPath = value ?? string.Empty;
            _own.ExpandedAccessor = Path(value);
        }
    }

    private static TreeDataGridAccessor? Path(string? path) => string.IsNullOrEmpty(path) ? null : TreeDataGridAccessor.FromPath(path);

    /// <summary>Which items show, null for all. Those above one that shows do too, and are opened.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<object, bool>? Filter { get => _source.Filter; set => _source.Filter = value; }

    /// <summary>The rows that show, from the top down.</summary>
    [Browsable(false)]
    public IReadOnlyList<TreeDataGridRow> Rows => _source.Rows;

    // ---- The columns ----

    /// <summary>The columns.</summary>
    [Category("Data")]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    [MergableProperty(false)]
    [Description("The columns.")]
    public TreeDataGridColumnCollection Columns { get; }

    /// <summary>Templates by name, for the template columns of a <see cref="TreeDataGridSource"/>.</summary>
    [Browsable(false)]
    public IDictionary<string, TreeDataGridCellTemplate> CellTemplates { get; } = new Dictionary<string, TreeDataGridCellTemplate>();

    /// <summary>How the columns share the width.</summary>
    [Category("Layout")]
    [DefaultValue(TreeDataGridColumnFitting.Standard)]
    [Description("How the columns share the width.")]
    public TreeDataGridColumnFitting ColumnFitting { get => _columnFitting; set => Set(ref _columnFitting, value); }

    /// <summary>How many columns, from the first on, stay in view while the others scroll.</summary>
    [Category("Layout")]
    [DefaultValue(0)]
    [Description("How many columns, from the first on, stay in view while the others scroll.")]
    public int FrozenColumnCount
    {
        get => _frozen;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            Set(ref _frozen, value);
        }
    }

    // ---- Look ----

    /// <summary>The border.</summary>
    [Category("Appearance")]
    [DefaultValue(BorderStyle.FixedSingle)]
    [Description("The border.")]
    public BorderStyle BorderStyle { get => _borderStyle; set => Set(ref _borderStyle, value); }

    /// <summary>Whether the headers of the columns show.</summary>
    [Category("Appearance")]
    [DefaultValue(true)]
    [Description("Whether the headers of the columns show.")]
    public bool HeadersVisible { get => _headersVisible; set => Set(ref _headersVisible, value); }

    /// <summary>The height of the headers, 0 for that of the font.</summary>
    [Category("Layout")]
    [DefaultValue(0)]
    [Description("The height of the headers, 0 for that of the font.")]
    public int HeaderHeight
    {
        get => _headerHeight;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            Set(ref _headerHeight, value);
        }
    }

    /// <summary>The height of all rows, 0 for what the font, wrapped texts and templates need.</summary>
    [Category("Layout")]
    [DefaultValue(0)]
    [Description("The height of all rows, 0 for what the font, wrapped texts and templates need.")]
    public int RowHeight
    {
        get => _rowHeight;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            Set(ref _rowHeight, value);
        }
    }

    /// <summary>How far the rows of each level are moved in.</summary>
    [Category("Layout")]
    [DefaultValue(16)]
    [Description("How far the rows of each level are moved in.")]
    public int Indent
    {
        get => _indent;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            if (_indent != value)
            {
                _indent = value;
                ForgetSizes();
            }
        }
    }

    /// <summary>The lines between the cells.</summary>
    [Category("Appearance")]
    [DefaultValue(TreeDataGridLines.Horizontal)]
    [Description("The lines between the cells.")]
    public TreeDataGridLines GridLines { get => _gridLines; set => Set(ref _gridLines, value); }

    /// <summary>Whether every other row has another background.</summary>
    [Category("Appearance")]
    [DefaultValue(false)]
    [Description("Whether every other row has another background.")]
    public bool AlternatingRows { get => _alternatingRows; set => Set(ref _alternatingRows, value); }

    /// <summary>The background of every other row, empty for one that goes with the theme.</summary>
    [Category("Appearance")]
    [Description("The background of every other row, empty for one that goes with the theme.")]
    public Color AlternatingRowColor { get => _alternatingRowColor; set => Set(ref _alternatingRowColor, value); }

    private bool ShouldSerializeAlternatingRowColor() => !_alternatingRowColor.IsEmpty;

    private void ResetAlternatingRowColor() => AlternatingRowColor = Color.Empty;

    /// <summary>Whether selected rows and cells look different.</summary>
    [Category("Appearance")]
    [DefaultValue(true)]
    [Description("Whether selected rows and cells look different.")]
    public bool ShowSelectionHighlight { get => _showsSelection; set => Set(ref _showsSelection, value); }

    /// <summary>What is written below the headers when there are no rows.</summary>
    [Category("Appearance")]
    [DefaultValue("")]
    [Localizable(true)]
    [Description("What is written below the headers when there are no rows.")]
    [AllowNull]
    public string EmptyText { get => _emptyText; set => Set(ref _emptyText, value ?? string.Empty); }

    /// <summary>Whether a cut off text shows whole in a tooltip.</summary>
    [Category("Behavior")]
    [DefaultValue(true)]
    [Description("Whether a cut off text shows whole in a tooltip.")]
    public bool ShowCellToolTips { get; set; } = true;

    // ---- What the user can do ----

    /// <summary>Whether the user can't change values.</summary>
    [Category("Behavior")]
    [DefaultValue(false)]
    [Description("Whether the user can't change values.")]
    public bool IsReadOnly
    {
        get => _readOnly;
        set
        {
            Set(ref _readOnly, value);
            _controller.CheckEdit();
        }
    }

    /// <summary>Whether a click on a header orders the rows.</summary>
    [Category("Behavior")]
    [DefaultValue(true)]
    [Description("Whether a click on a header orders the rows. Shift adds a column to the order, Ctrl takes the order away.")]
    public bool CanUserSortColumns { get; set; } = true;

    /// <summary>Whether a third click on a header takes the order away.</summary>
    [Category("Behavior")]
    [DefaultValue(false)]
    [Description("Whether a third click on a header takes the order away.")]
    public bool AllowTriStateSorting { get; set; }

    /// <summary>Whether Ctrl and a click on a header take every order away.</summary>
    [Category("Behavior")]
    [DefaultValue(true)]
    [Description("Whether Ctrl and a click on a header take every order away.")]
    public bool CanUserResetSort { get; set; } = true;

    /// <summary>Whether the user can change the widths of columns.</summary>
    [Category("Behavior")]
    [DefaultValue(true)]
    [Description("Whether the user can change the widths of columns.")]
    public bool CanUserResizeColumns { get; set; } = true;

    /// <summary>Whether the user can drag rows to other places. They move in the lists of the application.</summary>
    [Category("Behavior")]
    [DefaultValue(false)]
    [Description("Whether the user can drag rows to other places, or move them with Alt and the arrows. They move in the lists of the application.")]
    public bool CanUserReorderRows { get; set; }

    /// <summary>Whether letters that are typed go to the next row that begins with them.</summary>
    [Category("Behavior")]
    [DefaultValue(true)]
    [Description("Whether letters that are typed go to the next row that begins with them.")]
    public bool IsTextSearchEnabled { get; set; } = true;

    /// <summary>What activates a row.</summary>
    [Category("Behavior")]
    [DefaultValue(TreeDataGridActivationGestures.Default)]
    [Description("What activates a row.")]
    public TreeDataGridActivationGestures RowActivationGestures { get; set; } = TreeDataGridActivationGestures.Default;

    /// <summary>Runs when a row is activated.</summary>
    [Browsable(false)]
    [DefaultValue(null)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ICommand? RowActivationCommand { get; set; }

    /// <summary>What <see cref="RowActivationCommand"/> gets, null for the item of the row.</summary>
    [Browsable(false)]
    [DefaultValue(null)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public object? RowActivationCommandParameter { get; set; }

    // ---- Selection ----

    /// <summary>How much the user can select.</summary>
    [Category("Behavior")]
    [DefaultValue(TreeDataGridSelectionMode.Single)]
    [Description("How much the user can select.")]
    public TreeDataGridSelectionMode SelectionMode { get => _source.SelectionMode; set => _source.SelectionMode = value; }

    /// <summary>Whether the user selects rows or cells.</summary>
    [Category("Behavior")]
    [DefaultValue(TreeDataGridSelectionUnit.Row)]
    [Description("Whether the user selects rows or cells.")]
    public TreeDataGridSelectionUnit SelectionUnit { get => _source.SelectionUnit; set => _source.SelectionUnit = value; }

    /// <summary>Whether the same items stay selected when other ones come in place of all.</summary>
    [Category("Behavior")]
    [DefaultValue(true)]
    [Description("Whether the same items stay selected when other ones come in place of all.")]
    public bool PreserveSelectionOnSourceReset { get => _source.PreserveSelectionOnSourceReset; set => _source.PreserveSelectionOnSourceReset = value; }

    /// <summary>The item that was selected last, null for none. Setting it selects only this item, also below a closed row.</summary>
    [Browsable(false)]
    [Bindable(true)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public object? SelectedItem { get => _source.SelectedItem; set => _source.SelectedItem = value; }

    /// <summary>The items of the selected rows. Setting it selects these and no others.</summary>
    [Browsable(false)]
    [Bindable(true)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IReadOnlyList<object> SelectedItems { get => _source.SelectedItems; set => _source.SelectItems(value); }

    /// <summary>The selected rows.</summary>
    [Browsable(false)]
    public IReadOnlyList<TreeDataGridRow> SelectedRows => _source.SelectedRows;

    /// <summary>The selected cells, when cells are selected.</summary>
    [Browsable(false)]
    public IReadOnlyList<TreeDataGridCellInfo> SelectedCells => _source.SelectedCells;

    // ---- Doing it from code ----

    /// <summary>Scrolls until a row is in view. The rows above it are opened.</summary>
    /// <returns>False when the item isn't in the source or was filtered out.</returns>
    public bool ScrollIntoView(object item) => item is TreeDataGridRow row ? Show(row) : _source.FindRow(item) is { } found && Show(found);

    /// <summary>Scrolls until the row at a place of the hierarchy is in view. The rows above it are opened.</summary>
    public bool ScrollIntoView(TreeDataGridPath path) => _source.RowAt(path) is { } row && Show(row);

    private bool Show(TreeDataGridRow row)
    {
        if (!_source.Reveal(row))
        {
            return false;
        }

        ScrollTo(row, null);
        return true;
    }

    /// <summary>Lets the user change a cell.</summary>
    /// <returns>False when it can't be changed.</returns>
    public bool BeginEdit(TreeDataGridRow row, TreeDataGridColumn column)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(column);
        return Show(row) && _controller.BeginEdit(new TreeDataGridCellInfo(row, column.Definition));
    }

    /// <summary>The item gets what the user wrote.</summary>
    /// <returns>False when it didn't take it: the editor stays open.</returns>
    public bool CommitEdit() => _controller.EndEdit(cancel: false);

    /// <summary>Ends the editing and leaves the item as it was.</summary>
    public void CancelEdit() => _controller.EndEdit(cancel: true);

    /// <summary>Whether a cell is being edited.</summary>
    [Browsable(false)]
    public bool IsEditing => _controller.IsEditing;

    /// <summary>Copies the selected rows or cells as a table that a spreadsheet understands.</summary>
    public bool CopySelection() => _controller.Copy();

    private void Set<T>(ref T field, T value)
    {
        if (!EqualityComparer<T>.Default.Equals(field, value))
        {
            field = value;
            InvalidateLayout();
        }
    }

    // ---- Events ----

    /// <summary>Another <see cref="Source"/> is shown.</summary>
    [Category("Data")]
    [Description("Another source is shown.")]
    public event EventHandler? SourceChanged;

    /// <summary>Other rows or cells are selected.</summary>
    [Category("Behavior")]
    [Description("Other rows or cells are selected.")]
    public event EventHandler<TreeDataGridSelectionChangedEventArgs>? SelectionChanged;

    /// <summary>The user activated a row, with a double click or Enter.</summary>
    [Category("Action")]
    [Description("The user activated a row, with a double click or Enter.")]
    public event EventHandler<TreeDataGridRowEventArgs>? RowActivated;

    /// <summary>The user expands a row.</summary>
    [Category("Behavior")]
    [Description("The user expands a row.")]
    public event EventHandler<TreeDataGridRowCancelEventArgs>? RowExpanding;

    /// <summary>A row was expanded.</summary>
    [Category("Behavior")]
    [Description("A row was expanded.")]
    public event EventHandler<TreeDataGridRowEventArgs>? RowExpanded;

    /// <summary>The user collapses a row.</summary>
    [Category("Behavior")]
    [Description("The user collapses a row.")]
    public event EventHandler<TreeDataGridRowCancelEventArgs>? RowCollapsing;

    /// <summary>A row was collapsed.</summary>
    [Category("Behavior")]
    [Description("A row was collapsed.")]
    public event EventHandler<TreeDataGridRowEventArgs>? RowCollapsed;

    /// <summary>The user orders the rows by a column.</summary>
    [Category("Behavior")]
    [Description("The user orders the rows by a column.")]
    public event EventHandler<TreeDataGridSortingEventArgs>? ColumnSorting;

    /// <summary>The rows are in another order.</summary>
    [Category("Behavior")]
    [Description("The rows are in another order.")]
    public event EventHandler? Sorted;

    /// <summary>The editing of a cell begins.</summary>
    [Category("Behavior")]
    [Description("The editing of a cell begins.")]
    public event EventHandler<TreeDataGridCellEditStartingEventArgs>? CellEditStarting;

    /// <summary>An item gets a value from the user.</summary>
    [Category("Behavior")]
    [Description("An item gets a value from the user.")]
    public event EventHandler<TreeDataGridCellEditEndingEventArgs>? CellEditEnding;

    /// <summary>The editing of a cell has ended; <see cref="TreeDataGridRowCancelEventArgs.Cancel"/> says that the item stayed as it was.</summary>
    [Category("Behavior")]
    [Description("The editing of a cell has ended.")]
    public event EventHandler<TreeDataGridCellEditStartingEventArgs>? CellEditEnded;

    /// <summary>An item didn't take a value.</summary>
    [Category("Behavior")]
    [Description("An item didn't take a value.")]
    public event EventHandler<TreeDataGridCellEditFailedEventArgs>? CellEditFailed;

    /// <summary>The user starts to drag rows.</summary>
    [Category("Drag Drop")]
    [Description("The user starts to drag rows.")]
    public event EventHandler<TreeDataGridRowDragStartingEventArgs>? RowDragStarting;

    /// <summary>The user drags rows over a place.</summary>
    [Category("Drag Drop")]
    [Description("The user drags rows over a place.")]
    public event EventHandler<TreeDataGridRowDropEventArgs>? RowDragOver;

    /// <summary>The user drops rows.</summary>
    [Category("Drag Drop")]
    [Description("The user drops rows.")]
    public event EventHandler<TreeDataGridRowDropEventArgs>? RowDrop;

    /// <summary>A row comes into view.</summary>
    [Category("Appearance")]
    [Description("A row comes into view.")]
    public event EventHandler<TreeDataGridRowEventArgs>? RowPrepared;

    /// <summary>A row goes out of view.</summary>
    [Category("Appearance")]
    [Description("A row goes out of view.")]
    public event EventHandler<TreeDataGridRowEventArgs>? RowClearing;

    /// <summary>The control of a template column was filled for a cell.</summary>
    [Category("Appearance")]
    [Description("The control of a template column was filled for a cell.")]
    public event EventHandler<TreeDataGridCellControlEventArgs>? CellPrepared;

    /// <summary>The control of a template column is no longer used for a cell.</summary>
    [Category("Appearance")]
    [Description("The control of a template column is no longer used for a cell.")]
    public event EventHandler<TreeDataGridCellControlEventArgs>? CellClearing;

    /// <summary>A cell is about to be drawn: another text, color, font or picture can be given.</summary>
    [Category("Appearance")]
    [Description("A cell is about to be drawn: another text, color, font or picture can be given.")]
    public event EventHandler<TreeDataGridCellFormattingEventArgs>? CellFormatting;

    /// <summary>A cell is drawn. With <see cref="HandledEventArgs.Handled"/> the grid draws nothing more in it.</summary>
    [Category("Appearance")]
    [Description("A cell is drawn. The application can draw it itself.")]
    public event EventHandler<TreeDataGridCellPaintingEventArgs>? CellPainting;

    /// <summary>A header is drawn. With <see cref="HandledEventArgs.Handled"/> the grid draws nothing more in it.</summary>
    [Category("Appearance")]
    [Description("A header is drawn. The application can draw it itself.")]
    public event EventHandler<TreeDataGridHeaderPaintingEventArgs>? HeaderPainting;

    // ---- What the source tells ----

    private void Attach()
    {
        _source.Attach(_mustSwitch, OnOwnThread);
        _source.ColumnOrder = () => [.. VisibleColumns.Select(c => c.Definition)];
        _source.RowsChanged += OnSourceRowsChanged;
        _source.RowChanged += OnSourceRowChanged;
        _source.SortChanged += OnSourceSortChanged;
        _source.SelectionChanged += OnSourceSelectionChanged;
        _source.RowExpanding += OnSourceRowExpanding;
        _source.RowExpanded += OnSourceRowExpanded;
        _source.RowCollapsing += OnSourceRowCollapsing;
        _source.RowCollapsed += OnSourceRowCollapsed;
        _source.Columns.CollectionChanged += OnSourceColumnsChanged;
    }

    private void Detach()
    {
        _source.Detach(_mustSwitch);
        _source.RowsChanged -= OnSourceRowsChanged;
        _source.RowChanged -= OnSourceRowChanged;
        _source.SortChanged -= OnSourceSortChanged;
        _source.SelectionChanged -= OnSourceSelectionChanged;
        _source.RowExpanding -= OnSourceRowExpanding;
        _source.RowExpanded -= OnSourceRowExpanded;
        _source.RowCollapsing -= OnSourceRowCollapsing;
        _source.RowCollapsed -= OnSourceRowCollapsed;
        _source.Columns.CollectionChanged -= OnSourceColumnsChanged;
    }

    // ---- What a grid in a drop-down does in another way (LookupGrid) ----

    /// <summary>The control whose thread the grid belongs to.</summary>
    internal virtual Control ThreadOwner => this;

    /// <summary>Whether the focus stays elsewhere, in the field that the grid drops down from. The grid looks as if it had it.</summary>
    internal virtual bool LeavesFocus => false;

    /// <summary>The room before the text of the first column, for something that the grid itself doesn't know.</summary>
    internal virtual int LeadWidth => 0;

    /// <summary>Draws what is in that room.</summary>
    internal virtual void PaintLead(Graphics g, TreeDataGridRow row, Rectangle bounds, bool usable)
    {
    }

    /// <summary>Draws below the text of a cell.</summary>
    internal virtual void PaintBelowText(Graphics g, TreeDataGridColumn column, string text, Font font, Rectangle bounds, Color color)
    {
    }

    /// <summary>Whether a row can be used.</summary>
    internal virtual bool IsRowUsable(TreeDataGridRow row) => true;

    /// <summary>The key of another control that the grid acts on.</summary>
    internal bool TakeKey(Keys keyData)
    {
        KeyEventArgs e = new(keyData);
        OnKeyDown(e);
        return e.Handled;
    }

    private void OnOwnThread(Action action)
    {
        if (ThreadOwner is { IsHandleCreated: true, IsDisposed: false } owner)
        {
            owner.BeginInvoke(action);
        }
        else
        {
            action();
        }
    }

    private void OnSourceRowsChanged(object? sender, EventArgs e)
    {
        _controller.CheckEdit();
        _measured.Clear();
        InvalidateLayout();
        if (IsHandleCreated)
        {
            AccessibilityNotifyClients(AccessibleEvents.Reorder, -4 /* OBJID_CLIENT */, 0);
        }
    }

    private void OnSourceRowChanged(object? sender, TreeDataGridRowEventArgs e)
    {
        _controller.CheckEdit();
        _measured.Remove(e.Row);
        _stale.Add(e.Row);
        InvalidateLayout();
    }

    private void OnSourceSortChanged(object? sender, EventArgs e)
    {
        InvalidateLayout();
        Sorted?.Invoke(this, e);
    }

    private void OnSourceSelectionChanged(object? sender, TreeDataGridSelectionChangedEventArgs e)
    {
        Invalidate();
        OnSelectionChanged(e);
        NotifySelection();
    }

    /// <summary>Raises <see cref="SelectionChanged"/>.</summary>
    protected virtual void OnSelectionChanged(TreeDataGridSelectionChangedEventArgs e) => SelectionChanged?.Invoke(this, e);

    private void OnSourceRowExpanding(object? sender, TreeDataGridRowCancelEventArgs e) => RowExpanding?.Invoke(this, e);

    private void OnSourceRowExpanded(object? sender, TreeDataGridRowEventArgs e) => RowExpanded?.Invoke(this, e);

    private void OnSourceRowCollapsing(object? sender, TreeDataGridRowCancelEventArgs e) => RowCollapsing?.Invoke(this, e);

    private void OnSourceRowCollapsed(object? sender, TreeDataGridRowEventArgs e) => RowCollapsed?.Invoke(this, e);

    private void OnSourceColumnsChanged(object? sender, EventArgs e) => OnColumnsChanged();

    // ---- What the controller asks for ----

    IReadOnlyList<ITreeDataGridViewColumn> ITreeDataGridView.VisibleColumns => VisibleColumns;

    /// <summary>Raises <see cref="RowActivated"/>.</summary>
    protected virtual void OnRowActivated(TreeDataGridRowEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        RowActivated?.Invoke(this, e);
        object parameter = RowActivationCommandParameter ?? e.Item;
        if (RowActivationCommand is { } command && command.CanExecute(parameter))
        {
            command.Execute(parameter);
        }
    }

    void ITreeDataGridView.OnRowActivated(TreeDataGridRowEventArgs e) => OnRowActivated(e);

    void ITreeDataGridView.OnColumnSorting(TreeDataGridSortingEventArgs e) => ColumnSorting?.Invoke(this, e);

    void ITreeDataGridView.OnCellEditStarting(TreeDataGridCellEditStartingEventArgs e) => CellEditStarting?.Invoke(this, e);

    void ITreeDataGridView.OnCellEditEnding(TreeDataGridCellEditEndingEventArgs e) => CellEditEnding?.Invoke(this, e);

    void ITreeDataGridView.OnCellEditEnded(TreeDataGridCellEditStartingEventArgs e) => CellEditEnded?.Invoke(this, e);

    void ITreeDataGridView.OnCellEditFailed(TreeDataGridCellEditFailedEventArgs e) => CellEditFailed?.Invoke(this, e);

    void ITreeDataGridView.OnRowDragOver(TreeDataGridRowDropEventArgs e) => RowDragOver?.Invoke(this, e);

    void ITreeDataGridView.OnRowDrop(TreeDataGridRowDropEventArgs e) => RowDrop?.Invoke(this, e);

    void ITreeDataGridView.SetClipboard(string text) => Clipboard.SetText(text);

    void ITreeDataGridView.Announce(string text)
    {
        if (IsHandleCreated)
        {
            AccessibilityObject.RaiseAutomationNotification(Automation.AutomationNotificationKind.Other, Automation.AutomationNotificationProcessing.ImportantMostRecent, text);
        }
    }

    void ITreeDataGridView.Redraw() => Invalidate();

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Detach();
            DisposeView();
            _own.Dispose();
            foreach (TreeDataGridColumn column in Columns)
            {
                column.Dispose();
            }
        }

        base.Dispose(disposing);
    }
}
