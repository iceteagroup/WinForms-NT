// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;

namespace System.Windows.Forms.Platform.Browser;

/// <summary>The page the application runs in (<see cref="Forms.Browser"/>): its JavaScript, called directly.</summary>
internal sealed class BrowserPage : IPlatformBrowser
{
    /// <summary>Whether the page's primary pointer is coarse now (a phone, a tablet).</summary>
    public bool IsTouchUserInterface => BrowserInterop.ScreenInfo()[5] != 0;

    /// <summary>A screen reader reads the focused text box from the page's text field.</summary>
    public bool NeedsTextMirror => BrowserAccessibility.Enabled;

    public BrowserInfo Info
    {
        get
        {
            using JsonDocument json = JsonDocument.Parse(BrowserInterop.BrowserInfo());
            return BrowserInfo.FromJson(json.RootElement);
        }
    }

    /// <summary>The runtime's culture, which .NET for WebAssembly takes from the browser.</summary>
    public System.Globalization.CultureInfo? Culture => Info.Culture() ?? System.Globalization.CultureInfo.CurrentCulture;

    /// <summary>The runtime's local time zone, which .NET for WebAssembly takes from the browser.</summary>
    public TimeZoneInfo? TimeZone => Info.FindTimeZone() ?? TimeZoneInfo.Local;

    public async Task<string?> EvalAsync(string script)
    {
        try
        {
            return await BrowserInterop.EvalScript(script).ConfigureAwait(true);
        }
        catch (JSException ex)
        {
            throw new BrowserScriptException(ex.Message);
        }
    }

    public void Download(string fileName, byte[] data, string contentType) => BrowserInterop.Download(fileName, data, contentType);

    public string? GetStorageItem(string key) => BrowserInterop.StorageGet(key);

    public void SetStorageItem(string key, string? value) => BrowserInterop.StorageSet(key, value);

    public IReadOnlyList<string> StorageKeys => BrowserInterop.StorageKeys();
}
