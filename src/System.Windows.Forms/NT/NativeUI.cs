// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

/// <summary>WinForms-NT: whether a feature uses the platform's own user interface or WinForms-NT's, drawn by WinForms.</summary>
public enum NativeUIMode
{
    /// <summary>The platform's user interface where it has one, else WinForms-NT's.</summary>
    Native = 0,

    /// <summary>WinForms-NT's user interface, drawn by WinForms, everywhere.</summary>
    Nt = 1,
}

/// <summary>WinForms-NT: whose files the file dialogs of the remote backend show.</summary>
public enum NativeUIRemoteFiles
{
    /// <summary>The user's: an open dialog uploads files from the user's device, a save dialog downloads the file.</summary>
    Client = 0,

    /// <summary>The server's: WinForms-NT's own dialogs over the server's file system, for trusted users.</summary>
    Server = 1,
}

/// <summary>
///  WinForms-NT: the switches that choose between the platform's user interface and WinForms-NT's (docs/NATIVE-UI.md).
///  WinForms-NT, MAUI NT and WPF NT have the same switches. Each one is read, the first time it is used, from a
///  property set in code, else the <c>WinFormsNt.&lt;Feature&gt;</c> AppContext switch (a
///  <c>RuntimeHostConfigurationOption</c> in the project), else the <c>WINFORMSNT_&lt;FEATURE&gt;</c> environment
///  variable, else its default. The values are not case sensitive; an unknown value is the default.
/// </summary>
public static class NativeUI
{
    private const string SwitchPrefix = "WinFormsNt.";
    private const string VariablePrefix = "WINFORMSNT_";

    private static NativeUIMode? s_dialogs;
    private static NativeUIMode? s_dateTimePicker;
    private static NativeUIMode? s_textSelection;
    private static string? s_webView;
    private static NativeUIRemoteFiles? s_remoteFiles;
    private static bool? s_mcpNativeDialogs;
    private static bool? s_webViewSandbox;

    /// <summary>
    ///  The file dialogs (<see cref="OpenFileDialog"/>, <see cref="SaveFileDialog"/>, <see cref="FolderBrowserDialog"/>):
    ///  the system's own dialog (the Open, Save and folder dialogs of Windows, macOS's panels, the desktop's file chooser
    ///  on Linux through the XDG desktop portal, the document picker of Android and iOS, the browser's file chooser in the
    ///  browser and remote backends), or WinForms-NT's dialog. <c>WinFormsNt.Dialogs</c>, <c>WINFORMSNT_DIALOGS</c>; <see cref="NativeUIMode.Native"/>
    ///  by default. <see cref="CommonDialog.UseNativeDialog"/> turns it off for one dialog. Also <see cref="MessageBox"/>:
    ///  the system's message box on Windows, macOS, Android and iOS (not with a Help button), else WinForms-NT's.
    /// </summary>
    public static NativeUIMode Dialogs
    {
        get => s_dialogs ??= ReadMode("Dialogs");
        set => s_dialogs = value;
    }

    /// <summary>
    ///  The drop-down of <see cref="DateTimePicker"/>: the system date and time pickers on Android and iOS and a phone or
    ///  tablet browser's own (WebAssembly, remote), or the month calendar (always on desktops and desktop browsers).
    ///  <c>WinFormsNt.DateTimePicker</c>, <c>WINFORMSNT_DATETIMEPICKER</c>; <see cref="NativeUIMode.Native"/> by default.
    ///  <see cref="DateTimePicker.NativePicker"/> turns it off for one picker.
    /// </summary>
    public static NativeUIMode DateTimePicker
    {
        get => s_dateTimePicker ??= ReadMode("DateTimePicker");
        set => s_dateTimePicker = value;
    }

    /// <summary>
    ///  Text selection by touch: after a long press in a text box, selection handles and the system's edit menu (Android's
    ///  floating toolbar, iOS's edit menu; NTTouchSelection); in a phone or tablet browser (WebAssembly, remote), the
    ///  browser's own, on an invisible text field over the focused text box (IPlatformTextMirror); or none.
    ///  <c>WinFormsNt.TextSelection</c>, <c>WINFORMSNT_TEXTSELECTION</c>; <see cref="NativeUIMode.Native"/> by default.
    /// </summary>
    public static NativeUIMode TextSelection
    {
        get => s_textSelection ??= ReadMode("TextSelection");
        set => s_textSelection = value;
    }

    /// <summary>
    ///  The web engine of the web views: <c>Native</c> (the default: the platform's; on Linux WebKitGTK) or
    ///  <c>None</c> (no web views: the controls show that no engine is available). Names are not case-sensitive; a name a
    ///  platform does not have gives its own engine. <c>WinFormsNt.WebView</c>, <c>WINFORMSNT_WEBVIEW</c>.
    /// </summary>
    public static string WebView
    {
        get => s_webView ??= Read("WebView") is { Length: > 0 } engine ? engine : "Native";
        set => s_webView = string.IsNullOrEmpty(value) ? "Native" : value;
    }

    /// <summary>
    ///  Whether WebKitGTK, the web engine on Linux, runs web pages in its sandbox (bubblewrap): <see langword="false"/>
    ///  by default, as WebKitGTK 4.1's own default. The sandbox needs unprivileged user namespaces, which Ubuntu 24.04
    ///  does not allow: where it cannot start, the controls then show why instead of the page (docs/WEBBROWSER.md). Set
    ///  it before the first web view. The system web views of Windows, macOS, iOS and Android always have their own
    ///  sandbox. <c>WinFormsNt.WebViewSandbox</c>, <c>WINFORMSNT_WEBVIEWSANDBOX</c>.
    /// </summary>
    public static bool WebViewSandbox
    {
        get => s_webViewSandbox ??= Read("WebViewSandbox") is { } value && (value == "1" || bool.TryParse(value, out bool on) && on);
        set => s_webViewSandbox = value;
    }

    /// <summary>Whether <see cref="WebView"/> names the engine <paramref name="name"/> (not case-sensitive).</summary>
    internal static bool WebViewIs(string name) => string.Equals(WebView, name, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    ///  Whose files the file dialogs of the remote backend show: the user's (<see cref="NativeUIRemoteFiles.Client"/>,
    ///  the default: an open dialog uploads files from the user's device, a save dialog downloads the file the
    ///  application writes, a folder dialog is cancelled) or the server's (<see cref="NativeUIRemoteFiles.Server"/>,
    ///  WinForms-NT's own dialogs over the server's file system, for trusted users of an internal tool).
    ///  <c>WinFormsNt.RemoteFiles</c>, <c>WINFORMSNT_REMOTEFILES</c>.
    /// </summary>
    public static NativeUIRemoteFiles RemoteFiles
    {
        get => s_remoteFiles ??= Enum.TryParse(Read("RemoteFiles"), ignoreCase: true, out NativeUIRemoteFiles files) && Enum.IsDefined(files) ? files : NativeUIRemoteFiles.Client;
        set => s_remoteFiles = value;
    }

    /// <summary>
    ///  Whether the file dialogs keep the platform's picker while an MCP agent drives the application (docs/MCP.md): by
    ///  default (<see langword="false"/>) they show WinForms-NT's, which an agent can work.
    ///  <c>WinFormsNt.Mcp.NativeDialogs</c>, <c>WINFORMSNT_MCP_NATIVEDIALOGS</c>.
    /// </summary>
    public static bool McpNativeDialogs
    {
        get => s_mcpNativeDialogs ??= Read("Mcp.NativeDialogs") is { } value && (value == "1" || bool.TryParse(value, out bool on) && on);
        set => s_mcpNativeDialogs = value;
    }

    private static NativeUIMode ReadMode(string feature)
        => Enum.TryParse(Read(feature), ignoreCase: true, out NativeUIMode mode) && Enum.IsDefined(mode) ? mode : NativeUIMode.Native;

    /// <summary>The AppContext switch of <paramref name="feature"/>, else its environment variable.</summary>
    private static string? Read(string feature)
    {
        object? data = AppContext.GetData(SwitchPrefix + feature);
        string? value = data as string ?? (data is bool flag ? (flag ? "true" : "false") : null);
        return (value ?? Environment.GetEnvironmentVariable(VariablePrefix + feature.Replace('.', '_').ToUpperInvariant()))?.Trim();
    }
}
