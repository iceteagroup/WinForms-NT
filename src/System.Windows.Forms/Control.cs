// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.ComponentModel;
using System.ComponentModel.Design;
using System.ComponentModel.Design.Serialization;
using System.Drawing;
using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows.Forms.Layout;
using Encoding = System.Text.Encoding;

namespace System.Windows.Forms;

/// <summary>
///  Defines the base class for controls, which are components with visual representation.
/// </summary>
/// <remarks>
///  <para>
///   Do not add instance variables to Control unless absolutely necessary. Every control on a form has the overhead of
///   all of these variables.
///  </para>
/// </remarks>
[DefaultProperty(nameof(Text))]
[DefaultEvent(nameof(Click))]
[Designer($"System.Windows.Forms.Design.ControlDesigner, {Assemblies.SystemDesign}")]
[DesignerSerializer(
    $"System.Windows.Forms.Design.ControlCodeDomSerializer, {Assemblies.SystemDesign}",
    $"System.ComponentModel.Design.Serialization.CodeDomSerializer, {Assemblies.SystemDesign}")]
[ToolboxItemFilter("System.Windows.Forms")]
[ToolboxItem(false)]
public partial class Control :
    Component,
    ISupportOleDropSource,
    IDropTarget,
    ISynchronizeInvoke,
    IWin32Window,
    IArrangedElement,
    IBindableComponent
{
#if DEBUG
    private static readonly BooleanSwitch s_bufferPinkRect = new(
        "BufferPinkRect",
        "Renders a pink rectangle with painting double buffered controls");
    private static readonly BooleanSwitch s_bufferDisabled = new(
        "BufferDisabled",
        "Makes double buffered controls non-double buffered");
#endif

    // Feature switch, when set to false, design time features of controls are not supported in trimmed applications.
    [FeatureSwitchDefinition("System.Windows.Forms.Control.AreDesignTimeFeaturesSupported")]
#pragma warning disable IDE0075 // Simplify conditional expression - the simpler expression is hard to read
    internal static bool AreDesignTimeFeaturesSupported { get; } =
        AppContext.TryGetSwitch("System.Windows.Forms.Control.AreDesignTimeFeaturesSupported", out bool isEnabled)
            ? isEnabled
            : true;

    // Feature switch, when set to true, used for trimming to access ComponentModel in a trim safe manner
    [FeatureSwitchDefinition("System.Windows.Forms.Control.UseComponentModelRegisteredTypes")]
    internal static bool UseComponentModelRegisteredTypes { get; } =
        AppContext.TryGetSwitch("System.Windows.Forms.Control.UseComponentModelRegisteredTypes", out bool isEnabled)
            ? isEnabled
            : false;
#pragma warning restore IDE0075

    private static readonly object s_autoSizeChangedEvent = new();
    private static readonly object s_keyDownEvent = new();
    private static readonly object s_keyPressEvent = new();
    private static readonly object s_keyUpEvent = new();
    private static readonly object s_mouseDownEvent = new();
    private static readonly object s_mouseEnterEvent = new();
    private static readonly object s_mouseLeaveEvent = new();
    private static readonly object s_dpiChangedBeforeParentEvent = new();
    private static readonly object s_dpiChangedAfterParentEvent = new();
    private static readonly object s_mouseHoverEvent = new();
    private static readonly object s_mouseMoveEvent = new();
    private static readonly object s_mouseUpEvent = new();
    private static readonly object s_mouseWheelEvent = new();
    private static readonly object s_clickEvent = new();
    private static readonly object s_clientSizeEvent = new();
    private static readonly object s_doubleClickEvent = new();
    private static readonly object s_mouseClickEvent = new();
    private static readonly object s_mouseDoubleClickEvent = new();
    private static readonly object s_mouseCaptureChangedEvent = new();
    private static readonly object s_moveEvent = new();
    private static readonly object s_resizeEvent = new();
    private static readonly object s_layoutEvent = new();
    private static readonly object s_gotFocusEvent = new();
    private static readonly object s_lostFocusEvent = new();
    private static readonly object s_enterEvent = new();
    private static readonly object s_leaveEvent = new();
    private static readonly object s_handleCreatedEvent = new();
    private static readonly object s_handleDestroyedEvent = new();
    private static readonly object s_controlAddedEvent = new();
    private static readonly object s_controlRemovedEvent = new();
    private static readonly object s_changeUICuesEvent = new();
    private static readonly object s_systemColorsChangedEvent = new();
    private static readonly object s_validatingEvent = new();
    private static readonly object s_validatedEvent = new();
    private static readonly object s_styleChangedEvent = new();
    private static readonly object s_imeModeChangedEvent = new();
    private static readonly object s_helpRequestedEvent = new();
    private static readonly object s_paintEvent = new();
    private static readonly object s_invalidatedEvent = new();
    private static readonly object s_queryContinueDragEvent = new();
    private static readonly object s_giveFeedbackEvent = new();
    private static readonly object s_dragEnterEvent = new();
    private static readonly object s_dragLeaveEvent = new();
    private static readonly object s_dragOverEvent = new();
    private static readonly object s_dragDropEvent = new();
    private static readonly object s_queryAccessibilityHelpEvent = new();
    private static readonly object s_backgroundImageEvent = new();
    private static readonly object s_backgroundImageLayoutEvent = new();
    private static readonly object s_bindingContextEvent = new();
    private static readonly object s_backColorEvent = new();
    private static readonly object s_parentEvent = new();
    private static readonly object s_visibleEvent = new();
    private static readonly object s_textEvent = new();
    private static readonly object s_tabStopEvent = new();
    private static readonly object s_tabIndexEvent = new();
    private static readonly object s_sizeEvent = new();
    private static readonly object s_rightToLeftEvent = new();
    private static readonly object s_locationEvent = new();
    private static readonly object s_foreColorEvent = new();
    private static readonly object s_fontEvent = new();
    private static readonly object s_enabledEvent = new();
    private static readonly object s_dockEvent = new();
    private static readonly object s_cursorEvent = new();
    private static readonly object s_contextMenuStripEvent = new();
    private static readonly object s_causesValidationEvent = new();
    private static readonly object s_regionChangedEvent = new();
    private static readonly object s_marginChangedEvent = new();
    // This needs to be internal for derived controls to access it.
    private protected static readonly object s_paddingChangedEvent = new();
    private static readonly object s_previewKeyDownEvent = new();
    private static readonly object s_dataContextEvent = new();
    private static readonly object s_visualStylesModeChangedEvent = new();

    [ThreadStatic]
    private static bool t_inCrossThreadSafeCall;

    [ThreadStatic]
    internal static HelpInfo? t_currentHelpInfo;

    internal const string DarkModeIdentifier = "DarkMode";
    internal const string ExplorerThemeIdentifier = "Explorer";
    internal const string ItemsViewThemeIdentifier = "ItemsView";
    internal const string ComboBoxButtonThemeIdentifier = "CFD";
    internal const string BannerContainerThemeIdentifier = "FileExplorerBannerContainer";
    internal const string ComboboxClassIdentifier = "COMBOBOX";

    private const short PaintLayerBackground = 1;
    private const short PaintLayerForeground = 2;

    private const byte RequiredScalingEnabledMask = 0x10;
    private const byte RequiredScalingMask = 0x0F;

    private const byte HighOrderBitMask = 0x80;

    private static Font? s_defaultFont;

    internal ControlCollection? ChildControls { get; private set; }

    // Property store keys for properties. The property store allocates most efficiently
    // in groups of four, so we try to lump properties in groups of four based on how
    // likely they are going to be used in a group.
    private static readonly int s_namePropertyProperty = PropertyStore.CreateKey();
    private static readonly int s_backBrushProperty = PropertyStore.CreateKey();
    private static readonly int s_fontHeightProperty = PropertyStore.CreateKey();
    private static readonly int s_currentAmbientFontProperty = PropertyStore.CreateKey();

    private static readonly int s_backColorProperty = PropertyStore.CreateKey();
    private static readonly int s_foreColorProperty = PropertyStore.CreateKey();
    private static readonly int s_fontProperty = PropertyStore.CreateKey();

    private static readonly int s_backgroundImageProperty = PropertyStore.CreateKey();
    private static readonly int s_fontHandleWrapperProperty = PropertyStore.CreateKey();
    private static readonly int s_userDataProperty = PropertyStore.CreateKey();

    private static readonly int s_cursorProperty = PropertyStore.CreateKey();
    private static readonly int s_regionProperty = PropertyStore.CreateKey();
    private static readonly int s_rightToLeftProperty = PropertyStore.CreateKey();

    private static readonly int s_bindingsProperty = PropertyStore.CreateKey();
    private static readonly int s_bindingManagerProperty = PropertyStore.CreateKey();
    private static readonly int s_accessibleDefaultActionProperty = PropertyStore.CreateKey();
    private static readonly int s_accessibleDescriptionProperty = PropertyStore.CreateKey();

    private static readonly int s_accessibilityProperty = PropertyStore.CreateKey();
    private static readonly int s_ncAccessibilityProperty = PropertyStore.CreateKey();
    private static readonly int s_accessibleNameProperty = PropertyStore.CreateKey();
    private static readonly int s_accessibleRoleProperty = PropertyStore.CreateKey();

    private static readonly int s_activeXImplProperty = PropertyStore.CreateKey();
    private static readonly int s_controlVersionInfoProperty = PropertyStore.CreateKey();
    private static readonly int s_backgroundImageLayoutProperty = PropertyStore.CreateKey();

    private static readonly int s_contextMenuStripProperty = PropertyStore.CreateKey();
    private static readonly int s_autoScrollOffsetProperty = PropertyStore.CreateKey();
    private static readonly int s_useCompatibleTextRenderingProperty = PropertyStore.CreateKey();

    private static readonly int s_imeWmCharsToIgnoreProperty = PropertyStore.CreateKey();
    private static readonly int s_imeModeProperty = PropertyStore.CreateKey();
    private static readonly int s_disableImeModeChangedCountProperty = PropertyStore.CreateKey();
    private static readonly int s_lastCanEnableImeProperty = PropertyStore.CreateKey();

    private static readonly int s_cacheTextCountProperty = PropertyStore.CreateKey();
    private static readonly int s_cacheTextFieldProperty = PropertyStore.CreateKey();
    private static readonly int s_ambientPropertiesServiceProperty = PropertyStore.CreateKey();
    private static readonly int s_dataContextProperty = PropertyStore.CreateKey();
    private static readonly int s_visualStylesModeProperty = PropertyStore.CreateKey();
    private static readonly int s_visualStylesModeChangeVersionProperty = PropertyStore.CreateKey();

    private static readonly int s_deviceDpiInternal = PropertyStore.CreateKey();
    private static readonly int s_originalDeviceDpiInternal = PropertyStore.CreateKey();
#if NET11_0_OR_GREATER
    private static readonly int s_recursiveInvalidateAfterSuspendPaintingProperty = PropertyStore.CreateKey();
    private static readonly int s_suspendPaintingCountProperty = PropertyStore.CreateKey();
#endif
    private static readonly int s_updateCountProperty = PropertyStore.CreateKey();

    // This switch determines the default text rendering engine to use by some controls that support switching rendering engine.
    // CheckedListBox, PropertyGrid, GroupBox, Label and LinkLabel, and ButtonBase controls.
    // True means use GDI+, false means use GDI (TextRenderer).
    internal static bool UseCompatibleTextRenderingDefault { get; set; } = true;

    private Control? _parent;
    private WeakReference<Control>? _reflectParent;
    private int _x;
    private int _y;
    private int _width;
    private int _height;
    private int _clientWidth;
    private int _clientHeight;
    private States _state;
    private ExtendedStates _extendedState;

    /// <summary>
    ///  User supplied control style
    /// </summary>
    private ControlStyles _controlStyle;
    private int _tabIndex;
    // See ControlStyles.CacheText for usage notes
    private string? _text;
    // bits 0-4: BoundsSpecified stored in RequiredScaling property. Bit 5: RequiredScalingEnabled property.
    private byte _requiredScaling;
    private LayoutEventArgs? _cachedLayoutEventArgs;

    // Stores scaled font from Dpi changed values. This is required to distinguish the Font change from
    // Dpi changed events and explicit Font change/assignment.
    private Font? _scaledControlFont;

    // ContainerControls like 'PropertyGrid' scale their children when they resize.
    // no explicit scaling of children required in such cases. They have specific logic.
    internal bool _doNotScaleChildren;

    // Contains a collection of calculated fonts for various Dpi values of the control in the PerMonV2 mode.
    private Dictionary<int, Font>? _dpiFonts;

    // Flag to signify whether any child controls necessitate the calculation of AnchorsInfo,
    // particularly in cases involving nested containers.
    internal bool _childControlsNeedAnchorLayout;

    // Inform whether the AnchorsInfo needs to be reevaluated,
    // especially when the control's bounds have been altered explicitly.
    internal bool _forceAnchorCalculations;

    internal byte LayoutSuspendCount { get; private set; }

    /// <summary>
    ///  Initializes a new instance of the <see cref="Control"/> class.
    /// </summary>
    public Control() : this(true)
    {
    }

    internal Control(bool autoInstallSyncContext) : base()
    {
        Properties = new PropertyStore();

        // Initialize Dpi to the value on the primary screen, we will have the correct
        // value when the Handle is created. We use the static infra to ensure that the DPI is set
        // correctly in the PropertyStore, and that it is not set to 0.
        // So, this is available before any Constructor of any inheriting control runs.
        Properties.AddValue(
            s_deviceDpiInternal,
            ScaleHelper.InitialSystemDpi);

        RequiredScalingEnabled = true;
        RequiredScaling = BoundsSpecified.All;
        _tabIndex = -1;

        _state = States.Visible | States.Enabled | States.TabStop | States.CausesValidation;
        _extendedState = ExtendedStates.InterestedInUserPreferenceChanged;

        SetStyle(
            ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.StandardClick
                | ControlStyles.StandardDoubleClick
                | ControlStyles.UseTextForAccessibility
                | ControlStyles.Selectable,
            true);

        // Allows inheriting controls to initialize their control-specific state, as well as
        // perform DPI-depending initialization of fields before the constructor code of the
        // respective (inheriting) control has a chance to run.
        // At this point, the control is not yet created, but every necessary state as well as
        // the base class properties are in place, because they have been initialized by the
        // static ctor of Control, which is called before all other instance constructors.
        InitializeControl();

        // We baked the "default default" margin and min size into CommonProperties
        // so that in the common case the PropertyStore would be empty. If, however,
        // someone overrides these Default* methods, we need to write the default
        // value into the PropertyStore in the ctor.

        // Changing the order of property accesses here can break existing code as these are all virtual properties.
        // Try to keep observable state for Control unchanged in this constructor to avoid nasty subtle bugs.
        if (DefaultMargin != CommonProperties.DefaultMargin)
        {
            Margin = DefaultMargin;
        }

        if (DefaultMinimumSize != CommonProperties.DefaultMinimumSize)
        {
            MinimumSize = DefaultMinimumSize;
        }

        if (DefaultMaximumSize != CommonProperties.DefaultMaximumSize)
        {
            MaximumSize = DefaultMaximumSize;
        }

        // Compute our default size.
        Size defaultSize = DefaultSize;
        _width = defaultSize.Width;
        _height = defaultSize.Height;

        // DefaultSize may have hit GetPreferredSize causing a PreferredSize to be cached. The
        // PreferredSize may change as a result of the current size. Since a  SetBoundsCore did
        // not happen, so we need to clear the preferredSize cache manually.
        CommonProperties.xClearPreferredSizeCache(this);

        if (_width != 0 && _height != 0)
        {
            Padding nc = NTNonClientPadding;
            _clientWidth = Math.Max(0, _width - nc.Horizontal);
            _clientHeight = Math.Max(0, _height - nc.Vertical);
        }

        // Set up for async operations on this thread.
        if (autoInstallSyncContext)
        {
            WindowsFormsSynchronizationContext.InstallIfNeeded();
        }
    }

    /// <summary>
    ///  Initializes a new instance of the <see cref="Control"/> class.
    /// </summary>
    public Control(string? text) : this(null, text)
    {
    }

    /// <summary>
    ///  Initializes a new instance of the <see cref="Control"/> class.
    /// </summary>
    public Control(string? text, int left, int top, int width, int height)
        : this(null, text, left, top, width, height)
    {
    }

    /// <summary>
    ///  Initializes a new instance of the <see cref="Control"/> class.
    /// </summary>
    public Control(Control? parent, string? text) : this()
    {
        Parent = parent;
        Text = text;
    }

    /// <summary>
    ///  Initializes a new instance of the <see cref="Control"/> class.
    /// </summary>
    public Control(Control? parent, string? text, int left, int top, int width, int height) : this(parent, text)
    {
        Location = new Point(left, top);
        Size = new Size(width, height);
    }

    /// <summary>
    ///  Giving an internally derived control a chance to initialize its state before the
    ///  constructor code runs. If the control needs to access the initial or former
    ///  DeviceDPI, it can safely access the internal properties <see cref="DeviceDpiInternal"/>
    ///  and <see cref="OriginalDeviceDpiInternal"/> to retrieve the DPI value. This method
    ///  replaces the original internal method <c>InitializeConstantsForInitialDpi</c>.
    /// </summary>
    private protected virtual void InitializeControl()
    {
        // If you need to provide changed initial DPI values for a derived control,
        // make sure you set them NOT in the constructor, but provide them here via
        // the internal properties DeviceDpiInternal and OriginalDeviceDpi.
    }

    internal int DeviceDpiInternal
    {
        get
        {
            return Properties.GetValueOrDefault(
                s_deviceDpiInternal,
                ScaleHelper.InitialSystemDpi);
        }

        set
        {
            if (value != DeviceDpiInternal)
            {
                Properties.AddOrRemoveValue(
                    s_deviceDpiInternal,
                    value,
                    ScaleHelper.InitialSystemDpi);
            }
        }
    }

    internal int OriginalDeviceDpiInternal
    {
        get
        {
            return Properties.GetValueOrDefault(
                s_originalDeviceDpiInternal,
                DeviceDpiInternal);
        }

        set
        {
            if (value != OriginalDeviceDpiInternal)
            {
                Properties.AddOrRemoveValue(
                    s_originalDeviceDpiInternal,
                    value,
                    DeviceDpiInternal);
            }
        }
    }

    /// <summary>
    ///  Caches whether the youngest control in the inheritance hierarchy has requested
    ///  participation in automatic dark mode theming based on its <see cref="ControlStyles"/> settings.
    /// </summary>
    /// <remarks>
    ///  <para>
    ///   This property acts as a cache for the dark mode theming request state due to the architectural pattern
    ///   of Control inheritance in WinForms. The constructor of <see cref="Control"/> calls <see cref="CreateParams"/>,
    ///   which means that <see cref="CreateParams"/> in derived controls is invoked before their respective constructors run.
    ///  </para>
    ///  <para>
    ///   As a result, if a control indicates its intent to participate in dark mode theming by setting
    ///   <see cref="ControlStyles.ApplyThemingImplicitly"/>, we need to cache this state in this internal property
    ///   rather than relying on the setting it does in its constructor. This is necessary because theming decisions
    ///   and related logic may be triggered during the base <see cref="Control"/> construction process, before the
    ///   derived control's constructor has a chance to execute.
    ///  </para>
    ///  <para>
    ///   Furthermore, since base classes (such as <c>TextBoxBase</c> or <c>ButtonBase</c>) may request dark mode
    ///   theming, but a more derived control might opt out, this <see cref="DarkModeRequestState"/> property serves
    ///   as the definitive source of truth for a particular control's dark mode participation. It ensures that the
    ///   most derived control's preference is respected, regardless of what its ancestors may have set.
    ///  </para>
    /// </remarks>
    internal bool? DarkModeRequestState { get; set; }

    /// <summary>
    ///  The Accessibility Object for this Control
    /// </summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlAccessibilityObjectDescr))]
    public AccessibleObject AccessibilityObject
    {
        get
        {
            if (!Properties.TryGetValue(s_accessibilityProperty, out AccessibleObject? accessibleObject))
            {
                accessibleObject = CreateAccessibilityInstance().OrThrowIfNull();
                Properties.AddValue(s_accessibilityProperty, accessibleObject);
            }

            Debug.Assert(accessibleObject is not null, "Failed to create accessibility object");
            return accessibleObject;
        }
    }

    /// <summary>
    ///  Returns a specific AccessibleObject associated w/ the objectID
    /// </summary>
    protected virtual AccessibleObject? GetAccessibilityObjectById(int objectId) =>
        null;

    /// <summary>
    ///  The default action description of the control.
    /// </summary>
    [SRCategory(nameof(SR.CatAccessibility))]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlAccessibleDefaultActionDescr))]
    public string? AccessibleDefaultActionDescription
    {
        get => Properties.GetValueOrDefault<string>(s_accessibleDefaultActionProperty);
        set => Properties.AddOrRemoveValue(s_accessibleDefaultActionProperty, value);
    }

    /// <summary>
    ///  The accessible description of the control.
    /// </summary>
    [SRCategory(nameof(SR.CatAccessibility))]
    [DefaultValue(null)]
    [Localizable(true)]
    [SRDescription(nameof(SR.ControlAccessibleDescriptionDescr))]
    public string? AccessibleDescription
    {
        get => Properties.GetValueOrDefault<string>(s_accessibleDescriptionProperty);
        set => Properties.AddOrRemoveValue(s_accessibleDescriptionProperty, value);
    }

    /// <summary>
    ///  The accessible name of the control.
    /// </summary>
    [SRCategory(nameof(SR.CatAccessibility))]
    [DefaultValue(null)]
    [Localizable(true)]
    [SRDescription(nameof(SR.ControlAccessibleNameDescr))]
    public string? AccessibleName
    {
        get => Properties.GetValueOrDefault<string>(s_accessibleNameProperty);
        set => Properties.AddOrRemoveValue(s_accessibleNameProperty, value);
    }

    /// <summary>
    ///  The accessible role of the control.
    /// </summary>
    [SRCategory(nameof(SR.CatAccessibility))]
    [DefaultValue(AccessibleRole.Default)]
    [SRDescription(nameof(SR.ControlAccessibleRoleDescr))]
    public AccessibleRole AccessibleRole
    {
        get => Properties.GetValueOrDefault(s_accessibleRoleProperty, AccessibleRole.Default);
        set
        {
            SourceGenerated.EnumValidator.Validate(value);
            Properties.AddOrRemoveValue(s_accessibleRoleProperty, value, defaultValue: AccessibleRole.Default);
        }
    }

    /// <summary>
    ///  The AllowDrop property. If AllowDrop is set to <see langword="true"/> then
    ///  this control will allow drag and drop operations and events to be used.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.ControlAllowDropDescr))]
    public virtual bool AllowDrop
    {
        get => GetState(States.AllowDrop);
        set
        {
            if (GetState(States.AllowDrop) == value)
            {
                return;
            }

            SetState(States.AllowDrop, value);

            if (!IsHandleCreated)
            {
                return;
            }

            try
            {
                SetAcceptDrops(value);
            }
            catch
            {
                // If there is an error, back out the AllowDrop state.
                SetState(States.AllowDrop, !value);
                throw;
            }
        }
    }

    // Queries the Site for AmbientProperties. May return null.
    // Do not confuse with inheritedProperties -- the service is turned to
    // after we've exhausted inheritedProperties.
    private AmbientProperties? AmbientPropertiesService
    {
        get
        {
            if (Properties.TryGetValueOrNull(s_ambientPropertiesServiceProperty, out AmbientProperties? ambientProperties))
            {
                return ambientProperties;
            }

            ambientProperties = Site is not null ? Site.GetService<AmbientProperties>() : GetService<AmbientProperties>();

            if (ambientProperties is not null)
            {
                Properties.AddValue(s_ambientPropertiesServiceProperty, ambientProperties);
            }

            return ambientProperties;
        }
    }

    /// <summary>
    ///  The current value of the anchor property. The anchor property determines which edges of the control are
    ///  anchored to the container's edges.
    /// </summary>
    [SRCategory(nameof(SR.CatLayout))]
    [Localizable(true)]
    [DefaultValue(CommonProperties.DefaultAnchor)]
    [SRDescription(nameof(SR.ControlAnchorDescr))]
    [RefreshProperties(RefreshProperties.Repaint)]
    public virtual AnchorStyles Anchor
    {
        get => DefaultLayout.GetAnchor(this);
        set => DefaultLayout.SetAnchor(this, value);
    }

    [SRCategory(nameof(SR.CatLayout))]
    [RefreshProperties(RefreshProperties.All)]
    [Localizable(true)]
    [DefaultValue(CommonProperties.DefaultAutoSize)]
    [SRDescription(nameof(SR.ControlAutoSizeDescr))]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public virtual bool AutoSize
    {
        get => CommonProperties.GetAutoSize(this);
        set
        {
            if (value == AutoSize)
            {
                return;
            }

            CommonProperties.SetAutoSize(this, value);
            if (ParentInternal is { } parent)
            {
                // DefaultLayout does not keep anchor information until it needs to. When
                // AutoSize became a common property, we could no longer blindly call into
                // DefaultLayout, so now we do a special InitLayout just for DefaultLayout.
                if (value && parent.LayoutEngine == DefaultLayout.Instance)
                {
                    parent.LayoutEngine.InitLayout(this, BoundsSpecified.Size);
                }

                LayoutTransaction.DoLayout(parent, this, PropertyNames.AutoSize);
            }

            OnAutoSizeChanged(EventArgs.Empty);
        }
    }

    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.ControlOnAutoSizeChangedDescr))]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public event EventHandler? AutoSizeChanged
    {
        add => Events.AddHandler(s_autoSizeChangedEvent, value);
        remove => Events.RemoveHandler(s_autoSizeChangedEvent, value);
    }

    /// <summary>
    ///  Controls the location of where this control is scrolled to in ScrollableControl.ScrollControlIntoView.
    ///  Default is the upper left hand corner of the control.
    /// </summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DefaultValue(typeof(Point), "0, 0")]
    public virtual Point AutoScrollOffset
    {
        get => Properties.GetValueOrDefault(s_autoScrollOffsetProperty, Point.Empty);
        set => Properties.AddOrRemoveValue(s_autoScrollOffsetProperty, value, defaultValue: Point.Empty);
    }

    protected void SetAutoSizeMode(AutoSizeMode mode) => CommonProperties.SetAutoSizeMode(this, mode);

    protected AutoSizeMode GetAutoSizeMode() => CommonProperties.GetAutoSizeMode(this);

    // Public because this is interesting for ControlDesigners.
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public virtual LayoutEngine LayoutEngine => DefaultLayout.Instance;

    /// <summary>
    ///  Gets or sets the data context for the purpose of data binding.
    ///  This is an ambient property.
    /// </summary>
    /// <remarks>
    ///  <para>
    ///   Data context is a concept that allows elements to inherit information from their parent elements
    ///   about the data source that is used for binding. It's the duty of deriving controls which inherit from
    ///   this class to handle the provided data source accordingly. For example, UserControls, which use
    ///   <see cref="BindingSource"/> components for data binding scenarios could either handle the
    ///   <see cref="DataContextChanged"/> event or override <see cref="OnDataContextChanged(EventArgs)"/> to provide
    ///   the relevant data from the data context to a BindingSource component's <see cref="BindingSource.DataSource"/>.
    ///  </para>
    /// </remarks>
    [SRCategory(nameof(SR.CatData))]
    [Browsable(false)]
    [Bindable(true)]
    // Note: unlike Font/Cursor (which use [AmbientValue(null)]) or RightToLeft (which uses
    // [AmbientValue(RightToLeft.Inherit)]), DataContext intentionally has NO [AmbientValue].
    // [AmbientValue] only matters for the designer's CodeDOM serializer: when it is forced to emit an
    // otherwise-ambient property (inherited/"difference" forms, member relationships, absolute
    // serialization), it writes the AmbientValue as the "reset to ambient" sentinel. That only works
    // when the setter treats that sentinel as "clear the local override." Font does (its setter uses
    // AddOrRemoveValue, so Font = null re-inherits); RightToLeft does (the getter resolves Inherit to
    // the parent). DataContext's setter instead stores an explicit null when the parent value differs
    // (see below), so null would SUPPRESS inheritance rather than restore it - making [AmbientValue(null)]
    // a leaky, incorrect sentinel. Combined with this property being [Browsable(false)], runtime-oriented,
    // and typically holding a non-CodeDOM-serializable object, the forced-serialization "bake-in" is a
    // non-issue, so we deliberately leave it off rather than introduce a setter behavior change.
    public virtual object? DataContext
    {
        get => Properties.TryGetValue(s_dataContextProperty, out object? value)
            ? value
            : ParentInternal?.DataContext;
        set
        {
            if (Equals(value, DataContext))
            {
                return;
            }

            // When DataContext was different than its parent before, but now it is about to become the same,
            // we're removing it altogether, so it can inherit the value from its parent.
            if (Properties.ContainsKey(s_dataContextProperty) && Equals(ParentInternal?.DataContext, value))
            {
                Properties.RemoveValue(s_dataContextProperty);
                OnDataContextChanged(EventArgs.Empty);
                return;
            }

            Properties.AddValue(s_dataContextProperty, value);
            OnDataContextChanged(EventArgs.Empty);
        }
    }

    private bool ShouldSerializeDataContext()
        => Properties.ContainsKey(s_dataContextProperty);

    private void ResetDataContext()
        => Properties.RemoveValue(s_dataContextProperty);

    public virtual partial VisualStylesMode VisualStylesMode
    {
        get => Properties.GetValueOrDefault(
            s_visualStylesModeProperty,
            VisualStylesMode.Inherit);
        set
        {
            // Can't use the source generated enum validator here, since it cannot deal with the
            // non-contiguous Inherit (-1) and Latest (short.MaxValue) members.
            _ = value switch
            {
                VisualStylesMode.Inherit => value,
                VisualStylesMode.Classic => value,
                VisualStylesMode.Disabled => value,
                VisualStylesMode.Net11 => value,
                VisualStylesMode.Latest => value,
                _ => throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(VisualStylesMode))
            };

            VisualStylesMode oldEffectiveValue = EffectiveVisualStylesMode;

            if (value == VisualStylesMode.Inherit)
            {
                Properties.RemoveValue(s_visualStylesModeProperty);
            }
            else
            {
                Properties.AddValue(s_visualStylesModeProperty, value);
            }

            if (oldEffectiveValue != EffectiveVisualStylesMode)
            {
                RaiseVisualStylesModeChanged(oldEffectiveValue, EffectiveVisualStylesMode);
            }
        }
    }

    private bool ShouldSerializeVisualStylesMode()
        => Properties.TryGetValue(
            s_visualStylesModeProperty,
            out VisualStylesMode value)
            && value != VisualStylesMode.Inherit;

    private void ResetVisualStylesMode()
        => VisualStylesMode = VisualStylesMode.Inherit;

    private VisualStylesMode UncoercedVisualStylesMode
    {
        get
        {
            VisualStylesMode value = VisualStylesMode;

            return value == VisualStylesMode.Inherit
                ? ParentInternal?.UncoercedVisualStylesMode ?? DefaultVisualStylesMode
                : value;
        }
    }

    private VisualStylesMode ResolvedVisualStylesMode
        => GetSupportedVisualStylesMode(
            VisualStylesMode == VisualStylesMode.Inherit
                ? ParentInternal?.ResolvedVisualStylesMode ?? DefaultVisualStylesMode
                : VisualStylesMode);

    /// <summary>
    ///  Coerces a requested visual styles mode to one supported by this control.
    /// </summary>
    private protected virtual VisualStylesMode GetSupportedVisualStylesMode(VisualStylesMode mode)
        => mode;

    /// <summary>
    ///  Gets the renderer-authoritative <see cref="Forms.VisualStylesMode"/> that controls must honor when deciding
    ///  <see cref="CreateParams"/> or paint behavior, after applying the High Contrast and disabled clamps.
    /// </summary>
    /// <value>
    ///  <see cref="VisualStylesMode.Disabled"/> when visual styles are explicitly disabled;
    ///  <see cref="VisualStylesMode.Classic"/> when Windows High Contrast is active (so custom non-client
    ///  painting, which does not honor the High Contrast palette, is bypassed); otherwise the resolved ambient
    ///  <see cref="VisualStylesMode"/>.
    /// </value>
    /// <remarks>
    ///  <para>
    ///   In-box controls <b>MUST</b> read this property, not the raw <see cref="VisualStylesMode"/>, whenever they
    ///   decide their <see cref="CreateParams"/> or paint behavior. The raw <see cref="VisualStylesMode"/> stays
    ///   pure so that before/after comparisons across a High Contrast transition remain meaningful; the High
    ///   Contrast clamp lives here instead. Override <see cref="DefaultVisualStylesMode"/>, rather than this
    ///   property, to customize a control's renderer default.
    ///  </para>
    ///  <para>
    ///   Windows High Contrast can be toggled while the application is running, so this value is <b>not stable</b>
    ///   across such a transition and <b>must not be cached</b>. Affected controls route the changed effective
    ///   value through <see cref="OnSystemVisualSettingsChanged(SystemVisualSettingsChangedEventArgs)"/>.
    ///  </para>
    /// </remarks>
    protected VisualStylesMode EffectiveVisualStylesMode
        => GetEffectiveVisualStylesMode(IsHighContrast);

    private VisualStylesMode GetEffectiveVisualStylesMode(bool highContrast)
    {
        VisualStylesMode mode = ResolvedVisualStylesMode;

        return mode is VisualStylesMode.Disabled
            ? VisualStylesMode.Disabled
            : highContrast
                ? VisualStylesMode.Classic
                : mode;
    }

    /// <summary>
    ///  Gets a value indicating whether the High Contrast renderer clamp is active.
    /// </summary>
    /// <remarks>
    ///  <para>
    ///   This internal seam keeps visual-styles transition tests independent of the operating system setting.
    ///  </para>
    /// </remarks>
    internal virtual bool IsHighContrast
        => SystemVisualSettingsTracker.CurrentSettings.HighContrastEnabled;

    /// <summary>
    ///  Describes the work a control requires when its effective <see cref="VisualStylesMode"/> changes.
    /// </summary>
    protected enum VisualStylesModeChangeImpact
    {
        /// <summary>
        ///  No rendering or layout work is required.
        /// </summary>
        None,

        /// <summary>
        ///  Only client-area repainting is required.
        /// </summary>
        Repaint,

        /// <summary>
        ///  The non-client frame must be refreshed, but layout metrics are unchanged.
        /// </summary>
        NonClientUpdate,

        /// <summary>
        ///  Preferred-size or layout metrics changed and layout must be refreshed.
        /// </summary>
        Metrics,

        /// <summary>
        ///  The change cannot be applied to the existing native handle and requires the handle to be
        ///  recreated (for example, when native-window state such as the client area or a per-handle
        ///  baseline was established for a specific renderer). Preferred-size and layout metrics are
        ///  also refreshed.
        /// </summary>
        Recreate,
    }

    /// <summary>
    ///  Gets the default <see cref="Forms.VisualStylesMode"/> for the control, which is ambient to
    ///  <see cref="Application.DefaultVisualStylesMode"/>.
    /// </summary>
    /// <value>The default visual styles mode for the control.</value>
    /// <remarks>
    ///  <para>
    ///   Derived controls can override this property to pin themselves to a specific renderer version when their
    ///   rendering or layout depends on it, independent of the application-wide default.
    ///  </para>
    /// </remarks>
    protected virtual VisualStylesMode DefaultVisualStylesMode => Application.DefaultVisualStylesMode;

    /// <summary>
    ///  The background color of this control. This is an ambient property and
    ///  will always return a non-null value.
    /// </summary>
    [SRCategory(nameof(SR.CatAppearance))]
    [SRDescription(nameof(SR.ControlBackColorDescr))]
    public virtual Color BackColor
    {
        get
        {
            Color c = RawBackColor; // inheritedProperties.BackColor
            if (!c.IsEmpty)
            {
                return c;
            }

            Control? parent = ParentInternal;
            if (parent is not null && parent.CanAccessProperties)
            {
                // NT: what is on glass is transparent (Glass).
                c = parent.NTPane is { } pane ? pane.InheritedBackColor : parent.BackColor;
                if (IsValidBackColor(c))
                {
                    return c;
                }
            }

            if (IsActiveX)
            {
                c = ActiveXAmbientBackColor;
            }

            if (c.IsEmpty)
            {
                AmbientProperties? ambient = AmbientPropertiesService;
                if (ambient is not null)
                {
                    c = ambient.BackColor;
                }
            }

            return !c.IsEmpty && IsValidBackColor(c) ? c : DefaultBackColor;
        }
        set
        {
            if (!value.Equals(Color.Empty) && !GetStyle(ControlStyles.SupportsTransparentBackColor) && value.A < 255)
            {
                throw new ArgumentException(SR.TransparentBackColorNotAllowed);
            }

            Color previous = BackColor;
            Properties.AddOrRemoveValue(s_backColorProperty, value);
            if (!previous.Equals(BackColor))
            {
                OnBackColorChanged(EventArgs.Empty);
            }
        }
    }

    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.ControlOnBackColorChangedDescr))]
    public event EventHandler? BackColorChanged
    {
        add => Events.AddHandler(s_backColorEvent, value);
        remove => Events.RemoveHandler(s_backColorEvent, value);
    }

    /// <summary>
    ///  The background image of the control.
    /// </summary>
    [SRCategory(nameof(SR.CatAppearance))]
    [DefaultValue(null)]
    [Localizable(true)]
    [SRDescription(nameof(SR.ControlBackgroundImageDescr))]
    public virtual Image? BackgroundImage
    {
        get => Properties.GetValueOrDefault<Image>(s_backgroundImageProperty);
        set
        {
            if (BackgroundImage == value)
            {
                return;
            }

            Properties.AddOrRemoveValue(s_backgroundImageProperty, value);
            OnBackgroundImageChanged(EventArgs.Empty);
        }
    }

    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.ControlOnBackgroundImageChangedDescr))]
    public event EventHandler? BackgroundImageChanged
    {
        add => Events.AddHandler(s_backgroundImageEvent, value);
        remove => Events.RemoveHandler(s_backgroundImageEvent, value);
    }

    /// <summary>
    ///  The BackgroundImageLayout of the control.
    /// </summary>
    [SRCategory(nameof(SR.CatAppearance))]
    [DefaultValue(ImageLayout.Tile)]
    [Localizable(true)]
    [SRDescription(nameof(SR.ControlBackgroundImageLayoutDescr))]
    public virtual ImageLayout BackgroundImageLayout
    {
        get => Properties.GetValueOrDefault(s_backgroundImageLayoutProperty, ImageLayout.Tile);
        set
        {
            if (BackgroundImageLayout == value)
            {
                return;
            }

            SourceGenerated.EnumValidator.Validate(value);

            // Check if the value is either center, stretch or zoom;
            if (value is ImageLayout.Center or ImageLayout.Zoom or ImageLayout.Stretch)
            {
                SetStyle(ControlStyles.ResizeRedraw, true);

                // Only for images that support transparency.
                if (ControlPaint.IsImageTransparent(BackgroundImage))
                {
                    DoubleBuffered = true;
                }
            }

            Properties.AddOrRemoveValue(s_backgroundImageLayoutProperty, value, defaultValue: ImageLayout.Tile);
            OnBackgroundImageLayoutChanged(EventArgs.Empty);
        }
    }

    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.ControlOnBackgroundImageLayoutChangedDescr))]
    public event EventHandler? BackgroundImageLayoutChanged
    {
        add => Events.AddHandler(s_backgroundImageLayoutEvent, value);
        remove => Events.RemoveHandler(s_backgroundImageLayoutEvent, value);
    }

    // Set/reset by ContainerControl.AssignActiveControlInternal
    internal bool BecomingActiveControl
    {
        get => GetExtendedState(ExtendedStates.BecomingActiveControl);
        set
        {
            if (value != BecomingActiveControl)
            {
                NTActivatingControl = value ? this : null;
                SetExtendedState(ExtendedStates.BecomingActiveControl, value);
            }
        }
    }

    private bool ShouldSerializeAccessibleName() => !string.IsNullOrEmpty(AccessibleName);

    [EditorBrowsable(EditorBrowsableState.Never)]
    public void ResetBindings()
    {
        if (!Binding.IsSupported)
        {
            // This gets called with Dispose that needs to be handled, a throwing is not appropriate in this case.
            return;
        }

        Properties.GetValueOrDefault<ControlBindingsCollection>(s_bindingsProperty)?.Clear();
    }

    /// <summary>
    ///  BindingContextInternal provides a mechanism so that controls like SplitContainer that inherit from the
    ///  ContainerControl can bypass the "containerControls" bindingContext property and do what the other simple
    ///  controls do.
    /// </summary>
    internal BindingContext? BindingContextInternal
    {
        get
        {
            // See if we have locally overridden the binding manager.
            if (Properties.TryGetValue(s_bindingManagerProperty, out BindingContext? context))
            {
                return context;
            }

            // Otherwise, see if the parent has one for us.
            Control? parent = ParentInternal;
            if (parent is not null && parent.CanAccessProperties)
            {
                return parent.BindingContext;
            }

            // Otherwise, we have no binding manager available.
            return null;
        }
        set
        {
            BindingContext? oldContext = Properties.AddOrRemoveValue(s_bindingManagerProperty, value);

            if (oldContext != value)
            {
                // The property change will wire up the bindings.
                OnBindingContextChanged(EventArgs.Empty);
            }
        }
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlBindingContextDescr))]
    public virtual BindingContext? BindingContext
    {
        get => BindingContextInternal;
        set => BindingContextInternal = value;
    }

    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.ControlOnBindingContextChangedDescr))]
    public event EventHandler? BindingContextChanged
    {
        add => Events.AddHandler(s_bindingContextEvent, value);
        remove => Events.RemoveHandler(s_bindingContextEvent, value);
    }

    /// <summary>
    ///  The bottom coordinate of this control.
    /// </summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlBottomDescr))]
    [SRCategory(nameof(SR.CatLayout))]
    public int Bottom => _y + _height;

    /// <summary>
    ///  The bounds of this control. This is the window coordinates of the
    ///  control in parent client coordinates.
    /// </summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlBoundsDescr))]
    [SRCategory(nameof(SR.CatLayout))]
    public Rectangle Bounds
    {
        get => new(_x, _y, _width, _height);
        set => SetBounds(value.X, value.Y, value.Width, value.Height, BoundsSpecified.All);
    }

    internal virtual bool CanAccessProperties => true;

    /// <summary>
    ///  Indicates whether the control can receive focus. This
    ///  property is read-only.
    /// </summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRCategory(nameof(SR.CatFocus))]
    [SRDescription(nameof(SR.ControlCanFocusDescr))]
    public bool CanFocus => IsHandleCreated && NTIsVisibleOnScreen && NTCanReceiveMouse;

    /// <summary>
    ///  Determines if events can be fired on the control. If this control is being
    ///  hosted as an ActiveX control, this property will return false if the ActiveX
    ///  control has its events frozen.
    /// </summary>
    protected override bool CanRaiseEvents => !IsActiveX || !ActiveXEventsFrozen;

    /// <summary>
    ///  Indicates whether the control can be selected. This property
    ///  is read-only.
    /// </summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRCategory(nameof(SR.CatFocus))]
    [SRDescription(nameof(SR.ControlCanSelectDescr))]
    public bool CanSelect => CanSelectCore();

    /// <summary>
    ///  Indicates whether entering the control causes validation on the controls requiring validation.
    /// </summary>
    [SRCategory(nameof(SR.CatFocus))]
    [DefaultValue(true)]
    [SRDescription(nameof(SR.ControlCausesValidationDescr))]
    public bool CausesValidation
    {
        get => GetState(States.CausesValidation);
        set
        {
            if (value != CausesValidation)
            {
                SetState(States.CausesValidation, value);
                OnCausesValidationChanged(EventArgs.Empty);
            }
        }
    }

    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.ControlOnCausesValidationChangedDescr))]
    public event EventHandler? CausesValidationChanged
    {
        add => Events.AddHandler(s_causesValidationEvent, value);
        remove => Events.RemoveHandler(s_causesValidationEvent, value);
    }

    /// <summary>
    ///  This is for perf. Turn this property on to temporarily enable text caching. This is good for operations such
    ///  as layout or painting where we don't expect the text to change (we will update the cache if it does). It
    ///  prevents us from sending a ton of messages during layout. See the <see cref="PaintWithErrorHandling(PaintEventArgs, short)"/>
    ///  function.
    /// </summary>
    internal bool CacheTextInternal
    {
        get
        {
            // Check if we're caching text.
            int cacheTextCounter = Properties.GetValueOrDefault<int>(s_cacheTextCountProperty);

            return cacheTextCounter > 0 || GetStyle(ControlStyles.CacheText);
        }
        set
        {
            // If this control always caches text or the handle hasn't been created, just bail.
            if (GetStyle(ControlStyles.CacheText) || !IsHandleCreated)
            {
                return;
            }

            // Otherwise, get the state and update the cache if necessary.
            int cacheTextCounter = Properties.GetValueOrDefault<int>(s_cacheTextCountProperty);

            if (value)
            {
                if (cacheTextCounter == 0)
                {
                    Properties.AddOrRemoveValue(s_cacheTextFieldProperty, _text);
                    _text ??= WindowText;
                }

                cacheTextCounter++;
            }
            else
            {
                cacheTextCounter--;
                if (cacheTextCounter == 0)
                {
                    _text = Properties.GetValueOrDefault<string?>(s_cacheTextFieldProperty);
                }
            }

            Properties.AddOrRemoveValue(s_cacheTextCountProperty, cacheTextCounter);
        }
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [SRDescription(nameof(SR.ControlCheckForIllegalCrossThreadCalls))]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public static bool CheckForIllegalCrossThreadCalls { get; set; } = Debugger.IsAttached;

    /// <summary>
    ///  The size of the clientRect.
    /// </summary>
    [SRCategory(nameof(SR.CatLayout))]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlClientSizeDescr))]
    public Size ClientSize
    {
        get => new(_clientWidth, _clientHeight);
        set => SetClientSizeCore(value.Width, value.Height);
    }

    /// <summary>
    ///  Fired when ClientSize changes.
    /// </summary>
    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.ControlOnClientSizeChangedDescr))]
    public event EventHandler? ClientSizeChanged
    {
        add => Events.AddHandler(s_clientSizeEvent, value);
        remove => Events.RemoveHandler(s_clientSizeEvent, value);
    }

    /// <summary>
    ///  The contextMenuStrip associated with this control. The contextMenuStrip
    ///  will be shown when the user right clicks the mouse on the control.
    ///  Note: if a context menu is also assigned, it will take precedence over this property.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(null)]
    [SRDescription(nameof(SR.ControlContextMenuDescr))]
    public virtual ContextMenuStrip? ContextMenuStrip
    {
        get => Properties.GetValueOrDefault<ContextMenuStrip>(s_contextMenuStripProperty);
        set
        {
            ContextMenuStrip? oldValue = Properties.AddOrRemoveValue(s_contextMenuStripProperty, value);

            if (oldValue == value)
            {
                return;
            }

            oldValue?.Disposed -= DetachContextMenuStrip;
            value?.Disposed += DetachContextMenuStrip;

            OnContextMenuStripChanged(EventArgs.Empty);
        }
    }

    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.ControlContextMenuStripChangedDescr))]
    public event EventHandler? ContextMenuStripChanged
    {
        add => Events.AddHandler(s_contextMenuStripEvent, value);
        remove => Events.RemoveHandler(s_contextMenuStripEvent, value);
    }

    /// <summary>
    ///  Collection of child controls.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    [SRDescription(nameof(SR.ControlControlsDescr))]
    public ControlCollection Controls => ChildControls ??= CreateControlsInstance();

    /// <summary>
    ///  Helper method.
    ///
    ///  Triggers validation on the active control, and returns bool indicating whether that control was valid.
    ///
    ///  The correct way to do this is to find the common ancestor of the active control and this control,
    ///  then request validation to be performed by that common container control.
    ///
    ///  Used by controls that don't participate in the normal enter/leave/validation process, but which
    ///  want to force form-level validation to occur before they attempt some important action.
    /// </summary>
    internal bool ValidateActiveControl(out bool validatedControlAllowsFocusChange)
    {
        validatedControlAllowsFocusChange = false;

        if (GetContainerControl() is not ContainerControl container || !CausesValidation)
        {
            return true;
        }

        while (container.ActiveControl is null)
        {
            if (container.ParentInternal is not Control parent
                || parent.GetContainerControl() is not ContainerControl parentContainer)
            {
                break;
            }

            container = parentContainer;
        }

        return container.ValidateInternal(true, out validatedControlAllowsFocusChange);
    }

    internal bool ValidationCancelled
    {
        get => GetState(States.ValidationCancelled) || (ParentInternal is { } parent && parent.ValidationCancelled);
        set => SetState(States.ValidationCancelled, value);
    }

    /// <summary>
    ///  returns bool indicating whether the Top MDI Window is closing.
    ///  This property is set in the MDI children in WmClose method in form.cs when the top window is closing.
    ///  This property will be used in ActiveControl to determine if we want to skip set focus and
    ///  window handle re-creation for the control.
    /// </summary>
    internal bool IsTopMdiWindowClosing
    {
        get => GetExtendedState(ExtendedStates.TopMDIWindowClosing);
        set => SetExtendedState(ExtendedStates.TopMDIWindowClosing, value);
    }

    /// <summary>
    ///  Returns bool indicating whether the control is currently being scaled.
    ///  This property is set in ScaleControl method to allow method being called to condition code that should not run for scaling.
    /// </summary>
    internal bool ScalingInProgress
    {
        get => GetExtendedState(ExtendedStates.CurrentlyBeingScaled);
        private set => SetExtendedState(ExtendedStates.CurrentlyBeingScaled, value);
    }

    /// <summary>
    ///  Retrieves the cursor that will be displayed when the mouse is over this
    ///  control.
    /// </summary>
    [SRCategory(nameof(SR.CatAppearance))]
    [SRDescription(nameof(SR.ControlCursorDescr))]
    [AmbientValue(null)]
    [AllowNull]
    public virtual Cursor Cursor
    {
        get
        {
            if (GetState(States.UseWaitCursor))
            {
                return Cursors.WaitCursor;
            }

            if (Properties.TryGetValue(s_cursorProperty, out Cursor? cursor))
            {
                return cursor;
            }

            // We only do ambients for things with "Cursors.Default" as their default.
            Cursor localDefault = DefaultCursor;
            return localDefault != Cursors.Default
                ? localDefault
                : ParentInternal is { } parent ? parent.Cursor : AmbientPropertiesService?.Cursor ?? localDefault;
        }
        set
        {
            Cursor? localCursor = Properties.GetValueOrDefault<Cursor>(s_cursorProperty);
            Cursor resolvedCursor = Cursor;
            if (localCursor != value)
            {
                Properties.AddOrRemoveValue(s_cursorProperty, value);
            }

            // Other things can change the cursor. We always want to force the correct cursor.
            if (IsHandleCreated)
            {
                // We want to instantly change the cursor if the mouse is within our bounds.
                // This includes the case where the mouse is over one of our children.
                NTRefreshCursor();
            }

            if (!resolvedCursor.Equals(value))
            {
                OnCursorChanged(EventArgs.Empty);
            }
        }
    }

    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.ControlOnCursorChangedDescr))]
    public event EventHandler? CursorChanged
    {
        add => Events.AddHandler(s_cursorEvent, value);
        remove => Events.RemoveHandler(s_cursorEvent, value);
    }

    /// <summary>
    ///  Retrieves the bindings for this control.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    [SRCategory(nameof(SR.CatData))]
    [SRDescription(nameof(SR.ControlBindingsDescr))]
    [RefreshProperties(RefreshProperties.All)]
    [ParenthesizePropertyName(true)]
    public ControlBindingsCollection DataBindings
    {
        get
        {
            if (!Binding.IsSupported)
            {
                throw new NotSupportedException(SR.BindingNotSupported);
            }

            if (!Properties.TryGetValue(s_bindingsProperty, out ControlBindingsCollection? bindings))
            {
                bindings = Properties.AddValue(s_bindingsProperty, new ControlBindingsCollection(this));
            }

            return bindings;
        }
    }

    /// <summary>
    ///  The default BackColor of a generic top-level Control. Subclasses may have
    ///  different defaults.
    /// </summary>
    public static Color DefaultBackColor => SystemColors.Control;

    /// <summary>
    ///  Deriving classes can override this to configure a default cursor for their control.
    ///  This is more efficient than setting the cursor in the control's constructor,
    ///  and gives automatic support for ShouldSerialize and Reset in the designer.
    /// </summary>
    protected virtual Cursor DefaultCursor => Cursors.Default;

    /// <summary>
    ///  The default Font of a generic top-level Control. Subclasses may have
    ///  different defaults.
    /// </summary>
    public static Font DefaultFont
    {
        get
        {
            if (s_defaultFont is null)
            {
                s_defaultFont = Application.DefaultFont is { } appFont ? NTFonts.Substitute(appFont) : NTFonts.CreateDefaultFont();
                Debug.Assert(s_defaultFont is not null, "defaultFont wasn't set!");
            }

            return s_defaultFont;
        }
    }

    /// <summary>
    ///  The default ForeColor of a generic top-level Control. Subclasses may have
    ///  different defaults.
    /// </summary>
    public static Color DefaultForeColor => SystemColors.ControlText;

    protected virtual Padding DefaultMargin => CommonProperties.DefaultMargin;

    protected virtual Size DefaultMaximumSize => CommonProperties.DefaultMaximumSize;

    protected virtual Size DefaultMinimumSize => CommonProperties.DefaultMinimumSize;

    protected virtual Padding DefaultPadding => Padding.Empty;

    private static RightToLeft DefaultRightToLeft => RightToLeft.No;

    /// <summary>
    ///  Deriving classes can override this to configure a default size for their control.
    ///  This is more efficient than setting the size in the control's constructor.
    /// </summary>
    protected virtual Size DefaultSize => Size.Empty;

    private void DetachContextMenuStrip(object? sender, EventArgs e) => ContextMenuStrip = null;

    // The color to use when drawing disabled text. Normally we use BackColor,
    // but that obviously won't work if we're transparent.
    internal Color DisabledColor
    {
        get
        {
            Color color = BackColor;
            if (color.A != 0)
            {
                return color;
            }

            Control? control = ParentInternal;
            while (color.A == 0)
            {
                if (control is null)
                {
                    // Don't know what to do, this seems good as anything
                    color = SystemColors.Control;
                    break;
                }

                color = control.BackColor;
                control = control.ParentInternal;
            }

            return color;
        }
    }

    /// <summary>
    ///  Indicates whether the control has been disposed. This
    ///  property is read-only.
    /// </summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlDisposedDescr))]
    public bool IsDisposed => GetState(States.Disposed);

    /// <summary>
    ///  Indicates whether the control is in the process of being disposed. This
    ///  property is read-only.
    /// </summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlDisposingDescr))]
    public bool Disposing => GetState(States.Disposing);

    /// <summary>
    ///  The dock property. The dock property controls to which edge
    ///  of the container this control is docked to. For example, when docked to
    ///  the top of the container, the control will be displayed flush at the
    ///  top of the container, extending the length of the container.
    /// </summary>
    [SRCategory(nameof(SR.CatLayout))]
    [Localizable(true)]
    [RefreshProperties(RefreshProperties.Repaint)]
    [DefaultValue(CommonProperties.DefaultDock)]
    [SRDescription(nameof(SR.ControlDockDescr))]
    public virtual DockStyle Dock
    {
        get => DefaultLayout.GetDock(this);
        set
        {
            if (value != Dock)
            {
                using SuspendLayoutScope scope = new(this);
                DefaultLayout.SetDock(this, value);
                OnDockChanged(EventArgs.Empty);
            }
        }
    }

    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.ControlOnDockChangedDescr))]
    public event EventHandler? DockChanged
    {
        add => Events.AddHandler(s_dockEvent, value);
        remove => Events.RemoveHandler(s_dockEvent, value);
    }

    /// <summary>
    ///  Indicates whether the control is currently enabled.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [Localizable(true)]
    [SRDescription(nameof(SR.ControlEnabledDescr))]
    public bool Enabled
    {
        get
        {
            // We are only enabled if our parent is enabled
            return GetState(States.Enabled) && (ParentInternal is null || ParentInternal.Enabled);
        }
        set
        {
            bool oldValue = Enabled;
            SetState(States.Enabled, value);

            if (oldValue != value)
            {
                if (!value)
                {
                    SelectNextIfFocused();
                }

                OnEnabledChanged(EventArgs.Empty);
            }
        }
    }

    /// <summary>
    ///  Occurs when the control is enabled.
    /// </summary>
    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.ControlOnEnabledChangedDescr))]
    public event EventHandler? EnabledChanged
    {
        add => Events.AddHandler(s_enabledEvent, value);
        remove => Events.RemoveHandler(s_enabledEvent, value);
    }

    /// <summary>
    ///  Retrieves the current font for this control. This will be the font used
    ///  by default for painting and text in the control.
    /// </summary>
    [SRCategory(nameof(SR.CatAppearance))]
    [Localizable(true)]
    [AmbientValue(null)]
    [SRDescription(nameof(SR.ControlFontDescr))]
    [AllowNull]
    public virtual Font Font
    {
        get => GetCurrentFontAndDpi(out _);

        set
        {
            value = NTFonts.Substitute(value);
            Font? previous = Properties.GetValueOrDefault<Font>(s_fontProperty);
            if (Equals(previous, value))
            {
                // Explicitly set font for this control is unchanged, do nothing. Note that this is not
                // reference equality, this is property value equality.
                return;
            }

            Font currentFont = Font;
            Properties.AddOrRemoveValue(s_fontProperty, value);

            // Clear the current cached HFONT, if any.
            DisposeFontHandle();

            // If the value being assigned is the same as the current effective font, we do not need to raise the
            // FontChanged event. Just make sure the WM_SETFONT message is sent.
            if (currentFont.Equals(value))
            {
                if (IsHandleCreated && !GetStyle(ControlStyles.UserPaint))
                {
                    SetWindowFont();
                }

                return;
            }

            if (ScaleHelper.IsThreadPerMonitorV2Aware)
            {
                // Reset the ScaledControlFont value when the font is being set explicitly, in order to keep it
                // in sync when the application is moved between monitors with different Dpi settings.
                ScaledControlFont = null;
                ClearDpiFonts();
            }

            if (Properties.ContainsKey(s_fontHeightProperty))
            {
                Properties.AddValue(s_fontHeightProperty, (value is null) ? -1 : value.Height);
            }

            // Font is an ambient property. We need to layout our parent because Font may
            // change our size. We need to layout ourselves because our children may change
            // size by inheriting the new value.
            using (new LayoutTransaction(ParentInternal, this, PropertyNames.Font))
            {
                OnFontChanged(EventArgs.Empty);
            }
        }
    }

    internal Font GetScaledFont(Font font, int newDpi, int oldDpi)
    {

        _dpiFonts ??= new Dictionary<int, Font>
        {
            { oldDpi, font.WithSize(font.Size) }
        };

        if (_dpiFonts.TryGetValue(newDpi, out Font? scaledFont))
        {
            return scaledFont!;
        }

        float factor = ((float)newDpi / oldDpi);
        scaledFont = font.WithSize(font.Size * factor);

        _dpiFonts.Add(newDpi, scaledFont);

        return scaledFont;
    }

    private void ClearDpiFonts()
    {
        if (_dpiFonts is null)
        {
            return;
        }

        foreach (Font font in _dpiFonts.Values)
        {
            font?.Dispose();
        }

        _dpiFonts.Clear();
    }

    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.ControlOnFontChangedDescr))]
    public event EventHandler? FontChanged
    {
        add => Events.AddHandler(s_fontEvent, value);
        remove => Events.RemoveHandler(s_fontEvent, value);
    }

    protected int FontHeight
    {
        get
        {
            if (Properties.TryGetValue(s_fontHeightProperty, out int fontHeight) && fontHeight != -1)
            {
                return fontHeight;
            }

            if (TryGetExplicitlySetFont(out Font? font))
            {
                return Properties.AddValue(s_fontHeightProperty, font.Height);
            }

            // Ask the parent if it has the font height.
            int localFontHeight = -1;

            if (ParentInternal is not null && ParentInternal.CanAccessProperties)
            {
                localFontHeight = ParentInternal.FontHeight;
            }

            // If we still have a bad value, then get the actual font height.
            if (localFontHeight == -1)
            {
                localFontHeight = Font.Height;
                Properties.AddValue(s_fontHeightProperty, localFontHeight);
            }

            return localFontHeight;
        }
        set => Properties.AddValue(s_fontHeightProperty, value);
    }

    /// <summary>
    ///  The foreground color of the control.
    /// </summary>
    [SRCategory(nameof(SR.CatAppearance))]
    [SRDescription(nameof(SR.ControlForeColorDescr))]
    public virtual Color ForeColor
    {
        get
        {
            Properties.TryGetValue(s_foreColorProperty, out Color color);
            if (!color.IsEmpty)
            {
                return color;
            }

            if (NTPane is { } pane)
            {
                // NT: black or white on glass (Glass).
                return pane.ForeColor;
            }

            if (ParentInternal is { } parent && parent.CanAccessProperties)
            {
                return parent.ForeColor;
            }

            if (IsActiveX)
            {
                color = ActiveXAmbientForeColor;
            }

            if (color.IsEmpty)
            {
                AmbientProperties? ambient = AmbientPropertiesService;
                if (ambient is not null)
                {
                    color = ambient.ForeColor;
                }
            }

            return !color.IsEmpty ? color : DefaultForeColor;
        }
        set
        {
            Color previous = ForeColor;
            Properties.AddOrRemoveValue(s_foreColorProperty, value);
            if (!previous.Equals(ForeColor))
            {
                OnForeColorChanged(EventArgs.Empty);
            }
        }
    }

    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.ControlOnForeColorChangedDescr))]
    public event EventHandler? ForeColorChanged
    {
        add => Events.AddHandler(s_foreColorEvent, value);
        remove => Events.RemoveHandler(s_foreColorEvent, value);
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public virtual Size GetPreferredSize(Size proposedSize)
    {
        if (GetState(States.Disposing | States.Disposed))
        {
            // If someone's asking when we're disposing just return what we last had.
            return CommonProperties.xGetPreferredSizeCache(this);
        }

        // Switch Size.Empty to maximum possible values
        proposedSize = LayoutUtils.ConvertZeroToUnbounded(proposedSize);

        // Force proposedSize to be within the elements constraints. (This applies
        // minimumSize, maximumSize, etc.)
        proposedSize = ApplySizeConstraints(proposedSize);
        if (GetExtendedState(ExtendedStates.UserPreferredSizeCache))
        {
            Size cachedSize = CommonProperties.xGetPreferredSizeCache(this);

            // If the "default" preferred size is being requested, and we have a cached value for it, return it.
            if (!cachedSize.IsEmpty && (proposedSize == LayoutUtils.s_maxSize))
            {
                return cachedSize;
            }
        }

        Size preferredSize;

        CacheTextInternal = true;
        try
        {
            preferredSize = GetPreferredSizeCore(proposedSize);
        }
        finally
        {
            CacheTextInternal = false;
        }

        // There is no guarantee that GetPreferredSizeCore() return something within
        // proposedSize, so we apply the element's constraints again.
        preferredSize = ApplySizeConstraints(preferredSize);

        // If the "default" preferred size was requested, cache the computed value.
        if (GetExtendedState(ExtendedStates.UserPreferredSizeCache) && proposedSize == LayoutUtils.s_maxSize)
        {
            CommonProperties.xSetPreferredSizeCache(this, preferredSize);
        }

        return preferredSize;
    }

    // Overriding this method allows us to get the caching and clamping the proposedSize/output to
    // MinimumSize / MaximumSize from GetPreferredSize for free.
    internal virtual Size GetPreferredSizeCore(Size proposedSize)
    {
        return CommonProperties.GetSpecifiedBounds(this).Size;
    }

    /// <summary>
    ///  True if this control has child controls in its collection. This
    ///  is more efficient than checking for Controls.Count > 0, but has the
    ///  same effect.
    /// </summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlHasChildrenDescr))]
    public bool HasChildren => ChildControls is not null && ChildControls.Count > 0;

    /// <summary>
    ///  The height of this control
    /// </summary>
    [SRCategory(nameof(SR.CatLayout))]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlHeightDescr))]
    public int Height
    {
        get => _height;
        set => SetBounds(_x, _y, _width, value, BoundsSpecified.Height);
    }

    /// <summary>
    ///  Determines if layout is currently suspended.
    /// </summary>
    internal bool IsLayoutSuspended => LayoutSuspendCount > 0;

    /// <summary>
    ///  Indicates whether or not this control is an accessible control
    ///  i.e. whether it should be visible to accessibility applications.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlIsAccessibleDescr))]
    public bool IsAccessible
    {
        get => GetState(States.IsAccessible);
        set => SetState(States.IsAccessible, value);
    }

    /// <summary>
    ///  Indicates if one of the Ancestors of this control is sited
    ///  and that site in DesignMode. This property is read-only.
    /// </summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsAncestorSiteInDesignMode =>
        GetSitedParentSite(this) is ISite parentSite && parentSite.DesignMode;

    private static ISite? GetSitedParentSite(Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        return (control.Site is not null && control.Site.DesignMode) || control.Parent is null ?
            control.Site : GetSitedParentSite(control.Parent);
    }

    // If the control on which GetContainerControl( ) is called is a ContainerControl, then we don't return the parent
    // but return the same control. This is Everett behavior so we cannot change this since this would be a breaking change.
    // Hence we have a new internal property IsContainerControl which returns false for all Everett control, but
    // this property is overridden in SplitContainer to return true so that we skip the SplitContainer
    // and the correct Parent ContainerControl is returned by GetContainerControl().
    internal virtual bool IsContainerControl => false;

    /// <summary>
    ///  Used to tell if this BackColor is Supported
    /// </summary>
    private bool IsValidBackColor(Color c) => c.IsEmpty || GetStyle(ControlStyles.SupportsTransparentBackColor) || c.A == 255;

    /// <summary>
    ///  Stores information about the last button or combination pressed by the user.
    /// </summary>
    private protected static Keys LastKeyData { get; set; }

    /// <summary>
    ///  The left coordinate of this control.
    /// </summary>
    [SRCategory(nameof(SR.CatLayout))]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlLeftDescr))]
    public int Left
    {
        get => _x;
        set => SetBounds(value, _y, _width, _height, BoundsSpecified.X);
    }

    /// <summary>
    ///  The location of this control.
    /// </summary>
    [SRCategory(nameof(SR.CatLayout))]
    [Localizable(true)]
    [SRDescription(nameof(SR.ControlLocationDescr))]
    public Point Location
    {
        get => new(_x, _y);
        set => SetBounds(value.X, value.Y, _width, _height, BoundsSpecified.Location);
    }

    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.ControlOnLocationChangedDescr))]
    public event EventHandler? LocationChanged
    {
        add => Events.AddHandler(s_locationEvent, value);
        remove => Events.RemoveHandler(s_locationEvent, value);
    }

    [SRDescription(nameof(SR.ControlMarginDescr))]
    [SRCategory(nameof(SR.CatLayout))]
    [Localizable(true)]
    public Padding Margin
    {
        get => CommonProperties.GetMargin(this);
        set
        {
            // This should be done here rather than in the property store as
            // some IArrangedElements actually support negative padding.
            value = LayoutUtils.ClampNegativePaddingToZero(value);

            // SetMargin causes a layout as a side effect.
            if (value != Margin)
            {
                CommonProperties.SetMargin(this, value);
                OnMarginChanged(EventArgs.Empty);
            }

            Debug.Assert(Margin == value, "Error detected while setting Margin.");
        }
    }

    [SRCategory(nameof(SR.CatLayout))]
    [SRDescription(nameof(SR.ControlOnMarginChangedDescr))]
    public event EventHandler? MarginChanged
    {
        add => Events.AddHandler(s_marginChangedEvent, value);
        remove => Events.RemoveHandler(s_marginChangedEvent, value);
    }

    [SRCategory(nameof(SR.CatLayout))]
    [Localizable(true)]
    [SRDescription(nameof(SR.ControlMaximumSizeDescr))]
    [AmbientValue(typeof(Size), "0, 0")]
    public virtual Size MaximumSize
    {
        get { return CommonProperties.GetMaximumSize(this, DefaultMaximumSize); }
        set
        {
            if (value == Size.Empty)
            {
                CommonProperties.ClearMaximumSize(this);
                Debug.Assert(MaximumSize == DefaultMaximumSize, "Error detected while resetting MaximumSize.");
            }
            else if (value != MaximumSize)
            {
                // SetMaximumSize causes a layout as a side effect.
                CommonProperties.SetMaximumSize(this, value);
                Debug.Assert(MaximumSize == value, "Error detected while setting MaximumSize.");
            }
        }
    }

    [SRCategory(nameof(SR.CatLayout))]
    [Localizable(true)]
    [SRDescription(nameof(SR.ControlMinimumSizeDescr))]
    public virtual Size MinimumSize
    {
        get { return CommonProperties.GetMinimumSize(this, DefaultMinimumSize); }
        set
        {
            if (value != MinimumSize)
            {
                // SetMinimumSize causes a layout as a side effect.
                CommonProperties.SetMinimumSize(this, value);
            }

            Debug.Assert(MinimumSize == value, "Error detected while setting MinimumSize.");
        }
    }

    /// <summary>
    ///  Name of this control. The designer will set this to the same
    ///  as the programmatic Id "(name)" of the control. The name can be
    ///  used as a key into the ControlCollection.
    /// </summary>
    [Browsable(false)]
    [AllowNull]
    public string Name
    {
        get
        {
            string? name = Properties.GetValueOrDefault<string>(s_namePropertyProperty);
            if (string.IsNullOrEmpty(name) && Site is not null)
            {
                name = Site.Name;
            }

            return name ?? string.Empty;
        }
        set => Properties.AddOrRemoveString(s_namePropertyProperty, value);
    }

    /// <summary>
    ///  The parent of this control.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlParentDescr))]
    public Control? Parent
    {
        get => ParentInternal;
        set => ParentInternal = value;
    }

    internal virtual Control? ParentInternal
    {
        get => _parent;
        set
        {
            if (_parent == value)
            {
                return;
            }

            if (value is not null)
            {
                value.Controls.Add(this);
            }
            else
            {
                _parent?.Controls.Remove(this);
            }
        }
    }

    /// <summary>
    ///  Retrieves our internal property storage object. If you have a property
    ///  whose value is not always set, you should store it in here to save space.
    /// </summary>
    internal PropertyStore Properties { get; }

    // Returns the value of the backColor field -- no asking the parent with its color is, etc.
    internal Color RawBackColor => Properties.GetValueOrDefault<Color>(s_backColorProperty);

    internal virtual void AddReflectChild()
    {
    }

    internal virtual void RemoveReflectChild()
    {
    }

    private Control? ReflectParent
    {
        get => _reflectParent?.TryGetTarget(out Control? parent) ?? false ? parent : null;
        set
        {
            value?.AddReflectChild();

            Control? existing = ReflectParent;
            _reflectParent = value is not null ? new(value) : null;
            existing?.RemoveReflectChild();
        }
    }

    /// <summary>
    ///  The Region associated with this control. (defines the
    ///  outline/silhouette/boundary of control)
    /// </summary>
    [SRCategory(nameof(SR.CatLayout))]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlRegionDescr))]
    public Region? Region
    {
        get => Properties.GetValueOrDefault<Region>(s_regionProperty);
        set
        {
            Region? oldRegion = SetRegionInternal(value);
            if (oldRegion != value)
            {
                oldRegion?.Dispose();
                OnRegionChanged(EventArgs.Empty);
            }
        }
    }

    private Region? SetRegionInternal(Region? region)
    {
        Region? oldRegion = Properties.AddOrRemoveValue(s_regionProperty, region);
        if (IsHandleCreated)
        {
            // The region clips painting and hit testing (SetWindowRgn); repaint what it uncovers.
            NTInvalidateInParent();
        }

        return oldRegion;
    }

    /// <summary>
    ///  Event fired when the value of Region property is changed on Control
    /// </summary>
    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.ControlRegionChangedDescr))]
    public event EventHandler? RegionChanged
    {
        add => Events.AddHandler(s_regionChangedEvent, value);
        remove => Events.RemoveHandler(s_regionChangedEvent, value);
    }

    // Helper function for Rtl
    [Obsolete("This property has been deprecated. Please use RightToLeft instead. https://go.microsoft.com/fwlink/?linkid=14202")]
    protected internal bool RenderRightToLeft => true;

    /// <summary>
    ///  Determines if the parent's background will be rendered on the label control.
    /// </summary>
    internal bool RenderTransparent
        => GetStyle(ControlStyles.SupportsTransparentBackColor) && BackColor.A < 255;

    private bool RenderColorTransparent(Color c)
        => GetStyle(ControlStyles.SupportsTransparentBackColor) && c.A < 255;

    /// <summary>
    ///  This property is required by certain controls (TabPage) to render its transparency using theming API.
    ///  We don't want all controls (that are have transparent BackColor) to use theming API to render its background
    ///  because it has  HUGE PERF cost.
    /// </summary>
    internal virtual bool RenderTransparencyWithVisualStyles => false;

    /// <summary>
    ///  Represents the bounds of the control that need to be scaled. Control bounds
    ///  need to be scaled until ScaleControl is called. They need to be scaled again
    ///  if their bounds change after ScaleControl is called.
    /// </summary>
    internal BoundsSpecified RequiredScaling
    {
        get => (_requiredScaling & RequiredScalingEnabledMask) != 0
            ? (BoundsSpecified)(_requiredScaling & RequiredScalingMask)
            : BoundsSpecified.None;
        set
        {
            byte enableBit = (byte)(_requiredScaling & RequiredScalingEnabledMask);
            _requiredScaling = (byte)(((int)value & RequiredScalingMask) | enableBit);
        }
    }

    /// <summary>
    ///  Determines if the required scaling property is enabled. If not,
    ///  RequiredScaling always returns None.
    /// </summary>
    internal bool RequiredScalingEnabled
    {
        get => (_requiredScaling & RequiredScalingEnabledMask) != 0;
        set
        {
            byte scaling = (byte)(_requiredScaling & RequiredScalingMask);
            _requiredScaling = scaling;
            if (value)
            {
                _requiredScaling |= RequiredScalingEnabledMask;
            }
        }
    }

    /// <summary>
    ///  Indicates whether the control should redraw itself when resized.
    /// </summary>
    [SRDescription(nameof(SR.ControlResizeRedrawDescr))]
    protected bool ResizeRedraw
    {
        get => GetStyle(ControlStyles.ResizeRedraw);
        set => SetStyle(ControlStyles.ResizeRedraw, value);
    }

    /// <summary>
    ///  The right coordinate of the control.
    /// </summary>
    [SRCategory(nameof(SR.CatLayout))]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlRightDescr))]
    public int Right => _x + _width;

    /// <summary>
    ///  This is used for international applications where the language
    ///  is written from RightToLeft. When this property is true,
    ///  control placement and text will be from right to left.
    /// </summary>
    [SRCategory(nameof(SR.CatAppearance))]
    [Localizable(true)]
    [AmbientValue(RightToLeft.Inherit)]
    [SRDescription(nameof(SR.ControlRightToLeftDescr))]
    public virtual RightToLeft RightToLeft
    {
        get
        {
            if (!Properties.TryGetValue(s_rightToLeftProperty, out RightToLeft rightToLeft)
                || rightToLeft == RightToLeft.Inherit)
            {
                rightToLeft = ParentInternal?.RightToLeft ?? DefaultRightToLeft;
            }

            return rightToLeft;
        }
        set
        {
            // valid values are 0x0 to 0x2.
            SourceGenerated.EnumValidator.Validate(value);

            RightToLeft oldValue = RightToLeft;

            if (Properties.ContainsKey(s_rightToLeftProperty) || value != RightToLeft.Inherit)
            {
                Properties.AddValue(s_rightToLeftProperty, value);
            }

            if (oldValue != RightToLeft)
            {
                // Setting RTL on a container does not cause the container to change size.
                // Only the children need to have their layout updated.
                using (new LayoutTransaction(this, this, PropertyNames.RightToLeft))
                {
                    OnRightToLeftChanged(EventArgs.Empty);
                }
            }
        }
    }

    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.ControlOnRightToLeftChangedDescr))]
    public event EventHandler? RightToLeftChanged
    {
        add => Events.AddHandler(s_rightToLeftEvent, value);
        remove => Events.RemoveHandler(s_rightToLeftEvent, value);
    }

    /// <summary>
    ///  This property controls the scaling of child controls. If true child controls
    ///  will be scaled when the Scale method on this control is called. If false,
    ///  child controls will not be scaled. The default is true, and you must override
    ///  this property to provide a different value.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual bool ScaleChildren => true;

    /// <summary>
    ///  Stores scaled font from Dpi changed values. This is required to distinguish the Font change from
    ///  Dpi changed events and explicit Font change/assignment. Caching Font values for each Dpi is complex.
    ///  ToDo: Look into caching Dpi and control bounds for each Dpi to improve perf.
    ///  https://github.com/dotnet/winforms/issues/5047
    /// </summary>
    internal Font? ScaledControlFont
    {
        get => _scaledControlFont;
        set
        {

            _scaledControlFont = value;
            if (Properties.ContainsKey(s_fontHeightProperty))
            {
                Properties.AddValue(s_fontHeightProperty, (value is null) ? -1 : value.Height);
            }
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public override ISite? Site
    {
        get => base.Site;
        set
        {
            AmbientProperties? oldAmbients = AmbientPropertiesService;
            AmbientProperties? newAmbients = null;

            if (value is not null)
            {
                newAmbients = value.GetService<AmbientProperties>();
            }

            // If the ambients changed, compare each property.
            if (oldAmbients != newAmbients)
            {
                bool checkFont = !Properties.ContainsKey(s_fontProperty);
                bool checkBackColor = !Properties.ContainsKey(s_backColorProperty);
                bool checkForeColor = !Properties.ContainsKey(s_foreColorProperty);
                bool checkCursor = !Properties.ContainsKey(s_cursorProperty);

                Font? oldFont = null;
                Color oldBackColor = Color.Empty;
                Color oldForeColor = Color.Empty;
                Cursor? oldCursor = null;

                if (checkFont)
                {
                    oldFont = Font;
                }

                if (checkBackColor)
                {
                    oldBackColor = BackColor;
                }

                if (checkForeColor)
                {
                    oldForeColor = ForeColor;
                }

                if (checkCursor)
                {
                    oldCursor = Cursor;
                }

                Properties.AddValue(s_ambientPropertiesServiceProperty, newAmbients);
                base.Site = value;

                if (checkFont && !oldFont!.Equals(Font))
                {
                    OnFontChanged(EventArgs.Empty);
                }

                if (checkForeColor && !oldForeColor.Equals(ForeColor))
                {
                    OnForeColorChanged(EventArgs.Empty);
                }

                if (checkBackColor && !oldBackColor.Equals(BackColor))
                {
                    OnBackColorChanged(EventArgs.Empty);
                }

                if (checkCursor && oldCursor!.Equals(Cursor))
                {
                    OnCursorChanged(EventArgs.Empty);
                }
            }
            else
            {
                // If the ambients haven't changed, we just set a new site.
                base.Site = value;
            }
        }
    }

    /// <summary>
    ///  The size of the control.
    /// </summary>
    [SRCategory(nameof(SR.CatLayout))]
    [Localizable(true)]
    [SRDescription(nameof(SR.ControlSizeDescr))]
    public Size Size
    {
        get => new(_width, _height);
        set => SetBounds(_x, _y, value.Width, value.Height, BoundsSpecified.Size);
    }

    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.ControlOnSizeChangedDescr))]
    public event EventHandler? SizeChanged
    {
        add => Events.AddHandler(s_sizeEvent, value);
        remove => Events.RemoveHandler(s_sizeEvent, value);
    }

    /// <summary>
    ///  The tab index of this control.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [Localizable(true)]
    [MergableProperty(false)]
    [SRDescription(nameof(SR.ControlTabIndexDescr))]
    public int TabIndex
    {
        get => _tabIndex == -1 ? 0 : _tabIndex;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);

            if (_tabIndex != value)
            {
                _tabIndex = value;
                OnTabIndexChanged(EventArgs.Empty);
            }
        }
    }

    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.ControlOnTabIndexChangedDescr))]
    public event EventHandler? TabIndexChanged
    {
        add => Events.AddHandler(s_tabIndexEvent, value);
        remove => Events.RemoveHandler(s_tabIndexEvent, value);
    }

    /// <summary>
    ///  Indicates whether the user can give the focus to this control using the TAB
    ///  key. This property is read-only.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    [SRDescription(nameof(SR.ControlTabStopDescr))]
    public bool TabStop
    {
        get => TabStopInternal;
        set
        {
            if (TabStop != value)
            {
                TabStopInternal = value;

                OnTabStopChanged(EventArgs.Empty);
            }
        }
    }

    // Grab out the logical of setting TABSTOP state, so that derived class could use this.
    internal bool TabStopInternal
    {
        get => (_state & States.TabStop) != 0;
        set
        {
            if (TabStopInternal != value)
            {
                SetState(States.TabStop, value);
            }
        }
    }

    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.ControlOnTabStopChangedDescr))]
    public event EventHandler? TabStopChanged
    {
        add => Events.AddHandler(s_tabStopEvent, value);
        remove => Events.RemoveHandler(s_tabStopEvent, value);
    }

    [SRCategory(nameof(SR.CatData))]
    [Localizable(false)]
    [Bindable(true)]
    [SRDescription(nameof(SR.ControlTagDescr))]
    [DefaultValue(null)]
    [TypeConverter(typeof(StringConverter))]
    public object? Tag
    {
        get => Properties.GetValueOrDefault<object>(s_userDataProperty);
        set => Properties.AddOrRemoveValue(s_userDataProperty, value);
    }

    /// <summary>
    ///  The current text associated with this control.
    /// </summary>
    [SRCategory(nameof(SR.CatAppearance))]
    [Localizable(true)]
    [Bindable(true)]
    [SRDescription(nameof(SR.ControlTextDescr))]
    [AllowNull]
    public virtual string Text
    {
        get => CacheTextInternal ? _text ?? string.Empty : WindowText;
        set
        {
            value ??= string.Empty;

            if (value == Text)
            {
                return;
            }

            if (CacheTextInternal)
            {
                _text = value;
            }

            WindowText = value;
            OnTextChanged(EventArgs.Empty);

        }
    }

    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.ControlOnTextChangedDescr))]
    public event EventHandler? TextChanged
    {
        add => Events.AddHandler(s_textEvent, value);
        remove => Events.RemoveHandler(s_textEvent, value);
    }

    /// <summary>
    ///  Top coordinate of this control.
    /// </summary>
    [SRCategory(nameof(SR.CatLayout))]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlTopDescr))]
    public int Top
    {
        get => _y;
        set => SetBounds(_x, value, _width, _height, BoundsSpecified.Y);
    }

    /// <summary>
    ///  The top level control that contains this control. This doesn't
    ///  have to be the same as the value returned from getForm since forms
    ///  can be parented to other controls.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlTopLevelControlDescr))]
    public Control? TopLevelControl => TopLevelControlInternal;

    internal Control? TopLevelControlInternal
    {
        get
        {
            Control? control = this;
            while (control is not null && !control.GetTopLevel())
            {
                control = control.ParentInternal;
            }

            return control;
        }
    }

    internal Control TopMostParent
    {
        get
        {
            Control control = this;
            while (control.ParentInternal is not null)
            {
                control = control.ParentInternal;
            }

            return control;
        }
    }

    /// <summary>
    ///  When this property in true the Cursor Property is set to WaitCursor as well as the Cursor Property
    ///  of all the child controls.
    /// </summary>
    [DefaultValue(false)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [Browsable(true)]
    [SRCategory(nameof(SR.CatAppearance))]
    [SRDescription(nameof(SR.ControlUseWaitCursorDescr))]
    public bool UseWaitCursor
    {
        get => GetState(States.UseWaitCursor);
        set
        {
            if (GetState(States.UseWaitCursor) != value)
            {
                SetState(States.UseWaitCursor, value);

                if (ChildControls is { } children)
                {
                    for (int i = 0; i < children.Count; i++)
                    {
                        children[i].UseWaitCursor = value;
                    }
                }
            }
        }
    }

    /// <summary>
    ///  Determines whether to use compatible text rendering engine (GDI+) or not (GDI).
    /// </summary>
    /// <remarks>
    ///  <para>
    ///   This property overrides <see cref="UseCompatibleTextRenderingDefault"/>.
    ///  </para>
    ///  <para>
    ///   Exposed publicly only by controls that support GDI text rendering (<see cref="Label"/>, <see cref="LinkLabel"/>
    ///   and some others).
    ///  </para>
    ///  <para>
    ///   Observe that this property is NOT virtual (to allow for caching the property value - see <see cref="LinkLabel"/>)
    ///   and should be used by controls that support it only (see <see cref="SupportsUseCompatibleTextRendering"/>).
    ///  </para>
    /// </remarks>
    internal bool UseCompatibleTextRenderingInternal
    {
        get => Properties.TryGetValue(s_useCompatibleTextRenderingProperty, out bool value)
            ? value
            : UseCompatibleTextRenderingDefault;
        set
        {
            if (SupportsUseCompatibleTextRendering && UseCompatibleTextRenderingInternal != value)
            {
                Properties.AddValue(s_useCompatibleTextRenderingProperty, value);

                // Update the preferred size cache since we will be rendering text using a different engine.
                LayoutTransaction.DoLayoutIf(AutoSize, ParentInternal, this, PropertyNames.UseCompatibleTextRendering);
                Invalidate();
            }
        }
    }

    /// <summary>
    ///  Determines whether the control supports rendering text using GDI+ and GDI.
    /// </summary>
    /// <remarks>
    ///  <para>
    ///   This is provided for container controls (PropertyGrid) to iterate through its children to set
    ///   <see cref="UseCompatibleTextRenderingInternal"/> to the same value if the child control supports it.
    ///  </para>
    /// </remarks>
    internal virtual bool SupportsUseCompatibleTextRendering => false;

    /// <summary>
    ///  Indicates whether the control is visible.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [Localizable(true)]
    [SRDescription(nameof(SR.ControlVisibleDescr))]
    public bool Visible
    {
        get
        {
            if (!DesiredVisibility)
            {
                return false;
            }

            // We are only visible if our parent is visible
            return ParentInternal is null || ParentInternal.Visible;
        }
        set => SetVisibleCore(value);
    }

    /// <summary>
    ///  Occurs when the control becomes visible.
    /// </summary>
    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.ControlOnVisibleChangedDescr))]
    public event EventHandler? VisibleChanged
    {
        add => Events.AddHandler(s_visibleEvent, value);
        remove => Events.RemoveHandler(s_visibleEvent, value);
    }

    /// <summary>
    ///  The width of this control.
    /// </summary>
    [SRCategory(nameof(SR.CatLayout))]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlWidthDescr))]
    public int Width
    {
        get => _width;
        set => SetBounds(_x, _y, value, _height, BoundsSpecified.Width);
    }

    /// <summary>
    ///  Occurs when the control is clicked.
    /// </summary>
    [SRCategory(nameof(SR.CatAction))]
    [SRDescription(nameof(SR.ControlOnClickDescr))]
    public event EventHandler? Click
    {
        add => Events.AddHandler(s_clickEvent, value);
        remove => Events.RemoveHandler(s_clickEvent, value);
    }

    /// <summary>
    ///  Occurs when a new control is added.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [SRDescription(nameof(SR.ControlOnControlAddedDescr))]
    public event ControlEventHandler? ControlAdded
    {
        add => Events.AddHandler(s_controlAddedEvent, value);
        remove => Events.RemoveHandler(s_controlAddedEvent, value);
    }

    /// <summary>
    ///  Occurs when a control is removed.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [SRDescription(nameof(SR.ControlOnControlRemovedDescr))]
    public event ControlEventHandler? ControlRemoved
    {
        add => Events.AddHandler(s_controlRemovedEvent, value);
        remove => Events.RemoveHandler(s_controlRemovedEvent, value);
    }

    /// <summary>
    ///  Occurs when the value of the <see cref="DataContext"/> property changes.
    /// </summary>
    [SRCategory(nameof(SR.CatData))]
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [SRDescription(nameof(SR.ControlDataContextChangedDescr))]
    public event EventHandler? DataContextChanged
    {
        add => Events.AddHandler(s_dataContextEvent, value);
        remove => Events.RemoveHandler(s_dataContextEvent, value);
    }

    /// <summary>
    ///  Occurs when the value of the <see cref="VisualStylesMode"/> property changes.
    /// </summary>
    [SRCategory(nameof(SR.CatAppearance))]
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [SRDescription(nameof(SR.ControlVisualStylesModeChangedDescr))]
    public event EventHandler? VisualStylesModeChanged
    {
        add => Events.AddHandler(s_visualStylesModeChangedEvent, value);
        remove => Events.RemoveHandler(s_visualStylesModeChangedEvent, value);
    }

    [SRCategory(nameof(SR.CatDragDrop))]
    [SRDescription(nameof(SR.ControlOnDragDropDescr))]
    public event DragEventHandler? DragDrop
    {
        add => Events.AddHandler(s_dragDropEvent, value);
        remove => Events.RemoveHandler(s_dragDropEvent, value);
    }

    [SRCategory(nameof(SR.CatDragDrop))]
    [SRDescription(nameof(SR.ControlOnDragEnterDescr))]
    public event DragEventHandler? DragEnter
    {
        add => Events.AddHandler(s_dragEnterEvent, value);
        remove => Events.RemoveHandler(s_dragEnterEvent, value);
    }

    [SRCategory(nameof(SR.CatDragDrop))]
    [SRDescription(nameof(SR.ControlOnDragOverDescr))]
    public event DragEventHandler? DragOver
    {
        add => Events.AddHandler(s_dragOverEvent, value);
        remove => Events.RemoveHandler(s_dragOverEvent, value);
    }

    [SRCategory(nameof(SR.CatDragDrop))]
    [SRDescription(nameof(SR.ControlOnDragLeaveDescr))]
    public event EventHandler? DragLeave
    {
        add => Events.AddHandler(s_dragLeaveEvent, value);
        remove => Events.RemoveHandler(s_dragLeaveEvent, value);
    }

    [SRCategory(nameof(SR.CatDragDrop))]
    [SRDescription(nameof(SR.ControlOnGiveFeedbackDescr))]
    public event GiveFeedbackEventHandler? GiveFeedback
    {
        add => Events.AddHandler(s_giveFeedbackEvent, value);
        remove => Events.RemoveHandler(s_giveFeedbackEvent, value);
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.ControlOnHelpDescr))]
    public event HelpEventHandler? HelpRequested
    {
        add => Events.AddHandler(s_helpRequestedEvent, value);
        remove => Events.RemoveHandler(s_helpRequestedEvent, value);
    }

    [SRCategory(nameof(SR.CatAppearance))]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [SRDescription(nameof(SR.ControlOnInvalidateDescr))]
    public event InvalidateEventHandler? Invalidated
    {
        add => Events.AddHandler(s_invalidatedEvent, value);
        remove => Events.RemoveHandler(s_invalidatedEvent, value);
    }

    [Browsable(false)]
    public Size PreferredSize
    {
        get { return GetPreferredSize(Size.Empty); }
    }

    [SRDescription(nameof(SR.ControlPaddingDescr))]
    [SRCategory(nameof(SR.CatLayout))]
    [Localizable(true)]
    public Padding Padding
    {
        get { return CommonProperties.GetPadding(this, DefaultPadding); }
        set
        {
            if (value != Padding)
            {
                CommonProperties.SetPadding(this, value);
                // Ideally we are being laid out by a LayoutEngine that cares about our preferred size.
                // We set our LAYOUTISDIRTY bit and ask our parent to refresh us.
                SetState(States.LayoutIsDirty, true);
                using (new LayoutTransaction(ParentInternal, this, PropertyNames.Padding))
                {
                    OnPaddingChanged(EventArgs.Empty);
                }

                if (GetState(States.LayoutIsDirty))
                {
                    // The above did not cause our layout to be refreshed. We explicitly refresh our
                    // layout to ensure that any children are repositioned to account for the change
                    // in padding.
                    LayoutTransaction.DoLayout(this, this, PropertyNames.Padding);
                }
            }
        }
    }

    [SRCategory(nameof(SR.CatLayout))]
    [SRDescription(nameof(SR.ControlOnPaddingChangedDescr))]
    public event EventHandler? PaddingChanged
    {
        add => Events.AddHandler(s_paddingChangedEvent, value);
        remove => Events.RemoveHandler(s_paddingChangedEvent, value);
    }

    [SRCategory(nameof(SR.CatAppearance))]
    [SRDescription(nameof(SR.ControlOnPaintDescr))]
    public event PaintEventHandler? Paint
    {
        add => Events.AddHandler(s_paintEvent, value);
        remove => Events.RemoveHandler(s_paintEvent, value);
    }

    [SRCategory(nameof(SR.CatDragDrop))]
    [SRDescription(nameof(SR.ControlOnQueryContinueDragDescr))]
    public event QueryContinueDragEventHandler? QueryContinueDrag
    {
        add => Events.AddHandler(s_queryContinueDragEvent, value);
        remove => Events.RemoveHandler(s_queryContinueDragEvent, value);
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.ControlOnQueryAccessibilityHelpDescr))]
    public event QueryAccessibilityHelpEventHandler? QueryAccessibilityHelp
    {
        add => Events.AddHandler(s_queryAccessibilityHelpEvent, value);
        remove => Events.RemoveHandler(s_queryAccessibilityHelpEvent, value);
    }

    /// <summary>
    ///  Occurs when the control is double clicked.
    /// </summary>
    [SRCategory(nameof(SR.CatAction))]
    [SRDescription(nameof(SR.ControlOnDoubleClickDescr))]
    public event EventHandler? DoubleClick
    {
        add => Events.AddHandler(s_doubleClickEvent, value);
        remove => Events.RemoveHandler(s_doubleClickEvent, value);
    }

    /// <summary>
    ///  Occurs when the control is entered.
    /// </summary>
    [SRCategory(nameof(SR.CatFocus))]
    [SRDescription(nameof(SR.ControlOnEnterDescr))]
    public event EventHandler? Enter
    {
        add => Events.AddHandler(s_enterEvent, value);
        remove => Events.RemoveHandler(s_enterEvent, value);
    }

    /// <summary>
    ///  Occurs when the control receives focus.
    /// </summary>
    [SRCategory(nameof(SR.CatFocus))]
    [SRDescription(nameof(SR.ControlOnGotFocusDescr))]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public event EventHandler? GotFocus
    {
        add => Events.AddHandler(s_gotFocusEvent, value);
        remove => Events.RemoveHandler(s_gotFocusEvent, value);
    }

    /// <summary>
    ///  Occurs when a key is pressed down while the control has focus.
    /// </summary>
    [SRCategory(nameof(SR.CatKey))]
    [SRDescription(nameof(SR.ControlOnKeyDownDescr))]
    public event KeyEventHandler? KeyDown
    {
        add => Events.AddHandler(s_keyDownEvent, value);
        remove => Events.RemoveHandler(s_keyDownEvent, value);
    }

    /// <summary>
    ///  Occurs when a key is pressed while the control has focus.
    /// </summary>
    [SRCategory(nameof(SR.CatKey))]
    [SRDescription(nameof(SR.ControlOnKeyPressDescr))]
    public event KeyPressEventHandler? KeyPress
    {
        add => Events.AddHandler(s_keyPressEvent, value);
        remove => Events.RemoveHandler(s_keyPressEvent, value);
    }

    /// <summary>
    ///  Occurs when a key is released while the control has focus.
    /// </summary>
    [SRCategory(nameof(SR.CatKey))]
    [SRDescription(nameof(SR.ControlOnKeyUpDescr))]
    public event KeyEventHandler? KeyUp
    {
        add => Events.AddHandler(s_keyUpEvent, value);
        remove => Events.RemoveHandler(s_keyUpEvent, value);
    }

    [SRCategory(nameof(SR.CatLayout))]
    [SRDescription(nameof(SR.ControlOnLayoutDescr))]
    public event LayoutEventHandler? Layout
    {
        add => Events.AddHandler(s_layoutEvent, value);
        remove => Events.RemoveHandler(s_layoutEvent, value);
    }

    /// <summary>
    ///  Occurs when the control is left.
    /// </summary>
    [SRCategory(nameof(SR.CatFocus))]
    [SRDescription(nameof(SR.ControlOnLeaveDescr))]
    public event EventHandler? Leave
    {
        add => Events.AddHandler(s_leaveEvent, value);
        remove => Events.RemoveHandler(s_leaveEvent, value);
    }

    /// <summary>
    ///  Occurs when the control loses focus.
    /// </summary>
    [SRCategory(nameof(SR.CatFocus))]
    [SRDescription(nameof(SR.ControlOnLostFocusDescr))]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public event EventHandler? LostFocus
    {
        add => Events.AddHandler(s_lostFocusEvent, value);
        remove => Events.RemoveHandler(s_lostFocusEvent, value);
    }

    /// <summary>
    ///  Occurs when the control is mouse clicked.
    /// </summary>
    [SRCategory(nameof(SR.CatAction))]
    [SRDescription(nameof(SR.ControlOnMouseClickDescr))]
    public event MouseEventHandler? MouseClick
    {
        add => Events.AddHandler(s_mouseClickEvent, value);
        remove => Events.RemoveHandler(s_mouseClickEvent, value);
    }

    /// <summary>
    ///  Occurs when the control is mouse double clicked.
    /// </summary>
    [SRCategory(nameof(SR.CatAction))]
    [SRDescription(nameof(SR.ControlOnMouseDoubleClickDescr))]
    public event MouseEventHandler? MouseDoubleClick
    {
        add => Events.AddHandler(s_mouseDoubleClickEvent, value);
        remove => Events.RemoveHandler(s_mouseDoubleClickEvent, value);
    }

    /// <summary>
    ///  Occurs when the control loses mouse Capture.
    /// </summary>
    [SRCategory(nameof(SR.CatAction))]
    [SRDescription(nameof(SR.ControlOnMouseCaptureChangedDescr))]
    public event EventHandler? MouseCaptureChanged
    {
        add => Events.AddHandler(s_mouseCaptureChangedEvent, value);
        remove => Events.RemoveHandler(s_mouseCaptureChangedEvent, value);
    }

    /// <summary>
    ///  Occurs when the mouse pointer is over the control and a mouse button is
    ///  pressed.
    /// </summary>
    [SRCategory(nameof(SR.CatMouse))]
    [SRDescription(nameof(SR.ControlOnMouseDownDescr))]
    public event MouseEventHandler? MouseDown
    {
        add => Events.AddHandler(s_mouseDownEvent, value);
        remove => Events.RemoveHandler(s_mouseDownEvent, value);
    }

    /// <summary>
    ///  Occurs when the mouse pointer enters the control.
    /// </summary>
    [SRCategory(nameof(SR.CatMouse))]
    [SRDescription(nameof(SR.ControlOnMouseEnterDescr))]
    public event EventHandler? MouseEnter
    {
        add => Events.AddHandler(s_mouseEnterEvent, value);
        remove => Events.RemoveHandler(s_mouseEnterEvent, value);
    }

    /// <summary>
    ///  Occurs when the mouse pointer leaves the control.
    /// </summary>
    [SRCategory(nameof(SR.CatMouse))]
    [SRDescription(nameof(SR.ControlOnMouseLeaveDescr))]
    public event EventHandler? MouseLeave
    {
        add => Events.AddHandler(s_mouseLeaveEvent, value);
        remove => Events.RemoveHandler(s_mouseLeaveEvent, value);
    }

    /// <summary>
    ///  Occurs when the Dpi resolution of the screen this control is displayed on changes,
    ///  either when the top level window is moved between monitors or when the OS settings are changed.
    ///  This event is raised before the top level parent window receives WM_DPICHANGED message.
    /// </summary>
    [SRCategory(nameof(SR.CatLayout))]
    [SRDescription(nameof(SR.ControlOnDpiChangedBeforeParentDescr))]
    public event EventHandler? DpiChangedBeforeParent
    {
        add => Events.AddHandler(s_dpiChangedBeforeParentEvent, value);
        remove => Events.RemoveHandler(s_dpiChangedBeforeParentEvent, value);
    }

    /// <summary>
    ///  Occurs when the Dpi resolution of the screen this control is displayed on changes,
    ///  either when the top level window is moved between monitors or when the OS settings are changed.
    ///  This message is received after the top level parent window receives WM_DPICHANGED message.
    /// </summary>
    [SRCategory(nameof(SR.CatLayout))]
    [SRDescription(nameof(SR.ControlOnDpiChangedAfterParentDescr))]
    public event EventHandler? DpiChangedAfterParent
    {
        add => Events.AddHandler(s_dpiChangedAfterParentEvent, value);
        remove => Events.RemoveHandler(s_dpiChangedAfterParentEvent, value);
    }

    /// <summary>
    ///  Occurs when the mouse pointer hovers over the control.
    /// </summary>
    [SRCategory(nameof(SR.CatMouse))]
    [SRDescription(nameof(SR.ControlOnMouseHoverDescr))]
    public event EventHandler? MouseHover
    {
        add => Events.AddHandler(s_mouseHoverEvent, value);
        remove => Events.RemoveHandler(s_mouseHoverEvent, value);
    }

    /// <summary>
    ///  Occurs when the mouse pointer is moved over the control.
    /// </summary>
    [SRCategory(nameof(SR.CatMouse))]
    [SRDescription(nameof(SR.ControlOnMouseMoveDescr))]
    public event MouseEventHandler? MouseMove
    {
        add => Events.AddHandler(s_mouseMoveEvent, value);
        remove => Events.RemoveHandler(s_mouseMoveEvent, value);
    }

    /// <summary>
    ///  Occurs when the mouse pointer is over the control and a mouse button is released.
    /// </summary>
    [SRCategory(nameof(SR.CatMouse))]
    [SRDescription(nameof(SR.ControlOnMouseUpDescr))]
    public event MouseEventHandler? MouseUp
    {
        add => Events.AddHandler(s_mouseUpEvent, value);
        remove => Events.RemoveHandler(s_mouseUpEvent, value);
    }

    /// <summary>
    ///  Occurs when the mouse wheel moves while the control has focus.
    /// </summary>
    [SRCategory(nameof(SR.CatMouse))]
    [SRDescription(nameof(SR.ControlOnMouseWheelDescr))]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public event MouseEventHandler? MouseWheel
    {
        add => Events.AddHandler(s_mouseWheelEvent, value);
        remove => Events.RemoveHandler(s_mouseWheelEvent, value);
    }

    /// <summary>
    ///  Occurs when the control is moved.
    /// </summary>
    [SRCategory(nameof(SR.CatLayout))]
    [SRDescription(nameof(SR.ControlOnMoveDescr))]
    public event EventHandler? Move
    {
        add => Events.AddHandler(s_moveEvent, value);
        remove => Events.RemoveHandler(s_moveEvent, value);
    }

    /// <summary>
    ///  Raised to preview a key down event
    /// </summary>
    [SRCategory(nameof(SR.CatKey))]
    [SRDescription(nameof(SR.PreviewKeyDownDescr))]
    public event PreviewKeyDownEventHandler? PreviewKeyDown
    {
        add => Events.AddHandler(s_previewKeyDownEvent, value);
        remove => Events.RemoveHandler(s_previewKeyDownEvent, value);
    }

    /// <summary>
    ///  Occurs when the control is resized.
    /// </summary>
    [SRCategory(nameof(SR.CatLayout))]
    [SRDescription(nameof(SR.ControlOnResizeDescr))]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public event EventHandler? Resize
    {
        add => Events.AddHandler(s_resizeEvent, value);
        remove => Events.RemoveHandler(s_resizeEvent, value);
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.ControlOnChangeUICuesDescr))]
    public event UICuesEventHandler? ChangeUICues
    {
        add => Events.AddHandler(s_changeUICuesEvent, value);
        remove => Events.RemoveHandler(s_changeUICuesEvent, value);
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.ControlOnStyleChangedDescr))]
    public event EventHandler? StyleChanged
    {
        add => Events.AddHandler(s_styleChangedEvent, value);
        remove => Events.RemoveHandler(s_styleChangedEvent, value);
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.ControlOnSystemColorsChangedDescr))]
    public event EventHandler? SystemColorsChanged
    {
        add => Events.AddHandler(s_systemColorsChangedEvent, value);
        remove => Events.RemoveHandler(s_systemColorsChangedEvent, value);
    }

    /// <summary>
    ///  Occurs when the control is validating.
    /// </summary>
    [SRCategory(nameof(SR.CatFocus))]
    [SRDescription(nameof(SR.ControlOnValidatingDescr))]
    public event CancelEventHandler? Validating
    {
        add => Events.AddHandler(s_validatingEvent, value);
        remove => Events.RemoveHandler(s_validatingEvent, value);
    }

    /// <summary>
    ///  Occurs when the control is done validating.
    /// </summary>
    [SRCategory(nameof(SR.CatFocus))]
    [SRDescription(nameof(SR.ControlOnValidatedDescr))]
    public event EventHandler? Validated
    {
        add => Events.AddHandler(s_validatedEvent, value);
        remove => Events.RemoveHandler(s_validatedEvent, value);
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected internal void AccessibilityNotifyClients(AccessibleEvents accEvent, int childID)
    {
        AccessibilityNotifyClients(accEvent, -4, childID);
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected void AccessibilityNotifyClients(AccessibleEvents accEvent, int objectID, int childID)
    {
        if (IsHandleCreated && !AppContextSwitches.NoClientNotifications)
        {
            AccessibilityObject.NotifyClients(accEvent, childID);
        }
    }

    /// <summary>
    ///  Assigns a new parent control. Sends out the appropriate property change
    ///  notifications for properties that are affected by the change of parent.
    /// </summary>
    internal virtual void AssignParent(Control? value)
    {
        // Adopt the parent's required scaling bits
        if (value is not null)
        {
            RequiredScalingEnabled = value.RequiredScalingEnabled;
        }

        if (CanAccessProperties)
        {
            // Store the old values for these properties
            Font oldFont = Font;
            Color oldForeColor = ForeColor;
            Color oldBackColor = BackColor;
            RightToLeft oldRtl = RightToLeft;
            bool oldEnabled = Enabled;
            bool oldVisible = Visible;
            VisualStylesMode oldEffectiveVisualStylesMode = EffectiveVisualStylesMode;

            // Update the parent
            _parent = value;
            OnParentChanged(EventArgs.Empty);

            if (GetAnyDisposingInHierarchy())
            {
                return;
            }

            // Compare property values with new parent to old values
            if (oldEnabled != Enabled)
            {
                OnEnabledChanged(EventArgs.Empty);
            }

            // When a control seems to be going from invisible -> visible,
            // yet its parent is being set to null and it's not top level, do not raise OnVisibleChanged.
            bool newVisible = Visible;

            if (oldVisible != newVisible && !(!oldVisible && newVisible && _parent is null && !GetTopLevel()))
            {
                OnVisibleChanged(EventArgs.Empty);
            }

            if (!oldFont.Equals(Font))
            {
                OnFontChanged(EventArgs.Empty);
            }

            if (!oldForeColor.Equals(ForeColor))
            {
                OnForeColorChanged(EventArgs.Empty);
            }

            if (!oldBackColor.Equals(BackColor))
            {
                OnBackColorChanged(EventArgs.Empty);
            }

            if (oldRtl != RightToLeft)
            {
                OnRightToLeftChanged(EventArgs.Empty);
            }

            if (oldEffectiveVisualStylesMode != EffectiveVisualStylesMode)
            {
                RaiseVisualStylesModeChanged(oldEffectiveVisualStylesMode, EffectiveVisualStylesMode);
            }

            if (!Properties.ContainsKey(s_bindingManagerProperty) && Created)
            {
                // We do not want to call our parent's BindingContext property here.
                // We have no idea if us or any of our children are using data binding,
                // and invoking the property would just create the binding manager, which
                // we don't need. We just blindly notify that the binding manager has
                // changed, and if anyone cares, they will do the comparison at that time.
                OnBindingContextChanged(EventArgs.Empty);
            }
        }
        else
        {
            _parent = value;
            OnParentChanged(EventArgs.Empty);
        }

        SetState(States.CheckedHost, false);

        _forceAnchorCalculations = AppContextSwitches.AnchorLayoutV2; // Parent has changed. AnchorsInfo should be recalculated.
        try
        {
            ParentInternal?.LayoutEngine.InitLayout(this, BoundsSpecified.All);
        }
        finally
        {
            _forceAnchorCalculations = false;
        }
    }

    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.ControlOnParentChangedDescr))]
    public event EventHandler? ParentChanged
    {
        add => Events.AddHandler(s_parentEvent, value);
        remove => Events.RemoveHandler(s_parentEvent, value);
    }

    internal void BeginUpdateInternal()
    {
        int updateCount = Properties.GetValueOrDefault(s_updateCountProperty, 0);

        Properties.AddOrRemoveValue(
            s_updateCountProperty,
            updateCount + 1,
            defaultValue: 0);
    }

    /// <summary>
    ///  Specifies whether this control can process the mnemonic or not. A condition to process a mnemonic is that
    ///  all controls in the parent chain can do it too, but since the semantics for this function can be overridden,
    ///  we need to call the method on the parent 'recursively' (not exactly since it is not necessarily the same method).
    /// </summary>
    internal virtual bool CanProcessMnemonic() =>
        Enabled && Visible && (_parent is null || _parent.CanProcessMnemonic());

    // Package scope to allow AxHost to override
    internal virtual bool CanSelectCore()
    {
        if ((_controlStyle & ControlStyles.Selectable) != ControlStyles.Selectable)
        {
            return false;
        }

        for (Control? ctl = this; ctl is not null; ctl = ctl._parent)
        {
            if (!ctl.Enabled || !ctl.Visible)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///  Searches the parent/owner tree for bottom to find any instance
    ///  of toFind in the parent/owner tree.
    /// </summary>
    internal static void CheckParentingCycle(Control? bottom, Control? toFind)
    {
        Form? lastOwner = null;
        Control? lastParent = null;

        for (Control? ctl = bottom; ctl is not null; ctl = ctl.ParentInternal)
        {
            lastParent = ctl;
            if (ctl == toFind)
            {
                throw new ArgumentException(SR.CircularOwner);
            }
        }

        if (lastParent is not null)
        {
            if (lastParent is Form f)
            {
                for (Form? form = f; form is not null; form = form.OwnerInternal)
                {
                    lastOwner = form;
                    if (form == toFind)
                    {
                        throw new ArgumentException(SR.CircularOwner);
                    }
                }
            }
        }

        if (lastOwner is not null)
        {
            if (lastOwner.ParentInternal is not null)
            {
                CheckParentingCycle(lastOwner.ParentInternal, toFind);
            }
        }
    }

    private void ChildGotFocus(Control child)
    {
        if (IsActiveX)
        {
            ActiveXOnFocus(true);
        }

        _parent?.ChildGotFocus(child);
    }

    /// <summary>
    ///  Verifies if a control is a child of this control.
    /// </summary>
    public bool Contains([NotNullWhen(true)] Control? ctl)
    {
        while (ctl is not null)
        {
            ctl = ctl.ParentInternal;
            if (ctl is null)
            {
                return false;
            }

            if (ctl == this)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///  Constructs a new instance of the accessibility object for this control. Subclasses
    ///  should not call base.CreateAccessibilityObject.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual AccessibleObject CreateAccessibilityInstance()
    {
        return new ControlAccessibleObject(this);
    }

    /// <summary>
    ///  Constructs the new instance of the Controls collection objects. Subclasses
    ///  should not call base.CreateControlsInstance.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual ControlCollection CreateControlsInstance()
    {
        return new ControlCollection(this);
    }

    internal bool EndUpdateInternal() => EndUpdateInternal(invalidate: true);

    internal bool EndUpdateInternal(bool invalidate)
    {
        int updateCount = Properties.GetValueOrDefault(s_updateCountProperty, 0);

        if (updateCount > 0)
        {
            updateCount--;

            Properties.AddOrRemoveValue(
                s_updateCountProperty,
                updateCount,
                defaultValue: 0);

            if (updateCount == 0 && IsHandleCreated)
            {

                if (invalidate)
                {
                    Invalidate();
                }
            }

            return true;
        }
        else
        {
            return false;
        }
    }

    /// <summary>
    ///  Retrieves the form that this control is on. The control's parent may not be the same as the form.
    /// </summary>
    public Form? FindForm()
    {
        Control? current = this;
        while (current is not null and not Form)
        {
            current = current.ParentInternal;
        }

        return (Form?)current;
    }

    protected bool GetTopLevel() => (_state & States.TopLevel) != 0;

    /// <summary>
    ///  Raises the event associated with key with the event data of
    ///  e and a sender of this control.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected void RaiseKeyEvent(object key, KeyEventArgs e)
    {
        ((KeyEventHandler?)Events[key])?.Invoke(this, e);
    }

    /// <summary>
    ///  Raises the event associated with key with the event data of
    ///  e and a sender of this control.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected void RaiseMouseEvent(object key, MouseEventArgs e)
    {
        ((MouseEventHandler?)Events[key])?.Invoke(this, e);
    }

    /// <summary>
    ///  Attempts to set focus to this control.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public bool Focus()
    {
        // Call the internal method (which form overrides). A request made while a mouse press is dispatched is recorded,
        // so that the base mouse down does not ask again (and validate twice) when it was refused.
        NTNoteFocusRequest();
        return FocusInternal();
    }

    // GetPreferredSize and SetBoundsCore call this method to allow controls to self impose
    // constraints on their size.
    internal Size ApplySizeConstraints(int width, int height)
    {
        return ApplyBoundsConstraints(0, 0, width, height).Size;
    }

    // GetPreferredSize and SetBoundsCore call this method to allow controls to self impose
    // constraints on their size.
    internal Size ApplySizeConstraints(Size proposedSize)
    {
        return ApplyBoundsConstraints(0, 0, proposedSize.Width, proposedSize.Height).Size;
    }

    internal virtual Rectangle ApplyBoundsConstraints(int suggestedX, int suggestedY, int proposedWidth, int proposedHeight)
    {
        // COMPAT: in Everett we would allow you to set negative values in pre-handle mode
        // in Whidbey, if you've set Min/Max size we will constrain you to 0,0. Everett apps didn't
        // have min/max size on control, which is why this works.
        if (MaximumSize != Size.Empty || MinimumSize != Size.Empty)
        {
            Size maximumSize = LayoutUtils.ConvertZeroToUnbounded(MaximumSize);
            Rectangle newBounds = new(suggestedX, suggestedY, 0, 0)
            {
                // Clip the size to maximum and inflate it to minimum as necessary.
                Size = LayoutUtils.IntersectSizes(new Size(proposedWidth, proposedHeight), maximumSize)
            };
            newBounds.Size = LayoutUtils.UnionSizes(newBounds.Size, MinimumSize);

            return newBounds;
        }

        return new Rectangle(suggestedX, suggestedY, proposedWidth, proposedHeight);
    }

    /// <summary>
    ///  Retrieves the child control that is located at the specified client coordinates.
    /// </summary>
    public Control? GetChildAtPoint(Point pt, GetChildAtPointSkip skipValue)
    {
        int value = (int)skipValue;

        // Since this is a flags enumeration the only way to validate skipValue is by checking if its within the range.
        if (value is < 0 or > 7)
        {
            throw new InvalidEnumArgumentException(nameof(skipValue), value, typeof(GetChildAtPointSkip));
        }

        // ChildWindowFromPointEx: only the direct children are considered.
        if (ChildControls is { } children)
        {
            for (int i = 0; i < children.Count; i++)
            {
                Control child = children[i];
                if (!child.Bounds.Contains(pt)
                    || ((skipValue & GetChildAtPointSkip.Invisible) != 0 && !child.Visible)
                    || ((skipValue & GetChildAtPointSkip.Disabled) != 0 && !child.Enabled)
                    || ((skipValue & GetChildAtPointSkip.Transparent) != 0 && child.BackColor.A == 0))
                {
                    continue;
                }

                return child;
            }
        }

        return null;
    }

    /// <summary>
    ///  Retrieves the child control that is located at the specified client coordinates.
    /// </summary>
    public Control? GetChildAtPoint(Point pt) => GetChildAtPoint(pt, GetChildAtPointSkip.None);

    /// <summary>
    ///  Returns the closest ContainerControl in the control's chain of parent controls and forms.
    /// </summary>
    public IContainerControl? GetContainerControl()
    {
        // Refer to IsContainerControl property for more details.
        Control? c = IsContainerControl ? ParentInternal : this;

        while (c is not null && !IsFocusManagingContainerControl(c))
        {
            c = c.ParentInternal;
        }

        return (IContainerControl?)c;
    }

    private static bool IsFocusManagingContainerControl(Control ctl)
    {
        return ((ctl._controlStyle & ControlStyles.ContainerControl) == ControlStyles.ContainerControl && ctl is IContainerControl);
    }

    /// <summary>
    ///  This new Internal method checks the updateCount to signify that the control is within the "BeginUpdate"
    ///  and "EndUpdate" cycle. Check out : for usage of this. The TreeView tries to ForceUpdate the scrollbars
    ///  by calling "WM_SETREDRAW" even if the control in "Begin - End" update cycle. Using this Function we can guard
    ///  against repetitively redrawing the control.
    /// </summary>
    internal bool IsUpdating()
        => Properties.GetValueOrDefault(s_updateCountProperty, 0) > 0;

    /// <summary>
    ///  This is a helper method that is called by ScaleControl to retrieve the bounds
    ///  that the control should be scaled by. You may override this method if you
    ///  wish to reuse ScaleControl's scaling logic but you need to supply your own
    ///  bounds. The default implementation returns scaled bounds that take into
    ///  account the BoundsSpecified, whether the control is top level, and whether
    ///  the control is fixed width or auto size, and any adornments the control may have.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual Rectangle GetScaledBounds(Rectangle bounds, SizeF factor, BoundsSpecified specified)
    {
        float dx = factor.Width;
        float dy = factor.Height;

        int sx = bounds.X;
        int sy = bounds.Y;

        // Don't reposition top level controls. Also, if we're in
        // design mode, don't reposition the root component.

        if (!GetState(States.TopLevel) && !(
            Site is { } site
            && site.DesignMode
            && site.TryGetService(out IDesignerHost? host)
            && host.RootComponent == this))
        {
            if ((specified & BoundsSpecified.X) != 0)
            {
                sx = (int)Math.Round(bounds.X * dx);
            }

            if ((specified & BoundsSpecified.Y) != 0)
            {
                sy = (int)Math.Round(bounds.Y * dy);
            }
        }

        int sw = bounds.Width;
        int sh = bounds.Height;

        // We should not include the window adornments in our calculation,
        // because windows scales them for us.
        // The non-client area is not scaled.
        Size adornmentsBeforeDpiChange = SizeFromClientSizeInternal(Size.Empty);
        Size adornmentsAfterDpiChange = adornmentsBeforeDpiChange;

        // Do this even for auto sized controls. They'll "snap back", but it is important to size them in case
        // they are anchored.
        if ((_controlStyle & ControlStyles.FixedWidth) != ControlStyles.FixedWidth && (specified & BoundsSpecified.Width) != 0)
        {
            int localWidth = bounds.Width - adornmentsBeforeDpiChange.Width;
            sw = (int)Math.Round(localWidth * dx) + adornmentsAfterDpiChange.Width;
        }

        if ((_controlStyle & ControlStyles.FixedHeight) != ControlStyles.FixedHeight && (specified & BoundsSpecified.Height) != 0)
        {
            int localHeight = bounds.Height - adornmentsBeforeDpiChange.Height;
            sh = (int)Math.Round(localHeight * dy) + adornmentsAfterDpiChange.Height;
        }

        return new Rectangle(sx, sy, sw, sh);
    }

    internal bool DesiredVisibility => GetState(States.Visible);

    internal bool GetAnyDisposingInHierarchy()
    {
        Control? control = this;
        while (control is not null)
        {
            if (control.Disposing)
            {
                return true;
            }

            control = control.ParentInternal;
        }

        return false;
    }

    /// <summary>
    ///  Returns child controls sorted according to their TabIndex property order. Controls with the same TabIndex
    ///  remain in original relative child index order (= z-order).
    ///
    ///  This version returns a sorted array of control references.
    /// </summary>
    internal Control[] GetChildControlsInTabOrder(bool handleCreatedOnly)
    {
        List<ControlTabOrderHolder> holders = new(Controls.Count);

        foreach (Control c in Controls)
        {
            if (!handleCreatedOnly || c.IsHandleCreated)
            {
                holders.Add(new ControlTabOrderHolder(holders.Count, c.TabIndex, c));
            }
        }

        holders.Sort(ControlTabOrderComparer.Instance);

        Control[] controls = new Control[holders.Count];
        for (int i = 0; i < holders.Count; i++)
        {
            controls[i] = holders[i].Control!;
        }

        return controls;
    }

    internal virtual Control? GetFirstChildControlInTabOrder(bool forward)
    {
        if (ChildControls is not { } children)
        {
            return null;
        }

        Control? found = null;
        if (forward)
        {
            for (int c = 0; c < children.Count; c++)
            {
                if (found is null || found._tabIndex > children[c]._tabIndex)
                {
                    found = children[c];
                }
            }
        }
        else
        {
            // Cycle through the controls in reverse z-order looking for the one with the highest
            // tab index.
            for (int c = children.Count - 1; c >= 0; c--)
            {
                if (found is null || found._tabIndex < children[c]._tabIndex)
                {
                    found = children[c];
                }
            }
        }

        return found;
    }

    /// <summary>
    ///  Gets the control <see cref="Font"/>. If the font is inherited, traverse through the parent hierarchy and
    ///  retrieve the font.
    /// </summary>
    /// <param name="fontDpi">Dpi of the control for which <see cref="Font"/> is evaluated.</param>
    /// <returns>The control's <see cref="Font"/></returns>
    private Font GetCurrentFontAndDpi(out int fontDpi)
    {
        fontDpi = DeviceDpiInternal;

        // If application is in PerMonitorV2 mode and font is scaled when moved between monitors.
        if (ScaledControlFont is not null)
        {
            return ScaledControlFont;
        }

        if (TryGetExplicitlySetFont(out Font? font))
        {
            return font;
        }

        if (ParentInternal is { } parent && parent.CanAccessProperties)
        {
            font = parent.GetCurrentFontAndDpi(out fontDpi);
        }

        if (font is not null)
        {
            return font;
        }

        if (IsActiveX)
        {
            font = ActiveXAmbientFont;
            if (font is not null)
            {
                return font;
            }
        }

        return AmbientPropertiesService?.Font ?? DefaultFont;
    }

    /// <summary>
    ///  Retrieves the next control in the tab order of child controls.
    /// </summary>
    public Control? GetNextControl(Control? ctl, bool forward)
    {
        if (!Contains(ctl))
        {
            ctl = this;
        }

        if (forward)
        {
            if (ChildControls is { } children && children.Count > 0 && (ctl == this || !IsFocusManagingContainerControl(ctl)))
            {
                Control? found = ctl.GetFirstChildControlInTabOrder(forward: true);
                if (found is not null)
                {
                    return found;
                }
            }

            while (ctl != this)
            {
                int targetIndex = ctl!._tabIndex;
                bool hitCtl = false;
                Control? found = null;
                Control? p = ctl._parent;

                // Cycle through the controls in z-order looking for the one with the next highest
                // tab index. Because there can be dups, we have to start with the existing tab index and
                // remember to exclude the current control.
                int parentChildCount = 0;

                ControlCollection? parentChildren = p?.ChildControls;

                if (parentChildren is not null)
                {
                    parentChildCount = parentChildren.Count;
                }

                for (int c = 0; c < parentChildCount; c++)
                {
                    // The logic for this is a bit lengthy, so I have broken it into separate
                    // clauses:

                    // We are not interested in ourself.
                    if (parentChildren![c] != ctl)
                    {
                        // We are interested in controls with >= tab indexes to ctl. We must include those
                        // controls with equal indexes to account for duplicate indexes.
                        if (parentChildren[c]._tabIndex >= targetIndex)
                        {
                            // Check to see if this control replaces the "best match" we've already
                            // found.
                            if (found is null || found._tabIndex > parentChildren[c]._tabIndex)
                            {
                                // Finally, check to make sure that if this tab index is the same as ctl,
                                // that we've already encountered ctl in the z-order. If it isn't the same,
                                // than we're more than happy with it.
                                if (parentChildren[c]._tabIndex != targetIndex || hitCtl)
                                {
                                    found = parentChildren[c];
                                }
                            }
                        }
                    }
                    else
                    {
                        // We track when we have encountered "ctl". We never want to select ctl again, but
                        // we want to know when we've seen it in case we find another control with the same tab index.
                        hitCtl = true;
                    }
                }

                if (found is not null)
                {
                    return found;
                }

                ctl = ctl._parent;
            }
        }
        else
        {
            if (ctl != this)
            {
                int targetIndex = ctl._tabIndex;
                bool hitCtl = false;
                Control? found = null;
                Control? parent = ctl._parent ?? throw new InvalidOperationException(
                    string.Format(SR.ParentPropertyNotSetInGetNextControl, nameof(Parent), ctl));

                ControlCollection? siblings = parent.ChildControls ?? throw new InvalidOperationException(
                    string.Format(SR.ControlsPropertyNotSetInGetNextControl, nameof(Controls), parent));

                int siblingCount = siblings.Count;

                if (siblingCount == 0)
                {
                    throw new InvalidOperationException(string.Format(
                        SR.ControlsCollectionShouldNotBeEmptyInGetNextControl,
                        nameof(Controls),
                        parent));
                }

                // Cycle through the controls in reverse z-order looking for the next lowest tab index. We must
                // start with the same tab index as ctl, because there can be dups.
                for (int c = siblingCount - 1; c >= 0; c--)
                {
                    Control sibling = siblings[c];
                    // The logic for this is a bit lengthy, so I have broken it into separate
                    // clauses:

                    // We are not interested in ourself.
                    if (sibling != ctl)
                    {
                        // We are interested in controls with <= tab indexes to ctl. We must include those
                        // controls with equal indexes to account for duplicate indexes.
                        if (sibling._tabIndex <= targetIndex)
                        {
                            // Check to see if this control replaces the "best match" we've already
                            // found.
                            if (found is null || found._tabIndex < sibling._tabIndex)
                            {
                                // Finally, check to make sure that if this tab index is the same as ctl,
                                // that we've already encountered ctl in the z-order. If it isn't the same,
                                // than we're more than happy with it.
                                if (sibling._tabIndex != targetIndex || hitCtl)
                                {
                                    found = sibling;
                                }
                            }
                        }
                    }
                    else
                    {
                        // We track when we have encountered "ctl". We never want to select ctl again, but
                        // we want to know when we've seen it in case we find another control with the same tab index.
                        hitCtl = true;
                    }
                }

                // If we were unable to find a control we should return the control's parent. However, if that parent is us, return
                // NULL.
                if (found is not null)
                {
                    ctl = found;
                }
                else
                {
                    if (parent == this)
                    {
                        return null;
                    }
                    else
                    {
                        // If we haven't found any siblings, and the control is a ToolStripItem that hosts a control itself,
                        // then we shouldn't return its parent, because it would be the same ToolStrip we're currently at.
                        // Instead, we should return the control that is previous to the current ToolStrip.
                        return ctl.ToolStripControlHost is not null ? GetNextControl(ctl._parent, forward: false) : parent;
                    }
                }
            }

            // We found a control. Walk into this control to find the proper child control within it to select.
            ControlCollection? children = ctl.ChildControls;

            while (children is not null && children.Count > 0 && (ctl == this || !IsFocusManagingContainerControl(ctl)))
            {
                Control? found = ctl.GetFirstChildControlInTabOrder(forward: false);
                if (found is not null)
                {
                    ctl = found;
                    children = ctl.ChildControls;
                }
                else
                {
                    break;
                }
            }
        }

        return ctl == this ? null : ctl;
    }

    /// <summary>
    ///  Retrieves the current value of the specified bit in the control's state.
    /// </summary>
    private protected bool GetState(States flag) => (_state & flag) != 0;

    /// <summary>
    ///  Retrieves the current value of the specified bit in the control's state2.
    /// </summary>
    private protected bool GetExtendedState(ExtendedStates flag) => (_extendedState & flag) != 0;

    /// <summary>
    ///  Retrieves the current value of the specified bit in the control's style.
    ///  This is control style, not the Win32 style of the hWnd.
    /// </summary>
    protected bool GetStyle(ControlStyles flag) => (_controlStyle & flag) == flag;

    /// <summary>
    ///  Hides the control by setting the visible property to false.
    /// </summary>
    public void Hide()
    {
        Visible = false;
    }

    /// <summary>
    ///  Called after the control has been added to another container.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void InitLayout()
    {
        LayoutEngine.InitLayout(this, BoundsSpecified.All);
    }

    /// <summary>
    ///  This method initializes the scaling bits for this control based on the bounds.
    /// </summary>
    private void InitScaling(BoundsSpecified specified)
    {
        _requiredScaling |= (byte)((int)specified & RequiredScalingMask);
    }

    protected void InvokePaint(Control c, PaintEventArgs e)
    {
        c.OnPaint(e);
    }

    protected void InvokePaintBackground(Control c, PaintEventArgs e)
    {
        c.OnPaintBackground(e);
    }

    /// <summary>
    ///  Determines whether the font is explicitly set.
    /// </summary>
    internal bool IsFontSet() => Properties.ContainsKey(s_fontProperty);

    /// <summary>
    ///  Returns <see langword="true"/> if <paramref name="descendant"/> is a descendant of this <see cref="Control"/>.
    /// </summary>
    internal bool IsDescendant(Control? descendant)
    {
        Control? control = descendant;
        while (control is not null)
        {
            if (control == this)
            {
                return true;
            }

            control = control.ParentInternal;
        }

        return false;
    }

    /// <summary>
    ///  Determines if <paramref name="charCode"/> is an input character that the control wants.
    /// </summary>
    /// <remarks>
    ///  <para>
    ///   This method is called during window message pre-processing to determine whether the given input
    ///   character should be pre-processed or sent directly to the control. The pre-processing of a character
    ///   includes checking whether the character is a mnemonic of another control.
    ///   (<see cref="PreProcessControlMessage(ref Message)"/>)
    ///  </para>
    /// </remarks>
    /// <returns>
    ///  'true' if the <paramref name="charCode"/> should be sent directly to the control.
    /// </returns>
    protected virtual bool IsInputChar(char charCode)
    {
        NTDialogCodes mask = charCode == (char)(int)Keys.Tab
            ? NTDialogCodes.WantChars | NTDialogCodes.WantAllKeys | NTDialogCodes.WantTab
            : NTDialogCodes.WantChars | NTDialogCodes.WantAllKeys;

        return (NTDialogCode & mask) != 0;
    }

    /// <summary>
    ///  Determines if <paramref name="keyData"/> is an input key that the control wants.
    /// </summary>
    /// <remarks>
    ///  <para>
    ///   This method is called during window message pre-processing to determine whether the given input key
    ///   should be pre-processed or sent directly to the control.Keys that are pre-processed include TAB, RETURN,
    ///   ESCAPE, and arrow keys. (<see cref="PreProcessControlMessage(ref Message)"/>)
    ///  </para>
    /// </remarks>
    /// <returns>
    ///  'true' if the <paramref name="keyData"/> should be sent directly to the control.
    /// </returns>
    protected virtual bool IsInputKey(Keys keyData)
    {
        if ((keyData & Keys.Alt) == Keys.Alt)
        {
            return false;
        }

        NTDialogCodes mask = NTDialogCodes.WantAllKeys;
        switch (keyData & Keys.KeyCode)
        {
            case Keys.Tab:
                mask = NTDialogCodes.WantAllKeys | NTDialogCodes.WantTab;
                break;
            case Keys.Left:
            case Keys.Right:
            case Keys.Up:
            case Keys.Down:
                mask = NTDialogCodes.WantAllKeys | NTDialogCodes.WantArrows;
                break;
        }

        return IsHandleCreated
            && (NTDialogCode & mask) != 0;
    }

    /// <summary>
    ///  Determines if <paramref name="charCode"/> is the mnemonic character in <paramref name="text"/>.
    ///  The mnemonic character is the character immediately following the first
    ///  instance of "&amp;" in text
    /// </summary>
    public static bool IsMnemonic(char charCode, string? text)
    {
        // Special case handling:
        if (charCode == '&')
        {
            return false;
        }

        if (text is not null)
        {
            int pos = -1; // start with -1 to handle double &'s
            char c2 = char.ToUpper(charCode, CultureInfo.CurrentCulture);
            for (; ; )
            {
                if (pos + 1 >= text.Length)
                {
                    break;
                }

                pos = text.IndexOf('&', pos + 1) + 1;
                if (pos <= 0 || pos >= text.Length)
                {
                    break;
                }

                char c1 = char.ToUpper(text[pos], CultureInfo.CurrentCulture);

                if (c1 == c2 || char.ToLower(c1, CultureInfo.CurrentCulture) == char.ToLower(c2, CultureInfo.CurrentCulture))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Checks if this is a container control and will be scaled by parent.
    private static bool IsScaledByParent(Control control)
    {
        Control? parentControl = control.Parent;
        while (parentControl is not null and not ContainerControl)
        {
            parentControl = parentControl.Parent;
        }

        return parentControl is ContainerControl;
    }

    /// <summary>
    ///  Transforms an integer coordinate from logical to device units by scaling it for the current DPI
    ///  and rounding down to the nearest integer value.
    /// </summary>
    public int LogicalToDeviceUnits(int value) => ScaleHelper.ScaleToDpi(value, DeviceDpi);

    /// <summary>
    ///  Transforms size from logical to device units by scaling it for the current
    ///  Dpi and rounding down to the nearest integer value for width and height.
    /// </summary>
    /// <param name="value"> size to be scaled</param>
    /// <returns> scaled size</returns>
    public Size LogicalToDeviceUnits(Size value) => ScaleHelper.ScaleToDpi(value, DeviceDpi);

    /// <summary>
    ///  Propagates the invalidation event, notifying the control that
    ///  some part of it is being invalidated and will subsequently need
    ///  to repaint.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void NotifyInvalidate(Rectangle invalidatedArea)
    {
        OnInvalidated(new InvalidateEventArgs(invalidatedArea));
    }

    /// <summary>
    ///  Called by the NativeWindow callback when an exception is caught.
    /// </summary>
    /// <returns>true, when the exception has been handled; otherwise, false.</returns>
    /// <remarks>
    ///  <para>
    ///   This will usually be rerouted to the <see cref="Application.ThreadException"/>, but in certain
    ///   (async) scenarios, it makes more sense to catch the exception on the control or form that caused it.
    ///  </para>
    ///  <para>
    ///   Example: When a form throws an exception inside of Form.OnLoad, and the scenario needs to be gracefully handled
    ///   when another form shows the erroneous form. In that case, you cannot directly catch the exception.
    ///  </para>
    ///  <para>
    ///   It gets marshalled down to <see cref="Application.ThreadException"/>, which is an extreme
    ///   discoverability issue and the root cause for many WinForms apps crashing unexpectedly.
    ///  </para>
    /// </remarks>
    private protected virtual bool SuppressApplicationOnThreadException(Exception ex) => false;

    // Used by form to notify the control that it is validating.
    private bool NotifyValidating()
    {
        CancelEventArgs ev = new();
        OnValidating(ev);
        return ev.Cancel;
    }

    // Used by form to notify the control that it has been validated.
    private void NotifyValidated()
    {
        OnValidated(EventArgs.Empty);
    }

    /// <summary>
    ///  Raises the <see cref="Click"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected void InvokeOnClick(Control? toInvoke, EventArgs e)
    {
        toInvoke?.OnClick(e);
    }

    protected virtual void OnAutoSizeChanged(EventArgs e)
    {
        if (Events[s_autoSizeChangedEvent] is EventHandler eh)
        {
            eh(this, e);
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnBackColorChanged(EventArgs e)
    {
        if (GetAnyDisposingInHierarchy())
        {
            return;
        }


        Invalidate();

        if (Events[s_backColorEvent] is EventHandler eh)
        {
            eh(this, e);
        }

        if (ChildControls is { } children)
        {
            for (int i = 0; i < children.Count; i++)
            {
                children[i].OnParentBackColorChanged(e);
            }
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnBackgroundImageChanged(EventArgs e)
    {
        if (GetAnyDisposingInHierarchy())
        {
            return;
        }

        Invalidate();

        if (Events[s_backgroundImageEvent] is EventHandler eh)
        {
            eh(this, e);
        }

        if (ChildControls is { } children)
        {
            for (int i = 0; i < children.Count; i++)
            {
                children[i].OnParentBackgroundImageChanged(e);
            }
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnBackgroundImageLayoutChanged(EventArgs e)
    {
        if (GetAnyDisposingInHierarchy())
        {
            return;
        }

        Invalidate();

        if (Events[s_backgroundImageLayoutEvent] is EventHandler eh)
        {
            eh(this, e);
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnBindingContextChanged(EventArgs e)
    {
        if (Properties.ContainsKey(s_bindingsProperty))
        {
            if (!Binding.IsSupported)
            {
                throw new NotSupportedException(SR.BindingNotSupported);
            }

            UpdateBindings();
        }

        if (Events[s_bindingContextEvent] is EventHandler eh)
        {
            eh(this, e);
        }

        if (ChildControls is { } children)
        {
            for (int i = 0; i < children.Count; i++)
            {
                children[i].OnParentBindingContextChanged(e);
            }
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnCausesValidationChanged(EventArgs e)
    {
        if (Events[s_causesValidationEvent] is EventHandler eh)
        {
            eh(this, e);
        }
    }

    /// <summary>
    ///  Called when a child is about to resume its layout. The default implementation
    ///  calls OnChildLayoutResuming on the parent.
    /// </summary>
    internal virtual void OnChildLayoutResuming(Control child, bool performLayout)
    {
        ParentInternal?.OnChildLayoutResuming(child, performLayout);
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnContextMenuStripChanged(EventArgs e)
    {
        if (Events[s_contextMenuStripEvent] is EventHandler eh)
        {
            eh(this, e);
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnCursorChanged(EventArgs e)
    {
        if (Events[s_cursorEvent] is EventHandler eh)
        {
            eh(this, e);
        }

        if (ChildControls is { } children)
        {
            for (int i = 0; i < children.Count; i++)
            {
                children[i].OnParentCursorChanged(e);
            }
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnDataContextChanged(EventArgs e)
    {
        if (GetAnyDisposingInHierarchy())
        {
            return;
        }

        if (Events[s_dataContextEvent] is EventHandler eventHandler)
        {
            eventHandler(this, e);
        }

        if (ChildControls is { } children)
        {
            for (int i = 0; i < children.Count; i++)
            {
                children[i].OnParentDataContextChanged(e);
            }
        }
    }

    /// <summary>
    ///  Raises the <see cref="VisualStylesModeChanged"/> event and applies the required rendering,
    ///  non-client, and layout updates.
    /// </summary>
    /// <param name="e">An <see cref="EventArgs"/> that contains the event data.</param>
    /// <remarks>
    ///  <para>
    ///   Inheriting classes should call <see langword="base"/>.<see cref="OnVisualStylesModeChanged(EventArgs)"/>
    ///   so that the control's <see cref="GetVisualStylesModeChangeImpact(VisualStylesMode, VisualStylesMode)"/>
    ///   is honored and ambient child controls are notified.
    ///  </para>
    /// </remarks>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnVisualStylesModeChanged(EventArgs e)
    {
        if (GetAnyDisposingInHierarchy())
        {
            return;
        }

        VisualStylesModeChangeEventArgs? transition = e as VisualStylesModeChangeEventArgs;
        VisualStylesModeChangeImpact impact = transition is null
            ? VisualStylesModeChangeImpact.Repaint
            : GetVisualStylesModeChangeImpact(
                transition.OldEffectiveVisualStylesMode,
                transition.NewEffectiveVisualStylesMode);

        switch (impact)
        {
            case VisualStylesModeChangeImpact.None:
                break;
            case VisualStylesModeChangeImpact.Repaint:
                Invalidate();
                break;
            case VisualStylesModeChangeImpact.NonClientUpdate:
                UpdateStyles();
                RefreshVisualStylesModeNonClientArea();
                Invalidate();
                break;
            case VisualStylesModeChangeImpact.Metrics:
                CommonProperties.xClearPreferredSizeCache(this);
                transition!.RequestLayout(this, this);
                transition.RequestAncestorLayouts(ParentInternal, this);
                UpdateStyles();
                RefreshVisualStylesModeNonClientArea();
                Invalidate();
                break;
            case VisualStylesModeChangeImpact.Recreate:
                CommonProperties.xClearPreferredSizeCache(this);

                // The renderer transition established native-window state that cannot be unwound in
                // place (for example, a modified client area or per-handle baseline), so rebuild the
                // handle. RecreateHandle re-runs handle creation and repaints; when no handle exists
                // yet the pending layout below still applies the new metrics.
                if (IsHandleCreated)
                {
                    RecreateHandle();
                }

                transition!.RequestLayout(this, this);
                transition.RequestAncestorLayouts(ParentInternal, this);
                break;
            default:
                Debug.Fail($"Unexpected {nameof(VisualStylesModeChangeImpact)}: {impact}");
                break;
        }

        if (Events[s_visualStylesModeChangedEvent] is EventHandler eventHandler)
        {
            eventHandler(this, transition is null ? e : EventArgs.Empty);
        }

        if (ChildControls is { } children
            && (transition is null || transition.IsCurrent))
        {
            CascadeVisualStylesModeChanged(children, e, transition);
        }
    }

    private static void CascadeVisualStylesModeChanged(
        Control.ControlCollection children,
        EventArgs e,
        VisualStylesModeChangeEventArgs? transition)
    {
        for (int i = 0; i < children.Count && (transition is null || transition.IsCurrent); i++)
        {
            children[i].OnParentVisualStylesModeChanged(e);
        }
    }

    /// <summary>
    ///  Determines the work this control requires when its effective <see cref="VisualStylesMode"/> changes.
    /// </summary>
    /// <param name="oldMode">The renderer-authoritative mode before the change.</param>
    /// <param name="newMode">The renderer-authoritative mode after the change.</param>
    /// <returns>
    ///  A <see cref="VisualStylesModeChangeImpact"/> value that describes the required change processing.
    /// </returns>
    /// <remarks>
    ///  <para>
    ///   Implementations can consider stable control state such as <c>Multiline</c> or <c>BorderStyle</c>. The
    ///   result must remain stable for the duration of a single change notification.
    ///  </para>
    /// </remarks>
    protected virtual VisualStylesModeChangeImpact GetVisualStylesModeChangeImpact(
        VisualStylesMode oldMode,
        VisualStylesMode newMode)
        => VisualStylesModeChangeImpact.Repaint;

    private void RaiseVisualStylesModeChanged(
        VisualStylesMode oldEffectiveVisualStylesMode,
        VisualStylesMode newEffectiveVisualStylesMode)
    {
        int changeVersion = Properties.GetValueOrDefault(s_visualStylesModeChangeVersionProperty, 0) + 1;
        Properties.AddValue(s_visualStylesModeChangeVersionProperty, changeVersion);

        VisualStylesModeChangeEventArgs e = new(
            this,
            changeVersion,
            oldEffectiveVisualStylesMode,
            newEffectiveVisualStylesMode);

        try
        {
            OnVisualStylesModeChanged(e);
        }
        finally
        {
            e.PerformLayouts();
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnDockChanged(EventArgs e)
    {
        if (Events[s_dockEvent] is EventHandler eh)
        {
            eh(this, e);
        }
    }

    /// <summary>
    ///  Raises the <see cref="Enabled"/> event.
    ///
    ///  Inheriting classes should override this method to handle this event.
    ///  Call base.OnEnabled to send this event to any registered event listeners.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnEnabledChanged(EventArgs e)
    {
        if (GetAnyDisposingInHierarchy())
        {
            return;
        }

        if (IsHandleCreated)
        {
            if (!Enabled && ContainsFocus)
            {
                SelectNextIfFocused();
            }


            // User-paint controls should repaint when their enabled state changes
            if (GetStyle(ControlStyles.UserPaint))
            {
                Invalidate();
                Update();
            }
        }

        if (Events[s_enabledEvent] is EventHandler eh)
        {
            eh(this, e);
        }

        if (ChildControls is { } children)
        {
            for (int i = 0; i < children.Count; i++)
            {
                children[i].OnParentEnabledChanged(e);
            }
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnFontChanged(EventArgs e)
    {
        if (GetAnyDisposingInHierarchy())
        {
            return;
        }

        Invalidate();

        if (Properties.ContainsKey(s_fontHeightProperty))
        {
            Properties.AddValue(s_fontHeightProperty, -1);
        }

        // Cleanup any font handle wrapper.
        DisposeFontHandle();

        if (IsHandleCreated)
        {
            SetWindowFont();
        }

        if (Events[s_fontEvent] is EventHandler eh)
        {
            eh(this, e);
        }

        if (ChildControls is { } children)
        {
            using (new LayoutTransaction(this, this, PropertyNames.Font, resumeLayout: false))
            {
                // This may have changed the sizes of our children.
                for (int i = 0; i < children.Count; i++)
                {
                    children[i].OnParentFontChanged(e);
                }
            }
        }

        LayoutTransaction.DoLayout(this, this, PropertyNames.Font);
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnForeColorChanged(EventArgs e)
    {
        if (GetAnyDisposingInHierarchy())
        {
            return;
        }

        Invalidate();

        if (Events[s_foreColorEvent] is EventHandler eh)
        {
            eh(this, e);
        }

        if (ChildControls is { } children)
        {
            for (int i = 0; i < children.Count; i++)
            {
                children[i].OnParentForeColorChanged(e);
            }
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnRightToLeftChanged(EventArgs e)
    {
        if (GetAnyDisposingInHierarchy())
        {
            return;
        }

        // update the scroll position when the handle has been created
        // MUST SET THIS BEFORE CALLING RecreateHandle!!!
        SetExtendedState(ExtendedStates.SetScrollPosition, true);

        RecreateHandle();

        if (Events[s_rightToLeftEvent] is EventHandler eh)
        {
            eh(this, e);
        }

        if (ChildControls is { } children)
        {
            for (int i = 0; i < children.Count; i++)
            {
                children[i].OnParentRightToLeftChanged(e);
            }
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnParentBackColorChanged(EventArgs e)
    {
        Color backColor = Properties.GetValueOrDefault<Color>(s_backColorProperty);
        if (backColor.IsEmpty)
        {
            OnBackColorChanged(e);
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnParentBackgroundImageChanged(EventArgs e)
    {
        OnBackgroundImageChanged(e);
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnParentBindingContextChanged(EventArgs e)
    {
        if (!Properties.ContainsKey(s_bindingManagerProperty))
        {
            OnBindingContextChanged(e);
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnParentCursorChanged(EventArgs e)
    {
        if (!Properties.ContainsKey(s_cursorProperty))
        {
            OnCursorChanged(e);
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnParentDataContextChanged(EventArgs e)
    {
        if (Properties.ContainsKey(s_dataContextProperty))
        {
            if (Equals(Properties.GetValueOrDefault<object>(s_dataContextProperty), Parent?.DataContext))
            {
                // Same as the parent context, make it ambient by removing it.
                Properties.RemoveValue(s_dataContextProperty);

                // Even though internally we don't store it any longer, and the
                // value we had stored therefore changed, technically the value
                // remains the same, so we don't raise the DataContextChanged event.
                return;
            }
        }

        // In every other case we're going to raise the event.
        OnDataContextChanged(e);
    }

    /// <summary>
    ///  Occurs when the <see cref="VisualStylesMode"/> property of the parent of this control changes.
    /// </summary>
    /// <param name="e">An <see cref="EventArgs"/> that contains the event data.</param>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnParentVisualStylesModeChanged(EventArgs e)
    {
        if (e is VisualStylesModeChangeEventArgs highContrastTransition
            && highContrastTransition.SystemVisualSettingsTransition is not null)
        {
            if (!highContrastTransition.IsCurrent)
            {
                return;
            }

            VisualStylesModeChangeEventArgs transitionForControl =
                highContrastTransition.CreateForControl(this);
            if (transitionForControl.OldEffectiveVisualStylesMode
                != transitionForControl.NewEffectiveVisualStylesMode)
            {
                OnVisualStylesModeChanged(transitionForControl);
            }
            else if (ChildControls is { } children)
            {
                CascadeVisualStylesModeChanged(children, transitionForControl, transitionForControl);
            }

            return;
        }

        VisualStylesModeChangeEventArgs? transition = e as VisualStylesModeChangeEventArgs;
        if (transition is not null
            && (!transition.IsCurrent
                || ParentInternal?.EffectiveVisualStylesMode != transition.NewEffectiveVisualStylesMode))
        {
            return;
        }

        if (Properties.ContainsKey(s_visualStylesModeProperty))
        {
            if (ParentInternal is not { } parent
                || Properties.GetValueOrDefault<VisualStylesMode>(s_visualStylesModeProperty)
                    != parent.UncoercedVisualStylesMode
                || parent.UncoercedVisualStylesMode == parent.EffectiveVisualStylesMode)
            {
                // A local value isolates this subtree from parent changes.
                return;
            }

            VisualStylesMode oldEffectiveVisualStylesMode = EffectiveVisualStylesMode;

            // Inherit the parent's coerced mode when the local value matches its uncoerced mode.
            Properties.RemoveValue(s_visualStylesModeProperty);

            VisualStylesMode newEffectiveVisualStylesMode = EffectiveVisualStylesMode;
            if (oldEffectiveVisualStylesMode == newEffectiveVisualStylesMode)
            {
                return;
            }

            OnVisualStylesModeChanged(
                transition?.CreateForControl(
                    this,
                    oldEffectiveVisualStylesMode,
                    newEffectiveVisualStylesMode)
                ?? e);

            return;
        }

        if (transition is not null)
        {
            VisualStylesModeChangeEventArgs transitionForControl = transition.CreateForControl(this);
            if (transitionForControl.OldEffectiveVisualStylesMode
                != transitionForControl.NewEffectiveVisualStylesMode)
            {
                OnVisualStylesModeChanged(transitionForControl);
            }
            else if (ChildControls is { } children)
            {
                CascadeVisualStylesModeChanged(children, transitionForControl, transitionForControl);
            }

            return;
        }

        OnVisualStylesModeChanged(e);
    }

    /// <summary>
    ///  Carries an effective visual-styles transition through the existing event-argument virtual shape.
    /// </summary>
    /// <remarks>
    ///  <para>
    ///   The instance is private and immutable for mode data, so a nested change cannot overwrite the transition
    ///   observed by its outer notification. Layout requests are accumulated until the outer transition completes.
    ///  </para>
    /// </remarks>
    private sealed class VisualStylesModeChangeEventArgs : EventArgs
    {
        private readonly VisualStylesModeChangeState _state;

        public VisualStylesModeChangeEventArgs(
            Control source,
            int sourceChangeVersion,
            VisualStylesMode oldEffectiveVisualStylesMode,
            VisualStylesMode newEffectiveVisualStylesMode,
            SystemVisualSettingsChangedEventArgs? systemVisualSettingsTransition = null)
            : this(
                new VisualStylesModeChangeState(source, sourceChangeVersion),
                source,
                sourceChangeVersion,
                oldEffectiveVisualStylesMode,
                newEffectiveVisualStylesMode,
                systemVisualSettingsTransition)
        {
        }

        private VisualStylesModeChangeEventArgs(
            VisualStylesModeChangeState state,
            Control control,
            int controlChangeVersion,
            VisualStylesMode oldEffectiveVisualStylesMode,
            VisualStylesMode newEffectiveVisualStylesMode,
            SystemVisualSettingsChangedEventArgs? systemVisualSettingsTransition)
        {
            _state = state;
            Control = control;
            ControlChangeVersion = controlChangeVersion;
            OldEffectiveVisualStylesMode = oldEffectiveVisualStylesMode;
            NewEffectiveVisualStylesMode = newEffectiveVisualStylesMode;
            SystemVisualSettingsTransition = systemVisualSettingsTransition;
        }

        private Control Control { get; }

        private int ControlChangeVersion { get; }

        public VisualStylesMode NewEffectiveVisualStylesMode { get; }

        public VisualStylesMode OldEffectiveVisualStylesMode { get; }

        public SystemVisualSettingsChangedEventArgs? SystemVisualSettingsTransition { get; }

        public bool IsCurrent
            => _state.Source.Properties.GetValueOrDefault(s_visualStylesModeChangeVersionProperty, 0)
                == _state.SourceChangeVersion
                && Control.Properties.GetValueOrDefault(s_visualStylesModeChangeVersionProperty, 0)
                    == ControlChangeVersion;

        public VisualStylesModeChangeEventArgs CreateForControl(Control control)
        {
            if (SystemVisualSettingsTransition is { } systemVisualSettingsTransition)
            {
                return new(
                    _state,
                    control,
                    control.Properties.GetValueOrDefault(s_visualStylesModeChangeVersionProperty, 0),
                    control.GetEffectiveVisualStylesMode(systemVisualSettingsTransition.OldSettings.HighContrastEnabled),
                    control.GetEffectiveVisualStylesMode(systemVisualSettingsTransition.NewSettings.HighContrastEnabled),
                    systemVisualSettingsTransition);
            }

            return CreateForControl(
                control,
                control.GetSupportedVisualStylesMode(OldEffectiveVisualStylesMode),
                control.GetSupportedVisualStylesMode(NewEffectiveVisualStylesMode));
        }

        public VisualStylesModeChangeEventArgs CreateForControl(
            Control control,
            VisualStylesMode oldEffectiveVisualStylesMode,
            VisualStylesMode newEffectiveVisualStylesMode)
            => new(
                _state,
                control,
                control.Properties.GetValueOrDefault(s_visualStylesModeChangeVersionProperty, 0),
                oldEffectiveVisualStylesMode,
                newEffectiveVisualStylesMode,
                systemVisualSettingsTransition: null);

        public void PerformLayouts()
        {
            if (_state.LayoutsPerformed || _state.LayoutRequests is null)
            {
                return;
            }

            _state.LayoutsPerformed = true;

            for (int i = _state.LayoutRequests.Count - 1; i >= 0; i--)
            {
                _state.LayoutRequests[i].Transaction.Dispose();
            }

            _state.LayoutRequests.Sort(
                static (left, right) => GetLayoutDepth(right.Target).CompareTo(GetLayoutDepth(left.Target)));

            foreach (VisualStylesModeLayoutRequest request in _state.LayoutRequests)
            {
                LayoutTransaction.DoLayout(request.Target, request.Cause, PropertyNames.VisualStylesMode);
            }
        }

        public void RequestLayout(Control? target, Control cause)
        {
            if (target is null)
            {
                return;
            }

            _state.LayoutRequests ??= [];

            foreach (VisualStylesModeLayoutRequest request in _state.LayoutRequests)
            {
                if (ReferenceEquals(request.Target, target))
                {
                    return;
                }
            }

            _state.LayoutRequests.Add(new VisualStylesModeLayoutRequest(target, cause));
        }

        public void RequestAncestorLayouts(Control? target, Control cause)
        {
            for (Control? current = target; current is not null; current = current.ParentInternal)
            {
                RequestLayout(current, cause);
            }
        }

        private static int GetLayoutDepth(Control control)
        {
            int depth = 0;

            for (Control? parent = control.ParentInternal; parent is not null; parent = parent.ParentInternal)
            {
                depth++;
            }

            return depth;
        }

        private sealed class VisualStylesModeChangeState(
            Control source,
            int sourceChangeVersion)
        {
            public List<VisualStylesModeLayoutRequest>? LayoutRequests;
            public bool LayoutsPerformed;
            public int SourceChangeVersion { get; } = sourceChangeVersion;
            public Control Source { get; } = source;
        }
    }

    /// <summary>
    ///  Defers one container layout request until all controls in a visual-styles transition have updated.
    /// </summary>
    private sealed class VisualStylesModeLayoutRequest
    {
        public VisualStylesModeLayoutRequest(Control target, Control cause)
        {
            Target = target;
            Cause = cause;
            Transaction = new LayoutTransaction(target, cause, PropertyNames.VisualStylesMode, resumeLayout: false);
        }

        public Control Cause { get; }

        public Control Target { get; }

        public LayoutTransaction Transaction { get; }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnParentEnabledChanged(EventArgs e)
    {
        if (GetState(States.Enabled))
        {
            OnEnabledChanged(e);
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnParentFontChanged(EventArgs e)
    {
        // Container controls that were marked IsDpiChangeScalingRequired had to go through OnFontChanged event
        // Irrespective of the Font status (explicit set or inherit Font). See "WmDpiChangedBeforeParent" for more info.
        var container = this as ContainerControl;

        try
        {
            if (!IsFontSet() || (container is not null && container.IsDpiChangeScalingRequired))
            {
                OnFontChanged(e);
            }
        }
        finally
        {
            container?.IsDpiChangeScalingRequired = false;
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnParentForeColorChanged(EventArgs e)
    {
        Color foreColor = Properties.GetValueOrDefault<Color>(s_foreColorProperty);
        if (foreColor.IsEmpty)
        {
            OnForeColorChanged(e);
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnParentRightToLeftChanged(EventArgs e)
    {
        if (!Properties.TryGetValue(s_rightToLeftProperty, out RightToLeft rightToLeft) || rightToLeft == RightToLeft.Inherit)
        {
            OnRightToLeftChanged(e);
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnParentVisibleChanged(EventArgs e)
    {
        if (DesiredVisibility)
        {
            OnVisibleChanged(e);
        }
    }

    // OnVisibleChanged/OnParentVisibleChanged is not called when a parent becomes invisible
    internal virtual void OnParentBecameInvisible()
    {
        if (DesiredVisibility && ChildControls is { } children)
        {
            // This control became invisible too - notify its children

            for (int i = 0; i < children.Count; i++)
            {
                children[i].OnParentBecameInvisible();
            }
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnTabIndexChanged(EventArgs e)
    {
        if (Events[s_tabIndexEvent] is EventHandler eh)
        {
            eh(this, e);
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnTabStopChanged(EventArgs e)
    {
        if (Events[s_tabStopEvent] is EventHandler eh)
        {
            eh(this, e);
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnTextChanged(EventArgs e)
    {
        if (Events[s_textEvent] is EventHandler eh)
        {
            eh(this, e);
        }
    }

    /// <summary>
    ///  Raises the <see cref="Visible"/> event.
    ///  Inheriting classes should override this method to handle this event.
    ///  Call base.OnVisible to send this event to any registered event listeners.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnVisibleChanged(EventArgs e)
    {
        bool visible = Visible;
        if (visible)
        {
        }

        if (_parent is not null && visible && !Created)
        {
            bool isDisposing = GetAnyDisposingInHierarchy();
            if (!isDisposing)
            {
                // Usually the control is created by now, but in a few corner cases
                // exercised by the PropertyGrid dropdowns, it isn't
                CreateControl();
            }
        }

        if (Events[s_visibleEvent] is EventHandler eh)
        {
            eh(this, e);
        }

        if (ChildControls is { } children)
        {
            for (int i = 0; i < children.Count; i++)
            {
                Control child = children[i];
                if (child.Visible)
                {
                    child.OnParentVisibleChanged(e);
                }

                if (!visible)
                {
                    child.OnParentBecameInvisible();
                }
            }
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnParentChanged(EventArgs e)
    {
        if (Events[s_parentEvent] is EventHandler eh)
        {
            eh(this, e);
        }

        // Inform the control that the topmost control is now an ActiveX control
        if (TopMostParent.IsActiveX)
        {
            OnTopMostActiveXParentChanged(EventArgs.Empty);
        }

    }

    /// <summary>
    ///  Raises the <see cref="Click"/>
    ///  event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnClick(EventArgs e)
    {
        ((EventHandler?)Events[s_clickEvent])?.Invoke(this, e);
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnClientSizeChanged(EventArgs e)
    {
        if (Events[s_clientSizeEvent] is EventHandler eh)
        {
            eh(this, e);
        }
    }

    /// <summary>
    ///  Raises the <see cref="ControlAdded"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnControlAdded(ControlEventArgs e)
    {
        ((ControlEventHandler?)Events[s_controlAddedEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Raises the <see cref="ControlRemoved"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnControlRemoved(ControlEventArgs e)
    {
        ((ControlEventHandler?)Events[s_controlRemovedEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Called when the control is first created.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnCreateControl()
    {
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnLocationChanged(EventArgs e)
    {
        OnMove(e);
        if (Events[s_locationEvent] is EventHandler eh)
        {
            eh(this, e);
        }
    }

    /// <summary>
    ///  Raises the <see cref="DoubleClick"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnDoubleClick(EventArgs e)
    {
        ((EventHandler?)Events[s_doubleClickEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Raises the <see cref="Enter"/> event.
    ///  Inheriting classes should override this method to handle this event.
    ///  Call base.onEnter to send this event to any registered event listeners.
    /// </summary>
    /// <summary>
    ///  Inheriting classes should override this method to handle this event.
    ///  Call base.onDragEnter to send this event to any registered event listeners.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnDragEnter(DragEventArgs drgevent)
    {
        ((DragEventHandler?)Events[s_dragEnterEvent])?.Invoke(this, drgevent);
    }

    /// <summary>
    ///  Inheriting classes should override this method to handle this event.
    ///  Call base.onDragOver to send this event to any registered event listeners.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnDragOver(DragEventArgs drgevent)
    {
        ((DragEventHandler?)Events[s_dragOverEvent])?.Invoke(this, drgevent);
    }

    /// <summary>
    ///  Inheriting classes should override this method to handle this event.
    ///  Call base.onDragLeave to send this event to any registered event listeners.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnDragLeave(EventArgs e)
    {
        ((EventHandler?)Events[s_dragLeaveEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Inheriting classes should override this method to handle this event.
    ///  Call base.onDragDrop to send this event to any registered event listeners.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnDragDrop(DragEventArgs drgevent)
    {
        ((DragEventHandler?)Events[s_dragDropEvent])?.Invoke(this, drgevent);
    }

    /// <summary>
    ///  Inheriting classes should override this method to handle this event.
    ///  Call base.onGiveFeedback to send this event to any registered event listeners.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnGiveFeedback(GiveFeedbackEventArgs gfbevent)
    {
        ((GiveFeedbackEventHandler?)Events[s_giveFeedbackEvent])?.Invoke(this, gfbevent);
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected internal virtual void OnEnter(EventArgs e)
    {
        ((EventHandler?)Events[s_enterEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Raises the <see cref="GotFocus"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected void InvokeGotFocus(Control? toInvoke, EventArgs e)
    {
        if (toInvoke is not null)
        {
            toInvoke.OnGotFocus(e);
            KeyboardToolTipStateMachine.Instance.NotifyAboutGotFocus(toInvoke);
        }
    }

    /// <summary>
    ///  Raises the <see cref="GotFocus"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnGotFocus(EventArgs e)
    {
        if (IsActiveX)
        {
            ActiveXOnFocus(true);
        }

        _parent?.ChildGotFocus(this);

        ((EventHandler?)Events[s_gotFocusEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Inheriting classes should override this method to handle this event.
    ///  Call base.onHelp to send this event to any registered event listeners.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnHelpRequested(HelpEventArgs hevent)
    {
        HelpEventHandler? handler = (HelpEventHandler?)Events[s_helpRequestedEvent];
        if (handler is not null)
        {
            handler(this, hevent);

            // Mark the event as handled so that the event isn't raised for the
            // control's parent.
            hevent?.Handled = true;
        }

        if (hevent is not null && !hevent.Handled)
        {
            ParentInternal?.OnHelpRequested(hevent);
        }
    }

    /// <summary>
    ///  Inheriting classes should override this method to handle this event.
    ///  Call base.OnInvalidate to send this event to any registered event listeners.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnInvalidated(InvalidateEventArgs e)
    {
        // Ask the site to change the view.
        if (IsActiveX)
        {
            ActiveXViewChanged();
        }

        // Transparent control support.
        if (ChildControls is { } children)
        {
            for (int i = 0; i < children.Count; i++)
            {
                children[i].OnParentInvalidated(e);
            }
        }

        ((InvalidateEventHandler?)Events[s_invalidatedEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Raises the <see cref="KeyDown"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnKeyDown(KeyEventArgs e)
    {
        ((KeyEventHandler?)Events[s_keyDownEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Raises the <see cref="KeyPress"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnKeyPress(KeyPressEventArgs e)
    {
        ((KeyPressEventHandler?)Events[s_keyPressEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Raises the <see cref="KeyUp"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnKeyUp(KeyEventArgs e)
    {
        if (OsVersion.IsWindows11_OrGreater()
            && (e.KeyCode.HasFlag(Keys.ControlKey) || e.KeyCode == Keys.Escape))
        {
            KeyboardToolTipStateMachine.HidePersistentTooltip();
        }

        ((KeyEventHandler?)Events[s_keyUpEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Core layout logic. Inheriting controls should override this function to do any custom
    ///  layout logic. It is not necessary to call base.OnLayout, however for normal docking
    ///  and anchoring functions to work, base.OnLayout must be called.
    ///  Raises the <see cref="Layout"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnLayout(LayoutEventArgs levent)
    {
        // Ask the site to change the view.
        if (IsActiveX)
        {
            ActiveXViewChanged();
        }

        ((LayoutEventHandler?)Events[s_layoutEvent])?.Invoke(this, levent);

        bool parentRequiresLayout = LayoutEngine.Layout(this, levent);
        if (parentRequiresLayout && ParentInternal is not null)
        {
            // LayoutEngine.Layout can return true to request that our parent resize us because
            // we did not have enough room for our contents. We can not just call PerformLayout
            // because this container is currently suspended. PerformLayout will check this state
            // flag and PerformLayout on our parent.
            ParentInternal.SetState(States.LayoutIsDirty, true);
        }
    }

    /// <summary>
    ///  Called when the last resume layout call is made. If performLayout is true a layout will
    ///  occur as soon as this call returns. Layout is still suspended when this call is made.
    ///  The default implementation calls OnChildLayoutResuming on the parent, if it exists.
    /// </summary>
    internal virtual void OnLayoutResuming(bool performLayout)
    {
        ParentInternal?.OnChildLayoutResuming(this, performLayout);
    }

    internal virtual void OnLayoutSuspended()
    {
    }

    /// <summary>
    ///  Raises the <see cref="Leave"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected internal virtual void OnLeave(EventArgs e)
    {
        ((EventHandler?)Events[s_leaveEvent])?.Invoke(this, e);
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected void InvokeLostFocus(Control? toInvoke, EventArgs e)
    {
        if (toInvoke is not null)
        {
            toInvoke.OnLostFocus(e);
            KeyboardToolTipStateMachine.Instance.NotifyAboutLostFocus(toInvoke);
        }
    }

    /// <summary>
    ///  Raises the <see cref="LostFocus"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnLostFocus(EventArgs e)
    {
        if (IsActiveX)
        {
            ActiveXOnFocus(false);
        }

        ((EventHandler?)Events[s_lostFocusEvent])?.Invoke(this, e);
    }

    protected virtual void OnMarginChanged(EventArgs e)
    {
        ((EventHandler?)Events[s_marginChangedEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Raises the <see cref="MouseDoubleClick"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnMouseDoubleClick(MouseEventArgs e)
    {
        ((MouseEventHandler?)Events[s_mouseDoubleClickEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Raises the <see cref="OnMouseClick"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnMouseClick(MouseEventArgs e)
    {
        ((MouseEventHandler?)Events[s_mouseClickEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Raises the <see cref="MouseCaptureChanged"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnMouseCaptureChanged(EventArgs e)
    {
        ((EventHandler?)Events[s_mouseCaptureChangedEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Raises the <see cref="MouseDown"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnMouseDown(MouseEventArgs e)
    {
        ((MouseEventHandler?)Events[s_mouseDownEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Raises the <see cref="MouseEnter"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnMouseEnter(EventArgs e)
    {
        ((EventHandler?)Events[s_mouseEnterEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Raises the <see cref="MouseLeave"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnMouseLeave(EventArgs e)
    {
        ((EventHandler?)Events[s_mouseLeaveEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Raises the <see cref="DpiChangedBeforeParent"/> event.
    ///  Occurs when the form is moved to a monitor with a different resolution (number of dots per inch),
    ///  or when scaling level is changed in the windows setting by the user.
    ///  This message is not sent to the top level windows.
    /// </summary>
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    protected virtual void OnDpiChangedBeforeParent(EventArgs e)
    {
        ((EventHandler?)Events[s_dpiChangedBeforeParentEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Raises the <see cref="DpiChangedAfterParent"/> event.
    ///  Occurs when the form is moved to a monitor with a different resolution (number of dots per inch),
    ///  or when scaling level is changed in windows setting by the user.
    ///  This message is not sent to the top level windows.
    /// </summary>
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    protected virtual void OnDpiChangedAfterParent(EventArgs e)
    {
        ((EventHandler?)Events[s_dpiChangedAfterParentEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Raises the <see cref="MouseHover"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnMouseHover(EventArgs e)
    {
        ((EventHandler?)Events[s_mouseHoverEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Raises the <see cref="MouseMove"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnMouseMove(MouseEventArgs e)
    {
        ((MouseEventHandler?)Events[s_mouseMoveEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Raises the <see cref="MouseUp"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnMouseUp(MouseEventArgs e)
    {
        ((MouseEventHandler?)Events[s_mouseUpEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Raises the <see cref="MouseWheel"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnMouseWheel(MouseEventArgs e)
    {
        ((MouseEventHandler?)Events[s_mouseWheelEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Raises the <see cref="Move"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnMove(EventArgs e)
    {
        ((EventHandler?)Events[s_moveEvent])?.Invoke(this, e);

        if (RenderTransparent)
        {
            Invalidate();
        }
    }

    /// <summary>
    ///  Inheriting classes should override this method to handle this event.
    ///  Call base.onPaint to send this event to any registered event listeners.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnPaint(PaintEventArgs e)
    {
        ((PaintEventHandler?)Events[s_paintEvent])?.Invoke(this, e);
    }

    protected virtual void OnPaddingChanged(EventArgs e)
    {
        if (GetStyle(ControlStyles.ResizeRedraw))
        {
            Invalidate();
        }

        ((EventHandler?)Events[s_paddingChangedEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Inheriting classes should override this method to handle the erase background request from windows. It is
    ///  not necessary to call base.OnPaintBackground.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnPaintBackground(PaintEventArgs pevent)
    {
        // We need the true client rectangle as clip rectangle causes problems on "Windows Classic" theme.
        PaintBackground(pevent, ClientRectangle);
    }

    // Transparent control support
    private void OnParentInvalidated(InvalidateEventArgs e)
    {
        if (!RenderTransparent)
        {
            return;
        }

        if (IsHandleCreated)
        {
            // move invalid rect into child space
            Rectangle cliprect = e.InvalidRect;
            Point offs = Location;
            cliprect.Offset(-offs.X, -offs.Y);
            cliprect = Rectangle.Intersect(ClientRectangle, cliprect);

            // if we don't intersect at all, do nothing
            if (cliprect.IsEmpty)
            {
                return;
            }

            Invalidate(cliprect);
        }
    }

    /// <summary>
    ///  Inheriting classes should override this method to handle this event.
    ///  Call base.onQueryContinueDrag to send this event to any registered event listeners.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnQueryContinueDrag(QueryContinueDragEventArgs qcdevent)
    {
        ((QueryContinueDragEventHandler?)Events[s_queryContinueDragEvent])?.Invoke(this, qcdevent);
    }

    /// <summary>
    ///  Raises the <see cref="RegionChanged"/> event when the Region property has changed.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnRegionChanged(EventArgs e)
    {
        if (Events[s_regionChangedEvent] is EventHandler eh)
        {
            eh(this, e);
        }
    }

    /// <summary>
    ///  Raises the <see cref="Resize"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnResize(EventArgs e)
    {
        if ((_controlStyle & ControlStyles.ResizeRedraw) == ControlStyles.ResizeRedraw
            || GetState(States.ExceptionWhilePainting))
        {
            Invalidate();
        }

        LayoutTransaction.DoLayout(this, this, PropertyNames.Bounds);
        ((EventHandler?)Events[s_resizeEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Raises the <see cref="PreviewKeyDown"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnPreviewKeyDown(PreviewKeyDownEventArgs e)
    {
        ((PreviewKeyDownEventHandler?)Events[s_previewKeyDownEvent])?.Invoke(this, e);
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnSizeChanged(EventArgs e)
    {
        OnResize(EventArgs.Empty);

        if (Events[s_sizeEvent] is EventHandler eh)
        {
            eh(this, e);
        }
    }

    /// <summary>
    ///  Raises the <see cref="ChangeUICues"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnChangeUICues(UICuesEventArgs e)
    {
        ((UICuesEventHandler?)Events[s_changeUICuesEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Raises the <see cref="OnStyleChanged"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnStyleChanged(EventArgs e)
    {
        ((EventHandler?)Events[s_styleChangedEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Raises the <see cref="SystemColorsChanged"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnSystemColorsChanged(EventArgs e)
    {
        if (ChildControls is { } children)
        {
            for (int i = 0; i < children.Count; i++)
            {
                children[i].OnSystemColorsChanged(EventArgs.Empty);
            }
        }

        Invalidate();

        ((EventHandler?)Events[s_systemColorsChangedEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Raises the <see cref="Validating"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnValidating(CancelEventArgs e)
    {
        ((CancelEventHandler?)Events[s_validatingEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Raises the <see cref="Validated"/> event.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnValidated(EventArgs e)
    {
        ((EventHandler?)Events[s_validatedEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Invoked when the control handle is created and right before the top level parent control receives a
    ///  WM_DPICHANGED message.
    /// </summary>
    /// <remarks>
    ///  <para>
    ///   This method is an opportunity to rescale any constant sizes, glyphs or bitmaps before re-painting.
    ///  </para>
    /// </remarks>
    /// <param name="deviceDpiOld">The DPI value prior to the change.</param>
    /// <param name="deviceDpiNew">The DPI value after the change.</param>
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void RescaleConstantsForDpi(int deviceDpiOld, int deviceDpiNew)
    {
    }

    /// <summary>
    ///  Find ContainerControl that is the container of this control.
    /// </summary>
    internal ContainerControl? ParentContainerControl
    {
        get
        {
            for (Control? c = ParentInternal; c is not null; c = c.ParentInternal)
            {
                if (c is ContainerControl)
                {
                    return c as ContainerControl;
                }
            }

            return null;
        }
    }

    /// <summary>
    ///  Forces the control to apply layout logic to all of the child controls.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public void PerformLayout()
    {
        if (_cachedLayoutEventArgs is not null)
        {
            PerformLayout(_cachedLayoutEventArgs);
            _cachedLayoutEventArgs = null;

            // we need to be careful
            // about which LayoutEventArgs are used in
            // SuspendLayout, PerformLayout, ResumeLayout() sequences.
            SetExtendedState(ExtendedStates.ClearLayoutArgs, false);
        }
        else
        {
            PerformLayout(null, null);
        }
    }

    /// <summary>
    ///  Forces the control to apply layout logic to all of the child controls.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public void PerformLayout(Control? affectedControl, string? affectedProperty)
    {
        PerformLayout(new LayoutEventArgs(affectedControl, affectedProperty));
    }

    internal void PerformLayout(LayoutEventArgs args)
    {
        Debug.Assert(args is not null, "This method should never be called with null args.");
        if (GetAnyDisposingInHierarchy())
        {
            return;
        }

        if (LayoutSuspendCount > 0)
        {
            SetState(States.LayoutDeferred, true);
            if (_cachedLayoutEventArgs is null || GetExtendedState(ExtendedStates.ClearLayoutArgs))
            {
                _cachedLayoutEventArgs = args;
                if (GetExtendedState(ExtendedStates.ClearLayoutArgs))
                {
                    SetExtendedState(ExtendedStates.ClearLayoutArgs, false);
                }
            }

            LayoutEngine.ProcessSuspendedLayoutEventArgs(this, args);

            return;
        }

        // (Essentially the same as suspending layout while we layout, but we clear differently below.)
        LayoutSuspendCount = 1;

        try
        {
            CacheTextInternal = true;
            OnLayout(args);
        }
        finally
        {
            CacheTextInternal = false;
            // Rather than resume layout (which will could allow a deferred layout to layout the
            // the container we just finished laying out) we set layoutSuspendCount back to zero
            // and clear the deferred and dirty flags.
            SetState(States.LayoutDeferred | States.LayoutIsDirty, false);
            LayoutSuspendCount = 0;

            // LayoutEngine.Layout can return true to request that our parent resize us because
            // we did not have enough room for our contents. Now that we are unsuspended,
            // see if this happened and layout parent if necessary. (See also OnLayout)
            if (ParentInternal is not null && ParentInternal.GetState(States.LayoutIsDirty))
            {
                LayoutTransaction.DoLayout(ParentInternal, this, PropertyNames.PreferredSize);
            }
        }
    }

    /// <summary>
    ///  Performs data validation (not paint validation!) on a single control.
    ///
    ///  Returns whether validation failed:
    ///  False = Validation succeeded, control is valid, accept its new value
    ///  True = Validation was cancelled, control is invalid, reject its new value
    ///
    ///  NOTE: This is the lowest possible level of validation. It does not account
    ///  for the context in which the validation is occurring, eg. change of focus
    ///  between controls in a container. Stuff like that is handled by the caller.
    /// </summary>
    internal bool PerformControlValidation(bool bulkValidation)
    {
        // Skip validation for controls that don't support it
        if (!CausesValidation)
        {
            return false;
        }

        // Raise the 'Validating' event. Stop now if handler cancels (ie. control is invalid).
        // NOTE: Handler may throw an exception here, but we must not attempt to catch it.
        if (NotifyValidating())
        {
            return true;
        }

        // Raise the 'Validated' event. Handlers may throw exceptions here too - but
        // convert these to ThreadException events, unless the app is being debugged,
        // or the control is being validated as part of a bulk validation operation.
        if (bulkValidation || false)
        {
            NotifyValidated();
        }
        else
        {
            try
            {
                NotifyValidated();
            }
            catch (Exception e)
            {
                Application.OnThreadException(e);
            }
        }

        return false;
    }

    /// <summary>
    ///  Validates all the child controls in a container control. Exactly which controls are
    ///  validated and which controls are skipped is determined by <paramref name="validationConstraints"/>.
    ///  Return value indicates whether validation failed for any of the controls validated.
    ///  Calling function is responsible for checking the correctness of the validationConstraints argument.
    /// </summary>
    internal bool PerformContainerValidation(ValidationConstraints validationConstraints)
    {
        bool failed = false;

        // For every child control of this container control...
        foreach (Control c in Controls)
        {
            // First, if the control is a container, recurse into its descendants.
            if ((validationConstraints & ValidationConstraints.ImmediateChildren) != ValidationConstraints.ImmediateChildren
                && c.ShouldPerformContainerValidation()
                && c.PerformContainerValidation(validationConstraints))
            {
                failed = true;
            }

            // Next, use input flags to decide whether to validate the control itself
            if (((validationConstraints & ValidationConstraints.Selectable) == ValidationConstraints.Selectable && !c.GetStyle(ControlStyles.Selectable))
                || ((validationConstraints & ValidationConstraints.Enabled) == ValidationConstraints.Enabled && !c.Enabled)
                || ((validationConstraints & ValidationConstraints.Visible) == ValidationConstraints.Visible && !c.Visible)
                || ((validationConstraints & ValidationConstraints.TabStop) == ValidationConstraints.TabStop && !c.TabStop))
            {
                continue;
            }

            // Finally, perform validation on the control itself
            if (c.PerformControlValidation(true))
            {
                failed = true;
            }
        }

        return failed;
    }

    /// <summary>
    ///  Processes a command key.
    /// </summary>
    /// <remarks>
    ///  <para>
    ///   This method is called during message pre-processing to handle command keys. Command keys are keys that always
    ///   take precedence over regular input keys. Examples of command keys include accelerators and menu shortcuts. The
    ///   method must return <see langword="true"/> to indicate that it has  processed the command key, or
    ///   <see langword="false"/> to indicate that the key is not a command key.
    ///  </para>
    ///  <para>
    ///   If the control has a parent, the key is passed to the parent's <see cref="ProcessCmdKey(ref Message, Keys)"/>
    ///   method. The net effect is that command keys are "bubbled" up the control hierarchy. In addition to the key the
    ///   user pressed, the key data also indicates which, if any, modifier keys were pressed at the same time as the
    ///   key. Modifier keys include the SHIFT, CTRL, and ALT keys.
    ///  </para>
    /// </remarks>
    protected virtual bool ProcessCmdKey(ref Message msg, Keys keyData) =>
        _parent?.ProcessCmdKey(ref msg, keyData) ?? false;

    /// <summary>
    ///  Processes a dialog character.
    /// </summary>
    /// <remarks>
    ///  <para>
    ///   This method is called during message preprocessing to handle dialog characters, such as control mnemonics.
    ///   This method is called only if the <see cref="IsInputChar(char)"/> method indicates that the control is not
    ///   processing the character. The <see cref="ProcessDialogChar(char)"/> method simply sends the character to the
    ///   parent's <see cref="ProcessDialogChar(char)"/> method, or returns <see langword="false"/> if the control has no
    ///   parent. The <see cref="Form"/> class overrides this method to perform actual processing of dialog characters.
    ///  </para>
    /// </remarks>
    protected virtual bool ProcessDialogChar(char charCode) => _parent?.ProcessDialogChar(charCode) ?? false;

    /// <summary>
    ///  Processes a dialog key.
    /// </summary>
    /// <remarks>
    ///  <para>
    ///   This method is called during message preprocessing to handle dialog characters, such as TAB, RETURN, ESC, and
    ///   arrow keys. This method is called only if the <see cref="IsInputKey(Keys)"/> method indicates that the control
    ///   is not processing the key. The <see cref="ProcessDialogKey(Keys)"/> simply sends the character to the parent's
    ///   <see cref="ProcessDialogKey(Keys)"/> method, or returns <see langword="false"/> if the control has no parent.
    ///   The <see cref="Form"/> class overrides this method to perform actual processing of dialog keys.
    ///  </para>
    /// </remarks>
    protected virtual bool ProcessDialogKey(Keys keyData) => _parent?.ProcessDialogKey(keyData) ?? false;

    /// <summary>
    ///  Previews a keyboard message.
    /// </summary>
    /// <remarks>
    ///  <para>
    ///   This method is called by a child control when the child control receives a keyboard message. The child control
    ///   calls this method before generating any keyboard events for the message. If this method returns <see langword="true"/>,
    ///   the child control considers the message processed and does not generate any keyboard events. The
    ///   <paramref name="m"/> parameter contains the window message to preview. Possible values for the
    ///   <see cref="Message.Msg"/> property are WM_CHAR, WM_KEYDOWN, WM_SYSKEYDOWN, WM_KEYUP, and WM_SYSKEYUP. The
    ///   <see cref="ProcessKeyPreview(ref Message)"/> method simply sends the character to the parent's
    ///   <see cref="ProcessKeyPreview(ref Message)"/> method, or returns <see langword="false"/> if the control has no
    ///   parent. The <see cref="Form"/> class overrides this method to perform actual processing of dialog keys.
    ///  </para>
    /// </remarks>
    protected virtual bool ProcessKeyPreview(ref Message m) => _parent?.ProcessKeyPreview(ref m) ?? false;

    /// <summary>
    ///  Processes a mnemonic character.
    /// </summary>
    /// <remarks>
    ///  <para>
    ///   This method is called to give a control the opportunity to process a mnemonic character. The method should
    ///   check if the control is in a state to process mnemonics and if the given  character represents a mnemonic. If
    ///   so, the method should perform the action associated with the mnemonic and return <see langword="true"/>.
    ///   If not, the method should return <see langword="false"/>. Implementations of this method often use the
    ///   <see cref="IsMnemonic(char, string?)"/> method to determine whether the given character matches a mnemonic
    ///   in the control's text.
    ///  </para>
    /// </remarks>
    protected internal virtual bool ProcessMnemonic(char charCode) => false;

    /// <summary>
    ///  Raises the event associated with key with the event data of
    ///  e and a sender of this control.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected void RaiseDragEvent(object key, DragEventArgs e)
    {
        ((DragEventHandler?)Events[key])?.Invoke(this, e);
    }

    /// <summary>
    ///  Raises the event associated with <paramref name="key"/> with the event data of <paramref name="e"/>
    ///  and a sender of this control.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected void RaisePaintEvent(object key, PaintEventArgs e)
    {
        ((PaintEventHandler?)Events[s_paintEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Resets the back color to be based on the parent's back color.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public virtual void ResetBackColor()
    {
        BackColor = Color.Empty;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    public virtual void ResetCursor()
    {
        Cursor = null;
    }

    private void ResetEnabled()
    {
        Enabled = true;
    }

    /// <summary>
    ///  Resets the font to be based on the parent's font.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public virtual void ResetFont()
    {
        Font = null;
    }

    /// <summary>
    ///  Resets the fore color to be based on the parent's fore color.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public virtual void ResetForeColor()
    {
        ForeColor = Color.Empty;
    }

    private void ResetLocation()
    {
        Location = new Point(0, 0);
    }

    private void ResetMargin()
    {
        Margin = DefaultMargin;
    }

    private void ResetMinimumSize()
    {
        MinimumSize = DefaultMinimumSize;
    }

    private void ResetPadding()
    {
        CommonProperties.ResetPadding(this);
    }

    private void ResetSize()
    {
        Size = DefaultSize;
    }

    /// <summary>
    ///  Resets the RightToLeft to be the default.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public virtual void ResetRightToLeft()
    {
        RightToLeft = RightToLeft.Inherit;
    }

    /// <summary>
    ///  Forces the control to invalidate and immediately repaint itself and any children.
    /// </summary>
    public virtual void Refresh()
    {
        Invalidate(invalidateChildren: true);
        Update();
    }

    /// <summary>
    ///  Resets the text to it's default value.
    /// </summary>
    public virtual void ResetText()
    {
        Text = string.Empty;
    }

    private void ResetVisible()
    {
        Visible = true;
    }

    /// <summary>
    ///  Resumes normal layout logic. This will force a layout immediately
    ///  if there are any pending layout requests.
    /// </summary>
    public void ResumeLayout() => ResumeLayout(performLayout: true);

    /// <summary>
    ///  Resumes normal layout logic. If performLayout is set to true then
    ///  this will force a layout immediately if there are any pending layout requests.
    /// </summary>
    public void ResumeLayout(bool performLayout)
    {
        bool performedLayout = false;
        if (LayoutSuspendCount > 0)
        {
            if (LayoutSuspendCount == 1)
            {
                LayoutSuspendCount++;
                try
                {
                    OnLayoutResuming(performLayout);
                }
                finally
                {
                    LayoutSuspendCount--;
                }
            }

            LayoutSuspendCount--;
            if (LayoutSuspendCount == 0 && GetState(States.LayoutDeferred) && performLayout)
            {
                PerformLayout();
                performedLayout = true;
            }
        }

        if (!performedLayout)
        {
            SetExtendedState(ExtendedStates.ClearLayoutArgs, true);
        }

        // We've had this since Everett, but it seems wrong, redundant and a performance hit. The
        // correct layout calls are already made when bounds or parenting changes, which is all
        // we care about. We may want to call this at layout suspend count == 0, but certainly
        // not for all resumes. I  tried removing it, and doing it only when suspendCount == 0,
        // but we break things at every step.

        if (!performLayout)
        {
            CommonProperties.xClearPreferredSizeCache(this);

            if (ChildControls is { } children)
            {
                for (int i = 0; i < children.Count; i++)
                {
                    Control child = children[i];
                    LayoutEngine.InitLayout(child, BoundsSpecified.All);
                    CommonProperties.xClearPreferredSizeCache(child);
                }
            }
        }
    }

    /// <summary>
    ///  Scales to entire control and any child controls.
    /// </summary>
    [Obsolete("This method has been deprecated. Use the Scale(SizeF ratio) method instead. https://go.microsoft.com/fwlink/?linkid=14202")]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void Scale(float ratio)
    {
        ScaleCore(ratio, ratio);
    }

    /// <summary>
    ///  Scales the entire control and any child controls.
    /// </summary>
    [Obsolete("This method has been deprecated. Use the Scale(SizeF ratio) method instead. https://go.microsoft.com/fwlink/?linkid=14202")]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void Scale(float dx, float dy)
    {
        using SuspendLayoutScope scope = new(this);
        ScaleCore(dx, dy);
    }

    /// <summary>
    ///  Scales a control and its children given a scaling factor.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public void Scale(SizeF factor)
    {
        // Manually call ScaleControl recursively instead of the internal scale method
        // when someone calls this method, they really do want to do some sort of
        // zooming feature, as opposed to AutoScale.
        using (new LayoutTransaction(this, this, PropertyNames.Bounds, resumeLayout: false))
        {
            ScaleControl(factor, factor);
            if (ScaleChildren && ChildControls is { } children)
            {
                for (int i = 0; i < children.Count; i++)
                {
                    children[i].Scale(factor);
                }
            }
        }

        LayoutTransaction.DoLayout(this, this, PropertyNames.Bounds);
    }

    /// <summary>
    ///  Scales control and its children given a pair of scaling factors.
    ///  IncludedFactor will be applied to the dimensions of controls based on
    ///  their <see cref="RequiredScaling"/> property. For example, if a control's
    ///  RequiredScaling property returns Width, the width of the control will
    ///  be scaled according to the includedFactor value.
    /// </summary>
    /// <param name="includedFactor">
    ///  Control bounds that are included in <see cref="RequiredScaling"/>.
    ///  If the factor is empty, it indicates that no scaling of those control dimensions should be done.
    /// </param>
    /// <param name="excludedFactor">
    ///  Control bounds that are not included in <see cref="RequiredScaling"/>.
    ///  If the factor is empty, it indicates that no scaling of those control dimensions should be done.
    /// </param>
    /// <param name="requestingControl">Control that has requested the scaling function.</param>
    /// <param name="causedByFontChanged">
    ///  Indicates if it need to update Window font for controls that need it, i.e. controls using default or
    ///  inherited font,that are also not user-painted.
    /// </param>
    internal virtual void Scale(SizeF includedFactor, SizeF excludedFactor, Control requestingControl, bool causedByFontChanged = false)
    {
        // When we scale, we are establishing new baselines for the
        // positions of all controls. Therefore, we should resume(false).
        using (new LayoutTransaction(this, this, PropertyNames.Bounds, false))
        {
            ScaleControl(includedFactor, excludedFactor);

            // Certain controls like 'PropertyGrid' does special scaling. Differing scaling to their own methods.
            if (!_doNotScaleChildren)
            {
                ScaleChildControls(includedFactor, excludedFactor, requestingControl, causedByFontChanged);
            }
        }

        LayoutTransaction.DoLayout(this, this, PropertyNames.Bounds);
    }

    /// <summary>
    ///  Scales control and its children given a pair of scaling factors.
    ///  IncludedFactor will be applied to the dimensions of controls based on
    ///  their <see cref="RequiredScaling"/> property. For example, if a control's
    ///  RequiredScaling property returns Width, the width of the control will
    ///  be scaled according to the includedFactor value.
    /// </summary>
    /// <param name="includedFactor">
    ///  Control bounds that are included in <see cref="RequiredScaling"/>.
    ///  If the factor is empty, it indicates that no scaling of those control dimensions should be done.
    /// </param>
    /// <param name="excludedFactor">
    ///  Control bounds that are not included in <see cref="RequiredScaling"/>.
    ///  If the factor is empty, it indicates that no scaling of those control dimensions should be done.
    /// </param>
    /// <param name="requestingControl">Control that has requested the scaling function.</param>
    /// <param name="causedByFontChanged">Indicates if it need to update Window font for controls
    ///  that need it, i.e. controls using default or inherited font, that are also not user-painted.</param>
    internal void ScaleChildControls(SizeF includedFactor, SizeF excludedFactor, Control requestingControl, bool causedByFontChanged = false)
    {
        if (!ScaleChildren || ChildControls is not { } children)
        {
            return;
        }

        for (int i = 0; i < children.Count; i++)
        {
            Control child = children[i];
            bool receivesFontChanged = !child.IsFontSet()
                || child is ContainerControl { IsDpiChangeScalingRequired: true };

            // Skip containers that will scale through OnParentFontChanged. Containers with an explicit
            // font do not receive that notification unless DPI scaling requires it.
            if (causedByFontChanged
                && child is ContainerControl
                && receivesFontChanged)
            {
                continue;
            }

            // Update window font before scaling, as controls often use font metrics during scaling.
            if (causedByFontChanged)
            {
                if (ScaleHelper.IsScalingRequirementMet && !GetStyle(ControlStyles.UserPaint) && !IsFontSet())
                {
                    SetWindowFont();
                }
            }

            // An explicit font also stops notifications at non-container controls (for example, Panel).
            // Scale their descendants recursively instead of waiting for a font change that will not arrive.
            bool scaleDescendantsThroughFontChanged = causedByFontChanged && receivesFontChanged;
            child.Scale(includedFactor, excludedFactor, requestingControl, scaleDescendantsThroughFontChanged);
        }
    }

    /// <summary>
    ///  Scales the children of this control. The default implementation walks the controls
    ///  collection for the control and calls Scale on each control.
    ///  IncludedFactor will be applied to the dimensions of controls based on
    ///  their RequiredScaling property. For example, if a control's
    ///  RequiredScaling property returns Width, the width of the control will
    ///  be scaled according to the includedFactor value.
    ///
    ///  The excludedFactor parameter is used to scale those control bounds who
    ///  are not included in RequiredScaling.
    ///
    ///  If a factor is empty, it indicates that no scaling of those control
    ///  dimensions should be done.
    ///
    ///  The requestingControl property indicates which control has requested
    ///  the scaling function.
    /// </summary>
    internal void ScaleControl(SizeF includedFactor, SizeF excludedFactor)
    {
        try
        {
            ScalingInProgress = true;

            BoundsSpecified includedSpecified = BoundsSpecified.None;
            BoundsSpecified excludedSpecified = BoundsSpecified.None;

            if (!includedFactor.IsEmpty)
            {
                includedSpecified = RequiredScaling;
            }

            if (!excludedFactor.IsEmpty)
            {
                excludedSpecified |= (~RequiredScaling & BoundsSpecified.All);
            }

            if (includedSpecified != BoundsSpecified.None)
            {
                ScaleControl(includedFactor, includedSpecified);
            }

            if (excludedSpecified != BoundsSpecified.None)
            {
                ScaleControl(excludedFactor, excludedSpecified);
            }

            if (!includedFactor.IsEmpty)
            {
                RequiredScaling = BoundsSpecified.None;
            }
        }
        finally
        {
            ScalingInProgress = false;
        }
    }

    /// <summary>
    ///  Scales an individual control's location, size, padding and margin.
    ///  If the control is top level, this will not scale the control's location.
    ///  This does not scale children or the size of auto sized controls. You can
    ///  omit scaling in any direction by changing BoundsSpecified.
    ///
    ///  After the control is scaled the RequiredScaling property is set to
    ///  BoundsSpecified.None.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void ScaleControl(SizeF factor, BoundsSpecified specified)
    {
        Size adornments = SizeFromClientSizeInternal(Size.Empty);
        Size minSize = MinimumSize;
        Size maxSize = MaximumSize;

        // Clear out min and max size, otherwise this could affect the scaling logic.
        MinimumSize = Size.Empty;
        MaximumSize = Size.Empty;

        // This is raw because Min/Max size have been cleared at this point.
        Rectangle rawScaledBounds = GetScaledBounds(Bounds, factor, specified);

        //
        // Scale Padding and Margin
        //

        float dx = factor.Width;
        float dy = factor.Height;

        Padding padding = Padding;
        Padding margins = Margin;

        if (dx != 1.0F)
        {
            padding.Left = (int)Math.Round(padding.Left * dx);
            padding.Right = (int)Math.Round(padding.Right * dx);
            margins.Left = (int)Math.Round(margins.Left * dx);
            margins.Right = (int)Math.Round(margins.Right * dx);
        }

        if (dy != 1.0F)
        {
            padding.Top = (int)Math.Round(padding.Top * dy);
            padding.Bottom = (int)Math.Round(padding.Bottom * dy);
            margins.Top = (int)Math.Round(margins.Top * dy);
            margins.Bottom = (int)Math.Round(margins.Bottom * dy);
        }

        // Apply padding and margins
        Padding = padding;
        Margin = margins;

        //
        // Scale Min/Max size
        //

        // make sure we consider the adornments as fixed. rather than scaling the entire size,
        // we should pull out the fixed things such as the border, scale the rest, then apply the fixed
        // adornment size.
        Size adornmentSize = adornments;
        if (!minSize.IsEmpty)
        {
            minSize -= adornmentSize;
            minSize = ScaleSize(
                LayoutUtils.UnionSizes(Size.Empty, minSize), // make sure we don't go below 0.
                factor.Width,
                factor.Height) + adornmentSize;
        }

        if (!maxSize.IsEmpty)
        {
            maxSize -= adornmentSize;
            maxSize = ScaleSize(
                LayoutUtils.UnionSizes(Size.Empty, maxSize), // make sure we don't go below 0.
                factor.Width,
                factor.Height) + adornmentSize;
        }

        // Apply the min/max size constraints - don't call ApplySizeConstraints
        // as MinimumSize/MaximumSize are currently cleared out.
        Size maximumSize = LayoutUtils.ConvertZeroToUnbounded(maxSize);
        Size scaledSize = LayoutUtils.IntersectSizes(rawScaledBounds.Size, maximumSize);
        scaledSize = LayoutUtils.UnionSizes(scaledSize, minSize);

        if (ScaleHelper.IsScalingRequirementMet
            && ParentInternal is { } parent
            && (parent.LayoutEngine == DefaultLayout.Instance))
        {
            // We need to scale AnchorInfo to update distances to container edges
            DefaultLayout.ScaleAnchorInfo(this, factor);
        }

        // Set in the scaled bounds as constrained by the newly scaled min/max size.
        SetBoundsCore(rawScaledBounds.X, rawScaledBounds.Y, scaledSize.Width, scaledSize.Height, BoundsSpecified.All);

        MaximumSize = maxSize;
        MinimumSize = minSize;
    }

    /// <summary>
    ///  Performs the work of scaling the entire control and any child controls.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    protected virtual void ScaleCore(float dx, float dy)
    {
        using SuspendLayoutScope scope = new(this);

        int sx = (int)Math.Round(_x * dx);
        int sy = (int)Math.Round(_y * dy);

        int sw = _width;
        if ((_controlStyle & ControlStyles.FixedWidth) != ControlStyles.FixedWidth)
        {
            sw = (int)(Math.Round((_x + _width) * dx)) - sx;
        }

        int sh = _height;
        if ((_controlStyle & ControlStyles.FixedHeight) != ControlStyles.FixedHeight)
        {
            sh = (int)(Math.Round((_y + _height) * dy)) - sy;
        }

        SetBounds(sx, sy, sw, sh, BoundsSpecified.All);

        if (ChildControls is { } children)
        {
            for (int i = 0; i < children.Count; i++)
            {
#pragma warning disable CS0618 // Type or member is obsolete - compat
                children[i].Scale(dx, dy);
#pragma warning restore CS0618
            }
        }
    }

    /// <summary>
    ///  Scales a given size with the provided values.
    /// </summary>
    internal Size ScaleSize(Size startSize, float x, float y)
    {
        Size size = startSize;
        if (!GetStyle(ControlStyles.FixedWidth))
        {
            size.Width = (int)Math.Round(size.Width * x);
        }

        if (!GetStyle(ControlStyles.FixedHeight))
        {
            size.Height = (int)Math.Round(size.Height * y);
        }

        return size;
    }

    /// <summary>
    ///  Activates this control.
    /// </summary>
    public void Select()
    {
        Select(false, false);
    }

    // used by Form
    protected virtual void Select(bool directed, bool forward)
    {
        IContainerControl? c = GetContainerControl();

        c?.ActiveControl = this;
    }

    /// <summary>
    ///  Selects the next control following ctl.
    /// </summary>
    public bool SelectNextControl(Control? ctl, bool forward, bool tabStopOnly, bool nested, bool wrap)
    {
        Control? nextSelectableControl = GetNextSelectableControl(ctl, forward, tabStopOnly, nested, wrap);
        if (nextSelectableControl is not null)
        {
            nextSelectableControl.Select(true, forward);
            return true;
        }
        else
        {
            return false;
        }
    }

    private Control? GetNextSelectableControl(Control? ctl, bool forward, bool tabStopOnly, bool nested, bool wrap)
    {
        if (!Contains(ctl) || (!nested && ctl._parent != this))
        {
            ctl = null;
        }

        bool alreadyWrapped = false;
        Control? start = ctl;
        do
        {
            ctl = GetNextControl(ctl, forward);
            if (ctl is null)
            {
                if (!wrap)
                {
                    break;
                }

                if (alreadyWrapped)
                {
                    return null; // prevent infinite wrapping.
                }

                alreadyWrapped = true;
            }
            else
            {
                if (ctl.CanSelect
                    && (!tabStopOnly || ctl.TabStop)
                    && (nested || ctl._parent == this))
                {
                    if (ctl._parent is ToolStrip)
                    {
                        continue;
                    }

                    return ctl;
                }
            }
        }
        while (ctl != start);

        return null;
    }

    /// <summary>
    ///  This is called recursively when visibility is changed for a control, this
    ///  forces focus to be moved to a visible control.
    /// </summary>
    private void SelectNextIfFocused()
    {
        // We want to move focus away from hidden controls, so this function was added.
        if (ContainsFocus && ParentInternal is not null)
        {
            IContainerControl? c = ParentInternal.GetContainerControl();

            if (c is not null)
            {
                ((Control)c).SelectNextControl(this, true, true, true, true);
            }
        }
    }

    /// <summary>
    ///  Sets the bounds of the control.
    /// </summary>
    public void SetBounds(int x, int y, int width, int height)
    {
        if (_x != x || _y != y || _width != width || _height != height)
        {
            _forceAnchorCalculations = AppContextSwitches.AnchorLayoutV2;
            try
            {
                SetBoundsCore(x, y, width, height, BoundsSpecified.All);
            }
            finally
            {
                _forceAnchorCalculations = false;
            }

            // WM_WINDOWPOSCHANGED will trickle down to an OnResize() which will
            // have refreshed the interior layout. We only need to layout the parent.
            LayoutTransaction.DoLayout(ParentInternal, this, PropertyNames.Bounds);
        }
        else
        {
            // Still need to init scaling.
            InitScaling(BoundsSpecified.All);
        }
    }

    /// <summary>
    ///  Sets the bounds of the control.
    /// </summary>
    public void SetBounds(int x, int y, int width, int height, BoundsSpecified specified)
    {
        if ((specified & BoundsSpecified.X) == BoundsSpecified.None)
        {
            x = _x;
        }

        if ((specified & BoundsSpecified.Y) == BoundsSpecified.None)
        {
            y = _y;
        }

        if ((specified & BoundsSpecified.Width) == BoundsSpecified.None)
        {
            width = _width;
        }

        if ((specified & BoundsSpecified.Height) == BoundsSpecified.None)
        {
            height = _height;
        }

        if (_x != x || _y != y || _width != width || _height != height)
        {
            _forceAnchorCalculations = AppContextSwitches.AnchorLayoutV2;
            try
            {
                SetBoundsCore(x, y, width, height, specified);
            }
            finally
            {
                _forceAnchorCalculations = false;
            }

            // WM_WINDOWPOSCHANGED will trickle down to an OnResize() which will
            // have refreshed the interior layout or the resized control. We only need to layout
            // the parent. This happens after InitLayout has been invoked.
            LayoutTransaction.DoLayout(ParentInternal, this, PropertyNames.Bounds);
        }
        else
        {
            // Still need to init scaling.
            InitScaling(specified);
        }
    }

    private protected void SetState(States flag, bool value)
    {
        _state = value ? _state | flag : _state & ~flag;
    }

    private protected void SetExtendedState(ExtendedStates flag, bool value)
    {
        _extendedState = value ? _extendedState | flag : _extendedState & ~flag;
    }

    /// <summary>
    ///  Sets the current value of the specified bit in the control's style.
    ///  NOTE: This is control style, not the Win32 style of the hWnd.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]

    protected void SetStyle(ControlStyles flag, bool value)
    {
        // WARNING: if we ever add argument checking to "flag", we will need
        // to move private styles like Layered to State.
        _controlStyle = value ? _controlStyle | flag : _controlStyle & ~flag;

        // We need to special-treat ApplyThemingImplicitly, as it is not a real style,which we
        // would hand down to Win32. It's important, that we capture what an inherited control
        // wanted in terms of getting the respective dark mode theme applied automatically.
        // Since the inherited control sets or clears this style implicitly in CreateParams
        // (Which always runs _before_ its constructor code runs), and since base controls can
        // reset those settings - the source of truth ultimately is the value which gets set
        // for the first time a control sets or clears this style explicitly in CreateParams.
        if ((flag & ControlStyles.ApplyThemingImplicitly) == ControlStyles.ApplyThemingImplicitly
            && !DarkModeRequestState.HasValue)
        {
            DarkModeRequestState = value;
        }
    }

    protected void SetTopLevel(bool value)
    {
        if (value && IsActiveX)
        {
            throw new InvalidOperationException(SR.TopLevelNotAllowedIfActiveX);
        }
        else
        {
            SetTopLevelInternal(value);
        }
    }

    /// <summary>
    ///  Determine effective auto-validation setting for a given control, based on the AutoValidate property
    ///  of its containing control. Defaults to 'EnablePreventFocusChange' if there is no containing control
    ///  (eg. because this control is a top-level container).
    /// </summary>
    internal static AutoValidate GetAutoValidateForControl(Control control)
    {
        ContainerControl? parent = control.ParentContainerControl;
        return (parent is not null) ? parent.AutoValidate : AutoValidate.EnablePreventFocusChange;
    }

    /// <summary>
    ///  Is auto-validation currently in effect for this control?
    ///  Depends on the AutoValidate property of the containing control.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    internal bool ShouldAutoValidate
    {
        get
        {
            return GetAutoValidateForControl(this) != AutoValidate.Disable;
        }
    }

    // This method is called in PerformContainerValidation to check if this control supports containerValidation.
    // TabControl overrides this method to return true.
    internal virtual bool ShouldPerformContainerValidation()
    {
        return GetStyle(ControlStyles.ContainerControl);
    }

    /// <summary>
    ///  Returns true if the backColor should be persisted in code gen.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    internal virtual bool ShouldSerializeBackColor()
    {
        Color backColor = Properties.GetValueOrDefault<Color>(s_backColorProperty);
        return !backColor.IsEmpty;
    }

    /// <summary>
    ///  Returns true if the cursor should be persisted in code gen.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    internal virtual bool ShouldSerializeCursor() => Properties.ContainsKey(s_cursorProperty);

    /// <summary>
    ///  Returns true if the enabled property should be persisted in code gen.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    private bool ShouldSerializeEnabled() => !GetState(States.Enabled);

    /// <summary>
    ///  Returns true if the foreColor should be persisted in code gen.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    internal virtual bool ShouldSerializeForeColor() => !Properties.GetValueOrDefault<Color>(s_foreColorProperty).IsEmpty;

    /// <summary>
    ///  Returns true if the font should be persisted in code gen.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    internal virtual bool ShouldSerializeFont() => Properties.ContainsKey(s_fontProperty);

    /// <summary>
    ///  Returns true if the RightToLeft should be persisted in code gen.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    internal virtual bool ShouldSerializeRightToLeft() =>
        Properties.TryGetValue(s_rightToLeftProperty, out RightToLeft rightToLeft)
            && rightToLeft != RightToLeft.Inherit;

    /// <summary>
    ///  Returns true if the visible property should be persisted in code gen.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    private bool ShouldSerializeVisible() => !DesiredVisibility;

    // Helper function - translates text alignment for Rtl controls
    // Read TextAlign as Left == Near, Right == Far
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected HorizontalAlignment RtlTranslateAlignment(HorizontalAlignment align)
    {
        return RtlTranslateHorizontal(align);
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected LeftRightAlignment RtlTranslateAlignment(LeftRightAlignment align)
    {
        return RtlTranslateLeftRight(align);
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected ContentAlignment RtlTranslateAlignment(ContentAlignment align)
    {
        return RtlTranslateContent(align);
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected HorizontalAlignment RtlTranslateHorizontal(HorizontalAlignment align)
    {
        if (RightToLeft == RightToLeft.Yes)
        {
            if (align == HorizontalAlignment.Left)
            {
                return HorizontalAlignment.Right;
            }
            else if (align == HorizontalAlignment.Right)
            {
                return HorizontalAlignment.Left;
            }
        }

        return align;
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected LeftRightAlignment RtlTranslateLeftRight(LeftRightAlignment align)
    {
        if (RightToLeft == RightToLeft.Yes)
        {
            if (align == LeftRightAlignment.Left)
            {
                return LeftRightAlignment.Right;
            }
            else if (align == LeftRightAlignment.Right)
            {
                return LeftRightAlignment.Left;
            }
        }

        return align;
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected internal ContentAlignment RtlTranslateContent(ContentAlignment align)
    {
        if (RightToLeft == RightToLeft.Yes)
        {
            if ((align & WindowsFormsUtils.AnyTopAlign) != 0)
            {
                switch (align)
                {
                    case ContentAlignment.TopLeft:
                        return ContentAlignment.TopRight;
                    case ContentAlignment.TopRight:
                        return ContentAlignment.TopLeft;
                }
            }

            if ((align & WindowsFormsUtils.AnyMiddleAlign) != 0)
            {
                switch (align)
                {
                    case ContentAlignment.MiddleLeft:
                        return ContentAlignment.MiddleRight;
                    case ContentAlignment.MiddleRight:
                        return ContentAlignment.MiddleLeft;
                }
            }

            if ((align & WindowsFormsUtils.AnyBottomAlign) != 0)
            {
                switch (align)
                {
                    case ContentAlignment.BottomLeft:
                        return ContentAlignment.BottomRight;
                    case ContentAlignment.BottomRight:
                        return ContentAlignment.BottomLeft;
                }
            }
        }

        return align;
    }

    /// <summary>
    ///  Makes the control display by setting the visible property to true
    /// </summary>
    public void Show()
    {
        Visible = true;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    internal bool ShouldSerializeMargin()
    {
        return !Margin.Equals(DefaultMargin);
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    internal virtual bool ShouldSerializeMaximumSize()
    {
        return MaximumSize != DefaultMaximumSize;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    internal virtual bool ShouldSerializeMinimumSize()
    {
        return MinimumSize != DefaultMinimumSize;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    internal bool ShouldSerializePadding()
    {
        return !Padding.Equals(DefaultPadding);
    }

    /// <summary>
    ///  Determines if the <see cref="Size"/> property needs to be persisted.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    internal virtual bool ShouldSerializeSize()
    {
        // In Whidbey the ControlDesigner class will always serialize size as it replaces the Size
        // property descriptor with its own. This is here for compat.
        Size s = DefaultSize;
        return _width != s.Width || _height != s.Height;
    }

    /// <summary>
    ///  Determines if the <see cref="Text"/> property needs to be persisted.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    internal virtual bool ShouldSerializeText()
    {
        return Text.Length != 0;
    }

    /// <summary>
    ///  Suspends the layout logic for the control.
    /// </summary>
    public void SuspendLayout()
    {
        LayoutSuspendCount++;
        if (LayoutSuspendCount == 1)
        {
            OnLayoutSuspended();
        }

        Debug.Assert(LayoutSuspendCount > 0, "SuspendLayout: layoutSuspendCount overflowed.");
    }

    /// <summary>
    ///  Retrieve Font from property bag. This is the Font that was explicitly set on control by the application.
    /// </summary>
    private protected bool TryGetExplicitlySetFont([NotNullWhen(true)] out Font? font) =>
        Properties.TryGetValue(s_fontProperty, out font);

    /// <summary>
    ///  Sets the scaled font value with the option to control whether <see cref="OnFontChanged(EventArgs)"/> event is raised.
    /// </summary>
    /// <param name="scaledFont">The scaled <see cref="Font"/> value to be set.</param>
    /// <param name="raiseOnFontChangedEvent">Indicates whether to raise <see cref="OnFontChanged(EventArgs)"/> event.</param>
    private protected void SetScaledFont(Font scaledFont, bool raiseOnFontChangedEvent = true)
    {
        Debug.Assert(scaledFont is not null);

        // Store new scaled value
        Properties.AddOrRemoveValue(s_fontProperty, scaledFont);

        // Dispose old FontHandle.
        DisposeFontHandle();

        if (Properties.ContainsKey(s_fontHeightProperty))
        {
            Properties.AddValue(s_fontHeightProperty, scaledFont.Height);
        }

        if (!raiseOnFontChangedEvent)
        {
            return;
        }

        // Font is an ambient property. We need to layout our parent because Font may
        // change our size. We need to layout ourselves because our children may change
        // size by inheriting the new value.
        using (new LayoutTransaction(ParentInternal, this, PropertyNames.Font))
        {
            OnFontChanged(EventArgs.Empty);
        }
    }

    /// <summary>
    ///  Updates the binding manager bindings when the binding property changes.
    ///  We have the code here, rather than in PropertyChanged, so we don't pull
    ///  in the data assembly if it's not used.
    /// </summary>
    private void UpdateBindings()
    {
        for (int i = 0; i < DataBindings.Count; i++)
        {
            BindingContext.UpdateBinding(BindingContext!, DataBindings[i]);
        }
    }

    /// <summary>
    ///  Updates the child control's position in the control array to correctly reflect its index.
    /// </summary>
    private void UpdateChildControlIndex(Control control)
    {
        // Windows Forms synchronized Controls with the native z-order here. In WinForms-NT the order of Controls is
        // the z-order, so there is nothing to synchronize.
    }

    // Give a chance for derived controls to do what they want, just before we resize.
    internal virtual void OnBoundsUpdate(int x, int y, int width, int height)
    {
    }

    ArrangedElementCollection IArrangedElement.Children => ChildControls ?? ArrangedElementCollection.Empty;

    IArrangedElement? IArrangedElement.Container
    {
        get
        {
            // This is safe because the IArrangedElement interface is internal
            return ParentInternal;
        }
    }

    bool IArrangedElement.ParticipatesInLayout => GetState(States.Visible);

    void IArrangedElement.PerformLayout(IArrangedElement affectedElement, string? affectedProperty)
    {
        PerformLayout(new LayoutEventArgs(affectedElement, affectedProperty));
    }

    PropertyStore IArrangedElement.Properties
    {
        get { return Properties; }
    }

    // CAREFUL: This really calls SetBoundsCore, not SetBounds.
    void IArrangedElement.SetBounds(Rectangle bounds, BoundsSpecified specified)
    {
        ISite? site = Site;
        IComponentChangeService? changeService = null;
        PropertyDescriptor? sizeProperty = null;
        PropertyDescriptor? locationProperty = null;
        bool sizeChanged = false;
        bool locationChanged = false;

        if (site is not null && site.DesignMode && site.TryGetService(out changeService))
        {
            if (!AreDesignTimeFeaturesSupported)
            {
                throw new NotSupportedException(SR.DesignTimeFeaturesNotSupported);
            }

            sizeProperty = TypeDescriptor.GetProperties(this)[PropertyNames.Size];
            locationProperty = TypeDescriptor.GetProperties(this)[PropertyNames.Location];
            Debug.Assert(sizeProperty is not null && locationProperty is not null, "Error retrieving Size/Location properties on Control.");

            try
            {
                if (sizeProperty is not null && !sizeProperty.IsReadOnly && (bounds.Width != Width || bounds.Height != Height))
                {
                    if (site is not INestedSite)
                    {
                        changeService.OnComponentChanging(this, sizeProperty);
                    }

                    sizeChanged = true;
                }

                if (locationProperty is not null && !locationProperty.IsReadOnly && (bounds.X != _x || bounds.Y != _y))
                {
                    if (site is not INestedSite)
                    {
                        changeService.OnComponentChanging(this, locationProperty);
                    }

                    locationChanged = true;
                }
            }
            catch (InvalidOperationException)
            {
                // The component change events can throw InvalidOperationException if a change is
                // currently not allowed (typically because the doc data in VS is locked).
                // When this happens, we just eat the exception and proceed with the change.
            }
        }

        SetBoundsCore(bounds.X, bounds.Y, bounds.Width, bounds.Height, specified);

        if (changeService is not null)
        {
            try
            {
                if (sizeChanged)
                {
                    changeService.OnComponentChanged(this, sizeProperty);
                }

                if (locationChanged)
                {
                    changeService.OnComponentChanged(this, locationProperty);
                }
            }
            catch (InvalidOperationException)
            {
                // The component change events can throw InvalidOperationException if a change is
                // currently not allowed (typically because the doc data in VS is locked).
                // When this happens, we just eat the exception and proceed with the change.
            }
        }
    }

    ///
    /// Explicit support of DropTarget
    ///
    void IDropTarget.OnDragEnter(DragEventArgs drgEvent) => OnDragEnter(drgEvent);

    void IDropTarget.OnDragOver(DragEventArgs drgEvent) => OnDragOver(drgEvent);

    void IDropTarget.OnDragLeave(EventArgs e) => OnDragLeave(e);

    void IDropTarget.OnDragDrop(DragEventArgs drgEvent) => OnDragDrop(drgEvent);

    ///
    /// Explicit support of DropSource
    ///
    void ISupportOleDropSource.OnGiveFeedback(GiveFeedbackEventArgs giveFeedbackEventArgs) => OnGiveFeedback(giveFeedbackEventArgs);

    void ISupportOleDropSource.OnQueryContinueDrag(QueryContinueDragEventArgs queryContinueDragEventArgs) => OnQueryContinueDrag(queryContinueDragEventArgs);

    // IKeyboardToolTip implementation: see NT/Hooks.ToolTip.cs.

#nullable enable
}
