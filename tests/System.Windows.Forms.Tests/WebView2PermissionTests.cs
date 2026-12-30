// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace System.Windows.Forms.Tests;

/// <summary>
///  <see cref="CoreWebView2.PermissionRequested"/> on the headless engine: who answers a page's request, when, and how
///  often. The same requests on WebKitGTK: <see cref="WebKitPermissionTests"/>.
/// </summary>
public class WebView2PermissionTests : HeadlessTest
{
    private readonly List<bool?> _answers = [];

    public WebView2PermissionTests()
    {
        Platform.ResetWebViews();
    }

    private (Form Form, CoreWebView2 Core, HeadlessWebView View) Create()
    {
        Form form = new() { ClientSize = new Size(400, 300) };
        WebView2 webView = new() { Dock = DockStyle.Fill };
        form.Controls.Add(webView);
        form.Show();
        DoEvents();
        Task ready = webView.EnsureCoreWebView2Async();
        for (int i = 0; i < 200 && !ready.IsCompleted; i++)
        {
            DoEvents();
        }

        CoreWebView2 core = webView.CoreWebView2!;
        core.Navigate("https://editor.example.com:8443/doc?id=1");
        DoEvents();
        return (form, core, Platform.WebViews[^1]);
    }

    private void Request(HeadlessWebView view, params WebViewPermissionKind[] kinds)
    {
        view.RequestPermission(_answers.Add, kinds);
        DoEvents();
    }

    [Theory]
    [InlineData(WebViewPermissionKind.ClipboardRead, CoreWebView2PermissionState.Allow, true)]
    [InlineData(WebViewPermissionKind.ClipboardRead, CoreWebView2PermissionState.Deny, false)]
    [InlineData(WebViewPermissionKind.Microphone, CoreWebView2PermissionState.Allow, true)]
    [InlineData(WebViewPermissionKind.Microphone, CoreWebView2PermissionState.Deny, false)]
    [InlineData(WebViewPermissionKind.Camera, CoreWebView2PermissionState.Allow, true)]
    [InlineData(WebViewPermissionKind.Camera, CoreWebView2PermissionState.Default, null)]
    public void TheHandlerAnswers(WebViewPermissionKind kind, CoreWebView2PermissionState state, bool? expected)
    {
        (Form form, CoreWebView2 core, HeadlessWebView view) = Create();
        using (form)
        {
            CoreWebView2PermissionRequestedEventArgs? args = null;
            int thread = 0;
            core.PermissionRequested += (s, e) =>
            {
                Assert.Same(core, s);
                (args, thread) = (e, Environment.CurrentManagedThreadId);
                e.State = state;
            };
            Request(view, kind);
            Assert.Equal([expected], _answers);
            Assert.Equal((int)kind, (int)args!.PermissionKind);
            Assert.Equal("https://editor.example.com:8443/", args.Uri);
            Assert.True(args.IsUserInitiated);
            Assert.Equal(Environment.CurrentManagedThreadId, thread);
        }
    }

    [Fact]
    public void WithoutAHandler_TheEngineDecides()
    {
        (Form form, _, HeadlessWebView view) = Create();
        using (form)
        {
            Request(view, WebViewPermissionKind.ClipboardRead);
            Assert.Equal([null], _answers);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADeferral_AnswersLater_AndOnce(bool onAnotherThread)
    {
        (Form form, CoreWebView2 core, HeadlessWebView view) = Create();
        using (form)
        {
            CoreWebView2PermissionRequestedEventArgs? args = null;
            CoreWebView2Deferral? deferral = null;
            core.PermissionRequested += (_, e) => (args, deferral) = (e, e.GetDeferral());
            Request(view, WebViewPermissionKind.Microphone);
            Assert.Empty(_answers);

            args!.State = CoreWebView2PermissionState.Allow;
            if (onAnotherThread)
            {
                Thread thread = new(deferral!.Complete);
                thread.Start();
                thread.Join();
                Assert.Empty(_answers);
            }
            else
            {
                deferral!.Complete();
            }

            deferral.Complete();
            DoEvents();
            args.State = CoreWebView2PermissionState.Deny;
            deferral.Complete();
            Assert.Equal([true], _answers);
        }
    }

    [Theory]
    [InlineData(CoreWebView2PermissionState.Allow, CoreWebView2PermissionState.Allow, true, 2)]
    [InlineData(CoreWebView2PermissionState.Allow, CoreWebView2PermissionState.Deny, false, 2)]
    [InlineData(CoreWebView2PermissionState.Allow, CoreWebView2PermissionState.Default, null, 2)]
    [InlineData(CoreWebView2PermissionState.Deny, CoreWebView2PermissionState.Allow, false, 1)]
    public void MicrophoneAndCamera_NeedBoth(CoreWebView2PermissionState microphone, CoreWebView2PermissionState camera, bool? expected, int raised)
    {
        (Form form, CoreWebView2 core, HeadlessWebView view) = Create();
        using (form)
        {
            int count = 0;
            core.PermissionRequested += (_, e) =>
            {
                count++;
                e.State = e.PermissionKind == CoreWebView2PermissionKind.Microphone ? microphone : camera;
            };
            Request(view, WebViewPermissionKind.Microphone, WebViewPermissionKind.Camera);
            Assert.Equal([expected], _answers);
            Assert.Equal(raised, count);
        }
    }

    [Fact]
    public void ClosingTheView_DeniesWhatIsPending_AndIgnoresTheLateAnswer()
    {
        (Form form, CoreWebView2 core, HeadlessWebView view) = Create();
        CoreWebView2PermissionRequestedEventArgs? args = null;
        CoreWebView2Deferral? deferral = null;
        int raised = 0;
        core.PermissionRequested += (_, e) =>
        {
            raised++;
            (args, deferral) = (e, e.GetDeferral());
        };
        Request(view, WebViewPermissionKind.Microphone, WebViewPermissionKind.Camera);
        form.Dispose();
        Assert.Equal([false], _answers);

        args!.State = CoreWebView2PermissionState.Allow;
        deferral!.Complete();
        DoEvents();
        Assert.Equal([false], _answers);
        Assert.Equal(1, raised);
    }

    [Fact]
    public void AHandlerThatThrows_DoesNotLeaveTheRequestOpen()
    {
        (Form form, CoreWebView2 core, HeadlessWebView view) = Create();
        using (form)
        {
            core.PermissionRequested += (_, _) => throw new InvalidOperationException("handler");
            try
            {
                Request(view, WebViewPermissionKind.Camera);
            }
            catch (InvalidOperationException)
            {
            }

            Assert.Equal([null], _answers);
        }
    }
}
