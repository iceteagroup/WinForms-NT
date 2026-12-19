// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GalleryMobile;

/// <summary>
///  A WebBrowser on a phone (shared by Gallery.Android and Gallery.iOS): the system web view (android.webkit.WebView,
///  WKWebView) placed on the control, a page loaded with <see cref="WebBrowser.DocumentText"/> that calls the form
///  through <c>window.external</c>, pages from files, the navigation events in the log at the bottom. Opened by the
///  "Web page" button or the deep link winformsnt://gallery/web; winformsnt://gallery/web-test (and the iOS smoke run)
///  runs <see cref="RunSelfTestAsync"/>, which logs "WEBTEST PASSED" or "WEBTEST FAILED: ..." (logcat tag "DOTNET" on
///  Android, the console on iOS).
/// </summary>
internal sealed class WebPage : Form
{
    private const string PageOne = """
        <!DOCTYPE html>
        <html><head><meta name="viewport" content="width=device-width, initial-scale=1">
        <style>
          body { font-family: sans-serif; margin: 12px; background: #f3f7fb; }
          h1 { font-size: 20px; color: #0063b1; }
          button { font-size: 16px; padding: 8px 14px; }
          #out, #fromHost { margin-top: 10px; padding: 8px; background: #fff; border: 1px solid #cde; min-height: 1.2em; }
        </style>
        <title>Page one</title></head>
        <body>
          <h1>Hello from the web view</h1>
          <p>This page was loaded with <code>WebBrowser.DocumentText</code>.</p>
          <button id="hello" onclick="sayHello()">Call window.external</button>
          <div id="out"></div>
          <div id="fromHost"></div>
          <script>
            function sayHello() {
              var r = window.external.Hello('page');
              document.getElementById('out').textContent = 'window.external.Hello -> ' + r;
              return r;
            }
            function setFromHost(text) {
              document.getElementById('fromHost').textContent = 'InvokeScript -> ' + text;
              return 'page got ' + text;
            }
          </script>
        </body></html>
        """;

    private readonly WebBrowser _browser;
    private readonly ListBox _log = new();
    private readonly WebPageScriptHost _host = new();
    private readonly List<string> _events = [];

    public WebPage()
    {
        Text = "Web page";
        FormBorderStyle = FormBorderStyle.None;

        Font headerFont = new(Font.FontFamily, 12f, FontStyle.Bold);
        Panel header = new() { Dock = DockStyle.Top, Height = 48, BackColor = Color.FromArgb(0, 99, 177) };
        Button close = new() { Text = "‹ Back", Dock = DockStyle.Left, Width = 80, FlatStyle = FlatStyle.Flat, ForeColor = Color.White };
        close.FlatAppearance.BorderSize = 0;
        close.Click += (s, e) => Close();
        Label title = new() { Text = "WebBrowser", Dock = DockStyle.Fill, ForeColor = Color.White, Font = headerFont, TextAlign = ContentAlignment.MiddleLeft };
        header.Controls.Add(title);
        header.Controls.Add(close);

        FlowLayoutPanel tools = new() { Dock = DockStyle.Top, Height = 44, Padding = new Padding(4), WrapContents = false };
        Button back = new() { Text = "◀", Width = 44, Height = 34 };
        Button home = new() { Text = "Page one", AutoSize = true, Height = 34 };
        Button files = new() { Text = "File page", AutoSize = true, Height = 34 };
        Button script = new() { Text = "InvokeScript", AutoSize = true, Height = 34 };
        tools.Controls.AddRange([back, home, files, script]);

        _browser = new WebBrowser { Dock = DockStyle.Fill, ObjectForScripting = _host };
        _log.Dock = DockStyle.Bottom;
        _log.Height = 130;
        _log.IntegralHeight = false;
        _log.Font = new Font(FontFamily.GenericMonospace, 8f);

        // A WinForms-NT control above the browser: the native web view is clipped around it.
        Label badge = new() { Text = "WinForms label above the page", BackColor = Color.Gold, AutoSize = false, Size = new Size(150, 40), TextAlign = ContentAlignment.MiddleCenter };

        Controls.Add(_browser);
        Controls.Add(_log);
        Controls.Add(tools);
        Controls.Add(header);
        Controls.Add(badge);
        badge.BringToFront();
        _browser.SizeChanged += (s, e) => badge.Location = new Point(_browser.Right - badge.Width - 8, _browser.Bottom - badge.Height - 8);

        _browser.Navigating += (s, e) => Log($"Navigating {Short(e.Url)}");
        _browser.Navigated += (s, e) => Log($"Navigated {Short(e.Url)}");
        _browser.DocumentCompleted += (s, e) => Log($"DocumentCompleted {Short(e.Url)} '{_browser.DocumentTitle}'");
        _browser.NewWindow += (s, e) => Log("NewWindow");
        _browser.CanGoBackChanged += (s, e) => back.Enabled = _browser.CanGoBack;
        back.Enabled = false;
        back.Click += (s, e) => _browser.GoBack();
        home.Click += (s, e) => _browser.DocumentText = PageOne;
        files.Click += (s, e) => _browser.Navigate(WritePages());
        script.Click += (s, e) => Log($"InvokeScript -> {_browser.Document?.InvokeScript("setFromHost", ["hi from WinForms"])}");

        Shown += (s, e) =>
        {
            Log($"Engine version {_browser.Version}");
            _browser.DocumentText = PageOne;
        };
    }

    private static string Short(Uri? uri)
        => uri is null ? "(null)" : uri.IsFile ? "file:…/" + Path.GetFileName(uri.LocalPath) : uri.ToString();

    /// <summary>Where the log lines also go (Android: logcat, set by MainActivity; else the console).</summary>
    internal static Action<string> LogSink { get; set; } = text => Console.WriteLine($"WEBPAGE: {text}");

    private void Log(string text)
    {
        _events.Add(text);
        LogSink(text);
        _log.Items.Add(text);
        _log.TopIndex = Math.Max(0, _log.Items.Count - 1);
    }

    /// <summary>Writes two linked pages to a temporary folder and returns the address of the first one.</summary>
    private static Uri WritePages()
    {
        string folder = Path.Combine(Path.GetTempPath(), "wfnt-web");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "two.html"), """
            <!DOCTYPE html><html><head><meta name="viewport" content="width=device-width, initial-scale=1"><title>Page two</title></head>
            <body style="font-family: sans-serif; background: #eef8ee"><h1>Page two (a file)</h1>
            <p><a id="next" href="three.html">Go to page three</a></p>
            <p><a id="blank" href="three.html" target="_blank">Page three in a new window</a></p>
            <p><input id="field" placeholder="Tap to type in the page" style="font-size: 18px"></p></body></html>
            """);
        File.WriteAllText(Path.Combine(folder, "three.html"), """
            <!DOCTYPE html><html><head><meta name="viewport" content="width=device-width, initial-scale=1"><title>Page three</title></head>
            <body style="font-family: sans-serif; background: #fbf3e8"><h1>Page three</h1><p>Reached with a link.</p></body></html>
            """);
        return new Uri(Path.Combine(folder, "two.html"));
    }

    /// <summary>
    ///  The self-test: page → form (<c>window.external</c>, synchronous), form → page (<c>InvokeScript</c>,
    ///  <c>GetElementById</c>, <c>InvokeMember("click")</c>), title, a file page, a link (Navigating from the engine),
    ///  <c>GoBack</c>, the engine snapshot. Returns the failures (empty: passed).
    /// </summary>
    internal async Task<List<string>> RunSelfTestAsync(Func<int, Task> delay)
    {
        List<string> failures = [];
        void Check(bool condition, string failure)
        {
            if (!condition)
            {
                failures.Add(failure);
                Log($"CHECK FAILED: {failure}");
            }
        }

        async Task<bool> WaitFor(Func<bool> condition, int milliseconds)
        {
            for (int waited = 0; waited < milliseconds; waited += 200)
            {
                if (condition())
                {
                    return true;
                }

                await delay(200);
            }

            return condition();
        }

        bool Completed(Func<Uri?, bool> url) => _browser.ReadyState == WebBrowserReadyState.Complete && !_browser.IsBusy && url(_browser.Url);

        Check(await WaitFor(() => Completed(u => u?.AbsoluteUri == "about:blank") && _events.Exists(e => e.StartsWith("DocumentCompleted", StringComparison.Ordinal)), 30000), "page one did not complete (no web engine?)");
        Check(await WaitFor(() => _browser.DocumentTitle == "Page one", 5000), $"title: '{_browser.DocumentTitle}'");

        string? invoked = _browser.Document?.InvokeScript("setFromHost", ["hi from WinForms"])?.ToString();
        Log($"InvokeScript -> {invoked}");
        Check(invoked == "page got hi from WinForms", $"InvokeScript returned '{invoked}'");

        HtmlElement? button = _browser.Document?.GetElementById("hello");
        Check(button?.TagName.Equals("BUTTON", StringComparison.OrdinalIgnoreCase) == true, $"GetElementById('hello') -> {button?.TagName}");
        button?.InvokeMember("click");
        Check(await WaitFor(() => _host.Calls.Contains("Hello(page)"), 5000), "window.external.Hello did not reach ObjectForScripting");
        string? output = _browser.Document?.GetElementById("out")?.InnerText;
        Log($"#out: {output}");
        Check(output?.Contains("Hello page, from WinForms", StringComparison.Ordinal) == true, $"the page did not get the value of window.external.Hello synchronously: '{output}'");

        // The engine snapshot (internal: WebBrowser.NTCaptureAsync, as DrawToBitmap uses it).
        Task<Bitmap?> capture = typeof(WebBrowser).GetMethod("NTCaptureAsync", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(_browser, null) as Task<Bitmap?>
            ?? Task.FromResult<Bitmap?>(null);
        Check(await WaitFor(() => capture.IsCompleted, 5000) && capture.Result is { Width: > 0 }, "CaptureAsync returned no picture");
        if (capture.IsCompletedSuccessfully && capture.Result is { } picture)
        {
            Log($"CaptureAsync: {picture.Width}x{picture.Height}");
        }

        // A screenshot of page one (the Android test script takes it when it reads this line).
        Log("WEBTEST SHOT page-one");
        await delay(5000);
        Uri two = WritePages();
        _browser.Navigate(two);
        Check(await WaitFor(() => Completed(u => u?.AbsolutePath.EndsWith("two.html", StringComparison.Ordinal) == true), 20000), $"the file page did not complete: {_browser.Url}");

        int navigating = _events.FindAll(e => e.StartsWith("Navigating", StringComparison.Ordinal)).Count;
        _browser.Document?.GetElementById("next")?.InvokeMember("click");
        Check(await WaitFor(() => Completed(u => u?.AbsolutePath.EndsWith("three.html", StringComparison.Ordinal) == true), 20000), $"the link did not open page three: {_browser.Url}");
        Check(_events.FindAll(e => e.StartsWith("Navigating", StringComparison.Ordinal)).Count > navigating, "the link raised no Navigating event");
        Check(_browser.CanGoBack, "CanGoBack is false after a link");

        _browser.GoBack();
        Check(await WaitFor(() => Completed(u => u?.AbsolutePath.EndsWith("two.html", StringComparison.Ordinal) == true), 20000), $"GoBack did not return to page two: {_browser.Url}");
        Check(_browser.DocumentTitle == "Page two", $"title after GoBack: '{_browser.DocumentTitle}'");

        // target=_blank: NewWindow, then the page opens in the same control (there are no browser windows).
        _browser.Document?.GetElementById("blank")?.InvokeMember("click");
        Check(await WaitFor(() => _events.Contains("NewWindow"), 20000), "a target=_blank link raised no NewWindow event");
        Check(await WaitFor(() => Completed(u => u?.AbsolutePath.EndsWith("three.html", StringComparison.Ordinal) == true), 20000), $"the new window did not open in the control: {_browser.Url}");
        _browser.GoBack();
        await WaitFor(() => Completed(u => u?.AbsolutePath.EndsWith("two.html", StringComparison.Ordinal) == true), 20000);

        // A menu of WinForms-NT over the native web view: it stays above the page.
        ContextMenuStrip menu = new();
        menu.Items.Add("A WinForms-NT menu");
        menu.Items.Add("above the web view");
        menu.Items.Add("(drawn above the page)");
        menu.Show(_browser, new Point(_browser.Width / 3, _browser.Height / 4));
        Log($"menu: visible {menu.Visible}, bounds {menu.Bounds}");
        Log("WEBTEST SHOT menu");
        await delay(5000);
        menu.Close();
        menu.Dispose();

        Log(failures.Count == 0 ? "WEBTEST PASSED" : $"WEBTEST FAILED: {string.Join("; ", failures)}");
        return failures;
    }
}

/// <summary>The object behind <c>window.external</c> of <see cref="WebPage"/> (public and COM-visible, as Windows Forms requires).</summary>
[ComVisible(true)]
public sealed class WebPageScriptHost
{
    public List<string> Calls { get; } = [];

    public string Hello(string from)
    {
        Calls.Add($"Hello({from})");
        return $"Hello {from}, from WinForms on {System.Windows.Forms.Application.Platform.Name}";
    }
}
