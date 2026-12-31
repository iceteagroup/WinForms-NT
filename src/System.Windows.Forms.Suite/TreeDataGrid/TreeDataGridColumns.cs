// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace System.Windows.Forms.Suite;

/// <summary>A column of a <see cref="TreeDataGrid"/>.</summary>
[ToolboxItem(false)]
[DesignTimeVisible(false)]
[DefaultProperty(nameof(HeaderText))]
public abstract class TreeDataGridColumn : Component, ITreeDataGridViewColumn
{
    private string _dataPropertyName = string.Empty;
    private Color _foreColor;
    private Color _backColor;
    private Font? _font;

    private protected TreeDataGridColumn(TreeDataGridColumnDefinition definition)
    {
        Definition = definition;
        definition.PropertyChanged += (_, e) => Grid?.OnColumnChanged(this, e.PropertyName);
    }

    internal static TreeDataGridColumn From(TreeDataGridColumnDefinition definition) => definition.Kind switch
    {
        TreeDataGridColumnKind.CheckBox => new TreeDataGridCheckBoxColumn(definition),
        TreeDataGridColumnKind.Template => new TreeDataGridTemplateColumn(definition),
        TreeDataGridColumnKind.RowNumber => new TreeDataGridRowNumberColumn(definition),
        TreeDataGridColumnKind.RowHeader => new TreeDataGridRowHeaderColumn(definition),
        _ => new TreeDataGridTextColumn(definition),
    };

    /// <summary>What the column shows and how it behaves. The columns of a <see cref="TreeDataGridSource"/> are of this type.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public TreeDataGridColumnDefinition Definition { get; }

    /// <summary>The grid that shows the column.</summary>
    [Browsable(false)]
    public TreeDataGrid? Grid { get; internal set; }

    /// <summary>The name of the column in code.</summary>
    [Browsable(false)]
    [DefaultValue("")]
    [AllowNull]
    public string Name
    {
        get => Site?.Name ?? Definition.AutomationId ?? string.Empty;
        set => Definition.AutomationId = value;
    }

    /// <summary>The text of the header.</summary>
    [Category("Appearance")]
    [DefaultValue("")]
    [Localizable(true)]
    [Description("The text of the header.")]
    [AllowNull]
    public string HeaderText
    {
        get => Definition.Header?.ToString() ?? string.Empty;
        set => Definition.Header = value;
    }

    /// <summary>The property of the items that the column shows, also of an object in the item: <c>Category.Name</c>.</summary>
    [Category("Data")]
    [DefaultValue("")]
    [Description("The property of the items that the column shows, also of an object in the item: Category.Name.")]
    [AllowNull]
    public string DataPropertyName
    {
        get => _dataPropertyName;
        set
        {
            _dataPropertyName = value ?? string.Empty;
            Definition.Accessor = _dataPropertyName.Length == 0 ? null : TreeDataGridAccessor.FromPath(_dataPropertyName);
        }
    }

    /// <summary>The width: Auto, a number of pixels, or a share of the free room such as 2*.</summary>
    [Category("Layout")]
    [Localizable(true)]
    [Description("The width: Auto, a number of pixels, or a share of the free room such as 2*.")]
    public TreeDataGridLength Width { get => Definition.Width; set => Definition.Width = value; }

    private bool ShouldSerializeWidth() => Width != TreeDataGridLength.Auto;

    private void ResetWidth() => Width = TreeDataGridLength.Auto;

    /// <summary>The least width.</summary>
    [Category("Layout")]
    [DefaultValue(24)]
    [Description("The least width.")]
    public int MinWidth
    {
        get => (int)Definition.MinWidth;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            Definition.MinWidth = value;
        }
    }

    /// <summary>The greatest width, 0 for any.</summary>
    [Category("Layout")]
    [DefaultValue(0)]
    [Description("The greatest width, 0 for any.")]
    public int MaxWidth
    {
        get => double.IsPositiveInfinity(Definition.MaxWidth) ? 0 : (int)Definition.MaxWidth;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            Definition.MaxWidth = value == 0 ? double.PositiveInfinity : value;
        }
    }

    /// <summary>The width that the column has now.</summary>
    [Browsable(false)]
    public int ActualWidth
    {
        get
        {
            Grid?.EnsureLayout();
            return (int)Math.Round(((ITreeDataGridViewColumn)this).ActualWidth);
        }
    }

    /// <summary>Whether the column shows.</summary>
    [Category("Appearance")]
    [DefaultValue(true)]
    [Description("Whether the column shows.")]
    public bool Visible { get => Definition.IsVisible; set => Definition.IsVisible = value; }

    /// <summary>Whether the arrows of the hierarchy are in this column. When none says so, they are in the first one that can have them.</summary>
    [Category("Appearance")]
    [DefaultValue(false)]
    [Description("Whether the arrows of the hierarchy are in this column. When none says so, they are in the first one that can have them.")]
    public bool ShowsExpander { get => Definition.ShowsExpander; set => Definition.ShowsExpander = value; }

    /// <summary>Where the texts and the header are.</summary>
    [Category("Appearance")]
    [DefaultValue(TreeDataGridTextAlignment.Start)]
    [Description("Where the texts and the header are, seen in the direction in which they are read.")]
    public TreeDataGridTextAlignment TextAlignment { get => Definition.TextAlignment; set => Definition.TextAlignment = value; }

    /// <summary>Whether the user can change the width.</summary>
    [Category("Behavior")]
    [DefaultValue(true)]
    [Description("Whether the user can change the width.")]
    public bool CanUserResize { get => Definition.CanUserResize; set => Definition.CanUserResize = value; }

    /// <summary>Whether a click on the header orders the rows.</summary>
    [Category("Behavior")]
    [DefaultValue(true)]
    [Description("Whether a click on the header orders the rows.")]
    public bool CanUserSort { get => Definition.CanUserSort; set => Definition.CanUserSort = value; }

    /// <summary>Whether a third click on the header takes the order away; null as the grid says.</summary>
    [Category("Behavior")]
    [DefaultValue(null)]
    [Description("Whether a third click on the header takes the order away; without a value as the grid says.")]
    public bool? AllowTriStateSorting { get => Definition.AllowTriStateSorting; set => Definition.AllowTriStateSorting = value; }

    /// <summary>The property that the rows are ordered by, empty for the one that the column shows.</summary>
    [Category("Data")]
    [DefaultValue("")]
    [Description("The property that the rows are ordered by, empty for the one that the column shows.")]
    [AllowNull]
    public string SortMemberPath
    {
        get => Definition.SortMemberPath ?? string.Empty;
        set => Definition.SortMemberPath = string.IsNullOrEmpty(value) ? null : value;
    }

    /// <summary>Compares the values when rows are ordered, null for their own order.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IComparer? SortComparer { get => Definition.SortComparer; set => Definition.SortComparer = value; }

    /// <summary>Says for each item whether its cell can be used, null for all.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<object, bool>? IsEnabledSelector { get => Definition.IsEnabledSelector; set => Definition.IsEnabledSelector = value; }

    /// <summary>The color of the texts, empty for that of the grid.</summary>
    [Category("Appearance")]
    [Description("The color of the texts, empty for that of the grid.")]
    public Color ForeColor { get => _foreColor; set => Set(ref _foreColor, value); }

    private bool ShouldSerializeForeColor() => !_foreColor.IsEmpty;

    private void ResetForeColor() => ForeColor = Color.Empty;

    /// <summary>The background of the cells, empty for that of the grid.</summary>
    [Category("Appearance")]
    [Description("The background of the cells, empty for that of the grid.")]
    public Color BackColor { get => _backColor; set => Set(ref _backColor, value); }

    private bool ShouldSerializeBackColor() => !_backColor.IsEmpty;

    private void ResetBackColor() => BackColor = Color.Empty;

    /// <summary>The font of the texts, null for that of the grid.</summary>
    [Category("Appearance")]
    [DefaultValue(null)]
    [Description("The font of the texts, without a value that of the grid.")]
    public Font? Font { get => _font; set => Set(ref _font, value); }

    /// <summary>Anything of the application.</summary>
    [Browsable(false)]
    [DefaultValue(null)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public object? Tag { get; set; }

    private void Set<T>(ref T field, T value)
    {
        if (!EqualityComparer<T>.Default.Equals(field, value))
        {
            field = value;
            Grid?.OnColumnChanged(this);
        }
    }

    double ITreeDataGridViewColumn.NaturalWidth { get; set; }

    double ITreeDataGridViewColumn.ActualWidth { get; set; }

    double ITreeDataGridViewColumn.Offset { get; set; }

    bool ITreeDataGridViewColumn.IsFrozen { get; set; }

    /// <inheritdoc/>
    public override string ToString() => $"{GetType().Name} {{ {HeaderText} }}";
}

/// <summary>A column with values that the user can change: texts or check boxes.</summary>
public abstract class TreeDataGridValueColumn : TreeDataGridColumn
{
    private protected TreeDataGridValueColumn(TreeDataGridColumnDefinition definition) : base(definition)
    {
    }

    /// <summary>Whether the user can't change the values.</summary>
    [Category("Behavior")]
    [DefaultValue(false)]
    [Description("Whether the user can't change the values.")]
    public bool IsReadOnly { get => Definition.IsReadOnly; set => Definition.IsReadOnly = value; }
}

/// <summary>A column of texts, which can be written.</summary>
public class TreeDataGridTextColumn : TreeDataGridValueColumn
{
    /// <summary>Creates a column.</summary>
    public TreeDataGridTextColumn() : this(new TreeDataGridColumnDefinition())
    {
    }

    /// <summary>Creates a column that shows a property.</summary>
    public TreeDataGridTextColumn(string headerText, string dataPropertyName) : this() => (HeaderText, DataPropertyName) = (headerText, dataPropertyName);

    internal TreeDataGridTextColumn(TreeDataGridColumnDefinition definition) : base(definition)
    {
    }

    /// <summary>How the value is written: a format such as C2, or {0:C2} net.</summary>
    [Category("Appearance")]
    [DefaultValue("")]
    [Description("How the value is written: a format such as C2, or {0:C2} net.")]
    [AllowNull]
    public string Format { get => Definition.StringFormat ?? string.Empty; set => Definition.StringFormat = value; }

    /// <summary>The culture for texts and what the user writes, null for the current one.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public CultureInfo? Culture { get => Definition.Culture; set => Definition.Culture = value; }

    /// <summary>Whether the texts go on in further lines. The rows get the height that they need.</summary>
    [Category("Appearance")]
    [DefaultValue(false)]
    [Description("Whether the texts go on in further lines. The rows get the height that they need.")]
    public bool WrapsText { get => Definition.WrapsText; set => Definition.WrapsText = value; }

    /// <summary>Whether a text that is too long ends with dots.</summary>
    [Category("Appearance")]
    [DefaultValue(true)]
    [Description("Whether a text that is too long ends with dots.")]
    public bool TrimsText { get => Definition.TrimsText; set => Definition.TrimsText = value; }

    /// <summary>What starts the editing.</summary>
    [Category("Behavior")]
    [DefaultValue(TreeDataGridEditGestures.Default)]
    [Description("What starts the editing.")]
    public TreeDataGridEditGestures BeginEditGestures { get => Definition.BeginEditGestures; set => Definition.BeginEditGestures = value; }

    /// <summary>Whether letters that are typed search in this column.</summary>
    [Category("Behavior")]
    [DefaultValue(true)]
    [Description("Whether letters that are typed search in this column.")]
    public bool IsTextSearchEnabled { get => Definition.IsTextSearchEnabled; set => Definition.IsTextSearchEnabled = value; }

    /// <summary>Finds the text of an item for the search, null for the one that the column shows.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<object, string?>? TextSearchSelector { get => Definition.TextSearchSelector; set => Definition.TextSearchSelector = value; }
}

/// <summary>A column of check boxes.</summary>
public class TreeDataGridCheckBoxColumn : TreeDataGridValueColumn
{
    /// <summary>Creates a column.</summary>
    public TreeDataGridCheckBoxColumn() : this(new TreeDataGridColumnDefinition(TreeDataGridColumnKind.CheckBox))
    {
    }

    /// <summary>Creates a column that shows a property.</summary>
    public TreeDataGridCheckBoxColumn(string headerText, string dataPropertyName) : this() => (HeaderText, DataPropertyName) = (headerText, dataPropertyName);

    internal TreeDataGridCheckBoxColumn(TreeDataGridColumnDefinition definition) : base(definition)
    {
    }

    /// <summary>Where the boxes and the header are.</summary>
    [DefaultValue(TreeDataGridTextAlignment.Center)]
    public new TreeDataGridTextAlignment TextAlignment { get => base.TextAlignment; set => base.TextAlignment = value; }

    /// <summary>Whether the user can also choose the third state, a null.</summary>
    [Category("Behavior")]
    [DefaultValue(false)]
    [Description("Whether the user can also choose the third state, a null.")]
    public bool IsThreeState { get => Definition.IsThreeState; set => Definition.IsThreeState = value; }
}

/// <summary>A column of controls that the application makes. Only the cells in view have one, and it is used again for others.</summary>
public class TreeDataGridTemplateColumn : TreeDataGridColumn
{
    private TreeDataGridCellTemplate? _cellTemplate;
    private TreeDataGridCellTemplate? _cellEditingTemplate;

    /// <summary>Creates a column.</summary>
    public TreeDataGridTemplateColumn() : this(new TreeDataGridColumnDefinition(TreeDataGridColumnKind.Template))
    {
    }

    /// <summary>Creates a column with a template.</summary>
    public TreeDataGridTemplateColumn(string headerText, TreeDataGridCellTemplate cellTemplate) : this() => (HeaderText, CellTemplate) = (headerText, cellTemplate);

    internal TreeDataGridTemplateColumn(TreeDataGridColumnDefinition definition) : base(definition)
    {
    }

    /// <summary>Makes and fills the controls of the cells.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public TreeDataGridCellTemplate? CellTemplate
    {
        get => _cellTemplate ?? Find(Definition.TemplateKey);
        set
        {
            _cellTemplate = value;
            Definition.RaiseChanged(nameof(CellTemplate));
        }
    }

    /// <summary>Makes the control in which a cell is edited, null when it can't be.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public TreeDataGridCellTemplate? CellEditingTemplate
    {
        get => _cellEditingTemplate ?? Find(Definition.EditingTemplateKey);
        set
        {
            _cellEditingTemplate = value;
            Definition.RaiseChanged(nameof(CellEditingTemplate));
        }
    }

    /// <summary>Finds the text of an item for the search and the clipboard, null for none.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<object, string?>? TextSearchSelector { get => Definition.TextSearchSelector; set => Definition.TextSearchSelector = value; }

    /// <summary>What starts the editing.</summary>
    [Category("Behavior")]
    [DefaultValue(TreeDataGridEditGestures.Default)]
    [Description("What starts the editing.")]
    public TreeDataGridEditGestures BeginEditGestures { get => Definition.BeginEditGestures; set => Definition.BeginEditGestures = value; }

    private TreeDataGridCellTemplate? Find(string? key) => key is not null && Grid?.CellTemplates.TryGetValue(key, out TreeDataGridCellTemplate? found) == true ? found : null;
}

/// <summary>A column with the numbers of the rows, as they are shown.</summary>
public class TreeDataGridRowNumberColumn : TreeDataGridColumn
{
    /// <summary>Creates a column.</summary>
    public TreeDataGridRowNumberColumn() : this(new TreeDataGridColumnDefinition(TreeDataGridColumnKind.RowNumber, "#"))
    {
    }

    internal TreeDataGridRowNumberColumn(TreeDataGridColumnDefinition definition) : base(definition)
    {
    }

    /// <summary>Where the numbers and the header are.</summary>
    [DefaultValue(TreeDataGridTextAlignment.End)]
    public new TreeDataGridTextAlignment TextAlignment { get => base.TextAlignment; set => base.TextAlignment = value; }

    /// <summary>The text of the header.</summary>
    [DefaultValue("#")]
    [AllowNull]
    public new string HeaderText { get => base.HeaderText; set => base.HeaderText = value; }
}

/// <summary>A column with a header for each row: a click on it selects the whole row, also when cells are selected.</summary>
public class TreeDataGridRowHeaderColumn : TreeDataGridColumn
{
    /// <summary>Creates a column.</summary>
    public TreeDataGridRowHeaderColumn() : this(new TreeDataGridColumnDefinition(TreeDataGridColumnKind.RowHeader, string.Empty))
    {
    }

    internal TreeDataGridRowHeaderColumn(TreeDataGridColumnDefinition definition) : base(definition)
    {
    }

    /// <summary>Where the texts are.</summary>
    [DefaultValue(TreeDataGridTextAlignment.Center)]
    public new TreeDataGridTextAlignment TextAlignment { get => base.TextAlignment; set => base.TextAlignment = value; }
}

/// <summary>Makes controls for cells, and fills them for a row.</summary>
/// <param name="create">Makes a control. It is used for one row after the other.</param>
/// <param name="bind">Shows a row in it; called again when its item has changed.</param>
public sealed class TreeDataGridCellTemplate(Func<Control> create, Action<Control, TreeDataGridRow> bind)
{
    /// <summary>A template with a type of control and of item.</summary>
    /// <example><code>TreeDataGridCellTemplate.For&lt;ProgressBar, Job>((bar, job) => bar.Value = job.Percent)</code></example>
    public static TreeDataGridCellTemplate For<TControl, TItem>(Action<TControl, TItem> bind)
        where TControl : Control, new()
    {
        ArgumentNullException.ThrowIfNull(bind);
        return new(() => new TControl(), (control, row) => bind((TControl)control, (TItem)row.Item));
    }

    internal Func<Control> Create { get; } = create ?? throw new ArgumentNullException(nameof(create));

    internal Action<Control, TreeDataGridRow> Bind { get; } = bind ?? throw new ArgumentNullException(nameof(bind));

    /// <summary>The room between the control and the edges of the cell.</summary>
    public Padding Padding { get; init; } = new(4, 2, 4, 2);

    /// <summary>Whether the rows get the height that the control prefers.</summary>
    public bool SizesRow { get; init; }

    /// <summary>Whether the control keeps its preferred size, instead of filling the cell.</summary>
    public bool KeepsSize { get; init; }

    /// <summary>Whether a click or double click in the control doesn't activate the row. Those on buttons and editors never do.</summary>
    public bool IgnoresRowActivation { get; init; }
}

/// <summary>The columns of a <see cref="TreeDataGrid"/>, in the order in which they show.</summary>
public sealed class TreeDataGridColumnCollection : Collection<TreeDataGridColumn>
{
    private readonly TreeDataGrid _grid;

    internal TreeDataGridColumnCollection(TreeDataGrid grid) => _grid = grid;

    /// <summary>The column with a name, a header or a property; null when there is none.</summary>
    public TreeDataGridColumn? this[string name]
        => this.FirstOrDefault(c => c.Name == name) ?? this.FirstOrDefault(c => c.HeaderText == name) ?? this.FirstOrDefault(c => c.DataPropertyName == name);

    /// <summary>Adds a column of texts.</summary>
    /// <param name="headerText">Its header.</param>
    /// <param name="dataPropertyName">The property that it shows.</param>
    /// <param name="width">Its width, null for as wide as the texts.</param>
    public TreeDataGridTextColumn AddText(string headerText, string dataPropertyName, TreeDataGridLength? width = null)
    {
        TreeDataGridTextColumn column = new(headerText, dataPropertyName) { Width = width ?? TreeDataGridLength.Auto };
        Add(column);
        return column;
    }

    /// <summary>Adds a column of check boxes.</summary>
    public TreeDataGridCheckBoxColumn AddCheckBox(string headerText, string dataPropertyName, TreeDataGridLength? width = null)
    {
        TreeDataGridCheckBoxColumn column = new(headerText, dataPropertyName) { Width = width ?? TreeDataGridLength.Auto };
        Add(column);
        return column;
    }

    /// <summary>Adds a column of controls.</summary>
    public TreeDataGridTemplateColumn AddTemplate(string headerText, TreeDataGridCellTemplate cellTemplate, TreeDataGridLength? width = null)
    {
        TreeDataGridTemplateColumn column = new(headerText, cellTemplate) { Width = width ?? TreeDataGridLength.Auto };
        Add(column);
        return column;
    }

    /// <summary>Adds several columns.</summary>
    public void AddRange(params TreeDataGridColumn[] columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        foreach (TreeDataGridColumn column in columns)
        {
            Add(column);
        }
    }

    /// <summary>Puts a column at another place.</summary>
    public void Move(int oldIndex, int newIndex)
    {
        TreeDataGridColumn column = this[oldIndex];
        base.RemoveItem(oldIndex);
        base.InsertItem(newIndex, column);
        _grid.OnColumnsChanged();
    }

    /// <inheritdoc/>
    protected override void InsertItem(int index, TreeDataGridColumn item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Grid is not null)
        {
            throw new ArgumentException("The column is in a grid already.", nameof(item));
        }

        base.InsertItem(index, item);
        item.Grid = _grid;
        _grid.OnColumnsChanged();
    }

    /// <inheritdoc/>
    protected override void SetItem(int index, TreeDataGridColumn item)
    {
        RemoveItem(index);
        InsertItem(index, item);
    }

    /// <inheritdoc/>
    protected override void RemoveItem(int index)
    {
        TreeDataGridColumn column = this[index];
        base.RemoveItem(index);
        _grid.OnColumnLeft(column);
        _grid.OnColumnsChanged();
    }

    /// <inheritdoc/>
    protected override void ClearItems()
    {
        List<TreeDataGridColumn> left = [.. this];
        base.ClearItems();
        left.ForEach(_grid.OnColumnLeft);
        _grid.OnColumnsChanged();
    }
}
