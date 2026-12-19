// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SDL;
using static SDL.SDL3;
using static System.Windows.Forms.Platform.Sdl.X11Native;

namespace System.Windows.Forms.Platform.Sdl;

/// <summary>
///  Drag and drop with other applications on X11 through the XDND protocol (version 5), on the display connection of
///  SDL. SDL's own XDND support only reports a drop of files or text, accepts every drag as a copy and gives no data
///  before the drop; this class replaces it: an X11 event hook (<c>SDL_SetX11EventHook</c>) takes the XDND client
///  messages of the WinForms-NT windows and the selection events of a hidden helper window before SDL sees them.
///  <list type="bullet">
///   <item>
///    Drop target: XdndEnter/Position/Leave/Drop drive <see cref="IPlatformDropTarget"/> (DragEnter/DragOver with the
///    data, DragLeave, DragDrop); the data is converted from <c>XdndSelection</c> on the first position (text, HTML,
///    RTF, files, images), and XdndStatus/XdndFinished report the effect chosen by the control under the pointer.
///   </item>
///   <item>
///    Drag source (<see cref="DoDragDrop"/>): the helper window owns <c>XdndSelection</c> and answers its conversions,
///    the window under the pointer gets XdndEnter/Position/Leave/Drop, the accepted action becomes the effect and the
///    cursor shows it; the WinForms-NT windows of the application are reached directly through their
///    <see cref="IPlatformDropTarget"/>.
///   </item>
///  </list>
///  The hook only queues events; they are handled at the end of <see cref="SdlPlatform.ProcessEvents"/> (target) or by
///  the drag loop (source), outside SDL's event pump. Data larger than one X request is read incrementally (INCR) but
///  only written whole (up to the maximum request size, 16 MB with BIG-REQUESTS).
/// </summary>
internal sealed unsafe class X11DragDrop : IPlatformDragSource
{
    private const int SelectionTimeout = 2000;
    private const int FinishTimeout = 10000;

    private static X11DragDrop? s_current;

    private readonly SdlPlatform _platform;
    private readonly nint _display;
    private readonly nuint _root;
    private readonly nuint _helper;
    private readonly Dictionary<string, nuint> _atoms = [];
    private readonly Dictionary<nuint, string?> _names = [];
    private readonly Queue<XEvent> _targetEvents = new();
    private readonly Queue<XEvent> _sourceEvents = new();
    private readonly int _maxPropertyBytes;
    private bool _targetScheduled;

    private X11DragDrop(SdlPlatform platform, nint display)
    {
        _platform = platform;
        _display = display;
        _root = XDefaultRootWindow(display);

        // An unmapped input-only window: owner of XdndSelection, requestor of the conversions, source window of drags.
        _helper = XCreateWindow(display, _root, -10, -10, 1, 1, 0, 0, InputOnly, 0, 0, 0);
        XSelectInput(display, _helper, PropertyChangeMask);
        nint units = XExtendedMaxRequestSize(display);
        if (units == 0)
        {
            units = XMaxRequestSize(display);
        }

        _maxPropertyBytes = (int)Math.Min(int.MaxValue, Math.Max(0, (units * 4) - 1024));
        XFlush(display);
    }

    /// <summary>Starts XDND on the SDL display connection <paramref name="display"/>.</summary>
    internal static X11DragDrop Create(SdlPlatform platform, nint display)
    {
        X11DragDrop dnd = new(platform, display);
        s_current = dnd;
        SDL_SetX11EventHook(&Hook, 0);
        return dnd;
    }

    /// <summary>Whether a drag started by this application is running (SDL mouse events are not dispatched meanwhile).</summary>
    internal bool IsDragging { get; private set; }

    /// <summary>Marks <paramref name="window"/> (an X11 window of SDL) as an XDND version 5 target.</summary>
    internal void RegisterWindow(nuint window)
    {
        nuint version = Xdnd.Version;
        WriteLongs(_display, window, Atom(Xdnd.Aware), XA_ATOM, new ReadOnlySpan<nuint>(&version, 1));
        XFlush(_display);
    }

    internal void Dispose()
    {
        if (s_current == this)
        {
            SDL_SetX11EventHook(null, 0);
            s_current = null;
        }

        XDestroyWindow(_display, _helper);
        XFlush(_display);
    }

    private nuint Atom(string name)
    {
        if (!_atoms.TryGetValue(name, out nuint atom))
        {
            atom = XInternAtom(_display, name, 0);
            _atoms[name] = atom;
            _names[atom] = name;
        }

        return atom;
    }

    private string? Name(nuint atom)
    {
        if (atom == 0)
        {
            return null;
        }

        if (!_names.TryGetValue(atom, out string? name))
        {
            name = AtomName(_display, atom);
            _names[atom] = name;
        }

        return name;
    }

    // ---------------------------------------------------------------------------------------------------------
    // The event hook (inside SDL's event pump: queue only)
    // ---------------------------------------------------------------------------------------------------------

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static SDLBool Hook(nint userdata, nint xevent)
    {
        try
        {
            return s_current is not { } current || current.Filter((XEvent*)xevent);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"WinForms-NT: X11 drag and drop: {ex}");
            return true;
        }
    }

    /// <summary>Takes the events of drag and drop; returns whether SDL handles the event.</summary>
    private bool Filter(XEvent* ev)
    {
        switch (ev->Type)
        {
            case ClientMessage:
                {
                    nuint type = ev->MessageType;
                    if ((type == Atom(Xdnd.Enter) || type == Atom(Xdnd.Position) || type == Atom(Xdnd.Leave) || type == Atom(Xdnd.Drop))
                        && _platform.FindX11Window(ev->Window) is not null)
                    {
                        _targetEvents.Enqueue(*ev);
                        if (!_targetScheduled)
                        {
                            _targetScheduled = true;
                            _platform.Defer(ProcessTargetEvents);
                        }

                        return false;
                    }

                    if ((type == Atom(Xdnd.Status) || type == Atom(Xdnd.Finished)) && ev->Window == _helper)
                    {
                        _sourceEvents.Enqueue(*ev);
                        return false;
                    }

                    return true;
                }

            case SelectionRequest when ev->Window == _helper:
                AnswerSelectionRequest(ev);
                return false;
            case SelectionNotify or SelectionClear or PropertyNotify when ev->Window == _helper:
                return false;
            default:
                return true;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Drop target
    // ---------------------------------------------------------------------------------------------------------

    private nuint _dropSource;
    private int _dropVersion;
    private SdlWindow? _dropWindow;
    private string[] _dropTypes = [];
    private string[]? _dropActions;
    private PlatformDataContent? _dropContent;
    private bool _dropEntered;
    private Point _dropLocation;
    private DragDropEffects _dropAllowed;
    private DragDropEffects _dropEffect;

    private void ProcessTargetEvents()
    {
        _targetScheduled = false;
        while (_targetEvents.TryDequeue(out XEvent ev))
        {
            if (_platform.FindX11Window(ev.Window) is { } window)
            {
                HandleTargetEvent(window, ev);
            }
        }
    }

    private void HandleTargetEvent(SdlWindow window, XEvent ev)
    {
        ReadOnlySpan<nint> l = ev.Longs;
        nuint type = ev.MessageType;
        if (type == Atom(Xdnd.Enter))
        {
            Xdnd.EnterMessage enter = Xdnd.DecodeEnter(l);
            EndDropTarget(leave: true);
            _dropSource = enter.Source;
            _dropVersion = Math.Min(enter.Version, Xdnd.Version);
            _dropWindow = window;
            nuint[] types = enter.Types;
            if (enter.MoreTypes)
            {
                Trapped(_display, () => types = ReadLongs(_display, enter.Source, Atom(Xdnd.TypeList)));
            }

            _dropTypes = [.. types.Select(Name).OfType<string>()];
            return;
        }

        if (type == Atom(Xdnd.Position))
        {
            Xdnd.PositionMessage position = Xdnd.DecodePosition(l);
            if (position.Source != _dropSource || window != _dropWindow)
            {
                return;
            }

            _dropContent ??= FetchContent(position.Time);
            if (_dropActions is null)
            {
                nuint[] actions = [];
                Trapped(_display, () => actions = ReadLongs(_display, _dropSource, Atom(Xdnd.ActionList)));
                _dropActions = [.. actions.Select(Name).OfType<string>()];
            }

            string? proposed = Name(position.Action);
            _dropAllowed = Xdnd.Allowed(proposed, _dropActions);
            XTranslateCoordinates(_display, _root, (nuint)window.X11Handles.Window, position.RootX, position.RootY, out int x, out int y, out _);
            _dropLocation = window.ToLogical(x, y);
            DragDropEffects effect = window.Sink is IPlatformDropTarget target
                ? target.OnDragOver(_dropLocation, _dropContent, QueryKeyState(), _dropAllowed) & _dropAllowed
                : DragDropEffects.None;
            _dropEntered = true;
            _dropEffect = Xdnd.Single(effect, Xdnd.EffectOf(proposed));
            SendToSource(Xdnd.Status, Xdnd.EncodeStatus((nuint)window.X11Handles.Window, _dropEffect != DragDropEffects.None, ActionAtom(_dropEffect)));
            return;
        }

        if (type == Atom(Xdnd.Leave))
        {
            if ((nuint)l[0] == _dropSource)
            {
                EndDropTarget(leave: true);
            }

            return;
        }

        if (type == Atom(Xdnd.Drop))
        {
            Xdnd.DropMessage drop = Xdnd.DecodeDrop(l);
            if (drop.Source != _dropSource || window != _dropWindow)
            {
                return;
            }

            DragDropEffects effect = DragDropEffects.None;
            if (window.Sink is IPlatformDropTarget target)
            {
                PlatformDataContent content = _dropContent ?? FetchContent(drop.Time);
                DragDropEffects allowed = _dropAllowed == DragDropEffects.None ? DragDropEffects.Copy : _dropAllowed;
                effect = Xdnd.Single(target.OnDragDrop(_dropLocation, content, QueryKeyState(), allowed) & allowed, _dropEffect);
            }

            SendToSource(Xdnd.Finished, Xdnd.EncodeFinished((nuint)window.X11Handles.Window, effect != DragDropEffects.None, ActionAtom(effect)));
            EndDropTarget(leave: false);
        }
    }

    private void SendToSource(string message, nint[] data)
    {
        nuint source = _dropSource;
        Trapped(_display, () => SendClientMessage(_display, source, source, Atom(message), data));
    }

    private void EndDropTarget(bool leave)
    {
        if (leave && _dropEntered && _dropWindow?.Sink is IPlatformDropTarget target)
        {
            target.OnDragLeave();
        }

        _dropSource = 0;
        _dropWindow = null;
        _dropTypes = [];
        _dropActions = null;
        _dropContent = null;
        _dropEntered = false;
        _dropEffect = DragDropEffects.None;
        _dropAllowed = DragDropEffects.None;
    }

    private nuint ActionAtom(DragDropEffects effect) => Xdnd.ActionName(effect) is { } name ? Atom(name) : 0;

    private int QueryKeyState()
    {
        XQueryPointer(_display, _root, out _, out _, out _, out _, out _, out _, out uint mask);
        return Xdnd.KeyState(mask);
    }

    /// <summary>Converts the XDND selection to every format WinForms-NT understands.</summary>
    private PlatformDataContent FetchContent(nuint time)
        => SdlDataFormats.Decode(_dropTypes, mime => ConvertSelection(Atom(Xdnd.Selection), Atom(mime), time));

    /// <summary>Asks the owner of <paramref name="selection"/> for <paramref name="target"/> and waits for the data.</summary>
    private byte[]? ConvertSelection(nuint selection, nuint target, nuint time)
    {
        nuint property = Atom("WINFORMS_NT_SELECTION");
        XDeleteProperty(_display, _helper, property);
        XConvertSelection(_display, selection, target, property, _helper, time);
        XFlush(_display);
        if (!WaitForEvent(SelectionNotify, e => e.NotifySelection == selection && e.NotifyTarget == target, out XEvent notify))
        {
            return null;
        }

        if (notify.NotifyProperty == 0
            || !ReadProperty(_display, _helper, notify.NotifyProperty, delete: true, out nuint type, out _, out byte[] bytes))
        {
            return null;
        }

        return type == Atom("INCR") ? ReadIncremental(notify.NotifyProperty) : bytes;
    }

    /// <summary>Reads an INCR transfer: one chunk per property change, until an empty one.</summary>
    private byte[]? ReadIncremental(nuint property)
    {
        using MemoryStream data = new();
        while (true)
        {
            if (!WaitForEvent(PropertyNotify, e => e.PropertyAtom == property && e.PropertyState == PropertyNewValue, out _))
            {
                return null;
            }

            if (!ReadProperty(_display, _helper, property, delete: true, out _, out _, out byte[] chunk))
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

    /// <summary>Waits for an event of the helper window (taken from Xlib's queue before SDL sees it).</summary>
    private bool WaitForEvent(int type, Func<XEvent, bool> match, out XEvent result)
    {
        long deadline = Environment.TickCount64 + SelectionTimeout;
        XEvent ev;
        while (true)
        {
            while (XCheckTypedWindowEvent(_display, _helper, type, &ev) != 0)
            {
                if (match(ev))
                {
                    result = ev;
                    return true;
                }
            }

            if (Environment.TickCount64 > deadline)
            {
                result = default;
                return false;
            }

            Thread.Sleep(1);
        }
    }

    /// <summary>A server timestamp (the time of a property change on the helper window), or CurrentTime.</summary>
    private nuint ServerTime()
    {
        nuint property = Atom("WINFORMS_NT_TIME");
        byte nothing = 0;
        XChangeProperty(_display, _helper, property, XA_ATOM, 8, 2 /* PropModeAppend */, &nothing, 0);
        XFlush(_display);
        return WaitForEvent(PropertyNotify, e => e.PropertyAtom == property, out XEvent ev) ? ev.PropertyTime : 0;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Drag source
    // ---------------------------------------------------------------------------------------------------------

    private PlatformDataContent? _dragContent;
    private nuint[] _dragTypes = [];

    /// <summary>The SDL mouse button released while a drag runs (seen in <see cref="SdlPlatform"/>'s dispatch).</summary>
    internal void OnButtonReleased() => _buttonReleased = true;

    private bool _buttonReleased;

    public DragDropEffects DoDragDrop(PlatformDataContent data, DragDropEffects allowedEffects, Func<DragDropEffects, bool>? giveFeedback)
    {
        allowedEffects &= DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link;
        if (IsDragging || data.IsEmpty || allowedEffects == DragDropEffects.None)
        {
            return DragDropEffects.None;
        }

        XQueryPointer(_display, _root, out _, out _, out _, out _, out _, out _, out uint startMask);
        uint buttons = startMask & 0x1F00;
        if (buttons == 0)
        {
            return DragDropEffects.None;
        }

        nuint time = ServerTime();
        XSetSelectionOwner(_display, Atom(Xdnd.Selection), _helper, time);
        if (XGetSelectionOwner(_display, Atom(Xdnd.Selection)) != _helper)
        {
            return DragDropEffects.None;
        }

        _dragContent = data;
        _dragTypes = [.. SdlDataFormats.MimeTypes(data).Select(Atom)];
        WriteLongs(_display, _helper, Atom(Xdnd.TypeList), XA_ATOM, _dragTypes);
        nuint[] actions = [.. new[] { DragDropEffects.Copy, DragDropEffects.Move, DragDropEffects.Link }
            .Where(effect => (allowedEffects & effect) != 0).Select(ActionAtom)];
        WriteLongs(_display, _helper, Atom(Xdnd.ActionList), XA_ATOM, actions);

        SdlWindow? sourceWindow = _platform.MouseFocusWindow;
        nuint sourceXid = sourceWindow is null ? 0 : (nuint)sourceWindow.X11Handles.Window;
        bool grabbed = sourceXid != 0
            && XGrabPointer(_display, sourceXid, 0, (uint)(ButtonReleaseMask | PointerMotionMask), GrabModeAsync, GrabModeAsync, 0, 0, time) == GrabSuccess;
        XFlush(_display);

        DragSession session = new(this, data, allowedEffects, time, giveFeedback, grabbed, sourceXid);
        IsDragging = true;
        _buttonReleased = false;
        _sourceEvents.Clear();
        try
        {
            int lastX = int.MinValue;
            int lastY = int.MinValue;
            uint lastMask = 0;
            byte escape = XKeysymToKeycode(_display, 0xFF1B);
            byte* keys = stackalloc byte[32];
            while (true)
            {
                _platform.ProcessEvents(TimeSpan.FromMilliseconds(8));
                session.HandleSourceEvents();
                XQueryPointer(_display, _root, out _, out _, out int x, out int y, out _, out _, out uint mask);
                XQueryKeymap(_display, keys);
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
                XUngrabPointer(_display, 0);
            }

            if (XGetSelectionOwner(_display, Atom(Xdnd.Selection)) == _helper)
            {
                XSetSelectionOwner(_display, Atom(Xdnd.Selection), 0, time);
            }

            XDeleteProperty(_display, _helper, Atom(Xdnd.TypeList));
            XDeleteProperty(_display, _helper, Atom(Xdnd.ActionList));
            XFlush(_display);
            _dragContent = null;
            _dragTypes = [];
            _platform.AfterDrag(_buttonReleased);
        }
    }

    /// <summary>Answers a conversion of <c>XdndSelection</c> with the data of the running drag.</summary>
    private void AnswerSelectionRequest(XEvent* request)
    {
        nuint requestor = request->RequestRequestor;
        nuint target = request->RequestTarget;
        nuint property = request->RequestProperty != 0 ? request->RequestProperty : target;
        XEvent reply = default;
        reply.Type = SelectionNotify;
        reply.Window = requestor;
        reply.NotifySelection = request->RequestSelection;
        reply.NotifyTarget = target;
        reply.NotifyProperty = 0;
        reply.NotifyTime = request->RequestTime;
        if (_dragContent is { } content && request->RequestSelection == Atom(Xdnd.Selection))
        {
            if (target == Atom("TARGETS"))
            {
                nuint[] targets = [Atom("TARGETS"), .. _dragTypes];
                if (Trapped(_display, () => WriteLongs(_display, requestor, property, XA_ATOM, targets)))
                {
                    reply.NotifyProperty = property;
                }
            }
            else if (Name(target) is { } mime && SdlDataFormats.Encode(content, mime) is { } bytes && bytes.Length <= _maxPropertyBytes)
            {
                bool written = Trapped(_display, () =>
                {
                    fixed (byte* data = bytes)
                    {
                        XChangeProperty(_display, requestor, property, target, 8, PropModeReplace, data, bytes.Length);
                    }
                });
                if (written)
                {
                    reply.NotifyProperty = property;
                }
            }
        }

        (nint previous, int errors) = BeginTrap(_display);
        XSendEvent(_display, requestor, 0, 0, &reply);
        EndTrap(_display, previous, errors);
    }

    // The cursors of the drag feedback, from the cursor theme (libXcursor) or the core cursor font.
    private readonly Dictionary<DragDropEffects, nuint> _cursors = [];
    private static nint s_xcursorLoad = -1;

    private nuint Cursor(DragDropEffects effect)
    {
        if (_cursors.TryGetValue(effect, out nuint cursor))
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
        if (s_xcursorLoad == -1)
        {
            s_xcursorLoad = NativeLibrary.TryLoad("libXcursor.so.1", out nint library) && NativeLibrary.TryGetExport(library, "XcursorLibraryLoadCursor", out nint load) ? load : 0;
        }

        if (s_xcursorLoad != 0)
        {
            foreach (string name in names)
            {
                nint text = Marshal.StringToCoTaskMemUTF8(name);
                try
                {
                    cursor = ((delegate* unmanaged[Cdecl]<nint, nint, nuint>)s_xcursorLoad)(_display, text);
                }
                finally
                {
                    Marshal.FreeCoTaskMem(text);
                }

                if (cursor != 0)
                {
                    break;
                }
            }
        }

        if (cursor == 0)
        {
            cursor = XCreateFontCursor(_display, effect == DragDropEffects.None ? 24u /* XC_circle */ : 68u /* XC_left_ptr */);
        }

        _cursors[effect] = cursor;
        return cursor;
    }

    /// <summary>One drag: the target under the pointer and the XDND conversation with it.</summary>
    private sealed class DragSession
    {
        private readonly X11DragDrop _owner;
        private readonly PlatformDataContent _data;
        private readonly DragDropEffects _allowed;
        private readonly nuint _time;
        private readonly Func<DragDropEffects, bool>? _giveFeedback;
        private readonly bool _grabbed;
        private readonly nuint _sourceWindow;

        private nuint _target;          // the XDND-aware top-level window of another application under the pointer
        private nuint _targetProxy;     // where its messages go (XdndProxy, or the window itself)
        private int _version;
        private SdlWindow? _ownTarget;  // or a window of this application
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

        internal DragSession(X11DragDrop owner, PlatformDataContent data, DragDropEffects allowed, nuint time, Func<DragDropEffects, bool>? giveFeedback, bool grabbed, nuint sourceWindow)
        {
            _owner = owner;
            _data = data;
            _allowed = allowed;
            _time = time;
            _giveFeedback = giveFeedback;
            _grabbed = grabbed;
            _sourceWindow = sourceWindow;
        }

        private nint Display => _owner._display;

        /// <summary>The pointer moved (root coordinates) or the modifiers changed.</summary>
        internal void Move(int x, int y, uint mask)
        {
            _x = x;
            _y = y;
            _mask = mask;
            int keyState = Xdnd.KeyState(mask);
            (nuint target, nuint proxy, int version, SdlWindow? own) = FindTarget(x, y);
            if (own != _ownTarget || target != _target)
            {
                LeaveTarget();
                _ownTarget = own;
                _target = target;
                _targetProxy = proxy;
                _version = Math.Min(version, Xdnd.Version);
                if (target != 0)
                {
                    Send(Xdnd.Enter, Xdnd.EncodeEnter(_owner._helper, _version, _owner._dragTypes));
                }
            }

            DragDropEffects effect = DragDropEffects.None;
            if (_ownTarget is { } window)
            {
                XTranslateCoordinates(Display, _owner._root, (nuint)window.X11Handles.Window, x, y, out int wx, out int wy, out _);
                effect = window.Sink is IPlatformDropTarget dropTarget
                    ? dropTarget.OnDragOver(window.ToLogical(wx, wy), _data, keyState, _allowed) & _allowed
                    : DragDropEffects.None;
            }
            else if (_target != 0)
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
            if (_target != 0 && _waitingStatus && Environment.TickCount64 - _statusSent > 1000)
            {
                _waitingStatus = false;
            }

            if (_target != 0 && _moved)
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
            Send(Xdnd.Position, Xdnd.EncodePosition(_owner._helper, _x, _y, _time, _owner.ActionAtom(proposed)));
            _moved = false;
            _waitingStatus = true;
            _statusSent = Environment.TickCount64;
        }

        /// <summary>Handles the XdndStatus and XdndFinished messages queued by the hook.</summary>
        internal FinishedResult? HandleSourceEvents()
        {
            FinishedResult? finished = null;
            while (_owner._sourceEvents.TryDequeue(out XEvent ev))
            {
                ReadOnlySpan<nint> l = ev.Longs;
                if (ev.MessageType == _owner.Atom(Xdnd.Status))
                {
                    Xdnd.StatusMessage status = Xdnd.DecodeStatus(l);
                    if (status.Target != _target)
                    {
                        continue;
                    }

                    _waitingStatus = false;
                    _accepted = status.Accept;
                    DragDropEffects effect = Xdnd.EffectOf(_owner.Name(status.Action)) & _allowed;
                    _targetEffect = effect == DragDropEffects.None && _accepted ? Xdnd.Single(_allowed) : effect;
                    Feedback(_accepted ? _targetEffect : DragDropEffects.None);
                }
                else if (ev.MessageType == _owner.Atom(Xdnd.Finished))
                {
                    Xdnd.FinishedMessage message = Xdnd.DecodeFinished(l, _version);
                    if (message.Target == _target)
                    {
                        finished = new FinishedResult(message.Accepted, message.Action == 0
                            ? _targetEffect
                            : Xdnd.EffectOf(_owner.Name(message.Action)) & _allowed);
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

                XTranslateCoordinates(Display, _owner._root, (nuint)window.X11Handles.Window, _x, _y, out int wx, out int wy, out _);
                return dropTarget.OnDragDrop(window.ToLogical(wx, wy), _data, Xdnd.KeyState(_mask), _allowed) & _allowed;
            }

            if (_target == 0)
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

            Send(Xdnd.Drop, Xdnd.EncodeDrop(_owner._helper, _time));
            deadline = Environment.TickCount64 + FinishTimeout;
            while (Environment.TickCount64 < deadline)
            {
                _owner._platform.ProcessEvents(TimeSpan.FromMilliseconds(8));
                if (HandleSourceEvents() is { } finished)
                {
                    _target = 0;
                    return finished.Accepted ? finished.Effect : DragDropEffects.None;
                }
            }

            // No XdndFinished: the target is gone or hung; report nothing done (a move must not delete the data).
            _target = 0;
            return DragDropEffects.None;
        }

        internal void Cancel() => LeaveTarget();

        internal void End()
        {
            LeaveTarget();
            if (_cursorSet && !_grabbed)
            {
                // Give the window its cursor back.
                SDL_SetCursor(SDL_GetCursor());
            }
        }

        private void LeaveTarget()
        {
            if (_ownTarget is { } window)
            {
                (window.Sink as IPlatformDropTarget)?.OnDragLeave();
                _ownTarget = null;
            }

            if (_target != 0)
            {
                Send(Xdnd.Leave, Xdnd.EncodeLeave(_owner._helper));
                _target = 0;
            }

            _waitingStatus = false;
            _accepted = false;
            _moved = false;
            _targetEffect = DragDropEffects.None;
        }

        private void Send(string message, nint[] data)
        {
            nuint target = _target;
            nuint destination = _targetProxy != 0 ? _targetProxy : target;
            Trapped(Display, () => SendClientMessage(Display, destination, target, _owner.Atom(message), data));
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

            nuint cursor = _owner.Cursor(effect);
            if (_grabbed)
            {
                XChangeActivePointerGrab(Display, (uint)(ButtonReleaseMask | PointerMotionMask), cursor, 0);
            }
            else if (_sourceWindow != 0)
            {
                // The implicit grab of the pressed button shows the cursor of the window it started in.
                XDefineCursor(Display, _sourceWindow, cursor);
                _cursorSet = true;
            }

            XFlush(Display);
        }

        /// <summary>The window under the root point: a window of this application, or an XDND-aware window (and its proxy and version).</summary>
        private (nuint Target, nuint Proxy, int Version, SdlWindow? Own) FindTarget(int x, int y)
        {
            (nuint, nuint, int, SdlWindow?) found = default;
            nuint root = _owner._root;
            nint display = Display;
            Trapped(display, () =>
            {
                nuint window = root;
                for (int depth = 0; depth < 32; depth++)
                {
                    if (XTranslateCoordinates(display, root, window, x, y, out _, out _, out nuint child) == 0 || child == 0)
                    {
                        return;
                    }

                    window = child;
                    if (_owner._platform.FindX11Window(window) is { } own)
                    {
                        found = (0, 0, 0, own);
                        return;
                    }

                    nuint[] aware = ReadLongs(display, window, _owner.Atom(Xdnd.Aware));
                    if (aware.Length > 0)
                    {
                        int version = (int)aware[0];
                        if (version < Xdnd.MinimumVersion)
                        {
                            return;
                        }

                        nuint[] proxy = ReadLongs(display, window, _owner.Atom(Xdnd.Proxy));
                        found = (window, proxy.Length > 0 ? proxy[0] : 0, version, null);
                        return;
                    }
                }
            });
            return found;
        }
    }
}
