// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform.Wayland.Native;

namespace System.Windows.Forms.Platform.Wayland;

/// <summary>
///  A drawing tablet's tool (<c>zwp_tablet_tool_v2</c>: a pen, an eraser, an airbrush...) as the mouse, as on the other
///  backends (WinForms-NT has no pen input: Windows Forms gets a pen as mouse messages too): proximity in and out are the
///  pointer entering and leaving a window, motion moves it, the tip down and up are the left button (the caption and
///  borders of a form move and resize the window, with the down serial), and the barrel buttons are the middle
///  (<c>BTN_STYLUS</c>) and right (<c>BTN_STYLUS2</c>) buttons, as GTK maps them. Pressure, tilt, distance, rotation,
///  sliders and wheels have no place in WinForms-NT and are ignored. Events apply as they arrive (a frame's motion
///  before its down, as compositors order them).
/// </summary>
internal sealed class WaylandTabletTool(Func<PlatformMetrics> metrics, Action<MouseButtons> setButtons, Action<uint> setSerial)
{
    // Linux input event codes.
    internal const uint BtnStylus = 0x14b;
    internal const uint BtnStylus2 = 0x14c;
    internal const uint BtnStylus3 = 0x149;

    private readonly X11.X11ClickCounter _clicks = new();
    private IWaylandTouchWindow? _window;
    private PointF _position;
    private MouseButtons _buttons;

    /// <summary>The window the tool is over, or <see langword="null"/>.</summary>
    internal IWaylandTouchWindow? Window => _window;

    /// <summary>The mouse button of a barrel button (pure), <see cref="MouseButtons.None"/> for others.</summary>
    internal static MouseButtons Button(uint button) => button switch
    {
        BtnStylus => MouseButtons.Middle,
        BtnStylus2 => MouseButtons.Right,
        BtnStylus3 => MouseButtons.XButton1,
        _ => MouseButtons.None,
    };

    internal void ProximityIn(IWaylandTouchWindow? window, uint serial)
    {
        setSerial(serial);
        _window = window;
        if (window is { IsClosed: false })
        {
            window.OnPointerEnter(_position);
        }
    }

    internal void ProximityOut()
    {
        if (_window is { IsClosed: false } window)
        {
            // A tool lifted away with a button held releases it.
            foreach (MouseButtons button in new[] { MouseButtons.Left, MouseButtons.Middle, MouseButtons.Right, MouseButtons.XButton1 })
            {
                if ((_buttons & button) != 0)
                {
                    Release(window, button);
                }
            }

            window.OnPointerLeave();
        }

        _window = null;
    }

    internal void Motion(double x, double y)
    {
        NTPointerInput.Report(PointerSource.Pen);
        _position = new PointF((float)x, (float)y);
        if (_window is { IsClosed: false } window)
        {
            window.OnPointerMotion(_position);
        }
    }

    internal void Down(uint serial, long time)
    {
        NTPointerInput.Report(PointerSource.Pen);
        setSerial(serial);
        Press(MouseButtons.Left, time);
    }

    internal void Up()
    {
        if (_window is { IsClosed: false } window)
        {
            Release(window, MouseButtons.Left);
        }
    }

    internal void Button(uint serial, uint button, bool pressed, long time)
    {
        NTPointerInput.Report(PointerSource.Pen);
        MouseButtons mouse = Button(button);
        if (mouse == MouseButtons.None)
        {
            return;
        }

        if (pressed)
        {
            setSerial(serial);
            Press(mouse, time);
        }
        else if (_window is { IsClosed: false } window)
        {
            Release(window, mouse);
        }
    }

    private void Press(MouseButtons button, long time)
    {
        if (_window is not { IsClosed: false } window || (_buttons & button) != 0)
        {
            return;
        }

        _buttons |= button;
        setButtons(_buttons);
        PlatformMetrics m = metrics();
        int clicks = _clicks.Press(button, _position.X, _position.Y, time, m.DoubleClickTime, m.DoubleClickSize.Width);
        window.OnPointerButton(_position, button, down: true, clicks);
    }

    private void Release(IWaylandTouchWindow window, MouseButtons button)
    {
        if ((_buttons & button) == 0)
        {
            return;
        }

        _buttons &= ~button;
        setButtons(_buttons);
        window.OnPointerButton(_position, button, down: false, 1);
    }

    /// <summary>The handler of the tool's events (frame times are the compositor's milliseconds).</summary>
    internal Action<uint, WlValue[]> Handler(Func<WlProxy?, IWaylandTouchWindow?> windowOf) => (opcode, args) =>
    {
        switch (opcode)
        {
            case 6: // proximity_in: serial, tablet, surface
                ProximityIn(windowOf(args[2].O), args[0].U);
                break;
            case 7: // proximity_out
                ProximityOut();
                break;
            case 8: // down: serial
                Down(args[0].U, Environment.TickCount64);
                break;
            case 9: // up
                Up();
                break;
            case 10: // motion: x, y
                Motion(args[0].F, args[1].F);
                break;
            case 17: // button: serial, button, state
                Button(args[0].U, args[1].U, args[2].U == 1, Environment.TickCount64);
                break;
        }
    };
}
