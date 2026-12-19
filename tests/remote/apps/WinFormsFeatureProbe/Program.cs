// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms;
using System.Windows.Forms.Devices;
using Microsoft.Web.WebView2.WinForms;

namespace WinFormsFeatureProbe;

/// <summary>
/// A form for tests/remote/features.js: prints where its controls are on the page ("AT name x y", CSS pixels), what a
/// paste without the paste key got ("PASTE text=..."), the results of scripts in a WebView2 ("SCRIPT name=json"), the
/// messages of its page ("MESSAGE json") and a refused navigation ("BLOCKED success=...").
/// </summary>
public static class Program
{
    private const string Html = """
        <!DOCTYPE html>
        <html><head><title>Probe page</title></head>
        <body style="font-family:sans-serif;background:#eef">
        <h1 id="t">Hello from the probe</h1>
        <button id="b" onclick="chrome.webview.postMessage({ kind: 'clicked' })">Click me</button>
        <script>
          chrome.webview.addEventListener('message', (e) => chrome.webview.postMessage({ kind: 'echo', got: e.data.reply }));
          chrome.webview.postMessage({ kind: 'ready' });
        </script>
        </body></html>
        """;

    [STAThread]
    public static void Main()
    {
        Application.EnableVisualStyles();
        var form = new Form { Text = "Feature probe", ClientSize = new Size(900, 600) };
        var box = new TextBox { Name = "PasteBox", Bounds = new Rectangle(20, 20, 300, 28) };
        var paste = new Button { Name = "PasteButton", Text = "Paste", Bounds = new Rectangle(340, 18, 100, 32) };
        paste.Click += (_, _) =>
        {
            // A paste without the paste key: the clipboard read in a click handler.
            string text = Clipboard.GetText();
            box.Text = text;
            Console.WriteLine($"PASTE text={text}");
        };
        var web = new WebView2 { Name = "Web", Bounds = new Rectangle(20, 80, 600, 300) };
        form.Controls.AddRange([box, paste, web]);
        bool blocked = false;
        web.WebMessageReceived += (_, e) =>
        {
            string json = e.WebMessageAsJson;
            Console.WriteLine($"MESSAGE {json}");
            if (json.Contains("\"ready\"", StringComparison.Ordinal))
            {
                web.CoreWebView2!.PostWebMessageAsJson("{\"reply\":\"pong\"}");
            }
        };
        web.NavigationCompleted += async (_, e) =>
        {
            if (blocked)
            {
                Console.WriteLine($"BLOCKED success={e.IsSuccess}");
                return;
            }

            blocked = true;
            await Script(web, "number", "1 + 2");
            await Script(web, "text", "document.getElementById('t').textContent");
            await Script(web, "object", "({ a: [1, 2], b: 'x' })");
            await Script(web, "undefined", "undefined");
            await Script(web, "throws", "throw new Error('x')");

            // Only web pages: not the files of the user's computer.
            web.CoreWebView2!.Navigate("file:///etc/passwd");
        };
        form.Shown += async (_, _) =>
        {
            foreach (Control control in new Control[] { box, paste, web })
            {
                Point center = control.PointToScreen(new Point(control.Width / 2, control.Height / 2));
                Console.WriteLine($"AT {control.Name} {center.X} {center.Y}");
            }

            // The page (Browser): what the browser says, and scripts run in it.
            Console.WriteLine($"BROWSER available={Browser.IsAvailable} ua={Browser.UserAgent.Length > 0} url={Browser.Url} q={Browser.QueryParameters.GetValueOrDefault("q")} culture={Browser.Culture?.Name}");
            await Eval("number", "1 + 2");
            await Eval("page", "document.title.length >= 0 && typeof window");
            await Eval("promise", "new Promise((resolve) => setTimeout(() => resolve({ ok: [1, 'two'] }), 50))");
            await Eval("undefined", "undefined");
            await Eval("throws", "throw new Error('boom')");

            // Device in a browser: the page's storage, location and features.
            Browser.Storage["probe"] = "stored";
            Device.Preferences.Set("color", "blue");
            Console.WriteLine($"STORAGE probe={Browser.Storage["probe"]} color={Device.Preferences.Get("color", (string?)null)} keys={string.Join(",", Browser.Storage.Keys.Order())}");
            Location? where = await Device.Geolocation.GetLocationAsync();
            Console.WriteLine($"GEO {where?.Latitude:0.00} {where?.Longitude:0.00}");
            Console.WriteLine($"DEVICE vibrate={Device.Vibration.IsSupported} launcher={await Device.Launcher.CanOpenAsync("https://example.com/")}");

            await web.EnsureCoreWebView2Async();
            web.NavigateToString(Html);
        };
        Application.Run(form);
    }

    private static async Task Eval(string name, string script)
    {
        try
        {
            Console.WriteLine($"EVAL {name}={await Browser.EvalAsync(script) ?? "(null)"}");
        }
        catch (BrowserScriptException e)
        {
            Console.WriteLine($"EVAL {name} threw: {e.Message}");
        }
    }

    private static async Task Script(WebView2 web, string name, string script)
    {
        try
        {
            Console.WriteLine($"SCRIPT {name}={await web.ExecuteScriptAsync(script)}");
        }
        catch (Exception e)
        {
            Console.WriteLine($"SCRIPT {name} failed: {e.Message}");
        }
    }
}
