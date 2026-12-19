// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Drawing2D;
using System.Drawing;

namespace System.Windows.Forms;

// Painting of RadialGauge (wisej.web.RadialGauge.js, RadialGauge.mixin.theme): the sweep and the centered text are
// fitted to the client area (including the round stroke caps); the filled stroke covers the clamped fraction, and in
// Arc mode a small marker shows the end point. Value changes animate (0.3 s) when Animated.
public partial class RadialGauge
{
    private VisualAnimation _animation = null!;
    private double _animationFrom;

    private void InitializeNT()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        _animation = new VisualAnimation(this, 300);
    }

    internal static Color ToneColor(MeterTone tone) => tone switch
    {
        MeterTone.Neutral => ModernTheme.Get("RadialGauge.Neutral", "#94A3B8", "#8A96AB"),
        MeterTone.Success => ModernTheme.Get("RadialGauge.Success", "#00B85A", "#22C77F"),
        MeterTone.Warning => ModernTheme.Get("RadialGauge.Warning", "#F59A23", "#F5A83F"),
        MeterTone.Danger => ModernTheme.Get("RadialGauge.Danger", "#FF2938", "#FF5A66"),
        _ => ModernTheme.Get("RadialGauge.Primary", "#4F46E5", "#7C75FF"),
    };

    internal static Color TrackColor => ModernTheme.Get("RadialGauge.Track", "#E4E7EF", "#343A46");

    private void AnimateValue(double old)
    {
        if (Animated)
        {
            _animationFrom = _animation.IsRunning ? DisplayedFraction : FractionOf(old, Minimum, Maximum);
            _animation.Start();
        }
        else
        {
            Invalidate();
        }
    }

    private double DisplayedFraction => _animation.IsRunning ? _animation.Interpolate(_animationFrom, Fraction) : Fraction;

    /// <summary>A clamped fraction without overflowing extreme finite ranges.</summary>
    internal static double FractionOf(double value, double minimum, double maximum)
    {
        double scale = Math.Max(Math.Abs(minimum), Math.Abs(maximum));
        if (scale == 0)
        {
            scale = 1;
        }

        double span = maximum / scale - minimum / scale;
        return span > 0 ? Math.Clamp((Math.Clamp(value, minimum, maximum) / scale - minimum / scale) / span, 0, 1) : 0;
    }

    /// <summary>The geometry fitting the sweep and the centered text into a rectangle.</summary>
    internal readonly record struct Geometry(float CX, float CY, float Radius, float Stroke, float Start, float Sweep)
    {
        public PointF Point(float angle)
        {
            double a = angle * Math.PI / 180;
            return new PointF(CX + (float)Math.Cos(a) * Radius, CY + (float)Math.Sin(a) * Radius);
        }
    }

    internal static Geometry Fit(RectangleF area, int startAngle, int sweepAngle, float thickness)
    {
        float start = ((startAngle % 360) + 360) % 360;
        float sweep = Math.Clamp(sweepAngle, 1, 360);
        static PointF Unit(double angle) => new((float)Math.Cos(angle * Math.PI / 180), (float)Math.Sin(angle * Math.PI / 180));
        List<PointF> points = [Unit(start), Unit(start + sweep), new PointF(-0.65f, -0.3f), new PointF(0.65f, 0.42f)];
        for (int angle = 0; angle < 360; angle += 90)
        {
            if (((angle - start) % 360 + 360) % 360 <= sweep)
            {
                points.Add(Unit(angle));
            }
        }

        float left = points.Min(p => p.X), right = points.Max(p => p.X), top = points.Min(p => p.Y), bottom = points.Max(p => p.Y);
        float stroke = Math.Min(thickness, Math.Min(area.Width, area.Height) / 4);
        float pad = stroke / 2 + 1;
        float radius = Math.Max(0, Math.Min((area.Width - pad * 2) / (right - left), (area.Height - pad * 2) / (bottom - top)));
        float cx = area.X + (area.Width - radius * (right + left)) / 2, cy = area.Y + (area.Height - radius * (bottom + top)) / 2;
        return new Geometry(cx, cy, radius, stroke, start, sweep);
    }

    /// <summary>Paints a gauge (track, fill, arc end marker, value and label) into <paramref name="area"/>.</summary>
    internal static void PaintGauge(Graphics g, RectangleF area, double fraction, int startAngle, int sweepAngle, float thickness,
        Color gauge, bool arcMarker, string? valueText, string? label)
    {
        if (area.Width <= 0 || area.Height <= 0)
        {
            return;
        }

        Geometry geo = Fit(area, startAngle, sweepAngle, thickness);
        if (geo.Radius <= 0)
        {
            return;
        }

        RectangleF circle = new(geo.CX - geo.Radius, geo.CY - geo.Radius, geo.Radius * 2, geo.Radius * 2);
        Color track = TrackColor;
        using (Pen pen = new(track, geo.Stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawArc(pen, circle, geo.Start, geo.Sweep);
        }

        if (fraction > 0)
        {
            using Pen pen = new(gauge, geo.Stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(pen, circle, geo.Start, (float)(geo.Sweep * fraction));
            if (arcMarker && fraction < 1)
            {
                PointF end = geo.Point((float)(geo.Start + geo.Sweep * fraction));
                float r = geo.Stroke * 0.35f;
                RectangleF dot = new(end.X - r, end.Y - r, r * 2, r * 2);
                VisualPaint.FillEllipse(g, track, dot);
                using Pen ring = new(gauge, geo.Stroke * 0.25f);
                g.DrawEllipse(ring, dot);
            }
        }

        bool hasLabel = !string.IsNullOrEmpty(label);
        float valueSize = Math.Min(24, geo.Radius * 0.52f), labelSize = Math.Min(10, geo.Radius * 0.23f);
        float available = Math.Max(0, (geo.Radius - geo.Stroke / 2) * 1.5f);
        if (valueText is not null && valueSize >= 4)
        {
            Font font = Fitted(VisualPaint.UIFont(valueSize), valueText, available);
            VisualPaint.TextAt(g, valueText, font, geo.CX, geo.CY + (hasLabel ? 0 : valueSize * 0.33f), ModernTheme.Get("RadialGauge.Value", "#14223B", "#E6EAF2"), StringAlignment.Center);
        }

        if (hasLabel && labelSize >= 4)
        {
            Font font = Fitted(VisualPaint.MonoFont(labelSize), label!, available);
            VisualPaint.TextAt(g, label, font, geo.CX, geo.CY + (valueText is not null ? labelSize * 1.65f : labelSize * 0.33f), ModernTheme.Get("RadialGauge.Label", "#8491AA", "#8D99AE"), StringAlignment.Center);
        }
    }

    private static Font Fitted(Font font, string text, float width)
    {
        // SVG squeezes long text with textLength; reduce the size instead.
        float size = VisualPaint.Pixels(font);
        int measured = VisualPaint.Measure(text, font).Width;
        return measured > width && measured > 0 && width > 0 ? VisualPaint.Resize(font, Math.Max(4, size * width / measured)) : font;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        VisualPaint.WithOpacity(e.Graphics, ClientSize, Enabled ? 1 : 0.5, g =>
        {
            VisualPaint.Smooth(g);
            PaintGauge(g, new RectangleF(Padding.Left, Padding.Top, ClientSize.Width - Padding.Horizontal, ClientSize.Height - Padding.Vertical),
                DisplayedFraction, StartAngle, SweepAngle, Thickness, ToneColor(CurrentTone), Shape == RadialGaugeShape.Arc,
                ShowValue ? ValueText : null, Label);
        });
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
    }
}
