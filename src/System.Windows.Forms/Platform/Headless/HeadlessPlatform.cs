// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;

namespace System.Windows.Forms.Platform.Headless;

/// <summary>
///  A platform with no screen: windows live in memory, presented frames are kept as bitmaps and input is injected
///  through <see cref="HeadlessWindow"/>. Used by tests, CI and server-side rendering.
/// </summary>
public sealed class HeadlessPlatform : IPlatform, IPlatformSystemPalette, IPlatformTextSmoothing, IPlatformPrimarySelection, IPlatformScreenCoordinates
{
    private readonly object _lock = new();
    private readonly Queue<Action> _events = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly List<HeadlessWindow> _windows = [];

    public HeadlessPlatform(Size? screenSize = null)
    {
        Size size = screenSize ?? new Size(1920, 1080);
        Screens = [new PlatformScreen("HEADLESS1", new Rectangle(Point.Empty, size), new Rectangle(0, 0, size.Width, size.Height - 40), true)];
    }

    public string Name => "Headless";

    /// <summary>
    ///  Whether the main form is the surface of the application (<see cref="IPlatform.MainFormIsSurface"/>, the page
    ///  mode of the browser backend): its window then covers <see cref="SurfaceBounds"/>. Set it before the message
    ///  loop starts.
    /// </summary>
    public bool MainFormIsSurface { get; set; }

    /// <summary>
    ///  Whether windows are kept on the screen (<see cref="IPlatform.KeepsWindowsOnScreen"/>, the browser backend):
    ///  dialogs open centered and fitted to the primary screen's working area, and are fitted again by
    ///  <see cref="ResizeSurface"/>.
    /// </summary>
    public bool KeepsWindowsOnScreen { get; set; }

    /// <summary>The surface of the application with <see cref="MainFormIsSurface"/>: the primary screen.</summary>
    public Rectangle SurfaceBounds => Screens[0].Bounds;

    /// <summary>
    ///  Changes the size of the primary screen (the page of a browser was resized): the window that is the
    ///  application's surface follows and reports its new bounds.
    /// </summary>
    public void ResizeSurface(Size size)
    {
        PlatformScreen screen = Screens[0];
        Screens = [screen with { Bounds = new Rectangle(screen.Bounds.Location, size), WorkingArea = new Rectangle(screen.Bounds.Location, size) }, .. Screens.Skip(1)];
        foreach (HeadlessWindow window in Windows)
        {
            if (window.IsApplicationSurface)
            {
                window.FitSurface(notify: true);
            }
        }

        Form.NTFitWindowsToScreen();
    }

    /// <summary>
    ///  System colors the platform reports to themes (<c>"system:Name, fallback"</c>, <see cref="NTSystemPalette"/>);
    ///  empty by default (the theme fallbacks). Tests set them, then call <see cref="NTSystemPalette.OnChanged"/>.
    /// </summary>
    internal Dictionary<string, Color> SystemPalette { get; } = [];

    Color? IPlatformSystemPalette.GetSystemColor(string name, bool dark)
        => SystemPalette.TryGetValue(name + (dark ? ".Dark" : string.Empty), out Color color) || SystemPalette.TryGetValue(name, out color) ? color : null;

    public IReadOnlyList<PlatformScreen> Screens { get; set; }

    /// <summary>The windows currently alive, in creation order.</summary>
    public IReadOnlyList<HeadlessWindow> Windows
    {
        get
        {
            lock (_lock)
            {
                return [.. _windows];
            }
        }
    }

    public Point CursorPosition { get; set; }

    public MouseButtons MouseButtons { get; set; }

    public Keys ModifierKeys { get; set; }

    public HashSet<Keys> LockedKeys { get; } = [];

    public IPlatformClipboard Clipboard { get; } = new InProcessClipboard();

    public PlatformMetrics Metrics { get; set; } = new();

    /// <summary>
    ///  Whether the platform reports reduce motion (<see cref="IPlatform.PrefersReducedMotion"/>). <see langword="true"/>
    ///  by default on the headless platform: animations jump to their end, so that screenshots and tests that do not
    ///  test animations see the final state. Animation tests set it to <see langword="false"/> with an
    ///  <see cref="AnimationClock"/>.
    /// </summary>
    public bool PrefersReducedMotion { get; set; } = true;

    /// <summary>Whether the platform reports less transparency (<see cref="IPlatform.PrefersReducedTransparency"/>).</summary>
    public bool PrefersReducedTransparency { get; set; }

    /// <summary>
    ///  A manual frame clock for deterministic animation tests (<see cref="HeadlessFrameClock.Advance"/>), or
    ///  <see langword="null"/> (the default): animations then tick with the dispatcher timer.
    /// </summary>
    public HeadlessFrameClock? AnimationClock { get; set; }

    IPlatformFrameClock? IPlatform.FrameClock => AnimationClock;

    /// <summary>
    ///  Whether the platform asks for overlay scroll bars (<see cref="IPlatform.PrefersOverlayScrollBars"/>), to test the
    ///  mobile behavior of <see cref="ScrollBarMode.Auto"/>. Set it before creating windows.
    /// </summary>
    public bool PrefersOverlayScrollBars { get; set; }

    /// <summary>
    ///  The <see cref="IPlatformWindow.Scale"/> of new windows (surface pixels per logical unit), to test HiDPI
    ///  rendering: at 2, a 100x100 form presents a 200x200 surface. <see cref="HeadlessWindow.SetScale"/> changes the
    ///  scale of an existing window.
    /// </summary>
    public float WindowScale { get; set; } = 1f;

    /// <summary>
    ///  Whether the windows compose the scroll layer as a GPU compositor would (<see cref="IPlatformLayerComposition"/>;
    ///  <see cref="HeadlessWindow.ComposedFrame"/> shows the result). Off by default: the surface is presented as usual.
    /// </summary>
    public bool LayerComposition { get; set; }

    /// <summary>The notification area (<see cref="IPlatform.NotifyIcons"/>): none by default; tests install a fake one.</summary>
    public IPlatformNotifyIcons? NotifyIcons { get; set; }

    /// <summary>
    ///  The native device features (<see cref="IPlatform.Device"/>): none by default (desktop behavior); tests install
    ///  a <see cref="HeadlessDevice"/> with scriptable fakes.
    /// </summary>
    public IPlatformDevice? Device { get; set; }

    /// <summary>
    ///  The audio and video playback (<see cref="IPlatform.MediaPlayback"/>): a <see cref="HeadlessMediaPlayback"/> by
    ///  default (deterministic synthetic media, docs/MEDIA.md); tests may set another one or <see langword="null"/>.
    /// </summary>
    public IPlatformMediaPlayback? MediaPlayback { get; set; } = new HeadlessMediaPlayback();

    /// <summary>
    ///  The system media controls (<see cref="IPlatform.SystemMediaControls"/>): a recorder of the sessions and their
    ///  states that sends commands as the system would (docs/MEDIA.md); tests may set another one or <see langword="null"/>.
    /// </summary>
    public IPlatformSystemMediaControls? SystemMediaControls { get; set; } = new HeadlessSystemMediaControls();

    /// <summary>
    ///  The window's picture-in-picture mode (<see cref="IPlatform.PictureInPicture"/>): none by default, so that
    ///  <see cref="MediaPlayerView"/> uses its mini form; tests may set one (the Android behavior).
    /// </summary>
    public IPlatformPictureInPicture? PictureInPicture { get; set; }

    /// <summary>
    ///  Whether the platform has a web engine: <see langword="true"/> (the default) creates a <see cref="HeadlessWebView"/>
    ///  for each <see cref="WebBrowser"/>; <see langword="false"/> behaves like a platform without engine.
    /// </summary>
    public bool WebViewSupported { get; set; } = true;

    /// <summary>
    ///  The monitors whose native units System.Drawing's screen coordinates are (tests of <see cref="NTScreenCoordinates"/>);
    ///  <see langword="null"/> (the default): the same as the logical ones.
    /// </summary>
    public ScreenLayout? ScreenCoordinates { get; set; }

    /// <summary>Raised when a web view is created, to configure it (pages, script functions...).</summary>
    public event Action<HeadlessWebView>? WebViewCreated;

    private readonly List<HeadlessWebView> _webViews = [];

    /// <summary>The web views currently alive, in creation order.</summary>
    public IReadOnlyList<HeadlessWebView> WebViews => [.. _webViews];

    /// <summary>
    ///  Creates the web views in place of <see cref="HeadlessWebView"/> when set (tests of other kinds of engines, such as
    ///  offscreen ones); <see langword="null"/> (the default) creates headless views.
    /// </summary>
    public Func<IPlatformWindow, IPlatformWebView?>? WebViewFactory { get; set; }

    public IPlatformWebView? CreateWebView(IPlatformWindow host)
    {
        if (!WebViewSupported)
        {
            return null;
        }

        if (WebViewFactory is { } factory)
        {
            return factory(host);
        }

        HeadlessWebView view = new(this, host);
        _webViews.Add(view);
        WebViewCreated?.Invoke(view);
        return view;
    }

    internal void RemoveWebView(HeadlessWebView view) => _webViews.Remove(view);

    /// <summary>Restores the web view settings (tests).</summary>
    public void ResetWebViews()
    {
        WebViewSupported = true;
        WebViewCreated = null;
        WebViewFactory = null;
    }

    public IPlatformWindow CreateWindow(PlatformWindowOptions options, IPlatformWindowSink sink)
    {
        HeadlessWindow window = new(this, options, sink);
        lock (_lock)
        {
            _windows.Add(window);
        }

        return window;
    }

    internal void Remove(HeadlessWindow window)
    {
        lock (_lock)
        {
            _windows.Remove(window);
        }
    }

    /// <summary>Queues an action to run inside <see cref="ProcessEvents"/>, as if it were an OS event.</summary>
    public void Post(Action platformEvent)
    {
        lock (_lock)
        {
            _events.Enqueue(platformEvent);
        }

        _wake.Set();
    }

    public void ProcessEvents(TimeSpan? timeout)
    {
        bool any;
        lock (_lock)
        {
            any = _events.Count > 0;
        }

        if (!any)
        {
            _wake.WaitOne(timeout ?? Timeout.InfiniteTimeSpan);
        }

        while (true)
        {
            Action? next;
            lock (_lock)
            {
                if (!_events.TryDequeue(out next))
                {
                    break;
                }
            }

            next();
        }
    }

    public void Wakeup() => _wake.Set();

    public IReadOnlyList<PlatformScreen> GetScreens() => Screens;

    public Point GetCursorPosition() => CursorPosition;

    public MouseButtons GetMouseButtons() => MouseButtons;

    public Keys GetModifierKeys() => ModifierKeys;

    public bool IsKeyLocked(Keys key) => LockedKeys.Contains(key);

    public void Beep()
    {
    }

    /// <summary>
    ///  Simulates a change of a user preference reported by the system (the locale: SystemEvents.UserPreferenceChanged
    ///  with <see cref="Microsoft.Win32.UserPreferenceCategory.Locale"/>). Call it on the UI thread.
    /// </summary>
    public void ChangeUserPreference(Microsoft.Win32.UserPreferenceCategory category)
        => Application.NTOnUserPreferenceChanged(category);

    /// <summary>The font smoothing the platform reports (tests of ClearType text; grayscale by default).</summary>
    internal NTTextSmoothing TextSmoothing { get; set; } = NTTextSmoothing.Grayscale;

    NTTextSmoothing IPlatformTextSmoothing.TextSmoothing => TextSmoothing;

    /// <summary>Whether the platform has a PRIMARY selection, as X11 (tests of the middle-click paste; off by default).</summary>
    internal bool HasPrimarySelection { get; set; }

    /// <summary>The PRIMARY selection's text when <see cref="HasPrimarySelection"/>.</summary>
    internal string? PrimarySelectionText { get; set; }

    bool IPlatformPrimarySelection.HasPrimarySelection => HasPrimarySelection;

    string? IPlatformPrimarySelection.GetPrimarySelectionText() => PrimarySelectionText;

    void IPlatformPrimarySelection.SetPrimarySelectionText(string? text) => PrimarySelectionText = text;

    public void Dispose() => _wake.Dispose();
}

/// <summary>An in-memory window. Its last presented frame is in <see cref="Surface"/>.</summary>
public sealed class HeadlessWindow : IPlatformWindow, IPlatformLayerComposition
{
    private readonly HeadlessPlatform _platform;
    private Rectangle _bounds;

    internal HeadlessWindow(HeadlessPlatform platform, PlatformWindowOptions options, IPlatformWindowSink sink)
    {
        _platform = platform;
        Options = options;
        Sink = sink;
        _bounds = options.Bounds;
        Title = options.Title;
        TopMost = options.TopMost;
        MinimumSize = options.MinimumSize;
        MaximumSize = options.MaximumSize;
        Scale = platform.WindowScale;
    }

    public PlatformWindowOptions Options { get; }

    public IPlatformWindowSink Sink { get; }

    /// <summary>The recording accessibility bridge of the window (see <see cref="HeadlessAccessibility"/>).</summary>
    public HeadlessAccessibility Accessibility { get; } = new();

    IPlatformAccessibility? IPlatformWindow.Accessibility => Accessibility;

    private bool _surface;

    /// <summary>The window is the surface of the application: it keeps <see cref="HeadlessPlatform.SurfaceBounds"/>.</summary>
    public bool IsApplicationSurface
    {
        get => _surface;
        set
        {
            _surface = value;
            if (value)
            {
                FitSurface(notify: false);
            }
        }
    }

    internal void FitSurface(bool notify)
    {
        Rectangle surface = _platform.SurfaceBounds;
        if (_bounds != surface)
        {
            BoundsHistory.Add(surface);
            _bounds = surface;
            if (notify)
            {
                Sink.OnBoundsChanged(surface);
            }
        }
    }

    public Rectangle Bounds
    {
        get => _bounds;
        set
        {
            if (_surface)
            {
                // Refused, as a window manager refuses a move: the window stays on the surface.
                if (value != _bounds)
                {
                    _platform.Post(() => Sink.OnBoundsChanged(_bounds));
                }

                return;
            }

            if (_bounds != value)
            {
                BoundsHistory.Add(value);
            }

            _bounds = value;
        }
    }

    /// <summary>Every change of <see cref="Bounds"/> made by WinForms-NT (top-level animations move the window).</summary>
    public List<Rectangle> BoundsHistory { get; } = [];

    /// <summary>Every value given to <see cref="Opacity"/> (top-level animations fade the window).</summary>
    public List<double> OpacityHistory { get; } = [];

    /// <summary>The values given to <see cref="SystemTransitionsEnabled"/>, in order (tests).</summary>
    public List<bool> SystemTransitionsHistory { get; } = [];

    /// <summary>Whether the system may animate the window (see <see cref="IPlatformWindow.SystemTransitionsEnabled"/>).</summary>
    public bool SystemTransitionsEnabled
    {
        get => _systemTransitions;
        set
        {
            _systemTransitions = value;
            SystemTransitionsHistory.Add(value);
        }
    }

    private bool _systemTransitions = true;

    /// <summary>Surface pixels per logical unit (see <see cref="HeadlessPlatform.WindowScale"/>).</summary>
    public float Scale { get; private set; }

    /// <summary>Changes <see cref="Scale"/>, as when a window moves to a monitor with another density.</summary>
    public void SetScale(float scale)
    {
        Scale = scale;
        Sink.OnScaleChanged(scale);
    }

    public string Title { get; set; }

    public bool Visible { get; private set; }

    public bool Active { get; private set; }

    public FormWindowState WindowState { get; set; }

    public bool TopMost { get; set; }

    public double Opacity
    {
        get => _opacity;
        set
        {
            _opacity = value;
            OpacityHistory.Add(value);
        }
    }

    private double _opacity = 1;

    public Size MinimumSize { get; set; }

    public Size MaximumSize { get; set; }

    public PlatformCursorShape Cursor { get; private set; }

    public bool MouseCaptured { get; private set; }

    public bool TextInputActive { get; private set; }

    public int PresentCount { get; private set; }

    /// <summary>A copy of the surface as of the last <see cref="Present"/>.</summary>
    public Bitmap? Surface { get; private set; }

    public void Show(bool activate)
    {
        Visible = true;
        if (activate)
        {
            Activate();
        }
    }

    public void Hide()
    {
        Visible = false;
        if (Active)
        {
            Active = false;
            Sink.OnActivated(false);
        }
    }

    public void Activate()
    {
        if (Active || Options.Kind is PlatformWindowKind.Popup or PlatformWindowKind.Tooltip)
        {
            return;
        }

        foreach (HeadlessWindow other in _platform.Windows)
        {
            if (other != this && other.Active)
            {
                other.Active = false;
                other.Sink.OnActivated(false);
            }
        }

        Active = true;
        Sink.OnActivated(true);
    }

    public void Present(Bitmap surface, Rectangle dirty)
    {
        PresentCount++;
        if (Surface is null || Surface.Size != surface.Size)
        {
            Surface?.Dispose();
            Surface = new Bitmap(surface.Width, surface.Height, PixelFormat.Format32bppArgb);
            dirty = new Rectangle(Point.Empty, surface.Size);
        }

        using Graphics g = Graphics.FromImage(Surface);
        g.CompositingMode = Drawing.Drawing2D.CompositingMode.SourceCopy;
        g.DrawImage(surface, dirty, dirty, GraphicsUnit.Pixel);
    }

    public void SetIcon(Bitmap? icon)
    {
    }

    // ---------------------------------------------------------------------------------------------------------
    // Scroll layer composition (off unless HeadlessPlatform.LayerComposition): what a GPU compositor would show
    // ---------------------------------------------------------------------------------------------------------

    private Bitmap? _layer;
    private bool _composing;
    private Point _layerOrigin;
    private Rectangle _layerClip;
    private Rectangle _layerAbove;

    /// <summary>Presents made while the scroll layer was composed (<see cref="HeadlessPlatform.LayerComposition"/>).</summary>
    public int ComposedFrames { get; private set; }

    bool IPlatformLayerComposition.ComposesLayers => _platform.LayerComposition;

    void IPlatformLayerComposition.UpdateLayer(Bitmap layer, Rectangle changed)
    {
        if (_layer is null || _layer.Size != layer.Size)
        {
            _layer?.Dispose();
            _layer = new Bitmap(layer.Width, layer.Height, PixelFormat.Format32bppArgb);
        }

        using Graphics g = Graphics.FromImage(_layer);
        g.CompositingMode = Drawing.Drawing2D.CompositingMode.SourceCopy;
        g.DrawImage(layer, changed, changed, GraphicsUnit.Pixel);
    }

    void IPlatformLayerComposition.ScrollLayer(int dx, int dy)
    {
        if (_layer is null)
        {
            return;
        }

        using Bitmap copy = (Bitmap)_layer.Clone();
        using Graphics g = Graphics.FromImage(_layer);
        g.CompositingMode = Drawing.Drawing2D.CompositingMode.SourceCopy;
        g.DrawImage(copy, new Rectangle(dx, dy, copy.Width, copy.Height), new Rectangle(Point.Empty, copy.Size), GraphicsUnit.Pixel);
    }

    void IPlatformLayerComposition.SetLayerComposition(bool show, Point origin, Rectangle clip, Rectangle above)
    {
        _composing = show;
        _layerOrigin = origin;
        _layerClip = clip;
        _layerAbove = above;
        if (show)
        {
            ComposedFrames++;
        }
    }

    void IPlatformLayerComposition.ReleaseLayer()
    {
        _layer?.Dispose();
        _layer = null;
    }

    /// <summary>
    ///  What the screen shows: the presented <see cref="Surface"/>, with the scroll layer drawn over it while it is
    ///  composed (at its origin, clipped to the scrolled area) and the surface again over the layer where something is
    ///  drawn over the scrolled content.
    /// </summary>
    public Bitmap ComposedFrame()
    {
        Bitmap frame = (Bitmap)Surface!.Clone();
        if (_composing && _layer is not null)
        {
            using Graphics g = Graphics.FromImage(frame);
            g.CompositingMode = Drawing.Drawing2D.CompositingMode.SourceCopy;
            g.SetClip(_layerClip);
            g.DrawImage(_layer, new Rectangle(_layerOrigin, _layer.Size), new Rectangle(Point.Empty, _layer.Size), GraphicsUnit.Pixel);
            if (!_layerAbove.IsEmpty)
            {
                g.ResetClip();
                g.DrawImage(Surface, _layerAbove, _layerAbove, GraphicsUnit.Pixel);
            }
        }

        return frame;
    }

    public void SetCursor(PlatformCursorShape shape, Bitmap? custom = null, Point hotSpot = default) => Cursor = shape;

    public void SetMouseCapture(bool capture) => MouseCaptured = capture;

    public void StartTextInput(Rectangle caret)
    {
        TextInputActive = true;
        TextInputCaret = caret;
    }

    /// <summary>The caret of the last <see cref="StartTextInput"/>, where an input method places its windows.</summary>
    public Rectangle TextInputCaret { get; private set; }

    public void StopTextInput() => TextInputActive = false;

    /// <summary>The composition of the simulated input method (<see cref="Compose"/>).</summary>
    public string Composition { get; private set; } = string.Empty;

    /// <summary>How many times WinForms-NT asked to complete the composition (<see cref="CompleteComposition"/>).</summary>
    public int CompositionCompletions { get; private set; }

    /// <summary>Simulates an input method composing <paramref name="text"/> (an empty text cancels it).</summary>
    public void Compose(string text)
    {
        Composition = text;
        Sink.OnTextComposition(text, text.Length, 0);
    }

    /// <summary>Simulates the input method committing its composition, as an input method does on its own.</summary>
    public void CommitComposition()
    {
        string text = Composition;
        Composition = string.Empty;
        Sink.OnTextComposition(string.Empty, 0, 0);
        if (text.Length > 0)
        {
            Sink.OnTextInput(text);
        }
    }

    /// <summary>ImmNotifyIME CPS_COMPLETE: the simulated input method commits its composition.</summary>
    public void CompleteComposition()
    {
        CompositionCompletions++;
        if (Composition.Length > 0)
        {
            CommitComposition();
        }
    }

    /// <summary>The last <see cref="IPlatformWindow.SetTextEditing"/> state: a control that edits text has the focus.</summary>
    public bool TextEditing { get; private set; }

    /// <summary>The caret passed with <see cref="TextEditing"/>, in window coordinates.</summary>
    public Rectangle TextEditingCaret { get; private set; }

    public void SetTextEditing(bool editing, Rectangle caret)
    {
        TextEditing = editing;
        TextEditingCaret = caret;
    }

    /// <summary>The last <see cref="IPlatformWindow.SetTextInputOptions"/>: the on-screen keyboard the focused editor wants.</summary>
    public PlatformTextInputOptions? TextInputOptions { get; private set; }

    public void SetTextInputOptions(PlatformTextInputOptions options) => TextInputOptions = options;

    public void Dispose()
    {
        Visible = false;
        Surface?.Dispose();
        Surface = null;
        _platform.Remove(this);
    }

    // Input injection helpers for tests. They run synchronously, on the calling (UI) thread.

    public void MouseMove(int x, int y)
    {
        _platform.CursorPosition = new Point(_bounds.X + x, _bounds.Y + y);
        Sink.OnMouseMove(new Point(x, y));
    }

    public void MouseDown(int x, int y, MouseButtons button = MouseButtons.Left, int clicks = 1)
    {
        MouseMove(x, y);
        _platform.MouseButtons |= button;
        Sink.OnMouseDown(new Point(x, y), button, clicks);
    }

    public void MouseUp(int x, int y, MouseButtons button = MouseButtons.Left)
    {
        MouseMove(x, y);
        _platform.MouseButtons &= ~button;
        Sink.OnMouseUp(new Point(x, y), button);
    }

    public void Click(int x, int y, MouseButtons button = MouseButtons.Left)
    {
        MouseDown(x, y, button);
        MouseUp(x, y, button);
    }

    public void DoubleClick(int x, int y)
    {
        Click(x, y);
        MouseDown(x, y, MouseButtons.Left, 2);
        MouseUp(x, y);
    }

    public void Wheel(int x, int y, int deltaY, int deltaX = 0)
    {
        MouseMove(x, y);
        Sink.OnMouseWheel(new Point(x, y), deltaX, deltaY);
    }

    /// <summary>Presses and releases a key; <paramref name="keyData"/> may include modifiers.</summary>
    public void KeyPress(Keys keyData, string? text = null)
    {
        Keys modifiers = keyData & Keys.Modifiers;
        _platform.ModifierKeys = modifiers;
        Sink.OnKeyDown(keyData, repeat: false);
        if (text is not null)
        {
            Sink.OnTextInput(text);
        }

        Sink.OnKeyUp(keyData);
        _platform.ModifierKeys = Keys.None;
    }

    /// <summary>Types text, sending a key down/text/key up for each character.</summary>
    public void Type(string text)
    {
        foreach (char c in text)
        {
            Keys key = char.IsAsciiLetter(c) ? (Keys)char.ToUpperInvariant(c) : char.IsAsciiDigit(c) ? (Keys)c : c == ' ' ? Keys.Space : Keys.None;
            if (char.IsAsciiLetterUpper(c))
            {
                key |= Keys.Shift;
            }

            KeyPress(key, c.ToString());
        }
    }

    public bool RequestClose() => Sink.OnCloseRequested();
}

/// <summary>A clipboard local to the process.</summary>
public sealed class InProcessClipboard : IPlatformClipboard
{
    private string? _text;
    private byte[]? _image;

    public string? GetText() => _text;

    public void SetText(string text)
    {
        _text = text;
        _image = null;
    }

    public bool ContainsText() => !string.IsNullOrEmpty(_text);

    public byte[]? GetImage() => _image;

    public void SetImage(byte[] png)
    {
        _image = png;
        _text = null;
    }

    public void Clear()
    {
        _text = null;
        _image = null;
    }
}

/// <summary>
///  A manual frame clock for the headless platform (<see cref="HeadlessPlatform.AnimationClock"/>): time moves only
///  when a test advances it, one frame of <see cref="FrameInterval"/> at a time, and each frame ticks the animations and
///  paints, so animation frames are deterministic.
/// </summary>
public sealed class HeadlessFrameClock : IPlatformFrameClock
{
    private readonly List<Action<TimeSpan>> _callbacks = [];

    /// <summary>The current time of the clock (it starts at 1000 s).</summary>
    public TimeSpan Now { get; private set; } = TimeSpan.FromSeconds(1000);

    /// <summary>The time between two frames (60 Hz by default).</summary>
    public TimeSpan FrameInterval { get; set; } = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / 60);

    /// <summary>Whether a frame was requested (something animates).</summary>
    public bool HasPendingFrame
    {
        get
        {
            lock (_callbacks)
            {
                return _callbacks.Count > 0;
            }
        }
    }

    /// <summary>The number of frames delivered.</summary>
    public int FrameCount { get; private set; }

    public void RequestFrame(Action<TimeSpan> callback)
    {
        lock (_callbacks)
        {
            _callbacks.Add(callback);
        }
    }

    /// <summary>Delivers a frame at the current time, then runs the UI thread's work (the tick, layout and painting).</summary>
    public void Frame()
    {
        Action<TimeSpan>[] callbacks;
        lock (_callbacks)
        {
            callbacks = [.. _callbacks];
            _callbacks.Clear();
        }

        FrameCount++;
        foreach (Action<TimeSpan> callback in callbacks)
        {
            callback(Now);
        }

        NTDispatcher.RunOnce(TimeSpan.Zero);
        NTDispatcher.RunOnce(TimeSpan.Zero);
    }

    /// <summary>Moves the time forward by <paramref name="time"/>, delivering a frame every <see cref="FrameInterval"/> (and at the end).</summary>
    public void Advance(TimeSpan time)
    {
        TimeSpan end = Now + time;
        while (Now < end)
        {
            TimeSpan next = Now + FrameInterval;
            Now = next < end ? next : end;
            Frame();
        }
    }

    /// <summary>Moves the time to <paramref name="time"/> without delivering frames (a late frame), then delivers one.</summary>
    public void Jump(TimeSpan time)
    {
        Now += time;
        Frame();
    }
}
