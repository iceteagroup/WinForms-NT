// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Globalization;

using System.Windows.Forms.Platform.Remote;

namespace System.Windows.Forms;

/// <summary>
///  What an application shown in a browser by the remote backend (docs/REMOTE.md) may want to know or decide. An
///  unmodified application needs none of it: the defaults, and the environment variables winforms-nt serve passes, are what a
///  published application wants.
/// </summary>
/// <remarks>
///  The events let the application see and refuse what goes between the server and its user's computer: files
///  uploaded (picked in an open dialog, dropped on a window), files downloaded (saved through a save dialog), links
///  opened in the browser, text and images written to the browser's clipboard. Everything is allowed unless a handler
///  sets <see cref="CancelEventArgs.Cancel"/>; a handler that throws refuses (the exception is logged). They are raised
///  on the UI thread, before anything is written or sent.
/// </remarks>
public static class Remote
{
    /// <summary>
    ///  Gets or sets whether the application's main form is the page (the default): it fills the browser's viewport and
    ///  follows its size, without its caption and borders, and the user cannot move, resize, minimize or close it; only
    ///  code closes it (WinForms-NT's <see cref="IPlatform.MainFormIsSurface"/>). False: the main form is a window on the
    ///  page like the others, with the caption and borders WinForms-NT draws. Read when the platform is created;
    ///  <c>WINFORMS_NT_REMOTE_PAGE_MODE=0</c> turns it off.
    /// </summary>
    public static bool MainFormIsPage { get; set; } = Environment.GetEnvironmentVariable("WINFORMS_NT_REMOTE_PAGE_MODE") != "0";

    /// <summary>Gets or sets what the page shows when the application has ended.</summary>
    public static string EndPageText { get; set; } = "The application has ended. You can close this tab.";

    /// <summary>
    ///  Gets or sets whether the page behaves as a touch-first device (a phone or a tablet): scrollable controls draw
    ///  the thin indicators that appear while scrolling (<see cref="IPlatform.PrefersOverlayScrollBars"/>) and the mouse
    ///  is reported missing. Null (the default): what the browser says (its primary pointer is coarse).
    ///  <c>WINFORMS_NT_REMOTE_TOUCH_UI=1</c> or <c>0</c> forces it. Read when controls are created.
    /// </summary>
    public static bool? TouchUserInterface { get; set; } = Environment.GetEnvironmentVariable("WINFORMS_NT_REMOTE_TOUCH_UI") switch
    {
        "1" => true,
        "0" => false,
        _ => null,
    };

    /// <summary>Gets whether the page behaves as a touch-first device now (<see cref="TouchUserInterface"/>, else the browser).</summary>
    public static bool IsTouchUserInterface => TouchUserInterface ?? (RemoteInterop.Remote is { } remote && remote.ScreenInfo()[5] != 0);

    /// <summary>
    ///  Raised before files from the user's computer are written on the server. Cancelled: the open dialog is cancelled
    ///  or nothing is dropped, and the page says that the application refused the upload.
    /// </summary>
    public static event EventHandler<RemoteUploadEventArgs>? Uploading;

    /// <summary>Raised before a file is sent to the browser as a download. Cancelled: nothing is sent.</summary>
    public static event EventHandler<RemoteDownloadEventArgs>? Downloading;

    /// <summary>
    ///  Raised before a link is opened in a new tab of the browser (<c>Process.Start</c> of a URL, <c>Help</c>, a
    ///  link label). Only http, https and mailto open in any case. Cancelled: nothing opens.
    /// </summary>
    public static event EventHandler<RemoteUriEventArgs>? OpeningUri;

    /// <summary>
    ///  Raised before what the application copied is written to the browser's clipboard (the user's computer).
    ///  Cancelled: it stays on the application's clipboard (a paste inside the application still gets it).
    /// </summary>
    public static event EventHandler<RemoteClipboardEventArgs>? WritingClipboard;

    internal static bool AllowUpload(IReadOnlyList<string> names, IReadOnlyList<long> sizes) => Allow(Uploading, new RemoteUploadEventArgs(names, sizes));

    internal static bool AllowDownload(string name, long size) => Allow(Downloading, new RemoteDownloadEventArgs(name, size));

    internal static bool AllowUri(string uri) => Allow(OpeningUri, new RemoteUriEventArgs(uri));

    internal static bool AllowClipboard(string? text, bool image) => Allow(WritingClipboard, new RemoteClipboardEventArgs(text, image));

    private static bool Allow<T>(EventHandler<T>? handler, T e)
        where T : CancelEventArgs
    {
        if (handler is null)
        {
            return true;
        }

        try
        {
            handler(null, e);
            return !e.Cancel;
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            Console.Error.WriteLine($"winforms-nt: a Remote handler failed; refused: {ex}");
            return false;
        }
    }

    /// <summary>
    ///  Plays the system's beep in the browser (a short tone). <see cref="IPlatform.Beep"/> (WinForms-NT's
    ///  <c>SystemSounds</c> and message boxes) plays it too.
    /// </summary>
    public static void Beep() => RemoteInterop.Beep();

    /// <summary>Has the browser download a file, unless <see cref="Downloading"/> refuses it; false when refused.</summary>
    internal static bool SendDownload(string name, byte[] data, string contentType)
    {
        if (!AllowDownload(name, data.LongLength))
        {
            return false;
        }

        RemoteInterop.Download(name, data, contentType);
        return true;
    }

    /// <summary>
    ///  Opens a web page (http, https or mailto) in a new tab of the browser, unless <see cref="OpeningUri"/> refuses it;
    ///  <c>Process.Start</c> of a URL and <see cref="Devices.Device.Launcher"/> do the same.
    /// </summary>
    internal static void OpenUri(string uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        if (AllowUri(uri))
        {
            RemoteInterop.OpenUri(uri);
        }
    }

    /// <summary>
    ///  Turns off the browser's locale (<c>WINFORMS_NT_REMOTE_CULTURE=server</c>): the application keeps the server's
    ///  culture and time zone.
    /// </summary>
    internal const string CultureVariable = "WINFORMS_NT_REMOTE_CULTURE";

    /// <summary>Makes the browser's locale the application's (the platform starts, on the UI thread).</summary>
    internal static void ApplyLocale(RemoteHost host) => RemoteLocale.Apply(host.Locale, CultureVariable);
}

/// <summary>Files from the user's computer about to be written on the server (<see cref="Remote.Uploading"/>).</summary>
public sealed class RemoteUploadEventArgs(IReadOnlyList<string> names, IReadOnlyList<long> sizes) : CancelEventArgs
{
    /// <summary>Gets the names of the files, as on the user's computer (without folders).</summary>
    public IReadOnlyList<string> Names { get; } = names;

    /// <summary>Gets the sizes of the files, in bytes.</summary>
    public IReadOnlyList<long> Sizes { get; } = sizes;
}

/// <summary>A file about to be downloaded by the browser (<see cref="Remote.Downloading"/>).</summary>
public sealed class RemoteDownloadEventArgs(string name, long size) : CancelEventArgs
{
    /// <summary>Gets the name the browser saves the file under.</summary>
    public string Name { get; } = name;

    /// <summary>Gets the size of the file, in bytes.</summary>
    public long Size { get; } = size;
}

/// <summary>A link about to be opened in the browser (<see cref="Remote.OpeningUri"/>).</summary>
public sealed class RemoteUriEventArgs(string uri) : CancelEventArgs
{
    /// <summary>Gets the link.</summary>
    public string Uri { get; } = uri;
}

/// <summary>What the application copied, about to be written to the browser's clipboard (<see cref="Remote.WritingClipboard"/>).</summary>
public sealed class RemoteClipboardEventArgs(string? text, bool isImage) : CancelEventArgs
{
    /// <summary>Gets the text, or null for an image.</summary>
    public string? Text { get; } = text;

    /// <summary>Gets whether an image (PNG) is written instead of text.</summary>
    public bool IsImage { get; } = isImage;
}
