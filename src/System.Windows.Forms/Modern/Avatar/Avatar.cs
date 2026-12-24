// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// Displays an image or generated initials, a presence indicator, and optional inline labels.
/// </summary>
/// <remarks>
/// AvatarSize is the portrait diameter in pixels; the inherited Size controls the entire surface including labels.
/// Text uses the first grapheme of the first and last name. Empty names display a neutral placeholder.
/// Failed images fall back to initials. Image instances remain owned by the caller.
/// </remarks>
/// <example>
/// <code>
/// <![CDATA[
/// var avatar = new Avatar {
///  Text = "Saoirse Kovač", Label = "Saoirse Kovač", SubLabel = "Finance",
///  Presence = AvatarPresence.Online, AvatarSize = (int)AvatarSizePreset.M,
///  Size = new Size(280, 48)
/// };
/// avatar.Click += (s, e) => MessageBox.Show(avatar.Text);
/// Controls.Add(avatar);
/// ]]>
/// </code>
/// </example>
[ToolboxItem(true), DefaultProperty(nameof(Text)), DefaultEvent(nameof(Click))]
[Description("Displays a portrait or initials with presence and optional labels.")]
[Category("Modern")]
public partial class Avatar : Control
{
    #region Constructors

    /// <summary>
    /// Creates a focusable portrait with a 40 pixel diameter.
    /// </summary>
    public Avatar()
    {
        model.PropertyChanged += (_, _) => Invalidate();
        InitializeNT();
    }
    #endregion

    #region Properties

    /// <summary>
    /// Gets or sets the name used to derive up to two initials.
    /// </summary>
    [DefaultValue(""), Bindable(true), Localizable(true), Category("Appearance"), Description("The name used to generate initials.")]
    [Design.DesignerActionList]
    public override string Text { get => base.Text; set { value ??= ""; model.Text = value; base.Text = value; } }

    /// <summary>
    /// Gets or sets the portrait image. The caller retains ownership.
    /// </summary>
    [DefaultValue(null), Bindable(true), Localizable(true), Category("Appearance"), Description("The portrait image; the caller retains ownership.")]
    [Design.DesignerActionList]
    public Image Image { get => model.Image; set => model.Image = value; }

    /// <summary>
    /// Gets or sets the outline shape.
    /// </summary>
    [DefaultValue(AvatarShape.Circle), Category("Appearance"), Description("The portrait outline: circle, rounded rectangle, or square.")]
    public AvatarShape Shape { get => model.Shape; set => model.Shape = value; }

    /// <summary>
    /// Gets or sets the presence indicator.
    /// </summary>
    [DefaultValue(AvatarPresence.None), Category("Appearance"), Description("The presence indicator displayed on the portrait.")]
    public AvatarPresence Presence { get => model.Presence; set => model.Presence = value; }

    /// <summary>
    /// Gets or sets whether a deterministic color is chosen from Text.
    /// </summary>
    [DefaultValue(true), Category("Appearance"), Description("Selects a deterministic theme color from Text.")]
    public bool AutoColor { get => model.AutoColor; set => model.AutoColor = value; }

    /// <summary>
    /// Gets or sets the primary label displayed beside the portrait.
    /// </summary>
    [DefaultValue(""), Bindable(true), Localizable(true), Category("Appearance"), Description("The primary text displayed beside the portrait.")]
    public string Label { get => model.Label; set => model.Label = value; }

    /// <summary>
    /// Gets or sets the secondary label displayed beside the portrait.
    /// </summary>
    [DefaultValue(""), Bindable(true), Localizable(true), Category("Appearance"), Description("The secondary text displayed beside the portrait.")]
    public string SubLabel { get => model.SubLabel; set => model.SubLabel = value; }

    /// <summary>
    /// Gets or sets the portrait diameter, from 16 to 256 pixels. The default is 40.
    /// </summary>
    /// <remarks>
    /// Use AvatarSizePreset values cast to int for standard sizes. This does not change the inherited control Size.
    /// </remarks>
    [DefaultValue(40), Category("Appearance"), Description("The portrait diameter in pixels, from 16 to 256.")]
    public int AvatarSize
    {
        get => avatarSize;
        set { ValidateSize(value); if (avatarSize == value) return; avatarSize = value; Invalidate(); }
    }

    /// <summary>
    /// Gets the default 40 by 40 control size.
    /// </summary>
    protected override Size DefaultSize => new Size(40, 40);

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
            Invalidate();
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
            Invalidate();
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
            Invalidate();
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
            Invalidate();
        }
    }
    #endregion

    #region Implementation

    private string onlineText;
    private string awayText;
    private string busyText;
    private string offlineText;

    internal readonly AvatarItem model = new AvatarItem();
    private int avatarSize = 40;

    internal static void ValidateSize(int value)
    {
        if (value < 16 || value > 256) throw new ArgumentOutOfRangeException(nameof(value), "AvatarSize must be between 16 and 256 pixels.");
    }

    internal static void ValidateEnum<T>(T value) where T : struct, Enum
    {
        if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), Convert.ToInt32(value), typeof(T));
    }
    #endregion

}
