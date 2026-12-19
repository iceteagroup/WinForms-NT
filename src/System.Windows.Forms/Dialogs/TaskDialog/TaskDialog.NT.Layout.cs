// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

internal sealed partial class NTTaskDialogForm
{
    // The parts of the card, in card coordinates (set by PerformDialogLayout, painted by PaintCard).
    private Rectangle _mainIconBounds;
    private Rectangle _footnoteIconBounds;
    private int _iconBarBottom;
    private int _bandTop;
    private int _bandBottom;
    private int _footerTop;

    /// <summary>Whether the phone layout (a card over a scrim) is used.</summary>
    internal bool NTCompact => _compact;

    internal Rectangle NTCardBounds => _card.Bounds;

    /// <summary>The screen changed its size (a page resized, a phone rotated): laid out again for it.</summary>
    internal override void NTOnScreenResized()
    {
        if (_compact || NTDialogs.IsCompact(NTDialogs.GetWorkingArea(_owner)))
        {
            PerformDialogLayout();
            if (!_compact)
            {
                NTCenterOnScreen();
            }

            Invalidate(true);
            return;
        }

        base.NTOnScreenResized();
    }

    /// <summary>Lays out the parts and sizes the dialog (TDM_SET_ELEMENT_TEXT resizes the native dialog too).</summary>
    internal void PerformDialogLayout()
    {
        if (_page is null || _buttons.Count == 0)
        {
            return;
        }

        Rectangle workingArea = NTDialogs.GetWorkingArea(_owner);
        _compact = NTDialogs.IsCompact(workingArea);
        int margin = L(NTDialogs.Style == NTDialogStyle.Windows ? 12 : 16);
        int iconSize = L(32);
        bool hasIcon = _mainIcon is not null;
        int textLeft = hasIcon ? margin + iconSize + L(10) : margin;
        TextFormatFlags flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl;

        // Band buttons (not command links), measured.
        List<Button> bandButtons = [.. _buttons.Select(b => b.Button).Where(b => b is not NTCommandLinkButton)];
        int buttonHeight = L(23);
        int buttonGap = L(6);
        int[] widths = new int[bandButtons.Count];
        for (int i = 0; i < bandButtons.Count; i++)
        {
            Size size = TextRenderer.MeasureText(NTDialogs.StripMnemonic(bandButtons[i].Text), bandButtons[i].Font);
            widths[i] = Math.Max(L(66), size.Width + L(20) + (bandButtons[i].Image is null ? 0 : L(20)));
        }

        int rowWidth = widths.Sum() + buttonGap * Math.Max(0, bandButtons.Count - 1);
        Size expanderSize = _expander is null ? Size.Empty : _expander.GetPreferredSize(Size.Empty);
        Size verificationSize = _verification is null ? Size.Empty : _verification.GetPreferredSize(Size.Empty);

        // The card width.
        int width;
        if (_compact)
        {
            width = workingArea.Width - 2 * L(NTDialogs.CompactMargin);
        }
        else
        {
            int textWidth = L(340);
            if (_page.SizeToContent && _heading is not null)
            {
                int headingWidth = TextRenderer.MeasureText(_heading.Text, _heading.Font, Size.Empty, TextFormatFlags.NoPrefix).Width;
                textWidth = Math.Max(textWidth, Math.Min(headingWidth + L(4), workingArea.Width * 3 / 4 - textLeft - margin));
            }

            width = textLeft + textWidth + margin;
            int bandRow = rowWidth + 2 * margin + (expanderSize.Width > 0 ? expanderSize.Width + L(16) : verificationSize.Width > 0 ? verificationSize.Width + L(16) : 0);
            width = Math.Max(width, bandRow);
            width = Math.Min(width, workingArea.Width - L(40));
        }

        int contentWidth = width - textLeft - margin;
        int y = margin;

        // Heading (on the colored bar of the shield icons).
        int headingTop = y;
        if (_heading is not null)
        {
            if (_iconBar is not null)
            {
                y += L(4);
            }

            int h = TextRenderer.MeasureText(_heading.Text, _heading.Font, new Size(contentWidth, int.MaxValue), flags).Height;
            _heading.SetBounds(textLeft, y, contentWidth, h);
            y += h;
            if (_iconBar is not null)
            {
                y = Math.Max(y + L(4), headingTop + iconSize + L(8));
                _iconBarBottom = y + L(2);
                y = _iconBarBottom + L(10);
            }
            else
            {
                y += L(8);
            }
        }
        else
        {
            _iconBarBottom = 0;
        }

        _mainIconBounds = hasIcon ? new Rectangle(margin, _iconBar is not null ? headingTop + L(2) : headingTop, iconSize, iconSize) : Rectangle.Empty;

        if (_text is not null)
        {
            int h = TextRenderer.MeasureText(_text.Text, _text.Font, new Size(contentWidth, int.MaxValue), flags).Height;
            _text.SetBounds(textLeft, y, contentWidth, h);
            y += h + L(8);
        }

        bool expandedInFooter = _page.Expander?.Position == TaskDialogExpanderPosition.AfterFootnote;
        if (_expandedText is not null)
        {
            _expandedText.Visible = _expanded;
            if (_expanded && !expandedInFooter)
            {
                int h = TextRenderer.MeasureText(_expandedText.Text, _expandedText.Font, new Size(contentWidth, int.MaxValue), flags).Height;
                _expandedText.SetBounds(textLeft, y, contentWidth, h);
                y += h + L(8);
            }
        }

        if (_radios.Count > 0)
        {
            y += L(2);
            foreach ((_, RadioButton radio) in _radios)
            {
                int h = Math.Max(L(20), radio.GetPreferredSize(new Size(contentWidth, 0)).Height);
                radio.SetBounds(textLeft, y, contentWidth, h);
                y += h + L(4);
            }

            y += L(4);
        }

        if (_progress is not null)
        {
            y += L(2);
            _progress.SetBounds(textLeft, y, contentWidth, L(15));
            y += L(15) + L(12);
        }

        bool hasLinks = false;
        foreach ((_, Button button) in _buttons)
        {
            if (button is NTCommandLinkButton link)
            {
                hasLinks = true;
                int h = link.MeasureHeight(contentWidth + L(8));
                link.SetBounds(textLeft - L(8), y, contentWidth + L(8), h);
                y += h + L(2);
            }
        }

        if (hasLinks)
        {
            y += L(8);
        }

        if (hasIcon)
        {
            y = Math.Max(y, _mainIconBounds.Bottom + L(8));
        }

        _bandTop = y + L(8);

        // The button band: expander (or verification) on the left, buttons on the right.
        int rowTop = _bandTop + L(10);
        int x = width - margin - rowWidth;
        for (int i = 0; i < bandButtons.Count; i++)
        {
            bandButtons[i].SetBounds(x, rowTop, widths[i], buttonHeight);
            x += widths[i] + buttonGap;
        }

        int bandContentBottom = rowTop + buttonHeight;
        if (_expander is not null)
        {
            _expander.SetBounds(margin, rowTop + (buttonHeight - expanderSize.Height) / 2, expanderSize.Width, expanderSize.Height);
        }

        if (_verification is not null)
        {
            int top = _expander is null ? rowTop + (buttonHeight - verificationSize.Height) / 2 : bandContentBottom + L(8);
            _verification.SetBounds(margin, top, verificationSize.Width, verificationSize.Height);
            bandContentBottom = Math.Max(bandContentBottom, _verification.Bottom);
        }

        _bandBottom = bandContentBottom + L(10);

        // Footnote, and the expanded information when it goes after it.
        int height = _bandBottom;
        _footerTop = 0;
        bool footerExpanded = _expandedText is not null && _expanded && expandedInFooter;
        if (_footnote is not null || footerExpanded)
        {
            _footerTop = _bandBottom;
            int fy = _footerTop + L(10);
            if (_footnote is not null)
            {
                int left = margin + (_footnoteIcon is null ? 0 : L(16) + L(6));
                int fw = width - left - margin;
                int h = TextRenderer.MeasureText(_footnote.Text, _footnote.Font, new Size(fw, int.MaxValue), flags).Height;
                _footnoteIconBounds = _footnoteIcon is null ? Rectangle.Empty : new Rectangle(margin, fy, L(16), L(16));
                _footnote.SetBounds(left, fy, fw, h);
                fy += Math.Max(h, _footnoteIconBounds.Height) + L(10);
            }

            if (footerExpanded)
            {
                int fw = width - 2 * margin;
                int h = TextRenderer.MeasureText(_expandedText!.Text, _expandedText.Font, new Size(fw, int.MaxValue), flags).Height;
                _expandedText.SetBounds(margin, fy, fw, h);
                fy += h + L(10);
            }

            height = fy;
        }

        if (RightToLeft == RightToLeft.Yes)
        {
            foreach (Control control in _card.Controls)
            {
                control.Left = width - control.Right;
            }

            _mainIconBounds = Mirror(_mainIconBounds, width);
            _footnoteIconBounds = Mirror(_footnoteIconBounds, width);
        }

        _card.Size = new Size(width, height);
        if (_compact)
        {
            FormBorderStyle = FormBorderStyle.None;
            Bounds = workingArea;
            _card.Location = new Point(L(NTDialogs.CompactMargin), Math.Max(L(NTDialogs.CompactMargin), (workingArea.Height - height) / 2));
        }
        else
        {
            FormBorderStyle = FormBorderStyle.FixedDialog;
            _card.Location = Point.Empty;
            ClientSize = _card.Size;
            if (!_positioned)
            {
                _positioned = true;
                Location = GetStartLocation(workingArea);
            }
            else
            {
                // Keep the dialog on the screen when it grows.
                Rectangle bounds = Bounds;
                int left = Math.Max(workingArea.X, Math.Min(bounds.X, workingArea.Right - bounds.Width));
                int top = Math.Max(workingArea.Y, Math.Min(bounds.Y, workingArea.Bottom - bounds.Height));
                Location = new Point(left, top);
            }
        }

        _card.Invalidate();
        Invalidate();
    }

    private static Rectangle Mirror(Rectangle r, int width) => r.IsEmpty ? r : new Rectangle(width - r.Right, r.Y, r.Width, r.Height);

    private Point GetStartLocation(Rectangle workingArea)
    {
        Size size = Size;
        Rectangle area = _startupLocation == TaskDialogStartupLocation.CenterOwner
            && _owner is { Visible: true } owner && owner is not Form { WindowState: FormWindowState.Minimized }
                ? owner.Bounds
                : workingArea;
        int x = area.X + (area.Width - size.Width) / 2;
        int y = area.Y + (area.Height - size.Height) / 2;
        x = Math.Max(workingArea.X, Math.Min(x, workingArea.Right - size.Width));
        y = Math.Max(workingArea.Y, Math.Min(y, workingArea.Bottom - size.Height));
        return new Point(x, y);
    }

    /// <summary>Paints the backgrounds of the card: content area, icon bar, button band, footnote area, and the icons.</summary>
    internal void PaintCard(Graphics g, Size size)
    {
        g.FillRectangle(NTThemeBrushes.Brush(NTDialogs.ContentBack), 0, 0, size.Width, size.Height);
        if (_iconBar is { } bar)
        {
            g.FillRectangle(NTThemeBrushes.Brush(bar), 0, 0, size.Width, _iconBarBottom);
        }

        Color band = NTDialogs.BandBack;
        g.FillRectangle(NTThemeBrushes.Brush(band), 0, _bandTop, size.Width, _bandBottom - _bandTop);
        if (NTDialogs.Style != NTDialogStyle.Windows || NTTheme.IsDark)
        {
            g.DrawLine(NTThemeBrushes.Pen(NTDialogs.Separator), 0, _bandTop, size.Width, _bandTop);
        }

        if (_footerTop > 0)
        {
            g.FillRectangle(NTThemeBrushes.Brush(band), 0, _footerTop, size.Width, size.Height - _footerTop);
            g.DrawLine(NTThemeBrushes.Pen(NTDialogs.Separator), L(8), _footerTop, size.Width - L(8), _footerTop);
        }

        if (_mainIcon is not null)
        {
            g.DrawImage(_mainIcon, _mainIconBounds);
        }

        if (_footnoteIcon is not null)
        {
            g.DrawImage(_footnoteIcon, _footnoteIconBounds);
        }
    }

    // -------------------------------------------------------------------------------------------------------------
    // Phone layout: transparent surface with a scrim
    // -------------------------------------------------------------------------------------------------------------

    internal override bool NTIsTransparentSurface => _compact || base.NTIsTransparentSurface;

    private protected override PlatformWindowOptions NTGetWindowOptions()
    {
        PlatformWindowOptions options = base.NTGetWindowOptions();
        if (!_compact)
        {
            return options;
        }

        return new PlatformWindowOptions
        {
            Kind = options.Kind,
            Bounds = options.Bounds,
            Title = options.Title,
            Owner = options.Owner,
            TopMost = options.TopMost,
            ShowInTaskbar = options.ShowInTaskbar,
            Resizable = false,
            MinimumSize = options.MinimumSize,
            MaximumSize = options.MaximumSize,
            Transparent = true,
        };
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (_compact)
        {
            using SolidBrush scrim = new(NTDialogs.Scrim);
            e.Graphics.FillRectangle(scrim, ClientRectangle);
            return;
        }

        base.OnPaintBackground(e);
    }
}

/// <summary>The surface of the task dialog that holds its controls and paints the areas behind them.</summary>
internal sealed class NTTaskDialogCard : Control
{
    private readonly NTTaskDialogForm _form;

    internal NTTaskDialogCard(NTTaskDialogForm form)
    {
        _form = form;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        TabStop = false;
    }

    protected override void OnPaintBackground(PaintEventArgs e) => _form.PaintCard(e.Graphics, ClientSize);
}

/// <summary>The expando button of the task dialog: a round chevron button followed by the "See details" text.</summary>
internal sealed class NTTaskDialogExpanderButton : Button
{
    private bool _expanded;

    internal NTTaskDialogExpanderButton()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        UseMnemonic = true;
    }

    internal string CollapsedText { get; set; } = string.Empty;

    internal string ExpandedText { get; set; } = string.Empty;

    internal bool Expanded
    {
        get => _expanded;
        set
        {
            _expanded = value;
            Text = value ? ExpandedText : CollapsedText;
            Invalidate();
        }
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        Size text = TextRenderer.MeasureText(NTDialogs.StripMnemonic(Text), Font);
        return new Size(LogicalToDeviceUnits(19 + 6 + 4) + text.Width, Math.Max(LogicalToDeviceUnits(21), text.Height + LogicalToDeviceUnits(4)));
    }

    protected override void OnPaintBackground(PaintEventArgs pevent)
    {
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        Graphics g = pevent.Graphics;
        int d = LogicalToDeviceUnits(19);
        Rectangle circle = new(1, (Height - d) / 2, d - 1, d - 1);
        bool hot = MouseIsOver || MouseIsPressed;
        Color border = NTTheme.Get(hot ? "Button.HotBorder" : "Button.Border");
        Color face = NTTheme.Get(MouseIsPressed ? "Button.PressedFace" : hot ? "Button.HotFace" : "Button.Face");
        SmoothingMode smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.FillEllipse(NTThemeBrushes.Brush(face), circle);
        g.DrawEllipse(NTThemeBrushes.Pen(border), circle);

        // The chevron: down when collapsed, up when expanded.
        Color glyph = NTTheme.Get(KnownColor.ControlText);
        using Pen pen = new(NTTheme.Resolve(glyph), LogicalToDeviceUnits(1) * 1.5f);
        float cx = circle.X + circle.Width / 2f;
        float cy = circle.Y + circle.Height / 2f;
        float w = d * 0.22f;
        float h = d * 0.12f;
        if (_expanded)
        {
            g.DrawLines(pen, [new PointF(cx - w, cy + h), new PointF(cx, cy - h), new PointF(cx + w, cy + h)]);
        }
        else
        {
            g.DrawLines(pen, [new PointF(cx - w, cy - h), new PointF(cx, cy + h), new PointF(cx + w, cy - h)]);
        }

        g.SmoothingMode = smoothing;
        Rectangle textBounds = new(circle.Right + LogicalToDeviceUnits(6), 0, Width - circle.Right - LogicalToDeviceUnits(6), Height);
        TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
        if (!ShowKeyboardCues)
        {
            flags |= TextFormatFlags.HidePrefix;
        }

        TextRenderer.DrawText(g, Text, Font, textBounds, NTTheme.Get(Enabled ? KnownColor.ControlText : KnownColor.GrayText), flags);
        if (Focused && ShowFocusCues)
        {
            Size textSize = TextRenderer.MeasureText(NTDialogs.StripMnemonic(Text), Font);
            ControlPaint.DrawFocusRectangle(g, new Rectangle(textBounds.X - 1, (Height - textSize.Height) / 2, textSize.Width + 2, textSize.Height));
        }
    }
}

/// <summary>A command link (TDF_USE_COMMAND_LINKS): an arrow, a large text and an optional description.</summary>
internal sealed class NTCommandLinkButton : Button
{
    private string? _description;
    private bool _showShield;

    internal NTCommandLinkButton()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        UseMnemonic = true;
    }

    internal string? Description
    {
        get => _description;
        set
        {
            _description = value;
            Invalidate();
        }
    }

    internal bool ShowShield
    {
        get => _showShield;
        set
        {
            _showShield = value;
            Invalidate();
        }
    }

    private Font TitleFont => new(Font.FontFamily, 11.25f, FontStyle.Regular);

    private int L(int value) => LogicalToDeviceUnits(value);

    internal int MeasureHeight(int width)
    {
        using Font title = TitleFont;
        int textWidth = width - L(34) - L(8);
        TextFormatFlags flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;
        int height = TextRenderer.MeasureText(NTDialogs.StripMnemonic(Text), title, new Size(textWidth, int.MaxValue), flags).Height;
        if (!string.IsNullOrEmpty(_description))
        {
            height += L(2) + TextRenderer.MeasureText(_description, Font, new Size(textWidth, int.MaxValue), flags).Height;
        }

        return Math.Max(L(41), height + L(20));
    }

    protected override void OnPaintBackground(PaintEventArgs pevent)
    {
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        Graphics g = pevent.Graphics;
        Rectangle bounds = new(0, 0, Width - 1, Height - 1);
        bool pressed = MouseIsPressed && MouseIsDown;
        bool hot = MouseIsOver || pressed;
        SmoothingMode smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (hot || Focused)
        {
            Color face = NTTheme.Get(pressed ? "Button.PressedFace" : hot ? "Button.HotFace" : "Button.Face");
            Color border = NTTheme.Get(pressed ? "Button.PressedBorder" : hot ? "Button.HotBorder" : "Button.Border");
            using GraphicsPath path = new();
            path.AddRoundedRectangle(bounds, new Size(L(6), L(6)));
            if (hot)
            {
                g.FillPath(NTThemeBrushes.Brush(face), path);
            }

            g.DrawPath(NTThemeBrushes.Pen(border), path);
        }

        // The arrow (or the shield).
        Rectangle glyph = new(L(10), L(12), L(16), L(16));
        if (_showShield)
        {
            using Bitmap? shield = TaskDialog.NTGetStandardIconImage(TaskDialogStandardIcon.Shield, L(16));
            if (shield is not null)
            {
                g.DrawImage(shield, glyph);
            }
        }
        else
        {
            Color arrow = Enabled ? NTTheme.Get("Accent") : NTTheme.Get(KnownColor.GrayText);
            using Pen pen = new(arrow, L(2));
            float cy = glyph.Y + glyph.Height / 2f;
            g.DrawLine(pen, glyph.X + L(1), cy, glyph.Right - L(2), cy);
            g.DrawLines(pen, [new PointF(glyph.Right - L(7), cy - L(5)), new PointF(glyph.Right - L(2), cy), new PointF(glyph.Right - L(7), cy + L(5))]);
        }

        g.SmoothingMode = smoothing;

        int left = L(34);
        int textWidth = Width - left - L(8);
        TextFormatFlags flags = TextFormatFlags.WordBreak;
        if (!ShowKeyboardCues)
        {
            flags |= TextFormatFlags.HidePrefix;
        }

        using Font title = TitleFont;
        Color titleColor = !Enabled ? NTTheme.Get(KnownColor.GrayText)
            : NTTheme.Current.Name.StartsWith("windows11", StringComparison.OrdinalIgnoreCase)
                ? (NTTheme.IsDark ? Color.FromArgb(0x99, 0xCC, 0xFF) : Color.FromArgb(0x15, 0x1C, 0x55))
                : NTTheme.Get(KnownColor.ControlText);
        int titleHeight = TextRenderer.MeasureText(NTDialogs.StripMnemonic(Text), title, new Size(textWidth, int.MaxValue), flags | TextFormatFlags.NoPrefix).Height;
        TextRenderer.DrawText(g, Text, title, new Rectangle(left, L(10), textWidth, titleHeight), titleColor, flags);
        if (!string.IsNullOrEmpty(_description))
        {
            TextRenderer.DrawText(g, _description, Font, new Rectangle(left, L(10) + titleHeight + L(2), textWidth, Height), NTTheme.Get(Enabled ? KnownColor.ControlText : KnownColor.GrayText), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
    }
}
