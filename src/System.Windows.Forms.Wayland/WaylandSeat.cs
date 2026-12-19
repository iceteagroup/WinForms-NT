// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Text;
using System.Windows.Forms.Platform.Wayland.Native;
using System.Windows.Forms.Platform.X11;

namespace System.Windows.Forms.Platform.Wayland;

/// <summary>
///  The seat: its pointer (enter, motion, buttons, axis frames with high-resolution wheels and smooth scrolling) and
///  keyboard (the XKB keymap the compositor sends, libxkbcommon's state and compose tables, key repeat from
///  <c>repeat_info</c> with a timer of the event loop), the text-input-v3 object of the input method, the cursor
///  (<see cref="WaylandCursors"/>), and the serial of the latest input (interactive moves, the clipboard, activation).
///  Key codes and keysyms are mapped to <see cref="Keys"/> with the tables of the X11 backend (<see cref="X11Input"/>).
/// </summary>
internal sealed unsafe class WaylandSeat : IDisposable
{
    // Linux input event codes of the buttons.
    private const uint BtnLeft = 0x110;
    private const uint BtnRight = 0x111;
    private const uint BtnMiddle = 0x112;
    private const uint BtnSide = 0x113;
    private const uint BtnExtra = 0x114;

    private readonly WaylandPlatform _platform;
    private readonly HashSet<uint> _pressedKeys = [];
    private readonly X11ClickCounter _clicks = new();
    private WlProxy? _pointer;
    private WlProxy? _keyboard;
    private WlProxy? _touchDevice;
    private WlProxy? _tabletSeat;
    private readonly List<WlProxy> _tabletObjects = [];
    private readonly WaylandTouch _touch;
    private WlProxy? _textInput;
    private WlProxy? _cursorShapeDevice;
    private IntPtr _xkbContext;
    private IntPtr _keymap;
    private IntPtr _state;
    private IntPtr _composeTable;
    private IntPtr _composeState;
    private bool _composeTried;

    // The pointer.
    private WaylandWindow? _pointerWindow;
    private PointF _pointerPosition;
    private uint _pointerSerial;
    private MouseButtons _buttons;

    // The axis events of the current pointer frame.
    private double _axisX;
    private double _axisY;
    private int _value120X;
    private int _value120Y;
    private bool _hasValue120;
    private double _remainderX;
    private double _remainderY;

    // The keyboard.
    private WaylandWindow? _keyboardWindow;
    private uint _repeatKey;
    private long _repeatDue;

    // Text input v3: the window it is enabled on, and the state of the pending done.
    private WaylandWindow? _textInputWindow;
    private bool _textInputEnabled;
    private Rectangle _textInputCaret;
    private string? _pendingPreedit;
    private int _pendingPreeditBegin;
    private int _pendingPreeditEnd;
    private string? _pendingCommit;
    private bool _composing;
    private string _currentPreedit = string.Empty;

    internal WaylandSeat(WaylandPlatform platform, WlProxy seat)
    {
        _platform = platform;
        Proxy = seat;
        seat.Handler = OnSeat;
        // A pinch's Ctrl+wheel notches are read with Ctrl down (Control.ModifierKeys).
        _touch = new WaylandTouch(() => platform.Metrics, buttons => _buttons = buttons, keys => platform.EventModifiers = keys == Keys.None ? null : keys);
        Cursors = new WaylandCursors(platform, this);
    }

    internal WlProxy Proxy { get; }

    internal WaylandCursors Cursors { get; }

    /// <summary>The serial of the latest input event (button, key, enter): requests that need user input use it.</summary>
    internal uint LastSerial { get; private set; }

    /// <summary>The window of the latest button press or touch (the surface of activation requests without a keyboard).</summary>
    internal WaylandWindow? InputWindow { get; private set; }

    /// <summary>The serial of the latest button press (a drag starts from its implicit grab).</summary>
    internal uint ButtonSerial { get; private set; }

    /// <summary>The X state mask of the modifiers and the buttons held (DragEventArgs.KeyState).</summary>
    internal uint XStateMask()
        => StateMask()
            | ((_buttons & MouseButtons.Left) != 0 ? X11.Native.Xlib.Button1Mask : 0)
            | ((_buttons & MouseButtons.Middle) != 0 ? X11.Native.Xlib.Button2Mask : 0)
            | ((_buttons & MouseButtons.Right) != 0 ? X11.Native.Xlib.Button3Mask : 0);

    /// <summary>A drag of the application ended: the release of its button went to the drag, not to the windows.</summary>
    internal void OnDragEnded() => _buttons = MouseButtons.None;

    /// <summary>The serial of the latest pointer enter (wl_pointer.set_cursor needs it).</summary>
    internal uint PointerEnterSerial => _pointerSerial;

    internal WlProxy? Pointer => _pointer;

    internal WlProxy? CursorShapeDevice => _cursorShapeDevice;

    internal WaylandWindow? PointerWindow => _pointerWindow;

    internal WaylandWindow? KeyboardWindow => _keyboardWindow;

    internal MouseButtons Buttons => _buttons;

    /// <summary>The keyboard repeat delay in milliseconds (0: unknown).</summary>
    internal int RepeatDelay { get; private set; } = 600;

    /// <summary>The keyboard repeat rate in characters per second (0: no repeat).</summary>
    internal int RepeatRate { get; private set; } = 25;

    /// <summary>The pointer in the application's screen coordinates (see <see cref="WaylandPlatform.GetCursorPosition"/>).</summary>
    internal Point CursorPosition
    {
        get
        {
            if (_pointerWindow is not { } window)
            {
                return Point.Empty;
            }

            Rectangle bounds = window.Bounds;
            return new Point(bounds.X + (int)Math.Floor(_pointerPosition.X), bounds.Y + (int)Math.Floor(_pointerPosition.Y));
        }
    }

    /// <summary>The modifiers held now (the xkb state).</summary>
    internal Keys Modifiers => X11Input.Modifiers(StateMask());

    internal bool IsLocked(Keys key)
    {
        if (_state == IntPtr.Zero)
        {
            return false;
        }

        return key switch
        {
            Keys.CapsLock => Xkb.xkb_state_led_name_is_active(_state, "Caps Lock") > 0 || Xkb.xkb_state_mod_name_is_active(_state, "Lock", Xkb.StateModsLocked) > 0,
            Keys.NumLock => Xkb.xkb_state_led_name_is_active(_state, "Num Lock") > 0 || Xkb.xkb_state_mod_name_is_active(_state, "Mod2", Xkb.StateModsLocked) > 0,
            Keys.Scroll => Xkb.xkb_state_led_name_is_active(_state, "Scroll Lock") > 0,
            Keys.Insert => InsertToggled,
            _ => false,
        };
    }

    private bool InsertToggled { get; set; }

    // ---------------------------------------------------------------------------------------------------------
    // Seat
    // ---------------------------------------------------------------------------------------------------------

    private void OnSeat(uint opcode, WlValue[] args)
    {
        if (opcode != 0)
        {
            return;
        }

        // capabilities: pointer 1, keyboard 2, touch 4.
        uint capabilities = args[0].U;
        if ((capabilities & 1) != 0 && _pointer is null)
        {
            _pointer = Proxy.Create(0 /* get_pointer */, WlProtocols.Core.Pointer, [Wl.NewId]);
            _pointer.Handler = OnPointer;
            OnGlobalsChanged();
        }
        else if ((capabilities & 1) == 0 && _pointer is not null)
        {
            _cursorShapeDevice?.Destroy(0);
            _cursorShapeDevice = null;
            Release(_pointer);
            _pointer = null;
            _pointerWindow = null;
        }

        if ((capabilities & 4) != 0 && _touchDevice is null)
        {
            _touchDevice = Proxy.Create(2 /* get_touch */, WlProtocols.Get("wl_touch"), [Wl.NewId]);
            _touchDevice.Handler = OnTouch;
        }
        else if ((capabilities & 4) == 0 && _touchDevice is not null)
        {
            _touch.Cancel();
            Release(_touchDevice);
            _touchDevice = null;
        }

        if ((capabilities & 2) != 0 && _keyboard is null)
        {
            _keyboard = Proxy.Create(1 /* get_keyboard */, WlProtocols.Core.Keyboard, [Wl.NewId]);
            _keyboard.Handler = OnKeyboard;
        }
        else if ((capabilities & 2) == 0 && _keyboard is not null)
        {
            Release(_keyboard);
            _keyboard = null;
            _keyboardWindow = null;
            _repeatKey = 0;
        }

        WaylandPlatform.Log($"seat capabilities {capabilities}");
    }

    /// <summary>The opcode of the release request of a seat device (pure): wl_pointer 1 (after set_cursor), wl_keyboard and wl_touch 0.</summary>
    internal static uint ReleaseOpcode(string interfaceName) => interfaceName == "wl_pointer" ? 1u : 0u;

    private static void Release(WlProxy device)
    {
        if (device.Version >= 3)
        {
            device.Destroy(ReleaseOpcode(device.InterfaceName));
        }
        else
        {
            device.DestroyLocal();
        }
    }

    /// <summary>Binds the per-seat objects of the managers announced after the seat (cursor shapes, text input, clipboard).</summary>
    internal void OnGlobalsChanged()
    {
        if (_pointer is not null && _cursorShapeDevice is null && _platform.CursorShapeManager is { } shapes)
        {
            _cursorShapeDevice = shapes.Create(1 /* get_pointer */, WlProtocols.Get("wp_cursor_shape_device_v1"), [Wl.NewId, Wl.Object(_pointer)]);
        }

        if (_tabletSeat is null && _platform.TabletManager is { } tablets)
        {
            _tabletSeat = tablets.Create(0 /* get_tablet_seat */, WlProtocols.Get("zwp_tablet_seat_v2"), [Wl.NewId, Wl.Object(Proxy)]);
            _tabletSeat.Handler = OnTabletSeat;
        }

        if (_textInput is null && _platform.TextInputManager is { } textInput)
        {
            _textInput = textInput.Create(1 /* get_text_input */, WlProtocols.Get("zwp_text_input_v3"), [Wl.NewId, Wl.Object(Proxy)]);
            _textInput.Handler = OnTextInput;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Pointer
    // ---------------------------------------------------------------------------------------------------------

    private void OnPointer(uint opcode, WlValue[] args)
    {
        // A mouse or a touchpad (Control.LastPointerSource).
        NTPointerInput.Report(PointerSource.Mouse);
        switch (opcode)
        {
            case 0: // enter: serial, surface, x, y
                {
                    _pointerSerial = args[0].U;
                    _pointerWindow = WaylandPlatform.WindowOf(args[1].O);
                    _pointerPosition = new PointF((float)args[2].F, (float)args[3].F);
                    if (_pointerWindow is { } window)
                    {
                        Cursors.Apply(window);
                        window.OnPointerEnter(_pointerPosition);
                    }

                    break;
                }

            case 1: // leave: serial, surface
                {
                    WaylandWindow? window = WaylandPlatform.WindowOf(args[1].O) ?? _pointerWindow;
                    if (window == _pointerWindow)
                    {
                        _pointerWindow = null;
                    }

                    window?.OnPointerLeave();
                    break;
                }

            case 2: // motion: time, x, y
                _pointerPosition = new PointF((float)args[1].F, (float)args[2].F);
                _pointerWindow?.OnPointerMotion(_pointerPosition);
                break;
            case 3: // button: serial, time, button, state
                {
                    LastSerial = args[0].U;
                    MouseButtons button = args[2].U switch
                    {
                        BtnLeft => MouseButtons.Left,
                        BtnRight => MouseButtons.Right,
                        BtnMiddle => MouseButtons.Middle,
                        BtnSide => MouseButtons.XButton1,
                        BtnExtra => MouseButtons.XButton2,
                        _ => MouseButtons.None,
                    };
                    if (button == MouseButtons.None)
                    {
                        break;
                    }

                    bool down = args[3].U == 1;
                    _buttons = down ? _buttons | button : _buttons & ~button;
                    if (down)
                    {
                        ButtonSerial = args[0].U;
                        InputWindow = _pointerWindow;
                    }

                    if (_pointerWindow is { } window)
                    {
                        int clicks = 1;
                        if (down)
                        {
                            PlatformMetrics metrics = _platform.Metrics;
                            clicks = _clicks.Press(button, _pointerPosition.X, _pointerPosition.Y, args[1].U, metrics.DoubleClickTime, metrics.DoubleClickSize.Width);
                        }

                        window.OnPointerButton(_pointerPosition, button, down, clicks);
                    }

                    break;
                }

            case 4: // axis: time, axis, value
                if (args[1].U == 0)
                {
                    _axisY += args[2].F;
                }
                else
                {
                    _axisX += args[2].F;
                }

                if (_pointer is { Version: < 5 })
                {
                    FlushAxis();
                }

                break;
            case 5: // frame
                FlushAxis();
                break;
            case 7: // axis_stop: the end of a kinetic scroll; the remainder is dropped
                _remainderX = _remainderY = 0;
                break;
            case 8: // axis_discrete (versions 5 to 7): notches
                if (_pointer is { Version: < 8 })
                {
                    AddValue120(args[0].U, args[1].I * 120);
                }

                break;
            case 9: // axis_value120: fractions of a notch of a high-resolution wheel
                AddValue120(args[0].U, args[1].I);
                break;
        }
    }

    private void AddValue120(uint axis, int value)
    {
        _hasValue120 = true;
        if (axis == 0)
        {
            _value120Y += value;
        }
        else
        {
            _value120X += value;
        }
    }

    // The wheel of a frame: wheels in 120ths of a notch, touchpads and other continuous sources by their distance (10
    // surface units a notch, as libinput reports a wheel click). Wayland's vertical axis grows downwards; the wheel delta
    // of Windows is positive away from the user.
    private void FlushAxis()
    {
        double dx;
        double dy;
        if (_hasValue120)
        {
            dx = _value120X;
            dy = -_value120Y;
        }
        else
        {
            dx = (_axisX * 12) + _remainderX;
            dy = (-_axisY * 12) + _remainderY;
        }

        _axisX = _axisY = 0;
        _value120X = _value120Y = 0;
        _hasValue120 = false;
        int deltaX = (int)Math.Truncate(dx);
        int deltaY = (int)Math.Truncate(dy);
        _remainderX = dx - deltaX;
        _remainderY = dy - deltaY;
        if ((deltaX != 0 || deltaY != 0) && _pointerWindow is { } window)
        {
            window.OnPointerWheel(_pointerPosition, deltaX, deltaY);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Tablets
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The tools of the drawing tablets (pens, erasers) seen so far.</summary>
    internal int TabletToolCount { get; private set; }

    // Tablets, tools and pads come as new objects of the tablet seat; the tools drive the pointer (WaylandTabletTool),
    // the tablets and pads are only released when removed (pad buttons, rings and strips are not used).
    private void OnTabletSeat(uint opcode, WlValue[] args)
    {
        if (args[0].O is not { } created)
        {
            return;
        }

        _tabletObjects.Add(created);
        uint removed = opcode switch
        {
            0 => 4, // zwp_tablet_v2.removed
            1 => 5, // zwp_tablet_tool_v2.removed
            _ => 7, // zwp_tablet_pad_v2.removed
        };
        Action<uint, WlValue[]>? tool = null;
        if (opcode == 1)
        {
            TabletToolCount++;
            WaylandTabletTool handler = new(() => _platform.Metrics, buttons => _buttons = buttons, serial => LastSerial = ButtonSerial = serial);
            tool = handler.Handler(surface => WaylandPlatform.WindowOf(surface));
            WaylandPlatform.Log("tablet tool added");
        }

        created.Handler = (o, a) =>
        {
            if (o == removed)
            {
                _tabletObjects.Remove(created);
                created.Destroy(opcode == 1 ? 1u : opcode == 0 ? 0u : 1u /* destroy */);
                return;
            }

            tool?.Invoke(o, a);
        };
    }

    // ---------------------------------------------------------------------------------------------------------
    // Touch
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Whether the seat has a touch screen.</summary>
    internal bool HasTouch => _touchDevice is not null;

    /// <summary>Whether the seat has a pointer (a mouse or a touchpad).</summary>
    internal bool HasPointer => _pointer is not null;

    // The first finger, through WaylandTouch (event times are taken on arrival: the fling is stepped on the same clock).
    private void OnTouch(uint opcode, WlValue[] args)
    {
        long now = Environment.TickCount64;
        switch (opcode)
        {
            case 0: // down: serial, time, surface, id, x, y
                LastSerial = args[0].U;
                ButtonSerial = args[0].U;
                WaylandPlatform.Log($"touch {args[3].I} down on {args[2].O} at {args[4].F},{args[5].F}");
                if (WaylandPlatform.WindowOf(args[2].O) is { IsClosed: false } window)
                {
                    InputWindow = window;
                    _touch.Down(window, args[3].I, new PointF((float)args[4].F, (float)args[5].F), now);
                }

                break;
            case 1: // up: serial, time, id
                LastSerial = args[0].U;
                _touch.Up(args[2].I, now);
                break;
            case 2: // motion: time, id, x, y
                _touch.Motion(args[1].I, new PointF((float)args[2].F, (float)args[3].F), now);
                break;
            case 4: // cancel
                _touch.Cancel();
                break;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Keyboard
    // ---------------------------------------------------------------------------------------------------------

    private void OnKeyboard(uint opcode, WlValue[] args)
    {
        switch (opcode)
        {
            case 0: // keymap: format, fd, size
                LoadKeymap(args[0].U, args[1].Fd, args[2].U);
                break;
            case 1: // enter: serial, surface, keys
                LastSerial = args[0].U;
                _keyboardWindow = WaylandPlatform.WindowOf(args[1].O);
                _pressedKeys.Clear();
                _keyboardWindow?.OnKeyboardFocus(true);
                break;
            case 2: // leave: serial, surface
                {
                    WaylandWindow? window = WaylandPlatform.WindowOf(args[1].O) ?? _keyboardWindow;
                    _repeatKey = 0;
                    _pressedKeys.Clear();
                    if (window == _keyboardWindow)
                    {
                        _keyboardWindow = null;
                    }

                    window?.OnKeyboardFocus(false);
                    break;
                }

            case 3: // key: serial, time, key, state
                LastSerial = args[0].U;
                OnKey(args[2].U, args[3].U != 0);
                break;
            case 4: // modifiers: serial, depressed, latched, locked, group
                if (_state != IntPtr.Zero)
                {
                    Xkb.xkb_state_update_mask(_state, args[1].U, args[2].U, args[3].U, 0, 0, args[4].U);
                }

                break;
            case 5: // repeat_info: rate, delay
                RepeatRate = Math.Max(0, args[0].I);
                RepeatDelay = Math.Max(0, args[1].I);
                _platform.UpdateMetrics();
                break;
        }
    }

    private void LoadKeymap(uint format, int fd, uint size)
    {
        try
        {
            if (format != Xkb.KeymapFormatTextV1 || size == 0)
            {
                return;
            }

            void* map = LibC.mmap(null, size, LibC.PROT_READ, LibC.MAP_PRIVATE, fd, 0);
            if (map == (void*)-1)
            {
                return;
            }

            try
            {
                if (_xkbContext == IntPtr.Zero)
                {
                    _xkbContext = Xkb.xkb_context_new(0);
                }

                // The keymap is a NUL-terminated string within the mapping.
                IntPtr keymap = Xkb.xkb_keymap_new_from_string(_xkbContext, (byte*)map, Xkb.KeymapFormatTextV1, 0);
                if (keymap == IntPtr.Zero)
                {
                    WaylandPlatform.Log("the compositor's keymap could not be compiled");
                    return;
                }

                FreeKeymap();
                _keymap = keymap;
                _state = Xkb.xkb_state_new(keymap);
                WaylandPlatform.Log($"keymap of {size} bytes loaded");
            }
            finally
            {
                LibC.munmap(map, size);
            }
        }
        finally
        {
            LibC.close(fd);
        }
    }

    private void FreeKeymap()
    {
        if (_state != IntPtr.Zero)
        {
            Xkb.xkb_state_unref(_state);
            _state = IntPtr.Zero;
        }

        if (_keymap != IntPtr.Zero)
        {
            Xkb.xkb_keymap_unref(_keymap);
            _keymap = IntPtr.Zero;
        }
    }

    /// <summary>The X state mask (Shift, Lock, Control, Mod1 = Alt, Mod2 = NumLock) of the xkb state.</summary>
    private uint StateMask()
    {
        if (_state == IntPtr.Zero)
        {
            return 0;
        }

        uint mask = 0;
        if (Xkb.xkb_state_mod_name_is_active(_state, "Shift", Xkb.StateModsEffective) > 0)
        {
            mask |= X11.Native.Xlib.ShiftMask;
        }

        if (Xkb.xkb_state_mod_name_is_active(_state, "Lock", Xkb.StateModsEffective) > 0)
        {
            mask |= X11.Native.Xlib.LockMask;
        }

        if (Xkb.xkb_state_mod_name_is_active(_state, "Control", Xkb.StateModsEffective) > 0)
        {
            mask |= X11.Native.Xlib.ControlMask;
        }

        if (Xkb.xkb_state_mod_name_is_active(_state, "Mod1", Xkb.StateModsEffective) > 0)
        {
            mask |= X11.Native.Xlib.Mod1Mask;
        }

        if (Xkb.xkb_state_mod_name_is_active(_state, "Mod2", Xkb.StateModsEffective) > 0)
        {
            mask |= X11.Native.Xlib.Mod2Mask;
        }

        return mask;
    }

    private void OnKey(uint evdev, bool down, bool repeat = false)
    {
        if (_state == IntPtr.Zero)
        {
            return;
        }

        uint keycode = evdev + 8;
        if (!repeat)
        {
            if (down && !_pressedKeys.Add(keycode))
            {
                // A press of a key held already (the compositor's own repeat is not sent, but be safe).
                repeat = true;
            }
            else if (!down)
            {
                _pressedKeys.Remove(keycode);
                if (_repeatKey == keycode)
                {
                    _repeatKey = 0;
                }
            }
        }

        Keys before = Modifiers;
        (Keys key, uint effective) = TranslateKey(_keymap, _state, keycode);
        if (down && key == Keys.Insert && !repeat)
        {
            InsertToggled = !InsertToggled;
        }

        if (down && key == Keys.Escape && _platform.DragDrop is { IsDragging: true } drag)
        {
            drag.CancelRequested = true;
            return;
        }

        WaylandWindow? window = _keyboardWindow;
        if (key != Keys.None && window is not null)
        {
            Keys modifiers = X11Input.ModifiersAfter(before, key, down);
            Keys? previous = _platform.EventModifiers;
            _platform.EventModifiers = modifiers;
            try
            {
                window.OnKey(key | modifiers, down, repeat);
            }
            finally
            {
                _platform.EventModifiers = previous;
            }
        }

        if (!down)
        {
            return;
        }

        if (!repeat && Xkb.xkb_keymap_key_repeats(_keymap, keycode) != 0 && RepeatRate > 0)
        {
            _repeatKey = keycode;
            _repeatDue = Environment.TickCount64 + RepeatDelay;
        }

        if (window is not null && !window.IsClosed && X11Input.FilterText(KeyText(keycode, effective), before) is { } text)
        {
            window.OnText(text);
        }
    }

    /// <summary>The keysym of a key at level 0 of its layout (the unshifted symbol, as Win32 maps letters of the active layout).</summary>
    private static uint BaseKeysym(IntPtr keymap, IntPtr state, uint keycode)
    {
        uint layout = Xkb.xkb_state_key_get_layout(state, keycode);
        uint* syms;
        int count = Xkb.xkb_keymap_key_get_syms_by_level(keymap, keycode, layout == uint.MaxValue ? 0 : layout, 0, &syms);
        return count > 0 ? syms[0] : 0;
    }

    /// <summary>
    ///  The <see cref="Keys"/> of an XKB keycode (evdev code + 8) in a keymap and state, with the keysym it produces:
    ///  the X11 backend's tables on the level-0 keysym (layout-aware), the effective one (the keypad with NumLock) and
    ///  the US position of the key (layouts without Latin letters).
    /// </summary>
    internal static (Keys Key, uint Keysym) TranslateKey(IntPtr keymap, IntPtr state, uint keycode)
    {
        uint effective = Xkb.xkb_state_key_get_one_sym(state, keycode);
        uint baseKeysym = BaseKeysym(keymap, state, keycode);
        return (X11Input.ToKeys(baseKeysym, effective, (int)keycode), effective);
    }

    // The text of a key: through the compose table of the locale (dead keys, Compose sequences), else the key's UTF-8.
    private string? KeyText(uint keycode, uint keysym)
    {
        IntPtr compose = ComposeState();
        if (compose != IntPtr.Zero && keysym != 0)
        {
            Xkb.xkb_compose_state_feed(compose, keysym);
            switch (Xkb.xkb_compose_state_get_status(compose))
            {
                case Xkb.ComposeComposing:
                    return null;
                case Xkb.ComposeComposed:
                    {
                        byte* composed = stackalloc byte[64];
                        int length = Xkb.xkb_compose_state_get_utf8(compose, composed, 64);
                        Xkb.xkb_compose_state_reset(compose);
                        return length > 0 ? Encoding.UTF8.GetString(composed, Math.Min(length, 63)) : null;
                    }

                case Xkb.ComposeCancelled:
                    Xkb.xkb_compose_state_reset(compose);
                    return null;
            }
        }

        byte* buffer = stackalloc byte[64];
        int count = Xkb.xkb_state_key_get_utf8(_state, keycode, buffer, 64);
        return count > 0 ? Encoding.UTF8.GetString(buffer, Math.Min(count, 63)) : null;
    }

    private IntPtr ComposeState()
    {
        if (!_composeTried && _xkbContext != IntPtr.Zero)
        {
            _composeTried = true;
            string locale = Environment.GetEnvironmentVariable("LC_ALL") is { Length: > 0 } all ? all
                : Environment.GetEnvironmentVariable("LC_CTYPE") is { Length: > 0 } ctype ? ctype
                : Environment.GetEnvironmentVariable("LANG") is { Length: > 0 } lang ? lang
                : "C";
            try
            {
                _composeTable = Xkb.xkb_compose_table_new_from_locale(_xkbContext, locale, 0);
                if (_composeTable != IntPtr.Zero)
                {
                    _composeState = Xkb.xkb_compose_state_new(_composeTable, 0);
                }
            }
            catch (EntryPointNotFoundException)
            {
                _composeTable = IntPtr.Zero;
            }
        }

        return _composeState;
    }

    /// <summary>Milliseconds until the next key repeat or fling step, or <see langword="null"/>.</summary>
    internal int? MillisecondsToNextTimer()
    {
        int? repeat = _repeatKey == 0 ? null : (int)Math.Clamp(_repeatDue - Environment.TickCount64, 0, int.MaxValue);
        int? fling = _touch.MillisecondsToNextFrame();
        return repeat is null ? fling : fling is null ? repeat : Math.Min(repeat.Value, fling.Value);
    }

    /// <summary>Repeats the held key when its time came.</summary>
    internal void RunTimers()
    {
        if (_touch.IsFlinging)
        {
            _touch.StepFling(Environment.TickCount64);
        }

        if (_repeatKey == 0 || Environment.TickCount64 < _repeatDue || RepeatRate <= 0)
        {
            return;
        }

        uint key = _repeatKey;
        _repeatDue = Environment.TickCount64 + Math.Max(1, 1000 / RepeatRate);
        OnKey(key - 8, down: true, repeat: true);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Text input v3 (input methods)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Enables or disables the input method for a window that wants text (or not) while it has the focus.</summary>
    internal void UpdateTextInput(WaylandWindow window, bool wanted, Rectangle caret)
    {
        if (_textInput is null)
        {
            return;
        }

        if (_textInputWindow != window)
        {
            return;
        }

        if (wanted)
        {
            // enable resets the input method's state (a composition in progress): only when it was off. A caret that
            // moves (as a composition grows) only moves the candidate window.
            bool enable = !_textInputEnabled;
            if (!enable && caret == _textInputCaret)
            {
                return;
            }

            if (enable)
            {
                _textInput.Send(1 /* enable */);
                _textInput.Send(5 /* set_content_type */, [Wl.UInt(0), Wl.UInt(0)]);
            }

            if (!caret.IsEmpty)
            {
                _textInput.Send(6 /* set_cursor_rectangle */, [Wl.Int(caret.X), Wl.Int(caret.Y), Wl.Int(Math.Max(1, caret.Width)), Wl.Int(Math.Max(1, caret.Height))]);
            }

            _textInput.Send(7 /* commit */);
            _textInputEnabled = true;
            _textInputCaret = caret;
            WaylandPlatform.Log($"text input {(enable ? "enabled" : "moved")} at {caret}");
        }
        else if (_textInputEnabled)
        {
            _textInput.Send(2 /* disable */);
            _textInput.Send(7 /* commit */);
            _textInputEnabled = false;
            WaylandPlatform.Log("text input disabled");
        }
    }

    private void OnTextInput(uint opcode, WlValue[] args)
    {
        switch (opcode)
        {
            case 0: // enter: surface
                _textInputWindow = WaylandPlatform.WindowOf(args[0].O);
                _textInputWindow?.OnTextInputFocus();
                break;
            case 1: // leave
                if (_textInputEnabled)
                {
                    _textInput?.Send(2 /* disable */);
                    _textInput?.Send(7 /* commit */);
                    _textInputEnabled = false;
                }

                if (_composing)
                {
                    _composing = false;
                    _textInputWindow?.OnComposition(string.Empty, 0, 0);
                }

                _textInputWindow = null;
                break;
            case 2: // preedit_string: text, cursor begin, cursor end (bytes)
                _pendingPreedit = args[0].S ?? string.Empty;
                _pendingPreeditBegin = args[1].I;
                _pendingPreeditEnd = args[2].I;
                break;
            case 3: // commit_string
                _pendingCommit = args[0].S;
                break;
            case 5: // done
                ApplyTextInput();
                break;
        }
    }

    // The done event applies, in order: the commit string, then the new preedit (empty when none was sent).
    private void ApplyTextInput()
    {
        WaylandWindow? window = _textInputWindow;
        string? commit = _pendingCommit;
        string preedit = _pendingPreedit ?? string.Empty;
        int begin = _pendingPreeditBegin;
        int end = _pendingPreeditEnd;
        WaylandPlatform.Log($"text input done: commit '{commit}', preedit '{preedit}' {begin}..{end}");
        _pendingCommit = null;
        _pendingPreedit = null;
        _pendingPreeditBegin = _pendingPreeditEnd = 0;
        if (window is null || window.IsClosed)
        {
            return;
        }

        if (_composing && preedit.Length == 0)
        {
            _composing = false;
            window.OnComposition(string.Empty, 0, 0);
        }

        if (commit is { Length: > 0 } && X11Input.FilterText(commit, Keys.None) is { } text)
        {
            window.OnText(text);
        }

        if (preedit.Length > 0)
        {
            _composing = true;
            _currentPreedit = preedit;
            (int cursor, int selection) = PreeditCursor(preedit, begin, end);
            window.OnComposition(preedit, cursor, selection);
        }
    }

    /// <summary>
    ///  Commits the composition in progress (ImmNotifyIME CPS_COMPLETE): the preedit is delivered as text, and the input
    ///  method is disabled and enabled again so that it forgets it (text-input-v3 has no request to commit).
    /// </summary>
    internal void CompleteComposition(WaylandWindow window)
    {
        if (!_composing || _textInputWindow != window || _textInput is null)
        {
            return;
        }

        string text = _currentPreedit;
        _composing = false;
        _currentPreedit = string.Empty;
        window.OnComposition(string.Empty, 0, 0);
        if (text.Length > 0)
        {
            window.OnText(text);
        }

        if (_textInputEnabled)
        {
            _textInput.Send(2 /* disable */);
            _textInput.Send(7 /* commit */);
            _textInput.Send(1 /* enable */);
            _textInput.Send(7 /* commit */);
        }
    }

    /// <summary>The caret and selection of a preedit in characters, from text-input-v3's byte offsets (-1: hidden) (pure).</summary>
    internal static (int Cursor, int Selection) PreeditCursor(string preedit, int beginBytes, int endBytes)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(preedit);
        if (beginBytes < 0 || endBytes < 0)
        {
            return (preedit.Length, 0);
        }

        int begin = Encoding.UTF8.GetCharCount(bytes, 0, Math.Clamp(beginBytes, 0, bytes.Length));
        int end = Encoding.UTF8.GetCharCount(bytes, 0, Math.Clamp(endBytes, 0, bytes.Length));
        return (Math.Min(begin, end), Math.Abs(end - begin));
    }

    /// <summary>The window closed: it gets no more input.</summary>
    internal void Forget(WaylandWindow window)
    {
        if (_pointerWindow == window)
        {
            _pointerWindow = null;
        }

        if (_keyboardWindow == window)
        {
            _keyboardWindow = null;
            _repeatKey = 0;
        }

        if (_textInputWindow == window)
        {
            _textInputWindow = null;
        }

        if (InputWindow == window)
        {
            InputWindow = null;
        }
    }

    public void Dispose()
    {
        Cursors.Dispose();
        _cursorShapeDevice?.Destroy(0);
        _cursorShapeDevice = null;
        _textInput?.Destroy(0);
        _textInput = null;
        if (_pointer is not null)
        {
            Release(_pointer);
            _pointer = null;
        }

        if (_keyboard is not null)
        {
            Release(_keyboard);
            _keyboard = null;
        }

        if (_touchDevice is not null)
        {
            Release(_touchDevice);
            _touchDevice = null;
        }

        foreach (WlProxy tablet in _tabletObjects.ToArray())
        {
            tablet.Destroy(tablet.InterfaceName == "zwp_tablet_v2" ? 0u : 1u);
        }

        _tabletObjects.Clear();
        _tabletSeat?.Destroy(0);
        _tabletSeat = null;
        FreeKeymap();
        if (_composeState != IntPtr.Zero)
        {
            Xkb.xkb_compose_state_unref(_composeState);
            _composeState = IntPtr.Zero;
        }

        if (_composeTable != IntPtr.Zero)
        {
            Xkb.xkb_compose_table_unref(_composeTable);
            _composeTable = IntPtr.Zero;
        }

        if (_xkbContext != IntPtr.Zero)
        {
            Xkb.xkb_context_unref(_xkbContext);
            _xkbContext = IntPtr.Zero;
        }
    }
}
