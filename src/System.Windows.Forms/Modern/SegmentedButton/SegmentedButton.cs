// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.ComponentModel;
using System.Globalization;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
/// Displays a compact row of exclusive or multiple choices.
/// </summary>
/// <remarks>
/// Selection follows segment identity across collection edits. Removing a selected segment clears that selection.
/// Disabled items retain selection and can be selected programmatically. No option is selected automatically.
/// AllowDeselect constrains user activation only; server code may always clear selection.
/// </remarks>
/// <example>
/// <code>
/// <![CDATA[
/// var choices = new SegmentedButton { Appearance = SegmentAppearance.Outlined };
/// choices.Items.Add(new Segment { Text = "1H", Value = 1 });
/// choices.Items.Add(new Segment { Text = "24H", Value = 24 });
/// choices.SelectedIndex = 1;
/// choices.SelectionChanged += (s, e) => MessageBox.Show(choices.SelectedItem?.Text);
/// Controls.Add(choices);
/// ]]>
/// </code>
/// </example>
[ToolboxItem(true), DefaultProperty(nameof(Items)), DefaultEvent(nameof(SelectionChanged))]
[Description("Compact single or multiple selection.")]
[Category("Modern")]
public partial class SegmentedButton : Control
{
    #region Constructors

    /// <summary>
    /// Creates an empty selector with medium raised options.
    /// </summary>
    public SegmentedButton()
    {
        TabStop = false;
        SetStyle(ControlStyles.Selectable, false);
        InitializeNT();
        Items = new SegmentCollection();
        Items.Changed += OnItemsChanged;
    }
    #endregion

    #region Events

    private static readonly object s_selectedIndexChangedEvent = new();
    private static readonly object s_selectionChangedEvent = new();
    private static readonly object s_itemClickEvent = new();

    /// <summary>
    /// Occurs when the first selected collection index changes.
    /// </summary>
    [Category("Property Changed"), Description("Occurs when the first selected index changes.")]
    public event EventHandler SelectedIndexChanged
    {
        add => Events.AddHandler(s_selectedIndexChangedEvent, value);
        remove => Events.RemoveHandler(s_selectedIndexChangedEvent, value);
    }

    /// <summary>
    /// Raises SelectedIndexChanged, including overrides without subscribers.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnSelectedIndexChanged(EventArgs e) => ((EventHandler)Events[s_selectedIndexChangedEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs when selected segment identities change.
    /// </summary>
    [Category("Property Changed"), Description("Occurs when selected item identities change.")]
    public event EventHandler SelectionChanged
    {
        add => Events.AddHandler(s_selectionChangedEvent, value);
        remove => Events.RemoveHandler(s_selectionChangedEvent, value);
    }

    /// <summary>
    /// Raises SelectionChanged, including overrides without subscribers.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnSelectionChanged(EventArgs e) => ((EventHandler)Events[s_selectionChangedEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs after user activation and its selection notifications, if the activated item still exists and is enabled.
    /// </summary>
    [Category("Action"), Description("Occurs after an enabled option is activated.")]
    public event EventHandler<SegmentEventArgs> ItemClick
    {
        add => Events.AddHandler(s_itemClickEvent, value);
        remove => Events.RemoveHandler(s_itemClickEvent, value);
    }

    /// <summary>
    /// Raises ItemClick, including overrides without subscribers.
    /// </summary>
    /// <param name="e">Event data.</param>
    protected virtual void OnItemClick(SegmentEventArgs e) => ((EventHandler<SegmentEventArgs>)Events[s_itemClickEvent])?.Invoke(this, e);
    #endregion

    #region Properties

    /// <summary>
    /// Gets the owned, ordered options. Property edits automatically update the widget.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content), Category("Data"), Description("Ordered selectable options.")]
    [Design.DesignerActionList]
    public SegmentCollection Items { get; }

    /// <summary>
    /// Gets the first selected index or sets the sole selected option; -1 clears all selection.
    /// </summary>
    /// <remarks>
    /// The setter replaces selection even in Multiple mode. Use SetSelected to add or remove individual selections.
    /// </remarks>
    [DefaultValue(-1), Bindable(true), Category("Data"), Description("First selected index; assigning replaces all selections. -1 clears selection.")]
    public int SelectedIndex
    {
        get => Items.Select((item, index) => (item, index)).Where(x => selected.Contains(x.item)).Select(x => x.index).DefaultIfEmpty(-1).First();
        set { if (value < -1 || value >= Items.Count) throw new ArgumentOutOfRangeException(nameof(value)); ReplaceSelection(value < 0 ? Array.Empty<Segment>() : new[] { Items[value] }); }
    }

    /// <summary>
    /// Gets the first selected item or sets the sole selected option; null clears selection.
    /// </summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Segment SelectedItem
    {
        get => SelectedIndex < 0 ? null : Items[SelectedIndex];
        set { if (value != null && !Items.Contains(value)) throw new ArgumentException("The segment is not in Items.", nameof(value)); SelectedIndex = value == null ? -1 : Items.IndexOf(value); }
    }

    /// <summary>
    /// Gets a snapshot of selected indexes in collection order.
    /// </summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int[] SelectedIndices => Items.Select((item, index) => (item, index)).Where(x => selected.Contains(x.item)).Select(x => x.index).ToArray();

    /// <summary>
    /// Gets a snapshot of selected items in collection order.
    /// </summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Segment[] SelectedItems => Items.Where(selected.Contains).ToArray();

    /// <summary>
    /// Gets or sets single or multiple selection. Switching to One retains only the first selected item.
    /// </summary>
    [DefaultValue(SegmentSelectionMode.One), Category("Behavior"), Description("One or Multiple selection; One retains only the first selection.")]
    public SegmentSelectionMode SelectionMode
    {
        get => selectionMode;
        set
        {
            if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(SegmentSelectionMode));
            if (selectionMode == value) return;
            selectionMode = value;
            ViewChanged();
            if (value == SegmentSelectionMode.One && selected.Count > 1) ReplaceSelection(new[] { SelectedItem });
        }
    }

    /// <summary>
    /// Gets or sets whether user activation may remove the final selection.
    /// </summary>
    [DefaultValue(false), Category("Behavior"), Description("Whether user activation may remove the final selection.")]
    public bool AllowDeselect
    {
        get => allowdeselect;
        set {  if (allowdeselect == value) return; allowdeselect = value; ViewChanged(); }
    }

    /// <summary>
    /// Gets or sets the raised, outlined, or pill presentation.
    /// </summary>
    [DefaultValue(SegmentAppearance.Raised), Category("Appearance"), Description("Raised, Outlined, or Pill presentation.")]
    public SegmentAppearance Appearance
    {
        get => appearance;
        set { if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(SegmentAppearance)); if (appearance == value) return; appearance = value; ViewChanged(); }
    }

    /// <summary>
    /// Gets or sets the option padding and minimum height, independently of Control.Size.
    /// </summary>
    [DefaultValue(SegmentSize.Medium), Category("Appearance"), Description("Option padding and minimum height, independent of Control.Size.")]
    public SegmentSize SegmentSize
    {
        get => segmentsize;
        set { if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(SegmentSize)); if (segmentsize == value) return; segmentsize = value; ViewChanged(); }
    }

    /// <summary>
    /// Gets or sets whether options share the full available width.
    /// </summary>
    [DefaultValue(false), Category("Appearance"), Description("Whether options fill the available width.")]
    public bool Stretch
    {
        get => stretch;
        set {  if (stretch == value) return; stretch = value; ViewChanged(); }
    }

    /// <summary>
    /// Gets or sets whether the container participates in tab navigation. Child options have their own tab stops.
    /// </summary>
    [DefaultValue(false)]
    public new bool TabStop { get => base.TabStop; set => base.TabStop = value; }


    /// <summary>
    /// Gets the default 300 by 48 pixel size, including room around focused options.
    /// </summary>
    protected override Size DefaultSize => new Size(300, 48);
    #endregion

    #region Methods

    /// <summary>
    /// Adds or removes an individual selection. Selecting in One mode replaces the previous selection.
    /// </summary>
    /// <param name="index">An existing item index.</param>
    /// <param name="value">True selects; false deselects, regardless of AllowDeselect.</param>
    /// <example>
    /// <code>
    /// <![CDATA[
    /// choices.SelectionMode = SegmentSelectionMode.Multiple;
    /// choices.SetSelected(0, true);
    /// choices.SetSelected(2, true);
    /// ]]>
    /// </code>
    /// </example>
    public void SetSelected(int index, bool value)
    {
        if (index < 0 || index >= Items.Count) throw new ArgumentOutOfRangeException(nameof(index));
        var next = new HashSet<Segment>(selected);
        if (value) { if (SelectionMode == SegmentSelectionMode.One) next.Clear(); next.Add(Items[index]); }
        else next.Remove(Items[index]);
        ReplaceSelection(next);
    }

    /// <summary>
    /// Requests a new client snapshot after a presentation property changes.
    /// </summary>
    protected void ViewChanged() { unchecked { revision++; } SyncOptions(); Invalidate(); }

    /// <summary>
    /// Releases item observation and ownership.
    /// </summary>
    /// <param name="disposing">Whether managed resources are being released.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing) { Items.Changed -= OnItemsChanged; Items.Clear(); selected.Clear(); DisposeNT(); }
        base.Dispose(disposing);
    }
    #endregion

    #region Implementation

    private readonly HashSet<Segment> selected = new HashSet<Segment>();
    private SegmentSelectionMode selectionMode;
    private SegmentAppearance appearance;
    private SegmentSize segmentsize = SegmentSize.Medium;
    private bool allowdeselect, stretch;
    private int revision, notifiedIndex = -1, selectionVersion;
    private bool ShouldSerializeItems() => Items.Count != 0;
    private void OnItemsChanged(object sender, EventArgs e)
    {
        bool changed = selected.RemoveWhere(item => !Items.Contains(item)) != 0;
        ViewChanged();
        NotifySelection(changed);
    }

    /// <summary>
    /// Applies a user activation of <paramref name="item"/>: toggles its selection within the AllowDeselect and
    /// SelectionMode rules, then raises ItemClick if the item still exists and is enabled.
    /// </summary>
    internal void ProcessItemClick(Segment item)
    {
        if (item == null || IsDisposed || !Enabled || !item.Enabled || !Items.Contains(item)) return;
        int expectedRevision = revision;
        bool wasSelected = selected.Contains(item);
        bool change = !wasSelected || (AllowDeselect || (SelectionMode == SegmentSelectionMode.Multiple && selected.Count > 1));
        if (change)
        {
            // Selection updates advance one revision; any further revision means a callback changed the snapshot.
            expectedRevision++;
            SetSelected(Items.IndexOf(item), !wasSelected);
        }
        if (revision == expectedRevision && !IsDisposed && Enabled && item.Enabled && Items.Contains(item)) OnItemClick(new SegmentEventArgs(item, Items.IndexOf(item)));
    }

    internal bool IsSelected(Segment item) => selected.Contains(item);
    private void ReplaceSelection(IEnumerable<Segment> items)
    {
        var next = new HashSet<Segment>(items);
        if (selected.SetEquals(next)) return;
        selected.Clear();
        selected.UnionWith(next);
        ViewChanged();
        NotifySelection(true);
    }
    private void NotifySelection(bool changed)
    {
        if (changed) selectionVersion++;
        int version = selectionVersion, index = SelectedIndex;
        bool indexChanged = notifiedIndex != index;
        notifiedIndex = index;
        if (indexChanged) OnSelectedIndexChanged(EventArgs.Empty);
        if (changed && !IsDisposed && selectionVersion == version) OnSelectionChanged(EventArgs.Empty);
    }
    #endregion

}
