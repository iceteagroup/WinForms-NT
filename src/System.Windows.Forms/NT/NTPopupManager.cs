// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>Why a popup is asked to close (same values as <c>ToolStripDropDownCloseReason</c>).</summary>
internal enum NTPopupCloseReason
{
    /// <summary>The application lost the activation (another application or no window of ours is active).</summary>
    AppFocusChange = 0,

    /// <summary>The mouse was pressed outside the popup (and outside its child popups).</summary>
    AppClicked = 1,

    /// <summary>An item of the popup was chosen (raised by the popup itself, never by the manager).</summary>
    ItemClicked = 2,

    /// <summary>Escape (or another closing key) was pressed and the popup did not handle it.</summary>
    Keyboard = 3,

    /// <summary>The popup was closed by code, or its owner went away (hidden, disposed, moved to another window).</summary>
    CloseCalled = 4,
}

/// <summary>How a popup behaves; set by <see cref="Control.NTShowPopup"/>.</summary>
internal sealed class NTPopupOptions
{
    /// <summary><see cref="PlatformWindowKind.Popup"/> (menus, dropdowns) or <see cref="PlatformWindowKind.Tooltip"/> (no input).</summary>
    public PlatformWindowKind Kind { get; init; } = PlatformWindowKind.Popup;

    /// <summary>Whether a mouse press outside the popup (and its child popups) asks it to close.</summary>
    public bool AutoClose { get; init; } = true;

    /// <summary>
    ///  Whether the keyboard goes to the popup while it is open (menus, dropdowns): it becomes
    ///  <see cref="NTWindowManager.KeyboardPopup"/> and an unhandled Escape asks it to close.
    /// </summary>
    public bool TakesKeyboard { get; init; }

    /// <summary>Whether the mouse press that closes the popup is swallowed (like a native combo box dropdown).</summary>
    public bool ConsumeOutsideClick { get; init; }

    /// <summary>
    ///  A screen area where mouse presses do not close the popup (typically the owner control, e.g. the combo box
    ///  button that toggles its own dropdown).
    /// </summary>
    public Rectangle ExcludedScreenArea { get; init; }
}

/// <summary>
///  The open popups (menus, dropdowns, tooltips): the window manager services that Windows gave popup windows.
///  <list type="bullet">
///   <item>closes them when the mouse is pressed outside (<see cref="NTPopupCloseReason.AppClicked"/>);</item>
///   <item>closes them when the application loses the activation (<see cref="NTPopupCloseReason.AppFocusChange"/>);</item>
///   <item>routes the keyboard to the last opened popup that <see cref="NTPopupOptions.TakesKeyboard"/>;</item>
///   <item>closes it on an unhandled Escape (<see cref="NTPopupCloseReason.Keyboard"/>);</item>
///   <item>closes popups whose owner is hidden or destroyed.</item>
///  </list>
///  A popup is a parentless control shown with <see cref="Control.NTShowPopup"/>. A popup opened from another popup
///  (a submenu) is its child: clicks inside a child popup do not close the parent.
/// </summary>
internal static class NTPopupManager
{
    private static readonly List<Control> s_popups = [];

    /// <summary>The open popups, in the order they were opened.</summary>
    internal static IReadOnlyList<Control> OpenPopups => s_popups;

    internal static void Register(Control popup)
    {
        s_popups.Remove(popup);
        s_popups.Add(popup);
        UpdateKeyboardPopup();
    }

    internal static void Unregister(Control popup)
    {
        if (s_popups.Remove(popup))
        {
            UpdateKeyboardPopup();
        }
    }

    internal static void Reset() => s_popups.Clear();

    internal static void UpdateKeyboardPopup()
    {
        for (int i = s_popups.Count - 1; i >= 0; i--)
        {
            Control popup = s_popups[i];
            if (popup.NTPopup is { Options.TakesKeyboard: true } && popup.NTOwnWindow is { } window)
            {
                NTWindowManager.KeyboardPopup = window;
                return;
            }
        }

        NTWindowManager.KeyboardPopup = null;
    }

    /// <summary>Whether <paramref name="popup"/> is <paramref name="ancestor"/> or was opened (directly or not) from it.</summary>
    internal static bool IsDescendantOf(Control popup, Control ancestor)
    {
        for (Control? current = popup; current is not null; current = GetParentPopup(current))
        {
            if (current == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The popup <paramref name="popup"/> was opened from (the popup that contains its owner), if any.</summary>
    internal static Control? GetParentPopup(Control popup)
    {
        Control? owner = popup.NTPopup?.Owner;
        if (owner is null)
        {
            return null;
        }

        Control root = owner;
        while (root.ParentInternal is { } parent)
        {
            root = parent;
        }

        return root != popup && root.NTPopup is not null && s_popups.Contains(root) ? root : null;
    }

    /// <summary>
    ///  A mouse button went down in <paramref name="window"/> (before the controls see it). Closes the popups the
    ///  press is outside of. Returns whether the press must be swallowed.
    /// </summary>
    internal static bool OnMouseDown(NTTopLevelWindow window, Point surfaceLocation)
    {
        if (s_popups.Count == 0)
        {
            return false;
        }

        Point screen = window.Window.Bounds.Location;
        screen.Offset(surfaceLocation);
        Control? clickedPopup = window.Root.NTPopup is not null && s_popups.Contains(window.Root) ? window.Root : null;

        bool consume = false;
        foreach (Control popup in s_popups.ToArray())
        {
            NTPopupState? state = popup.NTPopup;
            if (state is null || !state.Options.AutoClose || popup.IsDisposed)
            {
                continue;
            }

            // A press in the popup or in one of its child popups keeps it open.
            if (clickedPopup is not null && IsDescendantOf(clickedPopup, popup))
            {
                continue;
            }

            if (state.Options.ExcludedScreenArea.Contains(screen))
            {
                continue;
            }

            consume |= state.Options.ConsumeOutsideClick;
            popup.NTOnPopupCloseRequested(NTPopupCloseReason.AppClicked);
        }

        return consume;
    }

    /// <summary>
    ///  A key went down and no control processed it. An Escape closes the popup that has the keyboard.
    ///  Returns whether the key was used.
    /// </summary>
    internal static bool OnUnhandledKeyDown(Keys keyData)
    {
        if ((keyData & Keys.KeyCode) != Keys.Escape)
        {
            return false;
        }

        for (int i = s_popups.Count - 1; i >= 0; i--)
        {
            Control popup = s_popups[i];
            if (popup.NTPopup is { Options.TakesKeyboard: true })
            {
                popup.NTOnPopupCloseRequested(NTPopupCloseReason.Keyboard);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///  The Back button of touch platforms: asks the last opened popup that closes by itself (a menu, a dropdown, not
    ///  a tooltip) to close, as an Escape would. Returns whether there was one.
    /// </summary>
    internal static bool CloseTopPopup()
    {
        for (int i = s_popups.Count - 1; i >= 0; i--)
        {
            Control popup = s_popups[i];
            if (!popup.IsDisposed && popup.Visible && popup.NTPopup is { Options.AutoClose: true, Options.Kind: not PlatformWindowKind.Tooltip })
            {
                popup.NTOnPopupCloseRequested(NTPopupCloseReason.Keyboard);
                return true;
            }
        }

        return false;
    }

    /// <summary>A window of the application was deactivated: close the popups if the application lost the activation.</summary>
    internal static void OnWindowDeactivated(NTTopLevelWindow window)
    {
        if (s_popups.Count == 0)
        {
            return;
        }

        // Another window of the application may be activated right after: decide once the platform settled.
        NTDispatcher.Post(() =>
        {
            if (NTWindowManager.ActiveWindow is not null)
            {
                return;
            }

            foreach (Control popup in s_popups.ToArray())
            {
                if (popup.NTPopup is { Options.AutoClose: true } && !popup.IsDisposed)
                {
                    popup.NTOnPopupCloseRequested(NTPopupCloseReason.AppFocusChange);
                }
            }
        });
    }

    /// <summary>
    ///  Places a popup of <paramref name="size"/> next to <paramref name="anchor"/> (screen coordinates), like a
    ///  dropdown: below the anchor, or above when there is not enough room below; aligned on the anchor's left edge
    ///  (right edge when <paramref name="alignRight"/>), and kept in the working area of the anchor's screen.
    /// </summary>
    internal static Rectangle PlaceNear(Rectangle anchor, Size size, bool alignRight = false)
    {
        Rectangle area = Screen.FromRectangle(anchor).WorkingArea;
        int x = alignRight ? anchor.Right - size.Width : anchor.Left;
        int y = anchor.Bottom;
        if (y + size.Height > area.Bottom && anchor.Top - size.Height >= area.Top)
        {
            y = anchor.Top - size.Height;
        }

        return FitToScreen(new Rectangle(x, y, size.Width, size.Height), area);
    }

    /// <summary>Moves <paramref name="bounds"/> inside <paramref name="area"/> (or the working area of its screen).</summary>
    internal static Rectangle FitToScreen(Rectangle bounds, Rectangle? area = null)
    {
        Rectangle work = area ?? Screen.FromRectangle(bounds).WorkingArea;
        int x = Math.Max(work.Left, Math.Min(bounds.X, work.Right - bounds.Width));
        int y = Math.Max(work.Top, Math.Min(bounds.Y, work.Bottom - bounds.Height));
        return new Rectangle(x, y, bounds.Width, bounds.Height);
    }
}

/// <summary>The popup state of a control shown with <see cref="Control.NTShowPopup"/>.</summary>
internal sealed class NTPopupState
{
    internal NTPopupState(Control? owner, NTPopupOptions options)
    {
        Owner = owner;
        Options = options;
    }

    /// <summary>The control the popup belongs to (its window is the platform owner of the popup window).</summary>
    internal Control? Owner { get; set; }

    internal NTPopupOptions Options { get; set; }

    /// <summary>The platform window that was the owner when the popup window was created.</summary>
    internal IPlatformWindow? CreatedWithOwner { get; set; }

    /// <summary>The kind the popup window was created with.</summary>
    internal PlatformWindowKind CreatedKind { get; set; } = PlatformWindowKind.Popup;
}
