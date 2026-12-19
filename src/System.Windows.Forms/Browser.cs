// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>
///  The web page the application is shown in: with the browser backend (WebAssembly, the application runs in the page)
///  and with the remote backend (the application runs on a server, the page shows it), the same code works in both.
///  Elsewhere (desktop, mobile) <see cref="IsAvailable"/> is <see langword="false"/>, the information is empty and the
///  methods throw <see cref="PlatformNotSupportedException"/>.
/// </summary>
/// <remarks>
///  Features of the device (open a link, share, location, vibration, preferences...) are in
///  <see cref="Devices.Device"/>, which the browser backends implement with the browser's APIs, so the same code also
///  runs on Android and iOS. What only a remote application decides (uploads, downloads, the clipboard) is in
///  <c>Remote</c> (System.Windows.Forms.Remote), what only a WebAssembly application decides in
///  <c>BrowserApplication</c>.
/// </remarks>
public static class Browser
{
    private static IPlatformBrowser? Page => NTPlatform.Current.Browser;

    /// <summary>Whether the application is shown in a web page.</summary>
    public static bool IsAvailable => Page is not null;

    /// <summary>What the browser says about itself and the page (<see cref="BrowserInfo.Empty"/> outside a browser).</summary>
    public static BrowserInfo Info => Page?.Info ?? BrowserInfo.Empty;

    /// <summary>The browser's user agent string, or empty.</summary>
    public static string UserAgent => Info.UserAgent;

    /// <summary>The address of the page, or empty.</summary>
    public static string Url => Info.Url;

    /// <summary>The parameters of the page's address (its query string), or none.</summary>
    public static IReadOnlyDictionary<string, string> QueryParameters
    {
        get
        {
            Dictionary<string, string> result = new(StringComparer.Ordinal);
            if (Uri.TryCreate(Url, UriKind.Absolute, out Uri? uri) && uri.Query.Length > 1)
            {
                foreach (string pair in uri.Query[1..].Split('&', StringSplitOptions.RemoveEmptyEntries))
                {
                    int equals = pair.IndexOf('=');
                    string key = Uri.UnescapeDataString((equals < 0 ? pair : pair[..equals]).Replace('+', ' '));
                    string value = equals < 0 ? "" : Uri.UnescapeDataString(pair[(equals + 1)..].Replace('+', ' '));
                    result.TryAdd(key, value);
                }
            }

            return result;
        }
    }

    /// <summary>The culture of the user's preferred language in the browser, or <see langword="null"/>.</summary>
    public static CultureInfo? Culture => Page?.Culture;

    /// <summary>The browser's time zone, or <see langword="null"/> (unknown here, or not in a browser).</summary>
    public static TimeZoneInfo? TimeZone => Page?.TimeZone;

    /// <summary>
    ///  Runs JavaScript in the page, in its global scope (an indirect <c>eval</c>), and returns the value of its last
    ///  statement as JSON (<c>JSON.stringify</c>; awaited first when it is a promise), or <see langword="null"/> for
    ///  <c>undefined</c>. For example <c>await Browser.EvalAsync("navigator.onLine")</c> is <c>"true"</c>. With the
    ///  remote backend the script runs in the user's browser and the result comes back over the connection.
    /// </summary>
    /// <exception cref="BrowserScriptException">The script threw, or its value cannot be serialized (the task faults).</exception>
    /// <exception cref="PlatformNotSupportedException">The application is not shown in a web page.</exception>
    public static Task<string?> EvalAsync(string script)
    {
        ArgumentNullException.ThrowIfNull(script);
        return (Page ?? throw NotInBrowser()).EvalAsync(script);
    }

    /// <summary>
    ///  The application's part of the page's <c>localStorage</c>: kept by the user's browser for the site (not by the
    ///  server), separately for each application path. <see cref="Devices.Device.Preferences"/> keeps its values there in
    ///  a browser. With the remote backend the server keeps a copy for the session (what the page had when it connected,
    ///  then the application's changes, which are written in the page); the page's values must fit in 48 KB.
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">The application is not shown in a web page.</exception>
    public static BrowserStorage Storage => s_storage ??= new BrowserStorage();

    private static BrowserStorage? s_storage;

    internal static IPlatformBrowser Required => Page ?? throw NotInBrowser();

    /// <summary>Downloads <paramref name="data"/> in the browser as a file named <paramref name="fileName"/>.</summary>
    /// <exception cref="PlatformNotSupportedException">The application is not shown in a web page.</exception>
    public static void Download(string fileName, byte[] data, string contentType = "application/octet-stream")
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        ArgumentNullException.ThrowIfNull(data);
        (Page ?? throw NotInBrowser()).Download(Path.GetFileName(fileName), data, contentType);
    }

    private static PlatformNotSupportedException NotInBrowser()
        => new("WinForms-NT: the application is not shown in a web page (Browser.IsAvailable is false).");
}

/// <summary>The application's part of the page's <c>localStorage</c> (<see cref="Browser.Storage"/>).</summary>
public sealed class BrowserStorage
{
    internal BrowserStorage()
    {
    }

    /// <summary>Gets or sets the value of <paramref name="key"/>; null when absent, and setting null removes it.</summary>
    public string? this[string key]
    {
        get => Browser.Required.GetStorageItem(key);
        set => Browser.Required.SetStorageItem(key, value);
    }

    /// <summary>The keys.</summary>
    public IReadOnlyList<string> Keys => Browser.Required.StorageKeys;

    /// <summary>Whether <paramref name="key"/> has a value.</summary>
    public bool ContainsKey(string key) => this[key] is not null;

    /// <summary>Removes <paramref name="key"/>.</summary>
    public void Remove(string key) => this[key] = null;

    /// <summary>Removes every key of the application.</summary>
    public void Clear()
    {
        foreach (string key in Keys.ToList())
        {
            Remove(key);
        }
    }
}
