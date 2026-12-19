// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;
using Xunit;
using Kind = System.Windows.Forms.NTPlatformSelection.OperatingSystemKind;

namespace System.Windows.Forms.Tests;

/// <summary>
///  How the platform is chosen (NTPlatformSelection, docs/ARCHITECTURE.md "Choosing the platform"): the names and their
///  aliases, the switch and the variable, a backend outside WinForms-NT, the default candidates of each system and
///  session, failing over only on PlatformNotSupportedException, headless only without a display. The environment, the
///  system and the backends are the selection's hooks: nothing here depends on the machine the tests run on.
/// </summary>
public class PlatformSelectionTests
{
    /// <summary>A backend for the tests: the headless platform under another name.</summary>
    public abstract class FakeBackend : IPlatform
    {
        private readonly HeadlessPlatform _inner = new();

        public virtual string Name => GetType().Name;

        public IPlatformWindow CreateWindow(PlatformWindowOptions options, IPlatformWindowSink sink) => _inner.CreateWindow(options, sink);

        public void ProcessEvents(TimeSpan? timeout) => _inner.ProcessEvents(timeout);

        public void Wakeup() => _inner.Wakeup();

        public IReadOnlyList<PlatformScreen> GetScreens() => _inner.GetScreens();

        public Point GetCursorPosition() => _inner.GetCursorPosition();

        public MouseButtons GetMouseButtons() => _inner.GetMouseButtons();

        public Keys GetModifierKeys() => _inner.GetModifierKeys();

        public bool IsKeyLocked(Keys key) => _inner.IsKeyLocked(key);

        public IPlatformClipboard Clipboard => _inner.Clipboard;

        public PlatformMetrics Metrics => _inner.Metrics;

        public void Beep()
        {
        }

        public void Dispose() => _inner.Dispose();
    }

    public sealed class FakeX11 : FakeBackend
    {
    }

    public sealed class FakeSdl : FakeBackend
    {
    }

    /// <summary>Present, but cannot run here (no display): the next candidate is tried.</summary>
    public sealed class FakeNoDisplay : FakeBackend
    {
        public FakeNoDisplay() => throw new PlatformNotSupportedException("cannot open the display ':7'");
    }

    /// <summary>A bug in a backend: not a reason to try the next one.</summary>
    public sealed class FakeBroken : FakeBackend
    {
        public FakeBroken() => throw new InvalidOperationException("a bug in the backend");
    }

    public sealed class NotAPlatform
    {
    }

    private sealed class Machine
    {
        public Dictionary<string, string?> Variables { get; } = new(StringComparer.Ordinal);

        public object? Switch { get; set; }

        public Kind Os { get; set; } = Kind.Linux;

        public bool WindowsDesktop { get; set; } = true;

        public Dictionary<string, Type> Backends { get; } = new(StringComparer.Ordinal);

        public List<string> Looked { get; } = [];

        public NTPlatformSelection Selection => new()
        {
            GetVariable = name => Variables.GetValueOrDefault(name),
            GetSwitch = name => name == NTPlatformSelection.SwitchName ? Switch : null,
            Os = Os,
            WindowsHasDesktop = () => WindowsDesktop,
            FindBackend = name =>
            {
                Looked.Add(name);
                return Backends.GetValueOrDefault(name);
            },
            CreateHeadless = () => new HeadlessPlatform(),
            WebViewNeedsX11 = () => WebViewNeedsX11,
        };

        public bool WebViewNeedsX11 { get; set; }

        public IPlatform Create() => Selection.Create();
    }

    // ---------------------------------------------------------------------------------------------------------------------
    // Asked for by name
    // ---------------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("X11", "X11")]
    [InlineData("x11", "X11")]
    [InlineData("Win32", "Win32")]
    [InlineData("WIN32", "Win32")]
    [InlineData("windows", "Win32")]
    [InlineData("Mac", "Mac")]
    [InlineData("macos", "Mac")]
    [InlineData("MacOS", "Mac")]
    [InlineData("sdl", "Sdl")]
    [InlineData("SDL", "Sdl")]
    [InlineData("android", "Android")]
    [InlineData("ios", "iOS")]
    [InlineData("Browser", "Browser")]
    [InlineData("remote", "Remote")]
    [InlineData("Remote", "Remote")]
    [InlineData(" x11 ", "X11")]
    public void ShortNames_AnyCase_AndAliases_FindTheBackendAssembly(string given, string backend)
    {
        Machine machine = new();
        machine.Variables["WINFORMS_NT_PLATFORM"] = given;
        machine.Backends[backend] = typeof(FakeX11);
        using IPlatform platform = machine.Create();
        Assert.IsType<FakeX11>(platform);
        Assert.Equal([backend], machine.Looked);
    }

    [Theory]
    [InlineData("headless")]
    [InlineData("Headless")]
    [InlineData("HEADLESS")]
    public void Headless_AskedFor_IsUsed_EvenWithADisplay(string given)
    {
        Machine machine = new();
        machine.Variables["DISPLAY"] = ":0";
        machine.Variables["WINFORMS_NT_PLATFORM"] = given;
        machine.Backends["X11"] = typeof(FakeX11);
        using IPlatform platform = machine.Create();
        Assert.IsType<HeadlessPlatform>(platform);
        Assert.Empty(machine.Looked);
    }

    [Fact]
    public void TheAppContextSwitch_WinsOverTheVariable()
    {
        Machine machine = new() { Switch = "Sdl" };
        machine.Variables["WINFORMS_NT_PLATFORM"] = "X11";
        machine.Backends["X11"] = typeof(FakeX11);
        machine.Backends["Sdl"] = typeof(FakeSdl);
        using IPlatform platform = machine.Create();
        Assert.IsType<FakeSdl>(platform);

        // The source is named in the failures.
        machine.Switch = "Wayland";
        PlatformNotSupportedException e = Assert.Throws<PlatformNotSupportedException>(machine.Create);
        Assert.Equal("WinForms-NT: the AppContext switch System.Windows.Forms.Platform is 'Wayland', but System.Windows.Forms.Wayland.dll is not next to the application.", e.Message);
    }

    [Fact]
    public void AnAssemblyQualifiedType_IsABackendOutsideWinFormsNT()
    {
        Machine machine = new();
        machine.Variables["DISPLAY"] = ":0";
        machine.Variables["WINFORMS_NT_PLATFORM"] = typeof(FakeSdl).AssemblyQualifiedName;
        using IPlatform platform = machine.Create();
        Assert.IsType<FakeSdl>(platform);
        Assert.Empty(machine.Looked);

        machine.Variables["WINFORMS_NT_PLATFORM"] = $"{typeof(NotAPlatform).FullName}, {typeof(NotAPlatform).Assembly.GetName().Name}";
        Assert.Contains("does not implement System.Windows.Forms.Platform.IPlatform", Assert.Throws<InvalidOperationException>(machine.Create).Message);

        machine.Variables["WINFORMS_NT_PLATFORM"] = "Acme.Platform.AcmePlatform, Acme.Platform";
        Assert.Contains("that type cannot be loaded", Assert.Throws<PlatformNotSupportedException>(machine.Create).Message);
    }

    [Fact]
    public void AForcedBackend_NotDeployed_NamesTheDllToShip()
    {
        Machine machine = new();
        machine.Variables["DISPLAY"] = ":0";
        machine.Variables["WINFORMS_NT_PLATFORM"] = "X11";
        machine.Backends["Sdl"] = typeof(FakeSdl);
        PlatformNotSupportedException e = Assert.Throws<PlatformNotSupportedException>(machine.Create);
        Assert.Equal("WinForms-NT: WINFORMS_NT_PLATFORM=X11, but System.Windows.Forms.X11.dll is not next to the application.", e.Message);
        Assert.Equal(["X11"], machine.Looked);
    }

    [Fact]
    public void AForcedBackend_ThatCannotStart_FailsWithTheCause_AndNoOtherIsTried()
    {
        Machine machine = new();
        machine.Variables["DISPLAY"] = ":0";
        machine.Variables["WINFORMS_NT_PLATFORM"] = "x11";
        machine.Backends["X11"] = typeof(FakeNoDisplay);
        machine.Backends["Sdl"] = typeof(FakeSdl);
        PlatformNotSupportedException e = Assert.Throws<PlatformNotSupportedException>(machine.Create);
        Assert.Equal("WinForms-NT: WINFORMS_NT_PLATFORM=x11, but System.Windows.Forms.X11.dll cannot start here: cannot open the display ':7'.", e.Message);
        Assert.IsType<PlatformNotSupportedException>(e.InnerException);
        Assert.Equal(["X11"], machine.Looked);
    }

    [Fact]
    public void AnUnknownName_ListsTheNames()
    {
        Machine machine = new();
        machine.Variables["WINFORMS_NT_PLATFORM"] = "gtk";
        Assert.Contains("use Headless, Win32 (Windows), Mac (MacOS), X11, Sdl, Android, iOS, Browser, Wayland or Remote", Assert.Throws<InvalidOperationException>(machine.Create).Message);
    }

    // ---------------------------------------------------------------------------------------------------------------------
    // The default candidates
    // ---------------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("Windows", new[] { "Win32", "Sdl" })]
    [InlineData("MacOS", new[] { "Mac", "Sdl" })]
    [InlineData("MacCatalyst", new[] { "Mac" })]
    [InlineData("IOS", new[] { "iOS" })]
    [InlineData("Android", new[] { "Android" })]
    [InlineData("Browser", new[] { "Browser" })]
    public void TheCandidates_OfEachSystem(string os, string[] expected)
    {
        Machine machine = new() { Os = Enum.Parse<Kind>(os) };
        Assert.Equal(expected, machine.Selection.DefaultCandidates());
    }

    [Theory]
    [InlineData(true, false, new[] { "X11", "Sdl" })]
    [InlineData(false, true, new[] { "Wayland", "Sdl" })]
    [InlineData(true, true, new[] { "Wayland", "X11", "Sdl" })]
    [InlineData(false, false, new string[0])]
    public void TheLinuxCandidates_FollowTheSession(bool x11, bool wayland, string[] expected)
    {
        foreach (Kind os in new[] { Kind.Linux, Kind.FreeBSD })
        {
            Machine machine = new() { Os = os };
            machine.Variables["DISPLAY"] = x11 ? ":0" : null;
            machine.Variables["WAYLAND_DISPLAY"] = wayland ? "wayland-0" : "";
            Assert.Equal(expected, machine.Selection.DefaultCandidates());
        }
    }

    [Fact]
    public void X11ComesFirst_WhenOnlyItsWebEngineIsInstalled()
    {
        Machine machine = new() { WebViewNeedsX11 = true };
        machine.Variables["DISPLAY"] = ":0";
        machine.Variables["WAYLAND_DISPLAY"] = "wayland-0";
        Assert.Equal(["X11", "Wayland", "Sdl"], machine.Selection.DefaultCandidates());

        // A Wayland session without XWayland keeps Wayland: X11 could not start at all.
        machine.Variables["DISPLAY"] = null;
        Assert.Equal(["Wayland", "Sdl"], machine.Selection.DefaultCandidates());
    }

    [Fact]
    public void TheFirstCandidateThatStarts_IsUsed()
    {
        Machine machine = new();
        machine.Variables["DISPLAY"] = ":0";
        machine.Variables["WAYLAND_DISPLAY"] = "wayland-0";
        machine.Backends["X11"] = typeof(FakeX11);
        machine.Backends["Sdl"] = typeof(FakeSdl);
        using IPlatform platform = machine.Create();
        Assert.IsType<FakeX11>(platform);
        Assert.Equal(["Wayland", "X11"], machine.Looked);
    }

    [Fact]
    public void ABackendThatCannotRunHere_PassesToTheNext()
    {
        Machine machine = new();
        machine.Variables["DISPLAY"] = ":0";
        machine.Backends["X11"] = typeof(FakeNoDisplay);
        machine.Backends["Sdl"] = typeof(FakeSdl);
        using IPlatform platform = machine.Create();
        Assert.IsType<FakeSdl>(platform);
        Assert.Equal(["X11", "Sdl"], machine.Looked);
    }

    [Fact]
    public void AnyOtherExceptionOfABackend_Propagates()
    {
        Machine machine = new();
        machine.Variables["DISPLAY"] = ":0";
        machine.Backends["X11"] = typeof(FakeBroken);
        machine.Backends["Sdl"] = typeof(FakeSdl);
        InvalidOperationException e = Assert.Throws<InvalidOperationException>(machine.Create);
        Assert.Equal("a bug in the backend", e.Message);
        Assert.Equal(["X11"], machine.Looked);
    }

    [Fact]
    public void WithADisplay_AndNoBackendThatStarts_ItFailsWithWhatWasTried()
    {
        Machine machine = new();
        machine.Variables["DISPLAY"] = ":0";
        machine.Backends["X11"] = typeof(FakeNoDisplay);
        PlatformNotSupportedException e = Assert.Throws<PlatformNotSupportedException>(machine.Create);
        Assert.Equal(
            "WinForms-NT: no backend can show windows here. Tried: X11: cannot open the display ':7'; Sdl: System.Windows.Forms.Sdl.dll is not next to "
            + "the application. Check the display (DISPLAY, WAYLAND_DISPLAY) and the native libraries the backends need, or set WINFORMS_NT_PLATFORM=Headless "
            + "to run without a display.", e.Message);

        // On Windows too: an application missing its backends does not run invisibly.
        Machine windows = new() { Os = Kind.Windows };
        Assert.Equal(
            "WinForms-NT: no backend can show windows here. Tried: Win32: System.Windows.Forms.Win32.dll is not next to the application; Sdl: "
            + "System.Windows.Forms.Sdl.dll is not next to the application. Ship one of these DLLs with the application, or set WINFORMS_NT_PLATFORM=Headless "
            + "to run without a display.", Assert.Throws<PlatformNotSupportedException>(windows.Create).Message);
    }

    [Fact]
    public void WithoutADisplay_HeadlessIsChosen_WithoutTryingBackends()
    {
        Machine linux = new();
        linux.Backends["X11"] = typeof(FakeX11);
        using (IPlatform platform = linux.Create())
        {
            Assert.IsType<HeadlessPlatform>(platform);
        }

        Assert.Empty(linux.Looked);

        // A Windows session without an interactive desktop (a service).
        Machine service = new() { Os = Kind.Windows, WindowsDesktop = false };
        service.Backends["Win32"] = typeof(FakeX11);
        using (IPlatform platform = service.Create())
        {
            Assert.IsType<HeadlessPlatform>(platform);
        }

        Assert.Empty(service.Looked);
    }

    // ---------------------------------------------------------------------------------------------------------------------
    // Discovery by attribute
    // ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Backends_AreFoundByTheirAssemblyAttribute()
    {
        // The desktop backends the tests reference (the same lookup the application does).
        Assert.Equal("System.Windows.Forms.Platform.Sdl.SdlPlatform", NTPlatformSelection.FindBackendType("Sdl")?.FullName);
        Assert.Equal("System.Windows.Forms.Platform.X11.X11Platform", NTPlatformSelection.FindBackendType("X11")?.FullName);
        Assert.Equal("System.Windows.Forms.Platform.Mac.MacPlatform", NTPlatformSelection.FindBackendType("Mac")?.FullName);
        Assert.Equal("System.Windows.Forms.Platform.Wayland.WaylandPlatform", NTPlatformSelection.FindBackendType("Wayland")?.FullName);
        Assert.Equal("System.Windows.Forms.Platform.Remote.RemotePlatform", NTPlatformSelection.FindBackendType("Remote")?.FullName);
        Assert.Null(NTPlatformSelection.FindBackendType("Gtk"));

        // Each declares one backend type, with a public parameterless constructor.
        Type sdl = NTPlatformSelection.FindBackendType("Sdl")!;
        WinFormsPlatformAttribute attribute = Assert.Single(sdl.Assembly.GetCustomAttributes(typeof(WinFormsPlatformAttribute), false).Cast<WinFormsPlatformAttribute>());
        Assert.Same(sdl, attribute.PlatformType);
        Assert.NotNull(sdl.GetConstructor(Type.EmptyTypes));
    }

    [Fact]
    public void ARealBackendThatCannotRunHere_ThrowsPlatformNotSupported()
    {
        // The Mac backend on another system: the exception that makes the selection try the next candidate.
        if (OperatingSystem.IsMacOS())
        {
            return;
        }

        Machine machine = new() { Os = Kind.MacOS };
        machine.Backends["Mac"] = NTPlatformSelection.FindBackendType("Mac")!;
        machine.Backends["Sdl"] = typeof(FakeSdl);
        using IPlatform platform = machine.Create();
        Assert.IsType<FakeSdl>(platform);
    }
}
