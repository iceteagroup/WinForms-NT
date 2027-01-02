// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Drawing;

// The backend's entry point: NTPlatform finds it by this attribute (docs/ARCHITECTURE.md, "Choosing the platform").
[assembly: System.Windows.Forms.Platform.WinFormsPlatform(typeof(System.Windows.Forms.Platform.Browser.BrowserPlatform))]

namespace System.Windows.Forms.Platform.Browser;

/// <summary>
///  The WebAssembly backend: WinForms-NT in a web page (docs/WASM.md). Each top-level surface is a canvas in a desktop
///  element that fills the page (winforms-nt.js); DOM input is queued in JavaScript and delivered here by
///  <see cref="ProcessEvents"/>, which suspends the WebAssembly stack (JavaScript Promise Integration) when there is
///  nothing to do, so modal loops block the managed code without blocking the browser.
/// </summary>
public sealed partial class BrowserPlatform : IPlatform, IPlatformFrameClock
{
    private const int Slot = 8;
    private const int YieldInterval = 30;
    private long _lastYield = Environment.TickCount64;

    private readonly Dictionary<int, BrowserWindow> _windows = [];
    private readonly List<BrowserWindow> _zOrder = [];
    private readonly Queue<Action> _posted = new();
    private readonly List<Action<TimeSpan>> _frameCallbacks = [];
    private readonly BrowserClipboard _clipboard = new();
    private readonly Dictionary<int, BrowserWebView> _webViews = [];
    private readonly Dictionary<int, Action<string[]?>> _pickRequests = [];
    private readonly Dictionary<int, BrowserMediaPlayer> _mediaPlayers = [];
    private BrowserMediaPlayback? _mediaPlayback;
    private readonly List<PendingDownload> _downloads = [];
    private BrowserDevice? _device;
    private int _nextRequest = 1;
    private PlatformMetrics _metrics;
    private int _nextId = 1;
    private Size _viewport;
    private float _scale;
    private bool _touch;
    private bool _reducedMotion;
    private bool _pageFocused = true;
    private BrowserWindow? _active;
    private BrowserWindow? _mouseWindow;
    private MouseButtons _buttons;
    private Keys _modifiers;
    private Point _cursor;

    /// <summary>Starts the platform of the page (BrowserApplication does, and sets it).</summary>
    /// <exception cref="PlatformNotSupportedException">Not in WebAssembly in a web page.</exception>
    public BrowserPlatform()
    {
        if (!OperatingSystem.IsBrowser())
        {
            throw new PlatformNotSupportedException("WinForms-NT: the browser platform runs in WebAssembly, in a web page.");
        }

        // A finger dragged past the end of the content pulls it, as in the browsers of phones (BrowserPlatform.Touch.cs
        // ends the pull when the finger is lifted and stops a fling at the end).
        NTOverscroll.Supported = true;

        double[] info = BrowserInterop.ScreenInfo();
        _viewport = new Size((int)info[0], (int)info[1]);
        _scale = (float)info[2];
        _reducedMotion = info[4] != 0;
        _touch = info[5] != 0;
        PrefersReducedTransparency = info.Length > 6 && info[6] != 0;
        _metrics = CreateMetrics(info[3] != 0);
    }

    public string Name => "Browser";

    /// <summary>
    ///  On a touch-first device (the page's primary pointer is coarse: phones, tablets) scrollable controls draw the thin
    ///  indicators that appear while scrolling, as on Android and iOS; with a mouse or trackpad, classic scroll bars.
    ///  <see cref="Application.ScrollBarMode"/> overrides it.
    /// </summary>
    public bool PrefersOverlayScrollBars => _touch;

    /// <summary>
    ///  Whether the managed code can block in a nested message loop: only with JavaScript Promise Integration
    ///  (<see cref="BlockingMode"/> "jspi"). Without it the events of the page drive the loop
    ///  (<see cref="BrowserApplication"/>), the blocking methods throw and the application uses the asynchronous ones
    ///  (<see cref="Application.CanBlock"/>, docs/WASM.md).
    /// </summary>
    public bool CanBlock => !_queryingUnload && (_canBlock ??= BlockingMode == "jspi");

    private bool? _canBlock;
    private bool _queryingUnload;

    /// <summary>
    ///  Whether the main form of the application is the page (<see cref="BrowserApplication.MainFormMode"/>
    ///  <see cref="BrowserMainFormMode.Page"/>, the default): docs/WASM.md, "The main form is the page".
    /// </summary>
    public bool MainFormIsSurface => BrowserApplication.MainFormMode == BrowserMainFormMode.Page;

    /// <summary>Dialogs and other windows open centered on the page and fit in it (docs/WASM.md, dialogs).</summary>
    public bool KeepsWindowsOnScreen => true;

    /// <summary>The window that is the page, if any.</summary>
    internal BrowserWindow? Surface => _zOrder.FirstOrDefault(w => w.IsApplicationSurface);

    internal void OnSurfaceChanged(BrowserWindow window)
    {
        Restack();
        if (!window.IsApplicationSurface && Surface is null && _active is { } active)
        {
            BrowserInterop.SetTitle(active.Title);
        }
    }

    /// <summary>
    ///  The user is leaving the page (the tab is closed or reloaded, a navigation): asks the main form, in page mode,
    ///  through its FormClosing event (<see cref="CloseReason.UserClosing"/>), and returns whether a handler canceled:
    ///  the browser then shows its own prompt. Runs inside the page's beforeunload event, where nothing can wait: a
    ///  handler that shows a blocking dialog there (MessageBox.Show: "Save the changes?") gets
    ///  <see cref="PlatformNotSupportedException"/>, which counts as a cancel.
    /// </summary>
    internal bool QueryUnload()
    {
        if (Application.NTSurfaceForm is not { IsDisposed: false, IsHandleCreated: true } form)
        {
            return false;
        }

        _queryingUnload = true;
        try
        {
            return form.NTQuerySurfaceClosing();
        }
        catch (PlatformNotSupportedException)
        {
            return true;
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            Console.Error.WriteLine($"WinForms-NT: FormClosing failed while leaving the page: {ex}");
            return false;
        }
        finally
        {
            _queryingUnload = false;
        }
    }

    /// <summary>How the loop waits: "jspi" (the WebAssembly stack is suspended) or "none" (cannot block).</summary>
    public static string BlockingMode => BrowserInterop.BlockingMode();

    /// <summary>The viewport of the page (the screen of the application), in CSS pixels.</summary>
    public Size Viewport => _viewport;

    internal float Scale => _scale;

    internal IReadOnlyList<BrowserWindow> ZOrder => _zOrder;

    private PlatformMetrics CreateMetrics(bool dark) => new()
    {
        PrefersDarkMode = dark,
        MousePresent = !_touch,
        ComputerName = "browser",
        UserName = "user",
        UserDomainName = "browser",
    };

    public IPlatformWindow CreateWindow(PlatformWindowOptions options, IPlatformWindowSink sink)
    {
        BrowserWindow window = new(this, _nextId++, options, sink);
        _windows.Add(window.Id, window);
        _zOrder.Add(window);
        Restack();
        return window;
    }

    internal void Remove(BrowserWindow window)
    {
        _windows.Remove(window.Id);
        _zOrder.Remove(window);
        if (_active == window)
        {
            _active = null;
            ActivateTopWindow(window);
        }

        if (_mouseWindow == window)
        {
            _mouseWindow = null;
        }
    }

    /// <summary>Queues work to run in <see cref="ProcessEvents"/>, like an event of the system.</summary>
    internal void Post(Action action)
    {
        _posted.Enqueue(action);
        BrowserInterop.Wakeup();
    }

    public void ProcessEvents(TimeSpan? timeout)
    {
        if (_downloads.Count > 0)
        {
            CheckDownloads();
            if (_downloads.Count > 0 && (timeout is null || timeout.Value > TimeSpan.FromMilliseconds(250)))
            {
                timeout = TimeSpan.FromMilliseconds(250);
            }
        }

        if (_posted.Count == 0)
        {
            int milliseconds = timeout is null ? -1 : (int)Math.Min(int.MaxValue, Math.Ceiling(timeout.Value.TotalMilliseconds));
            if (milliseconds != 0)
            {
                BrowserInterop.Wait(milliseconds);
                _lastYield = Environment.TickCount64;
            }
            else if (Environment.TickCount64 - _lastYield > YieldInterval)
            {
                // Application.DoEvents in a loop never waits: give the browser a turn now and then, or nothing else
                // runs (timers of the runtime and the thread pool, network, iframes loading, rendering).
                BrowserInterop.Wait(-2);
                _lastYield = Environment.TickCount64;
            }
        }

        while (_posted.TryDequeue(out Action? action))
        {
            action();
        }

        double[] events = BrowserInterop.TakeEvents();
        if (events.Length == 0)
        {
            return;
        }

        string[] texts = BrowserInterop.TakeTexts();
        for (int i = 0; i < events.Length; i += Slot)
        {
            // Consecutive moves over the same window: only the last one counts (they arrive in bursts while painting).
            if ((int)events[i] == 1 && i + Slot < events.Length && (int)events[i + Slot] == 1 && events[i + Slot + 1] == events[i + 1] && events[i + Slot + 4] == events[i + 4])
            {
                continue;
            }

            try
            {
                Dispatch(events.AsSpan(i, Slot), texts);
            }
            catch (Exception ex) when (!ex.IsCriticalException())
            {
                Application.OnThreadException(ex);
            }
        }
    }

    // The pointer slot of the page's mouse events: 0 a mouse, 1 a finger, 2 a pen.
    private static PointerSource Source(double pointer) => pointer == 1 ? PointerSource.Touch : pointer == 2 ? PointerSource.Pen : PointerSource.Mouse;

    private void Dispatch(ReadOnlySpan<double> e, string[] texts)
    {
        int type = (int)e[0];
        switch (type)
        {
            case 1: // move: id, x, y, buttons, pointer (0 mouse, 1 finger, 2 pen), time
                NTPointerInput.Report(Source(e[5]));
                if (e[5] == 1)
                {
                    if (Find(e[1]) is { } touched)
                    {
                        OnTouchMove(touched, new PointF((float)e[2], (float)e[3]), e[6]);
                    }
                }
                else if (Find(e[1]) is { } moved)
                {
                    _buttons = ToButtons((int)e[4]);
                    moved.OnPointerMove(new PointF((float)e[2], (float)e[3]));
                    SetMouseWindow(moved);
                }

                break;
            case 2: // down: id, x, y, button, clicks, pointer, time
                NTPointerInput.Report(Source(e[6]));
                if (e[6] == 1 && (int)e[4] == 0)
                {
                    if (Find(e[1]) is { } touched)
                    {
                        OnTouchDown(touched, new PointF((float)e[2], (float)e[3]), (int)e[5], e[7]);
                    }
                }
                else if (Find(e[1]) is { } pressed)
                {
                    StopFling();
                    MouseButtons button = ToButton((int)e[4]);
                    _buttons |= button;
                    SetMouseWindow(pressed);
                    pressed.OnPointerDown(new PointF((float)e[2], (float)e[3]), button, (int)e[5]);
                }

                break;
            case 3: // up: id, x, y, button, pointer, time, cancelled
                NTPointerInput.Report(Source(e[5]));
                if (e[5] == 1)
                {
                    if (Find(e[1]) is { } touched)
                    {
                        OnTouchUp(touched, new PointF((float)e[2], (float)e[3]), e[6], e[7] != 0);
                    }
                }
                else if (Find(e[1]) is { } released)
                {
                    MouseButtons button = ToButton((int)e[4]);
                    _buttons &= ~button;
                    released.OnPointerUp(new PointF((float)e[2], (float)e[3]), button);
                }

                break;
            case 4: // wheel: id, x, y, dx, dy
                NTPointerInput.Report(PointerSource.Mouse);
                if (Find(e[1]) is { } wheeled)
                {
                    StopFling();
                    wheeled.OnWheel(new PointF((float)e[2], (float)e[3]), e[4], e[5]);
                }

                break;
            case 5: // leave: id
                if (Find(e[1]) is { } left && _mouseWindow == left)
                {
                    _mouseWindow = null;
                    if (!left.Captured)
                    {
                        left.Sink.OnMouseLeave();
                    }
                }

                break;
            case 6: // key down: keys, repeat
            {
                Keys keys = (Keys)(int)e[1];
                _modifiers = keys & Keys.Modifiers;
                KeyTarget()?.Sink.OnKeyDown(keys, e[2] != 0);
                break;
            }

            case 7: // key up: keys
            {
                Keys keys = (Keys)(int)e[1];
                Keys code = keys & Keys.KeyCode;
                _modifiers = (keys & Keys.Modifiers) & ~(code == Keys.ShiftKey ? Keys.Shift : code == Keys.ControlKey ? Keys.Control : code == Keys.Menu ? Keys.Alt : Keys.None);
                KeyTarget()?.Sink.OnKeyUp(keys);
                break;
            }

            case 8: // text: text index
                KeyTarget()?.Sink.OnTextInput(texts[(int)e[1]]);
                break;
            case 9: // composition: text index, cursor
                KeyTarget()?.Sink.OnTextComposition(texts[(int)e[1]], (int)e[2], 0);
                break;
            case 27: // text field edit (TextSelection on a phone or tablet): text index, start, end
                (KeyTarget()?.Sink as IPlatformTextMirrorSink)?.OnTextMirrorEdit((int)e[2], (int)e[3], texts[(int)e[1]]);
                break;
            case 28: // text field selection: anchor, caret
                (KeyTarget()?.Sink as IPlatformTextMirrorSink)?.OnTextMirrorSelect((int)e[1], (int)e[2]);
                break;
            case 29: // text field scroll: x, y
                (KeyTarget()?.Sink as IPlatformTextMirrorSink)?.OnTextMirrorScroll((int)e[1], (int)e[2]);
                break;
            case 10: // frame: time
                StepFling(e[1]);
                RunFrameCallbacks();
                break;
            case 26: // another finger than the primary one: kind (0 down, 1 move, 2 up), id, x, y, pointer id, time
                NTPointerInput.Report(PointerSource.Touch);
                if (Find(e[2]) is { } fingered)
                {
                    OnOtherFinger(fingered, (int)e[1], (int)e[5], new PointF((float)e[3], (float)e[4]), e[6]);
                }

                break;
            case 30: // accessibility: kind (0 turned on or off, 1 activate, 2 focus), on or window id, node id
                BrowserAccessibility.OnEvent(this, (int)e[1], (int)e[2], (int)e[3]);
                break;
            case 11: // resize: width, height
                OnViewportChanged(new Size((int)e[1], (int)e[2]));
                break;
            case 12: // scale: devicePixelRatio
                OnScaleChanged((float)e[1]);
                break;
            case 13: // clipboard: text index
                _clipboard.OnSystemText(texts[(int)e[1]]);
                break;
            case 14: // page focus: focused
                OnPageFocus(e[1] != 0);
                break;
            case 15: // files: id, x, y, first, count
                if (Find(e[1]) is { } target)
                {
                    target.OnFilesDropped(new PointF((float)e[2], (float)e[3]), ReceiveFiles((int)e[4], (int)e[5]));
                }

                break;
            case 16: // color scheme: dark
                _metrics = CreateMetrics(e[1] != 0);
                Application.NTOnSystemColorModeChanged();
                break;
            case 17: // press on the desktop (outside every window)
                Deactivate();
                break;
            case 20: // files picked: request, first, count (-1: cancelled)
                if (_pickRequests.Remove((int)e[1], out Action<string[]?>? picked))
                {
                    picked((int)e[3] < 0 ? null : ReceiveFiles((int)e[2], (int)e[3]));
                }

                break;
            case 21: // media: id, kind, text index, width, height
                if (_mediaPlayers.TryGetValue((int)e[1], out BrowserMediaPlayer? player))
                {
                    player.OnEvent((int)e[2], texts[(int)e[3]], e[4], e[5]);
                }

                break;
            case 19: // web view: id, kind, text index, extra text index, ok
                if (_webViews.TryGetValue((int)e[1], out BrowserWebView? view))
                {
                    view.OnEvent((int)e[2], texts[(int)e[3]], texts[(int)e[4]], e[5] != 0);
                }

                break;
        }
    }

    private BrowserWindow? Find(double id) => _windows.TryGetValue((int)id, out BrowserWindow? window) ? window : null;

    private static MouseButtons ToButton(int button) => button switch
    {
        0 => MouseButtons.Left,
        1 => MouseButtons.Middle,
        2 => MouseButtons.Right,
        3 => MouseButtons.XButton1,
        4 => MouseButtons.XButton2,
        _ => MouseButtons.None,
    };

    private static MouseButtons ToButtons(int buttons)
        => ((buttons & 1) != 0 ? MouseButtons.Left : 0) | ((buttons & 2) != 0 ? MouseButtons.Right : 0) | ((buttons & 4) != 0 ? MouseButtons.Middle : 0)
        | ((buttons & 8) != 0 ? MouseButtons.XButton1 : 0) | ((buttons & 16) != 0 ? MouseButtons.XButton2 : 0);

    internal void ForgetMouseWindow(BrowserWindow window)
    {
        if (_mouseWindow == window)
        {
            _mouseWindow = null;
        }
    }

    internal void SetMouseWindow(BrowserWindow window)
    {
        if (_mouseWindow != window)
        {
            if (_mouseWindow is { } previous && !previous.Captured && _windows.ContainsKey(previous.Id))
            {
                previous.Sink.OnMouseLeave();
            }

            _mouseWindow = window;
        }
    }

    internal void SetCursorPosition(Point screen) => _cursor = screen;

    /// <summary>The window that gets the keys: the active one, else the topmost visible form.</summary>
    private BrowserWindow? KeyTarget()
    {
        if (_active is { Visible: true })
        {
            return _active;
        }

        for (int i = _zOrder.Count - 1; i >= 0; i--)
        {
            if (_zOrder[i] is { Visible: true, CanActivate: true } window)
            {
                return window;
            }
        }

        return null;
    }

    private string[] ReceiveFiles(int first, int count)
    {
        // The files go to the virtual file system of the runtime (memory): the controls get ordinary paths.
        string folder = Path.Combine(Path.GetTempPath(), "winforms-nt-drop", Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        string[] paths = new string[count];
        for (int i = 0; i < count; i++)
        {
            string name = Path.GetFileName(BrowserInterop.FileName(first + i));
            if (string.IsNullOrEmpty(name))
            {
                name = $"file{i + 1}";
            }

            paths[i] = Path.Combine(folder, name);
            File.WriteAllBytes(paths[i], BrowserInterop.FileData(first + i));
        }

        BrowserInterop.FilesDone();
        return paths;
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Activation and z-order
    // -----------------------------------------------------------------------------------------------------------------

    internal BrowserWindow? Active => _active;

    internal void Activate(BrowserWindow window)
    {
        if (!window.CanActivate)
        {
            return;
        }

        Raise(window);
        if (_active == window)
        {
            return;
        }

        BrowserWindow? previous = _active;
        _active = window;
        previous?.Sink.OnActivated(false);
        if (_active == window)
        {
            window.Sink.OnActivated(true);
            if (Surface is null && (window.Kind == PlatformWindowKind.Normal || window.Owner is null))
            {
                BrowserInterop.SetTitle(window.Title);
            }
        }
    }

    internal void Deactivate()
    {
        if (_active is { } active)
        {
            _active = null;
            active.Sink.OnActivated(false);
        }
    }

    internal void OnHidden(BrowserWindow window)
    {
        if (_active == window)
        {
            _active = null;
            window.Sink.OnActivated(false);
            ActivateTopWindow(window);
        }
    }

    private void ActivateTopWindow(BrowserWindow? except)
    {
        // The owner of the window that went away first (a dialog returning to its form), else the topmost form.
        if (except?.Owner is BrowserWindow owner && owner.Visible && owner.CanActivate && _windows.ContainsKey(owner.Id))
        {
            Activate(owner);
            return;
        }

        for (int i = _zOrder.Count - 1; i >= 0; i--)
        {
            if (_zOrder[i] is { Visible: true, CanActivate: true } window && window != except)
            {
                Activate(window);
                return;
            }
        }
    }

    internal void Raise(BrowserWindow window)
    {
        _zOrder.Remove(window);
        _zOrder.Add(window);

        // Owned windows stay above their owner.
        foreach (BrowserWindow owned in _zOrder.Where(w => IsOwnedBy(w, window)).ToList())
        {
            _zOrder.Remove(owned);
            _zOrder.Add(owned);
        }

        Restack();
    }

    private static bool IsOwnedBy(BrowserWindow window, BrowserWindow owner)
    {
        for (BrowserWindow? o = window.Owner as BrowserWindow; o is not null; o = o.Owner as BrowserWindow)
        {
            if (o == owner)
            {
                return true;
            }
        }

        return false;
    }

    internal void Restack()
    {
        // Layers: forms, topmost forms, popups, tooltips (stable within a layer).
        List<BrowserWindow> ordered = [.. _zOrder.Select((w, i) => (w, i)).OrderBy(t => t.w.Layer).ThenBy(t => t.i).Select(t => t.w)];
        _zOrder.Clear();
        _zOrder.AddRange(ordered);
        BrowserInterop.SetZOrder([.. _zOrder.Select(w => w.Id)]);
    }

    private void OnPageFocus(bool focused)
    {
        if (_pageFocused == focused)
        {
            return;
        }

        _pageFocused = focused;
        if (!focused)
        {
            // Another tab or application: the popups close as when another application is activated.
            Deactivate();
        }
        else
        {
            ActivateTopWindow(null);
        }
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Screen, scale
    // -----------------------------------------------------------------------------------------------------------------

    private void OnViewportChanged(Size viewport)
    {
        if (viewport == _viewport)
        {
            return;
        }

        _viewport = viewport;
        foreach (BrowserWindow window in _zOrder.ToList())
        {
            window.OnViewportChanged();
        }

        // Dialogs and other windows stay inside the page (a phone rotated, a narrower browser window).
        Form.NTFitWindowsToScreen();
    }

    private void OnScaleChanged(float scale)
    {
        if (Math.Abs(scale - _scale) < 0.001f)
        {
            return;
        }

        _scale = scale;
        foreach (BrowserWindow window in _zOrder.ToList())
        {
            window.OnScaleChanged(scale);
        }
    }

    public IReadOnlyList<PlatformScreen> GetScreens()
    {
        Rectangle bounds = new(Point.Empty, _viewport);
        return [new PlatformScreen("Browser", bounds, bounds, true, 32, _scale)];
    }

    public Point GetCursorPosition() => _cursor;

    public MouseButtons GetMouseButtons() => _buttons;

    public Keys GetModifierKeys() => _modifiers;

    public bool IsKeyLocked(Keys key) => false;

    public IPlatformClipboard Clipboard => _clipboard;

    public PlatformMetrics Metrics => _metrics;

    public bool PrefersReducedMotion => _reducedMotion;

    /// <summary>The page's prefers-reduced-transparency media query (read when the application starts).</summary>
    public bool PrefersReducedTransparency { get; }

    public void Beep() => BrowserInterop.Beep();

    public void Wakeup() => BrowserInterop.Wakeup();

    public IPlatformWebView? CreateWebView(IPlatformWindow host) => host is BrowserWindow window ? new BrowserWebView(this, window) : null;

    internal void AddWebView(BrowserWebView view) => _webViews[view.Id] = view;

    internal void RemoveWebView(BrowserWebView view) => _webViews.Remove(view.Id);

    public IPlatformMediaPlayback? MediaPlayback => _mediaPlayback ??= new BrowserMediaPlayback(this);

    internal void AddMediaPlayer(BrowserMediaPlayer player) => _mediaPlayers[player.Id] = player;

    internal void RemoveMediaPlayer(BrowserMediaPlayer player) => _mediaPlayers.Remove(player.Id);

    public IPlatformDevice? Device => _device ??= new BrowserDevice(this);

    /// <summary>The page the application runs in (<see cref="Forms.Browser"/>).</summary>
    public IPlatformBrowser? Browser => _page ??= new BrowserPage();

    private BrowserPage? _page;

    /// <summary>Shows the browser's file chooser; <paramref name="done"/> gets the files copied in memory, or null.</summary>
    internal void PickFiles(string accept, bool multiple, Action<string[]?> done)
    {
        int id = _nextRequest++;
        _pickRequests[id] = done;
        BrowserInterop.PickFiles(id, accept, multiple);
    }

    private sealed class PendingDownload
    {
        public required string Path { get; init; }

        public required string ContentType { get; init; }

        public long Length { get; set; } = -1;

        public long Deadline { get; init; }
    }

    /// <summary>Downloads <paramref name="path"/> once it has been written (its length unchanged between two loop turns).</summary>
    internal void DownloadWhenWritten(string path, string contentType)
        => _downloads.Add(new PendingDownload { Path = path, ContentType = contentType, Deadline = Environment.TickCount64 + 120_000 });

    /// <summary>
    ///  Files being written for a download (SaveFileDialog): they are checked in <see cref="ProcessEvents"/>, so the
    ///  loop needs a pass now and then while there are some (without JSPI the page schedules it, see
    ///  <see cref="BrowserApplication"/>).
    /// </summary>
    internal bool HasPendingDownloads => _downloads.Count > 0;

    private void CheckDownloads()
    {
        for (int i = _downloads.Count - 1; i >= 0; i--)
        {
            PendingDownload d = _downloads[i];
            long length = File.Exists(d.Path) ? new FileInfo(d.Path).Length : -1;
            if (length >= 0 && length == d.Length)
            {
                _downloads.RemoveAt(i);
                BrowserInterop.Download(System.IO.Path.GetFileName(d.Path), File.ReadAllBytes(d.Path), d.ContentType);
            }
            else if (Environment.TickCount64 > d.Deadline)
            {
                _downloads.RemoveAt(i);
            }
            else
            {
                d.Length = length;
            }
        }
    }

    public bool OpenUri(string target)
    {
        BrowserInterop.OpenUri(target);
        return true;
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Frame clock (requestAnimationFrame)
    // -----------------------------------------------------------------------------------------------------------------

    public IPlatformFrameClock? FrameClock => this;

    TimeSpan IPlatformFrameClock.Now => Stopwatch.GetElapsedTime(0);

    void IPlatformFrameClock.RequestFrame(Action<TimeSpan> callback)
    {
        _frameCallbacks.Add(callback);
        BrowserInterop.RequestFrame();
    }

    private void RunFrameCallbacks()
    {
        if (_frameCallbacks.Count == 0)
        {
            return;
        }

        Action<TimeSpan>[] callbacks = [.. _frameCallbacks];
        _frameCallbacks.Clear();
        TimeSpan now = Stopwatch.GetElapsedTime(0);
        foreach (Action<TimeSpan> callback in callbacks)
        {
            callback(now);
        }
    }

    public void Dispose()
    {
    }
}
