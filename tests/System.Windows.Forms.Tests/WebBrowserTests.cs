// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary><see cref="WebBrowser"/> on the headless engine (<see cref="HeadlessWebView"/>).</summary>
public class WebBrowserTests : HeadlessTest
{
    private const string SampleHtml =
        "<html><head><title>Sample</title></head><body><h1 id=\"title\">Hello</h1>"
        + "<ul id=\"list\"><li class=\"a\">One</li><li>Two</li><li name=\"third\">Three</li></ul>"
        + "<a href=\"http://example.test/next\" id=\"link\">Next</a><img src=\"x.png\"><form id=\"f\"><input id=\"field\" name=\"q\" value=\"v\"></form>"
        + "</body></html>";

    public WebBrowserTests()
    {
        Platform.ResetWebViews();
    }

    private static (Form Form, WebBrowser Browser) CreateForm(Action<Form, WebBrowser>? setup = null)
    {
        Form form = new() { ClientSize = new Size(400, 300), FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new Point(50, 50) };
        WebBrowser browser = new() { Bounds = new Rectangle(10, 20, 300, 200) };
        form.Controls.Add(browser);
        setup?.Invoke(form, browser);
        form.Show();
        DoEvents();
        return (form, browser);
    }

    private static HeadlessWebView ViewOf(WebBrowser browser) => Assert.IsType<HeadlessWebView>(browser.NTWebView);

    private static List<string> RecordEvents(WebBrowser browser)
    {
        List<string> events = [];
        browser.Navigating += (s, e) => events.Add($"Navigating {e.Url}");
        browser.Navigated += (s, e) => events.Add($"Navigated {e.Url}");
        browser.DocumentCompleted += (s, e) => events.Add($"DocumentCompleted {e.Url}");
        browser.ProgressChanged += (s, e) => events.Add($"ProgressChanged {e.CurrentProgress}/{e.MaximumProgress}");
        browser.DocumentTitleChanged += (s, e) => events.Add($"DocumentTitleChanged {browser.DocumentTitle}");
        browser.CanGoBackChanged += (s, e) => events.Add($"CanGoBackChanged {browser.CanGoBack}");
        browser.CanGoForwardChanged += (s, e) => events.Add($"CanGoForwardChanged {browser.CanGoForward}");
        browser.StatusTextChanged += (s, e) => events.Add($"StatusTextChanged {browser.StatusText}");
        return events;
    }

    /// <summary>The object of window.external in the tests.</summary>
    [ComVisible(true)]
    public sealed class ScriptHost
    {
        public List<string> Calls { get; } = [];

        public string Title { get; set; } = "host";

        public string Hello(string name)
        {
            Calls.Add($"Hello({name})");
            return $"Hello {name}";
        }

        public int Add(int a, int b) => a + b;

        public void Fail() => throw new InvalidOperationException("boom");

        public string Describe(HtmlElement element) => element.TagName + "#" + element.Id;
    }

    private sealed class HiddenHost
    {
    }

    [ComVisible(false)]
    public sealed class NotComVisibleHost
    {
    }

    // ---------------------------------------------------------------------------------------------------------
    // Navigation
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void WebBrowser_CreatesWebViewInTheFormWindow()
    {
        (Form form, WebBrowser browser) = CreateForm();
        using (form)
        {
            HeadlessWebView view = ViewOf(browser);
            Assert.Same(WindowOf(form), view.Host);
            Assert.True(view.HasBridge);
            Assert.Equal(new Size(250, 250), new WebBrowser().Size);
            Assert.Null(browser.Url);
            Assert.Null(browser.Document);
            Assert.Equal(WebBrowserReadyState.Uninitialized, browser.ReadyState);
        }

        Assert.Null(browser.NTWebView);
    }

    [Fact]
    public void Navigate_RaisesTheWindowsFormsEventSequence()
    {
        (Form form, WebBrowser browser) = CreateForm();
        using (form)
        {
            HeadlessWebView view = ViewOf(browser);
            view.Pages["http://example.test/a"] = "<html><head><title>Page A</title></head><body>A</body></html>";
            List<string> events = RecordEvents(browser);

            browser.Navigate("http://example.test/a");

            Assert.Equal(
            [
                "Navigating http://example.test/a",
                "ProgressChanged 0/100",
                "Navigated http://example.test/a",
                "DocumentTitleChanged Page A",
                "ProgressChanged 100/100",
                "DocumentCompleted http://example.test/a",
            ], events);
            Assert.Equal(new Uri("http://example.test/a"), browser.Url);
            Assert.Equal("Page A", browser.DocumentTitle);
            Assert.Equal(WebBrowserReadyState.Complete, browser.ReadyState);
            Assert.False(browser.IsBusy);
            Assert.Equal("text/html", browser.DocumentType);
            Assert.Equal(WebBrowserEncryptionLevel.Insecure, browser.EncryptionLevel);
        }
    }

    [Fact]
    public void Navigate_AddressesAreCompletedLikeInternetExplorer()
    {
        (Form form, WebBrowser browser) = CreateForm();
        using (form)
        {
            browser.Navigate("www.example.test");
            Assert.Equal(new Uri("http://www.example.test/"), browser.Url);

            browser.Url = new Uri("https://secure.example.test/");
            Assert.Equal(WebBrowserEncryptionLevel.Bit128, browser.EncryptionLevel);

            browser.Navigate((Uri?)null);
            Assert.Equal(new Uri("about:blank"), browser.Url);
            Assert.Throws<ArgumentException>(() => browser.Navigate(new Uri("relative/page", UriKind.Relative)));
        }
    }

    [Fact]
    public void Navigating_Cancel_KeepsTheCurrentPage()
    {
        (Form form, WebBrowser browser) = CreateForm();
        using (form)
        {
            HeadlessWebView view = ViewOf(browser);
            browser.Navigate("http://example.test/a");
            List<string> events = RecordEvents(browser);
            browser.Navigating += (s, e) => e.Cancel = e.Url!.AbsolutePath == "/blocked";

            browser.Navigate("http://example.test/blocked");

            Assert.Equal(["Navigating http://example.test/blocked"], events);
            Assert.Equal(new Uri("http://example.test/a"), browser.Url);
            Assert.Equal([new Uri("http://example.test/a")], view.Navigations);

            // Navigations started by the page are canceled the same way.
            view.SimulateLinkNavigation(new Uri("http://example.test/blocked"));
            Assert.Equal(new Uri("http://example.test/a"), browser.Url);
        }
    }

    [Fact]
    public void AllowNavigation_False_BlocksNavigationsAfterTheFirstDocument()
    {
        (Form form, WebBrowser browser) = CreateForm((f, b) => b.AllowNavigation = false);
        using (form)
        {
            HeadlessWebView view = ViewOf(browser);
            List<string> events = RecordEvents(browser);

            browser.DocumentText = "<p>first</p>";
            Assert.Contains("DocumentCompleted about:blank", events);

            events.Clear();
            view.SimulateLinkNavigation(new Uri("http://example.test/elsewhere"));
            Assert.Empty(events);
            Assert.Equal(new Uri("about:blank"), browser.Url);
        }
    }

    [Fact]
    public void Navigation_BeforeTheControlIsShown_RunsWhenTheViewIsCreated()
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None };
        WebBrowser browser = new() { Dock = DockStyle.Fill };
        browser.DocumentText = "<html><head><title>Early</title></head><body>early</body></html>";
        form.Controls.Add(browser);
        List<string> completed = [];
        browser.DocumentCompleted += (s, e) => completed.Add(e.Url!.ToString());
        using (form)
        {
            form.Show();
            DoEvents();

            Assert.Equal(["about:blank"], completed);
            Assert.Equal("Early", browser.DocumentTitle);
        }
    }

    [Fact]
    public void History_GoBackAndForward_UpdateCanGoBackAndForward()
    {
        (Form form, WebBrowser browser) = CreateForm();
        using (form)
        {
            List<string> events = RecordEvents(browser);
            Assert.False(browser.GoBack());

            browser.Navigate("http://example.test/1");
            browser.Navigate("http://example.test/2");
            Assert.True(browser.CanGoBack);
            Assert.False(browser.CanGoForward);
            Assert.Contains("CanGoBackChanged True", events);

            Assert.True(browser.GoBack());
            Assert.Equal(new Uri("http://example.test/1"), browser.Url);
            Assert.False(browser.CanGoBack);
            Assert.True(browser.CanGoForward);

            Assert.True(browser.GoForward());
            Assert.Equal(new Uri("http://example.test/2"), browser.Url);
            Assert.False(browser.GoForward());

            // HtmlHistory goes through the same history.
            browser.Document!.Window!.History!.Back(1);
            Assert.Equal(new Uri("http://example.test/1"), browser.Url);
            Assert.Equal(2, browser.Document!.Window!.History!.Length);
        }
    }

    [Fact]
    public void Stop_And_IsBusy_FollowThePendingNavigation()
    {
        (Form form, WebBrowser browser) = CreateForm();
        using (form)
        {
            HeadlessWebView view = ViewOf(browser);
            browser.Navigate("http://example.test/1");
            view.CompleteNavigationsImmediately = false;

            browser.Navigate("http://example.test/slow");
            Assert.True(browser.IsBusy);

            List<string> events = RecordEvents(browser);
            browser.Stop();
            Assert.False(browser.IsBusy);
            Assert.Equal(new Uri("http://example.test/1"), browser.Url);
            Assert.Equal(["DocumentCompleted http://example.test/slow"], events);
        }
    }

    [Fact]
    public void Refresh_ReloadsTheDocument()
    {
        (Form form, WebBrowser browser) = CreateForm();
        using (form)
        {
            HeadlessWebView view = ViewOf(browser);
            browser.Navigate("http://example.test/1");
            browser.Refresh();
            Assert.Contains("Reload", view.Log);

            browser.DocumentText = "<p id=\"x\">text</p>";
            browser.Refresh(WebBrowserRefreshOption.Completely);
            Assert.Equal("text", browser.Document!.GetElementById("x")!.InnerText);
        }
    }

    [Fact]
    public void NewWindow_CanBeCanceled()
    {
        (Form form, WebBrowser browser) = CreateForm();
        using (form)
        {
            HeadlessWebView view = ViewOf(browser);
            bool cancel = true;
            int count = 0;
            browser.NewWindow += (s, e) =>
            {
                count++;
                e.Cancel = cancel;
            };

            Assert.True(view.SimulateNewWindow(new Uri("http://example.test/popup")));
            Assert.Null(browser.Url);

            cancel = false;
            browser.Navigate("http://example.test/other", newWindow: true);
            Assert.Equal(2, count);
            Assert.Equal(new Uri("http://example.test/other"), browser.Url);
        }
    }

    [Fact]
    public void StatusText_FileDownload_FollowTheEngine()
    {
        (Form form, WebBrowser browser) = CreateForm();
        using (form)
        {
            HeadlessWebView view = ViewOf(browser);
            browser.Navigate("http://example.test/1");
            List<string> events = RecordEvents(browser);
            int downloads = 0;
            browser.FileDownload += (s, e) => downloads++;

            view.SimulateStatusText("http://example.test/link");
            view.SimulateDownload(new Uri("http://example.test/file.zip"));

            Assert.Equal(["StatusTextChanged http://example.test/link"], events);
            Assert.Equal(1, downloads);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // DocumentText / DocumentStream
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void DocumentText_RoundTrips()
    {
        (Form form, WebBrowser browser) = CreateForm();
        using (form)
        {
            List<string> events = RecordEvents(browser);
            const string Html = "<html><head><title>T</title></head><body><p id=\"a\">Hello &amp; welcome</p></body></html>";

            browser.DocumentText = Html;

            Assert.Equal(Html, browser.DocumentText);
            Assert.Equal(new Uri("about:blank"), browser.Url);
            Assert.Equal("T", browser.DocumentTitle);
            Assert.Equal(["Navigating about:blank", "ProgressChanged 0/100", "Navigated about:blank", "DocumentTitleChanged T", "ProgressChanged 100/100", "DocumentCompleted about:blank"], events);

            using StreamReader reader = new(browser.DocumentStream!);
            Assert.Equal(Html, reader.ReadToEnd());
        }
    }

    [Fact]
    public void DocumentStream_LoadsTheDocument()
    {
        (Form form, WebBrowser browser) = CreateForm();
        using (form)
        {
            browser.DocumentStream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("<html><head><title>Stream</title></head><body><b>x</b></body></html>"));
            Assert.Equal("Stream", browser.DocumentTitle);
            Assert.Equal("<b>x</b>", browser.Document!.Body!.InnerHtml);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // ObjectForScripting and InvokeScript
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void ObjectForScripting_PageCallsTheHost()
    {
        ScriptHost host = new();
        (Form form, WebBrowser browser) = CreateForm((f, b) => b.ObjectForScripting = host);
        using (form)
        {
            HeadlessWebView view = ViewOf(browser);
            browser.DocumentText = SampleHtml;

            Assert.Equal("Hello page", view.SimulateExternalCall("Hello", "page"));
            Assert.Equal(5d, view.SimulateExternalCall("add", 2, 3));
            Assert.Equal("host", view.SimulateExternalCall("Title"));
            view.SimulateExternalCall("Title", "changed");
            Assert.Equal("changed", host.Title);
            Assert.Equal("H1#title", view.SimulateExternalCall("Describe", view.GetElementById("title")));
            Assert.Equal("boom", Assert.Throws<InvalidOperationException>(() => view.SimulateExternalCall("Fail")).Message);
            Assert.Throws<InvalidOperationException>(() => view.SimulateExternalCall("Missing"));
            Assert.Equal(["Hello(page)"], host.Calls);

            // The async answer is an extResult message to the page.
            Assert.Contains(view.PostedMessages, m => m.Contains("\"extResult\"") && m.Contains("Hello page"));
        }
    }

    [Fact]
    public void ObjectForScripting_SynchronousEngines_AnswerInTheCall()
    {
        ScriptHost host = new();
        (Form form, WebBrowser browser) = CreateForm((f, b) => b.ObjectForScripting = host);
        using (form)
        {
            HeadlessWebView view = ViewOf(browser);
            view.SupportsSynchronousMessages = true;
            browser.DocumentText = "<p>x</p>";
            Assert.Equal("Hello sync", view.SimulateExternalCall("Hello", "sync"));
            Assert.Empty(view.PostedMessages);
        }
    }

    [Fact]
    public void ObjectForScripting_RequiresAComVisibleType()
    {
        using WebBrowser browser = new();
        Assert.Throws<ArgumentException>(() => browser.ObjectForScripting = new HiddenHost());
        Assert.Throws<ArgumentException>(() => browser.ObjectForScripting = new NotComVisibleHost());
        browser.ObjectForScripting = null;
        (Form form, WebBrowser shown) = CreateForm();
        using (form)
        {
            ViewOf(shown);
            shown.DocumentText = "<p>x</p>";
            Assert.Throws<InvalidOperationException>(() => ViewOf(shown).SimulateExternalCall("Hello", "x"));
        }
    }

    [Fact]
    public void InvokeScript_CallsPageFunctions()
    {
        (Form form, WebBrowser browser) = CreateForm();
        using (form)
        {
            HeadlessWebView view = ViewOf(browser);
            view.ScriptFunctions["sum"] = args => (double)args[0]! + (double)args[1]!;
            view.ScriptFunctions["greet"] = args => "Hi " + args[0];
            view.ScriptFunctions["titleOf"] = args => ((HeadlessDomNode)args[0]!).InnerText;
            view.ScriptFunctions["first"] = args => view.GetElementById("title");
            browser.DocumentText = SampleHtml;
            HtmlDocument document = browser.Document!;

            Assert.Equal(5, document.InvokeScript("sum", [2, 3]));
            Assert.Equal("Hi you", document.InvokeScript("greet", ["you"]));
            Assert.Equal("Hello", document.InvokeScript("titleOf", [document.GetElementById("title")!]));
            Assert.Equal(document.GetElementById("title"), document.InvokeScript("first"));
            Assert.Null(document.InvokeScript("unknown"));
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // HtmlDocument / HtmlElement
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void HtmlDocument_Queries()
    {
        (Form form, WebBrowser browser) = CreateForm();
        using (form)
        {
            browser.DocumentText = SampleHtml;
            HtmlDocument document = browser.Document!;

            Assert.Equal("Sample", document.Title);
            Assert.Equal(new Uri("about:blank"), document.Url);
            Assert.Equal(document, browser.Document);
            Assert.Equal("BODY", document.Body!.TagName);
            HtmlElement title = document.GetElementById("title")!;
            Assert.Equal("H1", title.TagName);
            Assert.Equal("Hello", title.InnerText);
            Assert.Null(document.GetElementById("missing"));

            HtmlElementCollection items = document.GetElementsByTagName("li");
            Assert.Equal(3, items.Count);
            Assert.Equal(["One", "Two", "Three"], items.Cast<HtmlElement>().Select(e => e.InnerText));
            Assert.Equal("Three", items["third"]!.InnerText);
            Assert.Single(items.GetElementsByName("third"));
            Assert.Equal(3, document.GetElementById("list")!.Children.Count);
            Assert.Equal(3, document.GetElementById("list")!.GetElementsByTagName("LI").Count);
            Assert.Equal(13, document.All.Count);
            Assert.Single(document.Links);
            Assert.Single(document.Images);
            Assert.Single(document.Forms);
            Assert.Equal("q", document.Forms[0]!.All["field"]!.Name);
        }
    }

    [Fact]
    public void HtmlElement_Content_Attributes_Navigation()
    {
        (Form form, WebBrowser browser) = CreateForm();
        using (form)
        {
            HeadlessWebView view = ViewOf(browser);
            browser.DocumentText = SampleHtml;
            HtmlDocument document = browser.Document!;
            HtmlElement list = document.GetElementById("list")!;

            Assert.Equal("a", list.FirstChild!.GetAttribute("class"));
            Assert.Equal("Two", list.FirstChild!.NextSibling!.InnerText);
            Assert.Equal(list, list.FirstChild!.Parent);
            Assert.Equal("<li class=\"a\">One</li>", list.FirstChild!.OuterHtml);
            Assert.Equal("http://example.test/next", document.GetElementById("link")!.GetAttribute("href"));
            Assert.Equal(string.Empty, list.GetAttribute("missing"));

            list.SetAttribute("data-x", "42");
            Assert.Equal("42", view.GetElementById("list")!.GetAttribute("data-x"));
            list.Id = "items";
            Assert.Equal("items", view.GetElementById("items")!.GetAttribute("id"));
            list.Style = "color: red";
            Assert.Equal("color: red", list.Style);

            list.InnerHtml = "<li>New</li>";
            Assert.Equal("<li>New</li>", list.InnerHtml);
            document.Body!.FirstChild!.InnerText = "Changed";
            Assert.Equal("Changed", view.GetElementById("title")!.InnerText);

            HtmlElement created = document.CreateElement("div")!;
            created.InnerText = "appended";
            document.Body!.AppendChild(created);
            Assert.Equal("<div>appended</div>", view.Body.ElementChildren.Last().OuterHtml);
            HtmlElement first = document.CreateElement("span")!;
            document.Body!.InsertAdjacentElement(HtmlElementInsertionOrientation.AfterBegin, first);
            Assert.Equal("SPAN", document.Body!.FirstChild!.TagName);

            document.Title = "Renamed";
            Assert.Equal("Renamed", browser.DocumentTitle);

            HtmlElement field = document.GetElementById("field")!;
            Assert.True(field.Enabled);
            field.Enabled = false;
            Assert.False(field.Enabled);
            Assert.Equal("v", field.InvokeMember("value"));
            Assert.False(field.CanHaveChildren);
            Assert.True(list.CanHaveChildren);
        }
    }

    [Fact]
    public void HtmlElement_Methods_GoThroughTheBridge()
    {
        (Form form, WebBrowser browser) = CreateForm();
        using (form)
        {
            HeadlessWebView view = ViewOf(browser);
            browser.DocumentText = SampleHtml;
            HtmlDocument document = browser.Document!;
            HtmlElement link = document.GetElementById("link")!;

            link.InvokeMember("click");
            link.ScrollIntoView(true);
            Assert.Equal([view.GetElementById("link")!], view.Clicked);
            Assert.Equal([view.GetElementById("link")!], view.ScrolledIntoView);

            List<string> focusEvents = [];
            HtmlElement field = document.GetElementById("field")!;
            field.GotFocus += (s, e) => focusEvents.Add("focus " + ((HtmlElement)s!).Id);
            field.Focus();
            Assert.Equal(["focus field"], focusEvents);
            Assert.Equal(field, document.ActiveElement);

            document.Window!.Alert("hi");
            view.DialogResult = true;
            Assert.True(document.Window!.Confirm("sure?"));
            Assert.Equal(["alert: hi", "confirm: sure?"], view.Dialogs);
        }
    }

    [Fact]
    public void HtmlElement_Events_ComeThroughTheBridge()
    {
        (Form form, WebBrowser browser) = CreateForm();
        using (form)
        {
            HeadlessWebView view = ViewOf(browser);
            browser.DocumentText = SampleHtml;
            HtmlDocument document = browser.Document!;
            HtmlElement title = document.GetElementById("title")!;
            List<string> events = [];
            HtmlElementEventHandler onClick = (s, e) => events.Add($"element {e.EventType} {e.ClientMousePosition} {e.MouseButtonsPressed} ctrl={e.CtrlKeyPressed}");
            title.Click += onClick;
            document.Click += (s, e) => events.Add($"document {e.EventType}");
            title.AttachEventHandler("onmouseover", (s, e) => events.Add("attached mouseover"));

            view.SimulateDomEvent(view.GetElementById("title")!, "click", new JsonObject { ["clientX"] = 5, ["clientY"] = 7, ["buttons"] = 1, ["ctrlKey"] = true });
            view.SimulateDomEvent(view.GetElementById("title")!, "mouseover");
            Assert.Equal(["element click {X=5,Y=7} Left ctrl=True", "document click", "attached mouseover"], events);

            title.Click -= onClick;
            Assert.DoesNotContain((view.GetElementById("title")!.Handle, "click"), view.Listeners);

            // A new document drops the handlers and invalidates the elements.
            browser.DocumentText = "<p>other</p>";
            Assert.Empty(view.Listeners);
            Assert.Equal(string.Empty, title.InnerText);
            Assert.NotEqual(document, browser.Document);
        }
    }

    [Fact]
    public void HtmlWindow_Error_ReportsScriptErrors()
    {
        (Form form, WebBrowser browser) = CreateForm();
        using (form)
        {
            HeadlessWebView view = ViewOf(browser);
            browser.ScriptErrorsSuppressed = true;
            Assert.True(view.ScriptErrorsSuppressed);
            browser.DocumentText = "<p>x</p>";
            List<string> errors = [];
            browser.Document!.Window!.Error += (s, e) =>
            {
                errors.Add($"{e.Description}:{e.LineNumber}");
                e.Handled = true;
            };

            view.SimulateScriptError("x is undefined", 3);
            Assert.Equal(["x is undefined:3"], errors);
        }
    }

    [Fact]
    public void MshtmlOnlyMembers_ThrowPlatformNotSupported()
    {
        (Form form, WebBrowser browser) = CreateForm();
        using (form)
        {
            browser.DocumentText = SampleHtml;
            HtmlDocument document = browser.Document!;
            Assert.Throws<PlatformNotSupportedException>(() => document.DomDocument);
            Assert.Throws<PlatformNotSupportedException>(() => document.Body!.DomElement);
            Assert.Throws<PlatformNotSupportedException>(() => document.Window!.DomWindow);
            Assert.Throws<PlatformNotSupportedException>(() => document.Window!.History!.DomHistory);
            Assert.Throws<PlatformNotSupportedException>(() => document.Encoding = "utf-16");
            Assert.Equal("UTF-8", document.Encoding);

#pragma warning disable WFNT0001
            Assert.Null(browser.ActiveXInstance);
#pragma warning restore WFNT0001
            Assert.Throws<NotSupportedException>(() => browser.Text = "x");
            Assert.Throws<NotSupportedException>(() => browser.KeyDown += (s, e) => { });
            Assert.Equal(string.Empty, browser.Text);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Placement
    // ---------------------------------------------------------------------------------------------------------

    private static Rectangle SurfaceRect(Form form, Control control, Rectangle client)
    {
        Rectangle screen = control.RectangleToScreen(client);
        Point window = WindowOf(form).Bounds.Location;
        screen.Offset(-window.X, -window.Y);
        return screen;
    }

    [Fact]
    public void Placement_FollowsMovesAndResizes()
    {
        (Form form, WebBrowser browser) = CreateForm();
        using (form)
        {
            HeadlessWebView view = ViewOf(browser);
            Assert.Equal(SurfaceRect(form, browser, browser.ClientRectangle), view.Bounds);
            Assert.Equal(new Rectangle(10, 20, 300, 200), view.Bounds);
            Assert.Null(view.Clip);
            Assert.True(view.Visible);

            browser.Bounds = new Rectangle(30, 40, 200, 100);
            Assert.Equal(new Rectangle(30, 40, 200, 100), view.Bounds);

            browser.Visible = false;
            Assert.False(view.Visible);
            browser.Visible = true;
            Assert.True(view.Visible);

            // Partly outside the form: clipped to the form's client area.
            browser.Bounds = new Rectangle(300, 250, 200, 100);
            Assert.Equal([new Rectangle(300, 250, 100, 50)], view.Clip!);
        }
    }

    [Fact]
    public void Placement_FollowsScrollingInAnAutoScrollPanel()
    {
        Panel panel = null!;
        (Form form, WebBrowser browser) = CreateForm((f, b) =>
        {
            panel = new Panel { Bounds = new Rectangle(20, 20, 200, 150), AutoScroll = true };
            f.Controls.Add(panel);
            b.Parent = panel;
            b.Bounds = new Rectangle(0, 0, 300, 400);
        });

        using (form)
        {
            DoEvents();
            HeadlessWebView view = ViewOf(browser);
            Rectangle viewport = SurfaceRect(form, panel, panel.ClientRectangle);
            Assert.Equal(SurfaceRect(form, browser, browser.ClientRectangle), view.Bounds);
            Assert.Equal([viewport], view.Clip!);

            panel.AutoScrollPosition = new Point(0, 100);
            DoEvents();

            Assert.Equal(new Point(viewport.X, viewport.Y - 100), view.Bounds.Location);
            Assert.Equal([viewport], view.Clip!);
            Assert.Contains($"SetBounds {view.Bounds}", view.Log);

            // A nested container that scrolls moves the browser too.
            panel.AutoScrollPosition = new Point(50, 0);
            DoEvents();
            Assert.Equal(new Point(viewport.X - 50, viewport.Y), view.Bounds.Location);
        }
    }

    [Fact]
    public void Placement_ExcludesControlsAboveTheBrowser()
    {
        Button button = null!;
        (Form form, WebBrowser browser) = CreateForm((f, b) =>
        {
            button = new Button { Bounds = new Rectangle(100, 100, 80, 30) };
            f.Controls.Add(button);
            button.BringToFront();
        });

        using (form)
        {
            HeadlessWebView view = ViewOf(browser);
            Rectangle bounds = view.Bounds;
            Rectangle hole = new(100, 100, 80, 30);
            Assert.NotNull(view.Clip);
            Assert.All(view.Clip!, r => Assert.False(r.IntersectsWith(hole)));
            Assert.Equal(bounds.Width * bounds.Height - hole.Width * hole.Height, view.Clip!.Sum(r => r.Width * r.Height));

            // Below the browser, the button does not hide anything.
            button.SendToBack();
            DoEvents();
            Assert.Null(view.Clip);

            // Hidden parents hide the view.
            form.Hide();
            DoEvents();
            Assert.False(view.Visible);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Focus
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Focus_TabIntoTheBrowserAndBack()
    {
        TextBox before = null!;
        TextBox after = null!;
        (Form form, WebBrowser browser) = CreateForm((f, b) =>
        {
            before = new TextBox { Bounds = new Rectangle(10, 230, 100, 23), TabIndex = 0 };
            after = new TextBox { Bounds = new Rectangle(120, 230, 100, 23), TabIndex = 2 };
            b.TabIndex = 1;
            f.Controls.Add(before);
            f.Controls.Add(after);
        });

        using (form)
        {
            HeadlessWebView view = ViewOf(browser);
            before.Focus();
            HeadlessWindow window = WindowOf(form);

            window.KeyPress(Keys.Tab);
            Assert.True(browser.Focused);
            Assert.Equal(WebViewFocusReason.Next, view.LastFocusReason);
            Assert.True(view.HasFocus);

            // Tab past the last element of the page: the next control.
            view.SimulateTabOut(forward: true);
            Assert.True(after.Focused);

            window.KeyPress(Keys.Tab | Keys.Shift);
            Assert.True(browser.Focused);
            Assert.Equal(WebViewFocusReason.Previous, view.LastFocusReason);

            view.SimulateTabOut(forward: false);
            Assert.True(before.Focused);

            // A click in the page makes the browser the focused control.
            view.SimulateClickInside();
            Assert.Same(browser, form.ActiveControl);
            Assert.True(browser.Focused);
        }
    }

    [Fact]
    public void Focus_ClickOnAnotherControl_ReleasesTheEngineFocus()
    {
        TextBox other = null!;
        (Form form, WebBrowser browser) = CreateForm((f, b) =>
        {
            other = new TextBox { Bounds = new Rectangle(10, 230, 100, 23) };
            f.Controls.Add(other);
        });

        using (form)
        {
            HeadlessWebView view = ViewOf(browser);
            view.SimulateClickInside();
            Assert.True(browser.Focused);

            other.Focus();
            Assert.True(other.Focused);
            Assert.False(view.HasFocus);
            Assert.Contains("ReleaseFocus", view.Log);
            Assert.False(browser.Focused);
        }
    }

    [Fact]
    public void Shortcuts_GoToTheFormFirst_And_CanBeDisabled()
    {
        List<Keys> formKeys = [];
        Form form = new KeyForm(formKeys) { ClientSize = new Size(300, 200), FormBorderStyle = FormBorderStyle.None };
        WebBrowser browser = new() { Dock = DockStyle.Fill };
        form.Controls.Add(browser);
        using (form)
        {
            form.Show();
            DoEvents();
            HeadlessWebView view = ViewOf(browser);

            Assert.True(view.SimulateAcceleratorKey(Keys.Control | Keys.S));
            Assert.Equal([Keys.Control | Keys.S], formKeys);

            Assert.False(view.SimulateAcceleratorKey(Keys.Control | Keys.P));
            browser.WebBrowserShortcutsEnabled = false;
            Assert.True(view.SimulateAcceleratorKey(Keys.Control | Keys.P));
            Assert.False(view.SimulateAcceleratorKey(Keys.A));
        }
    }

    private sealed class KeyForm(List<Keys> keys) : Form
    {
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            keys.Add(keyData);
            return keyData == (Keys.Control | Keys.S) || base.ProcessCmdKey(ref msg, keyData);
        }
    }

    [Fact]
    public void ContextMenu_DisabledEngineMenu_ShowsTheContextMenuStrip()
    {
        (Form form, WebBrowser browser) = CreateForm();
        using (form)
        using (ContextMenuStrip menu = new())
        {
            HeadlessWebView view = ViewOf(browser);
            menu.Items.Add("Item");
            Assert.False(view.SimulateContextMenu(new Point(10, 10)));

            browser.IsWebBrowserContextMenuEnabled = false;
            browser.ContextMenuStrip = menu;
            Assert.True(view.SimulateContextMenu(new Point(10, 10)));
            DoEvents();
            Assert.True(menu.Visible);
            menu.Close();
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // No engine, lifetime
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void NoEngine_PaintsAPlaceholder_AndIgnoresNavigation()
    {
        Platform.WebViewSupported = false;
        (Form form, WebBrowser browser) = CreateForm();
        using (form)
        {
            List<string> events = RecordEvents(browser);
            browser.Navigate("http://example.test/");
            browser.DocumentText = "<p>x</p>";

            Assert.True(browser.NTHasNoEngine);
            Assert.Null(browser.NTWebView);
            Assert.Empty(events);
            Assert.Null(browser.Url);
            Assert.Null(browser.Document);
            Assert.Equal(string.Empty, browser.DocumentText);
            Assert.False(browser.GoBack());

            Bitmap surface = Snapshot(form, "webbrowser-no-engine");
            Color background = surface.GetPixel(15, 25);
            int textPixels = 0;
            for (int x = 10; x < 310; x++)
            {
                for (int y = 110; y < 130; y++)
                {
                    if (surface.GetPixel(x, y).ToArgb() != background.ToArgb())
                    {
                        textPixels++;
                    }
                }
            }

            Assert.True(textPixels > 50, $"placeholder text pixels: {textPixels}");
        }
    }

    private sealed class DesignSite(IComponent component) : ISite
    {
        public IComponent Component => component;

        public IContainer? Container => null;

        public bool DesignMode => true;

        public string? Name { get; set; } = "webBrowser1";

        public object? GetService(Type serviceType) => null;
    }

    [Fact]
    public void DesignMode_CreatesNoEngine_AndPaintsNoPlaceholder()
    {
        // A design surface whose platform has no engine (the designer's): an empty page, as in the Windows Forms designer.
        Platform.WebViewSupported = false;
        (Form form, WebBrowser browser) = CreateForm(setup: (_, b) => b.Site = new DesignSite(b));
        using (form)
        {
            browser.Navigate("http://example.test/");

            Assert.False(browser.NTHasNoEngine);
            Assert.Null(browser.NTWebView);
            Assert.Null(browser.Url);

            Bitmap surface = Snapshot(form, "webbrowser-design-mode");
            Color background = surface.GetPixel(15, 25);
            for (int x = 10; x < 310; x++)
            {
                for (int y = 20; y < 220; y++)
                {
                    Assert.Equal(background.ToArgb(), surface.GetPixel(x, y).ToArgb());
                }
            }
        }
    }

    [Fact]
    public void DesignMode_WithAnEngine_CreatesNoView()
    {
        int created = 0;
        Platform.WebViewCreated += _ => created++;
        (Form form, WebBrowser browser) = CreateForm(setup: (_, b) => b.Site = new DesignSite(b));
        using (form)
        {
            browser.DocumentText = "<p>x</p>";
            DoEvents();

            Assert.Null(browser.NTWebView);
            Assert.Equal(0, created);
        }
    }

    [Fact]
    public void MovingTheBrowserToAnotherForm_RecreatesTheView()
    {
        (Form form, WebBrowser browser) = CreateForm();
        using Form other = new() { FormBorderStyle = FormBorderStyle.None };
        using (form)
        {
            HeadlessWebView first = ViewOf(browser);
            browser.Navigate("http://example.test/kept");
            other.Show();
            other.Controls.Add(browser);
            DoEvents();

            Assert.True(first.IsDisposed);
            HeadlessWebView second = ViewOf(browser);
            Assert.Same(WindowOf(other), second.Host);
            Assert.Equal(new Uri("http://example.test/kept"), browser.Url);
        }

        browser.Dispose();
        Assert.Null(browser.NTWebView);
    }
}
