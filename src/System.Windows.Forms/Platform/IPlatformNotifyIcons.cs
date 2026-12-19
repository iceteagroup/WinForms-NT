// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.Platform;

/// <summary>
///  Optional platform capability: icons in the notification area of the desktop (the system tray, status icons,
///  app indicators). A platform that has one returns it from <see cref="IPlatform.NotifyIcons"/>; without it,
///  <see cref="NotifyIcon"/> is an inert component (its properties work, nothing is shown, no exception).
/// </summary>
public interface IPlatformNotifyIcons
{
    /// <summary>
    ///  Whether a click on the icon is reported (<see cref="IPlatformNotifyIconSink.OnClick"/>). Some desktops only
    ///  show a menu (for example Linux app indicators).
    /// </summary>
    bool SupportsClicks { get; }

    /// <summary>Adds an icon to the notification area. It stays until the returned object is disposed.</summary>
    IPlatformNotifyIcon Create(PlatformNotifyIconState state, IPlatformNotifyIconSink sink);
}

/// <summary>An icon in the notification area.</summary>
public interface IPlatformNotifyIcon : IDisposable
{
    /// <summary>Changes the icon, the tooltip text or the menu.</summary>
    void Update(PlatformNotifyIconState state);
}

/// <summary>What a notification area icon shows.</summary>
public sealed class PlatformNotifyIconState
{
    /// <summary>The icon image (32bpp ARGB), or <see langword="null"/> for a blank icon.</summary>
    public Bitmap? Icon { get; init; }

    /// <summary>The tooltip text.</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>
    ///  The menu shown by the desktop for the icon (the <see cref="NotifyIcon.ContextMenuStrip"/> items), or
    ///  <see langword="null"/> for no menu.
    /// </summary>
    public IReadOnlyList<PlatformMenuItem>? Menu { get; init; }
}

/// <summary>An entry of a notification area menu. A <see cref="Text"/> of "-" is a separator.</summary>
public sealed class PlatformMenuItem
{
    /// <summary>The identifier reported by <see cref="IPlatformNotifyIconSink.OnMenuItemClicked"/>.</summary>
    public int Id { get; init; }

    public string Text { get; init; } = string.Empty;

    public bool Enabled { get; init; } = true;

    /// <summary>Whether the entry has a check box (<see cref="Checked"/> is its state).</summary>
    public bool CheckOnClick { get; init; }

    public bool Checked { get; init; }

    public bool IsSeparator => Text == "-";

    /// <summary>The submenu, or <see langword="null"/>.</summary>
    public IReadOnlyList<PlatformMenuItem>? Items { get; init; }
}

/// <summary>Receives the input of a notification area icon. Called on the UI thread.</summary>
public interface IPlatformNotifyIconSink
{
    /// <summary>The icon was clicked (pressed and released) with a mouse button.</summary>
    void OnClick(MouseButtons button);

    /// <summary>A menu entry was chosen.</summary>
    void OnMenuItemClicked(int id);
}
