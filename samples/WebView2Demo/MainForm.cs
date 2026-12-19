// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace WebView2Demo;

/// <summary>
///  A form written against Microsoft's WebView2 WinForms control: address bar, navigation buttons, web messages both
///  ways, a host object, a script run from the host, a capture of the page. Nothing in it is specific to WinForms-NT.
/// </summary>
public sealed class MainForm : Form
{
    private readonly TextBox _address;
    private readonly Button _back;
    private readonly Button _forward;
    private readonly Button _go;
    private readonly Button _post;
    private readonly WebView2 _webView;
    private readonly ListBox _log;

    public MainForm(Uri start)
    {
        Text = "WebView2 on WinForms-NT";
        ClientSize = new Size(900, 620);
        StartPosition = FormStartPosition.Manual;
        Location = new Point(20, 20);

        _address = new TextBox { Text = start.AbsoluteUri, Bounds = new Rectangle(8, 8, 520, 23), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
        _back = new Button { Text = "<", Bounds = new Rectangle(536, 7, 40, 25), Anchor = AnchorStyles.Top | AnchorStyles.Right, Enabled = false };
        _forward = new Button { Text = ">", Bounds = new Rectangle(580, 7, 40, 25), Anchor = AnchorStyles.Top | AnchorStyles.Right, Enabled = false };
        _go = new Button { Text = "Go", Bounds = new Rectangle(624, 7, 60, 25), Anchor = AnchorStyles.Top | AnchorStyles.Right };
        _post = new Button { Text = "PostWebMessageAsJson", Bounds = new Rectangle(690, 7, 200, 25), Anchor = AnchorStyles.Top | AnchorStyles.Right };
        _webView = new WebView2 { Bounds = new Rectangle(8, 40, 884, 500), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
        _log = new ListBox { Bounds = new Rectangle(8, 548, 884, 64), Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right, IntegralHeight = false };

        ((ISupportInitialize)_webView).BeginInit();
        _webView.CreationProperties = new CoreWebView2CreationProperties { Language = "en-US" };
        _webView.Source = start;
        _webView.ZoomFactor = 1.0;
        _webView.CoreWebView2InitializationCompleted += WebView_CoreWebView2InitializationCompleted;
        _webView.NavigationStarting += (s, e) => Log($"NavigationStarting {e.Uri} (#{e.NavigationId})");
        _webView.NavigationCompleted += WebView_NavigationCompleted;
        _webView.SourceChanged += (s, e) => _address.Text = _webView.Source?.AbsoluteUri;
        _webView.WebMessageReceived += WebView_WebMessageReceived;
        ((ISupportInitialize)_webView).EndInit();

        _go.Click += (s, e) =>
        {
            if (Uri.TryCreate(_address.Text, UriKind.Absolute, out Uri? uri))
            {
                _webView.Source = uri;
            }
        };
        _back.Click += (s, e) => _webView.GoBack();
        _forward.Click += (s, e) => _webView.GoForward();
        _post.Click += (s, e) => _webView.CoreWebView2?.PostWebMessageAsJson("{\"greeting\":\"hi from WinForms\",\"n\":42}");

        Controls.AddRange([_address, _back, _forward, _go, _post, _webView, _log]);
    }

    public WebView2 WebView => _webView;

    public Calculator Calculator { get; } = new();

    /// <summary>The messages received from the page, as JSON.</summary>
    public List<string> Messages { get; } = [];

    public int CompletedNavigations { get; private set; }

    public bool Initialized { get; private set; }

    public Exception? InitializationError { get; private set; }

    public void Log(string text)
    {
        Console.WriteLine(text);
        _log.Items.Add(text);
        _log.TopIndex = _log.Items.Count - 1;
    }

    private void WebView_CoreWebView2InitializationCompleted(object? sender, CoreWebView2InitializationCompletedEventArgs e)
    {
        if (!e.IsSuccess)
        {
            InitializationError = e.InitializationException;
            Log($"WebView2 initialization failed: {e.InitializationException?.Message}");
            return;
        }

        CoreWebView2 core = _webView.CoreWebView2!;
        Log($"WebView2 ready: engine {core.Environment.BrowserVersionString}");
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.AddHostObjectToScript("calculator", Calculator);
        core.DocumentTitleChanged += (s, args) => Text = $"WebView2 on WinForms-NT - {core.DocumentTitle}";
        core.HistoryChanged += (s, args) =>
        {
            _back.Enabled = _webView.CanGoBack;
            _forward.Enabled = _webView.CanGoForward;
        };
        core.NewWindowRequested += (s, args) =>
        {
            // Open links that target a new window in this view.
            args.Handled = true;
            core.Navigate(args.Uri);
        };
        _ = core.AddScriptToExecuteOnDocumentCreatedAsync("window.addedByHost = 'document script of the host';");
        Initialized = true;
    }

    private void WebView_NavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        CompletedNavigations++;
        Log($"NavigationCompleted {_webView.Source} success={e.IsSuccess} status={e.HttpStatusCode} {(e.IsSuccess ? string.Empty : e.WebErrorStatus.ToString())}");
    }

    private void WebView_WebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        Messages.Add(e.WebMessageAsJson);
        Log($"WebMessageReceived {e.WebMessageAsJson}");
        using JsonDocument document = JsonDocument.Parse(e.WebMessageAsJson);
        if (document.RootElement.TryGetProperty("kind", out JsonElement kind) && kind.GetString() == "hello")
        {
            _webView.CoreWebView2?.PostWebMessageAsString("Welcome, page!");
        }
    }
}

/// <summary>A host object (<c>chrome.webview.hostObjects.calculator</c>), declared as Microsoft's WebView2 requires.</summary>
[ClassInterface(ClassInterfaceType.AutoDual)]
[ComVisible(true)]
public class Calculator
{
    public List<string> Calls { get; } = [];

    public int Add(int a, int b)
    {
        Calls.Add($"Add({a}, {b})");
        return a + b;
    }

    public string Greet(string name)
    {
        Calls.Add($"Greet({name})");
        return $"Hello {name}, from .NET {Environment.Version}";
    }
}
