// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace System.Windows.Forms.Platform.WebKit;

/// <summary>
///  The input method of an offscreen page: a <c>WebKitInputMethodContext</c> fed by the window that has the keyboard. WebKit's
///  own one asks GTK's input method, which sees no key. The page shows the composition at its caret, with its
///  <c>compositionstart</c>, <c>compositionupdate</c> and <c>compositionend</c> events, and tells where that caret is.
/// </summary>
/// <remarks>
///  The host ends a composition with an empty text and then types its result, one character after the other: the end waits for
///  the next turn of the GLib loop, so that the page gets the result as one text that replaces the composition.
/// </remarks>
internal sealed unsafe class WebKitInputMethod : IDisposable
{
    private static readonly Dictionary<nint, WebKitInputMethod> s_contexts = [];
    private static nuint s_type;
    private static uint s_started;
    private static uint s_changed;
    private static uint s_finished;
    private static uint s_committed;

    private readonly nint _context;
    private readonly GCHandle _self;
    private readonly Action<Rectangle> _caretMoved;
    private readonly Action _reset;
    private readonly StringBuilder _result = new();
    private string _text = string.Empty;
    private int _caret;
    private uint _ending;

    /// <param name="webView">The <c>WebKitWebView</c>.</param>
    /// <param name="caretMoved">The page's caret, in pixels of the view.</param>
    /// <param name="reset">The page ended the composition itself: the input method must forget it.</param>
    internal WebKitInputMethod(nint webView, Action<Rectangle> caretMoved, Action reset)
    {
        _caretMoved = caretMoved;
        _reset = reset;
        _self = GCHandle.Alloc(this, GCHandleType.Weak);
        _context = GObject.NewWithProperties(ContextType(), 0, 0, 0);
        s_contexts[_context] = this;
        WebKitNative.SetInputMethodContext(webView, _context);
    }

    /// <summary>The composition is now <paramref name="text"/>; an empty one ends it.</summary>
    internal void Compose(string text, int caret)
    {
        if (text.Length == 0)
        {
            if (_text.Length > 0 && _ending == 0)
            {
                _ending = GLib.IdleAdd(0, (nint)(delegate* unmanaged<nint, int>)&OnEnding, GCHandle.ToIntPtr(_self), 0);
            }

            return;
        }

        End();
        bool started = _text.Length == 0;
        _text = text;
        _caret = Math.Clamp(caret, 0, text.Length);
        if (started)
        {
            Emit(s_started, null);
        }

        Emit(s_changed, null);
    }

    /// <summary>A character that may belong to the result of the composition. Returns whether it does.</summary>
    internal bool Append(char character)
    {
        if (_ending == 0)
        {
            return false;
        }

        _result.Append(character);
        return true;
    }

    /// <summary>Ends the composition now when it waits for that (a key follows).</summary>
    internal void End()
    {
        if (_ending != 0)
        {
            GLib.SourceRemove(_ending);
            Finish();
        }
    }

    private void Finish()
    {
        _ending = 0;
        _text = string.Empty;
        string result = _result.ToString();
        _result.Clear();
        Emit(result.Length > 0 ? s_committed : s_finished, result.Length > 0 ? result : null);
    }

    public void Dispose()
    {
        if (_ending != 0)
        {
            GLib.SourceRemove(_ending);
            _ending = 0;
        }

        if (s_contexts.Remove(_context))
        {
            GObject.Unref(_context);
            _self.Free();
        }
    }

    // g_signal_emitv: g_signal_emit is variadic.
    private void Emit(uint signal, string? text)
    {
        // Two GValue of 24 bytes.
        nint* values = stackalloc nint[6];
        new Span<nint>(values, 6).Clear();
        GObject.ValueInit(values, s_type);
        GObject.ValueSetObject(values, _context);
        if (text is not null)
        {
            GObject.ValueInit(values + 3, GObject.TypeString);
            GObject.ValueSetString(values + 3, text);
        }

        GObject.SignalEmit(values, signal, 0, 0);
        GObject.ValueUnset(values);
        if (text is not null)
        {
            GObject.ValueUnset(values + 3);
        }
    }

    private static nuint ContextType()
    {
        if (s_type == 0)
        {
            nuint parent = WebKitNative.InputMethodContextGetType();
            GObject.TypeQuery query;
            GObject.QueryType(parent, &query);
            s_type = GObject.RegisterType(parent, "WinFormsNtInputMethodContext", query.ClassSize, (nint)(delegate* unmanaged<nint, nint, void>)&InitClass, query.InstanceSize, 0, 0);
            s_started = GObject.SignalLookup("preedit-started", parent);
            s_changed = GObject.SignalLookup("preedit-changed", parent);
            s_finished = GObject.SignalLookup("preedit-finished", parent);
            s_committed = GObject.SignalLookup("committed", parent);
        }

        return s_type;
    }

    // WebKitInputMethodContextClass (public): GObjectClass (136 bytes), the handlers of five signals, then the functions.
    [UnmanagedCallersOnly]
    private static void InitClass(nint type, nint data)
    {
        *(nint*)(type + 176) = (nint)(delegate* unmanaged<nint, int, void>)&SetEnablePreedit;
        *(nint*)(type + 184) = (nint)(delegate* unmanaged<nint, nint*, nint*, uint*, void>)&GetPreedit;
        *(nint*)(type + 192) = (nint)(delegate* unmanaged<nint, nint, int>)&FilterKeyEvent;
        *(nint*)(type + 200) = (nint)(delegate* unmanaged<nint, void>)&NotifyFocus;
        *(nint*)(type + 208) = (nint)(delegate* unmanaged<nint, void>)&NotifyFocus;
        *(nint*)(type + 216) = (nint)(delegate* unmanaged<nint, int, int, int, int, void>)&NotifyCursorArea;
        *(nint*)(type + 224) = (nint)(delegate* unmanaged<nint, nint, uint, uint, uint, void>)&NotifySurrounding;
        *(nint*)(type + 232) = (nint)(delegate* unmanaged<nint, void>)&Reset;
    }

    [UnmanagedCallersOnly]
    private static int OnEnding(nint data)
    {
        (GCHandle.FromIntPtr(data).Target as WebKitInputMethod)?.Finish();
        return 0;
    }

    [UnmanagedCallersOnly]
    private static void SetEnablePreedit(nint context, int enabled)
    {
    }

    // WebKit frees the text. Without underlines it underlines all of it.
    [UnmanagedCallersOnly]
    private static void GetPreedit(nint context, nint* text, nint* underlines, uint* caret)
    {
        WebKitInputMethod? self = s_contexts.GetValueOrDefault(context);
        if (text != null)
        {
            *text = GLib.StrDup(self?._text ?? string.Empty);
        }

        if (underlines != null)
        {
            *underlines = 0;
        }

        if (caret != null)
        {
            *caret = (uint)(self?._caret ?? 0);
        }
    }

    // The window's input method had the keys first.
    [UnmanagedCallersOnly]
    private static int FilterKeyEvent(nint context, nint key) => 0;

    [UnmanagedCallersOnly]
    private static void NotifyFocus(nint context)
    {
    }

    [UnmanagedCallersOnly]
    private static void NotifyCursorArea(nint context, int x, int y, int width, int height)
        => s_contexts.GetValueOrDefault(context)?._caretMoved(new Rectangle(x, y, width, height));

    [UnmanagedCallersOnly]
    private static void NotifySurrounding(nint context, nint text, uint length, uint cursor, uint selection)
    {
    }

    [UnmanagedCallersOnly]
    private static void Reset(nint context)
    {
        // WebKit also resets after a result.
        if (s_contexts.GetValueOrDefault(context) is { _text.Length: > 0, _ending: 0 } self)
        {
            self._text = string.Empty;
            self._reset();
        }
    }
}
