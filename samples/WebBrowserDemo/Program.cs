// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms.Platform;

namespace WebBrowserDemo;

/// <summary>
///  WebBrowser on the real engine of the platform (WebView2 on Windows, WKWebView on macOS, WebKitGTK on Linux/X11): a page
///  served by an in-process HttpListener, the window.external bridge both ways, placement under WinForms-NT controls.
///  <c>WebBrowserDemo --auto &lt;screenshot.png&gt;</c> runs the scenario unattended (CI) and exits with 0 when every check
///  passed (see RunScenario).
/// </summary>
public static class Program
{
    private const string Page = """
        <!DOCTYPE html>
        <html><head><title>WinForms-NT WebBrowser</title>
        <style>
          body { font-family: sans-serif; margin: 16px; background: linear-gradient(#e8f0ff, #ffffff); }
          h1 { color: #2050a0; font-size: 22px; }
          #out, #fromHost { padding: 6px; border: 1px solid #9ab; background: #fff; margin: 6px 0; min-height: 1.2em; }
          .box { width: 120px; height: 40px; display: inline-block; margin: 4px; }
        </style></head>
        <body>
          <h1>Hello from the system web engine inside a WinForms-NT form</h1>
          <p>Served by an in-process <code>HttpListener</code>. User agent: <span id="ua"></span></p>
          <button id="call" onclick="callHost()">window.external.Hello('page')</button>
          <div id="out">(not called yet)</div>
          <div id="fromHost">(the host has not called yet)</div>
          <div><span class="box" style="background:#e04040"></span><span class="box" style="background:#40a040"></span><span class="box" style="background:#4060e0"></span></div>
          <p><a id="next" href="/second">A link to a second page</a> <input id="text" value=""></p>
          <script>
            document.getElementById('ua').textContent = navigator.userAgent;
            async function callHost() {
              var r = await window.external.Hello('page');
              var sum = await window.external.Add(20, 22);
              document.getElementById('out').textContent = 'window.external.Hello -> ' + r + ', Add(20, 22) -> ' + sum;
              return r;
            }
            function rectOf(id) {
              var r = document.getElementById(id).getBoundingClientRect();
              return Math.round(r.left) + ',' + Math.round(r.top) + ',' + Math.round(r.width) + ',' + Math.round(r.height);
            }
            function typed() { return document.getElementById('text').value; }
            function setFromHost(text, n) {
              document.getElementById('fromHost').textContent = 'Document.InvokeScript -> ' + text + ' (' + n + ')';
              return 'page got ' + text;
            }
          </script>
        </body></html>
        """;

    [ComVisible(true)]
    public sealed class ScriptHost
    {
        public List<string> Calls { get; } = [];

        public string Hello(string from)
        {
            Calls.Add($"Hello({from})");
            return $"Hello {from}, from .NET {Environment.Version}";
        }

        public int Add(int a, int b)
        {
            Calls.Add($"Add({a}, {b})");
            return a + b;
        }
    }

    [STAThread]
    private static int Main(string[] args)
    {
        string? screenshot = args.Length >= 2 && args[0] == "--auto" ? args[1] : null;

        using HttpListener listener = new();
        int port = 8765 + Random.Shared.Next(1000);
        // On Windows HttpListener uses http.sys, where "localhost" prefixes are the usual choice for local servers.
        string prefix = OperatingSystem.IsWindows() ? $"http://localhost:{port}/" : $"http://127.0.0.1:{port}/";
        listener.Prefixes.Add(prefix);
        listener.Start();
        _ = Task.Run(() => Serve(listener));

        ScriptHost host = new();
        Form form = new() { Text = $"WinForms-NT WebBrowser ({EngineName})", ClientSize = new Size(900, 620), StartPosition = FormStartPosition.Manual, Location = new Point(20, 20) };
        TextBox address = new() { Text = prefix, Bounds = new Rectangle(8, 8, 560, 23) };
        Button back = new() { Text = "Back", Bounds = new Rectangle(576, 7, 70, 25) };
        Button go = new() { Text = "Go", Bounds = new Rectangle(652, 7, 70, 25) };
        Button invoke = new() { Text = "InvokeScript", Bounds = new Rectangle(728, 7, 160, 25) };
        WebBrowser browser = new() { Bounds = new Rectangle(8, 40, 884, 500), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right, ObjectForScripting = host };
        Label overlay = new() { Text = "A WinForms-NT Label above the browser (the view is clipped around it)", BackColor = Color.Gold, Bounds = new Rectangle(560, 470, 320, 50), TextAlign = ContentAlignment.MiddleCenter };
        ListBox log = new() { Bounds = new Rectangle(8, 548, 884, 64), Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right, IntegralHeight = false };
        form.Controls.AddRange([overlay, address, back, go, invoke, browser, log]);

        void Log(string text)
        {
            Console.WriteLine(text);
            log.Items.Add(text);
            log.TopIndex = log.Items.Count - 1;
        }

        browser.Navigating += (s, e) => Log($"Navigating {e.Url}");
        browser.Navigated += (s, e) => Log($"Navigated {e.Url}");
        browser.DocumentCompleted += (s, e) => Log($"DocumentCompleted {e.Url} title='{browser.DocumentTitle}'");
        browser.CanGoBackChanged += (s, e) => back.Enabled = browser.CanGoBack;
        go.Click += (s, e) => browser.Navigate(address.Text);
        back.Click += (s, e) => browser.GoBack();
        invoke.Click += (s, e) => Log($"InvokeScript -> {browser.Document?.InvokeScript("setFromHost", ["hi from WinForms", 42])}");
        back.Enabled = false;

        form.Shown += (s, e) =>
        {
            Log($"Web engine: {EngineName} {browser.Version}");
            browser.Navigate(prefix);
        };

        if (screenshot is not null)
        {
            RunScenario(form, browser, host, screenshot, Log);
        }

        Application.Run(form);
        listener.Stop();
        Console.WriteLine(s_exitCode == 0 ? "PASSED" : $"FAILED (exit code {s_exitCode})");
        return s_exitCode;
    }

    private static string EngineName
        => OperatingSystem.IsWindows() ? "WebView2" : OperatingSystem.IsMacOS() ? "WKWebView"
            : OperatingSystem.IsLinux() ? (string.Equals(NativeUI.WebView, "WPE", StringComparison.OrdinalIgnoreCase) || Environment.GetEnvironmentVariable("SDL_VIDEODRIVER") is "wayland" or "offscreen"
                || NTPlatform.Current.Name == "Wayland" ? "WPE WebKit" : "WebKitGTK") : "none";

    private static int s_exitCode;

    /// <summary>
    ///  The unattended scenario (<c>--auto</c>): page → host (<c>window.external</c>), host → page (<c>InvokeScript</c>,
    ///  <c>GetElementById</c>, <c>InvokeMember("click")</c>), screenshot of the screen and snapshot of the engine, link
    ///  navigation and <c>GoBack</c>. Exit codes: 0 passed, 1 a check failed or threw, 2 timeout, 3 no web engine.
    /// </summary>
    private static void RunScenario(Form form, WebBrowser browser, ScriptHost host, string screenshot, Action<string> log)
    {
        int step = 0;
        string? invokeResult = null;
        string? outText = null;
        string? fromHostText = null;
        string? postText = null;
        string? typedText = null;
        IPlatformOffscreenWebView? offscreen = null;
        int calls = 0;
        string? echoText = null;
        string prefix = browser.Url?.GetLeftPart(UriPartial.Authority) ?? string.Empty;
        Task<Bitmap?>? capture = null;
        System.Windows.Forms.Timer timer = new() { Interval = 500 };
        Stopwatch watch = Stopwatch.StartNew();

        void Finish(int exitCode)
        {
            s_exitCode = exitCode;
            timer.Stop();
            form.Close();
        }

        bool running = false;
        timer.Tick += (s, e) =>
        {
            // The synchronous document API runs the dispatcher while it waits for the engine: a tick in the middle of a
            // step would run it again and skip the next one.
            if (running)
            {
                return;
            }

            running = true;
            try
            {
                if (watch.Elapsed > TimeSpan.FromSeconds(90))
                {
                    log($"Timeout at step {step} (ReadyState {browser.ReadyState}, Url {browser.Url}, host error: {HostError() ?? "none"})");
                    Finish(2);
                    return;
                }

                switch (step)
                {
                    case 0 when browser.NTWebView is null:
                        log($"No web engine for {EngineName}: {HostError() ?? "the host assembly or the engine is missing"}");
                        Finish(3);
                        break;
                    case 0 when browser.ReadyState == WebBrowserReadyState.Complete && browser.Url?.Port > 0:
                        // Page -> host: click the button, which calls window.external.Hello/Add.
                        HtmlElement? button = browser.Document?.GetElementById("call");
                        log($"Document.GetElementById('call') -> {button?.TagName} '{button?.InnerText}'");
                        button?.InvokeMember("click");
                        step++;
                        break;
                    case 1 when host.Calls.Count >= 2:
                        // Host -> page.
                        invokeResult = browser.Document?.InvokeScript("setFromHost", ["hi from WinForms", 42])?.ToString();
                        log($"InvokeScript('setFromHost') -> {invokeResult}");
                        log($"ObjectForScripting calls: {string.Join(", ", host.Calls)}");
                        step++;
                        break;
                    case 2:
                        outText = browser.Document?.GetElementById("out")?.InnerText;
                        fromHostText = browser.Document?.GetElementById("fromHost")?.InnerText;
                        log($"#out: {outText}");
                        log($"#fromHost: {fromHostText}");
                        step++;
                        break;
                    case 3:
                        TakeScreenshot(screenshot, form, log);
                        SaveFormPicture(form, Path.ChangeExtension(screenshot, null) + "-form.png", log);
                        capture = browser.NTCaptureAsync();
                        step++;
                        break;
                    case 4 when capture!.IsCompleted:
                        SaveCapture(capture, Path.ChangeExtension(screenshot, null) + "-view.png", log);

                        // Navigation inside the page (link), then back: event order and history.
                        browser.Document?.GetElementById("next")?.InvokeMember("click");
                        step++;
                        break;
                    case 5 when browser.Url?.AbsolutePath == "/second" && browser.ReadyState == WebBrowserReadyState.Complete:
                        log($"CanGoBack={browser.CanGoBack}");
                        browser.GoBack();
                        step++;
                        break;
                    case 6 when browser.Url?.AbsolutePath == "/" && browser.ReadyState == WebBrowserReadyState.Complete:
                        // POST body and extra headers (WebBrowser.Navigate(url, frame, postData, headers)).
                        prefix = browser.Url.GetLeftPart(UriPartial.Authority);
                        browser.Navigate(prefix + "/form", null, Encoding.UTF8.GetBytes("name=WinForms&n=1"), "X-Test: 42\r\n");
                        step++;
                        break;
                    case 7 when browser.Url?.AbsolutePath == "/form" && browser.ReadyState == WebBrowserReadyState.Complete:
                        postText = browser.Document?.GetElementById("echo")?.InnerText;
                        log($"POST: {postText}");
                        browser.Navigate(prefix + "/echo", null, null, "X-Test: 7");
                        step++;
                        break;
                    case 8 when browser.Url?.AbsolutePath == "/echo" && browser.ReadyState == WebBrowserReadyState.Complete:
                        echoText = browser.Document?.GetElementById("echo")?.InnerText;
                        log($"GET with headers: {echoText}");

                        // An offscreen engine (WPE) gets its input from the control: click and type through it.
                        offscreen = typeof(WebBrowser).GetProperty("NTWebView", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(browser) as IPlatformOffscreenWebView;

                        // Not GoBack: WebView2 keeps the POSTed /form page in its history, WebKit does not.
                        browser.Navigate(prefix + "/");
                        step++;
                        break;
                    case 9 when browser.Url?.AbsolutePath == "/" && browser.ReadyState == WebBrowserReadyState.Complete:
                        if (offscreen is not null)
                        {
                            calls = host.Calls.Count;
                            Point call = Center(browser.Document?.InvokeScript("rectOf", ["call"])?.ToString());
                            offscreen.SendMouse(WebViewMouseKind.Move, call, MouseButtons.None, 0, 0, Keys.None);
                            offscreen.SendMouse(WebViewMouseKind.Down, call, MouseButtons.Left, 1, 0, Keys.None);
                            offscreen.SendMouse(WebViewMouseKind.Up, call, MouseButtons.Left, 1, 0, Keys.None);
                            Point text = Center(browser.Document?.InvokeScript("rectOf", ["text"])?.ToString());
                            offscreen.SendMouse(WebViewMouseKind.Down, text, MouseButtons.Left, 1, 0, Keys.None);
                            offscreen.SendMouse(WebViewMouseKind.Up, text, MouseButtons.Left, 1, 0, Keys.None);
                        }

                        step++;
                        break;
                    case 10:
                        // Typed once the click focused the text box.
                        if (offscreen is not null)
                        {
                            foreach (char c in "wpe!")
                            {
                                offscreen.SendCharacter(c, Keys.None);
                            }

                            offscreen.SendKey(Keys.Back, true);
                            offscreen.SendKey(Keys.Back, false);
                        }

                        step++;
                        break;
                    case 11:
                        typedText = offscreen is null ? null : browser.Document?.InvokeScript("typed")?.ToString();
                        if (offscreen is not null)
                        {
                            log($"Offscreen input: {host.Calls.Count - calls} window.external call(s) from a click, typed '{typedText}'");
                        }

                        List<string> failures = [];
                        Check(host.Calls.Contains("Hello(page)") && host.Calls.Contains("Add(20, 22)"), "window.external.Hello/Add reached ObjectForScripting", failures);
                        Check(outText?.Contains("Add(20, 22) -> 42", StringComparison.Ordinal) == true && outText.Contains("Hello page", StringComparison.Ordinal), "the page got the return values of window.external", failures);
                        Check(invokeResult == "page got hi from WinForms", "Document.InvokeScript returned the function's value", failures);
                        Check(fromHostText?.Contains("hi from WinForms (42)", StringComparison.Ordinal) == true, "InvokeScript arguments reached the page", failures);
                        Check(postText == "POST name=WinForms&n=1; X-Test=42", "Navigate sent the POST body and the extra header", failures);
                        Check(echoText?.StartsWith("GET; X-Test=7; Cookie=", StringComparison.Ordinal) == true, "Navigate sent the extra header of a GET", failures);
                        Check(echoText?.Contains("wfnt=posted", StringComparison.Ordinal) == true, "the cookie set by the POST response was sent with the next request", failures);
                        if (offscreen is not null)
                        {
                            Check(host.Calls.Count - calls >= 2, "a click given to the offscreen view reached the page's button", failures);
                            Check(typedText == "wpe", "keys given to the offscreen view were typed into the page", failures);
                        }
                        foreach (string failure in failures)
                        {
                            log($"CHECK FAILED: {failure}");
                        }

                        log(failures.Count == 0 ? "Done: all checks passed" : $"Done: {failures.Count} check(s) failed");
                        Finish(failures.Count == 0 ? 0 : 1);
                        break;
                }
            }
            catch (Exception ex)
            {
                log(ex.ToString());
                Finish(1);
            }
            finally
            {
                running = false;
            }
        };

        form.Shown += (s, e) => timer.Start();
    }

    /// <summary>The center of a "x,y,width,height" rectangle of the page (rectOf).</summary>
    private static Point Center(string? rect)
    {
        int[] r = Array.ConvertAll((rect ?? "0,0,0,0").Split(','), int.Parse);
        return new Point(r[0] + (r[2] / 2), r[1] + (r[3] / 2));
    }

    private static void Check(bool condition, string description, List<string> failures)
    {
        if (!condition)
        {
            failures.Add(description);
        }
    }

    /// <summary>The <c>LastError</c> of the engine host of the platform, when its assembly is loaded.</summary>
    private static string? HostError()
    {
        string typeName = OperatingSystem.IsWindows()
            ? "System.Windows.Forms.Platform.Edge.WebView2Host, System.Windows.Forms.WebView.Windows"
            : OperatingSystem.IsMacOS()
                ? "System.Windows.Forms.Platform.Cocoa.WKWebViewHost, System.Windows.Forms.WebView.Mac"
                : EngineName == "WPE WebKit"
                    ? "System.Windows.Forms.Platform.WebKit.WpeWebKit, System.Windows.Forms.WebView.Linux"
                    : "System.Windows.Forms.Platform.WebKit.WebKitGtk, System.Windows.Forms.WebView.Linux";
        return Type.GetType(typeName, throwOnError: false)?.GetProperty("LastError")?.GetValue(null) as string;
    }

    /// <summary>A picture of the screen with the operating system's tools (not a check: CI machines may refuse it).</summary>
    private static void TakeScreenshot(string path, Form form, Action<string> log)
    {
        string fullPath = Path.GetFullPath(path);
        (string program, string[] arguments) = OperatingSystem.IsWindows()
            ? ("powershell", (string[])["-NoProfile", "-NonInteractive", "-Command",
                "Add-Type -AssemblyName System.Drawing; "
                + $"$r = New-Object System.Drawing.Rectangle({form.Left}, {form.Top}, {form.Width}, {form.Height}); "
                + "$b = New-Object System.Drawing.Bitmap($r.Width, $r.Height); "
                + "$g = [System.Drawing.Graphics]::FromImage($b); "
                + "$g.CopyFromScreen($r.Location, [System.Drawing.Point]::Empty, $r.Size); "
                + $"$b.Save('{fullPath.Replace("'", "''", StringComparison.Ordinal)}', [System.Drawing.Imaging.ImageFormat]::Png)"])
            : OperatingSystem.IsMacOS()
                ? ("screencapture", (string[])["-x", fullPath])
                : NTPlatform.Current.Name == "Wayland"
                    ? ("grim", (string[])[fullPath])
                    : ("import", (string[])["-window", "root", fullPath]);
        try
        {
            using Process process = Process.Start(new ProcessStartInfo(program, arguments) { UseShellExecute = false })!;
            if (!process.WaitForExit(30_000))
            {
                process.Kill();
            }

            log(File.Exists(fullPath) ? $"Screenshot: {fullPath}" : $"Screenshot not taken ({program} exit code {process.ExitCode})");
        }
        catch (Exception ex)
        {
            log($"Screenshot not taken ({program}: {ex.Message})");
        }
    }

    /// <summary>
    ///  Saves the form as WinForms-NT paints it (<c>Control.DrawToBitmap</c>): with an offscreen engine (WPE) the page is
    ///  part of it; a native view (WebView2, WKWebView, WebKitGTK) is not.
    /// </summary>
    private static void SaveFormPicture(Form form, string path, Action<string> log)
    {
        using Bitmap bitmap = new(form.Width, form.Height);
        form.DrawToBitmap(bitmap, new Rectangle(0, 0, form.Width, form.Height));
        bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        log($"Form picture: {Path.GetFullPath(path)}");
    }

    /// <summary>Saves the engine's own snapshot (<c>IPlatformWebView.CaptureAsync</c>): a check that capture works.</summary>
    private static void SaveCapture(Task<Bitmap?> capture, string path, Action<string> log)
    {
        if (!capture.IsCompletedSuccessfully || capture.Result is not { } bitmap)
        {
            log($"Engine snapshot: none ({capture.Exception?.InnerException?.Message ?? "the engine returned no picture"})");
            return;
        }

        using (bitmap)
        {
            bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            log($"Engine snapshot: {bitmap.Width}x{bitmap.Height} {Path.GetFullPath(path)}");
        }
    }

    private static async Task Serve(HttpListener listener)
    {
        while (listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync();
            }
            catch (Exception)
            {
                return;
            }

            string path = context.Request.Url?.AbsolutePath ?? "/";
            string html;
            if (path == "/form")
            {
                // WebBrowser.Navigate with a POST body and headers: the page echoes them, and sets a cookie.
                using StreamReader reader = new(context.Request.InputStream, Encoding.UTF8);
                string body = await reader.ReadToEndAsync();
                context.Response.AppendHeader("Set-Cookie", "wfnt=posted; Path=/");
                html = $"<html><head><title>Form</title></head><body><p id='echo'>{context.Request.HttpMethod} {WebUtility.HtmlEncode(body)}; X-Test={WebUtility.HtmlEncode(context.Request.Headers["X-Test"])}</p></body></html>";
            }
            else if (path == "/echo")
            {
                html = $"<html><head><title>Echo</title></head><body><p id='echo'>{context.Request.HttpMethod}; X-Test={WebUtility.HtmlEncode(context.Request.Headers["X-Test"])}; Cookie={WebUtility.HtmlEncode(context.Request.Headers["Cookie"])}</p></body></html>";
            }
            else
            {
                html = path == "/second"
                    ? "<html><head><title>Second page</title></head><body style='background:#fff4d0'><h1>Second page</h1><a href='/'>Home</a></body></html>"
                    : Page;
            }

            byte[] bytes = Encoding.UTF8.GetBytes(html);
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.ContentLength64 = bytes.Length;
            await context.Response.OutputStream.WriteAsync(bytes);
            context.Response.Close();
        }
    }
}
