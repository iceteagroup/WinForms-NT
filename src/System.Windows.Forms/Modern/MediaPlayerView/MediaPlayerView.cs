// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace System.Windows.Forms;

/// <summary>
///  Shows the video of a <see cref="MediaPlayer"/> (docs/MEDIA.md): its own player, or another one set with
///  <see cref="Player"/>. The video is fitted with <see cref="Stretch"/> on the <see cref="Control.BackColor"/>
///  (letterboxing), a <see cref="PosterImage"/> is shown before playback, and a transport bar (play/pause, seek slider
///  with the elapsed and remaining time, mute and volume, speed, loop, full screen) sits on the video and hides itself
///  while the video plays. Audio-only media get an audio layout: the poster (or a music note) above the transport bar.
/// </summary>
/// <remarks>
///  <para>
///   Keyboard: Space or K plays and pauses, Left and Right seek by 5 seconds (J and L by 10), Up and Down change the
///   volume, M mutes, C shows or hides the captions, F toggles full screen, Escape leaves it, Home and End go to the
///   start and the end.
///  </para>
///  <para>
///   Mouse: a click on the video plays or pauses, a double click toggles full screen. Touch (no mouse): a tap shows or
///   hides the transport bar, a double tap on the left or right third seeks back or forward by 10 seconds.
///  </para>
/// </remarks>
[DefaultProperty(nameof(Source))]
[DefaultEvent(nameof(FullScreenChanged))]
[Description("Shows the video of a media player with a transport bar.")]
[Category("Modern")]
[ToolboxItem(true)]
public partial class MediaPlayerView : Control
{
    private static readonly object s_fullScreenChangedEvent = new();

    private readonly MediaPlayer _ownPlayer;
    private readonly MediaTransportBar _bar;
    private readonly NTTimer _hideTimer;
    private MediaPlayer _player;
    private MediaStretch _stretch = MediaStretch.Uniform;
    private Image? _poster;
    private bool _showControls = true;
    private bool _autoHide = true;
    private int _autoHideDelay = 3000;
    private long _lastActivity;
    private bool _pointerAway = true;
    private bool _hiddenByTap;
    private bool _played;
    private FullScreenState? _fullScreen;

    /// <summary>Initializes a new instance of the <see cref="MediaPlayerView"/> class with a player of its own.</summary>
    public MediaPlayerView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, true);
        BackColor = Color.Black;
        ForeColor = Color.White;
        TabStop = true;
        _ownPlayer = new MediaPlayer { SystemMediaControls = true };
        _player = _ownPlayer;
        Attach(_player);
        _bar = new MediaTransportBar(this);
        Controls.Add(_bar);
        _hideTimer = new NTTimer(UpdateControlsVisibility) { Interval = 200 };
        _lastActivity = NTClock();
    }

    /// <inheritdoc/>
    protected override Size DefaultSize => new(320, 180);

    // -------------------------------------------------------------------------------------------------------------
    // Properties
    // -------------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Gets or sets the player whose video is shown. By default the view has a player of its own; setting
    ///  <see langword="null"/> goes back to it.
    /// </summary>
    [Category("Behavior"), Description("The media player whose video is shown (the view's own by default).")]
    public MediaPlayer Player
    {
        get => _player;
        set
        {
            value ??= _ownPlayer;
            if (ReferenceEquals(value, _player))
            {
                return;
            }

            PictureInPicture = false;
            Detach(_player);
            if (ReferenceEquals(_player, _ownPlayer))
            {
                // The view's own player stops when another one takes its place.
                _ownPlayer.Pause();
            }

            _player = value;
            Attach(value);
            _played = value.IsPlaying;
            _bar.OnPlayerChanged();
            UpdateControlsVisibility();
            Invalidate();
        }
    }

    private bool ShouldSerializePlayer() => !ReferenceEquals(_player, _ownPlayer);

    private void ResetPlayer() => Player = null!;

    /// <summary>Gets or sets the media of <see cref="Player"/> (see <see cref="MediaPlayer.Source"/>).</summary>
    [Category("Behavior"), DefaultValue(null), Description("The file path or URI of the media.")]
    [Design.DesignerActionList]
    public string? Source
    {
        get => _player.Source;
        set => _player.Source = value;
    }

    /// <summary>Gets or sets whether the media plays as soon as it is open (see <see cref="MediaPlayer.AutoPlay"/>).</summary>
    [Category("Behavior"), DefaultValue(false), Description("Whether the media plays as soon as it is open.")]
    public bool AutoPlay
    {
        get => _player.AutoPlay;
        set => _player.AutoPlay = value;
    }

    /// <summary>Gets or sets whether playback restarts at the end (see <see cref="MediaPlayer.Loop"/>).</summary>
    [Category("Behavior"), DefaultValue(false), Description("Whether playback restarts from the beginning at the end.")]
    public bool Loop
    {
        get => _player.Loop;
        set => _player.Loop = value;
    }

    /// <summary>Gets or sets how the video fits the view. The default is <see cref="MediaStretch.Uniform"/>.</summary>
    [Category("Appearance"), DefaultValue(MediaStretch.Uniform), Description("How the video fits the view.")]
    public MediaStretch Stretch
    {
        get => _stretch;
        set
        {
            if (!Enum.IsDefined(value))
            {
                throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(MediaStretch));
            }

            if (_stretch != value)
            {
                _stretch = value;
                Invalidate();
            }
        }
    }

    /// <summary>Gets or sets the image shown before playback starts, after a stop, and for audio-only media.</summary>
    [Category("Appearance"), DefaultValue(null), Description("The image shown before playback and for audio-only media.")]
    public Image? PosterImage
    {
        get => _poster;
        set
        {
            _poster = value;
            Invalidate();
        }
    }

    /// <summary>Gets or sets whether the built-in transport bar is shown. The default is <see langword="true"/>.</summary>
    [Category("Appearance"), DefaultValue(true), Description("Whether the built-in transport bar is shown.")]
    public bool ShowControls
    {
        get => _showControls;
        set
        {
            _showControls = value;
            UpdateControlsVisibility();
        }
    }

    /// <summary>
    ///  Gets or sets whether the transport bar hides itself while video plays and the user does nothing for
    ///  <see cref="AutoHideDelay"/> milliseconds. The default is <see langword="true"/>.
    /// </summary>
    [Category("Behavior"), DefaultValue(true), Description("Whether the transport bar hides itself while video plays.")]
    public bool AutoHideControls
    {
        get => _autoHide;
        set
        {
            _autoHide = value;
            UpdateControlsVisibility();
        }
    }

    /// <summary>Gets or sets the delay before the transport bar hides itself, in milliseconds (default 3000).</summary>
    [Category("Behavior"), DefaultValue(3000), Description("The delay before the transport bar hides itself, in milliseconds.")]
    public int AutoHideDelay
    {
        get => _autoHideDelay;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _autoHideDelay = value;
        }
    }

    /// <summary>Gets whether the transport bar is currently visible.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ControlsVisible => _bar.Visible;

    /// <summary>
    ///  Gets or sets whether the view fills its form, the form being borderless and maximized (the screen); setting it
    ///  back restores the form and the view's place.
    /// </summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool FullScreen
    {
        get => _fullScreen is not null;
        set
        {
            if (value == FullScreen)
            {
                return;
            }

            if (value)
            {
                EnterFullScreen();
            }
            else
            {
                ExitFullScreen();
            }
        }
    }

    /// <summary>Occurs when <see cref="FullScreen"/> changes.</summary>
    [Category("Property Changed"), Description("Occurs when the full screen mode changes.")]
    public event EventHandler? FullScreenChanged
    {
        add => Events.AddHandler(s_fullScreenChangedEvent, value);
        remove => Events.RemoveHandler(s_fullScreenChangedEvent, value);
    }

    /// <summary>Raises <see cref="FullScreenChanged"/>.</summary>
    protected virtual void OnFullScreenChanged(EventArgs e) => (Events[s_fullScreenChangedEvent] as EventHandler)?.Invoke(this, e);

    /// <summary>Plays the media of <see cref="Player"/>.</summary>
    public void Play() => _player.Play();

    /// <summary>Pauses <see cref="Player"/>.</summary>
    public void Pause() => _player.Pause();

    /// <summary>Stops <see cref="Player"/>.</summary>
    public void Stop() => _player.Stop();

    /// <summary>Toggles <see cref="FullScreen"/>.</summary>
    public void ToggleFullScreen() => FullScreen = !FullScreen;

    // -------------------------------------------------------------------------------------------------------------
    // Internals (tests)
    // -------------------------------------------------------------------------------------------------------------

    /// <summary>The clock of the auto-hide delay, in milliseconds (tests replace it).</summary>
    internal Func<long> NTClock { get; set; } = static () => Environment.TickCount64;

    /// <summary>Overrides the touch detection (<see langword="null"/>: touch when no mouse is present).</summary>
    internal bool? NTTouchInput { get; set; }

    /// <summary>The transport bar (tests).</summary>
    internal MediaTransportBar NTTransportBar => _bar;

    private bool IsTouch => NTTouchInput ?? !SystemInformation.MousePresent;

    /// <summary>Whether the media is audio only (open, without video).</summary>
    internal bool IsAudioLayout => _player.IsOpen && !_player.HasVideo;

    /// <summary>Where the video is drawn in client coordinates (it may extend beyond the view with UniformToFill).</summary>
    internal Rectangle NTVideoBounds
    {
        get
        {
            Size natural = new(_player.NaturalVideoWidth, _player.NaturalVideoHeight);
            if (natural.Width <= 0 || natural.Height <= 0)
            {
                Bitmap? frame = _player.CurrentFrameBitmap;
                natural = frame?.Size ?? Size.Empty;
            }

            return Fit(natural, ClientRectangle, _stretch);
        }
    }

    /// <summary>Fits <paramref name="content"/> into <paramref name="area"/> (centered).</summary>
    internal static Rectangle Fit(Size content, Rectangle area, MediaStretch stretch)
    {
        if (content.Width <= 0 || content.Height <= 0 || area.Width <= 0 || area.Height <= 0)
        {
            return Rectangle.Empty;
        }

        if (stretch == MediaStretch.Fill)
        {
            return area;
        }

        double scale = stretch switch
        {
            MediaStretch.Uniform => Math.Min((double)area.Width / content.Width, (double)area.Height / content.Height),
            MediaStretch.UniformToFill => Math.Max((double)area.Width / content.Width, (double)area.Height / content.Height),
            _ => 1,
        };
        int width = (int)Math.Round(content.Width * scale);
        int height = (int)Math.Round(content.Height * scale);
        return new Rectangle(area.X + ((area.Width - width) / 2), area.Y + ((area.Height - height) / 2), width, height);
    }

    // -------------------------------------------------------------------------------------------------------------
    // Player events
    // -------------------------------------------------------------------------------------------------------------

    private void Attach(MediaPlayer player)
    {
        player.NTWindowProvider ??= SessionWindow;
        player.FrameAvailable += OnPlayerFrame;
        player.StateChanged += OnPlayerStateChanged;
        player.PositionChanged += OnPlayerPositionChanged;
        player.MediaOpened += OnPlayerChanged;
        player.MediaFailed += OnPlayerFailed;
        player.SettingsChanged += OnPlayerChanged;
        player.SourceChanged += OnPlayerChanged;
        player.BufferingStarted += OnPlayerChanged;
        player.BufferingEnded += OnPlayerChanged;
        player.CaptionsChanged += OnPlayerCaptionsChanged;
        player.TracksChanged += OnPlayerTracksChanged;
        player.NTPictureInPictureChanged += OnPlayerPictureInPicture;
    }

    private Platform.IPlatformWindow? SessionWindow() => FindForm()?.NTOwnWindow?.Window;

    private void Detach(MediaPlayer player)
    {
        if (player.NTWindowProvider == SessionWindow)
        {
            player.NTWindowProvider = null;
        }

        player.FrameAvailable -= OnPlayerFrame;
        player.StateChanged -= OnPlayerStateChanged;
        player.PositionChanged -= OnPlayerPositionChanged;
        player.MediaOpened -= OnPlayerChanged;
        player.MediaFailed -= OnPlayerFailed;
        player.SettingsChanged -= OnPlayerChanged;
        player.SourceChanged -= OnPlayerChanged;
        player.BufferingStarted -= OnPlayerChanged;
        player.BufferingEnded -= OnPlayerChanged;
        player.CaptionsChanged -= OnPlayerCaptionsChanged;
        player.TracksChanged -= OnPlayerTracksChanged;
        player.NTPictureInPictureChanged -= OnPlayerPictureInPicture;
    }

    private void OnPlayerFrame(object? sender, EventArgs e) => Invalidate();

    private void OnPlayerPositionChanged(object? sender, EventArgs e) => _bar.OnPositionChanged();

    private void OnPlayerFailed(object? sender, MediaFailedEventArgs e) => OnPlayerChanged(sender, e);

    private void OnPlayerChanged(object? sender, EventArgs e)
    {
        _bar.OnPlayerChanged();
        UpdateControlsVisibility();
        Invalidate();
    }

    private void OnPlayerStateChanged(object? sender, EventArgs e)
    {
        switch (_player.State)
        {
            case MediaPlayerState.Playing:
                _played = true;
                break;
            case MediaPlayerState.Stopped or MediaPlayerState.Closed or MediaPlayerState.Opening:
                _played = false;
                break;
        }

        if (_player.State is MediaPlayerState.Closed or MediaPlayerState.Opening or MediaPlayerState.Failed && PictureInPicture)
        {
            // The media went away: so does picture in picture.
            PictureInPicture = false;
        }

        if (_player.State != MediaPlayerState.Playing)
        {
            _hiddenByTap = false;
        }
        else
        {
            // Playback starts: the bar stays for the delay, then hides.
            _lastActivity = NTClock();
        }

        OnPlayerChanged(sender, e);
    }

    // -------------------------------------------------------------------------------------------------------------
    // Auto-hide
    // -------------------------------------------------------------------------------------------------------------

    /// <summary>Records user activity: the transport bar shows and its auto-hide delay starts again.</summary>
    internal void NotifyActivity(bool pointer)
    {
        _lastActivity = NTClock();
        _hiddenByTap = false;

        // The pointer is over the view, or the keyboard is used: the bar shows for the delay either way.
        _pointerAway = false;

        UpdateControlsVisibility();
    }

    /// <summary>Shows or hides the transport bar for the current state (the auto-hide timer calls it).</summary>
    internal void UpdateControlsVisibility()
    {
        bool visible = ComputeControlsVisible();
        if (_bar.Visible != visible)
        {
            _bar.Visible = visible;
            Invalidate();
        }

        bool timer = visible && _showControls && _autoHide && _player.IsPlaying && _player.HasVideo && !DesignMode;
        if (timer && !_hideTimer.Enabled)
        {
            _hideTimer.Start();
        }
        else if (!timer && _hideTimer.Enabled)
        {
            _hideTimer.Stop();
        }
    }

    private bool ComputeControlsVisible()
    {
        if (!_showControls)
        {
            return false;
        }

        if (!_autoHide || !_player.IsPlaying || IsAudioLayout || !_player.IsOpen)
        {
            return true;
        }

        if (_bar.ContainsFocus || _bar.IsDragging)
        {
            return true;
        }

        if (_hiddenByTap)
        {
            return false;
        }

        if (_pointerAway && !IsTouch)
        {
            return false;
        }

        return NTClock() - _lastActivity < _autoHideDelay;
    }

    // -------------------------------------------------------------------------------------------------------------
    // Layout and painting
    // -------------------------------------------------------------------------------------------------------------

    /// <inheritdoc/>
    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        int height = _bar.PreferredBarHeight;
        _bar.Bounds = new Rectangle(0, Math.Max(0, ClientSize.Height - height), ClientSize.Width, Math.Min(height, ClientSize.Height));
    }

    /// <inheritdoc/>
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Rectangle client = ClientRectangle;
        bool audio = IsAudioLayout;
        Color back = audio ? AudioBackColor : BackColor;
        using (SolidBrush brush = new(back))
        {
            g.FillRectangle(brush, client);
        }

        MediaPlayerState state = _player.State;
        Rectangle content = audio && _bar.Visible ? new Rectangle(client.X, client.Y, client.Width, Math.Max(0, client.Height - _bar.Height)) : client;
        if (_pip is PictureInPictureMode.Native or PictureInPictureMode.MiniForm)
        {
            // The video plays in the picture-in-picture window: this view says so.
            PaintPictureInPicturePlaceholder(g, client);
            base.OnPaint(e);
            return;
        }

        bool posterTime = state is MediaPlayerState.Closed or MediaPlayerState.Opening or MediaPlayerState.Stopped or MediaPlayerState.Failed
            || (!_played && state is MediaPlayerState.Paused or MediaPlayerState.Ended && _player.Position == TimeSpan.Zero);
        bool drewVideo = false;
        Rectangle videoArea = Rectangle.Empty;
        if (!audio && !posterTime && _player.HasVideo && _player.CurrentFrameBitmap is { } frame)
        {
            Rectangle video = Fit(frame.Size, client, _stretch);
            videoArea = video;
            GraphicsState saved = g.Save();
            g.SetClip(client, CombineMode.Intersect);
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.DrawImage(frame, video);
            g.Restore(saved);
            drewVideo = true;
        }

        if (!drewVideo)
        {
            if (_poster is not null)
            {
                Rectangle poster = Fit(_poster.Size, InflateArea(content, audio ? -LogicalToDeviceUnits(16) : 0), audio ? MediaStretch.Uniform : _stretch);
                GraphicsState saved = g.Save();
                g.SetClip(content, CombineMode.Intersect);
                g.InterpolationMode = InterpolationMode.Bilinear;
                g.DrawImage(_poster, poster);
                g.Restore(saved);
            }
            else if (audio)
            {
                PaintMusicNote(g, content);
            }
            else if (!drewVideo && state != MediaPlayerState.Opening && state != MediaPlayerState.Failed && _player.HasVideo && _player.CurrentFrameBitmap is { } first)
            {
                // Before playback without a poster: the first frame.
                Rectangle video = Fit(first.Size, client, _stretch);
                GraphicsState saved = g.Save();
                g.SetClip(client, CombineMode.Intersect);
                g.DrawImage(first, video);
                g.Restore(saved);
            }
        }

        if (state != MediaPlayerState.Failed)
        {
            PaintCaptions(g, content, videoArea);
        }

        if (state == MediaPlayerState.Failed)
        {
            PaintMessage(g, content, SR.NTMediaPlayer_Failed);
        }
        else if (state == MediaPlayerState.Opening || _player.IsBuffering)
        {
            PaintMessage(g, content, SR.NTMediaPlayer_Loading);
        }
        else if (!audio && _player.IsOpen && state != MediaPlayerState.Playing && _bar.Visible && content.Height >= LogicalToDeviceUnits(120))
        {
            PaintBigPlayButton(g, content);
        }

        if (Focused && ShowFocusCues)
        {
            ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(client, -2, -2), ForeColor, back);
        }

        base.OnPaint(e);
    }

    private static Rectangle InflateArea(Rectangle area, int amount) => Rectangle.Inflate(area, amount, amount);

    /// <summary>The background of the audio layout.</summary>
    internal static Color AudioBackColor => ModernTheme.Get("MediaPlayerView.AudioBack", "#F3F4F6", "#1F2937");

    /// <summary>The glyph and text color of the audio layout.</summary>
    internal static Color AudioForeColor => ModernTheme.Get("MediaPlayerView.AudioFore", "#1F2937", "#E5E7EB");

    /// <summary>The played part of the seek slider and the volume slider.</summary>
    internal static Color AccentColor => ModernTheme.Get("MediaPlayerView.Accent", ModernTheme.Palette("Accent"), ModernTheme.Palette("Accent"));

    private void PaintMusicNote(Graphics g, Rectangle area)
    {
        int size = Math.Min(LogicalToDeviceUnits(64), Math.Min(area.Width, area.Height) - LogicalToDeviceUnits(8));
        if (size < 12)
        {
            return;
        }

        float x = area.X + ((area.Width - size) / 2f), y = area.Y + ((area.Height - size) / 2f), s = size;
        VisualPaint.Smooth(g);
        Color color = AudioForeColor;
        using SolidBrush brush = new(color);
        using Pen pen = new(color, s * 0.07f);

        // Two eighth notes joined by a beam.
        g.FillEllipse(brush, x + (s * 0.08f), y + (s * 0.68f), s * 0.3f, s * 0.22f);
        g.FillEllipse(brush, x + (s * 0.58f), y + (s * 0.58f), s * 0.3f, s * 0.22f);
        g.DrawLine(pen, x + (s * 0.35f), y + (s * 0.78f), x + (s * 0.35f), y + (s * 0.15f));
        g.DrawLine(pen, x + (s * 0.85f), y + (s * 0.68f), x + (s * 0.85f), y + (s * 0.05f));
        PointF[] beam = [new(x + (s * 0.32f), y + (s * 0.12f)), new(x + (s * 0.88f), y + (s * 0.02f)), new(x + (s * 0.88f), y + (s * 0.16f)), new(x + (s * 0.32f), y + (s * 0.26f))];
        g.FillPolygon(brush, beam);

        string? title = _player.SourceUri is { } uri ? Path.GetFileName(uri.IsFile ? uri.LocalPath : uri.AbsolutePath) : null;
        if (!string.IsNullOrEmpty(title) && area.Height > size + LogicalToDeviceUnits(40))
        {
            Rectangle text = new(area.X, (int)(y + s + LogicalToDeviceUnits(8)), area.Width, Font.Height + 4);
            TextRenderer.DrawText(g, title, Font, text, color, TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    private void PaintMessage(Graphics g, Rectangle area, string text)
    {
        Color color = IsAudioLayout ? AudioForeColor : ForeColor;
        TextRenderer.DrawText(g, text, Font, area, color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
    }

    private void PaintBigPlayButton(Graphics g, Rectangle area)
    {
        int size = LogicalToDeviceUnits(56);
        RectangleF circle = new(area.X + ((area.Width - size) / 2f), area.Y + ((area.Height - size) / 2f), size, size);
        VisualPaint.Smooth(g);
        using (SolidBrush back = new(Color.FromArgb(150, 0, 0, 0)))
        {
            g.FillEllipse(back, circle);
        }

        float s = size;
        PointF[] triangle = [new(circle.X + (s * 0.38f), circle.Y + (s * 0.28f)), new(circle.X + (s * 0.38f), circle.Y + (s * 0.72f)), new(circle.X + (s * 0.74f), circle.Y + (s * 0.5f))];
        using SolidBrush white = new(Color.White);
        g.FillPolygon(white, triangle);
    }

    // -------------------------------------------------------------------------------------------------------------
    // Input
    // -------------------------------------------------------------------------------------------------------------

    /// <inheritdoc/>
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (HandlePictureInPictureDrag(e, down: false, up: false))
        {
            return;
        }

        if (!IsTouch)
        {
            NotifyActivity(pointer: true);
        }
    }

    /// <inheritdoc/>
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        HandlePictureInPictureDrag(e, down: false, up: true);
    }

    /// <inheritdoc/>
    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        PointerMaybeLeft();
    }

    /// <summary>The pointer left the view or one of its parts: hides the bar if it is outside the view.</summary>
    internal void PointerMaybeLeft()
    {
        if (!IsHandleCreated || IsTouch)
        {
            return;
        }

        if (!ClientRectangle.Contains(PointToClient(Cursor.Position)))
        {
            _pointerAway = true;
            UpdateControlsVisibility();
        }
    }

    /// <inheritdoc/>
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        HandlePictureInPictureDrag(e, down: true, up: false);
        if (CanFocus && !Focused && !ContainsFocus)
        {
            Focus();
        }
    }

    /// <inheritdoc/>
    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button != MouseButtons.Left || e.Clicks > 1)
        {
            return;
        }

        if (_dragged)
        {
            // The end of a drag of the picture-in-picture window, not a click.
            _dragged = false;
            return;
        }

        if (IsTouch)
        {
            // A tap shows or hides the transport bar.
            if (_bar.Visible && _player.IsPlaying && _player.HasVideo)
            {
                _hiddenByTap = true;
                UpdateControlsVisibility();
            }
            else
            {
                NotifyActivity(pointer: true);
            }

            return;
        }

        _player.TogglePlayPause();
        NotifyActivity(pointer: true);
    }

    /// <inheritdoc/>
    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        if (IsTouch)
        {
            // Double tap: the left third seeks back, the right third forward (mirrored in right to left), the middle
            // plays or pauses.
            int third = ClientSize.Width / 3;
            bool rtl = RightToLeft == RightToLeft.Yes;
            if (e.X < third)
            {
                _player.SeekBy(TimeSpan.FromSeconds(rtl ? 10 : -10));
            }
            else if (e.X >= ClientSize.Width - third)
            {
                _player.SeekBy(TimeSpan.FromSeconds(rtl ? -10 : 10));
            }
            else
            {
                _player.TogglePlayPause();
            }

            NotifyActivity(pointer: true);
            return;
        }

        if (NTPictureInPictureOwner is not null)
        {
            ReturnFromPictureInPicture();
            return;
        }

        ToggleFullScreen();
    }

    /// <inheritdoc/>
    protected override bool IsInputKey(Keys keyData) => (keyData & ~Keys.Shift) switch
    {
        Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Space or Keys.Home or Keys.End => true,
        _ => base.IsInputKey(keyData),
    };

    /// <inheritdoc/>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (HandleShortcut(keyData))
        {
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    /// <summary>The keyboard shortcuts (Space/K, J/L, arrows, M, F, Escape, Home/End). Returns whether the key was used.</summary>
    internal bool HandleShortcut(Keys keyData)
    {
        Control? focused = _bar.FocusedPart;
        bool sliderFocused = focused is MediaSlider;
        bool buttonFocused = focused is MediaTransportButton;
        bool rtl = RightToLeft == RightToLeft.Yes;
        switch (keyData)
        {
            case Keys.Space when !buttonFocused:
            case Keys.K:
            case Keys.MediaPlayPause:
                _player.TogglePlayPause();
                break;
            case Keys.MediaStop:
                _player.Stop();
                break;
            case Keys.J:
                _player.SeekBy(TimeSpan.FromSeconds(-10));
                break;
            case Keys.L:
                _player.SeekBy(TimeSpan.FromSeconds(10));
                break;
            case Keys.Left when !sliderFocused:
                _player.SeekBy(TimeSpan.FromSeconds(rtl ? 5 : -5));
                break;
            case Keys.Right when !sliderFocused:
                _player.SeekBy(TimeSpan.FromSeconds(rtl ? -5 : 5));
                break;
            case Keys.Up when !sliderFocused:
                _player.Volume = Math.Round(_player.Volume + 0.05, 2);
                _player.IsMuted = false;
                break;
            case Keys.Down when !sliderFocused:
                _player.Volume = Math.Round(_player.Volume - 0.05, 2);
                break;
            case Keys.Home when !sliderFocused:
                _player.Position = TimeSpan.Zero;
                break;
            case Keys.End when !sliderFocused:
                _player.Position = _player.Duration;
                break;
            case Keys.M:
            case Keys.VolumeMute:
                _player.IsMuted = !_player.IsMuted;
                break;
            case Keys.F when NTPictureInPictureOwner is null:
                ToggleFullScreen();
                break;
            case Keys.Escape when NTPictureInPictureOwner is not null:
                ReturnFromPictureInPicture();
                break;
            case Keys.C when _player.CaptionTracks.Count > 0:
                _player.ToggleCaptions();
                break;
            case Keys.Escape when FullScreen:
                FullScreen = false;
                break;
            default:
                return false;
        }

        NotifyActivity(pointer: false);
        return true;
    }

    /// <inheritdoc/>
    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        NotifyActivity(pointer: false);
        Invalidate();
    }

    /// <inheritdoc/>
    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        UpdateControlsVisibility();
        Invalidate();
    }

    /// <inheritdoc/>
    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        _bar.PerformLayout();
        _bar.Invalidate(true);
    }

    // -------------------------------------------------------------------------------------------------------------
    // Full screen
    // -------------------------------------------------------------------------------------------------------------

    private sealed class FullScreenState
    {
        public required Form Form;
        public required Control? Parent;
        public required int ChildIndex;
        public required Rectangle Bounds;
        public required DockStyle Dock;
        public required AnchorStyles Anchor;
        public required FormBorderStyle BorderStyle;
        public required FormWindowState WindowState;
        public required Rectangle FormBounds;
    }

    private void EnterFullScreen()
    {
        Form? form = FindForm();
        if (form is null || NTPictureInPictureOwner is not null)
        {
            return;
        }

        PictureInPicture = false;

        FullScreenState state = new()
        {
            Form = form,
            Parent = Parent,
            ChildIndex = Parent?.Controls.GetChildIndex(this) ?? 0,
            Bounds = Bounds,
            Dock = Dock,
            Anchor = Anchor,
            BorderStyle = form.FormBorderStyle,
            WindowState = form.WindowState,
            FormBounds = form.WindowState == FormWindowState.Normal ? form.Bounds : form.RestoreBounds,
        };
        _fullScreen = state;
        bool hadFocus = ContainsFocus;
        form.SuspendLayout();
        if (!ReferenceEquals(Parent, form))
        {
            Parent?.Controls.Remove(this);
            form.Controls.Add(this);
        }

        Dock = DockStyle.None;
        Anchor = AnchorStyles.Top | AnchorStyles.Left;
        form.FormBorderStyle = FormBorderStyle.None;
        if (form.WindowState == FormWindowState.Maximized)
        {
            // A maximized form keeps the screen's working area: maximize again without the border.
            form.WindowState = FormWindowState.Normal;
        }

        form.WindowState = FormWindowState.Maximized;
        form.ResumeLayout(false);
        form.ClientSizeChanged += OnFullScreenFormResized;
        Bounds = form.ClientRectangle;
        BringToFront();
        if (hadFocus || CanFocus)
        {
            Focus();
        }

        _bar.OnPlayerChanged();
        OnFullScreenChanged(EventArgs.Empty);
    }

    private void OnFullScreenFormResized(object? sender, EventArgs e)
    {
        if (_fullScreen is { } state && !state.Form.IsDisposed)
        {
            Bounds = state.Form.ClientRectangle;
        }
    }

    private void ExitFullScreen()
    {
        if (_fullScreen is not { } state)
        {
            return;
        }

        _fullScreen = null;
        Form form = state.Form;
        form.ClientSizeChanged -= OnFullScreenFormResized;
        if (!form.IsDisposed)
        {
            form.SuspendLayout();
            form.WindowState = FormWindowState.Normal;
            form.FormBorderStyle = state.BorderStyle;
            if (state.WindowState == FormWindowState.Normal)
            {
                form.Bounds = state.FormBounds;
            }
            else
            {
                form.WindowState = state.WindowState;
            }

            if (state.Parent is { IsDisposed: false } parent && !ReferenceEquals(parent, Parent))
            {
                Parent?.Controls.Remove(this);
                parent.Controls.Add(this);
            }

            state.Parent?.Controls.SetChildIndex(this, state.ChildIndex);
            Anchor = state.Anchor;
            Dock = state.Dock;
            if (state.Dock == DockStyle.None)
            {
                Bounds = state.Bounds;
            }

            form.ResumeLayout(true);
        }

        _bar.OnPlayerChanged();
        OnFullScreenChanged(EventArgs.Empty);
    }

    // -------------------------------------------------------------------------------------------------------------
    // Accessibility, disposal
    // -------------------------------------------------------------------------------------------------------------

    /// <inheritdoc/>
    protected override AccessibleObject CreateAccessibilityInstance() => new MediaPlayerViewAccessibleObject(this);

    private sealed class MediaPlayerViewAccessibleObject : ControlAccessibleObject
    {
        internal MediaPlayerViewAccessibleObject(MediaPlayerView owner) : base(owner)
        {
        }

        public override AccessibleRole Role => Owner?.AccessibleRole is { } role && role != AccessibleRole.Default ? role : AccessibleRole.Grouping;

        public override string? Name => Owner?.AccessibleName ?? SR.NTMediaPlayer_Name;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (PictureInPicture)
            {
                ExitPictureInPicture();
            }

            _hideTimer.Stop();
            if (FullScreen)
            {
                _fullScreen!.Form.ClientSizeChanged -= OnFullScreenFormResized;
                _fullScreen = null;
            }

            Detach(_player);
            _ownPlayer.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>Formats a time as m:ss, or h:mm:ss from an hour.</summary>
    internal static string FormatTime(TimeSpan time)
    {
        if (time < TimeSpan.Zero)
        {
            time = TimeSpan.Zero;
        }

        return time.TotalHours >= 1
            ? string.Format(CultureInfo.CurrentCulture, "{0}:{1:00}:{2:00}", (int)time.TotalHours, time.Minutes, time.Seconds)
            : string.Format(CultureInfo.CurrentCulture, "{0}:{1:00}", (int)time.TotalMinutes, time.Seconds);
    }
}
