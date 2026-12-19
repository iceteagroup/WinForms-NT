// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using CoreAnimation;
using CoreFoundation;
using Foundation;
using UIKit;

// The backend's entry point: NTPlatform finds it by this attribute (docs/ARCHITECTURE.md, "Choosing the platform").
[assembly: System.Windows.Forms.Platform.WinFormsPlatform(typeof(System.Windows.Forms.Platform.iOS.IOSPlatform))]

namespace System.Windows.Forms.Platform.iOS;

/// <summary>
///  The WinForms-NT platform for iOS and iPadOS. Like Android, the platform has a single screen: the
///  <see cref="WinFormsView"/> of the root view controller. Normal and owned windows (forms, dialogs) always cover its
///  safe area (their requested position and size are ignored, like a mobile window manager would); popups (menus,
///  dropdowns) and tooltips are drawn above them at their bounds. Each window is a <see cref="CALayer"/> whose contents
///  are the window's back buffer.
/// </summary>
/// <remarks>
///  <para>
///  Coordinates are logical units: UIKit points, which are 96-DPI WinForms pixels, so a form designed for 96 DPI keeps
///  its layout; the windows report the screen scale (2 or 3) as their <see cref="IPlatformWindow.Scale"/> and
///  WinForms-NT renders their back buffers at device resolution.
///  </para>
///  <para>
///  Windows Forms runs on the main thread (UIKit objects may only be used there). The message loop runs the main run
///  loop (<c>CFRunLoopRunInMode</c>, like SDL on iOS), so modal loops (<see cref="Form.ShowDialog()"/>,
///  <see cref="MessageBox"/>) keep UIKit alive: touches, the keyboard, animations and the system sheets work while a
///  dialog waits. UIKit callbacks (touches, keyboard, lifecycle) are queued and delivered by
///  <see cref="ProcessEvents"/>. While the application is in the background, timers do not run.
///  </para>
/// </remarks>
public sealed partial class IOSPlatform : IPlatform
{
    private readonly Queue<Action> _events = new();
    private readonly object _lock = new();
    private readonly List<IOSWindow> _windows = [];
    private readonly IOSClipboard _clipboard = new();
    private PlatformMetrics _metrics;
    private Point _cursor;
    private MouseButtons _buttons;
    private Keys _modifiers;
    private bool _paused;
    private bool _inRunLoop;
    private int _wakeupPosted;
    private NFloat _keyboardHeight;
    private bool _flushPosted;

    /// <summary>
    ///  The backend's entry point for <see cref="WinFormsPlatformAttribute"/>: the iOS platform is created by
    ///  <see cref="WinFormsApplicationDelegate"/> with its view controller, which sets it with
    ///  <see cref="System.Windows.Forms.Application.SetPlatform"/>; created otherwise it cannot run.
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">Always: start the application from a WinFormsApplicationDelegate.</exception>
    public IOSPlatform()
        => throw new PlatformNotSupportedException("WinForms-NT: the iOS platform is created by WinFormsApplicationDelegate; start the application from an application delegate derived from it.");

    internal IOSPlatform(WinFormsViewController controller)
    {
        // A finger dragged past the end of the content pulls it (IOSPlatform.Touch.cs ends the pull when the finger is
        // lifted and stops a fling at the end).
        NTOverscroll.Supported = true;
        Controller = controller;
        View = controller.WinFormsView;
        TextInput = new IOSTextInput(this);
        View.Platform = this;
        _metrics = CreateMetrics(controller.TraitCollection);
        InstallDragAndDrop();

        // The user interface language (the first preferred language) and the formats (the current locale: language and
        // region) of the user; again when the region or the language changed, then SystemEvents.UserPreferenceChanged.
        ApplyCulture();
        NSNotificationCenter.DefaultCenter.AddObserver(NSLocale.CurrentLocaleDidChangeNotification, _ => Post(() =>
        {
            ApplyCulture();
            System.Windows.Forms.Platform.PlatformEvents.OnUserPreferenceChanged(Microsoft.Win32.UserPreferenceCategory.Locale);
        }));
    }

    private static void ApplyCulture()
        => System.Windows.Forms.Platform.PlatformCulture.Apply(
            NSLocale.PreferredLanguages is { Length: > 0 } languages ? languages[0] : null,
            NSLocale.CurrentLocale.Identifier);

    /// <summary>The root view controller.</summary>
    internal WinFormsViewController Controller { get; }

    /// <summary>The view that shows the windows.</summary>
    internal WinFormsView View { get; }

    /// <summary>The document the keyboard edits (UITextInput): a mirror of the focused text editor.</summary>
    internal IOSTextInput TextInput { get; }

    /// <inheritdoc/>
    public string Name => "iOS";

    /// <summary>The screen scale: surface pixels per logical unit (point).</summary>
    public float Scale
    {
        get
        {
            NFloat scale = View.Window?.Screen?.Scale ?? UIScreen.MainScreen.Scale;
            return scale > 0 ? (float)scale : 1f;
        }
    }

    /// <summary>The screen in logical units: the size of the view.</summary>
    public Size ScreenSize
    {
        get
        {
            CoreGraphics.CGRect bounds = View.Bounds;
            return new Size(Math.Max(1, (int)bounds.Width), Math.Max(1, (int)bounds.Height));
        }
    }

    /// <summary>
    ///  The safe area of the screen, in logical units: the part not covered by the status bar, the home indicator,
    ///  the sensor housing or the keyboard. Full-screen windows are laid out in it, so the focused text box stays
    ///  visible above the keyboard.
    /// </summary>
    public Rectangle WorkingArea => NTSafeArea.WorkingArea(ScreenSize, SafeAreaInsets, (int)Math.Ceiling((double)_keyboardHeight));

    /// <summary>The safe area insets of the view (status bar, sensor housing, home indicator), in logical units.</summary>
    public Padding SafeAreaInsets
    {
        get
        {
            UIEdgeInsets insets = View.SafeAreaInsets;
            return new Padding((int)Math.Ceiling((double)insets.Left), (int)Math.Ceiling((double)insets.Top),
                (int)Math.Ceiling((double)insets.Right), (int)Math.Ceiling((double)insets.Bottom));
        }
    }

    /// <inheritdoc/>
    public IPlatformClipboard Clipboard => _clipboard;

    /// <summary>Mobile-style scroll bars: thin overlay indicators that take no space and show while content scrolls.</summary>
    public bool PrefersOverlayScrollBars => true;

    /// <inheritdoc/>
    public PlatformMetrics Metrics => _metrics;

    /// <summary>Visible windows, bottom to top.</summary>
    internal IReadOnlyList<IOSWindow> VisibleWindows => [.. _windows.Where(w => w.Visible)];

    /// <summary>The topmost visible normal or owned window (the one that fills the screen).</summary>
    internal IOSWindow? TopFullScreenWindow => VisibleWindows.LastOrDefault(w => w.IsFullScreen);

    private static PlatformMetrics CreateMetrics(UITraitCollection? traits) => new()
    {
        MousePresent = false,
        MouseWheelPresent = false,
        MouseButtonsCount = 1,
        // A finger is less precise than a mouse.
        DoubleClickSize = new Size(24, 24),
        DragSize = new Size(8, 8),
        ComputerName = UIDevice.CurrentDevice.Name ?? "iOS",
        UserName = "mobile",
        UserDomainName = "ios",
        PrefersDarkMode = traits?.UserInterfaceStyle == UIUserInterfaceStyle.Dark,
    };

    // ---------------------------------------------------------------------------------------------------------
    // The message loop
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Runs Windows Forms on the main thread: <paramref name="initialize"/>, then <paramref name="started"/> once the
    ///  view has its size, then the message loop, forever. Called from a run loop timer after launch (not from a
    ///  dispatch block, so that the nested run loop still drains the main dispatch queue).
    /// </summary>
    internal void Run(Action initialize, Action started)
    {
        NTDispatcher.EnsureUIThread();

        // The main thread has UIKit's context (it would run continuations from run loop callbacks): await continues in
        // the WinForms queue instead.
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        try
        {
            initialize();
        }
        catch (Exception ex)
        {
            Log(ex.ToString());
        }

        // The view has its final bounds and safe area after the first layout pass.
        for (int i = 0; i < 50 && View.Bounds.Width < 1; i++)
        {
            NTDispatcher.RunOnce(TimeSpan.FromMilliseconds(20));
        }

        Post(started);
        while (true)
        {
            try
            {
                NTDispatcher.RunOnce(null);
            }
            catch (Exception ex)
            {
                Log(ex.ToString());
            }
        }
    }

    internal static void Log(string message) => Console.WriteLine($"WinFormsNT: {message}");

    /// <inheritdoc/>
    public IPlatformWindow CreateWindow(PlatformWindowOptions options, IPlatformWindowSink sink)
    {
        IOSWindow window = new(this, options, sink);
        _windows.Add(window);
        return window;
    }

    internal void Remove(IOSWindow window)
    {
        _windows.Remove(window);
        OnWindowsChanged();
    }

    internal void BringToFront(IOSWindow window)
    {
        _windows.Remove(window);
        _windows.Add(window);
    }

    /// <summary>A window was shown, hidden or closed: the layers, the title and the text input follow.</summary>
    internal void OnWindowsChanged()
    {
        ScheduleFlush();
        UpdateTextInput();
        if (IOSAccessibility.Engaged)
        {
            // VoiceOver reads the new top window (a dialog, a page) from its first element.
            UIAccessibility.PostNotification(UIAccessibilityPostNotification.ScreenChanged, null);
        }
    }

    /// <summary>Queues an event to be delivered on the UI thread from <see cref="ProcessEvents"/>.</summary>
    internal void Post(Action platformEvent)
    {
        lock (_lock)
        {
            _events.Enqueue(platformEvent);
        }

        if (_inRunLoop || !NSThread.IsMain)
        {
            Wakeup();
        }
    }

    /// <summary>
    ///  Waits for an event (or the next timer, unless the application is in the background) by running the main run
    ///  loop, then delivers the queued events. Before waiting, the windows that were presented get their new contents.
    /// </summary>
    public void ProcessEvents(TimeSpan? timeout)
    {
        Flush();
        if (!HasEvents)
        {
            double seconds = _paused || timeout is null ? 1e6 : Math.Max(0, timeout.Value.TotalSeconds);
            _inRunLoop = true;
            try
            {
                // Returns after a source was handled (touch, keyboard, a dispatched block, Wakeup) or at the timeout.
                CFRunLoop.Main.RunInMode(CFRunLoop.ModeDefault, seconds, true);
            }
            finally
            {
                _inRunLoop = false;
            }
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

    private bool HasEvents
    {
        get
        {
            lock (_lock)
            {
                return _events.Count > 0;
            }
        }
    }

    /// <summary>Makes the run loop return (from any thread).</summary>
    public void Wakeup()
    {
        // A block on the main queue is a run loop source: CFRunLoopRunInMode returns after it.
        if (Interlocked.Exchange(ref _wakeupPosted, 1) == 0)
        {
            DispatchQueue.MainQueue.DispatchAsync(() => Interlocked.Exchange(ref _wakeupPosted, 0));
        }
    }

    /// <summary>Runs <paramref name="action"/> on the main thread later (outside of the current callback).</summary>
    internal static void RunOnMainThread(Action action) => DispatchQueue.MainQueue.DispatchAsync(action);

    /// <summary>Runs <paramref name="action"/> on the UI thread after <paramref name="milliseconds"/>; returns the timer.</summary>
    internal NSTimer Schedule(double milliseconds, Action action)
        => NSTimer.CreateScheduledTimer(milliseconds / 1000.0, false, _ => Post(action));

    /// <inheritdoc/>
    public IReadOnlyList<PlatformScreen> GetScreens()
    {
        Rectangle bounds = new(Point.Empty, ScreenSize);
        return [new PlatformScreen("IOS", bounds, WorkingArea, true, 32, Scale)];
    }

    /// <inheritdoc/>
    public Point GetCursorPosition() => _cursor;

    /// <inheritdoc/>
    public MouseButtons GetMouseButtons() => _buttons;

    /// <inheritdoc/>
    public Keys GetModifierKeys() => _modifiers;

    /// <inheritdoc/>
    public bool IsKeyLocked(Keys key) => false;

    /// <summary>A light haptic tap (there is no system beep on phones).</summary>
    public void Beep() => Haptic();

    private static void Haptic()
    {
        try
        {
            using UIImpactFeedbackGenerator generator = new(UIImpactFeedbackStyle.Light);
            generator.ImpactOccurred();
        }
        catch (Exception)
        {
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Web views (WebBrowser, WebView2)
    // ---------------------------------------------------------------------------------------------------------

    private readonly List<IOSWebView> _webViews = [];

    /// <summary>
    ///  Creates a <c>WKWebView</c> above the view, placed on the control (see <see cref="IOSWebView"/>). Set the
    ///  environment variable WINFORMSNT_WEBVIEW=None (NativeUI.WebView) to disable web views.
    /// </summary>
    public IPlatformWebView? CreateWebView(IPlatformWindow host)
    {
        if (host is not IOSWindow window || NativeUI.WebViewIs("None"))
        {
            return null;
        }

        IOSWebView view = new(this, window);
        _webViews.Add(view);
        return view;
    }

    internal void UnregisterWebView(IOSWebView view) => _webViews.Remove(view);

    /// <summary>The windows were flushed (shown, hidden, moved, a popup opened): the web views follow.</summary>
    private void UpdateWebViews()
    {
        foreach (IOSWebView view in _webViews.ToArray())
        {
            view.UpdatePlacement();
        }
    }

    /// <summary>Opens URLs (and mailto:, tel:, maps: links) with <c>UIApplication.open</c>.</summary>
    public bool OpenUri(string target)
    {
        if (!Uri.TryCreate(target, UriKind.Absolute, out Uri? uri) || uri.IsFile)
        {
            return false;
        }

        NSUrl? url = NSUrl.FromString(uri.AbsoluteUri);
        if (url is null || !UIApplication.SharedApplication.CanOpenUrl(url))
        {
            Log($"No application opens {target}");
            return false;
        }

        UIApplication.SharedApplication.OpenUrl(url, new UIApplicationOpenUrlOptions(), null);
        return true;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
    }

    // ---------------------------------------------------------------------------------------------------------
    // Application lifecycle (called on the main thread by WinFormsApplicationDelegate and the view controller)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>iOS warns of low memory: on the WinForms thread, the windows free their spare frame buffers. No collection is forced.</summary>
    internal void OnMemoryWarning() => Post(() =>
    {
        foreach (IOSWindow window in _windows)
        {
            window.ClearPool();
        }
    });

    internal void OnPause()
    {
        _paused = true;
        Post(CancelTouch);
    }

    internal void OnResume()
    {
        _paused = false;
        Post(() =>
        {
            foreach (IOSWindow window in VisibleWindows)
            {
                window.Sink.OnExposed();
            }
        });
    }

    /// <summary>Light/dark mode or the display scale changed.</summary>
    internal void OnTraitsChanged(UITraitCollection traits)
    {
        bool wasDark = _metrics.PrefersDarkMode;
        _metrics = CreateMetrics(traits);
        View.BackgroundColor = BackgroundColor;
        float scale = Scale;
        Post(() =>
        {
            if (_metrics.PrefersDarkMode != wasDark)
            {
                Application.NTOnSystemColorModeChanged();
                ApplySystemBars();
            }

            foreach (IOSWindow window in VisibleWindows)
            {
                if (Math.Abs(window.LastScale - scale) > 0.001f)
                {
                    window.Sink.OnScaleChanged(scale);
                }
            }
        });
    }

    /// <summary>The view size or its safe area changed (rotation, split view, status bar): full-screen windows follow.</summary>
    internal void OnLayoutChanged() => Post(FitWindows);

    /// <summary>The keyboard covers <paramref name="height"/> points at the bottom of the view.</summary>
    internal void OnKeyboardHeightChanged(NFloat height)
    {
        if (Math.Abs((double)(height - _keyboardHeight)) < 0.5)
        {
            return;
        }

        _keyboardHeight = height;
        Post(() =>
        {
            FitWindows();

            // The window shrank above the keyboard: scroll the edited control into view.
            if (height > 0 && TopFullScreenWindow?.TopLevel is { IsTextEditing: true } top)
            {
                top.ScrollFocusedControlIntoView();
            }
        });
    }

    private void FitWindows()
    {
        foreach (IOSWindow window in VisibleWindows)
        {
            if (window.IsFullScreen)
            {
                window.FitScreen();
            }
        }

        ScheduleFlush();
    }

    /// <summary>
    ///  Closes the last opened popup (menu, dropdown), else asks the top window to close (a dialog closes with Cancel).
    ///  The edge swipe from the left (the iOS back gesture) and the Escape key of a hardware keyboard do this.
    /// </summary>
    internal bool OnBack()
    {
        IOSWindow? top = TopFullScreenWindow;
        if (top is null)
        {
            return false;
        }

        Post(() =>
        {
            CancelTouch();
            if (NTPopupManager.CloseTopPopup())
            {
                return;
            }

            // The main form stays: iOS applications do not quit.
            if (VisibleWindows.Count(w => w.IsFullScreen) > 1)
            {
                top.Sink.OnCloseRequested();
            }
        });
        return true;
    }

    /// <summary>The color behind the windows (visible only around them, or while the first frame renders).</summary>
    internal UIColor BackgroundColor => _metrics.PrefersDarkMode ? UIColor.FromRGB(0x20, 0x20, 0x20) : UIColor.White;

    // ---------------------------------------------------------------------------------------------------------
    // Layers
    // ---------------------------------------------------------------------------------------------------------

    internal void ScheduleFlush()
    {
        if (_flushPosted)
        {
            return;
        }

        _flushPosted = true;
        Post(Flush);
    }

    /// <summary>
    ///  Gives the visible windows their layers, bottom to top, at their bounds, with the contents they presented.
    ///  Main thread, without implicit animations.
    /// </summary>
    internal void Flush()
    {
        _flushPosted = false;
        if (_keyboardRequested)
        {
            // A repaint may come from a change of the edited text: the keyboard's document follows it.
            TextInput.Synchronize();
        }

        CATransaction.Begin();
        CATransaction.DisableActions = true;
        try
        {
            UpdateStatusBarLayer();
            CALayer root = View.Layer;
            bool firstFrame = FirstFrameUtc is null;
            int index = StatusBarLayerCount;
            foreach (IOSWindow window in _windows)
            {
                if (!window.Visible)
                {
                    window.Layer.Hidden = true;
                    continue;
                }

                window.UpdateLayer();
                if (window.Layer.SuperLayer != root)
                {
                    root.AddSublayer(window.Layer);
                }

                root.InsertSublayer(window.Layer, index++);
                window.Layer.Hidden = false;
                if (firstFrame && window.IsFullScreen && window.Layer.Contents is not null)
                {
                    firstFrame = false;
                    OnFirstFrame();
                }
            }
        }
        finally
        {
            CATransaction.Commit();
        }

        UpdateWebViews();
    }

    // ---------------------------------------------------------------------------------------------------------
    // Startup time
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>When the first form was handed to Core Animation (UTC), or <see langword="null"/> before.</summary>
    public static DateTime? FirstFrameUtc { get; private set; }

    /// <summary>The time from the start of the process to the first frame, when the process start time is known.</summary>
    public static TimeSpan? TimeToFirstFrame { get; private set; }

    /// <summary>The time from the creation of the application delegate (managed code running) to the first frame.</summary>
    public static TimeSpan? ManagedTimeToFirstFrame { get; private set; }

    /// <summary>How managed code runs: "JIT", "interpreter enabled" (all or some assemblies interpreted) or "AOT only".</summary>
    public static string CodeExecution
        => System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeCompiled ? "JIT"
            : System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported ? "interpreter enabled" : "AOT only";

    private static void OnFirstFrame()
    {
        DateTime now = DateTime.UtcNow;
        FirstFrameUtc = now;
        ManagedTimeToFirstFrame = WinFormsApplicationDelegate.SinceCreated;
        try
        {
            TimeToFirstFrame = now - System.Diagnostics.Process.GetCurrentProcess().StartTime.ToUniversalTime();
        }
        catch (Exception)
        {
            // The process start time is not available.
        }

        string total = TimeToFirstFrame is { } t ? $"{t.TotalMilliseconds:F0} ms after the process started, " : string.Empty;
        Log($"first frame: {total}{ManagedTimeToFirstFrame?.TotalMilliseconds:F0} ms after the application delegate was created ({CodeExecution})");
    }

    // ---------------------------------------------------------------------------------------------------------
    // Automation (UI tests, the smoke mode of the samples)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Simulates a finger that touches <paramref name="location"/> (logical screen coordinates) for
    ///  <paramref name="holdMilliseconds"/>: a tap, or a long press when held 450 ms or more. Goes through the same
    ///  path as real touches.
    /// </summary>
    public void SimulateTap(Point location, int holdMilliseconds = 60)
    {
        long now = (long)(NSProcessInfo.ProcessInfo.SystemUptime * 1000);
        OnTouch(new IOSTouchSample(IOSTouchAction.Down, location.X, location.Y, 1, location.X, location.Y, now));
        NSTimer.CreateScheduledTimer(holdMilliseconds / 1000.0, false, _ =>
            OnTouch(new IOSTouchSample(IOSTouchAction.Up, location.X, location.Y, 1, location.X, location.Y, now + holdMilliseconds)));
    }

    /// <summary>Simulates text typed on the keyboard (a new line is the return key), through <c>UITextInput.insertText</c>.</summary>
    public void SimulateTyping(string text) => View.InsertText(text);

    /// <summary>
    ///  Simulates an input method composition (<c>UITextInput.setMarkedText:selectedRange:</c>, as the Japanese or Chinese
    ///  keyboards send it): <paramref name="markedText"/> with its cursor and target clause.
    /// </summary>
    public void SimulateMarkedText(string markedText, int cursor, int selectionLength = 0)
        => View.SetMarkedText(markedText, new NSRange(cursor, selectionLength));

    /// <summary>Simulates the delete key of the keyboard (<c>UITextInput.deleteBackward</c>) <paramref name="count"/> times.</summary>
    public void SimulateDeleteBackward(int count = 1)
    {
        for (int i = 0; i < count; i++)
        {
            View.DeleteBackward();
        }
    }

    /// <summary>Simulates the commit of the composition (<c>UITextInput.unmarkText</c>).</summary>
    public void SimulateUnmarkText() => View.UnmarkText();

    /// <summary>Simulates an auto-correction or a dictation result (<c>UITextInput.replaceRange:withText:</c>).</summary>
    public void SimulateReplaceText(int start, int end, string text) => View.ReplaceText(new IOSTextRange(start, end), text);

    /// <summary>The keyboard's document: the text, the selection and the marked text range (-1 without marked text).</summary>
    public (string Text, int SelectionStart, int SelectionLength, int MarkedStart, int MarkedLength) TextInputState
        => (TextInput.Text, TextInput.SelectionStart, TextInput.SelectionLength, TextInput.MarkedStart, TextInput.MarkedLength);

    /// <summary>The caret rectangle UIKit gets for <paramref name="index"/> of the keyboard's document (logical screen units).</summary>
    public RectangleF TextInputCaretRect(int index)
    {
        CoreGraphics.CGRect rect = View.GetCaretRectForPosition(new IOSTextPosition(index));
        return new RectangleF((float)rect.X, (float)rect.Y, (float)rect.Width, (float)rect.Height);
    }

    /// <summary>The languages of the keyboards the user enabled (<c>UITextInputMode.activeInputModes</c>).</summary>
    public string[] KeyboardLanguages => [.. UITextInputMode.ActiveInputModes.Select(m => m.PrimaryLanguage ?? "?")];

    /// <summary>
    ///  The language of the keyboard to show for text input (for example <c>ja-JP</c> or <c>zh-Hans</c>), when the user
    ///  enabled such a keyboard; <see langword="null"/> (the default) shows the keyboard the user chose last.
    /// </summary>
    public string? PreferredKeyboardLanguage
    {
        get => View.PreferredInputLanguage;
        set
        {
            View.PreferredInputLanguage = value;
            if (View.IsFirstResponder)
            {
                View.ReloadInputViews();
            }
        }
    }

    /// <summary>The language of the keyboard shown (<c>textInputMode.primaryLanguage</c>), or <see langword="null"/>.</summary>
    public string? CurrentKeyboardLanguage => View.TextInputMode?.PrimaryLanguage;

    /// <summary>Shows the system edit menu at <paramref name="location"/> (logical screen coordinates), as a long press does.</summary>
    public void ShowEditMenu(Point location) => View.ShowEditMenu(new CoreGraphics.CGPoint(location.X, location.Y));

    /// <summary>Whether the system edit menu is shown.</summary>
    public bool IsEditMenuVisible => View.IsEditMenuVisible;

    /// <summary>Hides the system edit menu.</summary>
    public void HideEditMenu() => View.HideEditMenu();

    /// <summary>Runs a standard edit action of the edit menu (<c>cut:</c>, <c>copy:</c>, <c>paste:</c>, <c>select:</c>, <c>selectAll:</c>) if it applies.</summary>
    public bool PerformEditAction(string action)
    {
        if (!TextInput.CanPerform(action))
        {
            return false;
        }

        TextInput.Perform(action);
        return true;
    }

    /// <summary>
    ///  Dismisses the system sheet or picker presented by a device feature (share sheet, photo or document picker, date
    ///  picker...) as if the user cancelled it. Returns whether one was presented.
    /// </summary>
    public bool DismissPresented() => DeviceFeatures.DismissPresented();

    /// <summary>Whether a system sheet or picker is presented above the forms.</summary>
    public bool IsPresenting => Controller.PresentedViewController is not null;

    /// <summary>Whether the on-screen keyboard was asked to show (the view is the text input client).</summary>
    public bool IsKeyboardRequested => View.IsFirstResponder;

    // ---------------------------------------------------------------------------------------------------------
    // Screenshots
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Renders the view (the windows as the user sees them, with the status bar background) to a PNG image at the
    ///  screen scale. System sheets presented above the view are not included.
    /// </summary>
    public byte[] CaptureScreen()
    {
        Flush();
        CoreGraphics.CGRect bounds = View.Bounds;
        UIGraphicsImageRendererFormat format = UIGraphicsImageRendererFormat.DefaultFormat;
        format.Scale = Scale;
        using UIGraphicsImageRenderer renderer = new(bounds.Size, format);
        using NSData png = renderer.CreatePng(context => View.Layer.RenderInContext(context.CGContext));
        return png.ToArray();
    }
}
