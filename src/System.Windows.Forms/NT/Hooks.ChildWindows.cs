// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

// Child windows that are not controls of the Controls collection: on Windows, components create native child windows
// of a control (NativeWindow with WS_CHILD, like the ErrorProvider error window). They are painted above the children
// of the control and hit-tested before them, but they are not part of Controls (layout, tab order, enumeration).
public partial class Control
{
    private List<Control>? _ntChildWindows;

    /// <summary>The extra child windows, bottom to top.</summary>
    internal IReadOnlyList<Control>? NTChildWindows => _ntChildWindows;

    /// <summary>Adds <paramref name="window"/> (a parentless control) as a child window above the children.</summary>
    internal void NTAddChildWindow(Control window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (window._parent is not null || window == this)
        {
            throw new ArgumentException("The window already has a parent.", nameof(window));
        }

        if (_ntChildWindows is null)
        {
            _ntChildWindows = [];
            HandleCreated += NTOnChildWindowsParentHandleCreated;
            HandleDestroyed += NTOnChildWindowsParentHandleDestroyed;
        }

        _ntChildWindows.Add(window);
        window._parent = this;
        if (IsHandleCreated && !window.IsHandleCreated)
        {
            window.CreateHandle();
        }

        window.Invalidate();
    }

    /// <summary>Removes a child window added with <see cref="NTAddChildWindow"/>.</summary>
    internal void NTRemoveChildWindow(Control window)
    {
        if (_ntChildWindows is null || !_ntChildWindows.Remove(window))
        {
            return;
        }

        Drawing.Rectangle bounds = window.Bounds;
        if (window.IsHandleCreated)
        {
            window.DestroyHandle();
        }

        window._parent = null;
        if (_ntChildWindows.Count == 0)
        {
            _ntChildWindows = null;
            HandleCreated -= NTOnChildWindowsParentHandleCreated;
            HandleDestroyed -= NTOnChildWindowsParentHandleDestroyed;
        }

        Invalidate(bounds);
    }

    private void NTOnChildWindowsParentHandleCreated(object? sender, EventArgs e)
    {
        if (_ntChildWindows is { } windows)
        {
            foreach (Control window in windows.ToArray())
            {
                if (!window.IsHandleCreated && !window.IsDisposed)
                {
                    window.CreateHandle();
                }
            }
        }
    }

    private void NTOnChildWindowsParentHandleDestroyed(object? sender, EventArgs e)
    {
        if (_ntChildWindows is { } windows)
        {
            foreach (Control window in windows.ToArray())
            {
                if (window.IsHandleCreated)
                {
                    window.DestroyHandle();
                }
            }
        }
    }
}
