// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text;

namespace System.Windows.Forms.Platform.Wayland.Native;

/// <summary>
///  One argument of an event, copied out of libwayland's closure: strings and arrays are managed copies, objects are
///  the <see cref="WlProxy"/> of the proxy (<see langword="null"/> for none or one this client does not know), and file
///  descriptors belong to the handler (it closes them).
/// </summary>
internal struct WlValue
{
    internal int I;
    internal uint U;
    internal double F;
    internal string? S;
    internal WlProxy? O;
    internal byte[]? A;
    internal int Fd;
}

/// <summary>An event of a proxy, queued by the native dispatcher and handled by the event loop.</summary>
internal readonly record struct WlEvent(WlProxy Proxy, uint Opcode, WlValue[] Args);

/// <summary>
///  A connection to a Wayland compositor. libwayland calls one native dispatcher (<see cref="Dispatch"/>) for every event
///  of the proxies of the connection; it copies the arguments and queues the event, and <see cref="DrainEvents"/> hands
///  the queue to the managed handlers once libwayland returned. The handlers can therefore throw, run nested loops
///  (a modal dialog in a click) and destroy proxies without native frames in between. Proxies that events create
///  (<c>new_id</c> arguments: data offers) get the dispatcher at once, before libwayland reads their own events.
///  All calls happen on one thread (the UI thread).
/// </summary>
internal sealed unsafe class WlConnection : IDisposable
{
    private readonly Dictionary<IntPtr, WlProxy> _proxies = [];
    private readonly Queue<WlEvent> _events = new();
    private readonly GCHandle _self;
    private ExceptionDispatchInfo? _failure;

    private WlConnection(IntPtr display)
    {
        Display = display;
        _self = GCHandle.Alloc(this);
        Fd = WaylandClient.wl_display_get_fd(display);
    }

    /// <summary>Connects to the compositor named <paramref name="name"/> (WAYLAND_DISPLAY: a socket name or path); <see langword="null"/> when it cannot be reached.</summary>
    internal static WlConnection? Connect(string? name)
    {
        IntPtr display = WaylandClient.wl_display_connect(name);
        return display == IntPtr.Zero ? null : new WlConnection(display);
    }

    internal IntPtr Display { get; private set; }

    internal int Fd { get; }

    /// <summary>Whether events wait in the managed queue.</summary>
    internal bool HasQueuedEvents => _events.Count > 0;

    /// <summary>The managed proxy of a native one, or <see langword="null"/>.</summary>
    internal WlProxy? Find(IntPtr proxy) => proxy != IntPtr.Zero && _proxies.TryGetValue(proxy, out WlProxy? found) ? found : null;

    /// <summary>Starts receiving the events of a proxy created by a request or an event.</summary>
    internal WlProxy Attach(IntPtr handle, WlInterface* iface)
    {
        WlProxy proxy = new(this, handle, iface);
        _proxies[handle] = proxy;
        WaylandClient.wl_proxy_add_dispatcher(handle, &Dispatch, GCHandle.ToIntPtr(_self), IntPtr.Zero);
        return proxy;
    }

    internal void Forget(WlProxy proxy) => _proxies.Remove(proxy.Handle);

    /// <summary><c>wl_display.get_registry</c>.</summary>
    internal WlProxy GetRegistry()
    {
        WlArgument* args = stackalloc WlArgument[1];
        args[0] = default;
        WlInterface* registry = WlProtocols.Core.Registry;
        IntPtr handle = WaylandClient.wl_proxy_marshal_array_flags(Display, 1, registry, WaylandClient.wl_proxy_get_version(Display), 0, args);
        return Attach(handle, registry);
    }

    /// <summary><c>wl_display.sync</c>: a callback done when the compositor handled the requests sent before.</summary>
    internal WlProxy Sync()
    {
        WlArgument* args = stackalloc WlArgument[1];
        args[0] = default;
        WlInterface* callback = WlProtocols.Core.Callback;
        IntPtr handle = WaylandClient.wl_proxy_marshal_array_flags(Display, 0, callback, WaylandClient.wl_proxy_get_version(Display), 0, args);
        return Attach(handle, callback);
    }

    /// <summary>Sends the requests and waits until the compositor handled them; the events that came are handled.</summary>
    internal void Roundtrip()
    {
        if (WaylandClient.wl_display_roundtrip(Display) < 0)
        {
            ThrowConnectionError();
        }

        DrainEvents();
    }

    /// <summary>Sends the buffered requests. Returns false when the socket is full (the rest goes with the next flush).</summary>
    internal bool Flush()
    {
        if (Display == IntPtr.Zero)
        {
            return true;
        }

        if (WaylandClient.wl_display_flush(Display) < 0)
        {
            int error = Marshal.GetLastSystemError();
            if (error == LibC.EAGAIN)
            {
                return false;
            }

            ThrowConnectionError();
        }

        return true;
    }

    /// <summary>
    ///  Reads the events that arrived (when <paramref name="readable"/>) after a successful <see cref="PrepareRead"/>,
    ///  or cancels the read, then dispatches them into the queue.
    /// </summary>
    internal void FinishRead(bool readable)
    {
        if (readable)
        {
            if (WaylandClient.wl_display_read_events(Display) < 0)
            {
                ThrowConnectionError();
            }
        }
        else
        {
            WaylandClient.wl_display_cancel_read(Display);
        }

        DispatchPending();
    }

    /// <summary>
    ///  Prepares to read from the socket (<c>wl_display_prepare_read</c>): events already read are dispatched into the
    ///  queue first, and false is returned when there were some (the caller handles them instead of waiting).
    /// </summary>
    internal bool PrepareRead()
    {
        bool dispatched = false;
        while (WaylandClient.wl_display_prepare_read(Display) != 0)
        {
            DispatchPending();
            dispatched = true;
        }

        if (dispatched || _events.Count > 0)
        {
            WaylandClient.wl_display_cancel_read(Display);
            return false;
        }

        return true;
    }

    /// <summary>Moves the events libwayland has read into the queue.</summary>
    internal void DispatchPending()
    {
        if (WaylandClient.wl_display_dispatch_pending(Display) < 0)
        {
            ThrowConnectionError();
        }
    }

    /// <summary>Hands the queued events to their proxies' handlers (also the events those handlers cause).</summary>
    internal void DrainEvents()
    {
        int budget = 4096;
        while (budget-- > 0 && _events.TryDequeue(out WlEvent e))
        {
            if (!e.Proxy.IsDestroyed)
            {
                e.Proxy.Handler?.Invoke(e.Opcode, e.Args);
            }
            else
            {
                CloseFds(e.Args);
            }
        }

        if (_failure is { } failure)
        {
            _failure = null;
            failure.Throw();
        }
    }

    private static void CloseFds(WlValue[] args)
    {
        foreach (WlValue value in args)
        {
            if (value.Fd > 0)
            {
                LibC.close(value.Fd);
            }
        }
    }

    [DoesNotReturn]
    private void ThrowConnectionError()
    {
        int error = WaylandClient.wl_display_get_error(Display);
        string detail = $"error {error}";
        if (error == 71 /* EPROTO */)
        {
            uint code = WaylandClient.wl_display_get_protocol_error(Display, out IntPtr iface, out uint id);
            string name = iface == IntPtr.Zero ? "?" : Marshal.PtrToStringUTF8((IntPtr)((WlInterface*)iface)->Name) ?? "?";
            detail = $"protocol error {code} on {name}@{id}";
        }

        throw new InvalidOperationException($"WinForms-NT (Wayland): the connection to the compositor failed ({detail}).");
    }

    // The dispatcher of every proxy: copies the event out of libwayland's closure and queues it.
    [UnmanagedCallersOnly]
    private static int Dispatch(IntPtr data, IntPtr target, uint opcode, WlMessage* message, WlArgument* args)
    {
        WlConnection? connection = null;
        try
        {
            connection = (WlConnection?)GCHandle.FromIntPtr(data).Target;
            if (connection is null)
            {
                return 0;
            }

            WlProxy? proxy = connection.Find(target);
            WlValue[] values = ReadArguments(connection, message, args);
            if (proxy is null || proxy.IsDestroyed)
            {
                CloseFds(values);
                return 0;
            }

            connection._events.Enqueue(new WlEvent(proxy, opcode, values));
        }
        catch (Exception e)
        {
            if (connection is not null)
            {
                connection._failure ??= ExceptionDispatchInfo.Capture(e);
            }
        }

        return 0;
    }

    private static WlValue[] ReadArguments(WlConnection connection, WlMessage* message, WlArgument* args)
    {
        byte* signature = message->Signature;
        int count = 0;
        for (byte* c = signature; *c != 0; c++)
        {
            if (*c is not ((byte)'?' or (>= (byte)'0' and <= (byte)'9')))
            {
                count++;
            }
        }

        WlValue[] values = new WlValue[count];
        int index = 0;
        for (byte* c = signature; *c != 0; c++)
        {
            if (*c is (byte)'?' or (>= (byte)'0' and <= (byte)'9'))
            {
                continue;
            }

            WlArgument arg = args[index];
            ref WlValue value = ref values[index];
            switch ((char)*c)
            {
                case 'i':
                    value.I = arg.I;
                    break;
                case 'u':
                    value.U = arg.U;
                    break;
                case 'f':
                    value.F = arg.I / 256.0;
                    break;
                case 's':
                    value.S = arg.P == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(arg.P);
                    break;
                case 'o':
                    value.O = connection.Find(arg.P);
                    break;
                case 'n':
                    if (arg.P != IntPtr.Zero && message->Types is not null && message->Types[index] is not null)
                    {
                        value.O = connection.Attach(arg.P, message->Types[index]);
                    }

                    break;
                case 'a':
                    WlArray* array = (WlArray*)arg.P;
                    value.A = array is null || array->Size == 0 ? [] : new ReadOnlySpan<byte>(array->Data, (int)array->Size).ToArray();
                    break;
                case 'h':
                    value.Fd = arg.I;
                    break;
            }

            index++;
        }

        return values;
    }

    public void Dispose()
    {
        if (Display == IntPtr.Zero)
        {
            return;
        }

        foreach (WlProxy proxy in _proxies.Values.ToArray())
        {
            proxy.MarkDestroyed();
        }

        _proxies.Clear();
        _events.Clear();
        WaylandClient.wl_display_disconnect(Display);
        Display = IntPtr.Zero;
        _self.Free();
    }
}

/// <summary>
///  A proxy (a protocol object of the connection). <see cref="Handler"/> receives its events (opcode and arguments);
///  requests are sent with <see cref="Send"/> and <see cref="Create"/>.
/// </summary>
internal sealed unsafe class WlProxy
{
    internal WlProxy(WlConnection connection, IntPtr handle, WlInterface* iface)
    {
        Connection = connection;
        Handle = handle;
        Interface = iface;
        Version = WaylandClient.wl_proxy_get_version(handle);
    }

    internal WlConnection Connection { get; }

    internal IntPtr Handle { get; }

    internal WlInterface* Interface { get; }

    /// <summary>The version the proxy was bound or created with (its children have it too).</summary>
    internal uint Version { get; }

    internal bool IsDestroyed { get; private set; }

    /// <summary>Receives the events of the proxy.</summary>
    internal Action<uint, WlValue[]>? Handler { get; set; }

    /// <summary>Any value the owner attaches (the window of a surface...).</summary>
    internal object? Tag { get; set; }

    internal string InterfaceName => Marshal.PtrToStringUTF8((IntPtr)Interface->Name) ?? string.Empty;

    /// <summary>Sends a request without a new object.</summary>
    internal void Send(uint opcode, ReadOnlySpan<WlArgument> args = default)
    {
        if (IsDestroyed)
        {
            return;
        }

        WlArgument* buffer = stackalloc WlArgument[Math.Max(1, args.Length)];
        args.CopyTo(new Span<WlArgument>(buffer, args.Length));
        WaylandClient.wl_proxy_marshal_array_flags(Handle, opcode, null, Version, 0, buffer);
    }

    /// <summary>Sends a request that creates an object of <paramref name="iface"/> (its new_id argument may be anything).</summary>
    internal WlProxy Create(uint opcode, WlInterface* iface, ReadOnlySpan<WlArgument> args, uint version = 0)
    {
        if (IsDestroyed)
        {
            throw new ObjectDisposedException(InterfaceName);
        }

        WlArgument* buffer = stackalloc WlArgument[Math.Max(1, args.Length)];
        args.CopyTo(new Span<WlArgument>(buffer, args.Length));
        IntPtr handle = WaylandClient.wl_proxy_marshal_array_flags(Handle, opcode, iface, version == 0 ? Version : version, 0, buffer);
        if (handle == IntPtr.Zero)
        {
            throw new InvalidOperationException($"WinForms-NT (Wayland): request {opcode} of {InterfaceName} failed.");
        }

        return Connection.Attach(handle, iface);
    }

    /// <summary>Sends a destructor request (<c>destroy</c>, <c>release</c>) and forgets the proxy.</summary>
    internal void Destroy(uint opcode, ReadOnlySpan<WlArgument> args = default)
    {
        if (IsDestroyed)
        {
            return;
        }

        WlArgument* buffer = stackalloc WlArgument[Math.Max(1, args.Length)];
        args.CopyTo(new Span<WlArgument>(buffer, args.Length));
        MarkDestroyed();
        WaylandClient.wl_proxy_marshal_array_flags(Handle, opcode, null, Version, WaylandClient.MarshalFlagDestroy, buffer);
    }

    /// <summary>Destroys the proxy without a request (<c>wl_callback</c>, or objects without a destructor).</summary>
    internal void DestroyLocal()
    {
        if (!IsDestroyed)
        {
            MarkDestroyed();
            WaylandClient.wl_proxy_destroy(Handle);
        }
    }

    internal void MarkDestroyed()
    {
        if (!IsDestroyed)
        {
            IsDestroyed = true;
            Handler = null;
            Connection.Forget(this);
        }
    }

    public override string ToString() => $"{InterfaceName}@{(IsDestroyed ? 0 : WaylandClient.wl_proxy_get_id(Handle))}";
}

/// <summary>Builds request arguments.</summary>
internal static unsafe class Wl
{
    internal static WlArgument Int(int value) => new() { I = value };

    internal static WlArgument UInt(uint value) => new() { U = value };

    internal static WlArgument Fixed(double value) => new() { I = (int)Math.Round(value * 256) };

    internal static WlArgument Object(WlProxy? proxy) => new() { P = proxy is { IsDestroyed: false } ? proxy.Handle : IntPtr.Zero };

    internal static WlArgument Fd(int fd) => new() { I = fd };

    /// <summary>The new_id placeholder of a request that creates an object.</summary>
    internal static WlArgument NewId => default;

    /// <summary>A string argument: <paramref name="buffer"/> holds its UTF-8 bytes (with the terminator) while the request is sent.</summary>
    internal static WlArgument String(byte* buffer) => new() { P = (IntPtr)buffer };

    /// <summary>The UTF-8 bytes of a string with its terminator, to pin for <see cref="String(byte*)"/>.</summary>
    internal static byte[] Utf8(string value)
    {
        int length = Encoding.UTF8.GetByteCount(value);
        byte[] bytes = new byte[length + 1];
        Encoding.UTF8.GetBytes(value, bytes);
        return bytes;
    }
}
