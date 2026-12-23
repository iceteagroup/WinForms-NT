// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.Design;

/// <summary>
///  The drop-down of the editors of four sides (the anchors of a control, the border sides of a status label), as
///  Classic's anchor editor looks and behaves: a sunken box with a raised block in its middle and a bar per side. A
///  click on a bar, or Space on the focused one, turns the side on (a filled bar) or off (a dotted outline); the
///  arrow keys go to the bar of that direction and Tab goes round; Enter, or a click outside, takes what is shown
///  and Escape keeps the value. The box follows the size the drop-down is given (the grid makes it as wide as its
///  value column). The measures are logical units; the platform scales them.
/// </summary>
internal abstract class NTSidePicker : NTEditorDropDown
{
    /// <summary>The sides, in the tab order of the bars.</summary>
    internal enum Side
    {
        Left,
        Top,
        Right,
        Bottom,
    }

    /// <summary>The size of the box the measures are drawn for; it is never smaller.</summary>
    internal const int BoxSize = 90;

    /// <summary>How far around a bar a click still counts as one on it.</summary>
    private const int Slack = 4;

    private readonly Bar[] _bars;

    protected NTSidePicker(IWindowsFormsEditorService? service)
        : base(service)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        string[] names = [SR.NTBorderSidesEditor_Left, SR.NTBorderSidesEditor_Top, SR.NTBorderSidesEditor_Right, SR.NTBorderSidesEditor_Bottom];
        Bar[] bars = new Bar[4];
        for (int i = 0; i < bars.Length; i++)
        {
            bars[i] = new Bar(this, (Side)i) { Name = ((Side)i).ToString(), AccessibleName = NTEditorUI.Plain(names[i]), TabIndex = i };
        }

        // Adding a control lays the drop-down out: the bars are all there by then.
        _bars = bars;
        Controls.AddRange(bars);

        // The focus starts on the top bar, as in Classic.
        ActiveControl = _bars[(int)Side.Top];
    }

    /// <summary>The box: the whole drop-down, or what a derived drop-down leaves of it.</summary>
    protected virtual Rectangle Box => ClientRectangle;

    /// <summary>The raised block in the middle of <paramref name="box"/> (the control anchored, the label with the borders).</summary>
    protected abstract Rectangle Block(Rectangle box);

    /// <summary>The bar of <paramref name="side"/> in <paramref name="box"/>.</summary>
    protected abstract Rectangle BarBounds(Rectangle box, Side side);

    /// <summary>The controls Tab goes through, in order: the bars, then what a derived drop-down adds.</summary>
    protected virtual IReadOnlyList<Control> TabOrder => _bars;

    /// <summary>
    ///  Where an arrow key goes from <paramref name="from"/>: to the bar of that direction. A derived drop-down with
    ///  more controls answers for those first.
    /// </summary>
    protected virtual Control? Neighbor(Control from, Keys direction) => direction switch
    {
        Keys.Left => _bars[(int)Side.Left],
        Keys.Up => _bars[(int)Side.Top],
        Keys.Right => _bars[(int)Side.Right],
        Keys.Down => _bars[(int)Side.Bottom],
        _ => null,
    };

    /// <summary>
    ///  The fill of a bar that is on. In a light theme it is Classic's (the dark control color, A0A0A0 on white); it
    ///  is made of the colors of a window and its text, so that in a dark theme the bar stands out as much.
    /// </summary>
    internal static Color OnColor => Mix(95);

    /// <summary>The frame of a bar that is on: Classic's window frame color (646464 on white), by the same rule.</summary>
    internal static Color OnFrameColor => Mix(155);

    /// <summary>The window color moved by <paramref name="amount"/> of 255 towards the color of its text.</summary>
    private static Color Mix(int amount)
    {
        Color from = SystemColors.Window;
        Color to = SystemColors.WindowText;
        return Color.FromArgb(Channel(from.R, to.R), Channel(from.G, to.G), Channel(from.B, to.B));

        int Channel(int a, int b) => a + (b - a) * amount / 255;
    }

    /// <summary>Whether <paramref name="side"/> is on.</summary>
    internal bool this[Side side]
    {
        get => _bars[(int)side].On;
        set => _bars[(int)side].On = value;
    }

    /// <summary>The bar of <paramref name="side"/>, in the coordinates of the drop-down.</summary>
    internal Rectangle BarOf(Side side) => _bars[(int)side].Bounds;

    /// <summary>The side whose bar has the focus, if one has.</summary>
    internal Side? FocusedSide => Array.Find(_bars, bar => bar.Focused)?.Side;

    /// <summary>The side whose bar is at <paramref name="point"/> or within a few units of it.</summary>
    internal Side? SideAt(Point point)
    {
        foreach (Bar bar in _bars)
        {
            if (Rectangle.Inflate(bar.Bounds, Slack, Slack).Contains(point))
            {
                return bar.Side;
            }
        }

        return null;
    }

    /// <summary>A press of the mouse at <paramref name="point"/>: the bar there takes the focus and its side is turned over.</summary>
    internal void PressAt(Point point)
    {
        if (SideAt(point) is { } side)
        {
            _bars[(int)side].Press();
        }
    }

    /// <summary>A side was turned on or off (by the user or through the indexer).</summary>
    protected virtual void OnSidesChanged()
    {
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_bars is null)
        {
            // Laid out by the base, before the bars exist.
            return;
        }

        Rectangle box = Box;
        foreach (Bar bar in _bars)
        {
            bar.Bounds = BarBounds(box, bar.Side);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
        {
            // Next to a bar: the bars are narrow, a near miss counts.
            PressAt(e.Location);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        Rectangle box = Box;

        // Classic's edges in every theme, as Classic's picker: Windows' DrawEdge and DrawFrameControl are not themed,
        // so the box is sunken and the block in it a raised button (ControlPaint draws the theme's frames here).
        NTClassic.DrawEdge(g, box, (int)Border3DStyle.Sunken, (int)(Border3DSide.Left | Border3DSide.Top | Border3DSide.Right | Border3DSide.Bottom));
        Rectangle block = Block(box);
        using (var face = SystemColors.Control.GetCachedSolidBrushScope())
        {
            NTPixelGrid.FillSnapped(g, face, block);
        }

        NTClassic.DrawFrameControl(g, block, DFC_TYPE.DFC_BUTTON, DFCS_STATE.DFCS_BUTTONPUSH);
    }

    /// <summary>The block in the middle of the box (the control the sides belong to).</summary>
    internal Rectangle BlockBounds => Block(Box);

    protected override bool ProcessDialogKey(Keys keyData)
    {
        Control? focused = TabOrder.FirstOrDefault(control => control.Focused);
        switch (keyData)
        {
            case Keys.Left or Keys.Up or Keys.Right or Keys.Down:
                if (focused is not null)
                {
                    Neighbor(focused, keyData)?.Focus();
                }

                return true;
            case Keys.Tab or (Keys.Tab | Keys.Shift):
                IReadOnlyList<Control> order = TabOrder;
                int index = focused is null ? -1 : IndexOf(order, focused);
                int count = order.Count;
                order[index < 0 ? 0 : (index + (keyData == Keys.Tab ? 1 : count - 1)) % count].Focus();
                return true;
        }

        return base.ProcessDialogKey(keyData);

        static int IndexOf(IReadOnlyList<Control> order, Control control)
        {
            for (int i = 0; i < order.Count; i++)
            {
                if (order[i] == control)
                {
                    return i;
                }
            }

            return -1;
        }
    }

    /// <summary>
    ///  The bar of a side: filled when the side is on, a dotted outline when it is off, a dotted frame inside when it
    ///  has the focus, and lighter (off) or darker (on) under the mouse. To a screen reader it is a check button.
    /// </summary>
    private sealed class Bar : Control
    {
        private readonly NTSidePicker _picker;
        private bool _on;
        private bool _hot;

        public Bar(NTSidePicker picker, Side side)
        {
            _picker = picker;
            Side = side;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.CheckButton;
        }

        public Side Side { get; }

        public bool On
        {
            get => _on;
            set
            {
                if (_on == value)
                {
                    return;
                }

                _on = value;
                Invalidate();
                _picker.OnSidesChanged();
                AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
            }
        }

        /// <summary>A press of the mouse on the bar: the side is turned over and the bar takes the focus.</summary>
        public void Press()
        {
            On = !On;
            Focus();
        }

        protected override AccessibleObject CreateAccessibilityInstance() => new BarAccessibleObject(this);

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

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                Press();
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hot = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hot = false;
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyData == Keys.Space)
            {
                e.Handled = true;
                On = !On;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Rectangle bounds = ClientRectangle;
            g.Clear(_picker.BackColor);
            if (_on)
            {
                using SolidBrush fill = new(_hot ? Mix(125) : OnColor);
                NTPixelGrid.FillSnapped(g, fill, bounds);
                NTPixelGrid.DrawFrame(g, OnFrameColor, bounds);
            }
            else
            {
                if (_hot)
                {
                    using SolidBrush fill = new(Mix(30));
                    NTPixelGrid.FillSnapped(g, fill, bounds);
                }

                ControlPaint.DrawFocusRectangle(g, bounds);
            }

            if (Focused)
            {
                ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(bounds, -2, -2));
            }
        }

        private sealed class BarAccessibleObject(Bar owner) : ControlAccessibleObject(owner)
        {
            public override AccessibleStates State => owner.On ? base.State | AccessibleStates.Checked : base.State;
        }
    }
}
