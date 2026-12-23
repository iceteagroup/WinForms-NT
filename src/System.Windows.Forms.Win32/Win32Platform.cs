// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Drawing;
using System.Drawing.Text;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows.Forms.Platform.Win32.Interop;
using static System.Windows.Forms.Platform.Win32.Interop.Win32Const;

// The backend's entry point: NTPlatform finds it by this attribute (docs/ARCHITECTURE.md, "Choosing the platform").
[assembly: System.Windows.Forms.Platform.WinFormsPlatform(typeof(System.Windows.Forms.Platform.Win32.Win32Platform))]

namespace System.Windows.Forms.Platform.Win32;

/// <summary>
///  The native Windows platform: Win32 windows, the Win32 message loop, GDI DIB sections, IMM32, the OLE clipboard and
///  drag and drop, Shell_NotifyIcon, ShellExecuteEx, WebView2. Chosen by default on Windows when this assembly is
///  deployed with the application (WINFORMS_NT_PLATFORM=sdl selects SDL3 instead).
/// </summary>
/// <remarks>
///  <para>
///   <b>Threading.</b> The platform must be created on the UI thread (it creates its helper window there); a
///   single-threaded apartment (<c>[STAThread]</c> on <c>Main</c>) enables OLE: the OLE clipboard, drag and drop with
///   other applications, and WebView2. Without it the classic clipboard API and WM_DROPFILES are used.
///   <see cref="ProcessEvents"/> waits with MsgWaitForMultipleObjectsEx and dispatches every message of the thread
///   (also those of WebView2 and OLE). <see cref="Wakeup"/> posts a message to a hidden helper window.
///  </para>
///  <para>
///   <b>Modal loops.</b> While Windows runs a modal loop (the user moves or resizes a window, a tray menu is open,
///   an OLE drag runs), the window procedure keeps notifying WinForms-NT (bounds, painting on resize), but the
///   dispatcher's timers and invokes wait until the loop ends, as with SDL on Windows.
///  </para>
/// </remarks>
public sealed unsafe class Win32Platform : IPlatform, IPlatformDragSource, IPlatformSystemPalette, IPlatformTextSmoothing, IPlatformScreenCapture, IPlatformScreenCoordinates, IPlatformSystemFileDialogs, IPlatformSystemMessageBox
{
    private const string WindowClass = "WinFormsNT.Window";
    private const string HelperClass = "WinFormsNT.Helper";
    private const string ResizeBorderClass = "WinFormsNT.ResizeBorder";
    private const uint WM_WAKEUP = WM_APP + 1;
    internal const uint WM_NOTIFYICON = WM_APP + 2;

    private static Win32Platform? s_current;
    private static string? s_diag;
    [ThreadStatic]
    private static Win32Window? t_creating;
    [ThreadStatic]
    private static ExceptionDispatchInfo? t_pendingException;

    private readonly Dictionary<nint, Win32Window> _windows = [];
    private readonly Dictionary<nint, Win32ResizeBorder> _resizeBorders = [];
    private readonly Queue<Action> _deferred = new();
    private readonly nint _instance;
    private readonly int _uiThread;
    private readonly uint _taskbarCreatedMessage;
    private readonly Win32Clipboard _clipboard;
    private Win32NotifyIcons? _notifyIcons;
    private PlatformMetrics _metrics;
    private Win32Screens? _screens;
    private int _callDepth;
    private int _wakeupPosted;
    private bool _disposed;

    /// <summary>Creates the platform on the current thread, which becomes the UI thread.</summary>
    /// <exception cref="PlatformNotSupportedException">Not on Windows.</exception>
    public Win32Platform()
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("The Win32 platform of WinForms-NT only runs on Windows.");
        }

        if (s_current is not null)
        {
            throw new InvalidOperationException($"A Win32 platform already exists. now {Environment.TickCount64} DIAG {s_diag}");
        }

        // Per-monitor v2: crisp surfaces at the DPI of each monitor, WM_DPICHANGED when a window moves to another one.
        // Fails harmlessly when the awareness was already set (application manifest, another library).
        try
        {
            User32.SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
        }
        catch (EntryPointNotFoundException)
        {
            // Windows 10 before 1703: system DPI awareness from the manifest, if any.
        }

        // OLE (clipboard, drag and drop, WebView2) needs a single-threaded apartment.
        int hr = Ole32.OleInitialize(0);
        OleInitialized = hr >= 0;

        _uiThread = Environment.CurrentManagedThreadId;
        _instance = Kernel32.GetModuleHandle(null);
        s_current = this;
        s_diag = $"created {Environment.TickCount64} thread {Environment.CurrentManagedThreadId} pool {Thread.CurrentThread.IsThreadPoolThread} {Thread.CurrentThread.Name}\n{Environment.StackTrace}";
        RegisterClasses();
        HelperWindow = CreateHelperWindow();
        fixed (char* name = "TaskbarCreated")
        {
            _taskbarCreatedMessage = User32.RegisterWindowMessage(name);
        }

        fixed (char* name = SurfaceOffsetMessageName)
        {
            SurfaceOffsetMessage = User32.RegisterWindowMessage(name);
        }

        ClipboardFormatIds = new RegisteredFormats(
            RegisterFormat(ClipboardFormats.PngName),
            RegisterFormat(ClipboardFormats.HtmlName),
            RegisterFormat(ClipboardFormats.RtfName));
        _clipboard = new Win32Clipboard(this);
        _metrics = ReadMetrics();
    }

    public string Name => "Win32";

    /// <summary>Whether OLE was initialized on the UI thread (an STA): OLE clipboard, drag and drop, WebView2.</summary>
    public bool OleInitialized { get; }

    internal nint HelperWindow { get; }

    /// <summary>
    ///  The name of the registered message a window of this backend answers with the offset of its client area in its
    ///  surface (MAKELPARAM(left, top) of the form's invisible margin, see <see cref="Win32Window"/>): native children
    ///  placed in surface coordinates (the WebView2 view of System.Windows.Forms.WebView.Windows) subtract it. Windows of
    ///  other hosts (SDL) answer 0.
    /// </summary>
    internal const string SurfaceOffsetMessageName = "WinFormsNT.SurfaceOffset";

    /// <summary>The registered message of <see cref="SurfaceOffsetMessageName"/>.</summary>
    internal uint SurfaceOffsetMessage { get; }

    internal RegisteredFormats ClipboardFormatIds { get; }

    public IPlatformClipboard Clipboard => _clipboard;

    /// <inheritdoc/>
    public IPlatformGeolocation? Geolocation => Win32Geolocation.IsAvailable ? _geolocation ??= new Win32Geolocation() : null;

    private Win32Geolocation? _geolocation;

    public PlatformMetrics Metrics => _metrics;

    /// <summary>The notification area (Shell_NotifyIcon).</summary>
    public IPlatformNotifyIcons? NotifyIcons => _notifyIcons ??= new Win32NotifyIcons(this);

    /// <summary>The accent (colorization) color of the desktop (DwmGetColorizationColor), or <see langword="null"/>.</summary>
    public Color? AccentColor => Win32Theme.AccentColor();

    private readonly Win32SystemPalette _systemPalette = new();

    /// <summary>The title bar colors of Windows 11 (accent color or Mica), see <see cref="Win32SystemPalette"/>.</summary>
    Color? IPlatformSystemPalette.GetSystemColor(string name, bool dark) => _systemPalette.Get(name, dark);

    private NTTextSmoothing? _textSmoothing;

    /// <summary>
    ///  The font smoothing of the desktop (ClearType on, its subpixel order and contrast), read on first use and again
    ///  after WM_SETTINGCHANGE (the ClearType Text Tuner and the "Smooth edges of screen fonts" setting send it).
    /// </summary>
    NTTextSmoothing IPlatformTextSmoothing.TextSmoothing => _textSmoothing ??= ReadTextSmoothing();

    /// <summary>
    ///  The Open and Save dialogs of Windows (comdlg32) and its folder picker (the shell's <c>IFileOpenDialog</c>), owned
    ///  by the owner's window. Both run their own modal loop, which dispatches the thread's messages.
    /// </summary>
    Task<PlatformSystemFileResult?> IPlatformSystemFileDialogs.ShowFileDialogAsync(IPlatformWindow? owner, PlatformSystemFileRequest request)
    {
        nint hwnd = owner is Win32Window window ? window.NativeHandle : 0;
        return Task.FromResult(request.Kind == PlatformSystemDialogKind.Folder ? Win32FileDialogs.ShowFolder(hwnd, request) : Win32FileDialogs.Show(hwnd, request));
    }

    /// <summary>
    ///  user32's <c>MessageBox</c> with the style of <see cref="MessageBox.Show(string)"/> (its MB_ values are the
    ///  WinForms enumerations), owned by the owner's window, or modal for the thread's windows without one. It runs its
    ///  own modal loop, which dispatches the thread's messages.
    /// </summary>
    Task<DialogResult?> IPlatformSystemMessageBox.ShowMessageBoxAsync(IPlatformWindow? owner, PlatformMessageBoxRequest request)
    {
        const uint MB_TASKMODAL = 0x00002000;
        const uint MB_SERVICE_NOTIFICATION = 0x00200000;
        const uint MB_DEFAULT_DESKTOP_ONLY = 0x00020000;

        nint hwnd = owner is Win32Window window ? window.NativeHandle : 0;
        uint style = request.Style;
        if (hwnd == 0 && (style & (MB_SERVICE_NOTIFICATION | MB_DEFAULT_DESKTOP_ONLY)) == 0)
        {
            style |= MB_TASKMODAL;
        }

        int answer;
        fixed (char* text = request.Text)
        fixed (char* caption = request.Caption)
        {
            answer = User32.MessageBox(hwnd, text, caption, style);
        }

        return Task.FromResult<DialogResult?>(answer == 0 ? null : (DialogResult)answer);
    }

    internal static NTTextSmoothing ReadTextSmoothing()
    {
        static int Spi(uint action, int fallback)
        {
            int value = 0;
            return User32.SystemParametersInfo(action, 0, &value, 0) != 0 ? value : fallback;
        }

        bool smoothing = Spi(SPI_GETFONTSMOOTHING, 1) != 0;
        bool clearType = smoothing && Spi(SPI_GETFONTSMOOTHINGTYPE, FE_FONTSMOOTHINGCLEARTYPE) == FE_FONTSMOOTHINGCLEARTYPE;
        TextSubpixelOrder order = Spi(SPI_GETFONTSMOOTHINGORIENTATION, 1) == FE_FONTSMOOTHINGORIENTATIONBGR ? TextSubpixelOrder.Bgr : TextSubpixelOrder.Rgb;
        int contrast = Spi(SPI_GETFONTSMOOTHINGCONTRAST, 1200);
        float gamma = contrast is >= 1000 and <= 2200 ? contrast / 1000f : 1.2f;

        // DirectWrite's enhanced contrast (1 by default) follows the contrast of the ClearType tuner: 1 at 1200.
        float enhanced = smoothing ? gamma / 1.2f : 0f;
        return clearType ? new NTTextSmoothing(true, order, gamma, enhanced) : NTTextSmoothing.Grayscale with { EnhancedContrast = enhanced };
    }

    /// <summary>OLE drag and drop with other applications (when OLE is initialized).</summary>
    public IPlatformDragSource? DragSource => OleInitialized ? this : null;

    /// <summary>The monitors, mapped between physical pixels and logical units.</summary>
    internal Win32Screens Screens => _screens ??= new Win32Screens(EnumerateMonitors());

    // System.Drawing's screen coordinates (GDI's CopyFromScreen) are physical pixels of the virtual screen, the native
    // units of the monitors (NTScreenCoordinates).
    ScreenLayout? IPlatformScreenCoordinates.ScreenCoordinates => Screens.Layout;

    /// <summary>The monitors or their scale changed: enumerate them again when needed.</summary>
    internal void InvalidateLayout() => _screens = null;

    // ---------------------------------------------------------------------------------------------------------
    // Windows
    // ---------------------------------------------------------------------------------------------------------

    public IPlatformWindow CreateWindow(PlatformWindowOptions options, IPlatformWindowSink sink)
    {
        CheckThread();
        return new Win32Window(this, options, sink);
    }

    internal nint CreateNativeWindow(Win32Window window, uint exStyle, uint style, Rectangle bounds, nint owner, string title)
    {
        t_creating = window;
        try
        {
            fixed (char* className = WindowClass)
            fixed (char* text = title)
            {
                nint hwnd = User32.CreateWindowEx(exStyle, className, text, style, bounds.X, bounds.Y, bounds.Width, bounds.Height, owner, 0, _instance, 0);
                if (hwnd != 0)
                {
                    _windows[hwnd] = window;
                }

                return hwnd;
            }
        }
        finally
        {
            t_creating = null;
        }
    }

    internal void Unregister(nint hwnd) => _windows.Remove(hwnd);

    internal Win32Window? FindWindow(nint hwnd) => _windows.TryGetValue(hwnd, out Win32Window? window) ? window : null;

    /// <summary>
    ///  Creates one window of the invisible resize border of <paramref name="owner"/> (<see cref="Win32ResizeBorder"/>):
    ///  owned by it (above it, hidden and destroyed with it, on its virtual desktop), never activated, not in the taskbar
    ///  or Alt+Tab, layered with a constant alpha of 1 (invisible, but it gets the mouse), without DWM animations.
    /// </summary>
    internal nint CreateResizeBorderWindow(Win32ResizeBorder border, nint owner)
    {
        fixed (char* className = ResizeBorderClass)
        {
            nint hwnd = User32.CreateWindowEx(WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, className, null, WS_POPUP, 0, 0, 1, 1, owner, 0, _instance, 0);
            if (hwnd == 0)
            {
                return 0;
            }

            _resizeBorders[hwnd] = border;
            User32.SetLayeredWindowAttributes(hwnd, 0, 1, LWA_ALPHA);
            int on = 1;
            Dwmapi.DwmSetWindowAttribute(hwnd, DWMWA_TRANSITIONS_FORCEDISABLED, &on, sizeof(int));
            Dwmapi.DwmSetWindowAttribute(hwnd, DWMWA_EXCLUDED_FROM_PEEK, &on, sizeof(int));
            return hwnd;
        }
    }

    internal void UnregisterResizeBorderWindow(nint hwnd) => _resizeBorders.Remove(hwnd);

    private void RegisterClasses()
    {
        fixed (char* windowClass = WindowClass)
        fixed (char* helperClass = HelperClass)
        fixed (char* resizeBorderClass = ResizeBorderClass)
        {
            WNDCLASSEXW wc = new()
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                style = CS_DBLCLKS,
                lpfnWndProc = (nint)(delegate* unmanaged[Stdcall]<nint, uint, nint, nint, nint>)&WindowProc,
                hInstance = _instance,
                hCursor = 0, // WM_SETCURSOR sets the cursor
                lpszClassName = (nint)windowClass,
            };

            // The function pointer of an UnmanagedCallersOnly method needs no rooting (no delegate to collect).
            // 0 with ERROR_CLASS_ALREADY_EXISTS (1410) is fine: the class outlives a disposed platform.
            if (User32.RegisterClassEx(&wc) == 0 && Marshal.GetLastPInvokeError() != 1410)
            {
                throw new InvalidOperationException($"RegisterClassEx failed ({Marshal.GetLastPInvokeError()}).");
            }

            wc.style = 0;
            wc.lpfnWndProc = (nint)(delegate* unmanaged[Stdcall]<nint, uint, nint, nint, nint>)&HelperProc;
            wc.lpszClassName = (nint)helperClass;
            if (User32.RegisterClassEx(&wc) == 0 && Marshal.GetLastPInvokeError() != 1410)
            {
                throw new InvalidOperationException($"RegisterClassEx failed ({Marshal.GetLastPInvokeError()}).");
            }

            // CS_DBLCLKS: a double click on the resize border reaches DefWindowProc as one on the window's own border.
            wc.style = CS_DBLCLKS;
            wc.lpfnWndProc = (nint)(delegate* unmanaged[Stdcall]<nint, uint, nint, nint, nint>)&ResizeBorderProc;
            wc.lpszClassName = (nint)resizeBorderClass;
            wc.hCursor = User32.LoadCursor(0, IDC_ARROW);
            if (User32.RegisterClassEx(&wc) == 0 && Marshal.GetLastPInvokeError() != 1410)
            {
                throw new InvalidOperationException($"RegisterClassEx failed ({Marshal.GetLastPInvokeError()}).");
            }
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint ResizeBorderProc(nint hwnd, uint message, nint wParam, nint lParam)
    {
        try
        {
            if (s_current is { } platform && platform._resizeBorders.TryGetValue(hwnd, out Win32ResizeBorder? border))
            {
                return border.WndProc(hwnd, message, wParam, lParam);
            }
        }
        catch (Exception ex)
        {
            t_pendingException ??= ExceptionDispatchInfo.Capture(ex);
        }

        return User32.DefWindowProc(hwnd, message, wParam, lParam);
    }

    /// <summary>
    ///  A hidden top-level window (not a message-only one: those receive no broadcasts) that receives the wake-ups, the
    ///  notification icon callbacks, WM_SETTINGCHANGE (dark mode, metrics), WM_DISPLAYCHANGE and TaskbarCreated, and
    ///  owns the classic clipboard and the tray menus.
    /// </summary>
    private nint CreateHelperWindow()
    {
        fixed (char* className = HelperClass)
        {
            nint hwnd = User32.CreateWindowEx(WS_EX_TOOLWINDOW, className, null, WS_POPUP, 0, 0, 0, 0, 0, 0, _instance, 0);
            if (hwnd == 0)
            {
                throw new InvalidOperationException($"CreateWindowEx failed ({Marshal.GetLastPInvokeError()}).");
            }

            return hwnd;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint WindowProc(nint hwnd, uint message, nint wParam, nint lParam)
    {
        try
        {
            Win32Window? window = s_current?.FindWindow(hwnd);
            if (window is null && t_creating is { } creating)
            {
                // WM_GETMINMAXINFO, WM_NCCREATE, WM_NCCALCSIZE and WM_CREATE arrive before CreateWindowEx returns.
                creating.Attach(hwnd);
                window = creating;
            }

            if (window is not null)
            {
                return window.WndProc(hwnd, message, wParam, lParam);
            }
        }
        catch (Exception ex)
        {
            // Never let an exception unwind through the native frames of the window manager: it is rethrown by
            // ProcessEvents after DispatchMessage returns.
            t_pendingException ??= ExceptionDispatchInfo.Capture(ex);
        }

        return User32.DefWindowProc(hwnd, message, wParam, lParam);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint HelperProc(nint hwnd, uint message, nint wParam, nint lParam)
    {
        try
        {
            if (s_current is { } platform && platform.HelperWindow == hwnd)
            {
                return platform.OnHelperMessage(hwnd, message, wParam, lParam);
            }
        }
        catch (Exception ex)
        {
            t_pendingException ??= ExceptionDispatchInfo.Capture(ex);
        }

        return User32.DefWindowProc(hwnd, message, wParam, lParam);
    }

    private nint OnHelperMessage(nint hwnd, uint message, nint wParam, nint lParam)
    {
        switch (message)
        {
            case WM_WAKEUP:
                Volatile.Write(ref _wakeupPosted, 0);
                return 0;
            case WM_NOTIFYICON:
                _notifyIcons?.OnCallback((uint)(long)wParam, (uint)Win32Mapping.LoWord(lParam));
                return 0;
            case WM_DISPLAYCHANGE:
                _screens = null;
                break;
            case WM_SETTINGCHANGE:
                OnSettingChange(wParam, lParam);
                break;
            case WM_DWMCOLORIZATIONCOLORCHANGED:
                OnSystemPaletteChanged(wallpaper: false);
                break;
            default:
                if (message == _taskbarCreatedMessage && _taskbarCreatedMessage != 0)
                {
                    // Explorer restarted: the icons must be added again.
                    _notifyIcons?.OnTaskbarCreated();
                    return 0;
                }

                break;
        }

        return User32.DefWindowProc(hwnd, message, wParam, lParam);
    }

    /// <summary>The accent color, the accent title bars or the wallpaper changed: the windows11 captions follow.</summary>
    private void OnSystemPaletteChanged(bool wallpaper)
    {
        _systemPalette.Invalidate(wallpaper);
        Defer(NTSystemPalette.OnChanged);
    }

    private void OnSettingChange(nint wParam, nint lParam)
    {
        _screens = null; // SPI_SETWORKAREA: the working areas changed
        _textSmoothing = null; // SPI_SETFONTSMOOTHING*: ClearType on or off, its orientation or contrast
        bool wasDark = _metrics.PrefersDarkMode;
        _metrics = ReadMetrics();
        string? area = lParam != 0 ? new string((char*)lParam) : null;
        if (area == "intl")
        {
            // The regional settings (number, date and time formats): SystemEvents.UserPreferenceChanged (Locale).
            Defer(() => System.Windows.Forms.Platform.PlatformEvents.OnUserPreferenceChanged(Microsoft.Win32.UserPreferenceCategory.Locale));
        }

        if (area == "ImmersiveColorSet" || (uint)(nuint)wParam == SPI_SETDESKWALLPAPER)
        {
            OnSystemPaletteChanged(wallpaper: (uint)(nuint)wParam == SPI_SETDESKWALLPAPER);
        }

        if (area == "ImmersiveColorSet" && wasDark != _metrics.PrefersDarkMode)
        {
            Defer(() =>
            {
                Application.NTOnSystemColorModeChanged();
                foreach (Win32Window window in _windows.Values.ToArray())
                {
                    window.ApplyDarkMode();
                }
            });
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Event loop
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Marks a call made by WinForms-NT into the platform: window notifications are queued while it runs.</summary>
    internal CallScope EnterCall()
    {
        _callDepth++;
        return new CallScope(this);
    }

    internal readonly struct CallScope : IDisposable
    {
        private readonly Win32Platform _platform;

        public CallScope(Win32Platform platform) => _platform = platform;

        public void Dispose() => _platform._callDepth--;
    }

    /// <summary>
    ///  Calls the sink of <paramref name="window"/> now, from the window procedure, or after the current platform call
    ///  when Windows sent the message from inside a call made by WinForms-NT (SetWindowPos, ShowWindow...).
    /// </summary>
    internal void Notify(Win32Window window, Action<IPlatformWindowSink> action)
    {
        if (_callDepth > 0)
        {
            _deferred.Enqueue(() =>
            {
                if (window.Hwnd != 0)
                {
                    action(window.Sink);
                }
            });
            return;
        }

        action(window.Sink);
    }

    /// <summary>Runs an action at the end of the current (or next) <see cref="ProcessEvents"/>.</summary>
    internal void Defer(Action action) => _deferred.Enqueue(action);

    public void ProcessEvents(TimeSpan? timeout)
    {
        CheckThread();
        if (_deferred.Count == 0)
        {
            uint ms = timeout is null ? INFINITE : (uint)Math.Clamp(timeout.Value.TotalMilliseconds, 0, int.MaxValue);
            if (ms != 0)
            {
                // Returns when a message (posted, sent, input, paint, timer) arrives, also one already seen by
                // PeekMessage (MWMO_INPUTAVAILABLE), or when the timeout of the next WinForms-NT timer elapses.
                User32.MsgWaitForMultipleObjectsEx(0, null, ms, QS_ALLINPUT, MWMO_INPUTAVAILABLE);
            }
        }

        // A bounded number of messages per call, so that a flood of posted messages cannot starve the dispatcher.
        MSG msg;
        for (int budget = 1000; budget > 0 && User32.PeekMessage(&msg, 0, 0, 0, PM_REMOVE) != 0; budget--)
        {
            if (msg.message == WM_QUIT)
            {
                continue;
            }

            User32.TranslateMessage(&msg);
            User32.DispatchMessage(&msg);
            RethrowPendingException();
            RunDeferred();
        }

        RunDeferred();
    }

    private void RunDeferred()
    {
        // Only those queued so far: an action may queue more (they run at the next call).
        for (int count = _deferred.Count; count > 0 && _deferred.TryDequeue(out Action? action); count--)
        {
            action();
        }
    }

    private static void RethrowPendingException()
    {
        if (t_pendingException is { } pending)
        {
            t_pendingException = null;
            pending.Throw();
        }
    }

    public void Wakeup()
    {
        if (!_disposed && Interlocked.Exchange(ref _wakeupPosted, 1) == 0 && User32.PostMessage(HelperWindow, WM_WAKEUP, 0, 0) == 0)
        {
            // The queue is full (or the window is gone): let the next call try again.
            Volatile.Write(ref _wakeupPosted, 0);
        }
    }

    private void CheckThread()
    {
        if (Environment.CurrentManagedThreadId != _uiThread)
        {
            throw new InvalidOperationException("The Win32 platform can only be used on the thread that created it.");
        }
    }

    /// <summary>Reports an exception that cannot be thrown (raised in a COM callback).</summary>
    internal static void Report(Exception exception)
    {
        Debug.WriteLine(exception);
        t_pendingException ??= ExceptionDispatchInfo.Capture(exception);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Screens, input state, metrics
    // ---------------------------------------------------------------------------------------------------------

    public IReadOnlyList<PlatformScreen> GetScreens() => Screens.GetScreens();

    private static List<MonitorInfo> EnumerateMonitors()
    {
        List<MonitorInfo> monitors = [];
        GCHandle handle = GCHandle.Alloc(monitors);
        try
        {
            User32.EnumDisplayMonitors(0, null, (nint)(delegate* unmanaged[Stdcall]<nint, nint, RECT*, nint, int>)&OnMonitor, GCHandle.ToIntPtr(handle));
        }
        finally
        {
            handle.Free();
        }

        return monitors;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int OnMonitor(nint monitor, nint hdc, RECT* rect, nint data)
    {
        try
        {
            if (GCHandle.FromIntPtr(data).Target is not List<MonitorInfo> monitors)
            {
                return 0;
            }

            MONITORINFOEXW info = new() { cbSize = (uint)sizeof(MONITORINFOEXW) };
            if (User32.GetMonitorInfo(monitor, &info) == 0)
            {
                return 1;
            }

            uint dpiX = 96;
            uint dpiY = 96;
            if (Shcore.GetDpiForMonitor(monitor, MDT_EFFECTIVE_DPI, &dpiX, &dpiY) < 0)
            {
                dpiX = 96;
            }

            string name = new(info.szDevice);
            monitors.Add(new MonitorInfo(
                string.IsNullOrEmpty(name) ? $"DISPLAY{monitors.Count + 1}" : name,
                info.rcMonitor.ToRectangle(),
                info.rcWork.ToRectangle(),
                Win32Screens.ScaleOf(dpiX),
                (info.dwFlags & MONITORINFOF_PRIMARY) != 0,
                monitor));
            return 1;
        }
        catch
        {
            return 0;
        }
    }

    public Point GetCursorPosition()
    {
        POINT p;
        return User32.GetCursorPos(&p) != 0 ? Screens.ToLogical(new Point(p.x, p.y)) : Point.Empty;
    }

    public MouseButtons GetMouseButtons()
    {
        // The physical state (also for a release outside the windows), with the logical left/right buttons.
        bool swap = User32.GetSystemMetrics(SM_SWAPBUTTON) != 0;
        MouseButtons buttons = MouseButtons.None;
        if (User32.GetAsyncKeyState(swap ? VK_RBUTTON : VK_LBUTTON) < 0)
        {
            buttons |= MouseButtons.Left;
        }

        if (User32.GetAsyncKeyState(swap ? VK_LBUTTON : VK_RBUTTON) < 0)
        {
            buttons |= MouseButtons.Right;
        }

        if (User32.GetAsyncKeyState(VK_MBUTTON) < 0)
        {
            buttons |= MouseButtons.Middle;
        }

        if (User32.GetAsyncKeyState(VK_XBUTTON1) < 0)
        {
            buttons |= MouseButtons.XButton1;
        }

        if (User32.GetAsyncKeyState(VK_XBUTTON2) < 0)
        {
            buttons |= MouseButtons.XButton2;
        }

        return buttons;
    }

    /// <summary>The modifiers of the keyboard state of the thread (in sync with the key messages, like Control.ModifierKeys on Windows).</summary>
    public Keys GetModifierKeys()
        => Win32Mapping.Modifiers(User32.GetKeyState(VK_SHIFT) < 0, User32.GetKeyState(VK_CONTROL) < 0, User32.GetKeyState(VK_MENU) < 0);

    public bool IsKeyLocked(Keys key)
    {
        int vk = key switch
        {
            Keys.CapsLock => VK_CAPITAL,
            Keys.NumLock => VK_NUMLOCK,
            Keys.Scroll => VK_SCROLL,
            Keys.Insert => VK_INSERT,
            _ => 0,
        };

        return vk != 0 && (User32.GetKeyState(vk) & 1) != 0;
    }

    private static PlatformMetrics ReadMetrics()
    {
        static int Spi(uint action, int fallback)
        {
            int value = 0;
            return User32.SystemParametersInfo(action, 0, &value, 0) != 0 ? value : fallback;
        }

        static int Metric(int index) => User32.GetSystemMetricsForDpi(index, 96);

        uint blink = User32.GetCaretBlinkTime();
        return new PlatformMetrics
        {
            DoubleClickTime = (int)User32.GetDoubleClickTime(),
            DoubleClickSize = new Size(Metric(SM_CXDOUBLECLK), Metric(SM_CYDOUBLECLK)),
            DragSize = new Size(Metric(SM_CXDRAG), Metric(SM_CYDRAG)),
            MouseHoverTime = Spi(SPI_GETMOUSEHOVERTIME, 400),
            MouseHoverSize = new Size(Spi(SPI_GETMOUSEHOVERWIDTH, 4), Spi(SPI_GETMOUSEHOVERHEIGHT, 4)),
            CaretBlinkTime = blink == INFINITE ? -1 : (int)blink,
            MouseWheelScrollLines = Spi(SPI_GETWHEELSCROLLLINES, 3),
            MouseWheelScrollChars = Spi(SPI_GETWHEELSCROLLCHARS, 3),
            KeyboardDelay = Spi(SPI_GETKEYBOARDDELAY, 1),
            KeyboardSpeed = Spi(SPI_GETKEYBOARDSPEED, 31),
            SwapMouseButtons = User32.GetSystemMetrics(SM_SWAPBUTTON) != 0,
            PrefersDarkMode = Win32Theme.AppsUseDarkTheme(),
            MouseButtonsCount = Math.Max(0, User32.GetSystemMetrics(SM_CMOUSEBUTTONS)),
            MousePresent = User32.GetSystemMetrics(SM_MOUSEPRESENT) != 0,
            MouseWheelPresent = User32.GetSystemMetrics(SM_MOUSEWHEELPRESENT) != 0,
        };
    }

    // ---------------------------------------------------------------------------------------------------------
    // Shell
    // ---------------------------------------------------------------------------------------------------------

    public void Beep() => User32.MessageBeep(MB_OK);

    /// <summary>Opens a URL or a document with ShellExecuteEx ("open" verb).</summary>
    public bool OpenUri(string target)
    {
        if (string.IsNullOrEmpty(target))
        {
            return false;
        }

        fixed (char* verb = "open")
        fixed (char* file = target)
        {
            SHELLEXECUTEINFOW info = new()
            {
                cbSize = (uint)sizeof(SHELLEXECUTEINFOW),
                fMask = SEE_MASK_NOASYNC,
                lpVerb = (nint)verb,
                lpFile = (nint)file,
                nShow = SW_SHOWNORMAL,
            };

            return Shell32.ShellExecuteEx(&info) != 0;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Drag and drop
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Runs an OLE drag (DoDragDrop) with the content; the windows of the application are drop targets too.</summary>
    public DragDropEffects DoDragDrop(PlatformDataContent data, DragDropEffects allowedEffects, Func<DragDropEffects, bool>? giveFeedback)
    {
        CheckThread();
        if (!OleInitialized)
        {
            return DragDropEffects.None;
        }

        nint dataObject = ComObjects.GetInterfacePointer<IComDataObject>(new Win32DataObject(data, ClipboardFormatIds));
        nint dropSource = ComObjects.GetInterfacePointer<IComDropSource>(new Win32DropSource(giveFeedback));
        try
        {
            // OLE captures the mouse itself.
            User32.ReleaseCapture();
            uint effect = 0;
            int hr = Ole32.DoDragDrop(dataObject, dropSource, (uint)allowedEffects & 0x80000007u, &effect);
            RethrowPendingException();
            return hr == DRAGDROP_S_DROP ? (DragDropEffects)effect & allowedEffects : DragDropEffects.None;
        }
        finally
        {
            OleDataObjectReader.Release(dropSource);
            OleDataObjectReader.Release(dataObject);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Media
    // ---------------------------------------------------------------------------------------------------------

    private MediaFoundationMediaPlayback? _media;

    /// <summary>
    ///  Audio and video through Media Foundation's Media Engine in frame-server mode (docs/MEDIA.md): hand-written COM
    ///  vtables on a worker thread per player, NativeAOT-safe.
    /// </summary>
    public IPlatformMediaPlayback? MediaPlayback => _media ??= new MediaFoundationMediaPlayback();

    private Win32SystemMediaControls? _mediaControls;

    /// <summary>The system media controls: SystemMediaTransportControls of the player's window (docs/MEDIA.md).</summary>
    public IPlatformSystemMediaControls? SystemMediaControls => _mediaControls ??= new Win32SystemMediaControls();

    private ThreadFrameClock? _frameClock;

    /// <summary>
    ///  The frame clock of animations: a thread paced by DwmFlush (one call per DWM composition, the display refresh),
    ///  or sleeping 16 ms when DWM does not answer (Remote Desktop without composition).
    /// </summary>
    public IPlatformFrameClock? FrameClock => _frameClock ??= new ThreadFrameClock(Win32FrameTiming.WaitForVerticalBlank);

    /// <summary>
    ///  Reduce motion: "Animation effects" off in Settings (Accessibility, Visual effects), that is
    ///  SPI_GETCLIENTAREAANIMATION false.
    /// </summary>
    public bool PrefersReducedMotion => Win32FrameTiming.ReducedMotion();

    // ---------------------------------------------------------------------------------------------------------
    // Web views
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Creates the WebView2 view of a <see cref="WebBrowser"/> in the window's HWND, with System.Windows.Forms.WebView.Windows
    ///  when it is deployed with the application (loaded by reflection, like the SDL backend does). WebView2 delivers
    ///  its callbacks as window messages of the UI thread, which <see cref="ProcessEvents"/> dispatches. A layered
    ///  window cannot show native children: the host window switches to BitBlt presenting with a window region.
    ///  WINFORMSNT_WEBVIEW=None (NativeUI.WebView) disables web views.
    /// </summary>
    public IPlatformWebView? CreateWebView(IPlatformWindow host)
    {
        if (host is not Win32Window window || window.Hwnd == 0 || NativeUI.WebViewIs("None"))
        {
            return null;
        }

        const string typeName = "System.Windows.Forms.Platform.Edge.WebView2Host, System.Windows.Forms.WebView.Windows";
        Type? factory;
        try
        {
            factory = Type.GetType(typeName, throwOnError: false);
        }
        catch (Exception ex) when (ex is IOException or BadImageFormatException)
        {
            Console.Error.WriteLine($"WinForms-NT: cannot load the web engine host {typeName}: {ex.Message}");
            return null;
        }

        if (factory?.GetMethod("Create") is not { } create)
        {
            return null;
        }

        window.UseRegionInsteadOfLayered();
        try
        {
            return create.Invoke(null, [host, window.Hwnd, (Action)Wakeup]) as IPlatformWebView;
        }
        catch (Reflection.TargetInvocationException ex)
        {
            Console.Error.WriteLine($"WinForms-NT: the web engine host failed: {ex.InnerException}");
            return null;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Captures (smoke tests, diagnostics)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  A screenshot of a logical rectangle of the screen (BitBlt from the screen with CAPTUREBLT, so that layered
    ///  windows are included), or <see langword="null"/>. Not affected by other applications' windows only if they do
    ///  not cover the area.
    /// </summary>
    public Bitmap? CaptureScreen(Rectangle bounds)
    {
        CheckThread();
        Rectangle physical = Screens.ToPhysical(bounds);
        return physical.Width <= 0 || physical.Height <= 0 ? null : Capture(physical.Size, (hdc, _) =>
        {
            nint screen = User32.GetDC(0);
            try
            {
                return Gdi32.BitBlt(hdc, 0, 0, physical.Width, physical.Height, screen, physical.X, physical.Y, SRCCOPY | CAPTUREBLT) != 0;
            }
            finally
            {
                User32.ReleaseDC(0, screen);
            }
        });
    }

    /// <summary>A picture of one window as the compositor has it (PrintWindow with PW_RENDERFULLCONTENT), or <see langword="null"/>.</summary>
    public Bitmap? CaptureWindow(IPlatformWindow window)
    {
        CheckThread();
        if (window is not Win32Window w || w.Hwnd == 0)
        {
            return null;
        }

        RECT rect;
        User32.GetWindowRect(w.Hwnd, &rect);
        return Capture(new Size(rect.Width, rect.Height), (hdc, _) => User32.PrintWindow(w.Hwnd, hdc, PW_RENDERFULLCONTENT) != 0);
    }

    /// <summary>The pixels the window presented last (its DIB section), or <see langword="null"/>.</summary>
    public Bitmap? CaptureSurface(IPlatformWindow window) => (window as Win32Window)?.CaptureContent();

    /// <summary>
    ///  The pixels the window <paramref name="nativeHandle"/> (an HWND of this platform, see
    ///  <see cref="NativeWindowHandles.GetNativeWindowHandle"/>) presented last, or <see langword="null"/>.
    /// </summary>
    public Bitmap? CaptureSurface(nint nativeHandle)
    {
        CheckThread();
        return FindWindow(nativeHandle)?.CaptureContent();
    }

    /// <summary>A picture of the window <paramref name="nativeHandle"/> (PrintWindow), or <see langword="null"/>.</summary>
    public Bitmap? CaptureWindow(nint nativeHandle) => FindWindow(nativeHandle) is { } window ? CaptureWindow(window) : null;

    private static Bitmap? Capture(Size size, Func<nint, Size, bool> draw)
    {
        if (size.Width <= 0 || size.Height <= 0)
        {
            return null;
        }

        nint dc = Gdi32.CreateCompatibleDC(0);
        BITMAPINFOHEADER header = new()
        {
            biSize = (uint)sizeof(BITMAPINFOHEADER),
            biWidth = size.Width,
            biHeight = -size.Height,
            biPlanes = 1,
            biBitCount = 32,
            biCompression = BI_RGB,
        };

        void* bits;
        nint dib = Gdi32.CreateDIBSection(dc, &header, DIB_RGB_COLORS, &bits, 0, 0);
        if (dib == 0)
        {
            Gdi32.DeleteDC(dc);
            return null;
        }

        nint old = Gdi32.SelectObject(dc, dib);
        try
        {
            if (!draw(dc, size))
            {
                return null;
            }

            Gdi32.GdiFlush();
            int count = size.Width * size.Height;
            byte[] pixels = new byte[count * 4];
            uint* source = (uint*)bits;
            fixed (byte* p = pixels)
            {
                uint* target = (uint*)p;
                for (int i = 0; i < count; i++)
                {
                    target[i] = source[i] | 0xFF000000u;
                }
            }

            return ClipboardFormats.CreateBitmap(size.Width, size.Height, pixels);
        }
        finally
        {
            Gdi32.SelectObject(dc, old);
            Gdi32.DeleteObject(dib);
            Gdi32.DeleteDC(dc);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Lifetime
    // ---------------------------------------------------------------------------------------------------------

    private static ushort RegisterFormat(string name)
    {
        fixed (char* n = name)
        {
            return (ushort)User32.RegisterClipboardFormat(n);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            _frameClock?.Dispose();
            foreach (Win32Window window in _windows.Values.ToArray())
            {
                window.Dispose();
            }

            _notifyIcons?.Dispose();
            _clipboard.Flush();
            Win32Icons.Dispose();
            User32.DestroyWindow(HelperWindow);
            if (OleInitialized)
            {
                Ole32.OleUninitialize();
            }
        }
        finally
        {
            // Even when a step above failed: another platform can be created (one per process).
            if (ReferenceEquals(s_current, this))
            {
                s_current = null;
            }
        }
    }
}

/// <summary>The pure parts of the Win32 animation support (frame pacing, reduce motion), unit-tested on every platform.</summary>
internal static unsafe class Win32FrameTiming
{
    internal const uint SPI_GETCLIENTAREAANIMATION = 0x1042;

    /// <summary>Waits for the next DWM composition; <see langword="false"/> when DWM cannot be waited for.</summary>
    internal static bool WaitForVerticalBlank()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        return Dwmapi.DwmFlush() == 0;
    }

    /// <summary>Whether client area animations are off (SPI_GETCLIENTAREAANIMATION); <see langword="false"/> when it cannot be read.</summary>
    internal static bool ReducedMotion()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        int enabled = 1;
        return User32.SystemParametersInfo(SPI_GETCLIENTAREAANIMATION, 0, &enabled, 0) != 0 && IsReduced(enabled);
    }

    /// <summary>The value of SPI_GETCLIENTAREAANIMATION (a BOOL) means reduced motion when it is 0.</summary>
    internal static bool IsReduced(int clientAreaAnimation) => clientAreaAnimation == 0;
}
