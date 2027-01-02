// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms.Layout;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

// The parts of Control that Windows Forms implemented with a native window. In WinForms-NT a control has no
// window: its "handle" is a managed identifier, it paints into the back buffer of its top-level window (see
// NTPainter) and it receives input from NTTopLevelWindow.
public partial class Control
{
    private static readonly Dictionary<nint, WeakReference<Control>> s_handles = [];
    private static long s_nextHandle = 0x1000;

    private nint _handle;
    private NTTopLevelWindow? _ntWindow;

    // ---------------------------------------------------------------------------------------------------------
    // Handle emulation
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  A unique identifier of the control, created on demand. There is no native window: the value can only be
    ///  used with <see cref="FromHandle(IntPtr)"/> and <see cref="FromChildHandle(IntPtr)"/>.
    /// </summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlHandleDescr))]
    [Obsolete(NTObsoletions.HandleMessage, DiagnosticId = NTObsoletions.DiagnosticId)]
    public IntPtr Handle
    {
        get
        {
            if (CheckForIllegalCrossThreadCalls && !t_inCrossThreadSafeCall && InvokeRequired)
            {
                throw new InvalidOperationException(string.Format(SR.IllegalCrossThreadCall, Name));
            }

            if (!IsHandleCreated)
            {
                CreateHandle();
            }

            return _handle;
        }
    }

    internal nint HandleInternal => _handle;

    /// <summary>
    ///  Whether the control has been realized: it has an identifier and is attached to a live top-level window.
    ///  <see cref="HandleCreated"/> and <see cref="HandleDestroyed"/> keep being raised at those moments.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlHandleCreatedDescr))]
    public bool IsHandleCreated => _handle != 0;

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlCreatedDescr))]
    public bool Created => GetState(States.Created);

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlRecreatingHandleDescr))]
    public bool RecreatingHandle => GetState(States.Recreate);

    /// <summary>Returns the control with the identifier <paramref name="handle"/>.</summary>
    public static Control? FromHandle(IntPtr handle)
    {
        lock (s_handles)
        {
            return s_handles.TryGetValue(handle, out WeakReference<Control>? reference) && reference.TryGetTarget(out Control? control)
                ? control
                : null;
        }
    }

    /// <summary>Same as <see cref="FromHandle(IntPtr)"/>: there are no native child windows.</summary>
    public static Control? FromChildHandle(IntPtr handle) => FromHandle(handle);

    /// <summary>Not used: kept for source compatibility. Returns default parameters.</summary>
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected virtual CreateParams CreateParams => new()
    {
        Caption = _text,
        X = _x,
        Y = _y,
        Width = _width,
        Height = _height,
        Style = 0x40000000 | 0x04000000 | 0x02000000 | (Visible ? 0x10000000 : 0),

        // The right-to-left styles are honored: IsMirrored and the scroll bar side are read from them.
        ExStyle = NTRightToLeftExStyle,
        Parent = _parent?.HandleInternal ?? 0,
    };

    /// <summary>Not used: kept for source compatibility.</summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected void UpdateStyles()
    {
        UpdateStylesCore();
        OnStyleChanged(EventArgs.Empty);
    }

    internal virtual void UpdateStylesCore()
    {
        NTRefreshRightToLeftStyles();
        NTUpdateNonClient();
        Invalidate(true);
    }

    /// <summary>Not supported: kept for source compatibility. Window messages do not exist.</summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected virtual void WndProc(ref Message m) => DefWndProc(ref m);

    /// <summary>Not supported: kept for source compatibility. Window messages do not exist.</summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected virtual void DefWndProc(ref Message m)
    {
    }

    /// <summary>Not supported: there are no reflected notifications. Returns <see langword="false"/>.</summary>
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected static bool ReflectMessage(IntPtr hWnd, ref Message m) => false;

    /// <summary>Not used: there is no window procedure to replace.</summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    public IWindowTarget WindowTarget { get; set; } = NullWindowTarget.Instance;

    private sealed class NullWindowTarget : IWindowTarget
    {
        internal static readonly NullWindowTarget Instance = new();

        public void OnHandleChange(IntPtr newHandle)
        {
        }

        public void OnMessage(ref Message m)
        {
        }
    }

    /// <summary>
    ///  Realizes the control: assigns its identifier and, for a top-level control, creates its platform window.
    ///  Raises <see cref="HandleCreated"/>.
    /// </summary>
    /// <summary>Whether <see cref="CreateHandle"/> is running (the accessibility tree waits for its end).</summary>
    internal bool NTCreatingHandle => GetState(States.CreatingHandle);

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void CreateHandle()
    {
        ObjectDisposedException.ThrowIf(GetState(States.Disposed), this);
        if (GetState(States.CreatingHandle) || IsHandleCreated)
        {
            return;
        }

        SetState(States.CreatingHandle, true);
        try
        {
            if (_parent is not null && !_parent.IsHandleCreated)
            {
                // Windows parks the child and leaves its parent alone: the parent is realized but not "created"
                // (no CreateControl of its other children, see below).
                bool creatingParent = t_creatingParentOfChild;
                t_creatingParentOfChild = true;
                try
                {
                    _parent.CreateHandle();
                }
                finally
                {
                    t_creatingParentOfChild = creatingParent;
                }

                if (IsHandleCreated)
                {
                    return;
                }
            }

            NTDispatcher.EnsureUIThread();
            _handle = (nint)Interlocked.Increment(ref s_nextHandle);
            lock (s_handles)
            {
                s_handles[_handle] = new WeakReference<Control>(this);
            }

            if (_parent is null && GetTopLevel())
            {
                NTCreateTopLevelWindow();
            }

            // CreateWindowEx: a window has no negative size.
            if (_width < 0 || _height < 0)
            {
                UpdateBounds(_x, _y, Math.Max(0, _width), Math.Max(0, _height));
            }

            // The right-to-left styles (mirroring, scroll bar side) and the client size may depend on state that is final
            // only now (borders, scrollbars).
            NTUpdateRightToLeftStyles();
            NTUpdateNonClient();
        }
        finally
        {
            SetState(States.CreatingHandle, false);
        }

        OnHandleCreated(EventArgs.Empty);

        // A window created with WS_VISIBLE receives WM_SHOWWINDOW, whose handler creates the control and its children
        // (CreateControl): reading Handle of a visible control creates the handles of its children too.
        if (GetState(States.Visible) && !GetState(States.Created) && !GetState(States.Recreate) && IsHandleCreated
            && !t_creatingParentOfChild)
        {
            CreateControl();
        }
    }

    [ThreadStatic]
    private static bool t_creatingParentOfChild;

    /// <summary>Unrealizes the control and its children. Raises <see cref="HandleDestroyed"/>.</summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void DestroyHandle()
    {
        if (!IsHandleCreated)
        {
            return;
        }

        // A shown window destroyed (Form.Close, Dispose): the close animation of the theme plays on a ghost.
        if (_ntWindow is { } closing && closing.Window.Visible && GetState(States.Visible))
        {
            Animation.NTThemeAnimations.BeforeHide(this);
        }

        if (ChildControls is { } children)
        {
            for (int i = children.Count - 1; i >= 0; i--)
            {
                children[i].DestroyHandle();
            }
        }

        if (Capture)
        {
            NTWindowManager.SetCapture(null);
        }

        if (ContainsFocus)
        {
            NTWindowManager.SetFocus(null);
        }

        NTTopLevel?.OnControlRemoved(this);
        OnHandleDestroyed(EventArgs.Empty);

        lock (s_handles)
        {
            s_handles.Remove(_handle);
        }

        _handle = 0;
        SetState(States.Created, false);
        if (_ntWindow is not null)
        {
            // The menu loop began on this window: it ends with it. Upstream, the activation change of the destroyed
            // window ended it. A menu bar whose drop-down was closed with HideDropDown stays in menu mode (as after
            // one Escape): its form closed, the filter stayed in menu mode with the closed form as its window, and
            // the first menu of the next form was closed at once by the activation check (AppFocusChange).
            if (ToolStripManager.ModalMenuFilter.InMenuMode && ToolStripManager.ModalMenuFilter.ActiveWindow == this)
            {
                ToolStripManager.ModalMenuFilter.ExitMenuMode();
            }

            NTTopLevelWindow window = _ntWindow;
            _ntWindow = null;
            window.Dispose();
        }
    }

    /// <summary>
    ///  Destroys and re-creates the control's identifier, raising <see cref="HandleDestroyed"/> and
    ///  <see cref="HandleCreated"/> again, then repaints it.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected void RecreateHandle() => RecreateHandleCore();

    internal virtual void RecreateHandleCore()
    {
        if (!IsHandleCreated || GetState(States.Recreate))
        {
            return;
        }

        bool focused = ContainsFocus;
        bool visible = Visible;
        SetState(States.Recreate, true);
        try
        {
            if (_ntWindow is not null)
            {
                // A top-level control keeps its platform window: only the notifications are repeated.
                OnHandleDestroyed(EventArgs.Empty);
                OnHandleCreated(EventArgs.Empty);
            }
            else
            {
                DestroyHandle();
                if (visible || _parent is null)
                {
                    CreateControl(ignoreVisible: !visible);
                }
            }
        }
        finally
        {
            SetState(States.Recreate, false);
        }

        NTRefreshRightToLeftStyles();
        if (focused && CanFocus)
        {
            Focus();
        }

        Invalidate(true);
    }

    public void CreateControl()
    {
        bool controlIsAlreadyCreated = Created;
        CreateControl(ignoreVisible: false);

        if (!Properties.ContainsKey(s_bindingManagerProperty) && ParentInternal is not null && !controlIsAlreadyCreated)
        {
            OnBindingContextChanged(EventArgs.Empty);
        }
    }

    internal void CreateControl(bool ignoreVisible)
    {
        if (!ignoreVisible && (GetState(States.Created) || !Visible))
        {
            return;
        }

        if (GetState(States.Created) && IsHandleCreated)
        {
            return;
        }

        SetState(States.Created, true);
        bool createdOK = false;
        try
        {
            if (!IsHandleCreated)
            {
                CreateHandle();
            }

            if (ChildControls is { } children)
            {
                Control[] controlSnapshot = new Control[children.Count];
                children.CopyTo(controlSnapshot, 0);

                foreach (Control control in controlSnapshot)
                {
                    control.CreateControl(ignoreVisible);
                }
            }

            createdOK = true;
        }
        finally
        {
            if (!createdOK)
            {
                SetState(States.Created, false);
            }
        }

        OnCreateControl();
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnHandleCreated(EventArgs e)
    {
        if (IsHandleCreated)
        {
            if (Properties.TryGetValue(s_accessibilityProperty, out AccessibleObject? accessibleObject))
            {
                accessibleObject.NotifyClients(AccessibleEvents.Create, 0);
            }
        }

        ((EventHandler?)Events[s_handleCreatedEvent])?.Invoke(this, e);

        if (IsHandleCreated && GetState(States.ThreadMarshalPending))
        {
            SetState(States.ThreadMarshalPending, false);
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnHandleDestroyed(EventArgs e)
    {
        ((EventHandler?)Events[s_handleDestroyedEvent])?.Invoke(this, e);
        ReflectParent = null;
    }

    internal void RaiseCreateHandleEvent(EventArgs e) => ((EventHandler?)Events[s_handleCreatedEvent])?.Invoke(this, e);

    [SRCategory(nameof(SR.CatPrivate))]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [SRDescription(nameof(SR.ControlOnCreateHandleDescr))]
    public event EventHandler? HandleCreated
    {
        add => Events.AddHandler(s_handleCreatedEvent, value);
        remove => Events.RemoveHandler(s_handleCreatedEvent, value);
    }

    [SRCategory(nameof(SR.CatPrivate))]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [SRDescription(nameof(SR.ControlOnDestroyHandleDescr))]
    public event EventHandler? HandleDestroyed
    {
        add => Events.AddHandler(s_handleDestroyedEvent, value);
        remove => Events.RemoveHandler(s_handleDestroyedEvent, value);
    }

    /// <summary>Not used: there is no Windows message for "notify" style controls.</summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected virtual void OnNotifyMessage(Message m)
    {
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    internal virtual void OnParentHandleRecreated()
    {
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    internal virtual void OnParentHandleRecreating()
    {
    }

    // ---------------------------------------------------------------------------------------------------------
    // Top-level window
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  The visual animation state of the control (opacity, transform, clip and the layer it is composed from) while an
    ///  animation of <see cref="Animation.ControlAnimationExtensions"/> runs or holds values; see docs/ANIMATIONS.md.
    /// </summary>
    internal Animation.NTControlVisual? NTVisual { get; set; }

    /// <summary>The settings of <see cref="Nt"/> for this control; null without.</summary>
    internal NTMaterialPane? NTMaterial { get; set; }

    /// <summary>The corners of the material in logical pixels; -1 for those of the theme (<see cref="Nt.SetCornerRadius"/>).</summary>
    internal int NTCornerRadius { get; set; } = -1;

    /// <summary>The glass (or the solid surface in its place) the control has instead of a background; null without.</summary>
    internal NTMaterialPane? NTPane => NTMaterial is { Material: not null } pane ? pane : null;

    /// <summary>
    ///  Whether <see cref="ForeColor"/> is the black or white of a glass control this one is on: neither it nor a control
    ///  between the two has a color of its own.
    /// </summary>
    internal bool NTHasMaterialForeColor
    {
        get
        {
            for (Control? control = this; control is not null; control = control.ParentInternal)
            {
                if (control.Properties.TryGetValue(s_foreColorProperty, out Color color) && !color.IsEmpty)
                {
                    return false;
                }

                if (control.NTPane is not null)
                {
                    return control != this;
                }
            }

            return false;
        }
    }

    /// <summary>Whether this control is on glass, and nothing between the two has a background of its own.</summary>
    internal bool NTIsClearOnMaterial
    {
        get
        {
            for (Control? control = this; control is not null; control = control.ParentInternal)
            {
                if (control != this && control.NTPane is { } pane)
                {
                    return pane.InheritedBackColor.A < 255;
                }

                if (control.RawBackColor is { IsEmpty: false, A: 255 })
                {
                    return false;
                }
            }

            return false;
        }
    }

    /// <summary>Whether the control has a background color of its own.</summary>
    internal bool NTHasBackColor => !RawBackColor.IsEmpty;

    /// <summary>Repaints the control with what its glass reaches (or reached) around it.</summary>
    internal void NTInvalidateMaterial(int reach)
    {
        if (reach > NTHaloReach && IsHandleCreated && Visible && NTTopLevel is { } window)
        {
            window.Invalidate(Rectangle.Inflate(new Rectangle(NTWindowOriginOnSurface, Size), reach, reach));
        }

        NTInvalidateInParent();
    }

    /// <summary>Glass became solid or the other way, or light or dark: the colors the control and its children inherit changed.</summary>
    internal void NTNotifyMaterialChanged()
    {
        if (Properties.GetValueOrDefault<Color>(s_foreColorProperty).IsEmpty)
        {
            OnForeColorChanged(EventArgs.Empty);
        }

        if (ChildControls is { } children)
        {
            for (int i = 0; i < children.Count; i++)
            {
                children[i].OnParentBackColorChanged(EventArgs.Empty);
            }
        }
    }

    /// <summary>The animations and transitions of the control that run or hold values.</summary>
    internal List<Animation.NTAnimationPlayer>? NTAnimationPlayers { get; set; }

    /// <summary>The top-level window this control paints into, or <see langword="null"/> when not shown.</summary>
    internal NTTopLevelWindow? NTTopLevel
    {
        get
        {
            Control control = this;
            while (control._parent is { } parent)
            {
                control = parent;
            }

            return control._ntWindow;
        }
    }

    /// <summary>The platform window of this top-level control, if it has one.</summary>
    internal NTTopLevelWindow? NTOwnWindow => _ntWindow;

    private void NTCreateTopLevelWindow()
    {
        PlatformWindowOptions options = NTGetWindowOptions();
        _ntWindow = new NTTopLevelWindow(this, options);
    }

    /// <summary>Options of the platform window of a top-level control (overridden by forms and popups).</summary>
    private protected virtual PlatformWindowOptions NTGetWindowOptions() => new()
    {
        // Popups (NTShowPopup, NT/Hooks.Popup.cs) choose their kind and owner window.
        Kind = NTPopupWindowKind,
        Owner = NTGetPopupOwnerWindow(),
        Bounds = Bounds,
        Title = _text ?? string.Empty,
        Resizable = false,
        ShowInTaskbar = false,

        // A popup with a region (the rounded command palette, balloon tips): the pixels outside it are see-through.
        Transparent = NTIsTransparentSurface,
    };

    /// <summary>Whether the platform surface needs an alpha channel (transparent form or region).</summary>
    internal virtual bool NTIsTransparentSurface => Region is not null;

    /// <summary>
    ///  Paints over the whole top-level surface after the control tree (e.g. the rounded corners of the form chrome).
    ///  Called on the root control of a window only.
    /// </summary>
    internal virtual void NTPaintWindowOverlay(Graphics g, Rectangle dirty)
    {
    }

    /// <summary>Whether clicking the window activates it (popups and tooltips do not).</summary>
    internal virtual bool NTCanActivate => false;

    /// <summary>The platform moved or resized the window of this top-level control.</summary>
    internal virtual void NTOnPlatformBoundsChanged(Rectangle bounds)
        => SetBoundsCore(bounds.X, bounds.Y, bounds.Width, bounds.Height, BoundsSpecified.All);

    internal virtual void NTOnPlatformWindowStateChanged(FormWindowState state)
    {
    }

    /// <summary>The user asked to close the window. Returns whether the window may close.</summary>
    internal virtual bool NTOnCloseRequested()
    {
        Visible = false;
        return true;
    }

    /// <summary>
    ///  The theme changed (the WM_THEMECHANGED and WM_SYSCOLORCHANGE broadcast): updates the non-client areas, whose
    ///  size may depend on theme metrics, and raises <see cref="SystemColorsChanged"/> down the tree.
    /// </summary>
    internal void NTOnThemeChanged()
    {
        NTUpdateNonClientTree(this);
        OnSystemColorsChanged(EventArgs.Empty);

        static void NTUpdateNonClientTree(Control control)
        {
            // A part with its own theme (Application.SetTheme(Control, ...)) is measured with it.
            using NTTheme.Scope scope = NTTheme.GetControlTheme(control) is { } theme ? NTTheme.Enter(theme) : default;
            control.NTOnMetricsChanged();
            control.NTMaterial?.Refresh();
            control.NTUpdateNonClient();
            if (control.ChildControls is { } children)
            {
                for (int i = 0; i < children.Count; i++)
                {
                    NTUpdateNonClientTree(children[i]);
                }
            }
        }
    }

    /// <summary>
    ///  The control whose theme this parentless control follows (<see cref="NTTheme.ThemeOf"/>): the control a menu or a
    ///  tooltip was opened for, the control a window or a dialog was shown for.
    /// </summary>
    internal Control? NTThemeSource { get; set; }

    /// <summary>The window of this top-level control was activated or deactivated.</summary>
    internal virtual void NTOnActivated(bool active)
    {
    }

    /// <summary>The window was activated and no control had the focus: select the first control.</summary>
    internal virtual void NTOnFocusEnteredWindow()
    {
        if (!SelectNextControl(null, forward: true, tabStopOnly: true, nested: true, wrap: false) && CanFocus)
        {
            Focus();
        }
    }

    /// <summary>Which part of the window <paramref name="location"/> is in, for moving/resizing undecorated windows.</summary>
    internal virtual PlatformHitTest NTHitTestWindow(Point location) => PlatformHitTest.Client;

    private protected void SetTopLevelInternal(bool value)
    {
        if (GetTopLevel() != value)
        {
            if (_parent is not null)
            {
                throw new ArgumentException(SR.TopLevelParentedControl, nameof(value));
            }

            SetState(States.TopLevel, value);
            if (!value && _ntWindow is not null)
            {
                NTTopLevelWindow window = _ntWindow;
                _ntWindow = null;
                window.Dispose();
            }
            else if (value && IsHandleCreated && _ntWindow is null)
            {
                NTCreateTopLevelWindow();
            }

            if (value && Visible)
            {
                CreateControl();
            }
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Coordinates and non-client area
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  The width of the non-client area on each side: borders and scrollbars (and the caption of forms).
    ///  Controls with a border override this together with <see cref="NTPaintNonClient(Graphics)"/>.
    /// </summary>
    internal virtual Padding NTNonClientPadding => Padding.Empty;

    /// <summary>
    ///  The scroll bar of the control on an axis (its window scroll bars, or those of the managed engine of a list), or
    ///  <see langword="null"/>: accessibility clients read the scroll position from it and scroll through it.
    /// </summary>
    internal virtual NTScrollBar? NTAccessibleScrollBar(bool vertical) => null;

    /// <summary>The client area, in the coordinates of the control's window (0,0 = top-left of the bounds).</summary>
    internal Rectangle NTClientRectangleInWindow
    {
        get
        {
            Padding nc = NTNonClientPadding;
            return new Rectangle(nc.Left, nc.Top, _clientWidth, _clientHeight);
        }
    }

    /// <summary>Recomputes the client size after the non-client area changed (border style, scrollbars...).</summary>
    internal void NTUpdateNonClient()
    {
        Padding nc = NTNonClientPadding;
        int clientWidth = Math.Max(0, _width - nc.Horizontal);
        int clientHeight = Math.Max(0, _height - nc.Vertical);
        if (clientWidth != _clientWidth || clientHeight != _clientHeight)
        {
            UpdateBounds(_x, _y, _width, _height, clientWidth, clientHeight);
        }

        Invalidate();
    }

    /// <summary>
    ///  The position of the control's window (top-left of the bounds) in the top-level surface. In a mirrored parent
    ///  (<see cref="IsMirrored"/>, right-to-left layout) the location of the control is measured from the right edge of
    ///  the parent's client area: this is still the physical top-left corner of the window.
    /// </summary>
    internal Point NTWindowOriginOnSurface
    {
        get
        {
            if (_parent is null)
            {
                return Point.Empty;
            }

            Point parentClient = _parent.NTClientOriginOnSurface;
            return _parent.GetState(States.Mirrored)
                ? new Point(parentClient.X + _parent._clientWidth - _x - _width, parentClient.Y + _y)
                : new Point(parentClient.X + _x, parentClient.Y + _y);
        }
    }

    /// <summary>
    ///  The physical top-left corner of the client area in the top-level surface. For a mirrored control this is not
    ///  the client (0,0), which is the top-right corner: use <see cref="NTClientToSurface(Point)"/> to map points.
    /// </summary>
    internal Point NTClientOriginOnSurface
    {
        get
        {
            Point origin = NTWindowOriginOnSurface;
            Padding nc = NTNonClientPadding;
            return GetState(States.Mirrored)
                ? new Point(origin.X + _width - nc.Left - _clientWidth, origin.Y + nc.Top)
                : new Point(origin.X + nc.Left, origin.Y + nc.Top);
        }
    }

    internal Point NTSurfaceToClient(Point surfacePoint)
    {
        Point window = NTSurfaceToWindow(surfacePoint);
        Padding nc = NTNonClientPadding;
        return new Point(window.X - nc.Left, window.Y - nc.Top);
    }

    /// <summary>Maps a surface pixel to the window coordinates of the control (mirrored for a mirrored control).</summary>
    internal Point NTSurfaceToWindow(Point surfacePoint)
    {
        if (Animation.NTControlVisual.ActiveCount > 0)
        {
            // Through the inverse transforms of the animated ancestors (and of the control), as CSS does.
            surfacePoint = Animation.NTControlVisual.UntransformSurfacePoint(this, surfacePoint);
        }

        Point origin = NTWindowOriginOnSurface;
        int x = surfacePoint.X - origin.X;
        return new Point(GetState(States.Mirrored) ? _width - 1 - x : x, surfacePoint.Y - origin.Y);
    }

    /// <summary>Maps a client pixel to the surface (the inverse of <see cref="NTSurfaceToClient"/>).</summary>
    internal Point NTClientToSurface(Point clientPoint)
    {
        Point origin = NTClientOriginOnSurface;
        return GetState(States.Mirrored)
            ? new Point(origin.X + _clientWidth - 1 - clientPoint.X, origin.Y + clientPoint.Y)
            : new Point(origin.X + clientPoint.X, origin.Y + clientPoint.Y);
    }

    /// <summary>Maps a client rectangle to the surface (mirrored horizontally for a mirrored control).</summary>
    internal Rectangle NTClientToSurface(Rectangle clientRect)
    {
        Point origin = NTClientOriginOnSurface;
        return GetState(States.Mirrored)
            ? new Rectangle(origin.X + _clientWidth - clientRect.Right, origin.Y + clientRect.Y, clientRect.Width, clientRect.Height)
            : new Rectangle(origin.X + clientRect.X, origin.Y + clientRect.Y, clientRect.Width, clientRect.Height);
    }

    /// <summary>Maps a rectangle in window coordinates to the surface (mirrored horizontally for a mirrored control).</summary>
    internal Rectangle NTWindowToSurface(Rectangle windowRect)
    {
        Point origin = NTWindowOriginOnSurface;
        return GetState(States.Mirrored)
            ? new Rectangle(origin.X + _width - windowRect.Right, origin.Y + windowRect.Y, windowRect.Width, windowRect.Height)
            : new Rectangle(origin.X + windowRect.X, origin.Y + windowRect.Y, windowRect.Width, windowRect.Height);
    }

    /// <summary>The screen position of the top-left of the top-level surface.</summary>
    private Point NTSurfaceScreenOrigin
    {
        get
        {
            Control root = this;
            while (root._parent is { } parent)
            {
                root = parent;
            }

            return root._ntWindow is { } window ? window.Window.Bounds.Location : root.Location;
        }
    }

    public Point PointToClient(Point p)
    {
        Point screen = NTSurfaceScreenOrigin;
        return NTSurfaceToClient(new Point(p.X - screen.X, p.Y - screen.Y));
    }

    public Point PointToScreen(Point p)
    {
        Point screen = NTSurfaceScreenOrigin;
        Point surface = NTClientToSurface(p);
        return new Point(surface.X + screen.X, surface.Y + screen.Y);
    }

    /// <summary>
    ///  Maps a screen rectangle to client coordinates. As MapWindowPoints does for a mirrored window, the left and right
    ///  edges are swapped, so the rectangle keeps a positive width.
    /// </summary>
    public Rectangle RectangleToClient(Rectangle r)
    {
        if (!GetState(States.Mirrored))
        {
            return new(PointToClient(r.Location), r.Size);
        }

        Point screen = NTSurfaceScreenOrigin;
        Point origin = NTClientOriginOnSurface;
        int surfaceX = r.X - screen.X;
        return new Rectangle(origin.X + _clientWidth - (surfaceX + r.Width), r.Y - screen.Y - origin.Y, r.Width, r.Height);
    }

    public Rectangle RectangleToScreen(Rectangle r)
    {
        if (!GetState(States.Mirrored))
        {
            return new(PointToScreen(r.Location), r.Size);
        }

        Point screen = NTSurfaceScreenOrigin;
        Rectangle surface = NTClientToSurface(r);
        surface.Offset(screen);
        return surface;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRCategory(nameof(SR.CatLayout))]
    [SRDescription(nameof(SR.ControlClientRectangleDescr))]
    public Rectangle ClientRectangle => new(0, 0, _clientWidth, _clientHeight);

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlDisplayRectangleDescr))]
    public virtual Rectangle DisplayRectangle => new(0, 0, _clientWidth, _clientHeight);

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual Size SizeFromClientSize(Size clientSize) => SizeFromClientSizeInternal(clientSize);

    internal Size SizeFromClientSizeInternal(Size size)
    {
        Padding nc = NTNonClientPadding;
        return new Size(size.Width + nc.Horizontal, size.Height + nc.Vertical);
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void SetClientSizeCore(int x, int y)
    {
        Size = SizeFromClientSizeInternal(new(x, y));
        _clientWidth = x;
        _clientHeight = y;
        OnClientSizeChanged(EventArgs.Empty);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Bounds
    // ---------------------------------------------------------------------------------------------------------

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified)
    {
        if (_x == x && _y == y && _width == width && _height == height)
        {
            return;
        }

        using SuspendLayoutScope scope = new(ParentInternal);

        try
        {
            CommonProperties.UpdateSpecifiedBounds(this, x, y, width, height, specified);

            Rectangle adjustedBounds = ApplyBoundsConstraints(x, y, width, height);
            width = adjustedBounds.Width;
            height = adjustedBounds.Height;
            x = adjustedBounds.X;
            y = adjustedBounds.Y;

            if (IsHandleCreated)
            {
                // SetWindowPos: a window has no negative size.
                width = Math.Max(0, width);
                height = Math.Max(0, height);
                OnBoundsUpdate(x, y, width, height);
            }

            UpdateBounds(x, y, width, height);
        }
        finally
        {
            InitScaling(specified);

            if (ParentInternal is not null)
            {
                CommonProperties.xClearPreferredSizeCache(ParentInternal);
                ParentInternal.LayoutEngine.InitLayout(this, specified);
            }
        }
    }

    /// <summary>Not used: bounds are always up to date.</summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected internal void UpdateBounds() => UpdateBounds(_x, _y, _width, _height);

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected void UpdateBounds(int x, int y, int width, int height)
    {
        // Windows Forms lets the client size of a control without a window go negative (AdjustWindowRectEx); WinForms-NT
        // keeps it at least empty: the layout engines assert on negative sizes.
        Padding nc = NTNonClientPadding;
        UpdateBounds(x, y, width, height, Math.Max(0, width - nc.Horizontal), Math.Max(0, height - nc.Vertical));
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected void UpdateBounds(int x, int y, int width, int height, int clientWidth, int clientHeight)
    {
        bool newLocation = _x != x || _y != y;
        bool newSize = Width != width || Height != height || _clientWidth != clientWidth || _clientHeight != clientHeight;

        // A child moved with the scrolled pixels of its parent (NTScrollChildren) is already where it is drawn.
        bool repaint = (newLocation || newSize) && !(t_ntMovingWithPixels && !newSize);
        if (repaint)
        {
            // Repaint where the control was.
            NTInvalidateInParent();
        }

        _x = x;
        _y = y;
        _width = width;
        _height = height;
        _clientWidth = clientWidth;
        _clientHeight = clientHeight;

        if (newLocation || newSize)
        {
            if (repaint)
            {
                NTInvalidateInParent();
            }

            _ntWindow?.SyncBounds();
        }

        if (newLocation)
        {
            OnLocationChanged(EventArgs.Empty);
        }

        if (newSize)
        {
            OnSizeChanged(EventArgs.Empty);
            OnClientSizeChanged(EventArgs.Empty);

            CommonProperties.xClearPreferredSizeCache(this);
            LayoutTransaction.DoLayout(ParentInternal, this, PropertyNames.Bounds);
        }
    }

    /// <summary>Moves the control without layout (what scrolling the parent window did to child windows).</summary>
    internal void NTMoveBy(int dx, int dy)
    {
        if (dx != 0 || dy != 0)
        {
            UpdateBounds(_x + dx, _y + dy, _width, _height, _clientWidth, _clientHeight);
        }
    }

    [ThreadStatic]
    private static bool t_ntMovingWithPixels;

    // The control whose content is being scrolled (NTScrollChildren), and where its content was before.
    [ThreadStatic]
    private static Control? t_ntScrollingControl;

    [ThreadStatic]
    private static Point t_ntContentBefore;

    /// <summary>
    ///  The client position of the scrolled content that the children are placed at: <paramref name="current"/> (the
    ///  display rectangle location), except while <see cref="NTScrollChildren"/> paints what is pending before it moves
    ///  the pixels and the children, when the content is still where it was.
    /// </summary>
    internal Point NTPlacedContentLocation(Point current) => t_ntScrollingControl == this ? t_ntContentBefore : current;

    /// <summary>
    ///  Scrolls the client area by (<paramref name="dx"/>, <paramref name="dy"/>) as ScrollWindowEx(SW_SCROLLCHILDREN |
    ///  SW_INVALIDATE) does: the pixels already drawn move in the back buffer of the window, the children move with them,
    ///  and only the uncovered strips are repainted (a full repaint of the scrolled area at every step made scrolling
    ///  slow at high resolutions, on phones in particular). <paramref name="contentBefore"/> is the client position of the
    ///  scrolled content before the move (the display rectangle origin of a ScrollableControl): it keeps the moved pixels
    ///  aligned at a fractional device scale. When the pixels cannot be moved (something drawn over the area that does not
    ///  scroll, a background image, a region, a pending resize of the surface), everything is invalidated as before.
    /// </summary>
    internal void NTScrollChildren(int dx, int dy, Point contentBefore)
    {
        if (dx == 0 && dy == 0)
        {
            return;
        }

        // ScrollSurface paints what is pending before it moves the pixels: the children are still where the content was.
        Control? previousScrolling = t_ntScrollingControl;
        Point previousContent = t_ntContentBefore;
        t_ntScrollingControl = this;
        t_ntContentBefore = contentBefore;
        bool moved;
        List<Rectangle>? glass = null;
        Rectangle area = Rectangle.Empty;
        try
        {
            moved = NTTopLevel is { } topLevel
                && NTCanScrollPixels(out area)
                && topLevel.ScrollSurface(
                    area,
                    NTClientToSurface(contentBefore),
                    NTClientToSurface(new Point(contentBefore.X + dx, contentBefore.Y + dy)));
        }
        finally
        {
            t_ntScrollingControl = previousScrolling;
            t_ntContentBefore = previousContent;
        }

        t_ntMovingWithPixels = moved;
        try
        {
            for (int i = 0; i < Controls.Count; i++)
            {
                Controls[i]?.NTMoveBy(dx, dy);
            }
        }
        finally
        {
            t_ntMovingWithPixels = false;
        }

        // The pre-painted scroll margin of the control being dragged or flung: created, moved along or released.
        // Not with glass on the content: a band of the layer does not have what is behind it.
        NTScrollLayer.OnScrolled(this, moved && (glass = NTMaterialPane.Over(this, area)) is null && !NTMaterialPane.AnyIn(this));

        if (!moved)
        {
            Invalidate(true);
            return;
        }

        if (glass is not null)
        {
            // The glass over the area shows other content now; the pixels it had moved with the content.
            foreach (Rectangle pane in glass)
            {
                foreach (Rectangle stale in (ReadOnlySpan<Rectangle>)[pane, new Rectangle(pane.X + dx, pane.Y + dy, pane.Width, pane.Height)])
                {
                    NTTopLevel?.Invalidate(Rectangle.Intersect(stale, area));
                }
            }
        }

        // What is drawn over the area without scrolling with it: overlay scroll indicators (of the control and of its
        // ancestors) and the rounded corners of the window. Their pixels moved with the content: both where they are
        // drawn and where their pixels went are repainted. They do not change the content (the scroll layer keeps it).
        using (NTScrollLayer.Suppress())
        {
            for (Control? c = this; c is not null; c = c._parent)
            {
                if (c.NTOverlayScrollBars is { } bars)
                {
                    foreach (NTScrollBar bar in bars)
                    {
                        bar.InvalidateOverlayArea(dx, dy);
                    }
                }
            }
        }

        if (NTTopLevel is { Root: Form form } window)
        {
            foreach (Rectangle corner in NTFormChrome.GetOverlayAreas(form))
            {
                window.Invalidate(corner);
                Rectangle movedTo = corner;
                movedTo.Offset(dx, dy);
                movedTo.Inflate(1, 1);
                window.Invalidate(movedTo);
            }
        }
    }

    /// <summary>
    ///  Whether the pixels of the client area can be moved in the back buffer: nothing that does not scroll is drawn over
    ///  it (later siblings of the control or of an ancestor, an after-children pass) and its background scrolls with it.
    ///  <paramref name="area"/> is the visible client area in surface coordinates.
    /// </summary>
    private bool NTCanScrollPixels(out Rectangle area)
    {
        area = Rectangle.Empty;
        if (!IsHandleCreated || !NTIsVisibleOnScreen || BackgroundImage is not null || BackColor.A < 255 || NTPaintsAfterChildren
            || (NTIsWell && NTBorders.HasWells))
        {
            return false;
        }

        if (Animation.NTControlVisual.ActiveCount > 0 && Animation.NTControlVisual.BlocksPixelScroll(this))
        {
            // A running animation (or a transformed control drawn over the area) in the window.
            return false;
        }

        for (Control? c = this; c is not null; c = c._parent)
        {
            if (c.Region is not null)
            {
                return false;
            }
        }

        area = NTClipToAncestors(new Rectangle(NTClientOriginOnSurface, ClientSize));
        if (area.IsEmpty)
        {
            return false;
        }

        // Siblings above the control (a lower index is higher in the z-order) and above each ancestor.
        for (Control c = this; c._parent is { } parent; c = parent)
        {
            if (parent.NTPaintsAfterChildren)
            {
                return false;
            }

            ControlCollection siblings = parent.Controls;
            for (int i = 0; i < siblings.Count; i++)
            {
                Control sibling = siblings[i];
                if (sibling == c)
                {
                    break;
                }

                if (sibling.Visible && new Rectangle(sibling.NTWindowOriginOnSurface, sibling.Size).IntersectsWith(area)
                    && sibling.NTPane is not { IsActive: true })
                {
                    // (Glass is painted again after the move.)
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Invalidates the area the control covers in its top-level surface.</summary>
    private void NTInvalidateInParent()
    {
        if (!IsHandleCreated || !Visible || _width <= 0 || _height <= 0)
        {
            return;
        }

        NTTopLevelWindow? window = NTTopLevel;
        if (window is null)
        {
            return;
        }

        if (NTScrollLayer.Defer(NTInvalidateInParent))
        {
            // A band of the scroll layer is being painted: the controls are at a virtual position.
            return;
        }

        if (_parent is null)
        {
            window.InvalidateAll();
            return;
        }

        Point origin = NTWindowOriginOnSurface;
        Rectangle bounds = new(origin, new Size(_width, _height));
        int reach = NTHaloReach;
        bounds.Inflate(reach, reach);
        if (NTScrollLayer.Current is not null)
        {
            NTScrollLayer.OnInvalidated(this, bounds, whole: false, inParent: true);
        }

        // Inside an animated control: its layer is invalid there, and the area is where it is composed now.
        window.Invalidate(Animation.NTControlVisual.ActiveCount > 0
            ? Animation.NTControlVisual.MapInvalidation(this, bounds, includeSelf: true)
            : NTClipToAncestors(bounds, reach));
    }

    /// <summary>The visible part of the client area (clipped by the ancestors) in surface coordinates.</summary>
    internal Rectangle NTVisibleClientOnSurface => NTClipToAncestors(new Rectangle(NTClientOriginOnSurface, ClientSize));

    /// <summary>The part of the control's bounds that its ancestors show, in the top-level surface (logical units).</summary>
    internal Rectangle NTVisibleBoundsOnSurface => NTClipToAncestors(new Rectangle(NTWindowOriginOnSurface, Size));

    /// <summary>
    ///  Moves the control by (<paramref name="dx"/>, <paramref name="dy"/>) without raising any event or invalidating:
    ///  a virtual position used while a band of the scroll layer is painted, restored right after.
    /// </summary>
    internal void NTShiftWithoutEvents(int dx, int dy)
    {
        _x += dx;
        _y += dy;
    }

    /// <summary>
    ///  Clips a surface rectangle to the client areas of all the ancestors, or to <paramref name="reach"/> around them
    ///  (the shadows of a control near the edge of its parent continue outside).
    /// </summary>
    private Rectangle NTClipToAncestors(Rectangle surfaceRect, int reach = 0)
    {
        for (Control? parent = _parent; parent is not null && !surfaceRect.IsEmpty; parent = parent._parent)
        {
            surfaceRect.Intersect(Rectangle.Inflate(new Rectangle(parent.NTClientOriginOnSurface, parent.ClientSize), reach, reach));
        }

        return surfaceRect;
    }

    /// <summary>Whether the control and all its ancestors are visible.</summary>
    internal bool NTIsVisibleOnScreen
    {
        get
        {
            for (Control? c = this; c is not null; c = c._parent)
            {
                if (!c.GetState(States.Visible))
                {
                    return false;
                }
            }

            return true;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Visibility and z-order
    // ---------------------------------------------------------------------------------------------------------

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void SetVisibleCore(bool value)
    {
        if (value == GetState(States.Visible) && (!value || !GetTopLevel() || _ntWindow?.Window.Visible == true))
        {
            return;
        }

        // An Animator HideAnimation plays first; the control is hidden when it completes.
        if (!value && Animation.Animator.InUse && GetState(States.Visible) && Animation.Animator.NTDeferHide(this, () => SetVisibleCore(false)))
        {
            return;
        }

        // The close animation of the theme: a ghost of the window plays it, the window hides now.
        if (!value && _ntWindow is { } closing && closing.Window.Visible && GetTopLevel())
        {
            Animation.NTThemeAnimations.BeforeHide(this);
        }

        if (!value)
        {
            SelectNextIfFocused();
        }

        bool changed = value != GetState(States.Visible);
        if (!value)
        {
            NTInvalidateInParent();
            NTTopLevel?.OnControlRemoved(this);
            if (Capture)
            {
                Capture = false;
            }
        }

        SetState(States.Visible, value);
        try
        {
            if (value && (GetTopLevel() || _parent?.Created == true))
            {
                CreateControl();
            }
        }
        catch
        {
            SetState(States.Visible, !value);
            throw;
        }

        if (GetTopLevel() && _ntWindow is { } window)
        {
            if (value)
            {
                window.SyncBounds();
                NTShowTopLevelWindow(window);
            }
            else
            {
                if (NTAnimationPlayers is not null)
                {
                    // The show animation of a menu closed while it opens (the window opacity and position come back).
                    Animation.ControlAnimationExtensions.StopAnimations(this);
                }

                window.Window.Hide();
            }
        }

        if (value)
        {
            NTInvalidateInParent();
        }

        if (changed)
        {
            using (new LayoutTransaction(_parent, this, PropertyNames.Visible))
            {
                OnVisibleChanged(EventArgs.Empty);
            }
        }
    }

    /// <summary>
    ///  The platform window of this top-level control was shown or hidden from outside WinForms-NT: what WM_SHOWWINDOW
    ///  does in dotnet/winforms (Control.WmShowWindow). The window is not shown or hidden again.
    /// </summary>
    internal void NTOnPlatformVisibilityChanged(bool value)
    {
        if (value == GetState(States.Visible))
        {
            return;
        }

        if (!value)
        {
            NTTopLevel?.OnControlRemoved(this);
            if (Capture)
            {
                Capture = false;
            }

            if (NTAnimationPlayers is not null)
            {
                Animation.ControlAnimationExtensions.StopAnimations(this);
            }
        }

        SetState(States.Visible, value);
        if (value)
        {
            try
            {
                CreateControl();
            }
            catch
            {
                SetState(States.Visible, false);
                throw;
            }
        }

        using (new LayoutTransaction(_parent, this, PropertyNames.Visible))
        {
            OnVisibleChanged(EventArgs.Empty);
        }
    }

    /// <summary>Shows the platform window of a top-level control.</summary>
    private protected virtual void NTShowTopLevelWindow(NTTopLevelWindow window)
    {
        // The show animation of the theme (menus, drop-downs, tooltips) or of an Animator: its first frame now.
        Animation.NTThemeAnimations.BeforeShow(this);
        window.InvalidateAll();
        window.Paint();
        window.Window.Show(activate: NTCanActivate);
    }

    /// <summary>
    ///  Where this popup opens from, in screen coordinates (the control that owns it: a combo box, a date picker; menus
    ///  override it), or <see langword="null"/>: the theme animations of a popup opened above (or to the left of) it
    ///  are mirrored (<see cref="Animation.NTThemeAnimations"/>).
    /// </summary>
    internal virtual Rectangle? NTPopupAnchor
        => _ntPopup?.Owner is { IsDisposed: false, IsHandleCreated: true } owner && owner != this && owner.ParentInternal is not null
            ? owner.RectangleToScreen(new Rectangle(Point.Empty, owner.ClientSize))
            : null;

    /// <summary>
    ///  The theme animation played when this top-level control is shown (docs/THEMES.md): "ToolTip.Show" for tooltips,
    ///  "Dropdown.Open" for other popups, overridden by menus and forms; <see langword="null"/> for none.
    /// </summary>
    internal virtual string? NTThemeShowAnimationName => _ntPopup is { } popup
        ? popup.Options.Kind == PlatformWindowKind.Tooltip ? Animation.NTThemeAnimations.ToolTipShow : Animation.NTThemeAnimations.DropdownOpen
        : null;

    /// <summary>
    ///  The theme animation played by the ghost of this top-level control when it is hidden or closed (docs/THEMES.md):
    ///  "ToolTip.Hide" for tooltips, "Dropdown.Close" for other popups, overridden by menus and forms.
    /// </summary>
    internal virtual string? NTThemeCloseAnimationName => _ntPopup is { } popup
        ? popup.Options.Kind == PlatformWindowKind.Tooltip ? Animation.NTThemeAnimations.ToolTipHide : Animation.NTThemeAnimations.DropdownClose
        : null;

    public void BringToFront()
    {
        if (_parent is not null)
        {
            _parent.Controls.SetChildIndex(this, 0);
        }
        else if (_ntWindow is { } window && Visible)
        {
            if (NTCanActivate)
            {
                window.Window.Activate();
            }
            else
            {
                window.Window.Show(activate: false);
            }
        }
    }

    public void SendToBack()
    {
        _parent?.Controls.SetChildIndex(this, -1);
    }

    /// <summary>Repaints after a change of the z-order of the children.</summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected void UpdateZOrder() => _parent?.UpdateChildZOrder(this);

    private void UpdateChildZOrder(Control control) => control.NTInvalidateInParent();

    // ---------------------------------------------------------------------------------------------------------
    // Painting
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Set while painting failed with an exception: the control is drawn with a red cross.</summary>
    internal bool NTPaintFailed { get; set; }

    /// <summary>Paint even when not visible (used by <see cref="DrawToBitmap"/>).</summary>
    internal bool NTPaintingHidden { get; private set; }

    /// <summary>Whether painting is suspended (BeginUpdate/WM_SETREDRAW false).</summary>
    internal bool NTIsUpdating => IsUpdating();

    /// <summary>Paints the non-client area. The graphics is translated to the top-left of the bounds.</summary>
    internal virtual void NTPaintNonClient(Graphics g)
    {
    }

    /// <summary>Paints the client area: background, then foreground (or the red cross after a failure).</summary>
    internal void NTPaintClient(PaintEventArgs e)
    {
        if (NTPaintFailed)
        {
            NTPainter.PaintException(e.Graphics, ClientRectangle);
            return;
        }

        _ntPaintedHalo = null;

        // The controls of a window are painted on one Graphics, where Windows Forms gives each its own: what this one
        // leaves set (PageUnit, an open container, a mode...) must not reach the others or the window frame.
        Drawing.Drawing2D.GraphicsState state = e.Graphics.Save();
        try
        {
            NTPaintClientCore(e);
        }
        finally
        {
            e.Graphics.Restore(state);
        }

        if (_ntPaintedHalo != NTHalo)
        {
            // Raised, pressed or disabled since the last time: what is around the control shows it too.
            NTInvalidateInParent();
            NTHalo = _ntPaintedHalo;
            NTInvalidateInParent();
            if (NTTopLevel is { } window)
            {
                window.HaloChanged = true;
            }
        }
    }

    /// <summary>How far the shadows of the control, or of the ones inside it, can reach past its bounds.</summary>
    internal int NTHaloReach => Math.Max(NTPane?.Reach ?? 0, NTHalo?.Reach ?? (ChildControls is { Count: > 0 } ? System.Windows.Forms.NTHalo.MaxReach : 0));

    // Set by the control while it paints itself as a raised part.
    private NTHalo? _ntPaintedHalo;

    /// <summary>The shadows the control casts on its surroundings, as it was painted last; null without.</summary>
    internal NTHalo? NTHalo { get; private set; }

    /// <summary>The control painted itself as this theme part: its outer shadows continue around it.</summary>
    internal void NTSetPaintedHalo(string className, int part, int state, Rectangle bounds)
        => _ntPaintedHalo = System.Windows.Forms.NTHalo.Of(className, part, state, bounds);

    private void NTPaintClientCore(PaintEventArgs e)
    {
        if (!GetStyle(ControlStyles.UserPaint) && NTPaintNativeClient(e))
        {
            return;
        }

        if (!GetStyle(ControlStyles.Opaque))
        {
            Drawing.Drawing2D.GraphicsState state = e.Graphics.Save();
            OnPaintBackground(e);
            e.Graphics.Restore(state);
        }

        OnPaint(e);
    }

    /// <summary>
    ///  Whether the control has the themed border of edit controls, which themes with inset fields draw as a well
    ///  (<see cref="NTBorders.PaintWell"/>).
    /// </summary>
    internal virtual bool NTIsWell => false;

    /// <summary>Paints the edge of the well over the painted control, in window coordinates.</summary>
    internal virtual void NTPaintWell(Graphics g)
        => NTBorders.PaintWell(g, new Rectangle(Point.Empty, Size), Enabled, focused: false, hot: false, ParentInternal?.BackColor ?? SystemColors.Control);

    /// <summary>Whether <see cref="NTPaintAfterChildren"/> must be called after the children are painted.</summary>
    internal virtual bool NTPaintsAfterChildren => false;

    internal virtual void NTPaintAfterChildren(PaintEventArgs e)
    {
    }

    /// <summary>
    ///  The scroll bars whose overlay indicator is drawn over this control's client area, above the children
    ///  (<see cref="NTScrollBar.AttachOverlay"/>; painted by <see cref="NTPainter"/> with overlay scroll bars).
    /// </summary>
    internal List<NTScrollBar>? NTOverlayScrollBars { get; set; }

    /// <summary>
    ///  Layout metrics changed (theme or <see cref="Application.ScrollBarMode"/> change), before the non-client area is
    ///  updated: controls that cache metric-dependent layout (scroll bar visibility...) recompute it.
    /// </summary>
    internal virtual void NTOnMetricsChanged()
    {
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnPrint(PaintEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        OnPaintBackground(e);
        OnPaint(e);
    }

    internal void PaintBackground(PaintEventArgs e, Rectangle rectangle) =>
        PaintBackground(e, rectangle, BackColor, Point.Empty);

    internal void PaintBackground(PaintEventArgs e, Rectangle rectangle, Color backColor, Point scrollOffset = default)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (NTPane is not null)
        {
            // The glass is there already (NTPainter).
            if (BackgroundImage is null)
            {
                return;
            }

            backColor = Color.Transparent;
        }

        bool renderColorTransparent = RenderColorTransparent(backColor);

        // Transparent areas need no work: the parent painted below in the same surface.
        if (BackgroundImage is not null && !SystemInformation.HighContrast)
        {
            bool imageIsTransparent = ControlPaint.IsImageTransparent(BackgroundImage);
            Point scrollLocation = scrollOffset;
            if (this is ScrollableControl scrollControl && scrollLocation != Point.Empty)
            {
                scrollLocation = scrollControl.AutoScrollPosition;
            }

            if (imageIsTransparent && !renderColorTransparent)
            {
                PaintBackColor(e, rectangle, backColor);
            }

            ControlPaint.DrawBackgroundImage(
                e.GraphicsInternal,
                BackgroundImage,
                renderColorTransparent ? Color.Transparent : backColor,
                BackgroundImageLayout,
                ClientRectangle,
                rectangle,
                scrollLocation,
                RightToLeft);
        }
        else if (!renderColorTransparent || backColor.A > 0)
        {
            PaintBackColor(e, rectangle, backColor);
        }
    }

    /// <summary>Nothing to do in WinForms-NT: the parent has already painted below this control.</summary>
    internal void PaintTransparentBackground(PaintEventArgs e, Rectangle rectangle, Region? transparentRegion = null)
    {
        if (ParentInternal is null)
        {
            using SolidBrush brush = new(NTTheme.Resolve(SystemColors.Control));
            e.Graphics.FillRectangle(brush, rectangle);
        }
    }

    private static void PaintBackColor(PaintEventArgs e, Rectangle rectangle, Color backColor)
    {
        if (backColor.IsFullyTransparent())
        {
            return;
        }

        using var brush = backColor.GetCachedSolidBrushScope();
        e.Graphics.FillRectangle(brush, rectangle);
    }

    /// <summary>Not used: the whole tree is always double buffered.</summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.ControlDoubleBufferedDescr))]
    protected virtual bool DoubleBuffered
    {
        get => GetStyle(ControlStyles.OptimizedDoubleBuffer);
        set
        {
            if (value != DoubleBuffered)
            {
                SetStyle(value ? ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint : ControlStyles.OptimizedDoubleBuffer, value);
            }
        }
    }

    internal bool DoubleBufferingEnabled => true;

    public void Invalidate(Region? region) => Invalidate(region, invalidateChildren: false);

    public void Invalidate(Region? region, bool invalidateChildren)
    {
        if (region is null)
        {
            Invalidate(invalidateChildren);
            return;
        }

        RectangleF bounds;
        using (Bitmap scratch = new(1, 1))
        using (Graphics g = Graphics.FromImage(scratch))
        {
            bounds = region.GetBounds(g);
        }

        Invalidate(Rectangle.Ceiling(bounds), invalidateChildren);
    }

    public void Invalidate() => Invalidate(invalidateChildren: false);

    public void Invalidate(bool invalidateChildren)
    {
        if (!IsHandleCreated)
        {
            return;
        }

        NTInvalidateClient(new Rectangle(Point.Empty, Size), window: true);
        NotifyInvalidate(ClientRectangle);
    }

    public void Invalidate(Rectangle rc) => Invalidate(rc, invalidateChildren: false);

    public void Invalidate(Rectangle rc, bool invalidateChildren)
    {
        if (rc.IsEmpty)
        {
            Invalidate(invalidateChildren);
            return;
        }

        if (!IsHandleCreated)
        {
            return;
        }

        NTInvalidateClient(rc, window: false);
        NotifyInvalidate(rc);
    }

    /// <summary>Invalidates the non-client area (borders, scrollbars).</summary>
    internal void NTInvalidateNonClient() => NTInvalidateClient(new Rectangle(Point.Empty, Size), window: true);

    /// <summary>Repaints a rectangle in window coordinates (a part of the non-client area) without raising Invalidated.</summary>
    internal void NTInvalidateWindow(Rectangle windowRect) => NTInvalidateClient(windowRect, window: true);

    /// <summary>
    ///  Repaints part of the client area (all of it when <paramref name="rect"/> is null) without raising Invalidated: what
    ///  a native control's own repainting did (RichEdit), as opposed to Control.Invalidate.
    /// </summary>
    internal void NTRepaintClient(Rectangle? rect) => NTInvalidateClient(rect ?? new Rectangle(Point.Empty, ClientSize), window: false);

    private void NTInvalidateClient(Rectangle rect, bool window)
    {
        if (!NTIsVisibleOnScreen || NTTopLevel is not { } topLevel)
        {
            return;
        }

        if (NTScrollLayer.Defer(() => NTInvalidateClient(rect, window)))
        {
            // A band of the scroll layer is being painted: the controls are at a virtual position.
            return;
        }

        Rectangle surface = window ? NTWindowToSurface(rect) : NTClientToSurface(rect);
        Rectangle limit = window
            ? new Rectangle(NTWindowOriginOnSurface, Size)
            : new Rectangle(NTClientOriginOnSurface, ClientSize);
        surface.Intersect(limit);
        if (NTScrollLayer.Current is not null)
        {
            // Before the clipping by the ancestors: the scroll layer keeps content outside the viewport.
            bool whole = rect.Contains(window ? new Rectangle(Point.Empty, Size) : new Rectangle(Point.Empty, ClientSize));
            NTScrollLayer.OnInvalidated(this, surface, whole, inParent: false);
        }

        topLevel.Invalidate(Animation.NTControlVisual.ActiveCount > 0
            ? Animation.NTControlVisual.MapInvalidation(this, surface, includeSelf: true)
            : NTClipToAncestors(surface));
    }

    /// <summary>Paints the invalid areas of the window now.</summary>
    public void Update() => NTTopLevel?.Paint();

    /// <summary>Draws the control and its children into <paramref name="bitmap"/>.</summary>
    public void DrawToBitmap(Bitmap bitmap, Rectangle targetBounds)
    {
        ArgumentNullException.ThrowIfNull(bitmap);
        if (targetBounds.Width <= 0 || targetBounds.Height <= 0 || targetBounds.X < 0 || targetBounds.Y < 0)
        {
            throw new ArgumentException(null, nameof(targetBounds));
        }

        if (!IsHandleCreated)
        {
            CreateHandle();
        }

        using Graphics g = Graphics.FromImage(bitmap);
        Rectangle clip = new(targetBounds.Location, new Size(Math.Min(Width, targetBounds.Width), Math.Min(Height, targetBounds.Height)));
        bool hidden = !Visible;
        NTPaintingHidden = hidden;
        try
        {
            // Paint the tree as if this control were at the top-left of targetBounds.
            NTPane?.Paint(g, new Rectangle(targetBounds.Location, Size), behind: false);
            NTPainter.PaintTree(this, g, targetBounds.Location, clip, 1f);
        }
        finally
        {
            NTPaintingHidden = false;
        }
    }

    /// <summary>
    ///  Creates a graphics that draws on the control's client area in the window's back buffer. What is drawn
    ///  replaces what is on screen until the area is painted again.
    /// </summary>
    public Graphics CreateGraphics()
    {
        if (CheckForIllegalCrossThreadCalls && InvokeRequired)
        {
            throw new InvalidOperationException(string.Format(SR.IllegalCrossThreadCall, Name));
        }

        return CreateGraphicsInternal();
    }

    internal Graphics CreateGraphicsInternal()
    {
        if (NTTopLevel is { } window && NTIsVisibleOnScreen)
        {
            Graphics g = window.CreateSurfaceGraphics();
            Point origin = NTClientOriginOnSurface;
            Rectangle clip = NTClipToAncestors(new Rectangle(origin, ClientSize));
            g.SetClip(clip);
            g.TranslateTransform(origin.X, origin.Y);
            if (GetState(States.Mirrored))
            {
                // A mirrored window: x grows from the right edge of the client area (see NTMirror).
                g.TranslateTransform(_clientWidth, 0);
                g.ScaleTransform(-1, 1);
                NTMirror.OnMirroredGraphics();
            }

            return g;
        }

        // Not on screen: a graphics on a scratch surface, good for measuring.
        Bitmap scratch = new(Math.Max(1, _clientWidth), Math.Max(1, _clientHeight), PixelFormat.Format32bppArgb);
        return Graphics.FromImage(scratch);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Device and DPI
    // ---------------------------------------------------------------------------------------------------------

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Always)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int DeviceDpi => DeviceDpiInternal;


    // ---------------------------------------------------------------------------------------------------------
    // Disposal
    // ---------------------------------------------------------------------------------------------------------

    protected override void Dispose(bool disposing)
    {
        if (Properties?.TryGetValue(s_contextMenuStripProperty, out ContextMenuStrip? menu) == true)
        {
            menu.Disposed -= DetachContextMenuStrip;
        }

        ReflectParent = null;

        if (disposing)
        {
            if (GetState(States.Disposing))
            {
                return;
            }

            if (GetState(States.CreatingHandle))
            {
                throw new InvalidOperationException(string.Format(SR.ClosingWhileCreatingHandle, "Dispose"));
            }

            SetState(States.Disposing, true);
            SuspendLayout();
            try
            {
                ResetBindings();

                if (IsHandleCreated)
                {
                    if (NTHaloReach > 0)
                    {
                        // With the shadow around the control: the parent only repaints its bounds.
                        NTInvalidateInParent();
                    }

                    DestroyHandle();
                }

                _parent?.Controls.Remove(this);

                if (ChildControls is { } children)
                {
                    for (int i = 0; i < children.Count; i++)
                    {
                        Control child = children[i];
                        child._parent = null;
                        child.Dispose();
                    }

                    ChildControls = null;
                }

                ClearDpiFonts();
                base.Dispose(disposing);
            }
            finally
            {
                ResumeLayout(false);
                SetState(States.Disposing, false);
                SetState(States.Disposed, true);
            }
        }
        else
        {
            base.Dispose(disposing);
        }
    }
}
