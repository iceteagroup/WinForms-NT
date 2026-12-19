// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms.Platform.Wayland.Native;
using System.Windows.Forms.Platform.Linux.Session;

// The backend's entry point: NTPlatform finds it by this attribute (docs/ARCHITECTURE.md, "Choosing the platform").
[assembly: System.Windows.Forms.Platform.WinFormsPlatform(typeof(System.Windows.Forms.Platform.Wayland.WaylandPlatform))]

namespace System.Windows.Forms.Platform.Wayland;

/// <summary>
///  The native Wayland platform of WinForms-NT on Linux and FreeBSD: one <c>wl_surface</c> per top-level surface, forms as
///  xdg_toplevels with client-side decorations (WinForms-NT draws the caption and the borders; the hit test of the
///  managed chrome starts the compositor's interactive moves and resizes), menus, dropdowns and tooltips as xdg_popups
///  placed relative to their owner (Wayland has no global coordinates), wl_shm buffers paced by frame callbacks, integer
///  or fractional (wp_fractional_scale_v1 with wp_viewporter) scales, the seat's pointer and keyboard (libxkbcommon),
///  text-input-v3 compositions, cursor shapes, the wl_data_device clipboard and the wl_output screens. A <c>poll</c> loop
///  on the display socket, an eventfd for <see cref="Wakeup"/> and the D-Bus connection of the desktop portal. The
///  constructor throws <see cref="PlatformNotSupportedException"/> when it cannot run here (no WAYLAND_DISPLAY, a library
///  missing, the compositor unreachable or without xdg_wm_base and wl_shm), so that NTPlatform falls back to X11 or SDL3.
///  All calls happen on the UI thread except <see cref="Wakeup"/>.
/// </summary>
public sealed unsafe class WaylandPlatform : IPlatform, IPlatformPrimarySelection, IPlatformScreenCapture, IPlatformSystemFileDialogs
{
    private PortalFileDialogs? _fileDialogs;

    /// <summary>The desktop's file chooser through the XDG desktop portal (<see cref="NativeUI.Dialogs"/>).</summary>
    Task<PlatformSystemFileResult?> IPlatformSystemFileDialogs.ShowFileDialogAsync(IPlatformWindow? owner, PlatformSystemFileRequest request)
        => (_fileDialogs ??= new(static _ => string.Empty)).ShowAsync(owner, request);

    /// <summary>The environment variable that turns tracing on (<c>WINFORMS_NT_WAYLAND_TRACE=1</c>).</summary>
    public const string TraceVariable = "WINFORMS_NT_WAYLAND_TRACE";

    private readonly List<WaylandWindow> _windows = [];
    private readonly Dictionary<uint, WaylandOutput> _outputs = [];
    private readonly ConcurrentQueue<Action> _deferred = new();
    private readonly List<(int Fd, Func<bool> HasPending, Action Dispatch)> _pollSources = [];
    private readonly HashSet<uint> _shmFormats = [];
    private readonly int _wakeFd;
    private readonly WlProxy _registry;
    private WlConnection? _connection;
    private PlatformMetrics _metrics = new();
    private WaylandPortal? _portal;
    private WaylandClipboard? _clipboard;
    private PacedFrameClock? _frameClock;
    private PlatformScreen[]? _screens;
    private bool _disposed;

    /// <summary>Connects to the compositor named by <c>WAYLAND_DISPLAY</c>.</summary>
    /// <exception cref="PlatformNotSupportedException">The backend cannot run here (see the class).</exception>
    public WaylandPlatform()
        : this(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"))
    {
    }

    /// <summary>Connects to the compositor <paramref name="display"/> (a socket name in XDG_RUNTIME_DIR, or a path).</summary>
    internal WaylandPlatform(string? display)
    {
        if (!(OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD()) || IntPtr.Size != 8)
        {
            throw new PlatformNotSupportedException("WinForms-NT: the Wayland platform runs on 64-bit Linux and FreeBSD.");
        }

        if (string.IsNullOrEmpty(display))
        {
            throw new PlatformNotSupportedException("WinForms-NT: WAYLAND_DISPLAY is not set (no Wayland compositor).");
        }

        if (!NativeLibrary.TryLoad(WaylandClient.Library, out _))
        {
            throw new PlatformNotSupportedException("WinForms-NT: libwayland-client is not installed.");
        }

        if (!NativeLibrary.TryLoad(Xkb.Library, out _))
        {
            throw new PlatformNotSupportedException("WinForms-NT: libxkbcommon is not installed.");
        }

        try
        {
            _ = WlProtocols.Core.Surface;
            _connection = WlConnection.Connect(display);
        }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException)
        {
            throw new PlatformNotSupportedException($"WinForms-NT: libwayland-client is too old ({e.Message}; 1.20 or later is needed).", e);
        }

        if (_connection is null)
        {
            throw new PlatformNotSupportedException($"WinForms-NT: cannot connect to the Wayland compositor '{display}'.");
        }

        _wakeFd = LibC.eventfd(0, LibC.EFD_CLOEXEC | LibC.EFD_NONBLOCK);
        ScaleOverride = DesktopScaling.ParseScale(Environment.GetEnvironmentVariable(DesktopScaling.ScaleOverrideVariable));
        try
        {
            _registry = _connection.GetRegistry();
            _registry.Handler = OnRegistry;

            // The globals, then their first events (shm formats, seat capabilities, output modes).
            _connection.Roundtrip();
            _connection.Roundtrip();
        }
        catch (InvalidOperationException e)
        {
            Close();
            throw new PlatformNotSupportedException($"WinForms-NT: the Wayland compositor '{display}' closed the connection ({e.Message}).", e);
        }

        string? missing = Compositor is null ? "wl_compositor" : Shm is null ? "wl_shm" : WmBase is null ? "xdg_wm_base" : null;
        if (missing is not null)
        {
            Close();
            throw new PlatformNotSupportedException($"WinForms-NT: the Wayland compositor '{display}' has no {missing}.");
        }

        Log($"connected to '{display}': compositor v{Compositor!.Version}, xdg_wm_base v{WmBase!.Version}, seat {(Seat is null ? "none" : $"v{Seat.Proxy.Version}")}, "
            + $"outputs {_outputs.Count}, viewporter {Viewporter is not null}, fractional scale {FractionalScaleManager is not null}, cursor shape {CursorShapeManager is not null}, "
            + $"decorations {DecorationManager is not null}, text input v3 {TextInputManager is not null}, data device {DataDeviceManager is not null}, xdg-output {XdgOutputManager is not null}");

        // The data device from the start: the compositor sends the selection when the window gets the keyboard.
        _clipboard = new WaylandClipboard(this);
        if (PrimarySelectionManager is { } primary && Seat is { } primarySeat)
        {
            _primary = new WaylandPrimarySelection(this, primary, primarySeat);
        }

        if (_clipboard.Device is not null && Environment.GetEnvironmentVariable("WINFORMS_NT_WAYLAND_DND") is not "off")
        {
            DragDrop = new WaylandDragDrop(this, _clipboard);
        }

        Linux.Session.DBusSession.Trace = Log;
        _portal = WaylandPortal.Open(this);
        UpdateMetrics();

        // The user interface language: LANGUAGE and LC_MESSAGES (.NET only reads LC_ALL and LANG).
        PlatformCulture.ApplyPosixEnvironment();
        _connection.Flush();
    }

    public string Name => "Wayland";

    /// <summary>Whether tracing is on (<see cref="TraceVariable"/>).</summary>
    internal static bool Trace { get; } = Environment.GetEnvironmentVariable(TraceVariable) is { Length: > 0 } and not "0";

    internal static void Log(string message)
    {
        if (Trace)
        {
            Console.Error.WriteLine("WinForms-NT (Wayland): " + message);
        }
    }

    internal WlConnection Connection => _connection ?? throw new ObjectDisposedException(nameof(WaylandPlatform));

    internal WlProxy? Compositor { get; private set; }

    internal WlProxy? Shm { get; private set; }

    internal WlProxy? WmBase { get; private set; }

    internal WaylandSeat? Seat { get; private set; }

    internal WlProxy? DataDeviceManager { get; private set; }

    internal WlProxy? Viewporter { get; private set; }

    internal WlProxy? FractionalScaleManager { get; private set; }

    internal WlProxy? CursorShapeManager { get; private set; }

    internal WlProxy? DecorationManager { get; private set; }

    internal WlProxy? TextInputManager { get; private set; }

    internal WlProxy? XdgOutputManager { get; private set; }

    internal WlProxy? Activation { get; private set; }

    /// <summary>The primary selection device manager, or <see langword="null"/>.</summary>
    internal WlProxy? PrimarySelectionManager { get; private set; }

    /// <summary>wlr-screencopy, or <see langword="null"/>.</summary>
    internal WlProxy? ScreencopyManager { get; private set; }

    /// <summary>ext-image-copy-capture, or <see langword="null"/>.</summary>
    internal WlProxy? ImageCopyCaptureManager { get; private set; }

    /// <summary>The output sources of ext-image-copy-capture, or <see langword="null"/>.</summary>
    internal WlProxy? OutputCaptureSourceManager { get; private set; }

    /// <summary>tablet-v2, or <see langword="null"/>.</summary>
    internal WlProxy? TabletManager { get; private set; }

    /// <summary>xdg-toplevel-icon-v1 (window icons), or <see langword="null"/>.</summary>
    internal WlProxy? IconManager { get; private set; }

    /// <summary>The icon sizes the compositor prefers (its icon_size events).</summary>
    internal List<int> IconSizes { get; } = [];

    /// <summary>xdg-system-bell-v1 (<see cref="Beep"/>), or <see langword="null"/>.</summary>
    internal WlProxy? SystemBell { get; private set; }

    /// <summary>The device scale forced with WINFORMS_NT_SCALE, or <see langword="null"/>.</summary>
    internal float? ScaleOverride { get; }

    internal IReadOnlyCollection<WaylandOutput> Outputs => _outputs.Values;

    internal IReadOnlyList<WaylandWindow> Windows => _windows;

    /// <summary>The modifiers of the key event being delivered (the state after it), else <see langword="null"/>.</summary>
    internal Keys? EventModifiers { get; set; }

    /// <summary>The application's identifier for the compositor (xdg_toplevel.set_app_id): the entry assembly's name.</summary>
    internal static string ApplicationId
        => System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name ?? Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? "winforms-nt");

    // ---------------------------------------------------------------------------------------------------------
    // Globals
    // ---------------------------------------------------------------------------------------------------------

    private WlProxy Bind(uint name, string iface, uint advertised, uint wanted)
    {
        uint version = Math.Min(advertised, wanted);
        byte[] text = Wl.Utf8(iface);
        fixed (byte* p = text)
        {
            return _registry.Create(0 /* bind */, WlProtocols.Get(iface), [Wl.UInt(name), Wl.String(p), Wl.UInt(version), Wl.NewId], version);
        }
    }

    private void OnRegistry(uint opcode, WlValue[] args)
    {
        if (opcode == 1)
        {
            // global_remove: a monitor unplugged.
            if (_outputs.Remove(args[0].U, out WaylandOutput? output))
            {
                output.Destroy();
                foreach (WaylandWindow window in _windows.ToArray())
                {
                    window.OnOutputRemoved(output);
                }

                OnScreensChanged();
            }

            return;
        }

        uint name = args[0].U;
        string iface = args[1].S ?? string.Empty;
        uint version = args[2].U;
        switch (iface)
        {
            case "wl_compositor":
                Compositor ??= Bind(name, iface, version, 6);
                break;
            case "wl_shm":
                if (Shm is null)
                {
                    Shm = Bind(name, iface, version, 1);
                    Shm.Handler = (_, a) => _shmFormats.Add(a[0].U);
                }

                break;
            case "xdg_wm_base":
                if (WmBase is null)
                {
                    WmBase = Bind(name, iface, version, 6);
                    WmBase.Handler = (_, a) => WmBase.Send(3 /* pong */, [Wl.UInt(a[0].U)]);
                }

                break;
            case "wl_seat":
                Seat ??= new WaylandSeat(this, Bind(name, iface, version, 8));
                break;
            case "wl_output":
                {
                    WaylandOutput output = new(name, Bind(name, iface, version, 4));
                    output.Changed = _ => OnScreensChanged();
                    _outputs[name] = output;
                    if (XdgOutputManager is not null)
                    {
                        output.AttachXdgOutput(XdgOutputManager);
                    }

                    break;
                }

            case "zxdg_output_manager_v1":
                XdgOutputManager ??= Bind(name, iface, version, 3);
                foreach (WaylandOutput output in _outputs.Values)
                {
                    output.AttachXdgOutput(XdgOutputManager);
                }

                break;
            case "wl_data_device_manager":
                DataDeviceManager ??= Bind(name, iface, version, 3);
                break;
            case "wp_viewporter" when Environment.GetEnvironmentVariable("WINFORMS_NT_WAYLAND_VIEWPORTER") is not "0":
                Viewporter ??= Bind(name, iface, version, 1);
                break;
            case "wp_fractional_scale_manager_v1" when Environment.GetEnvironmentVariable("WINFORMS_NT_WAYLAND_FRACTIONAL") is not "0":
                FractionalScaleManager ??= Bind(name, iface, version, 1);
                break;
            case "wp_cursor_shape_manager_v1" when Environment.GetEnvironmentVariable("WINFORMS_NT_WAYLAND_CURSOR_SHAPE") is not "0":
                CursorShapeManager ??= Bind(name, iface, version, 1);
                break;
            case "zxdg_decoration_manager_v1":
                DecorationManager ??= Bind(name, iface, version, 1);
                break;
            case "zwp_text_input_manager_v3" when Environment.GetEnvironmentVariable("WINFORMS_NT_WAYLAND_TEXT_INPUT") is not "0":
                TextInputManager ??= Bind(name, iface, version, 1);
                break;
            case "zwp_primary_selection_device_manager_v1" when Environment.GetEnvironmentVariable("WINFORMS_NT_WAYLAND_PRIMARY") is not "0":
                PrimarySelectionManager ??= Bind(name, iface, version, 1);
                break;
            case "zwlr_screencopy_manager_v1":
                ScreencopyManager ??= Bind(name, iface, version, 1);
                break;
            case "ext_image_copy_capture_manager_v1":
                ImageCopyCaptureManager ??= Bind(name, iface, version, 1);
                break;
            case "ext_output_image_capture_source_manager_v1":
                OutputCaptureSourceManager ??= Bind(name, iface, version, 1);
                break;
            case "zwp_tablet_manager_v2":
                TabletManager ??= Bind(name, iface, version, 1);
                break;
            case "xdg_toplevel_icon_manager_v1":
                if (IconManager is null)
                {
                    IconManager = Bind(name, iface, version, 1);
                    IconManager.Handler = (o, a) =>
                    {
                        if (o == 0 && a[0].I is > 0 and <= 1024 && !IconSizes.Contains(a[0].I))
                        {
                            IconSizes.Add(a[0].I);
                        }
                    };
                }

                break;
            case "xdg_system_bell_v1":
                SystemBell ??= Bind(name, iface, version, 1);
                break;
            case "xdg_activation_v1":
                Activation ??= Bind(name, iface, version, 1);
                break;
        }

        // The seat binds what it needs from the managers that came after it.
        Seat?.OnGlobalsChanged();
    }

    /// <summary>Whether the compositor takes buffers of a wl_shm format (ARGB8888 and XRGB8888 always).</summary>
    internal bool SupportsShmFormat(uint format) => format is WaylandBuffer.FormatArgb8888 or WaylandBuffer.FormatXrgb8888 || _shmFormats.Contains(format);

    // ---------------------------------------------------------------------------------------------------------
    // Windows
    // ---------------------------------------------------------------------------------------------------------

    public IPlatformWindow CreateWindow(PlatformWindowOptions options, IPlatformWindowSink sink)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(sink);
        ObjectDisposedException.ThrowIf(_disposed, this);
        WaylandWindow window = new(this, options, sink);
        _windows.Add(window);
        return window;
    }

    internal void Unregister(WaylandWindow window) => _windows.Remove(window);

    /// <summary>The window of a surface.</summary>
    internal static WaylandWindow? WindowOf(WlProxy? surface) => surface?.Tag as WaylandWindow;

    /// <summary>
    ///  The scale a new window starts with before the compositor tells: the override, else the scale of the output the
    ///  focused window is on (compositors open new windows on the focused output), else of the first output. The
    ///  compositor's preferred scale corrects it once the window is shown.
    /// </summary>
    internal float InitialScale
    {
        get
        {
            if (ScaleOverride is { } forced)
            {
                return Viewporter is null ? MathF.Max(1, MathF.Round(forced)) : forced;
            }

            WaylandOutput? output = Seat?.KeyboardWindow?.EnteredOutputs.FirstOrDefault()
                ?? _outputs.Values.OrderBy(o => o.GlobalName).FirstOrDefault();
            if (output is null)
            {
                return 1;
            }

            return MathF.Max(1, FractionalScaleManager is not null && Viewporter is not null ? output.Scale : output.IntegerScale);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Event loop
    // ---------------------------------------------------------------------------------------------------------

    public void ProcessEvents(TimeSpan? timeout)
    {
        if (_disposed || _connection is null)
        {
            Thread.Sleep(10);
            return;
        }

        int ms = timeout is null ? -1 : (int)Math.Clamp(timeout.Value.TotalMilliseconds, 0, int.MaxValue);
        WlConnection connection = _connection;
        connection.DrainEvents();
        if (connection.PrepareRead())
        {
            bool flushed = connection.Flush();
            int wait = ms;
            if (!_deferred.IsEmpty || connection.HasQueuedEvents)
            {
                wait = 0;
            }

            if (Seat?.MillisecondsToNextTimer() is int timer && (wait < 0 || timer < wait))
            {
                wait = timer;
            }

            // Other event sources of the UI thread (the GLib main context of the web engine) cannot wake the poll: they
            // run every 8 ms at least.
            if (_eventPumps.Count > 0 && (wait < 0 || wait > 8))
            {
                wait = 8;
            }

            var sources = _pollSources.ToArray();
            foreach ((_, Func<bool> hasPending, _) in sources)
            {
                if (hasPending())
                {
                    wait = 0;
                }
            }

            int count = 2 + sources.Length;
            PollFd* fds = stackalloc PollFd[count];
            fds[0] = new PollFd { Fd = connection.Fd, Events = (short)(LibC.POLLIN | (flushed ? 0 : LibC.POLLOUT)) };
            fds[1] = new PollFd { Fd = _wakeFd, Events = LibC.POLLIN };
            for (int i = 0; i < sources.Length; i++)
            {
                fds[2 + i] = new PollFd { Fd = sources[i].Fd, Events = LibC.POLLIN };
            }

            int ready = LibC.poll(fds, (nuint)count, wait);
            bool readable = ready > 0 && (fds[0].Revents & (LibC.POLLIN | LibC.POLLERR | LibC.POLLHUP)) != 0;
            if (ready > 0 && (fds[1].Revents & LibC.POLLIN) != 0)
            {
                ulong value;
                LibC.read(_wakeFd, &value, 8);
            }

            connection.FinishRead(readable);
            if (!flushed && ready > 0 && (fds[0].Revents & LibC.POLLOUT) != 0)
            {
                connection.Flush();
            }

            for (int i = 0; i < sources.Length && ready > 0; i++)
            {
                if ((fds[2 + i].Revents & LibC.POLLIN) != 0 && _pollSources.Contains(sources[i]))
                {
                    sources[i].Dispatch();
                }
            }
        }

        connection.DrainEvents();
        Seat?.RunTimers();
        foreach ((_, Func<bool> hasPending, Action dispatch) in _pollSources.ToArray())
        {
            if (hasPending())
            {
                dispatch();
            }
        }

        foreach (Func<bool> pump in _eventPumps.ToArray())
        {
            pump();
        }

        RunDeferred();
        if (_connection is not null)
        {
            _connection.Flush();
        }
    }

    /// <summary>Waits for and handles the events of the compositor for up to <paramref name="milliseconds"/> (no sink is called).</summary>
    internal void PumpConnection(int milliseconds)
    {
        WlConnection connection = Connection;
        if (connection.PrepareRead())
        {
            connection.Flush();
            PollFd fd = new() { Fd = connection.Fd, Events = LibC.POLLIN };
            int ready = LibC.poll(&fd, 1, milliseconds);
            connection.FinishRead(ready > 0);
        }
    }

    public void Wakeup()
    {
        if (_disposed)
        {
            return;
        }

        ulong one = 1;
        LibC.write(_wakeFd, &one, 8);
    }

    /// <summary>Runs an action on the UI thread at the end of <see cref="ProcessEvents"/> (callable from any thread).</summary>
    internal void Defer(Action action)
    {
        _deferred.Enqueue(action);
        Wakeup();
    }

    private void RunDeferred()
    {
        int count = _deferred.Count;
        while (count-- > 0 && _deferred.TryDequeue(out Action? action))
        {
            action();
        }
    }

    /// <summary>Adds a file descriptor that <see cref="ProcessEvents"/> waits on (the D-Bus connection of the portal).</summary>
    internal void AddPollSource(int fd, Func<bool> hasPending, Action dispatch) => _pollSources.Add((fd, hasPending, dispatch));

    internal void RemovePollSource(int fd) => _pollSources.RemoveAll(source => source.Fd == fd);

    // ---------------------------------------------------------------------------------------------------------
    // Screens
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  The outputs in logical units (Wayland's surface coordinates are logical: they are WinForms-NT's): positions come
    ///  from xdg-output (else the wl_output geometry, often 0,0), the working area is the whole output (Wayland does not
    ///  tell where panels are), the scale is the output's (fractional with xdg-output). Primary: the first output.
    /// </summary>
    public IReadOnlyList<PlatformScreen> GetScreens()
    {
        if (_screens is null)
        {
            List<PlatformScreen> screens = [];
            foreach (WaylandOutput output in _outputs.Values.OrderBy(o => o.GlobalName))
            {
                Rectangle bounds = output.LogicalBounds;
                if (bounds.Width <= 0 || bounds.Height <= 0)
                {
                    continue;
                }

                float scale = ScaleOverride ?? output.Scale;
                string name = output.Name.Length > 0 ? output.Name : $"WAYLAND-{output.GlobalName}";
                screens.Add(new PlatformScreen(name, bounds, bounds, screens.Count == 0, 32, scale));
            }

            if (screens.Count == 0)
            {
                // No output announced yet (or a headless compositor without one): a conventional screen.
                screens.Add(new PlatformScreen("WAYLAND-0", new Rectangle(0, 0, 1920, 1080), new Rectangle(0, 0, 1920, 1080), true, 32, ScaleOverride ?? 1));
            }

            _screens = [.. screens];
        }

        return _screens;
    }

    private void OnScreensChanged()
    {
        _screens = null;
        _frameClock?.RefreshRate = RefreshRate();
    }

    // ---------------------------------------------------------------------------------------------------------
    // Input state
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  The pointer in screen coordinates: its position in the window under it, offset by the bounds WinForms-NT gave the
    ///  window (Wayland does not tell where windows are, so these are the application's own coordinates).
    /// </summary>
    public Point GetCursorPosition() => Seat?.CursorPosition ?? Point.Empty;

    public MouseButtons GetMouseButtons() => Seat?.Buttons ?? MouseButtons.None;

    public Keys GetModifierKeys() => EventModifiers ?? Seat?.Modifiers ?? Keys.None;

    public bool IsKeyLocked(Keys key) => Seat?.IsLocked(key) ?? false;

    /// <summary>
    ///  The system bell of the compositor (xdg-system-bell-v1: its sound, or a visual bell, as the user configured it),
    ///  for the window with the keyboard. Without the protocol nothing happens, as in GTK 4 on Wayland: a client has no
    ///  other way to the desktop's alert sound (the terminal bell does not reach a desktop application, and playing a
    ///  sound theme file would ignore the user's bell settings).
    /// </summary>
    public void Beep()
    {
        if (SystemBell is { } bell)
        {
            bell.Send(1 /* ring */, [Wl.Object(Seat?.KeyboardWindow is { IsClosed: false } focused ? focused.Surface : null)]);
            _connection?.Flush();
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Services
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The clipboard: the seat's wl_data_device (every format both ways), else an in-process clipboard.</summary>
    public IPlatformClipboard Clipboard => _clipboard ??= new WaylandClipboard(this);

    internal WaylandClipboard? ClipboardIfCreated => _clipboard;

    public PlatformMetrics Metrics => _metrics;

    /// <summary>
    ///  Overlay scroll indicators when the seat is a touch screen without a pointer (a tablet), as the Android, iOS and
    ///  browser (touch) backends: classic scroll bars as soon as there is a mouse or a touchpad.
    /// </summary>
    public bool PrefersOverlayScrollBars => Seat is { HasTouch: true, HasPointer: false };

    /// <summary>Reduce motion: GNOME's enable-animations through the desktop portal.</summary>
    public bool PrefersReducedMotion => _portal?.AnimationsEnabled is false;

    /// <summary>The metrics: the keyboard repeat of the seat and the portal's color scheme.</summary>
    internal void UpdateMetrics()
    {
        bool wasDark = _metrics.PrefersDarkMode;
        int delay = Seat?.RepeatDelay ?? 0;
        int rate = Seat?.RepeatRate ?? 0;
        _metrics = new PlatformMetrics
        {
            PrefersDarkMode = _portal?.PrefersDark ?? false,

            // SPI_GETKEYBOARDDELAY is 0 (250 ms) to 3 (1 s); SPI_GETKEYBOARDSPEED 0 (2.5/s) to 31 (30/s).
            KeyboardDelay = delay > 0 ? Math.Clamp((int)Math.Round((delay - 250) / 250.0), 0, 3) : 1,
            KeyboardSpeed = rate > 0 ? Math.Clamp((int)Math.Round((rate - 2.5) * 31 / 27.5), 0, 31) : 31,
        };

        if (_metrics.PrefersDarkMode != wasDark && _windows.Count > 0)
        {
            Application.NTOnSystemColorModeChanged();
        }
    }

    /// <summary>Drag and drop with other applications through the data device, or <see langword="null"/> without one.</summary>
    internal WaylandDragDrop? DragDrop { get; private set; }

    /// <summary>Drags to other applications (<see cref="WaylandDragDrop"/>); without a data device, the in-process drag loop.</summary>
    public IPlatformDragSource? DragSource => DragDrop;

    /// <summary>Whether the platform was disposed.</summary>
    internal bool IsDisposed => _disposed;

    private readonly List<Func<bool>> _eventPumps = [];

    /// <summary>Adds an event source that <see cref="ProcessEvents"/> runs (returns whether it dispatched anything).</summary>
    public void AddEventPump(Func<bool> pump) => _eventPumps.Add(pump);

    /// <summary>
    ///  Creates the web view of a <see cref="WebBrowser"/> with System.Windows.Forms.WebView.Linux when it is deployed
    ///  (loaded by reflection, so that this backend does not depend on it): WPE WebKit 2.0 rendered offscreen and painted
    ///  by the control, as SDL3 does on Wayland (a Wayland surface cannot host GTK's X11 child window). Its GLib main
    ///  context runs as an event pump. WINFORMSNT_WEBVIEW=None (NativeUI.WebView) disables web views.
    /// </summary>
    public IPlatformWebView? CreateWebView(IPlatformWindow host)
    {
        if (host is not WaylandWindow || NativeUI.WebViewIs("None"))
        {
            return null;
        }

        return InvokeWebViewFactory("System.Windows.Forms.Platform.WebKit.WpeWebKit, System.Windows.Forms.WebView.Linux", [host, (Action<Func<bool>>)AddEventPump]);
    }

    private static IPlatformWebView? InvokeWebViewFactory(string typeName, object?[] arguments)
    {
        Type? factory;
        try
        {
            factory = Type.GetType(typeName, throwOnError: false);
        }
        catch (Exception ex) when (ex is IOException or BadImageFormatException)
        {
            NTWebViewSite.ReportEngineUnavailable($"cannot load the web engine host {typeName}: {ex.Message}");
            return null;
        }

        try
        {
            if (factory is null)
            {
                NTWebViewSite.ReportEngineUnavailable($"the web engine host {typeName} is not deployed with the application.");
                return null;
            }

            // The host says why it has no view (a missing library, no display): its LastError.
            IPlatformWebView? view = factory.GetMethod("Create")?.Invoke(null, arguments) as IPlatformWebView;
            if (view is null)
            {
                NTWebViewSite.ReportEngineUnavailable(factory.GetProperty("LastError")?.GetValue(null) as string);
            }

            return view;
        }
        catch (System.Reflection.TargetInvocationException ex)
        {
            NTWebViewSite.ReportEngineUnavailable($"the web engine host failed: {ex.InnerException}");
            return null;
        }
    }

    private WaylandTray? _tray;
    private WaylandPrimarySelection? _primary;
    private WaylandScreenCapture? _capture;

    /// <summary>Whether the compositor has a primary selection (zwp_primary_selection_device_manager_v1) and a seat.</summary>
    bool IPlatformPrimarySelection.HasPrimarySelection => _primary is not null;

    string? IPlatformPrimarySelection.GetPrimarySelectionText() => _primary?.GetText();

    void IPlatformPrimarySelection.SetPrimarySelectionText(string? text) => _primary?.SetText(text);

    /// <summary>The screen capture (<see cref="WaylandScreenCapture"/>).</summary>
    internal WaylandScreenCapture ScreenCapture => _capture ??= new WaylandScreenCapture(this);

    /// <summary>
    ///  The output that the application's visible windows are on (the one most of them entered; the first output when
    ///  they entered none), whole: see <see cref="WaylandScreenCapture"/> for why <paramref name="area"/> cannot be cropped.
    /// </summary>
    public Bitmap? CaptureScreen(Rectangle area)
    {
        WaylandOutput? output = _windows.Where(w => w.Visible && !w.IsClosed).SelectMany(w => w.EnteredOutputs)
            .GroupBy(o => o).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault()
            ?? _outputs.Values.OrderBy(o => o.GlobalName).FirstOrDefault();
        return ScreenCapture.Capture(output);
    }

    /// <summary>The notification area: a StatusNotifierItem over D-Bus (<see cref="WaylandTray"/>).</summary>
    public IPlatformNotifyIcons? NotifyIcons => _tray ??= new WaylandTray(this);

    private Linux.GStreamerMediaPlayback? _media;

    /// <summary>Audio and video through GStreamer (loaded when media is first opened; docs/MEDIA.md).</summary>
    public IPlatformMediaPlayback? MediaPlayback => _media ??= new Linux.GStreamerMediaPlayback();

    private Linux.MprisSystemMediaControls? _mediaControls;

    /// <summary>The system media controls: MPRIS on the session bus (docs/MEDIA.md).</summary>
    public IPlatformSystemMediaControls? SystemMediaControls => _mediaControls ??= new Linux.MprisSystemMediaControls();

    /// <summary>
    ///  The frame clock of animations: paced by the refresh rate of the fastest output (the frame callbacks of the
    ///  surfaces pace the presents themselves).
    /// </summary>
    public IPlatformFrameClock? FrameClock => _frameClock ??= new PacedFrameClock(RefreshRate());

    private double RefreshRate()
    {
        double rate = 0;
        foreach (WaylandOutput output in _outputs.Values)
        {
            rate = Math.Max(rate, output.RefreshMilliHz / 1000.0);
        }

        return PacedFrameClock.Sanitize(rate);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Shutdown
    // ---------------------------------------------------------------------------------------------------------

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (WaylandWindow window in _windows.ToArray())
        {
            window.Dispose();
        }

        _tray?.Dispose();
        _tray = null;
        _primary?.Dispose();
        _primary = null;
        _clipboard?.Dispose();
        _clipboard = null;
        _portal?.Dispose();
        _portal = null;
        _frameClock?.Dispose();
        _frameClock = null;
        Close();
    }

    private void Close()
    {
        if (_connection is null)
        {
            return;
        }

        try
        {
            Seat?.Dispose();
            _connection.Flush();
        }
        catch (InvalidOperationException)
        {
            // The connection is gone already.
        }

        _connection.Dispose();
        _connection = null;
        if (_wakeFd > 0)
        {
            LibC.close(_wakeFd);
        }
    }
}
