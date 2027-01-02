// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.Platform;

/// <summary>
///  The only boundary between WinForms-NT and the operating system. The controls never call the OS: they draw into
///  managed System.Drawing.Managed bitmaps and receive input through <see cref="IPlatformWindowSink"/>. A platform
///  (backend) puts those bitmaps on screen and delivers input. Backends live in separate assemblies, except the
///  fully managed <see cref="Headless.HeadlessPlatform"/>.
/// </summary>
public interface IPlatform : IDisposable
{
    /// <summary>A short name for diagnostics, e.g. "SDL3" or "Headless".</summary>
    string Name { get; }

    /// <summary>Creates a top-level surface (a form, a popup, a tooltip...).</summary>
    IPlatformWindow CreateWindow(PlatformWindowOptions options, IPlatformWindowSink sink);

    /// <summary>
    ///  Waits until at least one platform event is available, <see cref="Wakeup"/> is called or <paramref name="timeout"/>
    ///  elapses (<see langword="null"/> waits forever), then dispatches all pending events to the window sinks.
    ///  Always called on the UI thread.
    /// </summary>
    void ProcessEvents(TimeSpan? timeout);

    /// <summary>Makes a pending or future <see cref="ProcessEvents"/> return. Callable from any thread.</summary>
    void Wakeup();

    /// <summary>The displays, primary first. Coordinates are in pixels in the virtual desktop.</summary>
    IReadOnlyList<PlatformScreen> GetScreens();

    /// <summary>The mouse position in screen coordinates.</summary>
    Point GetCursorPosition();

    /// <summary>The mouse buttons currently pressed.</summary>
    MouseButtons GetMouseButtons();

    /// <summary>The modifier keys (Shift, Control, Alt) currently pressed.</summary>
    Keys GetModifierKeys();

    /// <summary>Whether CapsLock, NumLock, Scroll or Insert are toggled on.</summary>
    bool IsKeyLocked(Keys key);

    /// <summary>The clipboard. Backends without a system clipboard return an in-process one.</summary>
    IPlatformClipboard Clipboard { get; }

    /// <summary>System metrics and settings (double-click time, caret blink time, wheel lines...).</summary>
    PlatformMetrics Metrics { get; }

    /// <summary>Plays the system alert sound, if any.</summary>
    void Beep();

    /// <summary>
    ///  Whether the UI thread can block in a nested message loop (<see cref="Form.ShowDialog()"/>,
    ///  <see cref="MessageBox"/>, <see cref="Application.DoEvents"/>, <see cref="Application.Run()"/>): <see cref="ProcessEvents"/>
    ///  then waits for events. <see langword="false"/> when the platform's own event loop drives the application and
    ///  must never be blocked (a browser without JavaScript Promise Integration): <see cref="ProcessEvents"/> returns
    ///  at once, the platform calls the dispatcher for each event, and only the asynchronous methods
    ///  (<see cref="Application.RunAsync()"/>, <see cref="Form.ShowDialogAsync()"/>...) are available
    ///  (<see cref="Application.CanBlock"/>). Defaults to <see langword="true"/>.
    /// </summary>
    bool CanBlock => true;

    /// <summary>
    ///  Whether the platform's native scroll bars are overlay indicators (Android, iOS): with
    ///  <see cref="Application.ScrollBarMode"/> = <see cref="ScrollBarMode.Auto"/>, scrollable controls then draw a thin
    ///  indicator over their content instead of classic scroll bars. Defaults to <see langword="false"/>.
    /// </summary>
    bool PrefersOverlayScrollBars => false;

    /// <summary>
    ///  Opens a URL or a document with the application the system associates with it (ShellExecute), for
    ///  <see cref="Help.ShowHelp(Control?, string?)"/> and friends. Returns <see langword="false"/> when the platform
    ///  has no such service: WinForms-NT then uses <see cref="System.Diagnostics.Process.Start(System.Diagnostics.ProcessStartInfo)"/>
    ///  with <c>UseShellExecute</c>. Defaults to <see langword="false"/>.
    /// </summary>
    bool OpenUri(string target) => false;

    /// <summary>
    ///  The notification area (system tray) of the desktop, or <see langword="null"/> when the platform has none
    ///  (the default): <see cref="NotifyIcon"/> is then an inert component.
    /// </summary>
    IPlatformNotifyIcons? NotifyIcons => null;

    /// <summary>
    ///  Creates a web engine view hosted in <paramref name="host"/> for the <see cref="WebBrowser"/> control, or returns
    ///  <see langword="null"/> when the platform has no web engine (the default). See <see cref="IPlatformWebView"/>.
    /// </summary>
    IPlatformWebView? CreateWebView(IPlatformWindow host) => null;

    /// <summary>
    ///  Drag and drop with other applications, or <see langword="null"/> when the platform has none (the default):
    ///  <see cref="Control.DoDragDrop(object, DragDropEffects)"/> then runs an in-process drag loop. With it, the drag
    ///  runs in the platform's own loop and the windows of the application are drop targets
    ///  (<see cref="IPlatformDropTarget"/>), so data can be dragged to and from other applications.
    /// </summary>
    IPlatformDragSource? DragSource => null;

    /// <summary>
    ///  The native device features (mobile platforms), or <see langword="null"/> (the default): <see cref="Devices.Device"/>
    ///  then reports its modules as unsupported or uses desktop fallbacks. See <see cref="IPlatformDevice"/>.
    /// </summary>
    IPlatformDevice? Device => null;

    /// <summary>
    ///  The location of a desktop platform (Windows: the Windows location service; macOS: Core Location), for
    ///  <see cref="Devices.Device.Geolocation"/> where the platform has no <see cref="Device"/> (a device's own location
    ///  wins), or <see langword="null"/> (the default).
    /// </summary>
    IPlatformGeolocation? Geolocation => null;

    /// <summary>
    ///  The web page the application is shown in (the browser and remote backends), or <see langword="null"/> (the
    ///  default: not in a browser). <see cref="Forms.Browser"/> exposes it. See <see cref="IPlatformBrowser"/>.
    /// </summary>
    IPlatformBrowser? Browser => null;

    /// <summary>
    ///  The audio and video playback of the platform (<see cref="MediaPlayer"/>), or <see langword="null"/> (the
    ///  default): <see cref="PlatformMediaPlayback"/> then uses the operating system's default backend. See
    ///  <see cref="IPlatformMediaPlayback"/> and docs/MEDIA.md.
    /// </summary>
    IPlatformMediaPlayback? MediaPlayback => null;

    /// <summary>
    ///  The system's media controls (media keys, the Windows media overlay, Now Playing, MPRIS, an Android media
    ///  session) that <see cref="MediaPlayer.SystemMediaControls"/> uses, or <see langword="null"/> (the default: none).
    ///  See <see cref="IPlatformSystemMediaControls"/> and docs/MEDIA.md.
    /// </summary>
    IPlatformSystemMediaControls? SystemMediaControls => null;

    /// <summary>
    ///  The picture-in-picture mode of the application's window (Android), or <see langword="null"/> (the default:
    ///  <see cref="MediaPlayerView"/> uses the media framework's or a window of its own). See docs/MEDIA.md.
    /// </summary>
    IPlatformPictureInPicture? PictureInPicture => null;

    /// <summary>
    ///  The display frame callbacks of the platform (Choreographer, CADisplayLink, a vsync-paced thread), or
    ///  <see langword="null"/> (the default): animations then tick with a dispatcher timer of about 60 Hz. See
    ///  <see cref="IPlatformFrameClock"/> and docs/ANIMATIONS.md.
    /// </summary>
    IPlatformFrameClock? FrameClock => null;

    /// <summary>
    ///  Whether the user asked the system to reduce motion (Windows: client area animations off; macOS and iOS: Reduce
    ///  motion; Android: animator duration scale 0; GNOME: animations off). Animations then jump to their end. Defaults
    ///  to <see langword="false"/>. Read when an animation starts.
    /// </summary>
    bool PrefersReducedMotion => false;

    /// <summary>
    ///  Whether the user asked the system for less transparency (Windows: transparency effects off; macOS and iOS: Reduce
    ///  transparency; browsers: prefers-reduced-transparency). <see cref="Glass"/> is then solid. Defaults to
    ///  <see langword="false"/>. Read about once a second while there is glass.
    /// </summary>
    bool PrefersReducedTransparency => false;

    /// <summary>
    ///  Whether the main form of the application (<see cref="ApplicationContext.MainForm"/> of the running message
    ///  loop) is the surface the platform gives the application, not a window on it: a web page (the browser backend's
    ///  page mode, docs/WASM.md). WinForms-NT then gives that form no non-client area (no caption, borders, caption
    ///  buttons, resize edges or system menu, whatever its <see cref="Form.FormBorderStyle"/> and
    ///  <see cref="Form.WindowChrome"/>), does not let the user close it, and sets
    ///  <see cref="IPlatformWindow.IsApplicationSurface"/> on its window, which the platform keeps on the whole surface.
    ///  The other forms stay windows. Defaults to <see langword="false"/>. Read when a message loop starts and when
    ///  the main form changes.
    /// </summary>
    bool MainFormIsSurface => false;

    /// <summary>
    ///  Whether top-level forms that are windows (dialogs, message boxes, owned and other forms; not the surface form
    ///  of <see cref="MainFormIsSurface"/>) are kept on the screen, as on a phone: shown centered on the working area
    ///  unless the application placed them itself (<see cref="FormStartPosition.Manual"/> with bounds that are on the
    ///  screen), never larger than the working area (as far as <see cref="Form.MinimumSize"/> allows; the caption stays
    ///  on screen), and fitted again when the screen changes its size. The
    ///  browser backend says so (a page can be as small as a phone, and the window manager of a desktop is missing);
    ///  defaults to <see langword="false"/>.
    /// </summary>
    bool KeepsWindowsOnScreen => false;
}

/// <summary>A display reported by the platform.</summary>
public sealed record PlatformScreen(string DeviceName, Rectangle Bounds, Rectangle WorkingArea, bool Primary, int BitsPerPixel = 32, float Scale = 1f);

/// <summary>System settings reported by the platform. Defaults match the Windows defaults.</summary>
public sealed class PlatformMetrics
{
    public int DoubleClickTime { get; init; } = 500;
    public Size DoubleClickSize { get; init; } = new(4, 4);
    public Size DragSize { get; init; } = new(4, 4);
    public int MouseHoverTime { get; init; } = 400;
    public Size MouseHoverSize { get; init; } = new(4, 4);
    public int CaretBlinkTime { get; init; } = 530;
    public int CaretWidth { get; init; } = 1;
    public int MouseWheelScrollLines { get; init; } = 3;
    public int MouseWheelScrollChars { get; init; } = 3;
    public int KeyboardDelay { get; init; } = 1;
    public int KeyboardSpeed { get; init; } = 31;
    public bool SwapMouseButtons { get; init; }
    public bool HighContrast { get; init; }
    public bool PrefersDarkMode { get; init; }
    public int MouseButtonsCount { get; init; } = 5;
    public bool MousePresent { get; init; } = true;
    public bool MouseWheelPresent { get; init; } = true;
    public string ComputerName { get; init; } = Environment.MachineName;
    public string UserName { get; init; } = Environment.UserName;
    public string UserDomainName { get; init; } = Environment.UserDomainName;
}

/// <summary>Kinds of top-level surfaces.</summary>
public enum PlatformWindowKind
{
    /// <summary>A normal application window (a <see cref="Form"/>). It can be activated and appears in the task bar.</summary>
    Normal,

    /// <summary>A form owned by another one: activated, but kept above its owner and not in the task bar.</summary>
    Owned,

    /// <summary>A popup (menu, dropdown) that is positioned relative to its owner and does not take activation.</summary>
    Popup,

    /// <summary>A tooltip: like a popup, but never receives input.</summary>
    Tooltip,
}

/// <summary>Creation options for a <see cref="IPlatformWindow"/>.</summary>
public sealed class PlatformWindowOptions
{
    public PlatformWindowKind Kind { get; init; }

    /// <summary>The bounds in screen coordinates. The surface includes the managed non-client area.</summary>
    public Rectangle Bounds { get; init; }

    public string Title { get; init; } = string.Empty;

    /// <summary>The owner window, for <see cref="PlatformWindowKind.Owned"/>, popups and tooltips.</summary>
    public IPlatformWindow? Owner { get; init; }

    public bool TopMost { get; init; }

    public bool ShowInTaskbar { get; init; } = true;

    /// <summary>Whether the user can resize the window through its (managed) border.</summary>
    public bool Resizable { get; init; } = true;

    public Size MinimumSize { get; init; }

    public Size MaximumSize { get; init; }

    /// <summary>Whether the surface has per-pixel transparency (used for non-rectangular regions and Opacity).</summary>
    public bool Transparent { get; init; }
}

/// <summary>The areas of a window as answered by <see cref="IPlatformWindowSink.HitTest"/>.</summary>
public enum PlatformHitTest
{
    Client,
    Caption,
    Left,
    Right,
    Top,
    Bottom,
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight,
    /// <summary>Not part of the window: the input goes through (only honored by transparent surfaces).</summary>
    Transparent,

    /// <summary>
    ///  The maximize button of the caption (HTMAXBUTTON). Platforms that do not use it treat it like
    ///  <see cref="Client"/>: the button is managed and still gets the mouse events. Windows 11 shows the snap layouts
    ///  flyout over it.
    /// </summary>
    MaximizeButton,

    /// <summary>
    ///  A minimize button of the caption (HTMINBUTTON; a <see cref="WindowChrome"/> caption button or a control set as
    ///  one with <see cref="WindowChrome.SetHitTest"/>). Platforms that do not use it treat it like <see cref="Client"/>.
    /// </summary>
    MinimizeButton,

    /// <summary>A close button of the caption (HTCLOSE). Platforms that do not use it treat it like <see cref="Client"/>.</summary>
    CloseButton,
}

/// <summary>Standard cursor shapes. <see cref="Custom"/> uses the bitmap passed to <see cref="IPlatformWindow.SetCursor"/>.</summary>
public enum PlatformCursorShape
{
    Default,
    Arrow,
    IBeam,
    Wait,
    AppStarting,
    Cross,
    Hand,
    Help,
    No,
    SizeAll,
    SizeNESW,
    SizeNS,
    SizeNWSE,
    SizeWE,
    UpArrow,
    HSplit,
    VSplit,
    Hidden,
    Custom,
}
