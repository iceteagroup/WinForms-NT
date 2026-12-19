// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

/// <summary>The playback state of a <see cref="MediaPlayer"/>.</summary>
public enum MediaPlayerState
{
    /// <summary>No media is open.</summary>
    Closed,

    /// <summary>The media is being opened (<see cref="MediaPlayer.MediaOpened"/> or <see cref="MediaPlayer.MediaFailed"/> follows).</summary>
    Opening,

    /// <summary>The media is open and paused.</summary>
    Paused,

    /// <summary>The media is playing.</summary>
    Playing,

    /// <summary>Playback was stopped: the position is back at the start.</summary>
    Stopped,

    /// <summary>Playback reached the end (without <see cref="MediaPlayer.Loop"/>).</summary>
    Ended,

    /// <summary>Opening or playing the media failed (<see cref="MediaPlayer.LastError"/>).</summary>
    Failed,
}

/// <summary>Provides data for <see cref="MediaPlayer.MediaFailed"/>.</summary>
public class MediaFailedEventArgs : EventArgs
{
    /// <summary>Initializes a new instance of the <see cref="MediaFailedEventArgs"/> class.</summary>
    public MediaFailedEventArgs(Exception errorException)
    {
        ArgumentNullException.ThrowIfNull(errorException);
        ErrorException = errorException;
    }

    /// <summary>
    ///  Gets the error: a <see cref="FileNotFoundException"/> (the file or URL was not found), a
    ///  <see cref="NotSupportedException"/> (an unsupported format or codec, or no media framework on the system), an
    ///  <see cref="IOException"/> (a download failed) or an <see cref="InvalidOperationException"/> (other errors).
    /// </summary>
    public Exception ErrorException { get; }
}

/// <summary>Provides data for <see cref="MediaPlayer.ScriptCommand"/>.</summary>
public class MediaScriptCommandEventArgs : EventArgs
{
    /// <summary>Initializes a new instance of the <see cref="MediaScriptCommandEventArgs"/> class.</summary>
    public MediaScriptCommandEventArgs(string parameterType, string parameterValue)
    {
        ParameterType = parameterType ?? string.Empty;
        ParameterValue = parameterValue ?? string.Empty;
    }

    /// <summary>Gets the type of the script command (for example "caption" or "url").</summary>
    public string ParameterType { get; }

    /// <summary>Gets the value of the script command.</summary>
    public string ParameterValue { get; }
}

/// <summary>How <see cref="MediaPlayerView"/> fits the video into its area.</summary>
public enum MediaStretch
{
    /// <summary>The video keeps its natural size, centered (clipped when larger than the area).</summary>
    None,

    /// <summary>The video fills the area; its aspect ratio is not kept.</summary>
    Fill,

    /// <summary>The video is as large as fits with its aspect ratio kept; the rest is letterboxed with the back color.</summary>
    Uniform,

    /// <summary>The video covers the area with its aspect ratio kept; what goes beyond the area is cropped.</summary>
    UniformToFill,
}
