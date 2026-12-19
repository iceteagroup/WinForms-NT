// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace System.Windows.Forms.Platform.Sdl;

/// <summary>
///  The libX11 functions of X11 drag and drop (<see cref="X11DragDrop"/>), called on the display connection of SDL
///  (from the UI thread only). XIDs and atoms are C <c>unsigned long</c> (<see cref="nuint"/>); the event layouts are
///  those of LP64 (64-bit Linux).
/// </summary>
internal static unsafe partial class X11Native
{
    private const string Lib = "libX11.so.6";

    internal const int KeyPress = 2;
    internal const int ButtonRelease = 5;
    internal const int MotionNotify = 6;
    internal const int PropertyNotify = 28;
    internal const int SelectionClear = 29;
    internal const int SelectionRequest = 30;
    internal const int SelectionNotify = 31;
    internal const int ClientMessage = 33;

    internal const nint PropertyChangeMask = 1 << 22;
    internal const nint ButtonReleaseMask = 1 << 3;
    internal const nint PointerMotionMask = 1 << 6;
    internal const int PropModeReplace = 0;
    internal const int PropertyNewValue = 0;
    internal const int GrabModeAsync = 1;
    internal const int GrabSuccess = 0;
    internal const nuint XA_ATOM = 4;
    internal const nuint XA_WINDOW = 33;
    internal const nuint AnyPropertyType = 0;
    internal const int InputOnly = 2;

    [LibraryImport(Lib, EntryPoint = "XInternAtom", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nuint XInternAtom(nint display, string name, int onlyIfExists);

    [LibraryImport(Lib, EntryPoint = "XGetAtomName")]
    internal static partial nint XGetAtomName(nint display, nuint atom);

    [LibraryImport(Lib, EntryPoint = "XFree")]
    internal static partial int XFree(nint data);

    [LibraryImport(Lib, EntryPoint = "XDefaultRootWindow")]
    internal static partial nuint XDefaultRootWindow(nint display);

    [LibraryImport(Lib, EntryPoint = "XCreateWindow")]
    internal static partial nuint XCreateWindow(nint display, nuint parent, int x, int y, uint width, uint height, uint borderWidth, int depth, uint windowClass, nint visual, nuint valueMask, nint attributes);

    [LibraryImport(Lib, EntryPoint = "XDestroyWindow")]
    internal static partial int XDestroyWindow(nint display, nuint window);

    [LibraryImport(Lib, EntryPoint = "XSelectInput")]
    internal static partial int XSelectInput(nint display, nuint window, nint eventMask);

    [LibraryImport(Lib, EntryPoint = "XChangeProperty")]
    internal static partial int XChangeProperty(nint display, nuint window, nuint property, nuint type, int format, int mode, void* data, int count);

    [LibraryImport(Lib, EntryPoint = "XGetWindowProperty")]
    internal static partial int XGetWindowProperty(nint display, nuint window, nuint property, nint offset, nint length, int delete, nuint requestedType, out nuint actualType, out int actualFormat, out nuint itemCount, out nuint bytesAfter, out nint data);

    [LibraryImport(Lib, EntryPoint = "XDeleteProperty")]
    internal static partial int XDeleteProperty(nint display, nuint window, nuint property);

    [LibraryImport(Lib, EntryPoint = "XSendEvent")]
    internal static partial int XSendEvent(nint display, nuint window, int propagate, nint eventMask, XEvent* xevent);

    [LibraryImport(Lib, EntryPoint = "XFlush")]
    internal static partial int XFlush(nint display);

    [LibraryImport(Lib, EntryPoint = "XSync")]
    internal static partial int XSync(nint display, int discard);

    [LibraryImport(Lib, EntryPoint = "XSetSelectionOwner")]
    internal static partial int XSetSelectionOwner(nint display, nuint selection, nuint owner, nuint time);

    [LibraryImport(Lib, EntryPoint = "XGetSelectionOwner")]
    internal static partial nuint XGetSelectionOwner(nint display, nuint selection);

    [LibraryImport(Lib, EntryPoint = "XConvertSelection")]
    internal static partial int XConvertSelection(nint display, nuint selection, nuint target, nuint property, nuint requestor, nuint time);

    [LibraryImport(Lib, EntryPoint = "XCheckTypedWindowEvent")]
    internal static partial int XCheckTypedWindowEvent(nint display, nuint window, int eventType, XEvent* xevent);

    [LibraryImport(Lib, EntryPoint = "XTranslateCoordinates")]
    internal static partial int XTranslateCoordinates(nint display, nuint source, nuint destination, int x, int y, out int destinationX, out int destinationY, out nuint child);

    [LibraryImport(Lib, EntryPoint = "XQueryPointer")]
    internal static partial int XQueryPointer(nint display, nuint window, out nuint root, out nuint child, out int rootX, out int rootY, out int windowX, out int windowY, out uint mask);

    [LibraryImport(Lib, EntryPoint = "XGrabPointer")]
    internal static partial int XGrabPointer(nint display, nuint window, int ownerEvents, uint eventMask, int pointerMode, int keyboardMode, nuint confineTo, nuint cursor, nuint time);

    [LibraryImport(Lib, EntryPoint = "XUngrabPointer")]
    internal static partial int XUngrabPointer(nint display, nuint time);

    [LibraryImport(Lib, EntryPoint = "XChangeActivePointerGrab")]
    internal static partial int XChangeActivePointerGrab(nint display, uint eventMask, nuint cursor, nuint time);

    [LibraryImport(Lib, EntryPoint = "XCreateFontCursor")]
    internal static partial nuint XCreateFontCursor(nint display, uint shape);

    [LibraryImport(Lib, EntryPoint = "XDefineCursor")]
    internal static partial int XDefineCursor(nint display, nuint window, nuint cursor);

    [LibraryImport(Lib, EntryPoint = "XFreeCursor")]
    internal static partial int XFreeCursor(nint display, nuint cursor);

    [LibraryImport(Lib, EntryPoint = "XQueryKeymap")]
    internal static partial int XQueryKeymap(nint display, byte* keys);

    [LibraryImport(Lib, EntryPoint = "XKeysymToKeycode")]
    internal static partial byte XKeysymToKeycode(nint display, nuint keysym);

    [LibraryImport(Lib, EntryPoint = "XMaxRequestSize")]
    internal static partial nint XMaxRequestSize(nint display);

    [LibraryImport(Lib, EntryPoint = "XExtendedMaxRequestSize")]
    internal static partial nint XExtendedMaxRequestSize(nint display);

    [LibraryImport(Lib, EntryPoint = "XSetErrorHandler")]
    internal static partial nint XSetErrorHandler(nint handler);

    /// <summary>The name of an atom, or <see langword="null"/>.</summary>
    internal static string? AtomName(nint display, nuint atom)
    {
        if (atom == 0)
        {
            return null;
        }

        nint name = XGetAtomName(display, atom);
        if (name == 0)
        {
            return null;
        }

        try
        {
            return Marshal.PtrToStringUTF8(name);
        }
        finally
        {
            XFree(name);
        }
    }

    /// <summary>Reads a whole property: its type, format and bytes (format 32 items are C longs, returned as <see cref="nint"/> values).</summary>
    internal static bool ReadProperty(nint display, nuint window, nuint property, bool delete, out nuint type, out int format, out byte[] bytes)
    {
        bytes = [];
        format = 0;
        type = 0;
        if (XGetWindowProperty(display, window, property, 0, 0x1FFFFFFF, delete ? 1 : 0, AnyPropertyType, out type, out format, out nuint count, out _, out nint data) != 0)
        {
            return false;
        }

        try
        {
            int size = format switch
            {
                8 => (int)count,
                16 => (int)count * sizeof(short),
                32 => (int)count * sizeof(nint),
                _ => 0,
            };
            if (data != 0 && size > 0)
            {
                bytes = new ReadOnlySpan<byte>((void*)data, size).ToArray();
            }

            return type != 0;
        }
        finally
        {
            if (data != 0)
            {
                XFree(data);
            }
        }
    }

    /// <summary>Reads a format 32 property (atoms, windows), or an empty array.</summary>
    internal static nuint[] ReadLongs(nint display, nuint window, nuint property)
    {
        if (!ReadProperty(display, window, property, delete: false, out _, out int format, out byte[] bytes) || format != 32)
        {
            return [];
        }

        return MemoryMarshal.Cast<byte, nuint>(bytes).ToArray();
    }

    internal static void WriteLongs(nint display, nuint window, nuint property, nuint type, ReadOnlySpan<nuint> values)
    {
        fixed (nuint* data = values)
        {
            XChangeProperty(display, window, property, type, 32, PropModeReplace, data, values.Length);
        }
    }

    /// <summary>Sends a format 32 client message to <paramref name="window"/>.</summary>
    internal static void SendClientMessage(nint display, nuint destination, nuint window, nuint messageType, ReadOnlySpan<nint> data)
    {
        XEvent ev = default;
        ev.Type = ClientMessage;
        ev.Window = window;
        ev.MessageType = messageType;
        ev.Format = 32;
        for (int i = 0; i < 5 && i < data.Length; i++)
        {
            ev.Data[i] = data[i];
        }

        XSendEvent(display, destination, 0, 0, &ev);
    }

    // X errors are fatal with the default handler (SDL's handler forwards to it): windows of other applications can
    // disappear at any time, so the calls on them run with this handler, which only counts the errors.
    private static int s_errors;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int OnError(nint display, nint error)
    {
        s_errors++;
        return 0;
    }

    /// <summary>Runs <paramref name="action"/> with X errors ignored; returns whether it raised none.</summary>
    internal static bool Trapped(nint display, Action action)
    {
        (nint previous, int errors) = BeginTrap(display);
        try
        {
            action();
        }
        finally
        {
            errors = EndTrap(display, previous, errors) ? 0 : 1;
        }

        return errors == 0;
    }

    /// <summary>Starts ignoring X errors (see <see cref="Trapped"/>); returns the previous handler and the error count.</summary>
    internal static (nint Previous, int Errors) BeginTrap(nint display)
    {
        XSync(display, 0);
        return (XSetErrorHandler((nint)(delegate* unmanaged[Cdecl]<nint, nint, int>)&OnError), s_errors);
    }

    /// <summary>Ends <see cref="BeginTrap"/>; returns whether no error was raised meanwhile.</summary>
    internal static bool EndTrap(nint display, nint previous, int errors)
    {
        XSync(display, 0);
        XSetErrorHandler(previous);
        return s_errors == errors;
    }
}

/// <summary>The <c>XEvent</c> union (192 bytes) with the fields of the events used by drag and drop (LP64 offsets).</summary>
[StructLayout(LayoutKind.Explicit, Size = 192)]
internal unsafe struct XEvent
{
    [FieldOffset(0)]
    public int Type;

    [FieldOffset(16)]
    public int SendEvent;

    [FieldOffset(24)]
    public nint Display;

    /// <summary>The window of most events (<c>xany.window</c>); the owner of SelectionRequest, the requestor of SelectionNotify.</summary>
    [FieldOffset(32)]
    public nuint Window;

    // ClientMessage
    [FieldOffset(40)]
    public nuint MessageType;

    [FieldOffset(48)]
    public int Format;

    [FieldOffset(56)]
    public fixed long Data[5];

    // SelectionRequest (owner at 32)
    [FieldOffset(40)]
    public nuint RequestRequestor;

    [FieldOffset(48)]
    public nuint RequestSelection;

    [FieldOffset(56)]
    public nuint RequestTarget;

    [FieldOffset(64)]
    public nuint RequestProperty;

    [FieldOffset(72)]
    public nuint RequestTime;

    // SelectionNotify (requestor at 32)
    [FieldOffset(40)]
    public nuint NotifySelection;

    [FieldOffset(48)]
    public nuint NotifyTarget;

    [FieldOffset(56)]
    public nuint NotifyProperty;

    [FieldOffset(64)]
    public nuint NotifyTime;

    // PropertyNotify (window at 32)
    [FieldOffset(40)]
    public nuint PropertyAtom;

    [FieldOffset(48)]
    public nuint PropertyTime;

    [FieldOffset(56)]
    public int PropertyState;

    // SelectionClear (window at 32)
    [FieldOffset(40)]
    public nuint ClearSelection;

    internal ReadOnlySpan<nint> Longs
    {
        get
        {
            nint[] l = new nint[5];
            for (int i = 0; i < 5; i++)
            {
                l[i] = (nint)Data[i];
            }

            return l;
        }
    }
}
