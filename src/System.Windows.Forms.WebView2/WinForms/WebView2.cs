// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using System.Windows.Forms.Platform;
using Microsoft.Web.WebView2.Core;

namespace Microsoft.Web.WebView2.WinForms;

/// <summary>
///  A control that shows web content, source compatible with Microsoft's
///  <c>Microsoft.Web.WebView2.WinForms.WebView2</c>, on the web engine of the platform (Edge WebView2 on Windows,
///  WKWebView on macOS, WebKitGTK on Linux). See docs/WEBVIEW2.md.
/// </summary>
/// <remarks>
///  <para>
///   The control initializes asynchronously, as Microsoft's: <see cref="EnsureCoreWebView2Async(CoreWebView2Environment?)"/>
///   or setting <see cref="Source"/> starts it; <see cref="CoreWebView2InitializationCompleted"/> is raised on the UI
///   thread when <see cref="CoreWebView2"/> is ready (the control must be on a shown form for the engine view to be
///   created). Before that, <see cref="CoreWebView2"/> is <see langword="null"/>.
///  </para>
///  <para>
///   The engine view is a native view placed over the control (the hosting of <see cref="WebBrowser"/>): controls of the
///   same form drawn over it are cut out of it, menus and tooltips appear above it.
///  </para>
/// </remarks>
[ToolboxItem(true)]
[DefaultProperty(nameof(Source))]
[DefaultEvent(nameof(NavigationCompleted))]
public class WebView2 : Control, ISupportInitialize
{
    private const string NoEngineText = "Web content is not available on this platform";
    private const string UninitializedMessage = "The instance of CoreWebView2 is uninitialized and unable to complete this operation. See EnsureCoreWebView2Async.";

    private NTWebViewSite? _site;
    private CoreWebView2? _core;
    private CoreWebView2Environment? _environment;
    private Task? _initTask;
    private TaskCompletionSource<IPlatformWebView>? _viewWaiter;
    private bool _viewRequested;
    private bool _inInit;
    private Uri? _source;
    private double _zoomFactor = 1;
    private Color _defaultBackgroundColor = Color.White;
    private CoreWebView2CreationProperties? _creationProperties;

    public WebView2()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
    }

    private NTWebViewSite NTSite => _site ??= new NTWebViewSite(this, AttachView, DetachView);

    /// <summary>The engine view (tests, diagnostics).</summary>
    internal IPlatformWebView? NTWebView => _site?.View;

    // ---------------------------------------------------------------------------------------------------------
    // Properties
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The web content, or <see langword="null"/> until the initialization completed.</summary>
    /// <exception cref="InvalidOperationException">The control was disposed.</exception>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public CoreWebView2? CoreWebView2
    {
        get
        {
            ThrowIfDisposed();
            return _core;
        }
    }

    /// <summary>The properties of the environment created by an implicit initialization; set them before it starts.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public CoreWebView2CreationProperties? CreationProperties
    {
        get => _creationProperties;
        set => _creationProperties = value;
    }

    /// <summary>
    ///  The address of the page. Setting it navigates, and initializes the control first when needed (implicit
    ///  initialization with <see cref="CreationProperties"/>).
    /// </summary>
    /// <exception cref="ArgumentException">The address is not absolute.</exception>
    [Browsable(true)]
    [Category("Common")]
    [Description("The URI of the current page")]
    [TypeConverter(typeof(UriTypeConverter))]
    public Uri? Source
    {
        get => _source;
        set
        {
            if (value is null)
            {
                if (_source is null)
                {
                    return;
                }

                throw new NotImplementedException("Setting Source to null is not implemented yet.");
            }

            if (!value.IsAbsoluteUri)
            {
                throw new ArgumentException("Only absolute URI is allowed", nameof(Source));
            }

            if (_source is not null && _source.AbsoluteUri == value.AbsoluteUri)
            {
                return;
            }

            _source = value;
            if (_inInit || DesignMode)
            {
                return;
            }

            if (_core is { } core)
            {
                core.Navigate(value);
            }
            else
            {
                ObserveImplicitInitialization(EnsureCoreWebView2Async());
            }
        }
    }

    /// <summary>The zoom of the page (1 = 100%).</summary>
    [Browsable(true)]
    [Category("Behavior")]
    [DefaultValue(1.0)]
    public double ZoomFactor
    {
        get => _core is not null && _site?.View is { } view ? view.ZoomFactor : _zoomFactor;
        set
        {
            if (value <= 0 || double.IsNaN(value) || double.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The zoom factor must be a positive number.");
            }

            bool changed = value != ZoomFactor;
            _zoomFactor = value;
            if (_core is not null)
            {
                _site?.View?.ZoomFactor = value;
                if (changed)
                {
                    OnZoomFactorChanged(EventArgs.Empty);
                }
            }
        }
    }

    /// <summary>
    ///  The color shown where the page has no background and before the first page is shown. On WinForms-NT it is painted
    ///  by the control until the engine view covers it (the engines draw their own page background).
    /// </summary>
    [Browsable(true)]
    [Category("Appearance")]
    public Color DefaultBackgroundColor
    {
        get => _defaultBackgroundColor;
        set
        {
            _defaultBackgroundColor = value;
            Invalidate();
        }
    }

    /// <summary>Kept: whether files dropped from other applications open in the page (the engines decide).</summary>
    [Browsable(true)]
    [Category("Behavior")]
    [DefaultValue(true)]
    public bool AllowExternalDrop { get; set; } = true;

    [Browsable(false)]
    public bool CanGoBack => _core?.CanGoBack ?? false;

    [Browsable(false)]
    public bool CanGoForward => _core?.CanGoForward ?? false;

    /// <summary>Whether the control or the page inside it has the keyboard focus.</summary>
    public override bool Focused => base.Focused || (_site?.View?.HasFocus ?? false);

    protected override Size DefaultSize => new(250, 250);

    // ---------------------------------------------------------------------------------------------------------
    // Initialization
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Initializes <see cref="CoreWebView2"/> (once): with <paramref name="environment"/>, or one created from
    ///  <see cref="CreationProperties"/>. The task completes after <see cref="CoreWebView2InitializationCompleted"/>; the
    ///  control must be on a shown form (the task waits for it).
    /// </summary>
    /// <exception cref="ArgumentException">The control was already initialized with another environment.</exception>
    public Task EnsureCoreWebView2Async(CoreWebView2Environment? environment = null)
        => EnsureCoreWebView2Async(environment, null);

    /// <inheritdoc cref="EnsureCoreWebView2Async(CoreWebView2Environment?)"/>
    public Task EnsureCoreWebView2Async(CoreWebView2Environment? environment, CoreWebView2ControllerOptions? controllerOptions)
    {
        ThrowIfDisposed();
        if (InvokeRequired)
        {
            throw new InvalidOperationException("EnsureCoreWebView2Async must be called on the UI thread.");
        }

        if (_initTask is null || _initTask.IsFaulted)
        {
            _environment = environment;
            _initTask = InitializeCoreWebView2Async(environment, controllerOptions);
        }
        else if (environment is not null && environment != _environment)
        {
            throw new ArgumentException(
                "WebView2 was already initialized with a different CoreWebView2Environment. Check to see if the Source property was already set or EnsureCoreWebView2Async was previously called with different values.");
        }

        return _initTask;
    }

    private async Task InitializeCoreWebView2Async(CoreWebView2Environment? environment, CoreWebView2ControllerOptions? controllerOptions)
    {
        try
        {
            // Asynchronous like Microsoft's: the initialization continues from the message loop.
            await YieldToMessageLoop();
            environment ??= _creationProperties is { } properties
                ? await properties.CreateEnvironmentAsync()
                : await CoreWebView2Environment.CreateAsync();
            _environment = environment;
            IPlatformWebView view = await WaitForViewAsync();
            ThrowIfDisposed();

            CoreWebView2 core = new(this, environment);
            core.NavigationStarting += (s, e) => OnNavigationStarting(e);
            core.NavigationCompleted += (s, e) => OnNavigationCompleted(e);
            core.SourceChanged += (s, e) =>
            {
                if (Uri.TryCreate(core.Source, UriKind.Absolute, out Uri? source))
                {
                    _source = source;
                }

                OnSourceChanged(e);
            };
            core.ContentLoading += (s, e) => OnContentLoading(e);
            core.WebMessageReceived += (s, e) => OnWebMessageReceived(e);
            _core = core;
            core.Attach(view);
            view.ZoomFactor = _zoomFactor;

            OnCoreWebView2InitializationCompleted(new CoreWebView2InitializationCompletedEventArgs());
            if (_source is { } source && !core.IsClosed)
            {
                core.Navigate(source);
            }
        }
        catch (Exception ex)
        {
            OnCoreWebView2InitializationCompleted(new CoreWebView2InitializationCompletedEventArgs(ex));
            throw;
        }
    }

    private static Task YieldToMessageLoop()
    {
        TaskCompletionSource completion = new();
        NTDispatcher.Post(completion.SetResult);
        return completion.Task;
    }

    private static void ObserveImplicitInitialization(Task task)
        => task.ContinueWith(t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

    // No engine: the exception says why when the platform said (a missing library and how to install it).
    private static WebView2RuntimeNotFoundException NoEngineException()
        => NTWebViewSite.EngineError is { Length: > 0 } reason
            ? new WebView2RuntimeNotFoundException($"No web engine is available on this platform: {reason}")
            : new WebView2RuntimeNotFoundException();

    /// <summary>The engine view: now when the control is in a shown window, else when it gets one.</summary>
    private Task<IPlatformWebView> WaitForViewAsync()
    {
        _viewRequested = true;
        if (NTSite.View is { } existing)
        {
            return Task.FromResult(existing);
        }

        if (IsHandleCreated && NTSite.CurrentWindow is not null)
        {
            if (NTSite.CreateView() is { } view)
            {
                return Task.FromResult(view);
            }

            if (NTSite.NoEngine)
            {
                return Task.FromException<IPlatformWebView>(NoEngineException());
            }
        }

        _viewWaiter ??= new TaskCompletionSource<IPlatformWebView>();
        return _viewWaiter.Task;
    }

    /// <summary>Creates the engine view (the control got a window) and gives it to the initialization or to <see cref="CoreWebView2"/>.</summary>
    private void CreateViewIfRequested()
    {
        if (!_viewRequested || NTSite.View is not null || NTSite.CurrentWindow is null || IsDisposed)
        {
            return;
        }

        IPlatformWebView? view = NTSite.CreateView();
        if (view is null)
        {
            if (NTSite.NoEngine && _viewWaiter is { } failed)
            {
                _viewWaiter = null;
                failed.TrySetException(NoEngineException());
            }

            return;
        }

        if (_viewWaiter is { } waiter)
        {
            _viewWaiter = null;
            waiter.TrySetResult(view);
        }
        else
        {
            _core?.RunPendingNavigation();
        }
    }

    private void AttachView(IPlatformWebView view)
    {
        view.AcceleratorKeyPressed += OnViewAcceleratorKeyPressed;
        if (_core is { IsClosed: false } core)
        {
            core.Attach(view);
            view.ZoomFactor = _zoomFactor;
        }
    }

    private void DetachView(IPlatformWebView view)
    {
        view.AcceleratorKeyPressed -= OnViewAcceleratorKeyPressed;
        if (_core is { } core)
        {
            _zoomFactor = view.ZoomFactor;
            core.Detach(view);
        }
    }

    public void BeginInit() => _inInit = true;

    public void EndInit()
    {
        _inInit = false;
        if (_source is not null && _core is null && _initTask is null && !DesignMode)
        {
            ObserveImplicitInitialization(EnsureCoreWebView2Async());
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Navigation and script
    // ---------------------------------------------------------------------------------------------------------

    public void GoBack() => _core?.GoBack();

    public void GoForward() => _core?.GoForward();

    public void Reload() => _core?.Reload();

    public void Stop() => _core?.Stop();

    /// <exception cref="InvalidOperationException">The control is not initialized.</exception>
    public void NavigateToString(string htmlContent)
        => (_core ?? throw new InvalidOperationException(UninitializedMessage)).NavigateToString(htmlContent);

    /// <summary>Runs a script in the page; the result is its value as JSON (see <see cref="CoreWebView2.ExecuteScriptAsync"/>).</summary>
    /// <exception cref="InvalidOperationException">The control is not initialized.</exception>
    public Task<string> ExecuteScriptAsync(string script)
        => (_core ?? throw new InvalidOperationException(UninitializedMessage)).ExecuteScriptAsync(script);

    // ---------------------------------------------------------------------------------------------------------
    // Events
    // ---------------------------------------------------------------------------------------------------------

    /// <summary><see cref="CoreWebView2"/> is ready (or the initialization failed: see the event args).</summary>
    public event EventHandler<CoreWebView2InitializationCompletedEventArgs>? CoreWebView2InitializationCompleted;

    public event EventHandler<CoreWebView2NavigationStartingEventArgs>? NavigationStarting;

    public event EventHandler<CoreWebView2NavigationCompletedEventArgs>? NavigationCompleted;

    public event EventHandler<CoreWebView2WebMessageReceivedEventArgs>? WebMessageReceived;

    public event EventHandler<CoreWebView2SourceChangedEventArgs>? SourceChanged;

    public event EventHandler<CoreWebView2ContentLoadingEventArgs>? ContentLoading;

    public event EventHandler<EventArgs>? ZoomFactorChanged;

    protected virtual void OnCoreWebView2InitializationCompleted(CoreWebView2InitializationCompletedEventArgs e) => CoreWebView2InitializationCompleted?.Invoke(this, e);

    protected virtual void OnNavigationStarting(CoreWebView2NavigationStartingEventArgs e) => NavigationStarting?.Invoke(this, e);

    protected virtual void OnNavigationCompleted(CoreWebView2NavigationCompletedEventArgs e) => NavigationCompleted?.Invoke(this, e);

    protected virtual void OnWebMessageReceived(CoreWebView2WebMessageReceivedEventArgs e) => WebMessageReceived?.Invoke(this, e);

    protected virtual void OnSourceChanged(CoreWebView2SourceChangedEventArgs e) => SourceChanged?.Invoke(this, e);

    protected virtual void OnContentLoading(CoreWebView2ContentLoadingEventArgs e) => ContentLoading?.Invoke(this, e);

    protected virtual void OnZoomFactorChanged(EventArgs e) => ZoomFactorChanged?.Invoke(this, e);

    // ---------------------------------------------------------------------------------------------------------
    // Hosting: lifetime, placement, focus, keys
    // ---------------------------------------------------------------------------------------------------------

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        CreateViewIfRequested();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        _site?.DestroyView();
        base.OnHandleDestroyed(e);
    }

    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);
        if (_site is { IsInOtherWindow: true } site)
        {
            site.DestroyView();
        }

        CreateViewIfRequested();
        _site?.SyncPlacement();
    }

    protected override void OnLocationChanged(EventArgs e)
    {
        base.OnLocationChanged(e);
        _site?.SyncPlacement();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        _site?.SyncPlacement();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        _site?.SyncPlacement();
    }

    protected override void Select(bool directed, bool forward)
    {
        NTSite.OnSelect(directed, forward);
        base.Select(directed, forward);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        NTSite.OnOwnerGotFocus();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        _site?.OnOwnerLostFocus();
    }

    protected override bool IsInputChar(char charCode) => true;

    private void OnViewAcceleratorKeyPressed(object? sender, WebViewAcceleratorKeyEventArgs e)
    {
        // The form sees the keys first (menu shortcuts, ProcessCmdKey overrides).
        Message msg = Message.Create(this, Message.WM_KEYDOWN, (nint)(e.KeyData & Keys.KeyCode), 0);
        if (ProcessCmdKey(ref msg, e.KeyData))
        {
            e.Handled = true;
            return;
        }

        if (_core is { Settings.AreBrowserAcceleratorKeysEnabled: false } && IsBrowserAccelerator(e.KeyData))
        {
            e.Handled = true;
        }
    }

    /// <summary>The browser shortcuts that <see cref="CoreWebView2Settings.AreBrowserAcceleratorKeysEnabled"/> turns off (not the editing keys).</summary>
    internal static bool IsBrowserAccelerator(Keys keyData)
    {
        Keys key = keyData & Keys.KeyCode;
        Keys modifiers = keyData & Keys.Modifiers;
        if (key is >= Keys.F1 and <= Keys.F24 || key is Keys.BrowserBack or Keys.BrowserForward or Keys.BrowserRefresh or Keys.BrowserSearch)
        {
            return true;
        }

        if ((modifiers & Keys.Alt) != 0 && key is Keys.Left or Keys.Right or Keys.Home)
        {
            return true;
        }

        if ((modifiers & Keys.Control) != 0)
        {
            return key is not (Keys.C or Keys.V or Keys.X or Keys.A or Keys.Z or Keys.Y or Keys.Insert or Keys.Delete or Keys.Back
                or Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.ControlKey or Keys.ShiftKey or Keys.Menu);
        }

        return false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        using (SolidBrush brush = new(_defaultBackgroundColor.A == 0 ? SystemColors.Window : _defaultBackgroundColor))
        {
            g.FillRectangle(brush, ClientRectangle);
        }

        if (_site?.PaintOffscreen(g) == true)
        {
            base.OnPaint(e);
            return;
        }

        if (_site is { NoEngine: true })
        {
            TextRenderer.DrawText(
                g,
                NTWebViewSite.EngineNotice ?? NoEngineText,
                Font,
                ClientRectangle,
                SystemColors.GrayText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }

        base.OnPaint(e);
    }

    protected override void OnPaintBackground(PaintEventArgs pevent)
    {
        // OnPaint fills the whole control.
    }

    // Input of offscreen engines (WebKitGTK): the control receives it and gives it to the engine.

    /// <summary>The cursor of an offscreen engine's page, unless the application set <see cref="Control.Cursor"/>.</summary>
    protected override Cursor DefaultCursor => _site?.PageCursor ?? base.DefaultCursor;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        _site?.OnOwnerMouse(WebViewMouseKind.Move, e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        _site?.OnOwnerMouse(WebViewMouseKind.Down, e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _site?.OnOwnerMouse(WebViewMouseKind.Up, e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        _site?.OnOwnerMouse(WebViewMouseKind.Wheel, e);
    }

    /// <summary>A sideways wheel, which Windows Forms has no event for: the page scrolls by it.</summary>
    internal override bool NTOnMouseWheel(Point location, int deltaX, int deltaY)
    {
        if (deltaX != 0)
        {
            _site?.OnOwnerMouse(WebViewMouseKind.HorizontalWheel, new MouseEventArgs(MouseButtons.None, 0, location, deltaX));
        }

        return base.NTOnMouseWheel(location, deltaX, deltaY) || (deltaX != 0 && _site is { IsOffscreen: true });
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _site?.OnOwnerMouse(WebViewMouseKind.Leave, null);
    }

    protected override bool IsInputKey(Keys keyData) => _site?.IsOwnerInputKey(keyData) == true || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_core is { Settings.AreBrowserAcceleratorKeysEnabled: false } && IsBrowserAccelerator(e.KeyData))
        {
            e.Handled = true;
        }

        _site?.OnOwnerKey(e, down: true);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        _site?.OnOwnerKey(e, down: false);
    }

    internal override void NTOnTextComposition(string text, int cursor, int selectionLength)
    {
        base.NTOnTextComposition(text, cursor, selectionLength);
        _site?.OnOwnerComposition(text, cursor);
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);
        _site?.OnOwnerKeyPress(e);
    }

    private void ThrowIfDisposed()
    {
        if (IsDisposed)
        {
            throw new InvalidOperationException("The WebView control is no longer valid because the browser process crashed or because the WebView was disposed.");
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _core?.Close();
            _site?.DestroyView();
            if (_viewWaiter is { } waiter)
            {
                _viewWaiter = null;
                waiter.TrySetException(new ObjectDisposedException(nameof(WebView2)));
            }
        }

        base.Dispose(disposing);
    }
}
