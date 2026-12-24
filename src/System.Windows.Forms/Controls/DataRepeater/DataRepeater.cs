// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;

namespace System.Windows.Forms;

/// <summary>
///  Displays data in a customizable list format: the controls placed on the <see cref="ItemTemplate"/> are repeated
///  for each record of the <see cref="DataSource"/> (or of the virtual list, see <see cref="VirtualMode"/>), in a
///  scrolling list of items.
/// </summary>
/// <remarks>
///  <para>
///   Only the items in view exist as controls: an item that scrolls out of view is reused for the record that
///   scrolls in, so the list can hold any number of records.
///  </para>
///  <para>
///   The controls of the template are bound with their own <see cref="Control.DataBindings"/>; each item applies
///   these bindings to its own record.
///  </para>
/// </remarks>
/// <example>
/// <code>
/// <![CDATA[
///    var repeater = new DataRepeater { Dock = DockStyle.Fill, ItemSize = new Size(200, 60) };
///    var name = new TextBox { Name = "name", Location = new Point(8, 8), Width = 200 };
///    name.DataBindings.Add("Text", customers, "Name");
///    repeater.ItemTemplate.Controls.Add(name);
///    repeater.DataSource = customers; // IList, BindingList, DataTable or BindingSource.
///    this.Controls.Add(repeater);
/// ]]>
/// </code>
/// </example>
[ToolboxItem(true)]
[DefaultBindingProperty("")]
[ComplexBindingProperties(nameof(DataSource), nameof(DataMember))]
[DefaultEvent(nameof(CurrentItemIndexChanged))]
[DefaultProperty(nameof(DataSource))]
[Docking(DockingBehavior.Ask)]
[Description("Displays data in a customizable list format.")]
public partial class DataRepeater : ContainerControl, ISupportInitialize
{
    private static readonly object s_allowUserToAddItemsChangedEvent = new();
    private static readonly object s_allowUserToDeleteItemsChangedEvent = new();
    private static readonly object s_virtualModeChangedEvent = new();
    private static readonly object s_layoutStyleChangedEvent = new();
    private static readonly object s_dataSourceChangedEvent = new();
    private static readonly object s_dataMemberChangedEvent = new();
    private static readonly object s_dataErrorEvent = new();
    private static readonly object s_itemCloningEvent = new();
    private static readonly object s_itemClonedEvent = new();
    private static readonly object s_itemSelectedEvent = new();
    private static readonly object s_itemsAddedEvent = new();
    private static readonly object s_itemsRemovedEvent = new();
    private static readonly object s_itemValueNeededEvent = new();
    private static readonly object s_itemValuePushedEvent = new();
    private static readonly object s_currentItemIndexChangedEvent = new();
    private static readonly object s_newItemNeededEvent = new();
    private static readonly object s_userAddedItemsEvent = new();
    private static readonly object s_userDeletedItemsEvent = new();
    private static readonly object s_userDeletingItemsEvent = new();
    private static readonly object s_itemUpdateEvent = new();

    // The items cloned from the template: those in view, the current one, and those waiting to be reused.
    private readonly List<DataRepeaterItem> _items = [];

    private IDataManager _dataManager = new NullDataManager();
    private object _dataSource;
    private string _dataMember = string.Empty;
    private BorderStyle _borderStyle = BorderStyle.FixedSingle;
    private BorderStyle? _itemBorderStyle;
    private int? _itemHeaderSize;
    private bool? _itemHeaderVisible;
    private Size _itemSize = new(200, 200);
    private Size? _pendingTemplateSize;
    private Color _selectedBackColor;
    private Color _selectedForeColor;
    private DataRepeaterLayoutStyles _layoutStyle = DataRepeaterLayoutStyles.Vertical;
    private int _prefetchItems;
    private bool _allowUserToAddItems = true;
    private bool _allowUserToDeleteItems = true;
    private bool _scrollBarVisible = true;
    private bool _virtualMode;
    private bool _rightToLeftLayout;
    private bool _initializing;
    private bool _notifyCurrentItemChanged = true;
    private bool _positionPending;
    private DataRepeaterItem _restoreCurrent;
    private int _restorePosition = -1;
    private int _notifiedIndex = -1;
    private object _notifiedRecord;
    private bool _inErrorMessage;
    private bool _lookedUpDataSource;

    #region Constructor

    /// <summary>
    ///  Initializes a new instance of the <see cref="DataRepeater"/> class.
    /// </summary>
    public DataRepeater()
    {
        SetStyle(ControlStyles.ResizeRedraw, true);
        base.AutoScroll = true;
        ItemTemplate = CreateItemTemplate();
        ItemTemplate.BackColorChanged += ItemTemplate_BackColorChanged;
        ItemTemplate.ForeColorChanged += ItemTemplate_BackColorChanged;
        ItemTemplate.ControlAdded += ItemTemplate_ControlsChanged;
        ItemTemplate.ControlRemoved += ItemTemplate_ControlsChanged;
        UpdateItemTemplate();
    }

    /// <summary>Creates the <see cref="ItemTemplate"/>.</summary>
    private DataRepeaterItem CreateItemTemplate() => new(this) { Name = "template" };

    #endregion

    #region Events

    /// <summary>This event is not relevant for this class.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler PaddingChanged
    {
        add => base.PaddingChanged += value;
        remove => base.PaddingChanged -= value;
    }

    /// <summary>Fired when the <see cref="AllowUserToAddItems"/> property changes.</summary>
    [Category("Property Changed"), Description("Occurs when the AllowUserToAddItems property changes.")]
    public event EventHandler AllowUserToAddItemsChanged
    {
        add => Events.AddHandler(s_allowUserToAddItemsChangedEvent, value);
        remove => Events.RemoveHandler(s_allowUserToAddItemsChangedEvent, value);
    }

    /// <summary>Fires the <see cref="AllowUserToAddItemsChanged"/> event.</summary>
    /// <param name="e">A <see cref="EventArgs"/> that contains the event data.</param>
    protected virtual void OnAllowUserToAddItemsChanged(EventArgs e) => ((EventHandler)Events[s_allowUserToAddItemsChangedEvent])?.Invoke(this, e);

    /// <summary>Fired when the <see cref="AllowUserToDeleteItems"/> property changes.</summary>
    [Category("Property Changed"), Description("Occurs when the AllowUserToDeleteItems property changes.")]
    public event EventHandler AllowUserToDeleteItemsChanged
    {
        add => Events.AddHandler(s_allowUserToDeleteItemsChangedEvent, value);
        remove => Events.RemoveHandler(s_allowUserToDeleteItemsChangedEvent, value);
    }

    /// <summary>Fires the <see cref="AllowUserToDeleteItemsChanged"/> event.</summary>
    /// <param name="e">A <see cref="EventArgs"/> that contains the event data.</param>
    protected virtual void OnAllowUserToDeleteItemsChanged(EventArgs e) => ((EventHandler)Events[s_allowUserToDeleteItemsChangedEvent])?.Invoke(this, e);

    /// <summary>Fired when the <see cref="VirtualMode"/> property changes.</summary>
    [Category("Property Changed"), Description("Occurs when the VirtualMode property changes.")]
    public event EventHandler VirtualModeChanged
    {
        add => Events.AddHandler(s_virtualModeChangedEvent, value);
        remove => Events.RemoveHandler(s_virtualModeChangedEvent, value);
    }

    /// <summary>Fires the <see cref="VirtualModeChanged"/> event.</summary>
    /// <param name="e">A <see cref="EventArgs"/> that contains the event data.</param>
    protected virtual void OnVirtualModeChanged(EventArgs e) => ((EventHandler)Events[s_virtualModeChangedEvent])?.Invoke(this, e);

    /// <summary>Fired when the <see cref="LayoutStyle"/> property changes.</summary>
    [Category("Property Changed"), Description("Occurs when the LayoutStyle property changes.")]
    public event EventHandler LayoutStyleChanged
    {
        add => Events.AddHandler(s_layoutStyleChangedEvent, value);
        remove => Events.RemoveHandler(s_layoutStyleChangedEvent, value);
    }

    /// <summary>Fires the <see cref="LayoutStyleChanged"/> event.</summary>
    /// <param name="e">A <see cref="EventArgs"/> that contains the event data.</param>
    protected virtual void OnLayoutStyleChanged(EventArgs e) => ((EventHandler)Events[s_layoutStyleChangedEvent])?.Invoke(this, e);

    /// <summary>Fired when the <see cref="DataSource"/> property changes.</summary>
    [Category("Property Changed"), Description("Occurs when the DataSource property changes.")]
    public event EventHandler DataSourceChanged
    {
        add => Events.AddHandler(s_dataSourceChangedEvent, value);
        remove => Events.RemoveHandler(s_dataSourceChangedEvent, value);
    }

    /// <summary>Fires the <see cref="DataSourceChanged"/> event.</summary>
    /// <param name="e">A <see cref="EventArgs"/> that contains the event data.</param>
    protected virtual void OnDataSourceChanged(EventArgs e) => ((EventHandler)Events[s_dataSourceChangedEvent])?.Invoke(this, e);

    /// <summary>Fired when the <see cref="DataMember"/> property changes.</summary>
    [Category("Property Changed"), Description("Occurs when the DataMember property changes.")]
    public event EventHandler DataMemberChanged
    {
        add => Events.AddHandler(s_dataMemberChangedEvent, value);
        remove => Events.RemoveHandler(s_dataMemberChangedEvent, value);
    }

    /// <summary>Fires the <see cref="DataMemberChanged"/> event.</summary>
    /// <param name="e">A <see cref="EventArgs"/> that contains the event data.</param>
    protected virtual void OnDataMemberChanged(EventArgs e) => ((EventHandler)Events[s_dataMemberChangedEvent])?.Invoke(this, e);

    /// <inheritdoc/>
    protected override void OnBindingContextChanged(EventArgs e)
    {
        // Another binding context has its own position in the data source.
        SetDataConnection(resetDataManager: _dataManager is DataDataManager data && !data.IsConnectedTo(BindingContext));
        base.OnBindingContextChanged(e);
    }

    /// <summary>
    ///  Fired when an external data-parsing or validation operation throws an exception, or when an attempt to commit
    ///  data to a data source fails.
    /// </summary>
    /// <remarks>Without a handler, a message box reports the error.</remarks>
    [Category("Behavior"), Description("Occurs when a data-parsing or validation operation throws an exception, or when committing data to the data source fails.")]
    public event DataRepeaterDataErrorEventHandler DataError
    {
        add => Events.AddHandler(s_dataErrorEvent, value);
        remove => Events.RemoveHandler(s_dataErrorEvent, value);
    }

    /// <summary>Fires the <see cref="DataError"/> event.</summary>
    /// <param name="e">An instance of <see cref="DataRepeaterDataErrorEventArgs"/> that contains the event data.</param>
    protected virtual void OnDataError(DataRepeaterDataErrorEventArgs e)
    {
        if (IsDisposed)
        {
            return;
        }

        if (Events[s_dataErrorEvent] is DataRepeaterDataErrorEventHandler handler)
        {
            handler(this, e);
        }
        else if (!_inErrorMessage)
        {
            // One message box at a time: populating the repeater can raise an error per item.
            _inErrorMessage = true;
            try
            {
                MessageBox.NTShowOrBegin(
                    this,
                    string.Format(SR.NTDataRepeaterDataErrorWithException, e.Exception.Message),
                    SR.NTDataRepeaterErrorMessageCaption,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error,
                    completed: _ => _inErrorMessage = false);
            }
            catch
            {
                _inErrorMessage = false;
                throw;
            }
        }

        if (e.ThrowException)
        {
            throw e.Exception;
        }
    }

    /// <summary>
    ///  Fired before the <see cref="DataRepeaterItem"/> and its controls are cloned from the <see cref="ItemTemplate"/>.
    /// </summary>
    [Category("Action"), Description("Occurs before a DataRepeaterItem and its controls are cloned from the template.")]
    public event DataRepeaterItemCloneEventHandler ItemCloning
    {
        add => Events.AddHandler(s_itemCloningEvent, value);
        remove => Events.RemoveHandler(s_itemCloningEvent, value);
    }

    /// <summary>Fires the <see cref="ItemCloning"/> event.</summary>
    /// <param name="e">A <see cref="DataRepeaterItemCloneEventArgs"/> object that contains the event data.</param>
    protected virtual void OnItemCloning(DataRepeaterItemCloneEventArgs e) => ((DataRepeaterItemCloneEventHandler)Events[s_itemCloningEvent])?.Invoke(this, e);

    /// <summary>
    ///  Fired after the <see cref="DataRepeaterItem"/> and its controls are cloned from the <see cref="ItemTemplate"/>.
    /// </summary>
    [Category("Action"), Description("Occurs after a DataRepeaterItem and its controls are cloned from the template.")]
    public event DataRepeaterItemEventHandler ItemCloned
    {
        add => Events.AddHandler(s_itemClonedEvent, value);
        remove => Events.RemoveHandler(s_itemClonedEvent, value);
    }

    /// <summary>Fires the <see cref="ItemCloned"/> event.</summary>
    /// <param name="e">A <see cref="DataRepeaterItemEventArgs"/> object that contains the event data.</param>
    protected virtual void OnItemCloned(DataRepeaterItemEventArgs e) => ((DataRepeaterItemEventHandler)Events[s_itemClonedEvent])?.Invoke(this, e);

    /// <summary>Fired after the <see cref="DataRepeaterItem"/> becomes the current item.</summary>
    [Category("Action"), Description("Occurs after a DataRepeaterItem becomes the current item.")]
    public event DataRepeaterItemEventHandler ItemSelected
    {
        add => Events.AddHandler(s_itemSelectedEvent, value);
        remove => Events.RemoveHandler(s_itemSelectedEvent, value);
    }

    /// <summary>Fires the <see cref="ItemSelected"/> event.</summary>
    /// <param name="e">A <see cref="DataRepeaterItemEventArgs"/> object that contains the event data.</param>
    protected virtual void OnItemSelected(DataRepeaterItemEventArgs e) => ((DataRepeaterItemEventHandler)Events[s_itemSelectedEvent])?.Invoke(this, e);

    /// <summary>Fired when a new <see cref="DataRepeaterItem"/> is added to the <see cref="DataRepeater"/> control.</summary>
    [Category("Action"), Description("Occurs when a new DataRepeaterItem is added to the DataRepeater.")]
    public event DataRepeaterAddRemoveItemsEventHandler ItemsAdded
    {
        add => Events.AddHandler(s_itemsAddedEvent, value);
        remove => Events.RemoveHandler(s_itemsAddedEvent, value);
    }

    /// <summary>Fires the <see cref="ItemsAdded"/> event.</summary>
    /// <param name="e">A <see cref="DataRepeaterAddRemoveItemsEventArgs"/> object that contains the event data.</param>
    protected virtual void OnItemsAdded(DataRepeaterAddRemoveItemsEventArgs e) => ((DataRepeaterAddRemoveItemsEventHandler)Events[s_itemsAddedEvent])?.Invoke(this, e);

    /// <summary>Fired when a <see cref="DataRepeaterItem"/> is deleted from the <see cref="DataRepeater"/> control.</summary>
    [Category("Action"), Description("Occurs when a DataRepeaterItem is deleted from the DataRepeater.")]
    public event DataRepeaterAddRemoveItemsEventHandler ItemsRemoved
    {
        add => Events.AddHandler(s_itemsRemovedEvent, value);
        remove => Events.RemoveHandler(s_itemsRemovedEvent, value);
    }

    /// <summary>Fires the <see cref="ItemsRemoved"/> event.</summary>
    /// <param name="e">A <see cref="DataRepeaterAddRemoveItemsEventArgs"/> object that contains the event data.</param>
    protected virtual void OnItemsRemoved(DataRepeaterAddRemoveItemsEventArgs e) => ((DataRepeaterAddRemoveItemsEventHandler)Events[s_itemsRemovedEvent])?.Invoke(this, e);

    /// <summary>
    ///  Fired when the <see cref="VirtualMode"/> property is set to true and a new value for a child control of a
    ///  <see cref="DataRepeaterItem"/> is needed.
    /// </summary>
    [Category("Data"), Description("Occurs in the virtual mode when a value for a child control of a DataRepeaterItem is needed.")]
    public event DataRepeaterItemValueEventHandler ItemValueNeeded
    {
        add => Events.AddHandler(s_itemValueNeededEvent, value);
        remove => Events.RemoveHandler(s_itemValueNeededEvent, value);
    }

    /// <summary>Fires the <see cref="ItemValueNeeded"/> event.</summary>
    /// <param name="e">A <see cref="DataRepeaterItemValueEventArgs"/> object that contains the event data.</param>
    protected virtual void OnItemValueNeeded(DataRepeaterItemValueEventArgs e) => ((DataRepeaterItemValueEventHandler)Events[s_itemValueNeededEvent])?.Invoke(this, e);

    /// <summary>
    ///  Fired when the <see cref="VirtualMode"/> property is set to true and the value of a child control in the
    ///  <see cref="DataRepeaterItem"/> changes.
    /// </summary>
    [Category("Data"), Description("Occurs in the virtual mode when the value of a child control of a DataRepeaterItem changes.")]
    public event DataRepeaterItemValueEventHandler ItemValuePushed
    {
        add => Events.AddHandler(s_itemValuePushedEvent, value);
        remove => Events.RemoveHandler(s_itemValuePushedEvent, value);
    }

    /// <summary>Fires the <see cref="ItemValuePushed"/> event.</summary>
    /// <param name="e">A <see cref="DataRepeaterItemValueEventArgs"/> object that contains the event data.</param>
    protected virtual void OnItemValuePushed(DataRepeaterItemValueEventArgs e) => ((DataRepeaterItemValueEventHandler)Events[s_itemValuePushedEvent])?.Invoke(this, e);

    /// <summary>Fired when the property <see cref="CurrentItemIndex"/> changes.</summary>
    [Category("Property Changed"), Description("Occurs when the CurrentItemIndex property changes.")]
    public event EventHandler CurrentItemIndexChanged
    {
        add => Events.AddHandler(s_currentItemIndexChangedEvent, value);
        remove => Events.RemoveHandler(s_currentItemIndexChangedEvent, value);
    }

    /// <summary>Fires the <see cref="CurrentItemIndexChanged"/> event.</summary>
    /// <param name="e">An <see cref="EventArgs"/> object that contains the event data.</param>
    protected virtual void OnCurrentItemIndexChanged(EventArgs e) => ((EventHandler)Events[s_currentItemIndexChangedEvent])?.Invoke(this, e);

    /// <summary>
    ///  Fired when the <see cref="VirtualMode"/> property is set to true and the user creates a new
    ///  <see cref="DataRepeaterItem"/>.
    /// </summary>
    [Category("Data"), Description("Occurs in the virtual mode when the user creates a new DataRepeaterItem.")]
    public event EventHandler NewItemNeeded
    {
        add => Events.AddHandler(s_newItemNeededEvent, value);
        remove => Events.RemoveHandler(s_newItemNeededEvent, value);
    }

    /// <summary>Fires the <see cref="NewItemNeeded"/> event.</summary>
    /// <param name="e">An <see cref="EventArgs"/> object that contains the event data.</param>
    protected virtual void OnNewItemNeeded(EventArgs e) => ((EventHandler)Events[s_newItemNeededEvent])?.Invoke(this, e);

    /// <summary>Fired when the user adds a new <see cref="DataRepeaterItem"/>.</summary>
    [Category("Action"), Description("Occurs when the user adds a new DataRepeaterItem.")]
    public event DataRepeaterAddRemoveItemsEventHandler UserAddedItems
    {
        add => Events.AddHandler(s_userAddedItemsEvent, value);
        remove => Events.RemoveHandler(s_userAddedItemsEvent, value);
    }

    /// <summary>Fires the <see cref="UserAddedItems"/> event.</summary>
    /// <param name="e">A <see cref="DataRepeaterAddRemoveItemsEventArgs"/> object that contains the event data.</param>
    protected virtual void OnUserAddedItems(DataRepeaterAddRemoveItemsEventArgs e) => ((DataRepeaterAddRemoveItemsEventHandler)Events[s_userAddedItemsEvent])?.Invoke(this, e);

    /// <summary>Fired after the user deletes a <see cref="DataRepeaterItem"/>.</summary>
    [Category("Action"), Description("Occurs after the user deletes a DataRepeaterItem.")]
    public event DataRepeaterAddRemoveItemsEventHandler UserDeletedItems
    {
        add => Events.AddHandler(s_userDeletedItemsEvent, value);
        remove => Events.RemoveHandler(s_userDeletedItemsEvent, value);
    }

    /// <summary>Fires the <see cref="UserDeletedItems"/> event.</summary>
    /// <param name="e">A <see cref="DataRepeaterAddRemoveItemsEventArgs"/> object that contains the event data.</param>
    protected virtual void OnUserDeletedItems(DataRepeaterAddRemoveItemsEventArgs e) => ((DataRepeaterAddRemoveItemsEventHandler)Events[s_userDeletedItemsEvent])?.Invoke(this, e);

    /// <summary>
    ///  Fired when a <see cref="DataRepeaterItem"/> is about to be deleted, by the user (the Delete key) or by
    ///  <see cref="RemoveAt(int)"/>; the deletion can be canceled.
    /// </summary>
    [Category("Action"), Description("Occurs when a DataRepeaterItem is about to be deleted; the deletion can be canceled.")]
    public event DataRepeaterAddRemoveItemsCancelEventHandler UserDeletingItems
    {
        add => Events.AddHandler(s_userDeletingItemsEvent, value);
        remove => Events.RemoveHandler(s_userDeletingItemsEvent, value);
    }

    /// <summary>Fires the <see cref="UserDeletingItems"/> event.</summary>
    /// <param name="e">A <see cref="DataRepeaterAddRemoveItemsCancelEventArgs"/> object that contains the event data.</param>
    protected virtual void OnUserDeletingItems(DataRepeaterAddRemoveItemsCancelEventArgs e) => ((DataRepeaterAddRemoveItemsCancelEventHandler)Events[s_userDeletingItemsEvent])?.Invoke(this, e);

    /// <summary>
    ///  Fired when an instance of <see cref="DataRepeaterItem"/> is updated: it now displays another record, or its
    ///  record changed.
    /// </summary>
    /// <remarks>
    ///  Items are reused while scrolling: this is the event in which to adapt an item to its record (colors, visible
    ///  controls). <see cref="DataRepeaterItem.ItemIndex"/> is the index of the record.
    /// </remarks>
    [Category("Action"), Description("Occurs when a DataRepeaterItem displays another record or its record changed.")]
    public event DataRepeaterItemEventHandler ItemUpdate
    {
        add => Events.AddHandler(s_itemUpdateEvent, value);
        remove => Events.RemoveHandler(s_itemUpdateEvent, value);
    }

    /// <summary>Fires the <see cref="ItemUpdate"/> event.</summary>
    /// <param name="e">A <see cref="DataRepeaterItemEventArgs"/> object that contains the event data.</param>
    protected virtual void OnItemUpdate(DataRepeaterItemEventArgs e) => ((DataRepeaterItemEventHandler)Events[s_itemUpdateEvent])?.Invoke(this, e);

    /// <inheritdoc/>
    protected override void OnValidating(CancelEventArgs e)
    {
        base.OnValidating(e);

        if (!e.Cancel)
        {
            e.Cancel = !EndCurrentItemEdit();
        }
    }

    #endregion

    #region Properties

    #region Unsupported properties

    /// <summary>This property is not relevant for this class.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new Padding Padding
    {
        get => Padding.Empty;
        set => _ = value;
    }

    /// <summary>The <see cref="DataRepeater"/> scrolls its items itself.</summary>
    [Browsable(false)]
    [DefaultValue(true)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override bool AutoScroll
    {
        get => base.AutoScroll;
        set => _ = value;
    }

    /// <summary>This property is not relevant for this class.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new Size AutoScrollMargin
    {
        get => base.AutoScrollMargin;
        set => _ = value;
    }

    /// <summary>This property is not relevant for this class.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new Size AutoScrollMinSize
    {
        get => base.AutoScrollMinSize;
        set => _ = value;
    }

    #endregion

    /// <inheritdoc/>
    protected override Size DefaultSize => new(240, 240);

    /// <summary>
    ///  Returns or sets a value that indicates whether the control resizes based on its contents.
    /// </summary>
    /// <returns>true if the control automatically resizes to show all its items; otherwise, false. The default is false.</returns>
    [Browsable(true)]
    [DefaultValue(false)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override bool AutoSize
    {
        get => base.AutoSize;
        set => base.AutoSize = value;
    }

    /// <summary>
    ///  Indicates the automatic sizing behavior of the control.
    /// </summary>
    /// <returns>One of the <see cref="System.Windows.Forms.AutoSizeMode"/> values. The default value is <see cref="AutoSizeMode.GrowOnly"/>.</returns>
    [Browsable(true)]
    [Localizable(true)]
    [DefaultValue(AutoSizeMode.GrowOnly)]
    [Category("Layout"), Description("Specifies how the control resizes when AutoSize is true.")]
    public virtual AutoSizeMode AutoSizeMode
    {
        get => GetAutoSizeMode();
        set
        {
            if (GetAutoSizeMode() != value)
            {
                SetAutoSizeMode(value);
                Parent?.PerformLayout(this, nameof(AutoSize));
            }
        }
    }

    /// <summary>
    ///  Returns or sets the border style for the <see cref="DataRepeater"/> control.
    /// </summary>
    /// <returns>One of the <see cref="System.Windows.Forms.BorderStyle"/> values. The default is <see cref="BorderStyle.FixedSingle"/>.</returns>
    [DefaultValue(BorderStyle.FixedSingle)]
    [Category("Appearance"), Description("The border style of the DataRepeater.")]
    public virtual BorderStyle BorderStyle
    {
        get => _borderStyle;
        set
        {
            SourceGenerated.EnumValidator.Validate(value);
            if (_borderStyle != value)
            {
                _borderStyle = value;
                NTUpdateNonClient();
                NTInvalidateNonClient();
                OnStyleChanged(EventArgs.Empty);
            }
        }
    }

    /// <summary>Whether the repeater is reading the bound values into an item (the changes are not the user's).</summary>
    internal bool Displaying { get; private set; }

    /// <summary>
    ///  Returns the <see cref="DataRepeaterItem"/> items currently displayed, in the order of their records.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public DataRepeaterItem[] DisplayedItems => [.. _items.Where(i => i.ItemIndex > -1).OrderBy(i => i.ItemIndex)];

    /// <summary>
    ///  Returns or sets whether users can add a new row to the <see cref="DataRepeater"/> at run time (the Insert key).
    /// </summary>
    /// <returns>true if the user can add rows; otherwise false. The default is true.</returns>
    [DefaultValue(true)]
    [Category("Behavior"), Description("Whether the user can add a new item with the Insert key.")]
    public bool AllowUserToAddItems
    {
        get => _allowUserToAddItems;
        set
        {
            if (_allowUserToAddItems != value)
            {
                _allowUserToAddItems = value;
                OnAllowUserToAddItemsChanged(EventArgs.Empty);
            }
        }
    }

    /// <summary>
    ///  Returns or sets whether users can delete a row from the <see cref="DataRepeater"/> at run time (the Delete key).
    /// </summary>
    /// <returns>true if the user can delete rows; otherwise false. The default is true.</returns>
    [DefaultValue(true)]
    [Category("Behavior"), Description("Whether the user can delete the current item with the Delete key.")]
    public bool AllowUserToDeleteItems
    {
        get => _allowUserToDeleteItems;
        set
        {
            if (_allowUserToDeleteItems != value)
            {
                _allowUserToDeleteItems = value;
                OnAllowUserToDeleteItemsChanged(EventArgs.Empty);
            }
        }
    }

    /// <summary>
    ///  Returns or sets the number of items to keep ready outside of the visible area, on each side. The default is 0.
    /// </summary>
    [DefaultValue(0)]
    [Category("Data"), Description("The number of items to prepare outside of the visible area.")]
    public int PrefetchItems
    {
        get => _prefetchItems;
        set
        {
            if (_prefetchItems != value)
            {
                ArgumentOutOfRangeException.ThrowIfNegative(value);
                ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 100);

                _prefetchItems = value;
                UpdateView();
            }
        }
    }

    /// <summary>
    ///  Returns or sets whether the scrollbar is visible. When the scrollbar is hidden, the user can still scroll using
    ///  touch, the keyboard, or the wheel.
    /// </summary>
    /// <returns>true if the scrollbar is visible. The default is true.</returns>
    [DefaultValue(true)]
    [Category("Behavior"), Description("Whether the scroll bar is shown when the items do not fit.")]
    public bool ScrollBarVisible
    {
        get => _scrollBarVisible;
        set
        {
            if (_scrollBarVisible != value)
            {
                _scrollBarVisible = value;
                NTUpdateNonClient();
                NTInvalidateNonClient();
                UpdateView();
            }
        }
    }

    /// <summary>
    ///  Returns or sets the data source for which the <see cref="DataRepeater"/> is displaying data.
    /// </summary>
    /// <returns>The object that contains data for the <see cref="DataRepeater"/> to display.</returns>
    [DefaultValue(null)]
    [AttributeProvider(typeof(IListSource))]
    [RefreshProperties(RefreshProperties.Repaint)]
    [Category("Data"), Description("The data source the DataRepeater displays.")]
    [Design.DesignerActionList]
    public object DataSource
    {
        get => _dataSource;
        set
        {
            if (_dataSource != value)
            {
                _dataSource = value;

                SetDataConnection(resetDataManager: true);
                OnDataSourceChanged(EventArgs.Empty);
            }
        }
    }

    /// <summary>
    ///  Returns or sets the name of the list or table in the data source for which the <see cref="DataRepeater"/> is
    ///  displaying data.
    /// </summary>
    /// <returns>The name of the table or list in the <see cref="DataSource"/>. The default is an empty string.</returns>
    [DefaultValue("")]
    [Category("Data"), Description("The list or table of the data source the DataRepeater displays.")]
    [Editor($"System.Windows.Forms.Design.DataMemberListEditor, {Assemblies.SystemDesign}", typeof(Drawing.Design.UITypeEditor))]
    public string DataMember
    {
        get => _dataMember;
        set
        {
            value ??= string.Empty;
            if (_dataMember != value)
            {
                _dataMember = value;

                SetDataConnection(resetDataManager: true);
                OnDataMemberChanged(EventArgs.Empty);
            }
        }
    }

    /// <summary>
    ///  Returns the current <see cref="DataRepeaterItem"/> in the <see cref="DataRepeater"/> control.
    /// </summary>
    /// <returns>The currently selected <see cref="DataRepeaterItem"/>, or null.</returns>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public DataRepeaterItem CurrentItem
    {
        get
        {
            if (_items.Count > 0)
            {
                int currentIndex = CurrentItemIndex;
                if (currentIndex > -1)
                {
                    foreach (DataRepeaterItem item in _items)
                    {
                        if (item.ItemIndex == currentIndex)
                        {
                            return item;
                        }
                    }
                }
            }

            return null;
        }
    }

    /// <summary>
    ///  Returns whether the data for the current <see cref="DataRepeaterItem"/> has been changed by a user.
    /// </summary>
    /// <returns>true if the data has been changed; otherwise, false.</returns>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsCurrentItemModified => CurrentItem?.Modified ?? false;

    /// <summary>
    ///  Returns or sets the index of the current <see cref="DataRepeaterItem"/> in a <see cref="DataRepeater"/> control.
    /// </summary>
    /// <returns>The index of the current <see cref="DataRepeaterItem"/>, or -1 when there is none.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 0 or greater than <see cref="ItemCount"/> - 1.</exception>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int CurrentItemIndex
    {
        get => _dataManager.Position;
        set
        {
            if (ResettingItemTemplate)
            {
                return;
            }

            ArgumentOutOfRangeException.ThrowIfNegative(value);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(value, ItemCount);

            if (value != _dataManager.Position)
            {
                try
                {
                    if (EndCurrentItemEdit())
                    {
                        _dataManager.Position = value;
                    }
                }
                catch (Exception ex) when (!ex.IsCriticalException())
                {
                    OnDataError(new DataRepeaterDataErrorEventArgs(null, null, null, ex));
                }
            }
        }
    }

    /// <summary>
    ///  Returns the index of the first currently displayed <see cref="DataRepeaterItem"/> in a
    ///  <see cref="DataRepeater"/> control.
    /// </summary>
    /// <returns>The index of the first displayed <see cref="DataRepeaterItem"/>.</returns>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int FirstDisplayedItemIndex { get; private set; }

    /// <summary>Whether the items are laid out horizontally.</summary>
    internal bool IsHorizontal => _layoutStyle == DataRepeaterLayoutStyles.Horizontal;

    /// <summary>Whether the repeater is being initialized (between BeginInit and EndInit).</summary>
    internal bool InInitialization => _initializing;

    /// <summary>
    ///  Returns or sets the size of the <see cref="DataRepeaterItem"/> child panels: the height of the items in a
    ///  vertical list, their width in a horizontal list (the other dimension is the one of the control).
    /// </summary>
    /// <remarks>
    ///  Setting the size of the <see cref="ItemTemplate"/> sets it too, as the designer does when the template is
    ///  resized.
    /// </remarks>
    [Category("Layout"), Description("The size of the items: their height in a vertical list, their width in a horizontal list.")]
    public Size ItemSize
    {
        get => _itemSize;
        set
        {
            _pendingTemplateSize = null;
            SetItemSize(value);
        }
    }

    private void SetItemSize(Size value)
    {
        // The size limits of the template apply to the items.
        Size minSize = ItemTemplate.MinimumSize;
        Size maxSize = ItemTemplate.MaximumSize;
        if (IsHorizontal)
        {
            if (maxSize.Width > 0)
            {
                value.Width = Math.Min(maxSize.Width, value.Width);
            }

            value.Width = Math.Max(minSize.Width, value.Width);
        }
        else
        {
            if (maxSize.Height > 0)
            {
                value.Height = Math.Min(maxSize.Height, value.Height);
            }

            value.Height = Math.Max(minSize.Height, value.Height);
        }

        value.Width = Math.Max(0, value.Width);
        value.Height = Math.Max(0, value.Height);

        if (_itemSize != value)
        {
            Size templateSize = ItemTemplate.Size;
            _itemSize = value;

            UpdateItemTemplate();
            UpdateView();
            NotifyTemplateSizeChanged(templateSize);
        }
    }

    private bool ShouldSerializeItemSize() => _itemSize != new Size(200, 200);

    private void ResetItemSize() => ItemSize = new Size(200, 200);

    /// <summary>The size of the items as they are displayed: <see cref="ItemSize"/> along the list, the client size across.</summary>
    internal Size ItemDisplaySize
    {
        get
        {
            Size size = _itemSize;
            Size client = ClientSize;
            if (IsHorizontal)
            {
                size.Height = client.Height;
            }
            else
            {
                size.Width = client.Width;
            }

            return size;
        }
    }

    /// <summary>
    ///  Returns or sets the background color for the <see cref="DataRepeaterItem"/> panel when it's the
    ///  <see cref="CurrentItem"/>. Empty (the default): the current item keeps the background of the others.
    /// </summary>
    [Category("Appearance"), Description("The background color of the current item.")]
    public Color ItemSelectedBackColor
    {
        get => _selectedBackColor;
        set
        {
            if (_selectedBackColor != value)
            {
                _selectedBackColor = value;
                UpdateItemStates();
            }
        }
    }

    private bool ShouldSerializeItemSelectedBackColor() => !_selectedBackColor.IsEmpty;

    private void ResetItemSelectedBackColor() => ItemSelectedBackColor = Color.Empty;

    /// <summary>
    ///  Returns or sets the text color for the <see cref="DataRepeaterItem"/> panel when it's the
    ///  <see cref="CurrentItem"/>. Empty (the default): the current item keeps the text color of the others.
    /// </summary>
    [Category("Appearance"), Description("The text color of the current item.")]
    public Color ItemSelectedForeColor
    {
        get => _selectedForeColor;
        set
        {
            if (_selectedForeColor != value)
            {
                _selectedForeColor = value;
                UpdateItemStates();
            }
        }
    }

    private bool ShouldSerializeItemSelectedForeColor() => !_selectedForeColor.IsEmpty;

    private void ResetItemSelectedForeColor() => ItemSelectedForeColor = Color.Empty;

    /// <summary>
    ///  Returns or sets the size of the item header in a <see cref="DataRepeater"/> control: its width in a vertical
    ///  list (the header is beside the item), its height in a horizontal list (the header is above the item).
    /// </summary>
    /// <returns>The size of the item header, in pixels. The default is 20.</returns>
    [Localizable(true)]
    [Category("Appearance"), Description("The size of the item headers, in pixels.")]
    public int ItemHeaderSize
    {
        get => _itemHeaderSize ?? DefaultItemHeaderSize;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 500);

            bool changed = ItemHeaderSize != value;
            _itemHeaderSize = value;
            if (changed)
            {
                UpdateItemFrames();
            }
        }
    }

    private const int DefaultItemHeaderSize = 20;

    private bool ShouldSerializeItemHeaderSize() => _itemHeaderSize is not null;

    /// <summary>Resets the value of <see cref="ItemHeaderSize"/> to the original value.</summary>
    public void ResetItemHeaderSize()
    {
        _itemHeaderSize = null;
        UpdateItemFrames();
    }

    /// <summary>
    ///  Returns or sets whether item headers are displayed in a <see cref="DataRepeater"/> control.
    /// </summary>
    /// <returns>true if the item header will be displayed; otherwise, false. The default is true.</returns>
    [Category("Appearance"), Description("Whether the items show their header.")]
    public bool ItemHeaderVisible
    {
        get => _itemHeaderVisible ?? true;
        set
        {
            bool changed = ItemHeaderVisible != value;
            _itemHeaderVisible = value;
            if (changed)
            {
                UpdateItemFrames();
            }
        }
    }

    private bool ShouldSerializeItemHeaderVisible() => _itemHeaderVisible is not null;

    /// <summary>Resets the value of <see cref="ItemHeaderVisible"/> to the original value.</summary>
    public void ResetItemHeaderVisible()
    {
        _itemHeaderVisible = null;
        UpdateItemFrames();
    }

    /// <summary>
    ///  Returns the template that represents the <see cref="DataRepeaterItem"/> for the <see cref="DataRepeater"/>
    ///  control: the controls placed on it, with their data bindings, are repeated in each item.
    /// </summary>
    /// <returns>An object that determines the layout and appearance of items in the <see cref="DataRepeater"/> control.</returns>
    [Browsable(false)]
    [Category("Design"), Description("The template of the items.")]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    public DataRepeaterItem ItemTemplate { get; }

    /// <summary>
    ///  Returns or sets the border style for the items in a <see cref="DataRepeater"/> control: the line that
    ///  separates an item from the next one.
    /// </summary>
    /// <returns>One of the <see cref="System.Windows.Forms.BorderStyle"/> values. The default is <see cref="BorderStyle.FixedSingle"/>.</returns>
    [Category("Appearance"), Description("The style of the line that separates the items.")]
    public BorderStyle ItemBorderStyle
    {
        get => _itemBorderStyle ?? BorderStyle.FixedSingle;
        set
        {
            SourceGenerated.EnumValidator.Validate(value);
            bool changed = ItemBorderStyle != value;
            _itemBorderStyle = value;
            if (changed)
            {
                UpdateItemFrames();
            }
        }
    }

    private bool ShouldSerializeItemBorderStyle() => _itemBorderStyle is not null;

    /// <summary>Resets the value of <see cref="ItemBorderStyle"/> to the original value.</summary>
    public void ResetItemBorderStyle()
    {
        _itemBorderStyle = null;
        UpdateItemFrames();
    }

    /// <summary>
    ///  Returns or sets whether the <see cref="DataRepeater"/> control will be displayed with a vertical or horizontal
    ///  orientation.
    /// </summary>
    /// <returns>One of the <see cref="DataRepeaterLayoutStyles"/> values that specifies the layout.</returns>
    [Localizable(true)]
    [DefaultValue(DataRepeaterLayoutStyles.Vertical)]
    [Category("Appearance"), Description("Whether the items are displayed in a vertical or horizontal list.")]
    public DataRepeaterLayoutStyles LayoutStyle
    {
        get => _layoutStyle;
        set
        {
            SourceGenerated.EnumValidator.Validate(value);
            if (_layoutStyle != value)
            {
                Size templateSize = ItemTemplate.Size;
                _layoutStyle = value;

                ResetScrollPosition();
                UpdateItemFrames();
                NotifyTemplateSizeChanged(templateSize);

                OnLayoutStyleChanged(EventArgs.Empty);
            }
        }
    }

    /// <summary>
    ///  Returns or sets a value that indicates whether you have provided your own data-management operations for the
    ///  <see cref="DataRepeater"/> control: set <see cref="ItemCount"/> and handle <see cref="ItemValueNeeded"/>
    ///  (and <see cref="ItemValuePushed"/>, <see cref="NewItemNeeded"/>, <see cref="UserDeletingItems"/>).
    /// </summary>
    /// <returns>
    ///  true if the <see cref="DataRepeater"/> uses data-management operations that you provide; otherwise, false.
    ///  The default is false.
    /// </returns>
    [DefaultValue(false)]
    [Category("Behavior"), Description("Whether the application supplies the values of the items itself (ItemCount, ItemValueNeeded).")]
    public bool VirtualMode
    {
        get => _virtualMode;
        set
        {
            if (_virtualMode != value)
            {
                _virtualMode = value;

                SetDataConnection(resetDataManager: true);
                OnVirtualModeChanged(EventArgs.Empty);
            }
        }
    }

    /// <summary>
    ///  Returns or sets the number of <see cref="DataRepeaterItem"/> items that are in the <see cref="DataRepeater"/>
    ///  control. It can be set in the virtual mode only.
    /// </summary>
    /// <returns>The count.</returns>
    /// <exception cref="InvalidOperationException">The control has a data source, or <see cref="VirtualMode"/> is false.</exception>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int ItemCount
    {
        get => _dataManager.Count;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _dataManager.Count = value;
            UpdateView();
        }
    }

    /// <summary>The data manager is being replaced: its notifications are ignored.</summary>
    internal bool ResettingItemTemplate { get; private set; }

    /// <summary>The repeater is placing or sizing its items (and its template) itself.</summary>
    internal bool UpdatingItems { get; private set; }

    /// <summary>
    ///  Enables or disables right-to-left layout when the value of <see cref="Control.RightToLeft"/> is
    ///  <see cref="RightToLeft.Yes"/>.
    /// </summary>
    /// <returns>true if right-to-left layout is turned on; otherwise, false. The default is false.</returns>
    [DefaultValue(false)]
    [Localizable(true)]
    [Category("Appearance"), Description("Whether the items are laid out from right to left when RightToLeft is Yes.")]
    public virtual bool RightToLeftLayout
    {
        get => _rightToLeftLayout;
        set
        {
            if (_rightToLeftLayout != value)
            {
                _rightToLeftLayout = value;
                ItemTemplate.RightToLeftLayout = value;
                foreach (DataRepeaterItem item in _items)
                {
                    item.RightToLeftLayout = value;
                }
            }
        }
    }

    #endregion

    #region Methods

    /// <summary>Signals the object that initialization is started.</summary>
    public void BeginInit()
    {
        if (!_initializing)
        {
            _initializing = true;

            // The controls of the template are placed before the template gets its size (the designer writes them in
            // that order): they stay where they are put, and their anchors count from the final size.
            ItemTemplate.SuspendLayout();
        }
    }

    /// <summary>Signals the object that initialization is complete.</summary>
    public void EndInit()
    {
        if (!_initializing)
        {
            return;
        }

        _initializing = false;

        // The size the designer wrote for the template, now that the layout style is known.
        if (_pendingTemplateSize is { } size)
        {
            _pendingTemplateSize = null;
            ApplyTemplateSize(size);
        }

        UpdateItemTemplate();
        ItemTemplate.ResumeLayout(false);
        ItemTemplate.PerformLayout();
        UpdateView();
    }

    /// <summary>
    ///  Adds a new <see cref="DataRepeaterItem"/> to the <see cref="DataRepeater"/> control: a new record in the data
    ///  source (<see cref="NewItemNeeded"/> in the virtual mode). It becomes the current item.
    /// </summary>
    public void AddNew()
    {
        if (EndCurrentItemEdit())
        {
            _dataManager.AddNew();
        }
    }

    /// <summary>
    ///  Removes a <see cref="DataRepeaterItem"/> at the specified position from a <see cref="DataRepeater"/> control.
    /// </summary>
    /// <param name="index">The index of the <see cref="DataRepeaterItem"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    ///  The value specified for <paramref name="index"/> is less than 0 or greater than <see cref="ItemCount"/> - 1.
    /// </exception>
    public void RemoveAt(int index) => RemoveAt(index, raiseDeleting: true);

    private bool RemoveAt(int index, bool raiseDeleting)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, ItemCount);

        if (!EndCurrentItemEdit())
        {
            return false;
        }

        if (raiseDeleting)
        {
            DataRepeaterAddRemoveItemsCancelEventArgs args = new(index, 1);
            OnUserDeletingItems(args);
            if (args.Cancel)
            {
                return false;
            }
        }

        _dataManager.RemoveAt(index);
        return true;
    }

    /// <summary>
    ///  Allows users to cancel an edit to the current child control in the current <see cref="DataRepeaterItem"/>.
    /// </summary>
    public void CancelEdit()
    {
        DataRepeaterItem currentItem = CurrentItem;
        if (currentItem is not null)
        {
            currentItem.Modified = false;
        }

        _dataManager.CancelCurrentEdit();

        if (currentItem is not null)
        {
            // The controls show the values of the record again.
            PushDataIntoRepeaterItem(currentItem);
        }
    }

    /// <summary>
    ///  Scrolls the specified <see cref="DataRepeaterItem"/> into view.
    /// </summary>
    /// <param name="index">The index of the <see cref="DataRepeaterItem"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    ///  The value specified for <paramref name="index"/> is less than 0 or greater than <see cref="ItemCount"/> - 1.
    /// </exception>
    public void ScrollItemIntoView(int index) => ScrollItemIntoView(index, alignWithTop: false);

    /// <summary>
    ///  Scrolls a specified <see cref="DataRepeaterItem"/> into view, optionally aligning it with the top of the
    ///  control (the left in a horizontal list).
    /// </summary>
    /// <param name="index">The index of the <see cref="DataRepeaterItem"/>.</param>
    /// <param name="alignWithTop">true to align the top of the <see cref="DataRepeaterItem"/> with the top of the control; otherwise, false.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    ///  The value specified for <paramref name="index"/> is less than 0 or greater than <see cref="ItemCount"/> - 1.
    /// </exception>
    public void ScrollItemIntoView(int index, bool alignWithTop)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, ItemCount);

        ScrollToItem(index, alignWithTop);
    }

    /// <summary>
    ///  Forces a full reload of the data displayed by this <see cref="DataRepeater"/>: every item reads its record again.
    /// </summary>
    public override void Refresh()
    {
        if (!DesignMode)
        {
            foreach (DataRepeaterItem item in _items)
            {
                Unbind(item);
            }

            UpdateView();
        }

        base.Refresh();
    }

    /// <summary>The current data manager: where the items come from.</summary>
    internal IDataManager DataManager => _dataManager;

    private void SetDataConnection(bool resetDataManager)
    {
        // The binding context is created when it is first read: that is not another connection.
        if (ResettingItemTemplate)
        {
            return;
        }

        // Stop here if we don't have a valid binding context yet.
        if (BindingContext is null && _dataSource is not null && !resetDataManager)
        {
            return;
        }

        ResettingItemTemplate = true;
        bool changed = false;
        try
        {
            IDataManager previous = _dataManager;
            previous.ListChanged -= DataManager_ListChanged;
            previous.PositionChanged -= DataManager_PositionChanged;

            if (resetDataManager)
            {
                previous.Close();
            }

            if (_dataSource is not null)
            {
                if (BindingContext is null)
                {
                    // Connected when the control gets its binding context (OnBindingContextChanged).
                    _dataManager = new NullDataManager();
                }
                else if (resetDataManager || _dataManager is not DataDataManager)
                {
                    _dataManager = new NullDataManager();
                    ResetItems(initial: false);
                    _dataManager = new DataDataManager(this);
                }
            }
            else if (_virtualMode)
            {
                if (resetDataManager || _dataManager is not VirtualDataManager)
                {
                    _dataManager = new VirtualDataManager(this);
                }
            }
            else if (_dataManager is not NullDataManager)
            {
                _dataManager = new NullDataManager();
            }

            changed = previous != _dataManager;
            _dataManager.ListChanged += DataManager_ListChanged;
            _dataManager.PositionChanged += DataManager_PositionChanged;
        }
        finally
        {
            ResettingItemTemplate = false;
        }

        if (changed)
        {
            ResetItems(initial: true);
        }
    }

    // Writes what the user entered in the current item to its record and commits the record. What the data refuses is a
    // DataError: the item keeps the values (the user corrects them, or cancels the edit) and stays the current item.
    private bool EndCurrentItemEdit()
    {
        DataRepeaterItem currentItem = CurrentItem;
        DataRepeaterBindingBase writing = null;
        try
        {
            if (currentItem is not null)
            {
                foreach (DataRepeaterBindingBase binding in currentItem.DataRepeaterBindings.ToArray())
                {
                    writing = binding;
                    binding.WriteValue();
                }

                writing = null;
            }

            _dataManager.EndCurrentEdit();

            if (currentItem is not null)
            {
                currentItem.Modified = false;
            }

            return true;
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            OnDataError(new DataRepeaterDataErrorEventArgs(currentItem, writing?.Target, writing?.PropertyName, ex));
            return false;
        }
    }

    /// <summary>
    ///  Disposes the items (their template or their bindings changed); with <paramref name="initial"/> the list is
    ///  displayed again from the data manager.
    /// </summary>
    internal void ResetItems(bool initial)
    {
        if (_items.Count > 0)
        {
            DataRepeaterItem[] items = [.. _items];
            _items.Clear();

            bool hadFocus = ContainsFocus;
            UpdatingItems = true;
            SuspendLayout();
            try
            {
                if (hadFocus)
                {
                    // The focus stays in the repeater while its items are replaced.
                    TakeFocus();
                }

                foreach (DataRepeaterItem item in items)
                {
                    Controls.Remove(item);
                    item.Dispose();
                }
            }
            finally
            {
                ResumeLayout(false);
                UpdatingItems = false;
            }
        }

        if (initial)
        {
            DataManager_ListChanged(_dataManager, new ListChangedEventArgs(ListChangedType.Reset, 0));
        }
    }

    private void DataManager_ListChanged(object sender, ListChangedEventArgs e)
    {
        if (ResettingItemTemplate || sender != _dataManager)
        {
            return;
        }

        // An item keeps its record when the records around it are inserted, removed or moved: its index follows, and
        // what the user is typing in it stays where it is.
        switch (e.ListChangedType)
        {
            case ListChangedType.Reset:
                foreach (DataRepeaterItem item in _items)
                {
                    Unbind(item);
                }

                _notifyCurrentItemChanged = true;
                UpdateView();
                break;

            case ListChangedType.PropertyDescriptorAdded:
            case ListChangedType.PropertyDescriptorDeleted:
            case ListChangedType.PropertyDescriptorChanged:
                ResetItems(initial: false);
                _notifyCurrentItemChanged = true;
                UpdateView();
                break;

            case ListChangedType.ItemAdded:
                foreach (DataRepeaterItem item in _items)
                {
                    if (item.ItemIndex >= e.NewIndex)
                    {
                        item.ItemIndex++;
                    }
                }

                OnItemsAdded(new DataRepeaterAddRemoveItemsEventArgs(e.NewIndex, 1));
                UpdateView();
                break;

            case ListChangedType.ItemDeleted:
                foreach (DataRepeaterItem item in _items)
                {
                    if (item.ItemIndex == e.NewIndex)
                    {
                        Unbind(item);
                    }
                    else if (item.ItemIndex > e.NewIndex)
                    {
                        item.ItemIndex--;
                    }
                }

                if (e.NewIndex == _notifiedIndex)
                {
                    // The current record is gone: the one that takes its place is announced, at the same index or not.
                    _notifyCurrentItemChanged = true;
                }

                OnItemsRemoved(new DataRepeaterAddRemoveItemsEventArgs(e.NewIndex, 1));
                UpdateView();
                break;

            case ListChangedType.ItemMoved:
                DataRepeaterItem moved = null;
                DataRepeaterItem currentBefore = null;
                foreach (DataRepeaterItem item in _items)
                {
                    int index = item.ItemIndex;
                    if (index > -1 && _notifiedRecord is not null && ReferenceEquals(item.Record, _notifiedRecord))
                    {
                        currentBefore = item;
                    }

                    if (index == e.OldIndex)
                    {
                        item.ItemIndex = e.NewIndex;
                        moved = item;
                    }
                    else if (index > e.OldIndex && index <= e.NewIndex)
                    {
                        item.ItemIndex = index - 1;
                    }
                    else if (index < e.OldIndex && index >= e.NewIndex && index > -1)
                    {
                        item.ItemIndex = index + 1;
                    }
                }

                // A row moves because it changed (a sorted list): its item shows the new values.
                if (moved is not null)
                {
                    PushDataIntoRepeaterItem(moved);
                    OnItemUpdate(new DataRepeaterItemEventArgs(moved));
                }

                // The data source keeps its position, not its record, when another row moves across it: the record
                // that was current (the one the user is working on) becomes the current one again, once the data
                // source is done with this change (its position cannot be set from its own notification).
                if (currentBefore is { ItemIndex: > -1 } && _restoreCurrent is null && IsHandleCreated
                    && currentBefore.ItemIndex != _dataManager.Position)
                {
                    _restoreCurrent = currentBefore;
                    _restorePosition = _dataManager.Position;
                    _positionPending = false;
                    BeginInvoke(RestoreCurrentRecord);
                }

                UpdateView();
                break;

            case ListChangedType.ItemChanged:
                if (_items.Find(o => o.ItemIndex == e.NewIndex) is { } changed)
                {
                    changed.Record = (_dataManager as DataDataManager)?.GetRowOrNull(e.NewIndex) ?? changed.Record;
                    PushDataIntoRepeaterItem(changed);
                    OnItemUpdate(new DataRepeaterItemEventArgs(changed));
                }

                break;
        }

        // The position that changed with the list (a data source reports it first): now the items are in step.
        if (_positionPending && sender == _dataManager)
        {
            _positionPending = false;
            OnCurrentPositionChanged();
        }
    }

    private void DataManager_PositionChanged(object sender, EventArgs e)
    {
        if (ResettingItemTemplate || sender != _dataManager)
        {
            return;
        }

        if (_restoreCurrent is not null)
        {
            if (_dataManager.Position == _restorePosition)
            {
                // The record that was current is about to be the current one again.
                return;
            }

            // The position was set since: that is the current record.
            _restoreCurrent = null;
        }

        // A data source moves its position before it reports the change of the list that moved it (a row inserted
        // before the current one): the indexes of the items are those of before. The position is handled with the list.
        if (ItemIndexesAreStale(out bool listChangeFollows))
        {
            if (listChangeFollows)
            {
                _positionPending = true;
                return;
            }

            // A list that does not report its changes was changed: everything is read again.
            foreach (DataRepeaterItem item in _items)
            {
                Unbind(item);
            }

            UpdateView();
        }

        OnCurrentPositionChanged();
    }

    // After a row moved across the current record (see ItemMoved): the item of that record is the current item again.
    private void RestoreCurrentRecord()
    {
        DataRepeaterItem item = _restoreCurrent;
        _restoreCurrent = null;
        if (IsDisposed || item is null)
        {
            return;
        }

        try
        {
            int index = item.ItemIndex;
            if (!item.IsDisposed && index > -1 && index < ItemCount && index != _dataManager.Position
                && _dataManager.Position == _restorePosition
                && ReferenceEquals(item.Record, (_dataManager as DataDataManager)?.GetRowOrNull(index)))
            {
                _dataManager.Position = index;
                return;
            }
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
        }

        OnCurrentPositionChanged();
    }

    // Whether an item no longer displays the record of its index: the list changed and the items do not know yet.
    private bool ItemIndexesAreStale(out bool listChangeFollows)
    {
        listChangeFollows = false;
        if (_dataManager is not DataDataManager data)
        {
            return false;
        }

        int count = data.Count;
        foreach (DataRepeaterItem item in _items)
        {
            if (item.ItemIndex > -1 && item.Record is { } record && (item.ItemIndex >= count || !Equals(data.GetRow(item.ItemIndex), record)))
            {
                listChangeFollows = data.SupportsChangeNotification;
                return true;
            }
        }

        return false;
    }

    /// <summary>The item displays no record anymore: it is available for another one.</summary>
    private static void Unbind(DataRepeaterItem item)
    {
        item.ItemIndex = -1;
        item.Record = null;
        item.Modified = false;
    }

    // CurrentItemIndexChanged and ItemSelected, once the current record has its item: when the index changed, when
    // another record took the index (the current one was deleted), and for new data.
    private void NotifyCurrentItemChanged()
    {
        int index = CurrentItemIndex;
        DataRepeaterItem currentItem = CurrentItem;
        if (currentItem is null)
        {
            if (index < 0)
            {
                _notifiedIndex = -1;
                _notifiedRecord = null;
            }

            return;
        }

        if (!_notifyCurrentItemChanged && index == _notifiedIndex && ReferenceEquals(currentItem.Record, _notifiedRecord))
        {
            return;
        }

        _notifyCurrentItemChanged = false;
        _notifiedIndex = index;
        _notifiedRecord = currentItem.Record;

        OnCurrentItemIndexChanged(EventArgs.Empty);
        OnItemSelected(new DataRepeaterItemEventArgs(currentItem));
    }

    internal void RaiseDataError(DataRepeaterDataErrorEventArgs args) => OnDataError(args);

    internal void RaiseItemValuePushed(DataRepeaterItemValueEventArgs e) => OnItemValuePushed(e);

    internal void RaiseItemValueNeeded(DataRepeaterItemValueEventArgs e) => OnItemValueNeeded(e);

    internal void RaiseNewItemNeeded(EventArgs e) => OnNewItemNeeded(e);

    // The user pressed the key to add a new item.
    private void UserAddItem()
    {
        try
        {
            int count = ItemCount;
            AddNew();
            if (ItemCount > count)
            {
                OnUserAddedItems(new DataRepeaterAddRemoveItemsEventArgs(ItemCount - 1, 1));
            }
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            OnDataError(new DataRepeaterDataErrorEventArgs(null, null, null, ex));
        }
    }

    // The user pressed the key to delete the current item.
    private void UserDeleteItem()
    {
        int index = CurrentItemIndex;
        if (index < 0 || index >= ItemCount)
        {
            return;
        }

        DataRepeaterAddRemoveItemsCancelEventArgs args = new(index, 1);
        OnUserDeletingItems(args);
        if (args.Cancel)
        {
            return;
        }

        try
        {
            if (RemoveAt(index, raiseDeleting: false))
            {
                OnUserDeletedItems(new DataRepeaterAddRemoveItemsEventArgs(index, 1));
            }
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            OnDataError(new DataRepeaterDataErrorEventArgs(null, null, null, ex));
        }
    }

    private void PushDataIntoRepeaterItem(DataRepeaterItem repeaterItem)
    {
        bool displaying = Displaying;
        Displaying = true;
        try
        {
            foreach (DataRepeaterBindingBase binding in repeaterItem.DataRepeaterBindings)
            {
                binding.ReadValue();
            }

            repeaterItem.Modified = false;
        }
        finally
        {
            Displaying = displaying;
        }
    }

    /// <inheritdoc/>
    protected override void OnCreateControl()
    {
        base.OnCreateControl();

        if (!DesignMode)
        {
            LookupDefaultDataSource();
            UpdateView();
        }
    }

    // Without a data source, the repeater displays the data source of the first binding of the template's controls.
    private void LookupDefaultDataSource()
    {
        if (_lookedUpDataSource || _dataSource is not null || _virtualMode)
        {
            return;
        }

        _lookedUpDataSource = true;
        Lookup(ItemTemplate);

        bool Lookup(Control container)
        {
            foreach (Control control in container.Controls)
            {
                foreach (Binding binding in control.DataBindings)
                {
                    DataMember = binding.BindingMemberInfo.BindingPath;
                    DataSource = binding.DataSource;
                    return true;
                }

                if (Lookup(control))
                {
                    return true;
                }
            }

            return false;
        }
    }

    // The controls of the template changed after items were cloned from it: the items are cloned again.
    private void ItemTemplate_ControlsChanged(object sender, ControlEventArgs e)
    {
        if (sender == ItemTemplate && _items.Count > 0 && !DesignMode)
        {
            ResetItems(initial: false);
            _notifyCurrentItemChanged = true;
            UpdateView();
        }
    }

    private void ItemTemplate_BackColorChanged(object sender, EventArgs e)
    {
        if (sender == ItemTemplate)
        {
            UpdateItemColors();
        }
    }

    /// <inheritdoc/>
    protected override ControlCollection CreateControlsInstance() => new DataRepeaterControlCollection(this);

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _dataManager.ListChanged -= DataManager_ListChanged;
            _dataManager.PositionChanged -= DataManager_PositionChanged;
            _dataManager.Close();
            _dataManager = new NullDataManager();

            if (ItemTemplate is { IsDisposed: false, Parent: null } template)
            {
                template.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    #endregion

    /// <summary>The controls of a <see cref="DataRepeater"/>: its items only. Controls go to the <see cref="ItemTemplate"/>.</summary>
    internal sealed class DataRepeaterControlCollection : ControlCollection
    {
        public DataRepeaterControlCollection(Control owner) : base(owner)
        {
        }

        public override void Add(Control value)
        {
            if (value is not null and not DataRepeaterItem)
            {
                throw new ArgumentException(SR.NTDataRepeaterCannotAddControl, nameof(value));
            }

            base.Add(value);
        }
    }
}
