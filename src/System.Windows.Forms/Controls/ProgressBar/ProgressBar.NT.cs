// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.VisualStyles;

namespace System.Windows.Forms;

// The native PROGRESS_CLASS control: painting through the theme (PROGRESS parts) and the marquee animation.
public partial class ProgressBar
{
    private const string ThemeClass = "PROGRESS";
    private const int PartBar = 1;
    private const int PartChunk = 3;
    private const int PartFill = 5;
    private const int StateNormal = 1;

    /// <summary>The marquee segment is this many chunks (and spaces) wide.</summary>
    private const int MarqueeChunks = 5;

    private NTTimer? _ntMarqueeTimer;
    private int _ntMarqueeOffset;
    private bool _ntMarqueeStarted;
    private Color _ntAutoBackColor = Color.Empty;

    /// <summary>The position of the marquee segment (pixels from the start of the content area).</summary>
    internal int NTMarqueeOffset => _ntMarqueeOffset;

    /// <summary>Whether the marquee animation runs.</summary>
    internal bool NTMarqueeRunning => _ntMarqueeTimer?.Enabled == true;

    /// <summary>
    ///  Windows disables the visual styles of the progress bar in dark mode so that the BackColor and ForeColor apply.
    ///  The managed renderer keeps the themed shapes and uses the colors the application set (the colors assigned by
    ///  <see cref="OnCreateControl"/> itself leave the theme colors).
    /// </summary>
    private void NTRememberDarkModeColors() => _ntAutoBackColor = BackColor;

    /// <summary>PBM_SETMARQUEE.</summary>
    private void NTSetMarquee(bool start, int interval)
    {
        if (start && _style == ProgressBarStyle.Marquee && !DesignMode && IsHandleCreated)
        {
            _ntMarqueeTimer ??= new NTTimer(NTOnMarqueeTick);
            _ntMarqueeTimer.Interval = Math.Max(1, interval);
            if (!_ntMarqueeTimer.Enabled)
            {
                if (!_ntMarqueeStarted)
                {
                    _ntMarqueeOffset = 0;
                }

                _ntMarqueeStarted = true;
                _ntMarqueeTimer.Start();
            }
        }
        else
        {
            // A stopped marquee keeps its segment where it is; a new handle or style starts over.
            _ntMarqueeTimer?.Stop();
            if (!IsHandleCreated || _style != ProgressBarStyle.Marquee)
            {
                _ntMarqueeStarted = false;
            }
        }

        Invalidate();
    }

    private void NTOnMarqueeTick()
    {
        if (IsDisposed || !IsHandleCreated || _style != ProgressBarStyle.Marquee)
        {
            _ntMarqueeTimer?.Stop();
            return;
        }

        Rectangle content = NTContentRectangle;
        (int chunk, int space) = NTChunkMetrics(content);
        int segment = MarqueeChunks * (chunk + space);
        _ntMarqueeOffset += chunk + space;
        if (_ntMarqueeOffset >= content.Width)
        {
            // Restart with the segment entering from the start edge.
            _ntMarqueeOffset = -segment + chunk + space;
        }

        Invalidate();
    }

    /// <summary>
    ///  The state of the fill (PBM_SETSTATE: 1 normal, 2 error, 3 paused), the PROGRESS fill part state. Used by the
    ///  task dialog's progress bar.
    /// </summary>
    internal int NTFillState
    {
        get => _ntFillState;
        set
        {
            if (_ntFillState != value)
            {
                _ntFillState = value;
                Invalidate();
            }
        }
    }

    private int _ntFillState = StateNormal;

    private Rectangle NTContentRectangle
        => NTVisualStyles.GetContentRectangle(ThemeClass, PartBar, StateNormal, ClientRectangle);

    /// <summary>
    ///  Always <see langword="false"/>: with RightToLeftLayout the control is mirrored by the painter (WS_EX_LAYOUTRTL,
    ///  see <see cref="Control.IsMirrored"/>), so it paints left to right.
    /// </summary>
    private static bool NTMirrored => false;

    /// <summary>The theme chunk thickness and space (PROGRESS/3 ProgressChunkSize, ProgressSpaceSize).</summary>
    private static (int Chunk, int Space) NTChunkMetrics(Rectangle content)
    {
        int chunk = NTVisualStyles.GetInteger(ThemeClass, PartChunk, StateNormal, IntegerProperty.ProgressChunkSize) ?? 0;
        int space = NTVisualStyles.GetInteger(ThemeClass, PartChunk, StateNormal, IntegerProperty.ProgressSpaceSize) ?? 0;
        if (chunk <= 0)
        {
            // The classic chunk: two thirds of the bar height.
            chunk = Math.Max(1, content.Height * 2 / 3);
            space = 2;
        }

        return (chunk, Math.Max(0, space));
    }

    internal override bool NTPaintNativeClient(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Rectangle bounds = ClientRectangle;
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return true;
        }

        bool dark = Application.IsDarkModeEnabled;
        bool customBack = dark && ShouldSerializeBackColor() && BackColor != _ntAutoBackColor;
        bool customFore = dark && ShouldSerializeForeColor();

        // The track.
        if (customBack)
        {
            g.FillRectangle(NTThemeBrushes.Brush(BackColor), bounds);
            Color border = NTVisualStyles.GetColor(ThemeClass, PartBar, StateNormal, ColorProperty.BorderColor) ?? SystemColors.ControlDark;
            g.DrawRectangle(NTThemeBrushes.Pen(border), bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);
        }
        else
        {
            NTVisualStyles.DrawBackground(g, ThemeClass, PartBar, StateNormal, bounds);
        }

        Rectangle content = NTContentRectangle;
        if (content.Width <= 0 || content.Height <= 0)
        {
            return true;
        }

        (int chunk, int space) = NTChunkMetrics(content);
        Drawing.Drawing2D.GraphicsState state = g.Save();
        g.IntersectClip(content);
        try
        {
            if (_style == ProgressBarStyle.Marquee)
            {
                if (!DesignMode && _ntMarqueeStarted)
                {
                    int segment = MarqueeChunks * (chunk + space);
                    int x = NTMirrored ? content.Right - _ntMarqueeOffset - segment : content.X + _ntMarqueeOffset;
                    NTPaintFill(g, new Rectangle(x, content.Y, segment, content.Height), chunk, space, blocks: false, customFore);
                }

                return true;
            }

            long range = (long)_maximum - _minimum;
            int width = range <= 0 ? 0 : (int)(((long)_value - _minimum) * content.Width / range);
            if (width <= 0)
            {
                return true;
            }

            Rectangle fill = NTMirrored
                ? new Rectangle(content.Right - width, content.Y, width, content.Height)
                : new Rectangle(content.X, content.Y, width, content.Height);
            NTPaintFill(g, fill, chunk, space, blocks: _style == ProgressBarStyle.Blocks, customFore);
        }
        finally
        {
            g.Restore(state);
        }

        return true;
    }

    /// <summary>
    ///  Paints the filled part: the PROGRESS fill part (Continuous, marquee) or chunks (Blocks; with a theme chunk
    ///  space of 0 the chunks join into a smooth bar, as on Windows 10/11).
    /// </summary>
    private void NTPaintFill(Graphics g, Rectangle fill, int chunk, int space, bool blocks, bool customFore)
    {
        if (!blocks || space == 0)
        {
            if (customFore)
            {
                g.FillRectangle(NTThemeBrushes.Brush(ForeColor), fill);
            }
            else
            {
                NTVisualStyles.DrawBackground(g, ThemeClass, blocks ? PartChunk : PartFill, blocks ? StateNormal : _ntFillState, fill);
            }

            return;
        }

        // Chunks from the start edge; the last one is clipped at the end of the filled part.
        g.IntersectClip(fill);
        bool mirrored = NTMirrored;
        Rectangle content = NTContentRectangle;
        for (int offset = 0; offset < fill.Width; offset += chunk + space)
        {
            int x = mirrored ? fill.Right - offset - chunk : fill.X + offset;
            Rectangle r = new(x, content.Y, chunk, content.Height);
            if (customFore)
            {
                g.FillRectangle(NTThemeBrushes.Brush(ForeColor), r);
            }
            else
            {
                NTVisualStyles.DrawBackground(g, ThemeClass, PartChunk, _ntFillState, r);
            }
        }
    }
}
