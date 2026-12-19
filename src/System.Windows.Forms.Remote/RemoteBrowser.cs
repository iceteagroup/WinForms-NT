// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;

namespace System.Windows.Forms.Platform.Remote;

/// <summary>
///  The page of the remote backend (<see cref="Forms.Browser"/>): what its hello said, scripts run in it over the
///  connection, downloads (unless <see cref="Forms.Remote.Downloading"/> refuses them).
/// </summary>
internal sealed class RemoteBrowser : IPlatformBrowser
{
    /// <inheritdoc/>
    public bool IsTouchUserInterface => Forms.Remote.IsTouchUserInterface;

    public BrowserInfo Info => RemoteInterop.Remote?.Browser ?? BrowserInfo.Empty;

    /// <summary>
    ///  The culture of the browser's languages, with its hour cycle (it is the application's culture from the start,
    ///  unless <c>WINFORMS_NT_REMOTE_CULTURE=server</c>).
    /// </summary>
    public CultureInfo? Culture => RemoteInterop.Remote?.Locale?.CreateCulture();

    /// <summary>
    ///  The browser's time zone, or null when the server does not know it. On Linux and macOS it is also the
    ///  application's <see cref="TimeZoneInfo.Local"/> (through <c>TZ</c>, set when the platform starts); on Windows the
    ///  local time zone stays the server's.
    /// </summary>
    public TimeZoneInfo? TimeZone => RemoteInterop.Remote?.Locale?.FindTimeZone();

    public Task<string?> EvalAsync(string script)
        => RemoteInterop.Remote?.EvalAsync(script) ?? Task.FromException<string?>(new InvalidOperationException("WinForms-NT: no page is connected."));

    public void Download(string fileName, byte[] data, string contentType) => Forms.Remote.SendDownload(fileName, data, contentType);

    public string? GetStorageItem(string key) => RemoteInterop.Remote?.GetStorageItem(key);

    public void SetStorageItem(string key, string? value) => RemoteInterop.Remote?.SetStorageItem(key, value);

    public IReadOnlyList<string> StorageKeys => RemoteInterop.Remote?.StorageKeys ?? [];
}
