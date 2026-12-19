// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.VisualStyles;

namespace System.Windows.Forms.Design;

/// <summary>
///  The drop-down of the editors that pick one of a few values laid out as a picture (the dock styles, the nine
///  alignments), as Classic's look and behave: a button per value with no margin around them, the one of the
///  current value pressed. A click picks a value and closes the drop-down; the arrow keys and Tab move the focus
///  between the buttons, Enter or Space picks the focused one, Escape closes without a pick. The buttons are drawn
///  by the theme (<see cref="ButtonRenderer"/>) and follow the size the drop-down is given. The measures are
///  logical units; the platform scales them.
/// </summary>
internal abstract class NTCellPicker : Control
{
    private readonly IWindowsFormsEditorService? _service;
    private readonly int _count;
    private int _focused;
    private int _hot = -1;

    /// <param name="service">The service whose drop-down a pick closes.</param>
    /// <param name="count">The number of buttons.</param>
    /// <param name="current">The button of the current value: it is pressed and has the focus first.</param>
    protected NTCellPicker(IWindowsFormsEditorService? service, int count, int current)
    {
        _service = service;
        _count = count;
        Current = current;
        _focused = Math.Clamp(current, 0, count - 1);
        BackColor = SystemColors.Control;
        ForeColor = SystemColors.ControlText;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
        TabStop = true;
        AccessibleRole = AccessibleRole.Grouping;
        AccessibleName = CellName(_focused);
    }

    /// <summary>The button of the value: the one of the value given, then the one picked.</summary>
    protected int Current { get; private set; }

    /// <summary>A button was picked: the editor returns its value. The value given stays otherwise.</summary>
    internal bool Picked { get; private set; }

    /// <summary>The button with the keyboard focus.</summary>
    protected int FocusedIndex
    {
        get => _focused;
        private set
        {
            _focused = value;
            AccessibleName = CellName(value);
            Invalidate();
        }
    }

    /// <summary>The bounds of button <paramref name="index"/> in a drop-down of the size <paramref name="client"/>.</summary>
    protected abstract Rectangle CellBounds(int index, Size client);

    /// <summary>What a screen reader says for button <paramref name="index"/>, in the language shown.</summary>
    protected abstract string CellName(int index);

    /// <summary>The text on button <paramref name="index"/>; most have none.</summary>
    protected virtual string CellText(int index) => "";

    /// <summary>The button an arrow key (or Home or End) goes to from <paramref name="index"/>; itself at an edge.</summary>
    protected abstract int Neighbor(int index, Keys direction);

    /// <summary>The button Tab (or Shift+Tab) goes to from <paramref name="index"/>: the next one, around.</summary>
    protected virtual int TabNeighbor(int index, bool forward) => (index + (forward ? 1 : _count - 1)) % _count;

    /// <summary>The bounds of button <paramref name="index"/>.</summary>
    protected Rectangle CellBounds(int index) => CellBounds(index, ClientSize);

    /// <summary>A click at <paramref name="point"/>: the button under it is picked and the drop-down closes.</summary>
    internal void ClickAt(Point point)
    {
        int index = IndexAt(point);
        if (index >= 0)
        {
            Pick(index);
        }
    }

    private int IndexAt(Point point)
    {
        for (int i = 0; i < _count; i++)
        {
            if (CellBounds(i).Contains(point))
            {
                return i;
            }
        }

        return -1;
    }

    private void Pick(int index)
    {
        Current = index;
        Picked = true;
        FocusedIndex = index;
        _service?.CloseDropDown();
    }

    protected override bool IsInputKey(Keys keyData) => keyData switch
    {
        Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Enter or Keys.Home or Keys.End or Keys.Tab or (Keys.Tab | Keys.Shift) => true,
        _ => base.IsInputKey(keyData),
    };

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.KeyData)
        {
            case Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End:
                FocusedIndex = Neighbor(_focused, e.KeyData);
                break;
            case Keys.Tab or (Keys.Tab | Keys.Shift):
                FocusedIndex = TabNeighbor(_focused, forward: e.KeyData == Keys.Tab);
                break;
            case Keys.Enter or Keys.Space:
                Pick(_focused);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int hot = IndexAt(e.Location);
        if (hot != _hot)
        {
            _hot = hot;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hot = -1;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left)
        {
            ClickAt(e.Location);
        }
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        for (int i = 0; i < _count; i++)
        {
            PushButtonState state = i == Current ? PushButtonState.Pressed : i == _hot ? PushButtonState.Hot : PushButtonState.Normal;
            ButtonRenderer.DrawButton(g, CellBounds(i), CellText(i), Font, Focused && i == _focused, state);
        }
    }
}
