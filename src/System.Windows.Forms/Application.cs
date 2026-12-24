// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
// Portions derived from Windows Forms (Licensed to the .NET Foundation under the MIT license).

using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Windows.Forms.Platform;
using System.Windows.Forms.VisualStyles;
using Microsoft.Win32;

namespace System.Windows.Forms;

/// <summary>
///  Provides static methods and properties to manage an application, such as methods to start and stop an
///  application, to process input, and properties to get information about an application.
/// </summary>
/// <remarks>
///  <para>
///   WinForms-NT runs one UI thread per application: the thread that first creates a window or calls
///   <see cref="Run()"/>. Its "message loop" processes platform events, queued invocations, timers and painting
///   (see <see cref="NTDispatcher"/>).
///  </para>
/// </remarks>
public sealed partial class Application
{
    private static readonly object s_internalSyncObject = new();
    private static string? s_companyName;
    private static string? s_productName;
    private static string? s_productVersion;
    private static string? s_safeTopLevelCaptionSuffix;
    private static bool s_useWaitCursor;
    private static FormCollection? s_forms;
    private static SystemColorMode s_colorMode = SystemColorMode.Classic;
    private static VisualStylesMode s_defaultVisualStylesMode = VisualStylesMode.Classic;
    private static HighDpiMode s_highDpiMode = HighDpiMode.PerMonitorV2;
    private static UnhandledExceptionMode s_unhandledExceptionMode = UnhandledExceptionMode.Automatic;
    private static readonly List<IMessageFilter> s_messageFilters = [];
    private static MessageLoopCallback? s_messageLoopCallback;
    private static int s_loopDepth;
    private static int s_modalCount;
    private static bool s_exitRequested;
    private static ApplicationContext? s_applicationContext;
    private static VisualStyleState s_visualStyleState = VisualStyleState.ClientAndNonClientAreasEnabled;
    private static EventHandler? s_idleHandler;
    private static EventHandler? s_enterModalHandler;
    private static EventHandler? s_leaveModalHandler;
    private static ThreadExceptionEventHandler? s_threadExceptionHandler;
    private static EventHandler? s_threadExitHandler;
    private static EventHandler? s_applicationExitHandler;

    private Application()
    {
    }

    /// <summary>Uses <paramref name="platform"/> for windows and input. Call it before creating any control.</summary>
    public static void SetPlatform(IPlatform platform) => NTPlatform.Set(platform);

    /// <summary>
    ///  Sees every exception that reaches <see cref="OnThreadException"/> before it is handled (the MCP agent records
    ///  them, docs/MCP.md); it does not change how it is handled.
    /// </summary>
    internal static Action<Exception>? NTExceptionObserver;

    /// <summary>The platform used for windows and input.</summary>
    public static IPlatform Platform => NTPlatform.Current;

    public static bool AllowQuit => true;

    internal static bool CanContinueIdle => true;

    /// <summary>
    ///  Whether controls are drawn with visual styles: the WinForms-NT theme parts. As on Windows, it follows
    ///  <see cref="VisualStyleState"/>: without <see cref="VisualStyleState.ClientAreaEnabled"/> the controls use their
    ///  classic (non themed) drawing.
    /// </summary>
    public static bool RenderWithVisualStyles => VisualStyleRenderer.IsSupported;

    public static string CommonAppDataPath
        => GetDataPath(NTMobileAppDataDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));

    /// <summary>Not supported: the registry exists only on Windows.</summary>
    public static RegistryKey CommonAppDataRegistry => throw new PlatformNotSupportedException();

    public static string? CompanyName
    {
        get
        {
            lock (s_internalSyncObject)
            {
                if (s_companyName is null)
                {
                    Assembly? entryAssembly = Assembly.GetEntryAssembly();
                    s_companyName = entryAssembly?.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company;

                    if (string.IsNullOrEmpty(s_companyName))
                    {
                        s_companyName = GetAppFileVersionInfo()?.CompanyName?.Trim();
                    }

                    if (string.IsNullOrEmpty(s_companyName) && GetAppMainType() is { } type)
                    {
                        string? ns = type.Namespace;
                        if (!string.IsNullOrEmpty(ns))
                        {
                            int firstDot = ns.IndexOf('.');
                            s_companyName = firstDot != -1 ? ns[..firstDot] : ns;
                        }
                        else
                        {
                            s_companyName = ProductName;
                        }
                    }
                }
            }

            return s_companyName;
        }
    }

    public static CultureInfo CurrentCulture
    {
        get => Thread.CurrentThread.CurrentCulture;
        set => Thread.CurrentThread.CurrentCulture = value;
    }

    public static InputLanguage CurrentInputLanguage
    {
        get => InputLanguage.CurrentInputLanguage;
        set => InputLanguage.CurrentInputLanguage = value;
    }

    // A host that runs the application inside its own process (winforms-nt, docs/BINARY-COMPAT.md) says which file
    // the application's executable is with the AppContext data "System.Windows.Forms.ExecutablePath": the process path
    // is the host's.
    public static string ExecutablePath => AppContext.GetData("System.Windows.Forms.ExecutablePath") as string
        ?? Environment.ProcessPath
        ?? Path.Combine(AppContext.BaseDirectory, AppDomain.CurrentDomain.FriendlyName);

    public static string LocalUserAppDataPath
        => GetDataPath(NTMobileAppDataDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    /// <summary>Whether <see cref="Run()"/> (or a modal loop) is running on the current thread.</summary>
    public static bool MessageLoop => s_loopDepth > 0 && NTDispatcher.IsUIThread;

    public static FormCollection OpenForms => s_forms ??= new FormCollection();

    public static string? ProductName
    {
        get
        {
            lock (s_internalSyncObject)
            {
                if (string.IsNullOrEmpty(s_productName))
                {
                    s_productName = Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyProductAttribute>()?.Product;
                    if (string.IsNullOrEmpty(s_productName))
                    {
                        s_productName = GetAppFileVersionInfo()?.ProductName?.Trim();
                    }

                    if (string.IsNullOrEmpty(s_productName) && GetAppMainType() is { } type)
                    {
                        string? ns = type.Namespace;
                        if (!string.IsNullOrEmpty(ns))
                        {
                            int lastDot = ns.LastIndexOf('.');
                            s_productName = lastDot != -1 && lastDot < ns.Length - 1 ? ns[(lastDot + 1)..] : ns;
                        }
                        else
                        {
                            s_productName = type.Name;
                        }
                    }
                }

                return s_productName;
            }
        }
    }

    public static string ProductVersion
    {
        get
        {
            lock (s_internalSyncObject)
            {
                if (string.IsNullOrEmpty(s_productVersion))
                {
                    s_productVersion = Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
                    if (string.IsNullOrEmpty(s_productVersion))
                    {
                        s_productVersion = GetAppFileVersionInfo()?.ProductVersion?.Trim();
                    }

                    if (string.IsNullOrEmpty(s_productVersion))
                    {
                        s_productVersion = "1.0.0.0";
                    }
                }
            }

            return s_productVersion;
        }
    }

    public static string SafeTopLevelCaptionFormat
    {
        get => s_safeTopLevelCaptionSuffix ??= SR.SafeTopLevelCaptionFormat;
        set => s_safeTopLevelCaptionSuffix = value ?? string.Empty;
    }

    public static string StartupPath => AppContext.BaseDirectory;

    public static string UserAppDataPath
        => GetDataPath(NTMobileAppDataDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));

    /// <summary>
    ///  On mobile platforms (<see cref="IPlatformDevice.FileSystem"/>), the private data folder of the app: the user,
    ///  local and common data paths are all in it (an app has one sandbox; <c>/usr/share</c> is not writable).
    /// </summary>
    private static string? NTMobileAppDataDirectory
        => NTPlatform.IsInitialized ? NTPlatform.Current.Device?.FileSystem?.AppDataDirectory : null;

    /// <summary>Not supported: the registry exists only on Windows.</summary>
    public static RegistryKey UserAppDataRegistry => throw new PlatformNotSupportedException();

    public static bool UseVisualStyles => true;

    public static VisualStyleState VisualStyleState
    {
        get => s_visualStyleState;
        set
        {
            if (s_visualStyleState == value)
            {
                return;
            }

            s_visualStyleState = value;

            // Like WM_THEMECHANGED: the controls switch between their themed and classic drawing and metrics.
            NTThemeBrushes.Clear();
            NTTheme.OnMetricsChanged();
        }
    }

    public static bool UseWaitCursor
    {
        get => s_useWaitCursor;
        set
        {
            if (s_useWaitCursor == value)
            {
                return;
            }

            s_useWaitCursor = value;
            NTWindowManager.SetCurrentCursor(value ? Cursors.WaitCursor : Cursors.Default);
        }
    }

    /// <summary>The color mode set with <see cref="SetColorMode"/>.</summary>
    public static SystemColorMode ColorMode => s_colorMode;

    /// <summary>The color mode the operating system uses.</summary>
    public static SystemColorMode SystemColorMode
        => NTPlatform.IsInitialized && NTPlatform.Current.Metrics.PrefersDarkMode ? SystemColorMode.Dark : SystemColorMode.Classic;

    /// <summary>Whether controls are drawn with the dark palette.</summary>
    public static bool IsDarkModeEnabled => s_colorMode switch
    {
        SystemColorMode.Dark => true,
        SystemColorMode.System => NTPlatform.IsInitialized && NTPlatform.Current.Metrics.PrefersDarkMode,
        _ => false,
    };

    internal static bool ColorModeSet => s_colorMode != SystemColorMode.Classic;

    /// <summary>Sets the color mode: <see cref="SystemColorMode.Dark"/> draws controls with the dark palette.</summary>
    public static void SetColorMode(SystemColorMode systemColorMode)
    {
        if (systemColorMode is not (SystemColorMode.Classic or SystemColorMode.System or SystemColorMode.Dark))
        {
            throw new ArgumentOutOfRangeException(nameof(systemColorMode));
        }

        if (s_colorMode == systemColorMode)
        {
            return;
        }

        s_colorMode = systemColorMode;
        NTApplyColorMode();
    }

    /// <summary>
    ///  SystemEvents.UserPreferenceChanged as WinForms-NT raises it (Microsoft.Win32.SystemEvents is not available off
    ///  Windows and is not fed by the platforms): the controls that refresh on a preference change subscribe while
    ///  their handle exists (UpDownBase, DateTimePicker and MonthCalendar on <see cref="UserPreferenceCategory.Locale"/>).
    /// </summary>
    internal static event Action<UserPreferenceCategory>? NTUserPreferenceChanged;

    /// <summary>
    ///  Called by a platform (UI thread) when a user preference changed: the locale or its formats
    ///  (<see cref="UserPreferenceCategory.Locale"/>: the cached culture data is refreshed first), the colors...
    /// </summary>
    internal static void NTOnUserPreferenceChanged(UserPreferenceCategory category)
    {
        if (category == UserPreferenceCategory.Locale)
        {
            // The number, date and time formats of the user (and the current culture when the application did not set it).
            CultureInfo.CurrentCulture.ClearCachedData();
        }

        NTUserPreferenceChanged?.Invoke(category);
    }

    /// <summary>
    ///  Called by a platform when the system switched between light and dark (its
    ///  <see cref="Platform.PlatformMetrics.PrefersDarkMode"/> changed): with <see cref="SystemColorMode.System"/> the
    ///  controls are repainted with the new palette.
    /// </summary>
    internal static void NTOnSystemColorModeChanged()
    {
        if (s_colorMode == SystemColorMode.System)
        {
            NTApplyColorMode();
        }
    }

    private static void NTApplyColorMode()
    {
        NTTheme.OnColorModeChanged();

        // A copy: the handlers of SystemColorsChanged are the application's code, which may open or close windows (a
        // dialog, a menu that closes) while the windows are walked.
        foreach (NTTopLevelWindow window in NTWindowManager.Windows.ToArray())
        {
            if (window.IsDisposed)
            {
                continue;
            }

            NTBroadcastSystemColorsChanged(window.Root);
            window.InvalidateAll();
        }
    }

    private static void NTBroadcastSystemColorsChanged(Control control)
    {
        control.NTOnSystemColorsChanged();
    }

    public static VisualStylesMode DefaultVisualStylesMode => s_defaultVisualStylesMode;

    public static void SetDefaultVisualStylesMode(VisualStylesMode styleSetting)
    {
        if (styleSetting is VisualStylesMode.Inherit)
        {
            throw new ArgumentOutOfRangeException(nameof(styleSetting));
        }

        s_defaultVisualStylesMode = styleSetting;
    }

    public static HighDpiMode HighDpiMode => s_highDpiMode;

    /// <summary>Records the DPI mode. Rendering follows the platform scale in every mode.</summary>
    public static bool SetHighDpiMode(HighDpiMode highDpiMode)
    {
        if (s_loopDepth > 0 || NTWindowManager.Windows.Count > 0)
        {
            return false;
        }

        s_highDpiMode = highDpiMode;
        return true;
    }

    public static event EventHandler? ApplicationExit
    {
        add => s_applicationExitHandler += value;
        remove => s_applicationExitHandler -= value;
    }

    public static event EventHandler? Idle
    {
        add => s_idleHandler += value;
        remove => s_idleHandler -= value;
    }

    public static event EventHandler? EnterThreadModal
    {
        add => s_enterModalHandler += value;
        remove => s_enterModalHandler -= value;
    }

    public static event EventHandler? LeaveThreadModal
    {
        add => s_leaveModalHandler += value;
        remove => s_leaveModalHandler -= value;
    }

    public static event ThreadExceptionEventHandler? ThreadException
    {
        add => s_threadExceptionHandler += value;
        remove => s_threadExceptionHandler -= value;
    }

    public static event EventHandler? ThreadExit
    {
        add => s_threadExitHandler += value;
        remove => s_threadExitHandler -= value;
    }

    /// <summary>The callback of an external message loop. Not used by WinForms-NT.</summary>
    public delegate bool MessageLoopCallback();

    public static void RegisterMessageLoop(MessageLoopCallback? callback) => s_messageLoopCallback = callback;

    public static void UnregisterMessageLoop() => s_messageLoopCallback = null;

    public static void AddMessageFilter(IMessageFilter? value)
    {
        if (value is not null)
        {
            lock (s_messageFilters)
            {
                s_messageFilters.Add(value);
            }
        }
    }

    public static void RemoveMessageFilter(IMessageFilter value)
    {
        lock (s_messageFilters)
        {
            s_messageFilters.Remove(value);
        }
    }

    /// <summary>Runs the message filters on <paramref name="message"/>. Returns <see langword="true"/> if one filtered it out.</summary>
    public static bool FilterMessage(ref Message message)
    {
        IMessageFilter[] filters;
        lock (s_messageFilters)
        {
            if (s_messageFilters.Count == 0)
            {
                return false;
            }

            filters = [.. s_messageFilters];
        }

        foreach (IMessageFilter filter in filters)
        {
            if (filter is IMessageModifyAndFilter modifyFilter)
            {
                if (modifyFilter.PreFilterMessage(ref message))
                {
                    return true;
                }
            }
            else
            {
                Message copy = message;
                if (filter.PreFilterMessage(ref copy))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Gives the message filters a chance to see a mouse event (synthesized WM_xBUTTONxxx).</summary>
    internal static bool FilterMouseMessage(int msg, Control? target, Point clientLocation, MouseButtons button)
    {
        lock (s_messageFilters)
        {
            if (s_messageFilters.Count == 0)
            {
                return false;
            }
        }

        Message m = Message.Create(target, msg, (nint)(int)button, Message.MakeLParam(clientLocation.X, clientLocation.Y));
        return FilterMessage(ref m);
    }

    public static void DoEvents()
    {
        ThrowIfCannotBlock("Application.DoEvents", "await Application.DoEventsAsync()");
        NTDoEvents();
    }

    /// <summary>Processes the pending work once without waiting (the body of <see cref="DoEvents"/>).</summary>
    internal static void NTDoEvents()
    {
        s_loopDepth++;
        try
        {
            NTDispatcher.RunOnce(TimeSpan.Zero);
        }
        finally
        {
            s_loopDepth--;
        }
    }

    /// <summary>No effect: controls are always drawn with the WinForms-NT theme.</summary>
    public static void EnableVisualStyles()
    {
    }

    public static void Exit() => Exit(null);

    /// <summary>Closes all the forms (unless one of them cancels) and ends all the message loops.</summary>
    public static void Exit(CancelEventArgs? e)
    {
        bool cancelled = false;
        Form[] forms = [.. OpenForms.Cast<Form>()];
        foreach (Form form in forms)
        {
            if (form.RaiseFormClosingOnAppExit())
            {
                cancelled = true;
                break;
            }
        }

        if (!cancelled)
        {
            forms = [.. OpenForms.Cast<Form>()];
            foreach (Form form in forms)
            {
                form.RaiseFormClosedOnAppExit();
            }

            foreach (Form form in forms)
            {
                if (!form.IsDisposed)
                {
                    form.Dispose();
                }
            }

            s_exitRequested = true;
            NTPlatform.Current.Wakeup();
        }

        if (e is not null)
        {
            e.Cancel = cancelled;
        }
    }

    /// <summary>Ends the message loop of the current thread (without closing forms).</summary>
    public static void ExitThread()
    {
        s_exitRequested = true;
        if (NTPlatform.IsInitialized)
        {
            NTPlatform.Current.Wakeup();
        }
    }

    public static ApartmentState OleRequired() => Thread.CurrentThread.GetApartmentState();

    public static void OnThreadException(Exception t)
    {
        ArgumentNullException.ThrowIfNull(t);
        NTExceptionObserver?.Invoke(t);
        if (s_threadExceptionHandler is not null && s_unhandledExceptionMode != UnhandledExceptionMode.ThrowException)
        {
            s_threadExceptionHandler(Thread.CurrentThread, new ThreadExceptionEventArgs(t));
            return;
        }

        if ((s_unhandledExceptionMode == UnhandledExceptionMode.CatchException
            || (s_unhandledExceptionMode == UnhandledExceptionMode.Automatic && NTExceptionReporter.CatchesInAutomaticMode))
            && s_loopDepth > 0)
        {
            NTExceptionReporter.Report(t);
            return;
        }

        System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(t);
    }

    /// <summary>Runs <paramref name="action"/>, routing exceptions to <see cref="OnThreadException"/> like the message loop does.</summary>
    internal static void InvokeWithExceptionHandling(Action action)
    {
        if (s_unhandledExceptionMode == UnhandledExceptionMode.ThrowException || Debugger.IsAttached && s_threadExceptionHandler is null)
        {
            action();
            return;
        }

        try
        {
            action();
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            OnThreadException(ex);
        }
    }

    public static void RaiseIdle(EventArgs e) => s_idleHandler?.Invoke(Thread.CurrentThread, e);

    public static void Restart()
    {
        if (Assembly.GetEntryAssembly() is null)
        {
            throw new NotSupportedException(SR.RestartNotSupported);
        }

        string[] arguments = Environment.GetCommandLineArgs();
        ProcessStartInfo startInfo = new() { FileName = ExecutablePath };
        if (arguments.Length >= 2)
        {
            StringBuilder sb = new((arguments.Length - 1) * 16);
            for (int i = 1; i < arguments.Length; i++)
            {
                sb.Append($"\"{arguments[i]}\" ");
            }

            startInfo.Arguments = sb.ToString(0, sb.Length - 1);
        }

        Exit();
        Process.Start(startInfo);
    }

    public static void Run() => RunMessageLoop(null);

    public static void Run(Form mainForm) => Run(new ApplicationContext(mainForm));

    public static void Run(ApplicationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        RunMessageLoop(context);
    }

    private static void RunMessageLoop(ApplicationContext? context)
    {
        if (s_loopDepth > 0 && s_modalCount == 0)
        {
            throw new InvalidOperationException(SR.CantNestMessageLoops);
        }

        ThrowIfCannotBlock("Application.Run", "await Application.RunAsync(...)");
        BeginMessageLoop(context);
        try
        {
            while (!s_exitRequested)
            {
                NTDispatcher.RunOnce(null);
                if (s_messageLoopCallback is { } callback && !callback())
                {
                    break;
                }
            }
        }
        finally
        {
            EndMessageLoop(context);
        }
    }

    /// <summary>The start of a message loop: the context, its main form shown (shared by Run and RunAsync).</summary>
    private static void BeginMessageLoop(ApplicationContext? context)
    {
        NTDispatcher.EnsureUIThread();
        WindowsFormsSynchronizationContext.InstallIfNeeded();
        s_exitRequested = false;
        s_applicationContext = context;
        s_loopDepth++;
        NTUpdateSurfaceForm();

        // The asynchronous dialogs shown before the loop started end in it (their depth is that of the loop).
        NTRebaseAsyncWaits();
        try
        {
            if (context is not null)
            {
                context.ThreadExit += OnApplicationContextThreadExit;
                if (context.MainForm is { } mainForm && !mainForm.Visible)
                {
                    mainForm.Visible = true;
                }
            }
        }
        catch
        {
            EndMessageLoop(context);
            throw;
        }
    }

    /// <summary>The end of a message loop: ThreadExit, the open forms disposed, ApplicationExit.</summary>
    private static void EndMessageLoop(ApplicationContext? context)
    {
        s_loopDepth--;
        if (context is not null)
        {
            context.ThreadExit -= OnApplicationContextThreadExit;
        }

        // The asynchronous dialogs still open end with the loop, like the nested loops of the blocking ones.
        if (s_loopDepth == 0)
        {
            NTCompleteAsyncWaits(all: true);
        }

        s_applicationContext = null;
        if (s_loopDepth > 0)
        {
            NTUpdateSurfaceForm();
        }

        s_exitRequested = false;
        s_threadExitHandler?.Invoke(null, EventArgs.Empty);
        if (s_loopDepth == 0)
        {
            foreach (Form form in OpenForms.Cast<Form>().ToArray())
            {
                if (!form.IsDisposed && form.IsHandleCreated)
                {
                    form.Dispose();
                }
            }

            // The surface form (a web page's main form) is disposed by now; one that was never shown is a form again.
            NTUpdateSurfaceForm();
            s_applicationExitHandler?.Invoke(null, EventArgs.Empty);
        }
    }

    private static void OnApplicationContextThreadExit(object? sender, EventArgs e) => ExitThread();

    // ---------------------------------------------------------------------------------------------------------
    // The main form as the platform's surface (IPlatform.MainFormIsSurface: a web page)
    // ---------------------------------------------------------------------------------------------------------

    private static Form? s_surfaceForm;

    /// <summary>
    ///  The form that is the surface the platform gives the application (<see cref="IPlatform.MainFormIsSurface"/>): the
    ///  main form of the running message loop, or <see langword="null"/>. See <see cref="Form.NTIsSurface"/>.
    /// </summary>
    internal static Form? NTSurfaceForm => s_surfaceForm;

    /// <summary>The main form of <paramref name="context"/> changed (<see cref="ApplicationContext.MainForm"/>).</summary>
    internal static void NTOnMainFormChanged(ApplicationContext context)
    {
        if (ReferenceEquals(context, s_applicationContext))
        {
            NTUpdateSurfaceForm();
        }
    }

    /// <summary>
    ///  Makes the main form of the running message loop the surface form, where the platform asks for it. Called when
    ///  a message loop starts or ends, when the main form changes and when the platform's answer may have changed.
    /// </summary>
    internal static void NTUpdateSurfaceForm()
    {
        Form? form = s_applicationContext?.MainForm;
        if (form is not null && (form.IsDisposed || form.Disposing || !NTPlatform.Current.MainFormIsSurface))
        {
            form = null;
        }

        Form? previous = s_surfaceForm;
        if (ReferenceEquals(previous, form))
        {
            return;
        }

        form?.NTBeforeSurfaceChange();
        s_surfaceForm = form;
        if (previous is { IsDisposed: false, Disposing: false })
        {
            previous.NTOnSurfaceChanged(false);
        }

        form?.NTOnSurfaceChanged(true);
    }

    /// <summary>The surface form is going away: nothing is the surface until the main form changes.</summary>
    internal static void NTOnSurfaceFormDisposed(Form form)
    {
        if (ReferenceEquals(s_surfaceForm, form))
        {
            s_surfaceForm = null;
        }
    }

    /// <summary>Runs a nested loop until <paramref name="done"/> returns <see langword="true"/> (modal dialogs).</summary>
    internal static void RunModalLoop(Func<bool> done)
    {
        NTDispatcher.EnsureUIThread();
        if (!CanBlock)
        {
            throw new PlatformNotSupportedException(SR.NTBlockingLoopNotSupported);
        }

        s_modalCount++;
        s_loopDepth++;
        s_enterModalHandler?.Invoke(null, EventArgs.Empty);
        try
        {
            while (!done() && !s_exitRequested)
            {
                NTDispatcher.RunOnce(null);
            }
        }
        finally
        {
            s_loopDepth--;
            s_modalCount--;
            s_leaveModalHandler?.Invoke(null, EventArgs.Empty);
        }
    }

    internal static bool IsInModalLoop => s_modalCount > 0 || s_asyncModalCount > 0;

    /// <summary>How many modal loops run (nested): a dialog, a native picker or a drag that blocks the caller.</summary>
    internal static int NTModalDepth => s_modalCount;

    public static void SetCompatibleTextRenderingDefault(bool defaultValue)
    {
        if (NTWindowManager.Windows.Count > 0)
        {
            throw new InvalidOperationException(SR.Win32WindowAlreadyCreated);
        }

        Control.UseCompatibleTextRenderingDefault = defaultValue;
    }

    public static void SetDefaultFont(Font font)
    {
        ArgumentNullException.ThrowIfNull(font);
        if (NTWindowManager.Windows.Count > 0)
        {
            throw new InvalidOperationException(SR.Win32WindowAlreadyCreated);
        }

        s_defaultFont = font.IsSystemFont ? font : (Font)font.Clone();
    }

    internal static Font? s_defaultFont;

    internal static Font? DefaultFont => s_defaultFont;

    /// <summary>Not supported: power management is not available. Returns <see langword="false"/>.</summary>
    public static bool SetSuspendState(PowerState state, bool force, bool disableWakeEvent) => false;

    public static void SetUnhandledExceptionMode(UnhandledExceptionMode mode) => SetUnhandledExceptionMode(mode, threadScope: true);

    public static void SetUnhandledExceptionMode(UnhandledExceptionMode mode, bool threadScope)
    {
        if (NTWindowManager.Windows.Count > 0)
        {
            throw new InvalidOperationException(SR.ApplicationCannotChangeApplicationExceptionMode);
        }

        s_unhandledExceptionMode = mode;
    }

    internal static UnhandledExceptionMode UnhandledExceptionModeInternal => s_unhandledExceptionMode;

    private static string GetDataPath(string basePath)
    {
        string path = Path.Join(basePath, CompanyName, ProductName, ProductVersion);
        lock (s_internalSyncObject)
        {
            if (!Directory.Exists(path))
            {
                Directory.CreateDirectory(path);
            }
        }

        return path;
    }

    private static FileVersionInfo? GetAppFileVersionInfo()
    {
        try
        {
            Assembly? entry = Assembly.GetEntryAssembly();
            string? location = entry?.Location;
            return string.IsNullOrEmpty(location) ? null : FileVersionInfo.GetVersionInfo(location);
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            return null;
        }
    }

    private static Type? GetAppMainType() => Assembly.GetEntryAssembly()?.EntryPoint?.ReflectedType;

    /// <summary>Only for tests: resets the application state between test runs.</summary>
    internal static void ResetForTests()
    {
        foreach (NTTopLevelWindow window in NTWindowManager.Windows.ToArray())
        {
            if (!window.Root.IsDisposed)
            {
                window.Root.Dispose();
            }

            window.Dispose();
        }

        s_forms = null;
        s_exitRequested = false;
        s_loopDepth = 0;
        s_modalCount = 0;
        NTResetAsync();
        s_surfaceForm = null;
        s_useWaitCursor = false;
        lock (s_messageFilters)
        {
            s_messageFilters.Clear();
        }

        NTScrollLayer.Release();
        NTWindowManager.SetFocus(null);
        NTWindowManager.SetCapture(null);
        s_colorMode = SystemColorMode.Classic;
        s_scrollBarMode = ScrollBarMode.Auto;
        s_visualStyleState = VisualStyleState.ClientAndNonClientAreasEnabled;
        Control.UseCompatibleTextRenderingDefault = true;
        s_defaultVisualStylesMode = VisualStylesMode.Classic;
        s_defaultMdiDisplayMode = null;
        Animation.NTGhostWindow.DisposeAll();
        NTTheme.ResetThemes();
        NTTheme.OnColorModeChanged();
        Devices.Device.ResetForTests();
    }
}
