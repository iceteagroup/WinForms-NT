// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Collections;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.Drawing;
using System.Drawing.Design;
using System.Globalization;
using System.Windows.Forms.Layout;
using System.Windows.Forms.VisualStyles;
using static System.Windows.Forms.ListViewGroup;
using static System.Windows.Forms.ListViewItem;

namespace System.Windows.Forms;

/// <summary>
///  Displays a list of items in one of four views. Each item displays a caption and optionally an image.
/// </summary>
[Docking(DockingBehavior.Ask)]
[Designer($"System.Windows.Forms.Design.ListViewDesigner, {Assemblies.SystemDesign}")]
[DefaultProperty(nameof(Items))]
[DefaultEvent(nameof(SelectedIndexChanged))]
[SRDescription(nameof(SR.DescriptionListView))]
[ToolboxItem(true)]
public partial class ListView : Control
{

    private static readonly object s_cacheVirtualItemsEvent = new();
    private static readonly object s_columnReorderedEvent = new();
    private static readonly object s_columnWidthChangedEvent = new();
    private static readonly object s_columnWidthChangingEvent = new();
    private static readonly object s_drawColumnHeaderEvent = new();
    private static readonly object s_drawItemEvent = new();
    private static readonly object s_drawSubItemEvent = new();
    private static readonly object s_itemSelectionChangedEvent = new();
    private static readonly object s_retrieveVirtualItemEvent = new();
    private static readonly object s_searchForVirtualItemEvent = new();
    private static readonly object s_selectedIndexChangedEvent = new();
    private static readonly object s_virtualItemSelectionRangeChangedEvent = new();
    private static readonly object s_rightToLeftLayoutChangedEvent = new();
    private static readonly object s_groupCollapsedStateChangedEvent = new();
    private static readonly object s_groupTaskLinkClickEvent = new();

    private ItemActivation _activation = ItemActivation.Standard;
    private ListViewAlignment _alignStyle = ListViewAlignment.Top;
    private BorderStyle _borderStyle = BorderStyle.Fixed3D;
    private ColumnHeaderStyle _headerStyle = ColumnHeaderStyle.Clickable;
    private SortOrder _sorting = SortOrder.None;
    private View _viewStyle = View.LargeIcon;
    private string? _toolTipCaption = string.Empty;

    private const int LISTVIEWSTATE_ownerDraw = 0x00000001;
    private const int LISTVIEWSTATE_allowColumnReorder = 0x00000002;
    private const int LISTVIEWSTATE_autoArrange = 0x00000004;
    private const int LISTVIEWSTATE_checkBoxes = 0x00000008;
    private const int LISTVIEWSTATE_fullRowSelect = 0x00000010;
    private const int LISTVIEWSTATE_gridLines = 0x00000020;
    private const int LISTVIEWSTATE_hideSelection = 0x00000040;
    private const int LISTVIEWSTATE_hotTracking = 0x00000080;
    private const int LISTVIEWSTATE_labelEdit = 0x00000100;
    private const int LISTVIEWSTATE_labelWrap = 0x00000200;
    private const int LISTVIEWSTATE_multiSelect = 0x00000400;
    private const int LISTVIEWSTATE_scrollable = 0x00000800;
    private const int LISTVIEWSTATE_hoverSelection = 0x00001000;
    private const int LISTVIEWSTATE_nonclickHdr = 0x00002000;
    private const int LISTVIEWSTATE_inLabelEdit = 0x00004000;
    private const int LISTVIEWSTATE_showItemToolTips = 0x00008000;
    private const int LISTVIEWSTATE_backgroundImageTiled = 0x00010000;
    private const int LISTVIEWSTATE_columnClicked = 0x00020000;
    private const int LISTVIEWSTATE_doubleclickFired = 0x00040000;
    private const int LISTVIEWSTATE_mouseUpFired = 0x00080000;
    private const int LISTVIEWSTATE_expectingMouseUp = 0x00100000;
    private const int LISTVIEWSTATE_showGroups = 0x00800000;
    private const int LISTVIEWSTATE_handleDestroyed = 0x01000000; // while we are recreating the handle we want to know if we can still get data from the handle
    private const int LISTVIEWSTATE_virtualMode = 0x02000000;
    private const int LISTVIEWSTATE_headerControlTracking = 0x04000000;
    private const int LISTVIEWSTATE_itemCollectionChangedInMouseDown = 0x08000000;
    private const int LISTVIEWSTATE_flipViewToLargeIconAndSmallIcon = 0x10000000;
    private const int LISTVIEWSTATE_headerDividerDblClick = 0x20000000;
    private const int LISTVIEWSTATE_columnResizeCancelled = 0x40000000;

    private const int LISTVIEWSTATE1_insertingItemsNatively = 0x00000001;
    private const int LISTVIEWSTATE1_cancelledColumnWidthChanging = 0x00000002;
    private const int LISTVIEWSTATE1_disposingImageLists = 0x00000004;
    private const int LISTVIEWSTATE1_useCompatibleStateImageBehavior = 0x00000008;
    private const int LISTVIEWSTATE1_selectedIndexChangedSkipped = 0x00000010;
    private const int LISTVIEWSTATE1_clearingInnerListOnDispose = 0x00000020;

    private const int MAXTILECOLUMNS = 20;

    // PERF: take all the bools and put them into a state variable
    private Collections.Specialized.BitVector32 _listViewState; // see LISTVIEWSTATE_ constants above
    private Collections.Specialized.BitVector32 _listViewState1; // see LISTVIEWSTATE1_ constants above

    private ImageList? _imageListLarge;
    private ImageList? _imageListSmall;
    private ImageList? _imageListState;
    private ImageList? _imageListGroup;

    private MouseButtons _downButton;
    private int _itemCount;
    private int _columnIndex;
    internal ListViewItem? _selectedItem;
    private int _topIndex;
    private bool _hoveredAlready;

    private bool _rightToLeftLayout;

    // member variables which are used for VirtualMode
    private int _virtualListSize;

    private ListViewGroup? _defaultGroup;
    private ListViewGroup? _focusedGroup;

    // NT: the items in display order (the managed list view keeps them; there is no native item store).
    private readonly Dictionary<int, ListViewItem> _listItemsTable = []; // elements are ListViewItem's
    internal readonly List<ListViewItem> _listViewItems = [];

    private Size _tileSize = Size.Empty;

    private int _updateCounter; // the counter we use to track how many BeginUpdate/EndUpdate calls there have been.

    private ColumnHeader[]? _columnHeaders;
    private readonly ListViewItemCollection _listItemCollection;
    private readonly ColumnHeaderCollection _columnHeaderCollection;
    private CheckedIndexCollection? _checkedIndexCollection;
    private CheckedListViewItemCollection? _checkedListViewItemCollection;
    private SelectedListViewItemCollection? _selectedListViewItemCollection;
    private SelectedIndexCollection? _selectedIndexCollection;
    private ListViewGroupCollection? _groups;
    private ListViewInsertionMark? _insertionMark;
    private LabelEditEventHandler? _onAfterLabelEdit;
    private LabelEditEventHandler? _onBeforeLabelEdit;
    private ColumnClickEventHandler? _onColumnClick;
    private EventHandler? _onItemActivate;
    private ItemCheckedEventHandler? _onItemChecked;
    private ItemDragEventHandler? _onItemDrag;
    private ItemCheckEventHandler? _onItemCheck;
    private ListViewItemMouseHoverEventHandler? _onItemMouseHover;

    // IDs for identifying ListViewItem's
    private int _nextID;

    // We save checked items between handle creates.
    private List<ListViewItem>? _savedCheckedItems;

    // Sorting
    private IComparer? _listItemSorter;

    private ListViewItem? _prevHoveredItem;

    private bool _blockLabelEdit;

    // Used to record the SubItem to which the Label Edit belongs.
    internal ListViewSubItem? _listViewSubItem;

    /// <summary>
    ///  Creates an empty ListView with default styles.
    /// </summary>
    public ListView() : base()
    {
        int listViewStateFlags = LISTVIEWSTATE_scrollable |
                                 LISTVIEWSTATE_multiSelect |
                                 LISTVIEWSTATE_labelWrap |
                                 LISTVIEWSTATE_autoArrange |
                                 LISTVIEWSTATE_showGroups;

        _listViewState = new Collections.Specialized.BitVector32(listViewStateFlags);

        _listViewState1 = new Collections.Specialized.BitVector32(LISTVIEWSTATE1_useCompatibleStateImageBehavior);
        SetStyle(ControlStyles.UserPaint, false);
        SetStyle(ControlStyles.StandardClick, false);
        SetStyle(ControlStyles.UseTextForAccessibility, false);

        SetBounds(0, 0, 121, 97);

        _listItemCollection = new ListViewItemCollection(new ListViewNativeItemCollection(this));
        _columnHeaderCollection = new ColumnHeaderCollection(this);
    }

    /// <summary>
    ///  The activation style specifies what kind of user action is required to
    ///  activate an item.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(ItemActivation.Standard)]
    [SRDescription(nameof(SR.ListViewActivationDescr))]
    public ItemActivation Activation
    {
        get
        {
            return _activation;
        }

        set
        {
            // valid values are 0x0 to 0x2
            SourceGenerated.EnumValidator.Validate(value);

            if (HotTracking && value != ItemActivation.OneClick)
            {
                throw new ArgumentException(SR.ListViewActivationMustBeOnWhenHotTrackingIsOn, nameof(value));
            }

            if (_activation != value)
            {
                _activation = value;
                UpdateExtendedStyles();
            }
        }
    }

    /// <summary>
    ///  The alignment style specifies which side of the window items are aligned
    ///  to by default
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(ListViewAlignment.Top)]
    [Localizable(true)]
    [SRDescription(nameof(SR.ListViewAlignmentDescr))]
    public ListViewAlignment Alignment
    {
        get
        {
            return _alignStyle;
        }

        set
        {
            SourceGenerated.EnumValidator.Validate(value);

            if (_alignStyle != value)
            {
                _alignStyle = value;
                RecreateHandleInternal();
            }
        }
    }

    /// <summary>
    ///  Specifies whether the user can drag column headers to
    ///  other column positions, thus changing the order of displayed columns.
    ///  This property is only meaningful in Details view.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.ListViewAllowColumnReorderDescr))]
    public bool AllowColumnReorder
    {
        get
        {
            return _listViewState[LISTVIEWSTATE_allowColumnReorder];
        }

        set
        {
            if (AllowColumnReorder != value)
            {
                _listViewState[LISTVIEWSTATE_allowColumnReorder] = value;
                UpdateExtendedStyles();
            }
        }
    }

    /// <summary>
    ///  If AutoArrange is true items are automatically arranged according to
    ///  the alignment property. Items are also kept snapped to grid.
    ///  This property is only meaningful in Large Icon or Small Icon views.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    [SRDescription(nameof(SR.ListViewAutoArrangeDescr))]
    public bool AutoArrange
    {
        get
        {
            return _listViewState[LISTVIEWSTATE_autoArrange];
        }

        set
        {
            if (AutoArrange != value)
            {
                _listViewState[LISTVIEWSTATE_autoArrange] = value;
                UpdateStyles();
            }
        }
    }

    public override Color BackColor
    {
        get => ShouldSerializeBackColor() ? base.BackColor : SystemColors.Window;
        set
        {
            base.BackColor = value;
        }
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override ImageLayout BackgroundImageLayout
    {
        get => base.BackgroundImageLayout;
        set => base.BackgroundImageLayout = value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? BackgroundImageLayoutChanged
    {
        add => base.BackgroundImageLayoutChanged += value;
        remove => base.BackgroundImageLayoutChanged -= value;
    }

    [SRCategory(nameof(SR.CatAppearance))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.ListViewBackgroundImageTiledDescr))]
    public bool BackgroundImageTiled
    {
        get
        {
            return _listViewState[LISTVIEWSTATE_backgroundImageTiled];
        }
        set
        {
            if (BackgroundImageTiled != value)
            {
                _listViewState[LISTVIEWSTATE_backgroundImageTiled] = value;
                if (IsHandleCreated && BackgroundImage is not null)
                {
                    Invalidate();
                }
            }
        }
    }

    [SRCategory(nameof(SR.CatAppearance))]
    [DefaultValue(BorderStyle.Fixed3D)]
    [SRDescription(nameof(SR.borderStyleDescr))]
    public BorderStyle BorderStyle
    {
        get => _borderStyle;
        set
        {
            SourceGenerated.EnumValidator.Validate(value);

            if (_borderStyle != value)
            {
                _borderStyle = value;
                UpdateStyles();
                NTUpdateNonClient();
            }
        }
    }

    /// <summary>
    ///  If CheckBoxes is true, every item will display a checkbox next
    ///  to it. The user can change the state of the item by clicking the checkbox.
    /// </summary>
    [SRCategory(nameof(SR.CatAppearance))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.ListViewCheckBoxesDescr))]
    public bool CheckBoxes
    {
        get
        {
            return _listViewState[LISTVIEWSTATE_checkBoxes];
        }

        set
        {
            if (UseCompatibleStateImageBehavior)
            {
                if (CheckBoxes != value)
                {
                    if (value && View == View.Tile)
                    {
                        throw new NotSupportedException(SR.ListViewCheckBoxesNotSupportedInTileView);
                    }

                    if (CheckBoxes && !VirtualMode)
                    {
                        // Save away the checked items just in case we re-activate checkboxes
                        _savedCheckedItems = new List<ListViewItem>(CheckedItems.Count);
                        ListViewItem[] items = new ListViewItem[CheckedItems.Count];
                        CheckedItems.CopyTo(items, 0);
                        for (int i = 0; i < items.Length; i++)
                        {
                            _savedCheckedItems.Add(items[i]);
                        }
                    }

                    _listViewState[LISTVIEWSTATE_checkBoxes] = value;
                    UpdateExtendedStyles();

                    if (CheckBoxes && _savedCheckedItems is not null)
                    {
                        // Check the saved checked items.
                        if (_savedCheckedItems.Count > 0)
                        {
                            foreach (ListViewItem item in _savedCheckedItems)
                            {
                                item.Checked = true;
                            }
                        }

                        _savedCheckedItems = null;
                    }

                    // Comctl should handle auto-arrange for us, but doesn't
                    if (AutoArrange)
                    {
                        ArrangeIcons(Alignment);
                    }
                }
            }
            else
            {
                if (CheckBoxes != value)
                {
                    if (value && View == View.Tile)
                    {
                        throw new NotSupportedException(SR.ListViewCheckBoxesNotSupportedInTileView);
                    }

                    if (CheckBoxes && !VirtualMode)
                    {
                        // Save away the checked items just in case we re-activate checkboxes
                        _savedCheckedItems = new List<ListViewItem>(CheckedItems.Count);
                        ListViewItem[] items = new ListViewItem[CheckedItems.Count];
                        CheckedItems.CopyTo(items, 0);
                        for (int i = 0; i < items.Length; i++)
                        {
                            _savedCheckedItems.Add(items[i]);
                        }
                    }

                    _listViewState[LISTVIEWSTATE_checkBoxes] = value;

                    if ((!value && StateImageList is not null && IsHandleCreated) ||
                        (!value && Alignment == ListViewAlignment.Left && IsHandleCreated) ||
                        (value && View == View.List && IsHandleCreated) ||
                        (value && (View == View.SmallIcon || View == View.LargeIcon) && IsHandleCreated))
                    {
                        // we have to recreate the handle when we are going from CheckBoxes == true to CheckBoxes == false
                        // if we want to have the bitmaps from the StateImageList on the items.

                        // There are a LOT of issues with setting CheckBoxes to true when in View.List,
                        // View.SmallIcon or View.LargeIcon:
                        // these are caused by the fact that the win32 ListView control does not
                        // resize its column width when CheckBoxes changes from false to true.
                        // we need to recreate the handle when we set CheckBoxes to TRUE
                        RecreateHandleInternal();
                    }
                    else
                    {
                        UpdateExtendedStyles();
                    }

                    if (CheckBoxes && _savedCheckedItems is not null)
                    {
                        // Check the saved checked items.
                        if (_savedCheckedItems.Count > 0)
                        {
                            foreach (ListViewItem item in _savedCheckedItems)
                            {
                                item.Checked = true;
                            }
                        }

                        _savedCheckedItems = null;
                    }

                    // Setting the LVS_CHECKBOXES window style also causes the ListView to display the default checkbox
                    // images rather than the user specified StateImageList. We send a LVM_SETIMAGELIST to restore the
                    // user's images.
                    if (IsHandleCreated && _imageListState is not null)
                    {
                        if (CheckBoxes)
                        {
                            // We want custom checkboxes.
                            NTOnImagesChanged();
                        }
                        else
                        {
                            NTOnImagesChanged();
                        }
                    }

                    // Comctl should handle auto-arrange for us, but doesn't
                    if (AutoArrange)
                    {
                        ArrangeIcons(Alignment);
                    }
                }
            }
        }
    }

    /// <summary>
    ///  The indices of the currently checked list items.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public CheckedIndexCollection CheckedIndices
    {
        get
        {
            _checkedIndexCollection ??= new CheckedIndexCollection(this);

            return _checkedIndexCollection;
        }
    }

    internal ToolTip KeyboardToolTip { get; } = new();

    /// <summary>
    ///  The currently checked list items.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public CheckedListViewItemCollection CheckedItems
    {
        get
        {
            _checkedListViewItemCollection ??= new CheckedListViewItemCollection(this);

            return _checkedListViewItemCollection;
        }
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    [Editor($"System.Windows.Forms.Design.ColumnHeaderCollectionEditor, {Assemblies.SystemDesign}", typeof(UITypeEditor))]
    [SRDescription(nameof(SR.ListViewColumnsDescr))]
    [Localizable(true)]
    [MergableProperty(false)]
    public ColumnHeaderCollection Columns
    {
        get
        {
            return _columnHeaderCollection;
        }
    }

    internal ListViewGroup DefaultGroup =>
        _defaultGroup ??= new ListViewGroup(string.Format(SR.ListViewGroupDefaultGroup, "1"))
        {
            ListView = this
        };

    /// <summary>
    ///  Deriving classes can override this to configure a default size for their control.
    ///  This is more efficient than setting the size in the control's constructor.
    /// </summary>
    protected override Size DefaultSize
    {
        get
        {
            return new Size(121, 97);
        }
    }

    protected override bool DoubleBuffered
    {
        get => base.DoubleBuffered;
        set
        {
            if (DoubleBuffered != value)
            {
                base.DoubleBuffered = value;
                UpdateExtendedStyles();
            }
        }
    }

    internal bool ExpectingMouseUp
    {
        get
        {
            return _listViewState[LISTVIEWSTATE_expectingMouseUp];
        }
    }

    /// <summary>
    ///  Retrieves the group which currently has the user focus. This is the
    ///  group that's drawn with the dotted focus rectangle around it.
    ///  Returns null if no group is currently focused.
    /// </summary>
    internal ListViewGroup? FocusedGroup
    {
        get => IsHandleCreated ? _focusedGroup : null;
        set
        {
            if (IsHandleCreated && value is not null)
            {
                value.Focused = true;
                _focusedGroup = value;
            }
        }
    }

    /// <summary>
    ///  Retrieves the item which currently has the user focus. This is the
    ///  item that's drawn with the dotted focus rectangle around it.
    ///  Returns null if no item is currently focused.
    /// </summary>
    [SRCategory(nameof(SR.CatAppearance))]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ListViewFocusedItemDescr))]
    public ListViewItem? FocusedItem
    {
        get
        {
            if (IsHandleCreated)
            {
                int displayIndex = _ntFocusedIndex;
                if (displayIndex > -1 && displayIndex < Items.Count)
                {
                    return Items[displayIndex];
                }
            }

            return null;
        }
        set
        {
            if (IsHandleCreated && value is not null)
            {
                value.Focused = true;
            }
        }
    }

    public override Color ForeColor
    {
        get => ShouldSerializeForeColor() ? base.ForeColor : SystemColors.WindowText;
        set
        {
            base.ForeColor = value;
        }
    }

    private bool FlipViewToLargeIconAndSmallIcon
    {
        get
        {
            // it never hurts to check that our house is in order
            Debug.Assert(!_listViewState[LISTVIEWSTATE_flipViewToLargeIconAndSmallIcon] || View == View.SmallIcon, "we need this bit only in SmallIcon view");
            

            return _listViewState[LISTVIEWSTATE_flipViewToLargeIconAndSmallIcon];
        }
        set
        {
            // it never hurts to check that our house is in order
            Debug.Assert(!value || View == View.SmallIcon, "we need this bit only in SmallIcon view");
            

            _listViewState[LISTVIEWSTATE_flipViewToLargeIconAndSmallIcon] = value;
        }
    }

    /// <summary>
    ///  Specifies whether a click on an item will select the entire row instead
    ///  of just the item itself.
    ///  This property is only meaningful in Details view
    /// </summary>
    [SRCategory(nameof(SR.CatAppearance))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.ListViewFullRowSelectDescr))]
    public bool FullRowSelect
    {
        get
        {
            return _listViewState[LISTVIEWSTATE_fullRowSelect];
        }
        set
        {
            if (FullRowSelect != value)
            {
                _listViewState[LISTVIEWSTATE_fullRowSelect] = value;
                UpdateExtendedStyles();
            }
        }
    }

    /// <summary>
    ///  If true, draws grid lines between items and subItems.
    ///  This property is only meaningful in Details view
    /// </summary>
    [SRCategory(nameof(SR.CatAppearance))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.ListViewGridLinesDescr))]
    public bool GridLines
    {
        get
        {
            return _listViewState[LISTVIEWSTATE_gridLines];
        }

        set
        {
            if (GridLines != value)
            {
                _listViewState[LISTVIEWSTATE_gridLines] = value;
                UpdateExtendedStyles();
            }
        }
    }

    /// <summary>
    ///  The currently set GroupIcon image list.
    /// </summary>
    /// <value>
    ///  An <see cref="ImageList"/> that contains the icons to use for <see cref="ListViewGroup"/>.
    ///  The default is <see langword="null"/>.
    /// </value>
    /// <remarks>
    ///  <para>
    ///   The <see cref="GroupImageList"/> property allows you to specify an <see cref="ImageList"/> object that
    ///   contains icons to use when displaying groups. The <see cref="ListView"/> control can accept any graphics
    ///   format that the <see cref="ImageList"/> control supports when displaying icons. The <see cref="ListView"/>
    ///   control is not limited to .ico files. Once an <see cref="ImageList"/> is assigned to the <see cref="GroupImageList"/>
    ///   property, you can set the <see cref="ListViewGroup.TitleImageIndex"/> property of each <see cref="ListViewGroup"/>
    ///   in the <see cref="ListView"/> control to the index position of the appropriate image in the <see cref="ImageList"/>.
    ///   The size of the icons for the <see cref="GroupImageList"/> is specified by the <see cref="ImageList.ImageSize"/> property.
    ///  </para>
    /// </remarks>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(null)]
    [SRDescription(nameof(SR.ListViewGroupImageListDescr))]
    public ImageList? GroupImageList
    {
        get => _imageListGroup;
        set
        {
            if (_imageListGroup == value)
            {
                return;
            }

            DetachGroupImageListHandlers();
            _imageListGroup = value;
            AttachGroupImageListHandlers();

            if (!IsHandleCreated)
            {
                return;
            }

            NTOnImagesChanged();
        }
    }

    /// <summary>
    ///  The collection of groups belonging to this ListView
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    [Localizable(true)]
    [Editor($"System.Windows.Forms.Design.ListViewGroupCollectionEditor, {Assemblies.SystemDesign}", typeof(UITypeEditor))]
    [SRDescription(nameof(SR.ListViewGroupsDescr))]
    [MergableProperty(false)]
    public ListViewGroupCollection Groups
    {
        get
        {
            _groups ??= new ListViewGroupCollection(this);

            return _groups;
        }
    }

    // ListViewGroup are not displayed when the ListView is in "List" view
    internal bool GroupsDisplayed => View != View.List && GroupsEnabled;

    // this essentially means that the version of CommCtl supports list view grouping
    // and that the user wants to make use of list view groups
    internal bool GroupsEnabled
        => ShowGroups && _groups is not null && _groups.Count > 0 && !VirtualMode;

    /// <summary>
    ///  Column headers can either be invisible, clickable, or non-clickable.
    ///  This property is only meaningful in Details view
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(ColumnHeaderStyle.Clickable)]
    [SRDescription(nameof(SR.ListViewHeaderStyleDescr))]
    public ColumnHeaderStyle HeaderStyle
    {
        get { return _headerStyle; }
        set
        {
            // valid values are 0x0 to 0x2
            SourceGenerated.EnumValidator.Validate(value);
            if (_headerStyle != value)
            {
                // We can switch between NONE and either *one* of the other styles without
                // recreating the handle, but if we change from CLICKABLE to NONCLICKABLE
                // or vice versa, with or without an intervening setting of NONE, then
                // the handle needs to be recreated.
                _headerStyle = value;
                if ((_listViewState[LISTVIEWSTATE_nonclickHdr] && value == ColumnHeaderStyle.Clickable) ||
                    (!_listViewState[LISTVIEWSTATE_nonclickHdr] && value == ColumnHeaderStyle.Nonclickable))
                {
                    _listViewState[LISTVIEWSTATE_nonclickHdr] = !_listViewState[LISTVIEWSTATE_nonclickHdr];
                    RecreateHandleInternal();
                }
                else
                {
                    UpdateStyles();
                }
            }
        }
    }

    /// <summary>
    ///  If false, selected items will still be highlighted (in a
    ///  different color) when focus is moved away from the ListView.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.ListViewHideSelectionDescr))]
    public bool HideSelection
    {
        get
        {
            return _listViewState[LISTVIEWSTATE_hideSelection];
        }

        set
        {
            if (HideSelection != value)
            {
                _listViewState[LISTVIEWSTATE_hideSelection] = value;
                UpdateStyles();
            }
        }
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.ListViewHotTrackingDescr))]
    public bool HotTracking
    {
        get
        {
            return _listViewState[LISTVIEWSTATE_hotTracking];
        }
        set
        {
            if (HotTracking != value)
            {
                _listViewState[LISTVIEWSTATE_hotTracking] = value;
                if (value)
                {
                    HoverSelection = true;
                    Activation = ItemActivation.OneClick;
                }

                UpdateExtendedStyles();
            }
        }
    }

    /// <summary>
    ///  Determines whether items can be selected by hovering over them with the mouse.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.ListViewHoverSelectDescr))]
    public bool HoverSelection
    {
        get
        {
            return _listViewState[LISTVIEWSTATE_hoverSelection];
        }

        set
        {
            if (HoverSelection != value)
            {
                if (HotTracking && !value)
                {
                    throw new ArgumentException(SR.ListViewHoverMustBeOnWhenHotTrackingIsOn, nameof(value));
                }

                _listViewState[LISTVIEWSTATE_hoverSelection] = value;
                UpdateExtendedStyles();
            }
        }
    }

    internal bool InsertingItemsNatively
    {
        get
        {
            return _listViewState1[LISTVIEWSTATE1_insertingItemsNatively];
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ListViewInsertionMarkDescr))]
    public ListViewInsertionMark InsertionMark
    {
        get
        {
            _insertionMark ??= new ListViewInsertionMark(this);

            return _insertionMark;
        }
    }

    private bool ItemCollectionChangedInMouseDown
    {
        get
        {
            return _listViewState[LISTVIEWSTATE_itemCollectionChangedInMouseDown];
        }
        set
        {
            _listViewState[LISTVIEWSTATE_itemCollectionChangedInMouseDown] = value;
        }
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    [Localizable(true)]
    [Editor($"System.Windows.Forms.Design.ListViewItemCollectionEditor, {Assemblies.SystemDesign}", typeof(UITypeEditor))]
    [SRDescription(nameof(SR.ListViewItemsDescr))]
    [MergableProperty(false)]
    public ListViewItemCollection Items
    {
        get
        {
            return _listItemCollection;
        }
    }

    /// <summary>
    ///  Tells whether the EditLabels style is currently set.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.ListViewLabelEditDescr))]
    public bool LabelEdit
    {
        get
        {
            return _listViewState[LISTVIEWSTATE_labelEdit];
        }
        set
        {
            if (LabelEdit != value)
            {
                _listViewState[LISTVIEWSTATE_labelEdit] = value;
                UpdateStyles();
            }
        }
    }

    /// <summary>
    ///  Tells whether the LabelWrap style is currently set.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    [Localizable(true)]
    [SRDescription(nameof(SR.ListViewLabelWrapDescr))]
    public bool LabelWrap
    {
        get
        {
            return _listViewState[LISTVIEWSTATE_labelWrap];
        }
        set
        {
            if (LabelWrap != value)
            {
                _listViewState[LISTVIEWSTATE_labelWrap] = value;
                UpdateStyles();
            }
        }
    }

    /// <summary>
    ///  The Currently set ImageList for Large Icon mode.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(null)]
    [SRDescription(nameof(SR.ListViewLargeImageListDescr))]
    public ImageList? LargeImageList
    {
        get => _imageListLarge;
        set
        {
            if (value == _imageListLarge)
            {
                return;
            }

            DetachLargeImageListHandlers();
            _imageListLarge = value;
            AttachLargeImageListHandlers();

            if (!IsHandleCreated)
            {
                return;
            }

            NTOnImagesChanged();
            if (AutoArrange && !_listViewState1[LISTVIEWSTATE1_disposingImageLists])
            {
                UpdateListViewItemsLocations();
            }
        }
    }

    /// <summary>
    ///  Returns the current LISTVIEWSTATE_handleDestroyed value so that this
    ///  value can be accessed from child classes.
    /// </summary>
    internal bool ListViewHandleDestroyed
    {
        get
        {
            return _listViewState[LISTVIEWSTATE_handleDestroyed];
        }
        set
        {
            _listViewState[LISTVIEWSTATE_handleDestroyed] = value;
        }
    }

    /// <summary>
    ///  The sorting comparer for this ListView.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ListViewItemSorterDescr))]
    public IComparer? ListViewItemSorter
    {
        get
        {
            return _listItemSorter;
        }
        set
        {
            if (_listItemSorter != value)
            {
                _listItemSorter = value;

                if (!VirtualMode)
                {
                    Sort();
                }
            }
        }
    }

    /// <summary>
    ///  Tells whether the MultiSelect style is currently set.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    [SRDescription(nameof(SR.ListViewMultiSelectDescr))]
    public bool MultiSelect
    {
        get
        {
            return _listViewState[LISTVIEWSTATE_multiSelect];
        }
        set
        {
            if (MultiSelect != value)
            {
                _listViewState[LISTVIEWSTATE_multiSelect] = value;
                UpdateStyles();
            }
        }
    }

    /// <summary>
    ///  Indicates whether the list view items (and sub-items in the Details view) will be
    ///  drawn by the system or the user. This includes the column header when item index = -1.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.ListViewOwnerDrawDescr))]
    public bool OwnerDraw
    {
        get
        {
            return _listViewState[LISTVIEWSTATE_ownerDraw];
        }

        set
        {
            if (OwnerDraw != value)
            {
                _listViewState[LISTVIEWSTATE_ownerDraw] = value;
                Invalidate(true);
            }
        }
    }

    /// <summary>
    ///  This is used for international applications where the language is written from RightToLeft.
    ///  When this property is true, and the RightToLeft is true, mirroring will be turned on on
    ///  the form, and control placement and text will be from right to left.
    /// </summary>
    [SRCategory(nameof(SR.CatAppearance))]
    [Localizable(true)]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.ControlRightToLeftLayoutDescr))]
    public virtual bool RightToLeftLayout
    {
        get
        {
            return _rightToLeftLayout;
        }

        set
        {
            if (value != _rightToLeftLayout)
            {
                _rightToLeftLayout = value;
                using (new LayoutTransaction(this, this, PropertyNames.RightToLeftLayout))
                {
                    OnRightToLeftLayoutChanged(EventArgs.Empty);
                }
            }
        }
    }

    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.ControlOnRightToLeftLayoutChangedDescr))]
    public event EventHandler? RightToLeftLayoutChanged
    {
        add => Events.AddHandler(s_rightToLeftLayoutChangedEvent, value);
        remove => Events.RemoveHandler(s_rightToLeftLayoutChangedEvent, value);
    }

    /// <summary>
    ///  Tells whether the ScrollBars are visible or not.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    [SRDescription(nameof(SR.ListViewScrollableDescr))]
    public bool Scrollable
    {
        get
        {
            return _listViewState[LISTVIEWSTATE_scrollable];
        }
        set
        {
            if (Scrollable != value)
            {
                _listViewState[LISTVIEWSTATE_scrollable] = value;
                RecreateHandleInternal();
            }
        }
    }

    /// <summary>
    ///  The indices of the currently selected list items.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public SelectedIndexCollection SelectedIndices
    {
        get
        {
            _selectedIndexCollection ??= new SelectedIndexCollection(this);

            return _selectedIndexCollection;
        }
    }

    /// <summary>
    ///  The currently selected list items.
    /// </summary>
    [SRCategory(nameof(SR.CatAppearance))]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ListViewSelectedItemsDescr))]
    public SelectedListViewItemCollection SelectedItems
    {
        get
        {
            _selectedListViewItemCollection ??= new SelectedListViewItemCollection(this);

            return _selectedListViewItemCollection;
        }
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    [SRDescription(nameof(SR.ListViewShowGroupsDescr))]
    public bool ShowGroups
    {
        get
        {
            return _listViewState[LISTVIEWSTATE_showGroups];
        }
        set
        {
            if (value != ShowGroups)
            {
                _listViewState[LISTVIEWSTATE_showGroups] = value;
                if (IsHandleCreated)
                {
                    UpdateGroupView();
                }
            }
        }
    }

    /// <summary>
    ///  The currently set SmallIcon image list.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(null)]
    [SRDescription(nameof(SR.ListViewSmallImageListDescr))]
    public ImageList? SmallImageList
    {
        get => _imageListSmall;
        set
        {
            if (_imageListSmall == value)
            {
                return;
            }

            DetachSmallImageListListHandlers();
            _imageListSmall = value;
            AttachSmallImageListListHandlers();

            if (!IsHandleCreated)
            {
                return;
            }

            NTOnImagesChanged();

            if (View == View.SmallIcon)
            {
                View = View.LargeIcon;
                View = View.SmallIcon;
            }
            else if (!_listViewState1[LISTVIEWSTATE1_disposingImageLists])
            {
                UpdateListViewItemsLocations();
            }

            if (View == View.Details)
            {
                Invalidate(invalidateChildren: true);
            }
        }
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.ListViewShowItemToolTipsDescr))]
    public bool ShowItemToolTips
    {
        get
        {
            return _listViewState[LISTVIEWSTATE_showItemToolTips];
        }
        set
        {
            if (ShowItemToolTips != value)
            {
                _listViewState[LISTVIEWSTATE_showItemToolTips] = value;
                RecreateHandleInternal();
            }
        }
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(SortOrder.None)]
    [SRDescription(nameof(SR.ListViewSortingDescr))]
    public SortOrder Sorting
    {
        get
        {
            return _sorting;
        }
        set
        {
            // valid values are 0x0 to 0x2
            SourceGenerated.EnumValidator.Validate(value);
            if (_sorting != value)
            {
                _sorting = value;
                if (View is View.LargeIcon or View.SmallIcon)
                {
                    if (_listItemSorter is null)
                    {
                        _listItemSorter = new IconComparer(_sorting);
                    }
                    else if (_listItemSorter is IconComparer iconComparer)
                    {
                        iconComparer.SortOrder = _sorting;
                    }
                }
                else if (value == SortOrder.None)
                {
                    _listItemSorter = null;
                }

                // If we're changing to No Sorting, no need to recreate the handle
                // because none of the existing items need to be rearranged.
                if (value == SortOrder.None)
                {
                    UpdateStyles();
                }
                else
                {
                    RecreateHandleInternal();
                }
            }
        }
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(null)]
    [SRDescription(nameof(SR.ListViewStateImageListDescr))]
    public ImageList? StateImageList
    {
        get => _imageListState;
        set
        {
            if (_imageListState == value)
            {
                return;
            }

            if (UseCompatibleStateImageBehavior)
            {
                DetachStateImageListHandlers();
                _imageListState = value;
                AttachStateImageListHandlers();

                if (IsHandleCreated)
                {
                    NTOnImagesChanged();
                }
            }
            else
            {
                DetachStateImageListHandlers();

                if (IsHandleCreated && _imageListState is not null && CheckBoxes)
                {
                    // If CheckBoxes are set to true, then we will have to recreate the handle.
                    // For some reason, if CheckBoxes are set to true and the list view has a state imageList, then the native listView destroys
                    // the state imageList.
                    // (Yes, it does exactly that even though our wrapper sets LVS_SHAREIMAGELISTS on the native listView.)
                    // So we make the native listView forget about its StateImageList just before we recreate the handle.
                    // Likely related to https://devblogs.microsoft.com/oldnewthing/20171128-00/?p=97475
                    NTOnImagesChanged();
                }

                _imageListState = value;
                AttachStateImageListHandlers();

                if (!IsHandleCreated)
                {
                    return;
                }

                if (CheckBoxes)
                {
                    // Need to recreate to get the new images pushed in.
                    RecreateHandleInternal();
                }
                else
                {
                    NTOnImagesChanged();
                }

                // Comctl should handle auto-arrange for us, but doesn't
                if (!_listViewState1[LISTVIEWSTATE1_disposingImageLists])
                {
                    UpdateListViewItemsLocations();
                }
            }
        }
    }

    // Getting a rectangle for a sub item only works for a ListView in "Details" and "Tile" views.
    // Additionally, a ListView in the "Tile" view does not show ListViewSubItems when visual styles are disabled.
    internal bool SupportsListViewSubItems => View == View.Details || (View == View.Tile);

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [Bindable(false)]
    [AllowNull]
    public override string Text
    {
        get => base.Text;
        set => base.Text = value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? TextChanged
    {
        add => base.TextChanged += value;
        remove => base.TextChanged -= value;
    }

    [SRCategory(nameof(SR.CatAppearance))]
    [Browsable(true)]
    [SRDescription(nameof(SR.ListViewTileSizeDescr))]
    public Size TileSize
    {
        get
        {
            if (!_tileSize.IsEmpty)
            {
                return _tileSize;
            }

            if (!IsHandleCreated)
            {
                return Size.Empty;
            }

            return NTDefaultTileSize;
        }
        set
        {
            if (_tileSize == value)
            {
                return;
            }

            if (value.Height <= 0 || value.Width <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(TileSize), SR.ListViewTileSizeMustBePositive);
            }

            _tileSize = value;
            if (!IsHandleCreated)
            {
                return;
            }

NTInvalidateLayout();
        }
    }

    private bool ShouldSerializeTileSize()
    {
        return !_tileSize.Equals(Size.Empty);
    }

    [SRCategory(nameof(SR.CatAppearance))]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ListViewTopItemDescr))]
    public ListViewItem? TopItem
    {
        get
        {
            if (_viewStyle is View.LargeIcon or View.SmallIcon or View.Tile)
            {
                throw new InvalidOperationException(SR.ListViewGetTopItem);
            }

            if (!IsHandleCreated)
            {
                return Items.Count > 0 ? Items[0] : null;
            }

            _topIndex = NTTopIndex;
            return _topIndex >= 0 && _topIndex < Items.Count ? Items[_topIndex] : null;
        }
        set
        {
            if (_viewStyle is View.LargeIcon or View.SmallIcon or View.Tile)
            {
                throw new InvalidOperationException(SR.ListViewSetTopItem);
            }

            if (value is null)
            {
                return;
            }

            if (value.ListView != this)
            {
                return;
            }

            if (!IsHandleCreated)
            {
                CreateHandle();
            }

            if (value == TopItem)
            {
                return;
            }

            NTSetTopIndex(value.Index);
        }
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DefaultValue(true)]
    public bool UseCompatibleStateImageBehavior
    {
        get
        {
            return _listViewState1[LISTVIEWSTATE1_useCompatibleStateImageBehavior];
        }
        set
        {
            _listViewState1[LISTVIEWSTATE1_useCompatibleStateImageBehavior] = value;
        }
    }

    [SRCategory(nameof(SR.CatAppearance))]
    [DefaultValue(View.LargeIcon)]
    [SRDescription(nameof(SR.ListViewViewDescr))]
    public View View
    {
        get
        {
            return _viewStyle;
        }
        set
        {
            if (value == View.Tile && CheckBoxes)
            {
                throw new NotSupportedException(SR.ListViewTileViewDoesNotSupportCheckBoxes);
            }

            FlipViewToLargeIconAndSmallIcon = false;

            // valid values are 0x0 to 0x4
            SourceGenerated.EnumValidator.Validate(value);

            if (value == View.Tile && VirtualMode)
            {
                throw new NotSupportedException(SR.ListViewCantSetViewToTileViewInVirtualMode);
            }

            if (_viewStyle == value)
            {
                return;
            }

            _viewStyle = value;

            NTOnViewChanged();
        }
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(0)]
    [RefreshProperties(RefreshProperties.Repaint)]
    [SRDescription(nameof(SR.ListViewVirtualListSizeDescr))]
    public int VirtualListSize
    {
        get
        {
            return _virtualListSize;
        }
        set
        {
            if (value < 0)
            {
                throw new ArgumentException(string.Format(SR.ListViewVirtualListSizeInvalidArgument, "value", value));
            }

            if (value == _virtualListSize)
            {
                return;
            }

            bool keepTopItem = IsHandleCreated && VirtualMode && View == View.Details && !DesignMode;
            int topIndex = -1;
            if (keepTopItem)
            {
                topIndex = NTTopIndex;
            }

            _virtualListSize = value;

            if (IsHandleCreated && VirtualMode && !DesignMode)
            {
                NTOnVirtualListSizeChanged();
            }

            if (keepTopItem)
            {
                topIndex = Math.Min(topIndex, VirtualListSize - 1);
                // After setting the virtual list size ComCtl makes the first item the top item.
                // So we set the top item only if it wasn't the first item to begin with.
                if (topIndex > 0)
                {
                    ListViewItem lvItem = Items[topIndex];
                    TopItem = lvItem;
                }
            }
        }
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [RefreshProperties(RefreshProperties.Repaint)]
    [SRDescription(nameof(SR.ListViewVirtualModeDescr))]
    public bool VirtualMode
    {
        get
        {
            return _listViewState[LISTVIEWSTATE_virtualMode];
        }
        set
        {
            if (value == VirtualMode)
            {
                return;
            }

            if (value && Items.Count > 0)
            {
                throw new InvalidOperationException(SR.ListViewVirtualListViewRequiresNoItems);
            }

            if (value && CheckedItems.Count > 0)
            {
                throw new InvalidOperationException(SR.ListViewVirtualListViewRequiresNoCheckedItems);
            }

            if (value && SelectedItems.Count > 0)
            {
                throw new InvalidOperationException(SR.ListViewVirtualListViewRequiresNoSelectedItems);
            }

            // Tile view does not work w/ VirtualMode.
            if (value && View == View.Tile)
            {
                throw new NotSupportedException(SR.ListViewCantSetVirtualModeWhenInTileView);
            }

            _listViewState[LISTVIEWSTATE_virtualMode] = value;

            RecreateHandleInternal();
        }
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.ListViewAfterLabelEditDescr))]
    public event LabelEditEventHandler? AfterLabelEdit
    {
        add => _onAfterLabelEdit += value;
        remove => _onAfterLabelEdit -= value;
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.ListViewBeforeLabelEditDescr))]
    public event LabelEditEventHandler? BeforeLabelEdit
    {
        add => _onBeforeLabelEdit += value;
        remove => _onBeforeLabelEdit -= value;
    }

    [SRCategory(nameof(SR.CatAction))]
    [SRDescription(nameof(SR.ListViewCacheVirtualItemsEventDescr))]
    public event CacheVirtualItemsEventHandler? CacheVirtualItems
    {
        add => Events.AddHandler(s_cacheVirtualItemsEvent, value);
        remove => Events.RemoveHandler(s_cacheVirtualItemsEvent, value);
    }

    [SRCategory(nameof(SR.CatAction))]
    [SRDescription(nameof(SR.ListViewColumnClickDescr))]
    public event ColumnClickEventHandler? ColumnClick
    {
        add => _onColumnClick += value;
        remove => _onColumnClick -= value;
    }

    /// <summary>
    ///  Occurs when the user clicks a <see cref="ListViewGroup.TaskLink"/> on a <see cref="ListViewGroup"/>.
    /// </summary>
    [SRCategory(nameof(SR.CatAction))]
    [SRDescription(nameof(SR.ListViewGroupTaskLinkClickDescr))]
    public event EventHandler<ListViewGroupEventArgs>? GroupTaskLinkClick
    {
        add => Events.AddHandler(s_groupTaskLinkClickEvent, value);
        remove => Events.RemoveHandler(s_groupTaskLinkClickEvent, value);
    }

    /// <summary>
    ///  Tell the user that the column headers are being rearranged
    /// </summary>
    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.ListViewColumnReorderedDscr))]
    public event ColumnReorderedEventHandler? ColumnReordered
    {
        add => Events.AddHandler(s_columnReorderedEvent, value);
        remove => Events.RemoveHandler(s_columnReorderedEvent, value);
    }

    /// <summary>
    ///  Tell the user that the column width changed
    /// </summary>
    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.ListViewColumnWidthChangedDscr))]
    public event ColumnWidthChangedEventHandler? ColumnWidthChanged
    {
        add => Events.AddHandler(s_columnWidthChangedEvent, value);
        remove => Events.RemoveHandler(s_columnWidthChangedEvent, value);
    }

    /// <summary>
    ///  Tell the user that the column width is being changed
    /// </summary>
    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.ListViewColumnWidthChangingDscr))]
    public event ColumnWidthChangingEventHandler? ColumnWidthChanging
    {
        add => Events.AddHandler(s_columnWidthChangingEvent, value);
        remove => Events.RemoveHandler(s_columnWidthChangingEvent, value);
    }

    /// <summary>
    ///  Fires in owner draw + Details mode when a column header needs to be drawn.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.ListViewDrawColumnHeaderEventDescr))]
    public event DrawListViewColumnHeaderEventHandler? DrawColumnHeader
    {
        add => Events.AddHandler(s_drawColumnHeaderEvent, value);
        remove => Events.RemoveHandler(s_drawColumnHeaderEvent, value);
    }

    /// <summary>
    ///  Fires in owner draw mode when a ListView item needs to be drawn.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.ListViewDrawItemEventDescr))]
    public event DrawListViewItemEventHandler? DrawItem
    {
        add => Events.AddHandler(s_drawItemEvent, value);
        remove => Events.RemoveHandler(s_drawItemEvent, value);
    }

    /// <summary>
    ///  Fires in owner draw mode and Details view when a ListView sub-item needs to be drawn.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.ListViewDrawSubItemEventDescr))]
    public event DrawListViewSubItemEventHandler? DrawSubItem
    {
        add => Events.AddHandler(s_drawSubItemEvent, value);
        remove => Events.RemoveHandler(s_drawSubItemEvent, value);
    }

    [SRCategory(nameof(SR.CatAction))]
    [SRDescription(nameof(SR.ListViewItemClickDescr))]
    public event EventHandler? ItemActivate
    {
        add => _onItemActivate += value;
        remove => _onItemActivate -= value;
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.CheckedListBoxItemCheckDescr))]
    public event ItemCheckEventHandler? ItemCheck
    {
        add => _onItemCheck += value;
        remove => _onItemCheck -= value;
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.ListViewItemCheckedDescr))]
    public event ItemCheckedEventHandler? ItemChecked
    {
        add => _onItemChecked += value;
        remove => _onItemChecked -= value;
    }

    [SRCategory(nameof(SR.CatAction))]
    [SRDescription(nameof(SR.ListViewItemDragDescr))]
    public event ItemDragEventHandler? ItemDrag
    {
        add => _onItemDrag += value;
        remove => _onItemDrag -= value;
    }

    [SRCategory(nameof(SR.CatAction))]
    [SRDescription(nameof(SR.ListViewItemMouseHoverDescr))]
    public event ListViewItemMouseHoverEventHandler? ItemMouseHover
    {
        add => _onItemMouseHover += value;
        remove => _onItemMouseHover -= value;
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.ListViewItemSelectionChangedDescr))]
    public event ListViewItemSelectionChangedEventHandler? ItemSelectionChanged
    {
        add => Events.AddHandler(s_itemSelectionChangedEvent, value);
        remove => Events.RemoveHandler(s_itemSelectionChangedEvent, value);
    }

    /// <summary>
    ///  Occurs when the <see cref="ListViewGroup.CollapsedState"/> changes on a <see cref="ListViewGroup"/>.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.ListViewGroupCollapsedStateChangedDescr))]
    public event EventHandler<ListViewGroupEventArgs>? GroupCollapsedStateChanged
    {
        add => Events.AddHandler(s_groupCollapsedStateChangedEvent, value);
        remove => Events.RemoveHandler(s_groupCollapsedStateChangedEvent, value);
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new Padding Padding
    {
        get => base.Padding;
        set => base.Padding = value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? PaddingChanged
    {
        add => base.PaddingChanged += value;
        remove => base.PaddingChanged -= value;
    }

    /// <summary>
    ///  ListView Onpaint.
    /// </summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event PaintEventHandler? Paint
    {
        add => base.Paint += value;
        remove => base.Paint -= value;
    }

    [SRCategory(nameof(SR.CatAction))]
    [SRDescription(nameof(SR.ListViewRetrieveVirtualItemEventDescr))]
    public event RetrieveVirtualItemEventHandler? RetrieveVirtualItem
    {
        add => Events.AddHandler(s_retrieveVirtualItemEvent, value);
        remove => Events.RemoveHandler(s_retrieveVirtualItemEvent, value);
    }

    [SRCategory(nameof(SR.CatAction))]
    [SRDescription(nameof(SR.ListViewSearchForVirtualItemDescr))]
    public event SearchForVirtualItemEventHandler? SearchForVirtualItem
    {
        add => Events.AddHandler(s_searchForVirtualItemEvent, value);
        remove => Events.RemoveHandler(s_searchForVirtualItemEvent, value);
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.ListViewSelectedIndexChangedDescr))]
    public event EventHandler? SelectedIndexChanged
    {
        add => Events.AddHandler(s_selectedIndexChangedEvent, value);
        remove => Events.RemoveHandler(s_selectedIndexChangedEvent, value);
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.ListViewVirtualItemsSelectionRangeChangedDescr))]
    public event ListViewVirtualItemsSelectionRangeChangedEventHandler? VirtualItemsSelectionRangeChanged
    {
        add => Events.AddHandler(s_virtualItemSelectionRangeChangedEvent, value);
        remove => Events.RemoveHandler(s_virtualItemSelectionRangeChangedEvent, value);
    }

    /// <summary>
    ///  In Large Icon or Small Icon view, arranges the items according to one
    ///  of the following behaviors:
    /// </summary>
    public void ArrangeIcons(ListViewAlignment value)
    {
        // LVM_ARRANGE only work in SmallIcon view
        if (_viewStyle != View.SmallIcon)
        {
            return;
        }

        switch (value)
        {
            case 0:
            case (ListViewAlignment)1:
            case (ListViewAlignment)2:
            case (ListViewAlignment)5:
                if (IsHandleCreated)
                {
                    NTArrange();
                }

                break;

            default:
                throw new ArgumentException(string.Format(SR.InvalidArgument, nameof(value), value), nameof(value));
        }

        if (!VirtualMode && _sorting != SortOrder.None)
        {
            Sort();
        }
    }

    /// <summary>
    ///  In Large Icon or Small Icon view, arranges items according to the ListView's
    ///  current alignment style.
    /// </summary>
    public void ArrangeIcons() => ArrangeIcons(0);

    private void AttachGroupImageListHandlers()
    {
        if (_imageListGroup is null)
        {
            return;
        }

        // NOTE: any handlers added here should be removed in DetachGroupImageListHandlers
        _imageListGroup.RecreateHandle += GroupImageListRecreateHandle;
        _imageListGroup.Disposed += DetachImageList;
        _imageListGroup.ChangeHandle += GroupImageListChangedHandle;
    }

    private void AttachLargeImageListHandlers()
    {
        if (_imageListLarge is null)
        {
            return;
        }

        // NOTE: any handlers added here should be removed in DetachLargeImageListHandlers
        _imageListLarge.RecreateHandle += LargeImageListRecreateHandle;
        _imageListLarge.Disposed += DetachImageList;
        _imageListLarge.ChangeHandle += LargeImageListChangedHandle;
    }

    private void AttachSmallImageListListHandlers()
    {
        if (_imageListSmall is null)
        {
            return;
        }

        // NOTE: any handlers added here should be removed in DetachSmallImageListListHandlers
        _imageListSmall.RecreateHandle += SmallImageListRecreateHandle;
        _imageListSmall.Disposed += DetachImageList;
    }

    private void AttachStateImageListHandlers()
    {
        if (_imageListState is null)
        {
            return;
        }

        // NOTE: any handlers added here should be removed in DetachStateImageListHandlers
        _imageListState.RecreateHandle += StateImageListRecreateHandle;
        _imageListState.Disposed += DetachImageList;
    }

    public void AutoResizeColumns(ColumnHeaderAutoResizeStyle headerAutoResize)
    {
        if (!IsHandleCreated)
        {
            CreateHandle();
        }

        UpdateColumnWidths(headerAutoResize);
    }

    public void AutoResizeColumn(int columnIndex, ColumnHeaderAutoResizeStyle headerAutoResize)
    {
        if (!IsHandleCreated)
        {
            CreateHandle();
        }

        SetColumnWidth(columnIndex, headerAutoResize);
    }

    /// <summary>
    ///  Prevents the ListView from redrawing itself until EndUpdate is called.
    ///  Calling this method before individually adding or removing a large number of Items
    ///  will improve performance and reduce flicker on the ListView as items are
    ///  being updated. Always call EndUpdate immediately after the last item is updated.
    /// </summary>
    public void BeginUpdate()
    {
        BeginUpdateInternal();

        // NT: the managed list view defers its layout until EndUpdate (the items are inserted right away).
        _updateCounter++;
    }

    private void CancelPendingLabelEdit()
    {
        // Invoke the timer that was already set, this will cause label editing to start (LVN.BEGINLABELEDITW will be sent).
        // Using _blockLabelEdit will cancel label editing in LVN.BEGINLABELEDITW handler.
        _blockLabelEdit = true;
        try
        {
            NTOnEditTimer();
        }
        finally
        {
            _blockLabelEdit = false;
        }
    }

#if DEBUG
    private void CheckDisplayIndices()
    {
        // sanity check
        // all the column headers should have a displayIndex between 0 and this.Columns.Count - 1;
        // DisplayIndex should be different for different column headers
        int sumOfDisplayIndices = 0;
        for (int i = 0; i < Columns.Count; i++)
        {
            sumOfDisplayIndices += Columns[i].DisplayIndex;
            Debug.Assert(Columns[i].DisplayIndex > -1 && Columns[i].DisplayIndex < Columns.Count, "display indices out of whack");
        }

        int colsCount = Columns.Count;
        Debug.Assert(sumOfDisplayIndices == (colsCount - 1) * colsCount / 2, "display indices out of whack");
    }
#endif

    /// <summary>
    ///  Removes all items and columns from the ListView.
    /// </summary>
    public void Clear()
    {
        Items.Clear();
        Columns.Clear();
    }

    /// <summary>
    ///  This is the sorting callback function called by the system ListView control.
    /// </summary>
    private void DetachImageList(object? sender, EventArgs e)
    {
        _listViewState1[LISTVIEWSTATE1_disposingImageLists] = true;
        try
        {
#if DEBUG
            if (sender is ImageList imageList && !imageList.IsDisposed &&
                sender != _imageListSmall && sender != _imageListState && sender != _imageListLarge && sender != _imageListGroup)
            {
                Debug.Fail("ListView sunk dispose event from unknown component");
            }
#endif
            if (sender == _imageListSmall)
            {
                SmallImageList = null;
            }

            if (sender == _imageListLarge)
            {
                LargeImageList = null;
            }

            if (sender == _imageListState)
            {
                StateImageList = null;
            }

            if (sender == _imageListGroup)
            {
                GroupImageList = null;
            }
        }
        finally
        {
            _listViewState1[LISTVIEWSTATE1_disposingImageLists] = false;
        }

        UpdateListViewItemsLocations();
    }

    private void DetachGroupImageListHandlers()
    {
        if (_imageListGroup is null)
        {
            return;
        }

        _imageListGroup.RecreateHandle -= GroupImageListRecreateHandle;
        _imageListGroup.Disposed -= DetachImageList;
        _imageListGroup.ChangeHandle -= GroupImageListChangedHandle;
    }

    private void DetachLargeImageListHandlers()
    {
        if (_imageListLarge is null)
        {
            return;
        }

        _imageListLarge.RecreateHandle -= LargeImageListRecreateHandle;
        _imageListLarge.Disposed -= DetachImageList;
        _imageListLarge.ChangeHandle -= LargeImageListChangedHandle;
    }

    private void DetachSmallImageListListHandlers()
    {
        if (_imageListSmall is null)
        {
            return;
        }

        _imageListSmall.RecreateHandle -= SmallImageListRecreateHandle;
        _imageListSmall.Disposed -= DetachImageList;
    }

    private void DetachStateImageListHandlers()
    {
        if (_imageListState is null)
        {
            return;
        }

        _imageListState.RecreateHandle -= StateImageListRecreateHandle;
        _imageListState.Disposed -= DetachImageList;
    }

    /// <summary>
    ///  Disposes of the component. Call dispose when the component is no longer needed.
    ///  This method removes the component from its container (if the component has a site)
    ///  and triggers the dispose event.
    /// </summary>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            // Remove any event sinks we have hooked up to imageLists
            DetachSmallImageListListHandlers();
            _imageListSmall = null;
            DetachLargeImageListHandlers();
            _imageListLarge = null;
            DetachStateImageListHandlers();
            _imageListState = null;
            DetachGroupImageListHandlers();
            _imageListGroup = null;

            // Remove any ColumnHeaders contained in this control
            if (_columnHeaders is not null)
            {
                for (int colIdx = _columnHeaders.Length - 1; colIdx >= 0; colIdx--)
                {
                    _columnHeaders[colIdx].OwnerListview = null;
                    _columnHeaders[colIdx].Dispose();
                }

                _columnHeaders = null;
            }

            // We do not store data about items when the ListView is in virtual mode,
            // so "Unhook" method is only called for normal mode
            if (!VirtualMode)
            {
                Unhook();
            }

            using (DisposingContext context = new(this))
            {
                // Remove any items we have
                Items.Clear();
            }

            NTDispose();
            KeyboardToolTip.Dispose();
        }

        base.Dispose(disposing);
    }

    private bool ClearingInnerListOnDispose
    {
        get => _listViewState1[LISTVIEWSTATE1_clearingInnerListOnDispose];
        set => _listViewState1[LISTVIEWSTATE1_clearingInnerListOnDispose] = value;
    }

    /// <summary>
    ///  Cancels the effect of BeginUpdate.
    /// </summary>
    public void EndUpdate() => EndUpdate(invalidate: true);

    private void EndUpdate(bool invalidate)
    {
        // NT: the layout deferred since BeginUpdate is computed now.
        if (--_updateCounter == 0)
        {
            NTInvalidateLayout();
        }

        EndUpdateInternal(invalidate);
    }

    /// <summary>
    ///  Ensure that the item is visible, scrolling the view as necessary.
    ///  @index  Index of item to scroll into view
    /// </summary>
    public void EnsureVisible(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Items.Count);

        if (IsHandleCreated)
        {
            NTEnsureVisible(index, partialOk: false);
        }
    }

    public ListViewItem? FindItemWithText(string text) => Items.Count == 0
        ? null
        : FindItemWithText(text, includeSubItemsInSearch: true, startIndex: 0, isPrefixSearch: true);

    public ListViewItem? FindItemWithText(string text, bool includeSubItemsInSearch, int startIndex) =>
        FindItemWithText(text, includeSubItemsInSearch, startIndex, isPrefixSearch: true);

    public ListViewItem? FindItemWithText(string text, bool includeSubItemsInSearch, int startIndex, bool isPrefixSearch)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(startIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(startIndex, Items.Count);

        return FindItem(true, text, isPrefixSearch, new Point(0, 0), SearchDirectionHint.Down, startIndex, includeSubItemsInSearch);
    }

    public ListViewItem? FindNearestItem(SearchDirectionHint dir, Point point)
    {
        return FindNearestItem(dir, point.X, point.Y);
    }

    public ListViewItem? FindNearestItem(SearchDirectionHint searchDirection, int x, int y)
    {
        if (View is not View.SmallIcon and not View.LargeIcon)
        {
            throw new InvalidOperationException(SR.ListViewFindNearestItemWorksOnlyInIconView);
        }

        if (searchDirection is < SearchDirectionHint.Left or > SearchDirectionHint.Down)
        {
            throw new ArgumentOutOfRangeException(nameof(searchDirection), searchDirection, string.Format(SR.InvalidArgument, nameof(searchDirection), searchDirection));
        }

        // the win32 ListView::FindNearestItem does some pretty weird things to determine the nearest item.
        // simply passing the (x,y) coordinates will cause problems when we call FindNearestItem for a point inside an item.
        // so we have to do some special processing when (x,y) falls inside an item;
        ListViewItem? lvi = GetItemAt(x, y);

        if (lvi is not null)
        {
            Rectangle itemBounds = lvi.Bounds;
            // LVM_FINDITEM is a nightmare
            // LVM_FINDITEM will use the top left corner of icon rectangle to determine the closest item
            // What happens if there is no icon for this item? then the top left corner of the icon rectangle
            // falls INSIDE the item label (???)

            Rectangle iconBounds = GetItemRect(lvi.Index, ItemBoundsPortion.Icon);

            switch (searchDirection)
            {
                case SearchDirectionHint.Up:
                    x = Math.Max(itemBounds.Left, iconBounds.Left);
                    y = Math.Max(itemBounds.Top, iconBounds.Top) - 1;
                    break;
                case SearchDirectionHint.Down:
                    x = Math.Max(itemBounds.Left, iconBounds.Left);
                    y = Math.Max(itemBounds.Top, iconBounds.Top) + 1;
                    break;
                case SearchDirectionHint.Left:
                    x = Math.Max(itemBounds.Left, iconBounds.Left) - 1;
                    y = Math.Max(itemBounds.Top, iconBounds.Top);
                    break;
                case SearchDirectionHint.Right:
                    x = Math.Max(itemBounds.Left, iconBounds.Left) + 1;
                    y = Math.Max(itemBounds.Top, iconBounds.Top);
                    break;
                default:
                    Debug.Assert(false, "these are all the search directions");
                    break;
            }
        }

        return FindItem(false, string.Empty, false, new Point(x, y), searchDirection, 0, false);
    }

    private ListViewItem? FindItem(bool isTextSearch, string text, bool isPrefixSearch, Point pt, SearchDirectionHint dir, int startIndex, bool includeSubItemsInSearch)
    {
        if (Items.Count == 0)
        {
            return null;
        }

        if (!IsHandleCreated)
        {
            CreateHandle();
        }

        if (VirtualMode)
        {
            SearchForVirtualItemEventArgs sviEvent = new(isTextSearch, isPrefixSearch, includeSubItemsInSearch, text, pt, dir, startIndex);

            OnSearchForVirtualItem(sviEvent);
            // NOTE: this will cause a RetrieveVirtualItem event w/o a corresponding cache hint event.
            return sviEvent.Index != -1 ? Items[sviEvent.Index] : null;
        }
        else
        {
            {
                int index = isTextSearch ? NTFindText(text, isPrefixSearch, startIndex) : NTFindNearest(pt, dir);
                if (index >= 0)                if (index >= 0)
                {
                    return Items[index];
                }

                if (isTextSearch && includeSubItemsInSearch)
                {
                    // win32 listView control can't search inside sub items
                    for (int i = startIndex; i < Items.Count; i++)
                    {
                        ListViewItem listViewItem = Items[i];
                        for (int j = 0; j < listViewItem.SubItems.Count; j++)
                        {
                            ListViewSubItem listViewSubItem = listViewItem.SubItems[j];
                            // the win32 list view search for items w/ text is case insensitive
                            // do the same for sub items
                            // because we are comparing user defined strings we have to do the slower String search
                            // ie, use String.Compare(string, string, case sensitive, CultureInfo)
                            // instead of new Whidbey String.Equals overload
                            // String.Equals(string, string, StringComparison.OrdinalIgnoreCase
                            if (string.Equals(text, listViewSubItem.Text, StringComparison.OrdinalIgnoreCase))
                            {
                                return listViewItem;
                            }

                            if (isPrefixSearch && CultureInfo.CurrentCulture.CompareInfo.IsPrefix(listViewSubItem.Text, text, CompareOptions.IgnoreCase))
                            {
                                return listViewItem;
                            }
                        }
                    }

                    return null;
                }

                return null;
            }
        }
    }

    private void ForceCheckBoxUpdate()
    {
        // Force ListView to update its checkbox bitmaps.
        if (CheckBoxes && IsHandleCreated)
        {
            Invalidate();

            // Comctl should handle auto-arrange for us, but doesn't.
            if (AutoArrange)
            {
                ArrangeIcons(Alignment);
            }
        }
    }

    // IDs for identifying ListViewItem's
    private int GenerateUniqueID()
    {
        // Okay, if someone adds several billion items to the list and doesn't remove all of them,
        // we can reuse the same ID, but I'm willing to take that risk. We are even tracking IDs
        // on a per-list view basis to reduce the problem.
        int result = _nextID++;
        if (result == -1)
        {
            // leave -1 as a "no such value" ID
            result = 0;
            _nextID = 1;
        }

        return result;
    }

    /// <summary>
    ///  Called by ColumnHeader objects to determine their position
    ///  in the ListView
    /// </summary>
    internal int GetColumnIndex(ColumnHeader ch)
    {
        if (_columnHeaders is null)
        {
            return -1;
        }

        for (int i = 0; i < _columnHeaders.Length; i++)
        {
            if (_columnHeaders[i] == ch)
            {
                return i;
            }
        }

        return -1;
    }

    internal int GetNativeGroupId(ListViewItem item)
    {
        item.UpdateGroupFromName();

        if (item.Group is not null && Groups.Contains(item.Group))
        {
            return item.Group.ID;
        }
        else
        {
            EnsureDefaultGroup();
            return DefaultGroup.ID;
        }
    }

    private void GroupImageListChangedHandle(object? sender, EventArgs e)
    {
        if (VirtualMode || sender is null || sender != _imageListGroup || !IsHandleCreated)
        {
            return;
        }

        foreach (ListViewGroup group in Groups)
        {
            group.TitleImageIndex = group.ImageIndexer.ActualIndex < _imageListGroup.Images.Count
                ? group.ImageIndexer.ActualIndex
                : _imageListGroup.Images.Count - 1;
        }
    }

    private void NotifyAboutGotFocus(ListViewItem listViewItem)
    {
        if (listViewItem is not null)
        {
            // We do not store data about items when the ListView is in virtual mode, so we need to execute
            // the "Hook" method just before displaying the tooltip.
            if (VirtualMode)
            {
                KeyboardToolTipStateMachine.Instance.Hook(listViewItem, KeyboardToolTip);
            }

            KeyboardToolTipStateMachine.Instance.NotifyAboutGotFocus(listViewItem);
        }
    }

    private void NotifyAboutLostFocus(ListViewItem? listViewItem)
    {
        if (listViewItem is not null)
        {
            KeyboardToolTipStateMachine.Instance.NotifyAboutLostFocus(listViewItem);

            // We do not store data about items when the ListView is in virtual mode, so we need to execute
            // the "Unhook" method just after hiding the tooltip.
            if (VirtualMode)
            {
                KeyboardToolTipStateMachine.Instance.Unhook(listViewItem, KeyboardToolTip);
            }
        }
    }

    internal void UpdateColumnHeaderCorrespondingListViewSubItemIndex()
    {
        if (_columnHeaders is null)
        {
            return;
        }

        for (int i = 0; i < _columnHeaders.Length; i++)
        {
            _columnHeaders[i]._correspondingListViewSubItemIndex = i;
        }
    }

    /// <summary>
    ///  Inserts a new ListViewItem into the ListView. The item will be inserted
    ///  either in the correct sorted position, or, if no sorting is set, at the
    ///  position indicated by the index parameter.
    /// </summary>
    private void InsertItems(int displayIndex, ListViewItem[] items, bool checkHosting)
    {
        if (items is null || items.Length == 0)
        {
            return;
        }

        // loop through the items and give them id's so we can identify them later.
        for (int i = 0; i < items.Length; i++)
        {
            ListViewItem item = items[i];

            if (checkHosting && item._listView is not null)
            {
                throw new ArgumentException(string.Format(SR.OnlyOneControl, item.Text), nameof(items));
            }

            if (checkHosting)
            {
                for (int j = 0; j < i; j++)
                {
                    if (items[j] == item)
                    {
                        throw new ArgumentException(string.Format(SR.OnlyOneControl, item.Text), nameof(items));
                    }
                }
            }
        }

        if (displayIndex >= _listViewItems.Count)
        {
            _listViewItems.AddRange(items);
        }
        else
        {
            _listViewItems.InsertRange(displayIndex, items);
        }

        for (int i = 0; i < items.Length; i++)
        {
            ListViewItem item = items[i];
            int itemID = GenerateUniqueID();
            _listItemsTable[itemID] = item;
            _itemCount++;
            item.Host(this, itemID, displayIndex + i);
        }

        NTOnItemsInserted(displayIndex, items.Length);

        // Update sorted order (NT: lazily, before the order is read; see ApplyUpdateCachedItems).
        if (!VirtualMode && (_sorting != SortOrder.None || _listItemSorter is not null))
        {
            _ntSortPending = true;
        }
    }

    /// <summary>
    ///  Handling special input keys, such as pgup, pgdown, home, end, etc...
    /// </summary>
    protected override bool IsInputKey(Keys keyData)
    {
        if ((keyData & Keys.Alt) == Keys.Alt)
        {
            return false;
        }

        switch (keyData & Keys.KeyCode)
        {
            case Keys.PageUp:
            case Keys.PageDown:
            case Keys.Home:
            case Keys.End:
                return true;
        }

        bool isInputKey = base.IsInputKey(keyData);
        if (isInputKey)
        {
            return true;
        }

        if (_listViewState[LISTVIEWSTATE_inLabelEdit])
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Return:
                case Keys.Escape:
                    return true;
            }
        }

        return false;
    }

    private void LargeImageListRecreateHandle(object? sender, EventArgs e)
    {
        if (!IsHandleCreated)
        {
            return;
        }

        nint handle = (LargeImageList is null) ? 0 : LargeImageList.Handle;
        NTOnImagesChanged();

        ForceCheckBoxUpdate();
    }

    private void LargeImageListChangedHandle(object? sender, EventArgs e)
    {
        if (VirtualMode || sender is null || sender != _imageListLarge || !IsHandleCreated)
        {
            return;
        }

        foreach (ListViewItem item in Items)
        {
            int imageIndex = item.ImageIndexer.ActualIndex < _imageListLarge.Images.Count
                ? item.ImageIndexer.ActualIndex
                : _imageListLarge.Images.Count - 1;
            SetItemImage(item.Index, imageIndex);
        }
    }

    /// <summary>
    ///  Fires the afterLabelEdit event.
    /// </summary>
    protected virtual void OnAfterLabelEdit(LabelEditEventArgs e)
    {
        _onAfterLabelEdit?.Invoke(this, e);
    }

    /// <summary>
    ///  In order for the MouseHover event to fire for each item in a ListView,
    ///  the item the mouse is hovering over is found. Each time a new item is hovered
    ///  over a new event is raised.
    /// </summary>
    protected override void OnMouseHover(EventArgs e)
    {
        // Hover events need to be caught for each node within the TreeView so
        // the appropriate NodeHovered event can be raised.
        ListViewItem? item = null;

        if (Items.Count > 0)
        {
            // APPCOMPAT
            // V1.* users implement virtualization by communicating directly to the native ListView
            // and by passing our virtualization implementation. In that case, the native list view may
            // have an item under the mouse even if our wrapper thinks the item count is 0.
            // And that may cause GetItemAt to throw an out of bounds exception.

            Point pos = Cursor.Position;
            pos = PointToClient(pos);
            item = GetItemAt(pos.X, pos.Y);
        }

        if (item != _prevHoveredItem && item is not null)
        {
            OnItemMouseHover(new ListViewItemMouseHoverEventArgs(item));
            _prevHoveredItem = item;
        }

        if (!_hoveredAlready)
        {
            base.OnMouseHover(e);
            _hoveredAlready = true;
        }
    }

    /// <summary>
    ///  Fires the beforeLabelEdit event.
    /// </summary>
    protected virtual void OnBeforeLabelEdit(LabelEditEventArgs e)
    {
        _onBeforeLabelEdit?.Invoke(this, e);
    }

    protected virtual void OnCacheVirtualItems(CacheVirtualItemsEventArgs e)
    {
        ((CacheVirtualItemsEventHandler?)Events[s_cacheVirtualItemsEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Fires the <see cref="GroupCollapsedStateChanged"/> event.
    /// </summary>
    protected virtual void OnGroupCollapsedStateChanged(ListViewGroupEventArgs e)
    {
        ((EventHandler<ListViewGroupEventArgs>?)Events[s_groupCollapsedStateChangedEvent])?.Invoke(this, e);

        // WinForms-NT (as upstream): screen readers announce the new state of the group.
        if (IsAccessibilityObjectCreated && GroupsEnabled && e.GroupIndex >= 0 && e.GroupIndex < Groups.Count)
        {
            ListViewGroup group = Groups[e.GroupIndex];
            string format = group.CollapsedState == ListViewGroupCollapsedState.Collapsed ? SR.ListViewGroupCollapsedStateName : SR.ListViewGroupExpandedStateName;
            AccessibilityObject.InternalRaiseAutomationNotification(
                Automation.AutomationNotificationKind.Other,
                Automation.AutomationNotificationProcessing.MostRecent,
                string.Format(format, group.Header));
        }
    }

    /// <summary>
    ///  Fires the columnClick event.
    /// </summary>
    protected virtual void OnColumnClick(ColumnClickEventArgs e)
    {
        _onColumnClick?.Invoke(this, e);
    }

    /// <summary>
    ///  Fires the <see cref="GroupTaskLinkClick"/> event.
    /// </summary>
    protected virtual void OnGroupTaskLinkClick(ListViewGroupEventArgs e)
    {
        ((EventHandler<ListViewGroupEventArgs>?)Events[s_groupTaskLinkClickEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Fires the column header rearranged event.
    /// </summary>
    protected virtual void OnColumnReordered(ColumnReorderedEventArgs e)
    {
        ((ColumnReorderedEventHandler?)Events[s_columnReorderedEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Fires the column width changing event.
    /// </summary>
    protected virtual void OnColumnWidthChanged(ColumnWidthChangedEventArgs e)
    {
        ((ColumnWidthChangedEventHandler?)Events[s_columnWidthChangedEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Fires the column width changing event.
    /// </summary>
    protected virtual void OnColumnWidthChanging(ColumnWidthChangingEventArgs e)
    {
        ((ColumnWidthChangingEventHandler?)Events[s_columnWidthChangingEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Fires the DrawColumnHeader event.
    /// </summary>
    protected virtual void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
    {
        ((DrawListViewColumnHeaderEventHandler?)Events[s_drawColumnHeaderEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Fires the DrawItem event.
    /// </summary>
    protected virtual void OnDrawItem(DrawListViewItemEventArgs e)
    {
        ((DrawListViewItemEventHandler?)Events[s_drawItemEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Fires the DrawSubItem event.
    /// </summary>
    protected virtual void OnDrawSubItem(DrawListViewSubItemEventArgs e)
    {
        ((DrawListViewSubItemEventHandler?)Events[s_drawSubItemEvent])?.Invoke(this, e);
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);

        // When the user sets the font on the Form, the layout engine will compute the bounds for the native list view
        // and AFTER that will set the window font on the native list view.
        // That means that when the list view computed its item's position it did so w/ the previous font.
        // The solution is to send LVM_UPDATE to the native list view EVEN if the list view is not in SmallIcon or LargeIcon.
        NTInvalidateLayout();

        // If font changes and we have headers, they need to be explicitly invalidated.
        InvalidateColumnHeaders();
    }

    protected override void OnGotFocus(EventArgs e)
    {
        if (ClearingInnerListOnDispose)
        {
            return;
        }

        base.OnGotFocus(e);

        if (ShowItemToolTips && Items.Count > 0 && (FocusedItem ?? Items[0]) is ListViewItem focusedItem)
        {
            NotifyAboutGotFocus(focusedItem);
        }

        // As upstream: the focused item gets the focus event of screen readers.
        if (IsHandleCreated && IsAccessibilityObjectCreated && FocusedItem is { } focused)
        {
            focused.AccessibilityObject.RaiseAutomationEvent(global::Windows.Win32.UI.Accessibility.UIA_EVENT_ID.UIA_AutomationFocusChangedEventId);
        }
    }

    protected override void OnLostFocus(EventArgs e)
    {
        NotifyAboutLostFocus(FocusedItem);
        base.OnLostFocus(e);
    }

    /// <summary>
    ///  Fires the itemActivate event.
    /// </summary>
    protected virtual void OnItemActivate(EventArgs e)
    {
        _onItemActivate?.Invoke(this, e);
    }

    /// <summary>
    ///  This is the code that actually fires the KeyEventArgs. Don't
    ///  forget to call base.onItemCheck() to ensure that itemCheck vents
    ///  are correctly fired for all other keys.
    /// </summary>
    protected virtual void OnItemCheck(ItemCheckEventArgs ice)
    {
        _onItemCheck?.Invoke(this, ice);
    }

    protected virtual void OnItemChecked(ItemCheckedEventArgs e)
    {
        _onItemChecked?.Invoke(this, e);
    }

    protected virtual void OnItemDrag(ItemDragEventArgs e)
    {
        _onItemDrag?.Invoke(this, e);
    }

    /// <summary>
    ///  Fires the ItemMouseHover event.
    /// </summary>
    protected virtual void OnItemMouseHover(ListViewItemMouseHoverEventArgs e)
    {
        _onItemMouseHover?.Invoke(this, e);
    }

    /// <summary>
    ///  Fires the ItemSelectionChanged event.
    /// </summary>
    protected virtual void OnItemSelectionChanged(ListViewItemSelectionChangedEventArgs e)
    {
        ((ListViewItemSelectionChangedEventHandler?)Events[s_itemSelectionChangedEvent])?.Invoke(this, e);
    }

    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
    }

    protected virtual void OnRetrieveVirtualItem(RetrieveVirtualItemEventArgs e)
    {
        ((RetrieveVirtualItemEventHandler?)Events[s_retrieveVirtualItemEvent])?.Invoke(this, e);
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnRightToLeftLayoutChanged(EventArgs e)
    {
        if (GetAnyDisposingInHierarchy())
        {
            return;
        }

        if (RightToLeft == RightToLeft.Yes)
        {
            RecreateHandleInternal();
        }

        if (Events[s_rightToLeftLayoutChangedEvent] is EventHandler eh)
        {
            eh(this, e);
        }
    }

    /// <summary>
    ///  Fires the search for virtual item event.
    /// </summary>
    protected virtual void OnSearchForVirtualItem(SearchForVirtualItemEventArgs e)
    {
        ((SearchForVirtualItemEventHandler?)Events[s_searchForVirtualItemEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Actually goes and fires the selectedIndexChanged event. Inheriting controls
    ///  should use this to know when the event is fired [this is preferable to
    ///  adding an event handler on yourself for this event]. They should,
    ///  however, remember to call base.onSelectedIndexChanged(e); to ensure the event is
    ///  still fired to external listeners
    /// </summary>
    protected virtual void OnSelectedIndexChanged(EventArgs e)
    {
        ((EventHandler?)Events[s_selectedIndexChangedEvent])?.Invoke(this, e);

        if (SelectedIndices.Count == 0)
        {
            return;
        }

        ListViewItem firstSelectedItem = Items[SelectedIndices[0]];

        // The second condition is necessary to avoid unexpected switch of the Inspect's focus
        // when the user clicks on the ListViewSubItem. This is due to the fact that the "OnSelectedIndexChanged"
        // and "WmMouseDown" methods simultaneously send message about the selected item.
        if (firstSelectedItem.Focused && _selectedItem != firstSelectedItem)
        {
            _selectedItem = firstSelectedItem;
        }
    }

    protected override void OnSystemColorsChanged(EventArgs e)
    {
        base.OnSystemColorsChanged(e);
        Invalidate();
    }

    protected virtual void OnVirtualItemsSelectionRangeChanged(ListViewVirtualItemsSelectionRangeChangedEventArgs e)
    {
        ((ListViewVirtualItemsSelectionRangeChangedEventHandler?)Events[s_virtualItemSelectionRangeChangedEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Forces the redraw of a range of listview items.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public void RedrawItems(int startIndex, int endIndex, bool invalidateOnly)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(startIndex);
        ArgumentOutOfRangeException.ThrowIfNegative(endIndex);

        int maxSize = VirtualMode ? VirtualListSize : Items.Count;
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(startIndex, maxSize);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(endIndex, maxSize);

        if (startIndex > endIndex)
        {
            throw new ArgumentException(SR.ListViewStartIndexCannotBeLargerThanEndIndex);
        }

        if (IsHandleCreated)
        {
            NTRedrawItems(startIndex, endIndex);
            if (!invalidateOnly)
            {
                Update();
            }
        }
    }

    private ColumnHeader GetColumnHeader(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _columnHeaders?.Length ?? 0);

        return _columnHeaders![index];
    }

    // set the display indices of the listview columns
    private void SetDisplayIndices(int[] indices)
    {
        int[] orderedColumns = new int[indices.Length];
        for (int i = 0; i < indices.Length; i++)
        {
            Columns[i].DisplayIndexInternal = indices[i];
            orderedColumns[indices[i]] = i;
        }

        if (IsHandleCreated && !Disposing)
        {
            NTOnColumnOrderChanged();
        }
    }

    /// <summary>
    ///  This is a new internal method added which is used by ListView Item to set
    ///  the check state of the item in the savedCheckedItems collection
    ///  if the ListView Checkboxes is OFF.
    /// </summary>
    internal void UpdateSavedCheckedItems(ListViewItem item, bool addItem)
    {
        if (addItem)
        {
            _savedCheckedItems ??= [];
            _savedCheckedItems.Add(item);
        }
        else if (_savedCheckedItems is not null)
        {
            Debug.Assert(_savedCheckedItems.Contains(item), "somehow we lost track of one item");
            _savedCheckedItems.Remove(item);
        }
    }

    private void SmallImageListRecreateHandle(object? sender, EventArgs e)
    {
        if (!IsHandleCreated)
        {
            return;
        }

        nint handle = (SmallImageList is null) ? 0 : SmallImageList.Handle;
        NTOnImagesChanged();

        ForceCheckBoxUpdate();
    }

    /// <summary>
    ///  Updated the sorted order
    /// </summary>
    public void Sort()
    {
        if (VirtualMode)
        {
            throw new InvalidOperationException(SR.ListViewSortNotAllowedInVirtualListView);
        }

        _ntSortPending = false;
        NTSort();
    }

    private void StateImageListRecreateHandle(object? sender, EventArgs e)
    {
        if (!IsHandleCreated)
        {
            return;
        }

        nint handle = (StateImageList is null) ? 0 : StateImageList.Handle;
        NTOnImagesChanged();
    }

    /// <summary>
    ///  Returns a string representation for this control.
    /// </summary>
    public override string ToString()
    {
        string s = base.ToString();

        if (!VirtualMode)
        {
            s += $", Items.Count: {_listViewItems.Count}";
            if (_listViewItems.Count > 0)
            {
                string z = _listViewItems[0].ToString();
                ReadOnlySpan<char> txt = (z.Length > 40) ? z.AsSpan(0, 40) : z;
                s += $", Items[0]: {txt}";
            }
        }
        else if (Items is not null)
        {
            s += $", Items.Count: {Items.Count}";
            if (Items.Count > 0 && !VirtualMode)
            {
                string z = (Items[0] is null) ? "null" : Items[0].ToString();
                ReadOnlySpan<char> txt = (z.Length > 40) ? z.AsSpan(0, 40) : z;
                s += $", Items[0]: {txt}";
            }
        }

        return s;
    }

    private void UpdateColumnWidths(ColumnHeaderAutoResizeStyle headerAutoResize)
    {
        if (_columnHeaders is not null)
        {
            for (int i = 0; i < _columnHeaders.Length; i++)
            {
                SetColumnWidth(i, headerAutoResize);
            }
        }
    }

    private void Unhook()
    {
        foreach (ListViewItem listViewItem in Items)
        {
            KeyboardToolTipStateMachine.Instance.Unhook(listViewItem, KeyboardToolTip);
        }
    }

}
