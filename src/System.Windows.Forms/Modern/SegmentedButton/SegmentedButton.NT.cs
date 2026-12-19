// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Drawing2D;
using System.Drawing;

namespace System.Windows.Forms;

// SegmentedButton (wisej.web.SegmentedButton.js, SegmentedButton.mixin.theme): like the widget, the control hosts a
// row of option buttons, inset by 4 pixels so focus decorations stay inside its bounds. Each option has its own tab
// stop; arrows, Home and End move the focus between enabled options (wrapping, mirrored in right-to-left), Enter
// and Space activate. ChipGroup overrides the option factory with ChipLabel chips in a wrapping flow.
public partial class SegmentedButton
{
    private const int Inset = 4;

    private readonly Dictionary<Segment, Control> _options = new(ReferenceEqualityComparer.Instance);
    private ToolTip? _toolTip;
    private bool _syncing;

    private void InitializeNT()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
    }

    internal static Color TextColor => ModernTheme.Get("SegmentedButton.Text", "#13213B", "#E2E8F0");

    internal static Color PrimaryColor => ModernTheme.Get("SegmentedButton.Primary", "#4F46E5", "#7C75FF");

    /// <summary>The option control of a segment (a SegmentOption, or a ChipLabel in ChipGroup), for tests.</summary>
    internal Control? GetOptionControl(Segment segment) => _options.TryGetValue(segment, out Control? control) ? control : null;

    /// <summary>Creates the control that presents a segment.</summary>
    private protected virtual Control CreateOption(Segment segment) => new SegmentOption(this, segment);

    /// <summary>Applies the current state of a segment to its control.</summary>
    private protected virtual void UpdateOption(Control control, Segment segment, int index)
    {
        SegmentOption option = (SegmentOption)control;
        option.Enabled = segment.Enabled;
        option.Invalidate();
    }

    private protected Segment? SegmentOf(object? control)
    {
        foreach (KeyValuePair<Segment, Control> pair in _options)
        {
            if (ReferenceEquals(pair.Value, control))
            {
                return pair.Key;
            }
        }

        return null;
    }

    private void SyncOptions()
    {
        if (Items is null || IsDisposed || _syncing)
        {
            return;
        }

        _syncing = true;
        SuspendLayout();
        try
        {
            Control? focused = _options.Values.FirstOrDefault(c => c.ContainsFocus);
            int focusedIndex = focused is null ? -1 : Items.IndexOf(SegmentOf(focused)!);
            bool restoreFocus = false;
            foreach (Segment stale in _options.Keys.Where(s => !Items.Contains(s)).ToArray())
            {
                Control removed = _options[stale];
                _options.Remove(stale);
                restoreFocus |= removed.ContainsFocus;
                Controls.Remove(removed);
                removed.Dispose();
            }

            for (int i = 0; i < Items.Count; i++)
            {
                Segment segment = Items[i];
                if (!_options.TryGetValue(segment, out Control? control))
                {
                    control = CreateOption(segment);
                    control.KeyDown += OnOptionKeyDown;
                    control.PreviewKeyDown += OnOptionPreviewKeyDown;
                    _options[segment] = control;
                    Controls.Add(control);
                }

                control.TabStop = true;
                control.TabIndex = Math.Min(1 + i * 2, 31999);
                UpdateOption(control, segment, i);
                if (segment.ToolTipText.Length > 0 || _toolTip is not null)
                {
                    _toolTip ??= new ToolTip();
                    _toolTip.SetToolTip(control, segment.ToolTipText.Length > 0 ? segment.ToolTipText : null);
                }
            }

            if (restoreFocus)
            {
                FocusAfterRemoval(_lastRemovedIndex >= 0 ? _lastRemovedIndex : focusedIndex);
            }
        }
        finally
        {
            ResumeLayout(false);
            _syncing = false;
        }

        PerformLayout();
    }

    private int _lastRemovedIndex = -1;

    /// <summary>Remembers the position of a chip being closed so that the focus can move to its neighbor.</summary>
    private protected void SetRemovedIndex(int index) => _lastRemovedIndex = index;

    private void FocusAfterRemoval(int index)
    {
        _lastRemovedIndex = -1;
        if (index < 0)
        {
            return;
        }

        IEnumerable<Segment> candidates = Items.Skip(Math.Max(0, index)).Concat(Items.Take(Math.Max(0, index)).Reverse());
        Segment? target = candidates.FirstOrDefault(s => s.Enabled);
        if (target is not null && _options.TryGetValue(target, out Control? control))
        {
            control.Focus();
        }
    }

    /// <summary>The option padding and minimum height of the current SegmentSize.</summary>
    internal (Padding Padding, int MinHeight) OptionMetrics => SegmentSize switch
    {
        SegmentSize.Small => (new Padding(10, 2, 10, 2), 26),
        SegmentSize.Large => (new Padding(16, 8, 16, 8), 40),
        _ => (new Padding(12, 4, 12, 4), 32),
    };

    internal Size MeasureOption(Segment segment)
    {
        (Padding padding, int minHeight) = OptionMetrics;
        Size text = VisualPaint.Measure(segment.Text, Font);
        Image? icon = VisualPaint.ResolveImage(segment.Icon);
        int width = text.Width + (icon is not null ? 16 + (text.Width > 0 ? 6 : 0) : 0);
        int height = Math.Max(text.Height, icon is not null ? 16 : 0);
        return new Size(width + padding.Horizontal + 2, Math.Max(minHeight, height + padding.Vertical + 2));
    }

    private int RowPadding => Appearance switch { SegmentAppearance.Outlined => 0, SegmentAppearance.Pill => 3, _ => 2 };

    /// <summary>The bounds of the option row (the track) in client coordinates.</summary>
    internal Rectangle RowBounds { get; private set; }

    /// <summary>Positions the options (a row, or the wrapping flow of ChipGroup).</summary>
    private protected virtual void LayoutOptions()
    {
        bool rtl = RightToLeft == RightToLeft.Yes;
        int pad = RowPadding, spacing = Appearance == SegmentAppearance.Outlined ? 0 : 2;
        List<(Control Control, Size Size)> entries = [.. Items.Where(_options.ContainsKey).Select(s => (_options[s], MeasureOption(s)))];
        if (entries.Count == 0)
        {
            RowBounds = Rectangle.Empty;
            return;
        }

        int height = entries.Max(e => e.Size.Height);
        int natural = entries.Sum(e => e.Size.Width) + spacing * (entries.Count - 1);
        int available = Math.Max(0, Width - Inset * 2 - pad * 2);
        int[] widths = [.. entries.Select(e => e.Size.Width)];
        if (Stretch)
        {
            // Equal flex shares of the full width.
            int share = Math.Max(0, available - spacing * (entries.Count - 1));
            for (int i = 0; i < widths.Length; i++)
            {
                widths[i] = share / entries.Count + (i < share % entries.Count ? 1 : 0);
            }

            natural = available;
        }

        int rowWidth = natural + pad * 2;
        int rowLeft = rtl && !Stretch ? Width - Inset - rowWidth : Inset;
        RowBounds = new Rectangle(rowLeft, Inset, rowWidth, height + pad * 2);
        int x = rtl ? rowLeft + rowWidth - pad : rowLeft + pad;
        for (int i = 0; i < entries.Count; i++)
        {
            int w = widths[i];
            Rectangle bounds = rtl ? new Rectangle(x - w, Inset + pad, w, height) : new Rectangle(x, Inset + pad, w, height);
            entries[i].Control.Bounds = bounds;
            x += rtl ? -(w + spacing) : w + spacing;
        }
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        LayoutOptions();
        Invalidate();
    }

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        ViewChanged();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        PerformLayout();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        PaintTrack(e.Graphics);
    }

    /// <summary>Paints the track behind the options.</summary>
    private protected virtual void PaintTrack(Graphics g)
    {
        if (RowBounds.IsEmpty)
        {
            return;
        }

        VisualPaint.Smooth(g);
        Color track = Appearance switch
        {
            SegmentAppearance.Pill => ModernTheme.Get("SegmentedButton.Pill", "#1C2030", "#0E1016"),
            SegmentAppearance.Outlined => Color.Transparent,
            _ => ModernTheme.Get("SegmentedButton.Track", "#E9ECF3", "#2A2F3A"),
        };

        VisualPaint.WithOpacity(g, ClientSize, Enabled ? 1 : 0.45, lg => VisualPaint.FillRound(lg, track, RowBounds, Appearance == SegmentAppearance.Pill ? 24 : 8));
    }

    private void OnOptionPreviewKeyDown(object? sender, PreviewKeyDownEventArgs e)
    {
        if ((e.KeyCode is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End) && e.Modifiers == Keys.None)
        {
            e.IsInputKey = true;
        }
    }

    private void OnOptionKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Modifiers != Keys.None || !Enabled || e.KeyCode is not (Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End))
        {
            return;
        }

        Segment? current = SegmentOf(sender);
        int next = NavigationIndex(current is null ? -1 : Items.IndexOf(current), e.KeyCode, RightToLeft == RightToLeft.Yes);
        if (next >= 0 && _options.TryGetValue(Items[next], out Control? target))
        {
            target.Focus();
        }

        e.Handled = true;
    }

    /// <summary>The next enabled option for a navigation key, wrapping around disabled options (-1 when none).</summary>
    internal int NavigationIndex(int current, Keys key, bool rtl)
    {
        List<int> enabled = [];
        for (int i = 0; i < Items.Count; i++)
        {
            if (Items[i].Enabled)
            {
                enabled.Add(i);
            }
        }

        if (enabled.Count == 0)
        {
            return -1;
        }

        if (key == Keys.Home)
        {
            return enabled[0];
        }

        if (key == Keys.End)
        {
            return enabled[^1];
        }

        int direction = key is Keys.Right or Keys.Down ? 1 : -1;
        if (rtl && key is Keys.Left or Keys.Right)
        {
            direction = -direction;
        }

        int position = enabled.IndexOf(current);
        return position < 0 ? enabled[0] : enabled[(position + direction + enabled.Count) % enabled.Count];
    }

    private void DisposeNT()
    {
        _toolTip?.Dispose();
        _toolTip = null;
    }
}

/// <summary>One option button of a <see cref="SegmentedButton"/>, painted with the segmentedbutton/option appearance.</summary>
internal sealed class SegmentOption : Control
{
    private readonly SegmentedButton _owner;
    private bool _hot;
    private bool _pressed;

    internal SegmentOption(SegmentedButton owner, Segment segment)
    {
        _owner = owner;
        Segment = segment;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
        SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, false);
        BackColor = Color.Transparent;
    }

    internal Segment Segment { get; }

    internal bool IsHot => _hot;

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        VisualPaint.WithOpacity(e.Graphics, ClientSize, Enabled && _owner.Enabled ? 1 : 0.45, PaintOption);
    }

    private void PaintOption(Graphics g)
    {
        VisualPaint.Smooth(g);
        SegmentAppearance appearance = _owner.Appearance;
        bool selected = _owner.IsSelected(Segment);
        int index = _owner.Items.IndexOf(Segment), count = _owner.Items.Count;
        bool rtl = _owner.RightToLeft == RightToLeft.Yes;

        Color text = SegmentedButton.TextColor;
        Color back = Color.Transparent;
        Color border = Color.Transparent;
        float radius = 6;
        bool shadow = false;
        switch (appearance)
        {
            case SegmentAppearance.Outlined:
                border = ModernTheme.Get("SegmentedButton.Border", "#C7CFDF", "#4A5263");
                radius = 0;
                if (selected)
                {
                    back = SegmentedButton.PrimaryColor;
                    text = ModernTheme.Get("SegmentedButton.PrimaryText", "#FFFFFF", "#FFFFFF");
                    border = SegmentedButton.PrimaryColor;
                }

                break;
            case SegmentAppearance.Pill:
                text = ModernTheme.Get("SegmentedButton.PillText", "#CCD3E5", "#AEB6C8");
                radius = 20;
                if (selected)
                {
                    back = ModernTheme.Get("SegmentedButton.PillSelected", "#FFFFFF", "#E8ECF4");
                    text = ModernTheme.Get("SegmentedButton.PillSelectedText", "#13213B", "#13213B");
                }

                break;
            default:
                if (selected)
                {
                    back = ModernTheme.Get("SegmentedButton.Selected", "#FFFFFF", "#454C5C");
                    shadow = true;
                }

                break;
        }

        bool focused = VisualPaint.ShowFocus(this);
        if (Enabled && (_hot || focused))
        {
            border = SegmentedButton.PrimaryColor;
        }

        RectangleF r = new(0, 0, Width, Height);
        float tl = radius, tr = radius, br = radius, bl = radius;
        bool leftEdge = false;
        if (appearance == SegmentAppearance.Outlined)
        {
            int first = rtl ? count - 1 : 0, last = rtl ? 0 : count - 1;
            if (index == first) { tl = bl = 6; leftEdge = true; }
            if (index == last) { tr = br = 6; }
        }

        if (shadow)
        {
            // shadowLength 1, blur 3: a soft drop below the selected option.
            Color shadowColor = ModernTheme.Get("SegmentedButton.Shadow", "#D6DBE8", "#1A1D24");
            using GraphicsPath sp = VisualPaint.RoundRect(new RectangleF(r.X, r.Y + 1, r.Width, r.Height), tl, tr, br, bl);
            using SolidBrush sb = new(VisualPaint.Alpha(shadowColor, 0.9));
            g.FillPath(sb, sp);
            r.Height -= 1;
        }

        using (GraphicsPath path = VisualPaint.RoundRect(r, tl, tr, br, bl))
        {
            if (back.A > 0)
            {
                using SolidBrush brush = new(back);
                g.FillPath(brush, path);
            }
            else if (_pressed)
            {
                using SolidBrush brush = new(VisualPaint.Alpha(text, 0.08));
                g.FillPath(brush, path);
            }

            if (border.A > 0)
            {
                using Pen pen = new(border, 1);
                RectangleF inner = new(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1);
                if (appearance == SegmentAppearance.Outlined && !leftEdge && !(_hot || focused || selected))
                {
                    // outlined-middle: no left border (the neighbor's right border separates them).
                    inner = new RectangleF(r.X - 0.5f, r.Y + 0.5f, r.Width, r.Height - 1);
                }

                using GraphicsPath stroke = VisualPaint.RoundRect(inner, Math.Max(0, tl - 0.5f), Math.Max(0, tr - 0.5f), Math.Max(0, br - 0.5f), Math.Max(0, bl - 0.5f));
                g.DrawPath(pen, stroke);
            }
        }

        (Padding padding, _) = _owner.OptionMetrics;
        Rectangle content = Rectangle.FromLTRB(padding.Left + 1, 0, Width - padding.Right - 1, Height);
        Image? icon = VisualPaint.ResolveImage(Segment.Icon);
        Size textSize = VisualPaint.Measure(Segment.Text, Font);
        int total = textSize.Width + (icon is not null ? 16 + (textSize.Width > 0 ? 6 : 0) : 0);
        int x = content.Left + Math.Max(0, (content.Width - total) / 2);
        if (icon is not null)
        {
            int ix = rtl ? x + total - 16 : x;
            VisualPaint.DrawImage(g, icon, new RectangleF(ix, (Height - 16) / 2f, 16, 16));
            if (!rtl)
            {
                x += 22;
            }
        }

        Rectangle textBounds = new(x, 0, Math.Min(textSize.Width + 2, content.Right - x), Height);
        VisualPaint.Text(g, Segment.Text, Font, textBounds, text, HorizontalAlignment.Left, rtl);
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

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && Enabled)
        {
            _pressed = true;
            Focus();
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        bool pressed = _pressed;
        _pressed = false;
        Invalidate();
        if (pressed && e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location))
        {
            _owner.ProcessItemClick(Segment);
            if (!IsDisposed)
            {
                OnClick(EventArgs.Empty);
                OnMouseClick(e);
            }
        }
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Enter or Keys.Space || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Modifiers == Keys.None && e.KeyCode is Keys.Enter or Keys.Space)
        {
            e.Handled = true;
            _owner.ProcessItemClick(Segment);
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

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
    }
}
