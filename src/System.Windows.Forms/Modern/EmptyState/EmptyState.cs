// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.ComponentModel;
using System.Drawing.Imaging;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// Displays an illustration, explanation, and optional actions when a view has no content.
/// </summary>
/// <remarks>
/// Null Title and Description use localized Kind defaults. Empty strings suppress them.
/// Actions raise application-owned requests without automatically changing the data.
/// </remarks>
/// <example>
/// <code>
/// <![CDATA[
/// var empty = new EmptyState {
///  Title = "No alerts in the last 24 hours", Bordered = true,
///  Description = "Rules fire here when a threshold is crossed.",
///  ActionText = "Configure rules", Dock = DockStyle.Fill
/// };
/// empty.ActionClick += (s, e) => ShowRuleEditor();
/// Controls.Add(empty);
/// ]]>
/// </code>
/// </example>
[ToolboxItem(true), DefaultProperty(nameof(Title)), DefaultEvent(nameof(ActionClick))]
[Description("Displays an explanation and optional actions when content is unavailable.")]
[Category("Modern")]
public partial class EmptyState : Control
{
    #region Constructors

    /// <summary>
    /// Creates a placeholder whose action buttons participate in keyboard navigation.
    /// </summary>
    public EmptyState()
    {
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        InitializeNT();
    }
    #endregion

    #region Events

    private static readonly object s_actionClickEvent = new();
    private static readonly object s_secondaryActionClickEvent = new();

    /// <summary>
    /// Occurs when the primary action is activated.
    /// </summary>
    [Category("Action"), Description("Raised when the primary action is activated.")]
    public event EventHandler ActionClick
    {
        add => Events.AddHandler(s_actionClickEvent, value);
        remove => Events.RemoveHandler(s_actionClickEvent, value);
    }

    /// <summary>
    /// Raises ActionClick without changing the displayed state.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnActionClick(EventArgs e) => ((EventHandler)Events[s_actionClickEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs when the secondary action is activated.
    /// </summary>
    [Category("Action"), Description("Raised when the secondary action is activated.")]
    public event EventHandler SecondaryActionClick
    {
        add => Events.AddHandler(s_secondaryActionClickEvent, value);
        remove => Events.RemoveHandler(s_secondaryActionClickEvent, value);
    }

    /// <summary>
    /// Raises SecondaryActionClick without changing the displayed state.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnSecondaryActionClick(EventArgs e) => ((EventHandler)Events[s_secondaryActionClickEvent])?.Invoke(this, e);
    #endregion

    #region Properties

    /// <summary>
    /// Gets or sets the heading. Null uses the localized Kind heading; empty hides it.
    /// </summary>
    /// <remarks>
    /// The default is null. The built-in heading is selected for <see cref="Kind" /> and the current
    /// UI culture when rendered. The getter returns the configured override, not the resolved translation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Bindable(true), Category("Appearance"), Description("Heading; null uses the localized default for Kind.")]
    [Design.DesignerActionList]
    public string Title { get => title; set { if (title == value) return; title = value; StateChanged(); } }

    /// <summary>
    /// Gets or sets the explanation. Null uses the localized Kind explanation; empty hides it.
    /// </summary>
    /// <remarks>
    /// The default is null. The built-in explanation is selected for <see cref="Kind" /> and the current
    /// UI culture when rendered. The getter returns the configured override, not the resolved translation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Bindable(true), Category("Appearance"), Description("Explanation; null uses the localized default for Kind.")]
    [Design.DesignerActionList]
    public string Description { get => description; set { if (description == value) return; description = value; StateChanged(); } }

    /// <summary>
    /// Gets or sets the primary action caption. Null or empty hides the action.
    /// </summary>
    /// <remarks>
    /// The default is null; there is no built-in action caption. Supply application text to display
    /// the action. Activating it raises <see cref="ActionClick" /> without changing the displayed state.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Bindable(true), Category("Appearance"), Description("Primary action caption; null or empty hides it.")]
    public string ActionText { get => actionText; set { if (actionText == value) return; actionText = value; StateChanged(); } }

    /// <summary>
    /// Gets or sets the secondary action caption. Null or empty hides the action.
    /// </summary>
    /// <remarks>
    /// The default is null; there is no built-in action caption. Supply application text to display
    /// the action. Activating it raises <see cref="SecondaryActionClick" /> independently of the primary action.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Bindable(true), Category("Appearance"), Description("Secondary action caption; null or empty hides it.")]
    public string SecondaryActionText { get => secondaryActionText; set { if (secondaryActionText == value) return; secondaryActionText = value; StateChanged(); } }

    /// <summary>
    /// Gets or sets the command that the primary action runs, after <see cref="ActionClick" />. The action is disabled
    /// while the command cannot be executed.
    /// </summary>
    [Bindable(true), Browsable(false), DefaultValue(null), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [Category("Data"), Description("The command that the primary action runs.")]
    public Input.ICommand ActionCommand { get => _action.Command; set => _action.Command = value; }

    /// <summary>
    /// Gets or sets the parameter of <see cref="ActionCommand" />.
    /// </summary>
    [Bindable(true), DefaultValue(null), TypeConverter(typeof(StringConverter)), Category("Data"), Description("The parameter of ActionCommand.")]
    public object ActionCommandParameter { get => _action.CommandParameter; set => _action.CommandParameter = value; }

    /// <summary>
    /// Gets or sets the command that the secondary action runs, after <see cref="SecondaryActionClick" />. The action is disabled
    /// while the command cannot be executed.
    /// </summary>
    [Bindable(true), Browsable(false), DefaultValue(null), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [Category("Data"), Description("The command that the secondary action runs.")]
    public Input.ICommand SecondaryActionCommand { get => _secondary.Command; set => _secondary.Command = value; }

    /// <summary>
    /// Gets or sets the parameter of <see cref="SecondaryActionCommand" />.
    /// </summary>
    [Bindable(true), DefaultValue(null), TypeConverter(typeof(StringConverter)), Category("Data"), Description("The parameter of SecondaryActionCommand.")]
    public object SecondaryActionCommandParameter { get => _secondary.CommandParameter; set => _secondary.CommandParameter = value; }

    /// <summary>
    /// Gets or sets the image displayed in preference to Icon and the default art.
    /// </summary>
    /// <remarks>
    /// The caller retains ownership. Clearing Image reveals Icon or the Kind illustration.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Bindable(true), Category("Appearance"), Description("Borrowed image displayed before Icon and default art.")]
    public Image Image { get => image; set { if (ReferenceEquals(image, value)) return; image = value; StateChanged(); } }

    /// <summary>
    /// Gets or sets a Wisej theme image name or URL. Empty uses the Kind illustration.
    /// </summary>
    [DefaultValue(""), Localizable(true), Bindable(true), Category("Appearance"), Description("Theme image name or URL; empty uses the Kind illustration.")]
    public string Icon { get => icon; set { value ??= ""; if (icon == value) return; icon = value; StateChanged(); } }

    /// <summary>
    /// Gets or sets the default illustration and localized explanation.
    /// </summary>
    [DefaultValue(EmptyStateKind.Empty), Category("Appearance"), Description("Selects default art and localized text.")]
    public EmptyStateKind Kind
    {
        get => kind;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(EmptyStateKind));
            if (kind == value) return;
            kind = value;
            StateChanged();
        }
    }

    /// <summary>
    /// Gets or sets whether a compact horizontal layout is used.
    /// </summary>
    [DefaultValue(false), Category("Appearance"), Description("Uses a compact horizontal layout.")]
    public bool Compact { get => compact; set { if (compact == value) return; compact = value; StateChanged(); } }

    /// <summary>
    /// Gets or sets whether the themed dashed outline is displayed.
    /// </summary>
    [DefaultValue(false), Category("Appearance"), Description("Displays the themed dashed border.")]
    public bool Bordered { get => bordered; set { if (bordered == value) return; bordered = value; StateChanged(); } }

    /// <summary>
    /// Gets or sets an existing DataGridView or ListView whose empty collection controls this overlay.
    /// </summary>
    /// <remarks>
    /// The overlay becomes a sibling of the target and tracks its bounds and visibility.
    /// Collection and binding events update it automatically. A grid's new-record placeholder
    /// does not count as data. Call RefreshTarget after changing VirtualListSize.
    /// The target is never hidden or disposed. Clear this property for standalone use.
    /// Do not use a target in a layout-managed container such as FlowLayoutPanel.
    /// </remarks>
    /// <example>
    /// <code>
    /// <![CDATA[
    /// var empty = new EmptyState { TargetControl = ordersGrid, Title = "No orders" };
    /// ordersGrid.Rows.Add("Order 123"); // Automatically hides the overlay.
    /// ]]>
    /// </code>
    /// </example>
    [DefaultValue(null), Category("Behavior"), Description("Grid or list covered when its collection is empty.")]
    public Control TargetControl
    {
        get => targetControl;
        set
        {
            if (ReferenceEquals(targetControl, value)) return;
            if (value != null && !IsGridOrList(value))
                throw new ArgumentException("TargetControl must be a DataGridView or ListView.", nameof(value));
            for (Control ancestor = value; ancestor != null; ancestor = ancestor.Parent)
                if (ReferenceEquals(ancestor, this)) throw new ArgumentException("TargetControl cannot be a descendant.", nameof(value));
            DetachTarget();
            targetControl = value;
            AttachTarget();
            RefreshTarget();
        }
    }

    /// <summary>
    /// Gets or sets outer-container tab participation. Action buttons remain reachable when false.
    /// </summary>
    [DefaultValue(false)]
    public new bool TabStop { get => base.TabStop; set => base.TabStop = value; }


    /// <summary>
    /// Gets the default 420 by 220 pixel size.
    /// </summary>
    protected override Size DefaultSize => new Size(420, 220);
    #endregion

    #region Methods

    /// <summary>
    /// Synchronizes visibility after changes without collection events, such as VirtualListSize changes.
    /// </summary>
    [Description("Refreshes target bounds and empty-collection visibility.")]
    public void RefreshTarget()
    {
        if (targetControl == null || targetControl.IsDisposed || IsDisposed || syncingTarget) return;
        syncingTarget = true;
        try
        {
            int count = TargetItemCount(targetControl);
            Dock = DockStyle.None;
            Anchor = AnchorStyles.Top | AnchorStyles.Left;
            Parent = targetControl.Parent;
            Bounds = targetControl.Bounds;
            Visible = targetControl.Visible && count == 0;
            if (Visible) BringToFront();
        }
        finally { syncingTarget = false; }
    }
    #endregion

    #region Implementation

    private string title, description, actionText, secondaryActionText;
    private string icon = "";
    private Image image;
    private EmptyStateKind kind;
    private bool compact, bordered, syncingTarget;
    private Control targetControl;

    private void AttachTarget()
    {
        if (targetControl == null) return;
        targetControl.LocationChanged += TargetChanged;
        targetControl.SizeChanged += TargetChanged;
        targetControl.ParentChanged += TargetChanged;
        targetControl.VisibleChanged += TargetChanged;
        targetControl.Disposed += TargetDisposed;
        AttachCollectionEvents(targetControl, true);
    }

    private void DetachTarget()
    {
        if (targetControl == null) return;
        targetControl.LocationChanged -= TargetChanged;
        targetControl.SizeChanged -= TargetChanged;
        targetControl.ParentChanged -= TargetChanged;
        targetControl.VisibleChanged -= TargetChanged;
        targetControl.Disposed -= TargetDisposed;
        AttachCollectionEvents(targetControl, false);
    }

    private void TargetChanged(object sender, EventArgs e) => RefreshTarget();

    private void TargetDisposed(object sender, EventArgs e)
    {
        DetachTarget();
        targetControl = null;
        Visible = false;
    }

    /// <summary>
    /// Releases target subscriptions without disposing the borrowed target or image.
    /// </summary>
    /// <param name="disposing">Whether managed resources can be released.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing) { DetachTarget(); targetControl = null; DisposeNT(); }
        base.Dispose(disposing);
    }
    #endregion

}
