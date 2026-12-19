// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Text.Json;

namespace System.Windows.Forms;

/// <summary>
///  The document loaded in a <see cref="WebBrowser"/>. On WinForms-NT it is backed by script calls to the page
///  (<see cref="WebBrowserScriptBridge"/>) instead of MSHTML: it stays valid until the next navigation; the members
///  that only exist for MSHTML throw <see cref="PlatformNotSupportedException"/>.
/// </summary>
public sealed class HtmlDocument
{
    /// <summary>The handle of the document in the DOM protocol.</summary>
    internal const int Handle = 0;

    internal HtmlDocument(WebBrowser browser, int generation)
    {
        Browser = browser;
        Generation = generation;
    }

    internal WebBrowser Browser { get; }

    internal int Generation { get; }

    internal JsonElement? Dom(Dictionary<string, object?> request) => Browser.NTDom(Generation, request);

    internal JsonElement? DocInfo(string name)
        => Dom(new() { ["op"] = "doc" }) is { ValueKind: JsonValueKind.Object } info && info.TryGetProperty(name, out JsonElement value) ? value : null;

    internal string DocString(string name) => DocInfo(name)?.ToString() ?? string.Empty;

    /// <summary>The serialized document (doctype and root element), used by <see cref="WebBrowser.DocumentText"/>.</summary>
    internal string NTDocumentHtml => DocString("html");

    internal HtmlElement? Element(JsonElement? value) => value is { } v ? WebBrowserScriptBridge.TryGetElement(v, this) : null;

    internal HtmlElementCollection Collection(JsonElement? value)
    {
        List<HtmlElement> elements = [];
        if (value is { ValueKind: JsonValueKind.Array } array)
        {
            foreach (JsonElement item in array.EnumerateArray())
            {
                if (WebBrowserScriptBridge.TryGetElement(item, this) is { } element)
                {
                    elements.Add(element);
                }
            }
        }

        return new HtmlElementCollection(elements);
    }

    private string GetString(string property) => Dom(new() { ["op"] = "get", ["h"] = Handle, ["p"] = property })?.ToString() ?? string.Empty;

    private void Set(string property, object? value) => Dom(new() { ["op"] = "set", ["h"] = Handle, ["p"] = property, ["v"] = value });

    private Color GetColor(string property)
    {
        string value = GetString(property);
        try
        {
            return string.IsNullOrEmpty(value) ? Color.Empty : ColorTranslator.FromHtml(value);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException)
        {
            return Color.Empty;
        }
    }

    private void SetColor(string property, Color value) => Set(property, ColorTranslator.ToHtml(value));

    public HtmlElement? ActiveElement => Element(Dom(new() { ["op"] = "active" }));

    public HtmlElement? Body => Element(Dom(new() { ["op"] = "body" }));

    public string Domain
    {
        get => DocString("domain");
        set
        {
            if (Browser.NTDom(Generation, new() { ["op"] = "set", ["h"] = Handle, ["p"] = "domain", ["v"] = value }, out string? error) is null && error is not null)
            {
                throw new ArgumentException(string.Format(SR.HtmlDocumentInvalidDomain, value), nameof(value));
            }
        }
    }

    public string Title
    {
        get => GetString("title");
        set => Set("title", value);
    }

    public Uri? Url => Uri.TryCreate(DocString("url"), UriKind.Absolute, out Uri? url) ? url : null;

    public HtmlWindow? Window => new(this);

    public Color BackColor
    {
        get => GetColor("bgColor");
        set => SetColor("bgColor", value);
    }

    public Color ForeColor
    {
        get => GetColor("fgColor");
        set => SetColor("fgColor", value);
    }

    public Color LinkColor
    {
        get => GetColor("linkColor");
        set => SetColor("linkColor", value);
    }

    public Color ActiveLinkColor
    {
        get => GetColor("alinkColor");
        set => SetColor("alinkColor", value);
    }

    public Color VisitedLinkColor
    {
        get => GetColor("vlinkColor");
        set => SetColor("vlinkColor", value);
    }

    public bool Focused => DocInfo("hasFocus") is { ValueKind: JsonValueKind.True };

    /// <summary>The MSHTML document object: not available on WinForms-NT.</summary>
    public object DomDocument => throw new PlatformNotSupportedException();

    public string Cookie
    {
        get => DocString("cookie");
        set => Set("cookie", value);
    }

    public bool RightToLeft
    {
        get => string.Equals(DocString("dir"), "rtl", StringComparison.OrdinalIgnoreCase);
        set => Set("dir", value ? "rtl" : "ltr");
    }

    /// <summary>The character set of the document. Changing it is an MSHTML feature: not supported.</summary>
    public string Encoding
    {
        get => DocString("charset");
        set => throw new PlatformNotSupportedException();
    }

    public string DefaultEncoding => DocString("charset");

    public HtmlElementCollection All => Collection(Dom(new() { ["op"] = "coll", ["n"] = "all" }));

    public HtmlElementCollection Links => Collection(Dom(new() { ["op"] = "coll", ["n"] = "links" }));

    public HtmlElementCollection Images => Collection(Dom(new() { ["op"] = "coll", ["n"] = "images" }));

    public HtmlElementCollection Forms => Collection(Dom(new() { ["op"] = "coll", ["n"] = "forms" }));

    public void Write(string text) => Dom(new() { ["op"] = "call", ["h"] = Handle, ["m"] = "write", ["args"] = new object?[] { text } });

    public void ExecCommand(string command, bool showUI, object value)
        => Dom(new() { ["op"] = "exec", ["c"] = command, ["ui"] = showUI, ["v"] = WebBrowserScriptBridge.FromObject(value) });

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public void Focus() => Dom(new() { ["op"] = "call", ["h"] = HtmlWindow.Handle, ["m"] = "focus" });

    public HtmlElement? GetElementById(string id) => Element(Dom(new() { ["op"] = "byId", ["id"] = id }));

    public HtmlElement? GetElementFromPoint(Point point) => Element(Dom(new() { ["op"] = "fromPoint", ["x"] = point.X, ["y"] = point.Y }));

    public HtmlElementCollection GetElementsByTagName(string tagName) => Collection(Dom(new() { ["op"] = "byTag", ["tag"] = tagName }));

    public HtmlDocument? OpenNew(bool replaceInHistory)
    {
        object?[] args = replaceInHistory ? ["text/html", "replace"] : [];
        Dom(new() { ["op"] = "call", ["h"] = Handle, ["m"] = "open", ["args"] = args });
        return this;
    }

    public HtmlElement? CreateElement(string elementTag) => Element(Dom(new() { ["op"] = "create", ["tag"] = elementTag }));

    /// <summary>Calls the global script function <paramref name="scriptName"/>; returns its result or <see langword="null"/>.</summary>
    public object? InvokeScript(string scriptName, object[]? args)
    {
        object?[] values = args is null ? [] : [.. args.Select(WebBrowserScriptBridge.FromObject)];
        JsonElement? result = Dom(new() { ["op"] = "invoke", ["n"] = scriptName, ["args"] = values });
        return result is { } r ? WebBrowserScriptBridge.ToObject(r, this) : null;
    }

    public object? InvokeScript(string scriptName) => InvokeScript(scriptName, null);

    public void AttachEventHandler(string eventName, EventHandler eventHandler) => Browser.NTAddHtmlHandler(Generation, Handle, eventName, eventHandler);

    public void DetachEventHandler(string eventName, EventHandler eventHandler) => Browser.NTRemoveHtmlHandler(Generation, Handle, eventName, eventHandler);

    public event HtmlElementEventHandler? Click
    {
        add => Browser.NTAddHtmlHandler(Generation, Handle, "click", value);
        remove => Browser.NTRemoveHtmlHandler(Generation, Handle, "click", value);
    }

    public event HtmlElementEventHandler? ContextMenuShowing
    {
        add => Browser.NTAddHtmlHandler(Generation, Handle, "contextmenu", value);
        remove => Browser.NTRemoveHtmlHandler(Generation, Handle, "contextmenu", value);
    }

    public event HtmlElementEventHandler? Focusing
    {
        add => Browser.NTAddHtmlHandler(Generation, Handle, "focusin", value);
        remove => Browser.NTRemoveHtmlHandler(Generation, Handle, "focusin", value);
    }

    public event HtmlElementEventHandler? LosingFocus
    {
        add => Browser.NTAddHtmlHandler(Generation, Handle, "focusout", value);
        remove => Browser.NTRemoveHtmlHandler(Generation, Handle, "focusout", value);
    }

    public event HtmlElementEventHandler? MouseDown
    {
        add => Browser.NTAddHtmlHandler(Generation, Handle, "mousedown", value);
        remove => Browser.NTRemoveHtmlHandler(Generation, Handle, "mousedown", value);
    }

    public event HtmlElementEventHandler? MouseLeave
    {
        add => Browser.NTAddHtmlHandler(Generation, Handle, "mouseout", value);
        remove => Browser.NTRemoveHtmlHandler(Generation, Handle, "mouseout", value);
    }

    public event HtmlElementEventHandler? MouseMove
    {
        add => Browser.NTAddHtmlHandler(Generation, Handle, "mousemove", value);
        remove => Browser.NTRemoveHtmlHandler(Generation, Handle, "mousemove", value);
    }

    public event HtmlElementEventHandler? MouseOver
    {
        add => Browser.NTAddHtmlHandler(Generation, Handle, "mouseover", value);
        remove => Browser.NTRemoveHtmlHandler(Generation, Handle, "mouseover", value);
    }

    public event HtmlElementEventHandler? MouseUp
    {
        add => Browser.NTAddHtmlHandler(Generation, Handle, "mouseup", value);
        remove => Browser.NTRemoveHtmlHandler(Generation, Handle, "mouseup", value);
    }

    public event HtmlElementEventHandler? Stop
    {
        add => Browser.NTAddHtmlHandler(Generation, Handle, "stop", value);
        remove => Browser.NTRemoveHtmlHandler(Generation, Handle, "stop", value);
    }

    public static bool operator ==(HtmlDocument? left, HtmlDocument? right)
    {
        if (left is null)
        {
            return right is null;
        }

        return right is not null && left.Browser == right.Browser && left.Generation == right.Generation;
    }

    public static bool operator !=(HtmlDocument? left, HtmlDocument? right) => !(left == right);

    public override int GetHashCode() => HashCode.Combine(Browser, Generation);

    public override bool Equals(object? obj) => obj is HtmlDocument other && this == other;
}
