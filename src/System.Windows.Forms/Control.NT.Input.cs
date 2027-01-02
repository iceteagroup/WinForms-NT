// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace System.Windows.Forms;

// Input, focus, capture and cross-thread invocation of Control, driven by NTTopLevelWindow instead of window messages.
public partial class Control
{
    // ---------------------------------------------------------------------------------------------------------
    // Global input state
    // ---------------------------------------------------------------------------------------------------------

    public static Keys ModifierKeys => (NTPlatform.IsInitialized ? NTPlatform.Current.GetModifierKeys() : Keys.None) | SendKeys.PressedModifiers | NTSyntheticInput.Modifiers;

    public static MouseButtons MouseButtons => (NTPlatform.IsInitialized ? NTPlatform.Current.GetMouseButtons() : MouseButtons.None) | NTSyntheticInput.Buttons;

    public static Point MousePosition => NTSyntheticInput.Position ?? (NTPlatform.IsInitialized ? NTPlatform.Current.GetCursorPosition() : Point.Empty);

    /// <summary>
    ///  Gets the device behind the last pointer input: <see cref="PointerSource.Touch"/> after a finger, also in the
    ///  <see cref="Click"/> and <see cref="DoubleClick"/> handlers it caused (their arguments carry no source),
    ///  <see cref="PointerSource.Mouse"/> after a mouse or a touchpad (WinForms-NT, docs/TOUCH-GESTURES.md).
    /// </summary>
    public static PointerSource LastPointerSource => NTPointerInput.Last;

    public static bool IsKeyLocked(Keys keyVal)
    {
        if (keyVal is Keys.Insert or Keys.NumLock or Keys.CapsLock or Keys.Scroll)
        {
            return NTPlatform.Current.IsKeyLocked(keyVal);
        }

        throw new NotSupportedException(SR.ControlIsKeyLockedNumCapsScrollLockKeysSupportedOnly);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Capture
    // ---------------------------------------------------------------------------------------------------------

    [SRCategory(nameof(SR.CatBehavior))]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlCaptureDescr))]
    public bool Capture
    {
        get => NTWindowManager.CaptureControl == this;
        set
        {
            if (Capture == value)
            {
                return;
            }

            if (value)
            {
                if (IsHandleCreated)
                {
                    NTWindowManager.SetCapture(this);
                }
            }
            else
            {
                NTWindowManager.SetCapture(null);
            }
        }
    }

    internal void NTOnCaptureLost() => OnMouseCaptureChanged(EventArgs.Empty);

    // ---------------------------------------------------------------------------------------------------------
    // Mouse
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Whether mouse input reaches this control (it is enabled, as are its ancestors).</summary>
    internal bool NTCanReceiveMouse
    {
        get
        {
            for (Control? c = this; c is not null; c = c._parent)
            {
                if (!c.GetState(States.Enabled))
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>Whether the mouse goes through this control to the controls below it.</summary>
    internal virtual bool NTIsMouseTransparent => false;

    /// <summary>
    ///  Whether this visible control is entirely covered by a sibling that the window manager neither paints nor
    ///  hit-tests (the MDI children under the active tab of a tabbed MDI client).
    /// </summary>
    internal virtual bool NTIsObscured => false;

    /// <summary>Whether MouseHover has been raised since the mouse entered the control.</summary>
    internal bool NTHoverFired { get; private set; }

    internal void NTOnMouseEnter()
    {
        NTHoverFired = false;
        OnMouseEnter(EventArgs.Empty);
    }

    internal void NTOnMouseLeave()
    {
        NTHoverFired = false;
        OnMouseLeave(EventArgs.Empty);
    }

    internal void NTOnMouseHover()
    {
        NTHoverFired = true;
        OnMouseHover(EventArgs.Empty);
    }

    internal virtual void NTOnMouseMove(Point location)
    {
        OnMouseMove(new MouseEventArgs(MouseButtons, 0, location));
    }

    /// <summary>
    ///  The control the mouse press being dispatched goes to (<see cref="NTDispatchMouseDown"/>), and whether its focus
    ///  was asked for during that press: a control that takes the focus itself before the base mouse down (a text box,
    ///  a date picker...) must not have it asked for a second time, which would raise <see cref="Validating"/> twice
    ///  when the validation refuses it. The focus requests of other controls during the press do not count (a
    ///  Validating handler that puts the focus back on its own control).
    /// </summary>
    [ThreadStatic]
    private static Control? t_ntMouseDownControl;

    [ThreadStatic]
    private static bool t_ntMouseDownAskedFocus;

    /// <summary>Dispatches a mouse press: one focus request per press, whoever makes it (the control or the base).</summary>
    internal void NTDispatchMouseDown(Point location, MouseButtons button, int clicks)
    {
        Control? previousControl = t_ntMouseDownControl;
        bool previousAsked = t_ntMouseDownAskedFocus;
        t_ntMouseDownControl = this;
        t_ntMouseDownAskedFocus = false;
        try
        {
            NTOnMouseDown(location, button, clicks);
        }
        finally
        {
            t_ntMouseDownControl = previousControl;
            t_ntMouseDownAskedFocus = previousAsked;
        }
    }

    internal virtual void NTOnMouseDown(Point location, MouseButtons button, int clicks)
    {
        // Equivalent of WM_xBUTTONDOWN/WM_xBUTTONDBLCLK + WmMouseDown.
        int released = NTTopLevelWindow.ReleasesSeen;
        SetState(States.MousePressed, true);

        // A control that already asked for the focus in this press (and was refused by a Validating handler) is not
        // asked again: Windows Forms validates once per attempt to move the focus.
        bool askedAlready = t_ntMouseDownControl == this && t_ntMouseDownAskedFocus;
        if (!askedAlready && button == MouseButtons.Left && GetStyle(ControlStyles.Selectable) && GetStyle(ControlStyles.UserMouse) && !Focused)
        {
            Focus();
        }
        else if (!askedAlready && button == MouseButtons.Left && GetStyle(ControlStyles.Selectable) && !Focused && CanFocus)
        {
            // Native controls (now managed) took the focus in their window procedure.
            Focus();
        }

        // The button went up while the focus changed (a handler showed a dialog). By what this thread was told, as
        // Win32's GetKeyState has it: the button itself may be up already after a quick click, whose release is yet to
        // be delivered.
        if (IsDisposed || released != NTTopLevelWindow.ReleasesSeen)
        {
            return;
        }

        if (!GetExtendedState(ExtendedStates.MaintainsOwnCaptureMode))
        {
            Capture = true;
        }

        if (clicks > 1 && GetStyle(ControlStyles.StandardDoubleClick))
        {
            SetState(States.DoubleClickFired, true);
        }

        if (Enabled)
        {
            OnMouseDown(new MouseEventArgs(button, Math.Min(clicks, 2), location));
        }
    }

    internal virtual void NTOnMouseUp(Point location, MouseButtons button)
    {
        // Equivalent of WM_xBUTTONUP + WmMouseUp.
        int clicks = GetState(States.DoubleClickFired) ? 2 : 1;
        try
        {
            bool fireClick = _controlStyle.HasFlag(ControlStyles.StandardClick)
                && GetState(States.MousePressed)
                && !IsDisposed
                && ClientRectangle.Contains(location)
                && NTIsTopMostAt(location);

            if (fireClick && !ValidationCancelled)
            {
                if (!GetState(States.DoubleClickFired))
                {
                    OnClick(new MouseEventArgs(button, clicks, location));
                    OnMouseClick(new MouseEventArgs(button, clicks, location));
                }
                else
                {
                    OnDoubleClick(new MouseEventArgs(button, 2, location));
                    OnMouseDoubleClick(new MouseEventArgs(button, 2, location));
                }
            }

            if (!IsDisposed)
            {
                OnMouseUp(new MouseEventArgs(button, clicks, location));
            }
        }
        finally
        {
            SetState(States.DoubleClickFired, false);
            SetState(States.MousePressed, false);
            SetState(States.ValidationCancelled, false);
            Capture = false;
        }

        if (button == MouseButtons.Right && !IsDisposed && ClientRectangle.Contains(location))
        {
            NTOnContextMenu(location, keyboardActivated: false);
        }
    }

    /// <summary>Whether this control is the one hit at <paramref name="clientPoint"/> (no other window above it).</summary>
    private bool NTIsTopMostAt(Point clientPoint)
    {
        if (NTTopLevel is not { } window)
        {
            return true;
        }

        Point surfacePoint = NTClientToSurface(clientPoint);
        if (Animation.NTControlVisual.ActiveCount > 0)
        {
            // Where the point is drawn (through the transforms of the animated control and its ancestors).
            surfacePoint = Animation.NTControlVisual.TransformSurfacePoint(this, surfacePoint);
        }

        Control? hit = window.HitTest(surfacePoint, out _);
        return hit == this;
    }

    /// <summary>Raises MouseWheel. Returns whether the event was handled (otherwise it bubbles to the parent).</summary>
    internal virtual bool NTOnMouseWheel(Point location, int deltaX, int deltaY)
    {
        if (deltaY == 0)
        {
            return false;
        }

        HandledMouseEventArgs e = new(MouseButtons.None, 0, location, deltaY);
        OnMouseWheel(e);
        return e.Handled || NTHandlesMouseWheel;
    }

    /// <summary>Whether the control scrolls on its own when it receives the mouse wheel (so it does not bubble).</summary>
    internal virtual bool NTHandlesMouseWheel => false;

    // Per type: whether it has wheel code of its own (an OnMouseWheel or NTOnMouseWheel other than Control's and
    // ScrollableControl's), for NTMayTakeWheel.
    private static readonly Dictionary<Type, bool> s_ownWheelCode = [];

    /// <summary>
    ///  Whether the wheel over this control may stop at it rather than go on to the scrollable control around it: it
    ///  scrolls itself, or handles the wheel (a MouseWheel handler, wheel code of its own). The remote client predicts
    ///  a wheel scroll of a panel only where no such control is (RemoteWindow's scroll regions); a control that says
    ///  yes but passes the wheel on only costs that prediction.
    /// </summary>
    internal bool NTMayTakeWheel
    {
        get
        {
            if (Events[s_mouseWheelEvent] is not null || NTHasOwnWheelCode)
            {
                return true;
            }

            return this is not ScrollableControl && (NTHandlesMouseWheel
                || NTCanScrollFurther(true, true) == true || NTCanScrollFurther(true, false) == true
                || NTCanScrollFurther(false, true) == true || NTCanScrollFurther(false, false) == true);
        }
    }

    /// <summary>Whether the control zooms with Ctrl+wheel (or the wheel): two fingers pinching over it zoom it.</summary>
    internal virtual bool NTZoomsWithWheel => false;

    /// <summary>
    ///  Whether a pinch's Ctrl+wheel notches go to this control (NTTouchInput): it zooms with them
    ///  (<see cref="NTZoomsWithWheel"/>), or it may (a MouseWheel handler, an application's override of OnMouseWheel).
    ///  A control that only scrolls with the wheel does not get them: a pinch never scrolls.
    /// </summary>
    internal bool NTTakesPinch
    {
        get
        {
            if (NTZoomsWithWheel || Events[s_mouseWheelEvent] is not null)
            {
                return true;
            }

            // An override outside Windows Forms (the framework's own controls say NTZoomsWithWheel).
            return new Action<MouseEventArgs>(OnMouseWheel).Method.DeclaringType?.Assembly != typeof(Control).Assembly;
        }
    }

    /// <summary>Whether the control's type overrides OnMouseWheel or NTOnMouseWheel beyond Control and ScrollableControl.</summary>
    internal bool NTHasOwnWheelCode
    {
        get
        {
            Type type = GetType();
            lock (s_ownWheelCode)
            {
                if (s_ownWheelCode.TryGetValue(type, out bool known))
                {
                    return known;
                }
            }

            // A delegate binds the override the type has (no reflection lookup: safe when trimmed).
            Type? wheel = new Action<MouseEventArgs>(OnMouseWheel).Method.DeclaringType;
            Type? ntWheel = new Func<Point, int, int, bool>(NTOnMouseWheel).Method.DeclaringType;
            bool own = !(wheel == typeof(Control) || wheel == typeof(ScrollableControl))
                || !(ntWheel == typeof(Control) || ntWheel == typeof(ScrollableControl));
            lock (s_ownWheelCode)
            {
                s_ownWheelCode[type] = own;
            }

            return own;
        }
    }

    /// <summary>
    ///  Whether the control edits text when it has the focus (an editable TextBox, the edit field of a ComboBox...):
    ///  touch platforms show their on-screen keyboard (<see cref="Platform.IPlatformWindow.SetTextEditing"/>).
    /// </summary>
    internal virtual bool NTAcceptsTextEditing => false;

    /// <summary>
    ///  Whether a finger dragged on the control scrolls it (touch platforms send the drag as wheel events, see
    ///  <see cref="NTTopLevelWindow.GetTouchPanTarget"/>): the control can scroll on an axis, in a direction
    ///  (<see cref="NTCanScrollFurther"/>). For a control that does not say (<see langword="null"/>), the controls that
    ///  scroll on the wheel and the controls with a visible <see cref="ScrollBar"/> child.
    /// </summary>
    internal virtual bool NTTouchScrolls
    {
        get
        {
            bool unknown = false;
            for (int i = 0; i < 4; i++)
            {
                switch (NTCanScrollFurther(vertical: i < 2, forward: (i & 1) == 0))
                {
                    case true:
                        return true;
                    case null:
                        unknown = true;
                        break;
                }
            }

            if (!unknown)
            {
                return false;
            }

            if (NTHandlesMouseWheel)
            {
                return true;
            }

            if (ChildControls is { } children)
            {
                for (int i = 0; i < children.Count; i++)
                {
                    if (children[i] is ScrollBar { Visible: true })
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }

    /// <summary>
    ///  Whether the control can scroll its content further on an axis (<paramref name="vertical"/>) in a direction
    ///  (<paramref name="forward"/>: towards the end, down or right): <see langword="false"/> when it is at the end
    ///  in that direction or does not scroll on that axis, <see langword="null"/> when the control does not say (it
    ///  gets the wheel and decides, as before). Scroll chaining (<see cref="NTTopLevelWindow.ScrollChain"/>: touch pans
    ///  and flings on every platform, the wheel in the browser) skips the controls that answer <see langword="false"/>,
    ///  so the movement goes to the nearest ancestor that can still scroll. By default, from a visible
    ///  <see cref="ScrollBar"/> child of that axis (DataGridView), else <see langword="null"/>.
    /// </summary>
    internal virtual bool? NTCanScrollFurther(bool vertical, bool forward)
    {
        if (ChildControls is { } children)
        {
            for (int i = 0; i < children.Count; i++)
            {
                if (children[i] is ScrollBar { Visible: true } bar && (bar is VScrollBar) == vertical)
                {
                    return bar.Enabled && (forward ? bar.Value < bar.Maximum - bar.LargeChange + 1 : bar.Value > bar.Minimum);
                }
            }
        }

        return null;
    }

    /// <summary>
    ///  <see cref="NTCanScrollFurther"/> at a point of the client area, for a control that scrolls different parts of its
    ///  content there (the lanes of a board).
    /// </summary>
    internal virtual bool? NTCanScrollFurtherAt(Point location, bool vertical, bool forward) => NTCanScrollFurther(vertical, forward);

    /// <summary>
    ///  For controls that scroll by lines (list items, tree rows, text lines): the height in pixels of the line that
    ///  <c>120 / SystemInformation.MouseWheelScrollLines</c> wheel units scroll, so that a finger moves the content
    ///  by whole lines as far as it moved (<see cref="NTTopLevelWindow.TouchPan"/>). 0 (the default) for controls
    ///  that take one wheel unit per pixel.
    /// </summary>
    internal virtual int NTTouchLineHeight(bool vertical) => 0;

    /// <summary>
    ///  How the control scrolls its own content, for the remote client to scroll it before the server answers (RemoteWindow's
    ///  scroll regions); <see langword="null"/> when the server alone knows. A <see cref="ScrollableControl"/> does not say
    ///  it here (<see cref="ScrollableControl.NTScrollState"/>).
    /// </summary>
    internal virtual NTScrollArea? NTScrollArea => null;

    /// <summary>
    ///  The areas of a control that scrolls several parts of its content on their own (the lanes of a board), the one
    ///  around the others first: <see cref="NTScrollArea"/> for the controls with one.
    /// </summary>
    internal virtual IEnumerable<NTScrollArea> NTScrollAreas => NTScrollArea is { } area ? [area] : [];

    /// <summary>
    ///  The scroll bars the user can drag, each with the origin of its bounds on the surface: what the remote client needs
    ///  to move a thumb before the server answers.
    /// </summary>
    internal virtual IEnumerable<(NTScrollBar Bar, Point Origin)> NTDragBars => [];

    /// <summary>
    ///  Whether the wheel does to this control what the library's code does: no MouseWheel handler, and no override of
    ///  OnMouseWheel by the application.
    /// </summary>
    internal bool NTHasLibraryWheel
        => Events[s_mouseWheelEvent] is null && new Action<MouseEventArgs>(OnMouseWheel).Method.DeclaringType?.Assembly == typeof(Control).Assembly;

    /// <summary>Whether a finger on the control drags it or a part of it (scroll bars, sliders, splitters) instead of scrolling.</summary>
    internal virtual bool NTIsTouchDragged => false;

    /// <summary>Whether the control shows a menu on a right click without a <see cref="ContextMenuStrip"/>.</summary>
    internal virtual bool NTHasBuiltInContextMenu => false;

    internal virtual void NTOnNonClientMouseMove(Point windowLocation)
    {
    }

    internal virtual void NTOnNonClientMouseDown(Point windowLocation, MouseButtons button, int clicks)
    {
        if (button == MouseButtons.Left && GetStyle(ControlStyles.Selectable) && CanFocus && !Focused)
        {
            Focus();
        }
    }

    internal virtual void NTOnNonClientMouseUp(Point windowLocation, MouseButtons button)
    {
    }

    /// <summary>The cursor over the non-client area, or <see langword="null"/> for the default.</summary>
    internal virtual Cursor? NTGetNonClientCursor(Point windowLocation) => null;

    /// <summary>Shows the context menu (WM_CONTEXTMENU), from a right click or Shift+F10/Apps key.</summary>
    internal virtual void NTOnContextMenu(Point clientLocation, bool keyboardActivated)
    {
        for (Control? c = this; c is not null; c = c._parent)
        {
            if (c.Properties.TryGetValue(s_contextMenuStripProperty, out ContextMenuStrip? contextMenuStrip) && contextMenuStrip is not null)
            {
                Point point = keyboardActivated ? new Point(c.Width / 2, c.Height / 2) : c.PointToClient(PointToScreen(clientLocation));
                contextMenuStrip.ShowInternal(c, point, keyboardActivated);
                return;
            }
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Keyboard
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Set by KeyDown handlers through <see cref="KeyEventArgs.SuppressKeyPress"/>.</summary>
    internal bool NTSuppressKeyPress { get; set; }

    /// <summary>The default handling of a key that no handler processed (what DefWndProc did for native controls).</summary>
    internal virtual void NTDefaultKeyDown(KeyEventArgs e)
    {
        if (e.KeyData is (Keys.F10 | Keys.Shift) or Keys.Apps)
        {
            NTOnContextMenu(Point.Empty, keyboardActivated: true);
        }
    }

    internal virtual void NTDefaultKeyUp(KeyEventArgs e)
    {
    }

    internal virtual void NTDefaultKeyPress(KeyPressEventArgs e)
    {
    }

    /// <summary>IME composition text in progress.</summary>
    internal virtual void NTOnTextComposition(string text, int cursor, int selectionLength)
    {
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public virtual bool PreProcessMessage(ref Message msg)
    {
        bool result;
        if (msg.Msg is Message.WM_KEYDOWN or Message.WM_SYSKEYDOWN)
        {
            if (!GetExtendedState(ExtendedStates.UiCues))
            {
                ProcessUICues(ref msg);
            }

            Keys keyData = (Keys)(nint)msg.WParam | ModifierKeys;
            if (ProcessCmdKey(ref msg, keyData))
            {
                result = true;
            }
            else if (IsInputKey(keyData))
            {
                SetExtendedState(ExtendedStates.InputKey, true);
                result = false;
            }
            else
            {
                result = ProcessDialogKey(keyData);
            }
        }
        else if (msg.Msg is Message.WM_CHAR or Message.WM_SYSCHAR)
        {
            if (msg.Msg == Message.WM_CHAR && IsInputChar((char)(nint)msg.WParam))
            {
                SetExtendedState(ExtendedStates.InputChar, true);
                result = false;
            }
            else
            {
                result = ProcessDialogChar((char)(nint)msg.WParam);
            }
        }
        else
        {
            result = false;
        }

        return result;
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public PreProcessControlState PreProcessControlMessage(ref Message msg) => PreProcessControlMessageInternal(null, ref msg);

    internal static PreProcessControlState PreProcessControlMessageInternal(Control? target, ref Message message)
    {
        target ??= FromChildHandle(message.HWnd);
        if (target is null)
        {
            return PreProcessControlState.MessageNotNeeded;
        }

        target.SetExtendedState(ExtendedStates.InputKey, false);
        target.SetExtendedState(ExtendedStates.InputChar, false);
        target.SetExtendedState(ExtendedStates.UiCues, true);

        try
        {
            Keys keyData = (Keys)(nint)message.WParam | ModifierKeys;

            if (message.Msg is Message.WM_KEYDOWN or Message.WM_SYSKEYDOWN)
            {
                target.ProcessUICues(ref message);

                PreviewKeyDownEventArgs args = new(keyData);
                target.OnPreviewKeyDown(args);

                if (args.IsInputKey)
                {
                    return PreProcessControlState.MessageNeeded;
                }
            }

            PreProcessControlState state = PreProcessControlState.MessageNotNeeded;

            if (!target.PreProcessMessage(ref message))
            {
                if (message.Msg is Message.WM_KEYDOWN or Message.WM_SYSKEYDOWN)
                {
                    if (target.GetExtendedState(ExtendedStates.InputKey) || target.IsInputKey(keyData))
                    {
                        state = PreProcessControlState.MessageNeeded;
                    }
                }
                else if (message.Msg is Message.WM_CHAR or Message.WM_SYSCHAR)
                {
                    if (target.GetExtendedState(ExtendedStates.InputChar) || target.IsInputChar((char)(nint)message.WParam))
                    {
                        state = PreProcessControlState.MessageNeeded;
                    }
                }
            }
            else
            {
                state = PreProcessControlState.MessageProcessed;
            }

            return state;
        }
        finally
        {
            target.SetExtendedState(ExtendedStates.UiCues, false);
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected internal virtual bool ProcessKeyMessage(ref Message m) =>
        (_parent is not null && _parent.ProcessKeyPreview(ref m)) || ProcessKeyEventArgs(ref m);

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual bool ProcessKeyEventArgs(ref Message m)
    {
        if (m.Msg is Message.WM_CHAR or Message.WM_SYSCHAR)
        {
            KeyPressEventArgs kpe = new((char)(nint)m.WParam);
            OnKeyPress(kpe);
            m.WParam = kpe.KeyChar;
            return kpe.Handled;
        }

        KeyEventArgs ke = new((Keys)(nint)m.WParam | ModifierKeys);
        if (m.Msg is Message.WM_KEYDOWN or Message.WM_SYSKEYDOWN)
        {
            OnKeyDown(ke);
        }
        else
        {
            OnKeyUp(ke);
        }

        if (ke.SuppressKeyPress)
        {
            NTSuppressKeyPress = true;
        }

        return ke.Handled;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Keyboard and focus cues
    // ---------------------------------------------------------------------------------------------------------

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected internal virtual bool ShowKeyboardCues
    {
        get
        {
            if (!IsHandleCreated || DesignMode || SystemInformation.MenuAccessKeysUnderlined)
            {
                return true;
            }

            return NTTopLevel?.ShowKeyboardCues ?? true;
        }
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected internal virtual bool ShowFocusCues
    {
        get
        {
            if (!IsHandleCreated || SystemInformation.MenuAccessKeysUnderlined)
            {
                return true;
            }

            return NTTopLevel?.ShowFocusCues ?? true;
        }
    }

    internal void ProcessUICues(ref Message msg)
    {
        Keys keyCode = (Keys)(nint)msg.WParam & Keys.KeyCode;
        if (keyCode is not Keys.F10 and not Keys.Menu and not Keys.Tab || NTTopLevel is not { } window)
        {
            return;
        }

        UICues changed = UICues.None;
        if (keyCode is Keys.F10 or Keys.Menu && !window.ShowKeyboardCues)
        {
            window.ShowKeyboardCues = true;
            changed |= UICues.ChangeKeyboard | UICues.ShowKeyboard;
        }

        if (keyCode == Keys.Tab && !window.ShowFocusCues)
        {
            window.ShowFocusCues = true;
            changed |= UICues.ChangeFocus | UICues.ShowFocus;
        }

        if (changed != UICues.None)
        {
            NTBroadcastUICues(window.Root, new UICuesEventArgs(changed));
        }
    }

    private static void NTBroadcastUICues(Control control, UICuesEventArgs e)
    {
        control.OnChangeUICues(e);
        control.Invalidate();
        if (control.ChildControls is { } children)
        {
            for (int i = 0; i < children.Count; i++)
            {
                NTBroadcastUICues(children[i], e);
            }
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Focus
    // ---------------------------------------------------------------------------------------------------------

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [SRDescription(nameof(SR.ControlContainsFocusDescr))]
    public bool ContainsFocus
    {
        get
        {
            Control? focused = NTWindowManager.FocusedControl;
            return focused is not null && (focused == this || Contains(focused));
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlFocusedDescr))]
    public virtual bool Focused => NTWindowManager.FocusedControl == this;

    /// <summary>Records a focus request made during a mouse press (<see cref="NTDispatchMouseDown"/>).</summary>
    internal void NTNoteFocusRequest()
    {
        if (t_ntMouseDownControl == this)
        {
            t_ntMouseDownAskedFocus = true;
        }
    }

    private protected virtual bool FocusInternal()
    {
        if (CanFocus)
        {
            if (!IsHandleCreated)
            {
                CreateHandle();
            }

            NTTopLevelWindow? window = NTTopLevel;
            if (window is not null && !window.IsActive && window.Root.NTCanActivate && window.Window.Visible)
            {
                // Focusing a control of an inactive window activates the window (SetFocus does that on Windows).
                window.LastFocused = this;
                window.Window.Activate();
            }

            if (window is not null && (window.IsActive || !window.Root.NTCanActivate || NTWindowManager.ActiveWindow is null))
            {
                NTWindowManager.SetFocus(this);
            }
            else if (window is not null)
            {
                window.LastFocused = this;
            }
        }

        if (Focused && ParentInternal is not null)
        {
            IContainerControl? control = ParentInternal.GetContainerControl();

            if (control is not null)
            {
                if (control is ContainerControl containerControl)
                {
                    containerControl.SetActiveControl(this);
                }
                else
                {
                    control.ActiveControl = this;
                }
            }
        }

        return Focused;
    }

    /// <summary>Equivalent of WM_SETFOCUS.</summary>
    internal virtual void NTOnSetFocus()
    {
        IContainerControl? c = GetContainerControl();
        if (c is not null)
        {
            bool activateSucceed = c is ContainerControl knowncontainer ? knowncontainer.ActivateControl(this) : c.ActivateControl(this);
            if (!activateSucceed)
            {
                return;
            }
        }

        InvokeGotFocus(this, EventArgs.Empty);
        Invalidate();
    }

    /// <summary>Equivalent of WM_KILLFOCUS.</summary>
    internal virtual void NTOnKillFocus()
    {
        InvokeLostFocus(this, EventArgs.Empty);
        Invalidate();
    }

    // ---------------------------------------------------------------------------------------------------------
    // Cross-thread invocation
    // ---------------------------------------------------------------------------------------------------------

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ControlInvokeRequiredDescr))]
    public bool InvokeRequired => !NTDispatcher.IsUIThread;

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public IAsyncResult BeginInvoke(Delegate method) => BeginInvoke(method, null);

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public IAsyncResult BeginInvoke(Action method) => BeginInvoke(method, null);

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public IAsyncResult BeginInvoke(Delegate method, params object?[]? args)
    {
        using var scope = MultithreadSafeCallScope.Create();
        return (IAsyncResult)MarshaledInvoke(this, method, args, synchronous: false)!;
    }

    public object? EndInvoke(IAsyncResult asyncResult)
    {
        ArgumentNullException.ThrowIfNull(asyncResult);
        if (asyncResult is not ThreadMethodEntry entry)
        {
            throw new ArgumentException(SR.ControlBadAsyncResult, nameof(asyncResult));
        }

        if (!asyncResult.IsCompleted)
        {
            if (NTDispatcher.IsUIThread)
            {
                // Pump until the entry runs, as Windows Forms does when EndInvoke is called on the UI thread.
                while (!asyncResult.IsCompleted)
                {
                    NTDispatcher.RunOnce(TimeSpan.FromMilliseconds(10));
                }
            }
            else
            {
                asyncResult.AsyncWaitHandle.WaitOne();
            }
        }

        if (entry._exception is not null)
        {
            ExceptionDispatchInfo.Throw(entry._exception);
        }

        return entry._retVal;
    }

    public void Invoke(Action method)
    {
        using var scope = MultithreadSafeCallScope.Create();
        MarshaledInvoke(this, method, args: null, synchronous: true);
    }

    public object Invoke(Delegate method) => Invoke(method, null);

    public object Invoke(Delegate method, params object?[]? args)
    {
        using var scope = MultithreadSafeCallScope.Create();
        return MarshaledInvoke(this, method, args, synchronous: true)!;
    }

    public T Invoke<T>(Func<T> method)
    {
        using var scope = MultithreadSafeCallScope.Create();
        return (T)MarshaledInvoke(this, method, args: null, synchronous: true)!;
    }

    private object? MarshaledInvoke(Control caller, Delegate method, object?[]? args, bool synchronous)
    {
        ThreadMethodEntry entry = new(caller, this, method, args, synchronous, executionContext: synchronous ? null : ExecutionContext.Capture());

        if (synchronous && !InvokeRequired)
        {
            InvokeMarshaledCallback(entry);
        }
        else
        {
            NTDispatcher.Post(() => InvokeMarshaledCallback(entry));
        }

        if (!synchronous)
        {
            return entry;
        }

        if (!entry.IsCompleted)
        {
            entry.AsyncWaitHandle.WaitOne();
        }

        if (entry._exception is not null)
        {
            ExceptionDispatchInfo.Throw(entry._exception);
        }

        return entry._retVal;
    }

    private static void InvokeMarshaledCallback(ThreadMethodEntry tme)
    {
        if (tme._executionContext is not null)
        {
            ExecutionContext.Run(tme._executionContext, static state => InvokeMarshaledCallbackDo((ThreadMethodEntry)state!), tme);
        }
        else
        {
            InvokeMarshaledCallbackDo(tme);
        }
    }

    private static void InvokeMarshaledCallbackDo(ThreadMethodEntry tme)
    {
        try
        {
            if (tme._method is EventHandler handler)
            {
                if (tme._args is null || tme._args.Length < 1)
                {
                    handler(tme._caller, EventArgs.Empty);
                }
                else if (tme._args.Length < 2)
                {
                    handler(tme._args[0], EventArgs.Empty);
                }
                else
                {
                    handler(tme._args[0], (EventArgs)tme._args[1]!);
                }
            }
            else if (tme._method is MethodInvoker invoker)
            {
                invoker();
            }
            else if (tme._method is Action action)
            {
                action();
            }
            else if (tme._method is WaitCallback waitCallback)
            {
                Debug.Assert(tme._args!.Length == 1, "Arguments are wrong for WaitCallback");
                waitCallback(tme._args[0]);
            }
            else
            {
                tme._retVal = tme._method.DynamicInvoke(tme._args);
            }
        }
        catch (Exception ex)
        {
            if (ex is TargetInvocationException { InnerException: { } inner })
            {
                ex = inner;
            }

            tme._exception = ex;
            if (!tme._synchronous)
            {
                // Like Windows Forms: exceptions of BeginInvoke callbacks go to Application.ThreadException.
                Application.OnThreadException(ex);
            }
        }
        finally
        {
            tme.Complete();
        }
    }
}
