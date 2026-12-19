// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Text;
using Wire = System.Windows.Forms.Platform.Linux.DBus;

namespace System.Windows.Forms.Platform.Linux.Session;

/// <summary>
///  A private connection to the D-Bus session bus, driven by the event loop of the platform: WinForms-NT's managed
///  client (<c>src/Shared/Linux/DBus</c>, shared with the AT-SPI2 bridge) reads the socket on its thread and queues the
///  method calls and signals; an eventfd polled with the X connection wakes the UI thread, which dispatches them
///  (<see cref="Dispatch"/>) and replies. Used by the StatusNotifierItem tray icon (<see cref="SniTrayIcon"/>) of the X11
///  and Wayland backends and the color scheme of the desktop portal (X11). No libdbus-1. Shared by the backends
///  (src/Shared/Linux/Session): <see cref="Trace"/> is their trace.
/// </summary>
internal sealed unsafe class DBusSession : IDisposable
{
    private static readonly TimeSpan s_connectTimeout = TimeSpan.FromSeconds(2);

    /// <summary>The trace of the backend that uses the session (X11Platform.Log, WaylandPlatform.Log).</summary>
    internal static Action<string> Trace { get; set; } = static _ => { };

    private readonly Wire.DBusConnection _connection;
    private readonly ConcurrentQueue<Wire.DBusMessage> _incoming = new();
    private readonly Dictionary<string, Func<DBusCall, bool>> _objects = [];
    private readonly List<(string? Interface, string Member, Action<DBusReader> Handler)> _signals = [];
    private int _wakeFd;
    private bool _disposed;

    private DBusSession(Wire.DBusConnection connection)
    {
        _connection = connection;
        _wakeFd = EventFd.eventfd(0, EventFd.EFD_CLOEXEC | EventFd.EFD_NONBLOCK);
        Fd = _wakeFd;
        UniqueName = connection.UniqueName;

        // On the reader thread of the client: queue for the UI thread. Method calls are answered from there (Deferred).
        connection.MethodCallHandler = message =>
        {
            Enqueue(message);
            return Wire.DBusConnection.Deferred;
        };
        connection.SignalHandler = Enqueue;
    }

    /// <summary>Connects to the session bus; <see langword="null"/> without a session bus.</summary>
    /// <summary>The session bus the sessions connect to instead of the user's (the tests' private bus), or <see langword="null"/>.</summary>
    internal static string? AddressOverride { get; set; }

    internal static DBusSession? Open()
    {
        if ((AddressOverride ?? Wire.DBusConnection.SessionBusAddress()) is not { } address)
        {
            return null;
        }

        try
        {
            return new DBusSession(Wire.DBusConnection.Connect(address, s_connectTimeout));
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or FormatException or System.Net.Sockets.SocketException)
        {
            Trace($"no D-Bus session bus: {e.Message}");
            return null;
        }
    }

    /// <summary>The descriptor the platform polls: readable when messages wait for <see cref="Dispatch"/>.</summary>
    internal int Fd { get; }

    /// <summary>The unique name of the connection (":1.42").</summary>
    internal string UniqueName { get; }

    /// <summary>Whether messages are waiting to be dispatched.</summary>
    internal bool HasPending => !_incoming.IsEmpty;

    private void Enqueue(Wire.DBusMessage message)
    {
        _incoming.Enqueue(message);
        if (_wakeFd >= 0)
        {
            ulong one = 1;
            EventFd.write(_wakeFd, &one, 8);
        }
    }

    /// <summary>Dispatches the queued method calls and signals (on the UI thread).</summary>
    internal void Dispatch()
    {
        if (_disposed)
        {
            return;
        }

        ulong value;
        EventFd.read(_wakeFd, &value, 8);
        int budget = 256;
        while (budget-- > 0 && !_disposed && _incoming.TryDequeue(out Wire.DBusMessage? message))
        {
            try
            {
                if (message.Type == Wire.DBusMessageType.MethodCall)
                {
                    OnMethodCall(message);
                }
                else if (message.Type == Wire.DBusMessageType.Signal)
                {
                    OnSignal(message);
                }
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                Console.Error.WriteLine($"WinForms-NT (X11): D-Bus {message} failed: {e}");
                if (message.Type == Wire.DBusMessageType.MethodCall && !message.NoReplyExpected)
                {
                    _connection.Send(message.Error("org.freedesktop.DBus.Error.Failed", e.Message));
                }
            }
        }

        if (!_incoming.IsEmpty)
        {
            // More than the budget: come back on the next turn of the loop.
            ulong one = 1;
            EventFd.write(_wakeFd, &one, 8);
        }
    }

    private void OnMethodCall(Wire.DBusMessage message)
    {
        bool handled = message.Path is { } path && _objects.TryGetValue(path, out Func<DBusCall, bool>? handler) && handler(new DBusCall(message));
        if (!handled && !message.NoReplyExpected)
        {
            _connection.Send(message.Error("org.freedesktop.DBus.Error.UnknownMethod", $"No method {message.Interface}.{message.Member} on {message.Path}."));
        }
    }

    private void OnSignal(Wire.DBusMessage message)
    {
        foreach ((string? iface, string member, Action<DBusReader> handler) in _signals.ToArray())
        {
            if (member == message.Member && (iface is null || iface == message.Interface))
            {
                handler(DBusReader.Of(message));
            }
        }
    }

    /// <summary>Requests a well-known name; returns whether this connection owns it.</summary>
    internal bool RequestName(string name)
    {
        // DBUS_NAME_FLAG_DO_NOT_QUEUE; 1 primary owner, 4 already owner.
        using DBusReply? reply = Call(Wire.DBusConnection.BusName, Wire.DBusConnection.BusPath, Wire.DBusConnection.BusName, "RequestName", w => w.String(name).UInt32(4));
        int result = 0;
        reply?.Read(r => result = r.Int32());
        return result is 1 or 4;
    }

    /// <summary>Whether a name has an owner on the bus.</summary>
    internal bool NameHasOwner(string name)
    {
        using DBusReply? reply = Call(Wire.DBusConnection.BusName, Wire.DBusConnection.BusPath, Wire.DBusConnection.BusName, "NameHasOwner", w => w.String(name));
        bool owned = false;
        reply?.Read(r => owned = r.Boolean());
        return owned;
    }

    /// <summary>Receives the signals of <paramref name="match"/> (a match rule) with <paramref name="member"/>.</summary>
    internal void AddSignalHandler(string match, string? iface, string member, Action<DBusReader> handler)
    {
        _connection.AddMatch(match);
        _signals.Add((iface, member, handler));
    }

    /// <summary>Serves the method calls on an object path: the handler returns whether it answered the call.</summary>
    internal void RegisterObject(string path, Func<DBusCall, bool> handler) => _objects[path] = handler;

    /// <summary>Calls a method and waits for the reply (at most <paramref name="timeout"/> ms); <see langword="null"/> on an error.</summary>
    internal DBusReply? Call(string destination, string path, string iface, string method, Action<DBusWriter>? arguments = null, int timeout = 1000)
    {
        (string signature, Wire.DBusWriter body) = DBusWriter.Build(arguments);
        try
        {
            Wire.DBusMessage reply = _connection.Call(Wire.DBusMessage.MethodCall(destination, path, iface, method, signature, body), TimeSpan.FromMilliseconds(timeout));
            return new DBusReply(reply);
        }
        catch (Exception e) when (e is InvalidOperationException or TimeoutException or IOException or AggregateException or FormatException)
        {
            Trace($"D-Bus {iface}.{method}: {e.Message}");
            return null;
        }
    }

    /// <summary>Sends a method call without waiting for the reply.</summary>
    internal void Send(string destination, string path, string iface, string method, Action<DBusWriter>? arguments = null)
    {
        (string signature, Wire.DBusWriter body) = DBusWriter.Build(arguments);
        Wire.DBusMessage message = Wire.DBusMessage.MethodCall(destination, path, iface, method, signature, body);
        message.Flags |= Wire.DBusMessage.NoReplyExpectedFlag;
        _connection.Send(message);
    }

    /// <summary>Emits a signal.</summary>
    internal void Signal(string path, string iface, string name, Action<DBusWriter>? arguments = null)
    {
        if (_disposed)
        {
            return;
        }

        (string signature, Wire.DBusWriter body) = DBusWriter.Build(arguments);
        _connection.Send(Wire.DBusMessage.Signal(path, iface, name, signature, body));
    }

    /// <summary>Answers a method call.</summary>
    internal void Reply(Wire.DBusMessage call, Action<DBusWriter>? arguments)
    {
        if (call.NoReplyExpected)
        {
            return;
        }

        (string signature, Wire.DBusWriter body) = DBusWriter.Build(arguments);
        _connection.Send(call.Reply(signature, body));
    }

    /// <summary>Answers a method call with an error.</summary>
    internal void ReplyError(Wire.DBusMessage call, string name, string message)
    {
        if (!call.NoReplyExpected)
        {
            _connection.Send(call.Error(name, message));
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _objects.Clear();
        _signals.Clear();
        _connection.Dispose();
        if (_wakeFd >= 0)
        {
            EventFd.close(_wakeFd);
            _wakeFd = -1;
        }
    }
}

/// <summary>A method call received on a registered object.</summary>
internal readonly struct DBusCall(Wire.DBusMessage message)
{
    internal Wire.DBusMessage Message { get; } = message;

    internal string? Interface => Message.Interface;

    internal string? Member => Message.Member;

    /// <summary>Reads the arguments (the reader is valid during <paramref name="read"/> only).</summary>
    internal void ReadArguments(Action<DBusReader> read)
    {
        DBusReader reader = DBusReader.Of(Message);
        if (reader.Type != DBusTypeCodes.TypeInvalid)
        {
            read(reader);
        }
    }
}

/// <summary>A method reply.</summary>
internal sealed class DBusReply(Wire.DBusMessage message) : IDisposable
{
    internal void Read(Action<DBusReader> read)
    {
        DBusReader reader = DBusReader.Of(message);
        if (reader.Type != DBusTypeCodes.TypeInvalid)
        {
            read(reader);
        }
    }

    public void Dispose()
    {
    }
}

/// <summary>
///  Appends values to a message body, building its signature as it goes (the way libdbus iterators do): every call
///  marshals into the body of <see cref="Wire.DBusWriter"/> and adds the type of the value.
/// </summary>
internal readonly struct DBusWriter
{
    private readonly Wire.DBusWriter _body;
    private readonly StringBuilder _signature;

    private DBusWriter(Wire.DBusWriter body, StringBuilder signature)
    {
        _body = body;
        _signature = signature;
    }

    /// <summary>The signature and the body of the arguments <paramref name="arguments"/> writes.</summary>
    internal static (string Signature, Wire.DBusWriter Body) Build(Action<DBusWriter>? arguments)
    {
        Wire.DBusWriter body = new();
        StringBuilder signature = new();
        arguments?.Invoke(new DBusWriter(body, signature));
        return (signature.ToString(), body);
    }

    internal DBusWriter String(string value)
    {
        _body.WriteString(value);
        _signature.Append('s');
        return this;
    }

    internal DBusWriter ObjectPath(string value)
    {
        _body.WriteObjectPath(value);
        _signature.Append('o');
        return this;
    }

    internal DBusWriter Int32(int value)
    {
        _body.WriteInt32(value);
        _signature.Append('i');
        return this;
    }

    internal DBusWriter UInt32(uint value)
    {
        _body.WriteUInt32(value);
        _signature.Append('u');
        return this;
    }

    internal DBusWriter Boolean(bool value)
    {
        _body.WriteBoolean(value);
        _signature.Append('b');
        return this;
    }

    internal DBusWriter Bytes(byte[] value)
    {
        Wire.DBusWriter.ArrayStart array = _body.BeginArray(1);
        foreach (byte b in value)
        {
            _body.WriteByte(b);
        }

        _body.EndArray(array);
        _signature.Append("ay");
        return this;
    }

    /// <summary>A variant holding the value <paramref name="body"/> writes, of type <paramref name="signature"/>.</summary>
    internal DBusWriter Variant(string signature, Action<DBusWriter> body)
    {
        _body.WriteSignature(signature);
        body(new DBusWriter(_body, new StringBuilder()));
        _signature.Append('v');
        return this;
    }

    /// <summary>An array of <paramref name="elementSignature"/> elements, written by <paramref name="body"/>.</summary>
    internal DBusWriter Array(string elementSignature, Action<DBusWriter> body)
    {
        Wire.DBusWriter.ArrayStart array = _body.BeginArray(Wire.DBusSignature.Alignment(elementSignature[0]));
        body(new DBusWriter(_body, new StringBuilder()));
        _body.EndArray(array);
        _signature.Append('a').Append(elementSignature);
        return this;
    }

    internal DBusWriter Struct(Action<DBusWriter> body)
    {
        _body.BeginStruct();
        StringBuilder fields = new();
        body(new DBusWriter(_body, fields));
        _signature.Append('(').Append(fields).Append(')');
        return this;
    }

    internal DBusWriter DictEntry(Action<DBusWriter> body)
    {
        _body.BeginStruct();
        StringBuilder fields = new();
        body(new DBusWriter(_body, fields));
        _signature.Append('{').Append(fields).Append('}');
        return this;
    }

    /// <summary>An entry of an <c>a{sv}</c> dictionary.</summary>
    internal DBusWriter Property(string name, string signature, Action<DBusWriter> value)
        => DictEntry(entry => entry.String(name).Variant(signature, value));
}

/// <summary>
///  Reads the values of a message as a cursor (the way libdbus iterators do): <see cref="Type"/> is the type code of the
///  current value, <see cref="Next"/> moves on, <see cref="Recurse"/> enters a container. Default when the message has no
///  arguments.
/// </summary>
internal readonly struct DBusReader
{
    private readonly List<DBusValue>? _values;
    private readonly int[]? _index;

    private DBusReader(List<DBusValue> values)
    {
        _values = values;
        _index = [0];
    }

    /// <summary>The arguments of a message.</summary>
    internal static DBusReader Of(Wire.DBusMessage message)
    {
        try
        {
            return new DBusReader(DBusValue.ParseBody(message.Body, message.Signature, message.BigEndian));
        }
        catch (FormatException e)
        {
            DBusSession.Trace($"D-Bus {message}: {e.Message}");
            return default;
        }
    }

    private DBusValue? Current => _values is not null && _index![0] < _values.Count ? _values[_index[0]] : null;

    internal int Type => Current is { } value ? value.TypeCode : DBusTypeCodes.TypeInvalid;

    internal bool Next()
    {
        if (_values is null || _index![0] >= _values.Count)
        {
            return false;
        }

        _index[0]++;
        return _index[0] < _values.Count;
    }

    internal string? String() => Current?.Value switch
    {
        string s => s,
        Wire.DBusObjectPath path => path.Value,
        _ => null,
    };

    internal int Int32() => Current?.Value switch
    {
        int i => i,
        uint u => (int)u,
        _ => 0,
    };

    internal bool Boolean() => Current?.Value is true;

    /// <summary>Reads the content of a container (array, struct, variant, dictionary entry).</summary>
    internal void Recurse(Action<DBusReader> read)
    {
        if (Current?.Children is { } children)
        {
            read(new DBusReader(children));
        }
    }

    /// <summary>Reads the integers of an <c>ai</c> array.</summary>
    internal List<int> Int32Array()
    {
        List<int> values = [];
        if (Type == DBusTypeCodes.TypeArray && Current!.Children is { } children)
        {
            foreach (DBusValue child in children)
            {
                if (child.Value is int or uint)
                {
                    values.Add(child.Value is uint u ? (int)u : (int)child.Value);
                }
            }
        }

        return values;
    }

    /// <summary>Reads the strings of an <c>as</c> array.</summary>
    internal List<string> StringArray()
    {
        List<string> values = [];
        if (Type == DBusTypeCodes.TypeArray && Current!.Children is { } children)
        {
            foreach (DBusValue child in children)
            {
                if (child.Value is string s)
                {
                    values.Add(s);
                }
            }
        }

        return values;
    }
}

/// <summary>
///  A value of a message body with its type (pure): a basic value, or the children of a container (the elements of an
///  array, the fields of a struct or dictionary entry, the one value of a variant with its own signature).
/// </summary>
internal sealed class DBusValue
{
    private DBusValue(string signature, object? value, List<DBusValue>? children)
    {
        Signature = signature;
        Value = value;
        Children = children;
    }

    internal string Signature { get; }

    internal object? Value { get; }

    internal List<DBusValue>? Children { get; }

    /// <summary>The libdbus type code: the first character of the signature, <c>r</c> for a struct, <c>e</c> for a dict entry.</summary>
    internal int TypeCode => Signature[0] switch
    {
        '(' => DBusTypeCodes.TypeStruct,
        '{' => DBusTypeCodes.TypeDictEntry,
        char c => c,
    };

    /// <summary>The values of a body of type <paramref name="signature"/>.</summary>
    internal static List<DBusValue> ParseBody(byte[] body, string signature, bool bigEndian)
    {
        Wire.DBusReader reader = new(body, 0, body.Length, bigEndian);
        List<DBusValue> values = [];
        foreach (string type in Wire.DBusSignature.Split(signature))
        {
            values.Add(Read(reader, type));
        }

        return values;
    }

    private static DBusValue Read(Wire.DBusReader reader, string signature)
    {
        switch (signature[0])
        {
            case 'v':
            {
                string inner = reader.ReadSignature();
                return new DBusValue(signature, null, [Read(reader, inner)]);
            }

            case 'a':
            {
                string element = signature.Substring(1, Wire.DBusSignature.CompleteTypeLength(signature, 1));
                int end = reader.BeginArray(Wire.DBusSignature.Alignment(element[0]));
                List<DBusValue> items = [];
                while (reader.Position < end)
                {
                    items.Add(Read(reader, element));
                }

                return new DBusValue(signature, null, items);
            }

            case '(':
            case '{':
            {
                reader.BeginStruct();
                List<DBusValue> fields = [];
                foreach (string field in Wire.DBusSignature.Split(signature[1..^1]))
                {
                    fields.Add(Read(reader, field));
                }

                return new DBusValue(signature, null, fields);
            }

            default:
                return new DBusValue(signature, reader.ReadValue(signature), null);
        }
    }
}

/// <summary>The eventfd calls of <see cref="DBusSession"/> (the wake-up of the event loop of the backend).</summary>
internal static unsafe partial class EventFd
{
    private const string Library = "libc";

    internal const int EFD_CLOEXEC = 0x80000;
    internal const int EFD_NONBLOCK = 0x800;

    [System.Runtime.InteropServices.LibraryImport(Library, EntryPoint = "eventfd", SetLastError = true)]
    internal static partial int eventfd(uint initial, int flags);

    [System.Runtime.InteropServices.LibraryImport(Library, EntryPoint = "read", SetLastError = true)]
    internal static partial nint read(int fd, void* buffer, nuint count);

    [System.Runtime.InteropServices.LibraryImport(Library, EntryPoint = "write", SetLastError = true)]
    internal static partial nint write(int fd, void* buffer, nuint count);

    [System.Runtime.InteropServices.LibraryImport(Library, EntryPoint = "close")]
    internal static partial int close(int fd);
}

/// <summary>The D-Bus type codes that <see cref="DBusReader"/> and <see cref="DBusWriter"/> read and write.</summary>
internal static class DBusTypeCodes
{
    internal const int TypeInvalid = 0;
    internal const int TypeByte = 'y';
    internal const int TypeBoolean = 'b';
    internal const int TypeInt32 = 'i';
    internal const int TypeUInt32 = 'u';
    internal const int TypeString = 's';
    internal const int TypeObjectPath = 'o';
    internal const int TypeSignature = 'g';
    internal const int TypeArray = 'a';
    internal const int TypeVariant = 'v';
    internal const int TypeStruct = 'r';
    internal const int TypeDictEntry = 'e';
}
