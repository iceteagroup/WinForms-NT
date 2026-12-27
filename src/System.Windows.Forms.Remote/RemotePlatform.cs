// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Drawing;

[assembly: System.Windows.Forms.Platform.WinFormsPlatform(typeof(System.Windows.Forms.Platform.Remote.RemotePlatform))]

namespace System.Windows.Forms.Platform.Remote;

/// <summary>
///  The remote backend (docs/REMOTE.md): the application runs here, on a server, and a web browser shows it. Each
///  top-level surface is a canvas in the page (client/winforms-nt.js); the page's calls go over a WebSocket
///  (<see cref="RemoteInterop"/>, <see cref="RemoteHost"/>), its DOM input comes back as events delivered by
///  <see cref="ProcessEvents"/>, and the pixels go as frames (<see cref="RemoteFrames"/>). The loop blocks like on a
///  desktop, so modal dialogs work unchanged. Selected by WINFORMS_NT_PLATFORM=remote (winforms-nt serve sets it) or
///  Application.SetPlatform(new RemotePlatform()); never chosen by default.
/// </summary>
public sealed partial class RemotePlatform : IPlatform, IPlatformFrameClock
{
    private const int Slot = 8;
    private const int YieldInterval = 30;
    private long _lastYield = Environment.TickCount64;

    private readonly Dictionary<int, RemoteWindow> _windows = [];
    private readonly List<RemoteWindow> _zOrder = [];
    private readonly Queue<Action> _posted = new();
    private readonly List<Action<TimeSpan>> _frameCallbacks = [];
    private readonly RemoteClipboard _clipboard = new();
    private readonly Dictionary<int, RemoteWebView> _webViews = [];
    private readonly Dictionary<int, Action<string[]?>> _pickRequests = [];
    private readonly List<PendingDownload> _downloads = [];
    private RemoteDevice? _device;
    private int _nextRequest = 1;
    private PlatformMetrics _metrics;
    private int _nextId = 1;
    private Size _viewport;
    private float _scale;
    private bool _touch;
    private bool _reducedMotion;
    private bool _pageFocused = true;
    private RemoteWindow? _active;
    private RemoteWindow? _mouseWindow;
    private MouseButtons _buttons;

    // The window pressed and where it was at the press: until the release, the page measures its points from there
    // (winforms-nt.js, local), however far the window moved meanwhile and whether the page shows that move yet or not.
    private RemoteWindow? _pressWindow;
    private Point _pressOrigin;
    private Keys _modifiers;
    private Point _cursor;

    public RemotePlatform()
    {

        // A finger dragged past the end of the content pulls it, as in the browsers of phones (RemotePlatform.Touch.cs
        // ends the pull when the finger is lifted and stops a fling at the end).
        NTOverscroll.Supported = true;
        // The page is a browser on the other side of a socket; the first client's screen is the application's screen.
        if (RemoteInterop.Remote is null)
        {
            RemoteHost remote = RemoteServer.Start();
            RemoteInterop.Remote = remote;
            Forms.Remote.ApplyLocale(remote);
            remote.Reconnected = () => Post(() =>
            {
                foreach (RemoteWebView view in _webViews.Values.ToList())
                {
                    view.OnReconnected();
                }
            });
            remote.Abandoned = () =>
            {
                // Nobody came back (a closed tab, a lost connection): the application ends, as when its user closes it,
                // and is ended if it does not.
                Post(Application.Exit);
                _ = Task.Delay(TimeSpan.FromSeconds(30)).ContinueWith(_ => Environment.Exit(0), TaskScheduler.Default);
            };
            AppDomain.CurrentDomain.ProcessExit += (_, _) =>
            {
                remote.Shutdown(Forms.Remote.EndPageText);
                RemoveUploads();
            };
        }

        _clipboard.ReadSystemText = () => RemoteInterop.Remote?.ReadClipboard(RemoteHost.ClipboardReadTimeout);
        double[] info = RemoteInterop.ScreenInfo();
        _viewport = new Size((int)info[0], (int)info[1]);
        _scale = (float)info[2];
        _reducedMotion = info[4] != 0;
        _touch = info[5] != 0;
        _metrics = CreateMetrics(info[3] != 0);
    }

    public string Name => "Remote";

    /// <summary>What the page shows when the application has ended (<see cref="Forms.Remote.EndPageText"/>).</summary>
    public static string ExitMessage
    {
        get => Forms.Remote.EndPageText;
        set => Forms.Remote.EndPageText = value;
    }

    private static readonly bool s_trace = Environment.GetEnvironmentVariable("WINFORMS_NT_REMOTE_TRACE") == "1";

    /// <summary>Gets whether WINFORMS_NT_REMOTE_TRACE=1 (callers test it before they format a line).</summary>
    internal static bool TraceEnabled => s_trace;

    /// <summary>Writes a line to the standard error when WINFORMS_NT_REMOTE_TRACE=1.</summary>
    internal static void Trace(string text)
    {
        if (s_trace)
        {
            Console.Error.WriteLine("WINFORMS-NT-REMOTE " + text);
        }
    }

    private static readonly bool s_stats = Environment.GetEnvironmentVariable("WINFORMS_NT_REMOTE_STATS") == "1";
    private static readonly long s_statsStart = System.Diagnostics.Stopwatch.GetTimestamp();

    /// <summary>Gets whether WINFORMS_NT_REMOTE_STATS=1: a line per input, present and frame, with times and sizes (docs/REMOTE.md, "Measuring").</summary>
    internal static bool StatsEnabled => s_stats;

    /// <summary>Milliseconds since the start, for the stats lines.</summary>
    internal static double StatsNow => System.Diagnostics.Stopwatch.GetElapsedTime(s_statsStart).TotalMilliseconds;

    /// <summary>Writes a stats line ("WINFORMS-NT-STATS t=... text") to the standard error.</summary>
    internal static void Stats(string text)
    {
        if (s_stats)
        {
            Console.Error.WriteLine(FormattableString.Invariant($"WINFORMS-NT-STATS t={StatsNow:F1} {text}"));
        }
    }

    /// <summary>
    ///  On a touch-first device (the page's primary pointer is coarse: phones, tablets) scrollable controls draw the thin
    ///  indicators that appear while scrolling, as on Android and iOS; with a mouse or trackpad, classic scroll bars.
    ///  <see cref="Forms.Remote.TouchUserInterface"/> forces one or the other; <see cref="Application.ScrollBarMode"/>
    ///  overrides both.
    /// </summary>
    public bool PrefersOverlayScrollBars => Forms.Remote.TouchUserInterface ?? _touch;

    /// <summary>The loop runs on an ordinary thread of the server: it blocks in nested loops, as on a desktop.</summary>
    public bool CanBlock => true;


    /// <summary>
    ///  The main form of the application is the page: it fills it, without its frame (docs/REMOTE.md), unless
    ///  <see cref="Forms.Remote.MainFormIsPage"/> (read when the platform is created) is false.
    /// </summary>
    public bool MainFormIsSurface { get; } = Forms.Remote.MainFormIsPage;

    /// <summary>Dialogs and other windows open centered on the page and fit in it.</summary>
    public bool KeepsWindowsOnScreen => true;

    /// <summary>The window that is the page, if any.</summary>
    internal RemoteWindow? Surface => _zOrder.FirstOrDefault(w => w.IsApplicationSurface);

    internal void OnSurfaceChanged(RemoteWindow window)
    {
        Restack();
        if (!window.IsApplicationSurface && Surface is null && _active is { } active)
        {
            RemoteInterop.SetTitle(active.Title);
        }
    }

    /// <summary>The viewport of the page (the screen of the application), in CSS pixels.</summary>
    public Size Viewport => _viewport;

    internal float Scale => _scale;

    internal IReadOnlyList<RemoteWindow> ZOrder => _zOrder;

    private PlatformMetrics CreateMetrics(bool dark) => new()
    {
        PrefersDarkMode = dark,
        MousePresent = !(Forms.Remote.TouchUserInterface ?? _touch),
        ComputerName = "browser",
        UserName = "user",
        UserDomainName = "browser",
    };

    public IPlatformWindow CreateWindow(PlatformWindowOptions options, IPlatformWindowSink sink)
    {
        RemoteWindow window = new(this, _nextId++, options, sink);
        _windows.Add(window.Id, window);
        _zOrder.Add(window);
        Restack();
        return window;
    }

    internal void Remove(RemoteWindow window)
    {
        _windows.Remove(window.Id);
        if (_pressWindow == window)
        {
            _pressWindow = null;
        }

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

        if (_dragWindow == window)
        {
            _dragWindow = null;
        }
    }

    /// <summary>Queues work to run in <see cref="ProcessEvents"/>, like an event of the system.</summary>
    internal void Post(Action action)
    {
        _posted.Enqueue(action);
        RemoteInterop.Wakeup();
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
                RemoteInterop.Wait(milliseconds);
                _lastYield = Environment.TickCount64;
            }
            else if (Environment.TickCount64 - _lastYield > YieldInterval)
            {
                // Application.DoEvents in a loop never waits: give the browser a turn now and then, or nothing else
                // runs (timers of the runtime and the thread pool, network, iframes loading, rendering).
                RemoteInterop.Wait(-2);
                _lastYield = Environment.TickCount64;
            }
        }

        while (_posted.TryDequeue(out Action? action))
        {
            action();
        }

        double[] events = RemoteInterop.TakeEvents();
        if (events.Length == 0)
        {
            return;
        }

        string[] texts = RemoteInterop.TakeTexts();
        for (int i = 0; i < events.Length; i += Slot)
        {
            if (TraceEnabled)
            {
                Trace($"event {events[i]} {events[i + 1]} {events[i + 2]} {events[i + 3]} {events[i + 4]} {events[i + 5]}");
            }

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

    /// <summary>A point of the page in a window, measured from where the window is now (see <see cref="_pressWindow"/>).</summary>
    private PointF At(RemoteWindow window, double x, double y)
        => window == _pressWindow
            ? new PointF((float)(x + _pressOrigin.X - window.Bounds.X), (float)(y + _pressOrigin.Y - window.Bounds.Y))
            : new PointF((float)x, (float)y);

    /// <summary>
    ///  The highest sequence number of the input events applied so far (the page stamps its moves, wheel and frame
    ///  events in their last slot): sent with the scroll regions, so the page knows which of its local scrolls the
    ///  server's pixels already show (docs/REMOTE.md, "Local scrolling").
    /// </summary>
    internal long AppliedInput { get; private set; }

    /// <summary>
    ///  The fingers lifted so far (touch up events applied): the page tells what the server decided about the text input
    ///  before it saw a tap from what it decided after (winforms-nt.js, setTextInput).
    /// </summary>
    internal int TouchUps { get; private set; }

    // The pointer slot of the page's mouse events: 0 a mouse, 1 a finger, 2 a pen.
    private static PointerSource Source(double pointer) => pointer == 1 ? PointerSource.Touch : pointer == 2 ? PointerSource.Pen : PointerSource.Mouse;

    private void Dispatch(ReadOnlySpan<double> e, string[] texts)
    {
        int type = (int)e[0];
        if (type is 1 or 4 or 6 or 10 or 24 or 29 && e.Length > 7 && e[7] > AppliedInput)
        {
            AppliedInput = (long)e[7];
        }

        if (type == 2 && Find(e[1]) is { } press)
        {
            _pressWindow = press;
            _pressOrigin = press.Bounds.Location;
        }

        switch (type)
        {
            case 1: // move: id, x, y, buttons, pointer (0 mouse, 1 finger, 2 pen), time
                NTPointerInput.Report(Source(e[5]));
                if (e[5] == 1)
                {
                    if (Find(e[1]) is { } touched)
                    {
                        OnTouchMove(touched, At(touched, e[2], e[3]), e[6]);
                    }
                }
                else if (Find(e[1]) is { } moved)
                {
                    _buttons = ToButtons((int)e[4]);
                    moved.OnPointerMove(At(moved, e[2], e[3]));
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
                    TouchUps++;
                    if (Find(e[1]) is { } touched)
                    {
                        OnTouchUp(touched, At(touched, e[2], e[3]), e[6], e[7] != 0);
                    }
                }
                else if (Find(e[1]) is { } released)
                {
                    MouseButtons button = ToButton((int)e[4]);
                    _buttons &= ~button;
                    released.OnPointerUp(At(released, e[2], e[3]), button);
                }

                _pressWindow = null;

                break;
            case 4: // wheel: id, x, y, dx, dy
                NTPointerInput.Report(PointerSource.Mouse);
                if (Find(e[1]) is { } wheeled)
                {
                    StopFling();
                    wheeled.OnWheel(At(wheeled, e[2], e[3]), e[4], e[5]);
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
                RunFrameCallbacks();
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
            case 15: // drop: id, x, y, first file, file count, text index (-1: none), key state
                OnDrop(Find(e[1]), new PointF((float)e[2], (float)e[3]), (int)e[4], (int)e[5], (int)e[6] >= 0 ? texts[(int)e[6]] : null, (int)e[7]);
                break;
            case 22: // drag: kind (0 over, 2 left the page), id (0: no window), x, y, key state, kinds (1 files, 2 text), allowed effects
                OnDrag((int)e[1], Find(e[2]), new PointF((float)e[3], (float)e[4]), (int)e[5], (int)e[6], (DragDropEffects)(int)e[7]);
                break;
            case 24: // fling step (the page's fling after a lift): id, dx, dy
                OnFlingStep((int)e[1], (float)e[2], (float)e[3]);
                break;
            case 26: // another finger than the primary one: kind (0 down, 1 move, 2 up), id, x, y, pointer id, time
                NTPointerInput.Report(PointerSource.Touch);
                if (Find(e[2]) is { } fingered)
                {
                    OnOtherFinger(fingered, (int)e[1], (int)e[5], At(fingered, e[3], e[4]), e[6]);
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
            case 19: // web view: id, kind, text index, extra text index, ok
                if (_webViews.TryGetValue((int)e[1], out RemoteWebView? view))
                {
                    view.OnEvent((int)e[2], texts[(int)e[3]], texts[(int)e[4]], (int)e[5]);
                }

                break;
        }
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Drag and drop from the user's computer
    // -----------------------------------------------------------------------------------------------------------------

    private RemoteWindow? _dragWindow;
    private PlatformDataContent? _dragContent;
    private DragDropEffects _dragAllowed = DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link;

    /// <summary>
    ///  Files or text dragged over a window of the page (kind 0) or out of the page (2). The window under the pointer
    ///  gets the drag (its control: DragEnter, DragOver, DragLeave when the pointer moves to another window), with the
    ///  formats only: a page cannot read what is dragged before the drop, so the data is pending
    ///  (<see cref="PlatformDataContent.IsPending"/>: an empty file list, as WinForms-NT's Android and iOS backends
    ///  give it), and <c>GetDataPresent(DataFormats.FileDrop)</c> is true. The page gets the effect the control chose:
    ///  the browser's drop cursor.
    /// </summary>
    private void OnDrag(int kind, RemoteWindow? window, PointF location, int keyState, int kinds, DragDropEffects allowed)
    {
        RemoteWindow? target = kind == 0 ? window : null;
        if (_dragWindow is { } previous && previous != target)
        {
            _dragWindow = null;
            if (_windows.ContainsKey(previous.Id))
            {
                previous.OnDragLeave();
            }
        }

        if (target is null)
        {
            if (kind == 0)
            {
                RemoteInterop.SetDropEffect("none");
            }
            else
            {
                _dragContent = null;
            }

            return;
        }

        _dragWindow = target;
        _dragAllowed = allowed == DragDropEffects.None ? DragDropEffects.Copy : allowed;
        _dragContent ??= new PlatformDataContent
        {
            IsPending = true,
            Files = (kinds & 1) != 0 ? [] : null,
            Text = (kinds & 2) != 0 ? string.Empty : null,
        };
        RemoteInterop.SetDropEffect(EffectName(target.OnDragOver(location, _dragContent, keyState, _dragAllowed)));
    }

    /// <summary>Files (uploaded now into the session's folder) or text dropped on a window of the page.</summary>
    private void OnDrop(RemoteWindow? target, PointF location, int first, int count, string? text, int keyState)
    {
        string[] files = count > 0 ? ReceiveFiles(first, count) ?? [] : [];
        bool dragged = _dragWindow == target;
        if (_dragWindow is { } previous && !dragged && _windows.ContainsKey(previous.Id))
        {
            previous.OnDragLeave();
        }

        _dragWindow = null;
        _dragContent = null;
        if (target is null)
        {
            return;
        }

        if (files.Length == 0 && string.IsNullOrEmpty(text))
        {
            if (dragged)
            {
                target.OnDragLeave();
            }

            return;
        }

        target.OnDrop(location, files, string.IsNullOrEmpty(text) ? null : text, keyState, _dragAllowed);
    }

    private static string EffectName(DragDropEffects effect) =>
        (effect & DragDropEffects.Copy) != 0 ? "copy"
        : (effect & DragDropEffects.Move) != 0 ? "move"
        : (effect & DragDropEffects.Link) != 0 ? "link"
        : "none";

    private RemoteWindow? Find(double id) => _windows.TryGetValue((int)id, out RemoteWindow? window) ? window : null;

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

    internal void ForgetMouseWindow(RemoteWindow window)
    {
        if (_mouseWindow == window)
        {
            _mouseWindow = null;
        }
    }

    internal void SetMouseWindow(RemoteWindow window)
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
    private RemoteWindow? KeyTarget()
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

    /// <summary>Why the files the page sent are refused (too large, or <see cref="Forms.Remote.Uploading"/>), or null.</summary>
    internal static string? RefuseUpload(int first, int count)
    {
        long total = 0;
        for (int i = 0; i < count; i++)
        {
            total += RemoteInterop.FileSize(first + i);
        }

        if (total > RemoteInterop.MaxUpload)
        {
            return RemoteUpload.TooLarge(RemoteInterop.MaxUpload);
        }

        string[] names = new string[count];
        long[] sizes = new long[count];
        for (int i = 0; i < count; i++)
        {
            names[i] = Path.GetFileName(RemoteInterop.FileName(first + i));
            sizes[i] = RemoteInterop.FileSize(first + i);
        }

        return Forms.Remote.AllowUpload(names, sizes) ? null : RemoteUpload.Refused;
    }

    /// <summary>Where the files the page sends (dropped, picked) are written: one folder per process, removed at its end.</summary>
    private static readonly string UploadRoot = Path.Combine(Path.GetTempPath(), $"winforms-nt-remote-{Environment.ProcessId}");

    private int _uploads;

    private static void RemoveUploads()
    {
        try
        {
            if (Directory.Exists(UploadRoot))
            {
                Directory.Delete(UploadRoot, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    ///  Writes the files the page sent (picked or dropped: the index of the first, how many) into a new folder of the
    ///  session and returns their paths; null when they are refused (larger together than the upload limit): the page
    ///  says so, and the dialog is cancelled or nothing is dropped.
    /// </summary>
    private string[]? ReceiveFiles(int first, int count)
    {
        if (RefuseUpload(first, count) is { } refusal)
        {
            RemoteInterop.FilesDone();
            RemoteInterop.Notice(refusal);
            return null;
        }

        // The files go to a folder of this session on the server, which only its user can open and which goes when the
        // application ends: the controls get ordinary paths.
        string folder = Path.Combine(UploadRoot, (++_uploads).ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(folder);
        }
        else
        {
            Directory.CreateDirectory(UploadRoot, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        string[] paths = new string[count];
        for (int i = 0; i < count; i++)
        {
            string name = Path.GetFileName(RemoteInterop.FileName(first + i));
            if (string.IsNullOrEmpty(name))
            {
                name = $"file{i + 1}";
            }

            paths[i] = Path.Combine(folder, name);
            File.WriteAllBytes(paths[i], RemoteInterop.FileData(first + i));
        }

        RemoteInterop.FilesDone();
        return paths;
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Activation and z-order
    // -----------------------------------------------------------------------------------------------------------------

    internal RemoteWindow? Active => _active;

    internal void Activate(RemoteWindow window)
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

        RemoteWindow? previous = _active;
        _active = window;
        previous?.Sink.OnActivated(false);
        if (_active == window)
        {
            window.Sink.OnActivated(true);
            if (Surface is null && (window.Kind == PlatformWindowKind.Normal || window.Owner is null))
            {
                RemoteInterop.SetTitle(window.Title);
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

    internal void OnHidden(RemoteWindow window)
    {
        if (_active == window)
        {
            _active = null;
            window.Sink.OnActivated(false);
            ActivateTopWindow(window);
        }
    }

    private void ActivateTopWindow(RemoteWindow? except)
    {
        // The owner of the window that went away first (a dialog returning to its form), else the topmost form.
        if (except?.Owner is RemoteWindow owner && owner.Visible && owner.CanActivate && _windows.ContainsKey(owner.Id))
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

    internal void Raise(RemoteWindow window)
    {
        _zOrder.Remove(window);
        _zOrder.Add(window);

        // Owned windows stay above their owner.
        foreach (RemoteWindow owned in _zOrder.Where(w => IsOwnedBy(w, window)).ToList())
        {
            _zOrder.Remove(owned);
            _zOrder.Add(owned);
        }

        Restack();
    }

    private static bool IsOwnedBy(RemoteWindow window, RemoteWindow owner)
    {
        for (RemoteWindow? o = window.Owner as RemoteWindow; o is not null; o = o.Owner as RemoteWindow)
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
        List<RemoteWindow> ordered = [.. _zOrder.Select((w, i) => (w, i)).OrderBy(t => t.w.Layer).ThenBy(t => t.i).Select(t => t.w)];
        _zOrder.Clear();
        _zOrder.AddRange(ordered);
        RemoteInterop.SetZOrder([.. _zOrder.Select(w => w.Id)]);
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
            // The user may have copied something there: a paste reads the browser's clipboard again.
            _clipboard.MarkStale();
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
        foreach (RemoteWindow window in _zOrder.ToList())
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
        foreach (RemoteWindow window in _zOrder.ToList())
        {
            window.OnScaleChanged(scale);
        }
    }

    public IReadOnlyList<PlatformScreen> GetScreens()
    {
        Rectangle bounds = new(Point.Empty, _viewport);
        return [new PlatformScreen("Remote", bounds, bounds, true, 32, _scale)];
    }

    public Point GetCursorPosition() => _cursor;

    public MouseButtons GetMouseButtons() => _buttons;

    public Keys GetModifierKeys() => _modifiers;

    public bool IsKeyLocked(Keys key) => false;

    public IPlatformClipboard Clipboard => _clipboard;

    public PlatformMetrics Metrics => _metrics;

    public bool PrefersReducedMotion => _reducedMotion;

    public void Beep() => RemoteInterop.Beep();

    public void Wakeup() => RemoteInterop.Wakeup();

    public IPlatformWebView? CreateWebView(IPlatformWindow host) => host is RemoteWindow window ? new RemoteWebView(this, window) : null;

    internal void AddWebView(RemoteWebView view) => _webViews[view.Id] = view;

    internal void RemoveWebView(RemoteWebView view) => _webViews.Remove(view.Id);

    /// <summary>Media is decoded by the server's own media backend (MediaPlayback null: the default of the system).</summary>
    public IPlatformMediaPlayback? MediaPlayback => null;

    public IPlatformDevice? Device => _device ??= new RemoteDevice(this);

    /// <summary>The page (<see cref="Forms.Browser"/>).</summary>
    public IPlatformBrowser? Browser => _browser ??= new RemoteBrowser();

    private RemoteBrowser? _browser;

    /// <summary>Shows the browser's file chooser; <paramref name="done"/> gets the files copied in memory, or null.</summary>
    internal void PickFiles(string accept, bool multiple, Action<string[]?> done)
    {
        int id = _nextRequest++;
        _pickRequests[id] = done;
        RemoteInterop.PickFiles(id, accept, multiple);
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
    ///  loop needs a pass now and then while there are some.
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
                Forms.Remote.SendDownload(System.IO.Path.GetFileName(d.Path), File.ReadAllBytes(d.Path), d.ContentType);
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

    /// <summary>Opens the link in a new tab of the browser (unless <see cref="Forms.Remote.OpeningUri"/> refuses it); never on the server.</summary>
    public bool OpenUri(string target)
    {
        Forms.Remote.OpenUri(target);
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
        RemoteInterop.RequestFrame();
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
