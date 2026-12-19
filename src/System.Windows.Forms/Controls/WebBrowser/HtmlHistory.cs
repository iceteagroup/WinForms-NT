// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Text.Json;

namespace System.Windows.Forms;

/// <summary>The navigation history of the window of an <see cref="HtmlDocument"/> (<c>window.history</c>).</summary>
public sealed class HtmlHistory : IDisposable
{
    private readonly HtmlDocument _document;
    private bool _disposed;

    internal HtmlHistory(HtmlDocument document) => _document = document;

    public void Dispose() => _disposed = true;

    public int Length
        => !_disposed && _document.Dom(new() { ["op"] = "history", ["n"] = "length" }) is { ValueKind: JsonValueKind.Number } v ? v.GetInt32() : 0;

    public void Back(int numberBack)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(numberBack);
        if (numberBack > 0)
        {
            Go(-numberBack);
        }
    }

    public void Forward(int numberForward)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(numberForward);
        if (numberForward > 0)
        {
            Go(numberForward);
        }
    }

    public void Go(Uri url) => Go(url.ToString());

    /// <summary>Navigates to <paramref name="urlString"/>.</summary>
    public void Go(string urlString)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _document.Browser.Navigate(urlString);
    }

    public void Go(int relativePosition)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        WebBrowser browser = _document.Browser;

        // Single steps go through the control so that the engine history and CanGoBack/Forward stay in sync.
        if (relativePosition == -1)
        {
            browser.GoBack();
        }
        else if (relativePosition == 1)
        {
            browser.GoForward();
        }
        else if (relativePosition != 0)
        {
            _document.Dom(new() { ["op"] = "history", ["n"] = "go", ["v"] = relativePosition });
        }
        else
        {
            browser.Refresh();
        }
    }

    /// <summary>The MSHTML history object: not available on WinForms-NT.</summary>
    public object DomHistory => throw new PlatformNotSupportedException();
}
