// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
// Portions derived from Windows Forms (Licensed to the .NET Foundation under the MIT license).

using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

// The parts of Form that Windows Forms implemented with the native top-level window: showing, closing, modal
// dialogs, activation, window state, the caption and border (drawn by NTFormChrome).
public partial class Form
{
    /// <summary>
    ///  Recreates the handle (ShowInTaskbar, RightToLeft... changed): the form stays in <see cref="Application.OpenForms"/>,
    ///  although its handle is destroyed and created again (OnHandleDestroyed checks <c>_inRecreateHandle</c>).
    /// </summary>
    internal override void RecreateHandleCore()
    {
        _inRecreateHandle = true;
        try
        {
            base.RecreateHandleCore();
        }
        finally
        {
            _inRecreateHandle = false;
        }
    }

    private NTFormChrome.Part _chromeHot;
    private NTFormChrome.Part _chromePressed;
    private Rectangle _ntRestoreBounds;
    private static readonly List<Form> s_modalStack = [];

    // ---------------------------------------------------------------------------------------------------------
    // Platform window
    // ---------------------------------------------------------------------------------------------------------

    private protected override PlatformWindowOptions NTGetWindowOptions() => new()
    {
        Kind = OwnerInternal is not null || Modal ? PlatformWindowKind.Owned : PlatformWindowKind.Normal,
        Bounds = Bounds,
        Title = Text,
        Owner = OwnerInternal?.NTOwnWindow?.Window,
        TopMost = TopMost,
        ShowInTaskbar = ShowInTaskbar,
        Resizable = NTFrameStyle is FormBorderStyle.Sizable or FormBorderStyle.SizableToolWindow,
        MinimumSize = MinimumSize,
        MaximumSize = MaximumSize,
        Transparent = NTFrameStyle != FormBorderStyle.None || Opacity < 1.0 || TransparencyKey != Color.Empty || _ntWindowChrome is { HasExplicitRadius: true } && !NTIsSurface,
    };

    internal override bool NTCanActivate => true;

    internal override bool NTIsTransparentSurface => NTFrameStyle != FormBorderStyle.None || _ntWindowChrome is { HasExplicitRadius: true } && !NTIsSurface || base.NTIsTransparentSurface;

    internal override void NTPaintWindowOverlay(Graphics g, Rectangle dirty) => NTFormChrome.PaintOverlay(this, g, _chromeHot, _chromePressed);

    // A tabbed MDI child has no caption and no borders (Form.NT.MdiTabs.cs).
    internal override Padding NTBorderPadding => _ntChromePadding = NTIsMdiTab ? Padding.Empty : NTFormChrome.GetPadding(this);

    /// <summary>The caption and border padding last used (the metrics of the theme before a theme change).</summary>
    private Padding _ntChromePadding;

    /// <summary>
    ///  The theme changed its non-client metrics (caption height, borders: see <see cref="NTFormChrome"/>): the form keeps
    ///  its <see cref="Form.ClientSize"/> and its <see cref="Control.Size"/> follows, as when FormBorderStyle changes, so
    ///  that the layout of its content does not change. Maximized forms keep the bounds of their platform window.
    /// </summary>
    internal override void NTOnMetricsChanged()
    {
        base.NTOnMetricsChanged();
        Padding before = _ntChromePadding;
        Padding after = NTBorderPadding;
        if (before == after || before == Padding.Empty && NTFrameStyle != FormBorderStyle.None && !NTIsMdiTab
            || WindowState != FormWindowState.Normal || !IsHandleCreated)
        {
            return;
        }

        Size size = new(Width + after.Horizontal - before.Horizontal, Height + after.Vertical - before.Vertical);
        SetBoundsCore(Left, Top, size.Width, size.Height, BoundsSpecified.Size);
    }

    internal override void NTPaintBorder(Graphics g)
    {
        if (!NTIsMdiTab)
        {
            NTFormChrome.Paint(this, g, _chromeHot, _chromePressed);
        }
    }

    internal override PlatformHitTest NTHitTestWindow(Point location) => NTIsMdiTab ? PlatformHitTest.Client : NTFormChrome.HitTest(this, location);

    private protected override void NTShowTopLevelWindow(NTTopLevelWindow window)
    {
        window.Window.Title = Text;
        if (Icon is { } icon && ShowIcon)
        {
            window.Window.SetIcon(icon.ToBitmap());
        }

        window.Window.TopMost = TopMost;
        window.Window.Opacity = Opacity;

        // The show animation of the theme ("Form.Show") or of an Animator: its first frame before the window shows.
        Animation.NTThemeAnimations.BeforeShow(this);
        window.InvalidateAll();
        window.Paint();
        window.Window.Show(activate: !ShowWithoutActivation);
        if (!NTIsSurface && (WindowState != FormWindowState.Normal || window.Window.WindowState == FormWindowState.Minimized))
        {
            // Also a form restored by code while it was hidden: its window is still minimized.
            window.Window.WindowState = WindowState;
        }
    }

    internal override void NTOnPlatformBoundsChanged(Rectangle bounds)
    {
        if (NTIsSurface)
        {
            // The surface (the page) changed its size.
            _ntFittingSurface = true;
            try
            {
                SetBoundsCore(bounds.X, bounds.Y, bounds.Width, bounds.Height, BoundsSpecified.All);
            }
            finally
            {
                _ntFittingSurface = false;
            }

            return;
        }

        if (WindowState == FormWindowState.Normal)
        {
            _ntRestoreBounds = bounds;
        }

        NTOnPlatformResized(bounds.Size);
        _ntApplyingPlatformBounds = true;
        try
        {
            NTSetBoundsOfWindowState(bounds);
        }
        finally
        {
            _ntApplyingPlatformBounds = false;
        }
    }

    /// <summary>
    ///  Sets the bounds the form has in its window state. Those of a maximized or minimized form are not the bounds it
    ///  is restored to: <see cref="RestoreBounds"/> keeps the ones the form had before.
    /// </summary>
    internal void NTSetBoundsOfWindowState(Rectangle bounds)
    {
        Rectangle restoreBounds = RestoreBounds;
        SetBoundsCore(bounds.X, bounds.Y, bounds.Width, bounds.Height, BoundsSpecified.All);
        if (WindowState != FormWindowState.Normal)
        {
            _restoreBounds = restoreBounds;
        }
    }

    internal override void NTOnPlatformWindowStateChanged(FormWindowState state)
    {
        if (NTIsSurface || (FormWindowState)_formState[s_formStateWindowState] == state)
        {
            return;
        }

        FormWindowState old = WindowState;
        _formState[s_formStateWindowState] = (int)state;
        if (state == FormWindowState.Minimized)
        {
            SuspendLayoutForMinimize();
        }
        else if (old == FormWindowState.Minimized)
        {
            ResumeLayoutFromMinimize();
        }

        NTUpdateNonClient();
        PerformLayout();
        OnResize(EventArgs.Empty);
    }

    internal override bool NTOnCloseRequested() => NTCloseByUser();

    /// <summary>WM_CLOSE from the user (the close button, Alt+F4, the system menu): FormClosing sees UserClosing.</summary>
    internal bool NTCloseByUser()
    {
        if (NTIsSurface)
        {
            // The surface form (the page of the browser backend) is closed by code only.
            return false;
        }

        CloseReason = CloseReason.UserClosing;
        return NTClose();
    }

    internal override void NTOnActivated(bool active)
    {
        Active = active;
        NTInvalidateNonClient();
    }

    internal override void NTOnFocusEnteredWindow()
    {
        if (ActiveControl is { CanFocus: true } active)
        {
            active.Focus();
        }
        else if (!SelectNextControl(null, forward: true, tabStopOnly: true, nested: true, wrap: false))
        {
            NTWindowManager.SetFocus(this);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Caption buttons (non-client mouse)
    // ---------------------------------------------------------------------------------------------------------

    internal override void NTOnNonClientMouseMove(Point windowLocation)
    {
        if (NTIsChildDragging)
        {
            NTContinueChildDrag(windowLocation);
            return;
        }

        NTFormChrome.Part part = NTFormChrome.HitTestPart(this, windowLocation);
        NTFormChrome.Part hot = part is NTFormChrome.Part.Caption or NTFormChrome.Part.Icon ? NTFormChrome.Part.None : part;
        if (hot != _chromeHot)
        {
            _chromeHot = hot;
            NTInvalidateCaptionButtons();
        }

        base.NTOnNonClientMouseMove(windowLocation);
    }

    internal override void NTOnNonClientMouseDown(Point windowLocation, MouseButtons button, int clicks)
    {
        NTFormChrome.Part part = NTFormChrome.HitTestPart(this, windowLocation);
        switch (part)
        {
            case NTFormChrome.Part.Close:
            case NTFormChrome.Part.Maximize:
            case NTFormChrome.Part.Minimize:
            case NTFormChrome.Part.Help:
                if (button == MouseButtons.Left)
                {
                    _chromePressed = part;
                    Capture = true;
                    NTInvalidateCaptionButtons();
                }

                return;
            case NTFormChrome.Part.Caption when button == MouseButtons.Right:
                // DefWindowProc (WM_NCRBUTTONUP on the caption): the system menu at the mouse.
                NTSystemMenu.Show(this, NTSystemMenu.WindowToScreen(this, windowLocation));
                return;
            case NTFormChrome.Part.Caption when button == MouseButtons.Left && clicks == 2 && NTFormChrome.IsMinimizedMdiChild(this):
                // DefMDIChildProc: a double click on the caption of a minimized child restores it.
                WindowState = FormWindowState.Normal;
                return;
            case NTFormChrome.Part.Caption:
                if (NTBeginChildDrag(windowLocation, button, clicks))
                {
                    // A child form (MDI child) is moved in process: it has no native window to drag.
                    return;
                }

                if (button == MouseButtons.Left && clicks == 2 && MaximizeBox && ControlBox
                    && FormBorderStyle is FormBorderStyle.Sizable or FormBorderStyle.SizableToolWindow)
                {
                    WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
                }

                return;
            case NTFormChrome.Part.Icon:
                if (clicks == 2 && ControlBox)
                {
                    // A double click on the icon runs the default item of the system menu (Close).
                    NTSystemMenu.OpenMenu?.Close(ToolStripDropDownCloseReason.CloseCalled);
                    NTSystemMenu.Execute(this, NTSystemMenu.SC_CLOSE);
                }
                else if (button is MouseButtons.Left or MouseButtons.Right)
                {
                    NTSystemMenu.Show(this);
                }

                return;
            case NTFormChrome.Part.None when NTBeginChildDrag(windowLocation, button, clicks):
                // The border of a child form (MDI child): resized in process.
                return;
        }

        base.NTOnNonClientMouseDown(windowLocation, button, clicks);
    }

    internal override void NTOnNonClientMouseUp(Point windowLocation, MouseButtons button)
    {
        if (NTIsChildDragging)
        {
            NTEndChildDrag();
            return;
        }

        NTFormChrome.Part pressed = _chromePressed;
        if (pressed == NTFormChrome.Part.None)
        {
            base.NTOnNonClientMouseUp(windowLocation, button);
            return;
        }

        _chromePressed = NTFormChrome.Part.None;
        Capture = false;
        NTInvalidateCaptionButtons();
        if (NTFormChrome.HitTestPart(this, windowLocation) != pressed)
        {
            return;
        }

        switch (pressed)
        {
            case NTFormChrome.Part.Close:
                CloseReason = CloseReason.UserClosing;
                NTClose();
                break;
            case NTFormChrome.Part.Maximize when MaximizeBox:
                WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
                break;
            case NTFormChrome.Part.Minimize when MinimizeBox:
                // The minimize button of a minimized MDI child is its restore button.
                WindowState = NTFormChrome.IsMinimizedMdiChild(this) ? FormWindowState.Normal : FormWindowState.Minimized;
                break;
            case NTFormChrome.Part.Help:
                CancelEventArgs e = new();
                OnHelpButtonClicked(e);
                break;
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (_chromeHot != NTFormChrome.Part.None)
        {
            _chromeHot = NTFormChrome.Part.None;
            NTInvalidateCaptionButtons();
        }

        base.OnMouseLeave(e);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Properties backed by the platform window
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Gets the currently active form for this application.</summary>
    public static Form? ActiveForm => NTWindowManager.ActiveWindow?.Root as Form;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.FormActiveMDIChildDescr))]
    public Form? ActiveMdiChild => ActiveMdiChildInternal is { Visible: true } child ? child : null;

    internal bool IsMdiChildFocusable
    {
        get => Properties.GetValueOrDefault<bool>(s_propMdiChildFocusable);
        set => Properties.AddOrRemoveValue(s_propMdiChildFocusable, value);
    }

    [SRCategory(nameof(SR.CatWindowStyle))]
    [TypeConverter(typeof(OpacityConverter))]
    [SRDescription(nameof(SR.FormOpacityDescr))]
    [DefaultValue(1.0)]
    public double Opacity
    {
        get => Properties.GetValueOrDefault(s_propOpacity, 1.0d);
        set
        {
            value = Math.Clamp(value, 0.0d, 1.0d);
            Properties.AddOrRemoveValue(s_propOpacity, value, defaultValue: 1.0d);

            // As Windows Forms: a translucent form is a layered window (AllowTransparency).
            if (OpacityAsByte < 255)
            {
                AllowTransparency = true;
                _formState[s_formStateLayered] = 1;
            }
            else
            {
                _formState[s_formStateLayered] = (TransparencyKey != Color.Empty) ? 1 : 0;
            }

            UpdateLayered();
        }
    }

    [SRCategory(nameof(SR.CatWindowStyle))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.FormTopMostDescr))]
    public bool TopMost
    {
        get => _formState[s_formStateTopMost] != 0;
        set
        {
            _formState[s_formStateTopMost] = value ? 1 : 0;
            if (NTOwnWindow is { } window)
            {
                window.Window.TopMost = value;
            }
        }
    }

    [SRCategory(nameof(SR.CatLayout))]
    [DefaultValue(FormWindowState.Normal)]
    [SRDescription(nameof(SR.FormWindowStateDescr))]
    public FormWindowState WindowState
    {
        get => NTIsSurface ? FormWindowState.Maximized : (FormWindowState)_formState[s_formStateWindowState];
        set
        {
            SourceGenerated.EnumValidator.Validate(value);
            if (NTIsSurface)
            {
                // The surface form (Form.NT.Surface.cs) always covers the surface: it reports Maximized and stays so.
                return;
            }

            FormWindowState old = WindowState;
            if (old == value)
            {
                return;
            }

            if (NTIsMdiTab)
            {
                // A tab is neither minimized nor maximized: the state is kept for the Windows mode (Minimized is ignored).
                if (value != FormWindowState.Minimized)
                {
                    _formState[s_formStateWindowState] = (int)value;
                }

                return;
            }

            if (old == FormWindowState.Normal)
            {
                _ntRestoreBounds = Bounds;
            }

            _formState[s_formStateWindowState] = (int)value;
            if (!IsHandleCreated || !Visible)
            {
                return;
            }

            if (IsMdiChild)
            {
                NTApplyMdiChildWindowState(old, value);
            }
            else if (NTOwnWindow is { } window)
            {
                // The platform reports the new bounds; maximized forms keep their invisible margins off screen.
                window.Window.WindowState = value;
                if (value == FormWindowState.Maximized && window.Window is Platform.Headless.HeadlessWindow)
                {
                    Rectangle area = Screen.FromControl(this).WorkingArea;
                    NTSetBoundsOfWindowState(new Rectangle(area.X - 8, area.Y - 8, area.Width + 16, area.Height + 16));
                }
                else if (value == FormWindowState.Normal && window.Window is Platform.Headless.HeadlessWindow && !_ntRestoreBounds.IsEmpty)
                {
                    SetBoundsCore(_ntRestoreBounds.X, _ntRestoreBounds.Y, _ntRestoreBounds.Width, _ntRestoreBounds.Height, BoundsSpecified.All);
                }
            }

            if (value == FormWindowState.Minimized)
            {
                SuspendLayoutForMinimize();
            }
            else if (old == FormWindowState.Minimized)
            {
                ResumeLayoutFromMinimize();
            }

            NTUpdateNonClient();
            PerformLayout();
            OnResize(EventArgs.Empty);
        }
    }

    private void NTApplyMdiChildWindowState(FormWindowState old, FormWindowState value)
    {
        Control? client = ParentInternal;
        if (client is null)
        {
            return;
        }

        switch (value)
        {
            case FormWindowState.Maximized:
                NTSetBoundsOfWindowState(NTMaximizedMdiChildBounds(client.ClientSize));
                break;
            case FormWindowState.Minimized:
                // A caption bar in the first free slot at the bottom of the client (MdiClient.NTArrangeMinimized).
                NTMinimizedMoved = false;
                NTMinimizedSlot = int.MaxValue;
                Size size = NTFormChrome.GetMinimizedMdiChildSize(this);
                NTSetBoundsOfWindowState(new Rectangle(0, client.ClientSize.Height - size.Height, size.Width, size.Height));
                (client as MdiClient)?.NTArrangeMinimized(all: false);
                break;
            default:
                NTMinimizedMoved = false;
                if (!_ntRestoreBounds.IsEmpty)
                {
                    SetBoundsCore(_ntRestoreBounds.X, _ntRestoreBounds.Y, _ntRestoreBounds.Width, _ntRestoreBounds.Height, BoundsSpecified.All);
                }

                break;
        }

        if (old == FormWindowState.Minimized)
        {
            // The other minimized children close the gap.
            (client as MdiClient)?.NTArrangeMinimized(all: false);
        }
        // Upstream WM_SIZE: the maximized active MDI child merges its control box into the parent's menu strip.
        if (MdiControlStrip is null && MdiParentInternal is { } mdiParent && mdiParent.ActiveMdiChildInternal == this)
        {
            mdiParent.UpdateMdiControlStrip(value == FormWindowState.Maximized);
        }
    }

    internal override string WindowText
    {
        get => base.WindowText;
        set
        {
            base.WindowText = value;
            _formState[s_formStateIsTextEmpty] = string.IsNullOrEmpty(value) ? 1 : 0;
            if (NTOwnWindow is { } window)
            {
                window.Window.Title = value;
            }

            NTInvalidateNonClient();
            NTNotifyMdiTabChanged();
        }
    }

    /// <summary>Updates the window icon (the platform icon and the caption icon).</summary>
    private void UpdateWindowIcon(bool redrawFrame)
    {
        if (NTOwnWindow is { } window)
        {
            window.Window.SetIcon(ShowIcon && Icon is { } icon ? icon.ToBitmap() : null);
        }

        if (redrawFrame)
        {
            NTInvalidateNonClient();
        }

        NTNotifyMdiTabChanged();
    }

    /// <summary>Menus are part of the client area: nothing to do.</summary>
    private void UpdateMenuHandles(bool recreateMenu = false)
    {
    }

    private void InvalidateMergedMenu()
    {
    }

    private void SuspendUpdateMenuHandles()
    {
    }

    private void ResumeUpdateMenuHandles()
    {
    }

    /// <summary>The window styles changed (border style, control box...): the non-client area changes.</summary>
    private void UpdateFormStylesNT()
    {
        NTUpdateNonClient();
        NTInvalidateNonClient();
    }

    private void UpdateLayered()
    {
        if (NTOwnWindow is { } window)
        {
            window.Window.Opacity = Opacity;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Creation, showing, activation
    // ---------------------------------------------------------------------------------------------------------

    protected override void CreateHandle()
    {
        if (IsMdiChild && MdiParentInternal.MdiClient is { IsHandleCreated: false } mdiClient)
        {
            mdiClient.CreateControl();
        }

        if (NTIsSurface && !IsHandleCreated)
        {
            // The surface form: the bounds of the surface (the screen of the platform) before the window exists, so
            // that the handle is created, and Load and the first layout run, at the size the window will have.
            Rectangle surface = Screen.PrimaryScreen?.Bounds ?? Bounds;
            _ntFittingSurface = true;
            try
            {
                SetBoundsCore(surface.X, surface.Y, surface.Width, surface.Height, BoundsSpecified.All);
            }
            finally
            {
                _ntFittingSurface = false;
            }

            NTUpdateNonClient();
        }
        else if (TopLevel && !IsHandleCreated)
        {
            NTApplyStartPosition();
        }

        base.CreateHandle();
        if (NTIsSurface && NTOwnWindow is { } surfaceWindow)
        {
            // The window of the main form is the platform's surface (a web page): the form takes its bounds.
            surfaceWindow.Window.IsApplicationSurface = true;
            NTFitSurface(surfaceWindow);
            NTUpdateNonClient();
        }

        UpdateWindowIcon(false);
        if ((FormStartPosition)_formState[s_formStateStartPos] != FormStartPosition.WindowsDefaultBounds)
        {
            ApplyClientSize();
        }

        if (_formState[s_formStateShowWindowOnCreate] == 1)
        {
            Visible = true;
        }
    }

    /// <summary>Places the form according to <see cref="StartPosition"/> (what CreateWindowEx did with CW_USEDEFAULT).</summary>
    private void NTApplyStartPosition()
    {
        if (!TopLevel || IsMdiChild)
        {
            return;
        }

        Screen screen = OwnerInternal is not null ? Screen.FromControl(OwnerInternal) : Screen.FromPoint(MousePosition);
        Rectangle area = screen.WorkingArea;
        switch ((FormStartPosition)_formState[s_formStateStartPos])
        {
            case FormStartPosition.CenterParent:
                Form? owner = OwnerInternal ?? (Modal ? ActiveForm : null);
                if (owner is not null && owner != this && owner.IsHandleCreated)
                {
                    Rectangle ownerBounds = owner.Bounds;
                    Location = new Point(ownerBounds.X + (ownerBounds.Width - Width) / 2, ownerBounds.Y + (ownerBounds.Height - Height) / 2);
                    break;
                }

                goto case FormStartPosition.CenterScreen;
            case FormStartPosition.CenterScreen:
                Location = new Point(Math.Max(area.X, area.X + (area.Width - Width) / 2), Math.Max(area.Y, area.Y + (area.Height - Height) / 2));
                break;
            case FormStartPosition.WindowsDefaultLocation:
            case FormStartPosition.WindowsDefaultBounds:
                // Cascade new windows from the top-left of the working area, as Windows does.
                int offset = 26 * (Application.OpenForms.Count % 8);
                if ((FormStartPosition)_formState[s_formStateStartPos] == FormStartPosition.WindowsDefaultBounds)
                {
                    Size = new Size(area.Width * 3 / 4, area.Height * 3 / 4);
                }

                Location = new Point(area.X + offset, area.Y + offset);
                break;
        }
    }

    protected void CenterToParent()
    {
        if (!TopLevel)
        {
            return;
        }

        Form? owner = OwnerInternal ?? ActiveForm;
        if (owner is null || owner == this)
        {
            CenterToScreen();
            return;
        }

        Rectangle ownerBounds = owner.Bounds;
        Rectangle area = Screen.FromControl(owner).WorkingArea;
        Point p = new(ownerBounds.X + (ownerBounds.Width - Width) / 2, ownerBounds.Y + (ownerBounds.Height - Height) / 2);
        p.X = Math.Max(area.X, Math.Min(p.X, area.Right - Width));
        p.Y = Math.Max(area.Y, Math.Min(p.Y, area.Bottom - Height));
        Location = p;
    }

    protected void CenterToScreen()
    {
        Screen desktop = OwnerInternal is not null ? Screen.FromControl(OwnerInternal) : Screen.FromPoint(MousePosition);
        Rectangle screenRect = desktop.WorkingArea;
        Location = new Point(
            Math.Max(screenRect.X, screenRect.X + (screenRect.Width - Width) / 2),
            Math.Max(screenRect.Y, screenRect.Y + (screenRect.Height - Height) / 2));
    }

    protected override void SetVisibleCore(bool value)
    {
        if (NTIsSurface && !Disposing && !IsDisposed)
        {
            // The surface form (Form.NT.Surface.cs) is not hidden: Hide() and Visible = false are ignored while it is
            // the main form, and apply once it no longer is (a login form hidden before the main form takes over).
            _ntSurfaceHideRequested = !value;
            if (!value)
            {
                return;
            }
        }

        if (value == Visible && _dialogResult == DialogResult.OK)
        {
            return;
        }

        if (value == Visible && (!value || CalledMakeVisible))
        {
            base.SetVisibleCore(value);
            return;
        }

        if (value)
        {
            CalledMakeVisible = true;
            if (CalledCreateControl)
            {
                if (CalledOnLoad)
                {
                    if (!Application.OpenForms.Contains(this))
                    {
                        Application.OpenForms.Add(this);
                    }
                }
                else
                {
                    CalledOnLoad = true;
                    OnLoad(EventArgs.Empty);
                    if (_dialogResult != DialogResult.None)
                    {
                        value = false;
                    }
                }
            }
        }

        if (value)
        {
            // Where the platform keeps windows on the screen (a page in a browser): centered and fitted (Form.NT.KeepOnScreen.cs).
            NTPlaceOnScreen();
        }

        base.SetVisibleCore(value);

        if (value && (WindowState == FormWindowState.Maximized || TopMost || IsMdiChild))
        {
            if (ActiveControl is null)
            {
                SelectNextControl(null, true, true, true, false);
            }

            FocusActiveControlInternal();
        }

        if (value && IsMdiChild)
        {
            MdiParentInternal.ActivateMdiChild(this);

            // The container is not visible yet (documents opened before Application.Run): ActiveMdiChild is still
            // null for the handlers of MdiChildActivate, since the child is not visible either. On Windows the MDI
            // client activates the child when the windows are created, with the container shown: the event is
            // raised again then.
            if (!MdiParentInternal.Visible)
            {
                MdiParentInternal._ntMdiChildActivatedWhileHidden = true;
            }
        }

        if (value && _ntMdiChildActivatedWhileHidden && Visible)
        {
            _ntMdiChildActivatedWhileHidden = false;
            if (ActiveMdiChildInternal is { IsDisposed: false })
            {
                OnMdiChildActivate(EventArgs.Empty);
            }
        }
    }

    private bool _ntMdiChildActivatedWhileHidden;

    /// <summary>
    ///  An MDI child was hidden or closed: the MDI client activated the next child (WM_MDIACTIVATE), or none, which
    ///  raises MdiChildActivate and reverts the menu merge.
    /// </summary>
    internal void NTOnMdiChildGone(Form child)
    {
        if (ActiveMdiChildInternal != child)
        {
            return;
        }

        Form? next = null;
        if (MdiClient is { NTTabs: true } client)
        {
            // Tabs: the neighbor tab.
            next = client.NTNeighborTab(child);
        }
        else
        {
            foreach (Form candidate in MdiChildren)
            {
                if (candidate != child && candidate.Visible && !candidate.IsDisposed)
                {
                    next = candidate;
                }
            }
        }

        if (next is not null)
        {
            ActivateMdiChild(next);
        }
        else
        {
            DeactivateMdiChild();
        }
    }

    public void Activate()
    {
        if (!Visible || !IsHandleCreated)
        {
            return;
        }

        if (IsMdiChild)
        {
            MdiParentInternal.ActivateMdiChild(this);
            BringToFront();
        }
        else
        {
            NTOwnWindow?.Window.Activate();
        }
    }

    private protected override bool FocusInternal()
    {
        if (IsMdiChild)
        {
            MdiParentInternal.ActivateMdiChild(this);
            return Focused;
        }

        return base.FocusInternal();
    }

    public void Show(IWin32Window? owner)
    {
        if (owner == this)
        {
            throw new InvalidOperationException(string.Format(SR.OwnsSelfOrOwner, nameof(Show)));
        }

        if (Visible)
        {
            throw new InvalidOperationException(string.Format(SR.ShowDialogOnVisible, nameof(Show)));
        }

        if (!Enabled)
        {
            throw new InvalidOperationException(string.Format(SR.ShowDialogOnDisabled, nameof(Show)));
        }

        if (!TopLevel)
        {
            throw new InvalidOperationException(string.Format(SR.ShowDialogOnNonTopLevel, nameof(Show)));
        }

        if (owner is Control ownerControl)
        {
            // The window follows the theme of the control it is shown for (Application.SetTheme(Control, ...)).
            NTThemeSource ??= ownerControl;
            owner = ownerControl.TopLevelControlInternal;
        }

        Properties.AddOrRemoveValue(s_propDialogOwner, owner);
        if (owner is Form ownerForm && owner != OwnerInternal)
        {
            Owner = ownerForm;
        }

        Visible = true;
    }

    public DialogResult ShowDialog() => ShowDialog(owner: null);

    public DialogResult ShowDialog(IWin32Window? owner)
    {
        NTValidateShowDialog(owner);
        Application.ThrowIfCannotBlock("Form.ShowDialog", "await form.ShowDialogAsync()");
        NTModalSession session = NTBeginModal(owner);
        try
        {
            if (session.Shown)
            {
                Application.RunModalLoop(NTModalDone);
            }
        }
        finally
        {
            NTEndModal(session);
        }

        return DialogResult;
    }

    /// <summary>What <see cref="NTBeginModal"/> changed, for <see cref="NTEndModal"/>.</summary>
    private sealed class NTModalSession
    {
        public IWin32Window? Owner;
        public Form? OldOwner;
        public NTTopLevelWindow? ActiveWindow;
        public readonly List<NTTopLevelWindow> Blocked = [];
        public bool Pushed;
        public bool Shown;
        public bool Ended;
    }

    private void NTValidateShowDialog(IWin32Window? owner)
    {
        if (owner == this)
        {
            throw new ArgumentException(string.Format(SR.OwnsSelfOrOwner, nameof(ShowDialog)), nameof(owner));
        }

        if (Visible)
        {
            throw new InvalidOperationException(string.Format(SR.ShowDialogOnVisible, nameof(ShowDialog)));
        }

        if (!Enabled)
        {
            throw new InvalidOperationException(string.Format(SR.ShowDialogOnDisabled, nameof(ShowDialog)));
        }

        if (!TopLevel)
        {
            throw new InvalidOperationException(string.Format(SR.ShowDialogOnNonTopLevel, nameof(ShowDialog)));
        }

        if (Modal)
        {
            throw new InvalidOperationException(string.Format(SR.ShowDialogOnModal, nameof(ShowDialog)));
        }
    }

    /// <summary>
    ///  The start of a modal dialog, shared by <see cref="ShowDialog(IWin32Window?)"/> (which then runs a nested loop)
    ///  and <see cref="ShowDialogAsync(IWin32Window)"/> (which waits without one): the form becomes modal, owned by
    ///  <paramref name="owner"/> or the active form, the other windows of the application are disabled and the form is
    ///  shown. <see cref="NTModalSession.Shown"/> is <see langword="false"/> when a handler already set the
    ///  DialogResult while the form was created. When it throws, everything is undone.
    /// </summary>
    private NTModalSession NTBeginModal(IWin32Window? owner)
    {
        NTValidateShowDialog(owner);
        if (owner is Control ownerControl)
        {
            NTThemeSource ??= ownerControl;
            owner = ownerControl.TopLevelControlInternal;
        }

        owner ??= ActiveForm;

        CalledOnLoad = false;
        CalledMakeVisible = false;
        CloseReason = CloseReason.None;
        NTWindowManager.SetCapture(null);

        NTModalSession session = new()
        {
            Owner = owner,
            ActiveWindow = NTWindowManager.ActiveWindow,
            OldOwner = OwnerInternal,
        };
        try
        {
            SetState(States.Modal, true);
            _dialogResult = DialogResult.None;
            if (owner is not null)
            {
                Properties.AddOrRemoveValue(s_propDialogOwner, owner);
                if (owner is Form form && owner != session.OldOwner)
                {
                    Owner = form;
                }
            }

            CreateControl();

            // Disable the other windows of the application (EnableWindow(false) of the modal loop).
            foreach (NTTopLevelWindow window in NTWindowManager.Windows)
            {
                if (window.Root != this && !window.ModalBlocked)
                {
                    window.ModalBlocked = true;
                    session.Blocked.Add(window);
                }
            }

            s_modalStack.Add(this);
            session.Pushed = true;
            if (_dialogResult == DialogResult.None)
            {
                session.Shown = true;
                Visible = true;
            }
        }
        catch
        {
            NTEndModal(session);
            throw;
        }

        return session;
    }

    /// <summary>The condition that ends a modal dialog: closed (FormClosing and FormClosed raised), hidden or disposed.</summary>
    private bool NTModalDone() => IsDisposed || !Visible || CheckCloseDialog(false);

    /// <summary>
    ///  The end of a modal dialog: the other windows are enabled again, the form is hidden (not disposed), the window
    ///  that was active (or the owner) is activated, and the form is no longer modal.
    /// </summary>
    private void NTEndModal(NTModalSession session)
    {
        if (session.Ended)
        {
            return;
        }

        session.Ended = true;
        try
        {
            if (session.Pushed)
            {
                s_modalStack.Remove(this);
                foreach (NTTopLevelWindow window in session.Blocked)
                {
                    window.ModalBlocked = false;
                }

                if (!IsDisposed)
                {
                    SetVisibleCore(false);
                }

                if (session.ActiveWindow is { IsDisposed: false } activeWindow && activeWindow.Window.Visible)
                {
                    activeWindow.Window.Activate();
                }
                else if (session.Owner is Form ownerForm && ownerForm.Visible)
                {
                    ownerForm.Activate();
                }

                if (IsHandleCreated)
                {
                    DestroyHandle();
                }
            }

            SetState(States.Modal, false);
        }
        finally
        {
            Owner = session.OldOwner;
            Properties.RemoveValue(s_propDialogOwner);
        }
    }

    /// <summary>Closes the form.</summary>
    public void Close()
    {
        if (GetState(States.CreatingHandle))
        {
            throw new InvalidOperationException(string.Format(SR.ClosingWhileCreatingHandle, "Close"));
        }

        if (IsHandleCreated)
        {
            _closeReason = CloseReason.UserClosing;
            NTClose();
        }
        else
        {
            Dispose();
        }
    }

    /// <summary>The theme animation of a top-level form ("Form.Show"); MDI children and tabbed children have none.</summary>
    internal override string? NTThemeShowAnimationName => TopLevel && !IsMdiChild ? Animation.NTThemeAnimations.FormShow : null;

    /// <summary>The close animation of a top-level form ("Form.Close", on a ghost of the window); MDI children have none.</summary>
    internal override string? NTThemeCloseAnimationName => TopLevel && !IsMdiChild ? Animation.NTThemeAnimations.FormClose : null;

    /// <summary>The WM_CLOSE handler. Returns whether the form was closed.</summary>
    private bool NTClose()
    {
        if (Animation.Animator.InUse && Animation.Animator.NTIsHiding(this))
        {
            // Its HideAnimation plays: the form closes when it completes.
            return true;
        }

        FormClosingEventArgs e = new(CloseReason, false);
        if (Modal)
        {
            if (_dialogResult == DialogResult.None)
            {
                _dialogResult = DialogResult.Cancel;
            }

            CalledClosing = false;
            e.Cancel = !CheckCloseDialog(true);
            return !e.Cancel;
        }

        e.Cancel = !Validate(true);
        if (IsMdiContainer)
        {
            FormClosingEventArgs fe = new(CloseReason.MdiFormClosing, e.Cancel);
            foreach (Form mdiChild in MdiChildren)
            {
                if (mdiChild.IsHandleCreated)
                {
#pragma warning disable WFDEV004
                    mdiChild.OnClosing(fe);
#pragma warning restore WFDEV004
                    mdiChild.OnFormClosing(fe);
                    if (fe.Cancel)
                    {
                        e.Cancel = true;
                        break;
                    }
                }
            }
        }

        if (Properties.TryGetValue(s_propOwnedForms, out List<Form>? ownedForms))
        {
            for (int i = ownedForms.Count - 1; i >= 0; i--)
            {
                FormClosingEventArgs cfe = new(CloseReason.FormOwnerClosing, e.Cancel);
                ownedForms[i].OnFormClosing(cfe);
                if (cfe.Cancel)
                {
                    e.Cancel = true;
                    break;
                }
            }
        }

#pragma warning disable WFDEV004
        OnClosing(e);
#pragma warning restore WFDEV004
        OnFormClosing(e);

        if (e.Cancel)
        {
            if (MdiParent is not null)
            {
                CloseReason = CloseReason.None;
            }

            return false;
        }

        // An Animator HideAnimation plays before the form closes (not for modal dialogs, which close at once).
        if (Animation.Animator.InUse && Animation.Animator.NTDeferHide(this, NTFinishClose))
        {
            return true;
        }

        NTFinishClose();
        return true;
    }

    /// <summary>The end of <see cref="NTClose"/> once FormClosing was not canceled: FormClosed, then the form is disposed.</summary>
    private void NTFinishClose()
    {
        IsClosing = true;
        FormClosedEventArgs fc;
        if (IsMdiContainer)
        {
            fc = new FormClosedEventArgs(CloseReason.MdiFormClosing);
            foreach (Form mdiChild in MdiChildren)
            {
                if (mdiChild.IsHandleCreated)
                {
                    mdiChild.IsTopMdiWindowClosing = IsClosing;
#pragma warning disable WFDEV004
                    mdiChild.OnClosed(fc);
#pragma warning restore WFDEV004
                    mdiChild.OnFormClosed(fc);
                }
            }
        }

        if (Properties.TryGetValue(s_propOwnedForms, out List<Form>? ownedForms))
        {
            for (int i = ownedForms.Count - 1; i >= 0; i--)
            {
                fc = new FormClosedEventArgs(CloseReason.FormOwnerClosing);
#pragma warning disable WFDEV004
                ownedForms[i].OnClosed(fc);
#pragma warning restore WFDEV004
                ownedForms[i].OnFormClosed(fc);
            }
        }

        fc = new FormClosedEventArgs(CloseReason);
#pragma warning disable WFDEV004
        OnClosed(fc);
#pragma warning restore WFDEV004
        OnFormClosed(fc);
        Dispose();
    }

    /// <summary>Not supported: menus are not native. Kept for source compatibility.</summary>
    private static Size ComputeWindowSize(Size clientSize) => clientSize;

    private Size ComputeWindowSize(Size clientSize, int style, int exStyle) => SizeFromClientSize(clientSize);

    /// <summary>The MDI accelerators Windows provides (TranslateMDISysAccel).</summary>
    private bool NTProcessMdiAccelerators(Keys keyData)
    {
        if (!IsMdiContainer || ActiveMdiChildInternal is not { } active)
        {
            return false;
        }

        switch (keyData)
        {
            case Keys.Control | Keys.F4:
                active.Close();
                return true;
            case Keys.Control | Keys.F6:
            case Keys.Control | Keys.Tab:
            case Keys.Control | Keys.Shift | Keys.F6:
            case Keys.Control | Keys.Shift | Keys.Tab:
                // In the Tabs mode the order of the tabs (MdiClient.NTTabOrder), else the order of creation.
                Form[] children = [.. MdiClient.NTDisplayOrder];
                if (children.Length > 1)
                {
                    int index = Array.IndexOf(children, active);
                    bool backward = (keyData & Keys.Shift) != 0;
                    Form next = children[(index + (backward ? children.Length - 1 : 1)) % children.Length];
                    next.Activate();
                }

                return true;
        }

        return false;
    }
}
