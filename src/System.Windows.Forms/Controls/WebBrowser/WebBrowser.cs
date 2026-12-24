// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>
///  Hosts a web page. On Windows Forms this wraps the Internet Explorer ActiveX control; on WinForms-NT the page is
///  rendered by the platform's web engine (WebView2, WKWebView, WebKitGTK...) through
///  <see cref="IPlatformWebView"/>. The public API, the events and their order are the Windows Forms ones; see
///  docs/WEBBROWSER.md for the mapping.
/// </summary>
[DefaultProperty(nameof(Url))]
[DefaultEvent(nameof(DocumentCompleted))]
[Docking(DockingBehavior.AutoDock)]
[SRDescription(nameof(SR.DescriptionWebBrowser))]
[ToolboxItem(true)]
public partial class WebBrowser : WebBrowserBase
{
    private const string BlankUrl = "about:blank";

    private object? _objectForScripting;
    private WebBrowserEncryptionLevel _encryptionLevel = WebBrowserEncryptionLevel.Insecure;
    private WebBrowserReadyState _readyState = WebBrowserReadyState.Uninitialized;
    internal string _statusText = string.Empty;
    private bool _haveNavigated;
    private bool _canGoBack;
    private bool _canGoForward;
    private bool _allowNavigation = true;
    private bool _allowWebBrowserDrop = true;
    private bool _scriptErrorsSuppressed;
    private bool _webBrowserShortcutsEnabled = true;
    private bool _isWebBrowserContextMenuEnabled = true;
    private bool _scrollBarsEnabled = true;

    /// <summary>Creates an instance of the <see cref="WebBrowser"/> control.</summary>
    public WebBrowser() : base("8856f961-340a-11d0-a96b-00c04fd705a2")
    {
    }

    /// <summary>
    ///  Whether the control may navigate to another page once it has been loaded ("loaded" means setting
    ///  <see cref="Url"/>, <see cref="DocumentText"/> or <see cref="DocumentStream"/>).
    /// </summary>
    [SRDescription(nameof(SR.WebBrowserAllowNavigationDescr))]
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    public bool AllowNavigation
    {
        get => _allowNavigation;
        set => _allowNavigation = value;
    }

    /// <summary>Whether documents dropped on the control are opened.</summary>
    [SRDescription(nameof(SR.WebBrowserAllowWebBrowserDropDescr))]
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    public bool AllowWebBrowserDrop
    {
        get => _allowWebBrowserDrop;
        set => _allowWebBrowserDrop = value;
    }

    /// <summary>Whether script errors are reported to the user (the engine's console/dialogs) or only through <see cref="HtmlWindow.Error"/>.</summary>
    [SRDescription(nameof(SR.WebBrowserScriptErrorsSuppressedDescr))]
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    public bool ScriptErrorsSuppressed
    {
        get => _scriptErrorsSuppressed;
        set
        {
            _scriptErrorsSuppressed = value;
            NTSite.View?.ScriptErrorsSuppressed = value;
        }
    }

    /// <summary>Whether the browser keyboard shortcuts (Ctrl+N, F5, Ctrl+P...) are enabled.</summary>
    [SRDescription(nameof(SR.WebBrowserWebBrowserShortcutsEnabledDescr))]
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    public bool WebBrowserShortcutsEnabled
    {
        get => _webBrowserShortcutsEnabled;
        set => _webBrowserShortcutsEnabled = value;
    }

    /// <summary>Whether there is a page to go back to.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool CanGoBack => CanGoBackInternal;

    internal bool CanGoBackInternal
    {
        get => _canGoBack;
        set
        {
            if (value != _canGoBack)
            {
                _canGoBack = value;
                OnCanGoBackChanged(EventArgs.Empty);
            }
        }
    }

    /// <summary>Whether there is a page to go forward to.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool CanGoForward => CanGoForwardInternal;

    internal bool CanGoForwardInternal
    {
        get => _canGoForward;
        set
        {
            if (value != _canGoForward)
            {
                _canGoForward = value;
                OnCanGoForwardChanged(EventArgs.Empty);
            }
        }
    }

    /// <summary>The document of the current page, or <see langword="null"/> when no page is loaded.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public HtmlDocument? Document
        => NTSite.View is { Source: not null } && _readyState != WebBrowserReadyState.Uninitialized ? new HtmlDocument(this, _documentGeneration) : null;

    /// <summary>The HTML of the current document. Setting it loads a document from the stream (as <see cref="DocumentText"/>).</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Stream? DocumentStream
    {
        get
        {
            HtmlDocument? document = Document;
            if (document is null)
            {
                return null;
            }

            byte[] bytes = Encoding.UTF8.GetBytes(document.NTDocumentHtml);
            return new MemoryStream(bytes, 0, bytes.Length, writable: false);
        }
        set
        {
            string html = string.Empty;
            if (value is not null)
            {
                using StreamReader reader = new(value, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
                html = reader.ReadToEnd();
            }

            NTNavigateToString(html);
        }
    }

    /// <summary>The HTML of the current document. Setting it loads the text as a new document (at <c>about:blank</c>).</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [AllowNull]
    public string DocumentText
    {
        get => Document?.NTDocumentHtml ?? string.Empty;
        set => NTNavigateToString(value ?? string.Empty);
    }

    /// <summary>The title of the current document.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string DocumentTitle => NTSite.View?.DocumentTitle ?? string.Empty;

    /// <summary>The MIME type of the current document.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string DocumentType => Document is null ? string.Empty : NTSite.View!.ContentType;

    /// <summary>The encryption of the current document: <see cref="WebBrowserEncryptionLevel.Bit128"/> for https.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public WebBrowserEncryptionLevel EncryptionLevel
    {
        get
        {
            if (Document is null)
            {
                _encryptionLevel = WebBrowserEncryptionLevel.Unknown;
            }

            return _encryptionLevel;
        }
    }

    /// <summary>Whether a navigation or a download is in progress.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsBusy => Document is not null && NTSite.View!.IsLoading;

    /// <summary>Whether the browser works offline. Engines have no offline mode: always <see langword="false"/>.</summary>
    [SRDescription(nameof(SR.WebBrowserIsOfflineDescr))]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsOffline => false;

    /// <summary>Whether the engine's context menu is shown; when not, the control's <see cref="Control.ContextMenuStrip"/> is shown.</summary>
    [SRDescription(nameof(SR.WebBrowserIsWebBrowserContextMenuEnabledDescr))]
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    public bool IsWebBrowserContextMenuEnabled
    {
        get => _isWebBrowserContextMenuEnabled;
        set => _isWebBrowserContextMenuEnabled = value;
    }

    /// <summary>
    ///  An object that the page reaches as <c>window.external</c>: <c>window.external.Method(args)</c> invokes the
    ///  public method (or property) of the object by reflection. With engines that cannot answer synchronously the call
    ///  returns a promise of the result.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public object? ObjectForScripting
    {
        get => _objectForScripting;
        set
        {
            if (value is not null && !IsTypeVisibleFromCom(value.GetType()))
            {
                throw new ArgumentException(SR.WebBrowserObjectForScriptingComVisibleOnly, nameof(value));
            }

            _objectForScripting = value;
        }
    }

    /// <summary>
    ///  The rule of Marshal.IsTypeVisibleFromCom on Windows (that method always answers <see langword="false"/> where
    ///  COM is not supported): a public type (and public declaring types) whose <see cref="ComVisibleAttribute"/>, or
    ///  the one of its assembly, is not <see langword="false"/>.
    /// </summary>
    internal static bool IsTypeVisibleFromCom(Type type)
    {
        for (Type? t = type; t is not null; t = t.DeclaringType)
        {
            if (!(t.IsPublic || t.IsNestedPublic))
            {
                return false;
            }
        }

        ComVisibleAttribute? attribute = type.GetCustomAttribute<ComVisibleAttribute>(inherit: false)
            ?? type.Assembly.GetCustomAttribute<ComVisibleAttribute>();
        return attribute?.Value ?? true;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new Padding Padding
    {
        get => base.Padding;
        set => base.Padding = value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRCategory(nameof(SR.CatLayout))]
    [SRDescription(nameof(SR.ControlOnPaddingChangedDescr))]
    public new event EventHandler? PaddingChanged
    {
        add => base.PaddingChanged += value;
        remove => base.PaddingChanged -= value;
    }

    /// <summary>The load state of the current document.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public WebBrowserReadyState ReadyState => Document is null ? WebBrowserReadyState.Uninitialized : _readyState;

    /// <summary>The status text (the address of the link under the mouse).</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public virtual string StatusText
    {
        get
        {
            if (Document is null)
            {
                _statusText = string.Empty;
            }

            return _statusText;
        }
    }

    /// <summary>The address of the current document. Setting it navigates.</summary>
    [SRDescription(nameof(SR.WebBrowserUrlDescr))]
    [Bindable(true)]
    [SRCategory(nameof(SR.CatBehavior))]
    [TypeConverter(typeof(WebBrowserUriTypeConverter))]
    [DefaultValue(null)]
    [Design.DesignerActionList]
    public Uri? Url
    {
        get => NTSite.View?.Source;
        set
        {
            if (value is not null && value.ToString().Length == 0)
            {
                value = null;
            }

            PerformNavigateHelper(ReadyNavigateToUrl(value), false, null, null, null);
        }
    }

    /// <summary>The version of the web engine (0.0 when there is none).</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Version Version => NTSite.View is null ? new Version(0, 0) : NTEngineVersion;

    /// <summary>Navigates to the previous page of the history. Returns <see langword="false"/> when there is none.</summary>
    public bool GoBack()
    {
        if (NTSite.View is null || !NTSite.View.CanGoBack)
        {
            return false;
        }

        NTSite.View.GoBack();
        return true;
    }

    /// <summary>Navigates to the next page of the history. Returns <see langword="false"/> when there is none.</summary>
    public bool GoForward()
    {
        if (NTSite.View is null || !NTSite.View.CanGoForward)
        {
            return false;
        }

        NTSite.View.GoForward();
        return true;
    }

    /// <summary>Navigates to the home page (<see cref="HomePage"/>, <c>about:blank</c> by default).</summary>
    public void GoHome() => Navigate(HomePage);

    /// <summary>Navigates to the search page (<see cref="SearchPage"/>, <c>about:blank</c> by default).</summary>
    public void GoSearch() => Navigate(SearchPage);

    /// <summary>The page of <see cref="GoHome"/> (WinForms-NT extension; Windows uses the Internet Explorer settings).</summary>
    public static string HomePage { get; set; } = BlankUrl;

    /// <summary>The page of <see cref="GoSearch"/> (WinForms-NT extension; Windows uses the Internet Explorer settings).</summary>
    public static string SearchPage { get; set; } = BlankUrl;

    public void Navigate(Uri? url) => Url = url;

    public void Navigate(string urlString) => PerformNavigateHelper(ReadyNavigateToUrl(urlString), false, null, null, null);

    public void Navigate(Uri? url, string? targetFrameName) => PerformNavigateHelper(ReadyNavigateToUrl(url), false, targetFrameName, null, null);

    public void Navigate(string urlString, string? targetFrameName) => PerformNavigateHelper(ReadyNavigateToUrl(urlString), false, targetFrameName, null, null);

    public void Navigate(Uri? url, bool newWindow) => PerformNavigateHelper(ReadyNavigateToUrl(url), newWindow, null, null, null);

    public void Navigate(string urlString, bool newWindow) => PerformNavigateHelper(ReadyNavigateToUrl(urlString), newWindow, null, null, null);

    public void Navigate(Uri? url, string? targetFrameName, byte[]? postData, string? additionalHeaders)
        => PerformNavigateHelper(ReadyNavigateToUrl(url), false, targetFrameName, postData, additionalHeaders);

    public void Navigate(string urlString, string? targetFrameName, byte[]? postData, string? additionalHeaders)
        => PerformNavigateHelper(ReadyNavigateToUrl(urlString), false, targetFrameName, postData, additionalHeaders);

    /// <summary>Prints the document (the engine's print operation).</summary>
    public void Print() => NTRunScriptNoWait("window.print()");

    /// <summary>Reloads the current page (a document loaded from a string is loaded again).</summary>
    public override void Refresh()
    {
        if (NTSite.View is null)
        {
            base.Refresh();
            return;
        }

        if (ShouldSerializeDocumentText())
        {
            string text = DocumentText;
            DocumentText = text;
        }
        else
        {
            NTSite.View.Reload();
        }
    }

    public void Refresh(WebBrowserRefreshOption opt) => Refresh();

    /// <summary>Whether the page shows scroll bars.</summary>
    [SRDescription(nameof(SR.WebBrowserScrollBarsEnabledDescr))]
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    public bool ScrollBarsEnabled
    {
        get => _scrollBarsEnabled;
        set
        {
            if (value != _scrollBarsEnabled)
            {
                _scrollBarsEnabled = value;
                ApplyScrollBarsEnabled();
            }
        }
    }

    /// <summary>Not supported by the engines (printing is outside WinForms-NT): does nothing.</summary>
    public void ShowPageSetupDialog()
    {
    }

    /// <summary>Shows the engine's print dialog.</summary>
    public void ShowPrintDialog() => NTRunScriptNoWait("window.print()");

    /// <summary>Shows the engine's print dialog (the engines have no separate preview).</summary>
    public void ShowPrintPreviewDialog() => NTRunScriptNoWait("window.print()");

    /// <summary>Not supported by the engines: does nothing.</summary>
    public void ShowPropertiesDialog()
    {
    }

    /// <summary>Not supported by the engines: does nothing.</summary>
    public void ShowSaveAsDialog()
    {
    }

    /// <summary>Stops the current navigation.</summary>
    public void Stop() => NTSite.View?.Stop();

    [Browsable(false)]
    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.WebBrowserCanGoBackChangedDescr))]
    public event EventHandler? CanGoBackChanged;

    [Browsable(false)]
    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.WebBrowserCanGoForwardChangedDescr))]
    public event EventHandler? CanGoForwardChanged;

    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.WebBrowserDocumentCompletedDescr))]
    public event WebBrowserDocumentCompletedEventHandler? DocumentCompleted;

    [Browsable(false)]
    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.WebBrowserDocumentTitleChangedDescr))]
    public event EventHandler? DocumentTitleChanged;

    [Browsable(false)]
    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.WebBrowserEncryptionLevelChangedDescr))]
    public event EventHandler? EncryptionLevelChanged;

    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.WebBrowserFileDownloadDescr))]
    public event EventHandler? FileDownload;

    [SRCategory(nameof(SR.CatAction))]
    [SRDescription(nameof(SR.WebBrowserNavigatedDescr))]
    public event WebBrowserNavigatedEventHandler? Navigated;

    [SRCategory(nameof(SR.CatAction))]
    [SRDescription(nameof(SR.WebBrowserNavigatingDescr))]
    public event WebBrowserNavigatingEventHandler? Navigating;

    [SRCategory(nameof(SR.CatAction))]
    [SRDescription(nameof(SR.WebBrowserNewWindowDescr))]
    public event CancelEventHandler? NewWindow;

    [SRCategory(nameof(SR.CatAction))]
    [SRDescription(nameof(SR.WebBrowserProgressChangedDescr))]
    public event WebBrowserProgressChangedEventHandler? ProgressChanged;

    [Browsable(false)]
    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.WebBrowserStatusTextChangedDescr))]
    public event EventHandler? StatusTextChanged;

    /// <summary>Whether the control or the page inside it has the keyboard focus.</summary>
    public override bool Focused => base.Focused || (NTSite.View?.HasFocus ?? false);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            NTSite.DestroyView();
        }

        base.Dispose(disposing);
    }

    protected override Size DefaultSize => new(250, 250);

    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void AttachInterfaces(object nativeActiveXObject)
    {
    }

    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void DetachInterfaces()
    {
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new WebBrowserAccessibleObject(this);

    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void CreateSink()
    {
    }

    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void DetachSink()
    {
    }

    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override WebBrowserSiteBase CreateWebBrowserSiteBase() => new WebBrowserSite(this);

    protected virtual void OnCanGoBackChanged(EventArgs e) => CanGoBackChanged?.Invoke(this, e);

    protected virtual void OnCanGoForwardChanged(EventArgs e) => CanGoForwardChanged?.Invoke(this, e);

    protected virtual void OnDocumentCompleted(WebBrowserDocumentCompletedEventArgs e) => DocumentCompleted?.Invoke(this, e);

    protected virtual void OnDocumentTitleChanged(EventArgs e) => DocumentTitleChanged?.Invoke(this, e);

    protected virtual void OnEncryptionLevelChanged(EventArgs e) => EncryptionLevelChanged?.Invoke(this, e);

    protected virtual void OnFileDownload(EventArgs e) => FileDownload?.Invoke(this, e);

    protected virtual void OnNavigated(WebBrowserNavigatedEventArgs e) => Navigated?.Invoke(this, e);

    protected virtual void OnNavigating(WebBrowserNavigatingEventArgs e) => Navigating?.Invoke(this, e);

    protected virtual void OnNewWindow(CancelEventArgs e) => NewWindow?.Invoke(this, e);

    protected virtual void OnProgressChanged(WebBrowserProgressChangedEventArgs e) => ProgressChanged?.Invoke(this, e);

    protected virtual void OnStatusTextChanged(EventArgs e) => StatusTextChanged?.Invoke(this, e);

    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void WndProc(ref Message m) => base.WndProc(ref m);

    private static string ReadyNavigateToUrl(string urlString) => string.IsNullOrEmpty(urlString) ? BlankUrl : urlString;

    private static string ReadyNavigateToUrl(Uri? url)
    {
        if (url is null)
        {
            return BlankUrl;
        }

        if (!url.IsAbsoluteUri)
        {
            throw new ArgumentException(string.Format(SR.WebBrowserNavigateAbsoluteUri, "uri"));
        }

        return url.IsFile ? url.OriginalString : url.AbsoluteUri;
    }

    /// <summary>Turns what the user typed into an absolute address, as Internet Explorer did ("www.example.com", file paths).</summary>
    internal static Uri NTParseAddress(string urlString)
    {
        urlString = urlString.Trim();
        if (Uri.TryCreate(urlString, UriKind.Absolute, out Uri? absolute)
            && (absolute.Scheme.Length > 1 || !OperatingSystem.IsWindows()))
        {
            return absolute;
        }

        if (Path.IsPathFullyQualified(urlString) || File.Exists(urlString) || Directory.Exists(urlString))
        {
            return new Uri(Path.GetFullPath(urlString));
        }

        return new Uri("http://" + urlString);
    }

    private void PerformNavigateHelper(string urlString, bool newWindow, string? targetFrameName, byte[]? postData, string? headers)
    {
        Uri uri = NTParseAddress(urlString);
        if (newWindow)
        {
            // There are no separate browser windows: a canceled NewWindow drops the navigation, otherwise the page
            // opens in this control.
            CancelEventArgs e = new();
            OnNewWindow(e);
            if (e.Cancel)
            {
                return;
            }
        }

        _pendingTargetFrameName = targetFrameName;
        NTRunOrQueue(view => view.Navigate(uri, postData, headers));
    }

    private void NTNavigateToString(string html) => NTRunOrQueue(view => view.NavigateToString(html));

    private bool ShouldSerializeDocumentText() => Url is null || Url.AbsoluteUri == BlankUrl;

    private bool ShouldSerializeUrl() => !ShouldSerializeDocumentText();

    /// <summary>The site class of Windows Forms, kept for source compatibility.</summary>
    protected class WebBrowserSite : WebBrowserSiteBase
    {
        public WebBrowserSite(WebBrowser host) : base(host)
        {
        }
    }

    private sealed class WebBrowserAccessibleObject(WebBrowser owner) : ControlAccessibleObject(owner)
    {
        public override AccessibleRole Role => AccessibleRole.Client;
    }
}
