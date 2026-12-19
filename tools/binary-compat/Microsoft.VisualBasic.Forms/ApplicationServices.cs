using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualBasic.Devices;
using Microsoft.VisualBasic.Logging;

namespace Microsoft.VisualBasic.ApplicationServices;

public enum AuthenticationMode
{
    Windows = 0,
    ApplicationDefined = 1,
}

public enum ShutdownMode
{
    AfterMainFormCloses = 0,
    AfterAllFormsClose = 1,
}

public delegate void ApplyApplicationDefaultsEventHandler(object sender, ApplyApplicationDefaultsEventArgs e);

public delegate void ShutdownEventHandler(object sender, EventArgs e);

public delegate void StartupEventHandler(object sender, StartupEventArgs e);

public delegate void StartupNextInstanceEventHandler(object sender, StartupNextInstanceEventArgs e);

public delegate void UnhandledExceptionEventHandler(object sender, UnhandledExceptionEventArgs e);

/// <summary>The data of My.Application's ApplyApplicationDefaults event: what Application is set up with before the first form.</summary>
public class ApplyApplicationDefaultsEventArgs : EventArgs
{
    internal ApplyApplicationDefaultsEventArgs(int minimumSplashScreenDisplayTime, HighDpiMode highDpiMode, SystemColorMode colorMode)
    {
        MinimumSplashScreenDisplayTime = minimumSplashScreenDisplayTime;
        HighDpiMode = highDpiMode;
        ColorMode = colorMode;
    }

    public SystemColorMode ColorMode { get; set; }

    public Font? Font { get; set; }

    public HighDpiMode HighDpiMode { get; set; }

    public int MinimumSplashScreenDisplayTime { get; set; }
}

public class StartupEventArgs : CancelEventArgs
{
    public StartupEventArgs(ReadOnlyCollection<string> args)
    {
        CommandLine = args ?? new ReadOnlyCollection<string>([]);
    }

    public ReadOnlyCollection<string> CommandLine { get; }
}

public class StartupNextInstanceEventArgs : EventArgs
{
    public StartupNextInstanceEventArgs(ReadOnlyCollection<string> args, bool bringToForegroundFlag)
    {
        CommandLine = args ?? new ReadOnlyCollection<string>([]);
        BringToForeground = bringToForegroundFlag;
    }

    public bool BringToForeground { get; set; }

    public ReadOnlyCollection<string> CommandLine { get; }
}

public class UnhandledExceptionEventArgs : ThreadExceptionEventArgs
{
    public UnhandledExceptionEventArgs(bool exitApplication, Exception exception)
        : base(exception)
    {
        ExitApplication = exitApplication;
    }

    public bool ExitApplication { get; set; }
}

[Serializable]
public class CantStartSingleInstanceException : Exception
{
    public CantStartSingleInstanceException()
        : base("The single-instance application could not connect to the original instance.")
    {
    }

    public CantStartSingleInstanceException(string message)
        : base(message)
    {
    }

    public CantStartSingleInstanceException(string message, Exception inner)
        : base(message, inner)
    {
    }

    [Obsolete("Formatter-based serialization is obsolete.", DiagnosticId = "SYSLIB0051")]
    [EditorBrowsable(EditorBrowsableState.Never)]
    protected CantStartSingleInstanceException(SerializationInfo info, StreamingContext context)
        : base(info, context)
    {
    }
}

[Serializable]
public class NoStartupFormException : Exception
{
    public NoStartupFormException()
        : base("The application has no startup form: set MainForm in OnCreateMainForm.")
    {
    }

    public NoStartupFormException(string message)
        : base(message)
    {
    }

    public NoStartupFormException(string message, Exception inner)
        : base(message, inner)
    {
    }

    [Obsolete("Formatter-based serialization is obsolete.", DiagnosticId = "SYSLIB0051")]
    [EditorBrowsable(EditorBrowsableState.Never)]
    protected NoStartupFormException(SerializationInfo info, StreamingContext context)
        : base(info, context)
    {
    }
}

/// <summary>My.Application.Info: the attributes of the application's assembly.</summary>
public class AssemblyInfo
{
    private readonly Assembly _assembly;

    public AssemblyInfo(Assembly currentAssembly)
    {
        _assembly = currentAssembly ?? throw new ArgumentNullException(nameof(currentAssembly));
    }

    public string AssemblyName => _assembly.GetName().Name ?? "";

    public string CompanyName => _assembly.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company ?? "";

    public string Copyright => _assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright ?? "";

    public string Description => _assembly.GetCustomAttribute<AssemblyDescriptionAttribute>()?.Description ?? "";

    public string DirectoryPath => System.IO.Path.GetDirectoryName(_assembly.Location) ?? "";

    public ReadOnlyCollection<Assembly> LoadedAssemblies => new(AppDomain.CurrentDomain.GetAssemblies());

    public string ProductName => _assembly.GetCustomAttribute<AssemblyProductAttribute>()?.Product ?? "";

    public string StackTrace => Environment.StackTrace;

    public string Title => _assembly.GetCustomAttribute<AssemblyTitleAttribute>()?.Title ?? "";

    public string Trademark => _assembly.GetCustomAttribute<AssemblyTrademarkAttribute>()?.Trademark ?? "";

    public Version Version => _assembly.GetName().Version ?? new Version();

    public long WorkingSet => Environment.WorkingSet;
}

/// <summary>My.User.</summary>
public class User
{
    private static IPrincipal? s_principal;

    public User()
    {
    }

    protected virtual IPrincipal InternalPrincipal
    {
        get => Thread.CurrentPrincipal ?? (s_principal ??= new GenericPrincipal(new GenericIdentity(Environment.UserName), []));
        set => Thread.CurrentPrincipal = value;
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public IPrincipal CurrentPrincipal
    {
        get => InternalPrincipal;
        set => InternalPrincipal = value;
    }

    public bool IsAuthenticated => InternalPrincipal.Identity?.IsAuthenticated ?? false;

    public string Name => InternalPrincipal.Identity?.Name ?? "";

    public bool IsInRole(string role) => InternalPrincipal.IsInRole(role);
}

/// <summary>My.Application of a class library.</summary>
public class ApplicationBase
{
    private Log? _log;
    private AssemblyInfo? _info;

    public ApplicationBase()
    {
    }

    public CultureInfo Culture => Thread.CurrentThread.CurrentCulture;

    public CultureInfo UICulture => Thread.CurrentThread.CurrentUICulture;

    public AssemblyInfo Info => _info ??= new AssemblyInfo(Assembly.GetEntryAssembly() ?? Assembly.GetCallingAssembly());

    public Log Log => _log ??= new Log();

    public void ChangeCulture(string cultureName) => Thread.CurrentThread.CurrentCulture = new CultureInfo(cultureName);

    public void ChangeUICulture(string cultureName) => Thread.CurrentThread.CurrentUICulture = new CultureInfo(cultureName);

    public string GetEnvironmentVariable(string name)
        => Environment.GetEnvironmentVariable(name) ?? throw new ArgumentException($"The environment variable '{name}' is not defined.", nameof(name));
}

/// <summary>My.Application of a console application.</summary>
public class ConsoleApplicationBase : ApplicationBase
{
    private ReadOnlyCollection<string>? _commandLineArgs;

    public ConsoleApplicationBase()
    {
    }

    public ReadOnlyCollection<string> CommandLineArgs
        => _commandLineArgs ??= new ReadOnlyCollection<string>(Environment.GetCommandLineArgs().Skip(1).ToArray());

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected ReadOnlyCollection<string> InternalCommandLine
    {
        set => _commandLineArgs = value;
    }
}

/// <summary>
///  The Visual Basic application model (My.Application of a Windows Forms application): Run raises Startup, creates
///  the main form (OnCreateMainForm, generated by the compiler from the project's startup form), shows the splash
///  screen, runs the message loop with the shutdown style of the project and raises Shutdown.
/// </summary>
public partial class WindowsFormsApplicationBase : ConsoleApplicationBase
{
    private readonly WinFormsAppContext _appContext;
    private readonly List<UnhandledExceptionEventHandler> _unhandledExceptionHandlers = [];
    private Network? _network;
    private Form? _splashScreen;
    private bool _splashShown;
    private DateTime _splashShownAt;
    private HighDpiMode _highDpiMode = HighDpiMode.SystemAware;
    private SystemColorMode _colorMode = SystemColorMode.Classic;
    private bool _processingUnhandledException;

    public WindowsFormsApplicationBase()
        : this(AuthenticationMode.Windows)
    {
    }

    public WindowsFormsApplicationBase(AuthenticationMode authenticationMode)
    {
        _appContext = new WinFormsAppContext(this);
    }

    public event ApplyApplicationDefaultsEventHandler? ApplyApplicationDefaults;

    public event ShutdownEventHandler? Shutdown;

    public event StartupEventHandler? Startup;

    public event StartupNextInstanceEventHandler? StartupNextInstance;

    public event Devices.NetworkAvailableEventHandler? NetworkAvailabilityChanged
    {
        add
        {
            _network ??= new Network();
            _network.NetworkAvailabilityChanged += value;
        }

        remove
        {
            if (_network is not null)
            {
                _network.NetworkAvailabilityChanged -= value;
            }
        }
    }

    public event UnhandledExceptionEventHandler? UnhandledException
    {
        add
        {
            if (value is null)
            {
                return;
            }

            if (_unhandledExceptionHandlers.Count == 0)
            {
                Application.ThreadException += OnThreadException;
            }

            _unhandledExceptionHandlers.Add(value);
        }

        remove
        {
            if (value is not null && _unhandledExceptionHandlers.Remove(value) && _unhandledExceptionHandlers.Count == 0)
            {
                Application.ThreadException -= OnThreadException;
            }
        }
    }

    protected static bool UseCompatibleTextRendering => false;

    protected SystemColorMode ColorMode
    {
        get => _colorMode;
        set => _colorMode = value;
    }

    protected bool EnableVisualStyles { get; set; }

    protected HighDpiMode HighDpiMode
    {
        get => _highDpiMode;
        set => _highDpiMode = value;
    }

    protected bool IsSingleInstance { get; set; }

    protected ShutdownMode ShutdownStyle { get; set; }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public ApplicationContext ApplicationContext => _appContext;

    public bool SaveMySettingsOnExit { get; set; }

    public Form? SplashScreen
    {
        get => _splashScreen;
        set
        {
            if (value is not null && ReferenceEquals(value, _appContext.MainForm))
            {
                throw new ArgumentException("The splash screen and the main form must be different forms.");
            }

            _splashScreen = value;
        }
    }

    protected Form? MainForm
    {
        get => _appContext.MainForm;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (ReferenceEquals(value, _splashScreen))
            {
                throw new ArgumentException("The splash screen and the main form must be different forms.");
            }

            _appContext.MainForm = value;
        }
    }

    public int MinimumSplashScreenDisplayTime { get; set; } = 2000;

    public FormCollection OpenForms => Application.OpenForms;

    public void DoEvents() => Application.DoEvents();

    /// <summary>The entry point of the application model: the compiler-generated Main calls it with the command line.</summary>
    public void Run(string[] commandLine)
    {
        InternalCommandLine = new ReadOnlyCollection<string>(commandLine ?? []);
        if (IsSingleInstance && !SingleInstance.TryBecomeFirst(this, commandLine ?? []))
        {
            // The first instance got the command line (its StartupNextInstance event): this one ends.
            return;
        }

        try
        {
            DoApplicationModel();
        }
        finally
        {
            SingleInstance.Stop();
        }
    }

    private void DoApplicationModel()
    {
        var startup = new StartupEventArgs(CommandLineArgs);
        if (Debugger.IsAttached)
        {
            if (OnInitialize(CommandLineArgs) && OnStartup(startup))
            {
                OnRun();
                OnShutdown();
            }

            return;
        }

        try
        {
            if (OnInitialize(CommandLineArgs) && OnStartup(startup))
            {
                OnRun();
                OnShutdown();
            }
        }
        catch (Exception ex)
        {
            if (_processingUnhandledException)
            {
                throw;
            }

            if (!OnUnhandledException(new UnhandledExceptionEventArgs(true, ex)))
            {
                throw;
            }
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual bool OnInitialize(ReadOnlyCollection<string> commandLineArgs)
    {
        var defaults = new ApplyApplicationDefaultsEventArgs(MinimumSplashScreenDisplayTime, HighDpiMode, ColorMode);
        ApplyApplicationDefaults?.Invoke(this, defaults);
        if (defaults.Font is not null)
        {
            Application.SetDefaultFont(defaults.Font);
        }

        MinimumSplashScreenDisplayTime = defaults.MinimumSplashScreenDisplayTime;
        _highDpiMode = defaults.HighDpiMode;
        _colorMode = defaults.ColorMode;
        Application.SetHighDpiMode(_highDpiMode);
        if (_colorMode != SystemColorMode.Classic)
        {
            Application.SetColorMode(_colorMode);
        }

        if (EnableVisualStyles)
        {
            Application.EnableVisualStyles();
        }

        // -nosplash / /nosplash on the command line suppresses the splash screen.
        if (!commandLineArgs.Any(a => string.Equals(a, "/nosplash", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "-nosplash", StringComparison.OrdinalIgnoreCase)))
        {
            ShowSplashScreen();
        }

        return true;
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual bool OnStartup(StartupEventArgs eventArgs)
    {
        eventArgs.Cancel = false;
        Startup?.Invoke(this, eventArgs);
        return !eventArgs.Cancel;
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnStartupNextInstance(StartupNextInstanceEventArgs eventArgs)
    {
        StartupNextInstance?.Invoke(this, eventArgs);
        if (eventArgs.BringToForeground && MainForm is { IsDisposed: false } form)
        {
            if (form.WindowState == FormWindowState.Minimized)
            {
                form.WindowState = FormWindowState.Normal;
            }

            form.Activate();
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnRun()
    {
        if (MainForm is null)
        {
            OnCreateMainForm();
            if (MainForm is null)
            {
                throw new NoStartupFormException();
            }

            // The splash screen goes when the main form has loaded (and its minimum time has passed).
            MainForm.Load += MainFormLoaded;
        }

        try
        {
            Application.Run(_appContext);
        }
        finally
        {
            _network = null;
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnCreateSplashScreen()
    {
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnCreateMainForm()
    {
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnShutdown()
    {
        Shutdown?.Invoke(this, EventArgs.Empty);
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual bool OnUnhandledException(UnhandledExceptionEventArgs e)
    {
        if (_unhandledExceptionHandlers.Count == 0)
        {
            return false;
        }

        _processingUnhandledException = true;
        try
        {
            foreach (UnhandledExceptionEventHandler handler in _unhandledExceptionHandlers.ToArray())
            {
                handler(this, e);
            }
        }
        finally
        {
            _processingUnhandledException = false;
        }

        if (e.ExitApplication)
        {
            Application.Exit();
        }

        return true;
    }

    private void OnThreadException(object sender, ThreadExceptionEventArgs e)
        => OnUnhandledException(new UnhandledExceptionEventArgs(true, e.Exception));

    /// <summary>
    ///  Shows the splash screen. Microsoft's implementation runs it on a thread of its own; here it is shown on the
    ///  application's thread, before the main form is created, and painted once.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected void ShowSplashScreen()
    {
        if (_splashShown)
        {
            return;
        }

        if (_splashScreen is null)
        {
            OnCreateSplashScreen();
        }

        if (_splashScreen is null)
        {
            return;
        }

        _splashShown = true;
        _splashShownAt = DateTime.UtcNow;
        _splashScreen.Show();
        Application.DoEvents();
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected void HideSplashScreen()
    {
        Form? splash = _splashScreen;
        if (splash is null || splash.IsDisposed)
        {
            return;
        }

        splash.Dispose();
        if (MainForm is { IsDisposed: false, Visible: true } form)
        {
            form.Activate();
        }
    }

    private void MainFormLoaded(object? sender, EventArgs e)
    {
        if (sender is Form form)
        {
            form.Load -= MainFormLoaded;
        }

        if (_splashScreen is null || !_splashShown)
        {
            return;
        }

        double remaining = MinimumSplashScreenDisplayTime - (DateTime.UtcNow - _splashShownAt).TotalMilliseconds;
        if (remaining <= 0)
        {
            HideSplashScreen();
            return;
        }

        var timer = new System.Windows.Forms.Timer { Interval = Math.Max(1, (int)remaining) };
        timer.Tick += (_, _) =>
        {
            timer.Dispose();
            HideSplashScreen();
        };
        timer.Start();
    }

    internal void RaiseStartupNextInstance(string[] commandLine)
        => OnStartupNextInstance(new StartupNextInstanceEventArgs(new ReadOnlyCollection<string>(commandLine), bringToForegroundFlag: true));

    /// <summary>The message loop's context: ends with the main form, or with the last form (ShutdownMode.AfterAllFormsClose).</summary>
    private sealed class WinFormsAppContext : ApplicationContext
    {
        private readonly WindowsFormsApplicationBase _application;

        public WinFormsAppContext(WindowsFormsApplicationBase application) => _application = application;

        protected override void OnMainFormClosed(object? sender, EventArgs e)
        {
            if (_application.ShutdownStyle == ShutdownMode.AfterMainFormCloses)
            {
                base.OnMainFormClosed(sender, e);
                return;
            }

            // The next open form becomes the main form; the loop ends when none is left.
            foreach (Form form in Application.OpenForms)
            {
                if (!ReferenceEquals(form, sender) && !form.IsDisposed && !ReferenceEquals(form, _application._splashScreen))
                {
                    MainForm = form;
                    return;
                }
            }

            base.OnMainFormClosed(sender, e);
        }
    }
}
