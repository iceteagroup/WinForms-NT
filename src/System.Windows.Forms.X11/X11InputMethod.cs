// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms.Platform.X11.Native;

namespace System.Windows.Forms.Platform.X11;

/// <summary>
/// The X input method of a connection (XIM): the server named by <c>XMODIFIERS</c> (IBus, Fcitx, ...), else Xlib's
/// own (dead keys and compose sequences). Compositions are shown in place by WinForms-NT (on-the-spot, preedit callbacks)
/// when the input method supports it, else drawn by the input method at the caret (over-the-spot), else in its own
/// window (root). <c>WINFORMS_NT_X11_IM_STYLE</c> (<c>onthespot</c>, <c>overthespot</c>, <c>root</c>) picks one.
/// </summary>
internal sealed unsafe class X11InputMethod : IDisposable
{
    private static int s_localeSet;

    private readonly X11Platform _connection;
    private readonly List<X11InputContext> _contexts = new();
    private IntPtr _im;
    private long _style;

    private X11InputMethod(X11Platform connection) => _connection = connection;

    /// <summary>Gets the input style of new contexts (<c>XIMPreedit*</c> | <c>XIMStatus*</c>).</summary>
    internal long Style => _style;

    /// <summary>Gets whether the input method shows compositions through WinForms-NT (preedit callbacks).</summary>
    internal bool OnTheSpot => (_style & Xlib.XIMPreeditCallbacks) != 0;

    internal bool IsOpen => _im != IntPtr.Zero;

    /// <summary>Opens the connection's input method; returns an object that waits for one when none runs yet.</summary>
    internal static X11InputMethod? Open(X11Platform connection)
    {
        if (Environment.GetEnvironmentVariable("WINFORMS_NT_X11_IM") is "0")
        {
            return null;
        }

        EnsureLocale();
        var method = new X11InputMethod(connection);
        method.TryOpen();
        return method;
    }

    // XIM needs the C library's locale (its character set): the user's, else C.UTF-8. .NET does not set it.
    private static void EnsureLocale()
    {
        if (System.Threading.Interlocked.Exchange(ref s_localeSet, 1) != 0)
        {
            return;
        }

        byte empty = 0;
        string? locale = Marshal.PtrToStringUTF8(LibC.setlocale(LibC.LC_CTYPE, &empty));
        if (locale is null || !(locale.Contains("UTF-8", StringComparison.OrdinalIgnoreCase) || locale.Contains("utf8", StringComparison.OrdinalIgnoreCase)))
        {
            fixed (byte* utf8 = "C.UTF-8"u8)
            {
                LibC.setlocale(LibC.LC_CTYPE, utf8);
            }
        }
    }

    private void TryOpen()
    {
        if (Xlib.XSupportsLocale() == 0)
        {
            return;
        }

        byte empty = 0;
        Xlib.XSetLocaleModifiers(&empty);
        _im = Xlib.XOpenIM(_connection.Display, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (_im == IntPtr.Zero)
        {
            // The input method server named by XMODIFIERS is not running: Xlib's own (compose sequences).
            fixed (byte* none = "@im=none"u8)
            {
                Xlib.XSetLocaleModifiers(none);
            }

            _im = Xlib.XOpenIM(_connection.Display, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        }

        if (_im == IntPtr.Zero)
        {
            return;
        }

        _style = ChooseStyle();
        X11Platform.Log($"input method open, style 0x{_style:x}");
    }

    private long ChooseStyle()
    {
        XIMStyles* styles = null;
        fixed (byte* name = "queryInputStyle"u8)
        {
            if (Xlib.XGetIMValues(_im, name, &styles, IntPtr.Zero) != IntPtr.Zero || styles == null)
            {
                return Xlib.XIMPreeditNothing | Xlib.XIMStatusNothing;
            }
        }

        var supported = new HashSet<long>();
        for (int i = 0; i < styles->CountStyles; i++)
        {
            supported.Add(styles->SupportedStyles[i]);
        }

        Xlib.XFree(styles);
        return PickStyle(supported, Environment.GetEnvironmentVariable("WINFORMS_NT_X11_IM_STYLE"));
    }

    /// <summary>The input style to use among the supported ones (pure logic): on-the-spot, over-the-spot, root, none.</summary>
    internal static long PickStyle(IReadOnlySet<long> supported, string? preference)
    {
        long[] order = preference switch
        {
            "overthespot" => [Xlib.XIMPreeditPosition | Xlib.XIMStatusNothing, Xlib.XIMPreeditNothing | Xlib.XIMStatusNothing],
            "root" => [Xlib.XIMPreeditNothing | Xlib.XIMStatusNothing],
            _ =>
            [
                Xlib.XIMPreeditCallbacks | Xlib.XIMStatusNothing,
                Xlib.XIMPreeditCallbacks | Xlib.XIMStatusNone,
                Xlib.XIMPreeditPosition | Xlib.XIMStatusNothing,
                Xlib.XIMPreeditPosition | Xlib.XIMStatusNone,
                Xlib.XIMPreeditNothing | Xlib.XIMStatusNothing,
                Xlib.XIMPreeditNothing | Xlib.XIMStatusNone,
            ],
        };
        foreach (long style in order)
        {
            if (supported.Contains(style))
            {
                return style;
            }
        }

        return supported.Contains(Xlib.XIMPreeditNone | Xlib.XIMStatusNone) ? Xlib.XIMPreeditNone | Xlib.XIMStatusNone : Xlib.XIMPreeditNothing | Xlib.XIMStatusNothing;
    }

    /// <summary>Creates the input context of a window, or null.</summary>
    internal X11InputContext? CreateContext(X11Window window)
    {
        if (_im == IntPtr.Zero)
        {
            return null;
        }

        var context = new X11InputContext(this, window);
        if (!context.Create(_im, _style))
        {
            context.Dispose();
            return null;
        }

        _contexts.Add(context);
        return context;
    }

    internal void Remove(X11InputContext context) => _contexts.Remove(context);

    public void Dispose()
    {
        foreach (X11InputContext context in _contexts.ToArray())
        {
            context.Dispose();
        }

        if (_im != IntPtr.Zero)
        {
            Xlib.XCloseIM(_im);
            _im = IntPtr.Zero;
        }
    }
}

/// <summary>
/// The input context of a window: focus, key translation (<c>Xutf8LookupString</c>), the caret position for the
/// input method's windows, and on-the-spot compositions as WinForms-NT compositions (OnTextComposition).
/// </summary>
internal sealed unsafe class X11InputContext : IDisposable
{
    // XIMFeedback bits.
    private const ulong XIMReverse = 1;
    private const ulong XIMHighlight = 1 << 2;

    private readonly X11InputMethod _method;
    private readonly X11Window _window;
    private readonly List<int> _text = new();
    private readonly List<ulong> _feedback = new();
    private GCHandle _self;
    private XIMCallback* _callbacks;
    private IntPtr _ic;
    private int _caret;
    private bool _composing;
    private bool _suppressed;

    internal X11InputContext(X11InputMethod method, X11Window window)
    {
        _method = method;
        _window = window;
    }

    /// <summary>Gets whether a composition is shown.</summary>
    internal bool IsComposing => _composing;

    internal IntPtr Handle => _ic;

    internal bool Create(IntPtr im, long style)
    {
        IntPtr xwindow = _window.XWindow;
        fixed (byte* inputStyle = "inputStyle"u8, clientWindow = "clientWindow"u8, focusWindow = "focusWindow"u8, preeditAttributes = "preeditAttributes"u8)
        {
            if ((style & Xlib.XIMPreeditCallbacks) != 0)
            {
                _self = GCHandle.Alloc(this);
                _callbacks = (XIMCallback*)NativeMemory.AllocZeroed(4, (nuint)sizeof(XIMCallback));
                _callbacks[0] = new XIMCallback { ClientData = GCHandle.ToIntPtr(_self), Callback = (void*)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, int>)&PreeditStart };
                _callbacks[1] = new XIMCallback { ClientData = GCHandle.ToIntPtr(_self), Callback = (void*)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&PreeditDone };
                _callbacks[2] = new XIMCallback { ClientData = GCHandle.ToIntPtr(_self), Callback = (void*)(delegate* unmanaged<IntPtr, IntPtr, XIMPreeditDrawCallbackStruct*, void>)&PreeditDraw };
                _callbacks[3] = new XIMCallback { ClientData = GCHandle.ToIntPtr(_self), Callback = (void*)(delegate* unmanaged<IntPtr, IntPtr, XIMPreeditCaretCallbackStruct*, void>)&PreeditCaret };
                IntPtr list;
                fixed (byte* start = "preeditStartCallback"u8, done = "preeditDoneCallback"u8, draw = "preeditDrawCallback"u8, caret = "preeditCaretCallback"u8)
                {
                    list = Xlib.XVaCreateNestedList(0, start, (IntPtr)(&_callbacks[0]), done, (IntPtr)(&_callbacks[1]), draw, (IntPtr)(&_callbacks[2]), caret, (IntPtr)(&_callbacks[3]), IntPtr.Zero);
                }

                _ic = Xlib.XCreateIC(im, inputStyle, (IntPtr)style, clientWindow, xwindow, focusWindow, xwindow, preeditAttributes, list, IntPtr.Zero);
                Xlib.XFree((void*)list);
            }
            else if ((style & Xlib.XIMPreeditPosition) != 0)
            {
                XPoint* spot = (XPoint*)NativeMemory.AllocZeroed((nuint)sizeof(XPoint));
                IntPtr list;
                fixed (byte* spotLocation = "spotLocation"u8)
                {
                    list = Xlib.XVaCreateNestedList(0, spotLocation, (IntPtr)spot, IntPtr.Zero);
                }

                _ic = Xlib.XCreateIC(im, inputStyle, (IntPtr)style, clientWindow, xwindow, focusWindow, xwindow, preeditAttributes, list, IntPtr.Zero);
                Xlib.XFree((void*)list);
                NativeMemory.Free(spot);
            }
            else
            {
                _ic = Xlib.XCreateIC(im, inputStyle, (IntPtr)style, clientWindow, xwindow, focusWindow, xwindow, IntPtr.Zero);
            }
        }

        return _ic != IntPtr.Zero;
    }

    /// <summary>The window gained or lost the keyboard focus.</summary>
    internal void SetFocus(bool focused)
    {
        if (_ic == IntPtr.Zero)
        {
            return;
        }

        if (focused)
        {
            Xlib.XSetICFocus(_ic);
        }
        else
        {
            Xlib.XUnsetICFocus(_ic);
        }
    }

    /// <summary>Tells the input method where the caret is (window pixels; the spot is on the text's baseline).</summary>
    internal void SetSpot(int x, int y)
    {
        if (_ic == IntPtr.Zero || (_method.Style & (Xlib.XIMPreeditPosition | Xlib.XIMPreeditCallbacks)) == 0)
        {
            return;
        }

        XPoint spot = new() { X = (short)Math.Clamp(x, short.MinValue, short.MaxValue), Y = (short)Math.Clamp(y, short.MinValue, short.MaxValue) };
        fixed (byte* spotLocation = "spotLocation"u8, preeditAttributes = "preeditAttributes"u8)
        {
            IntPtr list = Xlib.XVaCreateNestedList(0, spotLocation, (IntPtr)(&spot), IntPtr.Zero);
            Xlib.XSetICValues(_ic, preeditAttributes, list, IntPtr.Zero);
            Xlib.XFree((void*)list);
        }
    }

    /// <summary>The application ended the composition: the input method forgets it (what it reports meanwhile is dropped).</summary>
    internal void Reset()
    {
        _composing = false;
        _text.Clear();
        _feedback.Clear();
        if (_ic == IntPtr.Zero)
        {
            return;
        }

        _suppressed = true;
        try
        {
            IntPtr result = Xlib.Xutf8ResetIC(_ic);
            if (result != IntPtr.Zero)
            {
                Xlib.XFree((void*)result);
            }
        }
        finally
        {
            _suppressed = false;
        }
    }

    /// <summary>
    /// Translates a key press: the text it enters (UTF-8 from the input method) and its keysym. Returns false when the
    /// context cannot translate (no context).
    /// </summary>
    internal bool Lookup(XKeyEvent* e, out string? text, out long keysym)
    {
        text = null;
        keysym = 0;
        if (_ic == IntPtr.Zero)
        {
            return false;
        }

        byte* buffer = stackalloc byte[256];
        int length = Xlib.Xutf8LookupString(_ic, e, buffer, 255, out IntPtr sym, out int status);
        if (status == Xlib.XBufferOverflow)
        {
            byte[] large = new byte[length + 1];
            fixed (byte* big = large)
            {
                length = Xlib.Xutf8LookupString(_ic, e, big, length, out sym, out status);
                text = status is Xlib.XLookupChars or Xlib.XLookupBoth ? Encoding.UTF8.GetString(big, length) : null;
            }
        }
        else if (status is Xlib.XLookupChars or Xlib.XLookupBoth)
        {
            text = Encoding.UTF8.GetString(buffer, length);
        }

        keysym = status is Xlib.XLookupKeySym or Xlib.XLookupBoth ? (long)sym : 0;
        return true;
    }

    /// <summary>Text the input method committed while a composition was shown ends it.</summary>
    internal bool CommitComposition(string text)
    {
        if (!_composing)
        {
            return false;
        }

        _composing = false;
        _text.Clear();
        _feedback.Clear();
        _window.Sink.OnTextComposition(string.Empty, 0, 0);
        _window.Sink.OnTextInput(text);
        return true;
    }

    public void Dispose()
    {
        if (_ic != IntPtr.Zero)
        {
            Xlib.XDestroyIC(_ic);
            _ic = IntPtr.Zero;
        }

        if (_callbacks != null)
        {
            NativeMemory.Free(_callbacks);
            _callbacks = null;
        }

        if (_self.IsAllocated)
        {
            _self.Free();
        }

        _method.Remove(this);
    }

    /// <summary>
    /// Applies a preedit change (pure logic): <paramref name="length"/> characters at <paramref name="first"/> are
    /// replaced by <paramref name="inserted"/> (code points, with their feedback).
    /// </summary>
    internal static void ApplyDraw(List<int> text, List<ulong> feedback, int first, int length, IReadOnlyList<int> inserted, IReadOnlyList<ulong> insertedFeedback)
    {
        first = Math.Clamp(first, 0, text.Count);
        length = Math.Clamp(length, 0, text.Count - first);
        text.RemoveRange(first, length);
        feedback.RemoveRange(first, Math.Min(length, Math.Max(0, feedback.Count - first)));
        text.InsertRange(first, inserted);
        var padded = new List<ulong>(inserted.Count);
        for (int i = 0; i < inserted.Count; i++)
        {
            padded.Add(i < insertedFeedback.Count ? insertedFeedback[i] : 0);
        }

        while (feedback.Count < first)
        {
            feedback.Add(0);
        }

        feedback.InsertRange(first, padded);
    }

    /// <summary>
    ///  The composition's text (UTF-16) from code points and XIM feedback, and its target clause (the characters drawn
    ///  reversed or highlighted: the clause being converted), as a start and a length (0 when there is none) (pure logic).
    /// </summary>
    internal static (string Text, int TargetStart, int TargetLength) ToComposition(IReadOnlyList<int> codePoints, IReadOnlyList<ulong> feedback)
    {
        StringBuilder builder = new();
        int targetStart = -1;
        int targetEnd = -1;
        for (int i = 0; i < codePoints.Count; i++)
        {
            ulong f = i < feedback.Count ? feedback[i] : 0;
            if ((f & (XIMReverse | XIMHighlight)) != 0)
            {
                if (targetStart < 0)
                {
                    targetStart = builder.Length;
                }

                builder.Append(Rune.IsValid(codePoints[i]) ? char.ConvertFromUtf32(codePoints[i]) : "\uFFFD");
                targetEnd = builder.Length;
                continue;
            }

            builder.Append(Rune.IsValid(codePoints[i]) ? char.ConvertFromUtf32(codePoints[i]) : "\uFFFD");
        }

        return targetStart < 0 ? (builder.ToString(), 0, 0) : (builder.ToString(), targetStart, targetEnd - targetStart);
    }

    /// <summary>A code point index of the composition as a UTF-16 index.</summary>
    internal static int ToUtf16Index(IReadOnlyList<int> codePoints, int index)
    {
        int result = 0;
        for (int i = 0; i < index && i < codePoints.Count; i++)
        {
            result += codePoints[i] > 0xFFFF ? 2 : 1;
        }

        return result;
    }

    /// <summary>The composition in progress (empty when none), for <see cref="X11Window.CompleteComposition"/>.</summary>
    internal string CompositionText => _composing ? ToComposition(_text, _feedback).Text : string.Empty;

    private void Raise()
    {
        if (_suppressed)
        {
            return;
        }

        if (_text.Count == 0)
        {
            if (_composing)
            {
                // Emptied: stays open (the result may follow); the end of the preedit cancels it.
                _window.Sink.OnTextComposition(string.Empty, 0, 0);
            }

            return;
        }

        _composing = true;
        (string text, int targetStart, int targetLength) = ToComposition(_text, _feedback);

        // As IMM32: the target clause is the selection of the composition; otherwise the caret, without selection.
        if (targetLength > 0)
        {
            _window.Sink.OnTextComposition(text, targetStart, targetLength);
        }
        else
        {
            _window.Sink.OnTextComposition(text, ToUtf16Index(_text, Math.Clamp(_caret, 0, _text.Count)), 0);
        }
    }

    private static X11InputContext? From(IntPtr clientData) => GCHandle.FromIntPtr(clientData).Target as X11InputContext;

    [UnmanagedCallersOnly]
    private static int PreeditStart(IntPtr ic, IntPtr clientData, IntPtr callData)
    {
        if (From(clientData) is { } context)
        {
            context._text.Clear();
            context._feedback.Clear();
            context._caret = 0;
        }

        return -1;
    }

    [UnmanagedCallersOnly]
    private static void PreeditDone(IntPtr ic, IntPtr clientData, IntPtr callData)
    {
        if (From(clientData) is { } context && context._composing && !context._suppressed)
        {
            context._composing = false;
            context._text.Clear();
            context._feedback.Clear();
            Guard(() => context._window.Sink.OnTextComposition(string.Empty, 0, 0));
        }
    }

    [UnmanagedCallersOnly]
    private static void PreeditDraw(IntPtr ic, IntPtr clientData, XIMPreeditDrawCallbackStruct* draw)
    {
        if (From(clientData) is not { } context || draw == null)
        {
            return;
        }

        var inserted = new List<int>();
        var insertedFeedback = new List<ulong>();
        XIMText* text = draw->Text;
        if (text != null && text->String != null)
        {
            if (text->EncodingIsWChar != 0)
            {
                int* wide = (int*)text->String;
                for (int i = 0; i < text->Length; i++)
                {
                    inserted.Add(wide[i]);
                }
            }
            else
            {
                string decoded = Marshal.PtrToStringUTF8((IntPtr)text->String) ?? string.Empty;
                foreach (Rune rune in decoded.EnumerateRunes())
                {
                    inserted.Add(rune.Value);
                }
            }

            for (int i = 0; i < inserted.Count; i++)
            {
                insertedFeedback.Add(text->Feedback != null && i < text->Length ? text->Feedback[i] : 0);
            }
        }
        else if (text != null && text->Feedback != null)
        {
            // Only the feedback changed.
            for (int i = 0; i < text->Length && draw->ChgFirst + i < context._feedback.Count; i++)
            {
                context._feedback[draw->ChgFirst + i] = text->Feedback[i];
            }

            context._caret = draw->Caret;
            Guard(context.Raise);
            return;
        }

        ApplyDraw(context._text, context._feedback, draw->ChgFirst, draw->ChgLength, inserted, insertedFeedback);
        context._caret = draw->Caret;
        Guard(context.Raise);
    }

    [UnmanagedCallersOnly]
    private static void PreeditCaret(IntPtr ic, IntPtr clientData, XIMPreeditCaretCallbackStruct* caret)
    {
        if (From(clientData) is { } context && caret != null)
        {
            // XIMAbsolutePosition (10) moves to Position; the other directions are rare and keep the caret.
            if (caret->Direction == 10)
            {
                context._caret = caret->Position;
            }

            caret->Position = context._caret;
            Guard(context.Raise);
        }
    }

    // Exceptions cannot cross Xlib's native frames.
    private static void Guard(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("WinForms-NT (X11): input method callback failed: " + e);
        }
    }
}
