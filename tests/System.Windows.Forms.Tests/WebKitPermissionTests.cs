// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.WebKit;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace System.Windows.Forms.Tests;

/// <summary>
///  Permission requests of real pages on WebKitGTK (Linux with a display, else skipped): a click in the page calls
///  <c>navigator.clipboard.readText</c> or <c>getUserMedia</c>. The microphone and the camera are WebKit's mock devices;
///  the request, its signal and its answer are the real ones.
/// </summary>
public partial class WebKitPermissionTests : HeadlessTest, IDisposable
{
    private const string Page = """
        <body style="margin:0;height:100vh" onclick="run()"><script>
        const calls = {
          clipboard: async () => 'text ' + await navigator.clipboard.readText(),
          microphone: async () => 'tracks ' + (await navigator.mediaDevices.getUserMedia({ audio: true })).getTracks().length,
          camera: async () => 'tracks ' + (await navigator.mediaDevices.getUserMedia({ video: true })).getTracks().length,
          both: async () => 'tracks ' + (await navigator.mediaDevices.getUserMedia({ audio: true, video: true })).getTracks().length };
        async function run() {
          const kind = window.kind;
          try { document.title = kind + ': ' + await calls[kind](); } catch (e) { document.title = kind + ': ' + e.name; }
        }
        document.title = 'ready';
        </script></body>
        """;

    private static readonly List<Func<bool>> s_pumps = [];

    private Form? _form;
    private WebView2 _webView = null!;
    private WebKitWebViewBase _engine = null!;

    [LibraryImport("libwebkit2gtk-4.1.so.0", EntryPoint = "webkit_settings_set_enable_mock_capture_devices")]
    private static partial void SetMockCaptureDevices(nint settings, int enabled);

    private static void Pump(Func<bool> until, int timeout = 15000)
    {
        for (Stopwatch watch = Stopwatch.StartNew(); !until(); Thread.Sleep(2))
        {
            Assert.True(watch.ElapsedMilliseconds < timeout, "Timed out.");
            s_pumps.ForEach(p => p());
            DoEvents();
        }
    }

    private CoreWebView2? Open()
    {
        if (!OperatingSystem.IsLinux() || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
        {
            return null;
        }

        Platform.ResetWebViews();
        Platform.WebViewFactory = host => WebKitGtk.Create(host, s_pumps.Add) is WebKitWebViewBase view ? _engine = view : null!;
        _form = new() { ClientSize = new Size(300, 200) };
        _webView = new() { Dock = DockStyle.Fill };
        _form.Controls.Add(_webView);
        _form.Show();
        Task ready = _webView.EnsureCoreWebView2Async();
        Pump(() => ready.IsCompleted);
        SetMockCaptureDevices(WebKitNative.GetSettings(_engine.Handle), 1);
        CoreWebView2 core = _webView.CoreWebView2!;

        // The clipboard and the devices need an https (or localhost) page.
        WebKitNative.LoadHtml(_engine.Handle, Page, "https://editor.example.com/doc?id=1");
        Pump(() => core.DocumentTitle == "ready");
        return core;
    }

    /// <summary>The user clicks in the page, which asks for <paramref name="kind"/>.</summary>
    private void Click(CoreWebView2 core, string kind)
    {
        Task<string> set = core.ExecuteScriptAsync($"window.kind = '{kind}'; document.title = 'asking'");
        Pump(() => set.IsCompleted && core.DocumentTitle == "asking");
        IPlatformOffscreenWebView view = (IPlatformOffscreenWebView)_engine;
        view.SendMouse(WebViewMouseKind.Move, new Point(100, 100), MouseButtons.None, 0, 0, Keys.None);
        view.SendMouse(WebViewMouseKind.Down, new Point(100, 100), MouseButtons.Left, 1, 0, Keys.None);
        view.SendMouse(WebViewMouseKind.Up, new Point(100, 100), MouseButtons.Left, 1, 0, Keys.None);
    }

    private string Result(CoreWebView2 core)
    {
        Pump(() => core.DocumentTitle != "asking");
        return core.DocumentTitle;
    }

    private static string Allowed(string kind) => kind switch
    {
        "clipboard" => "clipboard: text",
        "both" => "both: tracks 2",
        _ => kind + ": tracks 1",
    };

    public new void Dispose()
    {
        _form?.Dispose();
        base.Dispose();
        GC.SuppressFinalize(this);
    }

    [Theory]
    [InlineData("clipboard", CoreWebView2PermissionKind.ClipboardRead)]
    [InlineData("microphone", CoreWebView2PermissionKind.Microphone)]
    [InlineData("camera", CoreWebView2PermissionKind.Camera)]
    public void AllowDenyDefaultAndDeferred(string kind, CoreWebView2PermissionKind expected)
    {
        // (each answer in a page of its own: WebKit keeps the answer about a device for the page)
        foreach (string answer in (string[])["none", "deny", "allow", "deferred"])
        {
            if (Open() is not { } core)
            {
                return;
            }

            using (_form)
            {
                List<CoreWebView2PermissionRequestedEventArgs> requests = [];
                CoreWebView2Deferral? deferral = null;
                if (answer != "none")
                {
                    core.PermissionRequested += (_, e) =>
                    {
                        requests.Add(e);
                        if (answer == "deferred")
                        {
                            deferral = e.GetDeferral();
                        }
                        else
                        {
                            e.State = answer == "allow" ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
                        }
                    };
                }

                Click(core, kind);
                if (answer == "deferred")
                {
                    Pump(() => deferral is not null);
                    Stopwatch wait = Stopwatch.StartNew();
                    Pump(() => wait.ElapsedMilliseconds > 300);
                    Assert.Equal("asking", core.DocumentTitle);
                    requests[0].State = CoreWebView2PermissionState.Allow;
                    deferral!.Complete();
                }

                string result = Result(core);
                if (answer is "allow" or "deferred")
                {
                    Assert.StartsWith(Allowed(kind), result);
                }
                else
                {
                    Assert.Equal(kind + ": NotAllowedError", result);
                }

                if (answer != "none")
                {
                    CoreWebView2PermissionRequestedEventArgs request = Assert.Single(requests);
                    Assert.Equal(expected, request.PermissionKind);
                    Assert.Equal("https://editor.example.com/", request.Uri);
                    Assert.Equal(kind == "clipboard", request.IsUserInitiated);
                }
            }
        }
    }

    [Theory]
    [InlineData(true, true, "both: tracks 2")]
    [InlineData(true, false, "both: NotAllowedError")]
    [InlineData(false, true, "both: NotAllowedError")]
    public void MicrophoneAndCamera_NeedBoth(bool microphone, bool camera, string expected)
    {
        if (Open() is not { } core)
        {
            return;
        }

        core.PermissionRequested += (_, e) => e.State = (e.PermissionKind == CoreWebView2PermissionKind.Microphone ? microphone : camera)
            ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
        Click(core, "both");
        Assert.Equal(expected, Result(core));
    }

    [Theory]
    [InlineData("clipboard")]
    [InlineData("microphone")]
    [InlineData("camera")]
    public void ClosingTheView_WhileARequestWaits(string kind)
    {
        if (Open() is not { } core)
        {
            return;
        }

        CoreWebView2PermissionRequestedEventArgs? request = null;
        CoreWebView2Deferral? deferral = null;
        core.PermissionRequested += (_, e) => (request, deferral) = (e, e.GetDeferral());
        WebViewPermissionRequestedEventArgs? native = null;
        ((IPlatformWebView)_engine).PermissionRequested += (_, e) => native = e;
        Click(core, kind);
        Pump(() => deferral is not null);
        Assert.False(native!.IsDecided);
        _form!.Dispose();
        Assert.True(native.IsDecided);

        // The answer that comes too late touches nothing, and the next view works.
        request!.State = CoreWebView2PermissionState.Allow;
        deferral!.Complete();
        core = Open()!;
        core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Allow;
        Click(core, kind);
        Assert.StartsWith(Allowed(kind), Result(core));
    }
}
