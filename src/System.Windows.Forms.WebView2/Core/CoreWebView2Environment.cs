// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;

namespace Microsoft.Web.WebView2.Core;

/// <summary>
///  The browser environment of WebView2 controls. On WinForms-NT the engine is the one of the platform
///  (<c>IPlatformWebView</c>: WebView2 on Windows, WKWebView on macOS, WebKitGTK on Linux): the environment keeps its
///  options and reports the engine version once a control using it created its view. Members that only make sense for
///  Microsoft's Edge runtime are inert or throw <see cref="NotSupportedException"/> (see docs/WEBVIEW2.md).
/// </summary>
public class CoreWebView2Environment
{
    private static string? s_lastBrowserVersion;
    private string? _browserVersion;

    private CoreWebView2Environment(string? browserExecutableFolder, string? userDataFolder, CoreWebView2EnvironmentOptions? options)
    {
        BrowserExecutableFolder = browserExecutableFolder ?? string.Empty;
        UserDataFolder = userDataFolder ?? DefaultUserDataFolder();
        Options = options ?? new CoreWebView2EnvironmentOptions();
    }

    /// <summary>
    ///  Creates an environment. <paramref name="browserExecutableFolder"/> is ignored (the platform engine is used);
    ///  <paramref name="userDataFolder"/> and <paramref name="options"/> are kept.
    /// </summary>
    public static Task<CoreWebView2Environment> CreateAsync(string? browserExecutableFolder = null, string? userDataFolder = null, CoreWebView2EnvironmentOptions? options = null)
        => Task.FromResult(new CoreWebView2Environment(browserExecutableFolder, userDataFolder, options));

    /// <summary>
    ///  The version of the engine: known once a control of this environment created its engine view (before that, the
    ///  version of the last engine created in the process, or <c>0.0.0.0</c>).
    /// </summary>
    public string BrowserVersionString => _browserVersion ?? s_lastBrowserVersion ?? "0.0.0.0";

    /// <summary>The user data folder given to <see cref="CreateAsync"/> (informational: each engine keeps its own data).</summary>
    public string UserDataFolder { get; }

    /// <summary>Microsoft's crash dump folder; empty.</summary>
    public string FailureReportFolderPath => string.Empty;

    internal string BrowserExecutableFolder { get; }

    internal CoreWebView2EnvironmentOptions Options { get; }

    /// <summary>Never raised (the platform engines update with the operating system).</summary>
    public event EventHandler<object>? NewBrowserVersionAvailable
    {
        add { }
        remove { }
    }

    /// <summary>The version of the engine (see <see cref="BrowserVersionString"/>); never throws.</summary>
    public static string GetAvailableBrowserVersionString(string? browserExecutableFolder = null) => s_lastBrowserVersion ?? "0.0.0.0";

    /// <summary>Compares two version strings (<c>a.b.c.d</c>): negative, zero or positive.</summary>
    public static int CompareBrowserVersions(string version1, string version2)
    {
        static Version Parse(string value)
        {
            string number = value.Split(' ')[0];
            return Version.TryParse(number, out Version? v) ? v : new Version(0, 0);
        }

        return Parse(version1).CompareTo(Parse(version2));
    }

    /// <summary>Creates the options of a controller (profile name, InPrivate mode, script locale).</summary>
    public CoreWebView2ControllerOptions CreateCoreWebView2ControllerOptions() => new();

    /// <summary>Not supported: WinForms-NT has no native window handles. Use the <c>WebView2</c> control.</summary>
    public Task<CoreWebView2Controller> CreateCoreWebView2ControllerAsync(IntPtr ParentWindow)
        => throw new NotSupportedException("WinForms-NT has no native window handles: host web content with the WebView2 control (Microsoft.Web.WebView2.WinForms.WebView2).");

    /// <summary>Not supported (see <see cref="CreateCoreWebView2ControllerAsync(IntPtr)"/>).</summary>
    public Task<CoreWebView2Controller> CreateCoreWebView2ControllerAsync(IntPtr ParentWindow, CoreWebView2ControllerOptions options)
        => CreateCoreWebView2ControllerAsync(ParentWindow);

    /// <summary>Records the version of an engine created with this environment.</summary>
    internal void ReportEngineVersion(Version version)
    {
        if (version.Major > 0 || version.Minor > 0)
        {
            string text = version.ToString();
            _browserVersion = text;
            s_lastBrowserVersion = text;
        }
    }

    private static string DefaultUserDataFolder()
    {
        string name = Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? "app");
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), name + ".WebView2");
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"CoreWebView2Environment {BrowserVersionString}");
}

/// <summary>The options of <see cref="CoreWebView2Environment.CreateAsync"/>: kept, informational on WinForms-NT.</summary>
public class CoreWebView2EnvironmentOptions
{
    public CoreWebView2EnvironmentOptions(
        string? additionalBrowserArguments = null,
        string? language = null,
        string? targetCompatibleBrowserVersion = null,
        bool allowSingleSignOnUsingOSPrimaryAccount = false,
        IReadOnlyList<CoreWebView2CustomSchemeRegistration>? customSchemeRegistrations = null)
    {
        AdditionalBrowserArguments = additionalBrowserArguments ?? string.Empty;
        Language = language ?? string.Empty;
        TargetCompatibleBrowserVersion = targetCompatibleBrowserVersion ?? string.Empty;
        AllowSingleSignOnUsingOSPrimaryAccount = allowSingleSignOnUsingOSPrimaryAccount;
        CustomSchemeRegistrations = customSchemeRegistrations ?? [];
    }

    public string AdditionalBrowserArguments { get; set; }

    public string Language { get; set; }

    public string TargetCompatibleBrowserVersion { get; set; }

    public bool AllowSingleSignOnUsingOSPrimaryAccount { get; set; }

    public bool ExclusiveUserDataFolderAccess { get; set; }

    public bool IsCustomCrashReportingEnabled { get; set; }

    public bool EnableTrackingPrevention { get; set; } = true;

    public bool AreBrowserExtensionsEnabled { get; set; }

    public IReadOnlyList<CoreWebView2CustomSchemeRegistration> CustomSchemeRegistrations { get; }
}

/// <summary>A custom scheme registration (kept; the engines of WinForms-NT do not serve custom schemes).</summary>
public class CoreWebView2CustomSchemeRegistration
{
    public CoreWebView2CustomSchemeRegistration(string schemeName) => SchemeName = schemeName;

    public string SchemeName { get; }

    public bool TreatAsSecure { get; set; }

    public bool HasAuthorityComponent { get; set; }

    public string[] AllowedOrigins { get; set; } = [];
}

/// <summary>The options of a controller (<see cref="CoreWebView2Environment.CreateCoreWebView2ControllerOptions"/>).</summary>
public class CoreWebView2ControllerOptions
{
    internal CoreWebView2ControllerOptions()
    {
    }

    /// <summary>Kept; the engines of WinForms-NT have one profile per process.</summary>
    public string ProfileName { get; set; } = string.Empty;

    /// <summary>Kept; not applied.</summary>
    public bool IsInPrivateModeEnabled { get; set; }

    /// <summary>Kept; not applied.</summary>
    public string ScriptLocale { get; set; } = string.Empty;

    public bool AllowHostInputProcessing { get; set; }
}

/// <summary>
///  Microsoft's controller of a WebView2 in a native window. WinForms-NT has no native windows: no instance is ever
///  created (<see cref="CoreWebView2Environment.CreateCoreWebView2ControllerAsync(IntPtr)"/> throws); the type exists
///  for source compatibility.
/// </summary>
public sealed class CoreWebView2Controller
{
    private CoreWebView2Controller()
    {
    }

    public CoreWebView2 CoreWebView2 => throw new NotSupportedException();
}
