// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>The parts of the transport bar of <see cref="MediaPlayerView"/>.</summary>
internal enum MediaTransportPart
{
    PlayPause,
    Mute,
    Speed,
    Loop,
    FullScreen,
    Captions,
    PictureInPicture,
}

/// <summary>
///  The transport bar of <see cref="MediaPlayerView"/>: a row of child controls (buttons and sliders, so that the focus,
///  the keyboard and the accessibility tree work as for any control) over the bottom of the video. It paints its
///  translucent background and the elapsed and remaining times; the layout is mirrored in right to left.
/// </summary>
internal sealed class MediaTransportBar : Control
{
    /// <summary>The playback speeds of the speed menu.</summary>
    internal static readonly double[] Speeds = [0.25, 0.5, 0.75, 1, 1.25, 1.5, 1.75, 2];

    private readonly MediaPlayerView _view;
    private Rectangle _elapsedBounds;
    private Rectangle _remainingBounds;
    private ContextMenuStrip? _speedMenu;
    private ContextMenuStrip? _captionsMenu;

    internal MediaTransportBar(MediaPlayerView view)
    {
        _view = view;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        BackColor = Color.Transparent;
        TabStop = false;
        PlayButton = new MediaTransportButton(this, MediaTransportPart.PlayPause) { TabIndex = 0 };
        SeekSlider = new MediaSlider(this, volume: false) { TabIndex = 1 };
        MuteButton = new MediaTransportButton(this, MediaTransportPart.Mute) { TabIndex = 2 };
        VolumeSlider = new MediaSlider(this, volume: true) { TabIndex = 3 };
        CaptionsButton = new MediaTransportButton(this, MediaTransportPart.Captions) { TabIndex = 4 };
        SpeedButton = new MediaTransportButton(this, MediaTransportPart.Speed) { TabIndex = 5 };
        LoopButton = new MediaTransportButton(this, MediaTransportPart.Loop) { TabIndex = 6 };
        PictureInPictureButton = new MediaTransportButton(this, MediaTransportPart.PictureInPicture) { TabIndex = 7 };
        FullScreenButton = new MediaTransportButton(this, MediaTransportPart.FullScreen) { TabIndex = 8 };
        Controls.AddRange([PlayButton, SeekSlider, MuteButton, VolumeSlider, CaptionsButton, SpeedButton, LoopButton, PictureInPictureButton, FullScreenButton]);
    }

    internal MediaPlayerView View => _view;

    internal MediaPlayer Player => _view.Player;

    internal MediaTransportButton PlayButton { get; }

    internal MediaSlider SeekSlider { get; }

    internal MediaTransportButton MuteButton { get; }

    internal MediaSlider VolumeSlider { get; }

    internal MediaTransportButton SpeedButton { get; }

    internal MediaTransportButton LoopButton { get; }

    internal MediaTransportButton FullScreenButton { get; }

    internal MediaTransportButton CaptionsButton { get; }

    internal MediaTransportButton PictureInPictureButton { get; }

    /// <summary>The speed menu while it is open (tests).</summary>
    internal ContextMenuStrip? SpeedMenu => _speedMenu;

    /// <summary>The captions menu while it is open (tests).</summary>
    internal ContextMenuStrip? CaptionsMenu => _captionsMenu;

    /// <summary>Whether the captions button is shown: the media has captions, or several audio tracks.</summary>
    internal bool HasCaptionsButton => CaptionTrackCount > 0 || Player.AudioTracks.Count > 1;

    /// <summary>The number of caption tracks the menu lists (subtitles and captions).</summary>
    internal int CaptionTrackCount
    {
        get
        {
            int count = 0;
            foreach (MediaCaptionTrack track in Player.CaptionTracks)
            {
                if (MediaPlayer.IsVisibleKind(track))
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// <summary>Whether the captions button toggles (one caption track, one audio track) rather than opening a menu.</summary>
    internal bool CaptionsButtonToggles => CaptionTrackCount == 1 && Player.AudioTracks.Count <= 1;

    internal int PreferredBarHeight => LogicalToDeviceUnits(40);

    /// <summary>The focused part, or <see langword="null"/>.</summary>
    internal Control? FocusedPart
    {
        get
        {
            foreach (Control child in Controls)
            {
                if (child.Focused)
                {
                    return child;
                }
            }

            return null;
        }
    }

    /// <summary>Whether a slider is being dragged.</summary>
    internal bool IsDragging => SeekSlider.Dragging || VolumeSlider.Dragging;

    /// <summary>Whether the bar is drawn on the video (translucent) or as the audio layout's bar.</summary>
    internal bool OnVideo => !_view.IsAudioLayout;

    /// <summary>The color of the glyphs and texts.</summary>
    internal Color GlyphColor => OnVideo ? Color.White : MediaPlayerView.AudioForeColor;

    internal Rectangle ElapsedBounds => _elapsedBounds;

    internal Rectangle RemainingBounds => _remainingBounds;

    internal void OnPlayerChanged()
    {
        SeekSlider.Enabled = Player.CanSeek;
        PerformLayout();
        Invalidate(true);
        foreach (Control child in Controls)
        {
            child.AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
            child.AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
        }
    }

    /// <summary>
    ///  After a click or a drag on a part, the focus goes back to the view: a part with the focus keeps the bar shown
    ///  (for keyboard users, who reach it with Tab), which must not happen after a click while the video plays.
    /// </summary>
    internal void ReturnFocusAfterPointer(Control part)
    {
        if (part.Focused && _view.CanFocus)
        {
            _view.Focus();
            _view.UpdateControlsVisibility();
        }
    }

    internal void OnPositionChanged()
    {
        Invalidate(_elapsedBounds);
        Invalidate(_remainingBounds);
        SeekSlider.Invalidate();
        SeekSlider.AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
    }

    internal void Activate(MediaTransportPart part)
    {
        MediaPlayer player = Player;
        switch (part)
        {
            case MediaTransportPart.PlayPause:
                player.TogglePlayPause();
                break;
            case MediaTransportPart.Mute:
                player.IsMuted = !player.IsMuted;
                break;
            case MediaTransportPart.Loop:
                player.Loop = !player.Loop;
                break;
            case MediaTransportPart.FullScreen:
                _view.ToggleFullScreen();
                break;
            case MediaTransportPart.PictureInPicture:
                if (_view.NTPictureInPictureOwner is not null)
                {
                    _view.ReturnFromPictureInPicture();
                    return;
                }

                _view.TogglePictureInPicture();
                break;
            case MediaTransportPart.Speed:
                ShowSpeedMenu();
                break;
            case MediaTransportPart.Captions:
                if (CaptionsButtonToggles)
                {
                    player.ToggleCaptions();
                }
                else
                {
                    ShowCaptionsMenu();
                }

                break;
        }

        _view.NotifyActivity(pointer: false);
        Invalidate(true);
    }

    private void ShowSpeedMenu()
    {
        _speedMenu?.Dispose();
        _speedMenu = new ContextMenuStrip { RightToLeft = RightToLeft };
        foreach (double speed in Speeds)
        {
            double value = speed;
            ToolStripMenuItem item = new(SpeedText(speed, menu: true)) { Checked = Math.Abs(Player.SpeedRatio - speed) < 1e-9, Tag = speed };
            item.Click += (s, e) => Player.SpeedRatio = value;
            _speedMenu.Items.Add(item);
        }

        _speedMenu.Closed += (s, e) => _view.NotifyActivity(pointer: false);
        _speedMenu.Show(SpeedButton, new Point(0, 0), RightToLeft == RightToLeft.Yes ? ToolStripDropDownDirection.AboveLeft : ToolStripDropDownDirection.AboveRight);
    }

    private void ShowCaptionsMenu()
    {
        _captionsMenu?.Dispose();
        _captionsMenu = new ContextMenuStrip { RightToLeft = RightToLeft };
        if (CaptionTrackCount > 0)
        {
            ToolStripMenuItem off = new(SR.NTMediaPlayer_CaptionsOff) { Checked = Player.SelectedCaptionTrack is null };
            off.Click += (s, e) => Player.SelectedCaptionTrack = null;
            _captionsMenu.Items.Add(off);
            foreach (MediaCaptionTrack track in Player.CaptionTracks)
            {
                if (!MediaPlayer.IsVisibleKind(track))
                {
                    continue;
                }

                MediaCaptionTrack value = track;
                ToolStripMenuItem item = new(track.DisplayName) { Checked = track.IsSelected, Tag = track };
                item.Click += (s, e) => value.IsSelected = true;
                _captionsMenu.Items.Add(item);
            }
        }

        if (Player.AudioTracks.Count > 1)
        {
            if (_captionsMenu.Items.Count > 0)
            {
                _captionsMenu.Items.Add(new ToolStripSeparator());
            }

            _captionsMenu.Items.Add(new ToolStripMenuItem(SR.NTMediaPlayer_Audio) { Enabled = false });
            foreach (MediaTrack track in Player.AudioTracks)
            {
                MediaTrack value = track;
                ToolStripMenuItem item = new(track.DisplayName) { Checked = track.IsSelected, Tag = track };
                item.Click += (s, e) => value.IsSelected = true;
                _captionsMenu.Items.Add(item);
            }
        }

        _captionsMenu.Closed += (s, e) => _view.NotifyActivity(pointer: false);
        _captionsMenu.Show(CaptionsButton, new Point(0, 0), RightToLeft == RightToLeft.Yes ? ToolStripDropDownDirection.AboveLeft : ToolStripDropDownDirection.AboveRight);
    }

    /// <summary>The text of a speed: "1.5×", or "Normal" in the menu for 1.</summary>
    internal static string SpeedText(double speed, bool menu)
        => menu && Math.Abs(speed - 1) < 1e-9 ? SR.NTMediaPlayer_SpeedNormal : speed.ToString("0.##", CultureInfo.CurrentCulture) + "×";

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        int width = ClientSize.Width, height = ClientSize.Height;
        int pad = LogicalToDeviceUnits(4), gap = LogicalToDeviceUnits(2);
        int button = Math.Min(LogicalToDeviceUnits(32), Math.Max(0, height - 4));
        int y = (height - button) / 2;
        string sample = FormatTime(Player.Duration, Player.Duration);
        int label = TextRenderer.MeasureText("-" + sample, Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + LogicalToDeviceUnits(8);
        int volume = LogicalToDeviceUnits(64), speed = LogicalToDeviceUnits(40), minSeek = LogicalToDeviceUnits(60);

        // Drop parts from the right when the bar is narrow: the volume slider, the speed, the loop, the captions, the
        // times, full screen.
        bool inPictureInPicture = _view.NTPictureInPictureOwner is not null;
        bool showVolume = true, showSpeed = true, showLoop = true, showTimes = true, showFull = !inPictureInPicture, showCaptions = HasCaptionsButton;
        bool showPip = _view.HasPictureInPictureButton;
        int Needed() => pad + button + (showTimes ? label * 2 : 0) + minSeek + button + (showVolume ? volume : 0) + (showSpeed ? speed : 0)
            + (showLoop ? button : 0) + (showCaptions ? button : 0) + (showPip ? button : 0) + (showFull ? button : 0) + (gap * 10) + pad;
        if (Needed() > width) showVolume = false;
        if (Needed() > width) showSpeed = false;
        if (Needed() > width) showLoop = false;
        if (Needed() > width && !inPictureInPicture) showPip = false;
        if (Needed() > width) showCaptions = false;
        if (Needed() > width) showTimes = false;
        if (Needed() > width) showFull = false;

        bool rtl = RightToLeft == RightToLeft.Yes;
        Rectangle Place(int x, int w, int top, int h) => rtl ? new Rectangle(width - x - w, top, w, h) : new Rectangle(x, top, w, h);

        int left = pad;
        PlayButton.Bounds = Place(left, button, y, button);
        left += button + gap;
        int right = width - pad;

        void FromRight(Control control, bool show, int w)
        {
            control.Visible = show;
            if (show)
            {
                right -= w;
                control.Bounds = Place(right, w, y, button);
                right -= gap;
            }
        }

        FromRight(FullScreenButton, showFull, button);
        FromRight(PictureInPictureButton, showPip, button);
        FromRight(LoopButton, showLoop, button);
        FromRight(SpeedButton, showSpeed, speed);
        FromRight(CaptionsButton, showCaptions, button);
        FromRight(VolumeSlider, showVolume, volume);
        FromRight(MuteButton, true, button);
        if (showTimes)
        {
            _elapsedBounds = Place(left, label, 0, height);
            left += label;
            right -= label;
            _remainingBounds = Place(right, label, 0, height);
        }
        else
        {
            _elapsedBounds = _remainingBounds = Rectangle.Empty;
        }

        SeekSlider.Bounds = Place(left, Math.Max(0, right - left), y, button);
    }

    /// <summary>A time for the labels, with hours when the duration has some.</summary>
    internal static string FormatTime(TimeSpan time, TimeSpan duration)
        => duration.TotalHours >= 1 && time.TotalHours < 1
            ? string.Format(CultureInfo.CurrentCulture, "0:{0:00}:{1:00}", time.Minutes, Math.Max(0, time.Seconds))
            : MediaPlayerView.FormatTime(time);

    /// <summary>The elapsed time text.</summary>
    internal string ElapsedText => FormatTime(Player.Position, Player.Duration);

    /// <summary>The remaining time text ("-0:25").</summary>
    internal string RemainingText => "-" + FormatTime(Player.Duration - Player.Position, Player.Duration);

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        if (OnVideo)
        {
            // A dark band, more opaque towards the bottom, so that white glyphs read on any video.
            Rectangle top = new(0, 0, Width, Height / 2);
            Rectangle bottom = new(0, Height / 2, Width, Height - (Height / 2));
            using SolidBrush light = new(Color.FromArgb(110, 0, 0, 0));
            using SolidBrush dark = new(Color.FromArgb(160, 0, 0, 0));
            g.FillRectangle(light, top);
            g.FillRectangle(dark, bottom);
        }
        else
        {
            using SolidBrush back = new(MediaPlayerView.AudioBackColor);
            g.FillRectangle(back, ClientRectangle);
            using Pen line = new(VisualPaint.Alpha(MediaPlayerView.AudioForeColor, 0.15));
            g.DrawLine(line, 0, 0, Width, 0);
        }

        if (!_elapsedBounds.IsEmpty && Player.IsOpen)
        {
            Color color = GlyphColor;
            TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            TextRenderer.DrawText(g, ElapsedText, Font, _elapsedBounds, color, flags);
            TextRenderer.DrawText(g, RemainingText, Font, _remainingBounds, color, flags);
        }

        base.OnPaint(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        _view.NotifyActivity(pointer: true);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _view.PointerMaybeLeft();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        _view.UpdateControlsVisibility();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _speedMenu?.Dispose();
            _speedMenu = null;
            _captionsMenu?.Dispose();
            _captionsMenu = null;
        }

        base.Dispose(disposing);
    }
}

/// <summary>A button of the transport bar (play/pause, mute, speed, loop, full screen), drawn as a glyph.</summary>
internal sealed class MediaTransportButton : Control
{
    private readonly MediaTransportBar _bar;
    private bool _hot;
    private bool _pressed;

    internal MediaTransportButton(MediaTransportBar bar, MediaTransportPart part)
    {
        _bar = bar;
        Part = part;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable | ControlStyles.StandardClick, true);
        SetStyle(ControlStyles.StandardDoubleClick, false);
        BackColor = Color.Transparent;
        TabStop = true;
    }

    internal MediaTransportPart Part { get; }

    private MediaPlayer Player => _bar.Player;

    /// <summary>Whether the toggle of this button is on (muted, looping, in full screen).</summary>
    internal bool IsChecked => Part switch
    {
        MediaTransportPart.Mute => Player.IsMuted,
        MediaTransportPart.Loop => Player.Loop,
        MediaTransportPart.FullScreen => _bar.View.FullScreen,
        MediaTransportPart.Captions => Player.SelectedCaptionTrack is not null,
        MediaTransportPart.PictureInPicture => _bar.View.PictureInPicture || _bar.View.NTPictureInPictureOwner is not null,
        _ => false,
    };

    /// <summary>The accessible name and tooltip text (what the button does now).</summary>
    internal string Label => Part switch
    {
        MediaTransportPart.PlayPause => Player.IsPlaying ? SR.NTMediaPlayer_Pause : SR.NTMediaPlayer_Play,
        MediaTransportPart.Mute => Player.IsMuted ? SR.NTMediaPlayer_Unmute : SR.NTMediaPlayer_Mute,
        MediaTransportPart.Speed => SR.NTMediaPlayer_Speed,
        MediaTransportPart.Loop => SR.NTMediaPlayer_Loop,
        MediaTransportPart.Captions => SR.NTMediaPlayer_Captions,
        MediaTransportPart.PictureInPicture => _bar.View.PictureInPicture || _bar.View.NTPictureInPictureOwner is not null
            ? SR.NTMediaPlayer_ExitPictureInPicture
            : SR.NTMediaPlayer_PictureInPicture,
        _ => _bar.View.FullScreen ? SR.NTMediaPlayer_ExitFullScreen : SR.NTMediaPlayer_FullScreen,
    };

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        _bar.Activate(Part);
        AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
        AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Enter || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.Enter or Keys.Space && !e.Handled)
        {
            e.Handled = true;
            OnClick(EventArgs.Empty);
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
        _hot = _pressed = false;
        Invalidate();
        _bar.View.PointerMaybeLeft();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        _bar.View.NotifyActivity(pointer: true);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
        {
            _pressed = true;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _pressed = false;
        Invalidate();
        _bar.ReturnFocusAfterPointer(this);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        _bar.View.NotifyActivity(pointer: false);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
        _bar.View.UpdateControlsVisibility();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        VisualPaint.Smooth(g);
        Color color = _bar.GlyphColor;
        RectangleF bounds = new(0, 0, Width, Height);
        if (_pressed || _hot || IsChecked && Part is MediaTransportPart.Loop)
        {
            using SolidBrush back = new(VisualPaint.Alpha(color, _pressed ? 0.28 : _hot ? 0.16 : 0.12));
            g.FillEllipse(back, RectangleF.Inflate(bounds, -1, -1));
        }

        if (Focused && ShowFocusCues)
        {
            using Pen ring = new(MediaPlayerView.AccentColor, 2);
            g.DrawEllipse(ring, RectangleF.Inflate(bounds, -1.5f, -1.5f));
        }

        if (!Enabled)
        {
            color = VisualPaint.Alpha(color, 0.4);
        }

        float s = Math.Min(Width, Height);
        float cx = Width / 2f, cy = Height / 2f;
        using SolidBrush brush = new(color);
        using Pen pen = new(color, Math.Max(1.5f, s * 0.07f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        bool rtl = RightToLeft == RightToLeft.Yes;
        switch (Part)
        {
            case MediaTransportPart.PlayPause when Player.IsPlaying:
                g.FillRectangle(brush, cx - (s * 0.2f), cy - (s * 0.22f), s * 0.13f, s * 0.44f);
                g.FillRectangle(brush, cx + (s * 0.07f), cy - (s * 0.22f), s * 0.13f, s * 0.44f);
                break;
            case MediaTransportPart.PlayPause:
                // The play triangle points right in both directions (as on media players in right-to-left languages).
                g.FillPolygon(brush, [new PointF(cx - (s * 0.16f), cy - (s * 0.24f)), new PointF(cx - (s * 0.16f), cy + (s * 0.24f)), new PointF(cx + (s * 0.24f), cy)]);
                break;
            case MediaTransportPart.Mute:
                PaintSpeaker(g, brush, pen, cx, cy, s, Player.IsMuted || Player.Volume <= 0, rtl);
                break;
            case MediaTransportPart.Speed:
                TextRenderer.DrawText(g, MediaTransportBar.SpeedText(Player.SpeedRatio, menu: false), Font, ClientRectangle, color,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                break;
            case MediaTransportPart.Loop:
                PaintLoop(g, brush, pen, cx, cy, s);
                break;
            case MediaTransportPart.FullScreen:
                PaintFullScreen(g, pen, cx, cy, s, _bar.View.FullScreen);
                break;
            case MediaTransportPart.Captions:
                PaintCaptions(g, pen, cx, cy, s, IsChecked);
                break;
            case MediaTransportPart.PictureInPicture:
                PaintPictureInPicture(g, brush, pen, cx, cy, s, IsChecked);
                break;
        }
    }

    private static void PaintPictureInPicture(Graphics g, Brush brush, Pen pen, float cx, float cy, float s, bool active)
    {
        // A screen with a small screen in its bottom-right corner (filled while in picture in picture... or the way back).
        float w = s * 0.5f, h = s * 0.36f;
        RectangleF outer = new(cx - (w / 2), cy - (h / 2), w, h);
        using (Pen thin = new(((SolidBrush)brush).Color, Math.Max(1.2f, pen.Width * 0.75f)))
        {
            g.DrawRectangle(thin, outer.X, outer.Y, outer.Width, outer.Height);
        }

        RectangleF inner = new(outer.X + (w * 0.5f), outer.Y + (h * 0.45f), w * 0.4f, h * 0.42f);
        if (active)
        {
            inner = new RectangleF(outer.X + (w * 0.1f), outer.Y + (h * 0.13f), w * 0.4f, h * 0.42f);
        }

        g.FillRectangle(brush, inner);
    }

    private static void PaintCaptions(Graphics g, Pen pen, float cx, float cy, float s, bool on)
    {
        // A rounded box with "CC" drawn as two open arcs; an accent bar below while captions show.
        float w = s * 0.5f, h = s * 0.36f;
        RectangleF box = new(cx - (w / 2), cy - (h / 2) - (s * 0.03f), w, h);
        using (GraphicsPath path = VisualPaint.RoundRect(box, s * 0.06f))
        {
            g.DrawPath(pen, path);
        }

        using Pen thin = new(pen.Color, Math.Max(1.2f, pen.Width * 0.75f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        float r = h * 0.24f;
        foreach (float x in new[] { cx - (w * 0.2f), cx + (w * 0.2f) })
        {
            g.DrawArc(thin, x - r, box.Y + (h / 2) - r, r * 2, r * 2, 45, 270);
        }

        if (on)
        {
            using SolidBrush accent = new(MediaPlayerView.AccentColor);
            g.FillRectangle(accent, cx - (w / 2), box.Bottom + (s * 0.07f), w, Math.Max(2f, s * 0.07f));
        }
    }

    private static void PaintSpeaker(Graphics g, Brush brush, Pen pen, float cx, float cy, float s, bool muted, bool rtl)
    {
        float m = rtl ? -1 : 1;
        float x0 = cx - (m * s * 0.24f);
        PointF[] body =
        [
            new(x0, cy - (s * 0.08f)),
            new(x0 + (m * s * 0.1f), cy - (s * 0.08f)),
            new(x0 + (m * s * 0.22f), cy - (s * 0.2f)),
            new(x0 + (m * s * 0.22f), cy + (s * 0.2f)),
            new(x0 + (m * s * 0.1f), cy + (s * 0.08f)),
            new(x0, cy + (s * 0.08f)),
        ];
        g.FillPolygon(brush, body);
        float x1 = x0 + (m * s * 0.32f);
        if (muted)
        {
            g.DrawLine(pen, x1, cy - (s * 0.1f), x1 + (m * s * 0.18f), cy + (s * 0.1f));
            g.DrawLine(pen, x1, cy + (s * 0.1f), x1 + (m * s * 0.18f), cy - (s * 0.1f));
        }
        else
        {
            float r = s * 0.14f;
            g.DrawArc(pen, x1 - r - (m * r * 0.4f), cy - r, r * 2, r * 2, rtl ? 135 : -45, 90);
            r = s * 0.24f;
            g.DrawArc(pen, x1 - r - (m * r * 0.55f), cy - r, r * 2, r * 2, rtl ? 135 : -45, 90);
        }
    }

    private static void PaintLoop(Graphics g, Brush brush, Pen pen, float cx, float cy, float s)
    {
        float w = s * 0.5f, h = s * 0.3f;
        RectangleF r = new(cx - (w / 2), cy - (h / 2), w, h);
        g.DrawArc(pen, r.X, r.Y, h, h, 90, 180);
        g.DrawArc(pen, r.Right - h, r.Y, h, h, 270, 180);
        g.DrawLine(pen, r.X + (h / 2), r.Y, r.Right - (h / 2) - (s * 0.06f), r.Y);
        g.DrawLine(pen, r.X + (h / 2) + (s * 0.06f), r.Bottom, r.Right - (h / 2), r.Bottom);
        float a = s * 0.09f;
        g.FillPolygon(brush, [new PointF(r.Right - (h / 2) - a, r.Y - a), new PointF(r.Right - (h / 2) + (a * 0.6f), r.Y), new PointF(r.Right - (h / 2) - a, r.Y + a)]);
        g.FillPolygon(brush, [new PointF(r.X + (h / 2) + a, r.Bottom - a), new PointF(r.X + (h / 2) - (a * 0.6f), r.Bottom), new PointF(r.X + (h / 2) + a, r.Bottom + a)]);
    }

    private static void PaintFullScreen(Graphics g, Pen pen, float cx, float cy, float s, bool exit)
    {
        float d = s * 0.22f, l = s * 0.1f;
        foreach ((float sx, float sy) in new[] { (-1f, -1f), (1f, -1f), (-1f, 1f), (1f, 1f) })
        {
            float x = cx + (sx * d), y = cy + (sy * d);
            if (exit)
            {
                // Corners pointing in: the corner point moves inward, the arms go out.
                float ix = x - (sx * l), iy = y - (sy * l);
                g.DrawLine(pen, ix, iy, x, iy);
                g.DrawLine(pen, ix, iy, ix, y);
            }
            else
            {
                g.DrawLine(pen, x, y, x - (sx * l), y);
                g.DrawLine(pen, x, y, x, y - (sy * l));
            }
        }
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new ButtonAccessibleObject(this);

    private sealed class ButtonAccessibleObject : ControlAccessibleObject
    {
        private readonly MediaTransportButton _button;

        internal ButtonAccessibleObject(MediaTransportButton owner) : base(owner) => _button = owner;

        private bool IsToggle => _button.Part is MediaTransportPart.Mute or MediaTransportPart.Loop
            || (_button.Part == MediaTransportPart.Captions && _button._bar.CaptionsButtonToggles);

        public override AccessibleRole Role => IsToggle
            ? AccessibleRole.CheckButton
            : _button.Part is MediaTransportPart.Speed or MediaTransportPart.Captions ? AccessibleRole.ButtonMenu : AccessibleRole.PushButton;

        public override string? Name => _button.Label;

        public override string? Description => _button.Part == MediaTransportPart.Speed ? MediaTransportBar.SpeedText(_button.Player.SpeedRatio, menu: true) : null;

        public override AccessibleStates State
        {
            get
            {
                AccessibleStates state = base.State;
                if (_button.IsChecked && IsToggle)
                {
                    state |= AccessibleStates.Checked;
                }

                return state;
            }
        }

        public override string DefaultAction => IsToggle ? "Toggle" : "Press";

        public override void DoDefaultAction() => _button.OnClick(EventArgs.Empty);
    }
}

/// <summary>The seek or the volume slider of the transport bar.</summary>
internal sealed class MediaSlider : Control
{
    private readonly MediaTransportBar _bar;
    private readonly bool _volume;
    private bool _hot;

    internal MediaSlider(MediaTransportBar bar, bool volume)
    {
        _bar = bar;
        _volume = volume;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
        BackColor = Color.Transparent;
        TabStop = true;
    }

    internal bool IsVolume => _volume;

    internal bool Dragging { get; private set; }

    private MediaPlayer Player => _bar.Player;

    internal override bool NTIsTouchDragged => true;

    /// <summary>The value, from 0 to 1: the played part, or the volume (0 when muted).</summary>
    internal double Fraction
    {
        get
        {
            if (_volume)
            {
                return Player.IsMuted ? 0 : Player.Volume;
            }

            double duration = Player.Duration.TotalSeconds;
            return duration > 0 ? Math.Clamp(Player.Position.TotalSeconds / duration, 0, 1) : 0;
        }
    }

    /// <summary>Sets the value from a fraction (seeks, or sets the volume).</summary>
    internal void SetFraction(double fraction)
    {
        fraction = Math.Clamp(fraction, 0, 1);
        if (_volume)
        {
            Player.Volume = fraction;
            Player.IsMuted = fraction <= 0;
        }
        else if (Player.CanSeek)
        {
            Player.Position = TimeSpan.FromSeconds(Player.Duration.TotalSeconds * fraction);
        }

        Invalidate();
        AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
    }

    private int ThumbRadius => LogicalToDeviceUnits(6);

    /// <summary>The track, in client coordinates.</summary>
    internal Rectangle TrackBounds
    {
        get
        {
            int r = ThumbRadius, h = LogicalToDeviceUnits(4);
            return new Rectangle(r, (Height - h) / 2, Math.Max(0, Width - (r * 2)), h);
        }
    }

    /// <summary>The fraction at a client x coordinate (mirrored in right to left).</summary>
    internal double FractionAt(int x)
    {
        Rectangle track = TrackBounds;
        if (track.Width <= 0)
        {
            return 0;
        }

        double fraction = (double)(x - track.X) / track.Width;
        return Math.Clamp(RightToLeft == RightToLeft.Yes ? 1 - fraction : fraction, 0, 1);
    }

    /// <summary>The client x coordinate of a fraction.</summary>
    internal int XOf(double fraction)
    {
        Rectangle track = TrackBounds;
        double f = RightToLeft == RightToLeft.Yes ? 1 - fraction : fraction;
        return track.X + (int)Math.Round(track.Width * f);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        VisualPaint.Smooth(g);
        Rectangle track = TrackBounds;
        Color glyph = _bar.GlyphColor;
        Color accent = Enabled ? MediaPlayerView.AccentColor : VisualPaint.Alpha(glyph, 0.4);
        VisualPaint.FillRound(g, VisualPaint.Alpha(glyph, 0.3), track, track.Height / 2f);
        if (!_volume && Player.DownloadProgress is > 0 and < 1)
        {
            Rectangle loaded = track;
            loaded.Width = (int)(track.Width * Player.DownloadProgress);
            if (RightToLeft == RightToLeft.Yes)
            {
                loaded.X = track.Right - loaded.Width;
            }

            VisualPaint.FillRound(g, VisualPaint.Alpha(glyph, 0.5), loaded, track.Height / 2f);
        }

        int x = XOf(Fraction);
        Rectangle played = RightToLeft == RightToLeft.Yes ? Rectangle.FromLTRB(x, track.Y, track.Right, track.Bottom) : Rectangle.FromLTRB(track.X, track.Y, x, track.Bottom);
        if (played.Width > 0)
        {
            VisualPaint.FillRound(g, accent, played, track.Height / 2f);
        }

        if (Enabled)
        {
            int r = ThumbRadius + (Dragging || _hot || Focused ? 1 : 0);
            using SolidBrush thumb = new(Focused && ShowFocusCues ? accent : glyph);
            g.FillEllipse(thumb, x - r, (Height / 2) - r, r * 2, r * 2);
            if (Focused && ShowFocusCues)
            {
                using Pen ring = new(glyph, 1.5f);
                g.DrawEllipse(ring, x - r, (Height / 2) - r, r * 2, r * 2);
            }
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !Enabled)
        {
            return;
        }

        if (CanFocus)
        {
            Focus();
        }

        Dragging = true;
        Capture = true;
        if (!_volume)
        {
            Player.ScrubbingEnabled = true;
        }

        SetFraction(FractionAt(e.X));
        _bar.View.NotifyActivity(pointer: true);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Dragging)
        {
            SetFraction(FractionAt(e.X));
        }

        _bar.View.NotifyActivity(pointer: true);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (Dragging)
        {
            SetFraction(FractionAt(e.X));
            Dragging = false;
            Capture = false;
            Invalidate();
            _bar.View.NotifyActivity(pointer: true);
            _bar.ReturnFocusAfterPointer(this);
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        Dragging = false;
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
        _bar.View.PointerMaybeLeft();
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        _bar.View.NotifyActivity(pointer: false);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
        _bar.View.UpdateControlsVisibility();
    }

    protected override bool IsInputKey(Keys keyData) => keyData switch
    {
        Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown => true,
        _ => base.IsInputKey(keyData),
    };

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || !Enabled)
        {
            return;
        }

        bool rtl = RightToLeft == RightToLeft.Yes;
        double small = _volume ? 0.05 : SmallStep, large = _volume ? 0.2 : 0.1;
        double fraction = Fraction;
        double? target = e.KeyCode switch
        {
            Keys.Right => fraction + (rtl ? -small : small),
            Keys.Left => fraction + (rtl ? small : -small),
            Keys.Up => fraction + small,
            Keys.Down => fraction - small,
            Keys.PageUp => fraction + large,
            Keys.PageDown => fraction - large,
            Keys.Home => 0,
            Keys.End => 1,
            _ => null,
        };
        if (target is { } value)
        {
            e.Handled = true;
            SetFraction(value);
            _bar.View.NotifyActivity(pointer: false);
        }
    }

    /// <summary>The seek step of the arrow keys: 5 seconds of the media.</summary>
    private double SmallStep => Player.Duration.TotalSeconds > 0 ? 5 / Player.Duration.TotalSeconds : 0.05;

    protected override AccessibleObject CreateAccessibilityInstance() => new SliderAccessibleObject(this);

    private sealed class SliderAccessibleObject : ControlAccessibleObject
    {
        private readonly MediaSlider _slider;

        internal SliderAccessibleObject(MediaSlider owner) : base(owner) => _slider = owner;

        public override AccessibleRole Role => AccessibleRole.Slider;

        public override string? Name => _slider._volume ? SR.NTMediaPlayer_Volume : SR.NTMediaPlayer_Seek;

        public override string? Value
        {
            get
            {
                MediaPlayer player = _slider.Player;
                return _slider._volume
                    ? (_slider.Fraction * 100).ToString("0", CultureInfo.CurrentCulture) + " %"
                    : string.Format(CultureInfo.CurrentCulture, SR.NTMediaPlayer_TimeValue, MediaPlayerView.FormatTime(player.Position), MediaPlayerView.FormatTime(player.Duration));
            }

            set
            {
                if (double.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out double number))
                {
                    SetRange(number);
                }
            }
        }

        internal override PlatformAccessibleRange? NTRange
        {
            get
            {
                MediaPlayer player = _slider.Player;
                return _slider._volume
                    ? new PlatformAccessibleRange(0, 100, Math.Round(_slider.Fraction * 100), 5, 20)
                    : new PlatformAccessibleRange(0, Math.Max(0, Math.Round(player.Duration.TotalSeconds, 3)), Math.Round(player.Position.TotalSeconds, 3), 5, 10);
            }
        }

        internal override bool NTPerform(PlatformAccessibleAction action, string? text, double value)
        {
            if (action == PlatformAccessibleAction.SetRangeValue)
            {
                SetRange(value);
                return true;
            }

            return base.NTPerform(action, text, value);
        }

        private void SetRange(double value)
        {
            double duration = _slider.Player.Duration.TotalSeconds;
            _slider.SetFraction(_slider._volume ? value / 100 : duration > 0 ? value / duration : 0);
        }
    }
}
