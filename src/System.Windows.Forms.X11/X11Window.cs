// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms.Platform.Linux;
using System.Windows.Forms.Platform.X11.Native;

namespace System.Windows.Forms.Platform.X11;

/// <summary>
///  An X window showing a WinForms-NT surface. Forms are undecorated top-level windows (<c>_MOTIF_WM_HINTS</c>): the
///  caption and the borders are drawn by WinForms-NT, and a press on them asks the window manager to move or resize the
///  window (<c>_NET_WM_MOVERESIZE</c>; without a window manager the backend moves and resizes the window itself).
///  ICCCM and EWMH: title (<c>WM_NAME</c>, <c>_NET_WM_NAME</c>), class (the application's name), process id,
///  <c>WM_DELETE_WINDOW</c> and <c>_NET_WM_PING</c>, transient for the owner, window type (normal, dialog), states
///  (above, skip taskbar, maximized, fullscreen for a borderless form, minimized), size hints and <c>_NET_WM_ICON</c>.
///  Popups (menus, dropdowns) and tooltips are override-redirect windows that never take the keyboard focus. The
///  surface is copied into an MIT-SHM image (else a client-side XImage) and the dirty rectangle is put.
/// </summary>
/// <remarks>
///  Coordinates: X11 window units are pixels. The window's <see cref="Scale"/> is the scale of its monitor (one for
///  all monitors unless WINFORMS_NT_X11_SCREEN_SCALES gives each its own); logical sizes are converted with
///  <see cref="DesktopScaling"/> and screen positions with the <see cref="ScreenLayout"/> of the platform.
/// </remarks>
internal sealed unsafe class X11Window : IPlatformWindow, IAtSpiWindowHost, IPlatformSystemFileDialogs
{
    // _MOTIF_WM_HINTS.
    private const long MwmHintsFunctions = 1;
    private const long MwmHintsDecorations = 2;
    private const long MwmFuncAll = 1;

    // _NET_WM_MOVERESIZE directions.
    private const int MoveResizeSizeTopLeft = 0;
    private const int MoveResizeSizeTop = 1;
    private const int MoveResizeSizeTopRight = 2;
    private const int MoveResizeSizeRight = 3;
    private const int MoveResizeSizeBottomRight = 4;
    private const int MoveResizeSizeBottom = 5;
    private const int MoveResizeSizeBottomLeft = 6;
    private const int MoveResizeSizeLeft = 7;
    private const int MoveResizeMove = 8;

    private readonly X11Platform _platform;
    private readonly PlatformWindowOptions _options;
    private readonly IntPtr _display;
    private readonly bool _isPopup;
    private readonly X11Window? _owner;
    private readonly IntPtr _visual;
    private readonly int _depth;
    private readonly IntPtr _colormap;
    private readonly X11ClickCounter _clicks = new();
    private readonly HashSet<uint> _pressedKeys = [];
    private readonly List<Rectangle> _requested = [];
    private Rectangle _bounds;
    private Rectangle _native;
    private float _scale;
    private string _title;
    private bool _visible;
    private bool _mapped;
    private bool _active;
    private bool _activateOnMap;
    private bool _closed;
    private bool _topMost;
    private double _opacity = 1;
    private Size _minimumSize;
    private Size _maximumSize;
    private FormWindowState _state;
    private FormWindowState _pendingState;
    private Rectangle _restoreBounds;
    private bool _emulatedState;
    private bool _captured;
    private bool _textInput;
    private bool _pointerInside;
    private double _lastX = double.NaN;
    private double _lastY = double.NaN;
    private IntPtr _cursor;
    private int _pointerDevice = -1;

    // Maximized by the window manager: the invisible margin of the managed chrome (8 logical units, as Windows keeps
    // its resize border off screen) is outside the window. The surface is that much larger than the window: it is put
    // and its input taken at this offset (device pixels).
    private int _inset;
    private X11InputContext? _inputContext;
    private IntPtr _gc;
    private FrameBuffer? _frame;

    // Shows the surface while the GPU holds its pixels: there is no frame then (PresentFromGpu).
    private WindowPresenter? _presenter;
    private bool _shapeDirty = true;

    // Without a compositor: the bounding box of the window shape (surface pixels; empty when not cut), and the resize
    // cursor shown over its edge zones (zero elsewhere).
    private Rectangle _shapeVisible;
    private IntPtr _zoneCursor;

    // Moving or resizing without a window manager: the hit test area, the pointer and the window at the press.
    private PlatformHitTest _manualDrag = PlatformHitTest.Client;

    // A press on the caption: the move starts when the pointer moves beyond the drag size (so that a double click on
    // the caption reaches the window).
    private bool _captionPressed;
    private Point _captionPress;
    private Point _manualStart;
    private Rectangle _manualStartNative;

    internal X11Window(X11Platform platform, PlatformWindowOptions options, IPlatformWindowSink sink)
    {
        _platform = platform;
        _options = options;
        _display = platform.Display;
        Sink = sink;
        _bounds = options.Bounds;
        _title = options.Title ?? string.Empty;
        _topMost = options.TopMost;
        _minimumSize = options.MinimumSize;
        _maximumSize = options.MaximumSize;
        _isPopup = options.Kind is PlatformWindowKind.Popup or PlatformWindowKind.Tooltip;
        _owner = options.Owner as X11Window;

        ScreenLayout layout = platform.Layout;
        _scale = layout.FactorAt(Center(_bounds));
        Point origin = layout.ToNative(_bounds.Location);
        Size size = NativeSize(_bounds.Size);
        _native = new Rectangle(origin, size);

        // A transparent surface (rounded corners, the resize margin, Opacity, a Region) gets a 32-bit ARGB visual when a
        // compositing manager shows it; otherwise the screen's default visual (the alpha byte is ignored).
        _visual = platform.Visual;
        _depth = platform.Depth;
        IntPtr colormap = platform.Colormap;
        XVisualInfo argb;
        if (options.Transparent && platform.SupportsTransparency && Xlib.XMatchVisualInfo(_display, platform.ScreenNumber, 32, Xlib.TrueColor, &argb) != 0)
        {
            _visual = argb.Visual;
            _depth = 32;
            _colormap = Xlib.XCreateColormap(_display, platform.Root, _visual, 0);
            colormap = _colormap;
        }

        // No background: the server does not clear the window before the surface is put (no flash on expose or resize).
        XSetWindowAttributes attributes = new()
        {
            BorderPixel = 0,
            BitGravity = Xlib.NorthWestGravity,
            EventMask = EventMask(),
            OverrideRedirect = _isPopup ? 1 : 0,
            SaveUnder = _isPopup ? 1 : 0,
            Colormap = colormap,
        };
        ulong mask = Xlib.CWBorderPixel | Xlib.CWBitGravity | Xlib.CWEventMask | Xlib.CWOverrideRedirect | Xlib.CWSaveUnder | Xlib.CWColormap;
        XWindow = Xlib.XCreateWindow(_display, platform.Root, _native.X, _native.Y, (uint)_native.Width, (uint)_native.Height, 0, _depth, Xlib.InputOutput, _visual, mask, &attributes);
        if (XWindow == IntPtr.Zero)
        {
            throw new InvalidOperationException("WinForms-NT (X11): XCreateWindow failed.");
        }

        platform.Register(this);
        SelectXInput();
        SetProperties();
        _gc = Xlib.XCreateGC(_display, XWindow, 0, null);
        if (!_isPopup)
        {
            _inputContext = platform.InputMethod?.CreateContext(this);
        }

        if (options.Kind == PlatformWindowKind.Tooltip && platform.HasShape)
        {
            // A tooltip never receives input (as WS_EX_TRANSPARENT on Win32): an empty input shape lets the clicks
            // through to the windows below (the ghost of a closing window, docs/ANIMATIONS.md).
            XShape.XShapeCombineRectangles(_display, XWindow, XShape.ShapeInput, 0, 0, null, 0, XShape.ShapeSet, XShape.YXBanded);
        }

        _cursor = X11Cursors.Get(_display, platform.Root, PlatformCursorShape.Default);
        Xlib.XDefineCursor(_display, XWindow, _cursor);
        platform.DragDrop?.RegisterWindow(this);
        Xlib.XFlush(_display);
    }

    internal IntPtr XWindow { get; }

    internal IPlatformWindowSink Sink { get; }

    internal X11Platform Platform => _platform;

    /// <summary>
    ///  The system file dialogs of this window's platform, owned by this window: also when the process's platform is
    ///  another one (a designer whose platform is headless shows its editor dialogs as windows of this backend).
    /// </summary>
    Task<PlatformSystemFileResult?> IPlatformSystemFileDialogs.ShowFileDialogAsync(IPlatformWindow? owner, PlatformSystemFileRequest request)
        => ((IPlatformSystemFileDialogs)_platform).ShowFileDialogAsync(this, request);

    internal bool IsPopup => _isPopup;

    internal bool IsActive => _active;

    internal bool PointerInside => _pointerInside;

    public nint NativeHandle => _closed ? 0 : XWindow;

    private AtSpiWindow? _accessibility;
    private bool _accessibilityCreated;

    /// <summary>
    ///  The AT-SPI2 bridge of the window (Orca), shared with the SDL3 backend (src/Shared/Linux); none for tooltips or when
    ///  disabled (NO_AT_BRIDGE=1, WINFORMS_NT_ATSPI=0). Positions are screen pixels: the window's origin on the root.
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
                    _accessibility = new AtSpiWindow(this, screenCoordinates: true);
                }
            }

            return _accessibility;
        }
    }

    PlatformWindowKind IAtSpiWindowHost.Kind => _options.Kind;

    float IAtSpiWindowHost.Factor => _scale;

    // The origin of the surface on the screen (a maximized window shows its surface from the inset on).
    Point IAtSpiWindowHost.NativeOrigin
    {
        get
        {
            Rectangle native = _native;
            return new Point(native.X - _inset, native.Y - _inset);
        }
    }

    void IAtSpiWindowHost.Defer(Action action) => _platform.Defer(action);

    /// <summary>The focused text editor changed or its caret moved: the AT-SPI2 bridge reports the caret.</summary>
    public void SetTextEditing(bool editing, Rectangle caret)
    {
        if (editing)
        {
            _accessibility?.OnCaretMoved();
        }
    }

    public float Scale => _scale;

    private static Point Center(Rectangle r) => new(r.X + (r.Width / 2), r.Y + (r.Height / 2));

    private Size NativeSize(Size logical) => DesktopScaling.ToNativeSize(new Size(Math.Max(1, logical.Width), Math.Max(1, logical.Height)), _scale);

    /// <summary>A position in window pixels in logical units.</summary>
    internal Point ToLogical(double x, double y) => DesktopScaling.ToLogicalPoint((float)(x + _inset), (float)(y + _inset), _scale);

    /// <summary>The invisible margin of a maximized form (logical units), kept off screen.</summary>
    internal const int MaximizedMargin = 8;

    // The rectangle of the surface around the window's native rectangle (larger by the inset while maximized).
    private Rectangle Outer(Rectangle native) => Rectangle.Inflate(native, _inset, _inset);

    private static long EventMask()
        => Xlib.KeyPressMask | Xlib.KeyReleaseMask | Xlib.ExposureMask | Xlib.StructureNotifyMask | Xlib.FocusChangeMask
            | Xlib.PropertyChangeMask | Xlib.VisibilityChangeMask
            | Xlib.ButtonPressMask | Xlib.ButtonReleaseMask | Xlib.PointerMotionMask | Xlib.EnterWindowMask | Xlib.LeaveWindowMask;

    // XInput 2 pointer events (smooth scrolling, sub-pixel positions); XI2 events take precedence over core ones.
    private void SelectXInput()
    {
        if (_platform.XiOpcode < 0)
        {
            return;
        }

        byte* bits = stackalloc byte[4];
        new Span<byte>(bits, 4).Clear();
        X11Platform.SetMaskBit(bits, XInput2.XI_ButtonPress);
        X11Platform.SetMaskBit(bits, XInput2.XI_ButtonRelease);
        X11Platform.SetMaskBit(bits, XInput2.XI_Motion);
        X11Platform.SetMaskBit(bits, XInput2.XI_Enter);
        X11Platform.SetMaskBit(bits, XInput2.XI_Leave);
        XIEventMask eventMask = new() { DeviceId = XInput2.XIAllMasterDevices, MaskLength = 4, Mask = bits };
        XInput2.XISelectEvents(_display, XWindow, &eventMask, 1);
    }

    /// <summary>The name of the application for <c>WM_CLASS</c>: the entry assembly's (not "dotnet").</summary>
    internal static string ApplicationName
        => System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name ?? Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? "winforms-nt");

    private void SetProperties()
    {
        SetTitle();
        X11Atoms atoms = _platform.Atoms;

        // WM_CLASS: the application's name as instance and class (task bars group and name windows by it).
        string name = ApplicationName;
        byte[] instance = Encoding.UTF8.GetBytes(name.ToLowerInvariant() + "\0");
        byte[] className = Encoding.UTF8.GetBytes(name + "\0");
        fixed (byte* i = instance, c = className)
        {
            XClassHint hint = new() { ResName = i, ResClass = c };
            Xlib.XSetClassHint(_display, XWindow, &hint);
        }

        _platform.SetProperty(XWindow, "_NET_WM_PID", Xlib.XA_CARDINAL, [Environment.ProcessId]);
        byte* host = stackalloc byte[256];
        if (LibC.gethostname(host, 255) == 0)
        {
            host[255] = 0;
            _platform.SetProperty(XWindow, "WM_CLIENT_MACHINE", Xlib.XA_STRING, Marshal.PtrToStringUTF8((IntPtr)host) ?? string.Empty);
        }

        if (_owner is not null)
        {
            Xlib.XSetTransientForHint(_display, XWindow, _owner.XWindow);
        }

        string type = _options.Kind switch
        {
            PlatformWindowKind.Tooltip => "_NET_WM_WINDOW_TYPE_TOOLTIP",
            PlatformWindowKind.Popup => "_NET_WM_WINDOW_TYPE_POPUP_MENU",
            PlatformWindowKind.Owned => "_NET_WM_WINDOW_TYPE_DIALOG",
            _ => "_NET_WM_WINDOW_TYPE_NORMAL",
        };
        _platform.SetProperty(XWindow, "_NET_WM_WINDOW_TYPE", Xlib.XA_ATOM, [(long)atoms[type]]);
        if (_isPopup)
        {
            XWMHints popupHints = new() { Flags = Xlib.InputHint, Input = 0 };
            Xlib.XSetWMHints(_display, XWindow, &popupHints);
            return;
        }

        IntPtr* protocols = stackalloc IntPtr[2];
        protocols[0] = atoms["WM_DELETE_WINDOW"];
        protocols[1] = atoms["_NET_WM_PING"];
        Xlib.XSetWMProtocols(_display, XWindow, protocols, 2);

        XWMHints hints = new() { Flags = Xlib.InputHint | Xlib.StateHint, Input = 1, InitialState = Xlib.NormalState };
        Xlib.XSetWMHints(_display, XWindow, &hints);
        SetSizeHints();

        // No decorations: WinForms-NT draws the caption and the borders. Every function stays (move, resize, minimize,
        // maximize, close): the managed caption asks for them.
        _platform.SetProperty(XWindow, "_MOTIF_WM_HINTS", atoms["_MOTIF_WM_HINTS"], [MwmHintsFunctions | MwmHintsDecorations, MwmFuncAll, 0, 0, 0]);
    }

    private void SetTitle()
    {
        _platform.SetProperty(XWindow, "_NET_WM_NAME", _platform.Atoms["UTF8_STRING"], _title);
        byte[] latin = Encoding.Latin1.GetBytes(_title);
        fixed (byte* data = latin)
        {
            Xlib.XChangeProperty(_display, XWindow, Xlib.XA_WM_NAME, Xlib.XA_STRING, 8, Xlib.PropModeReplace, data, latin.Length);
        }
    }

    private void SetSizeHints()
    {
        if (_isPopup)
        {
            return;
        }

        // The position is the application's choice (USPosition): the window manager keeps it.
        XSizeHints hints = new()
        {
            Flags = Xlib.PWinGravity | Xlib.USPosition | Xlib.PPosition,
            WinGravity = Xlib.StaticGravity,
            X = _native.X,
            Y = _native.Y,
        };
        if (!_options.Resizable && _state == FormWindowState.Normal && !IsFullScreenKind)
        {
            hints.Flags |= Xlib.PMinSize | Xlib.PMaxSize;
            hints.MinWidth = hints.MaxWidth = _native.Width;
            hints.MinHeight = hints.MaxHeight = _native.Height;
        }
        else
        {
            if (_minimumSize.Width > 0 || _minimumSize.Height > 0)
            {
                Size min = DesktopScaling.ToNativeSize(_minimumSize, _scale);
                hints.Flags |= Xlib.PMinSize;
                hints.MinWidth = Math.Max(1, min.Width);
                hints.MinHeight = Math.Max(1, min.Height);
            }

            if (_maximumSize.Width > 0 || _maximumSize.Height > 0)
            {
                Size max = DesktopScaling.ToNativeSize(_maximumSize, _scale);
                hints.Flags |= Xlib.PMaxSize;
                hints.MaxWidth = max.Width > 0 ? Math.Min(32767, max.Width) : 32767;
                hints.MaxHeight = max.Height > 0 ? Math.Min(32767, max.Height) : 32767;
            }
        }

        Xlib.XSetWMNormalHints(_display, XWindow, &hints);
    }

    /// <summary>
    ///  Whether maximizing makes the window fullscreen: a form without border (its surface needs no alpha: forms with
    ///  borders have rounded corners), which covers the whole monitor when maximized, as on Windows.
    /// </summary>
    private bool IsFullScreenKind => !_isPopup && !_options.Transparent;

    // ---------------------------------------------------------------------------------------------------------
    // IPlatformWindow
    // ---------------------------------------------------------------------------------------------------------

    public Rectangle Bounds
    {
        get => _bounds;
        set
        {
            if (_closed || _bounds == value)
            {
                return;
            }

            _bounds = value;
            RefreshScale(notify: true);
            Rectangle native = Rectangle.Inflate(new Rectangle(_platform.Layout.ToNative(value.Location), NativeSize(value.Size)), -_inset, -_inset);
            if (native == _native)
            {
                return;
            }

            _native = native;
            _requested.Add(native);
            if (_requested.Count > 16)
            {
                _requested.RemoveAt(0);
            }

            if (!_mapped && !_isPopup)
            {
                SetSizeHints();
            }
            else if (!_options.Resizable && !_isPopup)
            {
                SetSizeHints();
            }

            Xlib.XMoveResizeWindow(_display, XWindow, native.X, native.Y, (uint)native.Width, (uint)native.Height);
            _shapeDirty = true;
            Xlib.XFlush(_display);
        }
    }

    public string Title
    {
        get => _title;
        set
        {
            _title = value ?? string.Empty;
            if (!_closed)
            {
                SetTitle();
                Xlib.XFlush(_display);
            }
        }
    }

    public bool Visible => _visible;

    /// <summary>Whether the window is mapped (on a monitor): the Present notifications of the frame clock target it.</summary>
    internal bool IsMapped => _mapped;

    public bool TopMost
    {
        get => _topMost;
        set
        {
            if (_topMost == value || _closed)
            {
                return;
            }

            _topMost = value;
            if (_visible && !_isPopup)
            {
                _platform.SendToWindowManager(XWindow, "_NET_WM_STATE", value ? 1 : 0, (long)_platform.Atoms["_NET_WM_STATE_ABOVE"], 0, 1);
                Xlib.XFlush(_display);
            }
        }
    }

    public double Opacity
    {
        get => _opacity;
        set
        {
            _opacity = Math.Clamp(value, 0, 1);
            if (_closed)
            {
                return;
            }

            // A compositing manager applies _NET_WM_WINDOW_OPACITY (a cardinal: 0xFFFFFFFF is opaque).
            if (_opacity >= 1)
            {
                Xlib.XDeleteProperty(_display, XWindow, _platform.Atoms["_NET_WM_WINDOW_OPACITY"]);
            }
            else
            {
                _platform.SetProperty(XWindow, "_NET_WM_WINDOW_OPACITY", Xlib.XA_CARDINAL, [(long)(uint)Math.Round(_opacity * uint.MaxValue)]);
            }

            Xlib.XFlush(_display);
        }
    }

    public Size MinimumSize
    {
        get => _minimumSize;
        set
        {
            _minimumSize = value;
            if (!_closed)
            {
                SetSizeHints();
            }
        }
    }

    public Size MaximumSize
    {
        get => _maximumSize;
        set
        {
            _maximumSize = value;
            if (!_closed)
            {
                SetSizeHints();
            }
        }
    }

    public FormWindowState WindowState
    {
        get => _state;
        set
        {
            if (_closed || _isPopup)
            {
                return;
            }

            if (!_visible)
            {
                // Applied when the window is shown (_NET_WM_STATE and WM_HINTS before the map).
                _pendingState = value;
                return;
            }

            if (value == _state)
            {
                return;
            }

            if (_platform.WmSupports("_NET_WM_STATE"))
            {
                RequestState(value);
            }
            else
            {
                EmulateState(value);
            }
        }
    }

    // Asks the window manager; the state is reported when it changes _NET_WM_STATE or WM_STATE.
    private void RequestState(FormWindowState state)
    {
        X11Atoms atoms = _platform.Atoms;
        const long Remove = 0;
        const long Add = 1;
        string[] maximized = IsFullScreenKind ? ["_NET_WM_STATE_FULLSCREEN"] : ["_NET_WM_STATE_MAXIMIZED_VERT", "_NET_WM_STATE_MAXIMIZED_HORZ"];
        switch (state)
        {
            case FormWindowState.Maximized:
                if (_state == FormWindowState.Minimized)
                {
                    Xlib.XMapWindow(_display, XWindow);
                }

                _platform.SendToWindowManager(XWindow, "_NET_WM_STATE", Add, (long)atoms[maximized[0]], maximized.Length > 1 ? (long)atoms[maximized[1]] : 0, 1);
                break;
            case FormWindowState.Minimized:
                Xlib.XIconifyWindow(_display, XWindow, _platform.ScreenNumber);
                break;
            default:
                if (_state == FormWindowState.Minimized)
                {
                    Xlib.XMapWindow(_display, XWindow);
                    Activate();
                }

                _platform.SendToWindowManager(XWindow, "_NET_WM_STATE", Remove, (long)atoms["_NET_WM_STATE_MAXIMIZED_VERT"], (long)atoms["_NET_WM_STATE_MAXIMIZED_HORZ"], 1);
                _platform.SendToWindowManager(XWindow, "_NET_WM_STATE", Remove, (long)atoms["_NET_WM_STATE_FULLSCREEN"], 0, 1);
                break;
        }

        Xlib.XFlush(_display);
    }

    // Without a window manager (a bare X server, Xvfb): maximize fills the working area of the monitor (the monitor for a
    // borderless form), minimize unmaps the window, restore brings the window back where it was.
    private void EmulateState(FormWindowState state)
    {
        FormWindowState previous = _state;
        _state = state;
        _emulatedState = state != FormWindowState.Normal;
        switch (state)
        {
            case FormWindowState.Maximized:
                {
                    if (previous == FormWindowState.Normal)
                    {
                        _restoreBounds = _bounds;
                    }

                    if (previous == FormWindowState.Minimized)
                    {
                        Xlib.XMapWindow(_display, XWindow);
                    }

                    ScreenLayout layout = _platform.Layout;
                    int index = layout.ScreenFromLogical(Center(_bounds));
                    int margin = IsFullScreenKind ? 0 : (int)Math.Round(MaximizedMargin * _scale);
                    MoveTo(Rectangle.Inflate(IsFullScreenKind ? layout.GetNative(index).Bounds : layout.GetNative(index).WorkingArea, margin, margin));
                    break;
                }

            case FormWindowState.Minimized:
                if (previous == FormWindowState.Normal)
                {
                    _restoreBounds = _bounds;
                }

                Xlib.XUnmapWindow(_display, XWindow);
                break;
            default:
                if (previous == FormWindowState.Minimized)
                {
                    Xlib.XMapWindow(_display, XWindow);
                    _activateOnMap = true;
                }

                if (!_restoreBounds.IsEmpty)
                {
                    MoveTo(new Rectangle(_platform.Layout.ToNative(_restoreBounds.Location), NativeSize(_restoreBounds.Size)));
                }

                break;
        }

        Xlib.XFlush(_display);
        Sink.OnWindowStateChanged(state);
    }

    // Moves the window to a native rectangle chosen by the backend and reports the new bounds.
    private void MoveTo(Rectangle native)
    {
        _native = native;
        _requested.Add(native);
        Xlib.XMoveResizeWindow(_display, XWindow, native.X, native.Y, (uint)Math.Max(1, native.Width), (uint)Math.Max(1, native.Height));
        _shapeDirty = true;
        ReportNative(native, force: true);
    }

    // _NET_WM_STATE and WM_HINTS before the window is mapped (the window manager reads them then).
    private void SetInitialState()
    {
        List<long> states = [];
        X11Atoms atoms = _platform.Atoms;
        if (_topMost)
        {
            states.Add((long)atoms["_NET_WM_STATE_ABOVE"]);
        }

        if (!_options.ShowInTaskbar || _options.Kind == PlatformWindowKind.Owned)
        {
            states.Add((long)atoms["_NET_WM_STATE_SKIP_TASKBAR"]);
        }

        bool hasWm = _platform.WmSupports("_NET_WM_STATE");
        if (_pendingState == FormWindowState.Maximized && hasWm)
        {
            if (IsFullScreenKind)
            {
                states.Add((long)atoms["_NET_WM_STATE_FULLSCREEN"]);
            }
            else
            {
                states.Add((long)atoms["_NET_WM_STATE_MAXIMIZED_VERT"]);
                states.Add((long)atoms["_NET_WM_STATE_MAXIMIZED_HORZ"]);
            }
        }

        _platform.SetProperty(XWindow, "_NET_WM_STATE", Xlib.XA_ATOM, [.. states]);
        XWMHints hints = new()
        {
            Flags = Xlib.InputHint | Xlib.StateHint,
            Input = 1,
            InitialState = _pendingState == FormWindowState.Minimized && hasWm ? Xlib.IconicState : Xlib.NormalState,
        };
        Xlib.XSetWMHints(_display, XWindow, &hints);
    }

    public void Show(bool activate)
    {
        if (_closed)
        {
            return;
        }

        if (_isPopup)
        {
            Xlib.XMapRaised(_display, XWindow);
            _visible = true;
            Xlib.XFlush(_display);
            _accessibility?.AnnounceShown();
            return;
        }

        bool first = !_visible;
        if (first)
        {
            SetInitialState();

            // Focus stealing prevention: 0 asks the window manager not to focus a window shown without activation.
            _platform.SetProperty(XWindow, "_NET_WM_USER_TIME", Xlib.XA_CARDINAL, [activate ? (long)_platform.LastUserTime : 0]);
        }

        if (activate)
        {
            if (_mapped)
            {
                Activate();
            }
            else
            {
                _activateOnMap = true;
            }
        }

        Xlib.XMapRaised(_display, XWindow);
        _visible = true;
        Xlib.XFlush(_display);
        _accessibility?.AnnounceShown();
        if (first && _pendingState != FormWindowState.Normal)
        {
            FormWindowState pending = _pendingState;
            _pendingState = FormWindowState.Normal;
            if (_platform.WmSupports("_NET_WM_STATE"))
            {
                // Requested in _NET_WM_STATE (maximized) or WM_HINTS (minimized): reported once the window manager applied it.
                if (pending == FormWindowState.Minimized)
                {
                    RequestState(pending);
                }
            }
            else
            {
                EmulateState(pending);
            }
        }
    }

    public void Hide()
    {
        if (_closed || !_visible)
        {
            return;
        }

        _visible = false;
        _activateOnMap = false;
        if (_isPopup)
        {
            Xlib.XUnmapWindow(_display, XWindow);
        }
        else
        {
            Xlib.XWithdrawWindow(_display, XWindow, _platform.ScreenNumber);
        }

        Xlib.XFlush(_display);
        _accessibility?.AnnounceHidden();
    }

    /// <summary>Asks the window manager to activate the window, or focuses it when none runs.</summary>
    public void Activate()
    {
        if (_closed || _isPopup)
        {
            return;
        }

        if (!_mapped)
        {
            _activateOnMap = _visible;
            return;
        }

        if (_platform.WmSupports("_NET_ACTIVE_WINDOW"))
        {
            // Source 1: an application request; the time of the last input lets the window manager accept it.
            _platform.SendToWindowManager(XWindow, "_NET_ACTIVE_WINDOW", 1, (long)_platform.LastUserTime, 0);
        }
        else
        {
            Xlib.XRaiseWindow(_display, XWindow);
            Xlib.XSetInputFocus(_display, XWindow, Xlib.RevertToParent, IntPtr.Zero);
        }

        Xlib.XFlush(_display);
    }

    public void Present(Bitmap surface, Rectangle dirty)
    {
        if (_closed)
        {
            return;
        }

        if (PresentFromGpu(surface))
        {
            return;
        }

        Size size = surface.Size;
        if (_frame is null || _frame.Width != size.Width || _frame.Height != size.Height)
        {
            _frame?.Release(_display);
            _frame = FrameBuffer.Create(size.Width, size.Height, _platform.HasShm);
            dirty = new Rectangle(Point.Empty, size);
            _shapeDirty = true;
        }

        dirty.Intersect(new Rectangle(Point.Empty, size));
        if (dirty.IsEmpty)
        {
            return;
        }

        // Format32bppArgb is laid out as BGRA bytes: the pixels of a 24/32-bit TrueColor ZPixmap. An ARGB visual wants
        // them premultiplied.
        BitmapData data = surface.LockBits(dirty, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int row = dirty.Width * 4;
            for (int y = 0; y < dirty.Height; y++)
            {
                byte* source = (byte*)data.Scan0 + ((long)y * data.Stride);
                byte* target = _frame.Data + ((((long)(dirty.Y + y) * _frame.Width) + dirty.X) * 4);
                if (_depth == 32)
                {
                    uint* s = (uint*)source;
                    uint* t = (uint*)target;
                    for (int x = 0; x < dirty.Width; x++)
                    {
                        t[x] = X11Cursors.Premultiply(s[x]);
                    }
                }
                else
                {
                    if (!_shapeDirty && _options.Transparent && AlphaChanged((uint*)source, (uint*)target, dirty.Width))
                    {
                        // The opaque part changed (an opening animation, a new region): the shape follows it.
                        _shapeDirty = true;
                    }

                    Buffer.MemoryCopy(source, target, row, row);
                }
            }
        }
        finally
        {
            surface.UnlockBits(data);
        }

        if (_options.Transparent && _depth != 32 && _shapeDirty)
        {
            UpdateShape();
        }

        PutFrame(dirty);
    }

    /// <summary>
    ///  Lets System.Drawing.Managed show the surface when the GPU holds its pixels, without a copy to memory. Returns
    ///  <see langword="false"/> when the pixels are in memory, always without its GPU package.
    /// </summary>
    private bool PresentFromGpu(Bitmap surface)
    {
        // The shape of a window without a compositor comes from the pixels in memory.
        Rectangle area = new(_inset, _inset, _native.Width, _native.Height);
        if (!_mapped || (_options.Transparent && _depth != 32)
            || !new Rectangle(Point.Empty, surface.Size).Contains(area) || !WindowPresenter.CanPresent(surface))
        {
            return false;
        }

        _presenter ??= WindowPresenter.ForX11Window(_display, XWindow, opaque: _depth != 32);
        switch (_presenter.TryPresent(surface, area))
        {
            case PresentResult.Shown or PresentResult.NotVisible:
                // The frame would be older than the picture of the GPU: the next one is complete, and an expose repaints.
                _frame?.Release(_display);
                _frame = null;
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

    // Puts a rectangle of the frame (surface pixels) on the window. With MIT-SHM the server reads the shared buffer:
    // XSync waits until it has, so that the next present can write into it.
    private void PutFrame(Rectangle area)
    {
        if (_frame is null || !_mapped)
        {
            return;
        }

        if (!_frame.EnsureImage(_display, _visual, _depth))
        {
            // MIT-SHM failed for this buffer (the server refused the segment): plain XPutImage from now on.
            _platform.DisableShm();
            FrameBuffer plain = FrameBuffer.Create(_frame.Width, _frame.Height, shm: false);
            new ReadOnlySpan<byte>(_frame.Data, _frame.Width * _frame.Height * 4).CopyTo(new Span<byte>(plain.Data, plain.Width * plain.Height * 4));
            _frame.Release(_display);
            _frame = plain;
            if (!_frame.EnsureImage(_display, _visual, _depth))
            {
                return;
            }
        }

        // Surface pixels; the window shows the surface from the inset on.
        area.Intersect(new Rectangle(0, 0, _frame.Width, _frame.Height));
        area.Intersect(new Rectangle(_inset, _inset, _native.Width, _native.Height));
        if (area.IsEmpty)
        {
            return;
        }

        int x = area.X - _inset;
        int y = area.Y - _inset;
        if (_frame.IsShm)
        {
            XShm.XShmPutImage(_display, XWindow, _gc, _frame.Image, area.X, area.Y, x, y, (uint)area.Width, (uint)area.Height, 0);
            Xlib.XSync(_display, 0);
        }
        else
        {
            Xlib.XPutImage(_display, XWindow, _gc, _frame.Image, area.X, area.Y, x, y, (uint)area.Width, (uint)area.Height);
            Xlib.XFlush(_display);
        }
    }

    // Without a compositor a transparent surface (the rounded corners of the chrome) is cut to its opaque pixels with
    // the shape extension: the screen shows what is behind the corners instead of black.
    private void UpdateShape()
    {
        _shapeDirty = false;
        _shapeVisible = Rectangle.Empty;
        if (_inset > 0 && _platform.HasShape)
        {
            // Maximized: the window is the opaque part of the surface.
            XShape.XShapeCombineMask(_display, XWindow, XShape.ShapeBounding, 0, 0, IntPtr.Zero, XShape.ShapeSet);
            return;
        }

        if (!_platform.HasShape || _frame is null || Environment.GetEnvironmentVariable("WINFORMS_NT_X11_SHAPE") is "0")
        {
            return;
        }

        List<Rectangle> rectangles = ShapeRectangles(new ReadOnlySpan<uint>(_frame.Data, _frame.Width * _frame.Height), _frame.Width, _frame.Height);
        if (rectangles.Count > 4096)
        {
            return;
        }

        XRectangle* rects = stackalloc XRectangle[Math.Max(1, rectangles.Count)];
        Rectangle visible = Rectangle.Empty;
        for (int i = 0; i < rectangles.Count; i++)
        {
            Rectangle r = rectangles[i];
            rects[i] = new XRectangle { X = (short)r.X, Y = (short)r.Y, Width = (ushort)r.Width, Height = (ushort)r.Height };
            visible = visible.IsEmpty ? r : Rectangle.Union(visible, r);
        }

        XShape.XShapeCombineRectangles(_display, XWindow, XShape.ShapeBounding, 0, 0, rects, rectangles.Count, XShape.ShapeSet, XShape.YXBanded);

        // The cut includes the invisible resize margin: the visible frame keeps resize zones along its edges.
        _shapeVisible = visible.Size == new Size(_frame.Width, _frame.Height) ? Rectangle.Empty : visible;
    }

    // Whether the alpha of a row of pixels differs between the new surface and the frame.
    private static bool AlphaChanged(uint* source, uint* target, int count)
    {
        for (int x = 0; x < count; x++)
        {
            if (((source[x] ^ target[x]) & 0xFF000000) != 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The resize zones inside the visible frame of a shaped window, in logical units (edges; corners along them).</summary>
    internal const int ShapedResizeZone = 6;

    /// <summary>The resize zone along the top edge (the caption and its buttons are there), in logical units.</summary>
    internal const int ShapedResizeZoneTop = 4;

    /// <summary>How far from a corner a press on an edge zone resizes diagonally, in logical units.</summary>
    internal const int ShapedResizeCorner = 16;

    /// <summary>
    ///  The point of the invisible resize margin, just outside <paramref name="visible"/>, that a press at
    ///  <paramref name="location"/> inside the visible frame stands for (pure): the margin is cut away by the window shape
    ///  without a compositor, so the edges of the visible frame resize as the margin would. <see langword="null"/> away
    ///  from the edges or outside the frame.
    /// </summary>
    internal static Point? ShapedResizeProbe(Point location, Rectangle visible, int zone = ShapedResizeZone, int topZone = ShapedResizeZoneTop, int corner = ShapedResizeCorner)
    {
        if (visible.IsEmpty || !visible.Contains(location))
        {
            return null;
        }

        bool left = location.X < visible.Left + zone;
        bool right = !left && location.X >= visible.Right - zone;
        bool top = location.Y < visible.Top + topZone;
        bool bottom = !top && location.Y >= visible.Bottom - zone;
        if (!(left || right || top || bottom))
        {
            return null;
        }

        // Along an edge, near the perpendicular edge: the corner.
        if ((left || right) && !(top || bottom))
        {
            top = location.Y < visible.Top + corner;
            bottom = !top && location.Y >= visible.Bottom - corner;
        }
        else if ((top || bottom) && !(left || right))
        {
            left = location.X < visible.Left + corner;
            right = !left && location.X >= visible.Right - corner;
        }

        return new Point(left ? visible.Left - 1 : right ? visible.Right : location.X, top ? visible.Top - 1 : bottom ? visible.Bottom : location.Y);
    }

    private static bool IsResizeHit(PlatformHitTest hit) => hit is PlatformHitTest.Left or PlatformHitTest.Right or PlatformHitTest.Top
        or PlatformHitTest.Bottom or PlatformHitTest.TopLeft or PlatformHitTest.TopRight or PlatformHitTest.BottomLeft or PlatformHitTest.BottomRight;

    // The resize hit of a point in the edge zones of a shaped window (see ShapedResizeProbe), or Client: the hit test of
    // the form at the point of the cut margin decides (only sizable forms have resize hits there).
    private PlatformHitTest ShapedResizeHit(Point location)
    {
        if (_shapeVisible.IsEmpty || _isPopup || !_options.Resizable || _state != FormWindowState.Normal || _inset != 0)
        {
            return PlatformHitTest.Client;
        }

        Rectangle visible = Rectangle.FromLTRB(
            (int)Math.Floor(_shapeVisible.Left / _scale),
            (int)Math.Floor(_shapeVisible.Top / _scale),
            (int)Math.Ceiling(_shapeVisible.Right / _scale),
            (int)Math.Ceiling(_shapeVisible.Bottom / _scale));
        if (ShapedResizeProbe(location, visible) is not { } probe)
        {
            return PlatformHitTest.Client;
        }

        PlatformHitTest hit = Sink.HitTest(probe);
        return IsResizeHit(hit) ? hit : PlatformHitTest.Client;
    }

    private static PlatformCursorShape ResizeCursor(PlatformHitTest hit) => hit switch
    {
        PlatformHitTest.Left or PlatformHitTest.Right => PlatformCursorShape.SizeWE,
        PlatformHitTest.Top or PlatformHitTest.Bottom => PlatformCursorShape.SizeNS,
        PlatformHitTest.TopLeft or PlatformHitTest.BottomRight => PlatformCursorShape.SizeNWSE,
        _ => PlatformCursorShape.SizeNESW,
    };

    // Over the edge zones of a shaped window the resize cursor replaces the form's (restored when the pointer leaves them).
    private void UpdateZoneCursor(Point location)
    {
        PlatformHitTest hit = _shapeVisible.IsEmpty || _captured || _manualDrag != PlatformHitTest.Client ? PlatformHitTest.Client : ShapedResizeHit(location);
        IntPtr cursor = hit == PlatformHitTest.Client ? IntPtr.Zero : X11Cursors.Get(_display, _platform.Root, ResizeCursor(hit), null, default, _scale);
        if (cursor == _zoneCursor)
        {
            return;
        }

        _zoneCursor = cursor;
        Xlib.XDefineCursor(_display, XWindow, cursor != IntPtr.Zero ? cursor : _cursor);
        Xlib.XFlush(_display);
    }

    /// <summary>
    ///  The rectangles covering the pixels of a BGRA image with an alpha of at least <paramref name="alphaThreshold"/> (pure): one per run of a row, runs of
    ///  consecutive identical rows merged into one band (YX-banded, as the shape extension wants them).
    /// </summary>
    internal static List<Rectangle> ShapeRectangles(ReadOnlySpan<uint> pixels, int width, int height, uint alphaThreshold = 1)
    {
        List<Rectangle> result = [];
        List<(int Start, int End)> previous = [];
        List<(int Start, int End)> current = [];
        int bandStart = 0;
        for (int y = 0; y <= height; y++)
        {
            current.Clear();
            if (y < height)
            {
                ReadOnlySpan<uint> row = pixels.Slice(y * width, width);
                int x = 0;
                while (x < width)
                {
                    while (x < width && (row[x] >> 24) < alphaThreshold)
                    {
                        x++;
                    }

                    int start = x;
                    while (x < width && (row[x] >> 24) >= alphaThreshold)
                    {
                        x++;
                    }

                    if (x > start)
                    {
                        current.Add((start, x));
                    }
                }
            }

            if (y == height || !current.SequenceEqual(previous))
            {
                foreach ((int start, int end) in previous)
                {
                    result.Add(new Rectangle(start, bandStart, end - start, y - bandStart));
                }

                previous.Clear();
                previous.AddRange(current);
                bandStart = y;
            }
        }

        return result;
    }

    public void SetIcon(Bitmap? icon)
    {
        if (_closed)
        {
            return;
        }

        if (icon is null)
        {
            Xlib.XDeleteProperty(_display, XWindow, _platform.Atoms["_NET_WM_ICON"]);
            return;
        }

        _platform.SetProperty(XWindow, "_NET_WM_ICON", Xlib.XA_CARDINAL, IconProperty(icon));
        Xlib.XFlush(_display);
    }

    /// <summary>The <c>_NET_WM_ICON</c> value of an image: width, height, then one ARGB value per pixel.</summary>
    internal static long[] IconProperty(Bitmap icon)
    {
        int width = icon.Width;
        int height = icon.Height;
        long[] values = new long[2 + (width * height)];
        values[0] = width;
        values[1] = height;
        BitmapData data = icon.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < height; y++)
            {
                uint* row = (uint*)((byte*)data.Scan0 + ((long)y * data.Stride));
                for (int x = 0; x < width; x++)
                {
                    values[2 + (y * width) + x] = row[x];
                }
            }
        }
        finally
        {
            icon.UnlockBits(data);
        }

        return values;
    }

    public void SetCursor(PlatformCursorShape shape, Bitmap? custom = null, Point hotSpot = default)
    {
        if (_closed)
        {
            return;
        }

        IntPtr cursor = X11Cursors.Get(_display, _platform.Root, shape, custom, hotSpot, _scale);
        if (cursor == _cursor)
        {
            return;
        }

        _cursor = cursor;
        if (_zoneCursor == IntPtr.Zero)
        {
            Xlib.XDefineCursor(_display, XWindow, cursor);
        }

        if (_captured)
        {
            Xlib.XChangeActivePointerGrab(_display, (uint)CaptureMask, cursor, IntPtr.Zero);
        }

        Xlib.XFlush(_display);
    }

    /// <summary>Shows the window's cursor again (after a drag showed its own).</summary>
    internal void RestoreCursor()
    {
        if (!_closed)
        {
            Xlib.XDefineCursor(_display, XWindow, _cursor);
        }
    }

    private const long CaptureMask = Xlib.ButtonPressMask | Xlib.ButtonReleaseMask | Xlib.PointerMotionMask | Xlib.EnterWindowMask | Xlib.LeaveWindowMask;

    public void SetMouseCapture(bool capture)
    {
        if (_closed)
        {
            return;
        }

        if (capture)
        {
            // As SetCapture: every pointer event goes to this window, in its coordinates.
            _captured = Xlib.XGrabPointer(_display, XWindow, 0, (uint)CaptureMask, Xlib.GrabModeAsync, Xlib.GrabModeAsync, IntPtr.Zero, _cursor, IntPtr.Zero) == Xlib.GrabSuccess;
        }
        else if (_captured)
        {
            _captured = false;
            Xlib.XUngrabPointer(_display, IntPtr.Zero);
        }

        Xlib.XFlush(_display);
    }

    public void StartTextInput(Rectangle caret)
    {
        _textInput = true;
        if (_inputContext is null)
        {
            return;
        }

        if (_active)
        {
            _inputContext.SetFocus(true);
        }

        if (!caret.IsEmpty)
        {
            // The input method places its windows at the spot, on the baseline: below the caret.
            Rectangle native = DesktopScaling.ToNativeRectangle(caret, _scale);
            _inputContext.SetSpot(native.X - _inset, native.Bottom - _inset);
        }
    }

    public void StopTextInput()
    {
        _textInput = false;
        _inputContext?.SetFocus(false);
    }

    /// <summary>Commits the composition in progress (ImmNotifyIME CPS_COMPLETE): delivered as text, then forgotten by the input method.</summary>
    public void CompleteComposition()
    {
        if (_inputContext is not { IsComposing: true } context)
        {
            return;
        }

        string text = context.CompositionText;
        context.Reset();
        Sink.OnTextComposition(string.Empty, 0, 0);
        if (text.Length > 0)
        {
            Sink.OnTextInput(text);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Scale
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Follows the scale of the monitor of the window: keeps the logical size (resizes the native window) and reports
    ///  the new scale, so that WinForms-NT reallocates the back buffer and repaints. Returns whether it changed.
    /// </summary>
    private bool RefreshScale(bool notify, bool fromNative = false)
    {
        if (_closed)
        {
            return false;
        }

        // The monitor of the window: where the application placed it, or where the window system put it.
        ScreenLayout layout = _platform.Layout;
        float scale = fromNative
            ? layout.GetNative(layout.ScreenFromNative(Center(_native))).Factor
            : layout.FactorAt(Center(_bounds));
        if (scale == _scale)
        {
            return false;
        }

        _scale = scale;
        if (_state == FormWindowState.Normal || _isPopup)
        {
            Size size = NativeSize(_bounds.Size);
            if (size != _native.Size)
            {
                _native.Size = size;
                _requested.Add(_native);
                Xlib.XResizeWindow(_display, XWindow, (uint)size.Width, (uint)size.Height);
            }
        }

        SetSizeHints();
        _shapeDirty = true;
        if (notify)
        {
            Sink.OnScaleChanged(scale);
        }

        return true;
    }

    /// <summary>The monitors or the desktop scale changed.</summary>
    internal void OnScaleChangedByPlatform()
    {
        if (_closed)
        {
            return;
        }

        // The logical position of the window in the new layout (the window stays where it is on the screen).
        RefreshScale(notify: true, fromNative: true);
        if (!_isPopup)
        {
            Point location = _platform.Layout.ToLogical(_native.Location);
            if (location != _bounds.Location)
            {
                _bounds.Location = location;
                Sink.OnBoundsChanged(_bounds);
            }
        }

        Xlib.XFlush(_display);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Events
    // ---------------------------------------------------------------------------------------------------------

    internal void HandleEvent(XEvent* e)
    {
        if (_closed)
        {
            return;
        }

        switch (e->Type)
        {
            case Xlib.Expose:
                if (_frame is not null)
                {
                    PutFrame(new Rectangle(e->Expose.X + _inset, e->Expose.Y + _inset, e->Expose.Width, e->Expose.Height));
                }
                else if (e->Expose.Count == 0)
                {
                    Sink.OnExposed();
                }

                break;
            case Xlib.ConfigureNotify:
                OnConfigure(&e->Configure);
                break;
            case Xlib.MapNotify:
                _mapped = true;
                if (!_isPopup)
                {
                    ReportNative(new Rectangle(TranslatedPosition(), _native.Size), force: false);
                }

                if (_emulatedState && _state == FormWindowState.Minimized)
                {
                    _emulatedState = false;
                    _state = FormWindowState.Normal;
                    Sink.OnWindowStateChanged(_state);
                }

                if (_activateOnMap)
                {
                    _activateOnMap = false;
                    Activate();
                }

                PutFrame(new Rectangle(0, 0, int.MaxValue / 2, int.MaxValue / 2));
                Sink.OnExposed();
                break;
            case Xlib.UnmapNotify:
                _mapped = false;
                break;
            case Xlib.FocusIn:
                if (e->Focus.Mode is Xlib.NotifyGrab or Xlib.NotifyUngrab && e->Focus.Detail == Xlib.NotifyPointer)
                {
                    break;
                }

                if (e->Focus.Detail != Xlib.NotifyPointer && !_active)
                {
                    _active = true;
                    if (_textInput)
                    {
                        _inputContext?.SetFocus(true);
                    }

                    Sink.OnActivated(true);
                    _accessibility?.OnActivated(true);
                }

                break;
            case Xlib.FocusOut:
                if (e->Focus.Mode == Xlib.NotifyGrab || e->Focus.Detail is Xlib.NotifyPointer or Xlib.NotifyInferior)
                {
                    break;
                }

                if (_active)
                {
                    _active = false;
                    _inputContext?.SetFocus(false);
                    _pressedKeys.Clear();
                    Sink.OnActivated(false);
                    _accessibility?.OnActivated(false);
                }

                break;
            case Xlib.PropertyNotify:
                if (e->Property.Atom == _platform.Atoms["_NET_WM_STATE"] || e->Property.Atom == _platform.Atoms["WM_STATE"])
                {
                    UpdateState();
                }

                break;
            case Xlib.ClientMessage:
                OnClientMessage(&e->ClientMessage);
                break;
            case Xlib.DestroyNotify:
                break;
            case Xlib.KeyPress:
            case Xlib.KeyRelease:
                OnKey(&e->Key);
                break;
            case Xlib.MotionNotify:
                OnMotion(e->Motion.X, e->Motion.Y, e->Motion.XRoot, e->Motion.YRoot);
                break;
            case Xlib.ButtonPress:
            case Xlib.ButtonRelease:
                OnButton(e->Type == Xlib.ButtonPress, e->Button.Button, e->Button.X, e->Button.Y, e->Button.XRoot, e->Button.YRoot, (long)e->Button.Time, emulated: false, deviceId: -1);
                break;
            case Xlib.EnterNotify:
                OnCrossing(enter: true, e->Crossing.Mode, e->Crossing.X, e->Crossing.Y);
                break;
            case Xlib.LeaveNotify:
                OnCrossing(enter: false, e->Crossing.Mode, e->Crossing.X, e->Crossing.Y);
                break;
        }
    }

    /// <summary>Handles an XInput 2 pointer event.</summary>
    internal void HandleXiDevice(XIDeviceEvent* e, int type)
    {
        if (_closed)
        {
            return;
        }

        switch (type)
        {
            case XInput2.XI_Motion:
                if (e->EventX != _lastX || e->EventY != _lastY)
                {
                    OnMotion(e->EventX, e->EventY, e->RootX, e->RootY);
                }

                if (_platform.ScrollDelta(e, out double dx, out double dy))
                {
                    Wheel(e->EventX, e->EventY, dx, dy);
                }

                break;
            case XInput2.XI_ButtonPress:
            case XInput2.XI_ButtonRelease:
                _pointerDevice = e->DeviceId;
                OnButton(type == XInput2.XI_ButtonPress, (uint)e->Detail, e->EventX, e->EventY, e->RootX, e->RootY, (long)e->Time, (e->Flags & XInput2.XIPointerEmulated) != 0, e->SourceId);
                break;
        }
    }

    /// <summary>Handles an XInput 2 enter or leave.</summary>
    internal void HandleXiCrossing(XIEnterEvent* e, bool enter)
    {
        if (!_closed)
        {
            OnCrossing(enter, e->Mode, e->EventX, e->EventY);
        }
    }

    private void OnCrossing(bool enter, int mode, double x, double y)
    {
        if (enter)
        {
            _pointerInside = true;
            if (_manualDrag == PlatformHitTest.Client)
            {
                Sink.OnMouseMove(ToLogical(x, y));
            }
        }
        else if (_pointerInside && mode != Xlib.NotifyGrab && mode != Xlib.NotifyUngrab)
        {
            _pointerInside = false;
            _lastX = _lastY = double.NaN;
            if (_zoneCursor != IntPtr.Zero)
            {
                _zoneCursor = IntPtr.Zero;
                Xlib.XDefineCursor(_display, XWindow, _cursor);
            }

            Sink.OnMouseLeave();
        }
    }

    private void OnMotion(double x, double y, double rootX, double rootY)
    {
        _lastX = x;
        _lastY = y;
        _pointerInside = true;
        if (_manualDrag != PlatformHitTest.Client)
        {
            ManualDrag((int)Math.Round(rootX), (int)Math.Round(rootY));
            return;
        }

        if (_captionPressed)
        {
            Size drag = _platform.Metrics.DragSize;
            if (Math.Abs(rootX - _captionPress.X) > drag.Width || Math.Abs(rootY - _captionPress.Y) > drag.Height)
            {
                _captionPressed = false;
                Sink.OnMouseUp(ToLogical(x, y), MouseButtons.Left);
                StartMoveResize(PlatformHitTest.Caption, _captionPress.X, _captionPress.Y);
            }

            return;
        }

        Point location = ToLogical(x, y);
        Sink.OnMouseMove(location);
        if (!_shapeVisible.IsEmpty || _zoneCursor != IntPtr.Zero)
        {
            UpdateZoneCursor(location);
        }
    }

    private void Wheel(double x, double y, double notchesX, double notchesY)
        => Sink.OnMouseWheel(ToLogical(x, y), (int)Math.Round(notchesX * 120), (int)Math.Round(notchesY * 120));

    private void OnButton(bool down, uint button, double x, double y, double rootX, double rootY, long time, bool emulated, int deviceId)
    {
        if (X11Input.WheelStep(button, out double dx, out double dy))
        {
            // Wheel buttons emulated from a smooth-scrolling device's valuators come as motion already.
            if (down && !(emulated && deviceId >= 0 && _platform.HasSmoothScrolling(deviceId)))
            {
                Wheel(x, y, dx, dy);
            }

            return;
        }

        MouseButtons mouseButton = X11Input.Button(button);
        if (mouseButton == MouseButtons.None)
        {
            return;
        }

        Point location = ToLogical(x, y);
        if (!down)
        {
            if (_captionPressed)
            {
                _captionPressed = false;
                Sink.OnMouseUp(location, mouseButton);
                return;
            }

            if (_manualDrag != PlatformHitTest.Client)
            {
                _manualDrag = PlatformHitTest.Client;
                Xlib.XUngrabPointer(_display, IntPtr.Zero);
                return;
            }

            Sink.OnMouseUp(location, mouseButton);
            return;
        }

        PlatformMetrics metrics = _platform.Metrics;
        int clicks = _clicks.Press(mouseButton, x, y, time, metrics.DoubleClickTime, (int)Math.Ceiling(metrics.DoubleClickSize.Width * _scale));

        // The managed caption and borders: the window manager moves and resizes the window (as SDL's hit test does).
        if (mouseButton == MouseButtons.Left && !_isPopup && !_captured)
        {
            PlatformHitTest hit = Sink.HitTest(location);
            if (hit is PlatformHitTest.Client or PlatformHitTest.Caption && ShapedResizeHit(location) is var zone && zone != PlatformHitTest.Client)
            {
                // Without a compositor: the edge zone of the visible frame stands for the cut resize margin.
                hit = zone;
            }

            X11Platform.Log($"0x{XWindow:x} press at {location}: {hit}, {clicks} click(s)");
            if (hit == PlatformHitTest.Transparent)
            {
                return;
            }

            if (hit == PlatformHitTest.Caption)
            {
                // The form sees the press (a double click on the caption maximizes or restores it); the window moves
                // when the pointer does.
                _captionPressed = true;
                _captionPress = new Point((int)Math.Round(rootX), (int)Math.Round(rootY));
                Sink.OnMouseDown(location, mouseButton, clicks);
                return;
            }

            if (hit is not (PlatformHitTest.Client or PlatformHitTest.MaximizeButton or PlatformHitTest.MinimizeButton or PlatformHitTest.CloseButton) && StartMoveResize(hit, (int)Math.Round(rootX), (int)Math.Round(rootY)))
            {
                return;
            }
        }

        Sink.OnMouseDown(location, mouseButton, clicks);
    }

    private static int MoveResizeDirection(PlatformHitTest hit) => hit switch
    {
        PlatformHitTest.TopLeft => MoveResizeSizeTopLeft,
        PlatformHitTest.Top => MoveResizeSizeTop,
        PlatformHitTest.TopRight => MoveResizeSizeTopRight,
        PlatformHitTest.Right => MoveResizeSizeRight,
        PlatformHitTest.BottomRight => MoveResizeSizeBottomRight,
        PlatformHitTest.Bottom => MoveResizeSizeBottom,
        PlatformHitTest.BottomLeft => MoveResizeSizeBottomLeft,
        PlatformHitTest.Left => MoveResizeSizeLeft,
        _ => MoveResizeMove,
    };

    // Starts an interactive move or resize: _NET_WM_MOVERESIZE when the window manager supports it (the pointer grab of
    // the press is given up first, as EWMH asks), otherwise the backend follows the pointer.
    private bool StartMoveResize(PlatformHitTest hit, int rootX, int rootY)
    {
        bool resize = hit != PlatformHitTest.Caption;
        if (resize && (!_options.Resizable || _state != FormWindowState.Normal))
        {
            return false;
        }

        if (_platform.WmSupports("_NET_WM_MOVERESIZE"))
        {
            // The implicit grab of the press (an XInput 2 grab when the press came through XInput 2) must end first.
            Xlib.XUngrabPointer(_display, _platform.LastUserTime);
            if (_pointerDevice >= 0)
            {
                XInput2.XIUngrabDevice(_display, _pointerDevice, _platform.LastUserTime);
            }

            _platform.SendToWindowManager(XWindow, "_NET_WM_MOVERESIZE", rootX, rootY, MoveResizeDirection(hit), 1 /* button */, 1 /* application */);
            Xlib.XFlush(_display);
            return true;
        }

        if (_state != FormWindowState.Normal)
        {
            return false;
        }

        _manualDrag = hit;
        _manualStart = new Point(rootX, rootY);
        _manualStartNative = _native;
        Xlib.XGrabPointer(_display, XWindow, 0, (uint)CaptureMask, Xlib.GrabModeAsync, Xlib.GrabModeAsync, IntPtr.Zero, _cursor, IntPtr.Zero);
        return true;
    }

    private void ManualDrag(int rootX, int rootY)
    {
        Rectangle r = _manualStartNative;
        Rectangle next = ResizedRectangle(r, _manualDrag, rootX - _manualStart.X, rootY - _manualStart.Y,
            DesktopScaling.ToNativeSize(_minimumSize, _scale), DesktopScaling.ToNativeSize(_maximumSize, _scale));
        if (next != _native)
        {
            MoveTo(next);
        }
    }

    /// <summary>
    ///  The rectangle of a window moved (caption) or resized (an edge or a corner) by a pointer delta, within the minimum
    ///  and maximum sizes (pure).
    /// </summary>
    internal static Rectangle ResizedRectangle(Rectangle start, PlatformHitTest hit, int dx, int dy, Size minimum, Size maximum)
    {
        if (hit == PlatformHitTest.Caption)
        {
            return new Rectangle(start.X + dx, start.Y + dy, start.Width, start.Height);
        }

        int left = start.Left;
        int top = start.Top;
        int right = start.Right;
        int bottom = start.Bottom;
        int minWidth = Math.Max(1, minimum.Width);
        int minHeight = Math.Max(1, minimum.Height);
        int maxWidth = maximum.Width > 0 ? maximum.Width : int.MaxValue;
        int maxHeight = maximum.Height > 0 ? maximum.Height : int.MaxValue;
        if (hit is PlatformHitTest.Left or PlatformHitTest.TopLeft or PlatformHitTest.BottomLeft)
        {
            left = Math.Clamp(left + dx, right - maxWidth, right - minWidth);
        }

        if (hit is PlatformHitTest.Right or PlatformHitTest.TopRight or PlatformHitTest.BottomRight)
        {
            right = Math.Clamp(right + dx, left + minWidth, (int)Math.Min(int.MaxValue, (long)left + maxWidth));
        }

        if (hit is PlatformHitTest.Top or PlatformHitTest.TopLeft or PlatformHitTest.TopRight)
        {
            top = Math.Clamp(top + dy, bottom - maxHeight, bottom - minHeight);
        }

        if (hit is PlatformHitTest.Bottom or PlatformHitTest.BottomLeft or PlatformHitTest.BottomRight)
        {
            bottom = Math.Clamp(bottom + dy, top + minHeight, (int)Math.Min(int.MaxValue, (long)top + maxHeight));
        }

        return Rectangle.FromLTRB(left, top, right, bottom);
    }

    private void OnKey(XKeyEvent* e)
    {
        bool down = e->Type == Xlib.KeyPress;
        Keys before = X11Input.Modifiers(e->State);
        string? text = null;
        long effective;
        byte* buffer = stackalloc byte[32];
        if (down && _textInput && _inputContext is not null && _inputContext.Lookup(e, out text, out effective))
        {
            if (effective == 0)
            {
                Xlib.XLookupString(e, buffer, 32, out IntPtr sym, null);
                effective = (long)sym;
            }
        }
        else
        {
            Xlib.XLookupString(e, buffer, 32, out IntPtr sym, null);
            effective = (long)sym;
            if (down)
            {
                text = X11Input.KeysymText(effective, before);
            }
        }

        // Text an input method committed comes in a key press without a key.
        if (e->Keycode == 0)
        {
            if (text is { Length: > 0 } committed && !(_inputContext?.CommitComposition(committed) ?? false) && X11Input.FilterText(committed, Keys.None) is { } plain)
            {
                Sink.OnTextInput(plain);
            }

            return;
        }

        int group = (int)((e->State >> 13) & 3);
        long baseKeysym = (long)Xlib.XkbKeycodeToKeysym(_display, (byte)e->Keycode, group, 0);
        Keys key = X11Input.ToKeys(baseKeysym, effective, (int)e->Keycode);
        bool repeat = down && !_pressedKeys.Add(e->Keycode);
        if (!down)
        {
            _pressedKeys.Remove(e->Keycode);
        }

        if (key != Keys.None)
        {
            Keys modifiers = X11Input.ModifiersAfter(before, key, down);
            Keys keyData = key | modifiers;
            Keys? previous = _platform.EventModifiers;
            _platform.EventModifiers = modifiers;
            try
            {
                if (down)
                {
                    Sink.OnKeyDown(keyData, repeat);
                }
                else
                {
                    Sink.OnKeyUp(keyData);
                }
            }
            finally
            {
                _platform.EventModifiers = previous;
            }
        }

        if (down && !_closed && X11Input.FilterText(text, before) is { } typed)
        {
            if (_inputContext?.CommitComposition(typed) != true)
            {
                Sink.OnTextInput(typed);
            }
        }
    }

    private void OnClientMessage(XClientMessageEvent* e)
    {
        X11Atoms atoms = _platform.Atoms;
        if (e->MessageType != atoms["WM_PROTOCOLS"])
        {
            return;
        }

        IntPtr protocol = (IntPtr)e->Data[0];
        if (protocol == atoms["WM_DELETE_WINDOW"])
        {
            // WinForms-NT closes the form (FormClosing can cancel) and disposes the window.
            Sink.OnCloseRequested();
        }
        else if (protocol == atoms["_NET_WM_PING"])
        {
            XEvent reply = default;
            reply.ClientMessage = *e;
            reply.ClientMessage.Window = _platform.Root;
            Xlib.XSendEvent(_display, _platform.Root, 0, Xlib.SubstructureNotifyMask | Xlib.SubstructureRedirectMask, &reply);
        }
    }

    private void OnConfigure(XConfigureEvent* e)
    {
        if (e->Window != XWindow)
        {
            return;
        }

        Size size = new(Math.Max(1, e->Width), Math.Max(1, e->Height));
        Point position = _isPopup || e->SendEvent != 0 ? new Point(e->X, e->Y) : (_mapped ? TranslatedPosition() : _native.Location);

        // A real ConfigureNotify of a window not mapped yet can come before the window manager placed its frame: until
        // the map, the requested position stands.
        if (!_isPopup && e->SendEvent == 0 && !_mapped)
        {
            position = _native.Location;
        }

        ReportNative(new Rectangle(position, size), force: false);
    }

    // Reports a geometry the window system gave the window: unchanged native values keep their logical values (no
    // drift at fractional scales); geometries this window asked for earlier than the last one are past and ignored.
    private void ReportNative(Rectangle native, bool force)
    {
        int requested = _requested.IndexOf(native);
        if (requested >= 0)
        {
            bool latest = requested == _requested.Count - 1;
            _requested.RemoveRange(0, requested + 1);
            if (!latest && !force)
            {
                return;
            }
        }

        Rectangle previous = _native;
        _native = native;
        if (previous.Size != native.Size)
        {
            _shapeDirty = true;
        }

        if (_isPopup)
        {
            // Popups (menus, dropdowns) are placed and sized by the application only.
            return;
        }

        Rectangle outer = Outer(native);
        Rectangle bounds = _bounds;
        if (native.Location != previous.Location || force)
        {
            bounds.Location = _platform.Layout.ToLogical(outer.Location);
        }

        if (outer.Size != NativeSize(_bounds.Size))
        {
            bounds.Size = DesktopScaling.ToLogicalSize(outer.Size, _scale);
        }

        if (bounds != _bounds)
        {
            _bounds = bounds;
            Sink.OnBoundsChanged(bounds);
        }

        // A move to a monitor with another scale.
        RefreshScale(notify: true, fromNative: true);
    }

    private Point TranslatedPosition()
    {
        Xlib.XTranslateCoordinates(_display, XWindow, _platform.Root, 0, 0, out int x, out int y, out _);
        return new Point(x, y);
    }

    // The window manager changed the window's state (maximized, minimized, restored).
    private void UpdateState()
    {
        X11Atoms atoms = _platform.Atoms;
        FormWindowState state = FormWindowState.Normal;
        if (_platform.GetWindowProperty(XWindow, atoms["WM_STATE"], atoms["WM_STATE"]) is { Length: > 0 } wmState && wmState[0] == Xlib.IconicState)
        {
            state = FormWindowState.Minimized;
        }
        else if (_platform.GetWindowProperty(XWindow, atoms["_NET_WM_STATE"], Xlib.XA_ATOM) is { } states)
        {
            state = StateFrom(states, atoms["_NET_WM_STATE_HIDDEN"], atoms["_NET_WM_STATE_MAXIMIZED_VERT"], atoms["_NET_WM_STATE_MAXIMIZED_HORZ"], atoms["_NET_WM_STATE_FULLSCREEN"]);
        }

        if (state != _state && !_emulatedState)
        {
            _state = state;
            SetSizeHints();
            int inset = state == FormWindowState.Maximized && !IsFullScreenKind ? (int)Math.Round(MaximizedMargin * _scale) : 0;
            bool insetChanged = inset != _inset;
            _inset = inset;
            Sink.OnWindowStateChanged(state);
            if (insetChanged)
            {
                // The same window, a surface larger or smaller by the margin.
                _shapeDirty = true;
                ReportNative(_native, force: true);
            }
        }
    }

    /// <summary>The window state of an <c>_NET_WM_STATE</c> list (pure).</summary>
    internal static FormWindowState StateFrom(IReadOnlyList<long> states, IntPtr hidden, IntPtr maximizedVert, IntPtr maximizedHorz, IntPtr fullscreen)
    {
        bool vertical = false;
        bool horizontal = false;
        foreach (long value in states)
        {
            IntPtr atom = (IntPtr)value;
            if (atom == hidden)
            {
                return FormWindowState.Minimized;
            }

            if (atom == fullscreen)
            {
                return FormWindowState.Maximized;
            }

            vertical |= atom == maximizedVert;
            horizontal |= atom == maximizedHorz;
        }

        return vertical && horizontal ? FormWindowState.Maximized : FormWindowState.Normal;
    }

    public void Dispose()
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        if (_captured || _manualDrag != PlatformHitTest.Client)
        {
            Xlib.XUngrabPointer(_display, IntPtr.Zero);
            _captured = false;
        }

        _platform.Unregister(this);
        _inputContext?.Dispose();
        _inputContext = null;
        _presenter?.Dispose();
        _presenter = null;
        Xlib.XDestroyWindow(_display, XWindow);
        _frame?.Release(_display);
        _frame = null;
        if (_gc != IntPtr.Zero)
        {
            Xlib.XFreeGC(_display, _gc);
            _gc = IntPtr.Zero;
        }

        if (_colormap != IntPtr.Zero)
        {
            Xlib.XFreeColormap(_display, _colormap);
        }

        Xlib.XFlush(_display);
    }

    /// <summary>A frame buffer: a System V shared memory segment (MIT-SHM) or native memory, and its XImage.</summary>
    private sealed class FrameBuffer
    {
        // Xlib keeps a pointer to the segment info in the image (XShmCreateImage): it lives in native memory.
        private readonly XShmSegmentInfo* _shm;
        private bool _attached;

        private FrameBuffer(int width, int height, byte* data, bool shm, int shmId)
        {
            Width = width;
            Height = height;
            Data = data;
            IsShm = shm;
            if (shm)
            {
                _shm = (XShmSegmentInfo*)NativeMemory.AllocZeroed((nuint)sizeof(XShmSegmentInfo));
                _shm->ShmId = shmId;
                _shm->ShmAddr = data;
            }
        }

        internal int Width { get; }

        internal int Height { get; }

        internal byte* Data { get; }

        internal bool IsShm { get; }

        internal IntPtr Image { get; private set; }

        internal static FrameBuffer Create(int width, int height, bool shm)
        {
            nuint size = (nuint)width * (nuint)height * 4;
            if (shm)
            {
                int id = LibC.shmget(LibC.IPC_PRIVATE, size, LibC.IPC_CREAT | 0x180);
                if (id >= 0)
                {
                    void* address = LibC.shmat(id, null, 0);
                    if (address != (void*)-1)
                    {
                        return new FrameBuffer(width, height, (byte*)address, true, id);
                    }

                    LibC.shmctl(id, LibC.IPC_RMID, null);
                }
            }

            return new FrameBuffer(width, height, (byte*)NativeMemory.AllocZeroed(size), false, -1);
        }

        /// <summary>Creates the XImage (and attaches the segment); false when MIT-SHM failed.</summary>
        internal bool EnsureImage(IntPtr display, IntPtr visual, int depth)
        {
            if (Image != IntPtr.Zero)
            {
                return true;
            }

            if (IsShm)
            {
                Image = XShm.XShmCreateImage(display, visual, (uint)depth, Xlib.ZPixmap, Data, _shm, (uint)Width, (uint)Height);
                if (Image == IntPtr.Zero)
                {
                    return false;
                }

                X11Platform.TakeLastError();
                XShm.XShmAttach(display, _shm);
                Xlib.XSync(display, 0);

                // The segment is removed once both sides have it attached.
                LibC.shmctl(_shm->ShmId, LibC.IPC_RMID, null);
                if (X11Platform.TakeLastError() != 0)
                {
                    ((XImage*)Image)->Data = null;
                    Xlib.XFree((void*)Image);
                    Image = IntPtr.Zero;
                    return false;
                }

                _attached = true;
                return true;
            }

            Image = Xlib.XCreateImage(display, visual, (uint)depth, Xlib.ZPixmap, 0, Data, (uint)Width, (uint)Height, 32, Width * 4);
            return Image != IntPtr.Zero;
        }

        internal void Release(IntPtr display)
        {
            if (Image != IntPtr.Zero)
            {
                // The data is ours: XDestroyImage would free it.
                ((XImage*)Image)->Data = null;
                Xlib.XFree((void*)Image);
                Image = IntPtr.Zero;
            }

            if (IsShm)
            {
                if (_attached)
                {
                    XShm.XShmDetach(display, _shm);
                    Xlib.XSync(display, 0);
                    _attached = false;
                }
                else
                {
                    LibC.shmctl(_shm->ShmId, LibC.IPC_RMID, null);
                }

                LibC.shmdt(Data);
                NativeMemory.Free(_shm);
            }
            else
            {
                NativeMemory.Free(Data);
            }
        }
    }
}
