// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

extern alias WaylandBackend;

using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms.Platform;
using WaylandBackend::System.Windows.Forms.Platform.Wayland;
using WaylandBackend::System.Windows.Forms.Platform.Wayland.Native;
using WaylandInput = WaylandBackend::System.Windows.Forms.Platform.X11.X11Input;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The native Wayland backend (System.Windows.Forms.Wayland): its pure parts on every OS (selection fallback, the
///  protocol descriptions, keys, scales, popups, cursors, the portal's color scheme), libxkbcommon keymaps where the
///  library is installed, and, with a compositor named by WINFORMS_NT_TEST_WAYLAND_DISPLAY (sway headless in
///  docs/ARCHITECTURE.md, "Wayland backend"), windows, presents read back from the screen, popups, input through the
///  virtual pointer and keyboard of wlroots, and the clipboard between two connections. Skipped without one.
/// </summary>
public partial class WaylandBackendTests
{
    // ---------------------------------------------------------------------------------------------------------
    // Discovery and fallback
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Assembly_DeclaresTheBackend()
    {
        WinFormsPlatformAttribute? attribute = typeof(WaylandPlatform).Assembly.GetCustomAttribute<WinFormsPlatformAttribute>();
        Assert.NotNull(attribute);
        Assert.Equal(typeof(WaylandPlatform), attribute.PlatformType);
        Assert.Equal(typeof(WaylandPlatform), NTPlatformSelection.FindBackendType("Wayland"));
        Assert.NotNull(typeof(WaylandPlatform).GetConstructor(Type.EmptyTypes));
    }

    [Fact]
    public void Constructor_WithoutADisplay_IsNotSupported()
    {
        PlatformNotSupportedException e = Assert.Throws<PlatformNotSupportedException>(() => new WaylandPlatform(null));

        // Elsewhere than Linux and FreeBSD the constructor says so first.
        Assert.Contains(OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD() ? "WAYLAND_DISPLAY" : "64-bit Linux and FreeBSD", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Constructor_WithAnUnreachableCompositor_IsNotSupported()
    {
        if (!OperatingSystem.IsLinux() || !NativeLibrary.TryLoad("libwayland-client.so.0", out _) || !NativeLibrary.TryLoad("libxkbcommon.so.0", out _))
        {
            // Elsewhere the constructor says so before connecting.
            Assert.Throws<PlatformNotSupportedException>(() => new WaylandPlatform("wayland-test"));
            return;
        }

        PlatformNotSupportedException e = Assert.Throws<PlatformNotSupportedException>(() => new WaylandPlatform("/nonexistent/wayland-winforms-nt-test"));
        Assert.Contains("cannot connect", e.Message, StringComparison.Ordinal);
    }

    /// <summary>A Wayland backend whose compositor cannot be reached (the constructor of the real one throws).</summary>
    public sealed class UnreachableWayland : PlatformSelectionTests.FakeBackend
    {
        public UnreachableWayland()
        {
            using WaylandPlatform platform = new("/nonexistent/wayland-winforms-nt-test");
        }
    }

    [Fact]
    public void Selection_FallsBackToX11_WhenTheCompositorCannotBeReached()
    {
        NTPlatformSelection selection = new()
        {
            Os = NTPlatformSelection.OperatingSystemKind.Linux,
            GetSwitch = _ => null,
            GetVariable = name => name switch
            {
                "WAYLAND_DISPLAY" => "wayland-winforms-nt-test",
                "DISPLAY" => ":0",
                _ => null,
            },
            FindBackend = name => name switch
            {
                "Wayland" => typeof(UnreachableWayland),
                "X11" => typeof(PlatformSelectionTests.FakeX11),
                _ => null,
            },
        };

        Assert.Equal(["Wayland", "X11", "Sdl"], selection.DefaultCandidates());
        using IPlatform platform = selection.Create();
        Assert.IsType<PlatformSelectionTests.FakeX11>(platform);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Protocols
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public unsafe void Protocols_DescribeEveryMessage()
    {
        foreach ((string name, int version, string[] requests, string[] events) in WlProtocols.Extensions)
        {
            foreach (string message in requests.Concat(events))
            {
                string[] parts = message.Split(':');
                Assert.Equal(3, parts.Length);
                Assert.Matches("^[a-z_0-9]+$", parts[0]);
                Assert.Matches("^[0-9]?(\\??[iufsonah])*$", parts[1]);

                // One interface name for each object and new_id argument (empty for an untyped one).
                int typed = parts[1].Count(c => c is 'o' or 'n');
                int names = parts[2].Length == 0 ? 0 : parts[2].Split(',').Length;
                Assert.True(names <= typed, $"{name}.{parts[0]}: {names} types for {typed} objects");
            }

            Assert.True(version >= 1);
        }

        if (OperatingSystem.IsLinux() && NativeLibrary.TryLoad("libwayland-client.so.0", out _))
        {
            WlInterface* popup = WlProtocols.Get("xdg_surface");
            Assert.Equal("xdg_surface", Marshal.PtrToStringUTF8((IntPtr)popup->Name));
            Assert.Equal(5, popup->MethodCount);
            Assert.Equal("get_popup", Marshal.PtrToStringUTF8((IntPtr)popup->Methods[2].Name));
            Assert.True(popup->Methods[2].Types[1] == popup);
            Assert.Equal("wl_surface", Marshal.PtrToStringUTF8((IntPtr)WlProtocols.Get("xdg_wm_base")->Methods[2].Types[1]->Name));
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Keys
    // ---------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(0x61u, 0x61u, 30u, Keys.A)]           // a (evdev KEY_A)
    [InlineData(0x31u, 0x21u, 2u, Keys.D1)]           // 1 / ! (Shift)
    [InlineData(0xffbeu, 0xffbeu, 59u, Keys.F1)]
    [InlineData(0xff0du, 0xff0du, 28u, Keys.Return)]
    [InlineData(0xff09u, 0xfe20u, 15u, Keys.Tab)]     // Shift+Tab is ISO_Left_Tab
    [InlineData(0xffe1u, 0xffe1u, 42u, Keys.ShiftKey)]
    [InlineData(0xffe4u, 0xffe4u, 97u, Keys.ControlKey)]
    [InlineData(0xfe03u, 0xfe03u, 100u, Keys.Menu)]   // AltGr
    [InlineData(0xff95u, 0xffb7u, 71u, Keys.NumPad7)] // keypad 7 with NumLock
    [InlineData(0x6c1u, 0x6c1u, 30u, Keys.A)]         // Cyrillic ф: the US position of the key
    public void Keysyms_MapToKeys(uint baseKeysym, uint effective, uint evdev, Keys expected)
        => Assert.Equal(expected, WaylandInput.ToKeys(baseKeysym, effective, (int)(evdev + 8)));

    /// <summary>A US keymap compiled by libxkbcommon (xkeyboard-config's rules), or nothing where it is missing.</summary>
    private static unsafe (IntPtr Context, IntPtr Keymap, IntPtr State)? UsKeymap()
    {
        if (!OperatingSystem.IsLinux() || !NativeLibrary.TryLoad("libxkbcommon.so.0", out _))
        {
            return null;
        }

        IntPtr context = Xkb.xkb_context_new(0);
        byte[] rules = Encoding.UTF8.GetBytes("evdev\0");
        byte[] model = Encoding.UTF8.GetBytes("pc105\0");
        byte[] layout = Encoding.UTF8.GetBytes("us\0");
        IntPtr keymap;
        fixed (byte* r = rules, m = model, l = layout)
        {
            // struct xkb_rule_names: rules, model, layout, variant, options.
            IntPtr* names = stackalloc IntPtr[5];
            names[0] = (IntPtr)r;
            names[1] = (IntPtr)m;
            names[2] = (IntPtr)l;
            names[3] = IntPtr.Zero;
            names[4] = IntPtr.Zero;
            keymap = Xkb.xkb_keymap_new_from_names(context, (IntPtr)names, 0);
        }

        if (keymap == IntPtr.Zero)
        {
            Xkb.xkb_context_unref(context);
            return null;
        }

        return (context, keymap, Xkb.xkb_state_new(keymap));
    }

    [SkippableFact]
    public void XkbKeymap_KeysAndShiftedKeysyms()
    {
        if (UsKeymap() is not var (context, keymap, state))
        {
            throw new SkipException("libxkbcommon or its keyboard data is not installed.");
        }

        try
        {
            Assert.Equal((Keys.A, 0x61u), WaylandSeat.TranslateKey(keymap, state, 30 + 8));
            Assert.Equal((Keys.Escape, 0xff1bu), WaylandSeat.TranslateKey(keymap, state, 1 + 8));
            Assert.Equal(Keys.Left, WaylandSeat.TranslateKey(keymap, state, 105 + 8).Key);
            Assert.Equal(Keys.OemMinus, WaylandSeat.TranslateKey(keymap, state, 12 + 8).Key);

            // Shift held (the depressed modifier mask of the keymap's Shift): the keysym changes, the key does not.
            int shift = Xkb.xkb_state_mod_name_is_active(state, "Shift", Xkb.StateModsEffective);
            Assert.Equal(0, shift);
            Xkb.xkb_state_update_mask(state, 1 /* Shift is the first modifier of XKB keymaps */, 0, 0, 0, 0, 0);
            Assert.Equal((Keys.A, 0x41u), WaylandSeat.TranslateKey(keymap, state, 30 + 8));
            Assert.Equal((Keys.D1, 0x21u), WaylandSeat.TranslateKey(keymap, state, 2 + 8));
        }
        finally
        {
            Xkb.xkb_state_unref(state);
            Xkb.xkb_keymap_unref(keymap);
            Xkb.xkb_context_unref(context);
        }
    }

    [Fact]
    public void Preedit_ByteOffsetsBecomeCharacters()
    {
        Assert.Equal((2, 0), WaylandSeat.PreeditCursor("日本", 6, 6));
        Assert.Equal((1, 1), WaylandSeat.PreeditCursor("日本", 3, 6));
        Assert.Equal((2, 0), WaylandSeat.PreeditCursor("日本", -1, -1));
        Assert.Equal((0, 2), WaylandSeat.PreeditCursor("ab", 2, 0));
    }

    // ---------------------------------------------------------------------------------------------------------
    // Windows, scales, popups, cursors, screens
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Scale_FollowsTheCompositor()
    {
        // The override wins; then the fractional scale, the preferred buffer scale, the outputs, the current scale.
        Assert.Equal(1.5f, WaylandWindow.ChooseScale(1.5f, 2f, 2, [2], 1, hasViewport: true));
        Assert.Equal(1.25f, WaylandWindow.ChooseScale(null, 1.25f, 2, [2], 1, hasViewport: true));
        Assert.Equal(2f, WaylandWindow.ChooseScale(null, null, 2, [1], 1, hasViewport: true));
        Assert.Equal(3f, WaylandWindow.ChooseScale(null, null, null, [1, 3], 1, hasViewport: true));
        Assert.Equal(1.5f, WaylandWindow.ChooseScale(null, null, null, [], 1.5f, hasViewport: true));

        // Without a viewport, buffer scales are whole numbers.
        Assert.Equal(2f, WaylandWindow.ChooseScale(1.5f, null, null, [], 1, hasViewport: false));
        Assert.Equal(1f, WaylandWindow.ChooseScale(null, 1.25f, null, [], 1, hasViewport: false));
    }

    [Fact]
    public void Popups_ArePlacedRelativeToTheirParentsGeometry()
    {
        // A menu under a form whose surface has a 7-unit invisible margin: the offset is from the visible frame.
        Assert.Equal(new Point(13, 37), WaylandWindow.PopupOffset(new Rectangle(120, 144, 200, 300), new Rectangle(100, 100, 800, 600), new Point(7, 7)));

        // A submenu of a menu (no margin), opening to the left of it.
        Assert.Equal(new Point(-150, 20), WaylandWindow.PopupOffset(new Rectangle(250, 320, 150, 100), new Rectangle(400, 300, 200, 300), Point.Empty));
    }

    [Fact]
    public void HitTests_ResizeEdges()
    {
        Assert.Equal(1u, WaylandWindow.ResizeEdges(PlatformHitTest.Top));
        Assert.Equal(10u, WaylandWindow.ResizeEdges(PlatformHitTest.BottomRight));
        Assert.Equal(5u, WaylandWindow.ResizeEdges(PlatformHitTest.TopLeft));
        Assert.Equal(0u, WaylandWindow.ResizeEdges(PlatformHitTest.Caption));
        Assert.Equal(0u, WaylandWindow.ResizeEdges(PlatformHitTest.CloseButton));
    }

    [Fact]
    public void Cursors_MapToShapesAndThemeNames()
    {
        Assert.Equal(9u, WaylandCursors.Shape(PlatformCursorShape.IBeam));
        Assert.Equal(1u, WaylandCursors.Shape(PlatformCursorShape.Default));
        Assert.Equal(29u, WaylandCursors.Shape(PlatformCursorShape.SizeNWSE));
        Assert.Equal(["text", "xterm"], WaylandCursors.ThemeNames(PlatformCursorShape.IBeam));
        Assert.Equal("left_ptr", WaylandCursors.ThemeNames(PlatformCursorShape.Arrow)[1]);
    }

    [Fact]
    public void Outputs_LogicalSizes()
    {
        Assert.Equal(new Size(1280, 800), WaylandOutput.DefaultLogicalSize(new Size(2560, 1600), 2, 0));
        Assert.Equal(new Size(800, 1280), WaylandOutput.DefaultLogicalSize(new Size(2560, 1600), 2, 1));
        Assert.Equal(true, WaylandPortal.ColorScheme(1u));
        Assert.Equal(false, WaylandPortal.ColorScheme(2u));
        Assert.Null(WaylandPortal.ColorScheme(0u));
    }

    [Fact]
    public void Buffers_PremultiplyTheSurface()
    {
        Assert.Equal(0xFF102030u, WaylandBuffer.Premultiply(0xFF102030u, 256));
        Assert.Equal(0u, WaylandBuffer.Premultiply(0x00FFFFFFu, 256));
        Assert.Equal(0x80808080u, WaylandBuffer.Premultiply(0x80FFFFFFu, 256));
        Assert.Equal(0x7F7F0000u, WaylandBuffer.Premultiply(0xFFFF0000u, 128));
    }

    // ---------------------------------------------------------------------------------------------------------
    // With a compositor
    // ---------------------------------------------------------------------------------------------------------

    [WaylandFact]
    public void Compositor_PresentsAWindow()
    {
        using WaylandPlatform platform = new(WaylandFactAttribute.Display);
        Assert.Equal("Wayland", platform.Name);
        Assert.NotEmpty(platform.GetScreens());
        RecordingSink sink = new();
        using IPlatformWindow window = platform.CreateWindow(new PlatformWindowOptions { Bounds = new Rectangle(0, 0, 320, 200), Title = "Wayland test" }, sink);
        WaylandWindow wayland = (WaylandWindow)window;
        window.Show(activate: true);
        Pump(platform, () => wayland.IsConfigured);
        Assert.True(wayland.IsConfigured);

        // The first configure asks for a frame (OnExposed); the test presents a solid color at the window's scale.
        Pump(platform, () => sink.Has("Exposed"));
        Size pixels = DesktopScaling.ToNativeSize(window.Bounds.Size, window.Scale);
        using Bitmap surface = Solid(pixels, Color.FromArgb(255, 200, 30, 40));
        window.Present(surface, new Rectangle(Point.Empty, pixels));
        Pump(platform, () => wayland.CommitCount > 0);
        Assert.Equal(pixels, wayland.CommittedSize);

        // A partial present (another color in a corner) is committed after the frame callback of the first. The
        // surface is the whole frame (the second buffer gets all of it), the dirty rectangle what changed.
        using (Graphics g = Graphics.FromImage(surface))
        using (SolidBrush green = new(Color.FromArgb(255, 20, 160, 60)))
        {
            g.FillRectangle(green, 0, 0, 16, 16);
        }

        window.Present(surface, new Rectangle(0, 0, 16, 16));
        Pump(platform, () => wayland.CommitCount > 1);
        Assert.True(wayland.CommitCount > 1);

        // Read the screen back where the compositor can (wlr-screencopy): the window shows the first color.
        using WaylandTestClient client = new(WaylandFactAttribute.Display);
        if (client.CanCaptureScreen && client.CaptureScreen() is { } screen)
        {
            using (screen)
            {
                screen.Save(Path.Combine(Path.GetTempPath(), "winforms-nt-wayland-test-screen.png"), ImageFormat.Png);
                int red = CountPixels(screen, Color.FromArgb(255, 200, 30, 40));
                int green = CountPixels(screen, Color.FromArgb(255, 20, 160, 60));
                Assert.True(red >= (pixels.Width * pixels.Height) - 256 - 64, $"{red} red pixels on the screen");
                Assert.Equal(256, green);
            }
        }
    }

    [WaylandFact]
    public void Compositor_ShowsAPopupOfAWindow()
    {
        using WaylandPlatform platform = new(WaylandFactAttribute.Display);
        RecordingSink sink = new();
        using IPlatformWindow window = platform.CreateWindow(new PlatformWindowOptions { Bounds = new Rectangle(100, 100, 400, 300), Title = "Owner" }, sink);
        window.Show(activate: true);
        PresentSolid(platform, window, sink, Color.White);

        RecordingSink popupSink = new();
        using IPlatformWindow popup = platform.CreateWindow(new PlatformWindowOptions { Kind = PlatformWindowKind.Popup, Owner = window, Bounds = new Rectangle(120, 130, 150, 90) }, popupSink);
        popup.Show(activate: false);
        WaylandWindow wayland = (WaylandWindow)popup;
        PresentSolid(platform, popup, popupSink, Color.Blue);
        Assert.True(wayland.CommitCount > 0);

        // Moved while shown: placed again (reposition, or mapped again on older xdg_wm_base versions).
        popup.Bounds = new Rectangle(140, 150, 150, 90);
        Pump(platform, () => wayland.IsConfigured, 2000);
        Assert.True(wayland.IsConfigured);
        popup.Hide();
        Assert.False(popup.Visible);
    }

    [WaylandFact]
    public void Compositor_AnswersAStateRequest()
    {
        using WaylandPlatform platform = new(WaylandFactAttribute.Display);
        RecordingSink sink = new();
        using IPlatformWindow window = platform.CreateWindow(new PlatformWindowOptions { Bounds = new Rectangle(0, 0, 300, 200), Title = "States", Transparent = true }, sink);
        window.Show(activate: true);
        PresentSolid(platform, window, sink, Color.White);

        // A window with borders is maximized (not fullscreen). Compositors that maximize (weston) configure it with
        // the maximized size; those that do not (sway's floating windows) leave it normal, and WinForms-NT is told so.
        window.WindowState = FormWindowState.Maximized;
        Pump(platform, () => sink.Has("State Maximized") || sink.Has("State Normal"), 3000);
        Assert.True(sink.Has("State Maximized") || sink.Has("State Normal"), sink.Describe());
        if (window.WindowState == FormWindowState.Maximized)
        {
            Rectangle screen = platform.GetScreens()[0].Bounds;
            Assert.True(window.Bounds.Width > 300 && window.Bounds.Width <= screen.Width, $"{window.Bounds} on {screen}");
            window.WindowState = FormWindowState.Normal;
            Pump(platform, () => window.WindowState == FormWindowState.Normal, 3000);
            Assert.Equal(new Size(300, 200), window.Bounds.Size);
        }
    }

    [WaylandFact(NeedsVirtualInput = true)]
    public void Compositor_DeliversPointerAndKeyboardInput()
    {
        using WaylandPlatform platform = new(WaylandFactAttribute.Display);
        using WaylandTestClient input = new(WaylandFactAttribute.Display);
        RecordingSink sink = new();

        // A borderless window maximized is fullscreen: it covers the output from its origin, where the virtual pointer goes.
        using IPlatformWindow window = platform.CreateWindow(new PlatformWindowOptions { Bounds = new Rectangle(0, 0, 400, 300), Title = "Input" }, sink);
        window.WindowState = FormWindowState.Maximized;
        window.Show(activate: true);
        PresentSolid(platform, window, sink, Color.LightGray);
        Pump(platform, () => window.WindowState == FormWindowState.Maximized && sink.Has("Activated True"));
        Assert.Equal(FormWindowState.Maximized, window.WindowState);
        Assert.True(sink.Has("Activated True"));
        PresentSolid(platform, window, sink, Color.LightGray);

        // The pointer: a move, a click, a double click, a wheel notch (once the seat has the new device).
        input.CreatePointer();
        Pump(platform, () => platform.Seat?.Pointer is not null);
        Size output = input.OutputSize;
        input.MovePointer(100, 120, output);
        Pump(platform, () => sink.Has("Move 100,120"));
        Assert.True(sink.Has("Move 100,120"), sink.Describe());
        input.Click(0x110);
        Pump(platform, () => sink.Has("Up 100,120 Left"));
        Assert.True(sink.Has("Down 100,120 Left 1"), sink.Describe());
        input.Click(0x110);
        Pump(platform, () => sink.Has("Down 100,120 Left 2"));
        Assert.True(sink.Has("Down 100,120 Left 2"), sink.Describe());
        Assert.Equal(MouseButtons.None, platform.GetMouseButtons());
        input.Wheel(1);
        Pump(platform, () => sink.Has("Wheel 100,120 0,-120"));
        Assert.True(sink.Has("Wheel 100,120 0,-120"), sink.Describe());

        // The keyboard: a key with its text, Shift with a key (the modifiers of the key event), a control key. The
        // virtual keyboard is a new device: the seat gets its keyboard and the focused window its enter first.
        input.CreateKeyboard();
        Pump(platform, () => platform.Seat?.KeyboardWindow == window);
        Assert.Same(window, platform.Seat?.KeyboardWindow);
        input.Key(30); // a
        Pump(platform, () => sink.Has("Text a") && sink.Has("KeyUp A"));
        Assert.True(sink.Has("KeyDown A False"), sink.Describe());
        Assert.True(sink.Has("Text a"), sink.Describe());
        input.KeyDown(42); // Shift
        input.Key(30);
        input.KeyUp(42);
        Pump(platform, () => sink.Has("Text A") && sink.Has("KeyUp ShiftKey"));
        Assert.True(sink.Has("KeyDown ShiftKey, Shift False"), sink.Describe());
        Assert.True(sink.Has("KeyDown A, Shift False"), sink.Describe());
        Assert.True(sink.Has("Text A"), sink.Describe());
        // A key held repeats with the seat's repeat_info (the backend's timer): repeated KeyDowns with their text.
        input.KeyDown(48); // b
        Pump(platform, () => sink.Events.Count(e => e == "KeyDown B True") >= 2, 3000);
        input.KeyUp(48);
        Pump(platform, () => sink.Has("KeyUp B"));
        Assert.True(sink.Events.Count(e => e == "KeyDown B True") >= 2, sink.Describe());
        Assert.True(sink.Events.Count(e => e == "Text b") >= 3, sink.Describe());
        int repeats = sink.Events.Count(e => e == "KeyDown B True");
        Pump(platform, () => false, 300);
        Assert.Equal(repeats, sink.Events.Count(e => e == "KeyDown B True"));

        input.Key(14); // Backspace: a key, no text
        Pump(platform, () => sink.Has("KeyUp Back"));
        Assert.True(sink.Has("KeyDown Back False"), sink.Describe());
        Assert.DoesNotContain(sink.Events, e => e.StartsWith("Text \b", StringComparison.Ordinal));
    }

    [WaylandFact(NeedsVirtualInput = true)]
    public void Compositor_ClipboardTextGoesBothWays()
    {
        using WaylandPlatform first = new(WaylandFactAttribute.Display);
        using WaylandPlatform second = new(WaylandFactAttribute.Display);
        using WaylandTestClient input = new(WaylandFactAttribute.Display);
        RecordingSink firstSink = new();
        RecordingSink secondSink = new();
        using IPlatformWindow a = first.CreateWindow(new PlatformWindowOptions { Bounds = new Rectangle(0, 0, 300, 200), Title = "Copy" }, firstSink);
        a.WindowState = FormWindowState.Maximized;
        a.Show(activate: true);
        PresentSolid(first, a, firstSink, Color.White);
        Pump(first, () => firstSink.Has("Activated True"));

        // A click gives the first application a serial to set the selection with (once its seat has the pointer).
        input.CreatePointer();
        Pump(first, () => first.Seat?.Pointer is not null);
        input.MovePointer(50, 50, input.OutputSize);
        Pump(first, () => firstSink.Has("Move 50,50"));
        input.Click(0x110);
        Pump(first, () => firstSink.Has("Up 50,50 Left"));
        first.Clipboard.SetText("Wayland — copié");
        Pump(first, () => false, 200);
        Assert.Equal("Wayland — copié", first.Clipboard.GetText());

        // The second application gets the keyboard and reads the selection through a pipe that the first writes.
        using IPlatformWindow b = second.CreateWindow(new PlatformWindowOptions { Bounds = new Rectangle(0, 0, 300, 200), Title = "Paste" }, secondSink);
        b.WindowState = FormWindowState.Maximized;
        b.Show(activate: true);
        PresentSolid(second, b, secondSink, Color.White);
        PumpBoth(first, second, () => secondSink.Has("Activated True"));
        PumpBoth(first, second, () => ((WaylandClipboard)second.Clipboard).GetTypes().Count > 0);
        string? pasted = null;
        Thread reader = new(() => pasted = second.Clipboard.GetText());
        reader.Start();
        while (reader.IsAlive)
        {
            // The first application answers on its UI thread (its data source's send event).
            first.ProcessEvents(TimeSpan.FromMilliseconds(10));
        }

        Assert.Equal("Wayland — copié", pasted);
        Assert.True(second.Clipboard.ContainsText());
    }

    // ---------------------------------------------------------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------------------------------------------------------

    private static void Pump(IPlatform platform, Func<bool> until, int milliseconds = 5000)
    {
        long deadline = Environment.TickCount64 + milliseconds;
        while (!until() && Environment.TickCount64 < deadline)
        {
            platform.ProcessEvents(TimeSpan.FromMilliseconds(20));
        }
    }

    private static void PumpBoth(IPlatform first, IPlatform second, Func<bool> until, int milliseconds = 5000)
    {
        long deadline = Environment.TickCount64 + milliseconds;
        while (!until() && Environment.TickCount64 < deadline)
        {
            first.ProcessEvents(TimeSpan.FromMilliseconds(5));
            second.ProcessEvents(TimeSpan.FromMilliseconds(5));
        }
    }

    private static Bitmap Solid(Size size, Color color)
    {
        Bitmap bitmap = new(size.Width, size.Height, PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(bitmap);
        g.Clear(color);
        return bitmap;
    }

    // Waits for the configure, then presents a solid surface whenever the window asks (configures, size changes).
    private static void PresentSolid(IPlatform platform, IPlatformWindow window, RecordingSink sink, Color color)
    {
        WaylandWindow wayland = (WaylandWindow)window;
        Pump(platform, () => wayland.IsConfigured);
        sink.Exposed = () =>
        {
            Size size = DesktopScaling.ToNativeSize(window.Bounds.Size, window.Scale);
            using Bitmap surface = Solid(size, color);
            window.Present(surface, new Rectangle(Point.Empty, size));
        };
        sink.Exposed();
        int commits = wayland.CommitCount;
        Pump(platform, () => wayland.CommitCount > commits || wayland.CommitCount > 0, 2000);
    }

    private static unsafe int CountPixels(Bitmap bitmap, Color color)
    {
        int count = 0;
        uint wanted = (uint)color.ToArgb() & 0xFFFFFF;
        BitmapData data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < bitmap.Height; y++)
            {
                uint* row = (uint*)((byte*)data.Scan0 + ((long)y * data.Stride));
                for (int x = 0; x < bitmap.Width; x++)
                {
                    if ((row[x] & 0xFFFFFF) == wanted)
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

    /// <summary>Records what a window sink receives.</summary>
    private sealed class RecordingSink : IPlatformWindowSink, IPlatformDropTarget
    {
        private readonly SynchronizedList _events = new();

        internal IReadOnlyList<string> Events => _events.Snapshot();

        internal Action? Exposed { get; set; }

        /// <summary>The effect the window accepts for drags (none by default).</summary>
        internal DragDropEffects DropEffect { get; set; }

        /// <summary>The content of the last drop.</summary>
        internal PlatformDataContent? Dropped { get; private set; }

        internal bool Has(string e) => _events.Snapshot().Contains(e);

        internal string Describe() => string.Join(" | ", _events.Snapshot().TakeLast(30));

        public DragDropEffects OnDragOver(Point location, PlatformDataContent data, int keyState, DragDropEffects allowedEffects)
        {
            _events.Add($"DragOver {(data.IsPending ? "pending" : "data")} {allowedEffects}");
            return DropEffect & allowedEffects;
        }

        public void OnDragLeave() => _events.Add("DragLeave");

        public DragDropEffects OnDragDrop(Point location, PlatformDataContent data, int keyState, DragDropEffects allowedEffects)
        {
            Dropped = data;
            _events.Add($"Drop {data.Text} {allowedEffects}");
            return DropEffect & allowedEffects;
        }

        private sealed class SynchronizedList
        {
            private readonly List<string> _items = [];

            internal void Add(string item)
            {
                lock (_items)
                {
                    _items.Add(item);
                }
            }

            internal List<string> Snapshot()
            {
                lock (_items)
                {
                    return [.. _items];
                }
            }
        }

        public void OnMouseMove(Point location) => _events.Add($"Move {location.X},{location.Y}");

        public void OnMouseDown(Point location, MouseButtons button, int clicks) => _events.Add($"Down {location.X},{location.Y} {button} {clicks}");

        public void OnMouseUp(Point location, MouseButtons button) => _events.Add($"Up {location.X},{location.Y} {button}");

        public void OnMouseWheel(Point location, int deltaX, int deltaY) => _events.Add($"Wheel {location.X},{location.Y} {deltaX},{deltaY}");

        public void OnMouseLeave() => _events.Add("Leave");

        public void OnKeyDown(Keys keyData, bool repeat) => _events.Add($"KeyDown {keyData} {repeat}");

        public void OnKeyUp(Keys keyData) => _events.Add($"KeyUp {keyData}");

        public void OnTextInput(string text) => _events.Add($"Text {text}");

        public void OnTextComposition(string text, int cursor, int selectionLength) => _events.Add($"Composition {text} {cursor} {selectionLength}");

        public void OnBoundsChanged(Rectangle bounds)
        {
            _events.Add($"Bounds {bounds.Width}x{bounds.Height}");
            Exposed?.Invoke();
        }

        public void OnWindowStateChanged(FormWindowState state) => _events.Add($"State {state}");

        public void OnActivated(bool active) => _events.Add($"Activated {active}");

        public bool OnCloseRequested()
        {
            _events.Add("Close");
            return true;
        }

        public void OnExposed()
        {
            _events.Add("Exposed");
            Exposed?.Invoke();
        }

        public void OnScaleChanged(float scale)
        {
            _events.Add($"Scale {scale}");
            Exposed?.Invoke();
        }

        public PlatformHitTest HitTest(Point location) => PlatformHitTest.Client;

        public void OnFilesDropped(Point location, string[] files) => _events.Add("Drop");
    }
}

/// <summary>
///  A test that needs a Wayland compositor: the one named by WINFORMS_NT_TEST_WAYLAND_DISPLAY (a socket name in
///  XDG_RUNTIME_DIR, or a path), e.g. sway or weston with their headless backends. Skipped without it; with
///  <see cref="NeedsVirtualInput"/>, also skipped when the compositor has no virtual pointer and keyboard (wlroots).
/// </summary>
public sealed class WaylandFactAttribute : SkippableFactAttribute
{
    internal static string? Display => Environment.GetEnvironmentVariable("WINFORMS_NT_TEST_WAYLAND_DISPLAY");

    public WaylandFactAttribute()
    {
        if (!OperatingSystem.IsLinux())
        {
            Skip = "Wayland runs on Linux.";
        }
        else if (string.IsNullOrEmpty(Display))
        {
            Skip = "No compositor: set WINFORMS_NT_TEST_WAYLAND_DISPLAY (e.g. a headless sway, docs/ARCHITECTURE.md).";
        }
    }

    public bool NeedsVirtualInput
    {
        get => false;
        init
        {
            if (value && Skip is null)
            {
                try
                {
                    using WaylandTestClient client = new(Display);
                    if (!client.HasVirtualInput)
                    {
                        Skip = "The compositor has no virtual pointer and keyboard (zwlr_virtual_pointer_v1, zwp_virtual_keyboard_v1).";
                    }
                }
                catch (InvalidOperationException e)
                {
                    Skip = e.Message;
                }
            }
        }
    }
}

/// <summary>
///  A second client of the compositor for the tests: wlroots' virtual pointer and keyboard (input as a user gives it)
///  and wlr-screencopy (the screen read back), on the backend's own protocol code.
/// </summary>
internal sealed unsafe class WaylandTestClient : IDisposable
{
    private readonly WlConnection _connection;
    private readonly WlProxy _registry;
    private readonly List<WlProxy> _outputs = [];
    private WlProxy? _seat;
    private WlProxy? _shm;
    private WlProxy? _keyboardManager;
    private WlProxy? _pointerManager;
    private WlProxy? _screencopy;
    private WlProxy? _fakeInput;
    private WlProxy? _keyboard;
    private WlProxy? _pointer;
    private uint _time = 1;

    internal WaylandTestClient(string? display)
    {
        _connection = WlConnection.Connect(display) ?? throw new InvalidOperationException($"Cannot connect to the compositor '{display}'.");
        _registry = _connection.GetRegistry();
        _registry.Handler = (opcode, args) =>
        {
            if (opcode != 0)
            {
                return;
            }

            string name = args[1].S ?? string.Empty;
            switch (name)
            {
                case "wl_seat" when _seat is null:
                    _seat = Bind(args[0].U, name, 1);
                    break;
                case "wl_shm" when _shm is null:
                    _shm = Bind(args[0].U, name, 1);
                    break;
                case "wl_output":
                    {
                        WlProxy output = Bind(args[0].U, name, Math.Min(args[2].U, 2));
                        output.Handler = (o, a) =>
                        {
                            if (o == 1 && (a[0].U & 1) != 0)
                            {
                                OutputSize = new Size(a[1].I, a[2].I);
                            }
                        };
                        _outputs.Add(output);
                        break;
                    }

                case "zwp_virtual_keyboard_manager_v1":
                    _keyboardManager = Bind(args[0].U, name, 1);
                    break;
                case "org_kde_kwin_fake_input":
                    _fakeInput = Bind(args[0].U, name, Math.Min(args[2].U, 4));
                    byte[] application = Wl.Utf8("WinForms-NT tests");
                    byte[] reason = Wl.Utf8("Input of the Wayland backend tests");
                    fixed (byte* a = application, r = reason)
                    {
                        _fakeInput.Send(0 /* authenticate */, [Wl.String(a), Wl.String(r)]);
                    }

                    break;
                case "zwlr_virtual_pointer_manager_v1":
                    _pointerManager = Bind(args[0].U, name, 1);
                    break;
                case "zwlr_screencopy_manager_v1":
                    _screencopy = Bind(args[0].U, name, 1);
                    break;
            }
        };
        _connection.Roundtrip();
        _connection.Roundtrip();
    }

    internal bool HasVirtualInput => _seat is not null && ((_keyboardManager is not null && _pointerManager is not null) || _fakeInput is not null);

    /// <summary>Whether the input goes through KWin's fake input (org_kde_kwin_fake_input) instead of wlroots' virtual devices.</summary>
    private bool Fake => _fakeInput is not null && (_keyboardManager is null || _pointerManager is null);

    /// <summary>Whether touch input can be given (KWin's fake input).</summary>
    internal bool CanTouch => _fakeInput is { Version: >= 2 };

    internal void TouchDown(uint id, double x, double y)
    {
        _fakeInput!.Send(4 /* touch_down */, [Wl.UInt(id), Wl.Fixed(x), Wl.Fixed(y)]);
        _fakeInput.Send(8 /* touch_frame */);
        Sync();
    }

    internal void TouchMotion(uint id, double x, double y)
    {
        _fakeInput!.Send(5 /* touch_motion */, [Wl.UInt(id), Wl.Fixed(x), Wl.Fixed(y)]);
        _fakeInput.Send(8 /* touch_frame */);
        Sync();
    }

    internal void TouchUp(uint id)
    {
        _fakeInput!.Send(6 /* touch_up */, [Wl.UInt(id)]);
        _fakeInput.Send(8 /* touch_frame */);
        Sync();
    }

    internal bool CanCaptureScreen => _screencopy is not null && _shm is not null && _outputs.Count > 0;

    /// <summary>The size of the (first) output in pixels.</summary>
    internal Size OutputSize { get; private set; }

    private WlProxy Bind(uint name, string iface, uint version)
    {
        byte[] text = Wl.Utf8(iface);
        fixed (byte* p = text)
        {
            return _registry.Create(0, WlProtocols.Get(iface), [Wl.UInt(name), Wl.String(p), Wl.UInt(version), Wl.NewId], version);
        }
    }

    private WlProxy Keyboard()
    {
        if (Fake)
        {
            return _fakeInput!;
        }

        if (_keyboard is not null)
        {
            return _keyboard;
        }

        _keyboard = _keyboardManager!.Create(0, WlProtocols.Get("zwp_virtual_keyboard_v1"), [Wl.Object(_seat), Wl.NewId]);

        // The keymap: a US keymap compiled by libxkbcommon, in a memfd.
        IntPtr context = Xkb.xkb_context_new(0);
        IntPtr keymap = Xkb.xkb_keymap_new_from_names(context, IntPtr.Zero, 0);
        byte* text = Xkb.xkb_keymap_get_as_string(keymap, Xkb.KeymapFormatTextV1);
        int length = 0;
        while (text[length] != 0)
        {
            length++;
        }

        int fd = LibC.memfd_create("keymap", LibC.MFD_CLOEXEC);
        LibC.write(fd, text, (nuint)(length + 1));
        NativeMemory.Free(text);
        Xkb.xkb_keymap_unref(keymap);
        Xkb.xkb_context_unref(context);
        _keyboard.Send(0 /* keymap */, [Wl.UInt(1), Wl.Fd(fd), Wl.UInt((uint)(length + 1))]);
        LibC.close(fd);
        Sync();
        return _keyboard;
    }

    internal void CreateKeyboard() => Keyboard();

    internal void CreatePointer()
    {
        Pointer();
        Sync();
    }

    private WlProxy Pointer()
        => Fake ? _fakeInput! : _pointer ??= _pointerManager!.Create(0, WlProtocols.Get("zwlr_virtual_pointer_v1"), [Wl.Object(_seat), Wl.NewId]);

    private void Sync()
    {
        _connection.Flush();
        _connection.Roundtrip();
    }

    internal void KeyDown(uint evdev)
    {
        if (Fake)
        {
            _fakeInput!.Send(10 /* keyboard_key */, [Wl.UInt(evdev), Wl.UInt(1)]);
            Sync();
            return;
        }

        Keyboard().Send(1 /* key */, [Wl.UInt(_time++), Wl.UInt(evdev), Wl.UInt(1)]);
        UpdateModifiers(evdev, down: true);
        Sync();
    }

    internal void KeyUp(uint evdev)
    {
        if (Fake)
        {
            _fakeInput!.Send(10 /* keyboard_key */, [Wl.UInt(evdev), Wl.UInt(0)]);
            Sync();
            return;
        }

        Keyboard().Send(1 /* key */, [Wl.UInt(_time++), Wl.UInt(evdev), Wl.UInt(0)]);
        UpdateModifiers(evdev, down: false);
        Sync();
    }

    // A virtual keyboard sends its modifier state itself: Shift (the first modifier of the keymap) for the Shift keys.
    private void UpdateModifiers(uint evdev, bool down)
    {
        if (evdev is 42 or 54)
        {
            Keyboard().Send(2 /* modifiers */, [Wl.UInt(down ? 1u : 0u), Wl.UInt(0), Wl.UInt(0), Wl.UInt(0)]);
        }
    }

    internal void Key(uint evdev)
    {
        KeyDown(evdev);
        KeyUp(evdev);
    }

    internal void MovePointer(int x, int y, Size extent)
    {
        if (Fake)
        {
            _fakeInput!.Send(9 /* pointer_motion_absolute */, [Wl.Fixed(x), Wl.Fixed(y)]);
            Sync();
            return;
        }

        WlProxy pointer = Pointer();
        pointer.Send(1 /* motion_absolute */, [Wl.UInt(_time++), Wl.UInt((uint)x), Wl.UInt((uint)y), Wl.UInt((uint)extent.Width), Wl.UInt((uint)extent.Height)]);
        pointer.Send(4 /* frame */);
        Sync();
    }

    internal void Press(uint button)
    {
        if (Fake)
        {
            _fakeInput!.Send(2 /* button */, [Wl.UInt(button), Wl.UInt(1)]);
            Sync();
            return;
        }

        WlProxy pointer = Pointer();
        pointer.Send(2 /* button */, [Wl.UInt(_time++), Wl.UInt(button), Wl.UInt(1)]);
        pointer.Send(4 /* frame */);
        Sync();
    }

    internal void Release(uint button)
    {
        if (Fake)
        {
            _fakeInput!.Send(2 /* button */, [Wl.UInt(button), Wl.UInt(0)]);
            Sync();
            return;
        }

        WlProxy pointer = Pointer();
        pointer.Send(2 /* button */, [Wl.UInt(_time++), Wl.UInt(button), Wl.UInt(0)]);
        pointer.Send(4 /* frame */);
        Sync();
    }

    internal void Click(uint button)
    {
        if (Fake)
        {
            Press(button);
            Release(button);
            return;
        }

        WlProxy pointer = Pointer();
        pointer.Send(2 /* button */, [Wl.UInt(_time++), Wl.UInt(button), Wl.UInt(1)]);
        pointer.Send(4 /* frame */);
        pointer.Send(2 /* button */, [Wl.UInt(_time++), Wl.UInt(button), Wl.UInt(0)]);
        pointer.Send(4 /* frame */);
        Sync();
    }

    /// <summary>Wheel notches (positive: towards the user, as Wayland counts them).</summary>
    internal void Wheel(int notches)
    {
        if (Fake)
        {
            // A continuous axis (no discrete steps): 10 units a notch, as libinput counts a wheel click.
            _fakeInput!.Send(3 /* axis */, [Wl.UInt(0), Wl.Fixed(notches * 10.0)]);
            Sync();
            return;
        }

        WlProxy pointer = Pointer();
        pointer.Send(5 /* axis_source */, [Wl.UInt(0 /* wheel */)]);
        pointer.Send(7 /* axis_discrete */, [Wl.UInt(_time++), Wl.UInt(0), Wl.Fixed(notches * 15.0), Wl.Int(notches)]);
        pointer.Send(4 /* frame */);
        Sync();
    }

    /// <summary>The first output read back with wlr-screencopy, or <see langword="null"/>.</summary>
    internal Bitmap? CaptureScreen()
    {
        if (!CanCaptureScreen)
        {
            return null;
        }

        WlProxy frame = _screencopy!.Create(0 /* capture_output */, WlProtocols.Get("zwlr_screencopy_frame_v1"), [Wl.NewId, Wl.Int(0), Wl.Object(_outputs[0])]);
        WaylandBuffer? buffer = null;
        bool done = false;
        bool failed = false;
        uint flags = 0;
        frame.Handler = (opcode, args) =>
        {
            switch (opcode)
            {
                case 0: // buffer: format, width, height, stride
                    buffer = WaylandBuffer.Create(_shm!, (int)args[1].U, (int)args[2].U, args[0].U);
                    if (buffer is not null)
                    {
                        frame.Send(0 /* copy */, [Wl.Object(buffer.Buffer)]);
                    }

                    break;
                case 1:
                    flags = args[0].U;
                    break;
                case 2:
                    done = true;
                    break;
                case 3:
                    failed = done = true;
                    break;
            }
        };
        long deadline = Environment.TickCount64 + 5000;
        while (!done && Environment.TickCount64 < deadline)
        {
            _connection.Roundtrip();
        }

        frame.Destroy(1);
        if (failed || buffer is null || !done)
        {
            buffer?.Dispose();
            return null;
        }

        // XBGR8888 and ABGR8888 (DRM fourcc codes) have red and blue the other way around.
        bool swapRedBlue = buffer.Format is 0x34324258 or 0x34324241;
        Bitmap bitmap = new(buffer.Width, buffer.Height, PixelFormat.Format32bppArgb);
        BitmapData data = bitmap.LockBits(new Rectangle(0, 0, buffer.Width, buffer.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < buffer.Height; y++)
            {
                // Flag 1: the image is upside down.
                int sourceRow = (flags & 1) != 0 ? buffer.Height - 1 - y : y;
                uint* source = (uint*)(buffer.Data + ((long)sourceRow * buffer.Stride));
                uint* target = (uint*)((byte*)data.Scan0 + ((long)y * data.Stride));
                for (int x = 0; x < buffer.Width; x++)
                {
                    uint pixel = source[x];
                    if (swapRedBlue)
                    {
                        pixel = (pixel & 0xFF00FF00) | ((pixel >> 16) & 0xFF) | ((pixel & 0xFF) << 16);
                    }

                    target[x] = pixel | 0xFF000000;
                }
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
            buffer.Dispose();
        }

        return bitmap;
    }

    public void Dispose()
    {
        _keyboard?.Destroy(3);
        _pointer?.Destroy(8);
        _fakeInput?.DestroyLocal();
        _connection.Flush();
        _connection.Dispose();
    }
}
