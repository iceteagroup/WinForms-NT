// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform.Remote;

/// <summary>
///  The clipboard in a page. The browser's clipboard is asynchronous and only reachable during a user gesture, while
///  <see cref="Clipboard"/> is synchronous, so the content is mirrored: what WinForms copies is kept here and written
///  to the system clipboard with the asynchronous Clipboard API (from the key or menu click that copied, which is
///  still a user activation); what the user pastes from other applications arrives with the page's paste event, which
///  updates the mirror before the paste key (Ctrl+V, Shift+Insert) reaches the controls (winforms-nt.js holds it).
///  A paste without that key (Edit > Paste, a context menu, a button: <see cref="Clipboard"/> read in an event handler)
///  reads the browser's clipboard first when it may have changed since the page last saw it (the page lost the focus:
///  the user may have copied in another application), with the asynchronous Clipboard API: the browser asks the user
///  for the permission once, and without it the mirror is what the paste gets. Images, HTML and RTF stay in the
///  application (images are also written to the system clipboard as PNG).
/// </summary>
internal sealed class RemoteClipboard : IPlatformClipboard
{
    private PlatformDataContent _content = new();
    private string? _systemText;
    private bool _stale = true;
    private long _lastRead;

    /// <summary>
    ///  Reads the browser's clipboard: <see cref="RemoteHost.ReadClipboard"/>, or null (tests). The platform sets it to
    ///  the host's.
    /// </summary>
    internal Func<string?>? ReadSystemText { get; set; }

    /// <summary>
    ///  The browser's clipboard may hold something else than the page saw last: the page lost the focus and got it back
    ///  (the platform), or it never saw it (the start). The next read of the clipboard reads the browser's first.
    /// </summary>
    internal void MarkStale() => _stale = true;

    // A read outside a paste key: the browser's clipboard, if it may have changed (at most one attempt per second while
    // it fails: WinForms-NT reads the clipboard several times for one paste).
    private void Refresh()
    {
        if (!_stale || ReadSystemText is not { } read || Environment.TickCount64 - _lastRead < 1000)
        {
            return;
        }

        _lastRead = Environment.TickCount64;
        if (read() is { } text)
        {
            _stale = false;
            OnSystemText(text);
        }
    }

    /// <summary>The text of the system clipboard, from a paste event (or a permitted read).</summary>
    internal void OnSystemText(string text)
    {
        _stale = false;
        if (text.Length == 0 || text == _content.Text)
        {
            return;
        }

        _systemText = text;
        _content = new PlatformDataContent { Text = text };
    }

    public void SetContent(PlatformDataContent content)
    {
        // What Forms.Remote.WritingClipboard refuses stays here: a paste inside the application still gets it.
        _content = content;
        _stale = false;
        if (content.Text is not null)
        {
            if (Forms.Remote.AllowClipboard(content.Text, image: false))
            {
                RemoteInterop.ClipboardWriteText(content.Text);
            }
        }
        else if (content.Png is not null && Forms.Remote.AllowClipboard(null, image: true))
        {
            RemoteInterop.ClipboardWritePng(content.Png);
        }
    }

    public bool? IsOwnedByApplication
    {
        get
        {
            Refresh();
            return _systemText is null || _systemText != _content.Text;
        }
    }

    public IReadOnlyList<string>? GetFileDropList() => _content.Files;

    public string? GetHtml() => _content.Html;

    public string? GetRtf() => _content.Rtf;

    public string? GetText()
    {
        Refresh();
        return _content.Text;
    }

    public void SetText(string text) => SetContent(new PlatformDataContent { Text = text });

    public bool ContainsText()
    {
        Refresh();
        return !string.IsNullOrEmpty(_content.Text);
    }

    public byte[]? GetImage() => _content.Png;

    public void SetImage(byte[] png) => SetContent(new PlatformDataContent { Png = png });

    public void Clear() => _content = new PlatformDataContent();
}
