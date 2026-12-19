// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

// Painting and input of ChipLabel (wisej.web.ChipLabel.js and ChipLabel.mixin.theme): a pill with an optional status
// dot, icon, centered caption and an independent close button. Activation (click, Enter, Space) toggles Selected when
// Selectable and raises Click; the close button (click, or Delete/Backspace on the focused chip) raises CloseClick.
public partial class ChipLabel
{
    private const int Gap = 6;
    private const int DotSize = 7;
    private const int IconSize = 14;
    private const int CloseSize = 18;

    private bool _hot;
    private bool _closeHot;
    private bool _pressed;
    private bool _closePressed;
    private Timer? _pulseTimer;
    private DateTime _pulseStart;
    private VisualToolTip? _closeTip;

    /// <summary>Initializes a soft, neutral, pill-shaped chip.</summary>
    public ChipLabel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
        SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, false);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
    }

    /// <summary>The colors of a tone: strong (text, outline, dot), soft (soft background) and filled (filled background).</summary>
    internal static (Color Strong, Color Soft, Color Filled) ToneColors(ChipTone tone) => tone switch
    {
        ChipTone.Primary => (ModernTheme.Get("ChipLabel.Primary", "#4F46E5", "#A5A0FF"), ModernTheme.Get("ChipLabel.PrimarySoft", "#ECEBFF", "#2D2A5A"), ModernTheme.Get("ChipLabel.PrimaryFilled", "#4F46E5", "#5B53EE")),
        ChipTone.Success => (ModernTheme.Get("ChipLabel.Success", "#008E50", "#4ADE96"), ModernTheme.Get("ChipLabel.SuccessSoft", "#DEF6E9", "#173B2A"), ModernTheme.Get("ChipLabel.SuccessFilled", "#008E50", "#0A8A50")),
        ChipTone.Warning => (ModernTheme.Get("ChipLabel.Warning", "#B95600", "#FFB066"), ModernTheme.Get("ChipLabel.WarningSoft", "#FFF1E0", "#43301A"), ModernTheme.Get("ChipLabel.WarningFilled", "#B95600", "#B95A0A")),
        ChipTone.Danger => (ModernTheme.Get("ChipLabel.Danger", "#D82032", "#FF7A86"), ModernTheme.Get("ChipLabel.DangerSoft", "#FFE5E9", "#4A1E25"), ModernTheme.Get("ChipLabel.DangerFilled", "#D82032", "#C8283A")),
        _ => (ModernTheme.Get("ChipLabel.Neutral", "#556178", "#B2BACB"), ModernTheme.Get("ChipLabel.NeutralSoft", "#EEF0F5", "#2C313C"), ModernTheme.Get("ChipLabel.NeutralFilled", "#556178", "#4E5869")),
    };

    private Padding ChipPadding => ChipSize switch
    {
        ChipSize.Small => new Padding(8, 2, 8, 2),
        ChipSize.Large => new Padding(12, 5, 12, 5),
        _ => new Padding(10, 3, 10, 3),
    };

    private Font ChipFont => VisualPaint.Resize(Font, ChipSize switch { ChipSize.Small => 11, ChipSize.Large => 14, _ => 12 });

    private Image? IconImage => VisualPaint.ResolveImage(Icon);

    /// <summary>The bounds of the close button, or empty when the chip is not closable.</summary>
    internal Rectangle CloseBounds
    {
        get
        {
            if (!Closable)
            {
                return Rectangle.Empty;
            }

            Rectangle content = ContentBounds;
            int x = RightToLeft == RightToLeft.Yes ? content.Left : content.Right - CloseSize;
            return new Rectangle(x, content.Top + (content.Height - CloseSize) / 2, CloseSize, CloseSize);
        }
    }

    private Rectangle ContentBounds
    {
        get
        {
            Padding padding = ChipPadding;
            Rectangle r = ClientRectangle;
            return new Rectangle(r.Left + padding.Left + 1, r.Top + padding.Top + 1, Math.Max(0, r.Width - padding.Horizontal - 2), Math.Max(0, r.Height - padding.Vertical - 2));
        }
    }

    /// <summary>The size that fits the caption, dot, icon and close button with the ChipSize padding.</summary>
    public override Size GetPreferredSize(Size proposedSize)
    {
        Padding padding = ChipPadding;
        Size text = VisualPaint.Measure(Text, ChipFont);
        int width = text.Width;
        int parts = 0;
        if (ShowDot) { width += DotSize; parts++; }
        if (IconImage is not null) { width += IconSize; parts++; }
        if (Closable) { width += CloseSize; parts++; }
        width += parts * Gap;
        int height = Math.Max(Math.Max(text.Height, Closable ? CloseSize : 0), IconImage is not null ? IconSize : 0);
        return new Size(width + padding.Horizontal + 2, height + padding.Vertical + 2);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        VisualPaint.WithOpacity(e.Graphics, ClientSize, Enabled ? 1 : 0.5, PaintChip);
        UpdatePulseTimer();
    }

    private void PaintChip(Graphics g)
    {
        VisualPaint.Smooth(g);
        (Color strong, Color soft, Color filled) = ToneColors(Tone);
        Color back = Variant switch { ChipVariant.Filled => filled, ChipVariant.Outline => Color.Transparent, _ => soft };
        Color fore = Variant == ChipVariant.Filled ? ModernTheme.Get("ChipLabel.FilledText", "#FFFFFF", "#FFFFFF") : strong;
        Color border = Variant == ChipVariant.Outline ? strong : Color.Transparent;
        float borderWidth = 1;
        if (Selected)
        {
            border = ToneColors(ChipTone.Primary).Strong;
            borderWidth = 2;
        }

        float radius = Shape == ChipShape.Rounded ? 6 : 999;
        RectangleF chip = new(0, 0, Width, Height);
        bool focused = VisualPaint.ShowFocus(this);
        if (focused)
        {
            // The mixin draws a 2 px focus shadow outside the chip; here the chip is inset to keep it in bounds.
            VisualPaint.FillRound(g, VisualPaint.FocusRing, chip, radius);
            chip.Inflate(-2, -2);
        }

        VisualPaint.FillRound(g, back, chip, radius);
        if (Variant == ChipVariant.Outline && (_hot && !_closeHot))
        {
            VisualPaint.FillRound(g, VisualPaint.Alpha(strong, 0.08), chip, radius);
        }
        else if (Variant != ChipVariant.Outline && _hot && !_closeHot)
        {
            VisualPaint.FillRound(g, VisualPaint.Alpha(Variant == ChipVariant.Filled ? Color.White : strong, _pressed ? 0.16 : 0.08), chip, radius);
        }

        VisualPaint.StrokeRound(g, border, chip, radius, borderWidth);

        bool rtl = RightToLeft == RightToLeft.Yes;
        Rectangle content = ContentBounds;
        int left = content.Left, right = content.Right;
        int middle = content.Top + content.Height / 2;
        if (ShowDot)
        {
            Color dot = Variant == ChipVariant.Filled ? fore : strong;
            float scale = 1, opacity = 1;
            if (Pulse && Enabled)
            {
                // @keyframes wisej-chiplabel-pulse: 1.5 s, opacity 1 -> .45, scale 1 -> 1.35.
                double phase = (DateTime.UtcNow - _pulseStart).TotalSeconds % 1.5 / 1.5;
                double wave = (1 - Math.Cos(phase * Math.PI * 2)) / 2;
                scale = (float)(1 + 0.35 * wave);
                opacity = (float)(1 - 0.55 * wave);
            }

            float size = DotSize * scale;
            float cx = rtl ? right - DotSize / 2f : left + DotSize / 2f;
            VisualPaint.FillEllipse(g, VisualPaint.Alpha(dot, opacity), new RectangleF(cx - size / 2, middle - size / 2, size, size));
            if (rtl) right -= DotSize + Gap; else left += DotSize + Gap;
        }

        if (IconImage is { } icon)
        {
            int x = rtl ? right - IconSize : left;
            VisualPaint.DrawImage(g, icon, new RectangleF(x, middle - IconSize / 2f, IconSize, IconSize));
            if (rtl) right -= IconSize + Gap; else left += IconSize + Gap;
        }

        Rectangle close = CloseBounds;
        if (Closable)
        {
            if (rtl) left += CloseSize + Gap; else right -= CloseSize + Gap;
            Color glyph = fore;
            if (_closeHot)
            {
                VisualPaint.FillEllipse(g, ModernTheme.Get("ChipLabel.CloseHover", Variant == ChipVariant.Filled ? "#33FFFFFF" : "#DFE4EF", "#3A4150"), close);
                glyph = Variant == ChipVariant.Filled ? fore : ModernTheme.Get("ChipLabel.CloseHoverText", "#334155", "#E2E8F0");
            }

            float c = 3f;
            using Pen pen = new(glyph, 1.4f);
            PointF center = new(close.Left + close.Width / 2f, close.Top + close.Height / 2f);
            g.DrawLine(pen, center.X - c, center.Y - c, center.X + c, center.Y + c);
            g.DrawLine(pen, center.X - c, center.Y + c, center.X + c, center.Y - c);
        }

        Rectangle label = Rectangle.FromLTRB(left, content.Top, Math.Max(left, right), content.Bottom);
        VisualPaint.Text(g, Text, ChipFont, label, fore, HorizontalAlignment.Center, rtl);
    }

    private void UpdatePulseTimer()
    {
        bool animate = Pulse && ShowDot && Enabled && Visible && IsHandleCreated && SystemInformation.UIEffectsEnabled;
        if (animate && _pulseTimer is null)
        {
            _pulseStart = DateTime.UtcNow;
            _pulseTimer = new Timer { Interval = 50 };
            _pulseTimer.Tick += (_, _) => Invalidate();
            _pulseTimer.Start();
        }
        else if (!animate && _pulseTimer is not null)
        {
            _pulseTimer.Dispose();
            _pulseTimer = null;
        }
    }

    private void Activate()
    {
        if (IsDisposed || !Enabled)
        {
            return;
        }

        if (Selectable)
        {
            Selected = !Selected;
        }

        if (!IsDisposed && Enabled)
        {
            OnClick(EventArgs.Empty);
        }
    }

    /// <summary>Raises CloseClick when the chip is enabled and closable.</summary>
    internal void PerformClose()
    {
        if (!IsDisposed && Enabled && Closable)
        {
            OnCloseClick(EventArgs.Empty);
        }
    }

    /// <summary>Activates the chip as a click would: toggles Selected when Selectable and raises Click.</summary>
    internal void PerformClick() => Activate();

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        bool closeHot = CloseBounds.Contains(e.Location);
        if (!_hot || closeHot != _closeHot)
        {
            _hot = true;
            _closeHot = closeHot;
            Invalidate();
        }

        _closeTip ??= new VisualToolTip(this);
        string closeText = VisualText.Format(VisualText.Get("ChipLabelDefaultCloseText", CloseText), Text);
        _closeTip.Update(closeHot ? closeText : null, e.Location);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hot = _closeHot = false;
        _closeTip?.Hide();
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        _closeTip?.Hide();
        if (e.Button != MouseButtons.Left || !Enabled)
        {
            return;
        }

        _closePressed = CloseBounds.Contains(e.Location);
        _pressed = !_closePressed;
        if (_pressed && CanFocus)
        {
            Focus();
        }

        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        bool pressed = _pressed, closePressed = _closePressed;
        _pressed = _closePressed = false;
        Invalidate();
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        if (closePressed && CloseBounds.Contains(e.Location))
        {
            PerformClose();
        }
        else if (pressed && ClientRectangle.Contains(e.Location))
        {
            Activate();
            if (!IsDisposed)
            {
                OnMouseClick(e);
            }
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Modifiers != Keys.None)
        {
            return;
        }

        switch (e.KeyCode)
        {
            case Keys.Enter:
            case Keys.Space:
                e.Handled = true;
                Activate();
                break;
            case Keys.Delete:
            case Keys.Back:
                if (Closable)
                {
                    e.Handled = true;
                    PerformClose();
                }

                break;
        }
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Enter or Keys.Space || base.IsInputKey(keyData);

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

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Invalidate();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        UpdatePulseTimer();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _pulseTimer?.Dispose();
            _pulseTimer = null;
            _closeTip?.Dispose();
            _closeTip = null;
        }

        base.Dispose(disposing);
    }

    /// <summary>The pressed state, for tests.</summary>
    [Browsable(false), EditorBrowsable(EditorBrowsableState.Never)]
    internal bool IsCloseHot => _closeHot;
}
