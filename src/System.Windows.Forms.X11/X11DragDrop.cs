// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform.Sdl;
using System.Windows.Forms.Platform.X11.Native;

namespace System.Windows.Forms.Platform.X11;

/// <summary>
///  Drag and drop with other applications through the XDND protocol (version 5), on the display connection of the
///  platform. The same protocol code as the SDL3 backend's (<see cref="Xdnd"/>, <see cref="SdlDataFormats"/>), fed
///  directly by the event loop of <see cref="X11Platform"/>:
///  <list type="bullet">
///   <item>
///    Drop target: XdndEnter/Position/Leave/Drop drive <see cref="IPlatformDropTarget"/> (DragEnter/DragOver with the
///    data, DragLeave, DragDrop); the data is converted from <c>XdndSelection</c> on the first position (text, HTML,
///    RTF, files, images), and XdndStatus/XdndFinished report the effect chosen by the control under the pointer.
///   </item>
///   <item>
///    Drag source (<see cref="DoDragDrop"/>): a hidden helper window owns <c>XdndSelection</c> and answers its
///    conversions, the window under the pointer gets XdndEnter/Position/Leave/Drop, the accepted action becomes the
///    effect and the cursor shows it; the windows of the application are reached directly through their
///    <see cref="IPlatformDropTarget"/>. Mouse and keyboard events are not dispatched to the controls meanwhile.
///   </item>
///  </list>
///  Data larger than one X request is read incrementally (INCR) but only written whole (up to the maximum request
///  size, 16 MB with BIG-REQUESTS).
/// </summary>
internal sealed unsafe class X11DragDrop : IPlatformDragSource
{
    private const int SelectionTimeout = 2000;
    private const int FinishTimeout = 10000;

    private readonly X11Platform _platform;
    private readonly IntPtr _display;
    private readonly IntPtr _root;
    private readonly IntPtr _helper;
    private readonly Queue<XEvent> _sourceEvents = new();
    private readonly int _maxPropertyBytes;
    private long _ignoreButtonUpUntil;

    internal X11DragDrop(X11Platform platform)
    {
        _platform = platform;
        _display = platform.Display;
        _root = platform.Root;

        // An unmapped input-only window: owner of XdndSelection, requestor of the conversions, source window of drags.
        XSetWindowAttributes attributes = new() { EventMask = Xlib.PropertyChangeMask, OverrideRedirect = 1 };
        _helper = Xlib.XCreateWindow(_display, _root, -10, -10, 1, 1, 0, 0, Xlib.InputOnly, IntPtr.Zero, Xlib.CWEventMask | Xlib.CWOverrideRedirect, &attributes);
        long units = (long)Xlib.XExtendedMaxRequestSize(_display);
        if (units == 0)
        {
            units = (long)Xlib.XMaxRequestSize(_display);
        }

        _maxPropertyBytes = (int)Math.Min(int.MaxValue, Math.Max(0, (units * 4) - 1024));
        Xlib.XFlush(_display);
    }

    /// <summary>Whether a drag started by this application is running.</summary>
    internal bool IsDragging { get; private set; }

    private X11Atoms Atoms => _platform.Atoms;

    private IntPtr Atom(string name) => Atoms[name];

    private string? Name(IntPtr atom) => atom == IntPtr.Zero ? null : Atoms.Name(atom);

    /// <summary>Marks a window as an XDND version 5 target (popups and tooltips are not targets).</summary>
    internal void RegisterWindow(X11Window window)
    {
        if (!window.IsPopup)
        {
            _platform.SetProperty(window.XWindow, Xdnd.Aware, Xlib.XA_ATOM, [Xdnd.Version]);
        }
    }

    internal void Dispose()
    {
        Xlib.XDestroyWindow(_display, _helper);
        Xlib.XFlush(_display);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Events (from the platform's dispatch)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Takes the events of drag and drop; returns whether <paramref name="e"/> was consumed.</summary>
    internal bool Filter(XEvent* e)
    {
        switch (e->Type)
        {
            case Xlib.ClientMessage:
                {
                    IntPtr type = e->ClientMessage.MessageType;
                    if ((type == Atom(Xdnd.Enter) || type == Atom(Xdnd.Position) || type == Atom(Xdnd.Leave) || type == Atom(Xdnd.Drop))
                        && _platform.Find(e->Any.Window) is { } window)
                    {
                        HandleTargetEvent(window, e);
                        return true;
                    }

                    if ((type == Atom(Xdnd.Status) || type == Atom(Xdnd.Finished)) && e->Any.Window == _helper)
                    {
                        _sourceEvents.Enqueue(*e);
                        return true;
                    }

                    return false;
                }

            case Xlib.SelectionRequest when e->SelectionRequest.Owner == _helper:
                AnswerSelectionRequest(&e->SelectionRequest);
                return true;
            case Xlib.SelectionNotify when e->Selection.Requestor == _helper:
            case Xlib.SelectionClear or Xlib.PropertyNotify when e->Any.Window == _helper:
                return true;
            case Xlib.ButtonRelease:
                if (IsDragging)
                {
                    _buttonReleased = true;
                    return true;
                }

                if (_ignoreButtonUpUntil != 0)
                {
                    bool ignore = Environment.TickCount64 <= _ignoreButtonUpUntil;
                    _ignoreButtonUpUntil = 0;
                    return ignore;
                }

                return false;
            case Xlib.ButtonPress or Xlib.MotionNotify or Xlib.KeyPress or Xlib.KeyRelease or Xlib.EnterNotify or Xlib.LeaveNotify:
                return IsDragging;
            default:
                return false;
        }
    }

    /// <summary>The mouse button was released while a drag runs (an XInput 2 event).</summary>
    internal void OnButtonReleased() => _buttonReleased = true;

    // ---------------------------------------------------------------------------------------------------------
    // Drop target
    // ---------------------------------------------------------------------------------------------------------

    private IntPtr _dropSource;
    private int _dropVersion;
    private X11Window? _dropWindow;
    private string[] _dropTypes = [];
    private string[]? _dropActions;
    private PlatformDataContent? _dropContent;
    private bool _dropEntered;
    private Point _dropLocation;
    private DragDropEffects _dropAllowed;
    private DragDropEffects _dropEffect;

    private static ReadOnlySpan<nint> Longs(XEvent* e) => new((nint*)e->ClientMessage.Data, 5);

    private void HandleTargetEvent(X11Window window, XEvent* e)
    {
        ReadOnlySpan<nint> l = Longs(e);
        IntPtr type = e->ClientMessage.MessageType;
        if (type == Atom(Xdnd.Enter))
        {
            Xdnd.EnterMessage enter = Xdnd.DecodeEnter(l);
            EndDropTarget(leave: true);
            _dropSource = (IntPtr)enter.Source;
            _dropVersion = Math.Min(enter.Version, Xdnd.Version);
            _dropWindow = window;
            IntPtr[] types = [.. enter.Types.Select(t => (IntPtr)t)];
            if (enter.MoreTypes)
            {
                _platform.Trapped(() => types = ReadLongs(_dropSource, Atom(Xdnd.TypeList)));
            }

            _dropTypes = [.. types.Select(Name).OfType<string>()];
            return;
        }

        if (type == Atom(Xdnd.Position))
        {
            Xdnd.PositionMessage position = Xdnd.DecodePosition(l);
            if ((IntPtr)position.Source != _dropSource || window != _dropWindow)
            {
                return;
            }

            _dropContent ??= FetchContent((IntPtr)position.Time);
            if (_dropActions is null)
            {
                IntPtr[] actions = [];
                _platform.Trapped(() => actions = ReadLongs(_dropSource, Atom(Xdnd.ActionList)));
                _dropActions = [.. actions.Select(Name).OfType<string>()];
            }

            string? proposed = Name((IntPtr)position.Action);
            _dropAllowed = Xdnd.Allowed(proposed, _dropActions);
            Xlib.XTranslateCoordinates(_display, _root, window.XWindow, position.RootX, position.RootY, out int x, out int y, out _);
            _dropLocation = window.ToLogical(x, y);
            DragDropEffects effect = window.Sink is IPlatformDropTarget target
                ? target.OnDragOver(_dropLocation, _dropContent, QueryKeyState(), _dropAllowed) & _dropAllowed
                : DragDropEffects.None;
            _dropEntered = true;
            _dropEffect = Xdnd.Single(effect, Xdnd.EffectOf(proposed));
            SendToSource(Xdnd.Status, Xdnd.EncodeStatus((nuint)window.XWindow, _dropEffect != DragDropEffects.None, (nuint)ActionAtom(_dropEffect)));
            return;
        }

        if (type == Atom(Xdnd.Leave))
        {
            if ((IntPtr)l[0] == _dropSource)
            {
                EndDropTarget(leave: true);
            }

            return;
        }

        if (type == Atom(Xdnd.Drop))
        {
            Xdnd.DropMessage drop = Xdnd.DecodeDrop(l);
            if ((IntPtr)drop.Source != _dropSource || window != _dropWindow)
            {
                return;
            }

            DragDropEffects effect = DragDropEffects.None;
            if (window.Sink is IPlatformDropTarget target)
            {
                PlatformDataContent content = _dropContent ?? FetchContent((IntPtr)drop.Time);
                DragDropEffects allowed = _dropAllowed == DragDropEffects.None ? DragDropEffects.Copy : _dropAllowed;
                effect = Xdnd.Single(target.OnDragDrop(_dropLocation, content, QueryKeyState(), allowed) & allowed, _dropEffect);
            }
            else if (_dropContent?.Files is { Count: > 0 } files)
            {
                window.Sink.OnFilesDropped(_dropLocation, [.. files]);
                effect = DragDropEffects.Copy;
            }

            SendToSource(Xdnd.Finished, Xdnd.EncodeFinished((nuint)window.XWindow, effect != DragDropEffects.None, (nuint)ActionAtom(effect)));
            EndDropTarget(leave: false);
        }
    }

    private void SendToSource(string message, nint[] data)
    {
        IntPtr source = _dropSource;
        _platform.Trapped(() => SendClientMessage(source, source, Atom(message), data));
    }

    private void EndDropTarget(bool leave)
    {
        if (leave && _dropEntered && _dropWindow?.Sink is IPlatformDropTarget target)
        {
            target.OnDragLeave();
        }

        _dropSource = IntPtr.Zero;
        _dropWindow = null;
        _dropTypes = [];
        _dropActions = null;
        _dropContent = null;
        _dropEntered = false;
        _dropEffect = DragDropEffects.None;
        _dropAllowed = DragDropEffects.None;
    }

    private IntPtr ActionAtom(DragDropEffects effect) => Xdnd.ActionName(effect) is { } name ? Atom(name) : IntPtr.Zero;

    private int QueryKeyState()
    {
        Xlib.XQueryPointer(_display, _root, out _, out _, out _, out _, out _, out _, out uint mask);
        return Xdnd.KeyState(mask);
    }

    /// <summary>Converts the XDND selection to every format WinForms-NT understands.</summary>
    private PlatformDataContent FetchContent(IntPtr time)
        => SdlDataFormats.Decode(_dropTypes, mime => ConvertSelection(Atom(Xdnd.Selection), Atom(mime), time));

    /// <summary>Asks the owner of <paramref name="selection"/> for <paramref name="target"/> and waits for the data.</summary>
    private byte[]? ConvertSelection(IntPtr selection, IntPtr target, IntPtr time)
    {
        IntPtr property = Atom("WINFORMS_NT_SELECTION");
        Xlib.XDeleteProperty(_display, _helper, property);
        Xlib.XConvertSelection(_display, selection, target, property, _helper, time);
        Xlib.XFlush(_display);
        if (!WaitForEvent(Xlib.SelectionNotify, e => e.Selection.Selection == selection && e.Selection.Target == target, out XEvent notify))
        {
            return null;
        }

        if (notify.Selection.Property == IntPtr.Zero || !ReadProperty(_helper, notify.Selection.Property, delete: true, out IntPtr type, out byte[] bytes))
        {
            return null;
        }

        return type == Atom("INCR") ? ReadIncremental(notify.Selection.Property) : bytes;
    }

    /// <summary>Reads an INCR transfer: one chunk per property change, until an empty one.</summary>
    private byte[]? ReadIncremental(IntPtr property)
    {
        using MemoryStream data = new();
        while (true)
        {
            if (!WaitForEvent(Xlib.PropertyNotify, e => e.Property.Atom == property && e.Property.State == Xlib.PropertyNewValue, out _))
            {
                return null;
            }

            if (!ReadProperty(_helper, property, delete: true, out _, out byte[] chunk))
            {
                return null;
            }

            if (chunk.Length == 0)
            {
                return data.ToArray();
            }

            data.Write(chunk);
        }
    }

    /// <summary>Waits for an event of the helper window (taken from Xlib's queue).</summary>
    private bool WaitForEvent(int type, Func<XEvent, bool> match, out XEvent result)
    {
        long deadline = Environment.TickCount64 + SelectionTimeout;
        XEvent e;
        while (true)
        {
            while (Xlib.XCheckTypedWindowEvent(_display, _helper, type, &e) != 0)
            {
                if (match(e))
                {
                    result = e;
                    return true;
                }
            }

            if (Environment.TickCount64 > deadline)
            {
                result = default;
                return false;
            }

            Xlib.XFlush(_display);
            Thread.Sleep(1);
        }
    }

    /// <summary>A server timestamp (the time of a property change on the helper window), or CurrentTime.</summary>
    private IntPtr ServerTime()
    {
        IntPtr property = Atom("WINFORMS_NT_TIME");
        byte nothing = 0;
        Xlib.XChangeProperty(_display, _helper, property, Xlib.XA_ATOM, 8, Xlib.PropModeAppend, &nothing, 0);
        Xlib.XFlush(_display);
        return WaitForEvent(Xlib.PropertyNotify, e => e.Property.Atom == property, out XEvent e) ? e.Property.Time : IntPtr.Zero;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Drag source
    // ---------------------------------------------------------------------------------------------------------

    private PlatformDataContent? _dragContent;
    private IntPtr[] _dragTypes = [];
    private bool _buttonReleased;

    public DragDropEffects DoDragDrop(PlatformDataContent data, DragDropEffects allowedEffects, Func<DragDropEffects, bool>? giveFeedback)
    {
        allowedEffects &= DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link;
        if (IsDragging || data.IsEmpty || allowedEffects == DragDropEffects.None)
        {
            return DragDropEffects.None;
        }

        Xlib.XQueryPointer(_display, _root, out _, out _, out _, out _, out _, out _, out uint startMask);
        uint buttons = startMask & 0x1F00;
        if (buttons == 0)
        {
            return DragDropEffects.None;
        }

        IntPtr time = ServerTime();
        Xlib.XSetSelectionOwner(_display, Atom(Xdnd.Selection), _helper, time);
        if (Xlib.XGetSelectionOwner(_display, Atom(Xdnd.Selection)) != _helper)
        {
            return DragDropEffects.None;
        }

        _dragContent = data;
        _dragTypes = [.. SdlDataFormats.MimeTypes(data).Select(Atom)];
        WriteLongs(_helper, Atom(Xdnd.TypeList), Xlib.XA_ATOM, _dragTypes);
        IntPtr[] actions = [.. new[] { DragDropEffects.Copy, DragDropEffects.Move, DragDropEffects.Link }
            .Where(effect => (allowedEffects & effect) != 0).Select(ActionAtom)];
        WriteLongs(_helper, Atom(Xdnd.ActionList), Xlib.XA_ATOM, actions);

        X11Window? sourceWindow = _platform.PointerWindow;
        IntPtr sourceXid = sourceWindow?.XWindow ?? IntPtr.Zero;
        bool grabbed = sourceXid != IntPtr.Zero
            && Xlib.XGrabPointer(_display, sourceXid, 0, (uint)(Xlib.ButtonReleaseMask | Xlib.PointerMotionMask), Xlib.GrabModeAsync, Xlib.GrabModeAsync, IntPtr.Zero, IntPtr.Zero, time) == Xlib.GrabSuccess;
        Xlib.XFlush(_display);

        DragSession session = new(this, data, allowedEffects, time, giveFeedback, grabbed, sourceWindow);
        IsDragging = true;
        _buttonReleased = false;
        _sourceEvents.Clear();
        try
        {
            int lastX = int.MinValue;
            int lastY = int.MinValue;
            uint lastMask = 0;
            byte escape = Xlib.XKeysymToKeycode(_display, 0xFF1B);
            byte* keys = stackalloc byte[32];
            while (true)
            {
                _platform.ProcessEvents(TimeSpan.FromMilliseconds(8));
                session.HandleSourceEvents();
                Xlib.XQueryPointer(_display, _root, out _, out _, out int x, out int y, out _, out _, out uint mask);
                Xlib.XQueryKeymap(_display, keys);
                if (escape != 0 && (keys[escape >> 3] & (1 << (escape & 7))) != 0)
                {
                    session.Cancel();
                    return DragDropEffects.None;
                }

                if ((mask & buttons) == 0 || _buttonReleased)
                {
                    session.Move(x, y, mask);
                    return session.Drop();
                }

                if (x != lastX || y != lastY || mask != lastMask)
                {
                    lastX = x;
                    lastY = y;
                    lastMask = mask;
                    session.Move(x, y, mask);
                }

                session.Resend();
            }
        }
        finally
        {
            IsDragging = false;
            session.End();
            if (grabbed)
            {
                Xlib.XUngrabPointer(_display, IntPtr.Zero);
            }

            if (Xlib.XGetSelectionOwner(_display, Atom(Xdnd.Selection)) == _helper)
            {
                Xlib.XSetSelectionOwner(_display, Atom(Xdnd.Selection), IntPtr.Zero, time);
            }

            Xlib.XDeleteProperty(_display, _helper, Atom(Xdnd.TypeList));
            Xlib.XDeleteProperty(_display, _helper, Atom(Xdnd.ActionList));
            Xlib.XFlush(_display);
            _dragContent = null;
            _dragTypes = [];

            // The release that ended the drag is not a click (when it has not been seen yet).
            _ignoreButtonUpUntil = _buttonReleased ? 0 : Environment.TickCount64 + 500;
        }
    }

    /// <summary>Answers a conversion of <c>XdndSelection</c> with the data of the running drag.</summary>
    private void AnswerSelectionRequest(XSelectionRequestEvent* request)
    {
        IntPtr requestor = request->Requestor;
        IntPtr target = request->Target;
        IntPtr property = request->Property != IntPtr.Zero ? request->Property : target;
        XEvent reply = default;
        reply.Selection.Type = Xlib.SelectionNotify;
        reply.Selection.Requestor = requestor;
        reply.Selection.Selection = request->Selection;
        reply.Selection.Target = target;
        reply.Selection.Property = IntPtr.Zero;
        reply.Selection.Time = request->Time;
        if (_dragContent is { } content && request->Selection == Atom(Xdnd.Selection))
        {
            if (target == Atom("TARGETS"))
            {
                IntPtr[] targets = [Atom("TARGETS"), .. _dragTypes];
                if (_platform.Trapped(() => WriteLongs(requestor, property, Xlib.XA_ATOM, targets)))
                {
                    reply.Selection.Property = property;
                }
            }
            else if (Name(target) is { } mime && SdlDataFormats.Encode(content, mime) is { } bytes && bytes.Length <= _maxPropertyBytes)
            {
                bool written = _platform.Trapped(() =>
                {
                    fixed (byte* data = bytes)
                    {
                        Xlib.XChangeProperty(_display, requestor, property, target, 8, Xlib.PropModeReplace, data, bytes.Length);
                    }
                });
                if (written)
                {
                    reply.Selection.Property = property;
                }
            }
        }

        XEvent* message = &reply;
        Xlib.XSync(_display, 0);
        X11Platform.TakeLastError();
        Xlib.XSendEvent(_display, requestor, 0, 0, message);
        Xlib.XSync(_display, 0);
        X11Platform.TakeLastError();
    }

    // The cursors of the drag feedback, from the cursor theme (libXcursor) or the core cursor font.
    private readonly Dictionary<DragDropEffects, IntPtr> _cursors = [];

    private IntPtr Cursor(DragDropEffects effect)
    {
        if (_cursors.TryGetValue(effect, out IntPtr cursor))
        {
            return cursor;
        }

        string[] names = effect switch
        {
            DragDropEffects.Copy => ["dnd-copy", "copy"],
            DragDropEffects.Move => ["dnd-move", "dnd-none", "default"],
            DragDropEffects.Link => ["dnd-link", "alias", "link"],
            _ => ["dnd-no-drop", "no-drop", "not-allowed", "forbidden", "crossed_circle"],
        };
        foreach (string name in names)
        {
            cursor = X11Cursors.LoadThemed(_display, name);
            if (cursor != IntPtr.Zero)
            {
                break;
            }
        }

        if (cursor == IntPtr.Zero)
        {
            cursor = Xlib.XCreateFontCursor(_display, effect == DragDropEffects.None ? 24u /* XC_circle */ : 68u /* XC_left_ptr */);
        }

        _cursors[effect] = cursor;
        return cursor;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Properties and messages
    // ---------------------------------------------------------------------------------------------------------

    private IntPtr[] ReadLongs(IntPtr window, IntPtr property)
        => _platform.GetWindowProperty(window, property, Xlib.AnyPropertyType) is { } values ? [.. values.Select(v => (IntPtr)v)] : [];

    private void WriteLongs(IntPtr window, IntPtr property, IntPtr type, IntPtr[] values)
    {
        fixed (IntPtr* data = values)
        {
            Xlib.XChangeProperty(_display, window, property, type, 32, Xlib.PropModeReplace, data, values.Length);
        }
    }

    private bool ReadProperty(IntPtr window, IntPtr property, bool delete, out IntPtr type, out byte[] bytes)
    {
        bytes = [];
        if (Xlib.XGetWindowProperty(_display, window, property, 0, 1 << 28, delete ? 1 : 0, Xlib.AnyPropertyType, out type, out int format, out ulong items, out _, out byte* data) != 0)
        {
            return false;
        }

        try
        {
            if (type == IntPtr.Zero)
            {
                return false;
            }

            int unit = format switch
            {
                32 => sizeof(long),
                16 => sizeof(short),
                _ => 1,
            };
            bytes = data == null ? [] : new ReadOnlySpan<byte>(data, (int)items * unit).ToArray();
            return true;
        }
        finally
        {
            if (data != null)
            {
                Xlib.XFree(data);
            }
        }
    }

    private void SendClientMessage(IntPtr destination, IntPtr window, IntPtr messageType, ReadOnlySpan<nint> data)
        => _platform.SendClientMessage(destination, window, messageType, data[0], data[1], data[2], data[3], data[4]);

    /// <summary>One drag: the target under the pointer and the XDND conversation with it.</summary>
    private sealed class DragSession
    {
        private readonly X11DragDrop _owner;
        private readonly PlatformDataContent _data;
        private readonly DragDropEffects _allowed;
        private readonly IntPtr _time;
        private readonly Func<DragDropEffects, bool>? _giveFeedback;
        private readonly bool _grabbed;
        private readonly X11Window? _sourceWindow;

        private IntPtr _target;          // the XDND-aware top-level window of another application under the pointer
        private IntPtr _targetProxy;     // where its messages go (XdndProxy, or the window itself)
        private int _version;
        private X11Window? _ownTarget;   // or a window of this application
        private bool _waitingStatus;
        private long _statusSent;
        private bool _moved;
        private bool _accepted;
        private DragDropEffects _targetEffect;
        private int _x;
        private int _y;
        private uint _mask;
        private DragDropEffects _effect = (DragDropEffects)(-1);
        private bool _cursorSet;

        internal DragSession(X11DragDrop owner, PlatformDataContent data, DragDropEffects allowed, IntPtr time, Func<DragDropEffects, bool>? giveFeedback, bool grabbed, X11Window? sourceWindow)
        {
            _owner = owner;
            _data = data;
            _allowed = allowed;
            _time = time;
            _giveFeedback = giveFeedback;
            _grabbed = grabbed;
            _sourceWindow = sourceWindow;
        }

        private IntPtr Display => _owner._display;

        /// <summary>The pointer moved (root coordinates) or the modifiers changed.</summary>
        internal void Move(int x, int y, uint mask)
        {
            _x = x;
            _y = y;
            _mask = mask;
            int keyState = Xdnd.KeyState(mask);
            (IntPtr target, IntPtr proxy, int version, X11Window? own) = FindTarget(x, y);
            if (own != _ownTarget || target != _target)
            {
                LeaveTarget();
                _ownTarget = own;
                _target = target;
                _targetProxy = proxy;
                _version = Math.Min(version, Xdnd.Version);
                if (target != IntPtr.Zero)
                {
                    Send(Xdnd.Enter, Xdnd.EncodeEnter((nuint)_owner._helper, _version, [.. _owner._dragTypes.Select(t => (nuint)t)]));
                }
            }

            DragDropEffects effect = DragDropEffects.None;
            if (_ownTarget is { } window)
            {
                Xlib.XTranslateCoordinates(Display, _owner._root, window.XWindow, x, y, out int wx, out int wy, out _);
                effect = window.Sink is IPlatformDropTarget dropTarget
                    ? dropTarget.OnDragOver(window.ToLogical(wx, wy), _data, keyState, _allowed) & _allowed
                    : DragDropEffects.None;
            }
            else if (_target != IntPtr.Zero)
            {
                _moved = true;
                SendPosition();
                effect = _accepted ? _targetEffect : DragDropEffects.None;
            }

            Feedback(effect);
        }

        /// <summary>Sends the latest position when the target answered the previous one (or stopped answering).</summary>
        internal void Resend()
        {
            if (_target != IntPtr.Zero && _waitingStatus && Environment.TickCount64 - _statusSent > 1000)
            {
                _waitingStatus = false;
            }

            if (_target != IntPtr.Zero && _moved)
            {
                SendPosition();
            }
        }

        private void SendPosition()
        {
            if (_waitingStatus)
            {
                return;
            }

            DragDropEffects proposed = Xdnd.Propose(_allowed, Xdnd.KeyState(_mask));
            Send(Xdnd.Position, Xdnd.EncodePosition((nuint)_owner._helper, _x, _y, (nuint)_time, (nuint)_owner.ActionAtom(proposed)));
            _moved = false;
            _waitingStatus = true;
            _statusSent = Environment.TickCount64;
        }

        /// <summary>Handles the XdndStatus and XdndFinished messages queued by the dispatch.</summary>
        internal FinishedResult? HandleSourceEvents()
        {
            FinishedResult? finished = null;
            while (_owner._sourceEvents.TryDequeue(out XEvent e))
            {
                ReadOnlySpan<nint> l = Longs(&e);
                if (e.ClientMessage.MessageType == _owner.Atom(Xdnd.Status))
                {
                    Xdnd.StatusMessage status = Xdnd.DecodeStatus(l);
                    if ((IntPtr)status.Target != _target)
                    {
                        continue;
                    }

                    _waitingStatus = false;
                    _accepted = status.Accept;
                    DragDropEffects effect = Xdnd.EffectOf(_owner.Name((IntPtr)status.Action)) & _allowed;
                    _targetEffect = effect == DragDropEffects.None && _accepted ? Xdnd.Single(_allowed) : effect;
                    Feedback(_accepted ? _targetEffect : DragDropEffects.None);
                }
                else if (e.ClientMessage.MessageType == _owner.Atom(Xdnd.Finished))
                {
                    Xdnd.FinishedMessage message = Xdnd.DecodeFinished(l, _version);
                    if ((IntPtr)message.Target == _target)
                    {
                        finished = new FinishedResult(message.Accepted, message.Action == 0
                            ? _targetEffect
                            : Xdnd.EffectOf(_owner.Name((IntPtr)message.Action)) & _allowed);
                    }
                }
            }

            return finished;
        }

        internal readonly record struct FinishedResult(bool Accepted, DragDropEffects Effect);

        /// <summary>The mouse button was released: drops on the target, returns the effect it performed.</summary>
        internal DragDropEffects Drop()
        {
            if (_ownTarget is { } window)
            {
                _ownTarget = null;
                if (window.Sink is not IPlatformDropTarget dropTarget)
                {
                    return DragDropEffects.None;
                }

                Xlib.XTranslateCoordinates(Display, _owner._root, window.XWindow, _x, _y, out int wx, out int wy, out _);
                return dropTarget.OnDragDrop(window.ToLogical(wx, wy), _data, Xdnd.KeyState(_mask), _allowed) & _allowed;
            }

            if (_target == IntPtr.Zero)
            {
                return DragDropEffects.None;
            }

            // The answer to the last position decides.
            long deadline = Environment.TickCount64 + 1000;
            while (_waitingStatus && Environment.TickCount64 < deadline)
            {
                _owner._platform.ProcessEvents(TimeSpan.FromMilliseconds(8));
                HandleSourceEvents();
            }

            if (_waitingStatus || !_accepted || _targetEffect == DragDropEffects.None)
            {
                LeaveTarget();
                return DragDropEffects.None;
            }

            Send(Xdnd.Drop, Xdnd.EncodeDrop((nuint)_owner._helper, (nuint)_time));
            deadline = Environment.TickCount64 + FinishTimeout;
            while (Environment.TickCount64 < deadline)
            {
                _owner._platform.ProcessEvents(TimeSpan.FromMilliseconds(8));
                if (HandleSourceEvents() is { } finished)
                {
                    _target = IntPtr.Zero;
                    return finished.Accepted ? finished.Effect : DragDropEffects.None;
                }
            }

            // No XdndFinished: the target is gone or hung; report nothing done (a move must not delete the data).
            _target = IntPtr.Zero;
            return DragDropEffects.None;
        }

        internal void Cancel() => LeaveTarget();

        internal void End()
        {
            LeaveTarget();
            if (_cursorSet && !_grabbed)
            {
                _sourceWindow?.RestoreCursor();
            }
        }

        private void LeaveTarget()
        {
            if (_ownTarget is { } window)
            {
                (window.Sink as IPlatformDropTarget)?.OnDragLeave();
                _ownTarget = null;
            }

            if (_target != IntPtr.Zero)
            {
                Send(Xdnd.Leave, Xdnd.EncodeLeave((nuint)_owner._helper));
                _target = IntPtr.Zero;
            }

            _waitingStatus = false;
            _accepted = false;
            _moved = false;
            _targetEffect = DragDropEffects.None;
        }

        private void Send(string message, nint[] data)
        {
            IntPtr target = _target;
            IntPtr destination = _targetProxy != IntPtr.Zero ? _targetProxy : target;
            _owner._platform.Trapped(() => _owner.SendClientMessage(destination, target, _owner.Atom(message), data));
        }

        private void Feedback(DragDropEffects effect)
        {
            if (effect == _effect)
            {
                return;
            }

            _effect = effect;
            bool useDefault = _giveFeedback?.Invoke(effect) ?? true;
            if (!useDefault)
            {
                return;
            }

            IntPtr cursor = _owner.Cursor(effect);
            if (_grabbed)
            {
                Xlib.XChangeActivePointerGrab(Display, (uint)(Xlib.ButtonReleaseMask | Xlib.PointerMotionMask), cursor, IntPtr.Zero);
            }
            else if (_sourceWindow is not null)
            {
                // The implicit grab of the pressed button shows the cursor of the window it started in.
                Xlib.XDefineCursor(Display, _sourceWindow.XWindow, cursor);
                _cursorSet = true;
            }

            Xlib.XFlush(Display);
        }

        /// <summary>The window under the root point: a window of this application, or an XDND-aware window (and its proxy and version).</summary>
        private (IntPtr Target, IntPtr Proxy, int Version, X11Window? Own) FindTarget(int x, int y)
        {
            (IntPtr, IntPtr, int, X11Window?) found = default;
            IntPtr root = _owner._root;
            IntPtr display = Display;
            _owner._platform.Trapped(() =>
            {
                IntPtr window = root;
                for (int depth = 0; depth < 32; depth++)
                {
                    if (Xlib.XTranslateCoordinates(display, root, window, x, y, out _, out _, out IntPtr child) == 0 || child == IntPtr.Zero)
                    {
                        return;
                    }

                    window = child;
                    if (_owner._platform.Find(window) is { } own)
                    {
                        found = own.IsPopup ? default : (IntPtr.Zero, IntPtr.Zero, 0, own);
                        return;
                    }

                    IntPtr[] aware = _owner.ReadLongs(window, _owner.Atom(Xdnd.Aware));
                    if (aware.Length > 0)
                    {
                        int version = (int)aware[0];
                        if (version < Xdnd.MinimumVersion)
                        {
                            return;
                        }

                        IntPtr[] proxy = _owner.ReadLongs(window, _owner.Atom(Xdnd.Proxy));
                        found = (window, proxy.Length > 0 ? proxy[0] : IntPtr.Zero, version, null);
                        return;
                    }
                }
            });
            return found;
        }
    }
}
