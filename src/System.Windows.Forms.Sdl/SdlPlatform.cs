// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Text;
using SDL;
using static SDL.SDL3;
using System.Windows.Forms.Platform.Linux.Session;

// The backend's entry point: NTPlatform finds it by this attribute (docs/ARCHITECTURE.md, "Choosing the platform").
[assembly: System.Windows.Forms.Platform.WinFormsPlatform(typeof(System.Windows.Forms.Platform.Sdl.SdlPlatform))]

namespace System.Windows.Forms.Platform.Sdl;

/// <summary>
///  The desktop platform for Linux (X11/Wayland), macOS and Windows, built on SDL3. This assembly is the only
///  place where WinForms-NT calls native code: SDL creates the windows, shows the managed surfaces and delivers
///  input. All SDL calls happen on the UI thread except <see cref="Wakeup"/>, which uses the thread-safe
///  SDL_PushEvent.
/// </summary>
public sealed unsafe class SdlPlatform : IPlatform, IPlatformPrimarySelection, IPlatformScreenCoordinates, IPlatformSystemFileDialogs
{
    private PortalFileDialogs? _fileDialogs;

    /// <summary>The desktop's file chooser through the XDG desktop portal (<see cref="NativeUI.Dialogs"/>).</summary>
    Task<PlatformSystemFileResult?> IPlatformSystemFileDialogs.ShowFileDialogAsync(IPlatformWindow? owner, PlatformSystemFileRequest request)
        => (_fileDialogs ??= new(static owner => OperatingSystem.IsLinux() ? PortalFileDialogs.X11Parent(owner?.NativeHandle ?? 0) : string.Empty)).ShowAsync(owner, request);

    private readonly Dictionary<SDL_WindowID, SdlWindow> _windows = [];
    private readonly uint _wakeupEvent;
    private readonly SdlClipboard _clipboard = new();
    private PlatformMetrics _metrics = new();
    private bool _disposed;
    private readonly Queue<Action> _deferred = new();
    private SdlTray? _tray;
    private X11DragDrop? _x11DragDrop;
    private bool _x11DragDropTried;
    private ScreenLayout? _layout;
    private PlatformScreen[]? _screens;

    /// <summary>Starts SDL's video and event subsystems.</summary>
    /// <exception cref="PlatformNotSupportedException">SDL 3 is not installed, or it finds no display to use here.</exception>
    public SdlPlatform()
    {
        try
        {
            SDL_SetHint(SDL_HINT_APP_NAME, AppDomain.CurrentDomain.FriendlyName);
        }
        catch (Exception e) when (e is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
        {
            throw new PlatformNotSupportedException($"WinForms-NT: SDL 3 cannot be loaded (install it: libsdl3-0 on Debian and Ubuntu): {e.Message}", e);
        }

        // WinForms draws its own caption and borders: let SDL use them for moving/resizing via the hit test.
        SDL_SetHint(SDL_HINT_VIDEO_WAYLAND_ALLOW_LIBDECOR, "0");
        SDL_SetHint(SDL_HINT_MOUSE_FOCUS_CLICKTHROUGH, "1");

        // WinForms-NT closes the form on Alt+F4 itself, after ProcessCmdKey and KeyDown: SDL must not also turn it into
        // a close request on Windows (the form would be asked twice).
        SDL_SetHint(SDL_HINT_WINDOWS_CLOSE_ON_ALT_F4, "0");

        // HiDPI: per-monitor v2 DPI awareness on Windows (window coordinates in physical pixels, a display scale per
        // monitor). SDL 3 declares it by default; the private hint makes the choice explicit.
        SDL_SetHint("SDL_WINDOWS_DPI_AWARENESS", "permonitorv2");
        ScaleOverride = DesktopScaling.ParseScale(Environment.GetEnvironmentVariable(DesktopScaling.ScaleOverrideVariable));
        if (!SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO | SDL_InitFlags.SDL_INIT_EVENTS))
        {
            // No video driver can start here: no display, or the compositor or X server cannot be reached.
            throw new PlatformNotSupportedException($"WinForms-NT: SDL cannot start its video here: {SDL_GetError()}");
        }

        _wakeupEvent = SDL_RegisterEvents(1);
        _metrics = new PlatformMetrics { PrefersDarkMode = SDL_GetSystemTheme() == SDL_SystemTheme.SDL_SYSTEM_THEME_DARK };

        // The user interface language: LANGUAGE and LC_MESSAGES on Linux (.NET only reads LC_ALL and LANG).
        if (OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD())
        {
            PlatformCulture.ApplyPosixEnvironment();
        }
    }

    public string Name => $"SDL3 ({SDL_GetCurrentVideoDriver()})";

    // The PRIMARY selection of X11 and Wayland (zwp_primary_selection): the middle-click paste of the text boxes.
    bool IPlatformPrimarySelection.HasPrimarySelection
        => (OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD()) && SDL_GetCurrentVideoDriver() is "x11" or "wayland";

    string? IPlatformPrimarySelection.GetPrimarySelectionText()
        => SDL_HasPrimarySelectionText() ? SDL_GetPrimarySelectionText() : null;

    void IPlatformPrimarySelection.SetPrimarySelectionText(string? text) => SDL_SetPrimarySelectionText(text ?? string.Empty);

    /// <summary>The device scale forced with WINFORMS_NT_SCALE (surface pixels per logical unit), or <see langword="null"/>.</summary>
    internal float? ScaleOverride { get; }

    /// <summary>
    ///  The monitors in logical units (see <see cref="ScreenLayout"/>): SDL global coordinates are pixels on Windows
    ///  and X11 and points on macOS and Wayland; the factor of a monitor (native units per logical unit) is its
    ///  display scale divided by its pixel density, i.e. its content scale (1 on macOS and Wayland), or the
    ///  WINFORMS_NT_SCALE override divided by the pixel density.
    /// </summary>
    // System.Drawing's screen coordinates are SDL's global coordinates on Windows (physical pixels), X11 (pixels) and
    // macOS (points); on Wayland SDM captures through the screenshot portal, which cannot be mapped (NTScreenCoordinates).
    ScreenLayout? IPlatformScreenCoordinates.ScreenCoordinates => SDL_GetCurrentVideoDriver() == "wayland" ? null : Layout;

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

    private void InvalidateScreens()
    {
        _layout = null;
        _screens = null;
        if (_frameClock is { } clock)
        {
            clock.RefreshRate = SdlMotion.PrimaryRefreshRate();
        }
    }

    private void BuildScreens()
    {
        List<NativeScreen> natives = [];
        List<(string Name, bool Primary, float Scale)> infos = [];
        SDL_DisplayID primary = SDL_GetPrimaryDisplay();
        int count;
        SDL_DisplayID* displays = SDL_GetDisplays(&count);
        for (int i = 0; i < count; i++)
        {
            SDL_Rect bounds;
            SDL_Rect usable;
            SDL_GetDisplayBounds(displays[i], &bounds);
            if (!SDL_GetDisplayUsableBounds(displays[i], &usable))
            {
                usable = bounds;
            }

            SDL_DisplayMode* mode = SDL_GetDesktopDisplayMode(displays[i]);
            float density = mode is not null && mode->pixel_density > 0 ? mode->pixel_density : 1f;
            float content = SDL_GetDisplayContentScale(displays[i]);
            if (!(content > 0))
            {
                content = 1f;
            }

            float scale = ScaleOverride ?? content * density;
            natives.Add(new NativeScreen(
                new Rectangle(bounds.x, bounds.y, bounds.w, bounds.h),
                new Rectangle(usable.x, usable.y, usable.w, usable.h),
                scale / density));
            infos.Add((SDL_GetDisplayName(displays[i]) ?? $"DISPLAY{i + 1}", displays[i] == primary, scale));
        }

        SDL_free(displays);
        int primaryIndex = Math.Max(0, infos.FindIndex(info => info.Primary));
        _layout = new ScreenLayout(natives, primaryIndex);
        List<PlatformScreen> screens = [];
        for (int i = 0; i < infos.Count; i++)
        {
            screens.Add(new PlatformScreen(infos[i].Name, _layout.GetBounds(i), _layout.GetWorkingArea(i), infos[i].Primary, 32, infos[i].Scale));
        }

        if (screens.Count == 0)
        {
            screens.Add(new PlatformScreen("DISPLAY1", new Rectangle(0, 0, 1920, 1080), new Rectangle(0, 0, 1920, 1040), true));
        }

        screens.Sort((a, b) => b.Primary.CompareTo(a.Primary));
        _screens = [.. screens];
    }

    public IPlatformClipboard Clipboard => _clipboard;

    public PlatformMetrics Metrics => _metrics;

    /// <summary>The notification area (SDL tray API).</summary>
    public IPlatformNotifyIcons? NotifyIcons => _tray ??= new SdlTray(this);

    /// <summary>Runs an action at the end of <see cref="ProcessEvents"/> (for SDL callbacks raised while pumping events).</summary>
    internal void Defer(Action action)
    {
        _deferred.Enqueue(action);
        Wakeup();
    }

    private void RunDeferred()
    {
        while (_deferred.TryDequeue(out Action? action))
        {
            action();
        }
    }

    public IPlatformWindow CreateWindow(PlatformWindowOptions options, IPlatformWindowSink sink)
    {
        SdlWindow window = new(this, options, sink);
        _windows[window.Id] = window;
        if (X11DragDropFor(window) is { } dragDrop && window.X11Handles.Window != 0)
        {
            dragDrop.RegisterWindow((nuint)window.X11Handles.Window);
        }

        return window;
    }

    /// <summary>
    ///  Drag and drop with other applications: the XDND drag source on X11 (<see cref="X11DragDrop"/>). Elsewhere (Wayland)
    ///  <see langword="null"/>: <see cref="Control.DoDragDrop(object, DragDropEffects)"/> then runs the in-process drag
    ///  loop, and drops from other applications come from SDL's drop events (see <see cref="Dispatch"/>).
    /// </summary>
    public IPlatformDragSource? DragSource => _x11DragDrop;

    /// <summary>Starts X11 drag and drop with the display connection of the first window (X11 video driver only).</summary>
    private X11DragDrop? X11DragDropFor(SdlWindow window)
    {
        if (!_x11DragDropTried && OperatingSystem.IsLinux() && SDL_GetCurrentVideoDriver() == "x11"
            && Environment.GetEnvironmentVariable("WINFORMS_NT_XDND") is not "sdl")
        {
            _x11DragDropTried = true;
            nint display = window.X11Handles.Display;
            if (display != 0 && (IntPtr.Size == 8))
            {
                try
                {
                    _x11DragDrop = X11DragDrop.Create(this, display);
                }
                catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
                {
                    Console.Error.WriteLine($"WinForms-NT: X11 drag and drop is not available: {ex.Message}");
                }
            }
        }

        return _x11DragDrop;
    }

    /// <summary>The window of this application with the X11 window id <paramref name="xid"/>.</summary>
    internal SdlWindow? FindX11Window(nuint xid)
    {
        if (xid == 0)
        {
            return null;
        }

        foreach (SdlWindow window in _windows.Values)
        {
            if ((nuint)window.X11Handles.Window == xid)
            {
                return window;
            }
        }

        return null;
    }

    /// <summary>The window that has the mouse focus (where a drag starts).</summary>
    internal SdlWindow? MouseFocusWindow
    {
        get
        {
            SDL_Window* focus = SDL_GetMouseFocus();
            return focus is null ? null : Find(SDL_GetWindowID(focus));
        }
    }

    // After a drag of this application, the release of the button that ended it is not a click.
    private long _ignoreButtonUpUntil;

    /// <summary>Called when a drag of this application ends; <paramref name="releaseSeen"/> tells whether SDL already reported the button release.</summary>
    internal void AfterDrag(bool releaseSeen) => _ignoreButtonUpUntil = releaseSeen ? 0 : Environment.TickCount64 + 500;

    internal void Remove(SdlWindow window) => _windows.Remove(window.Id);

    public void ProcessEvents(TimeSpan? timeout)
    {
        SDL_Event ev;
        int ms = timeout is null ? -1 : (int)Math.Clamp(timeout.Value.TotalMilliseconds, 0, int.MaxValue);
        if (_eventPumps.Count > 0)
        {
            ProcessEventsWithPumps(ms);
            RunDeferred();
            return;
        }

        if (!SDL_WaitEventTimeout(&ev, ms))
        {
            RunDeferred();
            return;
        }

        do
        {
            Dispatch(ref ev);
        }
        while (SDL_PollEvent(&ev));

        RunDeferred();
    }

    // Other event sources of the UI thread (the GTK main loop of the web engine) cannot wake SDL_WaitEventTimeout:
    // wait in short slices and run them between the slices.
    private void ProcessEventsWithPumps(int ms)
    {
        SDL_Event ev;
        long deadline = ms < 0 ? long.MaxValue : Environment.TickCount64 + ms;
        while (true)
        {
            bool worked = RunEventPumps();
            long remaining = deadline - Environment.TickCount64;
            int slice = worked ? 0 : (int)Math.Clamp(remaining, 0, 8);
            if (SDL_WaitEventTimeout(&ev, slice))
            {
                do
                {
                    Dispatch(ref ev);
                }
                while (SDL_PollEvent(&ev));
                RunEventPumps();
                return;
            }

            if (worked || remaining <= 0)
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

    private PacedFrameClock? _frameClock;
    private Linux.LinuxMotionSettings? _motion;

    /// <summary>
    ///  The frame clock of animations: paced by the refresh rate of the primary display (SDL_GetCurrentDisplayMode,
    ///  updated when the displays change); SDL has no vertical blank callback.
    /// </summary>
    public IPlatformFrameClock? FrameClock => _frameClock ??= new PacedFrameClock(SdlMotion.PrimaryRefreshRate());

    /// <summary>
    ///  Reduce motion, which SDL does not report: SPI_GETCLIENTAREAANIMATION on Windows, NSWorkspace's
    ///  accessibilityDisplayShouldReduceMotion on macOS, the desktop portal on Linux and FreeBSD (GNOME's
    ///  enable-animations, KDE's AnimationDurationFactor; read in the background, followed when it changes).
    /// </summary>
    public bool PrefersReducedMotion
    {
        get
        {
            if (OperatingSystem.IsWindows())
            {
                return SdlMotion.WindowsReducedMotion();
            }

            if (OperatingSystem.IsMacOS())
            {
                return SdlMotion.MacReducedMotion();
            }

            if (OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD())
            {
                return (_motion ??= Linux.LinuxMotionSettings.Start()).PrefersReducedMotion;
            }

            return false;
        }
    }

    private IPlatformMediaPlayback? _media;

    /// <summary>
    ///  Audio and video (docs/MEDIA.md): GStreamer on Linux and FreeBSD (loaded when media is first opened); elsewhere
    ///  <see langword="null"/>, so that <see cref="PlatformMediaPlayback"/> uses the system's backend (Media Foundation
    ///  from System.Windows.Forms.Win32, AVFoundation from System.Windows.Forms.Mac) when it is deployed.
    /// </summary>
    public IPlatformMediaPlayback? MediaPlayback
        => OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD() ? _media ??= new Linux.GStreamerMediaPlayback() : null;

    private Linux.MprisSystemMediaControls? _mediaControls;

    /// <summary>The system media controls: MPRIS on Linux (docs/MEDIA.md); elsewhere none (the SDL3 backend has no window handle to give the system's).</summary>
    public IPlatformSystemMediaControls? SystemMediaControls
        => OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD() ? _mediaControls ??= new Linux.MprisSystemMediaControls() : null;

    /// <summary>
    ///  Creates the web view of a <see cref="WebBrowser"/> with the engine host of the platform, when its assembly is
    ///  deployed with the application (loaded by reflection, so that this backend does not depend on it):
    ///  System.Windows.Forms.WebView.Windows (WebView2) on Windows, System.Windows.Forms.WebView.Mac (WKWebView) on
    ///  macOS, System.Windows.Forms.WebView.Linux on Linux (WebKitGTK 6.0 on X11, WPE WebKit offscreen on Wayland). Set WINFORMSNT_WEBVIEW=None (NativeUI.WebView) to
    ///  disable web views.
    /// </summary>
    public IPlatformWebView? CreateWebView(IPlatformWindow host)
    {
        if (host is not SdlWindow window || NativeUI.WebViewIs("None"))
        {
            return null;
        }

        if (OperatingSystem.IsWindows())
        {
            // WebView2 posts its callbacks as window messages of the UI thread, which SDL dispatches.
            nint hwnd = window.Win32Handle;
            return hwnd == 0
                ? null
                : InvokeWebViewFactory("System.Windows.Forms.Platform.Edge.WebView2Host, System.Windows.Forms.WebView.Windows", [host, hwnd, (Action)Wakeup]);
        }

        if (OperatingSystem.IsMacOS())
        {
            // WebKit delivers its callbacks through the main run loop, which SDL runs while it waits for events.
            nint nsWindow = window.CocoaWindow;
            return nsWindow == 0
                ? null
                : InvokeWebViewFactory("System.Windows.Forms.Platform.Cocoa.WKWebViewHost, System.Windows.Forms.WebView.Mac", [host, nsWindow, (Action)Wakeup]);
        }

        if (OperatingSystem.IsLinux())
        {
            // X11 (and XWayland): WebKitGTK in a child window of the SDL window. Wayland (no X11 window), or
            // WINFORMSNT_WEBVIEW=WPE: WPE WebKit rendered offscreen, painted by the control (docs/WEBBROWSER.md).
            (nint display, ulong xwindow) = window.X11Handles;
            if (xwindow == 0 || NativeUI.WebViewIs("WPE"))
            {
                return InvokeWebViewFactory("System.Windows.Forms.Platform.WebKit.WpeWebKit, System.Windows.Forms.WebView.Linux", [host, (Action<Func<bool>>)AddEventPump]);
            }

            return InvokeWebViewFactory("System.Windows.Forms.Platform.WebKit.WebKitGtk, System.Windows.Forms.WebView.Linux", [host, display, xwindow, (Action<Func<bool>>)AddEventPump]);
        }

        return null;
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

    private readonly List<Func<bool>> _eventPumps = [];

    /// <summary>Adds an event source that <see cref="ProcessEvents"/> runs (returns whether it dispatched anything).</summary>
    public void AddEventPump(Func<bool> pump) => _eventPumps.Add(pump);

    public void Wakeup()
    {
        if (_disposed)
        {
            return;
        }

        SDL_Event ev = default;
        ev.type = _wakeupEvent;
        SDL_PushEvent(&ev);
    }

    private SdlWindow? Find(SDL_WindowID id) => _windows.TryGetValue(id, out SdlWindow? window) ? window : null;

    private void Dispatch(ref SDL_Event ev)
    {
        if (ev.type == _wakeupEvent)
        {
            return;
        }

        if (FilterDragInput(ref ev))
        {
            return;
        }

        switch ((SDL_EventType)ev.type)
        {
            case SDL_EventType.SDL_EVENT_MOUSE_MOTION:
                if (Find(ev.motion.windowID) is { } moved)
                {
                    moved.Sink.OnMouseMove(moved.ToLogical(ev.motion.x, ev.motion.y));
                }

                break;
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN:
                if (Find(ev.button.windowID) is { } pressed)
                {
                    pressed.Sink.OnMouseDown(pressed.ToLogical(ev.button.x, ev.button.y), MapButton(ev.button.button), ev.button.clicks);
                }

                break;
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP:
                if (Find(ev.button.windowID) is { } released)
                {
                    released.Sink.OnMouseUp(released.ToLogical(ev.button.x, ev.button.y), MapButton(ev.button.button));
                }

                break;
            case SDL_EventType.SDL_EVENT_MOUSE_WHEEL:
                {
                    float sign = ev.wheel.direction == SDL_MouseWheelDirection.SDL_MOUSEWHEEL_FLIPPED ? -1 : 1;
                    SdlWindow? wheeled = Find(ev.wheel.windowID);
                    wheeled?.Sink.OnMouseWheel(
                        wheeled.ToLogical(ev.wheel.mouse_x, ev.wheel.mouse_y),
                        (int)Math.Round(ev.wheel.x * 120 * sign),
                        (int)Math.Round(ev.wheel.y * 120 * sign));
                    break;
                }

            case SDL_EventType.SDL_EVENT_KEY_DOWN:
                {
                    Keys key = SdlKeys.Map(ev.key.scancode, ev.key.key);
                    if (key != Keys.None)
                    {
                        Find(ev.key.windowID)?.Sink.OnKeyDown(key | SdlKeys.Modifiers(ev.key.mod), ev.key.repeat);
                    }

                    break;
                }

            case SDL_EventType.SDL_EVENT_KEY_UP:
                {
                    Keys key = SdlKeys.Map(ev.key.scancode, ev.key.key);
                    if (key != Keys.None)
                    {
                        Find(ev.key.windowID)?.Sink.OnKeyUp(key | SdlKeys.Modifiers(ev.key.mod));
                    }

                    break;
                }

            case SDL_EventType.SDL_EVENT_TEXT_INPUT:
                Find(ev.text.windowID)?.Sink.OnTextInput(Utf8(ev.text.text));
                break;
            case SDL_EventType.SDL_EVENT_TEXT_EDITING:
                if (Find(ev.edit.windowID) is { } editing)
                {
                    string composition = Utf8(ev.edit.text);
                    editing.Composition = composition;
                    editing.Sink.OnTextComposition(composition, ev.edit.start, ev.edit.length);
                }

                break;
            case SDL_EventType.SDL_EVENT_WINDOW_MOUSE_LEAVE:
                Find(ev.window.windowID)?.Sink.OnMouseLeave();
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_MOVED:
            case SDL_EventType.SDL_EVENT_WINDOW_RESIZED:
                Find(ev.window.windowID)?.OnBoundsChangedByPlatform();
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_MINIMIZED:
                Find(ev.window.windowID)?.OnStateChangedByPlatform(FormWindowState.Minimized);
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_MAXIMIZED:
                Find(ev.window.windowID)?.OnStateChangedByPlatform(FormWindowState.Maximized);
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_RESTORED:
                Find(ev.window.windowID)?.OnStateChangedByPlatform(FormWindowState.Normal);
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED:
                Find(ev.window.windowID)?.Sink.OnActivated(true);
                Find(ev.window.windowID)?.OnActivatedByPlatform(true);
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST:
                Find(ev.window.windowID)?.Sink.OnActivated(false);
                Find(ev.window.windowID)?.OnActivatedByPlatform(false);
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_EXPOSED:
                Find(ev.window.windowID)?.OnExposed();
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_DISPLAY_SCALE_CHANGED:
            case SDL_EventType.SDL_EVENT_WINDOW_PIXEL_SIZE_CHANGED:
            case SDL_EventType.SDL_EVENT_WINDOW_DISPLAY_CHANGED:
                Find(ev.window.windowID)?.OnScaleChangedByPlatform();
                break;
            case SDL_EventType.SDL_EVENT_DISPLAY_ADDED:
            case SDL_EventType.SDL_EVENT_DISPLAY_REMOVED:
            case SDL_EventType.SDL_EVENT_DISPLAY_MOVED:
            case SDL_EventType.SDL_EVENT_DISPLAY_ORIENTATION:
            case SDL_EventType.SDL_EVENT_DISPLAY_DESKTOP_MODE_CHANGED:
            case SDL_EventType.SDL_EVENT_DISPLAY_CONTENT_SCALE_CHANGED:
            case SDL_EventType.SDL_EVENT_DISPLAY_USABLE_BOUNDS_CHANGED:
            case SDL_EventType.SDL_EVENT_DISPLAY_CURRENT_MODE_CHANGED:
                InvalidateScreens();
                foreach (SdlWindow window in _windows.Values.ToArray())
                {
                    window.OnScaleChangedByPlatform();
                }

                break;
            case SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED:
                Find(ev.window.windowID)?.Sink.OnCloseRequested();
                break;
            case SDL_EventType.SDL_EVENT_DROP_BEGIN:
            case SDL_EventType.SDL_EVENT_DROP_POSITION:
            case SDL_EventType.SDL_EVENT_DROP_FILE:
            case SDL_EventType.SDL_EVENT_DROP_TEXT:
            case SDL_EventType.SDL_EVENT_DROP_COMPLETE:
                OnSdlDrop(ref ev);
                break;
            case SDL_EventType.SDL_EVENT_SYSTEM_THEME_CHANGED:
                _metrics = new PlatformMetrics { PrefersDarkMode = SDL_GetSystemTheme() == SDL_SystemTheme.SDL_SYSTEM_THEME_DARK };
                break;
            case SDL_EventType.SDL_EVENT_LOCALE_CHANGED:
                // The language or the region changed (Windows, macOS): SystemEvents.UserPreferenceChanged (Locale).
                PlatformEvents.OnUserPreferenceChanged(Microsoft.Win32.UserPreferenceCategory.Locale);
                break;
            case SDL_EventType.SDL_EVENT_QUIT:
                // Closing the last window is handled per window; nothing to do.
                break;
        }
    }

    /// <summary>
    ///  While a drag of this application runs, its loop follows the pointer: mouse and keyboard events are not
    ///  dispatched (the button release ends the drag). Returns whether <paramref name="ev"/> is consumed.
    /// </summary>
    private bool FilterDragInput(ref SDL_Event ev)
    {
        SDL_EventType type = (SDL_EventType)ev.type;
        if (_x11DragDrop is { IsDragging: true } drag)
        {
            switch (type)
            {
                case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP:
                    drag.OnButtonReleased();
                    return true;
                case SDL_EventType.SDL_EVENT_MOUSE_MOTION:
                case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN:
                case SDL_EventType.SDL_EVENT_MOUSE_WHEEL:
                case SDL_EventType.SDL_EVENT_KEY_DOWN:
                case SDL_EventType.SDL_EVENT_KEY_UP:
                    return true;
            }
        }
        else if (type == SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP && _ignoreButtonUpUntil != 0)
        {
            bool ignore = Environment.TickCount64 <= _ignoreButtonUpUntil;
            _ignoreButtonUpUntil = 0;
            return ignore;
        }

        return false;
    }

    // Drops through SDL's drop events (Wayland, or X11 with WINFORMS_NT_XDND=sdl): SDL tells the position during the
    // drag but not the data, so the controls see the drag only when it is dropped (DragEnter, DragOver and DragDrop at
    // once), with the files (text/uri-list) or the text SDL read.
    private SdlWindow? _sdlDropWindow;
    private Point _sdlDropLocation;
    private readonly List<string> _sdlDropFiles = [];
    private readonly List<string> _sdlDropTexts = [];

    private void OnSdlDrop(ref SDL_Event ev)
    {
        SdlWindow? window = Find(ev.drop.windowID);
        switch ((SDL_EventType)ev.type)
        {
            case SDL_EventType.SDL_EVENT_DROP_BEGIN:
                _sdlDropWindow = window;
                _sdlDropFiles.Clear();
                _sdlDropTexts.Clear();
                break;
            case SDL_EventType.SDL_EVENT_DROP_POSITION:
            case SDL_EventType.SDL_EVENT_DROP_FILE:
            case SDL_EventType.SDL_EVENT_DROP_TEXT:
                if (window is not null)
                {
                    _sdlDropWindow = window;
                    _sdlDropLocation = window.ToLogical(ev.drop.x, ev.drop.y);
                }

                if ((SDL_EventType)ev.type == SDL_EventType.SDL_EVENT_DROP_FILE && ev.drop.data is not null)
                {
                    _sdlDropFiles.Add(Utf8(ev.drop.data));
                }
                else if ((SDL_EventType)ev.type == SDL_EventType.SDL_EVENT_DROP_TEXT && ev.drop.data is not null)
                {
                    _sdlDropTexts.Add(Utf8(ev.drop.data));
                }

                break;
            case SDL_EventType.SDL_EVENT_DROP_COMPLETE:
                {
                    SdlWindow? target = window ?? _sdlDropWindow;
                    if (target is not null && (_sdlDropFiles.Count > 0 || _sdlDropTexts.Count > 0))
                    {
                        DeliverSdlDrop(target, _sdlDropLocation, [.. _sdlDropFiles], _sdlDropTexts.Count > 0 ? string.Join("\n", _sdlDropTexts) : null);
                    }

                    _sdlDropWindow = null;
                    _sdlDropFiles.Clear();
                    _sdlDropTexts.Clear();
                    break;
                }
        }
    }

    private void DeliverSdlDrop(SdlWindow window, Point location, string[] files, string? text)
    {
        if (window.Sink is IPlatformDropTarget target)
        {
            PlatformDataContent content = new() { Files = files.Length > 0 ? files : null, Text = text };
            target.OnDragDrop(location, content, DropKeyState(), DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
        }
        else if (files.Length > 0)
        {
            window.Sink.OnFilesDropped(location, files);
        }
    }

    private static int DropKeyState()
    {
        Keys modifiers = SdlKeys.Modifiers(SDL_GetModState());
        return ((modifiers & Keys.Shift) != 0 ? 4 : 0) | ((modifiers & Keys.Control) != 0 ? 8 : 0) | ((modifiers & Keys.Alt) != 0 ? 32 : 0);
    }

    private static MouseButtons MapButton(byte button) => button switch
    {
        1 => MouseButtons.Left,
        2 => MouseButtons.Middle,
        3 => MouseButtons.Right,
        4 => MouseButtons.XButton1,
        5 => MouseButtons.XButton2,
        _ => MouseButtons.None,
    };

    internal static string Utf8(byte* text)
    {
        if (text is null)
        {
            return string.Empty;
        }

        int length = 0;
        while (text[length] != 0)
        {
            length++;
        }

        return Encoding.UTF8.GetString(text, length);
    }

    public IReadOnlyList<PlatformScreen> GetScreens()
    {
        if (_screens is null)
        {
            BuildScreens();
        }

        return _screens!;
    }

    public Point GetCursorPosition()
    {
        float x;
        float y;
        SDL_GetGlobalMouseState(&x, &y);
        return Layout.ToLogical(new Point((int)x, (int)y));
    }

    public MouseButtons GetMouseButtons()
    {
        float x;
        float y;
        SDL_MouseButtonFlags flags = SDL_GetGlobalMouseState(&x, &y);
        MouseButtons buttons = MouseButtons.None;
        if ((flags & SDL_MouseButtonFlags.SDL_BUTTON_LMASK) != 0)
        {
            buttons |= MouseButtons.Left;
        }

        if ((flags & SDL_MouseButtonFlags.SDL_BUTTON_RMASK) != 0)
        {
            buttons |= MouseButtons.Right;
        }

        if ((flags & SDL_MouseButtonFlags.SDL_BUTTON_MMASK) != 0)
        {
            buttons |= MouseButtons.Middle;
        }

        if ((flags & SDL_MouseButtonFlags.SDL_BUTTON_X1MASK) != 0)
        {
            buttons |= MouseButtons.XButton1;
        }

        if ((flags & SDL_MouseButtonFlags.SDL_BUTTON_X2MASK) != 0)
        {
            buttons |= MouseButtons.XButton2;
        }

        return buttons;
    }

    public Keys GetModifierKeys() => SdlKeys.Modifiers(SDL_GetModState());

    public bool IsKeyLocked(Keys key)
    {
        SDL_Keymod mod = SDL_GetModState();
        return key switch
        {
            Keys.CapsLock => (mod & SDL_Keymod.SDL_KMOD_CAPS) != 0,
            Keys.NumLock => (mod & SDL_Keymod.SDL_KMOD_NUM) != 0,
            Keys.Scroll => (mod & SDL_Keymod.SDL_KMOD_SCROLL) != 0,
            _ => false,
        };
    }

    public void Beep()
    {
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (SdlWindow window in _windows.Values.ToArray())
        {
            window.Dispose();
        }

        _x11DragDrop?.Dispose();
        _x11DragDrop = null;
        _frameClock?.Dispose();
        _motion?.Dispose();
        SdlCursors.Dispose();
        SDL_Quit();
    }
}
