// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  The window (system) menu of a form, managed: Windows Forms built the MDI control strip from the native system
///  menu (GetSystemMenu) and posted WM_SYSCOMMAND to the form, and DefWindowProc showed the system menu of top-level
///  windows (Alt+Space, a click on the caption icon, a right click on the caption). WinForms-NT has no native menus:
///  the commands and their state are computed from the form, executed directly, and the menu is a
///  <see cref="ToolStripDropDownMenu"/>. Move and Size run the keyboard move/size loop of DefWindowProc
///  (<see cref="Tracking"/>).
/// </summary>
internal static class NTSystemMenu
{
    internal const int SC_SIZE = 0xF000;
    internal const int SC_MOVE = 0xF010;
    internal const int SC_MINIMIZE = 0xF020;
    internal const int SC_MAXIMIZE = 0xF030;
    internal const int SC_NEXTWINDOW = 0xF040;
    internal const int SC_CLOSE = 0xF060;
    internal const int SC_RESTORE = 0xF120;

    /// <summary>The distance an arrow key moves a window or a border in the keyboard move/size loop (as user32).</summary>
    internal const int KeyboardStep = 8;

    /// <summary>The commands of the menu of an MDI child, in order (0 = separator).</summary>
    internal static readonly int[] MdiChildCommands =
        [SC_RESTORE, SC_MOVE, SC_SIZE, SC_MINIMIZE, SC_MAXIMIZE, 0, SC_CLOSE, 0, SC_NEXTWINDOW];

    /// <summary>The commands of the menu of a top-level window, in order (0 = separator).</summary>
    internal static readonly int[] TopLevelCommands =
        [SC_RESTORE, SC_MOVE, SC_SIZE, SC_MINIMIZE, SC_MAXIMIZE, 0, SC_CLOSE];

    /// <summary>The keyboard move or size loop in progress, or <see langword="null"/>.</summary>
    internal static Tracker? Tracking { get; private set; }

    /// <summary>The system menu shown by <see cref="Show"/>, while it is open.</summary>
    internal static ToolStripDropDownMenu? OpenMenu { get; private set; }

    /// <summary>The text of a command, the shortcut separated with a tab (as the native menu strings).</summary>
    internal static string? GetText(int command, Form? form = null) => command switch
    {
        SC_RESTORE => SR.NTSystemMenu_Restore,
        SC_MOVE => SR.NTSystemMenu_Move,
        SC_SIZE => SR.NTSystemMenu_Size,
        SC_MINIMIZE => SR.NTSystemMenu_Minimize,
        SC_MAXIMIZE => SR.NTSystemMenu_Maximize,
        SC_CLOSE => SR.NTSystemMenu_Close + (form is { IsMdiChild: false } ? "\tAlt+F4" : "\tCtrl+F4"),
        SC_NEXTWINDOW => SR.NTSystemMenu_Next + "\tCtrl+F6",
        _ => null,
    };

    /// <summary>
    ///  Whether a command is present in the system menu of <paramref name="form"/>: as user32, a window with neither a
    ///  minimize nor a maximize box has no Restore, Minimize and Maximize commands, and a fixed border without them has
    ///  no Size either.
    /// </summary>
    internal static bool IsPresent(Form form, int command)
    {
        bool boxes = form.MinimizeBox || form.MaximizeBox;
        return command switch
        {
            SC_RESTORE or SC_MINIMIZE or SC_MAXIMIZE => boxes,
            SC_SIZE => boxes || IsSizable(form),
            SC_NEXTWINDOW => form.IsMdiChild,
            _ => true,
        };
    }

    private static bool IsSizable(Form form)
        => form.FormBorderStyle is FormBorderStyle.Sizable or FormBorderStyle.SizableToolWindow;

    internal static bool IsEnabled(Form? form, int command)
    {
        if (form is null || form.IsDisposed)
        {
            return false;
        }

        // A tabbed MDI child (Form.MdiDisplayMode) is neither moved, sized, minimized nor maximized.
        if (form.NTIsMdiTab && command is SC_RESTORE or SC_MINIMIZE or SC_MAXIMIZE or SC_MOVE or SC_SIZE)
        {
            return false;
        }

        FormWindowState state = form.WindowState;
        return command switch
        {
            SC_RESTORE => state != FormWindowState.Normal,
            SC_MINIMIZE => form.MinimizeBox && state != FormWindowState.Minimized,
            SC_MAXIMIZE => form.MaximizeBox && state != FormWindowState.Maximized,
            SC_CLOSE => form.ControlBox,
            SC_NEXTWINDOW => form.IsMdiChild,
            SC_MOVE => state != FormWindowState.Maximized && form.FormBorderStyle != FormBorderStyle.None,
            SC_SIZE => state == FormWindowState.Normal && IsSizable(form),
            _ => true,
        };
    }

    internal static void Execute(Form form, int command)
    {
        if (form.IsDisposed || !IsEnabled(form, command))
        {
            return;
        }

        switch (command)
        {
            case SC_RESTORE:
                form.WindowState = FormWindowState.Normal;
                break;
            case SC_MINIMIZE:
                form.WindowState = FormWindowState.Minimized;
                break;
            case SC_MAXIMIZE:
                form.WindowState = FormWindowState.Maximized;
                break;
            case SC_CLOSE:
                // WM_SYSCOMMAND SC_CLOSE sends WM_CLOSE: a user close.
                form.NTCloseByUser();
                break;
            case SC_MOVE:
            case SC_SIZE:
                StartTracking(form, command == SC_SIZE);
                break;
            case SC_NEXTWINDOW:
                if (form.MdiParent is { } parent)
                {
                    Form[] children = parent.MdiChildren;
                    int index = Array.IndexOf(children, form);
                    if (children.Length > 1 && index >= 0)
                    {
                        children[(index + 1) % children.Length].Activate();
                    }
                }

                break;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // The menu
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Builds the system menu of <paramref name="form"/> (the items of the commands it has, Close in bold as the
    ///  default item).
    /// </summary>
    internal static ToolStripDropDownMenu CreateMenu(Form form)
    {
        ToolStripDropDownMenu menu = new();
        menu.SuspendLayout();
        bool pendingSeparator = false;
        foreach (int command in form.IsMdiChild ? MdiChildCommands : TopLevelCommands)
        {
            if (command == 0)
            {
                pendingSeparator = menu.Items.Count > 0;
                continue;
            }

            if (!IsPresent(form, command))
            {
                continue;
            }

            if (pendingSeparator)
            {
                menu.Items.Add(new ToolStripSeparator());
                pendingSeparator = false;
            }

            ToolStripMenuItem item = new(command, form);
            if (command == SC_CLOSE)
            {
                item.Font = new Font(item.Font, FontStyle.Bold);
            }

            menu.Items.Add(item);
        }

        menu.ResumeLayout();
        return menu;
    }

    /// <summary>Whether <paramref name="form"/> has a system menu (WS_SYSMENU: a caption with a control box).</summary>
    internal static bool HasSystemMenu(Form form)
        => !form.IsDisposed && form.ControlBox && !form.NTIsSurface && (form.FormBorderStyle != FormBorderStyle.None || form.NTActiveWindowChrome is not null);

    /// <summary>
    ///  Shows the system menu of <paramref name="form"/> at <paramref name="screenLocation"/>, or below the left end of
    ///  its caption (Alt+Space, a click on the icon) when it is <see langword="null"/>. Returns whether it was shown.
    /// </summary>
    internal static bool Show(Form form, Point? screenLocation = null)
    {
        if (!HasSystemMenu(form) || !form.Visible)
        {
            return false;
        }

        OpenMenu?.Close(ToolStripDropDownCloseReason.CloseCalled);
        Point location = screenLocation ?? GetDefaultMenuLocation(form);
        ToolStripDropDownMenu menu = CreateMenu(form);
        menu.Closed += (_, _) =>
        {
            if (OpenMenu == menu)
            {
                OpenMenu = null;
            }

            // The clicked item posted its command; dispose the menu once the click is over.
            NTDispatcher.Post(menu.Dispose);
        };

        OpenMenu = menu;
        menu.Show(form, form.PointToClient(location));
        if (menu.Items.Count > 0)
        {
            menu.SelectNextToolStripItem(null, forward: true);
        }

        return true;
    }

    /// <summary>The screen point below the icon (or the left end) of the caption of <paramref name="form"/>.</summary>
    internal static Point GetDefaultMenuLocation(Form form)
    {
        Rectangle icon = NTFormChrome.GetIconRectangle(form);
        Rectangle caption = NTFormChrome.GetCaptionRectangle(form);
        Point windowPoint = icon.IsEmpty ? new Point(caption.X, caption.Bottom) : new Point(icon.X, caption.Bottom);
        return WindowToScreen(form, windowPoint);
    }

    /// <summary>Maps a point of the window (non-client) coordinates of <paramref name="form"/> to the screen.</summary>
    internal static Point WindowToScreen(Form form, Point windowPoint)
    {
        Point origin = form.ParentInternal is { } parent ? parent.PointToScreen(form.Location) : form.Location;
        return new Point(origin.X + windowPoint.X, origin.Y + windowPoint.Y);
    }

    /// <summary>
    ///  WM_SYSCOMMAND SC_KEYMENU that no menu bar used: Alt+Space shows the system menu of the top-level form,
    ///  Alt+- the one of the active MDI child.
    /// </summary>
    internal static bool ProcessMenuKey(Control target, char c)
    {
        if (c == ' ' && !OperatingSystem.IsMacOS() && target.TopLevelControlInternal is Form topLevel)
        {
            // macOS: Option+Space is a non-breaking space.
            return Show(topLevel);
        }

        if (c == '-' && target.TopLevelControlInternal is Form { IsMdiContainer: true } parent
            && parent.ActiveMdiChildInternal is { } child)
        {
            return Show(child);
        }

        return false;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Keyboard move and size (the DefWindowProc loop of SC_MOVE / SC_SIZE)
    // ---------------------------------------------------------------------------------------------------------

    internal static void StartTracking(Form form, bool size)
    {
        Tracking?.End(accept: true);
        Tracking = new Tracker(form, size);
    }

    /// <summary>
    ///  The keyboard move/size loop: the arrow keys move the window (Move) or the selected borders (Size: the first
    ///  arrow selects the border, an arrow of the other axis adds the other border of a corner), Enter (or a mouse
    ///  press) keeps the new bounds and Escape restores the original ones.
    /// </summary>
    internal sealed class Tracker
    {
        private readonly Rectangle _original;

        // Size: the borders being moved (-1: left/top, 1: right/bottom, 0: none yet).
        private int _horizontal;
        private int _vertical;

        internal Tracker(Form form, bool size)
        {
            Form = form;
            IsSize = size;
            _original = form.Bounds;
            NTWindowManager.MouseDownAnywhere += OnMouseDownAnywhere;
            form.FormClosed += OnFormGone;
            form.VisibleChanged += OnFormGone;
            form.Disposed += OnFormGone;
        }

        internal Form Form { get; }

        internal bool IsSize { get; }

        /// <summary>Processes a key down; returns <see langword="true"/> (every key is consumed while tracking).</summary>
        internal bool ProcessKey(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            switch (key)
            {
                case Keys.Enter:
                    End(accept: true);
                    return true;
                case Keys.Escape:
                    End(accept: false);
                    return true;
                case Keys.Left:
                case Keys.Right:
                case Keys.Up:
                case Keys.Down:
                    Step(key);
                    return true;
                default:
                    // Other keys are ignored by the loop.
                    return true;
            }
        }

        private void Step(Keys key)
        {
            int dx = key == Keys.Left ? -KeyboardStep : key == Keys.Right ? KeyboardStep : 0;
            int dy = key == Keys.Up ? -KeyboardStep : key == Keys.Down ? KeyboardStep : 0;
            Rectangle bounds = Form.Bounds;
            if (!IsSize)
            {
                Form.Location = new Point(bounds.X + dx, bounds.Y + dy);
                return;
            }

            // The first arrow of an axis selects the border of that side.
            if (dx != 0 && _horizontal == 0)
            {
                _horizontal = Math.Sign(dx);
                return;
            }

            if (dy != 0 && _vertical == 0)
            {
                _vertical = Math.Sign(dy);
                return;
            }

            Size min = MinimumTrackSize();
            Size max = Form.MaximumSize;
            int left = bounds.Left, top = bounds.Top, right = bounds.Right, bottom = bounds.Bottom;
            if (dx != 0)
            {
                if (_horizontal < 0)
                {
                    left = Math.Min(left + dx, right - min.Width);
                    if (max.Width > 0)
                    {
                        left = Math.Max(left, right - max.Width);
                    }
                }
                else
                {
                    right = Math.Max(right + dx, left + min.Width);
                    if (max.Width > 0)
                    {
                        right = Math.Min(right, left + max.Width);
                    }
                }
            }

            if (dy != 0)
            {
                if (_vertical < 0)
                {
                    top = Math.Min(top + dy, bottom - min.Height);
                    if (max.Height > 0)
                    {
                        top = Math.Max(top, bottom - max.Height);
                    }
                }
                else
                {
                    bottom = Math.Max(bottom + dy, top + min.Height);
                    if (max.Height > 0)
                    {
                        bottom = Math.Min(bottom, top + max.Height);
                    }
                }
            }

            Form.Bounds = Rectangle.FromLTRB(left, top, right, bottom);
        }

        private Size MinimumTrackSize()
        {
            Size system = Form.IsMdiChild || Form.FormBorderStyle == FormBorderStyle.None
                ? Size.Empty
                : SystemInformation.MinWindowTrackSize;
            return new Size(Math.Max(system.Width, Form.MinimumSize.Width), Math.Max(system.Height, Form.MinimumSize.Height));
        }

        /// <summary>Ends the loop, keeping the new bounds or restoring the original ones.</summary>
        internal void End(bool accept)
        {
            if (Tracking != this)
            {
                return;
            }

            Tracking = null;
            NTWindowManager.MouseDownAnywhere -= OnMouseDownAnywhere;
            Form.FormClosed -= OnFormGone;
            Form.VisibleChanged -= OnFormGone;
            Form.Disposed -= OnFormGone;
            if (!accept && !Form.IsDisposed)
            {
                Form.Bounds = _original;
            }
        }

        private void OnMouseDownAnywhere(NTTopLevelWindow window, Point location) => End(accept: true);

        private void OnFormGone(object? sender, EventArgs e) => End(accept: true);
    }
}
