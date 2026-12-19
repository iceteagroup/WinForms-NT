// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform;

/// <summary>
///  Audio and video playback (docs/MEDIA.md): what <see cref="MediaPlayer"/> and <see cref="MediaPlayerView"/> play
///  through. The decoders are the system's (Media Foundation on Windows, GStreamer on Linux, AVFoundation on macOS and
///  iOS, <c>android.media.MediaPlayer</c> on Android); WinForms-NT draws the decoded frames itself.
/// </summary>
/// <remarks>
///  Ported from WPF-NT's <c>IPlatformMedia</c>. The name differs because <see cref="IPlatformMedia"/> is the photo and
///  video picker module of <see cref="Devices.Device.Media"/>.
/// </remarks>
public interface IPlatformMediaPlayback
{
    /// <summary>Gets the name of the backend, such as "GStreamer".</summary>
    string Name { get; }

    /// <summary>Creates a player. Its notifications go to <paramref name="client"/>, on any thread.</summary>
    IPlatformMediaPlayer CreatePlayer(IPlatformMediaPlayerClient client);
}

/// <summary>
///  One media pipeline. Called on the UI thread that owns the <see cref="MediaPlayer"/>; implementations decode on
///  threads of their own and report through <see cref="IPlatformMediaPlayerClient"/>.
/// </summary>
/// <remarks>
///  A player starts paused: <see cref="Open"/> loads the media and prerolls it (the first video frame becomes
///  <see cref="CurrentFrame"/>), then reports <see cref="IPlatformMediaPlayerClient.OnOpened"/>. Playback runs while
///  <see cref="Rate"/> is above zero.
/// </remarks>
public interface IPlatformMediaPlayer : IDisposable
{
    /// <summary>
    ///  Opens media: an absolute URI (<c>file</c>, <c>http</c>, <c>https</c>, or a scheme the backend knows). Replaces
    ///  what was open. Failures are reported through <see cref="IPlatformMediaPlayerClient.OnFailed"/>.
    /// </summary>
    void Open(Uri source);

    /// <summary>
    ///  Gets whether the player reads media from a stream (<see cref="OpenStream"/>). Default: false (MediaPlayer
    ///  copies the stream to a temporary file and opens that).
    /// </summary>
    bool CanOpenStream => false;

    /// <summary>
    ///  Opens media from a seekable stream, read from the backend's threads through <see cref="PlatformMediaStream.ReadAt"/>
    ///  (GStreamer: appsrc; Media Foundation: an IMFByteStream; AVFoundation: an AVAssetResourceLoader delegate; Android:
    ///  a MediaDataSource). Reports as <see cref="Open"/> does.
    /// </summary>
    void OpenStream(PlatformMediaStream stream) => throw new NotSupportedException("This media backend does not read streams.");

    /// <summary>Closes the media (the player can open other media afterwards).</summary>
    void Close();

    /// <summary>Gets or sets the playback rate: 0 pauses, 1 is normal speed.</summary>
    double Rate { get; set; }

    /// <summary>Gets or sets the position (setting it seeks).</summary>
    TimeSpan Position { get; set; }

    /// <summary>Gets the duration, or null when unknown (not opened, or a live stream).</summary>
    TimeSpan? Duration { get; }

    /// <summary>Gets or sets the volume, from 0 to 1 (linear).</summary>
    double Volume { get; set; }

    /// <summary>Gets or sets the balance, from -1 (left) to 1 (right).</summary>
    double Balance { get; set; }

    /// <summary>
    ///  Gets or sets whether seeking while paused updates the frame. Backends that always show the frame of a seek may
    ///  ignore it.
    /// </summary>
    bool IsScrubbingEnabled { get; set; }

    /// <summary>Gets whether the media has audio.</summary>
    bool HasAudio { get; }

    /// <summary>Gets whether the media has video.</summary>
    bool HasVideo { get; }

    /// <summary>Gets the video's width in pixels (square pixels), or 0.</summary>
    int NaturalWidth { get; }

    /// <summary>Gets the video's height in pixels, or 0.</summary>
    int NaturalHeight { get; }

    /// <summary>Gets whether the player is buffering (network media).</summary>
    bool IsBuffering { get; }

    /// <summary>Gets the buffering progress, from 0 to 1.</summary>
    double BufferingProgress { get; }

    /// <summary>Gets the download progress, from 0 to 1 (1 for local files).</summary>
    double DownloadProgress { get; }

    /// <summary>Gets whether the media can be paused (false for some live streams).</summary>
    bool CanPause { get; }

    /// <summary>Gets the current video frame, or null (audio only, or nothing decoded yet). Any thread.</summary>
    PlatformVideoFrame? CurrentFrame { get; }

    /// <summary>
    ///  Gets the audio, video and text streams of the open media, where the backend exposes them (default: none).
    ///  Changes are reported through <see cref="IPlatformMediaPlayerClient.OnTracksChanged"/>.
    /// </summary>
    IReadOnlyList<PlatformMediaTrack> Tracks => Array.Empty<PlatformMediaTrack>();

    /// <summary>
    ///  Selects the track <paramref name="id"/> of a kind (<see cref="Tracks"/>); <see langword="null"/> selects none
    ///  (text tracks: no embedded captions). Cues of the selected text track are reported through
    ///  <see cref="IPlatformMediaPlayerClient.OnTimedText"/>. Default: nothing.
    /// </summary>
    void SelectTrack(PlatformMediaTrackKind kind, string? id)
    {
    }

    /// <summary>
    ///  Gets the metadata of the media (title, artist, album, cover), where the backend reads it, or null. Changes are
    ///  reported through <see cref="IPlatformMediaPlayerClient.OnMetadataChanged"/>.
    /// </summary>
    PlatformMediaMetadata? Metadata => null;

    /// <summary>Gets whether the media framework shows the video in a picture-in-picture window of its own (AVKit). Default: false.</summary>
    bool IsPictureInPictureSupported => false;

    /// <summary>
    ///  Starts the framework's picture in picture for the video of the window <paramref name="window"/>; returns false
    ///  when it cannot. The start and the stop (also by the user) are reported through
    ///  <see cref="IPlatformMediaPlayerClient.OnPictureInPictureChanged"/>.
    /// </summary>
    bool StartPictureInPicture(IPlatformWindow? window) => false;

    /// <summary>Stops the framework's picture in picture.</summary>
    void StopPictureInPicture()
    {
    }
}

/// <summary>Receives a player's notifications, on any thread.</summary>
public interface IPlatformMediaPlayerClient
{
    /// <summary>The media is open and prerolled: duration, size and streams are known.</summary>
    void OnOpened();

    /// <summary>Opening or playing failed.</summary>
    void OnFailed(PlatformMediaFailure failure, string message);

    /// <summary>Playback reached the end.</summary>
    void OnEnded();

    /// <summary>Buffering started (network media).</summary>
    void OnBufferingStarted();

    /// <summary>Buffering ended.</summary>
    void OnBufferingEnded();

    /// <summary>A script command embedded in the media (markers, captions), where the backend reports them.</summary>
    void OnScriptCommand(string parameterType, string parameterValue);

    /// <summary>A new video frame is available (<see cref="IPlatformMediaPlayer.CurrentFrame"/>).</summary>
    void OnNewFrame();

    /// <summary>The tracks changed (<see cref="IPlatformMediaPlayer.Tracks"/>: streams found, a selection changed).</summary>
    void OnTracksChanged()
    {
    }

    /// <summary>
    ///  A cue of the selected text track: <paramref name="text"/> (plain text, or Pango/WebVTT-style markup with
    ///  <c>&lt;b&gt;</c>, <c>&lt;i&gt;</c>, <c>&lt;u&gt;</c> and the XML entities) shows from <paramref name="start"/>
    ///  to <paramref name="end"/> (media time); a <see langword="null"/> end shows it until the next cue. An empty text
    ///  ends the cues shown at <paramref name="start"/>.
    /// </summary>
    void OnTimedText(string trackId, TimeSpan start, TimeSpan? end, string text)
    {
    }

    /// <summary>The metadata of the media was read or changed (<see cref="IPlatformMediaPlayer.Metadata"/>).</summary>
    void OnMetadataChanged()
    {
    }

    /// <summary>The framework's picture in picture started or stopped (<see cref="IPlatformMediaPlayer.StartPictureInPicture"/>).</summary>
    void OnPictureInPictureChanged(bool active)
    {
    }
}

/// <summary>The kind of a <see cref="PlatformMediaTrack"/>.</summary>
public enum PlatformMediaTrackKind
{
    /// <summary>Audio.</summary>
    Audio,

    /// <summary>Video.</summary>
    Video,

    /// <summary>Text: subtitles or captions.</summary>
    Text,
}

/// <summary>A stream of the open media (<see cref="IPlatformMediaPlayer.Tracks"/>).</summary>
/// <param name="Id">An identifier, unique among the tracks of its kind (such as the stream index).</param>
/// <param name="Kind">The kind.</param>
/// <param name="Language">The language (BCP 47 or ISO 639-2), or null.</param>
/// <param name="Label">The title of the stream, or null.</param>
/// <param name="IsSelected">Whether the stream is selected (played; for text: its cues are reported).</param>
public sealed record PlatformMediaTrack(string Id, PlatformMediaTrackKind Kind, string? Language, string? Label, bool IsSelected);

/// <summary>Why media failed.</summary>
public enum PlatformMediaFailure
{
    /// <summary>Another error.</summary>
    Other,

    /// <summary>The file or URL was not found.</summary>
    NotFound,

    /// <summary>The format or a codec is not supported by the system's decoders.</summary>
    UnsupportedFormat,

    /// <summary>A download failed.</summary>
    DownloadFailed,

    /// <summary>The system has no media framework WinForms-NT can use (for example GStreamer is not installed).</summary>
    NoBackend,
}

/// <summary>
///  A decoded video frame: 32-bit BGRA pixels (opaque, so premultiplied as well), rows of <see cref="Width"/> pixels
///  without padding. Frames are immutable once published; the buffer of a pooled frame (<see cref="Pool"/>) is reused
///  for a later frame once it is neither the current frame nor held for drawing, so copy the pixels to keep them.
/// </summary>
public sealed class PlatformVideoFrame
{
    /// <summary>Initializes a new instance of the <see cref="PlatformVideoFrame"/> class.</summary>
    public PlatformVideoFrame(byte[] pixels, int width, int height, TimeSpan time, long sequence)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        if (width <= 0 || height <= 0 || pixels.Length < (long)width * height * 4)
        {
            throw new ArgumentException("The pixels do not cover the frame.", nameof(pixels));
        }

        Pixels = pixels;
        Width = width;
        Height = height;
        Time = time;
        Sequence = sequence;
    }

    /// <summary>Gets the BGRA pixels.</summary>
    public byte[] Pixels { get; }

    /// <summary>Gets the width in pixels.</summary>
    public int Width { get; }

    /// <summary>Gets the height in pixels.</summary>
    public int Height { get; }

    /// <summary>Gets the frame's presentation time.</summary>
    public TimeSpan Time { get; }

    /// <summary>Gets a number that grows with each frame a player publishes.</summary>
    public long Sequence { get; }

    /// <summary>Gets the pool of the frame's buffer (pinned memory that a bitmap can wrap), or null.</summary>
    public PlatformVideoFramePool? Pool { get; internal init; }
}
