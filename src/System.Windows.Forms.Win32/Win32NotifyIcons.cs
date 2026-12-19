// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform.Win32.Interop;
using static System.Windows.Forms.Platform.Win32.Interop.Win32Const;

namespace System.Windows.Forms.Platform.Win32;

/// <summary>
///  The notification area (Shell_NotifyIcon). The icons send their mouse messages to the helper window of the platform
///  (uCallbackMessage, legacy version: lParam is the mouse message, wParam the icon id); a release is a click. With a
///  menu, the right button shows it as a native popup menu (TrackPopupMenuEx) whose entries call
///  <see cref="IPlatformNotifyIconSink.OnMenuItemClicked"/>. Balloon tips stay the managed toast of WinForms-NT.
/// </summary>
internal sealed class Win32NotifyIcons : IPlatformNotifyIcons, IDisposable
{
    private readonly Win32Platform _platform;
    private readonly Dictionary<uint, Win32NotifyIcon> _icons = [];
    private uint _nextId = 1;

    public Win32NotifyIcons(Win32Platform platform) => _platform = platform;

    public bool SupportsClicks => true;

    internal Win32Platform Platform => _platform;

    public IPlatformNotifyIcon Create(PlatformNotifyIconState state, IPlatformNotifyIconSink sink)
    {
        Win32NotifyIcon icon = new(this, _nextId++, state, sink);
        _icons[icon.Id] = icon;
        return icon;
    }

    internal void Remove(Win32NotifyIcon icon) => _icons.Remove(icon.Id);

    internal void OnCallback(uint id, uint mouseMessage)
    {
        if (_icons.TryGetValue(id, out Win32NotifyIcon? icon))
        {
            icon.OnMouse(mouseMessage);
        }
    }

    internal void OnTaskbarCreated()
    {
        foreach (Win32NotifyIcon icon in _icons.Values)
        {
            icon.Add();
        }
    }

    public void Dispose()
    {
        foreach (Win32NotifyIcon icon in _icons.Values.ToArray())
        {
            icon.Dispose();
        }
    }
}

internal sealed unsafe class Win32NotifyIcon : IPlatformNotifyIcon
{
    private readonly Win32NotifyIcons _owner;
    private readonly IPlatformNotifyIconSink _sink;
    private PlatformNotifyIconState _state;
    private nint _icon;
    private bool _added;
    private bool _disposed;

    public Win32NotifyIcon(Win32NotifyIcons owner, uint id, PlatformNotifyIconState state, IPlatformNotifyIconSink sink)
    {
        _owner = owner;
        _sink = sink;
        Id = id;
        _state = state;
        UpdateIcon();
        Add();
    }

    public uint Id { get; }

    public void Update(PlatformNotifyIconState state)
    {
        if (_disposed)
        {
            return;
        }

        bool iconChanged = !ReferenceEquals(state.Icon, _state.Icon);
        _state = state;
        if (iconChanged)
        {
            UpdateIcon();
        }

        NOTIFYICONDATAW data = CreateData();
        Shell32.Shell_NotifyIcon(_added ? NIM_MODIFY : NIM_ADD, &data);
        _added = true;
    }

    internal void Add()
    {
        NOTIFYICONDATAW data = CreateData();
        _added = Shell32.Shell_NotifyIcon(NIM_ADD, &data) != 0 || _added;
    }

    private void UpdateIcon()
    {
        nint old = _icon;
        int size = User32.GetSystemMetrics(SM_CXSMICON);
        _icon = _state.Icon is { } bitmap ? Win32Icons.Create(bitmap, cursor: false, size: new Size(size, size)) : 0;
        if (old != 0)
        {
            User32.DestroyIcon(old);
        }
    }

    private NOTIFYICONDATAW CreateData()
    {
        NOTIFYICONDATAW data = new()
        {
            cbSize = (uint)sizeof(NOTIFYICONDATAW),
            hWnd = _owner.Platform.HelperWindow,
            uID = Id,
            uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP,
            uCallbackMessage = Win32Platform.WM_NOTIFYICON,
            hIcon = _icon,
        };

        string tip = _state.Text ?? string.Empty;
        int length = Math.Min(tip.Length, 127);
        for (int i = 0; i < length; i++)
        {
            data.szTip[i] = tip[i];
        }

        data.szTip[length] = '\0';
        return data;
    }

    internal void OnMouse(uint message)
    {
        switch (message)
        {
            case WM_LBUTTONUP:
                _owner.Platform.Defer(() => _sink.OnClick(MouseButtons.Left));
                break;
            case WM_MBUTTONUP:
                _owner.Platform.Defer(() => _sink.OnClick(MouseButtons.Middle));
                break;
            case WM_RBUTTONUP:
                _owner.Platform.Defer(() => _sink.OnClick(MouseButtons.Right));
                if (_state.Menu is { Count: > 0 } menu)
                {
                    ShowMenu(menu);
                }

                break;
        }
    }

    private void ShowMenu(IReadOnlyList<PlatformMenuItem> items)
    {
        Dictionary<int, int> commands = [];
        nint menu = BuildMenu(items, commands);
        try
        {
            POINT cursor;
            User32.GetCursorPos(&cursor);
            nint hwnd = _owner.Platform.HelperWindow;

            // The menu closes when the user clicks elsewhere only if its owner is the foreground window (KB135788).
            User32.SetForegroundWindow(hwnd);
            int command = User32.TrackPopupMenuEx(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON | TPM_NONOTIFY, cursor.x, cursor.y, hwnd, 0);
            User32.PostMessage(hwnd, WM_NULL, 0, 0);
            if (command != 0 && commands.TryGetValue(command, out int id))
            {
                _owner.Platform.Defer(() => _sink.OnMenuItemClicked(id));
            }
        }
        finally
        {
            User32.DestroyMenu(menu);
        }
    }

    /// <summary>A popup menu of the items; the command identifiers (1, 2...) map to the item ids (0 means canceled).</summary>
    private static nint BuildMenu(IReadOnlyList<PlatformMenuItem> items, Dictionary<int, int> commands)
    {
        nint menu = User32.CreatePopupMenu();
        foreach (PlatformMenuItem item in items)
        {
            if (item.IsSeparator)
            {
                User32.AppendMenu(menu, MF_SEPARATOR, 0, null);
                continue;
            }

            uint flags = MF_STRING | (item.Enabled ? 0 : MF_GRAYED) | (item.CheckOnClick && item.Checked ? MF_CHECKED : 0);
            nuint idOrSubmenu;
            if (item.Items is { Count: > 0 } children)
            {
                flags |= MF_POPUP;
                idOrSubmenu = (nuint)BuildMenu(children, commands);
            }
            else
            {
                int command = commands.Count + 1;
                commands[command] = item.Id;
                idOrSubmenu = (nuint)command;
            }

            fixed (char* text = item.Text)
            {
                User32.AppendMenu(menu, flags, idOrSubmenu, text);
            }
        }

        return menu;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_added)
        {
            NOTIFYICONDATAW data = new()
            {
                cbSize = (uint)sizeof(NOTIFYICONDATAW),
                hWnd = _owner.Platform.HelperWindow,
                uID = Id,
            };
            Shell32.Shell_NotifyIcon(NIM_DELETE, &data);
            _added = false;
        }

        if (_icon != 0)
        {
            User32.DestroyIcon(_icon);
            _icon = 0;
        }

        _owner.Remove(this);
    }
}
