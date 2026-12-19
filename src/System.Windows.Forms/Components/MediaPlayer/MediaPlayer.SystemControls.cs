// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>Metadata and the system's media controls (docs/MEDIA.md, System media controls).</summary>
public partial class MediaPlayer
{
    private static readonly object s_metadataChangedEvent = new();
    private static readonly object s_mediaCommandEvent = new();

    private bool _systemControls;
    private IPlatformMediaSession? _session;
    private MediaMetadata? _userMetadata;
    private PlatformMediaMetadata? _mediaMetadata;
    private MediaMetadata? _metadata;
    private Image? _mediaArtwork;
    private Image? _encodedArtworkSource;
    private byte[]? _encodedArtwork;
    private bool _canGoNext;
    private bool _canGoPrevious;
    private bool _sessionFailed;

    /// <summary>Occurs when <see cref="Metadata"/> changes (set, or read from the media).</summary>
    [Category("Property Changed"), Description("Occurs when the metadata changes.")]
    public event EventHandler? MetadataChanged
    {
        add => Events.AddHandler(s_metadataChangedEvent, value);
        remove => Events.RemoveHandler(s_metadataChangedEvent, value);
    }

    /// <summary>
    ///  Occurs when the system's media controls send a command (<see cref="SystemMediaControls"/>): a media key, a
    ///  button of the Windows overlay, the lock screen, a Bluetooth headset, an MPRIS client. Unless the handler sets
    ///  <see cref="MediaCommandEventArgs.Handled"/>, play, pause, stop and seek act on the player; next and previous are
    ///  for the application.
    /// </summary>
    [Category("Action"), Description("Occurs when the system's media controls send a command.")]
    public event EventHandler<MediaCommandEventArgs>? MediaCommand
    {
        add => Events.AddHandler(s_mediaCommandEvent, value);
        remove => Events.RemoveHandler(s_mediaCommandEvent, value);
    }

    /// <summary>Raises <see cref="MetadataChanged"/>.</summary>
    protected virtual void OnMetadataChanged(EventArgs e) => (Events[s_metadataChangedEvent] as EventHandler)?.Invoke(this, e);

    /// <summary>Raises <see cref="MediaCommand"/>.</summary>
    protected virtual void OnMediaCommand(MediaCommandEventArgs e) => (Events[s_mediaCommandEvent] as EventHandler<MediaCommandEventArgs>)?.Invoke(this, e);

    /// <summary>
    ///  Gets or sets whether the media shows in the system's media controls and takes their commands (Windows: the
    ///  media overlay and the media keys; macOS and iOS: Now Playing and the remote commands; Linux: MPRIS; Android: a
    ///  media session with its notification). The default is <see langword="false"/>; the own player of a
    ///  <see cref="MediaPlayerView"/> has it on.
    /// </summary>
    [Category("Behavior"), DefaultValue(false), Description("Whether the media shows in the system's media controls.")]
    public bool SystemMediaControls
    {
        get => _systemControls;
        set
        {
            if (_systemControls != value)
            {
                _systemControls = value;
                UpdateSession();
            }
        }
    }

    /// <summary>
    ///  Gets or sets the metadata shown by the system's media controls: what is set here, completed by the metadata of
    ///  the media where the backend reads it (title, artist, album, cover), and the file name as the title otherwise.
    ///  Setting <see langword="null"/> goes back to the media's.
    /// </summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [AllowNull]
    public MediaMetadata Metadata
    {
        get => _metadata ??= MergeMetadata();
        set
        {
            _userMetadata = value;
            MetadataUpdated();
        }
    }

    /// <summary>Gets or sets whether the system's media controls enable their next button (<see cref="MediaCommand"/> with <see cref="Forms.MediaCommand.Next"/>).</summary>
    [Category("Behavior"), DefaultValue(false), Description("Whether the system's media controls enable their next button.")]
    public bool CanGoNext
    {
        get => _canGoNext;
        set
        {
            _canGoNext = value;
            UpdateSession();
        }
    }

    /// <summary>Gets or sets whether the system's media controls enable their previous button.</summary>
    [Category("Behavior"), DefaultValue(false), Description("Whether the system's media controls enable their previous button.")]
    public bool CanGoPrevious
    {
        get => _canGoPrevious;
        set
        {
            _canGoPrevious = value;
            UpdateSession();
        }
    }

    /// <summary>Whether the backend shows the video in a picture-in-picture window of its own (AVKit).</summary>
    internal bool NTNativePictureInPictureSupported
    {
        get
        {
            try
            {
                return _opened && _player is { IsPictureInPictureSupported: true };
            }
            catch (Exception ex) when (!ex.IsCriticalException())
            {
                return false;
            }
        }
    }

    /// <summary>Starts the backend's picture in picture.</summary>
    internal bool NTStartNativePictureInPicture(IPlatformWindow? window)
    {
        try
        {
            return _player?.StartPictureInPicture(window) == true;
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            Trace.WriteLine("WinForms-NT media: picture in picture: " + ex.Message);
            return false;
        }
    }

    /// <summary>Stops the backend's picture in picture.</summary>
    internal void NTStopNativePictureInPicture()
    {
        try
        {
            _player?.StopPictureInPicture();
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            Trace.WriteLine("WinForms-NT media: picture in picture: " + ex.Message);
        }
    }

    /// <summary>The backend's picture in picture started (true) or stopped (on the player's thread).</summary>
    internal event Action<bool>? NTPictureInPictureChanged;

    private void HandlePictureInPicture(bool active) => NTPictureInPictureChanged?.Invoke(active);

    /// <summary>The system media controls of this player (tests); <see langword="null"/>: the platform's.</summary>
    internal IPlatformSystemMediaControls? NTSystemMediaControls { get; set; }

    /// <summary>The window of the player for the system's controls (a view sets it to its form's).</summary>
    internal Func<IPlatformWindow?>? NTWindowProvider { get; set; }

    /// <summary>The session in the system's controls, or <see langword="null"/> (tests).</summary>
    internal IPlatformMediaSession? NTSession => _session;

    private MediaMetadata MergeMetadata()
    {
        PlatformMediaMetadata? media = _mediaMetadata;
        if (_mediaArtwork is null && media?.Artwork is { Length: > 0 } bytes)
        {
            try
            {
                _mediaArtwork = Image.FromStream(new MemoryStream(bytes));
            }
            catch (Exception ex) when (ex is ArgumentException or OutOfMemoryException or NotSupportedException or IOException)
            {
                Trace.WriteLine("WinForms-NT media: the cover of the media could not be read: " + ex.Message);
            }
        }

        string? fileTitle = _sourceUri is { } uri ? Path.GetFileNameWithoutExtension(uri.IsFile ? uri.LocalPath : Uri.UnescapeDataString(uri.AbsolutePath)) : null;
        if (string.IsNullOrEmpty(fileTitle) && _sourceUri is { IsFile: false } host)
        {
            fileTitle = host.Host;
        }
        return new MediaMetadata
        {
            Title = _userMetadata?.Title ?? media?.Title ?? (string.IsNullOrEmpty(fileTitle) ? null : fileTitle),
            Artist = _userMetadata?.Artist ?? media?.Artist,
            Album = _userMetadata?.Album ?? media?.Album,
            Artwork = _userMetadata?.Artwork ?? _mediaArtwork,
        };
    }

    private void MetadataUpdated()
    {
        _metadata = null;
        OnMetadataChanged(EventArgs.Empty);
        UpdateSession();
    }

    /// <summary>The backend read the metadata of the media.</summary>
    private void HandleMetadata()
    {
        PlatformMediaMetadata? metadata;
        try
        {
            metadata = _player?.Metadata;
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            Trace.WriteLine("WinForms-NT media: " + ex.Message);
            return;
        }

        if (metadata == _mediaMetadata)
        {
            return;
        }

        _mediaMetadata = metadata;
        _mediaArtwork?.Dispose();
        _mediaArtwork = null;
        MetadataUpdated();
    }

    /// <summary>Forgets the metadata of the previous media (open, close).</summary>
    private void ResetMediaMetadata()
    {
        _sessionFailed = false;
        bool had = _mediaMetadata is not null || _metadata is not null;
        _mediaMetadata = null;
        _mediaArtwork?.Dispose();
        _mediaArtwork = null;
        _metadata = null;
        if (had)
        {
            OnMetadataChanged(EventArgs.Empty);
        }
    }

    /// <summary>Creates, updates or removes the session of the system's media controls for the current state.</summary>
    internal void UpdateSession()
    {
        bool wanted = _systemControls && !DesignMode && !IsDisposed && _state is not (MediaPlayerState.Closed or MediaPlayerState.Failed);
        if (!wanted)
        {
            EndSession();
            return;
        }

        if (_session is null)
        {
            IPlatformSystemMediaControls? controls = NTSystemMediaControls ?? NTPlatform.Current.SystemMediaControls;
            if (controls is null || _sessionFailed)
            {
                return;
            }

            try
            {
                _session = controls.CreateSession(new SessionClient(this), NTWindowProvider?.Invoke() ?? ActiveWindow());
            }
            catch (Exception ex) when (!ex.IsCriticalException())
            {
                // Not again for this media (no session bus, no window).
                _sessionFailed = true;
                Trace.WriteLine("WinForms-NT media: the system's media controls are not available: " + ex.Message);
                return;
            }
        }

        MediaMetadata metadata = Metadata;
        PlatformMediaSessionState state = new()
        {
            Status = _state switch
            {
                MediaPlayerState.Playing => PlatformMediaPlaybackStatus.Playing,
                MediaPlayerState.Paused or MediaPlayerState.Opening => PlatformMediaPlaybackStatus.Paused,
                _ => PlatformMediaPlaybackStatus.Stopped,
            },
            IsVideo = HasVideo,
            Title = metadata.Title,
            Artist = metadata.Artist,
            Album = metadata.Album,
            Artwork = EncodeArtwork(metadata.Artwork),
            Position = Position,
            Timestamp = Environment.TickCount64,
            Duration = NaturalDuration,
            Rate = _state == MediaPlayerState.Playing ? _speed : 0,
            CanSeek = CanSeek,
            CanPause = _opened ? CanPause : true,
            CanGoNext = _canGoNext,
            CanGoPrevious = _canGoPrevious,
            Volume = _muted ? 0 : _volume,
        };

        try
        {
            _session.Update(state);
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            Trace.WriteLine("WinForms-NT media: the system's media controls failed: " + ex.Message);
        }
    }

    private void EndSession()
    {
        IPlatformMediaSession? session = _session;
        _session = null;
        if (session is not null)
        {
            try
            {
                session.Dispose();
            }
            catch (Exception ex) when (!ex.IsCriticalException())
            {
                Trace.WriteLine("WinForms-NT media: " + ex.Message);
            }
        }
    }

    /// <summary>The cover as encoded bytes (the media's own bytes, or the image set encoded as PNG once).</summary>
    private byte[]? EncodeArtwork(Image? artwork)
    {
        if (artwork is null)
        {
            return null;
        }

        if (ReferenceEquals(artwork, _mediaArtwork) && _mediaMetadata?.Artwork is { } bytes)
        {
            return bytes;
        }

        if (!ReferenceEquals(artwork, _encodedArtworkSource))
        {
            try
            {
                using MemoryStream png = new();
                artwork.Save(png, ImageFormat.Png);
                _encodedArtwork = png.ToArray();
            }
            catch (Exception ex) when (ex is ArgumentException or ExternalException or InvalidOperationException)
            {
                Trace.WriteLine("WinForms-NT media: the cover could not be encoded: " + ex.Message);
                _encodedArtwork = null;
            }

            _encodedArtworkSource = artwork;
        }

        return _encodedArtwork;
    }

    private static IPlatformWindow? ActiveWindow()
    {
        Form? form = Form.ActiveForm;
        if (form is null)
        {
            FormCollection forms = Application.OpenForms;
            form = forms.Count > 0 ? forms[0] : null;
        }

        return form?.NTOwnWindow?.Window;
    }

    /// <summary>A command of the system's controls, on the player's thread.</summary>
    private void HandleSessionCommand(PlatformMediaCommand command, TimeSpan position)
    {
        MediaCommand kind = command switch
        {
            PlatformMediaCommand.Play => Forms.MediaCommand.Play,
            PlatformMediaCommand.Pause => Forms.MediaCommand.Pause,
            PlatformMediaCommand.TogglePlayPause => Forms.MediaCommand.TogglePlayPause,
            PlatformMediaCommand.Stop => Forms.MediaCommand.Stop,
            PlatformMediaCommand.Next => Forms.MediaCommand.Next,
            PlatformMediaCommand.Previous => Forms.MediaCommand.Previous,
            _ => Forms.MediaCommand.Seek,
        };
        TimeSpan target = command == PlatformMediaCommand.SeekBy ? Position + position : position;
        MediaCommandEventArgs e = new(kind, target);
        OnMediaCommand(e);
        if (e.Handled)
        {
            return;
        }

        switch (kind)
        {
            case Forms.MediaCommand.Play:
                Play();
                break;
            case Forms.MediaCommand.Pause:
                Pause();
                break;
            case Forms.MediaCommand.TogglePlayPause:
                TogglePlayPause();
                break;
            case Forms.MediaCommand.Stop:
                Stop();
                break;
            case Forms.MediaCommand.Seek:
                Position = target;
                break;
        }

        UpdateSession();
    }

    /// <summary>Receives the session's commands (any thread) and posts them to the player's thread.</summary>
    private sealed class SessionClient : IPlatformMediaSessionClient
    {
        private readonly WeakReference<MediaPlayer> _owner;

        internal SessionClient(MediaPlayer owner) => _owner = new(owner);

        public void OnCommand(PlatformMediaCommand command, TimeSpan position)
        {
            if (_owner.TryGetTarget(out MediaPlayer? owner))
            {
                owner.Post(-1, () => owner.HandleSessionCommand(command, position));
            }
        }
    }
}

/// <summary>A command of the system's media controls (<see cref="MediaPlayer.MediaCommand"/>).</summary>
public enum MediaCommand
{
    /// <summary>Play.</summary>
    Play,

    /// <summary>Pause.</summary>
    Pause,

    /// <summary>Play or pause.</summary>
    TogglePlayPause,

    /// <summary>Stop.</summary>
    Stop,

    /// <summary>The next item (the application decides what it is).</summary>
    Next,

    /// <summary>The previous item.</summary>
    Previous,

    /// <summary>Seek to <see cref="MediaCommandEventArgs.Position"/>.</summary>
    Seek,
}

/// <summary>Provides data for <see cref="MediaPlayer.MediaCommand"/>.</summary>
public class MediaCommandEventArgs : EventArgs
{
    /// <summary>Initializes a new instance of the <see cref="MediaCommandEventArgs"/> class.</summary>
    public MediaCommandEventArgs(MediaCommand command, TimeSpan position)
    {
        Command = command;
        Position = position;
    }

    /// <summary>Gets the command.</summary>
    public MediaCommand Command { get; }

    /// <summary>Gets the position to seek to (<see cref="MediaCommand.Seek"/>).</summary>
    public TimeSpan Position { get; }

    /// <summary>Gets or sets whether the handler carried the command out (the player then does nothing).</summary>
    public bool Handled { get; set; }
}

/// <summary>What the system's media controls show about the media (<see cref="MediaPlayer.Metadata"/>).</summary>
public sealed class MediaMetadata
{
    /// <summary>Gets the title.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the artist.</summary>
    public string? Artist { get; init; }

    /// <summary>Gets the album.</summary>
    public string? Album { get; init; }

    /// <summary>Gets the cover (the player does not dispose an image set by the application).</summary>
    public Image? Artwork { get; init; }

    /// <inheritdoc/>
    public override string ToString() => string.Join(" - ", new[] { Artist, Title, Album }.Where(static s => !string.IsNullOrEmpty(s)));
}
