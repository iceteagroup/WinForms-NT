// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// Displays a compact status or category label with an optional icon, status dot, and close button.
/// </summary>
/// <remarks>
/// Text is plain text. Selectable enables user toggling; Selected can always be set in code.
/// Closing raises CloseClick without removing or disposing the control. ChipSize is a visual preset,
/// while the inherited Size specifies outer bounds. Click is available even when Selectable is false.
/// </remarks>
/// <example>
/// <code>
/// <![CDATA[
/// var chip = new ChipLabel {
///  Text = "Healthy", Tone = ChipTone.Success, ShowDot = true,
///  Closable = true, Selectable = true, Size = new Size(120, 28)
/// };
/// chip.CloseClick += (s, e) => chip.Visible = false;
/// Controls.Add(chip);
/// ]]>
/// </code>
/// </example>
[ToolboxItem(true), DefaultProperty(nameof(Text)), DefaultEvent(nameof(Click))]
[Description("Displays a compact status or category with an optional icon, dot, and close action.")]
[Category("Modern")]
public partial class ChipLabel : Control
{
    #region Events

    private static readonly object s_closeClickEvent = new();
    private static readonly object s_selectedChangedEvent = new();

    /// <summary>
    /// Occurs when the separate close button is activated. The control remains alive and visible.
    /// </summary>
    [Category("Action"), Description("Occurs when close is activated; the control is not automatically removed.")]
    public event EventHandler CloseClick
    {
        add => Events.AddHandler(s_closeClickEvent, value);
        remove => Events.RemoveHandler(s_closeClickEvent, value);
    }

    /// <summary>
    /// Occurs when Selected changes through code or user interaction.
    /// </summary>
    [Category("Property Changed"), Description("Occurs when Selected changes.")]
    public event EventHandler SelectedChanged
    {
        add => Events.AddHandler(s_selectedChangedEvent, value);
        remove => Events.RemoveHandler(s_selectedChangedEvent, value);
    }

    /// <summary>
    /// Raises the CloseClick event.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnCloseClick(EventArgs e) => ((EventHandler)Events[s_closeClickEvent])?.Invoke(this, e);

    /// <summary>
    /// Raises the SelectedChanged event.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnSelectedChanged(EventArgs e) => ((EventHandler)Events[s_selectedChangedEvent])?.Invoke(this, e);
    #endregion

    #region Properties

    /// <summary>
    /// Gets or sets the plain text caption. Null becomes an empty string.
    /// </summary>
    [DefaultValue(""), Bindable(true), Localizable(true), Category("Appearance"), Description("The plain text caption.")]
    [Design.DesignerActionList]
    public override string Text { get => base.Text; set => base.Text = value ?? ""; }

    /// <summary>
    /// Gets or sets an image source (a file path, file URL or data URI) displayed before the text.
    /// </summary>
    [DefaultValue(""), Bindable(true), Localizable(true), Category("Appearance"), Description("The image source or theme image name.")]
    public string Icon { get => icon; set { value ??= ""; if (icon == value) return; icon = value; Invalidate(); } }

    /// <summary>
    /// Gets or sets the soft, filled, or outline color treatment.
    /// </summary>
    [DefaultValue(ChipVariant.Soft), Category("Appearance"), Description("The soft, filled, or outline treatment.")]
    public ChipVariant Variant
    {
        get => variant;
        set { ValidateEnum(value); if (variant == value) return; variant = value; Invalidate(); }
    }

    /// <summary>
    /// Gets or sets the semantic color palette.
    /// </summary>
    [DefaultValue(ChipTone.Neutral), Category("Appearance"), Description("The semantic color palette.")]
    public ChipTone Tone
    {
        get => tone;
        set { ValidateEnum(value); if (tone == value) return; tone = value; Invalidate(); }
    }

    /// <summary>
    /// Gets or sets the pill or rounded rectangle shape.
    /// </summary>
    [DefaultValue(ChipShape.Pill), Category("Appearance"), Description("The pill or rounded rectangle shape.")]
    public ChipShape Shape
    {
        get => shape;
        set { ValidateEnum(value); if (shape == value) return; shape = value; Invalidate(); }
    }

    /// <summary>
    /// Gets or sets the spacing and font preset. The inherited Size still controls the outer bounds.
    /// </summary>
    [DefaultValue(ChipSize.Medium), Category("Appearance"), Description("The spacing and font preset, independent of the outer Size.")]
    public ChipSize ChipSize
    {
        get => chipSize;
        set { ValidateEnum(value); if (chipSize == value) return; chipSize = value; Invalidate(); }
    }

    /// <summary>
    /// Gets or sets whether a status dot appears before the text.
    /// </summary>
    [DefaultValue(false), Category("Appearance"), Description("Whether a status dot is visible.")]
    public bool ShowDot
    {
        get => showDot;
        set { if (showDot == value) return; showDot = value; Invalidate(); }
    }

    /// <summary>
    /// Gets or sets whether the visible status dot pulses. Reduced motion preferences disable animation.
    /// </summary>
    [DefaultValue(false), Category("Appearance"), Description("Whether the status dot pulses when reduced motion is not requested.")]
    public bool Pulse
    {
        get => pulse;
        set { if (pulse == value) return; pulse = value; Invalidate(); }
    }

    /// <summary>
    /// Gets or sets whether a separate close button is displayed.
    /// </summary>
    [DefaultValue(false), Category("Behavior"), Description("Whether the separate close action is visible.")]
    public bool Closable
    {
        get => closable;
        set { if (closable == value) return; closable = value; Invalidate(); }
    }

    /// <summary>
    /// Gets or sets whether activation toggles Selected. Click is raised in either mode.
    /// </summary>
    /// <remarks>
    /// This is unrelated to ControlStyles.Selectable (keyboard focus), which it does not modify.
    /// Turning Selectable off preserves Selected. Programmatic selection remains available.
    /// </remarks>
    [DefaultValue(false), Category("Behavior"), Description("Whether activation toggles Selected.")]
    public bool Selectable { get => selectable; set { if (selectable == value) return; selectable = value; Invalidate(); } }

    /// <summary>
    /// Gets or sets the selection state, raising SelectedChanged once for each actual change.
    /// </summary>
    [DefaultValue(false), Bindable(true), Category("Behavior"), Description("The selection state.")]
    public bool Selected
    {
        get => selected;
        set { if (selected == value) return; selected = value; Invalidate(); OnSelectedChanged(EventArgs.Empty); }
    }

    /// <summary>
    /// Gets the default outer size of 100 by 28 pixels.
    /// </summary>
    protected override Size DefaultSize => new Size(100, 28);

    /// <summary>
    /// Gets or sets the localized override for the "Close {0}" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// {0} is the item caption. Literal braces can be written as <c>{{</c> and <c>}}</c>.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Close {0}”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string CloseText
    {
        get => closeText;
        set
        {
            if (closeText == value) return;
            closeText = value;
            Invalidate();
        }
    }
    #endregion

    #region Implementation

    private string closeText;

    private string icon = "";
    private ChipVariant variant = ChipVariant.Soft;
    private ChipTone tone = ChipTone.Neutral;
    private ChipShape shape = ChipShape.Pill;
    private ChipSize chipSize = ChipSize.Medium;
    private bool showDot = false;
    private bool pulse = false;
    private bool closable = false;
    private bool selectable, selected;

    private static void ValidateEnum<T>(T value) where T : struct, Enum
    {
        if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), Convert.ToInt32(value), typeof(T));
    }
    #endregion

}
