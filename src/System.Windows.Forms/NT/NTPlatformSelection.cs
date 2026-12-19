// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>
///  Chooses the platform (docs/ARCHITECTURE.md, "Choosing the platform"), as WPF-NT does
///  (WpfNt.Platform.PlatformServices):
///  <list type="number">
///   <item><see cref="Application.SetPlatform"/> (the Android, iOS and browser hosts do; <see cref="NTPlatform"/>).</item>
///   <item>The AppContext switch <c>System.Windows.Forms.Platform</c>, else the variable <c>WINFORMS_NT_PLATFORM</c>: a
///   short name (any case: Headless, Win32 or Windows, Mac or MacOS, X11, Sdl, Android, iOS, Browser, Wayland, Remote), or the
///   assembly-qualified type of a backend outside WinForms-NT. A backend asked for and not deployed, or deployed and
///   unable to start, fails with the reason; no other one is tried.</item>
///   <item>The default candidates of the system, each tried in turn: a backend that is not deployed, or that cannot run
///   here (its constructor throws <see cref="PlatformNotSupportedException"/>), passes to the next; any other exception
///   is a bug and propagates.</item>
///  </list>
///  The headless platform is used when it is asked for, or when there is no display at all (Linux and FreeBSD without
///  DISPLAY and WAYLAND_DISPLAY, Windows without an interactive desktop); with a display and no backend that can start,
///  the application fails with what was tried, instead of running invisibly.
///  Backends are found by their assembly <c>System.Windows.Forms.&lt;Name&gt;</c> and its
///  <see cref="WinFormsPlatformAttribute"/>; nothing here names their types.
///  Every input (variables, the switch, the system, the session, the lookup) is a property, for the tests.
/// </summary>
internal sealed class NTPlatformSelection
{
    internal const string SwitchName = "System.Windows.Forms.Platform";
    internal const string Variable = "WINFORMS_NT_PLATFORM";

    /// <summary>The systems the candidates depend on.</summary>
    internal enum OperatingSystemKind
    {
        Windows,
        MacOS,
        MacCatalyst,
        IOS,
        Android,
        Browser,
        Linux,
        FreeBSD,
        Other,
    }

    /// <summary>The short names (case-insensitive) and their aliases, to the backend's name (its assembly's suffix).</summary>
    private static readonly Dictionary<string, string> s_names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Headless"] = "Headless",
        ["Win32"] = "Win32",
        ["Windows"] = "Win32",
        ["Mac"] = "Mac",
        ["MacOS"] = "Mac",
        ["X11"] = "X11",
        ["Sdl"] = "Sdl",
        ["Android"] = "Android",
        ["iOS"] = "iOS",
        ["Browser"] = "Browser",
        ["Wayland"] = "Wayland",
        ["Remote"] = "Remote",
    };

    /// <summary>Reads an environment variable.</summary>
    internal Func<string, string?> GetVariable { get; init; } = Environment.GetEnvironmentVariable;

    /// <summary>Reads an AppContext switch (a value set in the project with RuntimeHostConfigurationOption).</summary>
    internal Func<string, object?> GetSwitch { get; init; } = AppContext.GetData;

    /// <summary>The system this runs on.</summary>
    internal OperatingSystemKind Os { get; init; } = CurrentSystem();

    /// <summary>Whether this Windows session has an interactive desktop (false for a service).</summary>
    internal Func<bool> WindowsHasDesktop { get; init; } = static () => Environment.UserInteractive;

    /// <summary>The type of a backend by its name (Win32, X11...): the attribute of System.Windows.Forms.&lt;Name&gt;, or null.</summary>
    internal Func<string, Type?> FindBackend { get; init; } = FindBackendType;

    /// <summary>The type of a backend named by its assembly-qualified type name, or null.</summary>
    internal Func<string, Type?> FindExternalBackend { get; init; } = FindExternalBackendType;

    /// <summary>
    ///  Whether the application ships the Linux web engine host (System.Windows.Forms.WebView.Linux) and only the X11
    ///  side of it can run: WebKitGTK 6.0 is installed and WPE WebKit 2.0, which a Wayland window needs, is not
    ///  (Ubuntu 24.04 and earlier, and Fedora, have no WPE WebKit 2.0 package). Then a session with both Wayland and
    ///  X11 (XWayland) starts on X11, where the web views work, instead of on Wayland, where they would not.
    /// </summary>
    internal Func<bool> WebViewNeedsX11 { get; init; } = DefaultWebViewNeedsX11;

    /// <summary>Creates the headless platform (WINFORMS_NT_HEADLESS_SCREEN, WINFORMS_NT_SCALE).</summary>
    internal Func<IPlatform> CreateHeadless { get; init; } = static () => throw new InvalidOperationException("No headless factory.");

    /// <summary>Chooses and creates the platform (after <see cref="Application.SetPlatform"/>, which NTPlatform handles).</summary>
    internal IPlatform Create()
    {
        (string? requested, string source) = Requested();
        if (requested is not null)
        {
            return CreateRequested(requested, source);
        }

        string[] candidates = DefaultCandidates();
        if (candidates.Length == 0 || NoDisplay())
        {
            // Nothing to show windows on: the headless platform, as asked for by the situation.
            return CreateHeadless();
        }

        List<string> tried = [];
        bool anyDeployed = false;
        foreach (string name in candidates)
        {
            Type? type = FindBackend(name);
            if (type is null)
            {
                tried.Add($"{name}: {AssemblyFile(name)} is not next to the application");
                continue;
            }

            anyDeployed = true;
            try
            {
                return Instantiate(type);
            }
            catch (PlatformNotSupportedException e)
            {
                // Present but unable to run here (no display, a native library missing): the next candidate.
                tried.Add($"{name}: {Reason(e)}");
            }
        }

        string advice = anyDeployed
            ? "Check the display (DISPLAY, WAYLAND_DISPLAY) and the native libraries the backends need"
            : "Ship one of these DLLs with the application";
        throw new PlatformNotSupportedException(
            $"WinForms-NT: no backend can show windows here. Tried: {string.Join("; ", tried)}. {advice}, or set {Variable}=Headless to run without a display.");
    }

    /// <summary>The platform asked for by the switch, else the variable (null: none), and where it came from.</summary>
    internal (string? Name, string Source) Requested()
    {
        if (GetSwitch(SwitchName) is string fromSwitch && fromSwitch.Trim().Length > 0)
        {
            return (fromSwitch.Trim(), $"the AppContext switch {SwitchName}");
        }

        string? fromVariable = GetVariable(Variable)?.Trim();
        return (string.IsNullOrEmpty(fromVariable) ? null : fromVariable, Variable);
    }

    private IPlatform CreateRequested(string requested, string source)
    {
        string label = source == Variable ? $"{Variable}={requested}" : $"{source} is '{requested}'";
        if (requested.Contains(','))
        {
            // A backend outside WinForms-NT, by its assembly-qualified type.
            Type type = FindExternalBackend(requested)
                ?? throw new PlatformNotSupportedException($"WinForms-NT: {label}, but that type cannot be loaded (its assembly must be next to the application).");
            if (!typeof(IPlatform).IsAssignableFrom(type))
            {
                throw new InvalidOperationException($"WinForms-NT: {label}, but {type.FullName} does not implement {typeof(IPlatform).FullName}.");
            }

            return CreateForced(type, label, type.Assembly.GetName().Name + ".dll");
        }

        if (!s_names.TryGetValue(requested, out string? name))
        {
            throw new InvalidOperationException(
                $"WinForms-NT: {label} is not a platform: use Headless, Win32 (Windows), Mac (MacOS), X11, Sdl, Android, iOS, Browser, Wayland or Remote, "
                + "or the assembly-qualified type of a backend.");
        }

        if (name == "Headless")
        {
            return CreateHeadless();
        }

        Type backend = FindBackend(name)
            ?? throw new PlatformNotSupportedException($"WinForms-NT: {label}, but {AssemblyFile(name)} is not next to the application.");
        return CreateForced(backend, label, AssemblyFile(name));
    }

    private static IPlatform CreateForced(Type type, string label, string file)
    {
        try
        {
            return Instantiate(type);
        }
        catch (PlatformNotSupportedException e)
        {
            throw new PlatformNotSupportedException($"WinForms-NT: {label}, but {file} cannot start here: {Reason(e)}.", e);
        }
    }

    /// <summary>Creates a backend; the exception of its constructor is thrown as is (not wrapped).</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2067", Justification = "Backend types come from WinFormsPlatformAttribute.PlatformType (annotated with PublicParameterlessConstructor) or from the type an application names, which it keeps.")]
    private static IPlatform Instantiate(Type type)
    {
        try
        {
            return (IPlatform?)Activator.CreateInstance(type)
                ?? throw new InvalidOperationException($"WinForms-NT: {type.FullName} could not be created.");
        }
        catch (TargetInvocationException e) when (e.InnerException is not null)
        {
            Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();
            throw;
        }
        catch (MissingMethodException e)
        {
            throw new InvalidOperationException($"WinForms-NT: the backend {type.FullName} has no public parameterless constructor.", e);
        }
    }

    /// <summary>
    ///  The backends to try, in order, when none is asked for. Windows: Win32, then SDL. macOS: AppKit, then SDL. Mac
    ///  Catalyst, iOS, Android and the browser: their own (their hosts set it first). Linux and FreeBSD by session: on X11,
    ///  X11 then SDL; on Wayland, the native Wayland backend (System.Windows.Forms.Wayland), then SDL (a Wayland client of
    ///  its own), and X11 through XWayland when DISPLAY is set too, before SDL: the X11 backend is the one verified on
    ///  desktops (drag and drop both ways, the tray, WebKitGTK web views, XIM), where SDL's Wayland clipboard and drops are
    ///  not yet verified and it has no native drag source (WPF-NT tries SDL first). No display at all: none (headless).
    /// </summary>
    internal string[] DefaultCandidates()
    {
        switch (Os)
        {
            case OperatingSystemKind.Windows:
                return ["Win32", "Sdl"];
            case OperatingSystemKind.MacOS:
                return ["Mac", "Sdl"];
            case OperatingSystemKind.MacCatalyst:
                return ["Mac"];
            case OperatingSystemKind.IOS:
                return ["iOS"];
            case OperatingSystemKind.Android:
                return ["Android"];
            case OperatingSystemKind.Browser:
                return ["Browser"];
            case OperatingSystemKind.Linux or OperatingSystemKind.FreeBSD:
            {
                bool wayland = !string.IsNullOrEmpty(GetVariable("WAYLAND_DISPLAY"));
                bool x11 = !string.IsNullOrEmpty(GetVariable("DISPLAY"));
                return (wayland, x11) switch
                {
                    (true, true) when WebViewNeedsX11() => ["X11", "Wayland", "Sdl"],
                    (true, true) => ["Wayland", "X11", "Sdl"],
                    (true, false) => ["Wayland", "Sdl"],
                    (false, true) => ["X11", "Sdl"],
                    _ => [],
                };
            }

            default:
                return ["Sdl"];
        }
    }

    /// <summary>A session without a desktop to show windows on, where the candidates are not even tried.</summary>
    private bool NoDisplay() => Os == OperatingSystemKind.Windows && !WindowsHasDesktop();

    internal static string AssemblyFile(string name) => $"System.Windows.Forms.{name}.dll";

    /// <summary>See <see cref="WebViewNeedsX11"/>: probes the files next to the application and the native libraries.</summary>
    private static bool DefaultWebViewNeedsX11()
    {
        // Assembly.Load, not a file check: a single-file application carries the assembly inside its bundle.
        try
        {
            Assembly.Load(new AssemblyName("System.Windows.Forms.WebView.Linux"));
        }
        catch (Exception e) when (e is FileNotFoundException or FileLoadException or BadImageFormatException)
        {
            return false;
        }

        bool wpe = CanLoad("libWPEWebKit-2.0.so.1") && CanLoad("libWPEBackend-fdo-1.0.so.1");
        return !wpe && CanLoad("libwebkitgtk-6.0.so.4");

        static bool CanLoad(string library)
        {
            if (!System.Runtime.InteropServices.NativeLibrary.TryLoad(library, out nint handle))
            {
                return false;
            }

            System.Runtime.InteropServices.NativeLibrary.Free(handle);
            return true;
        }
    }

    /// <summary>A backend's reason, without its own "WinForms-NT: " prefix and final period, to quote in a sentence.</summary>
    private static string Reason(Exception e)
    {
        string text = e.Message.Trim();
        text = text.StartsWith("WinForms-NT: ", StringComparison.Ordinal) ? text["WinForms-NT: ".Length..] : text;
        return text.TrimEnd('.');
    }

    private static OperatingSystemKind CurrentSystem()
        => OperatingSystem.IsBrowser() ? OperatingSystemKind.Browser
            : OperatingSystem.IsAndroid() ? OperatingSystemKind.Android
            : OperatingSystem.IsMacCatalyst() ? OperatingSystemKind.MacCatalyst
            : OperatingSystem.IsIOS() ? OperatingSystemKind.IOS
            : OperatingSystem.IsMacOS() ? OperatingSystemKind.MacOS
            : OperatingSystem.IsWindows() ? OperatingSystemKind.Windows
            : OperatingSystem.IsLinux() ? OperatingSystemKind.Linux
            : OperatingSystem.IsFreeBSD() ? OperatingSystemKind.FreeBSD
            : OperatingSystemKind.Other;

    /// <summary>
    ///  The backend of the assembly System.Windows.Forms.&lt;Name&gt; (its WinFormsPlatformAttribute), or null: an assembly
    ///  the application references, or one only copied next to it (then not in its deps.json), loaded from there into
    ///  the load context of System.Windows.Forms.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "A backend loaded from the application's folder is the application's; a trimmed application references its backends.")]
    [return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
    internal static Type? FindBackendType(string name)
    {
        Assembly assembly;
        try
        {
            assembly = Assembly.Load(new AssemblyName("System.Windows.Forms." + name));
        }
        catch (FileNotFoundException) when (Path.Combine(AppContext.BaseDirectory, AssemblyFile(name)) is { } path && File.Exists(path))
        {
            try
            {
                Runtime.Loader.AssemblyLoadContext context = Runtime.Loader.AssemblyLoadContext.GetLoadContext(typeof(NTPlatformSelection).Assembly)
                    ?? Runtime.Loader.AssemblyLoadContext.Default;
                assembly = context.LoadFromAssemblyPath(path);
            }
            catch (Exception e) when (e is FileNotFoundException or FileLoadException or BadImageFormatException)
            {
                return null;
            }
        }
        catch (Exception e) when (e is FileNotFoundException or FileLoadException or BadImageFormatException)
        {
            return null;
        }

        return assembly.GetCustomAttribute<WinFormsPlatformAttribute>()?.PlatformType;
    }

    /// <summary>
    ///  The type named by an assembly-qualified name: from an assembly the application references, or only copied next
    ///  to it (then not in its deps.json), loaded from there.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2057", Justification = "The type an application names (its backend) is kept by the application.")]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "As above: a backend loaded from the application's folder is the application's.")]
    [UnconditionalSuppressMessage("Trimming", "IL2073", Justification = "As above: a kept backend type keeps its public parameterless constructor.")]
    [return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
    internal static Type? FindExternalBackendType(string assemblyQualifiedName)
    {
        try
        {
            if (Type.GetType(assemblyQualifiedName, throwOnError: false) is { } type)
            {
                return type;
            }

            if (assemblyQualifiedName.Split(',', 2) is [string typeName, string assemblyName]
                && Path.Combine(AppContext.BaseDirectory, assemblyName.Trim() + ".dll") is { } path && File.Exists(path))
            {
                return Runtime.Loader.AssemblyLoadContext.Default.LoadFromAssemblyPath(path).GetType(typeName.Trim(), throwOnError: false);
            }
        }
        catch (Exception e) when (e is FileNotFoundException or FileLoadException or BadImageFormatException or ArgumentException)
        {
        }

        return null;
    }
}
