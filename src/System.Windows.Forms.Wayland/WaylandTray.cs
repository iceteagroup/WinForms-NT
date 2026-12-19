// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Linux.Session;

namespace System.Windows.Forms.Platform.Wayland;

/// <summary>
///  The notification area on Wayland: a StatusNotifierItem with its dbusmenu menu (<see cref="SniTrayIcon"/>, shared
///  with the X11 backend through src/Shared/Linux/Session) when a StatusNotifierWatcher runs on the session bus (KDE
///  Plasma, GNOME with the AppIndicator extension, waybar, sfwbar...). Wayland has no XEmbed tray: without a watcher
///  the icon is inert. Left, middle and right clicks are Activate, SecondaryActivate and ContextMenu.
/// </summary>
internal sealed class WaylandTray(WaylandPlatform platform) : IPlatformNotifyIcons, ISniTrayHost, IDisposable
{
    private readonly List<IDisposable> _icons = [];
    private int _nextId;

    public bool SupportsClicks => true;

    public IPlatformNotifyIcon Create(PlatformNotifyIconState state, IPlatformNotifyIconSink sink)
    {
        if (SniTrayIcon.TryCreate(this, ++_nextId, state, sink) is { } icon)
        {
            _icons.Add(icon);
            return icon;
        }

        WaylandPlatform.Log("no notification area (no StatusNotifierWatcher on the session bus)");
        return new InertTrayIcon();
    }

    void ISniTrayHost.AddPollSource(int fd, Func<bool> hasPending, Action dispatch) => platform.AddPollSource(fd, hasPending, dispatch);

    void ISniTrayHost.RemovePollSource(int fd) => platform.RemovePollSource(fd);

    void ISniTrayHost.Defer(Action action) => platform.Defer(action);

    string ISniTrayHost.ApplicationName => WaylandPlatform.ApplicationId;

    void ISniTrayHost.Log(string message) => WaylandPlatform.Log(message);

    void ISniTrayHost.Removed(IDisposable icon) => _icons.Remove(icon);

    /// <summary>The icons alive (for the tests).</summary>
    internal int Count => _icons.Count;

    public void Dispose()
    {
        foreach (IDisposable icon in _icons.ToArray())
        {
            icon.Dispose();
        }

        _icons.Clear();
    }
}
