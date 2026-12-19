// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows.Forms.Platform.Cocoa;

// The backend's entry point: NTPlatform finds it by this attribute (docs/ARCHITECTURE.md, "Choosing the platform").
[assembly: System.Windows.Forms.Platform.WinFormsPlatform(typeof(System.Windows.Forms.Platform.Mac.MacPlatform))]

namespace System.Windows.Forms.Platform.Mac;

/// <summary>
///  The native macOS platform: AppKit windows (<see cref="MacWindow"/>) showing the WinForms-NT surfaces in their
///  layer, AppKit events (mouse, keyboard, NSTextInputClient for input methods), NSPasteboard, NSCursor and NSScreen.
///  Logical units are AppKit points and <see cref="IPlatformWindow.Scale"/> is the backing scale factor (2 on Retina
///  displays). Everything runs on the main thread, which is the WinForms-NT UI thread (.NET runs <c>Main</c> on the
///  process's main thread on macOS); <see cref="Wakeup"/> posts an application-defined event from any thread.
/// </summary>
public sealed unsafe class MacPlatform : IPlatform, IPlatformDragSource, IPlatformSystemFileDialogs, IPlatformSystemMessageBox
{
    /// <summary><c>NSOpenPanel</c> and <c>NSSavePanel</c> (<see cref="NativeUI.Dialogs"/>).</summary>
    Task<PlatformSystemFileResult?> IPlatformSystemFileDialogs.ShowFileDialogAsync(IPlatformWindow? owner, PlatformSystemFileRequest request)
        => MacFileDialogs.Show(request);

    /// <summary><c>NSAlert</c> (<see cref="NativeUI.Dialogs"/>).</summary>
    Task<DialogResult?> IPlatformSystemMessageBox.ShowMessageBoxAsync(IPlatformWindow? owner, PlatformMessageBoxRequest request)
        => MacMessageBox.Show(request);

    // NSEventTypeApplicationDefined and the subtype of the wake-up events.
    private const ulong ApplicationDefinedEvent = 15;
    private const short WakeupSubtype = 0x574E; // "WN"

    private readonly nint _app;
    private readonly nint _defaultMode;
    private readonly MacClipboard _clipboard = new();
    private readonly List<MacWindow> _windows = [];
    private PlatformMetrics? _metrics;
    private ExceptionDispatchInfo? _pendingException;
    private int _wakeupPending;
    private bool _disposed;
    private bool _activated;

    /// <summary>Starts AppKit on the main thread.</summary>
    /// <exception cref="PlatformNotSupportedException">Not macOS, or AppKit or QuartzCore cannot be loaded.</exception>
    public MacPlatform()
    {
        if (!OperatingSystem.IsMacOS())
        {
            throw new PlatformNotSupportedException("WinForms-NT: the AppKit backend runs on macOS only.");
        }

        try
        {
            NativeLibrary.Load(MacNative.AppKit);
            NativeLibrary.Load(MacNative.QuartzCore);
        }
        catch (Exception e) when (e is DllNotFoundException or BadImageFormatException)
        {
            throw new PlatformNotSupportedException($"WinForms-NT: AppKit cannot be loaded: {e.Message}", e);
        }
        using AutoreleasePool pool = new();
        if (!ObjC.SendReturnBool(ObjC.Class("NSThread"), "isMainThread"))
        {
            throw new InvalidOperationException("The AppKit backend must be created on the main thread.");
        }

        Current = this;
        ApplyUserCulture();
        MacClasses.Register();
        ApplicationName = GetApplicationName();
        SetBundleName(ApplicationName);
        _app = ObjC.Send(ObjC.Class("NSApplication"), "sharedApplication");
        _defaultMode = ObjC.Retain(ObjC.NSString("kCFRunLoopDefaultMode"));

        // A regular application (Dock icon, menu bar) even when started from a plain executable.
        ObjC.Send(_app, "setActivationPolicy:", 0 /* NSApplicationActivationPolicyRegular */);
        nint appDelegate = ObjC.Send(ObjC.Send(MacClasses.AppDelegateClass, "alloc"), "init");
        ObjC.Send(_app, "setDelegate:", appDelegate);

        // The region or the language changed: SystemEvents.UserPreferenceChanged (Locale).
        nint center = ObjC.Send(ObjC.Class("NSNotificationCenter"), "defaultCenter");
        ObjC.Send(center, "addObserver:selector:name:object:", appDelegate, ObjC.Sel("localeChanged:"),
            ObjC.NSString("NSCurrentLocaleDidChangeNotification"), 0);
        BuildMainMenu();
        ObjC.Send(_app, "finishLaunching");
    }

    /// <summary>
    ///  The language and the formats of the user (System Settings, Language &amp; Region) when the environment does not
    ///  choose them: an application started from the Finder has no LANG, so .NET starts with the invariant culture.
    ///  The user interface culture is the first preferred language (NSLocale.preferredLanguages), the formatting culture
    ///  the current locale (NSLocale.currentLocale: language and region). Also called when the locale changes.
    /// </summary>
    internal static void ApplyUserCulture()
    {
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LC_ALL")) || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LANG")))
        {
            return;
        }

        using AutoreleasePool pool = new();
        nint languages = ObjC.Send(ObjC.Class("NSLocale"), "preferredLanguages");
        string? language = languages != 0 && ObjC.Send(languages, "count") > 0 ? ObjC.ToManagedString(ObjC.Send(languages, "objectAtIndex:", 0)) : null;
        nint locale = ObjC.Send(ObjC.Class("NSLocale"), "currentLocale");
        string? identifier = locale != 0 ? ObjC.ToManagedString(ObjC.Send(locale, "localeIdentifier")) : null;
        PlatformCulture.Apply(language, identifier);
    }

    /// <summary>
    ///  The name of the application in the menu bar and the Dock: the product name of the entry assembly
    ///  (<see cref="System.Reflection.AssemblyProductAttribute"/>), else its name.
    /// </summary>
    public string ApplicationName { get; }

    private static string GetApplicationName()
    {
        System.Reflection.Assembly? entry = System.Reflection.Assembly.GetEntryAssembly();
        string? product = entry is null ? null
            : (Attribute.GetCustomAttribute(entry, typeof(System.Reflection.AssemblyProductAttribute)) as System.Reflection.AssemblyProductAttribute)?.Product;
        return !string.IsNullOrWhiteSpace(product) ? product
            : entry?.GetName().Name ?? AppDomain.CurrentDomain.FriendlyName;
    }

    /// <summary>
    ///  An application started outside an application bundle (<c>dotnet App.dll</c>) is named after its executable
    ///  ("dotnet") in the menu bar and the Dock. Its display name is set as Java's <c>-Xdock:name</c> does: with the
    ///  LaunchServices call that sets the display name of the running application, plus the bundle name of the main
    ///  bundle's information dictionary when it can be changed. An application bundle (".app") keeps its own name.
    /// </summary>
    private static void SetBundleName(string name)
    {
        nint bundle = ObjC.Send(ObjC.Class("NSBundle"), "mainBundle");
        string? path = bundle == 0 ? null : ObjC.ToManagedString(ObjC.Send(bundle, "bundlePath"));
        if (path?.EndsWith(".app", StringComparison.OrdinalIgnoreCase) == true)
        {
            return;
        }

        nint info = bundle == 0 ? 0 : ObjC.Send(bundle, "infoDictionary");
        if (info != 0 && ObjC.IsKindOf(info, "NSMutableDictionary"))
        {
            ObjC.Send(info, "setObject:forKey:", ObjC.NSString(name), ObjC.NSString("CFBundleName"));
        }

        ObjC.Send(ObjC.Send(ObjC.Class("NSProcessInfo"), "processInfo"), "setProcessName:", ObjC.NSString(name));
        SetDisplayName(name);
    }

    /// <summary>
    ///  <c>_LSSetApplicationInformationItem(kLSDefaultSessionID, _LSGetCurrentApplicationASN(), _kLSDisplayNameKey,
    ///  name, NULL)</c> (LaunchServices). Nothing happens when the functions are not there.
    /// </summary>
    private static void SetDisplayName(string name)
    {
        const string LaunchServices = "/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/LaunchServices";
        try
        {
            if (!NativeLibrary.TryLoad(LaunchServices, out nint library)
                || !NativeLibrary.TryGetExport(library, "_LSGetCurrentApplicationASN", out nint getAsn)
                || !NativeLibrary.TryGetExport(library, "_LSSetApplicationInformationItem", out nint setItem)
                || !NativeLibrary.TryGetExport(library, "_kLSDisplayNameKey", out nint keyAddress))
            {
                return;
            }

            nint asn = ((delegate* unmanaged<nint>)getAsn)();
            nint key = *(nint*)keyAddress;
            if (asn != 0 && key != 0)
            {
                ((delegate* unmanaged<int, nint, nint, nint, nint, int>)setItem)(-2 /* kLSDefaultSessionID */, asn, key, ObjC.NSString(name), 0);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
        }
    }

    /// <summary>The platform, for the callbacks of the run-time classes.</summary>
    internal static MacPlatform? Current { get; private set; }

    public string Name => "AppKit";

    public IPlatformClipboard Clipboard => _clipboard;

    /// <inheritdoc/>
    public IPlatformGeolocation? Geolocation => MacGeolocation.IsAvailable ? _geolocation ??= new MacGeolocation() : null;

    private MacGeolocation? _geolocation;

    public PlatformMetrics Metrics => _metrics ??= CreateMetrics();

    private MacNotifyIcons? _notifyIcons;

    /// <summary>The status items of the menu bar.</summary>
    public IPlatformNotifyIcons? NotifyIcons => _notifyIcons ??= new MacNotifyIcons();

    private Apple.AVFoundationMediaPlayback? _media;

    /// <summary>Audio and video through AVFoundation (docs/MEDIA.md).</summary>
    public IPlatformMediaPlayback? MediaPlayback => _media ??= new Apple.AVFoundationMediaPlayback();

    private Apple.AppleSystemMediaControls? _mediaControls;

    /// <summary>The system media controls: Now Playing and the remote commands (docs/MEDIA.md).</summary>
    public IPlatformSystemMediaControls? SystemMediaControls => _mediaControls ??= new Apple.AppleSystemMediaControls();

    private MacFrameClock? _frameClock;

    /// <summary>
    ///  The frame clock of animations: a CVDisplayLink of the active displays (<see cref="MacFrameClock"/>), started
    ///  while frames are requested, with a fallback paced by the main screen's maximumFramesPerSecond.
    /// </summary>
    public IPlatformFrameClock? FrameClock => (_frameClock ??= MacFrameClock.Create(MainScreenRefreshRate())).Clock;

    /// <summary>The refresh rate of the main screen (NSScreen.maximumFramesPerSecond, macOS 12), 0 when unknown.</summary>
    private static double MainScreenRefreshRate()
    {
        using AutoreleasePool pool = new();
        nint screen = ObjC.Send(ObjC.Class("NSScreen"), "mainScreen");
        return screen != 0 && ObjC.SendReturnBool(screen, "respondsToSelector:", ObjC.Sel("maximumFramesPerSecond"))
            ? ObjC.SendReturnInteger(screen, "maximumFramesPerSecond")
            : 0;
    }

    /// <summary>Reduce motion (System Settings, Accessibility, Display): NSWorkspace's accessibilityDisplayShouldReduceMotion.</summary>
    public bool PrefersReducedMotion
    {
        get
        {
            nint workspace = ObjC.Send(ObjC.Class("NSWorkspace"), "sharedWorkspace");
            return workspace != 0 && ObjC.SendReturnBool(workspace, "accessibilityDisplayShouldReduceMotion");
        }
    }

    internal IReadOnlyList<MacWindow> Windows => _windows;

    private static PlatformMetrics CreateMetrics()
    {
        using AutoreleasePool pool = new();
        double interval = ObjC.SendReturnDouble(ObjC.Class("NSEvent"), "doubleClickInterval");
        return new PlatformMetrics
        {
            DoubleClickTime = interval > 0 ? (int)Math.Round(interval * 1000) : 500,
            PrefersDarkMode = IsDarkAppearance(),
            MouseButtonsCount = 5,
        };
    }

    private static bool IsDarkAppearance()
    {
        nint app = ObjC.Send(ObjC.Class("NSApplication"), "sharedApplication");
        if (!ObjC.RespondsTo(app, "effectiveAppearance"))
        {
            return false;
        }

        nint appearance = ObjC.Send(app, "effectiveAppearance");
        string? name = ObjC.ToManagedString(ObjC.Send(appearance, "name"));
        return name?.Contains("Dark", StringComparison.Ordinal) == true;
    }

    /// <summary>The settings may have changed (the application became active again): read them again on next use.</summary>
    internal void InvalidateMetrics() => _metrics = null;

    /// <summary>The application menu (About, Hide, Quit) and an empty Window menu: macOS applications have a menu bar.</summary>
    private void BuildMainMenu()
    {
        string name = ApplicationName;
        nint mainMenu = ObjC.New("NSMenu");
        nint appItem = ObjC.New("NSMenuItem");
        ObjC.Send(mainMenu, "addItem:", appItem);
        nint appMenu = ObjC.New("NSMenu");
        AddItem(appMenu, MacText.Format("NTMacMenu_Hide", "Hide {0}", name), "hide:", "h", 0);
        AddItem(appMenu, MacText.Get("NTMacMenu_HideOthers", "Hide Others"), "hideOtherApplications:", "h", (nint)(MacMapping.CommandFlag | MacMapping.OptionFlag));
        AddItem(appMenu, MacText.Get("NTMacMenu_ShowAll", "Show All"), "unhideAllApplications:", string.Empty, 0);
        ObjC.Send(appMenu, "addItem:", ObjC.Send(ObjC.Class("NSMenuItem"), "separatorItem"));
        AddItem(appMenu, MacText.Format("NTMacMenu_Quit", "Quit {0}", name), "terminate:", "q", 0);
        ObjC.Send(appItem, "setSubmenu:", appMenu);

        nint windowItem = ObjC.New("NSMenuItem");
        ObjC.Send(mainMenu, "addItem:", windowItem);
        nint windowMenu = ObjC.Send(ObjC.Send(ObjC.Class("NSMenu"), "alloc"), "initWithTitle:", ObjC.NSString(MacText.Get("NTMacMenu_Window", "Window")));
        AddItem(windowMenu, MacText.Get("NTMacMenu_Minimize", "Minimize"), "performMiniaturize:", "m", 0);
        ObjC.Send(windowItem, "setSubmenu:", windowMenu);
        ObjC.Send(_app, "setWindowsMenu:", windowMenu);
        ObjC.Send(_app, "setMainMenu:", mainMenu);

        static void AddItem(nint menu, string title, string action, string key, nint modifiers)
        {
            nint item = ObjC.Send(
                ObjC.Send(ObjC.Class("NSMenuItem"), "alloc"),
                "initWithTitle:action:keyEquivalent:",
                ObjC.NSString(title),
                ObjC.Sel(action),
                ObjC.NSString(key));
            if (modifiers != 0)
            {
                ObjC.Send(item, "setKeyEquivalentModifierMask:", modifiers);
            }

            ObjC.Send(menu, "addItem:", item);
        }
    }

    /// <summary>
    ///  The user chose Quit (menu, Dock, logout): the application decides, like when its main window is closed. The
    ///  normal windows are asked to close; termination itself is canceled (the application exits when its main form
    ///  closes and <c>Main</c> returns).
    /// </summary>
    internal void OnQuitRequested()
    {
        foreach (MacWindow window in _windows.ToArray())
        {
            if (window.Kind == PlatformWindowKind.Normal && window.Visible && !window.IsDisposed)
            {
                if (!window.Sink.OnCloseRequested())
                {
                    break;
                }
            }
        }
    }

    public IPlatformWindow CreateWindow(PlatformWindowOptions options, IPlatformWindowSink sink)
    {
        using AutoreleasePool pool = new();
        MacWindow window = new(this, options, sink);
        _windows.Add(window);
        return window;
    }

    internal void Remove(MacWindow window) => _windows.Remove(window);

    /// <summary>Activates the application the first time a window is shown (an executable started from a terminal is not active).</summary>
    internal void ActivateOnce()
    {
        if (!_activated)
        {
            _activated = true;
            ObjC.SendBool(_app, "activateIgnoringOtherApps:", true);
        }
    }

    public void ProcessEvents(TimeSpan? timeout)
    {
        using (AutoreleasePool pool = new())
        {
            nint until = timeout is null
                ? ObjC.Send(ObjC.Class("NSDate"), "distantFuture")
                : timeout.Value <= TimeSpan.Zero
                    ? ObjC.Send(ObjC.Class("NSDate"), "distantPast")
                    : DateFromNow(timeout.Value.TotalSeconds);
            nint ev = NextEvent(until);
            if (ev != 0)
            {
                Dispatch(ev);
            }
        }

        // Then everything already queued, without waiting (bounded so that a flood cannot starve the caller).
        for (int i = 0; i < 1000; i++)
        {
            using AutoreleasePool pool = new();
            nint ev = NextEvent(ObjC.Send(ObjC.Class("NSDate"), "distantPast"));
            if (ev == 0)
            {
                break;
            }

            Dispatch(ev);
        }
    }

    private static nint DateFromNow(double seconds)
        => ((delegate* unmanaged<nint, nint, double, nint>)ObjC.MsgSend)(ObjC.Class("NSDate"), ObjC.Sel("dateWithTimeIntervalSinceNow:"), seconds);

    /// <summary><c>-[NSApplication nextEventMatchingMask:NSEventMaskAny untilDate:inMode:dequeue:YES]</c>, which also runs the main run loop.</summary>
    internal nint NextEvent(nint until, ulong mask = ulong.MaxValue, nint mode = 0)
        => ((delegate* unmanaged<nint, nint, ulong, nint, nint, byte, nint>)ObjC.MsgSend)(
            _app,
            ObjC.Sel("nextEventMatchingMask:untilDate:inMode:dequeue:"),
            mask,
            until,
            mode != 0 ? mode : _defaultMode,
            1);

    private void Dispatch(nint ev)
    {
        if ((ulong)ObjC.Send(ev, "type") == ApplicationDefinedEvent && (short)ObjC.Send(ev, "subtype") == WakeupSubtype)
        {
            Interlocked.Exchange(ref _wakeupPending, 0);
            return;
        }

        ObjC.Send(_app, "sendEvent:", ev);
        RethrowPending();
    }

    /// <summary>
    ///  An exception thrown by WinForms-NT code called from AppKit (an event handler run by a mouse click) cannot
    ///  unwind through the native frames: it is kept and thrown again when control is back in managed code, so that the
    ///  message loop handles it as on the other platforms (Application.ThreadException).
    /// </summary>
    internal void Fail(Exception exception) => _pendingException ??= ExceptionDispatchInfo.Capture(exception);

    internal void RethrowPending()
    {
        ExceptionDispatchInfo? pending = _pendingException;
        if (pending is not null)
        {
            _pendingException = null;
            pending.Throw();
        }
    }

    public void Wakeup()
    {
        if (_disposed || Interlocked.Exchange(ref _wakeupPending, 1) != 0)
        {
            return;
        }

        // -[NSApplication postEvent:atStart:] may be called from any thread.
        using AutoreleasePool pool = new();
        nint ev = ((delegate* unmanaged<nint, nint, ulong, CGPoint, ulong, double, nint, nint, short, nint, nint, nint>)ObjC.MsgSend)(
            ObjC.Class("NSEvent"),
            ObjC.Sel("otherEventWithType:location:modifierFlags:timestamp:windowNumber:context:subtype:data1:data2:"),
            ApplicationDefinedEvent,
            default,
            0,
            0,
            0,
            0,
            WakeupSubtype,
            0,
            0);
        ((delegate* unmanaged<nint, nint, nint, byte, void>)ObjC.MsgSend)(_app, ObjC.Sel("postEvent:atStart:"), ev, 0);
    }

    /// <summary>The height of the primary screen (the one with the menu bar), the reference of the coordinate flip.</summary>
    internal static double PrimaryHeight
    {
        get
        {
            nint screens = ObjC.Send(ObjC.Class("NSScreen"), "screens");
            if (screens == 0 || ObjC.Send(screens, "count") == 0)
            {
                return 0;
            }

            return ObjC.SendReturnRect(ObjC.Send(screens, "objectAtIndex:", 0), "frame").Height;
        }
    }

    public IReadOnlyList<PlatformScreen> GetScreens()
    {
        using AutoreleasePool pool = new();
        List<PlatformScreen> result = [];
        nint screens = ObjC.Send(ObjC.Class("NSScreen"), "screens");
        nint count = screens == 0 ? 0 : ObjC.Send(screens, "count");
        double primaryHeight = PrimaryHeight;
        for (nint i = 0; i < count; i++)
        {
            nint screen = ObjC.Send(screens, "objectAtIndex:", i);
            Rectangle bounds = MacGeometry.ToLogical(ObjC.SendReturnRect(screen, "frame"), primaryHeight);
            Rectangle working = MacGeometry.ToLogical(ObjC.SendReturnRect(screen, "visibleFrame"), primaryHeight);
            string name = ObjC.RespondsTo(screen, "localizedName")
                ? ObjC.ToManagedString(ObjC.Send(screen, "localizedName")) ?? $"DISPLAY{i + 1}"
                : $"DISPLAY{i + 1}";
            float scale = (float)ObjC.SendReturnDouble(screen, "backingScaleFactor");
            result.Add(new PlatformScreen(name, bounds, working, i == 0, 32, scale > 0 ? scale : 1f));
        }

        if (result.Count == 0)
        {
            result.Add(new PlatformScreen("DISPLAY1", new Rectangle(0, 0, 1440, 900), new Rectangle(0, 25, 1440, 875), true, 32, 2f));
        }

        return result;
    }

    public Point GetCursorPosition()
    {
        using AutoreleasePool pool = new();
        return MacGeometry.ToLogical(ObjC.SendReturnPoint(ObjC.Class("NSEvent"), "mouseLocation"), PrimaryHeight);
    }

    public MouseButtons GetMouseButtons() => MacGeometry.Buttons((nuint)ObjC.Send(ObjC.Class("NSEvent"), "pressedMouseButtons"));

    public Keys GetModifierKeys() => MacGeometry.Modifiers((ulong)ObjC.Send(ObjC.Class("NSEvent"), "modifierFlags"));

    public bool IsKeyLocked(Keys key)
        => key == Keys.CapsLock && ((ulong)ObjC.Send(ObjC.Class("NSEvent"), "modifierFlags") & MacGeometry.CapsLockFlag) != 0;

    public void Beep() => MacNative.NSBeep();

    /// <summary>Opens a URL, or a file with its application (<c>-[NSWorkspace openURL:]</c>).</summary>
    public bool OpenUri(string target)
    {
        if (string.IsNullOrWhiteSpace(target))
        {
            return false;
        }

        using AutoreleasePool pool = new();
        nint url = Uri.TryCreate(target, UriKind.Absolute, out Uri? uri) && !uri.IsFile
            ? ObjC.Send(ObjC.Class("NSURL"), "URLWithString:", ObjC.NSString(target))
            : ObjC.Send(ObjC.Class("NSURL"), "fileURLWithPath:", ObjC.NSString(uri?.IsFile == true ? uri.LocalPath : target));
        return url != 0 && ObjC.SendReturnBool(ObjC.Send(ObjC.Class("NSWorkspace"), "sharedWorkspace"), "openURL:", url);
    }

    // -----------------------------------------------------------------------------------------------------------
    // Drag source
    // -----------------------------------------------------------------------------------------------------------

    private bool _dragging;
    private nuint? _dragResult;

    /// <summary>Drags to other applications run as AppKit dragging sessions.</summary>
    public IPlatformDragSource? DragSource => this;

    /// <summary>The operations the current drag allows (<c>NSDragOperation</c>).</summary>
    internal nuint DragOperationMask { get; private set; }

    internal void OnDragEnded(nuint operation)
    {
        if (_dragging)
        {
            _dragResult = operation;
            Wakeup();
        }
    }

    /// <summary>
    ///  Starts an AppKit dragging session from the window of the mouse event being handled (WinForms starts a drag from
    ///  a mouse move with the button down) and runs the event loop until the session ends: the windows of the
    ///  application are drop targets during the drag, as are other applications.
    /// </summary>
    public DragDropEffects DoDragDrop(PlatformDataContent data, DragDropEffects allowedEffects, Func<DragDropEffects, bool>? giveFeedback)
    {
        if (_dragging || data.IsEmpty || allowedEffects == DragDropEffects.None)
        {
            return DragDropEffects.None;
        }

        using AutoreleasePool pool = new();
        nint ev = ObjC.Send(_app, "currentEvent");
        nint nsWindow = ev == 0 ? 0 : ObjC.Send(ev, "window");
        if (ObjC.Send(ObjC.Class("NSEvent"), "pressedMouseButtons") == 0
            || nsWindow == 0
            || !MacClasses.Windows.TryGetValue(nsWindow, out MacWindow? window)
            || window.IsDisposed)
        {
            // No button is down (or the event is not one of a window of the application): nothing to drag.
            return DragDropEffects.None;
        }

        // One dragging item per writer, stacked under the mouse with a generic image.
        nint writers = MacClipboard.Writers(data);
        nint items = ObjC.Send(ObjC.Class("NSMutableArray"), "array");
        CGPoint inWindow = ObjC.SendReturnPoint(ev, "locationInWindow");
        CGPoint inView = ObjC.SendPointObjectReturnPoint(window.View, "convertPoint:fromView:", inWindow, 0);
        nint image = DragImage(data);
        nint count = ObjC.Send(writers, "count");
        for (nint i = 0; i < count; i++)
        {
            nint item = ObjC.Send(ObjC.Send(ObjC.Send(ObjC.Class("NSDraggingItem"), "alloc"), "initWithPasteboardWriter:", ObjC.Send(writers, "objectAtIndex:", i)), "autorelease");
            CGRect frame = new(inView.X - 16 + (i * 4), inView.Y - 16 - (i * 4), 32, 32);
            ((delegate* unmanaged<nint, nint, CGRect, nint, void>)ObjC.MsgSend)(item, ObjC.Sel("setDraggingFrame:contents:"), frame, image);
            ObjC.Send(items, "addObject:", item);
        }

        DragOperationMask = MacGeometry.ToOperationMask(allowedEffects);
        _dragging = true;
        _dragResult = null;
        try
        {
            nint session = ObjC.Send(window.View, "beginDraggingSessionWithItems:event:source:", items, ev, window.View);
            if (session == 0)
            {
                return DragDropEffects.None;
            }

            ObjC.SendBool(session, "setAnimatesToStartingPositionsOnCancelOrFail:", true);

            // The session runs while the application takes events; it reports its end to the view (the source).
            long released = 0;
            while (_dragResult is null)
            {
                ProcessEvents(TimeSpan.FromMilliseconds(100));

                // A session that never started (the button was released before AppKit picked it up) ends here.
                if (ObjC.Send(ObjC.Class("NSEvent"), "pressedMouseButtons") == 0)
                {
                    released = released == 0 ? Environment.TickCount64 : released;
                    if (Environment.TickCount64 - released > 2000)
                    {
                        break;
                    }
                }
                else
                {
                    released = 0;
                }
            }

            DragDropEffects effect = MacGeometry.ToEffects(_dragResult ?? 0) & allowedEffects;
            return effect;
        }
        finally
        {
            _dragging = false;
            DragOperationMask = 0;
        }
    }

    /// <summary>The image dragged under the mouse: the icon of the first file, else a generic document icon.</summary>
    private static nint DragImage(PlatformDataContent data)
    {
        nint workspace = ObjC.Send(ObjC.Class("NSWorkspace"), "sharedWorkspace");
        if (data.Files is { Count: > 0 } files)
        {
            return ObjC.Send(workspace, "iconForFile:", ObjC.NSString(files[0]));
        }

        return ObjC.Send(ObjC.Class("NSImage"), "imageNamed:", ObjC.NSString("NSMultipleDocuments"));
    }

    /// <summary>The WKWebView host of System.Windows.Forms.WebView.Mac, in the window's content view.</summary>
    public IPlatformWebView? CreateWebView(IPlatformWindow host)
    {
        if (host is not MacWindow window || string.Equals(NativeUI.WebView, "None", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return WKWebViewHost.Create(host, window.NativeHandle, Wakeup);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _frameClock?.Dispose();
        _frameClock = null;
        foreach (MacWindow window in _windows.ToArray())
        {
            window.Dispose();
        }

        if (Current == this)
        {
            Current = null;
        }
    }
}
