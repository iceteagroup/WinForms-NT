// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using AActivity = Android.App.Activity;
using AColor = Android.Graphics.Color;
using ACanvas = Android.Graphics.Canvas;
using AConfiguration = Android.Content.Res.Configuration;
using AHandler = Android.OS.Handler;
using ALooper = Android.OS.Looper;
using AUiMode = Android.Content.Res.UiMode;

// The backend's entry point: NTPlatform finds it by this attribute (docs/ARCHITECTURE.md, "Choosing the platform").
[assembly: System.Windows.Forms.Platform.WinFormsPlatform(typeof(System.Windows.Forms.Platform.Android.AndroidPlatform))]

namespace System.Windows.Forms.Platform.Android;

/// <summary>
///  The WinForms-NT platform for Android. Android shows one activity at a time, so the platform has a single screen:
///  the <see cref="WinFormsView"/> of the current <see cref="WinFormsActivity"/>. Normal and owned windows (forms,
///  dialogs) always cover it (their requested position and size are ignored, like a mobile window manager would);
///  popups (menus, dropdowns) and tooltips are drawn above them at their bounds.
/// </summary>
/// <remarks>
///  <para>
///  Coordinates are logical units (dp: Android density-independent pixels, which are 96-DPI WinForms pixels), so a
///  form designed for 96 DPI keeps its layout; the windows report the display density as their
///  <see cref="IPlatformWindow.Scale"/> and WinForms-NT renders their back buffers at device resolution.
///  </para>
///  <para>
///  Windows Forms runs on its own UI thread (like Qt and SDL on Android), so modal loops (<see cref="Form.ShowDialog()"/>,
///  <see cref="MessageBox"/>) block that thread, not the Android main thread, which keeps drawing the view and
///  delivering input. Input, IME and lifecycle events are queued from the main thread to the UI thread; frames are
///  copied to Android bitmaps on the main thread. While the activity is paused, timers do not run.
///  </para>
/// </remarks>
public sealed partial class AndroidPlatform : IPlatform
{
    private readonly object _lock = new();
    private readonly Queue<Action> _events = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly List<AndroidWindow> _windows = [];
    private readonly AHandler _handler = new(ALooper.MainLooper!);
    private readonly AndroidClipboard _clipboard;
    private PlatformMetrics _metrics;
    private Point _cursor;
    private MouseButtons _buttons;
    private Keys _modifiers;
    private volatile bool _paused;
    private volatile int _keyboardHeight;
    private volatile float _density;
    private volatile int _viewWidth;
    private volatile int _viewHeight;
    private Thread? _uiThread;
    private string? _locales;

    /// <summary>
    ///  The backend's entry point for <see cref="WinFormsPlatformAttribute"/>: the Android platform is created by
    ///  <see cref="WinFormsActivity"/> with its activity and view, which sets it with
    ///  <see cref="System.Windows.Forms.Application.SetPlatform"/>; created otherwise it cannot run.
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">Always: start the application from a WinFormsActivity.</exception>
    public AndroidPlatform()
        => throw new PlatformNotSupportedException("WinForms-NT: the Android platform is created by WinFormsActivity; start the application from an activity derived from it.");

    internal AndroidPlatform(AActivity activity, WinFormsView view)
    {
        // A finger dragged past the end of the content pulls it (AndroidPlatform.Touch.cs ends the pull when the finger
        // is lifted and stops a fling at the end).
        NTOverscroll.Supported = true;
        Activity = activity;
        View = view;
        unsafe
        {
            // The back buffer moves pixels with the C library's memmove (see NTTopLevelWindow.NativeMemmove).
            if (NativeLibrary.TryLoad("libc.so", out nint libc) && NativeLibrary.TryGetExport(libc, "memmove", out nint memmove))
            {
                NTTopLevelWindow.NativeMemmove = (delegate* unmanaged<void*, void*, nuint, void*>)memmove;
            }
        }

        _clipboard = new AndroidClipboard(activity.ApplicationContext!);
        _metrics = CreateMetrics(activity.Resources?.Configuration);
        _locales = activity.Resources?.Configuration?.Locales?.ToLanguageTags();
        _density = activity.Resources?.DisplayMetrics?.Density ?? 1f;
        view.Platform = this;
        AttachDragAndDrop(view);
        ApplyCulture(_locales);
    }

    /// <summary>
    ///  The user interface and formatting cultures from the device languages (<paramref name="languageTags"/>: the
    ///  comma separated list of the configuration, most preferred first), at start and when they change.
    /// </summary>
    private static void ApplyCulture(string? languageTags)
    {
        string? first = languageTags?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        System.Windows.Forms.Platform.PlatformCulture.Apply(first, first);
    }

    /// <summary>The current activity.</summary>
    internal AActivity Activity { get; private set; }

    /// <summary>The view that shows the windows.</summary>
    internal WinFormsView View { get; private set; }

    /// <summary>The virtual view hierarchy of the windows for the accessibility services (TalkBack...).</summary>
    internal WinFormsAccessibilityProvider AccessibilityProvider => _accessibilityProvider ??= new WinFormsAccessibilityProvider(this);

    private WinFormsAccessibilityProvider? _accessibilityProvider;

    /// <summary>The thread Windows Forms runs on.</summary>
    public Thread? UIThread => _uiThread;

    /// <inheritdoc/>
    public string Name => "Android";

    /// <summary>The display density: surface pixels per logical unit (dp).</summary>
    public float Density => _density;

    /// <summary>The screen in logical units: the size of the view.</summary>
    public Size ScreenSize => new(Math.Max(1, (int)(_viewWidth / _density)), Math.Max(1, (int)(_viewHeight / _density)));

    /// <summary>
    ///  The safe area of the screen, in logical units: the part not covered by the status bar, the navigation bar, a
    ///  display cutout or the soft keyboard. Full-screen windows are laid out in it, so the focused text box stays
    ///  visible above the keyboard.
    /// </summary>
    public Rectangle WorkingArea
    {
        get
        {
            int keyboard = (int)Math.Ceiling(_keyboardHeight / _density);
            return NTSafeArea.WorkingArea(ScreenSize, SafeAreaInsets, keyboard);
        }
    }

    /// <inheritdoc/>
    public IPlatformClipboard Clipboard => _clipboard;

    /// <summary>Mobile-style scroll bars: thin overlay indicators that take no space and show while content scrolls.</summary>
    public bool PrefersOverlayScrollBars => true;

    /// <inheritdoc/>
    public PlatformMetrics Metrics => _metrics;

    /// <summary>Visible windows, bottom to top.</summary>
    internal IReadOnlyList<AndroidWindow> VisibleWindows
    {
        get
        {
            lock (_lock)
            {
                return [.. _windows.Where(w => w.Visible)];
            }
        }
    }

    /// <summary>The topmost visible normal or owned window (the one that fills the screen).</summary>
    internal AndroidWindow? TopFullScreenWindow => VisibleWindows.LastOrDefault(w => w.IsFullScreen);

    private static PlatformMetrics CreateMetrics(AConfiguration? configuration) => new()
    {
        MousePresent = false,
        MouseWheelPresent = false,
        MouseButtonsCount = 1,
        // A finger is less precise than a mouse.
        DoubleClickSize = new Size(24, 24),
        DragSize = new Size(8, 8),
        ComputerName = global::Android.OS.Build.Model ?? "Android",
        UserName = "android",
        UserDomainName = "android",
        PrefersDarkMode = configuration is not null && (configuration.UiMode & AUiMode.NightMask) == AUiMode.NightYes,
    };

    // ---------------------------------------------------------------------------------------------------------
    // The UI thread
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Starts the Windows Forms UI thread: <paramref name="initialize"/> runs on it, then the message loop.</summary>
    internal void Start(Action initialize)
    {
        _uiThread = new Thread(() =>
        {
            NTDispatcher.EnsureUIThread();
            try
            {
                initialize();
            }
            catch (Exception ex)
            {
                global::Android.Util.Log.Error("WinFormsNT", ex.ToString());
            }

            while (true)
            {
                try
                {
                    NTDispatcher.RunOnce(null);
                }
                catch (Exception ex)
                {
                    global::Android.Util.Log.Error("WinFormsNT", ex.ToString());
                }
            }
        }, 16 * 1024 * 1024)
        {
            Name = "WinForms",
            IsBackground = true,
        };
        _uiThread.Start();
    }

    /// <summary>Runs <paramref name="action"/> on the Android main thread.</summary>
    internal void RunOnMainThread(Action action)
    {
        if (ALooper.MyLooper() == ALooper.MainLooper)
        {
            action();
        }
        else
        {
            _handler.Post(action);
        }
    }

    /// <inheritdoc/>
    public IPlatformWindow CreateWindow(PlatformWindowOptions options, IPlatformWindowSink sink)
    {
        AndroidWindow window = new(this, options, sink);
        lock (_lock)
        {
            _windows.Add(window);
        }

        return window;
    }

    internal void Remove(AndroidWindow window)
    {
        lock (_lock)
        {
            _windows.Remove(window);
        }

        OnWindowsChanged();
    }

    internal void BringToFront(AndroidWindow window)
    {
        lock (_lock)
        {
            _windows.Remove(window);
            _windows.Add(window);
        }
    }

    /// <summary>A window was shown, hidden or closed: the task title and the text input follow the top window.</summary>
    internal void OnWindowsChanged()
    {
        View.PostInvalidate();
        UpdateWebViews();
        if (TopFullScreenWindow is { } top)
        {
            UpdateTaskDescription(top);
        }

        UpdateTextInput();
        _accessibilityProvider?.OnWindowsChanged();
    }

    /// <summary>Queues an event to be delivered on the UI thread from <see cref="ProcessEvents"/>, and wakes it.</summary>
    internal void Post(Action platformEvent)
    {
        lock (_lock)
        {
            _events.Enqueue(platformEvent);
        }

        _wake.Set();
    }

    /// <summary>
    ///  Waits for an event (or the next timer, unless the activity is paused), then delivers the queued events.
    ///  Runs on the UI thread.
    /// </summary>
    public void ProcessEvents(TimeSpan? timeout)
    {
        bool any;
        lock (_lock)
        {
            any = _events.Count > 0;
        }

        if (!any)
        {
            // While paused, timers do not wake the thread (posted work and lifecycle events still do).
            _wake.WaitOne(_paused ? Timeout.InfiniteTimeSpan : timeout ?? Timeout.InfiniteTimeSpan);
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

    /// <inheritdoc/>
    public void Wakeup() => _wake.Set();

    /// <inheritdoc/>
    public IReadOnlyList<PlatformScreen> GetScreens()
    {
        Rectangle bounds = new(Point.Empty, ScreenSize);
        return [new PlatformScreen("ANDROID", bounds, WorkingArea, true, 32, Density)];
    }

    /// <inheritdoc/>
    public Point GetCursorPosition() => _cursor;

    /// <inheritdoc/>
    public MouseButtons GetMouseButtons() => _buttons;

    /// <inheritdoc/>
    public Keys GetModifierKeys() => _modifiers;

    /// <inheritdoc/>
    public bool IsKeyLocked(Keys key) => false;

    /// <summary>A short vibration (there is no system beep on phones).</summary>
    public void Beep() => Haptic(global::Android.Views.FeedbackConstants.KeyboardTap);

    private void Haptic(global::Android.Views.FeedbackConstants feedback)
    {
        RunOnMainThread(() =>
        {
            try
            {
                View.PerformHapticFeedback(feedback);
            }
            catch (Java.Lang.Exception)
            {
            }
        });
    }

    /// <summary>Opens URLs (and mailto:, tel:, geo: links) with an <c>ACTION_VIEW</c> intent.</summary>
    public bool OpenUri(string target)
    {
        if (!Uri.TryCreate(target, UriKind.Absolute, out Uri? uri) || uri.IsFile)
        {
            return false;
        }

        try
        {
            global::Android.Content.Intent intent = new(global::Android.Content.Intent.ActionView, global::Android.Net.Uri.Parse(uri.AbsoluteUri));
            intent.AddFlags(global::Android.Content.ActivityFlags.NewTask);
            if (intent.ResolveActivity(Activity.PackageManager!) is null)
            {
                global::Android.Util.Log.Warn("WinFormsNT", $"No activity opens {target}");
                return false;
            }

            AActivity activity = Activity;
            RunOnMainThread(() => activity.StartActivity(intent));
            return true;
        }
        catch (Java.Lang.Exception ex)
        {
            global::Android.Util.Log.Warn("WinFormsNT", $"No activity opens {target}: {ex.Message}");
            return false;
        }
    }

    /// <inheritdoc/>
    public void Dispose() => _wake.Dispose();

    // ---------------------------------------------------------------------------------------------------------
    // Activity lifecycle (called on the main thread)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>A new activity (after the previous one was destroyed) takes over the windows.</summary>
    internal void Attach(AActivity activity, WinFormsView view)
    {
        Activity = activity;
        View = view;
        view.Platform = this;
        AttachDragAndDrop(view);
        _metrics = CreateMetrics(activity.Resources?.Configuration);
        _density = activity.Resources?.DisplayMetrics?.Density ?? _density;
        Post(() =>
        {
            foreach (AndroidWindow window in VisibleWindows)
            {
                window.OnSurfaceLost();
            }
        });
        ReattachWebViews();
    }

    internal void OnPause()
    {
        _paused = true;
        PauseWebViews(true);
        Post(CancelTouch);
    }

    internal void OnResume()
    {
        _paused = false;
        PauseWebViews(false);
        Post(() =>
        {
            foreach (AndroidWindow window in VisibleWindows)
            {
                window.Sink.OnExposed();
            }
        });
    }

    /// <summary>Rotation, split screen, dark mode, display size... (the activity handles them itself: no restart).</summary>
    internal void OnConfigurationChanged(AConfiguration configuration)
    {
        string? locales = configuration.Locales?.ToLanguageTags();
        if (locales is not null && _locales is not null && locales != _locales)
        {
            // The language or the region changed: SystemEvents.UserPreferenceChanged (Locale).
            Post(() =>
            {
                ApplyCulture(locales);
                System.Windows.Forms.Platform.PlatformEvents.OnUserPreferenceChanged(Microsoft.Win32.UserPreferenceCategory.Locale);
            });
        }

        _locales = locales;
        bool wasDark = _metrics.PrefersDarkMode;
        float oldDensity = _density;
        _metrics = CreateMetrics(configuration);
        _density = View.Resources?.DisplayMetrics?.Density ?? _density;
        float density = _density;
        if (_metrics.PrefersDarkMode != wasDark)
        {
            View.SetBackgroundColor(BackgroundColor);
        }

        Post(() =>
        {
            if (_metrics.PrefersDarkMode != wasDark)
            {
                Application.NTOnSystemColorModeChanged();
            }

            if (Math.Abs(oldDensity - density) > 0.001f)
            {
                foreach (AndroidWindow window in VisibleWindows)
                {
                    window.Sink.OnScaleChanged(density);
                }

                UpdateWebViews();
            }
        });
    }

    /// <summary>The view size changed (rotation, split screen, keyboard with adjustResize): full-screen windows follow it.</summary>
    internal void OnViewSizeChanged(int width, int height)
    {
        _viewWidth = width;
        _viewHeight = height;
        _density = View.Resources?.DisplayMetrics?.Density ?? _density;
        Post(FitWindows);
    }

    /// <summary>The soft keyboard covers <paramref name="height"/> pixels at the bottom of the view.</summary>
    internal void OnKeyboardHeightChanged(int height)
    {
        if (height == _keyboardHeight)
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
        foreach (AndroidWindow window in VisibleWindows)
        {
            if (window.IsFullScreen)
            {
                window.FitScreen();
            }
        }

        View.PostInvalidate();
    }

    /// <summary>
    ///  The Back button: closes the last opened popup (menu, dropdown), else asks the top window to close (a dialog
    ///  closes with Cancel, the main form closes and the activity finishes). Returns <see langword="false"/> when
    ///  there is no window, so the activity handles it.
    /// </summary>
    internal bool OnBack()
    {
        AndroidWindow? top = TopFullScreenWindow;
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

            top.Sink.OnCloseRequested();
        });
        return true;
    }

    /// <summary>The color behind the windows (visible only around them, or while the first frame renders).</summary>
    internal AColor BackgroundColor => _metrics.PrefersDarkMode ? AColor.Rgb(0x20, 0x20, 0x20) : AColor.White;

    /// <summary>Draws the visible windows, bottom to top, at device resolution (main thread).</summary>
    internal void Draw(ACanvas canvas)
    {
        RecordFrame();
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        canvas.DrawColor(BackgroundColor);
        DrawSystemBars(canvas);
        float density = Density;
        foreach (AndroidWindow window in VisibleWindows)
        {
            window.Draw(canvas, density);
        }

        RecordDraw(System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Task description (title and icon in the recent apps)
    // ---------------------------------------------------------------------------------------------------------

    internal void UpdateTaskDescription(AndroidWindow window)
    {
        if (window != TopFullScreenWindow || string.IsNullOrEmpty(window.Title))
        {
            return;
        }

        string title = window.Title;
        global::Android.Graphics.Bitmap? icon = window.Icon;
        RunOnMainThread(() =>
        {
            try
            {
                if (Activity.IsFinishing)
                {
                    return;
                }

                Activity.Title = title;
                Activity.SetTaskDescription(new global::Android.App.ActivityManager.TaskDescription(title, icon));
            }
            catch (Java.Lang.Exception)
            {
            }
        });
    }
}
