// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;

namespace System.Windows.Forms.Suite;

/// <summary>
///  A pane of a <see cref="DockWorkspace"/>: a panel with a title that the user can dock at an edge, put behind a button
///  at the edge, move to a window of its own, or open as a tab of the document area.
/// </summary>
/// <remarks>
///  <para>
///   Set <see cref="Kind"/>, <see cref="Edge"/>, <see cref="PaneSize"/> and <see cref="State"/> before the pane is added
///   to <see cref="DockWorkspace.Panes"/>: they say where it starts. Give it a <see cref="Control.Name"/>: saved layouts
///   know the panes by it.
///  </para>
/// </remarks>
[ToolboxItem(false)]
[DesignTimeVisible(false)]
[DefaultProperty(nameof(Text))]
[DefaultEvent(nameof(StateChanged))]
public class DockPane : Panel
{
    private static readonly object s_stateChangedEvent = new();
    private static readonly object s_closingEvent = new();
    private static readonly object s_closedEvent = new();

    private DockPaneState _state = DockPaneState.Docked;
    private DockPaneKind _kind;
    private DockEdge _edge;
    private Size _paneSize = new(240, 200);
    private Image? _image;
    private string _toolTipText = string.Empty;
    private bool _canClose = true;
    private Rectangle _floatingBounds;
    private Control? _lastFocused;

    /// <summary>Creates a tool pane.</summary>
    public DockPane()
    {
        SetStyle(ControlStyles.CacheText | ControlStyles.Selectable, true);
        TabStop = false;
    }

    /// <summary>Creates a tool pane with a title.</summary>
    public DockPane(string text) : this() => Text = text;

    /// <summary>Creates a pane with a title and a content that fills it.</summary>
    public DockPane(string text, Control content) : this(text)
    {
        ArgumentNullException.ThrowIfNull(content);
        content.Dock = DockStyle.Fill;
        Controls.Add(content);
    }

    /// <summary>The workspace it belongs to.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public DockWorkspace? Workspace { get; internal set; }

    /// <summary>The group that shows it as a tab now (also in a floating window or sliding out), or null.</summary>
    internal DockGroupNode? Group { get; set; }

    /// <summary>The group of the workspace it goes back to when it is docked again.</summary>
    internal DockGroupNode? HomeGroup { get; set; }

    /// <summary>The place it had among the tabs of <see cref="HomeGroup"/>.</summary>
    internal int HomeIndex { get; set; }

    /// <summary>The state it had before it was hidden.</summary>
    internal DockPaneState StateBeforeHidden { get; set; }

    /// <summary>The measured width of its tab, or -1.</summary>
    internal int TabTextWidth { get; set; } = -1;

    /// <summary>The title.</summary>
    [Browsable(true)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    [Localizable(true)]
    [Category("Appearance")]
    [Description("The title of the pane, on its tab and its caption.")]
    [Bindable(true)]
    public override string Text
    {
        get => base.Text;
#pragma warning disable CS8765 // As Control.Text: null is taken as an empty text.
        set => base.Text = value;
#pragma warning restore CS8765
    }

    /// <summary>What the pane is for: a tool at the edges, or a document.</summary>
    [Category("Docking")]
    [Description("Whether the pane is a tool at the edges of the workspace or a document in its middle.")]
    [DefaultValue(DockPaneKind.Tool)]
    public DockPaneKind Kind
    {
        get => _kind;
        set
        {
            if (value is not (DockPaneKind.Tool or DockPaneKind.Document))
            {
                throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(DockPaneKind));
            }

            if (_kind != value)
            {
                _kind = value;
                Workspace?.OnPaneKindChanged(this);
            }
        }
    }

    /// <summary>
    ///  Where the pane is. Set before it is added, it is where the pane starts; later it moves the pane, as
    ///  <see cref="Open"/>, <see cref="Float()"/>, <see cref="AutoHide"/> do.
    /// </summary>
    [Category("Docking")]
    [Description("Whether the pane is docked, behind a button at the edge, in its own window, or hidden.")]
    [DefaultValue(DockPaneState.Docked)]
    public DockPaneState State
    {
        get => _state;
        set
        {
            if (value is < DockPaneState.Docked or > DockPaneState.Hidden)
            {
                throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(DockPaneState));
            }

            if (_state == value)
            {
                return;
            }

            if (Workspace is { } workspace)
            {
                workspace.SetPaneState(this, value);
            }
            else
            {
                _state = value;
            }
        }
    }

    /// <summary>The edge a tool pane starts at, and slides out from when it is auto-hidden.</summary>
    [Category("Docking")]
    [Description("The edge of the workspace the pane starts at, and slides out from.")]
    [DefaultValue(DockEdge.Left)]
    public DockEdge Edge
    {
        get => _edge;
        set
        {
            if (value is < DockEdge.Left or > DockEdge.Bottom)
            {
                throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(DockEdge));
            }

            if (_edge != value)
            {
                _edge = value;
                Workspace?.OnPaneEdgeChanged(this);
            }
        }
    }

    /// <summary>The size of the pane when it is docked at an edge (the width at the left and right, the height at the top and bottom) or slides out.</summary>
    [Category("Docking")]
    [Description("The width of the pane at the left and right edges, and its height at the top and bottom.")]
    [DefaultValue(typeof(Size), "240, 200")]
    public Size PaneSize
    {
        get => _paneSize;
        set
        {
            SetPaneSizeCore(value);
            Workspace?.OnPaneSizeChanged(this);
        }
    }

    internal void SetPaneSizeCore(Size size)
        => _paneSize = new Size(Math.Max(DockSurface.MinimumGroupSize, size.Width), Math.Max(DockSurface.MinimumGroupSize, size.Height));

    /// <summary>The bounds of the pane's own window on the screen: where it was last, or where it will open.</summary>
    [Category("Docking")]
    [Description("The bounds of the pane's own window on the screen. Empty: near the workspace.")]
    [DefaultValue(typeof(Rectangle), "0, 0, 0, 0")]
    public Rectangle FloatingBounds
    {
        get => _state == DockPaneState.Floating && Group?.View?.Surface?.FloatingWindow is { } window ? window.RestoredBounds : _floatingBounds;
        set => _floatingBounds = value;
    }

    /// <summary>The places the user can move the pane to. Code can move it anywhere.</summary>
    [Category("Docking")]
    [Description("The places the user can move the pane to.")]
    [DefaultValue(DockPlaces.All)]
    public DockPlaces AllowedPlaces { get; set; } = DockPlaces.All;

    /// <summary>Whether the user can close the pane.</summary>
    [Category("Docking")]
    [Description("Whether the user can close the pane.")]
    [DefaultValue(true)]
    public bool CanClose
    {
        get => _canClose;
        set
        {
            if (_canClose != value)
            {
                _canClose = value;
                NoteAppearance();
            }
        }
    }

    /// <summary>Whether closing hides or disposes the pane.</summary>
    [Category("Docking")]
    [Description("Whether closing hides the pane or disposes it. Default: a document is disposed, a tool pane hidden.")]
    [DefaultValue(DockCloseAction.Default)]
    public DockCloseAction CloseAction { get; set; }

    /// <summary>A small picture on the tab and the caption (16 by 16 pixels).</summary>
    [Category("Appearance")]
    [Description("The picture on the tab of the pane.")]
    [DefaultValue(null)]
    public Image? Image
    {
        get => _image;
        set
        {
            if (_image != value)
            {
                _image = value;
                NoteAppearance();
            }
        }
    }

    /// <summary>The tooltip of the tab: a path, for example. Empty: the title when it is cut off.</summary>
    [Category("Appearance")]
    [Description("The tooltip of the tab.")]
    [DefaultValue("")]
    [Localizable(true)]
    public string ToolTipText
    {
        get => _toolTipText;
        set => _toolTipText = value ?? string.Empty;
    }

    /// <summary>Whether it is the pane the user works in.</summary>
    [Browsable(false)]
    public bool IsActive => Workspace?.ActivePane == this;

    /// <summary>Whether it is on the screen: not hidden, not behind a button or another tab.</summary>
    [Browsable(false)]
    public bool IsShown => Group is { } group && group.Selected == this;

    /// <summary>Occurs when <see cref="State"/> has changed.</summary>
    [Category("Docking")]
    [Description("Occurs when the pane was docked, auto-hidden, floated or hidden.")]
    public event EventHandler? StateChanged
    {
        add => Events.AddHandler(s_stateChangedEvent, value);
        remove => Events.RemoveHandler(s_stateChangedEvent, value);
    }

    /// <summary>Occurs before the pane is closed; it can be cancelled.</summary>
    [Category("Docking")]
    [Description("Occurs before the pane is closed.")]
    public event CancelEventHandler? Closing
    {
        add => Events.AddHandler(s_closingEvent, value);
        remove => Events.RemoveHandler(s_closingEvent, value);
    }

    /// <summary>Occurs when the pane was closed, before a document is disposed.</summary>
    [Category("Docking")]
    [Description("Occurs when the pane was closed.")]
    public event EventHandler? Closed
    {
        add => Events.AddHandler(s_closedEvent, value);
        remove => Events.RemoveHandler(s_closedEvent, value);
    }

    /// <summary>Shows the pane where it was last and gives it the focus.</summary>
    public void Open() => Required().Activate(this);

    /// <summary>Shows the pane and gives it the focus.</summary>
    public new void Activate() => Required().Activate(this);

    /// <summary>Moves the pane to a window of its own, where it was last.</summary>
    public void Float() => Required().Float(this);

    /// <summary>Moves the pane behind a button at its edge of the workspace.</summary>
    public void AutoHide() => Required().AutoHide(this);

    /// <summary>Closes the pane: see <see cref="CloseAction"/>. False: a handler of <see cref="Closing"/> cancelled it.</summary>
    public bool Close() => Required().Close(this);

    private DockWorkspace Required() => Workspace ?? throw new InvalidOperationException("The pane is not in a workspace: add it to DockWorkspace.Panes first.");

    internal bool HidesOnClose => CloseAction == DockCloseAction.Hide || (CloseAction == DockCloseAction.Default && _kind == DockPaneKind.Tool);

    internal bool Allows(DockPlaces place) => (AllowedPlaces & place) == place;

    /// <summary>Records the state; the workspace has moved the pane already.</summary>
    internal bool SetStateCore(DockPaneState state)
    {
        bool changed = _state != state;
        _state = state;
        return changed;
    }

    internal void SetEdgeCore(DockEdge edge) => _edge = edge;

    /// <summary>Raises the <see cref="StateChanged"/> event.</summary>
    protected internal virtual void OnStateChanged(EventArgs e) => (Events[s_stateChangedEvent] as EventHandler)?.Invoke(this, e);

    /// <summary>Raises the <see cref="Closing"/> event.</summary>
    protected internal virtual void OnClosing(CancelEventArgs e) => (Events[s_closingEvent] as CancelEventHandler)?.Invoke(this, e);

    /// <summary>Raises the <see cref="Closed"/> event.</summary>
    protected internal virtual void OnClosed(EventArgs e) => (Events[s_closedEvent] as EventHandler)?.Invoke(this, e);

    /// <summary>The title or the picture changed: its tab and its button have another size.</summary>
    private void NoteAppearance()
    {
        TabTextWidth = -1;
        Workspace?.OnPaneAppearanceChanged(this);
    }

    /// <inheritdoc/>
    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        NoteAppearance();
    }

    /// <inheritdoc/>
    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        NoteAppearance();
    }

    /// <inheritdoc/>
    protected internal override void OnEnter(EventArgs e)
    {
        base.OnEnter(e);
        Workspace?.NoteActive(this);
    }

    /// <inheritdoc/>
    protected internal override void OnLeave(EventArgs e)
    {
        _lastFocused = NTWindowManager.PreviousFocusedControl is { } previous && Contains(previous) ? previous : _lastFocused;
        base.OnLeave(e);
    }

    /// <inheritdoc/>
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!ContainsFocus)
        {
            FocusContent();
        }
    }

    /// <summary>Gives the focus to the control of the pane that had it last, or to the first one.</summary>
    internal void FocusContent()
    {
        if (ContainsFocus)
        {
            return;
        }

        if (_lastFocused is { IsDisposed: false, CanFocus: true } last && Contains(last) && last.Focus())
        {
            return;
        }

        if (!SelectNextControl(null, forward: true, tabStopOnly: true, nested: true, wrap: false) || !ContainsFocus)
        {
            Focus();
        }
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _lastFocused = null;
            Workspace?.OnPaneDisposed(this);
        }

        base.Dispose(disposing);
    }

    /// <inheritdoc/>
    protected override AccessibleObject CreateAccessibilityInstance() => new PaneAccessibleObject(this);

    private sealed class PaneAccessibleObject(DockPane owner) : ControlAccessibleObject(owner)
    {
        public override AccessibleRole Role => owner.AccessibleRole == AccessibleRole.Default ? AccessibleRole.Pane : owner.AccessibleRole;

        public override string? Name => owner.AccessibleName ?? owner.Text;
    }

    // The workspace places the pane: what Control offers for that is not for the designer.

    /// <summary>Not used: the workspace places the pane.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override AnchorStyles Anchor { get => base.Anchor; set => base.Anchor = value; }

    /// <summary>Not used: the workspace places the pane.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override DockStyle Dock { get => base.Dock; set => base.Dock = value; }

    /// <summary>Not used: the workspace places the pane.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new Point Location { get => base.Location; set => base.Location = value; }

    /// <summary>Not used: the workspace shows and hides the pane. See <see cref="IsShown"/> and <see cref="State"/>.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new bool Visible { get => base.Visible; set => base.Visible = value; }

    /// <summary>Not used.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override bool AutoSize { get => base.AutoSize; set => base.AutoSize = value; }

    /// <summary>Not used.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new int TabIndex { get => base.TabIndex; set => base.TabIndex = value; }

    /// <summary>Not used.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new bool TabStop { get => base.TabStop; set => base.TabStop = value; }
}

/// <summary>The panes of a <see cref="DockWorkspace"/>, wherever they are.</summary>
public sealed class DockPaneCollection : System.Collections.ObjectModel.Collection<DockPane>
{
    private readonly DockWorkspace _workspace;

    internal DockPaneCollection(DockWorkspace workspace) => _workspace = workspace;

    /// <summary>The pane with a <see cref="Control.Name"/>, or null.</summary>
    public DockPane? this[string name]
    {
        get
        {
            foreach (DockPane pane in this)
            {
                if (string.Equals(pane.Name, name, StringComparison.Ordinal))
                {
                    return pane;
                }
            }

            return null;
        }
    }

    /// <summary>Adds a tool pane with a title and a content at an edge.</summary>
    public DockPane AddTool(string name, string text, Control content, DockEdge edge = DockEdge.Left)
    {
        DockPane pane = new(text, content) { Name = name, Edge = edge };
        Add(pane);
        return pane;
    }

    /// <summary>Adds a document with a title and a content.</summary>
    public DockPane AddDocument(string name, string text, Control content)
    {
        DockPane pane = new(text, content) { Name = name, Kind = DockPaneKind.Document };
        Add(pane);
        return pane;
    }

    /// <summary>Adds several panes; the workspace is laid out once.</summary>
    public void AddRange(params DockPane[] panes)
    {
        ArgumentNullException.ThrowIfNull(panes);
        _workspace.BeginUpdate();
        try
        {
            foreach (DockPane pane in panes)
            {
                Add(pane);
            }
        }
        finally
        {
            _workspace.EndUpdate();
        }
    }

    /// <inheritdoc/>
    protected override void InsertItem(int index, DockPane item)
    {
        ArgumentNullException.ThrowIfNull(item);
        ObjectDisposedException.ThrowIf(item.IsDisposed, item);
        if (item.Workspace is { } other)
        {
            if (other == _workspace)
            {
                throw new ArgumentException("The pane is in the workspace already.", nameof(item));
            }

            other.Panes.Remove(item);
        }

        base.InsertItem(index, item);
        _workspace.OnPaneAdded(item);
    }

    /// <inheritdoc/>
    protected override void RemoveItem(int index)
    {
        DockPane pane = this[index];
        base.RemoveItem(index);
        _workspace.OnPaneRemoved(pane);
    }

    /// <inheritdoc/>
    protected override void SetItem(int index, DockPane item)
    {
        if (this[index] != item)
        {
            RemoveItem(index);
            InsertItem(index, item);
        }
    }

    /// <inheritdoc/>
    protected override void ClearItems()
    {
        _workspace.BeginUpdate();
        try
        {
            while (Count > 0)
            {
                RemoveItem(Count - 1);
            }
        }
        finally
        {
            _workspace.EndUpdate();
        }
    }
}
