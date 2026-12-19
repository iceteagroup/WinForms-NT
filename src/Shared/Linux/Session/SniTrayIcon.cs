// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Text;

namespace System.Windows.Forms.Platform.Linux.Session;

/// <summary>What a backend gives its StatusNotifierItem icons (<see cref="SniTrayIcon"/>): the X11 and Wayland backends.</summary>
internal interface ISniTrayHost
{
    /// <summary>Adds a file descriptor (the eventfd of a <see cref="DBusSession"/>) to the backend's event loop.</summary>
    void AddPollSource(int fd, Func<bool> hasPending, Action dispatch);

    void RemovePollSource(int fd);

    /// <summary>Runs an action on the UI thread at the end of the current event pass.</summary>
    void Defer(Action action);

    /// <summary>The application's name (the item's Id and default Title).</summary>
    string ApplicationName { get; }

    void Log(string message);

    /// <summary>An icon was disposed.</summary>
    void Removed(IDisposable icon);
}

/// <summary>The pure parts of the StatusNotifierItem tray (src/Shared/Linux/Session), shared by the X11 and Wayland backends.</summary>
internal static class SniTray
{
    internal const string WatcherName = "org.kde.StatusNotifierWatcher";

    /// <summary>
    ///  The <c>IconPixmap</c> of StatusNotifierItem from a 32bpp image: width, height and the ARGB32 pixels in network
    ///  byte order (pure).
    /// </summary>
    internal static unsafe byte[] ArgbNetworkOrder(Bitmap icon)
    {
        int width = icon.Width;
        int height = icon.Height;
        byte[] bytes = new byte[width * height * 4];
        BitmapData data = icon.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < height; y++)
            {
                uint* row = (uint*)((byte*)data.Scan0 + ((long)y * data.Stride));
                for (int x = 0; x < width; x++)
                {
                    uint argb = row[x];
                    int o = ((y * width) + x) * 4;
                    bytes[o] = (byte)(argb >> 24);
                    bytes[o + 1] = (byte)(argb >> 16);
                    bytes[o + 2] = (byte)(argb >> 8);
                    bytes[o + 3] = (byte)argb;
                }
            }
        }
        finally
        {
            icon.UnlockBits(data);
        }

        return bytes;
    }

    /// <summary>A menu entry label for dbusmenu: '&amp;' mnemonics become '_' ones, a literal '_' is doubled (pure).</summary>
    internal static string MenuLabel(string text)
    {
        StringBuilder label = new(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '_')
            {
                label.Append("__");
            }
            else if (c == '&' && i + 1 < text.Length)
            {
                i++;
                label.Append(text[i] == '&' ? "&" : "_" + text[i]);
            }
            else
            {
                label.Append(c);
            }
        }

        return label.ToString();
    }
}

/// <summary>An icon that shows nothing (no notification area on this desktop).</summary>
internal sealed class InertTrayIcon : IPlatformNotifyIcon
{
    public void Update(PlatformNotifyIconState state)
    {
    }

    public void Dispose()
    {
    }
}

/// <summary>
///  An icon of the StatusNotifierItem protocol, on a session bus connection of its own (its own name
///  <c>org.kde.StatusNotifierItem-</c><i>pid</i><c>-</c><i>n</i>, the item at <c>/StatusNotifierItem</c> and its menu
///  at <c>/MenuBar</c>), registered with the StatusNotifierWatcher (again when the watcher restarts).
/// </summary>
internal sealed class SniTrayIcon : IPlatformNotifyIcon
{
    private const string ItemInterface = "org.kde.StatusNotifierItem";
    private const string MenuInterface = "com.canonical.dbusmenu";
    private const string PropertiesInterface = "org.freedesktop.DBus.Properties";
    private const string ItemPath = "/StatusNotifierItem";
    private const string MenuPath = "/MenuBar";

    private readonly ISniTrayHost _tray;
    private readonly DBusSession _bus;
    private readonly IPlatformNotifyIconSink _sink;
    private readonly string _name;
    private readonly Dictionary<int, PlatformMenuItem> _menuItems = [];
    private readonly Dictionary<PlatformMenuItem, int> _menuIds = [];
    private PlatformNotifyIconState _state;
    private byte[]? _pixmap;
    private Size _pixmapSize;
    private uint _revision = 1;
    private bool _disposed;

    private SniTrayIcon(ISniTrayHost tray, DBusSession bus, string name, PlatformNotifyIconState state, IPlatformNotifyIconSink sink)
    {
        _tray = tray;
        _bus = bus;
        _name = name;
        _state = state;
        _sink = sink;
        SetIcon(state.Icon);
        BuildMenu(state.Menu);
        bus.RegisterObject(ItemPath, OnItemCall);
        bus.RegisterObject(MenuPath, OnMenuCall);
        bus.AddSignalHandler($"type='signal',sender='org.freedesktop.DBus',interface='org.freedesktop.DBus',member='NameOwnerChanged',arg0='{SniTray.WatcherName}'", "org.freedesktop.DBus", "NameOwnerChanged", OnWatcherChanged);
        tray.AddPollSource(bus.Fd, () => bus.HasPending, bus.Dispatch);
        Register();
    }

    /// <summary>Creates the icon when a StatusNotifierWatcher runs on the session bus; otherwise <see langword="null"/>.</summary>
    internal static SniTrayIcon? TryCreate(ISniTrayHost tray, int id, PlatformNotifyIconState state, IPlatformNotifyIconSink sink)
    {
        DBusSession? bus = DBusSession.Open();
        if (bus is null)
        {
            return null;
        }

        string name = $"org.kde.StatusNotifierItem-{Environment.ProcessId}-{id}";
        if (!bus.NameHasOwner(SniTray.WatcherName) || !bus.RequestName(name))
        {
            tray.Log("no StatusNotifierWatcher on the session bus");
            bus.Dispose();
            return null;
        }

        return new SniTrayIcon(tray, bus, name, state, sink);
    }

    private void Register()
        => _bus.Send(SniTray.WatcherName, "/StatusNotifierWatcher", SniTray.WatcherName, "RegisterStatusNotifierItem", w => w.String(_name));

    private void OnWatcherChanged(DBusReader reader)
    {
        // NameOwnerChanged(name, old owner, new owner): a new watcher (a panel restarted) needs the item again.
        reader.Next();
        reader.Next();
        if (!string.IsNullOrEmpty(reader.String()) && !_disposed)
        {
            Register();
        }
    }

    public void Update(PlatformNotifyIconState state)
    {
        if (_disposed)
        {
            return;
        }

        PlatformNotifyIconState previous = _state;
        _state = state;
        if (!ReferenceEquals(previous.Icon, state.Icon))
        {
            SetIcon(state.Icon);
            _bus.Signal(ItemPath, ItemInterface, "NewIcon");
        }

        if (previous.Text != state.Text)
        {
            _bus.Signal(ItemPath, ItemInterface, "NewToolTip");
            _bus.Signal(ItemPath, ItemInterface, "NewTitle");
        }

        BuildMenu(state.Menu);
        _revision++;
        _bus.Signal(MenuPath, MenuInterface, "LayoutUpdated", w => w.UInt32(_revision).Int32(0));
    }

    private void SetIcon(Bitmap? icon)
    {
        _pixmap = icon is null ? null : SniTray.ArgbNetworkOrder(icon);
        _pixmapSize = icon?.Size ?? Size.Empty;
    }

    private void BuildMenu(IReadOnlyList<PlatformMenuItem>? items)
    {
        _menuItems.Clear();
        _menuIds.Clear();
        int next = 1;
        void Add(IReadOnlyList<PlatformMenuItem>? list)
        {
            foreach (PlatformMenuItem item in list ?? [])
            {
                _menuItems[next] = item;
                _menuIds[item] = next++;
                Add(item.Items);
            }
        }

        Add(items);
    }

    private void Defer(Action<IPlatformNotifyIconSink> action) => _tray.Defer(() =>
    {
        if (!_disposed)
        {
            action(_sink);
        }
    });

    // ---------------------------------------------------------------------------------------------------------
    // org.kde.StatusNotifierItem
    // ---------------------------------------------------------------------------------------------------------

    private bool OnItemCall(DBusCall call)
    {
        switch (call.Interface, call.Member)
        {
            case (ItemInterface, "Activate"):
                Defer(sink => sink.OnClick(MouseButtons.Left));
                _bus.Reply(call.Message, null);
                return true;
            case (ItemInterface, "SecondaryActivate"):
                Defer(sink => sink.OnClick(MouseButtons.Middle));
                _bus.Reply(call.Message, null);
                return true;
            case (ItemInterface, "ContextMenu"):
                Defer(sink => sink.OnClick(MouseButtons.Right));
                _bus.Reply(call.Message, null);
                return true;
            case (ItemInterface, "Scroll"):
                _bus.Reply(call.Message, null);
                return true;
            case (PropertiesInterface, "Get"):
                {
                    string? name = null;
                    call.ReadArguments(r =>
                    {
                        r.Next();
                        name = r.String();
                    });
                    if (name is null || !ItemProperties().TryGetValue(name, out (string Signature, Action<DBusWriter> Write) property))
                    {
                        _bus.ReplyError(call.Message, "org.freedesktop.DBus.Error.UnknownProperty", $"No property {name}");
                        return true;
                    }

                    _bus.Reply(call.Message, w => w.Variant(property.Signature, property.Write));
                    return true;
                }

            case (PropertiesInterface, "GetAll"):
                _bus.Reply(call.Message, w => WriteAll(w, ItemProperties()));
                return true;
            case ("org.freedesktop.DBus.Introspectable", "Introspect"):
                _bus.Reply(call.Message, w => w.String(ItemIntrospection));
                return true;
            case (PropertiesInterface, "Set"):
                _bus.ReplyError(call.Message, "org.freedesktop.DBus.Error.PropertyReadOnly", "Read-only");
                return true;
        }

        return false;
    }

    private Dictionary<string, (string Signature, Action<DBusWriter> Write)> ItemProperties() => new()
    {
        ["Category"] = ("s", w => w.String("ApplicationStatus")),
        ["Id"] = ("s", w => w.String(_tray.ApplicationName)),
        ["Title"] = ("s", w => w.String(_state.Text.Length > 0 ? _state.Text : _tray.ApplicationName)),
        ["Status"] = ("s", w => w.String("Active")),
        ["WindowId"] = ("i", w => w.Int32(0)),
        ["IconName"] = ("s", w => w.String(string.Empty)),
        ["IconThemePath"] = ("s", w => w.String(string.Empty)),
        ["IconPixmap"] = ("a(iiay)", WritePixmaps),
        ["OverlayIconName"] = ("s", w => w.String(string.Empty)),
        ["AttentionIconName"] = ("s", w => w.String(string.Empty)),
        ["ToolTip"] = ("(sa(iiay)ss)", w => w.Struct(s => s.String(string.Empty).Array("(iiay)", _ => { }).String(_state.Text).String(string.Empty))),
        ["ItemIsMenu"] = ("b", w => w.Boolean(false)),
        ["Menu"] = ("o", w => w.ObjectPath(MenuPath)),
    };

    private void WritePixmaps(DBusWriter writer) => writer.Array("(iiay)", array =>
    {
        if (_pixmap is { } pixmap)
        {
            array.Struct(s => s.Int32(_pixmapSize.Width).Int32(_pixmapSize.Height).Bytes(pixmap));
        }
    });

    private static void WriteAll(DBusWriter writer, Dictionary<string, (string Signature, Action<DBusWriter> Write)> properties)
        => writer.Array("{sv}", dictionary =>
        {
            foreach (KeyValuePair<string, (string Signature, Action<DBusWriter> Write)> property in properties)
            {
                dictionary.Property(property.Key, property.Value.Signature, property.Value.Write);
            }
        });

    private const string ItemIntrospection = """
        <node>
          <interface name="org.kde.StatusNotifierItem">
            <property name="Category" type="s" access="read"/>
            <property name="Id" type="s" access="read"/>
            <property name="Title" type="s" access="read"/>
            <property name="Status" type="s" access="read"/>
            <property name="WindowId" type="i" access="read"/>
            <property name="IconName" type="s" access="read"/>
            <property name="IconThemePath" type="s" access="read"/>
            <property name="IconPixmap" type="a(iiay)" access="read"/>
            <property name="OverlayIconName" type="s" access="read"/>
            <property name="AttentionIconName" type="s" access="read"/>
            <property name="ToolTip" type="(sa(iiay)ss)" access="read"/>
            <property name="ItemIsMenu" type="b" access="read"/>
            <property name="Menu" type="o" access="read"/>
            <method name="Activate"><arg name="x" type="i" direction="in"/><arg name="y" type="i" direction="in"/></method>
            <method name="SecondaryActivate"><arg name="x" type="i" direction="in"/><arg name="y" type="i" direction="in"/></method>
            <method name="ContextMenu"><arg name="x" type="i" direction="in"/><arg name="y" type="i" direction="in"/></method>
            <method name="Scroll"><arg name="delta" type="i" direction="in"/><arg name="orientation" type="s" direction="in"/></method>
            <signal name="NewTitle"/>
            <signal name="NewIcon"/>
            <signal name="NewToolTip"/>
            <signal name="NewStatus"><arg name="status" type="s"/></signal>
          </interface>
        </node>
        """;

    // ---------------------------------------------------------------------------------------------------------
    // com.canonical.dbusmenu
    // ---------------------------------------------------------------------------------------------------------

    private bool OnMenuCall(DBusCall call)
    {
        switch (call.Interface, call.Member)
        {
            case (MenuInterface, "GetLayout"):
                {
                    int parent = 0;
                    call.ReadArguments(r => parent = r.Int32());
                    _bus.Reply(call.Message, w => w.UInt32(_revision).Struct(node => WriteNode(node, parent)));
                    return true;
                }

            case (MenuInterface, "GetGroupProperties"):
                {
                    List<int> ids = [];
                    call.ReadArguments(r => ids = r.Int32Array());
                    if (ids.Count == 0)
                    {
                        ids = [.. _menuItems.Keys];
                    }

                    _bus.Reply(call.Message, w => w.Array("(ia{sv})", array =>
                    {
                        foreach (int id in ids)
                        {
                            array.Struct(s => WriteProperties(s.Int32(id), id));
                        }
                    }));
                    return true;
                }

            case (MenuInterface, "GetProperty"):
                {
                    int id = 0;
                    string? name = null;
                    call.ReadArguments(r =>
                    {
                        id = r.Int32();
                        r.Next();
                        name = r.String();
                    });
                    Dictionary<string, (string Signature, Action<DBusWriter> Write)> properties = ItemMenuProperties(id);
                    if (name is null || !properties.TryGetValue(name, out (string Signature, Action<DBusWriter> Write) property))
                    {
                        _bus.ReplyError(call.Message, "org.freedesktop.DBus.Error.InvalidArgs", $"No property {name}");
                        return true;
                    }

                    _bus.Reply(call.Message, w => w.Variant(property.Signature, property.Write));
                    return true;
                }

            case (MenuInterface, "Event"):
                {
                    int id = 0;
                    string? eventId = null;
                    call.ReadArguments(r =>
                    {
                        id = r.Int32();
                        r.Next();
                        eventId = r.String();
                    });
                    OnMenuEvent(id, eventId);
                    _bus.Reply(call.Message, null);
                    return true;
                }

            case (MenuInterface, "EventGroup"):
                {
                    List<(int Id, string? EventId)> events = [];
                    call.ReadArguments(r => r.Recurse(array =>
                    {
                        while (array.Type == DBusTypeCodes.TypeStruct)
                        {
                            int id = 0;
                            string? eventId = null;
                            array.Recurse(s =>
                            {
                                id = s.Int32();
                                s.Next();
                                eventId = s.String();
                            });
                            events.Add((id, eventId));
                            if (!array.Next())
                            {
                                break;
                            }
                        }
                    }));
                    foreach ((int id, string? eventId) in events)
                    {
                        OnMenuEvent(id, eventId);
                    }

                    _bus.Reply(call.Message, w => w.Array("i", _ => { }));
                    return true;
                }

            case (MenuInterface, "AboutToShow"):
                _bus.Reply(call.Message, w => w.Boolean(false));
                return true;
            case (MenuInterface, "AboutToShowGroup"):
                _bus.Reply(call.Message, w => w.Array("i", _ => { }).Array("i", _ => { }));
                return true;
            case (PropertiesInterface, "Get"):
                {
                    string? name = null;
                    call.ReadArguments(r =>
                    {
                        r.Next();
                        name = r.String();
                    });
                    if (name is null || !MenuProperties.TryGetValue(name, out (string Signature, Action<DBusWriter> Write) property))
                    {
                        _bus.ReplyError(call.Message, "org.freedesktop.DBus.Error.UnknownProperty", $"No property {name}");
                        return true;
                    }

                    _bus.Reply(call.Message, w => w.Variant(property.Signature, property.Write));
                    return true;
                }

            case (PropertiesInterface, "GetAll"):
                _bus.Reply(call.Message, w => WriteAll(w, MenuProperties));
                return true;
            case ("org.freedesktop.DBus.Introspectable", "Introspect"):
                _bus.Reply(call.Message, w => w.String(MenuIntrospection));
                return true;
        }

        return false;
    }

    private void OnMenuEvent(int id, string? eventId)
    {
        if (eventId == "clicked" && _menuItems.TryGetValue(id, out PlatformMenuItem? item) && item.Enabled && !item.IsSeparator && item.Items is not { Count: > 0 })
        {
            int itemId = item.Id;
            Defer(sink => sink.OnMenuItemClicked(itemId));
        }
    }

    private static readonly Dictionary<string, (string Signature, Action<DBusWriter> Write)> MenuProperties = new()
    {
        ["Version"] = ("u", w => w.UInt32(3)),
        ["TextDirection"] = ("s", w => w.String("ltr")),
        ["Status"] = ("s", w => w.String("normal")),
        ["IconThemePath"] = ("as", w => w.Array("s", _ => { })),
    };

    // A node of the layout: (i id, a{sv} properties, av children), the children as variants of the same structure.
    private void WriteNode(DBusWriter node, int id)
    {
        node.Int32(id);
        WriteProperties(node, id);
        IReadOnlyList<PlatformMenuItem>? children = id == 0 ? _state.Menu : _menuItems.TryGetValue(id, out PlatformMenuItem? item) ? item.Items : null;
        node.Array("v", array =>
        {
            foreach (PlatformMenuItem child in children ?? [])
            {
                int childId = _menuIds[child];
                array.Variant("(ia{sv}av)", v => v.Struct(s => WriteNode(s, childId)));
            }
        });
    }

    private void WriteProperties(DBusWriter writer, int id)
    {
        Dictionary<string, (string Signature, Action<DBusWriter> Write)> properties = ItemMenuProperties(id);
        WriteAll(writer, properties);
    }

    private Dictionary<string, (string Signature, Action<DBusWriter> Write)> ItemMenuProperties(int id)
    {
        Dictionary<string, (string Signature, Action<DBusWriter> Write)> properties = [];
        if (id == 0)
        {
            properties["children-display"] = ("s", w => w.String("submenu"));
            return properties;
        }

        if (!_menuItems.TryGetValue(id, out PlatformMenuItem? item))
        {
            return properties;
        }

        if (item.IsSeparator)
        {
            properties["type"] = ("s", w => w.String("separator"));
            return properties;
        }

        properties["label"] = ("s", w => w.String(SniTray.MenuLabel(item.Text)));
        properties["enabled"] = ("b", w => w.Boolean(item.Enabled));
        properties["visible"] = ("b", w => w.Boolean(true));
        if (item.CheckOnClick)
        {
            properties["toggle-type"] = ("s", w => w.String("checkmark"));
            properties["toggle-state"] = ("i", w => w.Int32(item.Checked ? 1 : 0));
        }

        if (item.Items is { Count: > 0 })
        {
            properties["children-display"] = ("s", w => w.String("submenu"));
        }

        return properties;
    }

    private const string MenuIntrospection = """
        <node>
          <interface name="com.canonical.dbusmenu">
            <property name="Version" type="u" access="read"/>
            <property name="TextDirection" type="s" access="read"/>
            <property name="Status" type="s" access="read"/>
            <property name="IconThemePath" type="as" access="read"/>
            <method name="GetLayout"><arg type="i" name="parentId" direction="in"/><arg type="i" name="recursionDepth" direction="in"/><arg type="as" name="propertyNames" direction="in"/><arg type="u" name="revision" direction="out"/><arg type="(ia{sv}av)" name="layout" direction="out"/></method>
            <method name="GetGroupProperties"><arg type="ai" name="ids" direction="in"/><arg type="as" name="propertyNames" direction="in"/><arg type="a(ia{sv})" name="properties" direction="out"/></method>
            <method name="GetProperty"><arg type="i" name="id" direction="in"/><arg type="s" name="name" direction="in"/><arg type="v" name="value" direction="out"/></method>
            <method name="Event"><arg type="i" name="id" direction="in"/><arg type="s" name="eventId" direction="in"/><arg type="v" name="data" direction="in"/><arg type="u" name="timestamp" direction="in"/></method>
            <method name="EventGroup"><arg type="a(isvu)" name="events" direction="in"/><arg type="ai" name="idErrors" direction="out"/></method>
            <method name="AboutToShow"><arg type="i" name="id" direction="in"/><arg type="b" name="needUpdate" direction="out"/></method>
            <method name="AboutToShowGroup"><arg type="ai" name="ids" direction="in"/><arg type="ai" name="updatesNeeded" direction="out"/><arg type="ai" name="idErrors" direction="out"/></method>
            <signal name="ItemsPropertiesUpdated"><arg type="a(ia{sv})" name="updatedProps"/><arg type="a(ias)" name="removedProps"/></signal>
            <signal name="LayoutUpdated"><arg type="u" name="revision"/><arg type="i" name="parent"/></signal>
            <signal name="ItemActivationRequested"><arg type="i" name="id"/><arg type="u" name="timestamp"/></signal>
          </interface>
        </node>
        """;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _tray.RemovePollSource(_bus.Fd);
        _tray.Removed(this);
        _bus.Dispose();
    }
}

