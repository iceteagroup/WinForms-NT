// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>
///  Mouse and keyboard input delivered through <see cref="IPlatformWindowSink"/>: the path real input takes from every
///  backend (Win32, AppKit, X11, SDL3, Android, iOS, the browser, headless), so it behaves the same everywhere, needs
///  no focus and no visible screen. The state it holds (keys, buttons, the pointer) is <see cref="NTSyntheticInput"/>.
///  On the UI thread. Used by the actions of the controls (IAutomationActions) and by the MCP agent (docs/MCP.md).
/// </summary>
internal static class NTAutomationInput
{
    /// <summary>A point on a window: the window and the location in its surface coordinates (what the sink takes).</summary>
    internal readonly record struct WindowPoint(NTTopLevelWindow Window, Point Location)
    {
        public Point Screen => new(Window.Window.Bounds.X + Location.X, Window.Window.Bounds.Y + Location.Y);
    }

    /// <summary>
    ///  Where on its window a point of a target is: client coordinates of a control (a negative value counts from the
    ///  right or bottom edge; none: the middle), the bounds of a tool strip item.
    /// </summary>
    internal static WindowPoint At(object target, int? x = null, int? y = null)
    {
        switch (target)
        {
            case ToolStripItem item:
            {
                ToolStrip strip = item.GetCurrentParent() ?? item.Owner ?? throw new NTAutomationException($"the item '{item.Text}' is on no tool strip");
                if (!item.Visible || !strip.Visible)
                {
                    throw new NTAutomationException($"the item '{item.Text}' is not visible");
                }

                Rectangle area = item.Bounds;
                return new WindowPoint(Window(strip), strip.NTClientToSurface(Offset(area, x, y)));
            }

            case Control control:
            {
                if (!control.Visible || control.NTTopLevel is null)
                {
                    throw new NTAutomationException($"{control.GetType().Name} '{control.Name}' is not visible");
                }

                Rectangle area = new(Point.Empty, control.ClientSize);
                return new WindowPoint(Window(control), control.NTClientToSurface(Offset(area, x, y)));
            }

            default:
                throw new NTAutomationException("input needs a control or tool strip item");
        }
    }

    private static Point Offset(Rectangle area, int? x, int? y)
    {
        int px = x is null ? area.X + area.Width / 2 : x >= 0 ? area.X + x.Value : area.Right + x.Value;
        int py = y is null ? area.Y + area.Height / 2 : y >= 0 ? area.Y + y.Value : area.Bottom + y.Value;
        return new Point(px, py);
    }

    private static NTTopLevelWindow Window(Control control)
        => control.NTTopLevel is { IsDisposed: false } window && window.Window.Visible ? window : throw new NTAutomationException("the control is not on a window that is shown");

    /// <summary>A point of the screen: the window that is there (popups and dialogs first).</summary>
    internal static WindowPoint AtScreen(Point screen)
    {
        List<NTTopLevelWindow> windows = NTAutomation.Windows();
        for (int i = windows.Count - 1; i >= 0; i--)
        {
            Rectangle bounds = windows[i].Window.Bounds;
            if (bounds.Contains(screen) && !NTAutomation.IsToolTip(windows[i].Root))
            {
                return new WindowPoint(windows[i], new Point(screen.X - bounds.X, screen.Y - bounds.Y));
            }
        }

        throw new NTAutomationException($"no window is at {screen.X}, {screen.Y}");
    }

    /// <summary>A point of the active window (surface coordinates: its top left corner, frame included).</summary>
    internal static WindowPoint AtActiveWindow(int x, int y) => new(ActiveWindow(), new Point(x, y));

    /// <summary>The window keyboard input goes to: the active one, else the form shown last.</summary>
    internal static NTTopLevelWindow ActiveWindow()
    {
        List<NTTopLevelWindow> windows = NTAutomation.Windows();
        return windows.LastOrDefault(w => w.IsActive && w.Root is Form)
            ?? (Form.ActiveForm?.NTOwnWindow is { IsDisposed: false } active && active.Window.Visible ? active : null)
            ?? (NTAutomation.Forms().FirstOrDefault(f => f.Visible && f.NTOwnWindow is not null)?.NTOwnWindow)
            ?? throw new NTAutomationException("no window is shown");
    }

    // ---------------------------------------------------------------------------------------------------------
    // Mouse
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Delivers simulated pointer input: the window does not take it for the platform's (NTSyntheticInput).</summary>
    private static void Deliver(Action deliver)
    {
        bool outer = NTSyntheticInput.Delivering;
        NTSyntheticInput.Delivering = true;
        try
        {
            deliver();
        }
        finally
        {
            NTSyntheticInput.Delivering = outer;
        }
    }

    internal static void Move(WindowPoint point)
    {
        NTSyntheticInput.MoveTo(point.Screen);
        Headless(p => p.CursorPosition = point.Screen);
        Deliver(() => ((IPlatformWindowSink)point.Window).OnMouseMove(point.Location));
    }

    internal static void Down(WindowPoint point, MouseButtons button, int clicks = 1)
    {
        Move(point);
        NTSyntheticInput.Buttons |= button;
        Headless(p => p.MouseButtons |= button);
        Deliver(() => ((IPlatformWindowSink)point.Window).OnMouseDown(point.Location, button, clicks));
    }

    internal static void Up(WindowPoint point, MouseButtons button)
    {
        if (!point.Window.IsDisposed)
        {
            Move(point);
        }

        NTSyntheticInput.Buttons &= ~button;
        Headless(p => p.MouseButtons &= ~button);
        if (!point.Window.IsDisposed)
        {
            Deliver(() => ((IPlatformWindowSink)point.Window).OnMouseUp(point.Location, button));
        }
    }

    internal static void Click(WindowPoint point, MouseButtons button = MouseButtons.Left)
    {
        Down(point, button);
        Up(point, button);
    }

    internal static void DoubleClick(WindowPoint point, MouseButtons button = MouseButtons.Left)
    {
        Click(point, button);
        if (point.Window.IsDisposed)
        {
            return;
        }

        Down(point, button, 2);
        Up(point, button);
    }

    internal static void Wheel(WindowPoint point, int deltaY, int deltaX)
    {
        Move(point);
        Deliver(() => ((IPlatformWindowSink)point.Window).OnMouseWheel(point.Location, deltaX, deltaY));
    }

    /// <summary>A drag: a press, moves on the way, a release (in the window where it started, as with a capture).</summary>
    internal static void Drag(WindowPoint from, Point toScreen, MouseButtons button, int steps)
    {
        Down(from, button);
        Point start = from.Screen;
        steps = Math.Clamp(steps, 1, 200);
        for (int i = 1; i <= steps; i++)
        {
            var screen = new Point(start.X + (toScreen.X - start.X) * i / steps, start.Y + (toScreen.Y - start.Y) * i / steps);
            Rectangle bounds = from.Window.Window.Bounds;
            Move(new WindowPoint(from.Window, new Point(screen.X - bounds.X, screen.Y - bounds.Y)));
        }

        Rectangle end = from.Window.Window.Bounds;
        Up(new WindowPoint(from.Window, new Point(toScreen.X - end.X, toScreen.Y - end.Y)), button);
    }

    internal static MouseButtons Button(string? name) => (name ?? "left").ToLowerInvariant() switch
    {
        "left" => MouseButtons.Left,
        "right" => MouseButtons.Right,
        "middle" => MouseButtons.Middle,
        "x1" => MouseButtons.XButton1,
        "x2" => MouseButtons.XButton2,
        _ => throw new NTAutomationException($"unknown button '{name}' (left, right, middle, x1, x2)"),
    };

    /// <summary>Holds modifier keys while <paramref name="action"/> runs (a Control+click).</summary>
    internal static void WithModifiers(Keys modifiers, Action action)
    {
        Keys before = NTSyntheticInput.Modifiers;
        NTSyntheticInput.Modifiers |= modifiers;
        Headless(p => p.ModifierKeys |= modifiers);
        try
        {
            action();
        }
        finally
        {
            NTSyntheticInput.Modifiers = before;
            Headless(p => p.ModifierKeys = (p.ModifierKeys & ~modifiers) | before);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Keyboard
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Keys by the names of <see cref="Keys"/>, with modifiers joined by '+': "Control+S", "Enter", "a", "1", "F4",
    ///  "Ctrl+Shift+Tab". A modifier alone is its key (Shift: ShiftKey with Shift held).
    /// </summary>
    internal static Keys ParseKeys(string text)
    {
        Keys keys = Keys.None;
        Keys key = Keys.None;
        foreach (string raw in text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            switch (raw.ToLowerInvariant())
            {
                case "control" or "ctrl":
                    keys |= Keys.Control;
                    break;
                case "shift":
                    keys |= Keys.Shift;
                    break;
                case "alt" or "menu":
                    keys |= Keys.Alt;
                    break;
                default:
                    if (key != Keys.None)
                    {
                        throw new NTAutomationException($"'{text}' names more than one key besides the modifiers");
                    }

                    key = KeyByName(raw);
                    break;
            }
        }

        if (key == Keys.None)
        {
            // A modifier alone.
            key = (keys & Keys.Control) != 0 ? Keys.ControlKey : (keys & Keys.Shift) != 0 ? Keys.ShiftKey : (keys & Keys.Alt) != 0 ? Keys.Menu : Keys.None;
        }

        return key == Keys.None ? throw new NTAutomationException($"no key in '{text}'") : key | keys;
    }

    private static Keys KeyByName(string name)
    {
        if (name.Length == 1)
        {
            char c = char.ToUpperInvariant(name[0]);
            if (char.IsAsciiLetter(c))
            {
                return (Keys)c;
            }

            if (char.IsAsciiDigit(c))
            {
                return Keys.D0 + (c - '0');
            }
        }

        string normalized = name.ToLowerInvariant() switch
        {
            "esc" => "Escape",
            "del" => "Delete",
            "ins" => "Insert",
            "pgup" => "PageUp",
            "pgdn" => "PageDown",
            "return" => "Enter",
            "backspace" => "Back",
            "win" => "LWin",
            _ => name,
        };
        return Enum.TryParse(normalized, ignoreCase: true, out Keys key) && !int.TryParse(normalized, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)
            ? key
            : throw new NTAutomationException($"unknown key '{name}' (the names of System.Windows.Forms.Keys: Enter, Tab, F4, A, D1...)");
    }

    /// <summary>A key down (and its text, for a character key without Control or Alt).</summary>
    internal static void KeyDown(NTTopLevelWindow window, Keys keyData, string? text = null)
    {
        Keys modifiers = keyData & Keys.Modifiers;
        NTSyntheticInput.Modifiers |= modifiers | ModifierOf(keyData & Keys.KeyCode);
        Headless(p => p.ModifierKeys = NTSyntheticInput.Modifiers);
        ((IPlatformWindowSink)window).OnKeyDown(keyData, repeat: false);
        text ??= TextOf(keyData);
        if (text is not null && !window.IsDisposed)
        {
            ((IPlatformWindowSink)window).OnTextInput(text);
        }
    }

    internal static void KeyUp(NTTopLevelWindow window, Keys keyData)
    {
        if (!window.IsDisposed)
        {
            ((IPlatformWindowSink)window).OnKeyUp(keyData);
        }

        NTSyntheticInput.Modifiers &= ~((keyData & Keys.Modifiers) | ModifierOf(keyData & Keys.KeyCode));
        Headless(p => p.ModifierKeys = NTSyntheticInput.Modifiers);
    }

    internal static void Press(NTTopLevelWindow window, Keys keyData, string? text = null)
    {
        KeyDown(window, keyData, text);
        KeyUp(window, keyData);
    }

    /// <summary>Types text: a key down, the character and a key up for each character.</summary>
    internal static void Type(NTTopLevelWindow window, string text)
    {
        foreach (char c in text)
        {
            if (window.IsDisposed)
            {
                return;
            }

            if (c == '\n')
            {
                Press(window, Keys.Enter, null);
                continue;
            }

            if (c == '\r')
            {
                continue;
            }

            if (c == '\t')
            {
                Press(window, Keys.Tab, null);
                continue;
            }

            Keys key = char.IsAsciiLetter(c) ? (Keys)char.ToUpperInvariant(c) : char.IsAsciiDigit(c) ? (Keys)c : c == ' ' ? Keys.Space : Keys.None;
            if (char.IsAsciiLetterUpper(c))
            {
                key |= Keys.Shift;
            }

            Press(window, key, c.ToString());
        }
    }

    private static Keys ModifierOf(Keys keyCode) => keyCode switch
    {
        Keys.ShiftKey or Keys.LShiftKey or Keys.RShiftKey => Keys.Shift,
        Keys.ControlKey or Keys.LControlKey or Keys.RControlKey => Keys.Control,
        Keys.Menu or Keys.LMenu or Keys.RMenu => Keys.Alt,
        _ => Keys.None,
    };

    /// <summary>The text a key types, as a keyboard layout would give it (US letters, digits, space), or none.</summary>
    private static string? TextOf(Keys keyData)
    {
        if ((keyData & (Keys.Control | Keys.Alt)) != 0)
        {
            return null;
        }

        Keys code = keyData & Keys.KeyCode;
        bool shift = (keyData & Keys.Shift) != 0;
        return code switch
        {
            >= Keys.A and <= Keys.Z => ((char)(shift ? code : code + 32)).ToString(),
            >= Keys.D0 and <= Keys.D9 when !shift => ((char)('0' + (code - Keys.D0))).ToString(),
            >= Keys.NumPad0 and <= Keys.NumPad9 => ((char)('0' + (code - Keys.NumPad0))).ToString(),
            Keys.Space => " ",
            _ => null,
        };
    }

    /// <summary>The headless platform keeps the input state itself (its tests read it): it follows.</summary>
    private static void Headless(Action<Platform.Headless.HeadlessPlatform> update)
    {
        if (NTPlatform.Current is Platform.Headless.HeadlessPlatform headless)
        {
            update(headless);
        }
    }
}
