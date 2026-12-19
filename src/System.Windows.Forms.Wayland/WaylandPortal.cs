// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Linux.DBus;

namespace System.Windows.Forms.Platform.Wayland;

/// <summary>
///  The settings of the XDG desktop portal (<c>org.freedesktop.portal.Settings</c>) that WinForms-NT follows, as the X11
///  backend does: <c>org.freedesktop.appearance color-scheme</c> (dark mode, published by GNOME, KDE and others) and
///  GNOME's <c>enable-animations</c> (reduce motion), read at start and followed through <c>SettingChanged</c>. On
///  WinForms-NT's managed D-Bus client (src/Shared/Linux/DBus): its reader thread hands the signals to the UI thread.
/// </summary>
internal sealed class WaylandPortal : IDisposable
{
    private const string Portal = "org.freedesktop.portal.Desktop";
    private const string PortalPath = "/org/freedesktop/portal/desktop";
    private const string SettingsInterface = "org.freedesktop.portal.Settings";

    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(1);

    private readonly WaylandPlatform _platform;
    private readonly DBusConnection _connection;

    private WaylandPortal(WaylandPlatform platform, DBusConnection connection)
    {
        _platform = platform;
        _connection = connection;
    }

    /// <summary>Whether the desktop prefers dark colors, or <see langword="null"/> when it does not say.</summary>
    internal bool? PrefersDark { get; private set; }

    /// <summary>GNOME's enable-animations, or <see langword="null"/> when unknown.</summary>
    internal bool? AnimationsEnabled { get; private set; }

    /// <summary>Connects to the session bus and reads the settings; <see langword="null"/> without a bus or a portal.</summary>
    internal static WaylandPortal? Open(WaylandPlatform platform)
    {
        if (Environment.GetEnvironmentVariable("WINFORMS_NT_WAYLAND_PORTAL") is "0" || (Linux.Session.DBusSession.AddressOverride ?? DBusConnection.SessionBusAddress()) is not { } address)
        {
            return null;
        }

        DBusConnection connection;
        try
        {
            connection = DBusConnection.Connect(address, TimeSpan.FromSeconds(2));
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or FormatException or System.Net.Sockets.SocketException or TimeoutException)
        {
            WaylandPlatform.Log($"no D-Bus session bus: {e.Message}");
            return null;
        }

        WaylandPortal portal = new(platform, connection);
        try
        {
            portal.PrefersDark = ColorScheme(portal.Read("org.freedesktop.appearance", "color-scheme"));
            portal.AnimationsEnabled = portal.Read("org.gnome.desktop.interface", "enable-animations") as bool?;
        }
        catch (Exception e) when (e is InvalidOperationException or TimeoutException or IOException)
        {
            // No portal (or not these settings): nothing to follow.
            WaylandPlatform.Log($"portal: {e.Message}");
            connection.Dispose();
            return null;
        }

        connection.SignalHandler = portal.OnSignal;
        connection.AddMatch($"type='signal',interface='{SettingsInterface}',member='SettingChanged'");
        WaylandPlatform.Log($"portal: dark {portal.PrefersDark?.ToString() ?? "unset"}, animations {portal.AnimationsEnabled?.ToString() ?? "unset"}");
        return portal;
    }

    private object? Read(string ns, string key)
    {
        DBusWriter body = new();
        body.WriteString(ns);
        body.WriteString(key);
        DBusMessage reply = _connection.Call(DBusMessage.MethodCall(Portal, PortalPath, SettingsInterface, "Read", "ss", body), s_timeout);
        DBusReader reader = reply.BodyReader();
        return reply.Signature == "v" ? reader.ReadVariant() : null;
    }

    /// <summary>The color scheme value: 1 prefers dark, 2 prefers light, 0 (or anything else) no preference (pure).</summary>
    internal static bool? ColorScheme(object? value) => value switch
    {
        uint u => u switch { 1 => true, 2 => false, _ => null },
        int i => i switch { 1 => true, 2 => false, _ => null },
        _ => null,
    };

    // On the reader thread of the D-Bus client: SettingChanged (namespace, key, value) goes to the UI thread.
    private void OnSignal(DBusMessage message)
    {
        if (message.Interface != SettingsInterface || message.Member != "SettingChanged" || message.Signature != "ssv")
        {
            return;
        }

        DBusReader reader = message.BodyReader();
        string ns = reader.ReadString();
        string key = reader.ReadString();
        object? value = reader.ReadVariant();
        _platform.Defer(() =>
        {
            if (ns == "org.freedesktop.appearance" && key == "color-scheme")
            {
                PrefersDark = ColorScheme(value);
                _platform.UpdateMetrics();
            }
            else if (ns == "org.gnome.desktop.interface" && key == "enable-animations")
            {
                AnimationsEnabled = value as bool?;
            }
        });
    }

    public void Dispose() => _connection.Dispose();
}
