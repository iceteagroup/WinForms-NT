// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Cocoa;
using System.Windows.Forms.Platform.Edge;
using System.Windows.Forms.Platform.Headless;
using System.Windows.Forms.Platform.WebKit;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The developer tools of the web views (docs/WEBVIEW2.md, "Developer tools"): on by default as in Microsoft's WebView2,
///  the WebView2 control's setting and the engine always agreeing, and a missing engine reported with its reason.
/// </summary>
public class WebViewDevToolsTests : HeadlessTest, IDisposable
{
    public WebViewDevToolsTests() => Platform.ResetWebViews();

    void IDisposable.Dispose()
    {
        Platform.ResetWebViews();
        NTWebViewSite.ReportEngineUnavailable(null);
        Dispose();
    }

    private static void Wait(Task task)
    {
        for (int i = 0; i < 500 && !task.IsCompleted; i++)
        {
            DoEvents();
            Thread.Sleep(2);
        }

        task.GetAwaiter().GetResult();
    }

    [Fact]
    public void TheEngineHosts_DefaultToDevToolsOn_AsMicrosoftsWebView2()
    {
        // Edge WebView2 used to default to Debugger.IsAttached: no DevTools, no F12, a silent OpenDevToolsWindow.
        bool[] defaults = [WebView2WebView.DefaultDevToolsEnabled, WebKitWebViewBase.DefaultDevToolsEnabled, CocoaWebView.DefaultDevToolsEnabled];
        Assert.All(defaults, Assert.True);
    }

    [Fact]
    public void Settings_AreOnByDefault_AndTheEngineAgreesFromItsFirstMoment()
    {
        // The headless engine starts with the developer tools off (an engine whose own default differs).
        List<HeadlessWebView> created = [];
        Platform.WebViewCreated += created.Add;
        Form form = new() { ClientSize = new Size(300, 300) };
        WebView2 webView = new() { Dock = DockStyle.Fill };
        form.Controls.Add(webView);
        form.Show();
        DoEvents();
        using (form)
        {
            bool? engineAtInitialization = null;
            bool? settingAtInitialization = null;
            webView.CoreWebView2InitializationCompleted += (_, _) =>
            {
                settingAtInitialization = webView.CoreWebView2!.Settings.AreDevToolsEnabled;
                engineAtInitialization = webView.NTWebView!.DevToolsEnabled;
            };

            Wait(webView.EnsureCoreWebView2Async());
            HeadlessWebView view = Assert.Single(created);
            CoreWebView2Settings settings = webView.CoreWebView2!.Settings;

            // Nobody touched the setting: it reads true, and the engine has it, from before the application sees the core.
            Assert.True(settings.AreDevToolsEnabled);
            Assert.True(view.DevToolsEnabled);
            Assert.True(settingAtInitialization);
            Assert.True(engineAtInitialization);
            Assert.Equal("DevToolsEnabled True", view.Log.First(l => l.StartsWith("DevToolsEnabled", StringComparison.Ordinal)));

            // OpenDevToolsWindow reaches the engine with the default setting.
            webView.CoreWebView2.OpenDevToolsWindow();
            Assert.Equal(1, view.DevToolsOpenCount);

            // Every change keeps them equal.
            foreach (bool value in new[] { false, true, false, true })
            {
                settings.AreDevToolsEnabled = value;
                Assert.Equal(value, settings.AreDevToolsEnabled);
                Assert.Equal(value, view.DevToolsEnabled);
            }
        }

        Platform.WebViewCreated -= created.Add;
    }

    [Fact]
    public void NoEngine_TheExceptionSaysWhyAndWhatToInstall()
    {
        Platform.WebViewSupported = false;
        NTWebViewSite.ReportEngineUnavailable(
            "WebKitGTK 4.1 is not installed (libwebkit2gtk-4.1.so.0 or libgtk-3.so.0 not found). Install it (Ubuntu, Debian: sudo apt install libwebkit2gtk-4.1-0).");
        Form form = new() { ClientSize = new Size(300, 300) };
        WebView2 webView = new() { Dock = DockStyle.Fill };
        form.Controls.Add(webView);
        form.Show();
        DoEvents();
        using (form)
        {
            WebView2RuntimeNotFoundException e = Assert.Throws<WebView2RuntimeNotFoundException>(() => Wait(webView.EnsureCoreWebView2Async()));
            Assert.Contains("No web engine is available", e.Message);
            Assert.Contains("apt install libwebkit2gtk-4.1-0", e.Message);
        }
    }

    [Fact]
    public void NoEngine_WithoutAReason_KeepsTheGenericMessage()
    {
        Platform.WebViewSupported = false;
        NTWebViewSite.ReportEngineUnavailable(null);
        Form form = new() { ClientSize = new Size(300, 300) };
        WebView2 webView = new() { Dock = DockStyle.Fill };
        form.Controls.Add(webView);
        form.Show();
        DoEvents();
        using (form)
        {
            WebView2RuntimeNotFoundException e = Assert.Throws<WebView2RuntimeNotFoundException>(() => Wait(webView.EnsureCoreWebView2Async()));
            Assert.Equal("No web engine is available on this platform.", e.Message);
        }
    }
}
