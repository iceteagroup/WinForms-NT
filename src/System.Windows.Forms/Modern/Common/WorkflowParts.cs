// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  The interactive parts of a painted workflow control (step headers, buttons, rows): hit testing, hot and pressed
///  tracking, a keyboard focus part with Tab/arrow navigation and Enter/Space activation, and part tool tips. The web
///  widgets build one focusable widget per part; here the control is one tab stop whose Tab key first moves through
///  its parts. Parts are identified by keys (records, tuples) so the state survives a new layout.
/// </summary>
internal sealed class WorkflowParts
{
    internal sealed class Part
    {
        public required object Key { get; init; }

        /// <summary>The bounds in content coordinates (client coordinates plus the scroll offset).</summary>
        public Rectangle Bounds { get; set; }

        public Action? Activate { get; init; }

        public bool Enabled { get; init; } = true;

        public bool Focusable { get; init; } = true;

        public string? ToolTip { get; init; }

        /// <summary>The corner radius of the focus ring.</summary>
        public float Radius { get; init; } = 4;
    }

    private readonly Control _owner;
    private readonly List<Part> _parts = [];
    private ToolTip? _toolTip;
    private string? _toolTipText;

    internal WorkflowParts(Control owner) => _owner = owner;

    internal IReadOnlyList<Part> Parts => _parts;

    internal object? HotKey { get; private set; }

    internal object? PressedKey { get; private set; }

    internal object? FocusKey { get; private set; }

    /// <summary>The vertical scroll offset of the content (content y = client y + offset).</summary>
    internal int ScrollOffset { get; set; }

    /// <summary>Raised when the focus part changes (the owner scrolls it into view).</summary>
    internal event Action<Part>? FocusChanged;

    internal void Clear() => _parts.Clear();

    internal Part Add(object key, Rectangle bounds, Action? activate, bool enabled = true, bool focusable = true, string? toolTip = null, float radius = 4)
    {
        Part part = new() { Key = key, Bounds = bounds, Activate = activate, Enabled = enabled, Focusable = focusable && enabled && activate is not null, ToolTip = toolTip, Radius = radius };
        _parts.Add(part);
        return part;
    }

    internal Part? Find(object? key) => key is null ? null : _parts.Find(p => p.Key.Equals(key));

    internal Part? HitTest(Point client)
    {
        Point content = new(client.X, client.Y + ScrollOffset);
        for (int i = _parts.Count - 1; i >= 0; i--)
        {
            if (_parts[i].Bounds.Contains(content))
            {
                return _parts[i];
            }
        }

        return null;
    }

    internal bool IsHot(object key) => key.Equals(HotKey) && _owner.Enabled;

    internal bool IsPressed(object key) => key.Equals(PressedKey) && key.Equals(HotKey);

    /// <summary>Whether the part shows the keyboard focus cue.</summary>
    internal bool IsFocused(object key) => key.Equals(FocusKey) && _owner.Focused && _owner.Enabled;

    /// <summary>Drops the state of parts that no longer exist (after a new layout).</summary>
    internal void Validate()
    {
        if (HotKey is not null && Find(HotKey) is null)
        {
            HotKey = null;
        }

        if (PressedKey is not null && Find(PressedKey) is null)
        {
            PressedKey = null;
        }

        if (FocusKey is not null && Find(FocusKey) is not { Focusable: true })
        {
            FocusKey = null;
        }
    }

    internal void SetFocus(object? key)
    {
        if (Equals(FocusKey, key))
        {
            return;
        }

        FocusKey = key;
        _owner.Invalidate();
        if (Find(key) is { } part)
        {
            FocusChanged?.Invoke(part);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Mouse
    // ---------------------------------------------------------------------------------------------------------

    internal void OnMouseMove(MouseEventArgs e)
    {
        Part? hit = HitTest(e.Location);
        object? key = hit is { Enabled: true } && hit.Activate is not null ? hit.Key : null;
        if (!Equals(key, HotKey))
        {
            HotKey = key;
            _owner.Invalidate();
        }

        _owner.Cursor = key is not null ? Cursors.Hand : Cursors.Default;
        UpdateToolTip(hit?.ToolTip);
    }

    internal void OnMouseLeave()
    {
        if (HotKey is not null)
        {
            HotKey = null;
            _owner.Invalidate();
        }

        _owner.Cursor = Cursors.Default;
        UpdateToolTip(null);
    }

    internal void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        Part? hit = HitTest(e.Location);
        if (hit is { Enabled: true, Activate: not null })
        {
            PressedKey = hit.Key;
            if (hit.Focusable)
            {
                FocusKey = hit.Key;
            }

            _owner.Invalidate();
        }
    }

    /// <summary>Activates the pressed part when the button is released over it. Returns whether a part was activated.</summary>
    internal bool OnMouseUp(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || PressedKey is null)
        {
            return false;
        }

        object pressed = PressedKey;
        PressedKey = null;
        _owner.Invalidate();
        Part? hit = HitTest(e.Location);
        if (hit is not null && hit.Key.Equals(pressed) && hit.Enabled && _owner.Enabled)
        {
            hit.Activate?.Invoke();
            return true;
        }

        return false;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Keyboard
    // ---------------------------------------------------------------------------------------------------------

    private List<Part> FocusableParts() => _parts.FindAll(p => p.Focusable);

    /// <summary>Enter/Space activate the focus part; arrows move it. Returns whether the key was handled.</summary>
    internal bool OnKeyDown(Keys keyData)
    {
        Keys key = keyData & Keys.KeyCode;
        if ((keyData & (Keys.Control | Keys.Alt)) != 0)
        {
            return false;
        }

        switch (key)
        {
            case Keys.Enter:
            case Keys.Space:
                if (Find(FocusKey) is { Enabled: true, Activate: { } activate } && _owner.Enabled)
                {
                    activate();
                    return true;
                }

                return false;
            case Keys.Left:
            case Keys.Up:
                return Move(-1, wrap: false);
            case Keys.Right:
            case Keys.Down:
                return Move(1, wrap: false);
            case Keys.Home:
                return MoveTo(FocusableParts().FirstOrDefault());
            case Keys.End:
                return MoveTo(FocusableParts().LastOrDefault());
        }

        return false;
    }

    /// <summary>Moves the focus part with Tab: returns <see langword="false"/> past the last (first) part.</summary>
    internal bool ProcessTab(bool forward) => Move(forward ? 1 : -1, wrap: false);

    /// <summary>When the control receives the focus: focus the first part (the last one with Shift+Tab).</summary>
    internal void OnEnter(bool backward)
    {
        if (Find(FocusKey) is { Focusable: true })
        {
            return;
        }

        List<Part> parts = FocusableParts();
        SetFocus(parts.Count == 0 ? null : backward ? parts[^1].Key : parts[0].Key);
    }

    private bool Move(int direction, bool wrap)
    {
        List<Part> parts = FocusableParts();
        if (parts.Count == 0)
        {
            return false;
        }

        int index = parts.FindIndex(p => p.Key.Equals(FocusKey));
        int next = index < 0 ? (direction > 0 ? 0 : parts.Count - 1) : index + direction;
        if (next < 0 || next >= parts.Count)
        {
            if (!wrap)
            {
                return false;
            }

            next = (next + parts.Count) % parts.Count;
        }

        return MoveTo(parts[next]);
    }

    private bool MoveTo(Part? part)
    {
        if (part is null)
        {
            return false;
        }

        SetFocus(part.Key);
        return true;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Tool tips
    // ---------------------------------------------------------------------------------------------------------

    private void UpdateToolTip(string? text)
    {
        if (text == _toolTipText)
        {
            return;
        }

        _toolTipText = text;
        if (text is null && _toolTip is null)
        {
            return;
        }

        _toolTip ??= new ToolTip();
        _toolTip.SetToolTip(_owner, text);
    }

    internal void Dispose()
    {
        _toolTip?.Dispose();
        _toolTip = null;
    }
}
