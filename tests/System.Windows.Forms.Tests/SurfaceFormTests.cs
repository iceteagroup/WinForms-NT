// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The main form as the surface of the application (IPlatform.MainFormIsSurface, the page mode of the browser
///  backend, docs/WASM.md): no frame whatever FormBorderStyle says, the bounds of the surface, closed by code only.
///  Run on the headless platform with its MainFormIsSurface switch, with and without a blocking message loop.
/// </summary>
public class SurfaceFormTests : HeadlessTest
{
    private static readonly Size s_screen = new(1280, 800);

    private static void Run(Action test, bool noBlocking = true)
    {
        SynchronizationContext? previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        Application.NTNoBlocking = noBlocking;
        Platform.MainFormIsSurface = true;
        try
        {
            test();
        }
        finally
        {
            Platform.MainFormIsSurface = false;
            Platform.ResizeSurface(s_screen);
            Platform.Screens = [new PlatformScreen("HEADLESS1", new Rectangle(Point.Empty, s_screen), new Rectangle(0, 0, s_screen.Width, s_screen.Height - 40), true)];
            Application.NTNoBlocking = false;
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    private static void Pump(int passes = 4)
    {
        for (int i = 0; i < passes; i++)
        {
            DoEvents();
        }
    }

    private static Form CreateMain() => new()
    {
        Text = "Main",
        FormBorderStyle = FormBorderStyle.Sizable,
        StartPosition = FormStartPosition.Manual,
        Location = new Point(100, 80),
        Size = new Size(640, 480),
    };

    private static void AssertIsSurface(Form form, Size surface)
    {
        Assert.True(form.NTIsSurface);
        Assert.Equal(new Rectangle(Point.Empty, surface), form.Bounds);
        Assert.Equal(surface, form.ClientSize);
        Assert.Equal(new Rectangle(Point.Empty, surface), form.ClientRectangle);
        Assert.Equal(Point.Empty, form.PointToScreen(Point.Empty));
        HeadlessWindow window = WindowOf(form);
        Assert.True(window.IsApplicationSurface);
        Assert.Equal(new Rectangle(Point.Empty, surface), window.Bounds);
        Assert.Equal(surface, window.Surface!.Size);
    }

    [Fact]
    public void MainForm_IsTheSurface_WhateverItsBorderStateAndSizes() => Run(() =>
    {
        Form main = CreateMain();
        main.MinimumSize = new Size(300, 200);
        main.MaximumSize = new Size(700, 500);
        main.MaximizeBox = false;
        Size? atLoad = null;
        main.Load += (s, e) => atLoad = main.ClientSize;
        Button button = new() { Text = "Corner", Dock = DockStyle.Bottom };
        main.Controls.Add(button);

        // Before the loop the form is an ordinary form, with its frame.
        Assert.False(main.NTIsSurface);
        Assert.NotEqual(main.Size, main.ClientSize);

        Task task = Application.RunAsync(main);
        Pump();
        AssertIsSurface(main, s_screen);
        Assert.Equal(s_screen, atLoad);

        // The properties keep what the application set; the window state reports Maximized.
        Assert.Equal(FormBorderStyle.Sizable, main.FormBorderStyle);
        Assert.True(main.ControlBox);
        Assert.False(main.MaximizeBox);
        Assert.Equal(new Size(700, 500), main.MaximumSize);
        Assert.Equal(FormWindowState.Maximized, main.WindowState);

        // No frame: every point is client area, the content reaches the edges.
        IPlatformWindowSink sink = WindowOf(main).Sink;
        foreach (Point p in new[] { new Point(0, 0), new Point(640, 0), new Point(640, 10), new Point(1279, 0), new Point(0, 400), new Point(1279, 799), new Point(640, 799), new Point(1270, 10) })
        {
            Assert.Equal(PlatformHitTest.Client, sink.HitTest(p));
        }

        Assert.Equal(new Rectangle(0, s_screen.Height - button.Height, s_screen.Width, button.Height), button.Bounds);
        Assert.False(NTSystemMenu.HasSystemMenu(main));
        Assert.False(main.NTIsTransparentSurface);

        main.Close();
        Pump();
        Assert.True(task.IsCompletedSuccessfully);
        Assert.Null(Application.NTSurfaceForm);
    });

    [Fact]
    public void BoundsAndWindowState_SetByCode_DoNotChangeThePresentation() => Run(() =>
    {
        Form main = CreateMain();
        Task task = Application.RunAsync(main);
        Pump();
        int resized = 0;
        main.Resize += (s, e) => resized++;

        main.Size = new Size(300, 200);
        main.Location = new Point(50, 60);
        main.ClientSize = new Size(400, 300);
        main.WindowState = FormWindowState.Normal;
        main.WindowState = FormWindowState.Minimized;
        main.FormBorderStyle = FormBorderStyle.FixedDialog;
        main.DesktopBounds = new Rectangle(10, 10, 20, 20);
        Pump();
        AssertIsSurface(main, s_screen);
        Assert.Equal(FormWindowState.Maximized, main.WindowState);
        Assert.Equal(FormBorderStyle.FixedDialog, main.FormBorderStyle);
        Assert.True(main.Visible);
        Assert.True(WindowOf(main).Visible);
        Assert.Equal(0, resized);

        main.Close();
        Pump();
        Assert.True(task.IsCompleted);
    });

    [Fact]
    public void HideAndMinimize_AreIgnored_TheFormStaysVisibleAndTakesInput() => Run(() =>
    {
        Form main = CreateMain();
        Button button = new() { Text = "Click", Bounds = new Rectangle(20, 20, 120, 40) };
        main.Controls.Add(button);
        int clicks = 0, visibleChanged = 0, deactivated = 0;
        button.Click += (s, e) => clicks++;
        Task task = Application.RunAsync(main);
        Pump();
        main.VisibleChanged += (s, e) => visibleChanged++;
        main.Deactivate += (s, e) => deactivated++;

        main.Hide();
        main.Visible = false;
        main.WindowState = FormWindowState.Minimized;
        SystemCommands.MinimizeWindow(main);
        Pump();
        Assert.True(main.Visible);
        Assert.True(WindowOf(main).Visible);
        Assert.Equal(FormWindowState.Maximized, main.WindowState);
        Assert.Equal(0, visibleChanged);
        Assert.Equal(0, deactivated);
        Assert.Contains(main, Application.OpenForms.Cast<Form>());
        Assert.False(task.IsCompleted);
        AssertIsSurface(main, s_screen);
        WindowOf(main).Click(60, 40);
        Pump();
        Assert.Equal(1, clicks);

        // A dialog owned by the form that "was hidden" works, and the form is still there afterwards.
        using Form dialog = new();
        Task<DialogResult> result = dialog.ShowDialogAsync(main);
        Pump();
        main.Hide();
        dialog.DialogResult = DialogResult.OK;
        Pump();
        Assert.Equal(DialogResult.OK, result.Result);
        Assert.True(main.Visible);
        main.Show();
        WindowOf(main).Click(60, 40);
        Pump();
        Assert.Equal(2, clicks);

        main.Close();
        Pump();
        Assert.True(task.IsCompletedSuccessfully);
    });

    [Fact]
    public void LoginForm_HiddenBeforeOrAfterTheMainFormTakesOver_IsHidden() => Run(() =>
    {
        // Hide() first (ignored while the login form is the page), then the main form: the hide applies.
        Form login = CreateMain();
        ApplicationContext context = new(login);
        Task task = Application.RunAsync(context);
        Pump();
        login.Hide();
        Assert.True(login.Visible);
        Form main = new() { Text = "Main" };
        context.MainForm = main;
        main.Show();
        Pump();
        Assert.False(login.Visible);
        Assert.False(WindowOf(login).Visible);
        AssertIsSurface(main, s_screen);

        // The other order: a form that is no longer the main form is hidden and shown as any window.
        Form next = new() { Text = "Next" };
        context.MainForm = next;
        next.Show();
        Pump();
        Assert.True(main.Visible);
        Assert.False(main.NTIsSurface);
        main.Hide();
        Pump();
        Assert.False(main.Visible);
        Assert.False(WindowOf(main).Visible);
        main.Show();
        main.WindowState = FormWindowState.Minimized;
        Pump();
        Assert.Equal(FormWindowState.Minimized, main.WindowState);
        AssertIsSurface(next, s_screen);
        Assert.False(task.IsCompleted);

        // Show() after a Hide() that was ignored cancels it.
        next.Hide();
        next.Show();
        Form last = new();
        context.MainForm = last;
        last.Show();
        Pump();
        Assert.True(next.Visible);

        Application.Exit();
        Pump();
        Assert.True(task.IsCompleted);
    });

    [Fact]
    public void WithoutTheSwitch_HideAndMinimizeWork() => Run(() =>
    {
        Platform.MainFormIsSurface = false;
        Form main = CreateMain();
        Task task = Application.RunAsync(main);
        Pump();
        main.WindowState = FormWindowState.Minimized;
        Assert.Equal(FormWindowState.Minimized, main.WindowState);
        main.WindowState = FormWindowState.Normal;
        main.Hide();
        Pump();
        Assert.False(main.Visible);
        Assert.False(WindowOf(main).Visible);
        main.Show();
        main.Close();
        Pump();
        Assert.True(task.IsCompleted);
    });

    [Fact]
    public void Surface_Resized_TheFormFollows() => Run(() =>
    {
        Form main = CreateMain();
        Panel fill = new() { Dock = DockStyle.Fill };
        main.Controls.Add(fill);
        Task task = Application.RunAsync(main);
        Pump();
        int resized = 0;
        main.Resize += (s, e) => resized++;

        Platform.ResizeSurface(new Size(900, 600));
        Pump();
        AssertIsSurface(main, new Size(900, 600));
        Assert.Equal(new Size(900, 600), fill.Size);
        Assert.True(resized > 0);

        main.Close();
        Pump();
        Assert.True(task.IsCompleted);
    });

    [Fact]
    public void UserCannotClose_CodeCan() => Run(() =>
    {
        Form main = CreateMain();
        int closing = 0;
        main.FormClosing += (s, e) => closing++;
        Task task = Application.RunAsync(main);
        Pump();

        // Alt+F4, the platform's close request and the system menu's Close do nothing.
        WindowOf(main).KeyPress(Keys.Alt | Keys.F4);
        Pump();
        Assert.False(WindowOf(main).RequestClose());
        NTSystemMenu.Execute(main, NTSystemMenu.SC_CLOSE);
        Assert.False(NTSystemMenu.Show(main));
        Pump();
        Assert.Equal(0, closing);
        Assert.False(main.IsDisposed);
        Assert.False(task.IsCompleted);

        // The query of a tab being closed raises FormClosing without closing.
        bool cancel = true;
        CloseReason reason = CloseReason.None;
        FormClosingEventHandler handler = (s, e) =>
        {
            reason = e.CloseReason;
            e.Cancel = cancel;
        };
        main.FormClosing += handler;
        Assert.True(main.NTQuerySurfaceClosing());
        Assert.Equal(CloseReason.UserClosing, reason);
        cancel = false;
        Assert.False(main.NTQuerySurfaceClosing());
        Assert.False(main.IsDisposed);

        // A FormClosing that cancels also cancels Close(); then the form closes and the application ends.
        cancel = true;
        main.Close();
        Pump();
        Assert.False(main.IsDisposed);
        cancel = false;
        main.Close();
        Pump();
        Assert.True(main.IsDisposed);
        Assert.True(task.IsCompletedSuccessfully);
    });

    [Fact]
    public void SystemCommandsCloseWindow_IsCode_AndCloses() => Run(() =>
    {
        Form main = CreateMain();
        Task task = Application.RunAsync(main);
        Pump();
        SystemCommands.MinimizeWindow(main);
        SystemCommands.RestoreWindow(main);
        Pump();
        AssertIsSurface(main, s_screen);
        SystemCommands.CloseWindow(main);
        Pump();
        Assert.True(main.IsDisposed);
        Assert.True(task.IsCompleted);
    });

    [Fact]
    public void WindowChrome_IsIgnored_ACustomTitleBarIsClientContent() => Run(() =>
    {
        Form main = CreateMain();
        Panel titleBar = new() { Dock = DockStyle.Top, Height = 40 };
        main.Controls.Add(titleBar);
        main.WindowChrome = new WindowChrome { CaptionHeight = 40, UseAeroCaptionButtons = true };
        Task task = Application.RunAsync(main);
        Pump();
        AssertIsSurface(main, s_screen);
        Assert.Null(main.NTActiveWindowChrome);
        Assert.NotNull(main.WindowChrome);
        Assert.Empty(NTFormChrome.GetButtons(main));

        // The title bar is client content: it does not move or restore the window, nothing closes it.
        HeadlessWindow window = WindowOf(main);
        Assert.Equal(PlatformHitTest.Client, window.Sink.HitTest(new Point(300, 20)));
        Assert.Equal(PlatformHitTest.Client, window.Sink.HitTest(new Point(1260, 10)));
        int clicks = 0;
        titleBar.MouseDown += (s, e) => clicks++;
        window.DoubleClick(300, 20);
        window.Click(1260, 10);
        Pump();
        Assert.Equal(3, clicks);
        AssertIsSurface(main, s_screen);
        Assert.False(main.IsDisposed);

        main.Close();
        Pump();
        Assert.True(task.IsCompleted);
    });

    [Fact]
    public void OtherForms_AndDialogs_StayWindows() => Run(() =>
    {
        Form main = CreateMain();
        Task task = Application.RunAsync(main);
        Pump();

        using Form tool = new() { Text = "Tool", StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(200, 150, 400, 300) };
        tool.Show(main);
        using Form dialog = new() { Text = "Dialog", StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(300, 200, 320, 200) };
        Pump();
        Assert.Equal(PlatformHitTest.Caption, WindowOf(tool).Sink.HitTest(new Point(200, 14)));
        Task<DialogResult> result = dialog.ShowDialogAsync(tool);
        Pump();
        foreach (Form form in new[] { tool, dialog })
        {
            Assert.False(form.NTIsSurface);
            Assert.False(WindowOf(form).IsApplicationSurface);
            Assert.True(form.ClientSize.Height < form.Height);
            Assert.Equal(FormWindowState.Normal, form.WindowState);
        }

        Assert.Equal(PlatformHitTest.Caption, WindowOf(dialog).Sink.HitTest(new Point(160, 14)));

        Assert.Equal(new Rectangle(200, 150, 400, 300), tool.Bounds);
        Assert.Equal(new Rectangle(300, 200, 320, 200), dialog.Bounds);

        // A dialog is closed by the user as everywhere.
        Assert.True(WindowOf(dialog).RequestClose());
        Pump();
        Assert.Equal(DialogResult.Cancel, result.Result);
        AssertIsSurface(main, s_screen);

        main.Close();
        Pump();
        Assert.True(task.IsCompleted);
    });

    [Fact]
    public void MainFormChanged_TheNewOneBecomesTheSurface_TheOldOneAWindowAgain() => Run(() =>
    {
        Form login = CreateMain();
        login.Text = "Login";
        ApplicationContext context = new(login);
        Task task = Application.RunAsync(context);
        Pump();
        AssertIsSurface(login, s_screen);

        Form main = new() { Text = "Main", FormBorderStyle = FormBorderStyle.FixedSingle, Size = new Size(500, 400) };
        context.MainForm = main;
        main.Show();
        Pump();
        AssertIsSurface(main, s_screen);

        // The former main form is a window again, with the bounds and the frame it had.
        Assert.False(login.NTIsSurface);
        Assert.False(WindowOf(login).IsApplicationSurface);
        Assert.Equal(new Rectangle(100, 80, 640, 480), login.Bounds);
        Assert.Equal(FormWindowState.Normal, login.WindowState);
        Assert.True(login.ClientSize.Height < login.Height);
        Assert.Equal(PlatformHitTest.Caption, WindowOf(login).Sink.HitTest(new Point(320, 14)));

        // It closes without ending the application; the new main form does.
        login.Close();
        Pump();
        Assert.False(task.IsCompleted);
        AssertIsSurface(main, s_screen);
        main.Close();
        Pump();
        Assert.True(task.IsCompletedSuccessfully);
    });

    [Fact]
    public void MaximizedFormBecomingAWindowAgain_IsMaximized() => Run(() =>
    {
        Form first = CreateMain();
        first.WindowState = FormWindowState.Maximized;
        ApplicationContext context = new(first);
        Task task = Application.RunAsync(context);
        Pump();
        AssertIsSurface(first, s_screen);

        Form second = new();
        context.MainForm = second;
        second.Show();
        Pump();
        Assert.Equal(FormWindowState.Maximized, first.WindowState);
        Assert.False(first.NTIsSurface);
        Assert.True(first.ClientSize.Height < first.Height);
        AssertIsSurface(second, s_screen);

        Application.Exit();
        Pump();
        Assert.True(task.IsCompleted);
    });

    [Fact]
    public void BlockingLoop_ApplicationRun_TheMainFormIsTheSurface() => Run(noBlocking: false, test: () =>
    {
        Form main = CreateMain();
        bool checkedInLoop = false;
        Exception? failure = null;
        Timer timer = new() { Interval = 20 };
        timer.Tick += (s, e) =>
        {
            timer.Dispose();
            try
            {
                AssertIsSurface(main, s_screen);
                Assert.Equal(FormWindowState.Maximized, main.WindowState);
                WindowOf(main).KeyPress(Keys.Alt | Keys.F4);
                Assert.False(main.IsDisposed);
                checkedInLoop = true;
            }
            catch (Exception ex)
            {
                failure = ex;
            }

            main.Close();
        };
        main.Shown += (s, e) => timer.Start();
        Application.Run(main);
        Assert.Null(failure);
        Assert.True(checkedInLoop);
        Assert.True(main.IsDisposed);
        Assert.Null(Application.NTSurfaceForm);
    });

    [Fact]
    public void WithoutTheSwitch_TheMainFormIsAWindow() => Run(() =>
    {
        Platform.MainFormIsSurface = false;
        Form main = CreateMain();
        Task task = Application.RunAsync(main);
        Pump();
        Assert.False(main.NTIsSurface);
        Assert.Equal(new Rectangle(100, 80, 640, 480), main.Bounds);
        Assert.Equal(FormWindowState.Normal, main.WindowState);
        Assert.True(WindowOf(main).RequestClose());
        Pump();
        Assert.True(task.IsCompleted);
    });

    [Fact]
    public void Painting_TheClientAreaCoversTheSurface() => Run(() =>
    {
        Form main = CreateMain();
        main.BackColor = Color.FromArgb(10, 120, 200);
        Task task = Application.RunAsync(main);
        Pump();
        Bitmap surface = Snapshot(main, "surface-form");
        foreach (Point p in new[] { new Point(0, 0), new Point(640, 0), new Point(1279, 0), new Point(640, 15), new Point(1265, 12), new Point(0, 799), new Point(1279, 799) })
        {
            Assert.Equal(Color.FromArgb(255, 10, 120, 200), surface.GetPixel(p.X, p.Y));
        }

        main.Close();
        Pump();
        Assert.True(task.IsCompleted);
    });
}
