// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

extern alias WaylandBackend;

using System.Diagnostics;
using System.Windows.Forms.Platform;
using WaylandBackend::System.Windows.Forms.Platform.Wayland;
using Session = WaylandBackend::System.Windows.Forms.Platform.Linux.Session;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The services of the Wayland backend beyond windows and input: drag and drop through the data device (pure parts,
///  and a drag between two connections with a compositor), the StatusNotifierItem tray on a private D-Bus session bus,
///  window icons, the system bell and web views.
/// </summary>
public partial class WaylandBackendTests
{
    // ---------------------------------------------------------------------------------------------------------
    // Drag and drop
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void DragDrop_ActionsAndAnnouncedFormats()
    {
        Assert.Equal(WaylandDragDrop.ActionCopy | WaylandDragDrop.ActionMove, WaylandDragDrop.ToActions(DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link));
        Assert.Equal(0u, WaylandDragDrop.ToActions(DragDropEffects.Link));
        Assert.Equal(DragDropEffects.Move, WaylandDragDrop.ToEffects(WaylandDragDrop.ActionMove));
        Assert.Equal(DragDropEffects.Copy | DragDropEffects.Move, WaylandDragDrop.ToEffects(WaylandDragDrop.ActionAsk));

        // A drag of another application announces its formats; the values come with the drop.
        PlatformDataContent content = WaylandDragDrop.Announced(["text/uri-list", "text/plain;charset=utf-8", "image/png", "text/html"]);
        Assert.True(content.IsPending);
        Assert.Equal(string.Empty, content.Text);
        Assert.NotNull(content.Files);
        Assert.NotNull(content.Png);
        Assert.Equal(string.Empty, content.Html);
        Assert.Null(content.Rtf);
        Assert.True(WaylandDragDrop.Announced([]).IsEmpty);
    }

    [WaylandFact(NeedsVirtualInput = true)]
    public void Compositor_DragsTextToAnotherClient()
    {
        using WaylandTestClient input = new(WaylandFactAttribute.Display);
        input.CreatePointer();

        // The target: another connection, on a thread of its own (it reads the drop from a pipe the source writes).
        RecordingSink targetSink = new() { DropEffect = DragDropEffects.Copy };
        using ManualResetEventSlim targetReady = new();
        bool stop = false;
        Exception? targetFailure = null;
        Thread targetThread = new(() =>
        {
            try
            {
                using WaylandPlatform target = new(WaylandFactAttribute.Display);
                using IPlatformWindow window = target.CreateWindow(new PlatformWindowOptions { Bounds = new Rectangle(0, 0, 800, 600), Title = "Drop here" }, targetSink);
                window.Show(activate: true);
                PresentSolid(target, window, targetSink, Color.LightBlue);
                targetReady.Set();
                while (!Volatile.Read(ref stop))
                {
                    target.ProcessEvents(TimeSpan.FromMilliseconds(5));
                }
            }
            catch (Exception e)
            {
                targetFailure = e;
                targetReady.Set();
            }
        });

        // The target first, a large window; then the source, a small one in front of its middle (floating windows are
        // centered), so that the press on the source leaves the target visible around it.
        targetThread.Start();
        targetReady.Wait(TimeSpan.FromSeconds(10));
        Assert.Null(targetFailure);
        using WaylandPlatform source = new(WaylandFactAttribute.Display);
        RecordingSink sourceSink = new();
        using IPlatformWindow sourceWindow = source.CreateWindow(new PlatformWindowOptions { Bounds = new Rectangle(0, 0, 300, 200), Title = "Drag from here" }, sourceSink);
        sourceWindow.Show(activate: true);
        PresentSolid(source, sourceWindow, sourceSink, Color.White);
        Pump(source, () => source.Seat?.Pointer is not null);
        try
        {
            // Press on the source, in the middle of the screen.
            Size output = input.OutputSize;
            int pressX = output.Width / 2;
            int pressY = output.Height / 2;
            input.MovePointer(pressX, pressY, output);
            Pump(source, () => source.Seat?.PointerWindow == sourceWindow);
            Assert.Same(sourceWindow, source.Seat?.PointerWindow);
            input.Press(0x110);
            Pump(source, () => source.GetMouseButtons() == MouseButtons.Left);

            // The pointer goes to the target and is released there while the source's drag loop runs.
            int iconPixels = -1;
            Thread mover = new(() =>
            {
                long deadline = Environment.TickCount64 + 5000;
                while (source.DragDrop?.IsDragging != true && Environment.TickCount64 < deadline)
                {
                    Thread.Sleep(10);
                }

                // To the left, out of the source, over the target around it.
                for (int step = 1; step <= 6; step++)
                {
                    input.MovePointer(pressX - (step * 50), pressY, output);
                    Thread.Sleep(30);
                }

                deadline = Environment.TickCount64 + 5000;
                while (!targetSink.Events.Any(e => e.StartsWith("DragOver", StringComparison.Ordinal)) && Environment.TickCount64 < deadline)
                {
                    Thread.Sleep(10);
                }

                input.MovePointer(pressX - 320, pressY + 10, output);
                Thread.Sleep(100);

                // The drag's image follows the pointer: a green rectangle, translucent over the target.
                using (Bitmap? screen = input.CaptureScreen())
                {
                    iconPixels = screen is null ? -1 : CountPixelsWhere(screen, c => c.G > 220 && c.R < 90 && c.B < 100);
                }

                input.Release(0x110);
            });
            mover.Start();
            WaylandDragDrop.IconSource = (Size max, out Point offset) =>
            {
                offset = new Point(5, 5);
                Bitmap image = new(40, 30);
                using Graphics g = Graphics.FromImage(image);
                g.Clear(Color.FromArgb(255, 0, 255, 0));
                return image;
            };
            DragDropEffects effect;
            try
            {
                effect = source.DragDrop!.DoDragDrop(new PlatformDataContent { Text = "dragged on Wayland" }, DragDropEffects.Copy | DragDropEffects.Move, null);
            }
            finally
            {
                WaylandDragDrop.IconSource = NTDragDrop.CreatePlatformDragImage;
            }

            mover.Join();
            Assert.True(iconPixels >= 0 || !input.CanCaptureScreen, "the screen could not be read during the drag");
            if (iconPixels >= 0)
            {
                Assert.InRange(iconPixels, 40 * 30 * 8 / 10, 40 * 30);
            }

            Assert.Equal(DragDropEffects.Copy, effect);
            long until = Environment.TickCount64 + 3000;
            while (!targetSink.Events.Any(e => e.StartsWith("Drop ", StringComparison.Ordinal)) && Environment.TickCount64 < until)
            {
                source.ProcessEvents(TimeSpan.FromMilliseconds(10));
            }

            Assert.Contains("DragOver pending Copy, Move", targetSink.Events);
            Assert.Contains("Drop dragged on Wayland Copy", targetSink.Events);
            Assert.Equal(MouseButtons.None, source.GetMouseButtons());
        }
        finally
        {
            Volatile.Write(ref stop, true);
            targetThread.Join();
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Tray
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>What the tray of a backend gives its icons: here, a loop the test runs.</summary>
    private sealed class TrayHost : Session.ISniTrayHost
    {
        private readonly List<(int Fd, Func<bool> HasPending, Action Dispatch)> _sources = [];
        private readonly Queue<Action> _deferred = new();

        public string ApplicationName => "WaylandTrayTest";

        public void AddPollSource(int fd, Func<bool> hasPending, Action dispatch) => _sources.Add((fd, hasPending, dispatch));

        public void RemovePollSource(int fd) => _sources.RemoveAll(s => s.Fd == fd);

        public void Defer(Action action)
        {
            lock (_deferred)
            {
                _deferred.Enqueue(action);
            }
        }

        public void Log(string message)
        {
        }

        public void Removed(IDisposable icon)
        {
        }

        internal void Pump(Func<bool> until, int milliseconds = 3000)
        {
            long deadline = Environment.TickCount64 + milliseconds;
            while (!until() && Environment.TickCount64 < deadline)
            {
                foreach ((_, Func<bool> hasPending, Action dispatch) in _sources.ToArray())
                {
                    if (hasPending())
                    {
                        dispatch();
                    }
                }

                lock (_deferred)
                {
                    while (_deferred.TryDequeue(out Action? action))
                    {
                        action();
                    }
                }

                Thread.Sleep(5);
            }
        }
    }

    private sealed class TraySink : IPlatformNotifyIconSink
    {
        internal List<string> Events { get; } = [];

        public void OnClick(MouseButtons button) => Events.Add($"Click {button}");

        public void OnMenuItemClicked(int id) => Events.Add($"Menu {id}");
    }

    [SkippableFact]
    public void Tray_StatusNotifierItem_OnAPrivateSessionBus()
    {
        using PrivateSession? bus = PrivateSession.Start();
        if (bus is null)
        {
            throw new SkipException("No private session bus: dbus-daemon is not installed.");
        }

        Session.DBusSession.AddressOverride = bus.Address;
        try
        {
            // A StatusNotifierWatcher stub, the panel's side: it records the items that register.
            using Session.DBusSession watcher = Session.DBusSession.Open()!;
            Assert.True(watcher.RequestName("org.kde.StatusNotifierWatcher"));
            List<string> registered = [];
            watcher.RegisterObject("/StatusNotifierWatcher", call =>
            {
                if (call.Member == "RegisterStatusNotifierItem")
                {
                    call.ReadArguments(r => registered.Add(r.String() ?? string.Empty));
                    watcher.Reply(call.Message, null);
                    return true;
                }

                return false;
            });

            TrayHost host = new();
            host.AddPollSource(watcher.Fd, () => watcher.HasPending, watcher.Dispatch);
            TraySink sink = new();
            using Bitmap icon = new(16, 16);
            PlatformNotifyIconState state = new()
            {
                Icon = icon,
                Text = "Wayland tray",
                Menu = [new PlatformMenuItem { Id = 42, Text = "&Open" }],
            };
            using Session.SniTrayIcon item = Session.SniTrayIcon.TryCreate(host, 1, state, sink)!;
            Assert.NotNull(item);
            string name = $"org.kde.StatusNotifierItem-{Environment.ProcessId}-1";
            host.Pump(() => registered.Count > 0);
            Assert.Equal([name], registered);

            // The panel reads the item and clicks it (calls from another thread: the item answers on the "UI thread").
            string? title = null;
            Task panel = Task.Run(() =>
            {
                using (Session.DBusReply? reply = watcher.Call(name, "/StatusNotifierItem", "org.freedesktop.DBus.Properties", "Get", w => w.String("org.kde.StatusNotifierItem").String("Title"), 3000))
                {
                    reply?.Read(r => r.Recurse(v => title = v.String()));
                }

                watcher.Call(name, "/StatusNotifierItem", "org.kde.StatusNotifierItem", "Activate", w => w.Int32(0).Int32(0), 3000)?.Dispose();
                watcher.Call(name, "/StatusNotifierItem", "org.kde.StatusNotifierItem", "ContextMenu", w => w.Int32(0).Int32(0), 3000)?.Dispose();
                watcher.Call(name, "/MenuBar", "com.canonical.dbusmenu", "Event", w => w.Int32(1).String("clicked").Variant("i", v => v.Int32(0)).UInt32(0), 3000)?.Dispose();
            });
            host.Pump(() => panel.IsCompleted && sink.Events.Count >= 3, 10000);
            panel.Wait();
            Assert.Equal("Wayland tray", title);
            Assert.Equal(["Click Left", "Click Right", "Menu 42"], sink.Events);
        }
        finally
        {
            Session.DBusSession.AddressOverride = null;
        }
    }

    [WaylandFact]
    public void Compositor_TrayIconsBellIconsAndWebViews()
    {
        using PrivateSession? bus = PrivateSession.Start();
        Session.DBusSession.AddressOverride = bus?.Address ?? "unix:path=/nonexistent/winforms-nt-bus";
        try
        {
            using WaylandPlatform platform = new(WaylandFactAttribute.Display);

            // Without a StatusNotifierWatcher the icon is inert (Wayland has no XEmbed tray).
            Assert.NotNull(platform.NotifyIcons);
            Assert.True(platform.NotifyIcons!.SupportsClicks);
            using (IPlatformNotifyIcon icon = platform.NotifyIcons.Create(new PlatformNotifyIconState { Text = "Inert" }, new TraySink()))
            {
                Assert.Equal(0, ((WaylandTray)platform.NotifyIcons).Count);
            }

            // A window icon (xdg-toplevel-icon where the compositor has it), the bell (xdg-system-bell where it has
            // it), and the web view (WebKitGTK where it is installed) never fail.
            RecordingSink sink = new();
            using IPlatformWindow window = platform.CreateWindow(new PlatformWindowOptions { Bounds = new Rectangle(0, 0, 200, 100), Title = "Icon" }, sink);
            using Bitmap image = new(24, 24);
            window.SetIcon(image);
            window.Show(activate: true);
            PresentSolid(platform, window, sink, Color.White);
            window.SetIcon(null);
            platform.Beep();
            using IPlatformWebView? view = platform.CreateWebView(window);
            Pump(platform, () => false, 100);
            Assert.True(((WaylandWindow)window).IsConfigured);
        }
        finally
        {
            Session.DBusSession.AddressOverride = null;
        }
    }

    private static unsafe int CountPixelsWhere(Bitmap bitmap, Func<Color, bool> predicate)
    {
        int count = 0;
        System.Drawing.Imaging.BitmapData data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < bitmap.Height; y++)
            {
                uint* row = (uint*)((byte*)data.Scan0 + ((long)y * data.Stride));
                for (int x = 0; x < bitmap.Width; x++)
                {
                    if (predicate(Color.FromArgb((int)row[x])))
                    {
                        count++;
                    }
                }
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        return count;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Primary selection and screen capture
    // ---------------------------------------------------------------------------------------------------------

    [WaylandFact(NeedsVirtualInput = true)]
    public void Compositor_PrimarySelectionGoesBothWays()
    {
        using WaylandPlatform first = new(WaylandFactAttribute.Display);
        using WaylandPlatform second = new(WaylandFactAttribute.Display);
        IPlatformPrimarySelection firstPrimary = first;
        IPlatformPrimarySelection secondPrimary = second;
        if (!firstPrimary.HasPrimarySelection)
        {
            // The compositor has no zwp_primary_selection_device_manager_v1.
            Assert.Null(firstPrimary.GetPrimarySelectionText());
            return;
        }

        using WaylandTestClient input = new(WaylandFactAttribute.Display);
        input.CreatePointer();
        RecordingSink firstSink = new();
        RecordingSink secondSink = new();
        using IPlatformWindow a = first.CreateWindow(new PlatformWindowOptions { Bounds = new Rectangle(0, 0, 300, 200), Title = "Select" }, firstSink);
        a.WindowState = FormWindowState.Maximized;
        a.Show(activate: true);
        PresentSolid(first, a, firstSink, Color.White);
        Pump(first, () => first.Seat?.Pointer is not null);
        input.MovePointer(40, 40, input.OutputSize);
        input.Click(0x110);
        Pump(first, () => firstSink.Has("Up 40,40 Left"));

        // The first application selects text; the second one reads it (a pipe the first writes into on its UI thread).
        firstPrimary.SetPrimarySelectionText("selected on Wayland");
        Pump(first, () => false, 200);
        Assert.Equal("selected on Wayland", firstPrimary.GetPrimarySelectionText());
        using IPlatformWindow b = second.CreateWindow(new PlatformWindowOptions { Bounds = new Rectangle(0, 0, 300, 200), Title = "Paste" }, secondSink);
        b.WindowState = FormWindowState.Maximized;
        b.Show(activate: true);
        PresentSolid(second, b, secondSink, Color.White);
        PumpBoth(first, second, () => secondSink.Has("Activated True"));
        string? read = null;
        long deadline = Environment.TickCount64 + 5000;
        while (read is null && Environment.TickCount64 < deadline)
        {
            Thread reader = new(() => read = secondPrimary.GetPrimarySelectionText());
            reader.Start();
            while (reader.IsAlive)
            {
                first.ProcessEvents(TimeSpan.FromMilliseconds(10));
            }

            PumpBoth(first, second, () => false, 50);
        }

        Assert.Equal("selected on Wayland", read);

        // And back: the second selects (after a click for its serial), the first reads and no longer owns it.
        input.Click(0x110);
        Pump(second, () => secondSink.Has("Up 40,40 Left"));
        secondPrimary.SetPrimarySelectionText("selected again");
        PumpBoth(first, second, () => false, 300);

        // Clients get the selection with the keyboard focus: the second window goes, the first gets the focus back.
        b.Hide();
        PumpBoth(first, second, () => firstSink.Events.Count(e => e == "Activated True") >= 2);
        read = null;
        Thread back = new(() => read = firstPrimary.GetPrimarySelectionText());
        back.Start();
        while (back.IsAlive)
        {
            second.ProcessEvents(TimeSpan.FromMilliseconds(10));
        }

        Assert.Equal("selected again", read);
    }

    [WaylandFact]
    public void Compositor_CapturesTheScreen()
    {
        using WaylandPlatform platform = new(WaylandFactAttribute.Display);
        RecordingSink sink = new();
        using IPlatformWindow window = platform.CreateWindow(new PlatformWindowOptions { Bounds = new Rectangle(0, 0, 200, 120), Title = "Captured" }, sink);
        window.Show(activate: true);
        PresentSolid(platform, window, sink, Color.FromArgb(255, 210, 20, 140));
        Pump(platform, () => false, 200);
        using Bitmap? screen = ((IPlatformScreenCapture)platform).CaptureScreen(window.Bounds);
        if (platform.ScreencopyManager is null && platform.ImageCopyCaptureManager is null)
        {
            // Weston: neither protocol (weston_capture_v1 is for its own tools), and no portal in the tests.
            Assert.Null(screen);
            return;
        }

        Assert.NotNull(screen);
        Assert.Equal(platform.Outputs.First().ModePixels, screen.Size);
        Assert.True(CountPixelsWhere(screen, c => c.R == 210 && c.G == 20 && c.B == 140) >= 200 * 120 * 9 / 10);
        Assert.NotNull(platform.ScreenCapture.LastMethod);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Tablets
    // ---------------------------------------------------------------------------------------------------------

    private sealed class PointerLog : IWaylandTouchWindow
    {
        private readonly RecordingSink _sink = new();

        internal List<string> Calls { get; } = [];

        public IPlatformWindowSink Sink => _sink;

        public bool IsClosed => false;

        public bool Visible => true;

        public void OnPointerEnter(PointF position) => Calls.Add($"Enter {position.X},{position.Y}");

        public void OnPointerMotion(PointF position) => Calls.Add($"Move {position.X},{position.Y}");

        public void OnPointerButton(PointF position, MouseButtons button, bool down, int clicks) => Calls.Add($"{(down ? "Down" : "Up")} {button} {clicks}");

        public void OnPointerLeave() => Calls.Add("Leave");
    }

    [Fact]
    public void Tablet_ToolsDriveTheMouse()
    {
        Assert.Equal(MouseButtons.Middle, WaylandTabletTool.Button(WaylandTabletTool.BtnStylus));
        Assert.Equal(MouseButtons.Right, WaylandTabletTool.Button(WaylandTabletTool.BtnStylus2));
        Assert.Equal(MouseButtons.None, WaylandTabletTool.Button(0x110));

        PointerLog window = new();
        MouseButtons buttons = MouseButtons.None;
        uint serial = 0;
        WaylandTabletTool tool = new(() => new PlatformMetrics(), b => buttons = b, s => serial = s);
        tool.ProximityIn(window, 7);
        tool.Motion(10, 20);
        tool.Down(8, 1000);
        Assert.Equal(MouseButtons.Left, buttons);
        Assert.Equal(8u, serial);
        tool.Motion(12.5, 21);
        tool.Up();
        tool.Down(9, 1100);
        tool.Up();
        tool.Button(10, WaylandTabletTool.BtnStylus2, pressed: true, 2000);
        Assert.Equal(MouseButtons.Right, buttons);

        // Lifted away with the barrel button held: released, then the pointer leaves.
        tool.ProximityOut();
        Assert.Equal(MouseButtons.None, buttons);
        Assert.Null(tool.Window);
        Assert.Equal(
            ["Enter 0,0", "Move 10,20", "Down Left 1", "Move 12.5,21", "Up Left 1", "Down Left 2", "Up Left 1", "Down Right 1", "Up Right 1", "Leave"],
            window.Calls);
    }

    [Fact]
    public void Icons_AreSquareAtTheCompositorsSizes()
    {
        Assert.Equal([32, 48], WaylandWindow.IconSizes([], new Size(48, 48)));
        Assert.Equal([16, 24, 32], WaylandWindow.IconSizes([16, 32], new Size(24, 20)));
        Assert.Equal([64], WaylandWindow.IconSizes([64], new Size(2048, 2048)));
    }
}
