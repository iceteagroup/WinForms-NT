// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace Microsoft.Web.WebView2.Core;

/// <summary>
///  The settings of a <see cref="CoreWebView2"/>. Applied on WinForms-NT: <see cref="IsWebMessageEnabled"/>,
///  <see cref="AreHostObjectsAllowed"/>, <see cref="AreDefaultContextMenusEnabled"/>,
///  <see cref="AreBrowserAcceleratorKeysEnabled"/>, <see cref="UserAgent"/> and <see cref="AreDevToolsEnabled"/>; the
///  others are kept (the engines have no equivalent switch, see
///  docs/WEBVIEW2.md). They can be changed at any time, also after the initialization.
/// </summary>
public class CoreWebView2Settings
{
    private readonly CoreWebView2 _owner;
    private string? _userAgent;
    private bool _areDevToolsEnabled = true;

    internal CoreWebView2Settings(CoreWebView2 owner) => _owner = owner;

    /// <summary>Kept (the engines always run scripts).</summary>
    public bool IsScriptEnabled { get; set; } = true;

    /// <summary>Whether <c>chrome.webview.postMessage</c> and <see cref="CoreWebView2.PostWebMessageAsJson"/> deliver messages.</summary>
    public bool IsWebMessageEnabled { get; set; } = true;

    /// <summary>Kept (the engines show their own dialogs).</summary>
    public bool AreDefaultScriptDialogsEnabled { get; set; } = true;

    /// <summary>Kept (the status text is available with <see cref="CoreWebView2.StatusBarText"/>).</summary>
    public bool IsStatusBarEnabled { get; set; } = true;

    /// <summary>
    ///  Whether the developer tools are available (<see langword="true"/> by default, as in Microsoft's WebView2). Given to
    ///  the engine as soon as the control gets one, then at every change: Edge WebView2's setting of the same name (F12,
    ///  Ctrl+Shift+I, "Inspect"); WebKitGTK's and WPE WebKit's developer extras ("Inspect Element", the Web Inspector);
    ///  WKWebView's <c>isInspectable</c> (macOS 13.3 and later: Safari's Develop menu attaches).
    /// </summary>
    public bool AreDevToolsEnabled
    {
        get => _areDevToolsEnabled;
        set
        {
            _areDevToolsEnabled = value;
            _owner.ApplyDevToolsEnabled(value);
        }
    }

    /// <summary>Whether the engine shows its context menu (<see langword="false"/>: the control's <c>ContextMenuStrip</c>, if any).</summary>
    public bool AreDefaultContextMenusEnabled { get; set; } = true;

    /// <summary>Whether page script can reach the objects of <see cref="CoreWebView2.AddHostObjectToScript"/>.</summary>
    public bool AreHostObjectsAllowed { get; set; } = true;

    /// <summary>Kept.</summary>
    public bool IsZoomControlEnabled { get; set; } = true;

    /// <summary>Kept.</summary>
    public bool IsBuiltInErrorPageEnabled { get; set; } = true;

    /// <summary>
    ///  Whether the browser shortcuts (Ctrl+F, F5, Ctrl+P...) reach the engine; <see langword="false"/> keeps them from
    ///  the page (the form's shortcuts always run first).
    /// </summary>
    public bool AreBrowserAcceleratorKeysEnabled { get; set; } = true;

    /// <summary>Kept.</summary>
    public bool IsPasswordAutosaveEnabled { get; set; }

    /// <summary>Kept.</summary>
    public bool IsGeneralAutofillEnabled { get; set; } = true;

    /// <summary>Kept.</summary>
    public bool IsPinchZoomEnabled { get; set; } = true;

    /// <summary>Kept.</summary>
    public bool IsSwipeNavigationEnabled { get; set; } = true;

    /// <summary>Kept.</summary>
    public bool IsReputationCheckingRequired { get; set; } = true;

    /// <summary>Kept.</summary>
    public bool IsNonClientRegionSupportEnabled { get; set; }

    /// <summary>The user agent of the requests; empty restores the engine's default.</summary>
    public string UserAgent
    {
        get => _userAgent ?? _owner.EngineUserAgent ?? string.Empty;
        set
        {
            _userAgent = string.IsNullOrEmpty(value) ? null : value;
            _owner.ApplyUserAgent(_userAgent);
        }
    }

    internal string? CustomUserAgent => _userAgent;
}
