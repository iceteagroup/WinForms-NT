// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Net;
using System.Text;
using Microsoft.Web.WebView2.Core;

namespace WebView2Demo;

/// <summary>
///  The WebView2 control on the web engine of the platform (Edge WebView2 on Windows, WKWebView on macOS, WebKitGTK on
///  Linux/X11), with a page served by an in-process HttpListener. <c>WebView2Demo --auto &lt;capture.png&gt;</c> runs the
///  scenario unattended and exits with 0 when every check passed (see <see cref="RunScenario"/>).
/// </summary>
public static class Program
{
    private const string Page = """
        <!DOCTYPE html>
        <html><head><title>WebView2 demo</title>
        <style>
          body { font-family: sans-serif; margin: 16px; background: linear-gradient(#eef7ee, #ffffff); }
          h1 { color: #206040; font-size: 22px; }
          div.out { padding: 6px; border: 1px solid #9b9; background: #fff; margin: 6px 0; min-height: 1.2em; }
        </style></head>
        <body>
          <h1>A page written for Microsoft's WebView2, in a WinForms-NT form</h1>
          <button id="send" onclick="chrome.webview.postMessage({ kind: 'hello', text: 'from the page' })">chrome.webview.postMessage</button>
          <button id="host" onclick="useHost()">chrome.webview.hostObjects</button>
          <div class="out" id="fromHost">(no message from the host yet)</div>
          <div class="out" id="hostResult">(host object not called yet)</div>
          <div class="out" id="script"></div>
          <p><a id="next" href="/second">A link to a second page</a></p>
          <script>
            document.getElementById('script').textContent = 'AddScriptToExecuteOnDocumentCreatedAsync: ' + window.addedByHost;
            chrome.webview.addEventListener('message', function (e) {
              document.getElementById('fromHost').textContent = 'message from the host: ' + JSON.stringify(e.data);
            });
            async function useHost() {
              var sum = await chrome.webview.hostObjects.calculator.Add(20, 22);
              var greeting;
              try { greeting = chrome.webview.hostObjects.sync.calculator.Greet('sync caller'); } catch (e) { greeting = 'sync proxy unavailable: ' + e.message; }
              document.getElementById('hostResult').textContent = 'Add(20, 22) = ' + sum + '; ' + greeting;
              chrome.webview.postMessage({ kind: 'hostResult', sum: sum, greeting: greeting });
            }
          </script>
        </body></html>
        """;

    [STAThread]
    private static int Main(string[] args)
    {
        string? capture = args.Length >= 2 && args[0] == "--auto" ? args[1] : null;

        using HttpListener listener = new();
        int port = 9765 + Random.Shared.Next(1000);
        string prefix = OperatingSystem.IsWindows() ? $"http://localhost:{port}/" : $"http://127.0.0.1:{port}/";
        listener.Prefixes.Add(prefix);
        listener.Start();
        _ = Task.Run(() => Serve(listener));

        Application.EnableVisualStyles();
        MainForm form = new(new Uri(prefix));
        if (capture is not null)
        {
            RunScenario(form, capture);
        }

        Application.Run(form);
        listener.Stop();
        if (capture is not null)
        {
            Console.WriteLine(s_exitCode == 0 ? "PASSED" : $"FAILED (exit code {s_exitCode})");
        }

        return s_exitCode;
    }

    private static int s_exitCode;

    /// <summary>
    ///  The unattended scenario (<c>--auto</c>): page → host (<c>chrome.webview.postMessage</c>, host objects), host →
    ///  page (<c>PostWebMessageAsString/Json</c>, <c>ExecuteScriptAsync</c>), <c>CapturePreviewAsync</c>, a link and
    ///  <c>GoBack</c>. Exit codes: 0 passed, 1 a check failed or threw, 2 timeout, 3 no web engine.
    /// </summary>
    private static void RunScenario(MainForm form, string capturePath)
    {
        int step = 0;
        Task<string>? script = null;
        Task? capture = null;
        FileStream? captureStream = null;
        string? fromHost = null;
        string? hostResult = null;
        string? documentScript = null;
        System.Windows.Forms.Timer timer = new() { Interval = 300 };
        Stopwatch watch = Stopwatch.StartNew();

        void Finish(int exitCode)
        {
            s_exitCode = exitCode;
            timer.Stop();
            captureStream?.Dispose();
            form.Close();
        }

        timer.Tick += (s, e) =>
        {
            try
            {
                CoreWebView2? core = form.WebView.CoreWebView2;
                if (watch.Elapsed > TimeSpan.FromSeconds(90))
                {
                    form.Log($"Timeout at step {step}");
                    Finish(2);
                    return;
                }

                if (form.InitializationError is not null)
                {
                    Finish(3);
                    return;
                }

                switch (step)
                {
                    case 0 when core is not null && form.CompletedNavigations >= 1 && form.WebView.Source?.Port > 0:
                        script = core.ExecuteScriptAsync("document.getElementById('send').click(); document.getElementById('host').click(); 'clicked'");
                        step++;
                        break;
                    case 1 when script!.IsCompleted && form.Messages.Count >= 2:
                        form.Log($"ExecuteScriptAsync -> {script.Result}");
                        core!.PostWebMessageAsJson("{\"greeting\":\"hi from WinForms\",\"n\":42}");
                        step++;
                        break;
                    case 2:
                        script = core!.ExecuteScriptAsync("[document.getElementById('fromHost').textContent, document.getElementById('hostResult').textContent, document.getElementById('script').textContent]");
                        step++;
                        break;
                    case 3 when script!.IsCompleted:
                        string[] texts = System.Text.Json.JsonSerializer.Deserialize<string[]>(script.Result) ?? [];
                        (fromHost, hostResult, documentScript) = (texts.ElementAtOrDefault(0), texts.ElementAtOrDefault(1), texts.ElementAtOrDefault(2));
                        form.Log($"#fromHost: {fromHost}");
                        form.Log($"#hostResult: {hostResult}");
                        form.Log($"#script: {documentScript}");
                        captureStream = File.Create(capturePath);
                        capture = core!.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, captureStream);
                        step++;
                        break;
                    case 4 when capture!.IsCompleted:
                        captureStream!.Dispose();
                        captureStream = null;
                        form.Log(capture.IsCompletedSuccessfully ? $"CapturePreviewAsync: {Path.GetFullPath(capturePath)}" : $"CapturePreviewAsync failed: {capture.Exception?.InnerException?.Message}");
                        _ = core!.ExecuteScriptAsync("document.getElementById('next').click()");
                        step++;
                        break;
                    case 5 when form.WebView.Source?.AbsolutePath == "/second" && form.CompletedNavigations >= 2:
                        form.Log($"CanGoBack={form.WebView.CanGoBack}");
                        form.WebView.GoBack();
                        step++;
                        break;
                    case 6 when form.WebView.Source?.AbsolutePath == "/" && form.CompletedNavigations >= 3:
                        List<string> failures = [];
                        Check(form.Messages.Any(m => m.Contains("\"kind\":\"hello\"", StringComparison.Ordinal)), "chrome.webview.postMessage reached WebMessageReceived", failures);
                        Check(form.Calculator.Calls.Contains("Add(20, 22)"), "chrome.webview.hostObjects.calculator.Add reached the host object", failures);
                        Check(hostResult?.Contains("Add(20, 22) = 42", StringComparison.Ordinal) == true, "the page got the host object's result", failures);
                        Check(fromHost?.Contains("hi from WinForms", StringComparison.Ordinal) == true, "PostWebMessageAsJson reached the page's message listener", failures);
                        Check(documentScript?.Contains("document script of the host", StringComparison.Ordinal) == true, "AddScriptToExecuteOnDocumentCreatedAsync ran before the page", failures);
                        Check(capture!.IsCompletedSuccessfully && new FileInfo(capturePath).Length > 0, "CapturePreviewAsync wrote a picture", failures);
                        foreach (string failure in failures)
                        {
                            form.Log($"CHECK FAILED: {failure}");
                        }

                        form.Log(failures.Count == 0 ? "Done: all checks passed" : $"Done: {failures.Count} check(s) failed");
                        Finish(failures.Count == 0 ? 0 : 1);
                        break;
                }
            }
            catch (Exception ex)
            {
                form.Log(ex.ToString());
                Finish(1);
            }
        };

        form.Shown += (s, e) => timer.Start();
    }

    private static void Check(bool condition, string description, List<string> failures)
    {
        if (!condition)
        {
            failures.Add(description);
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

            string html = context.Request.Url?.AbsolutePath == "/second"
                ? "<html><head><title>Second page</title></head><body style='background:#fff4d0'><h1>Second page</h1><a href='/'>Home</a></body></html>"
                : Page;
            byte[] bytes = Encoding.UTF8.GetBytes(html);
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.ContentLength64 = bytes.Length;
            await context.Response.OutputStream.WriteAsync(bytes);
            context.Response.Close();
        }
    }
}
