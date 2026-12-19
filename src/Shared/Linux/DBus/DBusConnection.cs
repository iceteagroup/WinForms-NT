// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;

namespace System.Windows.Forms.Platform.Linux.DBus;

/// <summary>
///  A minimal D-Bus client connection over a Unix domain socket: the EXTERNAL authentication, <c>Hello</c>, method calls
///  with replies, signals and incoming method calls. Messages are read on a background thread (method calls and signals
///  are handled there) and written by another one (<see cref="Send"/> never blocks the caller on the socket).
/// </summary>
/// <remarks>
///  WinForms-NT has its own client rather than a package: the AT-SPI2 bridge needs a small part of D-Bus (no file
///  descriptor passing, no introspection-driven proxies), and this keeps the backend free of reflection and of
///  dependencies whose API changes between versions. See docs/ARCHITECTURE.md, Accessibility.
/// </remarks>
internal sealed partial class DBusConnection : IDisposable
{
    public const string BusName = "org.freedesktop.DBus";
    public const string BusPath = "/org/freedesktop/DBus";

    private readonly Socket _socket;
    private readonly NetworkStream _stream;
    private readonly BlockingCollection<byte[]> _outgoing = new(new ConcurrentQueue<byte[]>());
    private readonly ConcurrentDictionary<uint, TaskCompletionSource<DBusMessage>> _pending = new();
    private readonly object _serialLock = new();
    private uint _serial;
    private volatile bool _disposed;
    private Thread? _reader;
    private Thread? _writer;

    private DBusConnection(Socket socket)
    {
        _socket = socket;
        _stream = new NetworkStream(socket, ownsSocket: false);
    }

    /// <summary>The unique name the bus gave the connection (<c>:1.42</c>).</summary>
    public string UniqueName { get; private set; } = string.Empty;

    /// <summary>
    ///  What <see cref="MethodCallHandler"/> returns for a call it answers later itself (with <see cref="Send"/>, from
    ///  another thread): nothing is sent.
    /// </summary>
    public static DBusMessage Deferred { get; } = new() { Type = DBusMessageType.Invalid };

    /// <summary>
    ///  Handles a method call addressed to this connection (on the reader thread); returns the reply,
    ///  <see cref="Deferred"/>, or <see langword="null"/> (an UnknownMethod error).
    /// </summary>
    public Func<DBusMessage, DBusMessage?>? MethodCallHandler { get; set; }

    /// <summary>Handles a signal (on the reader thread).</summary>
    public Action<DBusMessage>? SignalHandler { get; set; }

    /// <summary>Raised (on the reader thread) when the connection is lost.</summary>
    public event Action? Closed;

    public bool IsConnected => !_disposed;

    // ---------------------------------------------------------------------------------------------------------
    // Connecting
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The address of the session bus (DBUS_SESSION_BUS_ADDRESS, else <c>$XDG_RUNTIME_DIR/bus</c>).</summary>
    public static string? SessionBusAddress()
    {
        string? address = Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS");
        if (!string.IsNullOrEmpty(address))
        {
            return address;
        }

        string? runtime = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        return !string.IsNullOrEmpty(runtime) && File.Exists(Path.Combine(runtime, "bus")) ? $"unix:path={Path.Combine(runtime, "bus")}" : null;
    }

    /// <summary>
    ///  The Unix socket end points of a D-Bus address (<c>unix:path=...</c> or <c>unix:abstract=...</c>, several
    ///  separated by semicolons; the values percent-escaped). Other transports are ignored.
    /// </summary>
    public static List<string> ParseUnixAddresses(string address)
    {
        List<string> endpoints = [];
        foreach (string entry in address.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int colon = entry.IndexOf(':');
            if (colon < 0 || entry[..colon] != "unix")
            {
                continue;
            }

            foreach (string pair in entry[(colon + 1)..].Split(','))
            {
                int equals = pair.IndexOf('=');
                if (equals < 0)
                {
                    continue;
                }

                string key = pair[..equals];
                string value = Unescape(pair[(equals + 1)..]);
                if (key == "path")
                {
                    endpoints.Add(value);
                }
                else if (key == "abstract")
                {
                    endpoints.Add("\0" + value);
                }
            }
        }

        return endpoints;
    }

    private static string Unescape(string value)
    {
        if (!value.Contains('%'))
        {
            return value;
        }

        List<byte> bytes = [];
        for (int i = 0; i < value.Length; i++)
        {
            if (value[i] == '%' && i + 2 < value.Length
                && byte.TryParse(value.AsSpan(i + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte b))
            {
                bytes.Add(b);
                i += 2;
            }
            else
            {
                bytes.AddRange(Encoding.UTF8.GetBytes(value[i].ToString()));
            }
        }

        return Encoding.UTF8.GetString([.. bytes]);
    }

    /// <summary>Connects to the bus at <paramref name="address"/>, authenticates and says <c>Hello</c>.</summary>
    public static DBusConnection Connect(string address, TimeSpan timeout)
    {
        Exception? last = null;
        foreach (string endpoint in ParseUnixAddresses(address))
        {
            Socket socket = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            try
            {
                socket.ReceiveTimeout = (int)timeout.TotalMilliseconds;
                socket.SendTimeout = (int)timeout.TotalMilliseconds;
                socket.Connect(new UnixDomainSocketEndPoint(endpoint));
                DBusConnection connection = new(socket);
                connection.Authenticate();
                connection.SayHello();
                socket.ReceiveTimeout = 0;
                socket.SendTimeout = 0;
                connection.Start();
                return connection;
            }
            catch (Exception ex) when (ex is SocketException or IOException or FormatException or InvalidOperationException)
            {
                last = ex;
                socket.Dispose();
            }
        }

        throw new IOException($"Cannot connect to the D-Bus address \"{address}\".", last);
    }

    [LibraryImport("libc", EntryPoint = "geteuid")]
    private static partial uint GetEffectiveUserId();

    /// <summary>The EXTERNAL authentication line of the user <paramref name="uid"/> (the uid in hexadecimal ASCII).</summary>
    public static string AuthExternalLine(uint uid)
        => "AUTH EXTERNAL " + Convert.ToHexString(Encoding.ASCII.GetBytes(uid.ToString(CultureInfo.InvariantCulture))).ToLowerInvariant() + "\r\n";

    /// <summary>The effective user id of the process (/proc/self/status on Linux, else <c>geteuid</c>).</summary>
    internal static uint EffectiveUserId()
    {
        try
        {
            foreach (string line in File.ReadLines("/proc/self/status"))
            {
                // Uid: real effective saved filesystem
                if (line.StartsWith("Uid:", StringComparison.Ordinal))
                {
                    string[] fields = line[4..].Split(['\t', ' '], StringSplitOptions.RemoveEmptyEntries);
                    if (fields.Length > 1 && uint.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint uid))
                    {
                        return uid;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        try
        {
            return GetEffectiveUserId();
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return 0;
        }
    }

    private void Authenticate()
    {
        uint uid = EffectiveUserId();
        _stream.Write([0]);
        _stream.Write(Encoding.ASCII.GetBytes(AuthExternalLine(uid)));
        string reply = ReadLine();
        if (!reply.StartsWith("OK ", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"D-Bus authentication refused: {reply}");
        }

        _stream.Write(Encoding.ASCII.GetBytes("BEGIN\r\n"));
    }

    private string ReadLine()
    {
        StringBuilder line = new();
        while (true)
        {
            int b = _stream.ReadByte();
            if (b < 0)
            {
                throw new IOException("D-Bus connection closed during authentication.");
            }

            if (b == '\n')
            {
                return line.ToString().TrimEnd('\r');
            }

            line.Append((char)b);
            if (line.Length > 4096)
            {
                throw new FormatException("D-Bus authentication line too long.");
            }
        }
    }

    private void SayHello()
    {
        DBusMessage hello = DBusMessage.MethodCall(BusName, BusPath, BusName, "Hello");
        uint serial = NextSerial();
        _stream.Write(hello.Serialize(serial));
        while (true)
        {
            DBusMessage message = ReadMessage() ?? throw new IOException("D-Bus connection closed before Hello.");
            if (message.ReplySerial == serial)
            {
                if (message.Type == DBusMessageType.Error)
                {
                    throw new InvalidOperationException(message.ErrorText());
                }

                UniqueName = message.BodyReader().ReadString();
                return;
            }
        }
    }

    private uint NextSerial()
    {
        lock (_serialLock)
        {
            _serial = _serial == uint.MaxValue ? 1 : _serial + 1;
            return _serial;
        }
    }

    private void Start()
    {
        _reader = new Thread(ReadLoop) { IsBackground = true, Name = "WinForms-NT D-Bus reader" };
        _writer = new Thread(WriteLoop) { IsBackground = true, Name = "WinForms-NT D-Bus writer" };
        _reader.Start();
        _writer.Start();
    }

    // ---------------------------------------------------------------------------------------------------------
    // Sending
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Queues a message (a signal, a reply, a call whose reply is not wanted). Returns its serial.</summary>
    public uint Send(DBusMessage message)
    {
        if (_disposed)
        {
            return 0;
        }

        // The serial and the queue order go together (serials are increasing on the wire).
        lock (_serialLock)
        {
            _serial = _serial == uint.MaxValue ? 1 : _serial + 1;
            message.Serial = _serial;
            try
            {
                _outgoing.Add(message.Serialize(_serial));
            }
            catch (InvalidOperationException)
            {
                // Completed: the connection is closing.
            }

            return _serial;
        }
    }

    /// <summary>Sends a method call and returns its reply (a method return or an error message).</summary>
    public Task<DBusMessage> CallAsync(DBusMessage call)
    {
        TaskCompletionSource<DBusMessage> reply = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (_disposed)
        {
            reply.SetException(new IOException("D-Bus connection closed."));
            return reply.Task;
        }

        // The reply may arrive before Send returns: register under the serial lock.
        lock (_serialLock)
        {
            uint next = _serial == uint.MaxValue ? 1 : _serial + 1;
            _pending[next] = reply;
            Send(call);
        }

        return reply.Task;
    }

    /// <summary>
    ///  Sends a method call and waits for its reply; throws on an error reply or a timeout. Never call it on the reader
    ///  thread (from a handler): the reply could not be read.
    /// </summary>
    public DBusMessage Call(DBusMessage call, TimeSpan timeout)
    {
        if (Thread.CurrentThread == _reader)
        {
            throw new InvalidOperationException("A synchronous D-Bus call from the reader thread would never get its reply.");
        }

        Task<DBusMessage> task = CallAsync(call);
        if (!task.Wait(timeout))
        {
            _pending.TryRemove(call.Serial, out _);
            throw new TimeoutException($"No reply to {call.Interface}.{call.Member} from {call.Destination}.");
        }

        DBusMessage reply = task.Result;
        if (reply.Type == DBusMessageType.Error)
        {
            throw new InvalidOperationException(reply.ErrorText());
        }

        return reply;
    }

    /// <summary>Adds a match rule (<c>org.freedesktop.DBus.AddMatch</c>) so that the bus sends the signals it matches.</summary>
    public void AddMatch(string rule)
    {
        DBusWriter body = new();
        body.WriteString(rule);
        _ = CallAsync(DBusMessage.MethodCall(BusName, BusPath, BusName, "AddMatch", "s", body));
    }

    private void WriteLoop()
    {
        try
        {
            foreach (byte[] message in _outgoing.GetConsumingEnumerable())
            {
                _stream.Write(message);
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
        {
            Close();
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Receiving
    // ---------------------------------------------------------------------------------------------------------

    private DBusMessage? ReadMessage()
    {
        byte[] start = new byte[16];
        if (!ReadExactly(start))
        {
            return null;
        }

        int length = DBusMessage.MessageLength(start);
        byte[] data = new byte[length];
        start.CopyTo(data, 0);
        if (!ReadExactly(data.AsSpan(16)))
        {
            return null;
        }

        return DBusMessage.Parse(data);
    }

    private bool ReadExactly(Span<byte> buffer)
    {
        int read = 0;
        while (read < buffer.Length)
        {
            int n = _stream.Read(buffer[read..]);
            if (n <= 0)
            {
                return false;
            }

            read += n;
        }

        return true;
    }

    private void ReadLoop()
    {
        try
        {
            while (!_disposed)
            {
                DBusMessage? message = ReadMessage();
                if (message is null)
                {
                    break;
                }

                Dispatch(message);
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or FormatException)
        {
        }

        Close();
    }

    private void Dispatch(DBusMessage message)
    {
        switch (message.Type)
        {
            case DBusMessageType.MethodReturn:
            case DBusMessageType.Error:
                if (_pending.TryRemove(message.ReplySerial, out TaskCompletionSource<DBusMessage>? reply))
                {
                    reply.TrySetResult(message);
                }

                break;
            case DBusMessageType.Signal:
                try
                {
                    SignalHandler?.Invoke(message);
                }
                catch (Exception ex)
                {
                    Diagnostics.Debug.WriteLine($"D-Bus signal handler: {ex}");
                }

                break;
            case DBusMessageType.MethodCall:
                DBusMessage? answer;
                try
                {
                    answer = MethodCallHandler?.Invoke(message)
                        ?? message.Error("org.freedesktop.DBus.Error.UnknownMethod", $"No method {message.Interface}.{message.Member} on {message.Path}.");
                }
                catch (Exception ex)
                {
                    answer = message.Error("org.freedesktop.DBus.Error.Failed", ex.Message);
                }

                if (!message.NoReplyExpected && !ReferenceEquals(answer, Deferred))
                {
                    Send(answer);
                }

                break;
        }
    }

    private void Close()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _outgoing.CompleteAdding();
        try
        {
            _socket.Shutdown(SocketShutdown.Both);
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
        {
        }

        foreach (TaskCompletionSource<DBusMessage> pending in _pending.Values)
        {
            pending.TrySetException(new IOException("D-Bus connection closed."));
        }

        _pending.Clear();
        Closed?.Invoke();
    }

    public void Dispose()
    {
        Close();
        _stream.Dispose();
        _socket.Dispose();
    }
}
