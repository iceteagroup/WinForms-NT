// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The hosting of offscreen engines (<see cref="IPlatformOffscreenWebView"/>, WebKitGTK on Linux) by
///  <see cref="WebBrowser"/>: the control paints the frames, repaints on <c>FrameReady</c>, gives the engine its
///  mouse and keyboard input, and shows the page's cursor, tooltip, menus and dialogs.
/// </summary>
public class WebViewOffscreenTests : HeadlessTest
{
    public WebViewOffscreenTests()
    {
        Platform.ResetWebViews();
    }

    private (Form Form, WebBrowser Browser, FakeOffscreenView View) CreateForm()
    {
        FakeOffscreenView? view = null;
        Platform.WebViewFactory = host => view = new FakeOffscreenView();
        Form form = new() { ClientSize = new Size(400, 300), FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new Point(50, 50) };
        Button button = new() { Bounds = new Rectangle(320, 10, 60, 25), Text = "OK" };
        WebBrowser browser = new() { Bounds = new Rectangle(10, 20, 300, 200) };
        form.Controls.Add(button);
        form.Controls.Add(browser);
        form.Show();
        DoEvents();
        Assert.NotNull(view);
        return (form, browser, view);
    }

    [Fact]
    public void TheControlPaintsTheFrames_AndRepaintsOnFrameReady()
    {
        (Form form, WebBrowser browser, FakeOffscreenView view) = CreateForm();
        using (form)
        {
            using Bitmap picture = new(form.Width, form.Height);
            form.DrawToBitmap(picture, new Rectangle(0, 0, form.Width, form.Height));
            Assert.Equal(Color.FromArgb(255, 0, 128, 0).ToArgb(), picture.GetPixel(10 + 150, 20 + 100).ToArgb());
            Assert.Equal(new Rectangle(0, 0, 300, 200), view.LastDestination);

            int paints = view.Paints;
            view.RaiseFrameReady();
            DoEvents();
            Assert.True(view.Paints > paints, "FrameReady did not repaint the control");
        }
    }

    [Fact]
    public void MouseInput_GoesToTheEngine_InClientCoordinates_AndFocusesTheControl()
    {
        (Form form, WebBrowser browser, FakeOffscreenView view) = CreateForm();
        using (form)
        {
            WindowOf(form).Click(10 + 40, 20 + 30);
            DoEvents();
            Assert.Contains("Down {X=40,Y=30} Left 1", view.Input);
            Assert.Contains("Up {X=40,Y=30} Left 1", view.Input);
            Assert.True(browser.Focused);
            Assert.True(view.HasFocus);

            WindowOf(form).Wheel(10 + 40, 20 + 30, -120);
            DoEvents();
            Assert.Contains(view.Input, i => i.StartsWith("Wheel {X=40,Y=30}", StringComparison.Ordinal) && i.EndsWith("-120", StringComparison.Ordinal));

            // Sideways: a touchpad, a tilting wheel.
            WindowOf(form).Wheel(10 + 40, 20 + 30, 0, deltaX: 120);
            DoEvents();
            Assert.Contains(view.Input, i => i.StartsWith("HorizontalWheel {X=40,Y=30}", StringComparison.Ordinal) && i.EndsWith(" 120", StringComparison.Ordinal));
        }
    }

    /// <summary>A press is dropped when the button went up while the focus changed, but not when it is only known to be up already.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APressIsNotLost_WhenTheButtonIsUpAlready(bool delivered)
    {
        (Form form, WebBrowser browser, FakeOffscreenView view) = CreateForm();
        using (form)
        {
            browser.GotFocus += (_, _) =>
            {
                if (delivered)
                {
                    WindowOf(form).MouseUp(10 + 40, 20 + 30);
                }

                Platform.MouseButtons = MouseButtons.None;
            };
            WindowOf(form).MouseDown(10 + 40, 20 + 30);
            DoEvents();
            Assert.True(browser.Focused);
            Assert.Equal(!delivered, view.Input.Contains("Down {X=40,Y=30} Left 1"));
        }
    }

    [Fact]
    public void Keys_GoToTheEngine_ArrowsAndTabToo_CharactersAsCharacters()
    {
        (Form form, WebBrowser browser, FakeOffscreenView view) = CreateForm();
        using (form)
        {
            browser.Focus();
            DoEvents();
            WindowOf(form).KeyPress(Keys.Left);
            WindowOf(form).KeyPress(Keys.Tab);
            WindowOf(form).Type("ab");
            DoEvents();
            Assert.Contains("Key Left down", view.Input);
            Assert.Contains("Key Left up", view.Input);
            Assert.Contains("Key Tab down", view.Input);
            Assert.Contains("Char a", view.Input);
            Assert.Contains("Char b", view.Input);

            // Tab stayed in the page (the page hands it back with FocusLeaving).
            Assert.True(browser.Focused);
        }
    }

    [Fact]
    public void AComposition_GoesToThePage_AndItsResultAsCharacters()
    {
        (Form form, WebBrowser browser, FakeOffscreenView view) = CreateForm();
        using (form)
        {
            browser.Focus();
            DoEvents();
            view.SetCaret(new Rectangle(30, 40, 1, 16));
            Assert.Equal(new Rectangle(10 + 30, 20 + 40, 1, 16), WindowOf(form).TextInputCaret);

            view.Input.Clear();
            WindowOf(form).Sink.OnTextComposition("ni", 2, 0);
            WindowOf(form).Sink.OnTextComposition(string.Empty, 0, 0);
            WindowOf(form).Sink.OnTextInput("你");
            Assert.Equal(["Composition ni 2", "Composition  0", "Char 你"], view.Input);

            // The page ended it (a click elsewhere): it has the text already, and the input method forgets it.
            view.Input.Clear();
            WindowOf(form).Compose("hao");
            view.EndComposition();
            Assert.Equal(1, WindowOf(form).CompositionCompletions);
            Assert.Empty(WindowOf(form).Composition);
            Assert.DoesNotContain(view.Input, i => i.StartsWith("Char", StringComparison.Ordinal) || i.StartsWith("Composition  ", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void LosingTheFocus_ReleasesTheEngineFocus()
    {
        (Form form, WebBrowser browser, FakeOffscreenView view) = CreateForm();
        using (form)
        {
            browser.Focus();
            DoEvents();
            Assert.True(view.HasFocus);
            form.Controls[0].Focus();
            DoEvents();
            Assert.False(view.HasFocus);
        }
    }

    [Fact]
    public void ThePagesCursor_IsTheControls_UnlessTheApplicationSetOne()
    {
        (Form form, WebBrowser browser, FakeOffscreenView view) = CreateForm();
        using (form)
        {
            Assert.Equal(Cursors.Default, browser.Cursor);
            view.SetCursor(Cursors.Hand);
            Assert.Equal(Cursors.Hand, browser.Cursor);
            view.SetCursor(null);
            Assert.Equal(Cursors.Default, browser.Cursor);
        }
    }

    [Fact]
    public void ThePagesMenu_IsAMenuOfTheForm_AndAnswersOnce()
    {
        (Form form, WebBrowser browser, FakeOffscreenView view) = CreateForm();
        using (form)
        {
            List<int> chosen = [];
            WebViewMenuItem[] items = [new("One"), new("Group", IsHeader: true), new(string.Empty, IsSeparator: true), new("Two", Checked: true), new("Three", Enabled: false)];
            view.RaiseMenu(new WebViewMenuEventArgs(items, new Rectangle(10, 10, 80, 20), chosen.Add));
            DoEvents();
            ContextMenuStrip menu = OpenMenu();
            Assert.Equal(5, menu.Items.Count);
            Assert.False(menu.Items[1].Enabled);
            Assert.IsType<ToolStripSeparator>(menu.Items[2]);
            Assert.True(menu.Items[3].Selected);
            Assert.False(menu.Items[4].Enabled);
            Assert.Equal(browser.PointToScreen(new Point(10, 30)), menu.Bounds.Location);

            menu.Items[0].PerformClick();
            menu.Close();
            DoEvents();
            Assert.Equal([0], chosen);

            view.RaiseMenu(new WebViewMenuEventArgs(items, new Rectangle(10, 10, 80, 20), chosen.Add));
            DoEvents();
            OpenMenu().Close();
            DoEvents();
            Assert.Equal([0, -1], chosen);
        }

        static ContextMenuStrip OpenMenu() => Assert.IsType<ContextMenuStrip>(Assert.Single(ToolStripManager.ToolStrips.OfType<ContextMenuStrip>(), m => m.Visible));
    }

    [Theory]
    [InlineData(WebViewScriptDialogKind.Prompt, true, "PromptOK", "Bob")]
    [InlineData(WebViewScriptDialogKind.Prompt, false, "PromptCancel", "")]
    public void APrompt_IsADialogOfTheForm_AndScriptsDoNotWaitForIt(WebViewScriptDialogKind kind, bool expected, string button, string text)
    {
        (Form form, WebBrowser browser, FakeOffscreenView view) = CreateForm();
        using (form)
        {
            (bool Accepted, string Text)? answer = null;
            string? script = "not run";
            using Timer timer = new() { Interval = 10 };
            timer.Tick += (_, _) =>
            {
                if (Application.OpenForms.Cast<Form>().FirstOrDefault(f => f != form) is { } dialog)
                {
                    timer.Stop();
                    script = browser.NTRunScript("1");
                    dialog.Controls.Find("PromptText", true).Single().Text = "Bob";
                    ((Button)dialog.Controls.Find(button, true).Single()).PerformClick();
                }
            };
            timer.Start();
            view.RaiseDialog(new WebViewScriptDialogEventArgs(kind, "Name?", "Ann", (accepted, value) => answer = (accepted, value)));
            for (int i = 0; i < 200 && answer is null; i++)
            {
                DoEvents();
                Thread.Sleep(5);
            }

            Assert.Equal((expected, text), answer);
            Assert.Null(script);
            Assert.Equal("null", browser.NTRunScript("1"));
        }
    }

#pragma warning disable CS0067 // The events the tests do not raise.

    /// <summary>An offscreen engine that paints green and records its input.</summary>
    private sealed class FakeOffscreenView : IPlatformOffscreenWebView
    {
        public List<string> Input { get; } = [];

        public int Paints { get; private set; }

        public Rectangle LastDestination { get; private set; }

        public Cursor? PageCursor { get; private set; }

        public event EventHandler? PageCursorChanged;

        public event EventHandler<WebViewMenuEventArgs>? MenuRequested;

        public event EventHandler<WebViewScriptDialogEventArgs>? ScriptDialogRequested;

        public Rectangle PageCaret { get; private set; }

        public event EventHandler? PageCaretChanged;

        public event EventHandler? CompositionEnded;

        public void SendComposition(string text, int cursor) => Input.Add($"Composition {text} {cursor}");

        public void SetCaret(Rectangle caret)
        {
            PageCaret = caret;
            PageCaretChanged?.Invoke(this, EventArgs.Empty);
        }

        public void EndComposition() => CompositionEnded?.Invoke(this, EventArgs.Empty);

        public void SetCursor(Cursor? cursor)
        {
            PageCursor = cursor;
            PageCursorChanged?.Invoke(this, EventArgs.Empty);
        }

        public void RaiseMenu(WebViewMenuEventArgs e) => MenuRequested?.Invoke(this, e);

        public void RaiseDialog(WebViewScriptDialogEventArgs e) => ScriptDialogRequested?.Invoke(this, e);

        public void RaiseFrameReady() => FrameReady?.Invoke(this, EventArgs.Empty);

        public bool PaintFrame(Graphics graphics, Rectangle destination)
        {
            Paints++;
            LastDestination = destination;
            using SolidBrush brush = new(Color.FromArgb(0, 128, 0));
            graphics.FillRectangle(brush, destination);
            return true;
        }

        public void SendMouse(WebViewMouseKind kind, Point location, MouseButtons button, int clicks, int delta, Keys modifiers)
            => Input.Add(kind is WebViewMouseKind.Wheel or WebViewMouseKind.HorizontalWheel ? $"{kind} {location} {delta}" : $"{kind} {location} {button} {clicks}");

        public void SendKey(Keys keyData, bool down) => Input.Add($"Key {keyData} {(down ? "down" : "up")}");

        public void SendCharacter(char character, Keys modifiers) => Input.Add($"Char {character}");

        public void SetBounds(Rectangle bounds)
        {
        }

        public void SetClip(Rectangle[]? visibleRegion)
        {
        }

        public void SetVisible(bool visible)
        {
        }

        public void Focus(WebViewFocusReason reason) => HasFocus = true;

        public bool HasFocus { get; private set; }

        public void ReleaseFocus() => HasFocus = false;

        public void Navigate(Uri uri, byte[]? postData = null, string? headers = null)
        {
        }

        public void NavigateToString(string html)
        {
        }

        public bool CanGoBack => false;

        public bool CanGoForward => false;

        public void GoBack()
        {
        }

        public void GoForward()
        {
        }

        public void Reload()
        {
        }

        public void Stop()
        {
        }

        public Uri? Source => null;

        public string DocumentTitle => string.Empty;

        public bool IsLoading => false;

        public Task<string> ExecuteScriptAsync(string script) => Task.FromResult("null");

        public void AddScriptToExecuteOnDocumentCreated(string script)
        {
        }

        public void PostWebMessage(string message)
        {
        }

        public Task<Bitmap?> CaptureAsync() => Task.FromResult<Bitmap?>(null);

        public double ZoomFactor { get; set; } = 1;

        public string? UserAgent { get; set; }

        public event EventHandler? FrameReady;

        public event EventHandler<WebViewNavigationStartingEventArgs>? NavigationStarting;

        public event EventHandler<WebViewNavigationEventArgs>? NavigationCommitted;

        public event EventHandler<WebViewNavigationCompletedEventArgs>? NavigationCompleted;

        public event EventHandler? SourceChanged;

        public event EventHandler? DocumentTitleChanged;

        public event EventHandler? HistoryChanged;

        public event EventHandler<WebViewNewWindowRequestedEventArgs>? NewWindowRequested;

        public event EventHandler<WebViewProgressChangedEventArgs>? ProgressChanged;

        public event EventHandler<WebViewStatusTextChangedEventArgs>? StatusTextChanged;

        public event EventHandler<WebMessageReceivedEventArgs>? WebMessageReceived;

        public event EventHandler? GotFocus;

        public event EventHandler<WebViewFocusLeavingEventArgs>? FocusLeaving;

        public event EventHandler<WebViewContextMenuRequestedEventArgs>? ContextMenuRequested;

        public event EventHandler<WebViewAcceleratorKeyEventArgs>? AcceleratorKeyPressed;

        public event EventHandler<WebViewNavigationStartingEventArgs>? DownloadStarting;

        public event EventHandler<WebViewScriptErrorEventArgs>? ScriptError;

        public void Dispose()
        {
        }
    }
#pragma warning restore CS0067
}
