// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.Globalization;

namespace System.Windows.Forms;

/// <summary>The kind of a <see cref="MediaTrack"/>.</summary>
public enum MediaTrackKind
{
    /// <summary>An audio track (a language, a commentary).</summary>
    Audio,

    /// <summary>A video track (an angle).</summary>
    Video,

    /// <summary>A text track: subtitles or captions (<see cref="MediaCaptionTrack"/>).</summary>
    Caption,
}

/// <summary>
///  An audio, video or caption track of the media of a <see cref="MediaPlayer"/> (docs/MEDIA.md): its language and
///  label, and whether it is selected. Setting <see cref="IsSelected"/> selects the track (an audio or video track
///  replaces the selected one of its kind; a caption track shows, <see langword="false"/> hides the captions).
/// </summary>
public class MediaTrack
{
    private bool _selected;

    internal MediaTrack(MediaPlayer? owner, MediaTrackKind kind, string id, string? language, string? label)
    {
        Owner = owner;
        Kind = kind;
        Id = id;
        Language = string.IsNullOrWhiteSpace(language) ? null : language;
        Label = string.IsNullOrWhiteSpace(label) ? null : label;
    }

    /// <summary>Gets the kind of the track.</summary>
    public MediaTrackKind Kind { get; }

    /// <summary>Gets an identifier of the track, unique among the tracks of its kind.</summary>
    public string Id { get; }

    /// <summary>Gets the language of the track (a BCP 47 tag such as "en" or "pt-BR", or an ISO 639-2 code such as "eng"), or <see langword="null"/>.</summary>
    public string? Language { get; internal set; }

    /// <summary>Gets the label of the track (its title in the media, or the label given to <see cref="MediaPlayer.AddCaptions(string, string?, string?)"/>), or <see langword="null"/>.</summary>
    public string? Label { get; internal set; }

    /// <summary>Gets a name to show: the label, else the language's display name, else "Track n".</summary>
    public string DisplayName
    {
        get
        {
            if (Label is { } label)
            {
                return label;
            }

            if (Language is { } language)
            {
                try
                {
                    CultureInfo culture = CultureInfo.GetCultureInfo(language);
                    if (!string.IsNullOrEmpty(culture.NativeName) && culture.ThreeLetterISOLanguageName != "ivl")
                    {
                        return culture.NativeName;
                    }
                }
                catch (CultureNotFoundException)
                {
                }

                return language;
            }

            return string.Format(CultureInfo.CurrentCulture, SR.NTMediaPlayer_Track, Index + 1);
        }
    }

    /// <summary>Gets or sets whether the track is selected (setting it selects or unselects the track in its player).</summary>
    public bool IsSelected
    {
        get => _selected;
        set
        {
            if (value == _selected)
            {
                return;
            }

            if (Owner is { } owner)
            {
                owner.SelectTrack(this, value);
            }
            else
            {
                _selected = value;
            }
        }
    }

    /// <summary>The player this track belongs to (null once removed).</summary>
    internal MediaPlayer? Owner { get; set; }

    /// <summary>The position of the track among the tracks of its kind.</summary>
    internal int Index { get; set; }

    /// <summary>Sets the selection state without telling the player (the player calls it).</summary>
    internal void SetSelected(bool selected) => _selected = selected;

    /// <inheritdoc/>
    public override string ToString() => $"{Kind} {Id}: {DisplayName}{(IsSelected ? " (selected)" : string.Empty)}";
}

/// <summary>The tracks of one kind of a <see cref="MediaPlayer"/>'s media.</summary>
/// <typeparam name="T">The track type.</typeparam>
public sealed class MediaTrackCollection<T> : IReadOnlyList<T> where T : MediaTrack
{
    private readonly List<T> _tracks = new();

    internal MediaTrackCollection()
    {
    }

    /// <inheritdoc/>
    public int Count => _tracks.Count;

    /// <inheritdoc/>
    public T this[int index] => _tracks[index];

    /// <summary>Gets the selected track, or <see langword="null"/>.</summary>
    public T? Selected => _tracks.Find(static t => t.IsSelected);

    /// <summary>Gets the track with an identifier, or <see langword="null"/>.</summary>
    public T? this[string id] => _tracks.Find(t => t.Id == id);

    /// <inheritdoc/>
    public IEnumerator<T> GetEnumerator() => _tracks.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    internal void Add(T track)
    {
        track.Index = _tracks.Count;
        _tracks.Add(track);
    }

    internal bool Remove(T track)
    {
        if (!_tracks.Remove(track))
        {
            return false;
        }

        Renumber();
        return true;
    }

    internal void RemoveAll(Predicate<T> match)
    {
        foreach (T track in _tracks)
        {
            if (match(track))
            {
                track.Owner = null;
            }
        }

        _tracks.RemoveAll(match);
        Renumber();
    }

    private void Renumber()
    {
        for (int i = 0; i < _tracks.Count; i++)
        {
            _tracks[i].Index = i;
        }
    }
}
