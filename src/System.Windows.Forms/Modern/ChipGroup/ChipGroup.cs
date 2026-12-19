// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// Displays wrapping selectable chips with optional counts and close buttons.
/// </summary>
/// <remarks>
/// Uses the same Items and selection API as SegmentedButton. Appearance styles each chip independently.
/// Stretch places each chip on its own row and fills the available width. Closing removes the item and updates selection before ChipClosed.
/// Segment.Count is nullable; null hides a count even when ShowCounts is true. Disabled chips cannot be closed by users.
/// </remarks>
/// <example>
/// <code>
/// <![CDATA[
/// var filters = new ChipGroup { SelectionMode = SegmentSelectionMode.Multiple, Closable = true, ShowCounts = true };
/// filters.Items.Add(new Segment { Text = "Open", Count = 24, Value = "open" });
/// filters.Items.Add(new Segment { Text = "Assigned", Count = 8, Value = "mine" });
/// filters.SetSelected(0, true);
/// filters.ChipClosed += (s, e) => MessageBox.Show("Removed " + e.Item.Text);
/// Controls.Add(filters);
/// ]]>
/// </code>
/// </example>
[ToolboxItem(true), DefaultProperty(nameof(Items)), DefaultEvent(nameof(SelectionChanged))]
[Description("Wrapping selectable chips with optional counts and close actions.")]
[Category("Modern")]
public partial class ChipGroup : SegmentedButton
{
    #region Events

    private static readonly object s_chipClosedEvent = new();

    /// <summary>
    /// Occurs after a user closes and removes a chip. Index is its former position.
    /// </summary>
    [Category("Action"), Description("Occurs after a user closes and removes a chip.")]
    public event EventHandler<SegmentEventArgs> ChipClosed
    {
        add => Events.AddHandler(s_chipClosedEvent, value);
        remove => Events.RemoveHandler(s_chipClosedEvent, value);
    }

    /// <summary>
    /// Raises ChipClosed, including derived overrides without subscribers.
    /// </summary>
    /// <param name="e">Removed chip data.</param>
    protected virtual void OnChipClosed(SegmentEventArgs e) => ((EventHandler<SegmentEventArgs>)Events[s_chipClosedEvent])?.Invoke(this, e);
    #endregion

    #region Properties

    /// <summary>
    /// Gets or sets whether non-null segment counts are displayed.
    /// </summary>
    [DefaultValue(false), Category("Appearance"), Description("Whether non-null Segment.Count values are displayed.")]
    public bool ShowCounts { get => showCounts; set { if (showCounts == value) return; showCounts = value; ViewChanged(); } }

    /// <summary>
    /// Gets or sets whether enabled chips expose an independent close action.
    /// </summary>
    [DefaultValue(false), Category("Behavior"), Description("Whether enabled chips expose a separate close action.")]
    public bool Closable { get => closable; set { if (closable == value) return; closable = value; ViewChanged(); } }

    /// <summary>
    /// Gets the default 360 by 120 pixel wrapping area.
    /// </summary>
    protected override Size DefaultSize => new Size(360, 120);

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
            ViewChanged();
        }
    }
    #endregion

    #region Implementation

    private string closeText;

    private bool showCounts, closable;
    #endregion

}
