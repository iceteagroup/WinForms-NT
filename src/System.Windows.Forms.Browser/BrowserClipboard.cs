// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform.Browser;

/// <summary>
///  The clipboard in a page. The browser's clipboard is asynchronous and only reachable during a user gesture, while
///  <see cref="Clipboard"/> is synchronous, so the content is mirrored: what WinForms copies is kept here and written
///  to the system clipboard with the asynchronous Clipboard API (from the key or menu click that copied, which is
///  still a user activation); what the user pastes from other applications arrives with the page's paste event, which
///  updates the mirror before the paste key (Ctrl+V, Shift+Insert) reaches the controls (winforms-nt.js holds it).
///  Images, HTML and RTF stay in the application (images are also written to the system clipboard as PNG).
/// </summary>
internal sealed class BrowserClipboard : IPlatformClipboard, INTClipboardRefresh
{
    private PlatformDataContent _content = new();
    private string? _systemText;
    private List<Action>? _afterRefresh;

    /// <summary>The text of the system clipboard, from a paste event (or a permitted read).</summary>
    internal void OnSystemText(string text)
    {
        if (text.Length > 0 && text != _content.Text)
        {
            _systemText = text;
            _content = new PlatformDataContent { Text = text };
        }

        if (_afterRefresh is { } pending)
        {
            _afterRefresh = null;
            foreach (Action action in pending)
            {
                action();
            }
        }
    }

    /// <summary>
    ///  A paste from a menu (no paste event): reads the system clipboard with the Clipboard API (the browser may ask
    ///  the user, from the click that chose the item), then pastes. A refused read answers with no text, which pastes
    ///  what the page saw last.
    /// </summary>
    public void RefreshThen(Action then)
    {
        bool reading = _afterRefresh is not null;
        (_afterRefresh ??= []).Add(then);
        if (!reading)
        {
            BrowserInterop.ClipboardRefresh();
        }
    }

    public void SetContent(PlatformDataContent content)
    {
        _content = content;
        if (content.Text is not null)
        {
            BrowserInterop.ClipboardWriteText(content.Text);
        }
        else if (content.Png is not null)
        {
            BrowserInterop.ClipboardWritePng(content.Png);
        }
    }

    public bool? IsOwnedByApplication => _systemText is null || _systemText != _content.Text ? true : false;

    public IReadOnlyList<string>? GetFileDropList() => _content.Files;

    public string? GetHtml() => _content.Html;

    public string? GetRtf() => _content.Rtf;

    public string? GetText() => _content.Text;

    public void SetText(string text) => SetContent(new PlatformDataContent { Text = text });

    public bool ContainsText() => !string.IsNullOrEmpty(_content.Text);

    public byte[]? GetImage() => _content.Png;

    public void SetImage(byte[] png) => SetContent(new PlatformDataContent { Png = png });

    public void Clear() => _content = new PlatformDataContent();
}
