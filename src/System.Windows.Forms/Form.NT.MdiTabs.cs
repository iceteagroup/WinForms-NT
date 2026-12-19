// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

// WinForms-NT extension: tabbed MDI (Form.MdiDisplayMode). The MDI client of a container in the Tabs mode shows a tab
// strip (MdiTabStrip) and the active MDI child fills the rest of its area without caption or borders. See
// docs/ARCHITECTURE.md (Forms, Tabbed MDI).
public partial class Form
{
    private static readonly object s_mdiDisplayModeChangedEvent = new();

    private MdiDisplayMode? _ntMdiDisplayMode;
    private TabAlignment _ntMdiTabAlignment = TabAlignment.Top;
    private bool _ntShowMdiTabCloseButtons = true;
    private bool _ntInMdiTabLayout;

    /// <summary>
    ///  Gets or sets how this MDI container shows its MDI children: as overlapping windows (the Windows Forms
    ///  behavior) or as tabs. Unless set, this is <see cref="Application.DefaultMdiDisplayMode"/> (tabs on Android and
    ///  iOS phones, windows elsewhere). The mode can be changed at any time; it only has an effect on an MDI container
    ///  (<see cref="IsMdiContainer"/>). WinForms-NT extension.
    /// </summary>
    /// <remarks>
    ///  <para>
    ///   In the <see cref="MdiDisplayMode.Tabs"/> mode, each visible MDI child has a tab showing its
    ///   <see cref="Control.Text"/> and <see cref="Icon"/>; the active child fills the MDI client area below the tab
    ///   strip without its caption and borders. The tabs have a close button (<see cref="ShowMdiTabCloseButtons"/>),
    ///   close on a middle click, can be reordered by dragging and have a context menu (Close, Close Others, Close
    ///   All); a drop-down button lists every tab when they do not all fit. Ctrl+Tab and Ctrl+Shift+Tab go to the
    ///   next and previous tab, Ctrl+F4 closes the active child.
    ///  </para>
    ///  <para>
    ///   The MDI API is unchanged: <see cref="ActiveMdiChild"/>, <see cref="ActivateMdiChild(Form?)"/>,
    ///   <see cref="MdiChildActivate"/>, <see cref="MenuStrip.MdiWindowListItem"/> and the menu merging of the active
    ///   child work as in the Windows mode (the merged control box of a maximized child is not shown).
    ///   <see cref="WindowState"/> of the children is kept but not applied (setting
    ///   <see cref="FormWindowState.Minimized"/> is ignored); their bounds set by the application are kept for the
    ///   Windows mode. <see cref="LayoutMdi(MdiLayout)"/> does nothing in the Tabs mode.
    ///  </para>
    /// </remarks>
    [SRCategory(nameof(SR.CatWindowStyle))]
    [SRDescription(nameof(SR.FormMdiDisplayModeDescr))]
    public MdiDisplayMode MdiDisplayMode
    {
        get => _ntMdiDisplayMode ?? Application.DefaultMdiDisplayMode;
        set
        {
            SourceGenerated.EnumValidator.Validate(value);
            _ntMdiDisplayMode = value;
            _ctlClient?.NTSyncDisplayMode();
        }
    }

    private bool ShouldSerializeMdiDisplayMode() => _ntMdiDisplayMode.HasValue;

    /// <summary>Resets <see cref="MdiDisplayMode"/> to <see cref="Application.DefaultMdiDisplayMode"/>.</summary>
    private void ResetMdiDisplayMode()
    {
        _ntMdiDisplayMode = null;
        _ctlClient?.NTSyncDisplayMode();
    }

    /// <summary>
    ///  Gets or sets where the MDI tab strip is when <see cref="MdiDisplayMode"/> is <see cref="MdiDisplayMode.Tabs"/>:
    ///  <see cref="TabAlignment.Top"/> (the default) or <see cref="TabAlignment.Bottom"/> of the MDI client area.
    ///  WinForms-NT extension.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is <see cref="TabAlignment.Left"/> or <see cref="TabAlignment.Right"/>.</exception>
    [SRCategory(nameof(SR.CatWindowStyle))]
    [DefaultValue(TabAlignment.Top)]
    [SRDescription(nameof(SR.FormMdiTabAlignmentDescr))]
    public TabAlignment MdiTabAlignment
    {
        get => _ntMdiTabAlignment;
        set
        {
            if (value is not (TabAlignment.Top or TabAlignment.Bottom))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, null);
            }

            if (_ntMdiTabAlignment != value)
            {
                _ntMdiTabAlignment = value;
                _ctlClient?.NTSyncDisplayMode();
            }
        }
    }

    /// <summary>
    ///  Gets or sets whether the MDI tabs have a close button when <see cref="MdiDisplayMode"/> is
    ///  <see cref="MdiDisplayMode.Tabs"/>. The default is <see langword="true"/>. A middle click, the context menu of
    ///  the tabs and Ctrl+F4 close the children either way. WinForms-NT extension.
    /// </summary>
    [SRCategory(nameof(SR.CatWindowStyle))]
    [DefaultValue(true)]
    [SRDescription(nameof(SR.FormShowMdiTabCloseButtonsDescr))]
    public bool ShowMdiTabCloseButtons
    {
        get => _ntShowMdiTabCloseButtons;
        set
        {
            if (_ntShowMdiTabCloseButtons != value)
            {
                _ntShowMdiTabCloseButtons = value;
                _ctlClient?.NTSyncDisplayMode();
            }
        }
    }

    /// <summary>
    ///  Occurs when the MDI client of this MDI container switches between the <see cref="MdiDisplayMode.Windows"/>
    ///  and the <see cref="MdiDisplayMode.Tabs"/> modes. WinForms-NT extension.
    /// </summary>
    [SRCategory(nameof(SR.CatPropertyChanged))]
    [SRDescription(nameof(SR.FormOnMdiDisplayModeChangedDescr))]
    public event EventHandler? MdiDisplayModeChanged
    {
        add => Events.AddHandler(s_mdiDisplayModeChangedEvent, value);
        remove => Events.RemoveHandler(s_mdiDisplayModeChangedEvent, value);
    }

    /// <summary>Raises the <see cref="MdiDisplayModeChanged"/> event.</summary>
    /// <param name="e">The event data.</param>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnMdiDisplayModeChanged(EventArgs e)
        => ((EventHandler?)Events[s_mdiDisplayModeChangedEvent])?.Invoke(this, e);

    internal void NTRaiseMdiDisplayModeChanged() => OnMdiDisplayModeChanged(EventArgs.Empty);

    /// <summary>Whether this form is being closed (its children are being closed with it).</summary>
    internal bool NTIsClosing => IsClosing;

    /// <summary>Whether this form is an MDI child shown as a tab (its MDI client is in the Tabs mode).</summary>
    internal bool NTIsMdiTab => Properties.TryGetValue(s_propFormMdiParent, out Form? parent) && parent.MdiClient is { NTTabs: true };

    /// <summary>A tab that is not the active one is neither painted nor hit-tested (it is under the active tab).</summary>
    internal override bool NTIsObscured => NTIsMdiTab && MdiParentInternal!.ActiveMdiChildInternal != this;

    /// <summary>Places this tabbed MDI child over the content area of its MDI client (the MDI client's layout).</summary>
    internal void NTSetMdiTabBounds(Rectangle bounds)
    {
        if (Bounds == bounds)
        {
            return;
        }

        // RestoreBounds stays the bounds of the Windows mode.
        Rectangle restoreBounds = _restoreBounds;
        _ntInMdiTabLayout = true;
        try
        {
            SetBoundsCore(bounds.X, bounds.Y, bounds.Width, bounds.Height, BoundsSpecified.All);
        }
        finally
        {
            _ntInMdiTabLayout = false;
            _restoreBounds = restoreBounds;
        }
    }

    /// <summary>
    ///  Bounds set by the application while this child is a tab: they are kept as the normal bounds of the Windows
    ///  mode instead of being applied. Returns whether the call was taken.
    /// </summary>
    private bool NTDeferMdiTabBounds(int x, int y, int width, int height, BoundsSpecified specified)
    {
        if (_ntInMdiTabLayout || !NTIsMdiTab)
        {
            return false;
        }

        Rectangle normal = _ntRestoreBounds.IsEmpty ? Bounds : _ntRestoreBounds;
        if ((specified & BoundsSpecified.X) != 0)
        {
            normal.X = x;
        }

        if ((specified & BoundsSpecified.Y) != 0)
        {
            normal.Y = y;
        }

        if ((specified & BoundsSpecified.Width) != 0)
        {
            normal.Width = width;
        }

        if ((specified & BoundsSpecified.Height) != 0)
        {
            normal.Height = height;
        }

        _ntRestoreBounds = normal;
        return true;
    }

    /// <summary>The MDI client switches to the Tabs mode: remember the normal bounds of this child.</summary>
    internal void NTEnterMdiTab()
    {
        if (WindowState == FormWindowState.Minimized && IsHandleCreated && Visible)
        {
            // A minimized child has nothing to show in a tab: it is restored first.
            WindowState = FormWindowState.Normal;
        }
        else if (WindowState == FormWindowState.Minimized)
        {
            _formState[s_formStateWindowState] = (int)FormWindowState.Normal;
        }

        if (WindowState == FormWindowState.Normal)
        {
            _ntRestoreBounds = Bounds;
        }
    }

    /// <summary>The MDI client switched back to the Windows mode: the window state of this child is applied again.</summary>
    internal void NTLeaveMdiTab()
    {
        NTUpdateNonClient();
        if (WindowState == FormWindowState.Maximized && ParentInternal is { } client)
        {
            SetBoundsCore(0, 0, client.ClientSize.Width, client.ClientSize.Height, BoundsSpecified.All);
        }
        else if (!_ntRestoreBounds.IsEmpty)
        {
            SetBoundsCore(_ntRestoreBounds.X, _ntRestoreBounds.Y, _ntRestoreBounds.Width, _ntRestoreBounds.Height, BoundsSpecified.All);
        }
    }

    /// <summary>The text or the icon of this MDI child changed: its tab is repainted.</summary>
    private void NTNotifyMdiTabChanged()
    {
        if (Properties.TryGetValue(s_propFormMdiParent, out Form? parent))
        {
            parent.MdiClient?.NTOnTabChanged();
        }
    }

    /// <summary>Adds or removes the control box of the active child in the menu strip (maximized, Windows mode only).</summary>
    internal void NTUpdateMdiControlStrip()
    {
        Form? active = ActiveMdiChildInternal;
        UpdateMdiControlStrip(active is not null && active.IsMaximized && !active.NTIsMdiTab);
    }

    /// <summary>Activates an MDI child from its tab (or the overflow list) and moves the keyboard focus into it.</summary>
    internal void NTActivateMdiTab(Form child)
    {
        if (ActiveMdiChildInternal != child)
        {
            child.Activate();
        }

        if (!child.ContainsFocus)
        {
            if (child.ActiveControl is { CanFocus: true } active)
            {
                active.Focus();
            }
            else if (!child.SelectNextControl(null, forward: true, tabStopOnly: true, nested: true, wrap: false) && child.CanFocus)
            {
                child.Focus();
            }
        }
    }
}
