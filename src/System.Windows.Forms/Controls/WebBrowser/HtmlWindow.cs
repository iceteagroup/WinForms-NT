// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Text.Json;

namespace System.Windows.Forms;

/// <summary>The window of an <see cref="HtmlDocument"/> (<c>window</c> of the page), backed by script calls.</summary>
public sealed class HtmlWindow
{
    /// <summary>The handle of the window in the DOM protocol.</summary>
    internal const int Handle = -1;

    internal HtmlWindow(HtmlDocument document) => OwnerDocument = document;

    internal HtmlDocument OwnerDocument { get; }

    private WebBrowser Browser => OwnerDocument.Browser;

    private JsonElement? Info(string name)
        => OwnerDocument.Dom(new() { ["op"] = "window", ["m"] = "info" }) is { ValueKind: JsonValueKind.Object } info
            && info.TryGetProperty(name, out JsonElement value) ? value : null;

    private int InfoInt(string name) => Info(name) is { ValueKind: JsonValueKind.Number } v ? (int)Math.Round(v.GetDouble()) : 0;

    private JsonElement? Call(string method, params object?[] args)
        => OwnerDocument.Dom(new() { ["op"] = "call", ["h"] = Handle, ["m"] = method, ["args"] = args });

    private void Set(string property, object? value) => OwnerDocument.Dom(new() { ["op"] = "set", ["h"] = Handle, ["p"] = property, ["v"] = value });

    public HtmlDocument? Document => OwnerDocument;

    /// <summary>The MSHTML window object: not available on WinForms-NT.</summary>
    public object DomWindow => throw new PlatformNotSupportedException();

    /// <summary>The frames of the window (not reached by the script bridge yet: empty).</summary>
    public HtmlWindowCollection? Frames => new([]);

    public HtmlHistory? History => new(OwnerDocument);

    public bool IsClosed => Info("closed") is { ValueKind: JsonValueKind.True };

    public string Name
    {
        get => Info("name")?.ToString() ?? string.Empty;
        set => Set("name", value);
    }

    /// <summary>The window that opened this one: windows opened by the page are not tracked (<see langword="null"/>).</summary>
    public HtmlWindow? Opener => null;

    /// <summary>The parent of a frame window; the top window has none.</summary>
    public HtmlWindow? Parent => null;

    public Point Position => new(InfoInt("x"), InfoInt("y"));

    public Size Size
    {
        get => new(InfoInt("w"), InfoInt("h"));
        set => ResizeTo(value.Width, value.Height);
    }

    public string StatusBarText
    {
        get => Info("status")?.ToString() ?? string.Empty;
        set => Set("status", value);
    }

    public Uri? Url => OwnerDocument.Url;

    /// <summary>The frame element of a frame window; the top window has none.</summary>
    public HtmlElement? WindowFrameElement => null;

    public void Alert(string message) => Call("alert", message);

    public void AttachEventHandler(string eventName, EventHandler eventHandler) => Browser.NTAddHtmlHandler(OwnerDocument.Generation, Handle, eventName, eventHandler);

    public void Close() => Call("close");

    public bool Confirm(string message) => Call("confirm", message) is { ValueKind: JsonValueKind.True };

    public void DetachEventHandler(string eventName, EventHandler eventHandler) => Browser.NTRemoveHtmlHandler(OwnerDocument.Generation, Handle, eventName, eventHandler);

    public void Focus() => Call("focus");

    public void MoveTo(int x, int y) => Call("moveTo", x, y);

    public void MoveTo(Point point) => MoveTo(point.X, point.Y);

    public void Navigate(Uri url) => Browser.Navigate(url);

    public void Navigate(string urlString) => Browser.Navigate(urlString);

    /// <summary>Opens <paramref name="urlString"/> in the window named <paramref name="target"/> (<c>window.open</c>).</summary>
    public HtmlWindow? Open(string urlString, string target, string windowOptions, bool replaceEntry)
    {
        Call("open", urlString, target, windowOptions);
        return string.IsNullOrEmpty(target) || target is "_self" or "_top" or "_parent" ? this : null;
    }

    public HtmlWindow? Open(Uri url, string target, string windowOptions, bool replaceEntry) => Open(url.ToString(), target, windowOptions, replaceEntry);

    public HtmlWindow? OpenNew(string urlString, string windowOptions)
    {
        Call("open", urlString, "_blank", windowOptions);
        return null;
    }

    public HtmlWindow? OpenNew(Uri url, string windowOptions) => OpenNew(url.ToString(), windowOptions);

    public string? Prompt(string message, string defaultInputValue)
        => Call("prompt", message, defaultInputValue) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;

    public void RemoveFocus() => Call("blur");

    public void ResizeTo(int width, int height) => Call("resizeTo", width, height);

    public void ResizeTo(Size size) => ResizeTo(size.Width, size.Height);

    public void ScrollTo(int x, int y) => Call("scrollTo", x, y);

    public void ScrollTo(Point point) => ScrollTo(point.X, point.Y);

    private void Add(string eventName, Delegate? handler) => Browser.NTAddHtmlHandler(OwnerDocument.Generation, Handle, eventName, handler);

    private void Remove(string eventName, Delegate? handler) => Browser.NTRemoveHtmlHandler(OwnerDocument.Generation, Handle, eventName, handler);

    /// <summary>An uncaught script error in the page.</summary>
    public event HtmlElementErrorEventHandler? Error
    {
        add => Add("error", value);
        remove => Remove("error", value);
    }

    public event HtmlElementEventHandler? GotFocus
    {
        add => Add("focus", value);
        remove => Remove("focus", value);
    }

    public event HtmlElementEventHandler? Load
    {
        add => Add("load", value);
        remove => Remove("load", value);
    }

    public event HtmlElementEventHandler? LostFocus
    {
        add => Add("blur", value);
        remove => Remove("blur", value);
    }

    public event HtmlElementEventHandler? Resize
    {
        add => Add("resize", value);
        remove => Remove("resize", value);
    }

    public event HtmlElementEventHandler? Scroll
    {
        add => Add("scroll", value);
        remove => Remove("scroll", value);
    }

    public event HtmlElementEventHandler? Unload
    {
        add => Add("unload", value);
        remove => Remove("unload", value);
    }

    public static bool operator ==(HtmlWindow? left, HtmlWindow? right)
    {
        if (left is null)
        {
            return right is null;
        }

        return right is not null && left.OwnerDocument == right.OwnerDocument;
    }

    public static bool operator !=(HtmlWindow? left, HtmlWindow? right) => !(left == right);

    public override int GetHashCode() => HashCode.Combine(OwnerDocument, Handle);

    public override bool Equals(object? obj) => obj is HtmlWindow other && this == other;
}
