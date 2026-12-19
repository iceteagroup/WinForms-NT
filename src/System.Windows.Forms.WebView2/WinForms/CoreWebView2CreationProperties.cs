// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using Microsoft.Web.WebView2.Core;

namespace Microsoft.Web.WebView2.WinForms;

/// <summary>
///  The properties used to create the environment of a <see cref="WebView2"/> control when it initializes implicitly
///  (setting <see cref="WebView2.Source"/>) or with <c>EnsureCoreWebView2Async(null)</c>. They must be set before the
///  initialization starts. On WinForms-NT they are kept and informational (see docs/WEBVIEW2.md).
/// </summary>
[TypeConverter(typeof(ExpandableObjectConverter))]
public class CoreWebView2CreationProperties
{
    public string? BrowserExecutableFolder { get; set; }

    public string? UserDataFolder { get; set; }

    public string? Language { get; set; }

    public string? AdditionalBrowserArguments { get; set; }

    public string? ProfileName { get; set; }

    public bool? IsInPrivateModeEnabled { get; set; }

    public bool? AreBrowserExtensionsEnabled { get; set; }

    public string? ScriptLocale { get; set; }

    internal Task<CoreWebView2Environment> CreateEnvironmentAsync()
    {
        CoreWebView2EnvironmentOptions options = new(AdditionalBrowserArguments, Language)
        {
            AreBrowserExtensionsEnabled = AreBrowserExtensionsEnabled ?? false,
        };
        return CoreWebView2Environment.CreateAsync(BrowserExecutableFolder, UserDataFolder, options);
    }

    internal CoreWebView2ControllerOptions CreateCoreWebView2ControllerOptions(CoreWebView2Environment environment)
    {
        CoreWebView2ControllerOptions options = environment.CreateCoreWebView2ControllerOptions();
        options.ProfileName = ProfileName ?? string.Empty;
        options.IsInPrivateModeEnabled = IsInPrivateModeEnabled ?? false;
        options.ScriptLocale = ScriptLocale ?? string.Empty;
        return options;
    }
}
