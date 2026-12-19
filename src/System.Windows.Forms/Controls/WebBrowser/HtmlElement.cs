// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Text.Json;

namespace System.Windows.Forms;

/// <summary>
///  An element of an <see cref="HtmlDocument"/>, backed by script calls to the page (a handle registered by the
///  WinForms-NT script bridge). It stays valid until the next navigation.
/// </summary>
public sealed class HtmlElement
{
    private static readonly HashSet<string> s_voidElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "AREA", "BASE", "BR", "COL", "EMBED", "HR", "IMG", "INPUT", "LINK", "META", "PARAM", "SOURCE", "TRACK", "WBR",
    };

    private string _tagName;

    internal HtmlElement(HtmlDocument document, int handle, string tagName)
    {
        OwnerDocument = document;
        Handle = handle;
        _tagName = tagName;
    }

    internal HtmlDocument OwnerDocument { get; }

    internal int Handle { get; }

    private WebBrowser Browser => OwnerDocument.Browser;

    private JsonElement? Dom(Dictionary<string, object?> request)
    {
        request["h"] = Handle;
        return OwnerDocument.Dom(request);
    }

    private string GetString(string property) => Dom(new() { ["op"] = "get", ["p"] = property }) is { } v && v.ValueKind != JsonValueKind.Null ? v.ToString() : string.Empty;

    private int GetInt(string property) => Dom(new() { ["op"] = "get", ["p"] = property }) is { ValueKind: JsonValueKind.Number } v ? (int)Math.Round(v.GetDouble()) : 0;

    private void Set(string property, object? value) => Dom(new() { ["op"] = "set", ["p"] = property, ["v"] = value });

    private Rectangle GetRect(string kind)
    {
        if (Dom(new() { ["op"] = "rect", ["k"] = kind }) is { ValueKind: JsonValueKind.Object } r)
        {
            static int Value(JsonElement o, string name) => o.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Number ? (int)Math.Round(v.GetDouble()) : 0;
            return new Rectangle(Value(r, "x"), Value(r, "y"), Value(r, "w"), Value(r, "h"));
        }

        return Rectangle.Empty;
    }

    private HtmlElement? Relative(string relation) => OwnerDocument.Element(Dom(new() { ["op"] = "rel", ["r"] = relation }));

    public HtmlElementCollection All => OwnerDocument.Collection(Dom(new() { ["op"] = "coll", ["n"] = "all" }));

    public HtmlElementCollection Children => OwnerDocument.Collection(Dom(new() { ["op"] = "children" }));

    public bool CanHaveChildren => !s_voidElements.Contains(TagName);

    public Rectangle ClientRectangle => GetRect("client");

    public HtmlDocument? Document => OwnerDocument;

    public bool Enabled
    {
        get => Dom(new() { ["op"] = "get", ["p"] = "disabled" }) is not { ValueKind: JsonValueKind.True };
        set => Set("disabled", !value);
    }

    public HtmlElement? FirstChild => Relative("first");

    public string Id
    {
        get => GetString("id");
        set => Set("id", value);
    }

    public string InnerHtml
    {
        get => GetString("innerHTML");
        set => Set("innerHTML", value);
    }

    public string InnerText
    {
        get => GetString("innerText");
        set => Set("innerText", value);
    }

    public string Name
    {
        get => GetAttribute("name");
        set => SetAttribute("name", value);
    }

    public HtmlElement? NextSibling => Relative("next");

    public HtmlElement? OffsetParent => Relative("offsetParent");

    public Rectangle OffsetRectangle => GetRect("offset");

    public string OuterHtml
    {
        get => GetString("outerHTML");
        set => Set("outerHTML", value);
    }

    public string OuterText
    {
        get => GetString("outerText");
        set => Set("outerText", value);
    }

    public HtmlElement? Parent => Relative("parent");

    public Rectangle ScrollRectangle => GetRect("scroll");

    public int ScrollLeft
    {
        get => GetInt("scrollLeft");
        set => Set("scrollLeft", value);
    }

    public int ScrollTop
    {
        get => GetInt("scrollTop");
        set => Set("scrollTop", value);
    }

    public string Style
    {
        get => Dom(new() { ["op"] = "style" })?.ToString() ?? string.Empty;
        set => Dom(new() { ["op"] = "style", ["v"] = value });
    }

    public string TagName
    {
        get
        {
            if (string.IsNullOrEmpty(_tagName))
            {
                _tagName = GetString("tagName");
            }

            return _tagName;
        }
    }

    public short TabIndex
    {
        get => (short)GetInt("tabIndex");
        set => Set("tabIndex", value);
    }

    /// <summary>The MSHTML element object: not available on WinForms-NT.</summary>
    public object DomElement => throw new PlatformNotSupportedException();

    public HtmlElement? AppendChild(HtmlElement newElement)
    {
        ArgumentNullException.ThrowIfNull(newElement);
        return OwnerDocument.Element(Dom(new() { ["op"] = "insert", ["c"] = newElement.Handle }));
    }

    public void AttachEventHandler(string eventName, EventHandler eventHandler) => Browser.NTAddHtmlHandler(OwnerDocument.Generation, Handle, eventName, eventHandler);

    public void DetachEventHandler(string eventName, EventHandler eventHandler) => Browser.NTRemoveHtmlHandler(OwnerDocument.Generation, Handle, eventName, eventHandler);

    public void Focus() => InvokeMember("focus");

    public string GetAttribute(string attributeName)
        => Dom(new() { ["op"] = "getAttr", ["n"] = attributeName })?.ToString() ?? string.Empty;

    public HtmlElementCollection GetElementsByTagName(string tagName) => OwnerDocument.Collection(Dom(new() { ["op"] = "byTag", ["tag"] = tagName }));

    public HtmlElement? InsertAdjacentElement(HtmlElementInsertionOrientation orientation, HtmlElement newElement)
    {
        ArgumentNullException.ThrowIfNull(newElement);
        string where = orientation switch
        {
            HtmlElementInsertionOrientation.BeforeBegin => "beforebegin",
            HtmlElementInsertionOrientation.AfterBegin => "afterbegin",
            HtmlElementInsertionOrientation.BeforeEnd => "beforeend",
            _ => "afterend",
        };

        return OwnerDocument.Element(Dom(new() { ["op"] = "insert", ["c"] = newElement.Handle, ["w"] = where }));
    }

    public object? InvokeMember(string methodName) => InvokeMember(methodName, null);

    /// <summary>Calls a method of the element (or reads a property when it is not a function).</summary>
    public object? InvokeMember(string methodName, params object[]? parameter)
    {
        object?[] values = parameter is null ? [] : [.. parameter.Select(WebBrowserScriptBridge.FromObject)];
        JsonElement? result = Dom(new() { ["op"] = "call", ["m"] = methodName, ["args"] = values });
        return result is { } r ? WebBrowserScriptBridge.ToObject(r, OwnerDocument) : null;
    }

    public void RemoveFocus() => InvokeMember("blur");

    /// <summary>Dispatches the DOM event <paramref name="eventName"/> ("onclick" or "click") on the element.</summary>
    public void RaiseEvent(string eventName)
    {
        ArgumentNullException.ThrowIfNull(eventName);
        string name = eventName.StartsWith("on", StringComparison.OrdinalIgnoreCase) ? eventName[2..] : eventName;
        Dom(new() { ["op"] = "raise", ["e"] = name.ToLowerInvariant() });
    }

    public void ScrollIntoView(bool alignWithTop) => InvokeMember("scrollIntoView", alignWithTop);

    public void SetAttribute(string attributeName, string value)
        => Dom(new() { ["op"] = "setAttr", ["n"] = attributeName, ["v"] = value });

    private void Add(string eventName, Delegate? handler) => Browser.NTAddHtmlHandler(OwnerDocument.Generation, Handle, eventName, handler);

    private void Remove(string eventName, Delegate? handler) => Browser.NTRemoveHtmlHandler(OwnerDocument.Generation, Handle, eventName, handler);

    public event HtmlElementEventHandler? Click
    {
        add => Add("click", value);
        remove => Remove("click", value);
    }

    public event HtmlElementEventHandler? DoubleClick
    {
        add => Add("dblclick", value);
        remove => Remove("dblclick", value);
    }

    public event HtmlElementEventHandler? Drag
    {
        add => Add("drag", value);
        remove => Remove("drag", value);
    }

    public event HtmlElementEventHandler? DragEnd
    {
        add => Add("dragend", value);
        remove => Remove("dragend", value);
    }

    public event HtmlElementEventHandler? DragLeave
    {
        add => Add("dragleave", value);
        remove => Remove("dragleave", value);
    }

    public event HtmlElementEventHandler? DragOver
    {
        add => Add("dragover", value);
        remove => Remove("dragover", value);
    }

    public event HtmlElementEventHandler? Focusing
    {
        add => Add("focusin", value);
        remove => Remove("focusin", value);
    }

    public event HtmlElementEventHandler? GotFocus
    {
        add => Add("focus", value);
        remove => Remove("focus", value);
    }

    public event HtmlElementEventHandler? LosingFocus
    {
        add => Add("focusout", value);
        remove => Remove("focusout", value);
    }

    public event HtmlElementEventHandler? LostFocus
    {
        add => Add("blur", value);
        remove => Remove("blur", value);
    }

    public event HtmlElementEventHandler? KeyDown
    {
        add => Add("keydown", value);
        remove => Remove("keydown", value);
    }

    public event HtmlElementEventHandler? KeyPress
    {
        add => Add("keypress", value);
        remove => Remove("keypress", value);
    }

    public event HtmlElementEventHandler? KeyUp
    {
        add => Add("keyup", value);
        remove => Remove("keyup", value);
    }

    public event HtmlElementEventHandler? MouseMove
    {
        add => Add("mousemove", value);
        remove => Remove("mousemove", value);
    }

    public event HtmlElementEventHandler? MouseDown
    {
        add => Add("mousedown", value);
        remove => Remove("mousedown", value);
    }

    public event HtmlElementEventHandler? MouseOver
    {
        add => Add("mouseover", value);
        remove => Remove("mouseover", value);
    }

    public event HtmlElementEventHandler? MouseUp
    {
        add => Add("mouseup", value);
        remove => Remove("mouseup", value);
    }

    public event HtmlElementEventHandler? MouseEnter
    {
        add => Add("mouseenter", value);
        remove => Remove("mouseenter", value);
    }

    public event HtmlElementEventHandler? MouseLeave
    {
        add => Add("mouseleave", value);
        remove => Remove("mouseleave", value);
    }

    public static bool operator ==(HtmlElement? left, HtmlElement? right)
    {
        if (left is null)
        {
            return right is null;
        }

        return right is not null && left.Handle == right.Handle && left.OwnerDocument == right.OwnerDocument;
    }

    public static bool operator !=(HtmlElement? left, HtmlElement? right) => !(left == right);

    public override int GetHashCode() => HashCode.Combine(OwnerDocument, Handle);

    public override bool Equals(object? obj) => obj is HtmlElement other && this == other;

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"<{TagName}> #{Handle}");
}
