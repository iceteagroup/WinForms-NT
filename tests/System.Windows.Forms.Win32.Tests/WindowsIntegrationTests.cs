// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.ExceptionServices;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Win32;
using System.Windows.Forms.Platform.Win32.Interop;

namespace System.Windows.Forms.Win32.Tests;

/// <summary>A test that only runs on Windows (real windows, OLE, the shell).</summary>
public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute()
    {
        if (!OperatingSystem.IsWindows())
        {
            Skip = "Needs Windows (runs on the windows-latest CI job).";
        }
    }
}

/// <summary>The <see cref="WindowsFactAttribute"/> of a theory.</summary>
public sealed class WindowsTheoryAttribute : TheoryAttribute
{
    public WindowsTheoryAttribute()
    {
        if (!OperatingSystem.IsWindows())
        {
            Skip = "Needs Windows (runs on the windows-latest CI job).";
        }
    }
}

/// <summary>
///  The backend on a real Windows desktop: each test runs on its own STA thread with its own
///  <see cref="Win32Platform"/>, like an application with <c>[STAThread]</c>.
/// </summary>
public class WindowsIntegrationTests
{
    private static void RunOnSta(Action<Win32Platform> test)
    {
        ExceptionDispatchInfo? failure = null;
        Thread thread = new(() =>
        {
            try
            {
                using Win32Platform platform = TestPlatforms.Create();
                test(platform);
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(60)), "The test thread did not finish.");
        failure?.Throw();
    }

    private static void Pump(Win32Platform platform, int milliseconds = 200)
    {
        long end = Environment.TickCount64 + milliseconds;
        while (Environment.TickCount64 < end)
        {
            platform.ProcessEvents(TimeSpan.FromMilliseconds(10));
        }
    }

    [WindowsFact]
    public void Platform_Starts_WithOleAndScreens()
    {
        RunOnSta(platform =>
        {
            Assert.Equal("Win32", platform.Name);
            Assert.True(platform.OleInitialized);
            Assert.NotNull(platform.DragSource);
            IReadOnlyList<PlatformScreen> screens = platform.GetScreens();
            Assert.NotEmpty(screens);
            Assert.True(screens[0].Primary);
            Assert.All(screens, s => Assert.True(s.WorkingArea.Width > 0 && s.Bounds.Contains(s.WorkingArea.Location)));
            Assert.True(platform.Metrics.DoubleClickTime > 0);
            _ = platform.GetCursorPosition();
            _ = platform.GetMouseButtons();
            Assert.Equal(Keys.None, platform.GetModifierKeys() & ~(Keys.Shift | Keys.Control | Keys.Alt));
        });
    }

    /// <summary>A default platform left by late code, then a test with a headless platform: the next test can start.</summary>
    [WindowsFact]
    public void Platform_StartsAfterALeftoverAndAHeadlessTest()
    {
        RunOnSta(platform =>
        {
            platform.Dispose();
            Assert.IsType<Win32Platform>(NTPlatform.Current);
            new MappingTests().WindowChrome_WmNcHitTestCodes();
            using Win32Platform next = TestPlatforms.Create();
            Assert.NotEqual(0, next.HelperWindow);
        });
    }

    [WindowsFact]
    public void Wakeup_FromAnotherThread_EndsTheWait()
    {
        RunOnSta(platform =>
        {
            _ = Task.Run(async () =>
            {
                await Task.Delay(200);
                platform.Wakeup();
            });
            long start = Environment.TickCount64;
            platform.ProcessEvents(TimeSpan.FromSeconds(20));
            Assert.InRange(Environment.TickCount64 - start, 0, 10_000);
        });
    }

    [WindowsFact]
    public void OpaqueWindow_PresentsTheSurface()
    {
        RunOnSta(platform =>
        {
            RecordingSink sink = new();
            using IPlatformWindow window = platform.CreateWindow(new PlatformWindowOptions { Bounds = new Rectangle(100, 100, 200, 150), Title = "opaque" }, sink);
            Assert.NotEqual(0, window.NativeHandle);
            using Bitmap surface = Fill(Scaled(window, 200, 150), Color.FromArgb(255, 10, 120, 200));
            window.Present(surface, new Rectangle(Point.Empty, surface.Size));
            window.Show(activate: true);
            Pump(platform);

            using Bitmap? content = platform.CaptureSurface(window);
            Assert.NotNull(content);
            Assert.Equal(Color.FromArgb(255, 10, 120, 200), content!.GetPixel(content.Width / 2, content.Height / 2));
            Assert.True(window.Visible);

            // (No assertion on the activation: a CI desktop may refuse SetForegroundWindow to a background process.)
        });
    }

    [WindowsFact]
    public void LayeredWindow_KeepsAlpha_AndHonorsTheDirtyRectangle()
    {
        RunOnSta(platform =>
        {
            RecordingSink sink = new();
            using IPlatformWindow window = platform.CreateWindow(new PlatformWindowOptions { Bounds = new Rectangle(120, 120, 100, 80), Transparent = true, Resizable = true }, sink);
            Size size = Scaled(window, 100, 80);
            using Bitmap surface = Fill(size, Color.FromArgb(128, 255, 0, 0));
            window.Present(surface, new Rectangle(Point.Empty, size));
            window.Show(activate: false);

            // Only the dirty rectangle is copied.
            using (Graphics g = Graphics.FromImage(surface))
            {
                g.Clear(Color.FromArgb(255, 0, 255, 0));
            }

            window.Present(surface, new Rectangle(0, 0, 10, 10));
            Pump(platform);
            using Bitmap? content = platform.CaptureSurface(window);
            Assert.Equal(Color.FromArgb(255, 0, 255, 0), content!.GetPixel(5, 5));
            Color half = content.GetPixel(50, 50);
            Assert.Equal(128, half.A);
            Assert.InRange(half.R, 253, 255);
        });
    }

    [WindowsFact]
    public void Bounds_RoundTrip_AndStateChangesAreReported()
    {
        RunOnSta(platform =>
        {
            RecordingSink sink = new();
            using IPlatformWindow window = platform.CreateWindow(new PlatformWindowOptions { Bounds = new Rectangle(50, 60, 300, 200), Transparent = true, Resizable = true }, sink);
            window.Show(activate: true);
            Pump(platform);
            window.Bounds = new Rectangle(70, 80, 320, 240);
            Pump(platform);
            Assert.Equal(new Rectangle(70, 80, 320, 240), window.Bounds);

            window.WindowState = FormWindowState.Maximized;
            Pump(platform);
            Assert.Equal(FormWindowState.Maximized, window.WindowState);
            Rectangle work = platform.GetScreens()[0].WorkingArea;
            Assert.True(window.Bounds.Width >= work.Width, $"{window.Bounds} vs {work}");

            window.WindowState = FormWindowState.Normal;
            Pump(platform);
            Assert.Equal(FormWindowState.Normal, window.WindowState);
        });
    }

    [WindowsFact]
    public void Clipboard_RoundTripsTextFilesImageAndHtml()
    {
        RunOnSta(platform =>
        {
            IPlatformClipboard clipboard = platform.Clipboard;
            byte[] png = ClipboardFormats.EncodePng(2, 2, [0, 0, 255, 255, 0, 255, 0, 255, 255, 0, 0, 255, 255, 255, 255, 128]);
            clipboard.SetContent(new PlatformDataContent { Text = "WinForms-NT 😀", Files = [@"C:\Windows\win.ini"], Png = png, Html = "Version:0.9\r\n<b>x</b>" });
            Assert.True(clipboard.IsOwnedByApplication);
            Assert.True(clipboard.ContainsText());
            Assert.Equal("WinForms-NT 😀", clipboard.GetText());
            Assert.Equal([@"C:\Windows\win.ini"], clipboard.GetFileDropList()!);
            Assert.Equal("Version:0.9\r\n<b>x</b>", clipboard.GetHtml());
            Assert.Equal(png, clipboard.GetImage());

            clipboard.SetText("second");
            Assert.Equal("second", clipboard.GetText());
            Assert.Null(clipboard.GetFileDropList());

            clipboard.Clear();
            Assert.False(clipboard.ContainsText());
        });
    }

    [WindowsFact]
    public void NotifyIcon_CanBeAddedUpdatedAndRemoved()
    {
        RunOnSta(platform =>
        {
            using Bitmap icon = Fill(new Size(16, 16), Color.OrangeRed);
            IPlatformNotifyIcon notifyIcon = platform.NotifyIcons!.Create(new PlatformNotifyIconState { Icon = icon, Text = "WinForms-NT test" }, new NullNotifyIconSink());
            notifyIcon.Update(new PlatformNotifyIconState { Icon = icon, Text = "updated", Menu = [new PlatformMenuItem { Id = 1, Text = "Item" }] });
            notifyIcon.Dispose();
        });
    }

    [WindowsFact]
    public void Form_ShownOnTheWin32Platform_IsPresented()
    {
        RunOnSta(platform =>
        {
            NTPlatform.Reset(platform);
            NTDispatcher.Reset();
            NTDispatcher.EnsureUIThread();
            try
            {
                using Form form = new() { Text = "Win32 form", BackColor = Color.FromArgb(255, 30, 160, 90), StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(200, 200, 400, 300) };
                form.Controls.Add(new Button { Text = "OK", Location = new Point(20, 20) });
                form.Show();
                for (int i = 0; i < 20; i++)
                {
                    NTDispatcher.RunOnce(TimeSpan.FromMilliseconds(10));
                }

                nint hwnd = form.GetNativeWindowHandle();
                Assert.NotEqual(0, hwnd);
                using Bitmap? content = platform.CaptureSurface(hwnd);
                Assert.NotNull(content);
                Color center = content!.GetPixel(content.Width / 2, content.Height * 3 / 4);
                Assert.Equal(Color.FromArgb(255, 30, 160, 90), center);

                // In the form's coordinates; the window shows the visible frame, the invisible margin is outside it.
                float scale = form.NTOwnWindow!.Window.Scale;
                Assert.Equal(form.Bounds.Size, DesktopScaling.ToLogicalSize(content.Size, scale));
                Padding margin = NTFormChrome.GetInvisibleMarginDevice(form, form.Size, scale, maximized: false);
                Assert.Equal(0, content.GetPixel(margin.Left - 1, content.Height / 2).A);
                Assert.Equal(255, content.GetPixel(margin.Left, content.Height / 2).A);
                Assert.Equal(0, content.GetPixel(content.Width / 2, content.Height - margin.Bottom).A);
                form.Close();
                NTDispatcher.RunOnce(TimeSpan.Zero);
            }
            finally
            {
                NTPlatform.Reset(null);
                NTDispatcher.Reset();
            }
        });
    }

    /// <summary>
    ///  A form or dialog is in front of an owner that is always on top (dotnet/winforms#6190), also after its own
    ///  TopMost property was set and reset.
    /// </summary>
    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void OwnedForm_OfATopMostOwner_IsAboveIt(bool modal)
    {
        RunOnSta(platform =>
        {
            NTPlatform.Reset(platform);
            NTDispatcher.Reset();
            NTDispatcher.EnsureUIThread();
            try
            {
                using Form owner = new() { TopMost = true, StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(100, 100, 400, 300) };
                owner.Show();
                using Form owned = new() { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(150, 150, 200, 150) };
                List<bool> above = [];
                owned.Shown += (_, _) =>
                {
                    above.Add(IsAbove(owned, owner));
                    owned.TopMost = true;
                    above.Add(IsAbove(owned, owner));
                    owned.TopMost = false;
                    above.Add(IsAbove(owned, owner));
                    owned.Close();
                };
                if (modal)
                {
                    owned.ShowDialog(owner);
                }
                else
                {
                    owned.Show(owner);
                    for (int i = 0; i < 100 && owned.Visible; i++)
                    {
                        NTDispatcher.RunOnce(TimeSpan.FromMilliseconds(10));
                    }
                }

                Assert.Equal([true, true, true], above);
                owner.Close();
                NTDispatcher.RunOnce(TimeSpan.Zero);
            }
            finally
            {
                NTPlatform.Reset(null);
                NTDispatcher.Reset();
            }
        });
    }

    private static bool IsAbove(Form first, Form second)
    {
        const uint GwHwndNext = 2;
        nint other = second.GetNativeWindowHandle();
        for (nint window = User32.GetWindow(first.GetNativeWindowHandle(), GwHwndNext); window != 0; window = User32.GetWindow(window, GwHwndNext))
        {
            if (window == other)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///  The HWND of a sizable form is its visible frame, not its bounds: what Windows reports as the window
    ///  (DWMWA_EXTENDED_FRAME_BOUNDS, the rectangle of Snipping Tool, Alt+PrtScn, window sharing, Snap and thumbnails)
    ///  had the invisible resize margin of the chrome around it, captured as padding of whatever was behind the window.
    ///  The margin answers the form's resize hit test (the resize border windows, found under the mouse), the mouse is in
    ///  form coordinates, and a maximized window keeps the form's bounds (Windows puts its border off screen).
    /// </summary>
    [WindowsFact]
    public void SizableForm_WindowIsTheVisibleFrame_AndItsMarginHitTestsAsItsBorder()
    {
        RunOnSta(platform =>
        {
            NTPlatform.Reset(platform);
            NTDispatcher.Reset();
            NTDispatcher.EnsureUIThread();
            try
            {
                Application.SetTheme("windows11-light");
                // Topmost: WindowFromPoint (below) finds the top window under the point, and Windows does not always bring a
                // window of a test to the front of the other applications' windows.
                using Form form = new() { Text = "Visible frame", StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(200, 200, 400, 300), TopMost = true };
                Point? down = null;
                Panel page = new() { Dock = DockStyle.Fill, BackColor = Color.White };
                page.MouseDown += (_, e) => down = e.Location;
                form.Controls.Add(page);
                form.Show();
                RunDispatcher(20);

                nint hwnd = form.GetNativeWindowHandle();
                Win32Window window = (Win32Window)form.NTOwnWindow!.Window;
                float scale = window.Scale;
                Padding margin = NTFormChrome.GetInvisibleMarginDevice(form, form.Size, scale, maximized: false);
                Assert.Equal(margin, window.Margin);
                Assert.True(margin.Left > 0 && margin.Right > 0 && margin.Bottom > 0 && margin.Top == 0, $"margin {margin}");

                Rectangle physical = platform.Screens.ToPhysical(form.Bounds);
                Rectangle frame = Rectangle.FromLTRB(physical.Left + margin.Left, physical.Top + margin.Top, physical.Right - margin.Right, physical.Bottom - margin.Bottom);
                Assert.Equal(frame, WindowRect(hwnd));
                Assert.Equal(frame, ExtendedFrameBounds(hwnd));

                // The resize border over the margin: the edges and the corner of the form's hit test.
                IReadOnlyList<nint> border = window.ResizeBorderHandles;
                Assert.Equal(3, border.Count);
                Rectangle[] parts = Win32ResizeBorder.Layout(frame, margin);
                for (int i = 0; i < 3; i++)
                {
                    Assert.True(User32.IsWindowVisible(border[i]) != 0, $"resize border {i} hidden");
                    Assert.Equal(parts[i], WindowRect(border[i]));

                    // Invisible (a constant alpha of 1) but found under the mouse.
                    Assert.Equal(border[i], User32.WindowFromPoint(new POINT(parts[i].Left + parts[i].Width / 2, parts[i].Top + parts[i].Height / 2)));
                }

                Assert.Equal(Win32Const.HTLEFT, HitTest(border[0], new Point(parts[0].Left + 2, parts[0].Top + parts[0].Height / 2)));
                Assert.Equal(Win32Const.HTRIGHT, HitTest(border[1], new Point(parts[1].Left + 2, parts[1].Top + parts[1].Height / 2)));
                Assert.Equal(Win32Const.HTBOTTOM, HitTest(border[2], new Point(parts[2].Left + parts[2].Width / 2, parts[2].Top + 2)));
                Assert.Equal(Win32Const.HTBOTTOMLEFT, HitTest(border[0], new Point(parts[0].Left + 2, parts[0].Bottom - 2)));

                // A press in the window's client area lands where the form has that pixel: the margin is left of it.
                Point client = new(100, 100);
                User32.SendMessage(hwnd, Win32Const.WM_LBUTTONDOWN, 1, Win32Mapping.MakeLParam(client.X, client.Y));
                User32.SendMessage(hwnd, Win32Const.WM_LBUTTONUP, 0, Win32Mapping.MakeLParam(client.X, client.Y));
                RunDispatcher(5);
                Point surfacePoint = DesktopScaling.ToLogicalPoint(client.X + margin.Left, client.Y + margin.Top, scale);
                Assert.Equal(page.PointToClient(new Point(form.Left + surfacePoint.X, form.Top + surfacePoint.Y)), down);

                // Maximized: the window has the form's bounds (its border off screen), the resize border is hidden.
                form.WindowState = FormWindowState.Maximized;
                RunDispatcher(40);
                Assert.Equal(FormWindowState.Maximized, form.WindowState);
                Assert.Equal(Padding.Empty, window.Margin);
                Assert.Equal(platform.Screens.ToPhysical(form.Bounds), WindowRect(hwnd));
                Assert.All(border, h => Assert.True(User32.IsWindowVisible(h) == 0, "a resize border window is visible maximized"));

                form.WindowState = FormWindowState.Normal;
                RunDispatcher(40);
                Assert.Equal(new Rectangle(200, 200, 400, 300), form.Bounds);
                Assert.Equal(frame, WindowRect(hwnd));
                Assert.All(window.ResizeBorderHandles, h => Assert.True(User32.IsWindowVisible(h) != 0, "a resize border window is hidden after the restore"));
                form.Close();
                NTDispatcher.RunOnce(TimeSpan.Zero);
            }
            finally
            {
                NTPlatform.Reset(null);
                NTDispatcher.Reset();
            }
        });
    }

    /// <summary>
    ///  A native ShowWindow on the window of a form (another process, dotnet/winforms issue 16323): Visible, VisibleChanged
    ///  and WindowState follow it, the form is painted, and WindowState can be set afterwards.
    /// </summary>
    [WindowsTheory]
    [InlineData(FormWindowState.Normal, Win32Const.SW_SHOW, FormWindowState.Normal)]
    [InlineData(FormWindowState.Normal, Win32Const.SW_SHOWNORMAL, FormWindowState.Normal)]
    [InlineData(FormWindowState.Normal, Win32Const.SW_RESTORE, FormWindowState.Normal)]
    [InlineData(FormWindowState.Maximized, Win32Const.SW_SHOW, FormWindowState.Maximized)]
    [InlineData(FormWindowState.Maximized, Win32Const.SW_SHOWNORMAL, FormWindowState.Normal)]
    [InlineData(FormWindowState.Maximized, Win32Const.SW_RESTORE, FormWindowState.Normal)]
    public void NativeShow_OfAHiddenForm_UpdatesTheForm(FormWindowState hidden, int command, FormWindowState expected)
    {
        RunWithForm(form =>
        {
            form.WindowState = hidden;
            RunDispatcher(20);
            form.Hide();
            RunDispatcher(20);
            Assert.False(form.Visible);

            nint hwnd = form.GetNativeWindowHandle();
            List<(bool Visible, FormWindowState State)> changes = [];
            int paints = 0;
            form.VisibleChanged += (_, _) => changes.Add((form.Visible, form.WindowState));
            form.Paint += (_, _) => paints++;

            User32.ShowWindow(hwnd, command);
            RunDispatcher(20);
            Assert.True(User32.IsWindowVisible(hwnd) != 0);
            Assert.True(form.Visible, "Visible is still false");
            Assert.Equal((true, expected), Assert.Single(changes));
            Assert.Equal(expected, form.WindowState);
            Assert.True(paints > 0, "the form was not painted");

            FormWindowState other = expected == FormWindowState.Normal ? FormWindowState.Maximized : FormWindowState.Normal;
            form.WindowState = other;
            RunDispatcher(20);
            Assert.Equal(other == FormWindowState.Maximized, User32.IsZoomed(hwnd) != 0);

            form.Hide();
            RunDispatcher(20);
            Assert.True(User32.IsWindowVisible(hwnd) == 0, "Hide does nothing after a native show");
            Assert.Equal(2, changes.Count);
        });
    }

    [WindowsFact]
    public void NativeHide_OfAVisibleForm_UpdatesTheForm()
    {
        RunWithForm(form =>
        {
            nint hwnd = form.GetNativeWindowHandle();
            List<bool> changes = [];
            form.VisibleChanged += (_, _) => changes.Add(form.Visible);

            User32.ShowWindow(hwnd, Win32Const.SW_HIDE);
            RunDispatcher(20);
            Assert.False(form.Visible, "Visible is still true");
            Assert.False(Assert.Single(changes));

            form.Show();
            RunDispatcher(20);
            Assert.True(User32.IsWindowVisible(hwnd) != 0, "Show does nothing after a native hide");
            Assert.Equal([false, true], changes);
        });
    }

    /// <summary>
    ///  A font change scales the controls of a maximized form, not the form or its window (dotnet/winforms#12481), also
    ///  when the form was already maximized when it was shown.
    /// </summary>
    [WindowsTheory]
    [InlineData(false, 14f)]
    [InlineData(true, 14f)]
    [InlineData(false, 7f)]
    public void Maximized_FontChange_KeepsTheSizeAndTheAnchors(bool shownMaximized, float fontSize)
    {
        RunWithForm(_ =>
        {
            using Form form = new() { ClientSize = new Size(500, 300), AutoScaleMode = AutoScaleMode.Font };
            form.AutoScaleDimensions = form.CurrentAutoScaleDimensions;
            Button button = new() { Bounds = new Rectangle(400, 250, 75, 23), Anchor = AnchorStyles.Right | AnchorStyles.Bottom };
            TextBox text = new() { Bounds = new Rectangle(20, 20, 460, 23), Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right };
            form.Controls.AddRange([button, text]);
            Size normal = form.Size;
            form.WindowState = shownMaximized ? FormWindowState.Maximized : FormWindowState.Normal;
            form.Show();
            RunDispatcher(20);
            form.WindowState = FormWindowState.Maximized;
            RunDispatcher(20);

            nint hwnd = form.GetNativeWindowHandle();
            Rectangle maximized = form.Bounds;
            Rectangle window = WindowRect(hwnd);
            Assert.Equal(normal, form.RestoreBounds.Size);
            float factor = fontSize / form.Font.Size;
            int width = button.Width;

            form.Font = new Font(form.Font.FontFamily, fontSize);
            RunDispatcher(20);

            Assert.Equal(maximized, form.Bounds);
            Assert.Equal(window, WindowRect(hwnd));
            Assert.True(User32.IsZoomed(hwnd) != 0);
            Assert.Equal(normal, form.RestoreBounds.Size);
            Assert.True(factor > 1 ? button.Width > width : button.Width < width, $"The button is {button.Width} wide, it was {width}");
            AssertAnchored();

            form.WindowState = FormWindowState.Normal;
            RunDispatcher(20);
            Assert.Equal(normal, form.Size);
            AssertAnchored();

            // The designed distances to the sides, scaled with the font.
            void AssertAnchored()
            {
                Assert.InRange(form.ClientSize.Width - button.Right, (int)(25 * factor * 0.8f), (int)(25 * factor * 1.25f));
                Assert.InRange(form.ClientSize.Height - button.Bottom, (int)(27 * factor * 0.8f), (int)(27 * factor * 1.25f));
                Assert.InRange(text.Left, (int)(20 * factor * 0.8f), (int)(20 * factor * 1.25f));
                Assert.InRange(form.ClientSize.Width - text.Right, (int)(20 * factor * 0.8f), (int)(20 * factor * 1.25f));
            }
        });
    }

    /// <summary>
    ///  RestoreBounds of a maximized or minimized form are its normal bounds, whether the application or the user changed
    ///  the state: they were the bounds of the maximized window.
    /// </summary>
    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void RestoreBounds_AreTheNormalBounds(bool byTheUser)
    {
        RunWithForm(form =>
        {
            Rectangle normal = form.Bounds;
            Assert.Equal(normal, form.RestoreBounds);
            nint hwnd = form.GetNativeWindowHandle();

            Set(FormWindowState.Maximized, Win32Const.SW_SHOWMAXIMIZED);
            Assert.NotEqual(normal, form.Bounds);
            Assert.Equal(normal, form.RestoreBounds);
            Set(FormWindowState.Normal, Win32Const.SW_SHOWNORMAL);
            Assert.Equal(normal, form.RestoreBounds);
            Set(FormWindowState.Minimized, Win32Const.SW_MINIMIZE);
            Assert.Equal(normal, form.RestoreBounds);
            Set(FormWindowState.Normal, Win32Const.SW_SHOWNORMAL);
            Assert.Equal(normal, form.Bounds);
            Assert.Equal(normal, form.RestoreBounds);

            form.Bounds = new Rectangle(150, 130, 420, 310);
            RunDispatcher(20);
            Assert.Equal(form.Bounds, form.RestoreBounds);

            void Set(FormWindowState state, int command)
            {
                if (byTheUser)
                {
                    User32.ShowWindow(hwnd, command);
                }
                else
                {
                    form.WindowState = state;
                }

                RunDispatcher(20);
                Assert.Equal(state, form.WindowState);
            }
        });
    }

    /// <summary>Windows hides an owned window while its owner is minimized: the owned form (a modal dialog) stays Visible.</summary>
    [WindowsFact]
    public void OwnerMinimized_OwnedFormStaysVisible()
    {
        RunWithForm(form =>
        {
            using Form owned = new() { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(250, 250, 200, 150) };
            owned.Show(form);
            RunDispatcher(20);
            int changes = 0;
            owned.VisibleChanged += (_, _) => changes++;

            nint hwnd = form.GetNativeWindowHandle();
            User32.ShowWindow(hwnd, Win32Const.SW_MINIMIZE);
            RunDispatcher(20);
            Assert.Equal(FormWindowState.Minimized, form.WindowState);
            Assert.True(User32.IsWindowVisible(owned.GetNativeWindowHandle()) == 0, "Windows did not hide the owned window");
            Assert.True(owned.Visible);

            User32.ShowWindow(hwnd, Win32Const.SW_RESTORE);
            RunDispatcher(20);
            Assert.True(User32.IsWindowVisible(owned.GetNativeWindowHandle()) != 0);
            Assert.True(owned.Visible);
            Assert.Equal(0, changes);
        });
    }

    private static void RunWithForm(Action<Form> test)
    {
        RunOnSta(platform =>
        {
            NTPlatform.Reset(platform);
            NTDispatcher.Reset();
            NTDispatcher.EnsureUIThread();
            try
            {
                using Form form = new() { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(200, 200, 400, 300) };
                form.Show();
                RunDispatcher(20);
                test(form);
                form.Close();
                NTDispatcher.RunOnce(TimeSpan.Zero);
            }
            finally
            {
                NTPlatform.Reset(null);
                NTDispatcher.Reset();
            }
        });
    }

    private static void RunDispatcher(int rounds)
    {
        for (int i = 0; i < rounds; i++)
        {
            NTDispatcher.RunOnce(TimeSpan.FromMilliseconds(10));
        }
    }

    private static unsafe Rectangle WindowRect(nint hwnd)
    {
        RECT rect;
        Assert.True(User32.GetWindowRect(hwnd, &rect) != 0);
        return rect.ToRectangle();
    }

    private static unsafe Rectangle ExtendedFrameBounds(nint hwnd)
    {
        RECT rect;
        Assert.True(DwmGetWindowAttribute(hwnd, 9 /* DWMWA_EXTENDED_FRAME_BOUNDS */, &rect, (uint)sizeof(RECT)) >= 0);
        return rect.ToRectangle();
    }

    private static int HitTest(nint hwnd, Point screen) => (int)User32.SendMessage(hwnd, Win32Const.WM_NCHITTEST, 0, Win32Mapping.MakeLParam(screen.X, screen.Y));

    [Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern unsafe int DwmGetWindowAttribute(nint hwnd, uint attribute, void* value, uint size);

    private static Size Scaled(IPlatformWindow window, int width, int height)
        => DesktopScaling.ToNativeSize(new Size(width, height), window.Scale);

    private static Bitmap Fill(Size size, Color color)
    {
        Bitmap bitmap = new(size.Width, size.Height, Drawing.Imaging.PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(bitmap);
        g.Clear(color);
        return bitmap;
    }

    private sealed class NullNotifyIconSink : IPlatformNotifyIconSink
    {
        public void OnClick(MouseButtons button)
        {
        }

        public void OnMenuItemClicked(int id)
        {
        }
    }

    private sealed class RecordingSink : IPlatformWindowSink
    {
        public List<string> Events { get; } = [];

        public void OnMouseMove(Point location) => Events.Add($"move {location}");

        public void OnMouseDown(Point location, MouseButtons button, int clicks) => Events.Add($"down {button} {clicks}");

        public void OnMouseUp(Point location, MouseButtons button) => Events.Add($"up {button}");

        public void OnMouseWheel(Point location, int deltaX, int deltaY) => Events.Add($"wheel {deltaX} {deltaY}");

        public void OnMouseLeave() => Events.Add("leave");

        public void OnKeyDown(Keys keyData, bool repeat) => Events.Add($"keydown {keyData}");

        public void OnKeyUp(Keys keyData) => Events.Add($"keyup {keyData}");

        public void OnTextInput(string text) => Events.Add($"text {text}");

        public void OnTextComposition(string text, int cursor, int selectionLength) => Events.Add($"composition {text}");

        public void OnBoundsChanged(Rectangle bounds) => Events.Add($"bounds {bounds}");

        public void OnWindowStateChanged(FormWindowState state) => Events.Add($"state {state}");

        public void OnActivated(bool active) => Events.Add($"activated {active}");

        public bool OnCloseRequested()
        {
            Events.Add("close");
            return true;
        }

        public void OnExposed() => Events.Add("exposed");

        public void OnScaleChanged(float scale) => Events.Add($"scale {scale}");

        public PlatformHitTest HitTest(Point location) => PlatformHitTest.Client;

        public void OnFilesDropped(Point location, string[] files) => Events.Add($"files {files.Length}");
    }
}
