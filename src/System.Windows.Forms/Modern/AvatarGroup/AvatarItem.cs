// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.ComponentModel;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// Describes one portrait and its optional inline labels.
/// </summary>
/// <remarks>
/// Images are borrowed, never disposed.
/// An item can belong to one AvatarItemCollection at a time. Property changes update its owner automatically.
/// </remarks>
/// <example>
/// <code>
/// <![CDATA[
/// group.Items.Add(new AvatarItem { Text = "Saoirse Kovač", Presence = AvatarPresence.Online });
/// ]]>
/// </code>
/// </example>
[TypeConverter(typeof(ExpandableObjectConverter)), DefaultProperty(nameof(Text))]
public class AvatarItem : INotifyPropertyChanged
{

    #region Events

    /// <summary>
    /// Occurs when a portrait property changes.
    /// </summary>
    public event PropertyChangedEventHandler PropertyChanged;

    #endregion

    #region Properties

    /// <summary>
    /// Gets or sets the name used to derive up to two initials.
    /// </summary>
    [DefaultValue(""), Bindable(true), Localizable(true), Category("Appearance"), Description("The name used to generate initials.")]
    public string Text
    {
        get => text;
        set { value ??= ""; Set(ref text, value); }
    }

    /// <summary>
    /// Gets or sets the portrait image. The caller retains ownership.
    /// </summary>
    [DefaultValue(null), Bindable(true), Localizable(true), Category("Appearance"), Description("The portrait image; the caller retains ownership.")]
    public Image Image
    {
        get => image;
        set { Set(ref image, value); }
    }

    /// <summary>
    /// Gets or sets the outline shape.
    /// </summary>
    [DefaultValue(AvatarShape.Circle), Category("Appearance"), Description("The portrait outline: circle, rounded rectangle, or square.")]
    public AvatarShape Shape
    {
        get => shape;
        set { Avatar.ValidateEnum(value); Set(ref shape, value); }
    }

    /// <summary>
    /// Gets or sets the presence indicator.
    /// </summary>
    [DefaultValue(AvatarPresence.None), Category("Appearance"), Description("The presence indicator displayed on the portrait.")]
    public AvatarPresence Presence
    {
        get => presence;
        set { Avatar.ValidateEnum(value); Set(ref presence, value); }
    }

    /// <summary>
    /// Gets or sets whether a deterministic color is chosen from Text.
    /// </summary>
    [DefaultValue(true), Category("Appearance"), Description("Selects a deterministic theme color from Text.")]
    public bool AutoColor
    {
        get => autoColor;
        set { Set(ref autoColor, value); }
    }

    /// <summary>
    /// Gets or sets the primary label displayed beside the portrait.
    /// </summary>
    [DefaultValue(""), Bindable(true), Localizable(true), Category("Appearance"), Description("The primary text displayed beside the portrait.")]
    public string Label
    {
        get => label;
        set { value ??= ""; Set(ref label, value); }
    }

    /// <summary>
    /// Gets or sets the secondary label displayed beside the portrait.
    /// </summary>
    [DefaultValue(""), Bindable(true), Localizable(true), Category("Appearance"), Description("The secondary text displayed beside the portrait.")]
    public string SubLabel
    {
        get => subLabel;
        set { value ??= ""; Set(ref subLabel, value); }
    }

    /// <summary>
    /// Gets or sets application data retained only on the server.
    /// </summary>
    [DefaultValue(null), Bindable(true), Category("Data"), Description("Application data retained only on the server.")]
    public object Tag { get; set; }

    #endregion

    #region Implementation

    private string text = "";
    private Image image = null;
    private AvatarShape shape = AvatarShape.Circle;
    private AvatarPresence presence = AvatarPresence.None;
    private bool autoColor = true;
    private string label = "";
    private string subLabel = "";

    internal string Key { get; } = Guid.NewGuid().ToString("N");
    internal AvatarItemCollection Owner { get; set; }

    private void Set<T>(ref T field, T value, [CallerMemberName] string name = null)
    {
        if (Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    internal object Render() => new
    {
        id = Key, text = Text, source = Image == null ? "" : EncodeImage(Image),
        shape = Shape, presence = Presence,
        autoColor = AutoColor, label = Label, subLabel = SubLabel
    };

    private static string EncodeImage(Image image)
    {
        using var stream = new MemoryStream();
        lock (image) image.Save(stream, ImageFormat.Png);
        return "data:image/png;base64," + Convert.ToBase64String(stream.ToArray());
    }

    #endregion

}
