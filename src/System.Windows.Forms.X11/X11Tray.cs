// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Text;
using System.Windows.Forms.Platform.Linux.Session;
using System.Windows.Forms.Platform.X11.Native;

namespace System.Windows.Forms.Platform.X11;

/// <summary>
///  The notification area of X11 desktops: a StatusNotifierItem (the D-Bus protocol of KDE, GNOME with the AppIndicator
///  extension, Xfce, Cinnamon, MATE, LXQt, waybar...) with its menu exported through <c>com.canonical.dbusmenu</c> when a
///  StatusNotifierWatcher runs on the session bus; otherwise an icon docked in the XEmbed system tray
///  (<c>_NET_SYSTEM_TRAY_S</c><i>n</i>: older panels, stalonetray, trayer), whose menu is a WinForms-NT
///  <see cref="ContextMenuStrip"/>. Left, middle and right clicks are reported in both. WINFORMS_NT_X11_TRAY=sni or
///  xembed forces one; without either the icon is inert.
/// </summary>
internal sealed class X11Tray(X11Platform platform) : IPlatformNotifyIcons, ISniTrayHost, IDisposable
{
    internal const string WatcherName = SniTray.WatcherName;

    private readonly List<XEmbedTrayIcon> _xembed = [];
    private readonly List<IDisposable> _icons = [];
    private int _nextId;

    /// <summary>Clicks are reported: Activate, SecondaryActivate and ContextMenu of StatusNotifierItem; buttons with XEmbed.</summary>
    public bool SupportsClicks => true;

    internal X11Platform Platform => platform;

    public IPlatformNotifyIcon Create(PlatformNotifyIconState state, IPlatformNotifyIconSink sink)
    {
        string? choice = Environment.GetEnvironmentVariable("WINFORMS_NT_X11_TRAY");
        int id = ++_nextId;
        if (choice is not "xembed" && SniTrayIcon.TryCreate(this, id, state, sink) is { } sni)
        {
            _icons.Add(sni);
            return sni;
        }

        if (choice is not "sni" && XEmbedTrayIcon.TryCreate(this, state, sink) is { } xembed)
        {
            _xembed.Add(xembed);
            _icons.Add(xembed);
            return xembed;
        }

        X11Platform.Log("no notification area (no StatusNotifierWatcher, no XEmbed system tray)");
        return new InertTrayIcon();
    }

    internal void Remove(IDisposable icon)
    {
        _icons.Remove(icon);
        if (icon is XEmbedTrayIcon xembed)
        {
            _xembed.Remove(xembed);
        }
    }

    /// <summary>The events of the XEmbed icon windows, and a system tray appearing (MANAGER on the root window).</summary>
    internal unsafe void HandleEvent(XEvent* e)
    {
        foreach (XEmbedTrayIcon icon in _xembed.ToArray())
        {
            icon.HandleEvent(e);
        }
    }

    public void Dispose()
    {
        foreach (IDisposable icon in _icons.ToArray())
        {
            icon.Dispose();
        }

        _icons.Clear();
        _xembed.Clear();
    }

    /// <summary>The <c>IconPixmap</c> of StatusNotifierItem (see <see cref="SniTray.ArgbNetworkOrder"/>).</summary>
    internal static byte[] ArgbNetworkOrder(Bitmap icon) => SniTray.ArgbNetworkOrder(icon);

    /// <summary>A dbusmenu label (see <see cref="SniTray.MenuLabel"/>).</summary>
    internal static string MenuLabel(string text) => SniTray.MenuLabel(text);

    void ISniTrayHost.AddPollSource(int fd, Func<bool> hasPending, Action dispatch) => platform.AddPollSource(fd, hasPending, dispatch);

    void ISniTrayHost.RemovePollSource(int fd) => platform.RemovePollSource(fd);

    void ISniTrayHost.Defer(Action action) => platform.Defer(action);

    string ISniTrayHost.ApplicationName => X11Window.ApplicationName;

    void ISniTrayHost.Log(string message) => X11Platform.Log(message);

    void ISniTrayHost.Removed(IDisposable icon) => Remove(icon);
}

/// <summary>
///  An icon docked in the XEmbed system tray (System Tray Protocol): a small window of this connection that the tray
///  reparents, shaped to the opaque pixels of the image over the panel's background. A right click shows the menu as a
///  WinForms-NT <see cref="ContextMenuStrip"/>.
/// </summary>
internal sealed unsafe class XEmbedTrayIcon : IPlatformNotifyIcon
{
    private const int SystemTrayRequestDock = 0;

    private readonly X11Tray _tray;
    private readonly X11Platform _platform;
    private readonly IPlatformNotifyIconSink _sink;
    private readonly IntPtr _window;
    private PlatformNotifyIconState _state;
    private Size _size = new(24, 24);
    private ContextMenuStrip? _menu;
    private bool _disposed;

    private XEmbedTrayIcon(X11Tray tray, PlatformNotifyIconState state, IPlatformNotifyIconSink sink)
    {
        _tray = tray;
        _platform = tray.Platform;
        _state = state;
        _sink = sink;
        IntPtr display = _platform.Display;
        XSetWindowAttributes attributes = new()
        {
            BackgroundPixmap = 1, // ParentRelative: the panel shows through
            EventMask = Xlib.ExposureMask | Xlib.ButtonPressMask | Xlib.ButtonReleaseMask | Xlib.StructureNotifyMask | Xlib.EnterWindowMask,
        };
        _window = Xlib.XCreateWindow(display, _platform.Root, 0, 0, (uint)_size.Width, (uint)_size.Height, 0, _platform.Depth, Xlib.InputOutput, _platform.Visual, 1 /* CWBackPixmap */ | Xlib.CWEventMask, &attributes);
        _platform.SetProperty(_window, "_XEMBED_INFO", _platform.Atoms["_XEMBED_INFO"], [0, 1 /* XEMBED_MAPPED */]);
        _platform.SetProperty(_window, "_NET_WM_NAME", _platform.Atoms["UTF8_STRING"], state.Text);
        Dock();
    }

    internal static XEmbedTrayIcon? TryCreate(X11Tray tray, PlatformNotifyIconState state, IPlatformNotifyIconSink sink)
        => Manager(tray.Platform) == IntPtr.Zero ? null : new XEmbedTrayIcon(tray, state, sink);

    private static IntPtr Manager(X11Platform platform) => Xlib.XGetSelectionOwner(platform.Display, platform.Atoms["_NET_SYSTEM_TRAY_S" + platform.ScreenNumber]);

    private void Dock()
    {
        IntPtr manager = Manager(_platform);
        if (manager == IntPtr.Zero)
        {
            return;
        }

        _platform.SendClientMessage(manager, manager, _platform.Atoms["_NET_SYSTEM_TRAY_OPCODE"], (long)_platform.LastEventTime, SystemTrayRequestDock, (long)_window);
        Xlib.XFlush(_platform.Display);
    }

    public void Update(PlatformNotifyIconState state)
    {
        if (_disposed)
        {
            return;
        }

        _state = state;
        _platform.SetProperty(_window, "_NET_WM_NAME", _platform.Atoms["UTF8_STRING"], state.Text);
        Draw();
    }

    internal void HandleEvent(XEvent* e)
    {
        if (_disposed)
        {
            return;
        }

        if (e->Type == Xlib.ClientMessage && e->Any.Window == _platform.Root && e->ClientMessage.MessageType == _platform.Atoms["MANAGER"])
        {
            // A system tray started (or restarted): dock again.
            Dock();
            return;
        }

        if (e->Any.Window != _window)
        {
            return;
        }

        switch (e->Type)
        {
            case Xlib.Expose when e->Expose.Count == 0:
                Draw();
                break;
            case Xlib.ConfigureNotify:
                _size = new Size(Math.Max(1, e->Configure.Width), Math.Max(1, e->Configure.Height));
                Draw();
                break;
            case Xlib.ButtonRelease:
                MouseButtons button = X11Input.Button(e->Button.Button);
                if (button == MouseButtons.None)
                {
                    break;
                }

                _platform.Defer(() =>
                {
                    if (_disposed)
                    {
                        return;
                    }

                    _sink.OnClick(button);
                    if (button == MouseButtons.Right && _state.Menu is { Count: > 0 } items)
                    {
                        ShowMenu(items);
                    }
                });
                break;
        }
    }

    private void Draw()
    {
        IntPtr display = _platform.Display;
        Xlib.XClearWindow(display, _window);
        if (_state.Icon is not { } icon)
        {
            Xlib.XFlush(display);
            return;
        }

        int side = Math.Max(1, Math.Min(_size.Width, _size.Height));
        using Bitmap scaled = new(side, side, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(scaled))
        {
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(icon, new Rectangle(0, 0, side, side));
        }

        int x = (_size.Width - side) / 2;
        int y = (_size.Height - side) / 2;
        BitmapData data = scaled.LockBits(new Rectangle(0, 0, side, side), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            uint* pixels = (uint*)System.Runtime.InteropServices.NativeMemory.Alloc((nuint)(side * side * 4));
            uint* source = (uint*)data.Scan0;
            for (int i = 0; i < side * side; i++)
            {
                pixels[i] = source[i];
            }

            // Only the pixels at least half opaque are drawn: the window is shaped to them over the panel.
            List<Rectangle> shape = X11Window.ShapeRectangles(new ReadOnlySpan<uint>(pixels, side * side), side, side, alphaThreshold: 128);
            XRectangle* rects = stackalloc XRectangle[Math.Max(1, Math.Min(shape.Count, 2048))];
            int count = Math.Min(shape.Count, 2048);
            for (int i = 0; i < count; i++)
            {
                rects[i] = new XRectangle { X = (short)(shape[i].X + x), Y = (short)(shape[i].Y + y), Width = (ushort)shape[i].Width, Height = (ushort)shape[i].Height };
            }

            if (_platform.HasShape)
            {
                XShape.XShapeCombineRectangles(display, _window, XShape.ShapeBounding, 0, 0, rects, count, XShape.ShapeSet, XShape.YXBanded);
            }

            IntPtr image = Xlib.XCreateImage(display, _platform.Visual, (uint)_platform.Depth, Xlib.ZPixmap, 0, (byte*)pixels, (uint)side, (uint)side, 32, side * 4);
            IntPtr gc = Xlib.XCreateGC(display, _window, 0, null);
            Xlib.XPutImage(display, _window, gc, image, 0, 0, x, y, (uint)side, (uint)side);
            Xlib.XFreeGC(display, gc);
            ((XImage*)image)->Data = null;
            Xlib.XFree((void*)image);
            System.Runtime.InteropServices.NativeMemory.Free(pixels);
        }
        finally
        {
            scaled.UnlockBits(data);
        }

        Xlib.XFlush(display);
    }

    private void ShowMenu(IReadOnlyList<PlatformMenuItem> items)
    {
        _menu?.Dispose();
        _menu = new ContextMenuStrip();
        Fill(_menu.Items, items);
        _menu.Show(Cursor.Position);
    }

    private void Fill(ToolStripItemCollection collection, IReadOnlyList<PlatformMenuItem> items)
    {
        foreach (PlatformMenuItem item in items)
        {
            if (item.IsSeparator)
            {
                collection.Add(new ToolStripSeparator());
                continue;
            }

            ToolStripMenuItem menuItem = new(item.Text) { Enabled = item.Enabled, Checked = item.CheckOnClick && item.Checked };
            if (item.Items is { Count: > 0 } children)
            {
                Fill(menuItem.DropDownItems, children);
            }
            else
            {
                int id = item.Id;
                menuItem.Click += (_, _) => _sink.OnMenuItemClicked(id);
            }

            collection.Add(menuItem);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _menu?.Dispose();
        _menu = null;
        _tray.Remove(this);
        Xlib.XDestroyWindow(_platform.Display, _window);
        Xlib.XFlush(_platform.Display);
    }
}
