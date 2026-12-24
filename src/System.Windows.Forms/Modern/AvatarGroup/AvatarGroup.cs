// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.ComponentModel;
using System.Globalization;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// Displays overlapping avatars followed by an interactive hidden-item count.
/// </summary>
/// <remarks>
/// MaxVisible limits portraits, not stored items. The overflow indicator is additional.
/// Labels are available as accessible names and tooltips; group portraits do not display inline labels.
/// Changes to an item automatically update the group. Images remain owned by the caller.
/// </remarks>
/// <example>
/// <code>
/// <![CDATA[
/// var group = new AvatarGroup { MaxVisible = 3, Overlap = 10, Size = new Size(240, 48) };
/// group.Items.Add(new AvatarItem { Text = "Francesca Longo", Tag = 42 });
/// group.ItemClick += (s, e) => MessageBox.Show(e.Item.Text);
/// group.OverflowClick += (s, e) => MessageBox.Show("Show all members");
/// Controls.Add(group);
/// ]]>
/// </code>
/// </example>
[ToolboxItem(true), DefaultProperty(nameof(Items)), DefaultEvent(nameof(ItemClick))]
[Description("Displays overlapping avatars and an overflow count.")]
[Category("Modern")]
public partial class AvatarGroup : Control
{
    #region Constructors

    /// <summary>
    /// Creates an empty group displaying up to five 40 pixel portraits.
    /// </summary>
    public AvatarGroup()
    {
        TabStop = false;
        SetStyle(ControlStyles.Selectable, false);
        InitializeNT();
        Items = new AvatarItemCollection();
        Items.Changed += OnItemsChanged;
    }
    #endregion

    #region Events

    private static readonly object s_itemClickEvent = new();
    private static readonly object s_overflowClickEvent = new();

    /// <summary>
    /// Occurs when a visible portrait is activated.
    /// </summary>
    [Category("Action"), Description("Occurs when a visible avatar is activated.")]
    public event EventHandler<AvatarItemEventArgs> ItemClick
    {
        add => Events.AddHandler(s_itemClickEvent, value);
        remove => Events.RemoveHandler(s_itemClickEvent, value);
    }

    /// <summary>
    /// Occurs when the overflow indicator is activated.
    /// </summary>
    [Category("Action"), Description("Occurs when the overflow count is activated.")]
    public event EventHandler OverflowClick
    {
        add => Events.AddHandler(s_overflowClickEvent, value);
        remove => Events.RemoveHandler(s_overflowClickEvent, value);
    }

    /// <summary>
    /// Raises ItemClick, including for derived controls without event subscribers.
    /// </summary>
    /// <param name="e">Activated item data.</param>
    protected virtual void OnItemClick(AvatarItemEventArgs e) => ((EventHandler<AvatarItemEventArgs>)Events[s_itemClickEvent])?.Invoke(this, e);

    /// <summary>
    /// Raises OverflowClick.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnOverflowClick(EventArgs e) => ((EventHandler)Events[s_overflowClickEvent])?.Invoke(this, e);
    #endregion

    #region Properties

    /// <summary>
    /// Gets the ordered avatar collection.
    /// </summary>
    [Category("Data"), Description("The ordered collection of avatar items.")]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    [Design.DesignerActionList]
    public AvatarItemCollection Items { get; }

    /// <summary>
    /// Gets or sets the maximum number of portraits, from zero upward. The default is five.
    /// </summary>
    /// <remarks>
    /// Zero shows only the overflow count when items exist. Increasing the limit never removes stored items.
    /// </remarks>
    [DefaultValue(5), Category("Behavior"), Description("The maximum visible portraits; zero shows only the overflow count.")]
    public int MaxVisible
    {
        get => maxVisible;
        set { if (value < 0) throw new ArgumentOutOfRangeException(nameof(value)); if (maxVisible == value) return; maxVisible = value; ViewChanged(); }
    }

    /// <summary>
    /// Gets or sets the portrait diameter from 16 to 256 pixels. The default is 40.
    /// </summary>
    [DefaultValue(40), Category("Appearance"), Description("The portrait diameter in pixels, from 16 to 256.")]
    public int AvatarSize
    {
        get => avatarSize;
        set { Avatar.ValidateSize(value); if (avatarSize == value) return; avatarSize = value; ViewChanged(); }
    }

    /// <summary>
    /// Gets or sets the overlap in pixels, from zero to 255. The default is 10.
    /// </summary>
    /// <remarks>
    /// Effective overlap is capped at AvatarSize minus eight pixels so every visible portrait retains a hit target.
    /// </remarks>
    [DefaultValue(10), Category("Appearance"), Description("The overlap in pixels, capped visually to leave eight pixels of each portrait exposed.")]
    public int Overlap
    {
        get => overlap;
        set { if (value < 0 || value > 255) throw new ArgumentOutOfRangeException(nameof(value)); if (overlap == value) return; overlap = value; ViewChanged(); }
    }

    /// <summary>
    /// Gets or sets participation of the group container in tab navigation; portraits have their own tab stops.
    /// </summary>
    [DefaultValue(false)]
    public new bool TabStop { get => base.TabStop; set => base.TabStop = value; }


    /// <summary>
    /// Gets the default 200 by 40 group size.
    /// </summary>
    protected override Size DefaultSize => new Size(200, 40);

    /// <summary>
    /// Gets or sets the localized override for the "online" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “online”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string OnlineText
    {
        get => onlineText;
        set
        {
            if (onlineText == value) return;
            onlineText = value;
            ViewChanged();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "away" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “away”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string AwayText
    {
        get => awayText;
        set
        {
            if (awayText == value) return;
            awayText = value;
            ViewChanged();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "busy" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “busy”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string BusyText
    {
        get => busyText;
        set
        {
            if (busyText == value) return;
            busyText = value;
            ViewChanged();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "offline" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “offline”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string OfflineText
    {
        get => offlineText;
        set
        {
            if (offlineText == value) return;
            offlineText = value;
            ViewChanged();
        }
    }
    #endregion

    #region Methods

    /// <summary>
    /// Detaches observation and releases items without disposing their images.
    /// </summary>
    /// <param name="disposing">Whether managed resources should be released.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing) { Items.Changed -= OnItemsChanged; Items.Clear(); DisposeNT(); }
        base.Dispose(disposing);
    }
    #endregion

    #region Implementation

    private string onlineText;
    private string awayText;
    private string busyText;
    private string offlineText;

    private int maxVisible = 5, avatarSize = 40, overlap = 10, revision;
    private bool ShouldSerializeItems() => Items.Count != 0;
    private void OnItemsChanged(object sender, EventArgs e) => ViewChanged();
    private void ViewChanged() { unchecked { revision++; } SyncPortraits(); Invalidate(); }
    #endregion

}
