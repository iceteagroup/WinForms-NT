// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Text.Json;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Cocoa;
using System.Windows.Forms.Platform.Edge;
using System.Windows.Forms.Platform.Headless;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace System.Windows.Forms.Tests;

/// <summary>The WebView2 control (Microsoft.Web.WebView2.WinForms) on the headless engine (<see cref="HeadlessWebView"/>).</summary>
public class WebView2Tests : HeadlessTest
{
    public WebView2Tests()
    {
        Platform.ResetWebViews();
    }

    private static (Form Form, WebView2 WebView) CreateForm(Action<WebView2>? setup = null, bool show = true)
    {
        Form form = new() { ClientSize = new Size(400, 300), FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new Point(50, 50) };
        WebView2 webView = new() { Bounds = new Rectangle(10, 20, 300, 200) };
        form.Controls.Add(webView);
        setup?.Invoke(webView);
        if (show)
        {
            form.Show();
            DoEvents();
        }

        return (form, webView);
    }

    /// <summary>A shown form with an initialized control.</summary>
    private static (Form Form, WebView2 WebView, CoreWebView2 Core) CreateInitialized(Action<WebView2>? setup = null)
    {
        (Form form, WebView2 webView) = CreateForm(setup);
        Wait(webView.EnsureCoreWebView2Async());
        return (form, webView, webView.CoreWebView2!);
    }

    /// <summary>Runs the message loop until <paramref name="task"/> completes.</summary>
    private static void Wait(Task task)
    {
        for (int i = 0; i < 200 && !task.IsCompleted; i++)
        {
            DoEvents();
        }

        Assert.True(task.IsCompleted, "The task did not complete.");
        DoEvents();
    }

    private static T Wait<T>(Task<T> task)
    {
        Wait((Task)task);
        return task.Result;
    }

    private static HeadlessWebView ViewOf(WebView2 webView) => Assert.IsType<HeadlessWebView>(webView.NTWebView);

    private static List<string> RecordEvents(WebView2 webView, CoreWebView2 core)
    {
        List<string> events = [];
        webView.NavigationStarting += (s, e) => events.Add($"NavigationStarting {e.Uri} #{e.NavigationId} {e.NavigationKind}");
        webView.SourceChanged += (s, e) => events.Add($"SourceChanged {e.IsNewDocument}");
        webView.ContentLoading += (s, e) => events.Add($"ContentLoading #{e.NavigationId}");
        core.HistoryChanged += (s, e) => events.Add("HistoryChanged");
        core.DocumentTitleChanged += (s, e) => events.Add($"DocumentTitleChanged {core.DocumentTitle}");
        webView.NavigationCompleted += (s, e) => events.Add($"NavigationCompleted {e.IsSuccess} {e.WebErrorStatus} {e.HttpStatusCode} #{e.NavigationId}");
        return events;
    }

    /// <summary>A host object for <c>chrome.webview.hostObjects</c>.</summary>
    public sealed class Calculator
    {
        public List<string> Calls { get; } = [];

        public string Name { get; set; } = "calc";

        public int Add(int a, int b)
        {
            Calls.Add($"Add({a}, {b})");
            return a + b;
        }

        public string Greet(string name) => "Hello " + name;

        public Point Origin() => new(1, 2);

        public void Fail() => throw new InvalidOperationException("boom");

        public TaskCompletionSource<int> Pending { get; } = new();

        public Task<int> Later() => Pending.Task;
    }

    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    // ---------------------------------------------------------------------------------------------------------
    // Initialization
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void EnsureCoreWebView2Async_InitializesAsynchronously()
    {
        (Form form, WebView2 webView) = CreateForm();
        using (form)
        {
            Assert.Null(webView.CoreWebView2);
            Assert.Null(webView.NTWebView);
            Assert.Empty(Platform.WebViews);

            List<string> events = [];
            webView.CoreWebView2InitializationCompleted += (s, e) =>
            {
                Assert.Same(webView, s);
                events.Add($"InitializationCompleted {e.IsSuccess} {webView.CoreWebView2 is not null}");
            };

            Task task = webView.EnsureCoreWebView2Async();
            Assert.False(task.IsCompleted);
            Assert.Empty(events);
            Assert.Same(task, webView.EnsureCoreWebView2Async());

            Wait(task);
            Assert.True(task.IsCompletedSuccessfully);
            Assert.Equal(["InitializationCompleted True True"], events);

            CoreWebView2 core = webView.CoreWebView2!;
            HeadlessWebView view = ViewOf(webView);
            Assert.Same(core.PlatformWebView, view);
            Assert.Contains(view.DocumentCreatedScripts, s => s.Contains("window.__wfntWebView2", StringComparison.Ordinal));
            Assert.Equal("about:blank", core.Source);
            Assert.Equal(new Rectangle(10, 20, 300, 200), view.Bounds);
            Assert.True(view.Visible);

            // Once initialized, the same task; another environment is refused.
            Assert.Same(task, webView.EnsureCoreWebView2Async());
            CoreWebView2Environment other = Wait(CoreWebView2Environment.CreateAsync());
            Assert.Throws<ArgumentException>(() => { _ = webView.EnsureCoreWebView2Async(other); });
        }
    }

    [Fact]
    public void EnsureCoreWebView2Async_WaitsForTheControlToBeShown()
    {
        (Form form, WebView2 webView) = CreateForm(show: false);
        using (form)
        {
            CoreWebView2Environment environment = Wait(CoreWebView2Environment.CreateAsync(null, Path.GetTempPath(), new CoreWebView2EnvironmentOptions("--flag", "fr")));
            Task task = webView.EnsureCoreWebView2Async(environment);
            for (int i = 0; i < 5; i++)
            {
                DoEvents();
            }

            Assert.False(task.IsCompleted);
            Assert.Null(webView.CoreWebView2);

            form.Show();
            Wait(task);
            Assert.Same(environment, webView.CoreWebView2!.Environment);
            Assert.Equal(Path.GetTempPath(), environment.UserDataFolder);
            Assert.Same(webView.EnsureCoreWebView2Async(environment), task);
        }
    }

    [Fact]
    public void Initialization_FailsWithoutWebEngine()
    {
        Platform.WebViewSupported = false;
        (Form form, WebView2 webView) = CreateForm();
        using (form)
        {
            CoreWebView2InitializationCompletedEventArgs? args = null;
            webView.CoreWebView2InitializationCompleted += (s, e) => args = e;
            Task task = webView.EnsureCoreWebView2Async();
            Wait(task);

            Assert.True(task.IsFaulted);
            Assert.IsType<WebView2RuntimeNotFoundException>(task.Exception!.InnerException);
            Assert.NotNull(args);
            Assert.False(args!.IsSuccess);
            Assert.IsType<WebView2RuntimeNotFoundException>(args.InitializationException);
            Assert.Null(webView.CoreWebView2);
        }
    }

    [Fact]
    public void Source_InitializesImplicitlyAndNavigates()
    {
        List<string> events = [];
        (Form form, WebView2 webView) = CreateForm(w =>
        {
            w.CreationProperties = new CoreWebView2CreationProperties { UserDataFolder = Path.GetTempPath(), Language = "de" };
            w.Source = new Uri("http://example.test/start");
            w.CoreWebView2InitializationCompleted += (s, e) => events.Add("InitializationCompleted");
            w.NavigationStarting += (s, e) => events.Add($"NavigationStarting {e.Uri}");
            w.SourceChanged += (s, e) => events.Add($"SourceChanged {w.Source}");
            w.NavigationCompleted += (s, e) => events.Add($"NavigationCompleted {e.IsSuccess}");
        });

        using (form)
        {
            for (int i = 0; i < 10 && webView.CoreWebView2 is null; i++)
            {
                DoEvents();
            }

            Assert.NotNull(webView.CoreWebView2);
            Assert.Equal(
            [
                "InitializationCompleted",
                "NavigationStarting http://example.test/start",
                "SourceChanged http://example.test/start",
                "NavigationCompleted True",
            ], events);
            Assert.Equal(Path.GetTempPath(), webView.CoreWebView2!.Environment.UserDataFolder);
            Assert.Equal([new Uri("http://example.test/start")], ViewOf(webView).Navigations);

            // Setting Source again navigates (the same address does not).
            webView.Source = new Uri("http://example.test/start");
            webView.Source = new Uri("http://example.test/next");
            Assert.Equal(new Uri("http://example.test/next"), webView.Source);
            Assert.Equal(2, ViewOf(webView).Navigations.Count);

            Assert.Throws<ArgumentException>(() => webView.Source = new Uri("relative", UriKind.Relative));
            Assert.Throws<NotImplementedException>(() => webView.Source = null);
        }
    }

    [Fact]
    public void ISupportInitialize_DefersTheImplicitInitialization()
    {
        (Form form, WebView2 webView) = CreateForm(show: false);
        using (form)
        {
            ((ISupportInitialize)webView).BeginInit();
            webView.Source = new Uri("http://example.test/");
            form.Show();
            for (int i = 0; i < 5; i++)
            {
                DoEvents();
            }

            Assert.Null(webView.CoreWebView2);
            Assert.Empty(Platform.WebViews);

            ((ISupportInitialize)webView).EndInit();
            for (int i = 0; i < 10 && webView.CoreWebView2 is null; i++)
            {
                DoEvents();
            }

            Assert.NotNull(webView.CoreWebView2);
            Assert.Equal("http://example.test/", webView.CoreWebView2!.Source);
        }
    }

    [Fact]
    public void Members_RequireInitialization()
    {
        (Form form, WebView2 webView) = CreateForm();
        using (form)
        {
            Assert.Throws<InvalidOperationException>(() => { _ = webView.ExecuteScriptAsync("1"); });
            Assert.Throws<InvalidOperationException>(() => webView.NavigateToString("<p>x</p>"));
            webView.GoBack();
            webView.GoForward();
            webView.Reload();
            webView.Stop();
            Assert.False(webView.CanGoBack);
            Assert.False(webView.CanGoForward);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Navigation
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Navigate_RaisesTheWebView2EventSequence()
    {
        (Form form, WebView2 webView, CoreWebView2 core) = CreateInitialized();
        using (form)
        {
            HeadlessWebView view = ViewOf(webView);
            view.Pages["http://example.test/a"] = "<html><head><title>Page A</title></head><body>A</body></html>";
            view.Pages["http://example.test/b"] = "<html><head><title>Page B</title></head><body>B</body></html>";
            List<string> events = RecordEvents(webView, core);

            core.Navigate("http://example.test/a");
            core.Navigate("http://example.test/b");

            Assert.Equal(
            [
                "NavigationStarting http://example.test/a #1 NewDocument",
                "SourceChanged True",
                "ContentLoading #1",
                "DocumentTitleChanged Page A",
                "NavigationCompleted True Unknown 200 #1",
                "NavigationStarting http://example.test/b #2 NewDocument",
                "SourceChanged True",
                "ContentLoading #2",
                "HistoryChanged",
                "DocumentTitleChanged Page B",
                "NavigationCompleted True Unknown 200 #2",
            ], events);
            Assert.Equal("http://example.test/b", core.Source);
            Assert.Equal(new Uri("http://example.test/b"), webView.Source);
            Assert.Equal("Page B", core.DocumentTitle);
            Assert.True(webView.CanGoBack);

            events.Clear();
            webView.GoBack();
            Assert.Equal("NavigationStarting http://example.test/a #3 BackOrForward", events[0]);
            Assert.True(core.CanGoForward);
            events.Clear();
            webView.Reload();
            Assert.Equal("NavigationStarting http://example.test/a #4 Reload", events[0]);

            Assert.Throws<ArgumentException>(() => core.Navigate("not a uri"));
        }
    }

    [Fact]
    public void NavigationStarting_CancelReportsOperationCanceled()
    {
        (Form form, WebView2 webView, CoreWebView2 core) = CreateInitialized();
        using (form)
        {
            HeadlessWebView view = ViewOf(webView);
            List<string> events = RecordEvents(webView, core);
            webView.NavigationStarting += (s, e) => e.Cancel = e.Uri.Contains("blocked", StringComparison.Ordinal);

            core.Navigate("http://example.test/blocked");
            DoEvents();

            Assert.Equal(
            [
                "NavigationStarting http://example.test/blocked #1 NewDocument",
                "NavigationCompleted False OperationCanceled 0 #1",
            ], events);
            Assert.Contains("Canceled http://example.test/blocked", view.Log);
            Assert.Empty(view.Navigations);
            Assert.Equal("about:blank", core.Source);

            // A link the user follows: IsUserInitiated.
            bool userInitiated = false;
            core.NavigationStarting += (s, e) => userInitiated = e.IsUserInitiated;
            view.SimulateLinkNavigation(new Uri("http://example.test/link"));
            Assert.True(userInitiated);
        }
    }

    [Fact]
    public void NavigationCompleted_ReportsFailures()
    {
        (Form form, WebView2 webView, CoreWebView2 core) = CreateInitialized();
        using (form)
        {
            HeadlessWebView view = ViewOf(webView);
            view.CompleteNavigationsImmediately = false;
            List<CoreWebView2NavigationCompletedEventArgs> completed = [];
            core.NavigationCompleted += (s, e) => completed.Add(e);

            core.Navigate("http://example.test/slow");
            webView.Stop();
            Assert.False(completed[0].IsSuccess);
            Assert.Equal(CoreWebView2WebErrorStatus.OperationCanceled, completed[0].WebErrorStatus);

            core.Navigate("http://example.test/broken");
            view.CompleteNavigation(success: false);
            Assert.False(completed[1].IsSuccess);
            Assert.Equal(2UL, completed[1].NavigationId);
        }
    }

    [Fact]
    public void NavigateToString_LoadsAboutBlank()
    {
        (Form form, WebView2 webView, CoreWebView2 core) = CreateInitialized();
        using (form)
        {
            List<string> events = RecordEvents(webView, core);
            webView.NavigateToString("<html><head><title>Inline</title></head><body><p id=\"p\">Hi</p></body></html>");

            Assert.Equal("NavigationStarting about:blank #1 NewDocument", events[0]);
            Assert.Equal("about:blank", core.Source);
            Assert.Equal("Inline", core.DocumentTitle);
            Assert.Equal("Hi", ViewOf(webView).GetElementById("p")!.InnerText);
        }
    }

    [Fact]
    public void NewWindowRequested_HandledNewWindowAndDeferral()
    {
        (Form form, WebView2 webView, CoreWebView2 core) = CreateInitialized();
        using (form)
        {
            WebView2 second = new() { Bounds = new Rectangle(0, 0, 50, 50) };
            form.Controls.Add(second);
            Wait(second.EnsureCoreWebView2Async());
            HeadlessWebView view = ViewOf(webView);

            // Not handled: the engine opens the page in the same view.
            Assert.False(view.SimulateNewWindow(new Uri("http://example.test/same")));
            Assert.Equal("http://example.test/same", core.Source);

            // Handled: nothing opens.
            core.NewWindowRequested += Handle;
            Assert.True(view.SimulateNewWindow(new Uri("http://example.test/none")));
            Assert.Equal("http://example.test/same", core.Source);
            core.NewWindowRequested -= Handle;

            // NewWindow: another WebView2 loads the page.
            core.NewWindowRequested += Redirect;
            Assert.True(view.SimulateNewWindow(new Uri("http://example.test/other")));
            Assert.Equal("http://example.test/other", second.CoreWebView2!.Source);
            core.NewWindowRequested -= Redirect;

            // Deferral: decided later.
            CoreWebView2Deferral? deferral = null;
            core.NewWindowRequested += (s, e) => deferral = e.GetDeferral();
            Assert.True(view.SimulateNewWindow(new Uri("http://example.test/later")));
            Assert.Equal("http://example.test/same", core.Source);
            deferral!.Complete();
            Assert.Equal("http://example.test/later", core.Source);

            void Handle(object? s, CoreWebView2NewWindowRequestedEventArgs e)
            {
                Assert.Equal("http://example.test/none", e.Uri);
                Assert.True(e.IsUserInitiated);
                e.Handled = true;
            }

            void Redirect(object? s, CoreWebView2NewWindowRequestedEventArgs e) => e.NewWindow = second.CoreWebView2;
        }
    }

    [Fact]
    public void VirtualHostName_LoadsTheFilesOfTheFolder()
    {
        string folder = Path.Combine(Path.GetTempPath(), "wfnt-wv2-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(folder, "sub"));
        try
        {
            (Form form, WebView2 webView, CoreWebView2 core) = CreateInitialized();
            using (form)
            {
                HeadlessWebView view = ViewOf(webView);
                List<string> starting = [];
                core.NavigationStarting += (s, e) => starting.Add(e.Uri);
                core.SetVirtualHostNameToFolderMapping("app.example", folder, CoreWebView2HostResourceAccessKind.Allow);

                core.Navigate("https://app.example/sub/index.html");
                Uri file = new(Path.Combine(folder, "sub", "index.html"));
                Assert.Equal(file, view.Navigations[^1]);
                Assert.Equal("https://app.example/sub/index.html", core.Source);
                Assert.Equal(["https://app.example/sub/index.html"], starting);

                // A link of the page to the virtual host.
                view.SimulateLinkNavigation(new Uri("https://app.example/page.html"));
                DoEvents();
                Assert.Equal(new Uri(Path.Combine(folder, "page.html")), view.Navigations[^1]);
                Assert.Equal("https://app.example/page.html", core.Source);
                Assert.Equal(2, starting.Count);

                core.ClearVirtualHostNameToFolderMapping("app.example");
                core.Navigate("https://app.example/x");
                Assert.Equal(new Uri("https://app.example/x"), view.Navigations[^1]);
            }
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Script and messages
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void ExecuteScriptAsync_ReturnsJson()
    {
        (Form form, WebView2 webView, CoreWebView2 core) = CreateInitialized();
        using (form)
        {
            HeadlessWebView view = ViewOf(webView);
            view.ScriptEvaluator = script => script switch
            {
                "document.title" => "\"Title\"",
                "1 + 1" => "2",
                "({a: [1, 'x']})" => "{\"a\":[1,\"x\"]}",
                "throw new Error()" => throw new InvalidOperationException("Error"),
                _ => "null",
            };

            Assert.Equal("\"Title\"", Wait(webView.ExecuteScriptAsync("document.title")));
            Assert.Equal("2", Wait(core.ExecuteScriptAsync("1 + 1")));
            Assert.Equal("{\"a\":[1,\"x\"]}", Wait(core.ExecuteScriptAsync("({a: [1, 'x']})")));
            Assert.Equal("null", Wait(core.ExecuteScriptAsync("undefined")));
            Assert.Equal("null", Wait(core.ExecuteScriptAsync("throw new Error()")));
            Assert.Contains("document.title", view.ExecutedScripts);
        }
    }

    [Fact]
    public void AddScriptToExecuteOnDocumentCreated_AddsAndRemoves()
    {
        (Form form, WebView2 webView, CoreWebView2 core) = CreateInitialized();
        using (form)
        {
            HeadlessWebView view = ViewOf(webView);
            string id1 = Wait(core.AddScriptToExecuteOnDocumentCreatedAsync("window.a = 1;"));
            string id2 = Wait(core.AddScriptToExecuteOnDocumentCreatedAsync("window.b = 2;"));
            Assert.NotEqual(id1, id2);
            Assert.Contains("window.a = 1;", view.DocumentCreatedScripts);

            core.RemoveScriptToExecuteOnDocumentCreated(id1);
            Assert.DoesNotContain("window.a = 1;", view.DocumentCreatedScripts);
            Assert.Contains("window.b = 2;", view.DocumentCreatedScripts);
            core.RemoveScriptToExecuteOnDocumentCreated("unknown");
        }
    }

    [Fact]
    public void WebMessages_FromThePage()
    {
        (Form form, WebView2 webView, CoreWebView2 core) = CreateInitialized();
        using (form)
        {
            HeadlessWebView view = ViewOf(webView);
            core.Navigate("http://example.test/page");
            List<CoreWebView2WebMessageReceivedEventArgs> received = [];
            webView.WebMessageReceived += (s, e) =>
            {
                Assert.Same(webView, s);
                received.Add(e);
            };

            view.SimulateWebMessage("""{"t":"wv2.msg","j":"{\"action\":\"save\",\"n\":3}"}""");
            view.SimulateWebMessage("""{"t":"wv2.msg","j":"\"plain text\""}""");
            view.SimulateWebMessage("not json");
            view.SimulateWebMessage("""{"t":"event","h":0}""");

            Assert.Equal(2, received.Count);
            Assert.Equal("{\"action\":\"save\",\"n\":3}", received[0].WebMessageAsJson);
            Assert.Equal("http://example.test/page", received[0].Source);
            Assert.Throws<ArgumentException>(() => received[0].TryGetWebMessageAsString());
            Assert.Equal("plain text", received[1].TryGetWebMessageAsString());

            core.Settings.IsWebMessageEnabled = false;
            view.SimulateWebMessage("""{"t":"wv2.msg","j":"1"}""");
            Assert.Equal(2, received.Count);
        }
    }

    [Fact]
    public void WebMessages_ToThePage()
    {
        (Form form, WebView2 webView, CoreWebView2 core) = CreateInitialized();
        using (form)
        {
            HeadlessWebView view = ViewOf(webView);
            core.PostWebMessageAsJson("{\"x\":1}");
            core.PostWebMessageAsString("hello");
            Assert.Throws<ArgumentException>(() => core.PostWebMessageAsJson("{oops"));

            Assert.Equal(2, view.PostedMessages.Count);
            JsonElement json = Parse(view.PostedMessages[0]);
            Assert.Equal("wv2.msg", json.GetProperty("t").GetString());
            Assert.Equal("{\"x\":1}", json.GetProperty("j").GetString());
            JsonElement text = Parse(view.PostedMessages[1]);
            Assert.Equal("hello", text.GetProperty("s").GetString());

            core.Settings.IsWebMessageEnabled = false;
            core.PostWebMessageAsString("dropped");
            Assert.Equal(2, view.PostedMessages.Count);
        }
    }

    [Fact]
    public void PageEvents_DomContentLoadedAndWindowClose()
    {
        (Form form, WebView2 webView, CoreWebView2 core) = CreateInitialized();
        using (form)
        {
            HeadlessWebView view = ViewOf(webView);
            core.Navigate("http://example.test/");
            ulong? domContentLoaded = null;
            bool closeRequested = false;
            core.DOMContentLoaded += (s, e) => domContentLoaded = e.NavigationId;
            core.WindowCloseRequested += (s, e) => closeRequested = true;

            view.SimulateWebMessage("""{"t":"wv2.dcl"}""");
            view.SimulateWebMessage("""{"t":"wv2.close"}""");
            Assert.Equal(1UL, domContentLoaded);
            Assert.True(closeRequested);

            string? status = null;
            core.StatusBarTextChanged += (s, e) => status = core.StatusBarText;
            view.SimulateStatusText("http://example.test/link");
            Assert.Equal("http://example.test/link", status);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Host objects
    // ---------------------------------------------------------------------------------------------------------

    private static string HostCall(string kind, string member, string args = "[]", int? id = null)
        => $$"""{"t":"wv2.host","o":"calc","k":"{{kind}}","m":"{{member}}","a":{{args}}{{(id is null ? string.Empty : ",\"id\":" + id)}}}""";

    [Fact]
    public void HostObjects_SynchronousCalls()
    {
        (Form form, WebView2 webView, CoreWebView2 core) = CreateInitialized();
        using (form)
        {
            HeadlessWebView view = ViewOf(webView);
            view.SupportsSynchronousMessages = true;
            Calculator calculator = new();
            core.AddHostObjectToScript("calc", calculator);

            JsonElement add = Parse(view.SimulateSynchronousWebMessage(HostCall("call", "Add", "[2,3]"))!);
            Assert.Equal("wv2.result", add.GetProperty("t").GetString());
            Assert.Equal(5, add.GetProperty("r").GetDouble());
            Assert.Equal(["Add(2, 3)"], calculator.Calls);

            // Property read, method read (the page gets a function), property write.
            Assert.Equal("calc", Parse(view.SimulateSynchronousWebMessage(HostCall("get", "name"))!).GetProperty("r").GetString());
            Assert.True(Parse(view.SimulateSynchronousWebMessage(HostCall("get", "Greet"))!).GetProperty("r").GetProperty("$wv2method").GetBoolean());
            view.SimulateSynchronousWebMessage(HostCall("set", "Name", "[\"renamed\"]"));
            Assert.Equal("renamed", calculator.Name);

            // Objects are given as JSON.
            JsonElement origin = Parse(view.SimulateSynchronousWebMessage(HostCall("call", "Origin"))!).GetProperty("r");
            Assert.Equal(1, origin.GetProperty("X").GetInt32());

            // Errors.
            Assert.Equal("boom", Parse(view.SimulateSynchronousWebMessage(HostCall("call", "Fail"))!).GetProperty("e").GetString());
            Assert.Contains("no member", Parse(view.SimulateSynchronousWebMessage(HostCall("call", "Missing"))!).GetProperty("e").GetString(), StringComparison.Ordinal);

            core.Settings.AreHostObjectsAllowed = false;
            Assert.Contains("AreHostObjectsAllowed", Parse(view.SimulateSynchronousWebMessage(HostCall("call", "Add", "[1,1]"))!).GetProperty("e").GetString(), StringComparison.Ordinal);
            core.Settings.AreHostObjectsAllowed = true;

            core.RemoveHostObjectFromScript("calc");
            Assert.Contains("No host object", Parse(view.SimulateSynchronousWebMessage(HostCall("call", "Add", "[1,1]"))!).GetProperty("e").GetString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void HostObjects_AsynchronousCallsAnswerWithMessages()
    {
        (Form form, WebView2 webView, CoreWebView2 core) = CreateInitialized();
        using (form)
        {
            HeadlessWebView view = ViewOf(webView);
            Calculator calculator = new();
            core.AddHostObjectToScript("calc", calculator);

            view.SimulateWebMessage(HostCall("call", "Greet", "[\"page\"]", id: 7));
            JsonElement reply = Parse(view.PostedMessages[^1]);
            Assert.Equal("wv2.result", reply.GetProperty("t").GetString());
            Assert.Equal(7, reply.GetProperty("id").GetInt32());
            Assert.Equal("Hello page", reply.GetProperty("r").GetString());

            // A method returning a task answers when it completes.
            int before = view.PostedMessages.Count;
            view.SimulateWebMessage(HostCall("call", "Later", "[]", id: 8));
            DoEvents();
            Assert.Equal(before, view.PostedMessages.Count);
            calculator.Pending.SetResult(81);
            DoEvents();

            JsonElement square = Parse(view.PostedMessages[^1]);
            Assert.Equal(8, square.GetProperty("id").GetInt32());
            Assert.Equal(81, square.GetProperty("r").GetDouble());
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Settings, zoom, capture, context menu
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Settings_AreAppliedOrKept()
    {
        (Form form, WebView2 webView, CoreWebView2 core) = CreateInitialized();
        using (form)
        {
            HeadlessWebView view = ViewOf(webView);
            CoreWebView2Settings settings = core.Settings;
            Assert.Same(settings, core.Settings);
            Assert.True(settings.IsScriptEnabled);
            Assert.True(settings.IsWebMessageEnabled);
            Assert.True(settings.AreDefaultContextMenusEnabled);
            Assert.True(settings.AreHostObjectsAllowed);

            settings.UserAgent = "TestAgent/1.0";
            Assert.Equal("TestAgent/1.0", view.UserAgent);
            Assert.Equal("TestAgent/1.0", settings.UserAgent);
            settings.UserAgent = string.Empty;
            Assert.Null(view.UserAgent);

            settings.AreDevToolsEnabled = false;
            Assert.False(settings.AreDevToolsEnabled);
            Assert.False(view.DevToolsEnabled);

            settings.IsStatusBarEnabled = false;
            settings.IsZoomControlEnabled = false;
            Assert.False(settings.IsStatusBarEnabled);
            Assert.False(settings.IsZoomControlEnabled);
        }
    }

    /// <summary>
    ///  <see cref="CoreWebView2Settings.AreDevToolsEnabled"/> reaches the engine (Edge's setting of the same name): with
    ///  Microsoft's default (true) given over the engine's own default (the one of WebBrowser), then every change, also
    ///  the ones made in <see cref="WebView2.CoreWebView2InitializationCompleted"/> as applications do, and again on the
    ///  engine view of another form.
    /// </summary>
    [Fact]
    public void AreDevToolsEnabled_IsGivenToTheEngine()
    {
        (Form form, WebView2 webView) = CreateForm();
        using Form other = new() { ClientSize = new Size(300, 300) };
        using (form)
        {
            bool? atInitialization = null;
            webView.CoreWebView2InitializationCompleted += (s, e) =>
            {
                CoreWebView2 core = webView.CoreWebView2!;
                atInitialization = ViewOf(webView).DevToolsEnabled;
                Assert.True(core.Settings.AreDevToolsEnabled);

                // A debug switch of the application, read when the control is ready.
                core.Settings.AreDevToolsEnabled = false;
            };

            Wait(webView.EnsureCoreWebView2Async());
            HeadlessWebView view = ViewOf(webView);
            CoreWebView2Settings settings = webView.CoreWebView2!.Settings;
            Assert.True(atInitialization);
            Assert.False(view.DevToolsEnabled);
            Assert.False(settings.AreDevToolsEnabled);

            settings.AreDevToolsEnabled = true;
            Assert.True(view.DevToolsEnabled);
            settings.AreDevToolsEnabled = false;

            other.Show();
            other.Controls.Add(webView);
            DoEvents();
            HeadlessWebView second = ViewOf(webView);
            Assert.NotSame(view, second);
            Assert.False(second.DevToolsEnabled);
            Assert.Contains("DevToolsEnabled False", second.Log);
        }
    }

    /// <summary>
    ///  <see cref="CoreWebView2.OpenDevToolsWindow"/> asks the engine (Edge: <c>CoreWebView2.OpenDevToolsWindow</c>),
    ///  whatever <see cref="CoreWebView2Settings.AreDevToolsEnabled"/> is (the setting is about the user's menu and keys,
    ///  the engine decides, as Microsoft's). It did nothing before.
    /// </summary>
    [Fact]
    public void OpenDevToolsWindow_ReachesTheEngine()
    {
        (Form form, WebView2 webView, CoreWebView2 core) = CreateInitialized();
        HeadlessWebView view = ViewOf(webView);
        using (form)
        {
            Assert.Equal(0, view.DevToolsOpenCount);
            core.OpenDevToolsWindow();
            Assert.Equal(1, view.DevToolsOpenCount);
            Assert.Contains("OpenDevTools", view.Log);

            core.Settings.AreDevToolsEnabled = false;
            webView.CoreWebView2?.OpenDevToolsWindow();
            Assert.Equal(2, view.DevToolsOpenCount);
        }

        Assert.Throws<InvalidOperationException>(core.OpenDevToolsWindow);
        Assert.Equal(2, view.DevToolsOpenCount);
    }

    [Fact]
    public void ContextMenu_EventAndSetting()
    {
        ContextMenuStrip menu = new();
        menu.Items.Add("Item");
        (Form form, WebView2 webView, CoreWebView2 core) = CreateInitialized(w => w.ContextMenuStrip = menu);
        using (form)
        using (menu)
        {
            HeadlessWebView view = ViewOf(webView);
            Point? location = null;
            bool handle = false;
            core.ContextMenuRequested += (s, e) =>
            {
                location = e.Location;
                Assert.Empty(e.MenuItems);
                e.Handled = handle;
            };

            Assert.False(view.SimulateContextMenu(new Point(5, 6)));
            Assert.Equal(new Point(5, 6), location);
            handle = true;
            Assert.True(view.SimulateContextMenu(new Point(7, 8)));

            core.Settings.AreDefaultContextMenusEnabled = false;
            location = null;
            Assert.True(view.SimulateContextMenu(new Point(9, 9)));
            Assert.Null(location);
            Assert.True(menu.Visible);
            menu.Close();
        }
    }

    [Fact]
    public void AcceleratorKeys_FormShortcutsFirstAndBrowserKeysSetting()
    {
        (Form form, WebView2 webView, CoreWebView2 core) = CreateInitialized();
        using (form)
        {
            HeadlessWebView view = ViewOf(webView);
            Assert.False(view.SimulateAcceleratorKey(Keys.F5));
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            Assert.True(view.SimulateAcceleratorKey(Keys.F5));
            Assert.True(view.SimulateAcceleratorKey(Keys.Control | Keys.F));
            Assert.False(view.SimulateAcceleratorKey(Keys.Control | Keys.C));
            Assert.False(view.SimulateAcceleratorKey(Keys.A));
        }
    }

    [Fact]
    public void ZoomFactor_AppliedAtInitializationAndRaisesChanged()
    {
        (Form form, WebView2 webView) = CreateForm(w => w.ZoomFactor = 1.5);
        using (form)
        {
            int changed = 0;
            webView.ZoomFactorChanged += (s, e) => changed++;
            Assert.Equal(1.5, webView.ZoomFactor);
            Assert.Equal(0, changed);

            Wait(webView.EnsureCoreWebView2Async());
            HeadlessWebView view = ViewOf(webView);
            Assert.Equal(1.5, view.ZoomFactor);

            webView.ZoomFactor = 2;
            Assert.Equal(2, view.ZoomFactor);
            Assert.Equal(1, changed);
            webView.ZoomFactor = 2;
            Assert.Equal(1, changed);
            Assert.Throws<ArgumentOutOfRangeException>(() => webView.ZoomFactor = 0);
        }
    }

    [Fact]
    public void CapturePreviewAsync_WritesAnImage()
    {
        (Form form, WebView2 webView, CoreWebView2 core) = CreateInitialized();
        using (form)
        {
            using MemoryStream png = new();
            Wait(core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, png));
            byte[] bytes = png.ToArray();
            Assert.True(bytes.Length > 8);
            Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, bytes[..4]);

            png.Position = 0;
            using Bitmap bitmap = new(png);
            Assert.Equal(new Size(300, 200), bitmap.Size);

            using MemoryStream jpeg = new();
            Wait(core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Jpeg, jpeg));
            Assert.Equal(new byte[] { 0xFF, 0xD8 }, jpeg.ToArray()[..2]);
        }
    }

    [Fact]
    public void Environment_VersionsAndUnsupportedMembers()
    {
        CoreWebView2Environment environment = Wait(CoreWebView2Environment.CreateAsync());
        Assert.False(string.IsNullOrEmpty(environment.BrowserVersionString));
        Assert.False(string.IsNullOrEmpty(environment.UserDataFolder));
        Assert.True(CoreWebView2Environment.CompareBrowserVersions("120.0.1.2", "99.0.0.0") > 0);
        Assert.Equal(0, CoreWebView2Environment.CompareBrowserVersions("1.2.3.4", "1.2.3.4"));
        Assert.NotNull(CoreWebView2Environment.GetAvailableBrowserVersionString());
        Assert.Throws<NotSupportedException>(() => { _ = environment.CreateCoreWebView2ControllerAsync(IntPtr.Zero); });
        CoreWebView2ControllerOptions options = environment.CreateCoreWebView2ControllerOptions();
        options.ProfileName = "p";
        Assert.Equal("p", options.ProfileName);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Lifetime
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void MovingToAnotherForm_KeepsTheCoreAndReloadsThePage()
    {
        (Form form, WebView2 webView, CoreWebView2 core) = CreateInitialized();
        using Form other = new() { ClientSize = new Size(300, 300) };
        using (form)
        {
            core.AddHostObjectToScript("calc", new Calculator());
            Wait(core.AddScriptToExecuteOnDocumentCreatedAsync("window.x = 1;"));
            core.Navigate("http://example.test/kept");
            HeadlessWebView first = ViewOf(webView);

            other.Show();
            other.Controls.Add(webView);
            DoEvents();

            HeadlessWebView second = ViewOf(webView);
            Assert.NotSame(first, second);
            Assert.True(first.IsDisposed);
            Assert.Same(core, webView.CoreWebView2);
            Assert.Same(second, core.PlatformWebView);
            Assert.Equal([new Uri("http://example.test/kept")], second.Navigations);
            Assert.Contains("window.x = 1;", second.DocumentCreatedScripts);
            Assert.Equal("http://example.test/kept", core.Source);
        }
    }

    /// <summary>
    ///  The layout of the report (Wisej Theme Builder): a tool bar above a control of the application that holds the
    ///  WebView2. The window moves to a monitor of another DPI: the engine view is placed again at once, at the new
    ///  scale, on the same logical bounds (the hosts convert them to pixels), so it stays below the tool bar and fills
    ///  the control.
    /// </summary>
    [Fact]
    public void ScaleChange_PlacesTheEngineViewAgainAtTheNewScale()
    {
        Form form = new() { ClientSize = new Size(400, 300), StartPosition = FormStartPosition.Manual, Location = new Point(50, 50) };
        UserControl preview = new() { Dock = DockStyle.Fill };
        WebView2 webView = new() { Dock = DockStyle.Fill };
        preview.Controls.Add(webView);
        form.Controls.Add(preview);
        form.Controls.Add(new ToolStrip { Items = { new ToolStripButton("DevTools") } });
        using (form)
        {
            form.Show();
            DoEvents();
            Wait(webView.EnsureCoreWebView2Async());
            HeadlessWebView view = ViewOf(webView);
            Rectangle bounds = view.Bounds;
            Assert.Equal(new Rectangle(webView.NTClientOriginOnSurface, webView.ClientSize), bounds);
            Assert.Equal(1f, view.BoundsScale);

            WindowOf(form).SetScale(1.5f);
            Assert.Equal(bounds, view.Bounds);
            Assert.Equal(1.5f, view.BoundsScale);
            Assert.Equal(1.5f, view.ClipScale);
            WebViewClipLayout layout = WebViewClipLayout.Compute(view.Bounds, view.Clip, view.BoundsScale);
            Assert.Equal(
                Rectangle.FromLTRB((int)Math.Round(bounds.Left * 1.5f), (int)Math.Round(bounds.Top * 1.5f), (int)Math.Round(bounds.Right * 1.5f), (int)Math.Round(bounds.Bottom * 1.5f)),
                layout.Container);

            DoEvents();
            WindowOf(form).SetScale(1f);
            Assert.Equal(bounds, view.Bounds);
            Assert.Equal(1f, view.BoundsScale);
            Assert.Equal(1f, view.ClipScale);
        }
    }

    [Fact]
    public void Dispose_ClosesTheCore()
    {
        (Form form, WebView2 webView, CoreWebView2 core) = CreateInitialized();
        HeadlessWebView view = ViewOf(webView);
        form.Dispose();

        Assert.True(webView.IsDisposed);
        Assert.True(view.IsDisposed);
        Assert.Throws<InvalidOperationException>(() => webView.CoreWebView2);
        Assert.Throws<InvalidOperationException>(() => core.Navigate("http://example.test/"));
        Assert.Throws<InvalidOperationException>(() => { _ = core.ExecuteScriptAsync("1"); });
        Assert.Throws<InvalidOperationException>(() => { _ = webView.EnsureCoreWebView2Async(); });
    }

    [Fact]
    public void Dispose_DuringInitializationFailsTheTask()
    {
        (Form form, WebView2 webView) = CreateForm(show: false);
        Task task = webView.EnsureCoreWebView2Async();
        DoEvents();
        form.Dispose();
        Wait(task);
        Assert.True(task.IsFaulted);
    }

    [Fact]
    public void BrowserAccelerators_Classification()
    {
        Assert.True(WebView2.IsBrowserAccelerator(Keys.F5));
        Assert.True(WebView2.IsBrowserAccelerator(Keys.Control | Keys.P));
        Assert.True(WebView2.IsBrowserAccelerator(Keys.Alt | Keys.Left));
        Assert.False(WebView2.IsBrowserAccelerator(Keys.Control | Keys.V));
        Assert.False(WebView2.IsBrowserAccelerator(Keys.Enter));
    }

    // ---------------------------------------------------------------------------------------------------------
    // The page side (chrome.webview shim) in Node.js
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Runs the host prelude of each engine and the <c>chrome.webview</c> shim in Node.js (when installed) against stubs
    ///  of the engine channels: messages both ways, host objects (synchronous where the engine can answer synchronously,
    ///  promises otherwise), DOMContentLoaded; with Edge WebView2, the native <c>chrome.webview</c> is replaced and the
    ///  host channels captured by the prelude keep working.
    /// </summary>
    [SkippableTheory]
    [InlineData("webview2")]
    [InlineData("webkit")]
    [InlineData("async")]
    public void PageShim_RunsOnEachEngine(string engine)
    {
        string? node = FindOnPath(OperatingSystem.IsWindows() ? "node.exe" : "node");
        if (node is null)
        {
            throw new SkipException("Node.js is not installed.");
        }

        string folder = Path.Combine(Path.GetTempPath(), "wfnt-wv2-shim-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string prelude = engine switch
            {
                "webview2" => WebView2WebView.Prelude,
                "webkit" => CocoaWebView.Prelude,
                _ => WebViewHostScripts.CreatePrelude("window.hostPost(s);", null, tabHandOff: false),
            };
            File.WriteAllText(Path.Combine(folder, "prelude.js"), prelude);
            File.WriteAllText(Path.Combine(folder, "shim.js"), WebView2PageScript.Script);
            File.WriteAllText(Path.Combine(folder, "run.js"), """
                const vm = require('vm'), fs = require('fs'), path = require('path');
                const engine = process.argv[2], dir = path.dirname(process.argv[1]);
                const posted = [], listeners = {};
                const document = { addEventListener(t, f) { (listeners[t] = listeners[t] || []).push(f); }, querySelectorAll() { return []; }, body: { focus() {} } };
                const window = { document, addEventListener() {}, setTimeout, console };
                // The host side of the stubs: answers host object calls.
                function answer(s) {
                  const m = JSON.parse(s);
                  if (m.t !== 'wv2.host') { return '{}'; }
                  if (m.k === 'get' && m.m === 'Add') { return JSON.stringify({ t: 'wv2.result', r: { '$wv2method': true } }); }
                  if (m.k === 'get' && m.m === 'name') { return JSON.stringify({ t: 'wv2.result', r: 'calc' }); }
                  if (m.k === 'call' && m.m === 'Add') { return JSON.stringify({ t: 'wv2.result', r: m.a[0] + m.a[1] }); }
                  return JSON.stringify({ t: 'wv2.result', e: 'no member ' + m.m });
                }
                let nativeWebView = null;
                if (engine === 'webview2') {
                  const wfnt = { Send: s => answer(s) };
                  nativeWebView = { postMessage: s => posted.push(s), hostObjects: { sync: { wfnt } }, addEventListener() {} };
                  window.chrome = { webview: nativeWebView };
                } else if (engine === 'webkit') {
                  window.webkit = { messageHandlers: { wfnt: { postMessage: s => posted.push(s) } } };
                  window.prompt = (m, s) => m === '__wfnt_sync__' ? answer(s) : null;
                } else {
                  window.hostPost = s => posted.push(s);
                }
                window.window = window;
                const context = vm.createContext(window);
                vm.runInContext(fs.readFileSync(path.join(dir, 'prelude.js'), 'utf8'), context);
                vm.runInContext(fs.readFileSync(path.join(dir, 'shim.js'), 'utf8'), context);
                const run = code => vm.runInContext(code, context);
                (async () => {
                  const result = {};
                  result.replaced = run('window.chrome.webview') !== nativeWebView && typeof run('window.chrome.webview.postMessage') === 'function';
                  run("chrome.webview.addEventListener('message', e => window.got = (window.got || []).concat([e.data]))");
                  run("chrome.webview.postMessage({ a: 1 }); chrome.webview.postMessage('text')");
                  run("window.__wfntReceiveMessage(" + JSON.stringify(JSON.stringify({ t: "wv2.msg", j: JSON.stringify({ x: 2 }) })) + ")");
                  run(`window.__wfntReceiveMessage('{"t":"wv2.msg","s":"hi"}')`);
                  result.got = run('window.got');
                  result.syncAvailable = !!run('window.__wfntSendSync');
                  if (result.syncAvailable) {
                    result.syncAdd = run('chrome.webview.hostObjects.sync.calc.Add(2, 3)');
                    result.syncName = run('chrome.webview.hostObjects.sync.calc.name');
                    try { run('chrome.webview.hostObjects.sync.calc.Missing'); result.syncError = 'none'; } catch (e) { result.syncError = String(e.message); }
                  } else {
                    try { run('chrome.webview.hostObjects.sync.calc.Add(2, 3)'); } catch (e) { result.syncError = String(e.message); }
                  }
                  const before = posted.length;
                  const promise = run('chrome.webview.hostObjects.calc.Add(1, 2)');
                  const call = JSON.parse(posted[before]);
                  run(`window.__wfntReceiveMessage('{"t":"wv2.result","id":${call.id},"r":3}')`);
                  result.asyncAdd = await promise;
                  const name = run('(async () => await chrome.webview.hostObjects.calc.name)()');
                  await new Promise(r => setTimeout(r, 0));
                  const get = JSON.parse(posted[posted.length - 1]);
                  run(`window.__wfntReceiveMessage('{"t":"wv2.result","id":${get.id},"r":"calc"}')`);
                  result.asyncName = await name;
                  result.asyncCall = call;
                  (listeners.DOMContentLoaded || []).forEach(f => f());
                  result.posted = posted;
                  console.log(JSON.stringify(result));
                })().catch(e => { console.error(e && e.stack || e); process.exit(1); });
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

            JsonElement root = Parse(output);
            Assert.True(root.GetProperty("replaced").GetBoolean());
            Assert.Equal("[{\"x\":2},\"hi\"]", root.GetProperty("got").GetRawText());

            string[] posted = [.. root.GetProperty("posted").EnumerateArray().Select(e => e.GetString()!)];
            Assert.Contains("""{"t":"wv2.msg","j":"{\"a\":1}"}""", posted);
            Assert.Contains("""{"t":"wv2.msg","j":"\"text\""}""", posted);
            Assert.Contains("""{"t":"wv2.dcl"}""", posted);

            JsonElement call = root.GetProperty("asyncCall");
            Assert.Equal("calc", call.GetProperty("o").GetString());
            Assert.Equal("Add", call.GetProperty("m").GetString());
            Assert.Equal(3, root.GetProperty("asyncAdd").GetInt32());
            Assert.Equal("calc", root.GetProperty("asyncName").GetString());

            bool sync = engine != "async";
            Assert.Equal(sync, root.GetProperty("syncAvailable").GetBoolean());
            if (sync)
            {
                Assert.Equal(5, root.GetProperty("syncAdd").GetInt32());
                Assert.Equal("calc", root.GetProperty("syncName").GetString());
                Assert.Equal("no member Missing", root.GetProperty("syncError").GetString());
            }
            else
            {
                Assert.Contains("not available", root.GetProperty("syncError").GetString(), StringComparison.Ordinal);
            }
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
