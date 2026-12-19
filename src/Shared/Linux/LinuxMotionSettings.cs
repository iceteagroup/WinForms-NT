// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Linux.DBus;

namespace System.Windows.Forms.Platform.Linux;

/// <summary>
///  The reduce motion setting of the Linux desktops, read through the XDG desktop portal
///  (<c>org.freedesktop.portal.Settings</c>) with the managed D-Bus client: GNOME's
///  <c>org.gnome.desktop.interface enable-animations</c> (false: animations off) and KDE's
///  <c>org.kde.kdeglobals.KDE AnimationDurationFactor</c> (0: animations off), followed through the portal's
///  <c>SettingChanged</c> signal. The X11 backend reads the same GNOME key with its own D-Bus session (and XSETTINGS
///  <c>Gtk/EnableAnimations</c>); the SDL3 backend, which runs on Wayland too, uses this class.
/// </summary>
internal sealed class LinuxMotionSettings : IDisposable
{
    internal const string Portal = "org.freedesktop.portal.Desktop";
    internal const string PortalPath = "/org/freedesktop/portal/desktop";
    internal const string SettingsInterface = "org.freedesktop.portal.Settings";
    internal const string GnomeNamespace = "org.gnome.desktop.interface";
    internal const string GnomeKey = "enable-animations";
    internal const string KdeNamespace = "org.kde.kdeglobals.KDE";
    internal const string KdeKey = "AnimationDurationFactor";

    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(2);

    private DBusConnection? _bus;
    private volatile bool _disposed;

    /// <summary>GNOME's enable-animations, when the portal answered.</summary>
    internal bool? GnomeEnableAnimations { get; private set; }

    /// <summary>KDE's animation speed factor, when the portal answered.</summary>
    internal double? KdeAnimationFactor { get; private set; }

    /// <summary>Whether the desktop turned the animations off.</summary>
    internal bool PrefersReducedMotion => IsReduced(GnomeEnableAnimations, KdeAnimationFactor);

    /// <summary>Connects to the session bus in the background (the first answers come later; until then: no reduce motion).</summary>
    internal static LinuxMotionSettings Start()
    {
        LinuxMotionSettings settings = new();
        if (Environment.GetEnvironmentVariable("WINFORMS_NT_PORTAL") is not "0")
        {
            Task.Run(settings.Connect);
        }

        return settings;
    }

    /// <summary>Whether the values of the portal mean reduced motion: GNOME animations off, or a KDE animation factor of 0.</summary>
    internal static bool IsReduced(bool? gnomeEnableAnimations, double? kdeAnimationFactor)
        => gnomeEnableAnimations is false || kdeAnimationFactor is <= 0;

    /// <summary>A boolean portal value (the variants are unwrapped by the reader), or <see langword="null"/>.</summary>
    internal static bool? AsBoolean(object? value) => value switch
    {
        bool b => b,
        string s when bool.TryParse(s, out bool parsed) => parsed,
        _ => null,
    };

    /// <summary>A number portal value (a double, or an integer type), or <see langword="null"/>.</summary>
    internal static double? AsNumber(object? value) => value switch
    {
        double d => d,
        int i => i,
        uint u => u,
        long l => l,
        ulong ul => ul,
        short s => s,
        ushort us => us,
        byte b => b,
        string s when double.TryParse(s, Globalization.NumberStyles.Float, Globalization.CultureInfo.InvariantCulture, out double parsed) => parsed,
        _ => null,
    };

    /// <summary>Applies a setting (from <c>Read</c> or <c>SettingChanged</c>); returns whether it was one of the motion settings.</summary>
    internal bool Apply(string? @namespace, string? key, object? value)
    {
        if (@namespace == GnomeNamespace && key == GnomeKey)
        {
            GnomeEnableAnimations = AsBoolean(value);
            return true;
        }

        if (@namespace == KdeNamespace && key == KdeKey)
        {
            KdeAnimationFactor = AsNumber(value);
            return true;
        }

        return false;
    }

    /// <summary>The namespace, key and value of a <c>SettingChanged</c> signal (signature <c>ssv</c>).</summary>
    internal static (string? Namespace, string? Key, object? Value) ParseSettingChanged(DBusMessage signal)
    {
        if (signal.Signature != "ssv")
        {
            return (null, null, null);
        }

        DBusReader reader = signal.BodyReader();
        string ns = reader.ReadString();
        string key = reader.ReadString();
        return (ns, key, reader.ReadVariant());
    }

    private void Connect()
    {
        try
        {
            string? address = DBusConnection.SessionBusAddress();
            if (address is null || _disposed)
            {
                return;
            }

            DBusConnection bus = DBusConnection.Connect(address, s_timeout);
            bus.SignalHandler = OnSignal;
            _bus = bus;
            bus.AddMatch($"type='signal',interface='{SettingsInterface}',member='SettingChanged'");
            Read(bus, GnomeNamespace, GnomeKey);
            Read(bus, KdeNamespace, KdeKey);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // No session bus or no portal: the setting stays unknown (no reduce motion).
        }
    }

    private void Read(DBusConnection bus, string ns, string key)
    {
        DBusWriter body = new();
        body.WriteString(ns);
        body.WriteString(key);
        try
        {
            DBusMessage reply = bus.Call(DBusMessage.MethodCall(Portal, PortalPath, SettingsInterface, "Read", "ss", body), s_timeout);
            if (reply.Type == DBusMessageType.MethodReturn && reply.Signature == "v")
            {
                Apply(ns, key, reply.BodyReader().ReadVariant());
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The key does not exist on this desktop (the portal answers with an error).
        }
    }

    private void OnSignal(DBusMessage signal)
    {
        if (signal.Interface == SettingsInterface && signal.Member == "SettingChanged")
        {
            (string? ns, string? key, object? value) = ParseSettingChanged(signal);
            Apply(ns, key, value);
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _bus?.Dispose();
        _bus = null;
    }
}
