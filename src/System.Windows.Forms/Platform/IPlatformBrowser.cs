// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;

namespace System.Windows.Forms.Platform;

/// <summary>
///  Optional platform capability: the web page the application is shown in, for <see cref="Forms.Browser"/>. The
///  browser backend (WebAssembly: the application runs in the page) and the remote backend (the application runs on a
///  server and the page shows it) implement it; a platform returns it from <see cref="IPlatform.Browser"/>.
/// </summary>
/// <remarks>Members are called on the WinForms UI thread; <see cref="EvalAsync"/> completes from any thread.</remarks>
public interface IPlatformBrowser
{
    /// <summary>What the browser says about itself and the page (as of the page's connection, for the remote backend).</summary>
    BrowserInfo Info { get; }

    /// <summary>The culture of the browser's languages (the first one .NET knows), or <see langword="null"/>.</summary>
    CultureInfo? Culture => Info.Culture();

    /// <summary>The browser's time zone, or <see langword="null"/> when this system does not know it.</summary>
    TimeZoneInfo? TimeZone => Info.FindTimeZone();

    /// <summary>
    ///  Runs <paramref name="script"/> in the page, in its global scope (an indirect <c>eval</c>): the value of its last
    ///  statement, awaited when it is a promise, as JSON (<c>JSON.stringify</c>), or <see langword="null"/> for
    ///  <c>undefined</c>. A script that throws, or whose value cannot be serialized, faults the task with a
    ///  <see cref="BrowserScriptException"/>.
    /// </summary>
    Task<string?> EvalAsync(string script);

    /// <summary>
    ///  Gets whether the page behaves as a phone or a tablet now (its primary pointer is coarse): the drop-down of
    ///  <see cref="DateTimePicker"/> is the browser's own date and time picker there.
    /// </summary>
    bool IsTouchUserInterface => false;

    /// <summary>
    ///  Gets whether the page needs its text field over the focused text box (<see cref="IPlatformTextMirror"/>) on
    ///  every device: assistive technologies read the text and the caret from it.
    /// </summary>
    bool NeedsTextMirror => false;

    /// <summary>Downloads <paramref name="data"/> in the browser as a file named <paramref name="fileName"/>.</summary>
    void Download(string fileName, byte[] data, string contentType);

    /// <summary>
    ///  The value of <paramref name="key"/> in the application's part of the page's <c>localStorage</c> (its keys are
    ///  prefixed with the application's path, so applications of one site do not share them), or <see langword="null"/>.
    /// </summary>
    string? GetStorageItem(string key);

    /// <summary>Sets (or, with <see langword="null"/>, removes) <paramref name="key"/> in the application's <c>localStorage</c>.</summary>
    void SetStorageItem(string key, string? value);

    /// <summary>The keys of the application's <c>localStorage</c>.</summary>
    IReadOnlyList<string> StorageKeys { get; }
}
