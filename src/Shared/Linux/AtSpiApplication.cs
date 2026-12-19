// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Text;
using System.Windows.Forms.Platform.Linux.DBus;

namespace System.Windows.Forms.Platform.Linux;

/// <summary>
///  The AT-SPI2 application of the process (Linux screen readers: Orca; accerciser; UI test tools that use libatspi):
///  connects to the accessibility bus, embeds the application in the registry and answers the D-Bus calls of the
///  assistive technologies for the application root (<c>/org/a11y/atspi/accessible/root</c>) and the nodes of the
///  windows (<see cref="AtSpiWindow"/>). See docs/ARCHITECTURE.md, Accessibility.
/// </summary>
/// <remarks>
///  <para>
///   Threads: the connection is made on a background thread (the first window does not wait for it); D-Bus messages
///   are read and answered on the reader thread of <see cref="DBusConnection"/>, from the immutable snapshots of the
///   trees (the actions are queued to the UI thread by <see cref="PlatformAccessibilityTree.Perform"/>, what needs the
///   controls runs there through <see cref="PlatformAccessibilityTree.Invoke{T}"/>); the events are raised on the UI
///   thread and written by the writer thread.
///  </para>
///  <para>
///   The trees are activated when an assistive technology listens to events (the registry's
///   <c>GetRegisteredEvents</c> and <c>EventListenerRegistered</c>) or asks for a window: without one, the bridge costs a
///   connection and nothing else.
///  </para>
/// </remarks>
internal sealed class AtSpiApplication
{
    public const string AccessiblePrefix = "/org/a11y/atspi/accessible/";
    public const string RootPath = AccessiblePrefix + "root";
    public const string NullPath = "/org/a11y/atspi/null";
    public const string CachePath = "/org/a11y/atspi/cache";
    public const string RegistryName = "org.a11y.atspi.Registry";
    public const string RegistryPath = "/org/a11y/atspi/registry";

    public const string IAccessible = "org.a11y.atspi.Accessible";
    public const string IApplication = "org.a11y.atspi.Application";
    public const string IComponent = "org.a11y.atspi.Component";
    public const string IAction = "org.a11y.atspi.Action";
    public const string IValue = "org.a11y.atspi.Value";
    public const string IText = "org.a11y.atspi.Text";
    public const string IEditableText = "org.a11y.atspi.EditableText";
    public const string ISelection = "org.a11y.atspi.Selection";
    public const string IProperties = "org.freedesktop.DBus.Properties";
    public const string IIntrospectable = "org.freedesktop.DBus.Introspectable";
    public const string IPeer = "org.freedesktop.DBus.Peer";
    public const string EventObject = "org.a11y.atspi.Event.Object";
    public const string EventWindow = "org.a11y.atspi.Event.Window";
    public const string EventFocus = "org.a11y.atspi.Event.Focus";

    public const string ErrorUnknownMethod = "org.freedesktop.DBus.Error.UnknownMethod";
    public const string ErrorUnknownObject = "org.freedesktop.DBus.Error.UnknownObject";
    public const string ErrorUnknownProperty = "org.freedesktop.DBus.Error.UnknownProperty";
    public const string ErrorInvalidArgs = "org.freedesktop.DBus.Error.InvalidArgs";

    private static readonly object s_lock = new();
    private static AtSpiApplication? s_instance;

    private readonly List<AtSpiWindow> _windows = [];
    private volatile DBusConnection? _bus;
    private (string Bus, string Path) _desktop = (string.Empty, NullPath);
    private volatile bool _listening;
    private int _id;
    private int _nextWindow;

    private AtSpiApplication()
    {
        Thread thread = new(Connect) { IsBackground = true, Name = "WinForms-NT AT-SPI connect" };
        thread.Start();
    }

    /// <summary>
    ///  Whether the bridge is enabled: on Linux and FreeBSD, unless <c>NO_AT_BRIDGE=1</c> (the switch of GTK) or
    ///  <c>WINFORMS_NT_ATSPI=0</c>.
    /// </summary>
    public static bool Enabled
        => (OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD())
            && Environment.GetEnvironmentVariable("NO_AT_BRIDGE") != "1"
            && Environment.GetEnvironmentVariable("WINFORMS_NT_ATSPI") != "0";

    private static bool Debug => Environment.GetEnvironmentVariable("WINFORMS_NT_ATSPI_DEBUG") == "1";

    /// <summary>The application of the process (created, and connecting, on first use).</summary>
    public static AtSpiApplication Instance
    {
        get
        {
            lock (s_lock)
            {
                return s_instance ??= new AtSpiApplication();
            }
        }
    }

    /// <summary>The unique name of the connection to the accessibility bus ("" before it is connected).</summary>
    public string BusName => _bus?.UniqueName ?? string.Empty;

    public bool IsConnected => _bus is { IsConnected: true };

    /// <summary>Whether an assistive technology listens to events (the trees are then active).</summary>
    public bool IsListening => _listening;

    /// <summary>The name of the application (the name of the entry assembly).</summary>
    public static string Name => AppDomain.CurrentDomain.FriendlyName;

    // ---------------------------------------------------------------------------------------------------------
    // Windows
    // ---------------------------------------------------------------------------------------------------------

    internal string AddWindow(AtSpiWindow window)
    {
        lock (_windows)
        {
            _windows.Add(window);
            return AccessiblePrefix + "w" + (++_nextWindow).ToString(Globalization.CultureInfo.InvariantCulture);
        }
    }

    internal void RemoveWindow(AtSpiWindow window)
    {
        lock (_windows)
        {
            _windows.Remove(window);
        }
    }

    internal AtSpiWindow[] Windows
    {
        get
        {
            lock (_windows)
            {
                return [.. _windows];
            }
        }
    }

    /// <summary>The children of the application root: the shown windows.</summary>
    internal List<AtSpiWindow> ShownWindows()
    {
        List<AtSpiWindow> shown = [];
        foreach (AtSpiWindow window in Windows)
        {
            if (window.IsShown)
            {
                shown.Add(window);
            }
        }

        return shown;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Connection
    // ---------------------------------------------------------------------------------------------------------

    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(5);

    /// <summary>The address of the accessibility bus: AT_SPI_BUS_ADDRESS, else <c>org.a11y.Bus.GetAddress</c> on the session bus.</summary>
    private static string? AccessibilityBusAddress()
    {
        string? address = Environment.GetEnvironmentVariable("AT_SPI_BUS_ADDRESS");
        if (!string.IsNullOrEmpty(address))
        {
            return address;
        }

        string? session = DBusConnection.SessionBusAddress();
        if (session is null)
        {
            return null;
        }

        using DBusConnection bus = DBusConnection.Connect(session, s_timeout);
        DBusMessage reply = bus.Call(DBusMessage.MethodCall("org.a11y.Bus", "/org/a11y/bus", "org.a11y.Bus", "GetAddress"), s_timeout);
        return reply.BodyReader().ReadString();
    }

    private void Connect() => TryConnect();

    /// <summary>
    ///  Connects to the accessibility bus, embeds the application and announces the shown windows. Returns whether the
    ///  application is connected. When the connection is lost (the accessibility bus or the registry restarted: a
    ///  restart of at-spi-bus-launcher, a crash of the registry), <see cref="OnClosed"/> connects again, to the new bus
    ///  address.
    /// </summary>
    private bool TryConnect()
    {
        try
        {
            string? address = AccessibilityBusAddress();
            if (string.IsNullOrEmpty(address))
            {
                Log("no accessibility bus");
                return false;
            }

            DBusConnection bus = DBusConnection.Connect(address, s_timeout);
            bus.MethodCallHandler = HandleCall;
            bus.SignalHandler = HandleSignal;
            bus.Closed += () => OnClosed(bus);
            _bus = bus;
            Log($"connected to {address} as {bus.UniqueName}");

            bus.AddMatch($"type='signal',interface='{RegistryName}',member='EventListenerRegistered'");
            bus.AddMatch($"type='signal',interface='{RegistryName}',member='EventListenerDeregistered'");

            // Embed the application in the registry: it becomes a child of the desktop.
            DBusWriter embed = new();
            embed.WriteObjectReference(bus.UniqueName, RootPath);
            DBusMessage reply = bus.Call(DBusMessage.MethodCall(RegistryName, RootPath, "org.a11y.atspi.Socket", "Embed", "(so)", embed), s_timeout);
            if (reply.Signature == "(so)")
            {
                DBusReader reader = reply.BodyReader();
                reader.BeginStruct();
                _desktop = (reader.ReadString(), reader.ReadObjectPath());
            }

            Log($"embedded; desktop {_desktop.Bus} {_desktop.Path}");

            DBusMessage events = bus.Call(DBusMessage.MethodCall(RegistryName, RegistryPath, RegistryName, "GetRegisteredEvents"), s_timeout);
            if (events.Signature == "a(ss)" && events.BodyReader().ReadValue("a(ss)") is List<object?> { Count: > 0 } listeners)
            {
                Log($"{listeners.Count} event listeners registered");
                OnListening();
            }

            // The windows shown before the connection.
            foreach (AtSpiWindow window in ShownWindows())
            {
                window.AnnounceShown();
            }

            return true;
        }
        catch (Exception ex)
        {
            Log($"not available: {ex.Message}");
            return false;
        }
    }

    private int _reconnecting;

    /// <summary>How long the bridge waits before the first attempt to connect again after losing the bus.</summary>
    internal static TimeSpan ReconnectDelay { get; set; } = TimeSpan.FromMilliseconds(500);

    /// <summary>The longest wait between two attempts (the delay doubles after each failed attempt).</summary>
    internal static TimeSpan MaximumReconnectDelay { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>The number of times the bridge connected again after losing the accessibility bus.</summary>
    public int Reconnections { get; private set; }

    // The connection to the accessibility bus was closed (its reader thread ended): the bus or the registry went
    // away. Connect again in the background, with a growing delay, until a bus answers.
    private void OnClosed(DBusConnection bus)
    {
        if (!ReferenceEquals(_bus, bus))
        {
            return;
        }

        _bus = null;
        _listening = false;
        _desktop = (string.Empty, NullPath);
        foreach (AtSpiWindow window in Windows)
        {
            window.ConnectionLost();
        }

        Log("the connection to the accessibility bus was lost; connecting again");
        if (Interlocked.Exchange(ref _reconnecting, 1) == 1)
        {
            return;
        }

        Thread thread = new(() =>
        {
            TimeSpan delay = ReconnectDelay;
            try
            {
                while (true)
                {
                    Thread.Sleep(delay);
                    if (TryConnect())
                    {
                        Reconnections++;
                        Log("connected again");
                        return;
                    }

                    delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, MaximumReconnectDelay.Ticks));
                }
            }
            finally
            {
                Volatile.Write(ref _reconnecting, 0);
            }
        })
        { IsBackground = true, Name = "WinForms-NT AT-SPI reconnect" };
        thread.Start();
    }

    internal static void Log(string message)
    {
        if (Debug)
        {
            Console.Error.WriteLine($"WinForms-NT AT-SPI: {message}");
        }
    }

    /// <summary>An assistive technology listens to events: activate the trees (their events are needed now).</summary>
    private void OnListening()
    {
        _listening = true;
        foreach (AtSpiWindow window in Windows)
        {
            window.Tree?.Activate();
        }
    }

    private void HandleSignal(DBusMessage signal)
    {
        if (signal.Interface == RegistryName && signal.Member == "EventListenerRegistered")
        {
            OnListening();
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Events
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Sends an AT-SPI2 event: a signal of <paramref name="interface"/> (<c>Event.Object</c>, <c>Event.Window</c>,
    ///  <c>Event.Focus</c>) with the body <c>siiva{sv}</c> (detail, detail1, detail2, any data, no properties).
    /// </summary>
    public void Emit(string path, string @interface, string member, string detail = "", int detail1 = 0, int detail2 = 0, Action<DBusWriter>? anyData = null)
    {
        if (_bus is not { IsConnected: true } bus)
        {
            return;
        }

        bus.Send(DBusMessage.Signal(path, @interface, member, "siiva{sv}", EventBody(detail, detail1, detail2, anyData)));
    }

    /// <summary>The body of an AT-SPI2 event signal (<c>siiva{sv}</c>); the any data is the integer 0 when not given.</summary>
    public static DBusWriter EventBody(string detail, int detail1, int detail2, Action<DBusWriter>? anyData)
    {
        DBusWriter body = new();
        body.WriteString(detail);
        body.WriteInt32(detail1);
        body.WriteInt32(detail2);
        if (anyData is null)
        {
            body.WriteVariantInt32(0);
        }
        else
        {
            anyData(body);
        }

        body.EndArray(body.BeginArray(8));
        return body;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Method calls (reader thread)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>A reply with a body written by <paramref name="write"/>.</summary>
    internal static DBusMessage Reply(DBusMessage call, string signature, Action<DBusWriter> write)
    {
        DBusWriter body = new();
        write(body);
        return call.Reply(signature, body);
    }

    internal DBusMessage ReplyReference(DBusMessage call, (string Bus, string Path) reference)
        => Reply(call, "(so)", w => w.WriteObjectReference(reference.Bus, reference.Path));

    internal (string Bus, string Path) RootReference => (BusName, RootPath);

    internal (string Bus, string Path) NullReference => (BusName, NullPath);

    private DBusMessage? HandleCall(DBusMessage call)
    {
        string path = call.Path ?? string.Empty;
        switch (call.Interface)
        {
            case IPeer when call.Member == "Ping":
                return call.Reply();
            case IIntrospectable when call.Member == "Introspect":
                return Reply(call, "s", w => w.WriteString(Introspection(path)));
        }

        if (path == CachePath)
        {
            // No cache of AT-SPI2: libatspi asks for the items of the cache, then reads the objects on demand.
            return call.Member == "GetItems" ? Reply(call, "a((so)(so)(so)iiassusau)", w => w.EndArray(w.BeginArray(8))) : null;
        }

        if (path == RootPath)
        {
            return HandleRoot(call);
        }

        if (!path.StartsWith(AccessiblePrefix, StringComparison.Ordinal))
        {
            return call.Error(ErrorUnknownObject, $"No object {path}.");
        }

        if (Resolve(path) is not { } target)
        {
            return call.Error(ErrorUnknownObject, $"The object {path} is gone.");
        }

        return target.Window.Handle(call, target.Node);
    }

    /// <summary>The window and the node of an object path, or <see langword="null"/> when it is gone.</summary>
    internal (AtSpiWindow Window, PlatformAccessibleNode Node)? Resolve(string path)
    {
        ReadOnlySpan<char> key = path.AsSpan(AccessiblePrefix.Length);
        if (key.StartsWith("w"))
        {
            foreach (AtSpiWindow window in Windows)
            {
                if (window.Path == path)
                {
                    return window.ActiveTree()?.Root is { } root ? (window, root) : null;
                }
            }

            return null;
        }

        if (!int.TryParse(key, Globalization.NumberStyles.None, Globalization.CultureInfo.InvariantCulture, out int id))
        {
            return null;
        }

        foreach (AtSpiWindow window in Windows)
        {
            if (window.Tree?.Find(id) is { } node)
            {
                return (window, node);
            }
        }

        return null;
    }

    private static readonly string[] s_rootInterfaces = [IAccessible, IApplication];

    private DBusMessage? HandleRoot(DBusMessage call)
    {
        DBusReader args = call.BodyReader();
        switch (call.Interface, call.Member)
        {
            case (IProperties, "Get"):
            {
                string @interface = args.ReadString();
                string name = args.ReadString();
                DBusWriter body = new();
                return WriteRootProperty(@interface, name, body) ? call.Reply("v", body) : call.Error(ErrorUnknownProperty, $"No property {@interface}.{name}.");
            }

            case (IProperties, "GetAll"):
            {
                string @interface = args.ReadString();
                return Reply(call, "a{sv}", w =>
                {
                    DBusWriter.ArrayStart array = w.BeginArray(8);
                    string[] names = @interface switch
                    {
                        IAccessible => ["Name", "Description", "Parent", "ChildCount", "Locale", "AccessibleId", "HelpText"],
                        IApplication => ["ToolkitName", "Version", "AtspiVersion", "Id"],
                        _ => [],
                    };

                    foreach (string name in names)
                    {
                        w.BeginStruct();
                        w.WriteString(name);
                        WriteRootProperty(@interface, name, w);
                    }

                    w.EndArray(array);
                });
            }

            case (IProperties, "Set"):
            {
                string @interface = args.ReadString();
                string name = args.ReadString();
                object? value = args.ReadVariant();
                if (@interface == IApplication && name == "Id" && value is int id)
                {
                    _id = id;
                    return call.Reply();
                }

                return call.Error(ErrorUnknownProperty, $"The property {@interface}.{name} cannot be set.");
            }

            case (IAccessible, "GetChildAtIndex"):
            {
                int index = args.ReadInt32();
                List<AtSpiWindow> shown = ShownWindows();
                return ReplyReference(call, index >= 0 && index < shown.Count ? (BusName, shown[index].Path) : NullReference);
            }

            case (IAccessible, "GetChildren"):
                return Reply(call, "a(so)", w =>
                {
                    DBusWriter.ArrayStart array = w.BeginArray(8);
                    foreach (AtSpiWindow window in ShownWindows())
                    {
                        w.WriteObjectReference(BusName, window.Path);
                    }

                    w.EndArray(array);
                });
            case (IAccessible, "GetIndexInParent"):
                return Reply(call, "i", w => w.WriteInt32(-1));
            case (IAccessible, "GetRelationSet"):
                return Reply(call, "a(ua(so))", w => w.EndArray(w.BeginArray(8)));
            case (IAccessible, "GetRole"):
                return Reply(call, "u", w => w.WriteUInt32((uint)PlatformAccessibilityMapping.AtSpiRole.Application));
            case (IAccessible, "GetRoleName"):
            case (IAccessible, "GetLocalizedRoleName"):
                return Reply(call, "s", w => w.WriteString("application"));
            case (IAccessible, "GetState"):
                return Reply(call, "au", w =>
                {
                    DBusWriter.ArrayStart array = w.BeginArray(4);
                    w.WriteUInt32(0);
                    w.WriteUInt32(0);
                    w.EndArray(array);
                });
            case (IAccessible, "GetAttributes"):
                return Reply(call, "a{ss}", w => w.WriteStringDictionary([new("toolkit", "WinForms-NT")]));
            case (IAccessible, "GetApplication"):
                return ReplyReference(call, RootReference);
            case (IAccessible, "GetInterfaces"):
                return Reply(call, "as", w => w.WriteStringArray(s_rootInterfaces));
            case (IApplication, "GetLocale"):
                return Reply(call, "s", w => w.WriteString(Globalization.CultureInfo.CurrentUICulture.Name.Replace('-', '_')));
            case (IApplication, "GetApplicationBusAddress"):
                // No peer-to-peer connection: the assistive technologies use the accessibility bus.
                return Reply(call, "s", w => w.WriteString(string.Empty));
            case (IApplication, "RegisterEventListener"):
            case (IApplication, "DeregisterEventListener"):
                return call.Reply();
            default:
                return null;
        }
    }

    private bool WriteRootProperty(string @interface, string name, DBusWriter w)
    {
        switch (@interface, name)
        {
            case (IAccessible, "Name"):
                w.WriteVariantString(Name);
                return true;
            case (IAccessible, "Description"):
            case (IAccessible, "Locale"):
            case (IAccessible, "AccessibleId"):
            case (IAccessible, "HelpText"):
                w.WriteVariantString(string.Empty);
                return true;
            case (IAccessible, "Parent"):
                (string bus, string path) = _desktop;
                w.WriteVariant("(so)", x => x.WriteObjectReference(bus, path));
                return true;
            case (IAccessible, "ChildCount"):
                w.WriteVariantInt32(ShownWindows().Count);
                return true;
            case (IApplication, "ToolkitName"):
                w.WriteVariantString("WinForms-NT");
                return true;
            case (IApplication, "Version"):
                w.WriteVariantString(typeof(Control).Assembly.GetName().Version?.ToString() ?? "1.0");
                return true;
            case (IApplication, "AtspiVersion"):
                w.WriteVariantString("2.1");
                return true;
            case (IApplication, "Id"):
                w.WriteVariantInt32(_id);
                return true;
            default:
                return false;
        }
    }

    /// <summary>A minimal introspection document (the interfaces of the object, for busctl and d-feet).</summary>
    private string Introspection(string path)
    {
        StringBuilder xml = new();
        xml.Append("<!DOCTYPE node PUBLIC \"-//freedesktop//DTD D-BUS Object Introspection 1.0//EN\" \"http://www.freedesktop.org/standards/dbus/1.0/introspect.dtd\">\n<node>\n");
        IEnumerable<string> interfaces = path == RootPath
            ? s_rootInterfaces
            : path.StartsWith(AccessiblePrefix, StringComparison.Ordinal) && Resolve(path) is { } target
                ? AtSpiWindow.Interfaces(target.Node)
                : [];
        foreach (string name in interfaces)
        {
            xml.Append("  <interface name=\"").Append(name).Append("\"/>\n");
        }

        xml.Append("</node>\n");
        return xml.ToString();
    }
}
