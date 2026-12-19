// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Drawing2D;
using System.Drawing;

namespace System.Windows.Forms;

// Painting of MeterBar (wisej.web.MeterBar.js, MeterBar.mixin.theme): a header with the label (left) and the value
// text (right, 70% opacity), 4 pixels above a rounded track. Segments stack within Value in collection order and the
// remainder uses CurrentTone; everything is clipped to Maximum. Hovering a segment shows its label as a tooltip.
public partial class MeterBar
{
    private const int LabelGap = 4;

    private VisualAnimation _animation = null!;
    private double _animationFrom;
    private VisualToolTip? _toolTip;

    private void InitializeNT()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        _animation = new VisualAnimation(this, 180);
    }

    internal static Color ToneColor(MeterTone tone) => tone switch
    {
        MeterTone.Neutral => ModernTheme.Get("MeterBar.Neutral", "#94A3B8", "#8A96AB"),
        MeterTone.Success => ModernTheme.Get("MeterBar.Success", "#16C784", "#22C77F"),
        MeterTone.Warning => ModernTheme.Get("MeterBar.Warning", "#F59A23", "#F5A83F"),
        MeterTone.Danger => ModernTheme.Get("MeterBar.Danger", "#EF3340", "#F25C6A"),
        _ => ModernTheme.Get("MeterBar.Primary", "#4F46E5", "#7C75FF"),
    };

    private void AnimateValue(double old)
    {
        if (Animated)
        {
            _animationFrom = _animation.IsRunning ? DisplayedValue : old;
            _animation.Start();
        }
        else
        {
            Invalidate();
        }
    }

    private double DisplayedValue => _animation.IsRunning ? _animation.Interpolate(_animationFrom, Value) : Value;

    /// <summary>The bounds of the track in client coordinates.</summary>
    internal Rectangle TrackBounds
    {
        get
        {
            int header = HeaderHeight;
            return new Rectangle(0, header > 0 ? header + LabelGap : 0, Width, BarHeight);
        }
    }

    private int HeaderHeight => Label.Length > 0 || ValueText.Length > 0 ? Font.Height : 0;

    /// <summary>The visible portions of the track: segments in order, then the remainder (label null).</summary>
    internal IEnumerable<(RectangleF Bounds, MeterTone Tone, string? Label)> Portions(double value)
    {
        Rectangle track = TrackBounds;
        double maximum = Maximum, remaining = Math.Min(Math.Max(0, value), maximum), offset = 0;
        bool rtl = RightToLeft == RightToLeft.Yes;
        RectangleF Portion(double from, double width)
        {
            float x = (float)(from / maximum * track.Width), w = (float)(width / maximum * track.Width);
            return new RectangleF(rtl ? track.Right - x - w : track.Left + x, track.Top, w, track.Height);
        }

        foreach (MeterSegment segment in Segments)
        {
            double amount = Math.Min(Math.Max(0, segment.Value), remaining);
            yield return (Portion(offset, amount), segment.Tone, segment.Label);
            offset += amount;
            remaining -= amount;
        }

        yield return (Portion(offset, remaining), CurrentTone, null);
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        int header = HeaderHeight;
        return new Size(Math.Max(proposedSize.Width, 100), (header > 0 ? header + LabelGap : 0) + BarHeight);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        VisualPaint.WithOpacity(e.Graphics, ClientSize, Enabled ? 1 : 0.5, PaintMeter);
    }

    private void PaintMeter(Graphics g)
    {
        VisualPaint.Smooth(g);
        bool rtl = RightToLeft == RightToLeft.Yes;
        int header = HeaderHeight;
        if (header > 0)
        {
            Color text = ModernTheme.System(KnownColor.WindowText);
            Size valueSize = VisualPaint.Measure(ValueText, Font);
            int valueWidth = Math.Min(Width, valueSize.Width + 2);
            Rectangle valueBounds = rtl ? new Rectangle(0, 0, valueWidth, header) : new Rectangle(Width - valueWidth, 0, valueWidth, header);
            Rectangle labelBounds = rtl ? Rectangle.FromLTRB(valueWidth + 8, 0, Width, header) : Rectangle.FromLTRB(0, 0, Math.Max(0, Width - valueWidth - 8), header);
            VisualPaint.Text(g, Label, Font, labelBounds, text, rtl ? HorizontalAlignment.Right : HorizontalAlignment.Left, rtl);
            VisualPaint.Text(g, ValueText, Font, valueBounds, VisualPaint.Alpha(text, 0.7), rtl ? HorizontalAlignment.Left : HorizontalAlignment.Right, rtl);
        }

        Rectangle track = TrackBounds;
        float radius = Math.Min(3, track.Height / 2f);
        VisualPaint.FillRound(g, ModernTheme.Get("MeterBar.Track", "#E4E7EF", "#343A46"), track, radius);
        using GraphicsPath clip = VisualPaint.RoundRect(track, radius);
        GraphicsState state = g.Save();
        g.SetClip(clip, CombineMode.Intersect);
        foreach ((RectangleF bounds, MeterTone tone, _) in Portions(DisplayedValue))
        {
            if (bounds.Width > 0)
            {
                using SolidBrush brush = new(ToneColor(tone));
                g.FillRectangle(brush, bounds);
            }
        }

        g.Restore(state);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        string? tip = null;
        if (TrackBounds.Contains(e.Location))
        {
            foreach ((RectangleF bounds, _, string? label) in Portions(Value))
            {
                if (label is not null && bounds.Width > 0 && e.X >= bounds.Left && e.X < bounds.Right)
                {
                    tip = label;
                    break;
                }
            }
        }

        _toolTip ??= new VisualToolTip(this);
        _toolTip.Update(tip, e.Location);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _toolTip?.Hide();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        _toolTip?.Hide();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        Invalidate();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        _toolTip?.Dispose();
        _toolTip = null;
        base.OnHandleDestroyed(e);
    }
}
