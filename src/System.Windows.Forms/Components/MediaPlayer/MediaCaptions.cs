// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Text;

namespace System.Windows.Forms;

/// <summary>What a caption track holds.</summary>
public enum MediaCaptionKind
{
    /// <summary>Subtitles: a translation of the dialogue.</summary>
    Subtitles,

    /// <summary>Captions: the dialogue and the sounds, for viewers who cannot hear them.</summary>
    Captions,

    /// <summary>Descriptions of the video, for viewers who cannot see it.</summary>
    Descriptions,

    /// <summary>Chapter titles.</summary>
    Chapters,

    /// <summary>Data for the application (not shown).</summary>
    Metadata,
}

/// <summary>The alignment of the text of a <see cref="MediaCaptionCue"/> in its box (WebVTT <c>align</c>).</summary>
public enum MediaCaptionAlignment
{
    /// <summary>Centered (the default).</summary>
    Center,

    /// <summary>At the start of the line (left in left-to-right text, right in right-to-left text).</summary>
    Start,

    /// <summary>At the end of the line.</summary>
    End,

    /// <summary>Left.</summary>
    Left,

    /// <summary>Right.</summary>
    Right,
}

/// <summary>The writing direction of a <see cref="MediaCaptionCue"/> (WebVTT <c>vertical</c>).</summary>
public enum MediaCaptionWritingDirection
{
    /// <summary>Horizontal (the default).</summary>
    Horizontal,

    /// <summary>Vertical, lines growing to the left (<c>vertical:rl</c>).</summary>
    VerticalRightToLeft,

    /// <summary>Vertical, lines growing to the right (<c>vertical:lr</c>).</summary>
    VerticalLeftToRight,
}

/// <summary>Which edge of the cue box the line position names (WebVTT <c>line:…,start|center|end</c>).</summary>
public enum MediaCaptionLineAlignment
{
    /// <summary>The top edge (horizontal text).</summary>
    Start,

    /// <summary>The middle.</summary>
    Center,

    /// <summary>The bottom edge.</summary>
    End,
}

/// <summary>A run of caption text with its style (WebVTT <c>&lt;b&gt;</c>, <c>&lt;i&gt;</c>, <c>&lt;u&gt;</c>; SRT the same tags).</summary>
/// <param name="Text">The text (line breaks are separate runs of "\n").</param>
/// <param name="Bold">Bold.</param>
/// <param name="Italic">Italic.</param>
/// <param name="Underline">Underlined.</param>
public readonly record struct MediaCaptionRun(string Text, bool Bold, bool Italic, bool Underline);

/// <summary>
///  A cue of a caption track: a text shown from <see cref="Start"/> to <see cref="End"/>, with the WebVTT cue settings
///  that place it (SRT cues have the defaults, or the top/middle placement of an <c>{\anN}</c> tag).
/// </summary>
public sealed class MediaCaptionCue
{
    private IReadOnlyList<MediaCaptionRun>? _runs;

    /// <summary>Initializes a new instance of the <see cref="MediaCaptionCue"/> class.</summary>
    /// <param name="start">When the cue shows.</param>
    /// <param name="end">When it hides.</param>
    /// <param name="markup">The cue text, with WebVTT/SRT markup (<c>&lt;b&gt;</c>, <c>&lt;i&gt;</c>, <c>&lt;u&gt;</c>, <c>&lt;v&gt;</c>, entities).</param>
    public MediaCaptionCue(TimeSpan start, TimeSpan end, string markup)
    {
        ArgumentNullException.ThrowIfNull(markup);
        Start = start;
        End = end < start ? start : end;
        Markup = markup;
    }

    /// <summary>Gets the cue identifier (WebVTT), the cue number (SRT), or <see langword="null"/>.</summary>
    public string? Id { get; init; }

    /// <summary>Gets the time the cue shows.</summary>
    public TimeSpan Start { get; }

    /// <summary>Gets the time the cue hides (<see cref="TimeSpan.MaxValue"/> while unknown, for an embedded cue shown until the next one).</summary>
    public TimeSpan End { get; internal set; }

    /// <summary>Gets the cue text with its markup.</summary>
    public string Markup { get; }

    /// <summary>Gets the plain text of the cue (markup removed, entities decoded; lines separated by "\n").</summary>
    public string Text => MediaCaptionParser.PlainText(Runs);

    /// <summary>Gets the styled runs of the text.</summary>
    public IReadOnlyList<MediaCaptionRun> Runs => _runs ??= MediaCaptionParser.ParseMarkup(Markup);

    /// <summary>
    ///  Gets the line position: a percentage of the video height when <see cref="LineIsPercent"/>, otherwise a line
    ///  number (0 the first line from the top, -1 the last from the bottom); <see langword="null"/> is "auto" (the
    ///  bottom, above the other cues).
    /// </summary>
    public double? Line { get; init; }

    /// <summary>Gets whether <see cref="Line"/> is a percentage.</summary>
    public bool LineIsPercent { get; init; }

    /// <summary>Gets which edge of the cue box <see cref="Line"/> places.</summary>
    public MediaCaptionLineAlignment LineAlignment { get; init; }

    /// <summary>Gets the horizontal position of the cue box, a percentage of the video width, or <see langword="null"/> (auto: by <see cref="Alignment"/>).</summary>
    public double? Position { get; init; }

    /// <summary>Gets the width of the cue box, a percentage of the video width (default 100).</summary>
    public double Size { get; init; } = 100;

    /// <summary>Gets the alignment of the text.</summary>
    public MediaCaptionAlignment Alignment { get; init; }

    /// <summary>Gets the writing direction (vertical cues are shown horizontally, at their place).</summary>
    public MediaCaptionWritingDirection WritingDirection { get; init; }

    /// <summary>Gets the WebVTT region of the cue, or <see langword="null"/>.</summary>
    public string? Region { get; init; }

    /// <summary>Gets whether the cue shows at <paramref name="time"/>.</summary>
    public bool IsActiveAt(TimeSpan time) => time >= Start && time < End;

    /// <inheritdoc/>
    public override string ToString() => $"{Start} --> {(End == TimeSpan.MaxValue ? "?" : End.ToString())}: {Text}";
}

/// <summary>
///  A caption or subtitle track of a <see cref="MediaPlayer"/>: a sidecar WebVTT or SRT file
///  (<see cref="MediaPlayer.AddCaptions(string, string?, string?)"/>, or a file next to the media), or a text stream
///  of the media itself where the backend exposes it (<see cref="IsEmbedded"/>).
/// </summary>
public sealed class MediaCaptionTrack : MediaTrack
{
    private readonly List<MediaCaptionCue> _cues;

    internal MediaCaptionTrack(MediaPlayer? owner, string id, string? language, string? label, MediaCaptionKind kind, IEnumerable<MediaCaptionCue>? cues, Uri? source, bool embedded)
        : base(owner, MediaTrackKind.Caption, id, language, label)
    {
        CaptionKind = kind;
        Source = source;
        IsEmbedded = embedded;
        _cues = cues is null ? new() : new(cues);
        _cues.Sort(static (a, b) => a.Start.CompareTo(b.Start));
    }

    /// <summary>Gets what the track holds.</summary>
    public MediaCaptionKind CaptionKind { get; }

    /// <summary>Gets the file or URL of a sidecar track, or <see langword="null"/>.</summary>
    public Uri? Source { get; }

    /// <summary>Gets whether the track is a text stream of the media (its cues arrive while it plays).</summary>
    public bool IsEmbedded { get; }

    /// <summary>Gets the cues, by start time (an embedded track: the cues received so far).</summary>
    public IReadOnlyList<MediaCaptionCue> Cues => _cues;

    /// <summary>The backend's identifier of an embedded track.</summary>
    internal string? BackendId { get; init; }

    /// <summary>Gets whether the track is still loading (a sidecar file being downloaded).</summary>
    public bool IsLoading { get; internal set; }

    /// <summary>Gets the cues that show at <paramref name="time"/>, by start time.</summary>
    public IReadOnlyList<MediaCaptionCue> GetCuesAt(TimeSpan time)
    {
        List<MediaCaptionCue>? result = null;
        foreach (MediaCaptionCue cue in _cues)
        {
            if (cue.Start > time)
            {
                break;
            }

            if (cue.IsActiveAt(time))
            {
                (result ??= new()).Add(cue);
            }
        }

        return result ?? (IReadOnlyList<MediaCaptionCue>)Array.Empty<MediaCaptionCue>();
    }

    internal void SetCues(IEnumerable<MediaCaptionCue> cues)
    {
        _cues.Clear();
        _cues.AddRange(cues);
        _cues.Sort(static (a, b) => a.Start.CompareTo(b.Start));
    }

    /// <summary>
    ///  Adds a cue that a backend reported (embedded text): an empty text ends the open cues at <paramref name="start"/>;
    ///  a cue without an end shows until the next one. Returns whether the cues changed.
    /// </summary>
    internal bool AddTimedText(TimeSpan start, TimeSpan? end, string text)
    {
        // The open cues (shown until the next) end where this one starts.
        foreach (MediaCaptionCue open in _cues)
        {
            if (open.End == TimeSpan.MaxValue && open.Start <= start)
            {
                open.End = start;
            }
        }

        if (string.IsNullOrEmpty(text))
        {
            return true;
        }

        // The same cue again (a seek back replays the stream): keep one.
        foreach (MediaCaptionCue existing in _cues)
        {
            if (existing.Start == start && existing.Markup == text)
            {
                if (end is { } e && existing.End != e)
                {
                    existing.End = e;
                }

                return true;
            }
        }

        MediaCaptionCue cue = new(start, end ?? TimeSpan.MaxValue, text);
        int index = _cues.FindLastIndex(c => c.Start <= start) + 1;
        _cues.Insert(index, cue);
        return true;
    }
}

/// <summary>Formats of sidecar caption files.</summary>
public enum MediaCaptionFormat
{
    /// <summary>Detect it: WebVTT when the text starts with "WEBVTT", otherwise SubRip.</summary>
    Auto,

    /// <summary>WebVTT (<c>.vtt</c>).</summary>
    WebVtt,

    /// <summary>SubRip (<c>.srt</c>).</summary>
    SubRip,
}

/// <summary>Reads caption text with an encoding detected from a byte order mark, else UTF-8, else Windows-1252.</summary>
internal static class MediaCaptionText
{
    internal static string Decode(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        }

        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            // Old SRT files are often in a legacy code page: Latin-1 keeps every byte.
            return Encoding.Latin1.GetString(bytes);
        }
    }
}
