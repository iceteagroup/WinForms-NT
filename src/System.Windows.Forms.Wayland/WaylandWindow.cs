// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms.Platform.Linux;
using System.Windows.Forms.Platform.Wayland.Native;

namespace System.Windows.Forms.Platform.Wayland;

/// <summary>
///  A <c>wl_surface</c> showing a WinForms-NT surface. Forms are xdg_toplevels (title, app id, parent for owned forms,
///  minimum and maximum sizes, maximized, fullscreen for a borderless form, minimized), with client-side decorations
///  asked through xdg-decoration: WinForms-NT draws the caption and the borders, and a press on them starts the
///  compositor's interactive move or resize (<c>xdg_toplevel.move</c>, <c>resize</c>). The window geometry leaves out the
///  invisible resize margin of the chrome. Popups (menus, dropdowns) and tooltips are xdg_popups positioned relative to
///  their owner, the only place Wayland lets a client choose; tooltips take no input (an empty input region).
/// </summary>
/// <remarks>
///  Coordinates: Wayland surface coordinates are logical units, the same as WinForms-NT's. <see cref="Scale"/> is the
///  buffer scale: the compositor's preferred fractional scale (wp_fractional_scale_v1, with a viewport giving the buffer
///  its logical size), else its preferred integer buffer scale (wl_surface v6), else the largest scale of the outputs the
///  surface is on, or WINFORMS_NT_SCALE. Wayland does not tell clients where their windows are: <see cref="Bounds"/> keeps
///  the position WinForms-NT gave the window, and popups are placed by their offset from their owner's.
/// </remarks>
internal sealed unsafe class WaylandWindow : IPlatformWindow, IAtSpiWindowHost, IWaylandTouchWindow
{
    // xdg_toplevel.resize_edge.
    private const uint EdgeTop = 1;
    private const uint EdgeBottom = 2;
    private const uint EdgeLeft = 4;
    private const uint EdgeRight = 8;

    // xdg_toplevel.state.
    private const uint StateMaximized = 1;
    private const uint StateFullscreen = 2;
    private const uint StateResizing = 3;
    private const uint StateActivated = 4;
    private const uint StateTiledLeft = 5;
    private const uint StateTiledBottom = 8;

    /// <summary>The most buffers a window keeps (the compositor may hold two while the third is drawn).</summary>
    private const int MaxBuffers = 4;

    private readonly WaylandPlatform _platform;
    private readonly PlatformWindowOptions _options;
    private readonly WaylandWindow? _owner;
    private readonly bool _isPopup;
    private readonly WlProxy _surface;
    private readonly WlProxy? _viewport;
    private readonly WlProxy? _fractionalScale;
    private readonly List<WaylandBuffer> _buffers = [];
    private readonly HashSet<WaylandOutput> _enteredOutputs = [];
    private Rectangle _bounds;
    private float _scale;
    private float? _preferredFractionalScale;
    private int? _preferredBufferScale;
    private string _title;
    private bool _visible;
    private bool _closed;
    private bool _topMost;
    private double _opacity = 1;
    private Size _minimumSize;
    private Size _maximumSize;
    private FormWindowState _state;
    private FormWindowState _pendingState;
    private Size _restoreSize;
    private bool _activated;
    private bool _minimizedRequested;
    private bool _stateRequested;

    // xdg-shell role objects (while shown).
    private WlProxy? _xdgSurface;
    private WlProxy? _toplevel;
    private WlProxy? _popup;
    private WlProxy? _decoration;
    private WaylandWindow? _popupParent;
    private bool _configured;
    private bool _inConfigure;
    private Size _configureSize;
    private uint[] _configureStates = [];
    private Rectangle _geometry;
    private readonly List<Size> _committedGeometries = [];

    // Presenting: the buffer drawn and not committed yet (waiting for the frame callback or the first configure), its
    // damage, the frame callback of the last commit.
    private WaylandBuffer? _pending;
    private Rectangle _pendingDamage;
    private WlProxy? _frameCallback;
    private bool _forceCommit;
    private Size _committedSize;

    // Shows the surface while the GPU holds its pixels: there are no buffers then (PresentFromGpu).
    private WindowPresenter? _presenter;
    private Bitmap? _presentAfterConfigure;
    private int _committedBufferScale = 1;

    // The managed chrome: a press on the caption moves the window once the pointer leaves the drag size.
    private bool _captionPressed;
    private PointF _captionPress;

    private bool _disposing;
    private bool _wantsText;
    private bool _textEditing;
    private Rectangle _textCaret;

    internal WaylandWindow(WaylandPlatform platform, PlatformWindowOptions options, IPlatformWindowSink sink)
    {
        _platform = platform;
        _options = options;
        Sink = sink;
        _bounds = options.Bounds;
        _bounds.Size = new Size(Math.Max(1, _bounds.Width), Math.Max(1, _bounds.Height));
        _title = options.Title ?? string.Empty;
        _topMost = options.TopMost;
        _minimumSize = options.MinimumSize;
        _maximumSize = options.MaximumSize;
        _isPopup = options.Kind is PlatformWindowKind.Popup or PlatformWindowKind.Tooltip;
        _owner = options.Owner as WaylandWindow;
        _scale = _owner?._scale ?? platform.InitialScale;

        _surface = platform.Compositor!.Create(0 /* create_surface */, WlProtocols.Core.Surface, [Wl.NewId]);
        _surface.Tag = this;
        _surface.Handler = OnSurface;
        if (platform.Viewporter is { } viewporter)
        {
            _viewport = viewporter.Create(1 /* get_viewport */, WlProtocols.Get("wp_viewport"), [Wl.NewId, Wl.Object(_surface)]);
        }

        if (platform.FractionalScaleManager is { } fractional && _viewport is not null && platform.ScaleOverride is null)
        {
            _fractionalScale = fractional.Create(1 /* get_fractional_scale */, WlProtocols.Get("wp_fractional_scale_v1"), [Wl.NewId, Wl.Object(_surface)]);
            _fractionalScale.Handler = (opcode, args) =>
            {
                if (opcode == 0)
                {
                    _preferredFractionalScale = args[0].U / 120f;
                    UpdateScale();
                }
            };
        }

        if (options.Kind == PlatformWindowKind.Tooltip)
        {
            // A tooltip never receives input (as WS_EX_TRANSPARENT on Win32): an empty input region.
            WlProxy region = platform.Compositor.Create(1 /* create_region */, WlProtocols.Core.Region, [Wl.NewId]);
            _surface.Send(5 /* set_input_region */, [Wl.Object(region)]);
            region.Destroy(0);
        }

        WaylandPlatform.Log($"{this} created: {options.Kind} {_bounds}, scale {_scale}{(options.Transparent ? ", transparent" : string.Empty)}");
    }

    internal IPlatformWindowSink Sink { get; }

    /// <summary>The outputs the surface is on.</summary>
    internal IReadOnlyCollection<WaylandOutput> EnteredOutputs => _enteredOutputs;

    /// <summary>The wl_surface of the window.</summary>
    internal WlProxy Surface => _surface;

    internal bool IsClosed => _closed;

    internal bool IsPopup => _isPopup;

    internal PlatformCursorShape CursorShape { get; private set; } = PlatformCursorShape.Default;

    internal Bitmap? CustomCursor { get; private set; }

    internal Point CustomHotSpot { get; private set; }

    /// <summary>Whether the compositor configured the shown window (its buffers can be committed).</summary>
    internal bool IsConfigured => _configured;

    /// <summary>The size of the last buffer committed (surface pixels), for the tests.</summary>
    internal Size CommittedSize => _committedSize;

    /// <summary>The number of commits with a buffer, for the tests.</summary>
    internal int CommitCount { get; private set; }

    /// <summary>The window geometry (logical surface coordinates) of the toplevel: the surface without the invisible margin.</summary>
    internal Rectangle Geometry => _geometry;

    public override string ToString() => $"wl_surface@{_surface}";

    // ---------------------------------------------------------------------------------------------------------
    // IPlatformWindow
    // ---------------------------------------------------------------------------------------------------------

    public Rectangle Bounds
    {
        get => _bounds;
        set
        {
            value.Size = new Size(Math.Max(1, value.Width), Math.Max(1, value.Height));
            if (_closed || _bounds == value)
            {
                return;
            }

            Rectangle previous = _bounds;
            _bounds = value;
            if (_isPopup)
            {
                if (_popup is not null)
                {
                    Reposition();
                }

                return;
            }

            if (previous.Size != value.Size)
            {
                if (!_options.Resizable)
                {
                    SendSizeLimits();
                }

                // A floating window takes the size of its next buffer (and window geometry).
                _forceCommit = true;
            }
        }
    }

    public float Scale => _scale;

    public string Title
    {
        get => _title;
        set
        {
            _title = value ?? string.Empty;
            SendTitle();
        }
    }

    public bool Visible => _visible;

    public FormWindowState WindowState
    {
        get => _state;
        set
        {
            if (_closed || _isPopup)
            {
                return;
            }

            if (_toplevel is null)
            {
                _pendingState = value;
                return;
            }

            if (value == _state && !(_minimizedRequested && value != FormWindowState.Minimized))
            {
                return;
            }

            RequestState(value);
        }
    }

    public bool TopMost
    {
        // Wayland has no "always on top" for clients: the value is kept.
        get => _topMost;
        set => _topMost = value;
    }

    public double Opacity
    {
        get => _opacity;
        set
        {
            double opacity = Math.Clamp(value, 0, 1);
            if (opacity == _opacity)
            {
                return;
            }

            bool formatChanged = (opacity < 1) != (_opacity < 1) && !_options.Transparent;
            _opacity = opacity;

            // The opacity is premultiplied into the pixels: every buffer needs them again.
            if (formatChanged)
            {
                DropBuffers();
            }

            foreach (WaylandBuffer buffer in _buffers)
            {
                buffer.Stale = new Rectangle(Point.Empty, buffer.Size);
            }

            if (_visible && !_closed)
            {
                _platform.Defer(() =>
                {
                    if (!_closed)
                    {
                        Sink.OnExposed();
                    }
                });
            }
        }
    }

    public Size MinimumSize
    {
        get => _minimumSize;
        set
        {
            _minimumSize = value;
            SendSizeLimits();
        }
    }

    public Size MaximumSize
    {
        get => _maximumSize;
        set
        {
            _maximumSize = value;
            SendSizeLimits();
        }
    }

    public nint NativeHandle => _closed ? 0 : _surface.Handle;

    public void Show(bool activate)
    {
        if (_closed)
        {
            return;
        }

        bool first = !_visible;
        _visible = true;
        if (_xdgSurface is null)
        {
            Map();
        }

        if (activate && !first)
        {
            Activate();
        }

        _accessibility?.AnnounceShown();
        Flush();
    }

    public void Hide()
    {
        if (_closed || !_visible)
        {
            return;
        }

        _visible = false;
        Unmap();
        _accessibility?.AnnounceHidden();
        Flush();
    }

    /// <summary>
    ///  Asks the compositor to activate the window: an xdg-activation token for the latest input of the seat (compositors
    ///  refuse activations without recent input, against focus stealing). Without xdg-activation nothing happens.
    /// </summary>
    public void Activate()
    {
        if (_closed || _isPopup || _toplevel is null || _activated || _platform.Activation is not { } activation)
        {
            return;
        }

        WlProxy token = activation.Create(1 /* get_activation_token */, WlProtocols.Get("xdg_activation_token_v1"), [Wl.NewId]);
        if (_platform.Seat is { } seat)
        {
            token.Send(0 /* set_serial */, [Wl.UInt(seat.LastSerial), Wl.Object(seat.Proxy)]);
            // The surface of the latest input: the window with the keyboard, else the one of the latest click or touch
            // (compositors grant activations asked from where the user just was).
            if ((seat.KeyboardWindow ?? seat.InputWindow) is { IsClosed: false } focused)
            {
                token.Send(2 /* set_surface */, [Wl.Object(focused._surface)]);
            }
        }

        token.Handler = (opcode, args) =>
        {
            if (opcode == 0 && !_closed && args[0].S is { } text)
            {
                byte[] bytes = Wl.Utf8(text);
                fixed (byte* p = bytes)
                {
                    activation.Send(2 /* activate */, [Wl.String(p), Wl.Object(_surface)]);
                }
            }

            token.Destroy(4 /* destroy */);
        };
        token.Send(3 /* commit */);
        Flush();
    }

    /// <summary>
    ///  The icon of the window through xdg-toplevel-icon-v1 when the compositor has it: square ARGB buffers at the sizes
    ///  it asked for (and the icon's own), applied with the next commit. Otherwise the compositor shows the icon of the
    ///  desktop entry of the app id (the entry assembly's name), as for every Wayland client.
    /// </summary>
    public void SetIcon(Bitmap? icon)
    {
        _icon = icon is null ? null : new Bitmap(icon);
        ApplyIcon();
    }

    private Bitmap? _icon;
    private readonly List<WaylandBuffer> _iconBuffers = [];

    /// <summary>The square sizes of the icon buffers (pure): the compositor's sizes, else 32 and 48, and the icon's own.</summary>
    internal static int[] IconSizes(IReadOnlyCollection<int> preferred, Size icon)
    {
        SortedSet<int> sizes = preferred.Count > 0 ? [.. preferred] : [32, 48];
        int own = Math.Max(icon.Width, icon.Height);
        if (own is > 0 and <= 512)
        {
            sizes.Add(own);
        }

        return [.. sizes];
    }

    private void ApplyIcon()
    {
        if (_toplevel is null || _closed || _platform.IconManager is not { } manager)
        {
            return;
        }

        foreach (WaylandBuffer old in _iconBuffers)
        {
            old.Dispose();
        }

        _iconBuffers.Clear();
        if (_icon is null)
        {
            manager.Send(2 /* set_icon */, [Wl.Object(_toplevel), Wl.Object(null)]);
            _forceCommit = true;
            return;
        }

        WlProxy icon = manager.Create(1 /* create_icon */, WlProtocols.Get("xdg_toplevel_icon_v1"), [Wl.NewId]);
        foreach (int size in IconSizes(_platform.IconSizes, _icon.Size))
        {
            using Bitmap square = new(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(square))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(_icon, new Rectangle(0, 0, size, size));
            }

            if (WaylandBuffer.Create(_platform.Shm!, size, size, WaylandBuffer.FormatArgb8888) is not { } buffer)
            {
                continue;
            }

            CopyPixels(square, new Rectangle(0, 0, size, size), buffer, 256);
            _iconBuffers.Add(buffer);
            icon.Send(2 /* add_buffer */, [Wl.Object(buffer.Buffer), Wl.Int(1)]);
        }

        manager.Send(2 /* set_icon */, [Wl.Object(_toplevel), Wl.Object(icon)]);

        // The icon object may go once assigned; its buffers stay until the next icon (the protocol asks for that).
        icon.Destroy(0);
        if (_configured)
        {
            CommitState();
        }

        Flush();
    }

    public void SetCursor(PlatformCursorShape shape, Bitmap? custom = null, Point hotSpot = default)
    {
        if (_closed)
        {
            return;
        }

        bool changed = shape != CursorShape || (shape == PlatformCursorShape.Custom && !ReferenceEquals(custom, CustomCursor));
        CursorShape = shape;
        CustomCursor = shape == PlatformCursorShape.Custom ? custom : null;
        CustomHotSpot = hotSpot;
        if (changed && _platform.Seat is { } seat)
        {
            seat.Cursors.Apply(this);
        }
    }

    /// <summary>
    ///  Nothing to do: while a button is held the compositor keeps sending the pointer's events to the surface it was
    ///  pressed on (the implicit grab), outside the surface too.
    /// </summary>
    public void SetMouseCapture(bool capture)
    {
    }

    public void StartTextInput(Rectangle caret)
    {
        _wantsText = true;
        if (!caret.IsEmpty)
        {
            _textCaret = caret;
        }

        UpdateTextInput();
    }

    public void StopTextInput()
    {
        _wantsText = false;
        UpdateTextInput();
    }

    public void SetTextEditing(bool editing, Rectangle caret)
    {
        bool changed = editing != _textEditing || (editing && caret != _textCaret);
        _textEditing = editing;
        if (editing)
        {
            _textCaret = caret;
            _accessibility?.OnCaretMoved();
        }

        if (changed)
        {
            UpdateTextInput();
        }
    }

    public void CompleteComposition() => _platform.Seat?.CompleteComposition(this);

    // The input method is enabled while the window has the focus and a text editor of it has the keyboard focus.
    private void UpdateTextInput() => _platform.Seat?.UpdateTextInput(this, _wantsText && _textEditing, _textCaret);

    internal void OnTextInputFocus() => UpdateTextInput();

    // ---------------------------------------------------------------------------------------------------------
    // Accessibility
    // ---------------------------------------------------------------------------------------------------------

    private AtSpiWindow? _accessibility;
    private bool _accessibilityCreated;

    /// <summary>
    ///  The AT-SPI2 bridge of the window (Orca), shared with the X11 and SDL3 backends (src/Shared/Linux); none for
    ///  tooltips or when disabled. Positions are relative to the window (Wayland has no screen coordinates).
    /// </summary>
    public IPlatformAccessibility? Accessibility
    {
        get
        {
            if (!_accessibilityCreated)
            {
                _accessibilityCreated = true;
                if (_options.Kind != PlatformWindowKind.Tooltip && AtSpiApplication.Enabled)
                {
                    _accessibility = new AtSpiWindow(this, screenCoordinates: false);
                }
            }

            return _accessibility;
        }
    }

    PlatformWindowKind IAtSpiWindowHost.Kind => _options.Kind;

    float IAtSpiWindowHost.Factor => 1;

    Point IAtSpiWindowHost.NativeOrigin => _bounds.Location;

    void IAtSpiWindowHost.Defer(Action action) => _platform.Defer(action);

    // ---------------------------------------------------------------------------------------------------------
    // Roles
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Whether maximizing makes the window fullscreen: a form without border (its surface needs no alpha: forms with
    ///  borders have rounded corners), which covers the whole monitor when maximized, as on Windows.
    /// </summary>
    private bool IsFullScreenKind => !_isPopup && !_options.Transparent;

    private void Map()
    {
        WlProxy wmBase = _platform.WmBase!;
        _configured = false;
        _committedSize = Size.Empty;
        if (_isPopup && PopupParent() is { } parent)
        {
            _popupParent = parent;
            parent.Children.Add(this);
            _xdgSurface = wmBase.Create(2 /* get_xdg_surface */, WlProtocols.Get("xdg_surface"), [Wl.NewId, Wl.Object(_surface)]);
            _xdgSurface.Handler = OnXdgSurface;
            WlProxy positioner = CreatePositioner(parent);
            _popup = _xdgSurface.Create(2 /* get_popup */, WlProtocols.Get("xdg_popup"), [Wl.NewId, Wl.Object(parent._xdgSurface), Wl.Object(positioner)]);
            positioner.Destroy(0);
            _popup.Handler = OnPopup;
            _surface.Send(6 /* commit */);
            WaylandPlatform.Log($"{this} mapped as a popup of {parent}");
            return;
        }

        _xdgSurface = wmBase.Create(2 /* get_xdg_surface */, WlProtocols.Get("xdg_surface"), [Wl.NewId, Wl.Object(_surface)]);
        _xdgSurface.Handler = OnXdgSurface;
        _toplevel = _xdgSurface.Create(1 /* get_toplevel */, WlProtocols.Get("xdg_toplevel"), [Wl.NewId]);
        _toplevel.Handler = OnToplevel;
        SendTitle();
        byte[] appId = Wl.Utf8(WaylandPlatform.ApplicationId);
        fixed (byte* p = appId)
        {
            _toplevel.Send(3 /* set_app_id */, [Wl.String(p)]);
        }

        if (_owner?.TopLevelOwner() is { _toplevel: { } ownerToplevel })
        {
            _toplevel.Send(1 /* set_parent */, [Wl.Object(ownerToplevel)]);
        }

        SendSizeLimits();
        ApplyIcon();
        if (_platform.DecorationManager is { } decorations)
        {
            // WinForms-NT draws its own caption and borders: client-side decorations (mode 1).
            _decoration = decorations.Create(1 /* get_toplevel_decoration */, WlProtocols.Get("zxdg_toplevel_decoration_v1"), [Wl.NewId, Wl.Object(_toplevel)]);
            _decoration.Handler = (_, args) => WaylandPlatform.Log($"{this} decoration mode {args[0].U}");
            _decoration.Send(1 /* set_mode */, [Wl.UInt(1)]);
        }

        FormWindowState pending = _pendingState;
        _pendingState = FormWindowState.Normal;
        if (pending == FormWindowState.Maximized)
        {
            RequestState(FormWindowState.Maximized);
        }

        // The initial commit without a buffer: the compositor answers with the first configure.
        _surface.Send(6 /* commit */);
        if (pending == FormWindowState.Minimized)
        {
            RequestState(FormWindowState.Minimized);
        }

        WaylandPlatform.Log($"{this} mapped as a toplevel");
    }

    /// <summary>The popups shown with this window as their parent (unmapped before it, as xdg-shell requires).</summary>
    private List<WaylandWindow> Children { get; } = [];

    // The xdg_surface a popup is placed relative to: its owner when shown, else the window with the keyboard, else any
    // shown window.
    private WaylandWindow? PopupParent()
    {
        for (WaylandWindow? owner = _owner; owner is not null; owner = owner._owner)
        {
            if (owner is { _closed: false, _xdgSurface: not null, _configured: true })
            {
                return owner;
            }
        }

        if (_platform.Seat?.KeyboardWindow is { _closed: false, _xdgSurface: not null, _configured: true } focused && focused != this)
        {
            return focused;
        }

        return _platform.Windows.FirstOrDefault(w => w != this && w is { _closed: false, _toplevel: not null, _configured: true });
    }

    private WaylandWindow? TopLevelOwner()
    {
        WaylandWindow? window = this;
        while (window is { _isPopup: true })
        {
            window = window._owner;
        }

        return window;
    }

    /// <summary>
    ///  The anchor of a popup: its offset from its parent's window geometry (pure). xdg-shell measures it from the
    ///  parent's geometry, which leaves out the parent's invisible margin.
    /// </summary>
    internal static Point PopupOffset(Rectangle popup, Rectangle parent, Point parentGeometryOrigin)
        => new(popup.X - parent.X - parentGeometryOrigin.X, popup.Y - parent.Y - parentGeometryOrigin.Y);

    private WlProxy CreatePositioner(WaylandWindow parent)
    {
        WlProxy positioner = _platform.WmBase!.Create(1 /* create_positioner */, WlProtocols.Get("xdg_positioner"), [Wl.NewId]);
        Point offset = PopupOffset(_bounds, parent._bounds, parent._geometry.Location);
        Rectangle geometry = parent._geometry.IsEmpty ? new Rectangle(Point.Empty, parent._bounds.Size) : parent._geometry;

        // The anchor rectangle stays inside the parent's geometry; the rest of the offset goes through set_offset, the
        // popup's top-left at the anchor point (anchor and gravity of the top-left corner).
        int anchorX = Math.Clamp(offset.X, 0, Math.Max(0, geometry.Width - 1));
        int anchorY = Math.Clamp(offset.Y, 0, Math.Max(0, geometry.Height - 1));
        positioner.Send(1 /* set_size */, [Wl.Int(_bounds.Width), Wl.Int(_bounds.Height)]);
        positioner.Send(2 /* set_anchor_rect */, [Wl.Int(anchorX), Wl.Int(anchorY), Wl.Int(1), Wl.Int(1)]);
        positioner.Send(3 /* set_anchor */, [Wl.UInt(5 /* top_left */)]);
        positioner.Send(4 /* set_gravity */, [Wl.UInt(8 /* bottom_right */)]);

        // Slide along the edges of the output rather than flip: WinForms-NT already chose the side (menus open upwards
        // near the bottom of the screen).
        positioner.Send(5 /* set_constraint_adjustment */, [Wl.UInt(1 | 2 /* slide_x | slide_y */)]);
        if (anchorX != offset.X || anchorY != offset.Y)
        {
            positioner.Send(6 /* set_offset */, [Wl.Int(offset.X - anchorX), Wl.Int(offset.Y - anchorY)]);
        }

        return positioner;
    }

    // A popup moved or resized while shown: repositioned (xdg_wm_base 3), else mapped again at the new place.
    private void Reposition()
    {
        if (_popup is null || _popupParent is not { } parent)
        {
            return;
        }

        if (_popup.Version >= 3)
        {
            WlProxy positioner = CreatePositioner(parent);
            _popup.Send(2 /* reposition */, [Wl.Object(positioner), Wl.UInt(0)]);
            positioner.Destroy(0);
            _forceCommit = true;
        }
        else
        {
            Unmap();
            Map();
        }

        Flush();
    }

    private void Unmap()
    {
        StopGpu();
        foreach (WaylandWindow child in Children.ToArray())
        {
            child.Unmap();
        }

        Children.Clear();
        _popupParent?.Children.Remove(this);
        _popupParent = null;
        _frameCallback?.DestroyLocal();
        _frameCallback = null;
        _popup?.Destroy(0);
        _popup = null;
        _decoration?.Destroy(0);
        _decoration = null;
        _toplevel?.Destroy(0);
        _toplevel = null;
        _xdgSurface?.Destroy(0);
        _xdgSurface = null;
        if (!_closed)
        {
            _surface.Send(1 /* attach */, [Wl.Object(null), Wl.Int(0), Wl.Int(0)]);
            _surface.Send(6 /* commit */);
        }

        _configured = false;
        _committedSize = Size.Empty;
        _geometry = Rectangle.Empty;
        if (_activated)
        {
            _activated = false;
            if (!_disposing)
            {
                Sink.OnActivated(false);
            }
        }

        // The buffers may be held by the compositor until it releases them; their pixels are kept.
        _pending = null;
        _pendingDamage = Rectangle.Empty;
        foreach (WaylandBuffer buffer in _buffers)
        {
            buffer.Stale = new Rectangle(Point.Empty, buffer.Size);
        }
    }

    private void SendTitle()
    {
        if (_toplevel is null || _closed)
        {
            return;
        }

        byte[] title = Wl.Utf8(_title);
        fixed (byte* p = title)
        {
            _toplevel.Send(2 /* set_title */, [Wl.String(p)]);
        }

        Flush();
    }

    // The minimum and maximum sizes of the window geometry (the logical size without the invisible margin).
    private void SendSizeLimits()
    {
        if (_toplevel is null || _closed)
        {
            return;
        }

        int margin = 2 * Margin();
        Size min = _minimumSize;
        Size max = _maximumSize;
        if (!_options.Resizable && _state == FormWindowState.Normal)
        {
            min = max = _bounds.Size;
        }

        _toplevel.Send(8 /* set_min_size */, [Wl.Int(min.Width > 0 ? Math.Max(1, min.Width - margin) : 0), Wl.Int(min.Height > 0 ? Math.Max(1, min.Height - margin) : 0)]);
        _toplevel.Send(7 /* set_max_size */, [Wl.Int(max.Width > 0 ? Math.Max(1, max.Width - margin) : 0), Wl.Int(max.Height > 0 ? Math.Max(1, max.Height - margin) : 0)]);
    }

    /// <summary>
    ///  The invisible margin around the visible frame (logical units): the resize margin of a sizable form's chrome
    ///  (NTFormChrome's, which depends on the theme and the state), none for a surface without transparency.
    /// </summary>
    private int Margin()
    {
        if (_isPopup || !_options.Transparent)
        {
            return 0;
        }

        try
        {
            return Sink is NTTopLevelWindow { Root: Form { TopLevel: true } form } ? Math.Clamp(NTFormChrome.GetInvisibleMargin(form), 0, 64) : 0;
        }
        catch (Exception e) when (e is ObjectDisposedException or InvalidOperationException)
        {
            return 0;
        }
    }

    private void RequestState(FormWindowState state)
    {
        if (_toplevel is null)
        {
            return;
        }

        WaylandPlatform.Log($"{this} asks for {state} ({_state} now)");

        switch (state)
        {
            case FormWindowState.Maximized:
                if (_state == FormWindowState.Normal)
                {
                    _restoreSize = _bounds.Size;
                }

                _stateRequested = true;

                _toplevel.Send(IsFullScreenKind ? 11u /* set_fullscreen */ : 9u /* set_maximized */, IsFullScreenKind ? [Wl.Object(null)] : []);
                break;
            case FormWindowState.Minimized:
                // xdg-shell never says whether a window is minimized: it is reported at once, and the window is normal
                // (or maximized) again when the compositor activates it.
                _toplevel.Send(13 /* set_minimized */);
                _minimizedRequested = true;
                if (_state != FormWindowState.Minimized)
                {
                    _state = FormWindowState.Minimized;
                    Sink.OnWindowStateChanged(FormWindowState.Minimized);
                }

                break;
            default:
                _stateRequested = true;
                _toplevel.Send(12 /* unset_fullscreen */);
                _toplevel.Send(10 /* unset_maximized */);
                if (_minimizedRequested)
                {
                    // Clients cannot unminimize: activation brings the window back where the compositor allows it.
                    _minimizedRequested = false;
                    _state = FormWindowState.Normal;
                    Sink.OnWindowStateChanged(FormWindowState.Normal);
                    Activate();
                }

                break;
        }

        Flush();
    }

    // ---------------------------------------------------------------------------------------------------------
    // Events of the roles
    // ---------------------------------------------------------------------------------------------------------

    private void OnToplevel(uint opcode, WlValue[] args)
    {
        switch (opcode)
        {
            case 0: // configure: width, height, states
                _configureSize = new Size(args[0].I, args[1].I);
                byte[] states = args[2].A ?? [];
                _configureStates = new uint[states.Length / 4];
                Buffer.BlockCopy(states, 0, _configureStates, 0, _configureStates.Length * 4);
                break;
            case 1: // close
                Sink.OnCloseRequested();
                break;
        }
    }

    private void OnPopup(uint opcode, WlValue[] args)
    {
        switch (opcode)
        {
            case 0: // configure: x, y, width, height (relative to the parent's geometry)
                WaylandPlatform.Log($"{this} popup configured at {args[0].I},{args[1].I} {args[2].I}x{args[3].I}");
                break;
            case 1: // popup_done: the compositor dismissed the popup (its parent went away)
                if (_visible)
                {
                    _platform.Defer(() =>
                    {
                        if (!_closed && _popup is not null && _visible)
                        {
                            Unmap();
                        }
                    });
                }

                break;
        }
    }

    private void OnXdgSurface(uint opcode, WlValue[] args)
    {
        if (opcode != 0 || _xdgSurface is null)
        {
            return;
        }

        uint serial = args[0].U;
        bool first = !_configured;
        _inConfigure = true;
        try
        {
            if (_toplevel is not null)
            {
                ApplyToplevelConfigure();
            }

            _xdgSurface.Send(4 /* ack_configure */, [Wl.UInt(serial)]);
            _configured = true;
        }
        finally
        {
            _inConfigure = false;
        }

        if (_closed || _xdgSurface is null)
        {
            return;
        }

        _forceCommit = true;
        if (_pending is not null)
        {
            Commit();
        }
        else if (_presentAfterConfigure is { } surface)
        {
            Present(surface, new Rectangle(Point.Empty, surface.Size));
        }
        else if (first || CommitCount == 0 || _committedSize.IsEmpty)
        {
            // Nothing drawn for this configure: the surface is painted and presented now (the commit maps it).
            Sink.OnExposed();
            if (_pending is null)
            {
                CommitState();
            }
        }
        else
        {
            CommitState();
        }

        Flush();
    }

    // The states and size of a toplevel configure.
    private void ApplyToplevelConfigure()
    {
        bool maximized = false;
        bool fullscreen = false;
        bool activated = false;
        bool tiled = false;
        bool resizing = false;
        foreach (uint state in _configureStates)
        {
            switch (state)
            {
                case StateMaximized:
                    maximized = true;
                    break;
                case StateFullscreen:
                    fullscreen = true;
                    break;
                case StateActivated:
                    activated = true;
                    break;
                case >= StateTiledLeft and <= StateTiledBottom:
                    tiled = true;
                    break;
                case StateResizing:
                    resizing = true;
                    break;
            }
        }

        FormWindowState state2 = maximized || fullscreen ? FormWindowState.Maximized : FormWindowState.Normal;
        if (_minimizedRequested && !activated && _state == FormWindowState.Minimized)
        {
            state2 = FormWindowState.Minimized;
        }
        else
        {
            _minimizedRequested = false;
        }

        // A state asked for and not granted (sway has no maximized floating windows): WinForms-NT, which took the new
        // state at once, is told the state the compositor applies.
        bool requested = _stateRequested;
        _stateRequested = false;
        if (requested && state2 == _state && _state != FormWindowState.Minimized)
        {
            Sink.OnWindowStateChanged(state2);
        }

        bool stateChanged = state2 != _state;
        if (state2 != _state)
        {
            if (_state == FormWindowState.Normal && state2 == FormWindowState.Maximized)
            {
                _restoreSize = _bounds.Size;
            }

            FormWindowState previous = _state;
            _state = state2;
            Sink.OnWindowStateChanged(state2);
            SendSizeLimits();
            if (state2 == FormWindowState.Normal && previous == FormWindowState.Maximized && (_configureSize.Width <= 0 || _configureSize.Height <= 0) && !_restoreSize.IsEmpty)
            {
                Resize(_restoreSize);
            }
        }

        if (_configureSize.Width > 0 && _configureSize.Height > 0 && (state2 != FormWindowState.Normal || tiled || resizing || stateChanged || _committedSize.IsEmpty || !IsPastGeometry(_configureSize)))
        {
            int margin = 2 * Margin();
            Size size = new(_configureSize.Width + margin, _configureSize.Height + margin);
            if (state2 == FormWindowState.Normal && !tiled)
            {
                // An interactive resize or the compositor's choice: within the limits of the form.
                size = Clamp(size);
            }

            Resize(size);
        }

        if (activated != _activated)
        {
            _activated = activated;
            Sink.OnActivated(activated);
            _accessibility?.OnActivated(activated);
            UpdateTextInput();
        }

        WaylandPlatform.Log($"{this} configured {_configureSize.Width}x{_configureSize.Height} [{string.Join(",", _configureStates)}]: {_state}, {_bounds.Size}, active {_activated}");
    }

    private Size Clamp(Size size)
    {
        int width = size.Width;
        int height = size.Height;
        if (_minimumSize.Width > 0)
        {
            width = Math.Max(width, _minimumSize.Width);
        }

        if (_minimumSize.Height > 0)
        {
            height = Math.Max(height, _minimumSize.Height);
        }

        if (_maximumSize.Width > 0)
        {
            width = Math.Min(width, _maximumSize.Width);
        }

        if (_maximumSize.Height > 0)
        {
            height = Math.Min(height, _maximumSize.Height);
        }

        return new Size(Math.Max(1, width), Math.Max(1, height));
    }

    /// <summary>
    ///  Whether a configured size is the current window geometry or one this window committed before it: compositors
    ///  (sway) answer a new geometry with a configure of that size, which can arrive after the next geometry was
    ///  committed. Taking such a past size would start a ping-pong between the two; only other sizes are the
    ///  compositor's (or the user's) choice.
    /// </summary>
    private bool IsPastGeometry(Size size) => size == _geometry.Size || _committedGeometries.Contains(size);

    private void Resize(Size size)
    {
        if (size == _bounds.Size)
        {
            return;
        }

        _bounds.Size = size;
        Sink.OnBoundsChanged(_bounds);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Surface and scale
    // ---------------------------------------------------------------------------------------------------------

    private void OnSurface(uint opcode, WlValue[] args)
    {
        switch (opcode)
        {
            case 0: // enter: output
                if (args[0].O?.Tag is WaylandOutput entered)
                {
                    _enteredOutputs.Add(entered);
                    UpdateScale();
                }

                break;
            case 1: // leave: output
                if (args[0].O?.Tag is WaylandOutput left && _enteredOutputs.Remove(left))
                {
                    UpdateScale();
                }

                break;
            case 2: // preferred_buffer_scale
                _preferredBufferScale = Math.Max(1, args[0].I);
                UpdateScale();
                break;
        }
    }

    internal void OnOutputRemoved(WaylandOutput output)
    {
        if (_enteredOutputs.Remove(output))
        {
            UpdateScale();
        }
    }

    /// <summary>
    ///  The scale of the surface from what the compositor said (pure): the override, else the preferred fractional scale,
    ///  else the preferred integer buffer scale, else the largest integer scale of the outputs the surface is on, else
    ///  <paramref name="current"/>. Without a viewport the scale must be a whole number (wl_surface.set_buffer_scale).
    /// </summary>
    internal static float ChooseScale(float? scaleOverride, float? fractional, int? preferredBufferScale, IEnumerable<int> outputScales, float current, bool hasViewport)
    {
        float scale = scaleOverride ?? fractional ?? preferredBufferScale ?? (outputScales.Any() ? outputScales.Max() : current);
        if (!hasViewport)
        {
            scale = MathF.Max(1, MathF.Round(scale));
        }

        return scale is > 0 and < 16 ? scale : 1;
    }

    private void UpdateScale()
    {
        if (_closed)
        {
            return;
        }

        // With wp_fractional_scale_v1 its preferred scale is the only one followed: the integer hints that come before it
        // (preferred_buffer_scale rounds 1.5 up to 2) would make the window flip between both.
        bool fractional = _fractionalScale is not null;
        float scale = ChooseScale(
            _platform.ScaleOverride,
            _preferredFractionalScale,
            fractional ? null : _preferredBufferScale,
            fractional ? [] : _enteredOutputs.Select(o => o.IntegerScale),
            _scale,
            _viewport is not null);
        if (scale == _scale)
        {
            return;
        }

        WaylandPlatform.Log($"{this} scale {_scale} -> {scale}");
        _scale = scale;
        Sink.OnScaleChanged(scale);
        if (_platform.Seat is { } seat && seat.PointerWindow == this)
        {
            seat.Cursors.Apply(this);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Presenting
    // ---------------------------------------------------------------------------------------------------------

    public void Present(Bitmap surface, Rectangle dirty)
    {
        if (_closed)
        {
            return;
        }

        Size size = surface.Size;
        dirty.Intersect(new Rectangle(Point.Empty, size));
        if (dirty.IsEmpty)
        {
            return;
        }

        if (PresentFromGpu(surface))
        {
            return;
        }

        if (_presenter is not null)
        {
            // The buffers start again. The presenter may have bound the surface to another way of synchronizing them.
            StopGpu();
            dirty = new Rectangle(Point.Empty, size);
        }

        WaylandBuffer? buffer = AcquireBuffer(size);
        if (buffer is null)
        {
            return;
        }

        Rectangle copy = buffer.Stale.IsEmpty ? dirty : Rectangle.Union(buffer.Stale, dirty);
        copy.Intersect(new Rectangle(Point.Empty, size));
        CopyPixels(surface, copy, buffer);
        buffer.Stale = Rectangle.Empty;
        foreach (WaylandBuffer other in _buffers)
        {
            if (other != buffer)
            {
                other.Stale = other.Stale.IsEmpty ? dirty : Rectangle.Union(other.Stale, dirty);
            }
        }

        _pending = buffer;
        _pendingDamage = _pendingDamage.IsEmpty ? dirty : Rectangle.Union(_pendingDamage, dirty);
        if (_configured && !_inConfigure && (_frameCallback is null || _forceCommit))
        {
            Commit();
            Flush();
        }
    }

    /// <summary>
    ///  Lets System.Drawing.Managed show the surface when the GPU holds its pixels, without a copy to memory. Returns
    ///  <see langword="false"/> when the pixels are in memory, always without its GPU package.
    /// </summary>
    private bool PresentFromGpu(Bitmap surface)
    {
        _presentAfterConfigure = null;
        if (_opacity < 1 || !WindowPresenter.CanPresent(surface))
        {
            return false;
        }

        if (_inConfigure)
        {
            // Not before the configure is acknowledged.
            _presentAfterConfigure = surface;
            return true;
        }

        if (!_configured)
        {
            return false;
        }

        if (_presenter is null)
        {
            DropBuffers();
            _presenter = WindowPresenter.ForWaylandSurface(_platform.Connection.Display, _surface.Handle, opaque: !_options.Transparent);
        }

        // The presenter commits the surface, with this state.
        ApplySurfaceState(surface.Size);
        switch (_presenter.TryPresent(surface))
        {
            case PresentResult.Shown:
                _committedSize = surface.Size;
                _forceCommit = false;
                CommitCount++;
                Flush();
                return true;
            case PresentResult.NotVisible:
                return true;
            case PresentResult.PixelsLost:
                // The GPU failed with the only copy of the pixels: the window is painted again, in memory.
                _platform.Defer(() =>
                {
                    if (!_closed)
                    {
                        Sink.OnExposed();
                    }
                });
                _platform.Wakeup();
                return true;
            default:
                return false;
        }
    }

    private void StopGpu()
    {
        _presentAfterConfigure = null;
        _presenter?.Dispose();
        _presenter = null;
    }

    // The buffer to draw into: the one waiting for the frame callback, else a free one of the size, else a new one (up
    // to MaxBuffers; then the compositor's release is awaited a little, then the oldest is drawn over).
    private WaylandBuffer? AcquireBuffer(Size size)
    {
        if (_pending is { } pending)
        {
            if (pending.Size == size)
            {
                return pending;
            }

            _pending = null;
            _pendingDamage = Rectangle.Empty;
        }

        bool transparent = _options.Transparent || _opacity < 1;
        uint format = transparent ? WaylandBuffer.FormatArgb8888 : WaylandBuffer.FormatXrgb8888;

        // Buffers of another size or format are not used again.
        foreach (WaylandBuffer old in _buffers.ToArray())
        {
            if ((old.Size != size || old.Format != format) && !old.Busy)
            {
                _buffers.Remove(old);
                old.Dispose();
            }
        }

        for (int attempt = 0; ; attempt++)
        {
            foreach (WaylandBuffer candidate in _buffers)
            {
                if (!candidate.Busy && candidate.Size == size && candidate.Format == format)
                {
                    return candidate;
                }
            }

            int sameSize = _buffers.Count(b => b.Size == size && b.Format == format);
            if (sameSize < MaxBuffers - 1 || (attempt > 0 && sameSize < MaxBuffers))
            {
                WaylandBuffer? created = WaylandBuffer.Create(_platform.Shm!, size.Width, size.Height, format);
                if (created is not null)
                {
                    created.Released = OnBufferReleased;
                    _buffers.Add(created);
                }

                return created;
            }

            if (attempt >= 4)
            {
                // The compositor keeps every buffer (a stuck client or compositor): draw over the oldest one.
                WaylandBuffer oldest = _buffers.First(b => b.Size == size && b.Format == format);
                oldest.Busy = false;
                oldest.Stale = new Rectangle(Point.Empty, size);
                return oldest;
            }

            _platform.PumpConnection(10);
        }
    }

    private void OnBufferReleased(WaylandBuffer buffer)
    {
        if (!_buffers.Contains(buffer))
        {
            buffer.Dispose();
        }
        else if (buffer.Size != _committedSize && _pending != buffer && buffer.Size != _bounds.Size)
        {
            // A buffer of an older size: not needed any more.
            _buffers.Remove(buffer);
            buffer.Dispose();
        }
    }

    private void DropBuffers()
    {
        foreach (WaylandBuffer buffer in _buffers.ToArray())
        {
            if (!buffer.Busy)
            {
                buffer.Dispose();
            }
            else
            {
                buffer.Released = b => b.Dispose();
            }
        }

        _buffers.Clear();
        _pending = null;
        _pendingDamage = Rectangle.Empty;
    }

    // Format32bppArgb is laid out as BGRA bytes: wl_shm's little-endian XRGB8888, or ARGB8888 once premultiplied.
    private void CopyPixels(Bitmap surface, Rectangle area, WaylandBuffer buffer) => CopyPixels(surface, area, buffer, (uint)Math.Round(_opacity * 256));

    private static void CopyPixels(Bitmap surface, Rectangle area, WaylandBuffer buffer, uint opacity)
    {
        BitmapData data = surface.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            bool premultiply = buffer.Format == WaylandBuffer.FormatArgb8888;
            int row = area.Width * 4;
            for (int y = 0; y < area.Height; y++)
            {
                byte* source = (byte*)data.Scan0 + ((long)y * data.Stride);
                byte* target = buffer.Data + ((((long)(area.Y + y) * buffer.Width) + area.X) * 4);
                if (premultiply)
                {
                    uint* s = (uint*)source;
                    uint* t = (uint*)target;
                    for (int x = 0; x < area.Width; x++)
                    {
                        t[x] = WaylandBuffer.Premultiply(s[x], opacity);
                    }
                }
                else
                {
                    Buffer.MemoryCopy(source, target, row, row);
                }
            }
        }
        finally
        {
            surface.UnlockBits(data);
        }
    }

    // Attaches the pending buffer with its damage, the scale and the window geometry, and asks for a frame callback:
    // the next buffer is committed when the compositor shows this one (or at once for a configure).
    private void Commit()
    {
        if (_pending is not { } buffer || !_configured || _xdgSurface is null || _closed)
        {
            return;
        }

        _surface.Send(1 /* attach */, [Wl.Object(buffer.Buffer), Wl.Int(0), Wl.Int(0)]);
        Rectangle damage = _pendingDamage.IsEmpty ? new Rectangle(Point.Empty, buffer.Size) : _pendingDamage;
        if (buffer.Size != _committedSize)
        {
            damage = new Rectangle(Point.Empty, buffer.Size);
        }

        if (_surface.Version >= 4)
        {
            _surface.Send(9 /* damage_buffer */, [Wl.Int(damage.X), Wl.Int(damage.Y), Wl.Int(damage.Width), Wl.Int(damage.Height)]);
        }
        else
        {
            _surface.Send(2 /* damage */, [Wl.Int(0), Wl.Int(0), Wl.Int(int.MaxValue / 4), Wl.Int(int.MaxValue / 4)]);
        }

        ApplySurfaceState(buffer.Size);
        if (_frameCallback is null)
        {
            _frameCallback = _surface.Create(3 /* frame */, WlProtocols.Core.Callback, [Wl.NewId]);
            WlProxy callback = _frameCallback;
            callback.Handler = (_, _) =>
            {
                callback.DestroyLocal();
                if (_frameCallback == callback)
                {
                    _frameCallback = null;
                    if (_pending is not null)
                    {
                        Commit();
                    }
                }
            };
        }

        _surface.Send(6 /* commit */);
        buffer.Busy = true;
        _committedSize = buffer.Size;
        _pending = null;
        _pendingDamage = Rectangle.Empty;
        _forceCommit = false;
        CommitCount++;
    }

    // A commit without a new buffer (a configure acknowledged with the same content): the geometry and scale only.
    private void CommitState()
    {
        if (_xdgSurface is null || _closed)
        {
            return;
        }

        if (!_committedSize.IsEmpty)
        {
            ApplySurfaceState(_committedSize);
        }

        _surface.Send(6 /* commit */);
        _forceCommit = false;
    }

    // The buffer scale or viewport, and the window geometry, for a buffer of bufferSize pixels.
    private void ApplySurfaceState(Size bufferSize)
    {
        Size logical = _bounds.Size;
        if (_viewport is not null)
        {
            // The buffer is the logical size times the scale (rounded up): the viewport gives it the logical size.
            _viewport.Send(2 /* set_destination */, [Wl.Int(Math.Max(1, logical.Width)), Wl.Int(Math.Max(1, logical.Height))]);
        }
        else if (_surface.Version >= 3)
        {
            int scale = Math.Max(1, (int)MathF.Round(_scale));
            if (bufferSize.Width % scale != 0 || bufferSize.Height % scale != 0)
            {
                scale = 1;
            }

            if (scale != _committedBufferScale)
            {
                _surface.Send(8 /* set_buffer_scale */, [Wl.Int(scale)]);
                _committedBufferScale = scale;
            }

            logical = new Size(bufferSize.Width / scale, bufferSize.Height / scale);
        }
        else
        {
            logical = bufferSize;
        }

        if (_toplevel is not null)
        {
            int margin = Margin();
            Rectangle geometry = new(margin, margin, Math.Max(1, logical.Width - (2 * margin)), Math.Max(1, logical.Height - (2 * margin)));
            if (geometry != _geometry)
            {
                _geometry = geometry;
                _committedGeometries.Add(geometry.Size);
                if (_committedGeometries.Count > 16)
                {
                    _committedGeometries.RemoveAt(0);
                }

                _xdgSurface!.Send(3 /* set_window_geometry */, [Wl.Int(geometry.X), Wl.Int(geometry.Y), Wl.Int(geometry.Width), Wl.Int(geometry.Height)]);
            }
        }
    }

    private void Flush()
    {
        try
        {
            _platform.Connection.Flush();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Input (from the seat)
    // ---------------------------------------------------------------------------------------------------------

    private static Point ToLogical(PointF position) => new((int)Math.Floor(position.X), (int)Math.Floor(position.Y));

    internal void OnPointerEnter(PointF position)
    {
        if (!_closed)
        {
            Sink.OnMouseMove(ToLogical(position));
        }
    }

    internal void OnPointerLeave()
    {
        _captionPressed = false;
        if (!_closed)
        {
            Sink.OnMouseLeave();
        }
    }

    internal void OnPointerMotion(PointF position)
    {
        if (_closed)
        {
            return;
        }

        if (_captionPressed)
        {
            Size drag = _platform.Metrics.DragSize;
            if (Math.Abs(position.X - _captionPress.X) > drag.Width || Math.Abs(position.Y - _captionPress.Y) > drag.Height)
            {
                _captionPressed = false;
                Sink.OnMouseUp(ToLogical(position), MouseButtons.Left);
                StartMove();
            }

            return;
        }

        Sink.OnMouseMove(ToLogical(position));
    }

    internal void OnPointerButton(PointF position, MouseButtons button, bool down, int clicks)
    {
        if (_closed)
        {
            return;
        }

        Point location = ToLogical(position);
        if (!down)
        {
            _captionPressed = false;
            Sink.OnMouseUp(location, button);
            return;
        }

        // The managed caption and borders: the compositor moves and resizes the window (as SDL's hit test does).
        if (button == MouseButtons.Left && _toplevel is not null)
        {
            PlatformHitTest hit = Sink.HitTest(location);
            WaylandPlatform.Log($"{this} press at {location}: {hit}, {clicks} click(s)");
            if (hit == PlatformHitTest.Transparent)
            {
                return;
            }

            if (hit == PlatformHitTest.Caption)
            {
                // The form sees the press (a double click on the caption maximizes or restores it); the window moves when
                // the pointer does.
                _captionPressed = true;
                _captionPress = position;
                Sink.OnMouseDown(location, button, clicks);
                return;
            }

            if (ResizeEdges(hit) is uint edges and not 0 && _options.Resizable && _state == FormWindowState.Normal && _platform.Seat is { } seat)
            {
                _toplevel.Send(6 /* resize */, [Wl.Object(seat.Proxy), Wl.UInt(seat.LastSerial), Wl.UInt(edges)]);
                Flush();
                return;
            }
        }

        Sink.OnMouseDown(location, button, clicks);
    }

    IPlatformWindowSink INTTouchWindow.Sink => Sink;

    bool INTTouchWindow.IsClosed => _closed;

    void IWaylandTouchWindow.OnPointerEnter(PointF position) => OnPointerEnter(position);

    void IWaylandTouchWindow.OnPointerMotion(PointF position) => OnPointerMotion(position);

    void IWaylandTouchWindow.OnPointerButton(PointF position, MouseButtons button, bool down, int clicks) => OnPointerButton(position, button, down, clicks);

    void IWaylandTouchWindow.OnPointerLeave() => OnPointerLeave();

    /// <summary>The xdg_toplevel resize edges of a hit test area, 0 for none (pure).</summary>
    internal static uint ResizeEdges(PlatformHitTest hit) => hit switch
    {
        PlatformHitTest.Top => EdgeTop,
        PlatformHitTest.Bottom => EdgeBottom,
        PlatformHitTest.Left => EdgeLeft,
        PlatformHitTest.Right => EdgeRight,
        PlatformHitTest.TopLeft => EdgeTop | EdgeLeft,
        PlatformHitTest.TopRight => EdgeTop | EdgeRight,
        PlatformHitTest.BottomLeft => EdgeBottom | EdgeLeft,
        PlatformHitTest.BottomRight => EdgeBottom | EdgeRight,
        _ => 0,
    };

    private void StartMove()
    {
        if (_toplevel is not null && _platform.Seat is { } seat)
        {
            _toplevel.Send(5 /* move */, [Wl.Object(seat.Proxy), Wl.UInt(seat.LastSerial)]);
            Flush();
        }
    }

    internal void OnPointerWheel(PointF position, int deltaX, int deltaY)
    {
        if (!_closed)
        {
            Sink.OnMouseWheel(ToLogical(position), deltaX, deltaY);
        }
    }

    internal void OnKeyboardFocus(bool focused)
    {
        if (!focused)
        {
            _captionPressed = false;
        }
    }

    internal void OnKey(Keys keyData, bool down, bool repeat)
    {
        if (_closed)
        {
            return;
        }

        if (down)
        {
            Sink.OnKeyDown(keyData, repeat);
        }
        else
        {
            Sink.OnKeyUp(keyData);
        }
    }

    internal void OnText(string text)
    {
        if (!_closed)
        {
            Sink.OnTextInput(text);
        }
    }

    internal void OnComposition(string text, int cursor, int selection)
    {
        if (!_closed)
        {
            Sink.OnTextComposition(text, cursor, selection);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Disposal
    // ---------------------------------------------------------------------------------------------------------

    public void Dispose()
    {
        if (_closed)
        {
            return;
        }

        _disposing = true;
        try
        {
            Unmap();
        }
        catch (ObjectDisposedException)
        {
        }

        _closed = true;
        _visible = false;
        _accessibility = null;
        _platform.Seat?.Forget(this);
        _platform.Unregister(this);
        foreach (WaylandBuffer buffer in _buffers)
        {
            buffer.Dispose();
        }

        _buffers.Clear();
        foreach (WaylandBuffer buffer in _iconBuffers)
        {
            buffer.Dispose();
        }

        _iconBuffers.Clear();
        _icon?.Dispose();
        _icon = null;
        _fractionalScale?.Destroy(0);
        _viewport?.Destroy(0);
        _surface.Destroy(0);
        Flush();
    }
}
