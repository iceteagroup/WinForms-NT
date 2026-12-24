// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;

namespace System.Windows.Forms;

// A top-level ToolStripDropDown is a popup (see docs/ARCHITECTURE.md, "Popups"): upstream it was a WS_POPUP window
// owned by the active window, and the ModalMenuFilter closed it on clicks outside and on activation changes.
public partial class ToolStripDropDown
{
    /// <summary>The corner radius of dropdown menus (theme metric "Menu.CornerRadius"; 0 = square).</summary>
    private static int NTMenuCornerRadius => NTTheme.GetMetric("Menu.CornerRadius", 0);

    /// <summary>A rounded dropdown needs see-through corners.</summary>
    /// <summary>The theme animation of a menu ("Menu.Open"); other drop-downs play "Dropdown.Open".</summary>
    internal override string? NTThemeShowAnimationName
        => this is ToolStripDropDownMenu ? Animation.NTThemeAnimations.MenuOpen : Animation.NTThemeAnimations.DropdownOpen;

    /// <summary>The close animation of a menu ("Menu.Close"); other drop-downs play "Dropdown.Close".</summary>
    internal override string? NTThemeCloseAnimationName
        => !TopLevel ? null : this is ToolStripDropDownMenu ? Animation.NTThemeAnimations.MenuClose : Animation.NTThemeAnimations.DropdownClose;

    internal override bool NTIsTransparentSurface => TopLevel && NTMenuCornerRadius > 0 || base.NTIsTransparentSurface;

    // While the drop-down is shown at a location: what it opens from. Its screen is the one the drop-down stays on.
    private Rectangle? _ntScreenAnchor;

    /// <summary>
    ///  A menu shown for a control stays on the screen of the control. When the control is on several screens, the
    ///  position in it decides.
    /// </summary>
    private void NTSetScreenAnchor(Control control, Point position)
    {
        Rectangle bounds = control.RectangleToScreen(control.ClientRectangle);
        _ntScreenAnchor = Screen.FromRectangle(bounds).Bounds.Contains(bounds)
            ? bounds
            : new Rectangle(control.PointToScreen(position), new Size(1, 1));
    }

    /// <summary>
    ///  The pixel of the drop-down next to the point it opens from: the right side of a button that ends at the right
    ///  side of the screen is a point of the next screen, a drop-down to its left is not.
    /// </summary>
    private static Rectangle NTGetStartPixel(Point start, ToolStripDropDownDirection direction)
    {
        bool left = direction is ToolStripDropDownDirection.AboveLeft or ToolStripDropDownDirection.BelowLeft or ToolStripDropDownDirection.Left;
        bool above = direction is ToolStripDropDownDirection.AboveLeft or ToolStripDropDownDirection.AboveRight;
        return new Rectangle(left ? start.X - 1 : start.X, above ? start.Y - 1 : start.Y, 1, 1);
    }

    private Point _ntAnchorPoint;
    private bool _ntAnchorFromDirection;
    private bool _ntHasAnchorPoint;

    /// <summary>
    ///  Remembers the point a context menu opens from: the start point of <see cref="CalculateDropDownLocation"/> (a
    ///  direction given to Show), else the location given to Show.
    /// </summary>
    private void NTSetAnchorPoint(Point point, bool fromDirection)
    {
        if (!fromDirection && _ntAnchorFromDirection)
        {
            // Show(point, direction): the start point was recorded by CalculateDropDownLocation.
            _ntAnchorFromDirection = false;
            return;
        }

        _ntAnchorPoint = point;
        _ntAnchorFromDirection = fromDirection;
        _ntHasAnchorPoint = true;
    }

    /// <summary>
    ///  Where the drop-down opens from (screen coordinates): the item that owns it (a menu item, a drop-down button),
    ///  else the point a context menu was shown at.
    /// </summary>
    internal override Rectangle? NTPopupAnchor
    {
        get
        {
            if (OwnerItem is { } item && item.Owner is { IsHandleCreated: true } owner)
            {
                return owner.RectangleToScreen(item.Bounds);
            }

            return _ntHasAnchorPoint ? new Rectangle(_ntAnchorPoint, Size.Empty) : base.NTPopupAnchor;
        }
    }

    /// <summary>Rounds the corners of the dropdown (theme metric "Menu.CornerRadius") and draws its border along them.</summary>
    internal override void NTPaintWindowOverlay(Graphics g, Rectangle dirty)
    {
        int radius = NTMenuCornerRadius;
        if (!TopLevel || radius <= 0 || Region is not null || NTOwnWindow is not { IsTransparent: true }
            || Width <= 2 * radius || Height <= 2 * radius)
        {
            return;
        }

        Rectangle bounds = new(Point.Empty, Size);
        using (GraphicsPath outline = NTThemePainter.CreateRoundedRectangle(bounds, radius))
        using (Region outside = new(bounds))
        {
            outside.Exclude(outline);
            CompositingMode compositing = g.CompositingMode;
            g.CompositingMode = CompositingMode.SourceCopy;
            using (SolidBrush clear = new(Color.FromArgb(0, 0, 0, 0)))
            {
                g.FillRegion(clear, outside);
            }

            g.CompositingMode = compositing;
        }

        Color border = Renderer is ToolStripProfessionalRenderer professional ? professional.NTMenuBorder : NTTheme.Get("Menu.Border");
        SmoothingMode smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath path = NTThemePainter.CreateRoundedRectangle(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), radius - 0.5f))
        using (Pen pen = new(border))
        {
            g.DrawPath(pen, path);
        }

        g.SmoothingMode = smoothing;
    }

    /// <summary>The control whose window owns the popup window (upstream: the active window).</summary>
    private Control? NTGetPopupOwnerControl()
    {
        // A submenu is owned by its parent dropdown, so that it is a child popup of it.
        if (OwnerToolStrip is { IsDisposed: false, IsHandleCreated: true } owner)
        {
            return owner;
        }

        if (SourceControlInternal is { IsDisposed: false, IsHandleCreated: true } source)
        {
            return source;
        }

        return ToolStripManager.ModalMenuFilter.ActiveWindow ?? NTWindowManager.ActiveWindow?.Root;
    }

    /// <summary>Registers the dropdown as a popup (called while opening, before the window is shown).</summary>
    private void NTShowAsPopup()
    {
        Control? owner = NTGetPopupOwnerControl();

        // The theme of the tool strip of the item that opened it, or of the control of a context menu.
        NTThemeSource = OwnerItem?.Owner ?? (this as ContextMenuStrip)?.SourceControl;

        // Clicks on the item that toggles this dropdown are handled by the item (as the ModalMenuFilter did).
        Rectangle excluded = Rectangle.Empty;
        if (OwnerDropDownItem is { } ownerItem && OwnerToolStrip is { IsHandleCreated: true } ownerToolStrip)
        {
            excluded = ownerToolStrip.RectangleToScreen(ownerItem.DropDownButtonArea);
        }

        NTShowPopup(owner, Bounds, new NTPopupOptions
        {
            AutoClose = AutoClose,
            TakesKeyboard = AutoClose,
            ExcludedScreenArea = excluded,
        });
    }

    private void NTAfterPopupShown()
    {
        // The popup was registered before its platform window existed: register it again so that it receives
        // the keyboard (NTWindowManager.KeyboardPopup).
        if (Visible && TopLevel && NTIsPopupOpen)
        {
            NTPopupManager.Register(this);
        }
    }

    /// <summary>The popup manager asks the dropdown to close (click outside, application deactivated, Escape).</summary>
    /// <summary>The platform window is created when the dropdown is shown: it gets the <see cref="Opacity"/>.</summary>
    private protected override void NTShowTopLevelWindow(NTTopLevelWindow window)
    {
        window.Window.Opacity = Opacity;
        base.NTShowTopLevelWindow(window);
    }

    internal override void NTOnPopupCloseRequested(NTPopupCloseReason reason)
    {
        if (!Visible || IsDisposed)
        {
            return;
        }

        ToolStripManager.ModalMenuFilter.CloseActiveDropDown(this, (ToolStripDropDownCloseReason)reason);
    }
}
