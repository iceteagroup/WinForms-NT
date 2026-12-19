// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms.Platform.Linux.Session;
using System.Windows.Forms.Platform.X11.Native;

// The backend's entry point: NTPlatform finds it by this attribute (docs/ARCHITECTURE.md, "Choosing the platform").
[assembly: System.Windows.Forms.Platform.WinFormsPlatform(typeof(System.Windows.Forms.Platform.X11.X11Platform))]

namespace System.Windows.Forms.Platform.X11;

/// <summary>
///  The native X11 platform of WinForms-NT on Linux and FreeBSD (also under XWayland): one Xlib window per top-level
///  surface (ICCCM and EWMH, undecorated: WinForms-NT draws the caption and the borders), a <c>poll</c> loop on the X
///  connection and an eventfd for <see cref="Wakeup"/>, surfaces put with MIT-SHM (else <c>XPutImage</c>), input through
///  XInput 2 (smooth scrolling) and core events, XKB keys and XIM text input (on-the-spot compositions), RandR monitors
///  with per-monitor scales, XSETTINGS and <c>Xft.dpi</c>, the CLIPBOARD selection (<see cref="X11Selections"/>), XDND
///  both ways (<see cref="X11DragDrop"/>), a StatusNotifierItem or XEmbed tray icon (<see cref="X11Tray"/>), and the
///  WebKitGTK web view embedded in the window. libX11 and the extension libraries are loaded at run time: the
///  constructor throws when no X display can be opened (NTPlatform then uses SDL3). Derived from the X11 backend of
///  WPF-NT. All calls happen on the UI thread except <see cref="Wakeup"/>.
/// </summary>
public sealed unsafe class X11Platform : IPlatform, IPlatformPrimarySelection, IPlatformScreenCapture, IPlatformScreenCoordinates, IPlatformSystemFileDialogs
{
    private PortalFileDialogs? _fileDialogs;

    /// <summary>The desktop's file chooser through the XDG desktop portal (<see cref="NativeUI.Dialogs"/>).</summary>
    Task<PlatformSystemFileResult?> IPlatformSystemFileDialogs.ShowFileDialogAsync(IPlatformWindow? owner, PlatformSystemFileRequest request)
        => (_fileDialogs ??= new(static owner => PortalFileDialogs.X11Parent(owner?.NativeHandle ?? 0))).ShowAsync(owner, request);

    private static int s_errorHandlerInstalled;
    private static int s_lastError;

    private readonly Dictionary<IntPtr, X11Window> _windows = [];
    private readonly int _wakeFd;
    private readonly Dictionary<int, List<ScrollValuator>> _scrollValuators = [];
    private readonly Queue<Action> _deferred = new();
    private readonly List<Func<bool>> _eventPumps = [];
    private readonly X11Settings _settings = new();
    private readonly Dictionary<string, float> _monitorScales;
    private HashSet<IntPtr>? _wmSupported;
    private IntPtr _wmCheckWindow;
    private PlatformMetrics _metrics = new();
    private ScreenLayout? _layout;
    private PlatformScreen[]? _screens;
    private X11Selections? _selections;
    private bool _selectionsTried;
    private X11Clipboard? _clipboard;
    private X11DragDrop? _dragDrop;
    private X11Tray? _tray;
    private bool? _portalDark;
    private bool _disposed;

    /// <summary>Connects to the X server named by <c>DISPLAY</c>.</summary>
    /// <exception cref="PlatformNotSupportedException">No X server can be reached (no <c>DISPLAY</c>, no libX11, not a 64-bit Unix).</exception>
    public X11Platform()
    {
        if (!(OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD()) || IntPtr.Size != 8)
        {
            throw new PlatformNotSupportedException("WinForms-NT: the X11 platform runs on 64-bit Linux and FreeBSD.");
        }

        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
        {
            throw new PlatformNotSupportedException("WinForms-NT: DISPLAY is not set (no X11 server).");
        }

        try
        {
            Xlib.XInitThreads();
            InstallErrorHandler();
            Display = Xlib.XOpenDisplay(null);
        }
        catch (DllNotFoundException e)
        {
            throw new PlatformNotSupportedException("WinForms-NT: libX11 is not installed.", e);
        }

        if (Display == IntPtr.Zero)
        {
            throw new PlatformNotSupportedException($"WinForms-NT: cannot open the X display '{Environment.GetEnvironmentVariable("DISPLAY")}'.");
        }

        ScreenNumber = Xlib.XDefaultScreen(Display);
        Root = Xlib.XRootWindow(Display, ScreenNumber);
        Visual = Xlib.XDefaultVisual(Display, ScreenNumber);
        Depth = Xlib.XDefaultDepth(Display, ScreenNumber);
        Colormap = Xlib.XDefaultColormap(Display, ScreenNumber);
        Atoms = new X11Atoms(Display);
        Fd = Xlib.XConnectionNumber(Display);
        _wakeFd = LibC.eventfd(0, LibC.EFD_CLOEXEC | LibC.EFD_NONBLOCK);
        ScaleOverride = DesktopScaling.ParseScale(Environment.GetEnvironmentVariable(DesktopScaling.ScaleOverrideVariable));
        _monitorScales = ParseMonitorScales(Environment.GetEnvironmentVariable(MonitorScalesVariable));

        // Key repeats come as presses only (no release in between), so they can be told from new presses.
        Xlib.XkbSetDetectableAutoRepeat(Display, 1, out _);
        QueryExtensions();

        // Work area, resource database and XSETTINGS changes, monitor changes.
        Xlib.XSelectInput(Display, Root, Xlib.PropertyChangeMask | Xlib.StructureNotifyMask);
        if (RandrEventBase >= 0)
        {
            XRandR.XRRSelectInput(Display, Root, XRandR.RRScreenChangeNotifyMask | XRandR.RRCrtcChangeNotifyMask | XRandR.RROutputChangeNotifyMask);
        }

        LoadSettings();
        DBusSession.Trace = Log;
        WatchColorScheme();
        InputMethod = X11InputMethod.Open(this);

        // The user interface language: LANGUAGE and LC_MESSAGES (.NET only reads LC_ALL and LANG).
        PlatformCulture.ApplyPosixEnvironment();
        Xlib.XFlush(Display);
    }

    /// <summary>The environment variable with per-monitor scales: <c>DP-1=2,HDMI-1=1.25</c> (RandR monitor names).</summary>
    public const string MonitorScalesVariable = "WINFORMS_NT_X11_SCREEN_SCALES";

    public string Name => "X11";

    /// <summary>Whether tracing is on (<c>WINFORMS_NT_X11_TRACE=1</c>).</summary>
    internal static bool Trace { get; } = Environment.GetEnvironmentVariable("WINFORMS_NT_X11_TRACE") is { Length: > 0 } and not "0";

    internal static void Log(string message)
    {
        if (Trace)
        {
            Console.Error.WriteLine("WinForms-NT (X11): " + message);
        }
    }

    internal IntPtr Display { get; private set; }

    internal int ScreenNumber { get; }

    internal IntPtr Root { get; }

    internal IntPtr Visual { get; }

    internal int Depth { get; }

    internal IntPtr Colormap { get; }

    internal X11Atoms Atoms { get; }

    internal int Fd { get; }

    /// <summary>Whether MIT-SHM can be used (a local server that attached a test segment).</summary>
    internal bool HasShm { get; private set; }

    /// <summary>Whether the X shape extension is available (transparent windows without a compositor).</summary>
    internal bool HasShape { get; private set; }

    /// <summary>The XInput opcode when XInput 2.1 or later is available (smooth scrolling), else -1.</summary>
    internal int XiOpcode { get; private set; } = -1;

    /// <summary>The RandR event base, or -1.</summary>
    internal int RandrEventBase { get; private set; } = -1;

    /// <summary>The major opcode of the Present extension, or -1.</summary>
    internal int PresentOpcode { get; private set; } = -1;

    internal X11InputMethod? InputMethod { get; private set; }

    /// <summary>The server time of the latest user input (for <c>_NET_WM_USER_TIME</c> and focus requests).</summary>
    internal IntPtr LastUserTime { get; set; }

    /// <summary>The server time of the latest event that had one.</summary>
    internal IntPtr LastEventTime { get; set; }

    /// <summary>The device scale forced with WINFORMS_NT_SCALE, or <see langword="null"/>.</summary>
    internal float? ScaleOverride { get; }

    /// <summary>The user-interface scale of the desktop (XSETTINGS, Xft.dpi) or the override.</summary>
    internal float DesktopScale => ScaleOverride ?? _settings.Scale;

    internal X11Settings Settings => _settings;

    internal IEnumerable<X11Window> Windows => _windows.Values;

    /// <summary>The window of the XSETTINGS manager, or zero.</summary>
    internal IntPtr XSettingsOwner { get; private set; }

    /// <summary>
    ///  Whether a compositing manager runs (it owns <c>_NET_WM_CM_S</c><i>n</i>) and the screen has a 32-bit TrueColor
    ///  visual: transparent surfaces then get an ARGB visual. <c>WINFORMS_NT_X11_ARGB=0</c> turns it off.
    /// </summary>
    internal bool SupportsTransparency
    {
        get
        {
            if (Environment.GetEnvironmentVariable("WINFORMS_NT_X11_ARGB") is "0")
            {
                return false;
            }

            XVisualInfo info;
            return Xlib.XGetSelectionOwner(Display, Atoms["_NET_WM_CM_S" + ScreenNumber]) != IntPtr.Zero
                && Xlib.XMatchVisualInfo(Display, ScreenNumber, 32, Xlib.TrueColor, &info) != 0;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Errors
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Makes X protocol errors non-fatal (Xlib's default handler exits the process): they are traced.</summary>
    private static void InstallErrorHandler()
    {
        if (Interlocked.Exchange(ref s_errorHandlerInstalled, 1) == 0)
        {
            Xlib.XSetErrorHandler(&OnError);
        }
    }

    /// <summary>Clears and returns the last X error (after an <c>XSync</c>).</summary>
    internal static int TakeLastError() => Interlocked.Exchange(ref s_lastError, 0);

    [UnmanagedCallersOnly]
    private static int OnError(IntPtr display, XErrorEvent* error)
    {
        s_lastError = error->ErrorCode;
        if (Trace)
        {
            byte* text = stackalloc byte[256];
            Xlib.XGetErrorText(display, error->ErrorCode, text, 256);
            Console.Error.WriteLine($"WinForms-NT (X11): X error {Marshal.PtrToStringUTF8((IntPtr)text)} (request {error->RequestCode}.{error->MinorCode}, resource 0x{error->ResourceId:x})");
        }

        return 0;
    }

    /// <summary>Runs X requests that may fail (windows of other applications that went away): returns whether none failed.</summary>
    internal bool Trapped(Action action)
    {
        Xlib.XSync(Display, 0);
        TakeLastError();
        action();
        Xlib.XSync(Display, 0);
        return TakeLastError() == 0;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Windows
    // ---------------------------------------------------------------------------------------------------------

    public IPlatformWindow CreateWindow(PlatformWindowOptions options, IPlatformWindowSink sink)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(sink);
        return new X11Window(this, options, sink);
    }

    internal void Register(X11Window window) => _windows[window.XWindow] = window;

    internal void Unregister(X11Window window)
    {
        _windows.Remove(window.XWindow);
        _presentClock?.OnWindowDestroyed(window.XWindow);
    }

    internal X11Window? Find(IntPtr window) => window != IntPtr.Zero && _windows.TryGetValue(window, out X11Window? found) ? found : null;

    /// <summary>The window of this application under the pointer (where a drag starts).</summary>
    internal X11Window? PointerWindow
    {
        get
        {
            foreach (X11Window window in _windows.Values)
            {
                if (window.PointerInside)
                {
                    return window;
                }
            }

            return null;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Event loop
    // ---------------------------------------------------------------------------------------------------------

    public void ProcessEvents(TimeSpan? timeout)
    {
        if (_disposed || Display == IntPtr.Zero)
        {
            Thread.Sleep(10);
            return;
        }

        int ms = timeout is null ? -1 : (int)Math.Clamp(timeout.Value.TotalMilliseconds, 0, int.MaxValue);
        Xlib.XFlush(Display);
        if (_deferred.Count == 0 && Xlib.XPending(Display) == 0)
        {
            if (_eventPumps.Count > 0)
            {
                WaitWithPumps(ms);
            }
            else
            {
                Wait(ms);
            }
        }

        DispatchPending();
        if (_pollSources.Count > 0)
        {
            RunPollSources(null);
        }

        if (_eventPumps.Count > 0)
        {
            RunEventPumps();
        }

        RunDeferred();
        if (Display != IntPtr.Zero)
        {
            Xlib.XFlush(Display);
        }
    }

    private readonly List<PollSource> _pollSources = [];

    private sealed record PollSource(int Fd, Func<bool> HasPending, Action Dispatch);

    /// <summary>
    ///  Adds a file descriptor that <see cref="ProcessEvents"/> waits on with the X connection (the D-Bus connections of
    ///  the tray and the portal): <paramref name="dispatch"/> runs on the UI thread when it is readable or
    ///  <paramref name="hasPending"/> says that messages wait.
    /// </summary>
    internal void AddPollSource(int fd, Func<bool> hasPending, Action dispatch) => _pollSources.Add(new PollSource(fd, hasPending, dispatch));

    internal void RemovePollSource(int fd) => _pollSources.RemoveAll(source => source.Fd == fd);

    private bool RunPollSources(PollFd* fds)
    {
        bool any = false;
        PollSource[] sources = [.. _pollSources];
        for (int i = 0; i < sources.Length; i++)
        {
            if ((fds is not null && (fds[2 + i].Revents & LibC.POLLIN) != 0) || sources[i].HasPending())
            {
                sources[i].Dispatch();
                any = true;
            }
        }

        return any;
    }

    /// <summary>Waits for an event from the server, a wake-up or a poll source.</summary>
    private bool Wait(int milliseconds)
    {
        if (Xlib.XEventsQueued(Display, 0 /* QueuedAlready */) > 0)
        {
            return true;
        }

        foreach (PollSource source in _pollSources)
        {
            if (source.HasPending())
            {
                milliseconds = 0;
            }
        }

        int count = 2 + _pollSources.Count;
        PollFd* fds = stackalloc PollFd[count];
        fds[0] = new PollFd { Fd = Fd, Events = LibC.POLLIN };
        fds[1] = new PollFd { Fd = _wakeFd, Events = LibC.POLLIN };
        for (int i = 0; i < _pollSources.Count; i++)
        {
            fds[2 + i] = new PollFd { Fd = _pollSources[i].Fd, Events = LibC.POLLIN };
        }

        int ready = LibC.poll(fds, (nuint)count, milliseconds);
        if ((fds[1].Revents & LibC.POLLIN) != 0)
        {
            ulong value;
            LibC.read(_wakeFd, &value, 8);
        }

        if (_pollSources.Count > 0 && RunPollSources(fds))
        {
            return true;
        }

        return ready > 0;
    }

    // Other event sources of the UI thread (the GTK main loop of the web engine) cannot wake the poll: wait in short
    // slices and run them between the slices.
    private void WaitWithPumps(int milliseconds)
    {
        long deadline = milliseconds < 0 ? long.MaxValue : Environment.TickCount64 + milliseconds;
        while (true)
        {
            bool worked = RunEventPumps();
            long remaining = deadline - Environment.TickCount64;
            int slice = worked ? 0 : (int)Math.Clamp(remaining, 0, 8);
            if (Wait(slice) || worked || remaining <= 0 || _deferred.Count > 0)
            {
                return;
            }
        }
    }

    private bool RunEventPumps()
    {
        bool worked = false;
        foreach (Func<bool> pump in _eventPumps.ToArray())
        {
            worked |= pump();
        }

        return worked;
    }

    /// <summary>Adds an event source that <see cref="ProcessEvents"/> runs (returns whether it dispatched anything).</summary>
    public void AddEventPump(Func<bool> pump) => _eventPumps.Add(pump);

    /// <summary>Runs an action at the end of <see cref="ProcessEvents"/>.</summary>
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

    /// <summary>Handles the events waiting in Xlib's queue and on the connection.</summary>
    internal void DispatchPending()
    {
        int budget = 2048;
        XEvent e;
        while (budget-- > 0 && Display != IntPtr.Zero && Xlib.XPending(Display) > 0)
        {
            Xlib.XNextEvent(Display, &e);
            Dispatch(&e);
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

    private void Dispatch(XEvent* e)
    {
        // Drag and drop: XDND messages, the selection events of its helper window, input while a drag runs.
        if (_dragDrop is { } dragDrop && dragDrop.Filter(e))
        {
            return;
        }

        // The input method sees key events (and its own client messages) first.
        if (Xlib.XFilterEvent(e, IntPtr.Zero) != 0)
        {
            return;
        }

        switch (e->Type)
        {
            case Xlib.GenericEvent:
                DispatchGeneric(e);
                return;
            case Xlib.KeyPress:
            case Xlib.KeyRelease:
            case Xlib.ButtonPress:
            case Xlib.ButtonRelease:
            case Xlib.MotionNotify:
                LastEventTime = e->Key.Time;
                if (e->Type != Xlib.MotionNotify)
                {
                    LastUserTime = e->Key.Time;
                }

                break;
            case Xlib.MappingNotify:
                Xlib.XRefreshKeyboardMapping(e);
                return;
            case Xlib.PropertyNotify when e->Any.Window == Root || (e->Any.Window == XSettingsOwner && XSettingsOwner != IntPtr.Zero):
                LastEventTime = e->Property.Time;
                OnDesktopProperty(e->Property.Atom);
                return;
            case Xlib.ClientMessage when e->Any.Window == Root:
                // A new XSETTINGS manager (or system tray) announces itself with MANAGER on the root window.
                if (e->ClientMessage.MessageType == Atoms["MANAGER"])
                {
                    ReloadSettings();
                    _tray?.HandleEvent(e);
                }

                return;
            case Xlib.DestroyNotify when e->Any.Window == XSettingsOwner && XSettingsOwner != IntPtr.Zero:
                ReloadSettings();
                return;
        }

        if (RandrEventBase >= 0 && (e->Type == RandrEventBase + XRandR.RRScreenChangeNotify || e->Type == RandrEventBase + XRandR.RRNotify))
        {
            XRandR.XRRUpdateConfiguration(e);
            OnScreensChanged();
            return;
        }

        _tray?.HandleEvent(e);
        Find(e->Any.Window)?.HandleEvent(e);
    }

    private void DispatchGeneric(XEvent* e)
    {
        XGenericEventCookie* cookie = &e->Cookie;
        if (_presentClock is { } present && cookie->Extension == present.Opcode)
        {
            present.OnPresentEvent();
            return;
        }

        if (cookie->Extension != XiOpcode || Xlib.XGetEventData(Display, cookie) == 0)
        {
            return;
        }

        try
        {
            switch (cookie->EvType)
            {
                case XInput2.XI_HierarchyChanged:
                case XInput2.XI_DeviceChanged:
                    QueryScrollValuators();
                    break;
                case XInput2.XI_Enter:
                case XInput2.XI_Leave:
                    {
                        XIEnterEvent* crossing = (XIEnterEvent*)cookie->Data;
                        LastEventTime = crossing->Time;
                        if (cookie->EvType == XInput2.XI_Enter)
                        {
                            // The valuators moved while the pointer was elsewhere: their current values are the base.
                            QueryScrollValuators();
                        }

                        Find(crossing->Event)?.HandleXiCrossing(crossing, cookie->EvType == XInput2.XI_Enter);
                        break;
                    }

                default:
                    {
                        XIDeviceEvent* device = (XIDeviceEvent*)cookie->Data;
                        LastEventTime = device->Time;
                        if (cookie->EvType is XInput2.XI_ButtonPress or XInput2.XI_ButtonRelease)
                        {
                            LastUserTime = device->Time;
                        }

                        if (_dragDrop is { IsDragging: true } drag)
                        {
                            if (cookie->EvType == XInput2.XI_ButtonRelease)
                            {
                                drag.OnButtonReleased();
                            }

                            break;
                        }

                        Find(device->Event)?.HandleXiDevice(device, cookie->EvType);
                        break;
                    }
            }
        }
        finally
        {
            Xlib.XFreeEventData(Display, cookie);
        }
    }

    private void OnDesktopProperty(IntPtr atom)
    {
        if (atom == Atoms["_NET_WORKAREA"])
        {
            OnScreensChanged();
        }
        else if (atom == Atoms["RESOURCE_MANAGER"] || atom == Atoms["_XSETTINGS_SETTINGS"])
        {
            ReloadSettings();
        }
        else if (atom == Atoms["_NET_SUPPORTED"] || atom == Atoms["_NET_SUPPORTING_WM_CHECK"])
        {
            _wmSupported = null;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Window manager
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Whether the window manager announces an EWMH feature (<c>_NET_SUPPORTED</c>).</summary>
    internal bool WmSupports(string atom)
    {
        if (_wmSupported is null)
        {
            HashSet<IntPtr> supported = [];
            _wmCheckWindow = IntPtr.Zero;
            if (GetWindowProperty(Root, Atoms["_NET_SUPPORTING_WM_CHECK"], Xlib.XA_WINDOW) is { Length: >= 1 } check && check[0] != 0)
            {
                _wmCheckWindow = (IntPtr)check[0];
                foreach (long value in GetWindowProperty(Root, Atoms["_NET_SUPPORTED"], Xlib.XA_ATOM) ?? [])
                {
                    supported.Add((IntPtr)value);
                }
            }

            _wmSupported = supported;
        }

        return _wmSupported.Contains(Atoms[atom]);
    }

    /// <summary>Whether an EWMH window manager runs.</summary>
    internal bool HasWindowManager
    {
        get
        {
            WmSupports("_NET_WM_STATE");
            return _wmCheckWindow != IntPtr.Zero;
        }
    }

    /// <summary>Reads a 32-bit property (atoms, windows, cardinals) as longs; null when absent.</summary>
    internal long[]? GetWindowProperty(IntPtr window, IntPtr property, IntPtr type, long maxItems = 4096)
    {
        if (Xlib.XGetWindowProperty(Display, window, property, 0, maxItems, 0, type, out IntPtr actualType, out int format, out ulong items, out _, out byte* data) != 0)
        {
            return null;
        }

        try
        {
            if (data == null || format != 32 || actualType == IntPtr.Zero)
            {
                return null;
            }

            return new ReadOnlySpan<long>(data, (int)items).ToArray();
        }
        finally
        {
            if (data != null)
            {
                Xlib.XFree(data);
            }
        }
    }

    /// <summary>Reads an 8-bit property; null when absent.</summary>
    internal byte[]? GetBytesProperty(IntPtr window, IntPtr property, IntPtr type)
    {
        if (Xlib.XGetWindowProperty(Display, window, property, 0, 1 << 24, 0, type, out IntPtr actualType, out int format, out ulong items, out _, out byte* data) != 0)
        {
            return null;
        }

        try
        {
            return data == null || format != 8 || actualType == IntPtr.Zero ? null : new ReadOnlySpan<byte>(data, (int)items).ToArray();
        }
        finally
        {
            if (data != null)
            {
                Xlib.XFree(data);
            }
        }
    }

    /// <summary>Sets a 32-bit property.</summary>
    internal void SetProperty(IntPtr window, string property, IntPtr type, ReadOnlySpan<long> values)
    {
        fixed (long* data = values)
        {
            Xlib.XChangeProperty(Display, window, Atoms[property], type, 32, Xlib.PropModeReplace, data, values.Length);
        }
    }

    /// <summary>Sets an 8-bit (UTF-8 string) property.</summary>
    internal void SetProperty(IntPtr window, string property, IntPtr type, string value)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(value);
        fixed (byte* data = bytes)
        {
            Xlib.XChangeProperty(Display, window, Atoms[property], type, 8, Xlib.PropModeReplace, data, bytes.Length);
        }
    }

    /// <summary>Sends a 32-bit client message.</summary>
    internal void SendClientMessage(IntPtr destination, IntPtr window, IntPtr type, long d0, long d1 = 0, long d2 = 0, long d3 = 0, long d4 = 0, long mask = 0)
    {
        XEvent e = default;
        e.ClientMessage.Type = Xlib.ClientMessage;
        e.ClientMessage.Window = window;
        e.ClientMessage.MessageType = type;
        e.ClientMessage.Format = 32;
        e.ClientMessage.Data[0] = d0;
        e.ClientMessage.Data[1] = d1;
        e.ClientMessage.Data[2] = d2;
        e.ClientMessage.Data[3] = d3;
        e.ClientMessage.Data[4] = d4;
        Xlib.XSendEvent(Display, destination, 0, mask, &e);
    }

    /// <summary>Sends a message to the window manager (on the root window, as EWMH asks).</summary>
    internal void SendToWindowManager(IntPtr window, string type, long d0, long d1 = 0, long d2 = 0, long d3 = 0, long d4 = 0)
        => SendClientMessage(Root, window, Atoms[type], d0, d1, d2, d3, d4, Xlib.SubstructureNotifyMask | Xlib.SubstructureRedirectMask);

    // ---------------------------------------------------------------------------------------------------------
    // Extensions and XInput 2
    // ---------------------------------------------------------------------------------------------------------

    private void QueryExtensions()
    {
        HasShm = XShmAvailable();
        try
        {
            HasShape = XShape.XShapeQueryExtension(Display, out _, out _) != 0;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            HasShape = false;
        }

        byte* name = stackalloc byte[32];
        if (QueryExtension("XInputExtension"u8, name, out int opcode) && Environment.GetEnvironmentVariable("WINFORMS_NT_X11_XI2") is not "0")
        {
            try
            {
                int major = 2;
                int minor = 2;
                if (XInput2.XIQueryVersion(Display, ref major, ref minor) == 0 && (major > 2 || (major == 2 && minor >= 1)))
                {
                    XiOpcode = opcode;
                    QueryScrollValuators();

                    // Device changes (a mouse plugged in) refresh the scroll valuators.
                    byte* mask = stackalloc byte[4];
                    new Span<byte>(mask, 4).Clear();
                    SetMaskBit(mask, XInput2.XI_HierarchyChanged);
                    SetMaskBit(mask, XInput2.XI_DeviceChanged);
                    XIEventMask eventMask = new() { DeviceId = XInput2.XIAllDevices, MaskLength = 4, Mask = mask };
                    XInput2.XISelectEvents(Display, Root, &eventMask, 1);
                }
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
            {
                XiOpcode = -1;
            }
        }

        try
        {
            if (XRandR.XRRQueryExtension(Display, out int eventBase, out _) != 0)
            {
                RandrEventBase = eventBase;
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            RandrEventBase = -1;
        }

        if (QueryExtension("Present"u8, name, out int presentOpcode))
        {
            PresentOpcode = presentOpcode;
        }

        Log($"MIT-SHM {HasShm}, shape {HasShape}, XInput2 {XiOpcode >= 0}, RandR {RandrEventBase >= 0}, Present {PresentOpcode >= 0}");
    }

    private bool QueryExtension(ReadOnlySpan<byte> extension, byte* buffer, out int opcode)
    {
        extension.CopyTo(new Span<byte>(buffer, 31));
        buffer[extension.Length] = 0;
        return Xlib.XQueryExtension(Display, buffer, out opcode, out _, out _) != 0;
    }

    // MIT-SHM works when the server shares the machine's System V shared memory: attach a small segment and sync.
    private bool XShmAvailable()
    {
        if (Environment.GetEnvironmentVariable("WINFORMS_NT_X11_SHM") is "0")
        {
            return false;
        }

        try
        {
            if (XShm.XShmQueryExtension(Display) == 0)
            {
                return false;
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }

        int id = LibC.shmget(LibC.IPC_PRIVATE, 4096, LibC.IPC_CREAT | 0x180);
        if (id < 0)
        {
            return false;
        }

        void* address = LibC.shmat(id, null, 0);
        LibC.shmctl(id, LibC.IPC_RMID, null);
        if (address == (void*)-1)
        {
            return false;
        }

        XShmSegmentInfo info = new() { ShmId = id, ShmAddr = (byte*)address };
        Xlib.XSync(Display, 0);
        TakeLastError();
        bool ok = XShm.XShmAttach(Display, &info) != 0;
        Xlib.XSync(Display, 0);
        ok &= TakeLastError() == 0;
        if (ok)
        {
            XShm.XShmDetach(Display, &info);
            Xlib.XSync(Display, 0);
        }

        LibC.shmdt(address);
        return ok;
    }

    /// <summary>Stops using MIT-SHM (the server refused a segment).</summary>
    internal void DisableShm() => HasShm = false;

    internal static void SetMaskBit(byte* mask, int bit) => mask[bit >> 3] |= (byte)(1 << (bit & 7));

    private void QueryScrollValuators()
    {
        _scrollValuators.Clear();
        XIDeviceInfo* devices = XInput2.XIQueryDevice(Display, XInput2.XIAllDevices, out int count);
        if (devices == null)
        {
            return;
        }

        try
        {
            for (int i = 0; i < count; i++)
            {
                XIDeviceInfo* device = &devices[i];
                if (device->Use is not (XInput2.XISlavePointer or XInput2.XIMasterPointer))
                {
                    continue;
                }

                for (int c = 0; c < device->ClassCount; c++)
                {
                    XIAnyClassInfo* info = device->Classes[c];
                    if (info->Type != XInput2.XIScrollClass)
                    {
                        continue;
                    }

                    XIScrollClassInfo* scroll = (XIScrollClassInfo*)info;
                    if (!_scrollValuators.TryGetValue(device->DeviceId, out List<ScrollValuator>? list))
                    {
                        list = [];
                        _scrollValuators[device->DeviceId] = list;
                    }

                    ScrollValuator valuator = new(scroll->Number, scroll->ScrollType == XInput2.XIScrollTypeVertical, scroll->Increment);
                    for (int v = 0; v < device->ClassCount; v++)
                    {
                        if (device->Classes[v]->Type == XInput2.XIValuatorClass && ((XIValuatorClassInfo*)device->Classes[v])->Number == scroll->Number)
                        {
                            valuator.Last = ((XIValuatorClassInfo*)device->Classes[v])->Value;
                        }
                    }

                    list.Add(valuator);
                }
            }
        }
        finally
        {
            XInput2.XIFreeDeviceInfo(devices);
        }
    }

    /// <summary>Whether a device scrolls smoothly (its wheel buttons are emulated from valuators).</summary>
    internal bool HasSmoothScrolling(int deviceId) => _scrollValuators.ContainsKey(deviceId);

    /// <summary>The smooth-scroll movement of an XInput 2 motion, in notches (positive up and right).</summary>
    internal bool ScrollDelta(XIDeviceEvent* e, out double deltaX, out double deltaY)
    {
        deltaX = 0;
        deltaY = 0;
        if (!_scrollValuators.TryGetValue(e->SourceId, out List<ScrollValuator>? valuators))
        {
            return false;
        }

        bool scrolled = false;
        foreach (ScrollValuator valuator in valuators)
        {
            if (valuator.Number >= e->ValuatorsMaskLength * 8 || (e->ValuatorsMask[valuator.Number >> 3] & (1 << (valuator.Number & 7))) == 0)
            {
                continue;
            }

            // Values are packed: one per set bit, in order.
            int index = 0;
            for (int bit = 0; bit < valuator.Number; bit++)
            {
                if ((e->ValuatorsMask[bit >> 3] & (1 << (bit & 7))) != 0)
                {
                    index++;
                }
            }

            double value = e->ValuatorValues[index];
            double notches = X11Input.ScrollNotches(valuator.Last, value, valuator.Increment, valuator.Vertical);
            valuator.Last = value;
            if (notches != 0)
            {
                scrolled = true;
                if (valuator.Vertical)
                {
                    deltaY += notches;
                }
                else
                {
                    deltaX += notches;
                }
            }
        }

        return scrolled;
    }

    private sealed class ScrollValuator(int number, bool vertical, double increment)
    {
        internal int Number { get; } = number;

        internal bool Vertical { get; } = vertical;

        internal double Increment { get; } = increment;

        internal double Last { get; set; } = double.NaN;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Settings
    // ---------------------------------------------------------------------------------------------------------

    public PlatformMetrics Metrics => _metrics;

    /// <summary>The XSETTINGS manager or the resource database changed.</summary>
    internal void ReloadSettings()
    {
        float oldScale = DesktopScale;
        LoadSettings();
        if (DesktopScale != oldScale)
        {
            OnScreensChanged();
        }
    }

    private DBusSession? _portalBus;

    /// <summary>
    ///  Reads the color scheme of the desktop (<c>org.freedesktop.appearance color-scheme</c> of the XDG desktop portal,
    ///  which GNOME, KDE and others publish) and follows its changes. Without a running portal, XSETTINGS decides
    ///  (<c>Gtk/ApplicationPreferDarkTheme</c>, a dark <c>Net/ThemeName</c>).
    /// </summary>
    private void WatchColorScheme()
    {
        if (Environment.GetEnvironmentVariable("WINFORMS_NT_X11_PORTAL") is "0" || DBusSession.Open() is not { } bus)
        {
            return;
        }

        const string Portal = "org.freedesktop.portal.Desktop";
        if (!bus.NameHasOwner(Portal))
        {
            bus.Dispose();
            return;
        }

        _portalBus = bus;
        using (DBusReply? reply = bus.Call(Portal, "/org/freedesktop/portal/desktop", "org.freedesktop.portal.Settings", "Read", w => w.String("org.freedesktop.appearance").String("color-scheme")))
        {
            reply?.Read(r => _portalDark = ColorScheme(r));
        }

        // GNOME's portal also exposes its interface settings: enable-animations (reduce motion).
        using (DBusReply? reply = bus.Call(Portal, "/org/freedesktop/portal/desktop", "org.freedesktop.portal.Settings", "Read", w => w.String("org.gnome.desktop.interface").String("enable-animations")))
        {
            reply?.Read(r => _portalAnimations = BooleanSetting(r));
        }

        bus.AddSignalHandler("type='signal',interface='org.freedesktop.portal.Settings',member='SettingChanged'", "org.freedesktop.portal.Settings", "SettingChanged", r =>
        {
            string? ns = r.String();
            r.Next();
            string? key = r.String();
            r.Next();
            if (ns == "org.freedesktop.appearance" && key == "color-scheme")
            {
                OnPortalColorScheme(ColorScheme(r));
            }
            else if (ns == "org.gnome.desktop.interface" && key == "enable-animations")
            {
                _portalAnimations = BooleanSetting(r);
            }
        });
        AddPollSource(bus.Fd, () => bus.HasPending, bus.Dispatch);
        Log($"portal: color scheme dark {_portalDark?.ToString() ?? "unset"}, animations {_portalAnimations?.ToString() ?? "unset"}");
        _metrics = _settings.ToMetrics(_portalDark);
    }

    /// <summary>GNOME's enable-animations from the desktop portal, when it answered.</summary>
    private bool? _portalAnimations;

    /// <summary>A boolean in a (nested) variant, or <see langword="null"/>.</summary>
    private static bool? BooleanSetting(DBusReader reader)
    {
        bool? result = null;
        if (reader.Type == DBus.TypeVariant)
        {
            reader.Recurse(inner => result = BooleanSetting(inner));
            return result;
        }

        return reader.Type == DBus.TypeBoolean ? reader.Boolean() : null;
    }

    /// <summary>The color scheme in a (nested) variant: 1 prefers dark, 2 prefers light, 0 has no preference.</summary>
    private static bool? ColorScheme(DBusReader reader)
    {
        bool? result = null;
        if (reader.Type == DBus.TypeVariant)
        {
            reader.Recurse(inner => result = ColorScheme(inner));
            return result;
        }

        return reader.Type is DBus.TypeUInt32 or DBus.TypeInt32 ? reader.Int32() switch
        {
            1 => true,
            2 => false,
            _ => null,
        } : null;
    }

    /// <summary>The color scheme of the desktop portal changed (D-Bus): <see langword="null"/> when unknown.</summary>
    internal void OnPortalColorScheme(bool? dark)
    {
        Log($"portal: color scheme changed, dark {dark?.ToString() ?? "unset"}");
        _portalDark = dark;
        UpdateMetrics();
    }

    // New metrics; a switch between light and dark repaints the windows that follow the system color mode.
    private void UpdateMetrics()
    {
        bool wasDark = _metrics.PrefersDarkMode;
        _metrics = _settings.ToMetrics(_portalDark);
        if (_metrics.PrefersDarkMode != wasDark && _windows.Count > 0)
        {
            Application.NTOnSystemColorModeChanged();
        }
    }

    private void LoadSettings()
    {
        Dictionary<string, object> values = new(StringComparer.Ordinal);
        IntPtr owner = Xlib.XGetSelectionOwner(Display, Atoms["_XSETTINGS_S" + ScreenNumber]);
        if (owner != IntPtr.Zero)
        {
            if (owner != XSettingsOwner)
            {
                Xlib.XSelectInput(Display, owner, Xlib.PropertyChangeMask | Xlib.StructureNotifyMask);
            }

            if (GetBytesProperty(owner, Atoms["_XSETTINGS_SETTINGS"], Atoms["_XSETTINGS_SETTINGS"]) is { } data)
            {
                values = X11Settings.ParseXSettings(data);
            }
        }

        byte[]? resources = GetBytesProperty(Root, Atoms["RESOURCE_MANAGER"], Xlib.XA_STRING);
        double resourceDpi = X11Settings.ParseResourceDpi(resources is null ? null : Encoding.UTF8.GetString(resources));
        XSettingsOwner = owner;
        _settings.Update(values, resourceDpi);
        UpdateMetrics();
        Log($"settings: scale {DesktopScale}, double-click {_metrics.DoubleClickTime} ms, dark {_metrics.PrefersDarkMode}");
    }

    // ---------------------------------------------------------------------------------------------------------
    // Screens
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  The monitors in logical units (see <see cref="ScreenLayout"/>): X11 coordinates are pixels, and the factor of
    ///  a monitor is its scale: the WINFORMS_NT_SCALE override, its entry in WINFORMS_NT_X11_SCREEN_SCALES, or the
    ///  desktop scale (XSETTINGS, Xft.dpi).
    /// </summary>
    // System.Drawing's screen coordinates (CopyFromScreen reads the root window) are the X11 pixels, the native units
    // of the monitors (NTScreenCoordinates).
    ScreenLayout? IPlatformScreenCoordinates.ScreenCoordinates => Layout;

    internal ScreenLayout Layout
    {
        get
        {
            if (_layout is null)
            {
                BuildScreens();
            }

            return _layout!;
        }
    }

    public IReadOnlyList<PlatformScreen> GetScreens()
    {
        if (_screens is null)
        {
            BuildScreens();
        }

        return _screens!;
    }

    /// <summary>Monitors, the work area or the scale changed: re-read the screens, then let the windows follow their scale.</summary>
    internal void OnScreensChanged()
    {
        _layout = null;
        _screens = null;
        if (_pacedClock is { } paced)
        {
            paced.RefreshRate = X11FrameClock.RandrRefreshRate(Display, Root);
        }

        foreach (X11Window window in _windows.Values.ToArray())
        {
            window.OnScaleChangedByPlatform();
        }
    }

    private void BuildScreens()
    {
        List<(string Name, Rectangle Bounds, bool Primary)> monitors = [];
        try
        {
            XRRMonitorInfo* infos = XRandR.XRRGetMonitors(Display, Root, 1, out int count);
            if (infos != null)
            {
                for (int i = 0; i < count; i++)
                {
                    string name = Xlib.AtomName(Display, infos[i].Name) ?? $"MONITOR{i + 1}";
                    monitors.Add((name, new Rectangle(infos[i].X, infos[i].Y, infos[i].Width, infos[i].Height), infos[i].Primary != 0));
                }

                XRandR.XRRFreeMonitors(infos);
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            // RandR 1.5 is missing: the whole screen is one monitor.
        }

        if (monitors.Count == 0)
        {
            monitors.Add(("SCREEN0", new Rectangle(0, 0, Xlib.XDisplayWidth(Display, ScreenNumber), Xlib.XDisplayHeight(Display, ScreenNumber)), true));
        }

        Rectangle? workArea = null;
        long desktop = GetWindowProperty(Root, Atoms["_NET_CURRENT_DESKTOP"], Xlib.XA_CARDINAL) is { Length: > 0 } current ? current[0] : 0;
        if (GetWindowProperty(Root, Atoms["_NET_WORKAREA"], Xlib.XA_CARDINAL) is { } areas && areas.Length >= (desktop * 4) + 4)
        {
            int o = (int)desktop * 4;
            workArea = new Rectangle((int)areas[o], (int)areas[o + 1], (int)areas[o + 2], (int)areas[o + 3]);
        }

        (_layout, _screens) = BuildLayout(monitors, workArea, DesktopScale, ScaleOverride, _monitorScales);
    }

    /// <summary>
    ///  The layout and the screens of the monitors (pure): the primary monitor first (the first one when none is), each
    ///  work area the intersection of the desktop's work area with the monitor (window managers publish one work area
    ///  for all monitors, so a monitor whose cut is less than half of it keeps its bounds), each scale the override, the
    ///  monitor's entry in <paramref name="monitorScales"/> or the desktop scale.
    /// </summary>
    internal static (ScreenLayout Layout, PlatformScreen[] Screens) BuildLayout(IReadOnlyList<(string Name, Rectangle Bounds, bool Primary)> monitors, Rectangle? workArea, float desktopScale, float? scaleOverride, IReadOnlyDictionary<string, float> monitorScales)
    {
        List<NativeScreen> natives = [];
        int primary = 0;
        for (int i = 0; i < monitors.Count; i++)
        {
            if (monitors[i].Primary)
            {
                primary = i;
                break;
            }
        }

        float[] scales = new float[monitors.Count];
        for (int i = 0; i < monitors.Count; i++)
        {
            Rectangle bounds = monitors[i].Bounds;
            Rectangle work = bounds;
            if (workArea is { } area)
            {
                Rectangle cut = Rectangle.Intersect(bounds, area);
                if (!cut.IsEmpty && (long)cut.Width * cut.Height * 2 >= (long)bounds.Width * bounds.Height)
                {
                    work = cut;
                }
            }

            scales[i] = scaleOverride ?? (monitorScales.TryGetValue(monitors[i].Name, out float scale) ? scale : desktopScale);
            natives.Add(new NativeScreen(bounds, work, scales[i]));
        }

        ScreenLayout layout = new(natives, primary);
        List<PlatformScreen> screens = [];
        for (int i = 0; i < monitors.Count; i++)
        {
            screens.Add(new PlatformScreen(monitors[i].Name, layout.GetBounds(i), layout.GetWorkingArea(i), i == primary, 32, scales[i]));
        }

        screens.Sort((a, b) => b.Primary.CompareTo(a.Primary));
        return (layout, [.. screens]);
    }

    /// <summary>Parses per-monitor scales: <c>DP-1=2,HDMI-1=125%</c> (also separated by ';') (pure).</summary>
    internal static Dictionary<string, float> ParseMonitorScales(string? value)
    {
        Dictionary<string, float> scales = new(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(value))
        {
            return scales;
        }

        foreach (string entry in value.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int equals = entry.IndexOf('=');
            if (equals > 0 && DesktopScaling.ParseScale(entry[(equals + 1)..]) is float scale)
            {
                scales[entry[..equals].Trim()] = scale;
            }
        }

        return scales;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Pointer and keyboard state
    // ---------------------------------------------------------------------------------------------------------

    private uint QueryPointer(out int rootX, out int rootY)
    {
        Xlib.XQueryPointer(Display, Root, out _, out _, out rootX, out rootY, out _, out _, out uint mask);
        return mask;
    }

    public Point GetCursorPosition()
    {
        QueryPointer(out int x, out int y);
        return Layout.ToLogical(new Point(x, y));
    }

    public MouseButtons GetMouseButtons() => X11Input.Buttons(QueryPointer(out _, out _));

    /// <summary>
    ///  The modifiers of the key event that is being delivered (null otherwise). Control.ModifierKeys is the key state
    ///  of Windows, which follows the messages as they are read: while a key event is handled it is the state at that
    ///  event, not what the server has now. Keys sent in quick succession (xdotool, a script, a fast typist) have
    ///  often released Ctrl by the time "N" of Ctrl+N is handled, and the shortcut was lost with the live state.
    /// </summary>
    internal Keys? EventModifiers { get; set; }

    public Keys GetModifierKeys() => EventModifiers ?? X11Input.Modifiers(QueryPointer(out _, out _));

    public bool IsKeyLocked(Keys key)
    {
        // The keyboard indicators: Caps Lock 1, Num Lock 2, Scroll Lock 4 (the usual XKB indicator map).
        uint indicators = 0;
        try
        {
            Xlib.XkbGetIndicatorState(Display, 0x100 /* XkbUseCoreKbd */, out indicators);
        }
        catch (EntryPointNotFoundException)
        {
        }

        uint mask = QueryPointer(out _, out _);
        return key switch
        {
            Keys.CapsLock => (mask & Xlib.LockMask) != 0 || (indicators & 1) != 0,
            Keys.NumLock => (mask & Xlib.Mod2Mask) != 0 || (indicators & 2) != 0,
            Keys.Scroll => (indicators & 4) != 0,
            _ => false,
        };
    }

    public void Beep()
    {
        Xlib.XBell(Display, 0);
        Xlib.XFlush(Display);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Services
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The CLIPBOARD selection, served by a thread with a connection of its own (<see cref="X11Selections"/>).</summary>
    public IPlatformClipboard Clipboard => _clipboard ??= new X11Clipboard(Selections);

    /// <summary>The selections (CLIPBOARD and PRIMARY), or <see langword="null"/> when no second connection could be opened.</summary>
    internal X11Selections? Selections
    {
        get
        {
            if (!_selectionsTried)
            {
                _selectionsTried = true;
                _selections = X11Selections.Start();
            }

            return _selections;
        }
    }

    /// <summary>
    ///  The PRIMARY selection (the text selected last, pasted with the middle button by X11 applications): read it with
    ///  <see cref="GetPrimarySelectionText"/>, own it with <see cref="SetPrimarySelectionText"/>.
    /// </summary>
    public string? GetPrimarySelectionText() => Selections?.GetText(primary: true);

    // The text boxes own PRIMARY when text is selected and paste it on a middle click (NTPrimarySelection).
    bool IPlatformPrimarySelection.HasPrimarySelection => Selections is not null;

    /// <summary>Makes <paramref name="text"/> the PRIMARY selection (<see langword="null"/> gives it up).</summary>
    public void SetPrimarySelectionText(string? text) => Selections?.SetPrimaryText(text);

    /// <summary>Drag and drop with other applications through XDND.</summary>
    public IPlatformDragSource? DragSource => DragDrop;

    internal X11DragDrop? DragDrop => _dragDrop ??= Environment.GetEnvironmentVariable("WINFORMS_NT_XDND") is "off" ? null : new X11DragDrop(this);

    /// <summary>The notification area: StatusNotifierItem over D-Bus, else the XEmbed system tray.</summary>
    public IPlatformNotifyIcons? NotifyIcons => _tray ??= new X11Tray(this);

    private Linux.GStreamerMediaPlayback? _media;

    /// <summary>Audio and video through GStreamer (loaded when media is first opened; docs/MEDIA.md).</summary>
    public IPlatformMediaPlayback? MediaPlayback => _media ??= new Linux.GStreamerMediaPlayback();

    private Linux.MprisSystemMediaControls? _mediaControls;

    /// <summary>The system media controls: MPRIS on the session bus (docs/MEDIA.md).</summary>
    public IPlatformSystemMediaControls? SystemMediaControls => _mediaControls ??= new Linux.MprisSystemMediaControls();

    /// <summary>
    ///  Reduce motion: the desktop turned animations off (GNOME's enable-animations through the desktop portal, else
    ///  XSETTINGS <c>Gtk/EnableAnimations</c> 0).
    /// </summary>
    public bool PrefersReducedMotion => _portalAnimations is false || _settings.AnimationsDisabled;

    private PacedFrameClock? _pacedClock;
    private X11FrameClock? _presentClock;

    /// <summary>
    ///  The frame clock of animations: the Present extension's notification of each vertical blank of the monitor of a
    ///  mapped window (<see cref="X11FrameClock"/>), else (no Present, no mapped window, no answer) a clock paced by the
    ///  refresh rate of the RandR mode (the fastest active CRTC; updated when the monitors change).
    /// </summary>
    public IPlatformFrameClock? FrameClock
    {
        get
        {
            if (_pacedClock is null)
            {
                _pacedClock = new PacedFrameClock(X11FrameClock.RandrRefreshRate(Display, Root));
                _presentClock = X11FrameClock.TryCreate(this, PresentOpcode, _pacedClock);
            }

            return (IPlatformFrameClock?)_presentClock?.Clock ?? _pacedClock;
        }
    }

    /// <summary>
    ///  Creates the web view of a <see cref="WebBrowser"/> with System.Windows.Forms.WebView.Linux when it is deployed
    ///  (loaded by reflection, so that this backend does not depend on it): WebKitGTK 6.0 in a child window of the X11
    ///  window, or WPE WebKit offscreen with WINFORMSNT_WEBVIEW=WPE. WINFORMSNT_WEBVIEW=None disables web views.
    /// </summary>
    public IPlatformWebView? CreateWebView(IPlatformWindow host)
    {
        if (host is not X11Window window || NativeUI.WebViewIs("None"))
        {
            return null;
        }

        if (NativeUI.WebViewIs("WPE"))
        {
            return InvokeWebViewFactory("System.Windows.Forms.Platform.WebKit.WpeWebKit, System.Windows.Forms.WebView.Linux", [host, (Action<Func<bool>>)AddEventPump]);
        }

        return InvokeWebViewFactory("System.Windows.Forms.Platform.WebKit.WebKitGtk, System.Windows.Forms.WebView.Linux", [host, Display, (ulong)window.XWindow, (Action<Func<bool>>)AddEventPump]);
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

    // ---------------------------------------------------------------------------------------------------------
    // Captures (tests and Gallery --smoke)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Reads an area of the screen (logical units) from the X server: what the windows show, as presented. Returns a
    ///  bitmap in device pixels, or <see langword="null"/>.
    /// </summary>
    public Bitmap? CaptureScreen(Rectangle area)
    {
        Point origin = Layout.ToNative(area.Location);
        Point end = Layout.ToNative(new Point(area.Right, area.Bottom));
        int width = Math.Max(1, end.X - origin.X);
        int height = Math.Max(1, end.Y - origin.Y);
        int screenWidth = Xlib.XDisplayWidth(Display, ScreenNumber);
        int screenHeight = Xlib.XDisplayHeight(Display, ScreenNumber);
        Rectangle native = Rectangle.Intersect(new Rectangle(origin.X, origin.Y, width, height), new Rectangle(0, 0, screenWidth, screenHeight));
        if (native.IsEmpty)
        {
            return null;
        }

        IntPtr image = Xlib.XGetImage(Display, Root, native.X, native.Y, (uint)native.Width, (uint)native.Height, ulong.MaxValue, Xlib.ZPixmap);
        if (image == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            XImage* head = (XImage*)image;
            if (head->BitsPerPixel != 32)
            {
                return null;
            }

            Bitmap bitmap = new(width, height, PixelFormat.Format32bppArgb);
            BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < native.Height; y++)
                {
                    uint* source = (uint*)(head->Data + ((long)y * head->BytesPerLine));
                    uint* target = (uint*)((byte*)data.Scan0 + ((long)(y + native.Y - origin.Y) * data.Stride)) + (native.X - origin.X);
                    for (int x = 0; x < native.Width; x++)
                    {
                        target[x] = source[x] | 0xFF000000;
                    }
                }
            }
            finally
            {
                bitmap.UnlockBits(data);
            }

            return bitmap;
        }
        finally
        {
            XImage* head = (XImage*)image;
            Xlib.XFree(head->Data);
            head->Data = null;
            Xlib.XFree((void*)image);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _tray?.Dispose();
        _tray = null;
        _portalBus?.Dispose();
        _portalBus = null;
        if (_presentClock is not null)
        {
            _presentClock.Dispose();
        }
        else
        {
            _pacedClock?.Dispose();
        }

        _presentClock = null;
        _pacedClock = null;
        foreach (X11Window window in _windows.Values.ToArray())
        {
            window.Dispose();
        }

        _dragDrop?.Dispose();
        _dragDrop = null;
        _selections?.Dispose();
        _selections = null;
        InputMethod?.Dispose();
        InputMethod = null;
        X11Cursors.Dispose(Display);
        Xlib.XCloseDisplay(Display);
        Display = IntPtr.Zero;
        LibC.close(_wakeFd);
    }
}
