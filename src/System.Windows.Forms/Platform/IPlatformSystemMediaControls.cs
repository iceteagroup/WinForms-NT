// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform;

/// <summary>
///  The system's media controls (docs/MEDIA.md, System media controls): the media keys and the overlay of Windows
///  (SystemMediaTransportControls), the Now Playing widget and remote commands of macOS and iOS (MPNowPlayingInfoCenter,
///  MPRemoteCommandCenter), MPRIS on Linux desktops, a MediaSession with its notification on Android.
///  <see cref="IPlatform.SystemMediaControls"/> gives the platform's.
/// </summary>
public interface IPlatformSystemMediaControls
{
    /// <summary>
    ///  Creates a session for one player: the system shows its state and sends it commands. <paramref name="window"/> is
    ///  the window of the player (Windows ties the controls to a window), or null.
    /// </summary>
    IPlatformMediaSession CreateSession(IPlatformMediaSessionClient client, IPlatformWindow? window);
}

/// <summary>One player's entry in the system's media controls. Called on the UI thread.</summary>
public interface IPlatformMediaSession : IDisposable
{
    /// <summary>Shows a new state (playback status, metadata, timeline, enabled buttons).</summary>
    void Update(PlatformMediaSessionState state);
}

/// <summary>Receives the commands of the system's media controls, on any thread.</summary>
public interface IPlatformMediaSessionClient
{
    /// <summary>A command: <paramref name="position"/> is the position of <see cref="PlatformMediaCommand.SeekTo"/>, the offset of <see cref="PlatformMediaCommand.SeekBy"/>.</summary>
    void OnCommand(PlatformMediaCommand command, TimeSpan position);
}

/// <summary>A command of the system's media controls.</summary>
public enum PlatformMediaCommand
{
    /// <summary>Play.</summary>
    Play,

    /// <summary>Pause.</summary>
    Pause,

    /// <summary>Play or pause.</summary>
    TogglePlayPause,

    /// <summary>Stop.</summary>
    Stop,

    /// <summary>The next item.</summary>
    Next,

    /// <summary>The previous item.</summary>
    Previous,

    /// <summary>Seek to a position.</summary>
    SeekTo,

    /// <summary>Seek by an offset (negative: back).</summary>
    SeekBy,
}

/// <summary>The playback status shown by the system.</summary>
public enum PlatformMediaPlaybackStatus
{
    /// <summary>Nothing open.</summary>
    Closed,

    /// <summary>Stopped (or ended).</summary>
    Stopped,

    /// <summary>Paused.</summary>
    Paused,

    /// <summary>Playing.</summary>
    Playing,
}

/// <summary>What a media session shows.</summary>
public sealed record PlatformMediaSessionState
{
    /// <summary>Gets the playback status.</summary>
    public PlatformMediaPlaybackStatus Status { get; init; }

    /// <summary>Gets whether the media has video (Windows shows video and music differently).</summary>
    public bool IsVideo { get; init; }

    /// <summary>Gets the title, or null.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the artist, or null.</summary>
    public string? Artist { get; init; }

    /// <summary>Gets the album, or null.</summary>
    public string? Album { get; init; }

    /// <summary>Gets the artwork as PNG bytes, or null.</summary>
    public byte[]? Artwork { get; init; }

    /// <summary>Gets the position at <see cref="Timestamp"/>.</summary>
    public TimeSpan Position { get; init; }

    /// <summary>Gets <see cref="Environment.TickCount64"/> when <see cref="Position"/> was read (the position moves with <see cref="Rate"/> from there).</summary>
    public long Timestamp { get; init; }

    /// <summary>Gets the duration, or null (unknown, live).</summary>
    public TimeSpan? Duration { get; init; }

    /// <summary>Gets the playback rate (the speed while playing, 0 otherwise).</summary>
    public double Rate { get; init; }

    /// <summary>Gets whether seeking is possible.</summary>
    public bool CanSeek { get; init; }

    /// <summary>Gets whether pausing is possible.</summary>
    public bool CanPause { get; init; } = true;

    /// <summary>Gets whether the next button is enabled.</summary>
    public bool CanGoNext { get; init; }

    /// <summary>Gets whether the previous button is enabled.</summary>
    public bool CanGoPrevious { get; init; }

    /// <summary>Gets the volume, from 0 to 1.</summary>
    public double Volume { get; init; } = 1;

    /// <summary>Gets the position extrapolated to now (by the rate since <see cref="Timestamp"/>), clamped to the duration.</summary>
    public TimeSpan CurrentPosition
    {
        get
        {
            TimeSpan position = Status == PlatformMediaPlaybackStatus.Playing
                ? Position + TimeSpan.FromMilliseconds((Environment.TickCount64 - Timestamp) * Rate)
                : Position;
            return Duration is { } d && position > d ? d : position < TimeSpan.Zero ? TimeSpan.Zero : position;
        }
    }
}

/// <summary>
///  The picture-in-picture mode of the application's window (<see cref="IPlatform.PictureInPicture"/>; Android: the
///  activity becomes a small window that shows only the video). Called on the UI thread.
/// </summary>
public interface IPlatformPictureInPicture
{
    /// <summary>Gets whether the window can go into picture in picture (the system and the application allow it).</summary>
    bool IsSupported { get; }

    /// <summary>Gets whether the window is in picture in picture.</summary>
    bool IsActive { get; }

    /// <summary>Puts the window into picture in picture with the aspect ratio <paramref name="aspectRatio"/>; returns false when it cannot.</summary>
    bool Enter(System.Drawing.Size aspectRatio);

    /// <summary>Occurs (on the UI thread) when the window goes into or leaves picture in picture (also by the user).</summary>
    event Action<bool>? Changed;
}

/// <summary>Metadata of the media from the backend (<see cref="IPlatformMediaPlayer.Metadata"/>).</summary>
/// <param name="Title">The title, or null.</param>
/// <param name="Artist">The artist, or null.</param>
/// <param name="Album">The album, or null.</param>
/// <param name="Artwork">An encoded image (PNG, JPEG) of the cover, or null.</param>
public sealed record PlatformMediaMetadata(string? Title, string? Artist, string? Album, byte[]? Artwork);
