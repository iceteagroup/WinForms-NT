// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

extern alias WaylandBackend;

using System.Windows.Forms.Platform;
using WaylandBackend::System.Windows.Forms.Platform.Wayland;
using Session = WaylandBackend::System.Windows.Forms.Platform.Linux.Session;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The Wayland backend with the services of a Linux desktop, run for real where they are installed (skipped
///  otherwise): the XDG desktop portal's settings, input methods, accessibility.
/// </summary>
public partial class WaylandBackendTests
{
    private const string PortalGtk = "/usr/libexec/xdg-desktop-portal-gtk";
    private const string Portal = "/usr/libexec/xdg-desktop-portal";

    /// <summary>A private session with xdg-desktop-portal and its GTK backend (the Settings portal from gsettings).</summary>
    private static PrivateSession? StartPortal()
    {
        if (!PrivateSession.Has(Portal) || !PrivateSession.Has(PortalGtk) || !PrivateSession.Has("/usr/bin/gsettings") || !PrivateSession.Has("/usr/bin/gdbus"))
        {
            return null;
        }

        PrivateSession? session = PrivateSession.Start(new Dictionary<string, string?>
        {
            ["XDG_CURRENT_DESKTOP"] = "sway",
            ["WAYLAND_DISPLAY"] = WaylandFactAttribute.Display,
            ["DISPLAY"] = null,
        });
        if (session is null)
        {
            return null;
        }

        session.Run("/usr/bin/gsettings", "set org.gnome.desktop.interface color-scheme prefer-dark");
        session.Run("/usr/bin/gsettings", "set org.gnome.desktop.interface enable-animations true");
        session.Launch(PortalGtk);
        session.Launch(Portal);
        if (!session.WaitForName("org.freedesktop.portal.Desktop"))
        {
            session.Dispose();
            return null;
        }

        return session;
    }

    [WaylandFact]
    public void Compositor_FollowsThePortalsColorSchemeAndAnimations()
    {
        using PrivateSession? session = StartPortal();
        if (session is null)
        {
            throw new SkipException("xdg-desktop-portal, its GTK backend or gsettings are not installed.");
        }

        Session.DBusSession.AddressOverride = session.Address;
        try
        {
            using WaylandPlatform platform = new(WaylandFactAttribute.Display);
            Assert.True(platform.Metrics.PrefersDarkMode);
            Assert.False(platform.PrefersReducedMotion);

            // Changes come as SettingChanged signals, handled on the UI thread.
            session.Run("/usr/bin/gsettings", "set org.gnome.desktop.interface color-scheme prefer-light");
            Pump(platform, () => !platform.Metrics.PrefersDarkMode, 5000);
            Assert.False(platform.Metrics.PrefersDarkMode);
            session.Run("/usr/bin/gsettings", "set org.gnome.desktop.interface enable-animations false");
            Pump(platform, () => platform.PrefersReducedMotion, 5000);
            Assert.True(platform.PrefersReducedMotion);
        }
        finally
        {
            Session.DBusSession.AddressOverride = null;
        }
    }

    [WaylandFact(NeedsVirtualInput = true)]
    public void Compositor_InputMethodComposesAndCommits()
    {
        // Fcitx 5 with its pinyin engine, the input method of the compositor (input-method-v2, wlroots).
        if (!PrivateSession.Has("/usr/bin/fcitx5") || !File.Exists("/usr/lib/x86_64-linux-gnu/fcitx5/libpinyin.so"))
        {
            throw new SkipException("Fcitx 5 or its pinyin engine is not installed.");
        }

        using PrivateSession? session = PrivateSession.Start(new Dictionary<string, string?> { ["WAYLAND_DISPLAY"] = WaylandFactAttribute.Display, ["DISPLAY"] = null });
        if (session is null)
        {
            throw new SkipException("No private session bus: dbus-daemon is not installed.");
        }

        string config = Path.Combine(session.Environment["XDG_CONFIG_HOME"]!, "fcitx5");
        Directory.CreateDirectory(config);
        File.WriteAllText(Path.Combine(config, "profile"), "[Groups/0]\nName=Default\nDefault Layout=us\nDefaultIM=pinyin\n\n[Groups/0/Items/0]\nName=keyboard-us\nLayout=\n\n[Groups/0/Items/1]\nName=pinyin\nLayout=\n\n[GroupOrder]\n0=Default\n");
        File.WriteAllText(Path.Combine(config, "config"), "[Behavior]\nActiveByDefault=True\nShareInputState=All\n");
        session.Launch("/usr/bin/fcitx5", "-D");
        Thread.Sleep(3000);

        using WaylandPlatform platform = new(WaylandFactAttribute.Display);
        using WaylandTestClient input = new(WaylandFactAttribute.Display);
        RecordingSink sink = new();
        using IPlatformWindow window = platform.CreateWindow(new PlatformWindowOptions { Bounds = new Rectangle(0, 0, 400, 300), Title = "IME" }, sink);
        window.Show(activate: true);
        PresentSolid(platform, window, sink, Color.White);
        input.CreateKeyboard();
        Pump(platform, () => platform.Seat?.KeyboardWindow == window && sink.Has("Activated True"));

        // A text editor has the focus: the input method is enabled for the window.
        window.StartTextInput(Rectangle.Empty);
        window.SetTextEditing(true, new Rectangle(20, 30, 1, 16));
        Pump(platform, () => false, 500);

        // n, i: a composition; space: the first candidate committed.
        input.Key(49);
        input.Key(23);
        Pump(platform, () => sink.Events.Any(e => e.StartsWith("Composition ni", StringComparison.Ordinal)), 5000);
        if (!sink.Events.Any(e => e.StartsWith("Composition", StringComparison.Ordinal)) && sink.Has("Text n"))
        {
            throw new SkipException("The input method did not take the keyboard: it did not start on this compositor.");
        }

        Assert.Contains(sink.Events, e => e.StartsWith("Composition ni ", StringComparison.Ordinal));
        input.Key(57);
        Pump(platform, () => sink.Events.Any(e => e.StartsWith("Text ", StringComparison.Ordinal)), 5000);
        Assert.Contains("Composition  0 0", sink.Events);
        Assert.Contains("Text 你", sink.Events);
        Assert.DoesNotContain("Text n", sink.Events);
    }

    /// <summary>The IPC socket of the sway the tests run on, or <see langword="null"/> (another compositor, or no swaymsg).</summary>
    private static string? SwaySocket()
    {
        string? runtime = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        if (!PrivateSession.Has("/usr/bin/swaymsg") || string.IsNullOrEmpty(runtime) || !Directory.Exists(runtime)
            || !File.Exists(Path.Combine(runtime, WaylandFactAttribute.Display ?? "-")))
        {
            return null;
        }

        return Directory.GetFiles(runtime, "sway-ipc.*.sock").FirstOrDefault();
    }

    private static string SwayMsg(string socket, params string[] command)
    {
        using System.Diagnostics.Process process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("/usr/bin/swaymsg", ["-s", socket, .. command])
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
        })!;
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit(5000);
        return output;
    }

    [WaylandFact]
    public void Compositor_FollowsTheScaleOfEachOutput()
    {
        if (SwaySocket() is not { } sway)
        {
            throw new SkipException("The compositor is not sway.");
        }

        // A second output at scale 2, right of the first (sway headless: create_output).
        HashSet<string> before = [.. System.Text.RegularExpressions.Regex.Matches(SwayMsg(sway, "-t", "get_outputs"), "HEADLESS-[0-9]+").Select(m => m.Value)];
        SwayMsg(sway, "create_output");
        string? second = System.Text.RegularExpressions.Regex.Matches(SwayMsg(sway, "-t", "get_outputs"), "HEADLESS-[0-9]+").Select(m => m.Value).FirstOrDefault(n => !before.Contains(n));
        Assert.NotNull(second);
        try
        {
            SwayMsg(sway, $"output {second} resolution 1280x800 position 1280 0 scale 2");
            using WaylandPlatform platform = new(WaylandFactAttribute.Display);
            Pump(platform, () => platform.GetScreens().Count == before.Count + 1, 2000);
            IReadOnlyList<PlatformScreen> screens = platform.GetScreens();
            Assert.Equal(before.Count + 1, screens.Count);
            PlatformScreen right = screens.Single(s => s.Bounds.X == 1280);
            Assert.Equal(new Rectangle(1280, 0, 640, 400), right.Bounds);
            Assert.Equal(2f, right.Scale);

            RecordingSink sink = new();
            using IPlatformWindow window = platform.CreateWindow(new PlatformWindowOptions { Bounds = new Rectangle(0, 0, 300, 200), Title = "Scales" }, sink);
            window.Show(activate: true);
            PresentSolid(platform, window, sink, Color.White);
            Pump(platform, () => false, 300);
            float first = window.Scale;

            // Moved onto the scale-2 output: the compositor's preferred scale follows, the buffer doubles.
            SwayMsg(sway, "[title=\"Scales\"] move absolute position 1400 100");
            Pump(platform, () => window.Scale == 2f && ((WaylandWindow)window).CommittedSize == new Size(600, 400), 5000);
            Assert.Equal(1f, first);
            Assert.Equal(2f, window.Scale);
            Assert.Contains("Scale 2", sink.Events);
            Assert.Equal(new Size(600, 400), ((WaylandWindow)window).CommittedSize);

            // A popup of the window there is drawn at its scale.
            RecordingSink popupSink = new();
            using IPlatformWindow popup = platform.CreateWindow(new PlatformWindowOptions { Kind = PlatformWindowKind.Popup, Owner = window, Bounds = new Rectangle(20, 30, 100, 50) }, popupSink);
            popup.Show(activate: false);
            PresentSolid(platform, popup, popupSink, Color.Blue);
            Pump(platform, () => ((WaylandWindow)popup).CommittedSize == new Size(200, 100), 3000);
            Assert.Equal(2f, popup.Scale);
            Assert.Equal(new Size(200, 100), ((WaylandWindow)popup).CommittedSize);

            // And back.
            SwayMsg(sway, "[title=\"Scales\"] move absolute position 100 100");
            Pump(platform, () => window.Scale == 1f, 5000);
            Assert.Equal(1f, window.Scale);
        }
        finally
        {
            SwayMsg(sway, $"output {second} unplug");
        }
    }

    [WaylandFact(NeedsVirtualInput = true)]
    public void Compositor_DeliversTouchFromTheSeat()
    {
        using WaylandTestClient input = new(WaylandFactAttribute.Display);
        if (!input.CanTouch)
        {
            throw new SkipException("No virtual touch device: only KWin's fake input has one.");
        }

        using WaylandPlatform platform = new(WaylandFactAttribute.Display);
        RecordingSink sink = new();
        using IPlatformWindow window = platform.CreateWindow(new PlatformWindowOptions { Bounds = new Rectangle(0, 0, 400, 300), Title = "Touch" }, sink);
        window.WindowState = FormWindowState.Maximized;
        window.Show(activate: true);
        PresentSolid(platform, window, sink, Color.White);
        Pump(platform, () => window.WindowState == FormWindowState.Maximized && sink.Has("Activated True"));
        PresentSolid(platform, window, sink, Color.White);

        // The first touch makes the compositor add the touch capability to the seat; the window gets the next one.
        input.TouchDown(0, 5, 5);
        input.TouchUp(0);
        Pump(platform, () => platform.Seat?.HasTouch == true, 3000);
        Assert.True(platform.Seat?.HasTouch);
        Pump(platform, () => false, 200);

        // A finger on something that does not scroll is the left button at once, moved with the finger.
        input.TouchDown(0, 100, 120);
        Pump(platform, () => sink.Has("Down 100,120 Left 1"), 3000);
        input.TouchMotion(0, 130, 150);
        Pump(platform, () => sink.Has("Move 130,150"), 3000);
        input.TouchUp(0);
        Pump(platform, () => sink.Has("Up 130,150 Left"), 3000);
        Assert.True(sink.Has("Down 100,120 Left 1"), sink.Describe());
        Assert.True(sink.Has("Move 130,150"), sink.Describe());
        Assert.True(sink.Has("Up 130,150 Left"), sink.Describe());
        Assert.Equal(MouseButtons.None, platform.GetMouseButtons());
    }

    [WaylandFact(NeedsVirtualInput = true)]
    public void Compositor_ActivatesAWindowFromAnother()
    {
        using WaylandPlatform platform = new(WaylandFactAttribute.Display);
        if (platform.Activation is null)
        {
            throw new SkipException("The compositor has no xdg-activation-v1.");
        }

        // sway marks an activated window urgent by default instead of focusing it: this test wants the focus.
        if (SwaySocket() is { } sway)
        {
            SwayMsg(sway, "focus_on_window_activation focus");
        }

        using WaylandTestClient input = new(WaylandFactAttribute.Display);
        input.CreatePointer();
        RecordingSink firstSink = new();
        RecordingSink secondSink = new();
        using IPlatformWindow first = platform.CreateWindow(new PlatformWindowOptions { Bounds = new Rectangle(0, 0, 300, 200), Title = "First" }, firstSink);
        first.Show(activate: true);
        PresentSolid(platform, first, firstSink, Color.White);
        Pump(platform, () => firstSink.Has("Activated True"));
        using IPlatformWindow second = platform.CreateWindow(new PlatformWindowOptions { Bounds = new Rectangle(0, 0, 300, 200), Title = "Second" }, secondSink);
        second.Show(activate: true);
        PresentSolid(platform, second, secondSink, Color.Gray);
        Pump(platform, () => secondSink.Has("Activated True") && firstSink.Has("Activated False"));
        Assert.True(firstSink.Has("Activated False"), firstSink.Describe());

        // A click in the second window gives the application a recent input serial; the first window asks for the
        // activation with it (an xdg-activation token for the focused surface) and gets the focus back.
        Pump(platform, () => platform.Seat?.Pointer is not null);
        Size output = input.OutputSize;
        input.MovePointer(output.Width / 2, output.Height / 2, output);
        input.Click(0x110);
        Pump(platform, () => secondSink.Events.Any(e => e.StartsWith("Up ", StringComparison.Ordinal)));
        int activations = firstSink.Events.Count(e => e == "Activated True");
        first.Activate();
        Pump(platform, () => firstSink.Events.Count(e => e == "Activated True") > activations, 5000);
        Assert.True(firstSink.Events.Count(e => e == "Activated True") > activations, firstSink.Describe());
        Assert.Equal("Activated False", secondSink.Events.Last(e => e.StartsWith("Activated", StringComparison.Ordinal)));
    }
}
