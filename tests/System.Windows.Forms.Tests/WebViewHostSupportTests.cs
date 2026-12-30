// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Cocoa;
using System.Windows.Forms.Platform.Edge;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The platform-neutral parts of the native web view hosts (WebView2, WKWebView, WebKitGTK): clip layout, host
///  messages, the prelude, the deferred event queue, and the pure mappings of the Windows and macOS hosts (which run
///  here on any OS: they make no native calls).
/// </summary>
public class WebViewHostSupportTests
{
    // ---------------------------------------------------------------------------------------------------------
    // WebViewClipLayout
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void ClipLayout_NoClip_ContainerIsTheBounds()
    {
        WebViewClipLayout layout = WebViewClipLayout.Compute(new Rectangle(10, 20, 300, 200), null);
        Assert.Equal(new Rectangle(10, 20, 300, 200), layout.Container);
        Assert.Equal(new Rectangle(0, 0, 300, 200), layout.Content);
        Assert.Null(layout.Mask);
        Assert.False(layout.IsEmpty);
    }

    [Fact]
    public void ClipLayout_RectangularClip_ContainerIsTheVisiblePart_ContentIsOffset()
    {
        // Scrolled in a panel: the top 50 and the left 30 pixels are hidden.
        WebViewClipLayout layout = WebViewClipLayout.Compute(new Rectangle(10, 20, 300, 200), [new Rectangle(40, 70, 270, 150)]);
        Assert.Equal(new Rectangle(40, 70, 270, 150), layout.Container);
        Assert.Equal(new Rectangle(-30, -50, 300, 200), layout.Content);
        Assert.Null(layout.Mask);
    }

    [Fact]
    public void ClipLayout_RectanglesCoveringTheirBoundingBox_NeedNoMask()
    {
        WebViewClipLayout layout = WebViewClipLayout.Compute(
            new Rectangle(0, 0, 100, 100),
            [new Rectangle(0, 0, 100, 40), new Rectangle(0, 40, 60, 60), new Rectangle(50, 40, 50, 60)]);
        Assert.Equal(new Rectangle(0, 0, 100, 100), layout.Container);
        Assert.Null(layout.Mask);
    }

    [Fact]
    public void ClipLayout_ControlAbove_GivesAMaskRelativeToTheContainer()
    {
        // A label over the bottom-right corner of the view (the WebBrowserDemo overlay).
        Rectangle bounds = new(8, 40, 884, 500);
        Rectangle[] visible = [new Rectangle(8, 40, 884, 430), new Rectangle(8, 470, 552, 70)];
        WebViewClipLayout layout = WebViewClipLayout.Compute(bounds, visible);
        Assert.Equal(bounds, layout.Container);
        Assert.Equal(new Rectangle(0, 0, 884, 500), layout.Content);
        Assert.NotNull(layout.Mask);
        Assert.Equal([new Rectangle(0, 0, 884, 430), new Rectangle(0, 430, 552, 70)], layout.Mask);
    }

    [Fact]
    public void ClipLayout_NothingVisible_IsEmpty()
    {
        Assert.True(WebViewClipLayout.Compute(new Rectangle(0, 0, 100, 100), []).IsEmpty);
        Assert.True(WebViewClipLayout.Compute(new Rectangle(0, 0, 100, 100), [new Rectangle(200, 0, 10, 10)]).IsEmpty);
        Assert.True(WebViewClipLayout.Compute(new Rectangle(0, 0, 100, 100), [new Rectangle(10, 10, 0, 5)]).IsEmpty);
    }

    [Fact]
    public void ClipLayout_VisiblePartsAreClippedToTheBounds()
    {
        WebViewClipLayout layout = WebViewClipLayout.Compute(new Rectangle(10, 10, 100, 100), [new Rectangle(0, 0, 50, 300)]);
        Assert.Equal(new Rectangle(10, 10, 40, 100), layout.Container);
        Assert.Equal(new Rectangle(0, 0, 100, 100), layout.Content);
        Assert.Null(layout.Mask);
    }

    [Fact]
    public void ClipLayout_Scale_ConvertsToNativeUnits()
    {
        WebViewClipLayout layout = WebViewClipLayout.Compute(new Rectangle(10, 20, 300, 200), [new Rectangle(10, 30, 300, 190)], 2);
        Assert.Equal(new Rectangle(20, 60, 600, 380), layout.Container);
        Assert.Equal(new Rectangle(0, -20, 600, 400), layout.Content);

        // Fractional scales keep the edges of adjacent rectangles together.
        WebViewClipLayout fractional = WebViewClipLayout.Compute(new Rectangle(1, 1, 3, 3), null, 1.5f);
        Assert.Equal(Rectangle.FromLTRB(2, 2, 6, 6), fractional.Container);
    }

    [Fact]
    public void CoveredArea_CountsOverlapsOnce()
    {
        Assert.Equal(0, WebViewClipLayout.CoveredArea([]));
        Assert.Equal(100, WebViewClipLayout.CoveredArea([new Rectangle(0, 0, 10, 10), new Rectangle(0, 0, 10, 10)]));
        Assert.Equal(175, WebViewClipLayout.CoveredArea([new Rectangle(0, 0, 10, 10), new Rectangle(5, 5, 10, 10)]));
        Assert.Equal(200, WebViewClipLayout.CoveredArea([new Rectangle(0, 0, 10, 10), new Rectangle(20, 20, 10, 10)]));
    }

    // ---------------------------------------------------------------------------------------------------------
    // Host messages and prelude
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void HostMessages_AreRecognized()
    {
        Assert.True(WebViewHostScripts.TryParseHostMessage("{\"t\":\"__wfntFocusLeaving\",\"forward\":true}", out WebViewHostMessage leaving));
        Assert.Equal(WebViewHostMessageKind.FocusLeaving, leaving.Kind);
        Assert.True(leaving.Forward);

        Assert.True(WebViewHostScripts.TryParseHostMessage("{\"t\":\"__wfntFocusLeaving\",\"forward\":false}", out leaving));
        Assert.False(leaving.Forward);

        Assert.True(WebViewHostScripts.TryParseHostMessage("{\"t\":\"__wfntContextMenu\",\"x\":12,\"y\":34}", out WebViewHostMessage menu));
        Assert.Equal(WebViewHostMessageKind.ContextMenu, menu.Kind);
        Assert.Equal(new Point(12, 34), menu.Location);

        Assert.True(WebViewHostScripts.TryParseHostMessage("{\"t\":\"__wfntGotFocus\"}", out WebViewHostMessage focus));
        Assert.Equal(WebViewHostMessageKind.GotFocus, focus.Kind);
    }

    [Theory]
    [InlineData("{\"t\":\"ext\",\"m\":\"Hello\",\"a\":[]}")]
    [InlineData("{\"t\":\"event\",\"h\":1,\"e\":\"click\"}")]
    [InlineData("{\"t\":\"__wfntPing\"}")]
    [InlineData("{\"t\":\"__wfntFocusLeaving\"")]
    [InlineData("not json")]
    [InlineData("")]
    public void OtherMessages_GoToThePageBridge(string message)
        => Assert.False(WebViewHostScripts.TryParseHostMessage(message, out _));

    [Fact]
    public void Prelude_DefinesTheContractFunctions()
    {
        string prelude = WebViewHostScripts.CreatePrelude("post(s);", "return send(s);", tabHandOff: true, contextMenuBySendSync: true, focusReport: true);
        Assert.Contains("window.__wfntPostMessage = function (s) { s = String(s); post(s); };", prelude);
        Assert.Contains("window.__wfntSendSync = function (s) { s = String(s); return send(s); };", prelude);
        Assert.Contains("window.__wfntFocusEdge", prelude);
        Assert.Contains("__wfntFocusLeaving", prelude);
        Assert.Contains("__wfntContextMenu", prelude);
        Assert.Contains("__wfntGotFocus", prelude);
        Assert.StartsWith("(function () {", prelude, StringComparison.Ordinal);
        Assert.Equal(prelude.Count(c => c == '{'), prelude.Count(c => c == '}'));
        Assert.Equal(prelude.Count(c => c == '('), prelude.Count(c => c == ')'));

        string minimal = WebViewHostScripts.CreatePrelude("post(s);", null, tabHandOff: false, contextMenuBySendSync: true);
        Assert.DoesNotContain("__wfntSendSync", minimal);
        Assert.DoesNotContain("__wfntFocusLeaving", minimal);
        Assert.DoesNotContain("__wfntContextMenu", minimal); // needs the synchronous channel
    }

    [Fact]
    public void Scripts_FocusEdgeAndReceiveMessage()
    {
        Assert.Null(WebViewHostScripts.FocusEdgeScript(WebViewFocusReason.Programmatic));
        Assert.Contains("__wfntFocusEdge(true)", WebViewHostScripts.FocusEdgeScript(WebViewFocusReason.Next));
        Assert.Contains("__wfntFocusEdge(false)", WebViewHostScripts.FocusEdgeScript(WebViewFocusReason.Previous));
        Assert.Equal(
            "window.__wfntReceiveMessage && window.__wfntReceiveMessage(\"say \\u0022hi\\u0022\\n\")",
            WebViewHostScripts.ReceiveMessageScript("say \"hi\"\n"));
    }

    [Fact]
    public void HostPreludes_UseTheirEngineChannels()
    {
        Assert.Contains("window.__wfntNativeWebView.postMessage(s);", WebView2WebView.Prelude);
        Assert.Contains("hostObjects.sync.wfnt", WebView2WebView.Prelude);
        Assert.Contains("window.webkit.messageHandlers.wfnt.postMessage(s);", CocoaWebView.Prelude);
        Assert.Contains("window.prompt('__wfnt_sync__', s)", CocoaWebView.Prelude);
        Assert.Contains("__wfntContextMenu", CocoaWebView.Prelude);
    }

    /// <summary>
    ///  Runs the host preludes and the WebBrowser bridge script in Node.js (when installed: CI runners have it) against
    ///  stubs of the engine channels: <c>window.external</c> answers synchronously through the sync channel, and falls
    ///  back to posted messages (promises) when the WebView2 host object does not work.
    /// </summary>
    [SkippableTheory]
    [InlineData("webview2", "sync")]
    [InlineData("webview2-broken", "async")]
    [InlineData("webkit", "sync")]
    public void Preludes_RunWithTheBridge(string engine, string expected)
    {
        string? node = FindOnPath(OperatingSystem.IsWindows() ? "node.exe" : "node");
        if (node is null)
        {
            throw new SkipException("Node.js is not installed.");
        }

        string folder = Path.Combine(Path.GetTempPath(), "wfnt-prelude-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, "prelude.js"), engine.StartsWith("webview2", StringComparison.Ordinal) ? WebView2WebView.Prelude : CocoaWebView.Prelude);
            File.WriteAllText(Path.Combine(folder, "bridge.js"), WebBrowserScriptBridge.Script);
            File.WriteAllText(Path.Combine(folder, "run.js"), """
                const vm = require('vm'), fs = require('fs'), path = require('path');
                const engine = process.argv[2], dir = path.dirname(process.argv[1]);
                const posted = [], listeners = {};
                const document = { addEventListener(t, f) { (listeners[t] = listeners[t] || []).push(f); }, querySelectorAll() { return []; }, body: { focus() {} } };
                const window = { document, addEventListener() {} };
                const reply = s => JSON.parse(s).t === '__wfntPing' ? '{}' : JSON.stringify({ r: 'sync:' + JSON.parse(s).m });
                if (engine.startsWith('webview2')) {
                  const wfnt = { Send: s => { if (engine === 'webview2-broken') { throw new Error('no host object'); } return reply(s); } };
                  window.chrome = { webview: { postMessage: s => posted.push(s), hostObjects: { sync: { wfnt } } } };
                } else {
                  window.webkit = { messageHandlers: { wfnt: { postMessage: s => posted.push(s) } } };
                  window.prompt = (m, s) => m === '__wfnt_sync__' ? reply(s) : null;
                }
                window.window = window;
                const context = vm.createContext(window);
                vm.runInContext(fs.readFileSync(path.join(dir, 'prelude.js'), 'utf8'), context);
                vm.runInContext(fs.readFileSync(path.join(dir, 'bridge.js'), 'utf8'), context);
                const result = vm.runInContext("window.external.Hello('page')", context);
                window.__wfntPostMessage('plain');
                const contextMenu = (listeners.contextmenu || []).length;
                console.log(JSON.stringify({ result: typeof result === 'string' ? result : (result && typeof result.then === 'function' ? 'promise' : String(result)), posted, contextMenu }));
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
            string[] posted = [.. root.GetProperty("posted").EnumerateArray().Select(e => e.GetString()!)];
            Assert.Contains("plain", posted);
            if (expected == "sync")
            {
                Assert.Equal("sync:Hello", root.GetProperty("result").GetString());
                Assert.DoesNotContain(posted, p => p.Contains("\"ext\"", StringComparison.Ordinal));
            }
            else
            {
                Assert.Equal("promise", root.GetProperty("result").GetString());
                Assert.Contains(posted, p => p.Contains("\"t\":\"ext\"", StringComparison.Ordinal) && p.Contains("\"m\":\"Hello\"", StringComparison.Ordinal));
            }

            // WKWebView announces its context menu through the synchronous channel; WebView2 has a native event.
            Assert.Equal(engine == "webkit" ? 1 : 0, root.GetProperty("contextMenu").GetInt32());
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

    // ---------------------------------------------------------------------------------------------------------
    // WebViewEventQueue
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void EventQueue_SchedulesOncePerBatch_AndRunsInOrder()
    {
        int scheduled = 0;
        List<string> ran = [];
        WebViewEventQueue queue = new(() => scheduled++, ex => throw ex);
        queue.Enqueue(() => ran.Add("a"));
        queue.Enqueue(() =>
        {
            ran.Add("b");
            queue.Enqueue(() => ran.Add("c")); // queued while draining: same drain
        });
        Assert.Equal(1, scheduled);
        Assert.Equal(2, queue.Count);

        Assert.True(queue.Drain());
        Assert.Equal(["a", "b", "c"], ran);
        Assert.Equal(1, scheduled);
        Assert.False(queue.Drain());

        queue.Enqueue(() => ran.Add("d"));
        Assert.Equal(2, scheduled);
        queue.Clear();
        Assert.Equal(0, queue.Count);
    }

    [Fact]
    public void EventQueue_ReportsExceptions_AndContinues()
    {
        List<Exception> reported = [];
        List<string> ran = [];
        WebViewEventQueue queue = new(() => { }, reported.Add);
        queue.Enqueue(() => throw new InvalidOperationException("boom"));
        queue.Enqueue(() => ran.Add("after"));
        queue.Drain();
        Assert.Single(reported);
        Assert.Equal(["after"], ran);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Windows host (pure parts)
    // ---------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData((uint)Keys.F5, false, false, false, Keys.F5)]
    [InlineData((uint)Keys.P, true, false, false, Keys.P | Keys.Control)]
    [InlineData((uint)Keys.S, true, false, true, Keys.S | Keys.Control | Keys.Shift)]
    [InlineData((uint)Keys.D, false, true, false, Keys.D | Keys.Alt)]
    [InlineData((uint)Keys.A, false, false, false, Keys.None)]
    [InlineData((uint)Keys.Enter, false, false, true, Keys.None)]
    [InlineData((uint)Keys.ControlKey, true, false, false, Keys.None)]
    public void WebView2_MapAccelerator(uint virtualKey, bool control, bool alt, bool shift, Keys expected)
        => Assert.Equal(expected, WebView2WebView.MapAccelerator(virtualKey, control, alt, shift));

    [Fact]
    public void WebView2_NormalizeHeadersAndVersion()
    {
        Assert.Equal(string.Empty, WebView2WebView.NormalizeHeaders(null));
        Assert.Equal("A: 1\r\nB: 2", WebView2WebView.NormalizeHeaders("A: 1\nB: 2\r\n"));
        Assert.Equal(new Version(131, 0, 2903, 70), WebView2Host.ParseVersion("131.0.2903.70"));
        Assert.Equal(new Version(132, 0, 2957, 11), WebView2Host.ParseVersion("132.0.2957.11 beta"));
        Assert.Equal(new Version(0, 0), WebView2Host.ParseVersion(null));
    }

    [Fact]
    public void WebView2_UserDataFolder_IsPerApplication()
    {
        string folder = WebView2Host.UserDataFolder();
        Assert.EndsWith(Path.Combine(WebView2Host.ApplicationName(), "WebView2"), folder, StringComparison.Ordinal);
        Assert.DoesNotContain(Path.GetInvalidFileNameChars(), WebView2Host.ApplicationName());
    }

    [Fact]
    public void WebView2_Create_ReturnsNullOffWindows()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.Null(WebView2Host.Create(null!, 1, () => { }));
        Assert.NotNull(WebView2Host.LastError);
    }

    // ---------------------------------------------------------------------------------------------------------
    // macOS host (pure parts)
    // ---------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(0x08, "c", MacMapping.CommandFlag, Keys.C | Keys.Control)]
    [InlineData(0x08, "c", MacMapping.ControlFlag | MacMapping.ShiftFlag, Keys.C | Keys.Control | Keys.Shift)]
    [InlineData(0x0E, "e", MacMapping.OptionFlag, Keys.E | Keys.Alt)]
    [InlineData(0x60, "", 0UL, Keys.F5)]
    [InlineData(0x08, "c", 0UL, Keys.None)]
    [InlineData(0x24, "\r", MacMapping.CommandFlag, Keys.Enter | Keys.Control)]
    [InlineData(0x0C, "a", MacMapping.CommandFlag, Keys.A | Keys.Control)] // AZERTY: the key at Q types 'a'
    [InlineData(0x12, null, MacMapping.CommandFlag, Keys.D1 | Keys.Control)]
    [InlineData(0x7B, "", MacMapping.CommandFlag, Keys.Left | Keys.Control)]
    public void Mac_MapShortcut(int keyCode, string? characters, ulong flags, Keys expected)
        => Assert.Equal(expected, MacMapping.MapShortcut((ushort)keyCode, characters, flags));

    [Fact]
    public void Mac_ToSuperview_FlipsForBottomLeftViews()
    {
        CGRect flipped = MacMapping.ToSuperview(new Rectangle(10, 20, 300, 200), 600, superviewFlipped: true);
        Assert.Equal((10d, 20d, 300d, 200d), (flipped.X, flipped.Y, flipped.Width, flipped.Height));

        CGRect bottomLeft = MacMapping.ToSuperview(new Rectangle(10, 20, 300, 200), 600, superviewFlipped: false);
        Assert.Equal((10d, 380d, 300d, 200d), (bottomLeft.X, bottomLeft.Y, bottomLeft.Width, bottomLeft.Height));
    }

    [Fact]
    public void Mac_ParseVersionAndHeaders()
    {
        Assert.Equal(new Version(20619, 2, 8, 11), MacMapping.ParseVersion("20619.2.8.11.10"));
        Assert.Equal(new Version(605, 1, 15), MacMapping.ParseVersion("605.1.15"));
        Assert.Equal(new Version(19, 0), MacMapping.ParseVersion("19"));
        Assert.Equal(new Version(0, 0), MacMapping.ParseVersion(null));

        Assert.Equal([("X-A", "1"), ("Content-Type", "text/plain; a=b")], CocoaWebView.ParseHeaders("X-A: 1\r\nContent-Type: text/plain; a=b\r\nbad line"));
        Assert.Empty(CocoaWebView.ParseHeaders(null));
    }

    [Fact]
    public void Mac_UniqueDownloadPath_NeverOverwrites()
    {
        string folder = Path.Combine(Path.GetTempPath(), "wfnt-downloads-" + Guid.NewGuid().ToString("N"));
        try
        {
            string first = CocoaWebView.UniqueDownloadPath("report.pdf", folder);
            Assert.Equal(Path.Combine(folder, "report.pdf"), first);
            File.WriteAllText(first, "x");
            Assert.Equal(Path.Combine(folder, "report (2).pdf"), CocoaWebView.UniqueDownloadPath("report.pdf", folder));
            Assert.Equal(Path.Combine(folder, "evil.txt"), CocoaWebView.UniqueDownloadPath("../../evil.txt", folder));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Mac_Create_ReturnsNullOffMacOS()
    {
        if (OperatingSystem.IsMacOS())
        {
            return;
        }

        Assert.Null(WKWebViewHost.Create(null!, 1, () => { }));
        Assert.NotNull(WKWebViewHost.LastError);
    }
}
