// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

// Popup windows (dropdowns, menus, tooltips): a parentless control shown at screen coordinates, owned by another
// control's window, without taking the activation. See NTPopupManager and docs/ARCHITECTURE.md ("Popups").
public partial class Control
{
    private NTPopupState? _ntPopup;

    /// <summary>The popup state, once the control has been shown with <see cref="NTShowPopup"/>.</summary>
    internal NTPopupState? NTPopup => _ntPopup;

    /// <summary>Whether the control is an open popup.</summary>
    internal bool NTIsPopupOpen => _ntPopup is not null && NTPopupManager.OpenPopups.Contains(this);

    /// <summary>The control that owns this popup (the platform owner of its window), if any.</summary>
    internal Control? NTPopupOwner => _ntPopup?.Owner;

    /// <summary>
    ///  Shows this parentless control as a popup at <paramref name="screenBounds"/>, owned by
    ///  <paramref name="owner"/>'s window, without activating it. Call again to move it or change its owner.
    /// </summary>
    internal void NTShowPopup(Control? owner, Rectangle screenBounds, NTPopupOptions? options = null)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        if (_parent is not null)
        {
            throw new InvalidOperationException("A popup cannot have a parent.");
        }

        options ??= new NTPopupOptions();
        if (_ntPopup is null)
        {
            _ntPopup = new NTPopupState(owner, options);
            VisibleChanged += NTOnPopupVisibleChanged;
            Disposed += NTOnPopupDisposed;
        }
        else
        {
            NTUnhookPopupOwner();
            _ntPopup.Owner = owner;
            _ntPopup.Options = options;
        }

        NTHookPopupOwner();

        // The platform window is created for an owner, a kind and a transparency (rounded menus of the theme): create
        // it again when they changed.
        if (_ntWindow is { } window
            && (_ntPopup.CreatedWithOwner != owner?.NTTopLevel?.Window || _ntPopup.CreatedKind != options.Kind
                || this is ToolStripDropDown && window.IsTransparent != NTIsTransparentSurface))
        {
            window.Window.Hide();
            _ntWindow = null;
            window.Dispose();
            if (IsHandleCreated)
            {
                NTCreateTopLevelWindow();
            }
        }

        if (!GetTopLevel())
        {
            SetTopLevelInternal(true);
        }

        SetBounds(screenBounds.X, screenBounds.Y, screenBounds.Width, screenBounds.Height);
        NTPopupManager.Register(this);
        if (Visible && _ntWindow?.Window.Visible == true)
        {
            _ntWindow.SyncBounds();
            _ntWindow.Window.Show(activate: false);
        }
        else
        {
            Visible = true;

            // The first show creates the platform window after Register: the popup can take the keyboard now.
            NTPopupManager.UpdateKeyboardPopup();
        }
    }

    /// <summary>Hides the popup (without raising <see cref="NTOnPopupCloseRequested"/>).</summary>
    internal void NTHidePopup()
    {
        NTPopupManager.Unregister(this);
        NTUnhookPopupOwner();
        if (!IsDisposed)
        {
            Visible = false;
        }
    }

    /// <summary>
    ///  The popup manager asks the popup to close (click outside, Escape, application deactivated, owner gone).
    ///  Popups with closing logic (ToolStripDropDown: Closing/Closed events, AutoClose) override this.
    /// </summary>
    internal virtual void NTOnPopupCloseRequested(NTPopupCloseReason reason) => NTHidePopup();

    /// <summary>The platform window the popup window is owned by; remembered to detect owner changes.</summary>
    private IPlatformWindow? NTGetPopupOwnerWindow()
    {
        IPlatformWindow? owner = _ntPopup?.Owner?.NTTopLevel?.Window;
        if (_ntPopup is not null)
        {
            _ntPopup.CreatedWithOwner = owner;
            _ntPopup.CreatedKind = _ntPopup.Options.Kind;
        }

        return owner;
    }

    /// <summary>The kind of platform window: a popup by default, as set by <see cref="NTShowPopup"/>.</summary>
    private PlatformWindowKind NTPopupWindowKind => _ntPopup?.Options.Kind ?? PlatformWindowKind.Popup;

    private void NTHookPopupOwner()
    {
        if (_ntPopup?.Owner is { } owner)
        {
            owner.VisibleChanged += NTOnPopupOwnerGone;
            owner.HandleDestroyed += NTOnPopupOwnerGone;
            owner.Disposed += NTOnPopupOwnerGone;
        }
    }

    private void NTUnhookPopupOwner()
    {
        if (_ntPopup?.Owner is { } owner)
        {
            owner.VisibleChanged -= NTOnPopupOwnerGone;
            owner.HandleDestroyed -= NTOnPopupOwnerGone;
            owner.Disposed -= NTOnPopupOwnerGone;
        }
    }

    private void NTOnPopupOwnerGone(object? sender, EventArgs e)
    {
        if (sender is Control owner && (owner.IsDisposed || !owner.IsHandleCreated || !owner.Visible) && NTIsPopupOpen)
        {
            NTOnPopupCloseRequested(NTPopupCloseReason.CloseCalled);
        }
    }

    private void NTOnPopupVisibleChanged(object? sender, EventArgs e)
    {
        if (!Visible)
        {
            NTPopupManager.Unregister(this);
        }
    }

    private void NTOnPopupDisposed(object? sender, EventArgs e)
    {
        NTPopupManager.Unregister(this);
        NTUnhookPopupOwner();
    }
}
