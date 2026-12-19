// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Devices;

namespace System.Windows.Forms.Platform.Browser;

/// <summary>
///  The device features of a page: the browser's file pickers for <see cref="OpenFileDialog"/> and
///  <see cref="SaveFileDialog"/>, and the modules of <see cref="WebDeviceModules"/> (links, sharing, location, vibration,
///  preferences in the browser's storage, SMS).
/// </summary>
internal sealed class BrowserDevice : IPlatformDevice
{
    private readonly BrowserFilePicker _filePicker;
    private readonly WebDeviceModules _web;

    internal BrowserDevice(BrowserPlatform platform)
    {
        _filePicker = new BrowserFilePicker(platform);
        _web = new WebDeviceModules(platform, platform.Browser!);
    }

    // The modules of a web page (WebDeviceModules), shared with the remote backend.
    public IPlatformLauncher? Launcher => _web.Launcher;

    public IPlatformSharing? Sharing => _web.Sharing;

    public IPlatformGeolocation? Geolocation => _web.Geolocation;

    public IPlatformVibration? Vibration => _web.Vibration;

    public IPlatformHapticFeedback? HapticFeedback => _web.HapticFeedback;

    public IPlatformPreferences? Preferences => _web.Preferences;

    public IPlatformSms? Sms => _web.Sms;

    public IPlatformSensors? Sensors => _web.Sensors;

    public IPlatformDateTimePicker? DateTimePicker => _web.DateTimePicker;

    /// <summary>
    ///  The browser's file chooser, only while the page has a user activation (the click or key that opened the dialog):
    ///  the browser refuses to show it otherwise, and the dialogs then show the managed file dialog over the in-memory
    ///  file system (a dialog opened by a timer or by automation).
    /// </summary>
    public IPlatformFilePicker? FilePicker => BrowserInterop.HasUserActivation() ? _filePicker : null;
}

/// <summary>
///  <see cref="OpenFileDialog"/> shows the browser's file chooser (&lt;input type="file"&gt;); the chosen files are copied
///  into the runtime's in-memory file system, so <see cref="FileDialog.FileName"/> is an ordinary path.
///  <see cref="SaveFileDialog"/> gives a path in that file system; once the application has written the file (the next
///  idle time with the file present and closed), the browser downloads it under the chosen name. The dialogs block
///  like on the desktop (the loop waits through JSPI until the chooser answers).
/// </summary>
internal sealed class BrowserFilePicker : IPlatformFilePicker
{
    private readonly BrowserPlatform _platform;

    internal BrowserFilePicker(BrowserPlatform platform) => _platform = platform;

    public Task<IReadOnlyList<FileResult>?> OpenAsync(PlatformFileOpenRequest request)
    {
        TaskCompletionSource<IReadOnlyList<FileResult>?> done = new();
        string accept = string.Join(",", request.ContentTypes.Where(t => t != "*/*"));
        _platform.PickFiles(accept, request.Multiple, paths => done.TrySetResult(paths is null ? null : [.. paths.Select(p => new FileResult(p))]));
        return done.Task;
    }

    public Task<FileResult?> SaveAsync(PlatformFileSaveRequest request)
    {
        string folder = Path.Combine(Path.GetTempPath(), "winforms-nt-save", Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        string name = string.IsNullOrEmpty(request.SuggestedName) ? "download" : Path.GetFileName(request.SuggestedName);
        string path = Path.Combine(folder, name);
        _platform.DownloadWhenWritten(path, request.ContentType);
        return Task.FromResult<FileResult?>(new FileResult(path, request.ContentType, name));
    }

    public Task<FileResult?> PickFolderAsync(string? title) => Task.FromResult<FileResult?>(null);
}
