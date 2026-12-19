// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Windows.Forms.Platform.Linux.DBus;

namespace System.Windows.Forms.Platform.Linux;

/// <summary>
/// The system media controls of Linux desktops (docs/MEDIA.md): MPRIS 2 over WinForms-NT's own D-Bus client. Each
/// session owns the bus name <c>org.mpris.MediaPlayer2.&lt;application&gt;.instance&lt;pid&gt;</c> (a suffix for
/// further sessions) on a connection of its own and exports <c>/org/mpris/MediaPlayer2</c> with the
/// <c>org.mpris.MediaPlayer2</c> and <c>org.mpris.MediaPlayer2.Player</c> interfaces, the properties interface (with
/// <c>PropertiesChanged</c>) and introspection. GNOME Shell, KDE Plasma, playerctl and the media keys of the desktop
/// use them.
/// </summary>
internal sealed class MprisSystemMediaControls : IPlatformSystemMediaControls
{
    private readonly string? _address;
    private int _count;

    /// <summary>Initializes a new instance of the <see cref="MprisSystemMediaControls"/> class on the session bus, or on the bus at <paramref name="address"/> (tests).</summary>
    internal MprisSystemMediaControls(string? address = null) => _address = address;

    /// <inheritdoc/>
    public IPlatformMediaSession CreateSession(IPlatformMediaSessionClient client, IPlatformWindow? window)
    {
        string? address = _address ?? DBusConnection.SessionBusAddress();
        if (address is null)
        {
            throw new InvalidOperationException("No D-Bus session bus.");
        }

        int number = Interlocked.Increment(ref _count);
        return new MprisSession(client, address, number);
    }

    /// <summary>The application's part of the bus name: letters and digits of the process name.</summary>
    internal static string ApplicationName()
    {
        string name = Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? "winformsnt");
        if (name.Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            name = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name ?? name;
        }

        var text = new System.Text.StringBuilder();
        foreach (char c in name)
        {
            if (char.IsAsciiLetterOrDigit(c) || c == '_')
            {
                text.Append(c);
            }
        }

        return text.Length == 0 || char.IsAsciiDigit(text[0]) ? "winformsnt" + text : text.ToString();
    }
}

/// <summary>One MPRIS player on the session bus.</summary>
internal sealed class MprisSession : IPlatformMediaSession
{
    internal const string Path = "/org/mpris/MediaPlayer2";
    internal const string RootInterface = "org.mpris.MediaPlayer2";
    internal const string PlayerInterface = "org.mpris.MediaPlayer2.Player";
    private const string PropertiesInterface = "org.freedesktop.DBus.Properties";
    private const string TrackId = "/org/winformsnt/track/1";

    private readonly IPlatformMediaSessionClient _client;
    private readonly DBusConnection _bus;
    private readonly object _lock = new();
    private PlatformMediaSessionState _state = new();
    private string? _artFile;
    private byte[]? _artBytes;
    private bool _disposed;

    internal MprisSession(IPlatformMediaSessionClient client, string address, int number)
    {
        _client = client;
        _bus = DBusConnection.Connect(address, TimeSpan.FromSeconds(2));
        _bus.MethodCallHandler = HandleCall;
        BusName = $"{RootInterface}.{MprisSystemMediaControls.ApplicationName()}.instance{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}"
            + (number > 1 ? "_" + number.ToString(CultureInfo.InvariantCulture) : string.Empty);
        DBusWriter body = new();
        body.WriteString(BusName);
        body.WriteUInt32(4); // DBUS_NAME_FLAG_DO_NOT_QUEUE
        _bus.Call(DBusMessage.MethodCall(DBusConnection.BusName, DBusConnection.BusPath, DBusConnection.BusName, "RequestName", "su", body), TimeSpan.FromSeconds(2));
    }

    /// <summary>The well-known bus name of the player.</summary>
    internal string BusName { get; }

    public void Update(PlatformMediaSessionState state)
    {
        PlatformMediaSessionState old;
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            old = _state;
            _state = state;
            if (!ReferenceEquals(state.Artwork, _artBytes))
            {
                WriteArt(state.Artwork);
            }
        }

        // PropertiesChanged for what changed (Position is not announced: clients read it; a jump is the Seeked signal).
        List<string> changed = [];
        if (old.Status != state.Status)
        {
            changed.Add("PlaybackStatus");
        }

        if (old.Title != state.Title || old.Artist != state.Artist || old.Album != state.Album || old.Duration != state.Duration || !ReferenceEquals(old.Artwork, state.Artwork))
        {
            changed.Add("Metadata");
        }

        if (old.Rate != state.Rate && state.Rate > 0)
        {
            changed.Add("Rate");
        }

        if (old.Volume != state.Volume)
        {
            changed.Add("Volume");
        }

        if (old.CanGoNext != state.CanGoNext)
        {
            changed.Add("CanGoNext");
        }

        if (old.CanGoPrevious != state.CanGoPrevious)
        {
            changed.Add("CanGoPrevious");
        }

        if (old.CanSeek != state.CanSeek)
        {
            changed.Add("CanSeek");
        }

        if (old.CanPause != state.CanPause)
        {
            changed.Add("CanPause");
        }

        if (changed.Count > 0)
        {
            DBusWriter body = new();
            body.WriteString(PlayerInterface);
            DBusWriter.ArrayStart array = body.BeginArray(8);
            foreach (string name in changed)
            {
                body.BeginStruct();
                body.WriteString(name);
                WriteProperty(body, PlayerInterface, name, state);
            }

            body.EndArray(array);
            body.WriteStringArray([]);
            _bus.Send(DBusMessage.Signal(Path, PropertiesInterface, "PropertiesChanged", "sa{sv}as", body));
        }

        // A jump of the position (a seek, not playback): the Seeked signal.
        TimeSpan expected = old.CurrentPosition;
        if (old.Status != PlatformMediaPlaybackStatus.Closed && Math.Abs((state.Position - expected).TotalMilliseconds) > 1000)
        {
            DBusWriter body = new();
            body.WriteInt64(Microseconds(state.Position));
            _bus.Send(DBusMessage.Signal(Path, PlayerInterface, "Seeked", "x", body));
        }
    }

    private static long Microseconds(TimeSpan time) => time.Ticks / 10;

    /// <summary>The cover as a file for <c>mpris:artUrl</c> (the desktop reads it).</summary>
    private void WriteArt(byte[]? artwork)
    {
        DeleteArt();
        _artBytes = artwork;
        if (artwork is null)
        {
            return;
        }

        try
        {
            string extension = artwork.Length > 3 && artwork[0] == 0xFF && artwork[1] == 0xD8 ? ".jpg" : ".png";
            _artFile = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "winforms-nt-mpris-" + Guid.NewGuid().ToString("N") + extension);
            File.WriteAllBytes(_artFile, artwork);
        }
        catch (IOException)
        {
            _artFile = null;
        }
    }

    private void DeleteArt()
    {
        if (_artFile is { } file)
        {
            _artFile = null;
            try
            {
                File.Delete(file);
            }
            catch (IOException)
            {
            }
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            DeleteArt();
        }

        _bus.Dispose(); // the bus releases the name
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Incoming calls (the connection's reader thread)
    // -----------------------------------------------------------------------------------------------------------------

    private DBusMessage? HandleCall(DBusMessage call)
    {
        if (call.Path != Path)
        {
            return call.Interface == "org.freedesktop.DBus.Introspectable" && call.Member == "Introspect"
                ? IntrospectNode(call)
                : null;
        }

        PlatformMediaSessionState state;
        lock (_lock)
        {
            state = _state;
        }

        switch (call.Interface, call.Member)
        {
            case ("org.freedesktop.DBus.Peer", "Ping"):
                return call.Reply();
            case ("org.freedesktop.DBus.Introspectable", "Introspect"):
            {
                DBusWriter xml = new();
                xml.WriteString(Introspection);
                return call.Reply("s", xml);
            }

            case (PropertiesInterface, "Get"):
            {
                DBusReader reader = call.BodyReader();
                string @interface = reader.ReadString(), name = reader.ReadString();
                DBusWriter body = new();
                if (!WriteProperty(body, @interface, name, state))
                {
                    return call.Error("org.freedesktop.DBus.Error.UnknownProperty", $"No property {@interface}.{name}.");
                }

                return call.Reply("v", body);
            }

            case (PropertiesInterface, "GetAll"):
            {
                string @interface = call.BodyReader().ReadString();
                DBusWriter body = new();
                DBusWriter.ArrayStart array = body.BeginArray(8);
                foreach (string name in @interface == RootInterface ? RootProperties : @interface == PlayerInterface ? PlayerProperties : [])
                {
                    body.BeginStruct();
                    body.WriteString(name);
                    WriteProperty(body, @interface, name, state);
                }

                body.EndArray(array);
                return call.Reply("a{sv}", body);
            }

            case (PropertiesInterface, "Set"):
                // Volume, Rate, LoopStatus and Shuffle are read-only here (the application owns them).
                return call.Error("org.freedesktop.DBus.Error.PropertyReadOnly", "The property is read-only.");

            case (RootInterface, "Raise"):
            case (RootInterface, "Quit"):
                return call.Reply();

            case (PlayerInterface, "Play"):
                _client.OnCommand(PlatformMediaCommand.Play, TimeSpan.Zero);
                return call.Reply();
            case (PlayerInterface, "Pause"):
                _client.OnCommand(PlatformMediaCommand.Pause, TimeSpan.Zero);
                return call.Reply();
            case (PlayerInterface, "PlayPause"):
                _client.OnCommand(PlatformMediaCommand.TogglePlayPause, TimeSpan.Zero);
                return call.Reply();
            case (PlayerInterface, "Stop"):
                _client.OnCommand(PlatformMediaCommand.Stop, TimeSpan.Zero);
                return call.Reply();
            case (PlayerInterface, "Next"):
                if (state.CanGoNext)
                {
                    _client.OnCommand(PlatformMediaCommand.Next, TimeSpan.Zero);
                }

                return call.Reply();
            case (PlayerInterface, "Previous"):
                if (state.CanGoPrevious)
                {
                    _client.OnCommand(PlatformMediaCommand.Previous, TimeSpan.Zero);
                }

                return call.Reply();
            case (PlayerInterface, "Seek"):
                if (state.CanSeek)
                {
                    _client.OnCommand(PlatformMediaCommand.SeekBy, TimeSpan.FromTicks(call.BodyReader().ReadInt64() * 10));
                }

                return call.Reply();
            case (PlayerInterface, "SetPosition"):
            {
                DBusReader reader = call.BodyReader();
                string track = reader.ReadObjectPath();
                long position = reader.ReadInt64();
                if (state.CanSeek && track == TrackId && position >= 0 && (state.Duration is not { } d || position <= Microseconds(d)))
                {
                    _client.OnCommand(PlatformMediaCommand.SeekTo, TimeSpan.FromTicks(position * 10));
                }

                return call.Reply();
            }

            case (PlayerInterface, "OpenUri"):
                return call.Error("org.freedesktop.DBus.Error.NotSupported", "Opening URIs is not supported.");
        }

        return null;
    }

    private static DBusMessage IntrospectNode(DBusMessage call)
    {
        // The parents of /org/mpris/MediaPlayer2 list their child, so that tools can walk the tree.
        string path = call.Path ?? "/";
        string child = path == "/" ? "org" : path switch
        {
            "/org" => "mpris",
            "/org/mpris" => "MediaPlayer2",
            _ => string.Empty,
        };
        DBusWriter xml = new();
        xml.WriteString("<!DOCTYPE node PUBLIC \"-//freedesktop//DTD D-BUS Object Introspection 1.0//EN\" \"http://www.freedesktop.org/standards/dbus/1.0/introspect.dtd\">\n<node>"
            + (child.Length > 0 ? $"<node name=\"{child}\"/>" : string.Empty) + "</node>");
        return call.Reply("s", xml);
    }

    private static readonly string[] RootProperties = ["CanQuit", "CanRaise", "HasTrackList", "Identity", "SupportedUriSchemes", "SupportedMimeTypes"];

    private static readonly string[] PlayerProperties = ["PlaybackStatus", "LoopStatus", "Rate", "Shuffle", "Metadata", "Volume", "Position", "MinimumRate",
        "MaximumRate", "CanGoNext", "CanGoPrevious", "CanPlay", "CanPause", "CanSeek", "CanControl"];

    /// <summary>Writes a property as a variant; returns false for an unknown property.</summary>
    private bool WriteProperty(DBusWriter body, string @interface, string name, PlatformMediaSessionState state)
    {
        if (@interface == RootInterface)
        {
            switch (name)
            {
                case "CanQuit":
                case "CanRaise":
                case "HasTrackList":
                    body.WriteVariantBoolean(false);
                    return true;
                case "Identity":
                    body.WriteVariantString(MprisSystemMediaControls.ApplicationName());
                    return true;
                case "SupportedUriSchemes":
                case "SupportedMimeTypes":
                    body.WriteVariant("as", static w => w.WriteStringArray([]));
                    return true;
            }

            return false;
        }

        if (@interface != PlayerInterface)
        {
            return false;
        }

        switch (name)
        {
            case "PlaybackStatus":
                body.WriteVariantString(state.Status switch
                {
                    PlatformMediaPlaybackStatus.Playing => "Playing",
                    PlatformMediaPlaybackStatus.Paused => "Paused",
                    _ => "Stopped",
                });
                return true;
            case "LoopStatus":
                body.WriteVariantString("None");
                return true;
            case "Rate":
                body.WriteVariantDouble(state.Rate > 0 ? state.Rate : 1);
                return true;
            case "Shuffle":
                body.WriteVariantBoolean(false);
                return true;
            case "Volume":
                body.WriteVariantDouble(state.Volume);
                return true;
            case "Position":
                body.WriteVariant("x", w => w.WriteInt64(Microseconds(state.CurrentPosition)));
                return true;
            case "MinimumRate":
                body.WriteVariantDouble(0.0625);
                return true;
            case "MaximumRate":
                body.WriteVariantDouble(16);
                return true;
            case "CanGoNext":
                body.WriteVariantBoolean(state.CanGoNext);
                return true;
            case "CanGoPrevious":
                body.WriteVariantBoolean(state.CanGoPrevious);
                return true;
            case "CanPlay":
            case "CanControl":
                body.WriteVariantBoolean(true);
                return true;
            case "CanPause":
                body.WriteVariantBoolean(state.CanPause);
                return true;
            case "CanSeek":
                body.WriteVariantBoolean(state.CanSeek);
                return true;
            case "Metadata":
                string? art = _artFile;
                body.WriteVariant("a{sv}", w => WriteMetadata(w, state, art));
                return true;
        }

        return false;
    }

    private static void WriteMetadata(DBusWriter w, PlatformMediaSessionState state, string? artFile)
    {
        DBusWriter.ArrayStart array = w.BeginArray(8);
        w.BeginStruct();
        w.WriteString("mpris:trackid");
        w.WriteVariant("o", static v => v.WriteObjectPath(TrackId));
        if (state.Duration is { } duration)
        {
            w.BeginStruct();
            w.WriteString("mpris:length");
            w.WriteVariant("x", v => v.WriteInt64(Microseconds(duration)));
        }

        if (state.Title is { } title)
        {
            w.BeginStruct();
            w.WriteString("xesam:title");
            w.WriteVariantString(title);
        }

        if (state.Artist is { } artist)
        {
            w.BeginStruct();
            w.WriteString("xesam:artist");
            w.WriteVariant("as", v => v.WriteStringArray([artist]));
        }

        if (state.Album is { } album)
        {
            w.BeginStruct();
            w.WriteString("xesam:album");
            w.WriteVariantString(album);
        }

        if (artFile is not null)
        {
            w.BeginStruct();
            w.WriteString("mpris:artUrl");
            w.WriteVariantString(new Uri(artFile).AbsoluteUri);
        }

        w.EndArray(array);
    }

    private const string Introspection = """
        <!DOCTYPE node PUBLIC "-//freedesktop//DTD D-BUS Object Introspection 1.0//EN" "http://www.freedesktop.org/standards/dbus/1.0/introspect.dtd">
        <node>
          <interface name="org.freedesktop.DBus.Introspectable"><method name="Introspect"><arg name="xml" type="s" direction="out"/></method></interface>
          <interface name="org.freedesktop.DBus.Peer"><method name="Ping"/></interface>
          <interface name="org.freedesktop.DBus.Properties">
            <method name="Get"><arg type="s" direction="in"/><arg type="s" direction="in"/><arg type="v" direction="out"/></method>
            <method name="GetAll"><arg type="s" direction="in"/><arg type="a{sv}" direction="out"/></method>
            <method name="Set"><arg type="s" direction="in"/><arg type="s" direction="in"/><arg type="v" direction="in"/></method>
            <signal name="PropertiesChanged"><arg type="s"/><arg type="a{sv}"/><arg type="as"/></signal>
          </interface>
          <interface name="org.mpris.MediaPlayer2">
            <method name="Raise"/><method name="Quit"/>
            <property name="CanQuit" type="b" access="read"/><property name="CanRaise" type="b" access="read"/>
            <property name="HasTrackList" type="b" access="read"/><property name="Identity" type="s" access="read"/>
            <property name="SupportedUriSchemes" type="as" access="read"/><property name="SupportedMimeTypes" type="as" access="read"/>
          </interface>
          <interface name="org.mpris.MediaPlayer2.Player">
            <method name="Next"/><method name="Previous"/><method name="Pause"/><method name="PlayPause"/><method name="Stop"/><method name="Play"/>
            <method name="Seek"><arg name="Offset" type="x" direction="in"/></method>
            <method name="SetPosition"><arg name="TrackId" type="o" direction="in"/><arg name="Position" type="x" direction="in"/></method>
            <method name="OpenUri"><arg name="Uri" type="s" direction="in"/></method>
            <signal name="Seeked"><arg name="Position" type="x"/></signal>
            <property name="PlaybackStatus" type="s" access="read"/><property name="LoopStatus" type="s" access="read"/>
            <property name="Rate" type="d" access="read"/><property name="Shuffle" type="b" access="read"/>
            <property name="Metadata" type="a{sv}" access="read"/><property name="Volume" type="d" access="read"/>
            <property name="Position" type="x" access="read"/><property name="MinimumRate" type="d" access="read"/>
            <property name="MaximumRate" type="d" access="read"/><property name="CanGoNext" type="b" access="read"/>
            <property name="CanGoPrevious" type="b" access="read"/><property name="CanPlay" type="b" access="read"/>
            <property name="CanPause" type="b" access="read"/><property name="CanSeek" type="b" access="read"/>
            <property name="CanControl" type="b" access="read"/>
          </interface>
        </node>
        """;
}
