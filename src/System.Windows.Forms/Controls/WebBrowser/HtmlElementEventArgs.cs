// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Text.Json;

namespace System.Windows.Forms;

/// <summary>
///  The data of a DOM event raised by <see cref="HtmlDocument"/>, <see cref="HtmlElement"/> or <see cref="HtmlWindow"/>.
///  The event reaches the host through the page's message channel after the page handled it: setting
///  <see cref="BubbleEvent"/> or <see cref="ReturnValue"/> does not change what the page does.
/// </summary>
public sealed class HtmlElementEventArgs : EventArgs
{
    private readonly HtmlDocument _document;
    private readonly JsonElement _info;
    private bool _bubbleEvent = true;
    private bool _returnValue = true;

    internal HtmlElementEventArgs(HtmlDocument document, string eventType, JsonElement info)
    {
        _document = document;
        EventType = eventType;
        _info = info;
    }

    private int Int(string name)
        => _info.ValueKind == JsonValueKind.Object && _info.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Number
            ? (int)Math.Round(v.GetDouble())
            : 0;

    private bool Bool(string name)
        => _info.ValueKind == JsonValueKind.Object && _info.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.True;

    private HtmlElement? Element(string name)
        => _info.ValueKind == JsonValueKind.Object && _info.TryGetProperty(name, out JsonElement v) ? WebBrowserScriptBridge.TryGetElement(v, _document) : null;

    public MouseButtons MouseButtonsPressed
    {
        get
        {
            int buttons = Int("buttons");
            MouseButtons result = MouseButtons.None;
            if ((buttons & 1) != 0)
            {
                result |= MouseButtons.Left;
            }

            if ((buttons & 2) != 0)
            {
                result |= MouseButtons.Right;
            }

            if ((buttons & 4) != 0)
            {
                result |= MouseButtons.Middle;
            }

            return result;
        }
    }

    public Point ClientMousePosition => new(Int("clientX"), Int("clientY"));

    public Point OffsetMousePosition => new(Int("offsetX"), Int("offsetY"));

    public Point MousePosition => new(Int("x"), Int("y"));

    public bool BubbleEvent
    {
        get => _bubbleEvent;
        set => _bubbleEvent = value;
    }

    public int KeyPressedCode => Int("keyCode");

    public bool AltKeyPressed => Bool("altKey");

    public bool CtrlKeyPressed => Bool("ctrlKey");

    public bool ShiftKeyPressed => Bool("shiftKey");

    public string EventType { get; }

    public bool ReturnValue
    {
        get => _returnValue;
        set => _returnValue = value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public HtmlElement? FromElement => Element("from");

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public HtmlElement? ToElement => Element("to");
}
