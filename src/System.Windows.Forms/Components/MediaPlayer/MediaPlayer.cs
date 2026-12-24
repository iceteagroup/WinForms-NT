// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>
///  Plays audio and video (docs/MEDIA.md): a non-visual component, like <see cref="Timer"/>, over the media backend of
///  the platform (<see cref="PlatformMediaPlayback"/>: Media Foundation on Windows, GStreamer on Linux, AVFoundation on
///  macOS and iOS, <c>android.media.MediaPlayer</c> on Android, a deterministic fake on the headless platform). Show
///  the video with a <see cref="MediaPlayerView"/>, or draw it yourself with <see cref="DrawFrame"/> on
///  <see cref="FrameAvailable"/>.
/// </summary>
/// <remarks>
///  <para>
///   The events are raised on the thread that created the player (its <see cref="SynchronizationContext"/>, the UI
///   thread of a Windows Forms application): the backends decode and report on threads of their own.
///  </para>
///  <para>
///   Opening is asynchronous: <see cref="Open(string)"/> (or setting <see cref="Source"/>) returns at once,
///   <see cref="MediaOpened"/> or <see cref="MediaFailed"/> follows. <see cref="Play"/> before the media is open starts
///   playback as soon as it is.
///  </para>
/// </remarks>
[DefaultProperty(nameof(Source))]
[DefaultEvent(nameof(MediaEnded))]
[ToolboxItemFilter("System.Windows.Forms")]
[Description("Plays audio and video files and streams.")]
public partial class MediaPlayer : Component
{
    private static readonly object s_mediaOpenedEvent = new();
    private static readonly object s_mediaEndedEvent = new();
    private static readonly object s_mediaFailedEvent = new();
    private static readonly object s_bufferingStartedEvent = new();
    private static readonly object s_bufferingEndedEvent = new();
    private static readonly object s_positionChangedEvent = new();
    private static readonly object s_stateChangedEvent = new();
    private static readonly object s_scriptCommandEvent = new();
    private static readonly object s_frameAvailableEvent = new();
    private static readonly object s_sourceChangedEvent = new();
    private static readonly object s_volumeChangedEvent = new();

    private readonly SynchronizationContext? _context;
    private readonly NTTimer _positionTimer;
    private IPlatformMediaPlayback? _backend;
    private IPlatformMediaPlayer? _player;
    private string? _source;
    private Uri? _sourceUri;
    private MediaPlayerState _state;
    private bool _opened;
    private bool _playRequested;
    private bool _autoPlay;
    private bool _loop;
    private bool _muted;
    private bool _scrubbing;
    private double _volume = 0.5;
    private double _balance;
    private double _speed = 1;
    private int _positionInterval = 250;
    private TimeSpan _lastReportedPosition = TimeSpan.MinValue;
    private long _lastPositionTicks;
    private readonly Shared _shared = new();
    private Bitmap? _frameBitmap;
    private long _frameBitmapSequence = -1;
    private readonly List<(byte[] Buffer, Bitmap Bitmap)> _wrappers = new();
    private Exception? _lastError;

    /// <summary>Initializes a new instance of the <see cref="MediaPlayer"/> class.</summary>
    public MediaPlayer()
    {
        // On the UI thread (the usual case) the events go through the UI thread's queue; a player created on another
        // thread raises them through that thread's synchronization context, when it has one.
        SynchronizationContext? context = SynchronizationContext.Current;
        _context = NTDispatcher.IsUIThread || context is WindowsFormsSynchronizationContext ? null : context;
        _positionTimer = new NTTimer(PollPosition) { Interval = _positionInterval };
        _captionTimer = new NTTimer(() => UpdateCaptions()) { Interval = 40 };
    }

    /// <summary>Initializes a new instance of the <see cref="MediaPlayer"/> class in a container (the designer's).</summary>
    public MediaPlayer(IContainer container) : this()
    {
        ArgumentNullException.ThrowIfNull(container);
        container.Add(this);
    }

    // -------------------------------------------------------------------------------------------------------------
    // Events
    // -------------------------------------------------------------------------------------------------------------

    /// <summary>Occurs when the media is open: <see cref="NaturalDuration"/>, the video size and the streams are known.</summary>
    [Category("Behavior"), Description("Occurs when the media is open.")]
    public event EventHandler? MediaOpened
    {
        add => Events.AddHandler(s_mediaOpenedEvent, value);
        remove => Events.RemoveHandler(s_mediaOpenedEvent, value);
    }

    /// <summary>Occurs when playback reaches the end of the media (also with <see cref="Loop"/>, before it restarts).</summary>
    [Category("Behavior"), Description("Occurs when playback reaches the end of the media.")]
    public event EventHandler? MediaEnded
    {
        add => Events.AddHandler(s_mediaEndedEvent, value);
        remove => Events.RemoveHandler(s_mediaEndedEvent, value);
    }

    /// <summary>Occurs when the media cannot be opened or played.</summary>
    [Category("Behavior"), Description("Occurs when the media cannot be opened or played.")]
    public event EventHandler<MediaFailedEventArgs>? MediaFailed
    {
        add => Events.AddHandler(s_mediaFailedEvent, value);
        remove => Events.RemoveHandler(s_mediaFailedEvent, value);
    }

    /// <summary>Occurs when the player starts buffering (network media).</summary>
    [Category("Behavior"), Description("Occurs when the player starts buffering.")]
    public event EventHandler? BufferingStarted
    {
        add => Events.AddHandler(s_bufferingStartedEvent, value);
        remove => Events.RemoveHandler(s_bufferingStartedEvent, value);
    }

    /// <summary>Occurs when buffering ends.</summary>
    [Category("Behavior"), Description("Occurs when buffering ends.")]
    public event EventHandler? BufferingEnded
    {
        add => Events.AddHandler(s_bufferingEndedEvent, value);
        remove => Events.RemoveHandler(s_bufferingEndedEvent, value);
    }

    /// <summary>
    ///  Occurs when the position changes: at most every <see cref="PositionChangedInterval"/> milliseconds while
    ///  playing, and at once on a seek, a stop or the end.
    /// </summary>
    [Category("Property Changed"), Description("Occurs when the playback position changes.")]
    public event EventHandler? PositionChanged
    {
        add => Events.AddHandler(s_positionChangedEvent, value);
        remove => Events.RemoveHandler(s_positionChangedEvent, value);
    }

    /// <summary>Occurs when <see cref="State"/> changes.</summary>
    [Category("Property Changed"), Description("Occurs when the playback state changes.")]
    public event EventHandler? StateChanged
    {
        add => Events.AddHandler(s_stateChangedEvent, value);
        remove => Events.RemoveHandler(s_stateChangedEvent, value);
    }

    /// <summary>Occurs when the media reaches a script command (a marker or a caption) where the backend reports them.</summary>
    [Category("Behavior"), Description("Occurs when the media reaches a script command.")]
    public event EventHandler<MediaScriptCommandEventArgs>? ScriptCommand
    {
        add => Events.AddHandler(s_scriptCommandEvent, value);
        remove => Events.RemoveHandler(s_scriptCommandEvent, value);
    }

    /// <summary>Occurs when a new video frame is available (<see cref="DrawFrame"/>, <see cref="GetCurrentFrame"/>).</summary>
    [Category("Behavior"), Description("Occurs when a new video frame is available.")]
    public event EventHandler? FrameAvailable
    {
        add => Events.AddHandler(s_frameAvailableEvent, value);
        remove => Events.RemoveHandler(s_frameAvailableEvent, value);
    }

    /// <summary>Occurs when <see cref="Source"/> changes.</summary>
    [Category("Property Changed"), Description("Occurs when the source changes.")]
    public event EventHandler? SourceChanged
    {
        add => Events.AddHandler(s_sourceChangedEvent, value);
        remove => Events.RemoveHandler(s_sourceChangedEvent, value);
    }

    /// <summary>Occurs when <see cref="Volume"/>, <see cref="IsMuted"/>, <see cref="Balance"/>, <see cref="SpeedRatio"/> or <see cref="Loop"/> changes.</summary>
    [Category("Property Changed"), Description("Occurs when the volume, the mute state, the balance, the speed or the loop setting changes.")]
    public event EventHandler? SettingsChanged
    {
        add => Events.AddHandler(s_volumeChangedEvent, value);
        remove => Events.RemoveHandler(s_volumeChangedEvent, value);
    }

    /// <summary>Raises <see cref="MediaOpened"/>.</summary>
    protected virtual void OnMediaOpened(EventArgs e) => (Events[s_mediaOpenedEvent] as EventHandler)?.Invoke(this, e);

    /// <summary>Raises <see cref="MediaEnded"/>.</summary>
    protected virtual void OnMediaEnded(EventArgs e) => (Events[s_mediaEndedEvent] as EventHandler)?.Invoke(this, e);

    /// <summary>Raises <see cref="MediaFailed"/>.</summary>
    protected virtual void OnMediaFailed(MediaFailedEventArgs e) => (Events[s_mediaFailedEvent] as EventHandler<MediaFailedEventArgs>)?.Invoke(this, e);

    /// <summary>Raises <see cref="BufferingStarted"/>.</summary>
    protected virtual void OnBufferingStarted(EventArgs e) => (Events[s_bufferingStartedEvent] as EventHandler)?.Invoke(this, e);

    /// <summary>Raises <see cref="BufferingEnded"/>.</summary>
    protected virtual void OnBufferingEnded(EventArgs e) => (Events[s_bufferingEndedEvent] as EventHandler)?.Invoke(this, e);

    /// <summary>Raises <see cref="PositionChanged"/>.</summary>
    protected virtual void OnPositionChanged(EventArgs e) => (Events[s_positionChangedEvent] as EventHandler)?.Invoke(this, e);

    /// <summary>Raises <see cref="StateChanged"/>.</summary>
    protected virtual void OnStateChanged(EventArgs e) => (Events[s_stateChangedEvent] as EventHandler)?.Invoke(this, e);

    /// <summary>Raises <see cref="ScriptCommand"/>.</summary>
    protected virtual void OnScriptCommand(MediaScriptCommandEventArgs e) => (Events[s_scriptCommandEvent] as EventHandler<MediaScriptCommandEventArgs>)?.Invoke(this, e);

    /// <summary>Raises <see cref="FrameAvailable"/>.</summary>
    protected virtual void OnFrameAvailable(EventArgs e) => (Events[s_frameAvailableEvent] as EventHandler)?.Invoke(this, e);

    /// <summary>Raises <see cref="SourceChanged"/>.</summary>
    protected virtual void OnSourceChanged(EventArgs e) => (Events[s_sourceChangedEvent] as EventHandler)?.Invoke(this, e);

    /// <summary>Raises <see cref="SettingsChanged"/>.</summary>
    protected virtual void OnSettingsChanged(EventArgs e) => (Events[s_volumeChangedEvent] as EventHandler)?.Invoke(this, e);

    // -------------------------------------------------------------------------------------------------------------
    // Properties
    // -------------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Gets or sets the media: a file path (relative paths are resolved against the application's directory) or a URI
    ///  (<c>file</c>, <c>http</c>, <c>https</c>). Setting it opens the media (and plays it with <see cref="AutoPlay"/>);
    ///  <see langword="null"/> or an empty string closes it.
    /// </summary>
    [Category("Behavior"), DefaultValue(null), Description("The file path or URI of the media.")]
    [Design.DesignerActionList]
    public string? Source
    {
        get => _source;
        set
        {
            value = string.IsNullOrWhiteSpace(value) ? null : value;
            if (value == _source && (_state != MediaPlayerState.Closed || value is null) && (value is not null || _sourceStream is null))
            {
                return;
            }

            if (value is null)
            {
                Close();
            }
            else
            {
                Open(value);
            }
        }
    }

    /// <summary>Gets the absolute URI of the open media, or <see langword="null"/>.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Uri? SourceUri => _sourceUri;

    /// <summary>Gets or sets whether the media plays as soon as it is open. The default is <see langword="false"/>.</summary>
    [Category("Behavior"), DefaultValue(false), Description("Whether the media plays as soon as it is open.")]
    public bool AutoPlay
    {
        get => _autoPlay;
        set => _autoPlay = value;
    }

    /// <summary>Gets or sets whether playback restarts from the beginning at the end.</summary>
    [Category("Behavior"), DefaultValue(false), Description("Whether playback restarts from the beginning at the end.")]
    public bool Loop
    {
        get => _loop;
        set
        {
            if (_loop != value)
            {
                _loop = value;
                OnSettingsChanged(EventArgs.Empty);
            }
        }
    }

    /// <summary>Gets or sets the volume, from 0 to 1 (linear). The default is 0.5.</summary>
    [Category("Behavior"), DefaultValue(0.5), Description("The volume, from 0 to 1.")]
    public double Volume
    {
        get => _volume;
        set
        {
            value = double.IsNaN(value) ? 0 : Math.Clamp(value, 0, 1);
            if (_volume != value)
            {
                _volume = value;
                ApplyVolume();
                OnSettingsChanged(EventArgs.Empty);
            }
        }
    }

    /// <summary>Gets or sets whether the audio is muted (<see cref="Volume"/> is kept).</summary>
    [Category("Behavior"), DefaultValue(false), Description("Whether the audio is muted.")]
    public bool IsMuted
    {
        get => _muted;
        set
        {
            if (_muted != value)
            {
                _muted = value;
                ApplyVolume();
                OnSettingsChanged(EventArgs.Empty);
            }
        }
    }

    /// <summary>Gets or sets the balance, from -1 (left) to 1 (right). On Apple platforms through an audio processing tap (not for HTTP Live Streaming).</summary>
    [Category("Behavior"), DefaultValue(0.0), Description("The balance, from -1 (left) to 1 (right).")]
    public double Balance
    {
        get => _balance;
        set
        {
            value = double.IsNaN(value) ? 0 : Math.Clamp(value, -1, 1);
            if (_balance != value)
            {
                _balance = value;
                if (_player is not null)
                {
                    _player.Balance = value;
                }

                OnSettingsChanged(EventArgs.Empty);
            }
        }
    }

    /// <summary>Gets or sets the playback speed: 1 is normal, 0.5 half, 2 double (from 0.0625 to 16).</summary>
    [Category("Behavior"), DefaultValue(1.0), Description("The playback speed (1 is normal speed).")]
    public double SpeedRatio
    {
        get => _speed;
        set
        {
            if (double.IsNaN(value) || value <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The speed must be above zero.");
            }

            value = Math.Clamp(value, 0.0625, 16);
            if (_speed != value)
            {
                _speed = value;
                if (_state == MediaPlayerState.Playing && _player is not null)
                {
                    _player.Rate = value;
                }

                OnSettingsChanged(EventArgs.Empty);
                UpdateSession();
            }
        }
    }

    /// <summary>Gets or sets whether seeking while paused updates the video frame.</summary>
    [Category("Behavior"), DefaultValue(false), Description("Whether seeking while paused updates the video frame.")]
    public bool ScrubbingEnabled
    {
        get => _scrubbing;
        set
        {
            _scrubbing = value;
            if (_player is not null)
            {
                _player.IsScrubbingEnabled = value;
            }
        }
    }

    /// <summary>Gets or sets the interval of <see cref="PositionChanged"/> while playing, in milliseconds (default 250).</summary>
    [Category("Behavior"), DefaultValue(250), Description("The interval of PositionChanged while playing, in milliseconds.")]
    public int PositionChangedInterval
    {
        get => _positionInterval;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _positionInterval = value;
            _positionTimer.Interval = value;
        }
    }

    /// <summary>
    ///  Gets or sets the media backend of this player; <see langword="null"/> (the default) uses
    ///  <see cref="PlatformMediaPlayback.Current"/>. Takes effect for the next media opened.
    /// </summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden), DefaultValue(null)]
    public IPlatformMediaPlayback? Backend
    {
        get => _backend;
        set
        {
            if (!ReferenceEquals(_backend, value))
            {
                _backend = value;
                ReleasePlayer();
            }
        }
    }

    /// <summary>Gets the playback state.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public MediaPlayerState State => _state;

    /// <summary>Gets whether the media is playing.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsPlaying => _state == MediaPlayerState.Playing;

    /// <summary>Gets whether media is open (between <see cref="MediaOpened"/> and a close or a failure).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsOpen => _opened;

    /// <summary>Gets the error of the last failure (<see cref="MediaPlayerState.Failed"/>), or <see langword="null"/>.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Exception? LastError => _lastError;

    /// <summary>Gets or sets the playback position; setting it seeks (clamped to the media).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public TimeSpan Position
    {
        get
        {
            if (_player is null || !_opened)
            {
                return TimeSpan.Zero;
            }

            TimeSpan position = _player.Position;
            if (position < TimeSpan.Zero)
            {
                return TimeSpan.Zero;
            }

            return _player.Duration is { } duration && position > duration ? duration : position;
        }

        set
        {
            if (_player is null || _state is MediaPlayerState.Closed or MediaPlayerState.Failed)
            {
                return;
            }

            if (value < TimeSpan.Zero)
            {
                value = TimeSpan.Zero;
            }

            if (_opened && _player.Duration is { } duration && value > duration)
            {
                value = duration;
            }

            _player.Position = value;
            if (_state is MediaPlayerState.Ended or MediaPlayerState.Stopped && value < Duration)
            {
                SetState(MediaPlayerState.Paused);
            }

            RaisePositionChanged(force: true);
            UpdateCaptions();
            UpdateSession();
        }
    }

    /// <summary>Gets the duration of the media, or <see cref="TimeSpan.Zero"/> when unknown (see <see cref="NaturalDuration"/>).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public TimeSpan Duration => NaturalDuration ?? TimeSpan.Zero;

    /// <summary>Gets the duration of the media, or <see langword="null"/> when unknown (not open, or a live stream).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public TimeSpan? NaturalDuration => _opened ? _player?.Duration : null;

    /// <summary>Gets whether the media has audio.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool HasAudio => _opened && _player is { HasAudio: true };

    /// <summary>Gets whether the media has video.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool HasVideo => _opened && _player is { HasVideo: true };

    /// <summary>Gets the width of the video in pixels, or 0.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int NaturalVideoWidth => HasVideo ? _player!.NaturalWidth : 0;

    /// <summary>Gets the height of the video in pixels, or 0.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int NaturalVideoHeight => HasVideo ? _player!.NaturalHeight : 0;

    /// <summary>Gets whether the player is buffering (network media).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsBuffering => _player is { IsBuffering: true };

    /// <summary>Gets the buffering progress, from 0 to 1.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public double BufferingProgress => _player?.BufferingProgress ?? 0;

    /// <summary>Gets the download progress, from 0 to 1 (1 for local files).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public double DownloadProgress => _player?.DownloadProgress ?? 0;

    /// <summary>Gets whether the media can be paused.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool CanPause => _opened && _player is { CanPause: true };

    /// <summary>Gets whether the position can be changed (the media is open and its duration is known).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool CanSeek => _opened && _player?.Duration is { } duration && duration > TimeSpan.Zero;

    /// <summary>Gets the name of the media backend in use (such as "GStreamer"), or <see langword="null"/> before the first open.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string? BackendName { get; private set; }

    // -------------------------------------------------------------------------------------------------------------
    // Methods
    // -------------------------------------------------------------------------------------------------------------

    /// <summary>Opens media from a file path or a URI string (see <see cref="Source"/>).</summary>
    public void Open(string source)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        OpenCore(source, ToUri(source), null, null);
    }

    /// <summary>Opens media from a URI (relative URIs are resolved against the application's directory).</summary>
    public void Open(Uri source)
    {
        ArgumentNullException.ThrowIfNull(source);
        Uri absolute = source.IsAbsoluteUri ? source : new Uri(new Uri(AppContext.BaseDirectory), source);
        OpenCore(source.OriginalString, absolute, null, null);
    }

    private void OpenCore(string? text, Uri? uri, Stream? stream, string? contentType)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        bool changed = _source != text || stream is not null || _sourceStream is not null;
        ReleaseStreamSource();
        _source = text;
        _sourceUri = uri;
        _sourceStream = stream;
        if (DesignMode)
        {
            if (changed)
            {
                OnSourceChanged(EventArgs.Empty);
            }

            return;
        }

        _shared.Generation++;
        _opened = false;
        _lastError = null;
        _playRequested = _autoPlay;
        _lastReportedPosition = TimeSpan.MinValue;
        DropFrameBitmap();
        _positionTimer.Stop();
        bool hadTracks = _captionTracks.Count > 0 || HasStreamTracks;
        ResetTracks();
        ResetMediaMetadata();
        IPlatformMediaPlayer player = EnsurePlayer();
        player.IsScrubbingEnabled = _scrubbing;
        player.Rate = 0;
        SetState(MediaPlayerState.Opening);
        if (changed)
        {
            OnSourceChanged(EventArgs.Empty);
        }

        if (stream is not null)
        {
            OpenStream(player, stream, contentType);
        }
        else
        {
            player.Open(uri!);
            LoadSiblingCaptions(uri!);
        }

        if (hadTracks || _captionTracks.Count > 0)
        {
            OnTracksChanged(EventArgs.Empty);
        }
    }

    /// <summary>Plays the media (from the start when it ended or was stopped). Before the media is open, plays it once it is.</summary>
    public void Play()
    {
        if (_player is null || _state is MediaPlayerState.Closed or MediaPlayerState.Failed)
        {
            return;
        }

        _playRequested = true;
        if (!_opened)
        {
            return;
        }

        if (_state is MediaPlayerState.Ended || (_player.Duration is { } duration && Position >= duration))
        {
            _player.Position = TimeSpan.Zero;
        }

        _player.Rate = _speed;
        SetState(MediaPlayerState.Playing);
    }

    /// <summary>Pauses playback.</summary>
    public void Pause()
    {
        _playRequested = false;
        if (_player is null || !_opened || _state is not MediaPlayerState.Playing)
        {
            return;
        }

        _player.Rate = 0;
        SetState(MediaPlayerState.Paused);
        RaisePositionChanged(force: true);
    }

    /// <summary>Plays when paused, pauses when playing.</summary>
    public void TogglePlayPause()
    {
        if (_state == MediaPlayerState.Playing || (_state == MediaPlayerState.Opening && _playRequested))
        {
            Pause();
        }
        else
        {
            Play();
        }
    }

    /// <summary>Stops playback and moves back to the start.</summary>
    public void Stop()
    {
        _playRequested = false;
        if (_player is null || !_opened)
        {
            return;
        }

        _player.Rate = 0;
        _player.Position = TimeSpan.Zero;
        SetState(MediaPlayerState.Stopped);
        RaisePositionChanged(force: true);
        UpdateCaptions();
    }

    /// <summary>Closes the media (<see cref="Source"/> becomes <see langword="null"/>).</summary>
    public void Close()
    {
        bool changed = _source is not null;
        _shared.Generation++;
        _opened = false;
        _playRequested = false;
        changed |= _sourceStream is not null;
        _source = null;
        _sourceUri = null;
        _positionTimer.Stop();
        _player?.Close();
        ReleaseStreamSource();
        DropFrameBitmap();
        bool hadTracks = _captionTracks.Count > 0 || HasStreamTracks;
        ResetTracks();
        ResetMediaMetadata();
        SetState(MediaPlayerState.Closed);
        if (changed)
        {
            OnSourceChanged(EventArgs.Empty);
        }

        if (hadTracks)
        {
            OnTracksChanged(EventArgs.Empty);
        }
    }

    /// <summary>Moves the position by <paramref name="offset"/> (clamped to the media).</summary>
    public void SeekBy(TimeSpan offset) => Position = Position + offset;

    /// <summary>
    ///  Returns a copy of the current video frame (32 bpp, the natural size of the video), or <see langword="null"/>
    ///  when there is none (audio only, nothing decoded yet). The caller disposes it.
    /// </summary>
    public Bitmap? GetCurrentFrame()
    {
        PlatformVideoFrame? frame = _opened ? _player?.CurrentFrame : null;
        return frame is null ? null : ToBitmap(frame);
    }

    /// <summary>
    ///  Draws the current video frame stretched to <paramref name="bounds"/>. Returns <see langword="false"/> when there
    ///  is no frame to draw.
    /// </summary>
    public bool DrawFrame(Graphics graphics, Rectangle bounds)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        if (CurrentFrameBitmap is not { } bitmap || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return false;
        }

        graphics.DrawImage(bitmap, bounds);
        return true;
    }

    /// <summary>
    ///  The current frame as a bitmap owned by the player (updated when a new frame comes; do not dispose it), or
    ///  <see langword="null"/>.
    /// </summary>
    internal Bitmap? CurrentFrameBitmap
    {
        get
        {
            PlatformVideoFrame? frame = _opened ? _player?.CurrentFrame : null;
            if (frame is null)
            {
                return null;
            }

            if (frame.Pool is { } pool)
            {
                // Zero copy: a bitmap over the frame's pinned buffer, held while it is drawn.
                pool.Hold(frame);
                _frameBitmapSequence = frame.Sequence;
                return WrapperBitmap(frame);
            }

            if (_frameBitmap is null || frame.Sequence != _frameBitmapSequence)
            {
                if (_frameBitmap is null || _frameBitmap.Width != frame.Width || _frameBitmap.Height != frame.Height)
                {
                    _frameBitmap?.Dispose();
                    _frameBitmap = new Bitmap(frame.Width, frame.Height, PixelFormat.Format32bppArgb);
                }

                CopyPixels(frame, _frameBitmap);
                _frameBitmapSequence = frame.Sequence;
            }

            return _frameBitmap;
        }
    }

    /// <summary>The bitmap over a pooled frame's buffer (made once per buffer; dropped when the size changes).</summary>
    private unsafe Bitmap WrapperBitmap(PlatformVideoFrame frame)
    {
        foreach ((byte[] buffer, Bitmap bitmap) in _wrappers)
        {
            if (ReferenceEquals(buffer, frame.Pixels))
            {
                return bitmap;
            }
        }

        if (_wrappers.Count > 0 && (_wrappers[0].Bitmap.Width != frame.Width || _wrappers[0].Bitmap.Height != frame.Height || _wrappers.Count >= 8))
        {
            DropWrappers();
        }

        // The buffer is on the pinned object heap: its address does not move while the array lives (the list keeps it).
        nint scan0 = (nint)Unsafe.AsPointer(ref MemoryMarshal.GetArrayDataReference(frame.Pixels));
        Bitmap wrapper = new(frame.Width, frame.Height, frame.Width * 4, PixelFormat.Format32bppArgb, scan0);
        _wrappers.Add((frame.Pixels, wrapper));
        return wrapper;
    }

    private void DropWrappers()
    {
        foreach ((_, Bitmap bitmap) in _wrappers)
        {
            bitmap.Dispose();
        }

        _wrappers.Clear();
    }

    /// <summary>The sequence number of the current frame, or -1 (tests).</summary>
    internal long CurrentFrameSequence => (_opened ? _player?.CurrentFrame?.Sequence : null) ?? -1;

    private static Bitmap ToBitmap(PlatformVideoFrame frame)
    {
        Bitmap bitmap = new(frame.Width, frame.Height, PixelFormat.Format32bppArgb);
        CopyPixels(frame, bitmap);
        return bitmap;
    }

    private static void CopyPixels(PlatformVideoFrame frame, Bitmap bitmap)
    {
        Rectangle rect = new(0, 0, frame.Width, frame.Height);
        BitmapData data = bitmap.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            int rowBytes = frame.Width * 4;
            if (data.Stride == rowBytes)
            {
                Marshal.Copy(frame.Pixels, 0, data.Scan0, rowBytes * frame.Height);
            }
            else
            {
                for (int y = 0; y < frame.Height; y++)
                {
                    Marshal.Copy(frame.Pixels, y * rowBytes, data.Scan0 + (y * data.Stride), rowBytes);
                }
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    private void DropFrameBitmap()
    {
        _frameBitmapSequence = -1;
    }

    /// <summary>Releases the player, the frame and the timer.</summary>
    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            IsDisposed = true;
            _positionTimer.Stop();
            _captionTimer.Stop();
            _shared.Generation++;
            EndSession();
            ReleasePlayer();
            ReleaseStreamSource();
            _frameBitmap?.Dispose();
            _frameBitmap = null;
            DropWrappers();
        }

        base.Dispose(disposing);
    }

    private bool IsDisposed { get; set; }

    // -------------------------------------------------------------------------------------------------------------
    // Implementation
    // -------------------------------------------------------------------------------------------------------------

    private IPlatformMediaPlayer EnsurePlayer()
    {
        if (_player is null)
        {
            IPlatformMediaPlayback backend = _backend ?? PlatformMediaPlayback.Current;
            BackendName = backend.Name;
            _player = backend.CreatePlayer(new Client(this));
            _player.Volume = _muted ? 0 : _volume;
            _player.Balance = _balance;
        }

        return _player;
    }

    private void ReleasePlayer()
    {
        IPlatformMediaPlayer? player = _player;
        _player = null;
        if (player is not null)
        {
            _shared.Generation++;
            _opened = false;
            try
            {
                player.Dispose();
            }
            catch (Exception ex) when (!ex.IsCriticalException())
            {
                Debug.WriteLine("WinForms-NT media: " + ex);
            }

            if (_state != MediaPlayerState.Closed && !IsDisposed)
            {
                _source = null;
                _sourceUri = null;
                SetState(MediaPlayerState.Closed);
            }
        }
    }

    private void ApplyVolume()
    {
        if (_player is not null)
        {
            _player.Volume = _muted ? 0 : _volume;
        }
    }

    private void SetState(MediaPlayerState state)
    {
        if (_state == state)
        {
            return;
        }

        _state = state;
        if (state == MediaPlayerState.Playing && !DesignMode)
        {
            _positionTimer.Interval = _positionInterval;
            _positionTimer.Start();
        }
        else
        {
            _positionTimer.Stop();
        }

        UpdateCaptionTimer();
        OnStateChanged(EventArgs.Empty);
        UpdateSession();
    }

    private void PollPosition() => RaisePositionChanged(force: false);

    /// <summary>Raises PositionChanged when the position moved (now, or throttled while playing). Tests call it.</summary>
    internal void RaisePositionChanged(bool force)
    {
        if (!force && Environment.TickCount64 - _lastPositionTicks < _positionInterval - 5)
        {
            return;
        }

        TimeSpan position = Position;
        if (position == _lastReportedPosition)
        {
            return;
        }

        _lastReportedPosition = position;
        _lastPositionTicks = Environment.TickCount64;
        OnPositionChanged(EventArgs.Empty);
    }

    private void Post(int generation, Action action)
    {
        void Run()
        {
            if ((generation < 0 || generation == _shared.Generation) && !IsDisposed)
            {
                action();
            }
        }

        if (_context is { } context)
        {
            context.Post(static state => ((Action)state!)(), (Action)Run);
        }
        else
        {
            NTDispatcher.Post(Run);
        }
    }

    private void HandleOpened()
    {
        if (_player is null)
        {
            return;
        }

        _opened = true;
        ApplyVolume();
        _player.Balance = _balance;
        if (_playRequested)
        {
            _player.Rate = _speed;
            SetState(MediaPlayerState.Playing);
        }
        else
        {
            _player.Rate = 0;
            SetState(MediaPlayerState.Paused);
        }

        SyncBackendTracks();
        HandleMetadata();
        OnMediaOpened(EventArgs.Empty);
        UpdateSession();
        RaisePositionChanged(force: true);
        UpdateCaptions();
        if (_player?.CurrentFrame is not null)
        {
            OnFrameAvailable(EventArgs.Empty);
        }
    }

    private void HandleEnded()
    {
        if (_player is null || !_opened)
        {
            return;
        }

        if (_loop)
        {
            RaisePositionChanged(force: true);
            OnMediaEnded(EventArgs.Empty);
            if (_loop && _player is not null && _opened && _state == MediaPlayerState.Playing)
            {
                _player.Position = TimeSpan.Zero;
                _player.Rate = _speed;
                RaisePositionChanged(force: true);
            }

            return;
        }

        _playRequested = false;
        _player.Rate = 0;
        SetState(MediaPlayerState.Ended);
        RaisePositionChanged(force: true);
        OnMediaEnded(EventArgs.Empty);
    }

    private void HandleFailed(PlatformMediaFailure failure, string message)
    {
        _opened = false;
        _playRequested = false;
        string where = _sourceUri?.IsFile == true ? _sourceUri.LocalPath : _sourceUri?.ToString() ?? string.Empty;
        _lastError = failure switch
        {
            PlatformMediaFailure.NotFound => new FileNotFoundException(message, where),
            PlatformMediaFailure.UnsupportedFormat or PlatformMediaFailure.NoBackend => new NotSupportedException(message),
            PlatformMediaFailure.DownloadFailed => new IOException(message),
            _ => new InvalidOperationException(message),
        };
        SetState(MediaPlayerState.Failed);
        OnMediaFailed(new MediaFailedEventArgs(_lastError));
    }

    private void HandleFrame()
    {
        Interlocked.Exchange(ref _shared.FramePending, 0);
        if (!_opened)
        {
            return;
        }

        OnFrameAvailable(EventArgs.Empty);
        if (_state == MediaPlayerState.Playing)
        {
            RaisePositionChanged(force: false);
        }

        // Also after a seek while paused: backends that seek asynchronously know the new position with its frame.
        if (_captionTracks.Selected is not null)
        {
            UpdateCaptions();
        }
    }

    /// <summary>State read by the backend's threads (not on the MarshalByRefObject component).</summary>
    private sealed class Shared
    {
        public int Generation;
        public int FramePending;
    }

    /// <summary>Receives the backend's notifications (any thread) and posts them to the player's thread.</summary>
    private sealed class Client : IPlatformMediaPlayerClient
    {
        private readonly WeakReference<MediaPlayer> _owner;

        internal Client(MediaPlayer owner) => _owner = new(owner);

        private void Post(Action<MediaPlayer> action)
        {
            if (_owner.TryGetTarget(out MediaPlayer? owner))
            {
                int generation = Volatile.Read(ref owner._shared.Generation);
                owner.Post(generation, () => action(owner));
            }
        }

        public void OnOpened() => Post(static p => p.HandleOpened());

        public void OnFailed(PlatformMediaFailure failure, string message) => Post(p => p.HandleFailed(failure, message));

        public void OnEnded() => Post(static p => p.HandleEnded());

        public void OnBufferingStarted() => Post(static p => p.OnBufferingStarted(EventArgs.Empty));

        public void OnBufferingEnded() => Post(static p => p.OnBufferingEnded(EventArgs.Empty));

        public void OnScriptCommand(string parameterType, string parameterValue)
            => Post(p => p.OnScriptCommand(new MediaScriptCommandEventArgs(parameterType, parameterValue)));

        public void OnTracksChanged() => Post(static p => p.SyncBackendTracks());

        public void OnMetadataChanged() => Post(static p => p.HandleMetadata());

        public void OnPictureInPictureChanged(bool active) => Post(p => p.HandlePictureInPicture(active));

        public void OnTimedText(string trackId, TimeSpan start, TimeSpan? end, string text)
            => Post(p => p.HandleTimedText(trackId, start, end, text));

        public void OnNewFrame()
        {
            // Coalesced: one pending notification at a time, whatever the generation (HandleFrame clears the flag).
            if (_owner.TryGetTarget(out MediaPlayer? owner) && Interlocked.Exchange(ref owner._shared.FramePending, 1) == 0)
            {
                owner.Post(-1, owner.HandleFrame);
            }
        }
    }

    private static Uri ToUri(string source)
    {
        if (Path.IsPathRooted(source) && !source.Contains("://", StringComparison.Ordinal))
        {
            return new Uri(Path.GetFullPath(source));
        }

        if (Uri.TryCreate(source, UriKind.Absolute, out Uri? uri) && (uri.Scheme.Length > 1 || !OperatingSystem.IsWindows()))
        {
            return uri;
        }

        return new Uri(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, source)));
    }
}
