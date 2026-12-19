// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.WebKit;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The platform-neutral parts of the Android, iOS and Linux (POST, WPE) web view hosts: region arithmetic against
///  windows drawn in the same view, document scripts written into HTML or claimed once per document, HTTP helpers, the
///  error mappings, the navigation tracker, and the Android and iOS preludes run in Node.js with the bridge script.
/// </summary>
public class WebViewHostMobileTests
{
    // ---------------------------------------------------------------------------------------------------------
    // WebViewRegion
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Exclude_NothingCovers_KeepsTheRegion()
    {
        Rectangle bounds = new(0, 0, 100, 100);
        Assert.Null(WebViewRegion.Exclude(bounds, null, [new Rectangle(200, 0, 50, 50)]));
        Rectangle[] visible = [new Rectangle(0, 0, 100, 50)];
        Assert.Same(visible, WebViewRegion.Exclude(bounds, visible, []));
    }

    [Fact]
    public void Exclude_AMenuOverTheCorner_LeavesItOut()
    {
        Rectangle bounds = new(10, 10, 200, 100);
        Rectangle menu = new(150, 50, 100, 200);
        Rectangle[] region = WebViewRegion.Exclude(bounds, null, [menu])!;
        Assert.Equal(200 * 100 - (60 * 60), (int)WebViewClipLayout.CoveredArea(region));
        foreach (Rectangle r in region)
        {
            Assert.False(r.IntersectsWith(menu));
            Assert.True(bounds.Contains(r));
        }
    }

    [Fact]
    public void Exclude_CoversEverything_LeavesNothing()
    {
        Rectangle[] region = WebViewRegion.Exclude(new Rectangle(10, 10, 50, 50), [new Rectangle(10, 10, 50, 20)], [new Rectangle(0, 0, 100, 100)])!;
        Assert.Empty(region);
        Assert.True(WebViewClipLayout.Compute(new Rectangle(10, 10, 50, 50), region).IsEmpty);
    }

    [Fact]
    public void Subtract_AHoleInTheMiddle_GivesFourBands()
    {
        List<Rectangle> parts = [];
        WebViewRegion.Subtract(new Rectangle(0, 0, 100, 100), new Rectangle(40, 40, 20, 20), parts);
        Assert.Equal(4, parts.Count);
        Assert.Equal(100 * 100 - 400, (int)WebViewClipLayout.CoveredArea(parts));
    }

    [Fact]
    public void Offset_MovesTheRectangles()
    {
        Assert.Null(WebViewRegion.Offset(null, 5, 5));
        Assert.Equal([new Rectangle(15, 25, 10, 10)], WebViewRegion.Offset([new Rectangle(10, 20, 10, 10)], 5, 5)!);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Document scripts in HTML
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void InjectIntoHtml_GoesAfterTheDoctype_BeforeThePageScripts()
    {
        string html = "<!DOCTYPE html>\n<html><head><script>page()</script></head></html>";
        string result = WebViewHostScripts.InjectIntoHtml(html, ["one()", "two()"]);
        Assert.StartsWith("<!DOCTYPE html><script>document.__wfntDocumentScripts = true;</script><script>one()</script><script>two()</script>", result, StringComparison.Ordinal);
        Assert.True(result.IndexOf("one()", StringComparison.Ordinal) < result.IndexOf("page()", StringComparison.Ordinal));
    }

    [Fact]
    public void InjectIntoHtml_WithoutDoctype_GoesFirst_AndEscapesEndTags()
    {
        string result = WebViewHostScripts.InjectIntoHtml("<p>hi</p>", ["var s = '</SCRIPT>';"]);
        Assert.StartsWith("<script>document.__wfntDocumentScripts = true;</script><script>var s = '<\\/SCRIPT>';</script><p>hi</p>", result, StringComparison.Ordinal);
        Assert.Equal("<p>x</p>", WebViewHostScripts.InjectIntoHtml("<p>x</p>", []));
    }

    [Fact]
    public void InjectIntoHtml_KeepsALeadingCommentBeforeTheDoctype()
    {
        string result = WebViewHostScripts.InjectIntoHtml("<!-- generated -->\n<!doctype html><html></html>", ["a()"]);
        Assert.StartsWith("<!-- generated -->\n<!doctype html><script>", result, StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------------------------------------------------
    // HTTP helpers
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Http_ParseHeadersAndContentTypes()
    {
        Assert.Equal([("X-Test", "42"), ("Referer", "http://a/b")], WebViewHttp.ParseHeaders("X-Test: 42\r\nReferer: http://a/b\r\nbroken\r\n").ToList());
        Assert.Empty(WebViewHttp.ParseHeaders(null));
        Assert.Equal("application/x-www-form-urlencoded", WebViewHttp.PostContentType("X-Test: 1"));
        Assert.Equal("application/json", WebViewHttp.PostContentType("content-type: application/json\r\n"));
        Assert.Equal(("text/html", "utf-8"), WebViewHttp.ParseContentType("Text/HTML; Charset=\"utf-8\""));
        Assert.Equal(("application/json", null), WebViewHttp.ParseContentType("application/json"));
        Assert.Equal(("application/octet-stream", null), WebViewHttp.ParseContentType(null));
    }

    // ---------------------------------------------------------------------------------------------------------
    // Error mappings
    // ---------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(-2, WebViewErrorKind.HostNameNotResolved)]
    [InlineData(-6, WebViewErrorKind.CannotConnect)]
    [InlineData(-8, WebViewErrorKind.Timeout)]
    [InlineData(-11, WebViewErrorKind.CertificateIsInvalid)]
    [InlineData(-9, WebViewErrorKind.RedirectFailed)]
    [InlineData(-1, WebViewErrorKind.Unknown)]
    public void Errors_Android(int code, WebViewErrorKind expected) => Assert.Equal(expected, WebViewErrorMapping.FromAndroid(code));

    [Theory]
    [InlineData(-999, WebViewErrorKind.OperationCanceled)]
    [InlineData(-1001, WebViewErrorKind.Timeout)]
    [InlineData(-1003, WebViewErrorKind.HostNameNotResolved)]
    [InlineData(-1004, WebViewErrorKind.CannotConnect)]
    [InlineData(-1005, WebViewErrorKind.ConnectionReset)]
    [InlineData(-1009, WebViewErrorKind.Disconnected)]
    [InlineData(-1202, WebViewErrorKind.CertificateIsInvalid)]
    [InlineData(-1201, WebViewErrorKind.CertificateExpired)]
    public void Errors_NSUrl(long code, WebViewErrorKind expected) => Assert.Equal(expected, WebViewErrorMapping.FromNSUrlError(code));

    [Theory]
    [InlineData("g-resolver-error-quark", 0, WebViewErrorKind.HostNameNotResolved)]
    [InlineData("g-io-error-quark", 39, WebViewErrorKind.CannotConnect)]
    [InlineData("g-io-error-quark", 24, WebViewErrorKind.Timeout)]
    [InlineData("g-io-error-quark", 19, WebViewErrorKind.OperationCanceled)]
    [InlineData("g-tls-error-quark", 3, WebViewErrorKind.CertificateIsInvalid)]
    [InlineData("soup-session-error-quark", 2, WebViewErrorKind.RedirectFailed)]
    [InlineData("other", 1, WebViewErrorKind.Unknown)]
    public void Errors_GLib(string domain, int code, WebViewErrorKind expected) => Assert.Equal(expected, WebViewErrorMapping.FromGError(domain, code));

    [Fact]
    public void Errors_SslAndTheWebView2Values()
    {
        Assert.Equal(WebViewErrorKind.CertificateExpired, WebViewErrorMapping.FromAndroidSsl(1));
        Assert.Equal(WebViewErrorKind.CertificateCommonNameIsIncorrect, WebViewErrorMapping.FromAndroidSsl(2));
        Assert.Equal(WebViewErrorKind.CertificateIsInvalid, WebViewErrorMapping.FromAndroidSsl(3));

        // The kinds are CoreWebView2WebErrorStatus values (the WebView2 control casts them).
        foreach (WebViewErrorKind kind in Enum.GetValues<WebViewErrorKind>())
        {
            Assert.Equal(kind.ToString(), ((Microsoft.Web.WebView2.Core.CoreWebView2WebErrorStatus)(int)kind).ToString());
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // WebViewNavigationTracker
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Tracker_OneCommitAndOneCompletionPerDocument()
    {
        WebViewNavigationTracker tracker = new();
        tracker.Starting();
        Assert.True(tracker.Committed("https://example.com/"));
        Assert.False(tracker.Committed("https://example.com/"));
        Assert.True(tracker.IsLoading);
        WebViewNavigationCompletedEventArgs? done = tracker.Finished("https://example.com/");
        Assert.NotNull(done);
        Assert.True(done.IsSuccess);
        Assert.Equal(200, done.HttpStatusCode);
        Assert.Equal(new Uri("https://example.com/"), done.Uri);
        Assert.Null(tracker.Finished("https://example.com/"));
    }

    [Fact]
    public void Tracker_ErrorBeforeOrAfterTheCommitOfTheErrorPage_FailsTheNavigation()
    {
        WebViewNavigationTracker tracker = new();
        tracker.Starting();
        tracker.Failed(WebViewErrorKind.HostNameNotResolved, "net::ERR_NAME_NOT_RESOLVED");
        Assert.True(tracker.Committed("https://nowhere.invalid/"));
        WebViewNavigationCompletedEventArgs done = tracker.Finished("https://nowhere.invalid/")!;
        Assert.False(done.IsSuccess);
        Assert.Equal(WebViewErrorKind.HostNameNotResolved, done.ErrorKind);
        Assert.Equal("net::ERR_NAME_NOT_RESOLVED", done.Error);

        // The next navigation starts clean.
        tracker.Starting();
        tracker.Committed("https://example.com/");
        Assert.True(tracker.Finished("https://example.com/")!.IsSuccess);
    }

    [Fact]
    public void Tracker_FailureWithoutCommit_IsReportedOnce()
    {
        WebViewNavigationTracker tracker = new();
        tracker.Starting();
        tracker.Failed(WebViewErrorKind.CannotConnect, null);
        WebViewNavigationCompletedEventArgs done = tracker.Finished("https://down.example/")!;
        Assert.False(done.IsSuccess);
        Assert.Equal("CannotConnect", done.Error);
        Assert.Null(tracker.Finished("https://down.example/"));
    }

    [Fact]
    public void Tracker_HttpErrorStatus_FailsWithTheStatus()
    {
        WebViewNavigationTracker tracker = new();
        tracker.Starting();
        tracker.Committed("http://example.com/missing");
        tracker.HttpStatus(404);
        WebViewNavigationCompletedEventArgs done = tracker.Finished("http://example.com/missing")!;
        Assert.False(done.IsSuccess);
        Assert.Equal(404, done.HttpStatusCode);
    }

    [Fact]
    public void Tracker_StringDocuments_ReportAboutBlank()
    {
        WebViewNavigationTracker tracker = new();
        tracker.Starting(stringDocument: true);
        Assert.True(tracker.Committed("data:text/html;charset=utf-8;base64,PHA+"));
        Assert.Equal(new Uri("about:blank"), tracker.Source);
        WebViewNavigationCompletedEventArgs done = tracker.Finished("data:text/html;charset=utf-8;base64,PHA+")!;
        Assert.True(done.IsSuccess);
        Assert.Equal(0, done.HttpStatusCode);

        // A link from the string document to a real page.
        tracker.Starting();
        Assert.True(tracker.Committed("file:///tmp/two.html"));
        Assert.Equal(new Uri("file:///tmp/two.html"), tracker.Source);
    }

    [Fact]
    public void Tracker_SameDocumentNavigation_ChangesTheSourceOnlyWhenIdle()
    {
        WebViewNavigationTracker tracker = new();
        tracker.Starting();
        tracker.Committed("https://example.com/a");
        tracker.SameDocumentNavigated("https://example.com/ignored");
        Assert.Equal(new Uri("https://example.com/a"), tracker.Source);
        tracker.Finished("https://example.com/a");
        tracker.SameDocumentNavigated("https://example.com/a#part");
        Assert.Equal(new Uri("https://example.com/a#part"), tracker.Source);
        Assert.False(tracker.IsLoading);
    }

    // ---------------------------------------------------------------------------------------------------------
    // WPE input mapping
    // ---------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(Keys.Return, 0xFF0Du)]
    [InlineData(Keys.Back, 0xFF08u)]
    [InlineData(Keys.Tab, 0xFF09u)]
    [InlineData(Keys.Tab | Keys.Shift, 0xFE20u)]
    [InlineData(Keys.Left, 0xFF51u)]
    [InlineData(Keys.End, 0xFF57u)]
    [InlineData(Keys.F5, 0xFFC2u)]
    [InlineData(Keys.A, 0u)]
    [InlineData(Keys.A | Keys.Shift, 0u)]
    [InlineData(Keys.A | Keys.Control, (uint)'a')]
    [InlineData(Keys.D7 | Keys.Alt, (uint)'7')]
    [InlineData(Keys.Space, 0u)]
    [InlineData(Keys.ControlKey, 0xFFE3u)]
    public void Wpe_KeyKeysyms(Keys keyData, uint expected) => Assert.Equal(expected, WpeInput.KeyKeysym(keyData));

    [Fact]
    public void Wpe_CharactersModifiersAndButtons()
    {
        Assert.Equal((uint)'w', WpeInput.CharacterKeysym('w'));
        Assert.Equal(0xE9u, WpeInput.CharacterKeysym('é'));
        Assert.Equal(0x010020ACu, WpeInput.CharacterKeysym('€'));
        Assert.Equal(WpeInput.ModifierControl | WpeInput.ModifierShift | WpeInput.ModifierButton1, WpeInput.Modifiers(Keys.Control | Keys.Shift, MouseButtons.Left));
        Assert.Equal(WpeInput.ModifierAlt | WpeInput.ModifierButton2 | WpeInput.ModifierButton3, WpeInput.Modifiers(Keys.Alt, MouseButtons.Right | MouseButtons.Middle));
        Assert.Equal(1u, WpeInput.Button(MouseButtons.Left));
        Assert.Equal(2u, WpeInput.Button(MouseButtons.Right));
        Assert.Equal(3u, WpeInput.Button(MouseButtons.Middle));
        Assert.Equal(0u, WpeInput.Button(MouseButtons.XButton1));
        Assert.Equal(40.0, WpeInput.WheelPixels(120));
        Assert.Equal(-20.0, WpeInput.WheelPixels(-60));
    }

    [Fact]
    public void Wpe_Create_ReturnsNullWithoutTheEngine()
    {
        // Ubuntu 24.04 (and every OS but Linux) has no WPE WebKit 2.0: the control then paints its placeholder.
        if (WpeWebKit.IsInstalled)
        {
            return;
        }

        Assert.Null(WpeWebKit.Create(null!, _ => { }));
        Assert.False(string.IsNullOrEmpty(WpeWebKit.LastError));
    }

    // ---------------------------------------------------------------------------------------------------------
    // Preludes (Node.js)
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void MobilePreludes_UseTheirChannels()
    {
        Assert.Contains("window.__wfntAndroid.postMessage(s);", WebViewHostScripts.AndroidPrelude);
        Assert.Contains("return window.__wfntAndroid.sendSync(s);", WebViewHostScripts.AndroidPrelude);
        Assert.Contains("window.webkit.messageHandlers.wfnt.postMessage(s);", WebViewHostScripts.IOSPrelude);
        Assert.Contains("window.prompt('__wfnt_sync__', s)", WebViewHostScripts.IOSPrelude);
        Assert.Contains("__wfntGotFocus", WebViewHostScripts.IOSPrelude);
    }

    /// <summary>
    ///  The Android and iOS preludes with the WebBrowser bridge in Node.js (when installed) against stubs of the
    ///  engines' channels: <c>window.external</c> answers synchronously, messages are posted, the context menu asks the
    ///  host, and the document claim of <see cref="WebViewHostScripts.ClaimDocumentScript"/> succeeds once.
    /// </summary>
    [Theory]
    [InlineData("android")]
    [InlineData("ios")]
    public void MobilePreludes_RunWithTheBridge(string engine)
    {
        string? node = FindOnPath(OperatingSystem.IsWindows() ? "node.exe" : "node");
        if (node is null)
        {
            return;
        }

        string folder = Path.Combine(Path.GetTempPath(), "wfnt-mobile-prelude-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, "prelude.js"), engine == "android" ? WebViewHostScripts.AndroidPrelude : WebViewHostScripts.IOSPrelude);
            File.WriteAllText(Path.Combine(folder, "bridge.js"), WebBrowserScriptBridge.Script);
            File.WriteAllText(Path.Combine(folder, "claim.js"), WebViewHostScripts.ClaimDocumentScript);
            File.WriteAllText(Path.Combine(folder, "run.js"), """
                const vm = require('vm'), fs = require('fs'), path = require('path');
                const engine = process.argv[2], dir = path.dirname(process.argv[1]);
                const posted = [], listeners = {};
                const document = { addEventListener(t, f) { (listeners[t] = listeners[t] || []).push(f); }, querySelectorAll() { return []; }, body: { focus() {} } };
                const window = { document, addEventListener() {} };
                const reply = s => { const m = JSON.parse(s); return m.t === '__wfntContextMenu' ? 'cancel' : m.t === '__wfntPing' ? '{}' : JSON.stringify({ r: 'sync:' + m.m }); };
                if (engine === 'android') {
                  window.__wfntAndroid = { postMessage: s => posted.push(s), sendSync: reply };
                } else {
                  window.webkit = { messageHandlers: { wfnt: { postMessage: s => posted.push(s) } } };
                  window.prompt = (m, s) => m === '__wfnt_sync__' ? reply(s) : null;
                }
                window.window = window;
                const context = vm.createContext(window);
                const claim = fs.readFileSync(path.join(dir, 'claim.js'), 'utf8');
                const first = vm.runInContext(claim, context), second = vm.runInContext(claim, context);
                vm.runInContext(fs.readFileSync(path.join(dir, 'prelude.js'), 'utf8'), context);
                vm.runInContext(fs.readFileSync(path.join(dir, 'bridge.js'), 'utf8'), context);
                const result = vm.runInContext("window.external.Hello('page')", context);
                window.__wfntPostMessage('plain');
                let prevented = false;
                (listeners.contextmenu || []).forEach(f => f({ clientX: 3, clientY: 4, preventDefault() { prevented = true; } }));
                console.log(JSON.stringify({ result: String(result), posted, prevented, first, second }));
                """);
            using Diagnostics.Process process = Diagnostics.Process.Start(new Diagnostics.ProcessStartInfo(node, [Path.Combine(folder, "run.js"), engine])
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            })!;
            string output = process.StandardOutput.ReadToEnd();
            string error = process.StandardError.ReadToEnd();
            process.WaitForExit();
            Assert.True(process.ExitCode == 0, error);

            using Text.Json.JsonDocument json = Text.Json.JsonDocument.Parse(output);
            Text.Json.JsonElement root = json.RootElement;
            Assert.Equal("sync:Hello", root.GetProperty("result").GetString());
            Assert.Contains("plain", root.GetProperty("posted").EnumerateArray().Select(e => e.GetString()));
            Assert.True(root.GetProperty("prevented").GetBoolean());
            Assert.True(root.GetProperty("first").GetBoolean());
            Assert.False(root.GetProperty("second").GetBoolean());
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static string? FindOnPath(string program)
    {
        foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            string candidate = Path.Combine(directory, program);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }
}
