// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Drawing;

namespace System.Windows.Forms;

// Painting and input of KpiPanel (wisej.web.KpiPanel.js, KpiPanel.mixin.theme): a rounded card (padding 16) with the
// title (monospace caps) and the icon button in the header, the value (30 px) with the trend, the caption, and the
// optional compact visual (area sparkline, progress bar or arc gauge). The accent is a 3 pixel colored edge.
public partial class KpiPanel
{
    private const int BodyPadding = 16;
    private const int IconSize = 30;

    private bool _iconHot;
    private bool _iconPressed;
    private bool _pressed;
    private Rectangle _iconBounds;

    private void InitializeNT()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, false);
        BackColor = Color.Transparent;
    }

    internal static Color ToneColor(KpiTone tone) => tone switch
    {
        KpiTone.Neutral => ModernTheme.Get("KpiPanel.Neutral", "#94A3B8", "#8A96AB"),
        KpiTone.Success => ModernTheme.Get("KpiPanel.Success", "#00AE60", "#22C77F"),
        KpiTone.Warning => ModernTheme.Get("KpiPanel.Warning", "#F59A23", "#F5A83F"),
        KpiTone.Danger => ModernTheme.Get("KpiPanel.Danger", "#EF3340", "#F25C6A"),
        _ => ModernTheme.Get("KpiPanel.Primary", "#4F46E5", "#7C75FF"),
    };

    private static Font TitleFont => VisualPaint.MonoFont(10);

    private static Font ValueFont => VisualPaint.UIFont(30);

    private static Font CaptionFont => VisualPaint.UIFont(12);

    /// <summary>The formatted trend with its direction marker, or null.</summary>
    internal string? TrendText => Trend is decimal trend
        ? (trend > 0 ? "▲ " : trend < 0 ? "▼ " : "— ") + trend.ToString(TrendFormat, CultureInfo.CurrentCulture)
        : null;

    /// <summary>The bounds of the icon button (empty when there is no icon).</summary>
    internal Rectangle IconBounds => _iconBounds;

    private double[] VisualSamples => ChartSeries is null ? SparklineValues : [.. ChartData.Points(ChartSeries, null).Select(p => p.Value)];

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        VisualPaint.WithOpacity(e.Graphics, ClientSize, Enabled ? 1 : 0.5, PaintCard);
    }

    private void PaintCard(Graphics g)
    {
        VisualPaint.Smooth(g);
        bool rtl = RightToLeft == RightToLeft.Yes;
        RectangleF card = new(0, 0, Width, Height);
        Color tone = ToneColor(Tone);
        Color border = VisualPaint.ShowFocus(this) ? ToneColor(KpiTone.Primary) : ModernTheme.Get("KpiPanel.Border", "#DDE3EF", "#353B48");
        Color background = ModernTheme.Get("KpiPanel.Background", "#FFFFFF", "#1E222A");

        // The 1 pixel border, widened to 3 pixels in the tone color on the accent edge.
        using (System.Drawing.Drawing2D.GraphicsPath clip = VisualPaint.RoundRect(card, 10))
        {
            System.Drawing.Drawing2D.GraphicsState state = g.Save();
            g.SetClip(clip, System.Drawing.Drawing2D.CombineMode.Intersect);
            VisualPaint.FillRound(g, border, card, 0);
            RectangleF inner = new(1, 1, Width - 2, Height - 2);
            switch (AccentPosition)
            {
                case KpiAccentPosition.Top:
                    VisualPaint.FillRound(g, tone, new RectangleF(0, 0, Width, 3), 0);
                    inner = new RectangleF(1, 3, Width - 2, Height - 4);
                    break;
                case KpiAccentPosition.Left:
                    VisualPaint.FillRound(g, tone, rtl ? new RectangleF(Width - 3, 0, 3, Height) : new RectangleF(0, 0, 3, Height), 0);
                    inner = rtl ? new RectangleF(1, 1, Width - 4, Height - 2) : new RectangleF(3, 1, Width - 4, Height - 2);
                    break;
            }

            VisualPaint.FillRound(g, background, inner, 9);
            g.Restore(state);
        }

        int top = BodyPadding + (AccentPosition == KpiAccentPosition.Top ? 2 : 0);
        int left = BodyPadding + (AccentPosition == KpiAccentPosition.Left && !rtl ? 2 : 0);
        int right = Width - BodyPadding - (AccentPosition == KpiAccentPosition.Left && rtl ? 2 : 0);
        int width = Math.Max(0, right - left);
        int y = top;
        Color muted = ModernTheme.Get("KpiPanel.Muted", "#8390A8", "#8D99AE");
        Color text = ModernTheme.Get("KpiPanel.Text", "#14213A", "#E6EAF2");
        HorizontalAlignment align = rtl ? HorizontalAlignment.Right : HorizontalAlignment.Left;

        // Header: title and icon button.
        Image? icon = VisualPaint.ResolveImage(Icon);
        bool hasIcon = Icon.Length > 0;
        if (Title.Length > 0 || hasIcon)
        {
            int headerHeight = hasIcon ? IconSize : TitleFont.Height;
            _iconBounds = hasIcon ? new Rectangle(rtl ? left : right - IconSize, y, IconSize, IconSize) : Rectangle.Empty;
            Rectangle titleBounds = rtl ? Rectangle.FromLTRB(left + (hasIcon ? IconSize + 8 : 0), y, right, y + headerHeight)
                : Rectangle.FromLTRB(left, y, right - (hasIcon ? IconSize + 8 : 0), y + headerHeight);
            VisualPaint.Text(g, Title, TitleFont, titleBounds, muted, align, rtl);
            if (hasIcon)
            {
                Color iconBack = ModernTheme.Get("KpiPanel.IconBack", "#EEF0FF", "#2D2A5A");
                if (_iconHot)
                {
                    iconBack = VisualPaint.Mix(tone, iconBack, _iconPressed ? 0.25 : 0.12);
                }

                VisualPaint.FillRound(g, iconBack, _iconBounds, 7);
                if (icon is not null)
                {
                    VisualPaint.DrawImage(g, icon, Rectangle.Inflate(_iconBounds, -6, -6));
                }
                else
                {
                    // An unresolved theme icon: a small bar-chart glyph in the tone color.
                    using SolidBrush brush = new(tone);
                    int bx = _iconBounds.X + 9, by = _iconBounds.Bottom - 9;
                    g.FillRectangle(brush, bx, by - 6, 3, 6);
                    g.FillRectangle(brush, bx + 5, by - 11, 3, 11);
                    g.FillRectangle(brush, bx + 10, by - 8, 3, 8);
                }
            }

            y += headerHeight + 6;
        }
        else
        {
            _iconBounds = Rectangle.Empty;
        }

        // Metric: value and trend.
        Size valueSize = VisualPaint.Measure(Value, ValueFont);
        string? trend = TrendText;
        Size trendSize = VisualPaint.Measure(trend, CaptionFont);
        int metricHeight = Math.Max(valueSize.Height, trendSize.Height);
        int valueWidth = Math.Min(valueSize.Width + 2, width - (trend is null ? 0 : trendSize.Width + 8));
        Rectangle valueBounds = rtl ? new Rectangle(right - valueWidth, y, valueWidth, metricHeight) : new Rectangle(left, y, valueWidth, metricHeight);
        VisualPaint.Text(g, Value, ValueFont, valueBounds, text, align, rtl);
        if (trend is not null)
        {
            Color trendColor = Trend > 0 ? ModernTheme.Get("KpiPanel.Success", "#00AE60", "#22C77F")
                : Trend < 0 ? ModernTheme.Get("KpiPanel.Danger", "#EF3340", "#F25C6A")
                : ModernTheme.Get("KpiPanel.Neutral", "#94A3B8", "#8A96AB");
            Rectangle trendBounds = rtl ? new Rectangle(valueBounds.Left - 8 - trendSize.Width - 2, y, trendSize.Width + 2, metricHeight)
                : new Rectangle(valueBounds.Right + 8, y, trendSize.Width + 2, metricHeight);
            VisualPaint.Text(g, trend, CaptionFont, trendBounds, trendColor, align, rtl);
        }

        y += metricHeight + 6;
        if (Caption.Length > 0)
        {
            Size captionSize = VisualPaint.MeasureWrapped(Caption, CaptionFont, width);
            TextRenderer.DrawText(g, Caption, CaptionFont, new Rectangle(left, y, width, captionSize.Height), muted,
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | (rtl ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : 0));
            y += captionSize.Height + 6;
        }

        int bottom = Height - BodyPadding;
        switch (Visual)
        {
            case KpiVisual.Sparkline:
                {
                    int height = Math.Min(40, Math.Max(0, bottom - y));
                    SparklineChartType type = SparklineChartType.Area;
                    bool smooth = false;
                    Color color = tone;
                    if (ChartSeries is { } series)
                    {
                        type = series.ChartType == ChartType.Area ? SparklineChartType.Area
                            : series.ChartType is ChartType.Bar or ChartType.Column ? SparklineChartType.Bar : SparklineChartType.Line;
                        smooth = series.Smooth;
                        if (!series.Color.IsEmpty) color = series.Color;
                    }

                    Sparkline.PaintSparkline(g, new RectangleF(left, y, width, height), VisualSamples, type, color, 2, true, null, null, null, smooth, rtl);
                    break;
                }

            case KpiVisual.ProgressBar:
                {
                    Rectangle track = new(left, y, width, 6);
                    VisualPaint.FillRound(g, ModernTheme.Get("KpiPanel.Track", "#E9EDF5", "#343A46"), track, 3);
                    double fraction = Maximum > 0 && ProgressValue > 0 ? Math.Min(1, ProgressValue / Maximum) : 0;
                    int fill = (int)Math.Round(width * fraction);
                    if (fill > 0)
                    {
                        VisualPaint.FillRound(g, tone, rtl ? new Rectangle(right - fill, y, fill, 6) : new Rectangle(left, y, fill, 6), 3);
                    }

                    break;
                }

            case KpiVisual.Gauge:
                {
                    int height = Math.Min(72, Math.Max(0, bottom - y));
                    RadialGauge.PaintGauge(g, new RectangleF(left, y, width, height), RadialGauge.FractionOf(ProgressValue, 0, Maximum), 180, 180, 8,
                        RadialGauge.ToneColor((MeterTone)Enum.Parse(typeof(MeterTone), Tone.ToString())), true, null, null);
                    break;
                }
        }
    }

    private void Activate()
    {
        if (Enabled && Clickable && !IsDisposed)
        {
            OnClick(EventArgs.Empty);
        }
    }

    private void ActivateIcon()
    {
        if (Enabled && Icon.Length != 0 && !IsDisposed)
        {
            OnIconClick(EventArgs.Empty);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        bool hot = _iconBounds.Contains(e.Location);
        if (hot != _iconHot)
        {
            _iconHot = hot;
            Cursor = hot || Clickable ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _iconHot = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !Enabled)
        {
            return;
        }

        _iconPressed = _iconBounds.Contains(e.Location);
        _pressed = !_iconPressed;
        if (_pressed && Clickable && CanFocus)
        {
            Focus();
        }

        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        bool pressed = _pressed, iconPressed = _iconPressed;
        _pressed = _iconPressed = false;
        Invalidate();
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        if (iconPressed && _iconBounds.Contains(e.Location))
        {
            ActivateIcon();
        }
        else if (pressed && ClientRectangle.Contains(e.Location) && Clickable)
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
        if (!e.Handled && e.Modifiers == Keys.None && e.KeyCode is Keys.Enter or Keys.Space && Clickable)
        {
            e.Handled = true;
            Activate();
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

    /// <summary>Activates the icon as a click would, for tests.</summary>
    internal void PerformIconClick() => ActivateIcon();
}
