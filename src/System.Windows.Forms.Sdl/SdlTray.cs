// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SDL;
using static SDL.SDL3;

namespace System.Windows.Forms.Platform.Sdl;

/// <summary>
///  The notification area through the SDL tray API (SDL 3.2+; the click callbacks need SDL 3.4): Windows notification
///  area, macOS status items, Linux StatusNotifierItem/app indicators. The menu of an icon is a native SDL tray menu.
///  SDL calls the callbacks while it pumps events (on the UI thread); they are deferred until the end of
///  <see cref="SdlPlatform.ProcessEvents"/> so that the handlers run outside SDL.
/// </summary>
internal sealed unsafe class SdlTray : IPlatformNotifyIcons
{
    private static readonly Dictionary<nint, (SdlTrayIcon Icon, int Id)> s_entries = [];
    private readonly SdlPlatform _platform;

    internal SdlTray(SdlPlatform platform) => _platform = platform;

    // Linux app indicators only show a menu; the other desktops report clicks (with SDL 3.4).
    public bool SupportsClicks => !OperatingSystem.IsLinux();

    public IPlatformNotifyIcon Create(PlatformNotifyIconState state, IPlatformNotifyIconSink sink)
    {
        SdlTrayIcon icon = new(_platform, sink);
        icon.Create(state);
        return icon;
    }

    internal static void Register(SDL_TrayEntry* entry, SdlTrayIcon icon, int id) => s_entries[(nint)entry] = (icon, id);

    internal static void Unregister(SdlTrayIcon icon)
    {
        foreach (nint key in s_entries.Where(e => e.Value.Icon == icon).Select(e => e.Key).ToArray())
        {
            s_entries.Remove(key);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnEntry(nint userdata, SDL_TrayEntry* entry)
    {
        if (s_entries.TryGetValue((nint)entry, out (SdlTrayIcon Icon, int Id) target))
        {
            target.Icon.Defer(sink => sink.OnMenuItemClicked(target.Id));
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static byte OnLeftClick(nint userdata, SDL_Tray* tray) => SdlTrayIcon.FromUserData(userdata)?.OnClick(MouseButtons.Left) ?? 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static byte OnRightClick(nint userdata, SDL_Tray* tray) => SdlTrayIcon.FromUserData(userdata)?.OnClick(MouseButtons.Right) ?? 1;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static byte OnMiddleClick(nint userdata, SDL_Tray* tray) => SdlTrayIcon.FromUserData(userdata)?.OnClick(MouseButtons.Middle) ?? 0;
}

/// <summary>One SDL tray icon.</summary>
internal sealed unsafe class SdlTrayIcon : IPlatformNotifyIcon
{
    private readonly SdlPlatform _platform;
    private readonly IPlatformNotifyIconSink _sink;
    private GCHandle _self;
    private SDL_Tray* _tray;
    private bool _hasMenu;

    internal SdlTrayIcon(SdlPlatform platform, IPlatformNotifyIconSink sink)
    {
        _platform = platform;
        _sink = sink;
        _self = GCHandle.Alloc(this);
    }

    internal static SdlTrayIcon? FromUserData(nint userdata)
        => userdata == 0 ? null : GCHandle.FromIntPtr(userdata).Target as SdlTrayIcon;

    internal void Defer(Action<IPlatformNotifyIconSink> action) => _platform.Defer(() => action(_sink));

    // Returns whether SDL shows the menu: the right button does, when there is one (as the Windows shell does).
    internal byte OnClick(MouseButtons button)
    {
        Defer(sink => sink.OnClick(button));
        return (byte)(button == MouseButtons.Right && _hasMenu ? 1 : 0);
    }

    internal void Create(PlatformNotifyIconState state)
    {
        SDL_Surface* surface = CreateSurface(state.Icon);
        try
        {
            _tray = CreateTray(surface, state.Text);
        }
        finally
        {
            if (surface is not null)
            {
                SDL_DestroySurface(surface);
            }
        }

        // No notification area (for example a Linux desktop without StatusNotifierItem support): stay inert.
        if (_tray is not null)
        {
            SetMenu(state.Menu);
        }
    }

    private SDL_Tray* CreateTray(SDL_Surface* surface, string text)
    {
        try
        {
            SDL_PropertiesID props = SDL_CreateProperties();
            SDL_SetPointerProperty(props, SDL_PROP_TRAY_CREATE_ICON_POINTER, (nint)surface);
            SDL_SetStringProperty(props, SDL_PROP_TRAY_CREATE_TOOLTIP_STRING, text);
            SDL_SetPointerProperty(props, SDL_PROP_TRAY_CREATE_USERDATA_POINTER, GCHandle.ToIntPtr(_self));
            SDL_SetPointerProperty(props, SDL_PROP_TRAY_CREATE_LEFTCLICK_CALLBACK_POINTER, (nint)(delegate* unmanaged[Cdecl]<nint, SDL_Tray*, byte>)&SdlTray.OnLeftClick);
            SDL_SetPointerProperty(props, SDL_PROP_TRAY_CREATE_RIGHTCLICK_CALLBACK_POINTER, (nint)(delegate* unmanaged[Cdecl]<nint, SDL_Tray*, byte>)&SdlTray.OnRightClick);
            SDL_SetPointerProperty(props, SDL_PROP_TRAY_CREATE_MIDDLECLICK_CALLBACK_POINTER, (nint)(delegate* unmanaged[Cdecl]<nint, SDL_Tray*, byte>)&SdlTray.OnMiddleClick);
            SDL_Tray* tray = SDL_CreateTrayWithProperties(props);
            SDL_DestroyProperties(props);
            return tray;
        }
        catch (EntryPointNotFoundException)
        {
            // SDL 3.2: no click callbacks, the desktop shows the menu.
            return SDL_CreateTray(surface, text);
        }
    }

    public void Update(PlatformNotifyIconState state)
    {
        if (_tray is null)
        {
            return;
        }

        SDL_Surface* surface = CreateSurface(state.Icon);
        SDL_SetTrayIcon(_tray, surface);
        if (surface is not null)
        {
            SDL_DestroySurface(surface);
        }

        SDL_SetTrayTooltip(_tray, state.Text);
        SetMenu(state.Menu);
    }

    private void SetMenu(IReadOnlyList<PlatformMenuItem>? items)
    {
        SdlTray.Unregister(this);
        SDL_TrayMenu* menu = SDL_GetTrayMenu(_tray);
        if (menu is not null)
        {
            Clear(menu);
        }

        _hasMenu = items is { Count: > 0 };
        if (!_hasMenu)
        {
            return;
        }

        if (menu is null)
        {
            menu = SDL_CreateTrayMenu(_tray);
        }

        Fill(menu, items!);
    }

    private static void Clear(SDL_TrayMenu* menu)
    {
        int count;
        SDL_TrayEntry** entries = SDL_GetTrayEntries(menu, &count);
        List<nint> list = [];
        for (int i = 0; i < count; i++)
        {
            list.Add((nint)entries[i]);
        }

        foreach (nint entry in list)
        {
            SDL_RemoveTrayEntry((SDL_TrayEntry*)entry);
        }
    }

    private void Fill(SDL_TrayMenu* menu, IReadOnlyList<PlatformMenuItem> items)
    {
        int position = 0;
        foreach (PlatformMenuItem item in items)
        {
            if (item.IsSeparator)
            {
                SDL_InsertTrayEntryAt(menu, position++, (byte*)null, SDL_TrayEntryFlags.SDL_TRAYENTRY_BUTTON);
                continue;
            }

            SDL_TrayEntryFlags flags = item.Items is { Count: > 0 } ? SDL_TrayEntryFlags.SDL_TRAYENTRY_SUBMENU
                : item.CheckOnClick ? SDL_TrayEntryFlags.SDL_TRAYENTRY_CHECKBOX
                : SDL_TrayEntryFlags.SDL_TRAYENTRY_BUTTON;
            if (!item.Enabled)
            {
                flags |= SDL_TrayEntryFlags.SDL_TRAYENTRY_DISABLED;
            }

            if (item.Checked && item.CheckOnClick)
            {
                flags |= SDL_TrayEntryFlags.SDL_TRAYENTRY_CHECKED;
            }

            SDL_TrayEntry* entry = SDL_InsertTrayEntryAt(menu, position++, item.Text, flags);
            if (entry is null)
            {
                continue;
            }

            if (item.Items is { Count: > 0 } children)
            {
                Fill(SDL_CreateTraySubmenu(entry), children);
            }
            else
            {
                SdlTray.Register(entry, this, item.Id);
                SDL_SetTrayEntryCallback(entry, &SdlTray.OnEntry, 0);
            }
        }
    }

    private static SDL_Surface* CreateSurface(Bitmap? icon)
    {
        if (icon is null)
        {
            return null;
        }

        BitmapData data = icon.LockBits(new Rectangle(Point.Empty, icon.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            // The pixels are copied: the bitmap data is only valid until UnlockBits.
            SDL_Surface* view = SDL_CreateSurfaceFrom(icon.Width, icon.Height, SDL_PixelFormat.SDL_PIXELFORMAT_ARGB8888, data.Scan0, data.Stride);
            if (view is null)
            {
                return null;
            }

            SDL_Surface* copy = SDL_DuplicateSurface(view);
            SDL_DestroySurface(view);
            return copy;
        }
        finally
        {
            icon.UnlockBits(data);
        }
    }

    public void Dispose()
    {
        SdlTray.Unregister(this);
        if (_tray is not null)
        {
            SDL_DestroyTray(_tray);
            _tray = null;
        }

        if (_self.IsAllocated)
        {
            _self.Free();
        }
    }
}
