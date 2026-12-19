// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Globalization;
using System.Net.Http;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>Captions and the tracks of the media (docs/MEDIA.md, Captions and Tracks).</summary>
public partial class MediaPlayer
{
    private static readonly object s_captionsChangedEvent = new();
    private static readonly object s_tracksChangedEvent = new();
    private static readonly string[] s_captionExtensions = [".vtt", ".srt"];

    private readonly MediaTrackCollection<MediaCaptionTrack> _captionTracks = new();
    private readonly NTTimer _captionTimer;
    private IReadOnlyList<MediaCaptionCue> _activeCues = Array.Empty<MediaCaptionCue>();
    private bool _autoLoadCaptions = true;
    private bool _captionsWanted;
    private string? _wantedCaptionLanguage;
    private MediaCaptionTrack? _lastCaptionTrack;
    private int _sidecarCount;

    /// <summary>Occurs when the captions shown change (<see cref="CurrentCaptions"/>), or the selected caption track.</summary>
    [Category("Property Changed"), Description("Occurs when the captions shown change.")]
    public event EventHandler? CaptionsChanged
    {
        add => Events.AddHandler(s_captionsChangedEvent, value);
        remove => Events.RemoveHandler(s_captionsChangedEvent, value);
    }

    /// <summary>Occurs when tracks are added or removed (caption files loaded, the streams of the media found) or the selection changes.</summary>
    [Category("Property Changed"), Description("Occurs when the tracks or their selection change.")]
    public event EventHandler? TracksChanged
    {
        add => Events.AddHandler(s_tracksChangedEvent, value);
        remove => Events.RemoveHandler(s_tracksChangedEvent, value);
    }

    /// <summary>Raises <see cref="CaptionsChanged"/>.</summary>
    protected virtual void OnCaptionsChanged(EventArgs e) => (Events[s_captionsChangedEvent] as EventHandler)?.Invoke(this, e);

    /// <summary>Raises <see cref="TracksChanged"/>.</summary>
    protected virtual void OnTracksChanged(EventArgs e) => (Events[s_tracksChangedEvent] as EventHandler)?.Invoke(this, e);

    /// <summary>
    ///  Gets the caption and subtitle tracks of the media: sidecar WebVTT and SRT files (<see cref="AddCaptions(string, string?, string?)"/>,
    ///  files next to the media with <see cref="AutoLoadCaptions"/>) and the text streams of the media where the backend
    ///  exposes them. Setting <see cref="MediaTrack.IsSelected"/> shows a track. The tracks are removed when other media
    ///  is opened.
    /// </summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public MediaTrackCollection<MediaCaptionTrack> Captions => _captionTracks;

    /// <summary>Gets the caption tracks (the same collection as <see cref="Captions"/>, named like <see cref="AudioTracks"/>).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public MediaTrackCollection<MediaCaptionTrack> CaptionTracks => _captionTracks;

    /// <summary>Gets or sets the caption track shown, or <see langword="null"/> (no captions).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public MediaCaptionTrack? SelectedCaptionTrack
    {
        get => _captionTracks.Selected;
        set
        {
            if (value is null)
            {
                if (_captionTracks.Selected is { } selected)
                {
                    SelectTrack(selected, false);
                }
            }
            else
            {
                if (!ReferenceEquals(value.Owner, this))
                {
                    throw new ArgumentException("The track is not a track of this player.", nameof(value));
                }

                SelectTrack(value, true);
            }
        }
    }

    /// <summary>Gets the cues of the selected caption track that show at the current position.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IReadOnlyList<MediaCaptionCue> CurrentCaptions => _activeCues;

    /// <summary>
    ///  Gets or sets whether WebVTT and SRT files next to a media file are loaded as caption tracks when it opens
    ///  (<c>movie.vtt</c>, <c>movie.srt</c>, <c>movie.de.vtt</c>, <c>movie.pt-BR.srt</c>: the part before the
    ///  extension is the language). The default is <see langword="true"/>.
    /// </summary>
    [Category("Behavior"), DefaultValue(true), Description("Whether caption files next to a media file are loaded when it opens.")]
    public bool AutoLoadCaptions
    {
        get => _autoLoadCaptions;
        set => _autoLoadCaptions = value;
    }

    /// <summary>
    ///  Shows the captions (the track shown last, else the track in the user interface language, else the first) or
    ///  hides them. Returns whether captions are shown afterwards.
    /// </summary>
    public bool ToggleCaptions()
    {
        if (_captionTracks.Selected is { } selected)
        {
            SelectTrack(selected, false);
            return false;
        }

        MediaCaptionTrack? track = _lastCaptionTrack is { } last && ReferenceEquals(last.Owner, this) ? last : null;
        track ??= PreferredCaptionTrack(_wantedCaptionLanguage ?? CultureInfo.CurrentUICulture.Name) ?? FirstVisibleCaptionTrack();
        if (track is null)
        {
            return false;
        }

        SelectTrack(track, true);
        return true;
    }

    /// <summary>
    ///  Adds a caption track from a WebVTT or SRT file: a path (relative: to the application's directory) or a
    ///  <c>file</c>, <c>http</c> or <c>https</c> URI. A file is read at once (missing: <see cref="FileNotFoundException"/>);
    ///  a download completes later (<see cref="MediaCaptionTrack.IsLoading"/>, then <see cref="TracksChanged"/>).
    /// </summary>
    /// <param name="source">The file path or URI.</param>
    /// <param name="language">The language of the captions (BCP 47, such as "en" or "pt-BR"), or <see langword="null"/>.</param>
    /// <param name="label">The name shown in the captions menu, or <see langword="null"/> (the language's name).</param>
    public MediaCaptionTrack AddCaptions(string source, string? language = null, string? label = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        return AddCaptions(ToUri(source), language, label);
    }

    /// <summary>Adds a caption track from a WebVTT or SRT file or URL (see <see cref="AddCaptions(string, string?, string?)"/>).</summary>
    public MediaCaptionTrack AddCaptions(Uri source, string? language = null, string? label = null, MediaCaptionKind kind = MediaCaptionKind.Subtitles)
    {
        ArgumentNullException.ThrowIfNull(source);
        Uri uri = source.IsAbsoluteUri ? source : new Uri(new Uri(AppContext.BaseDirectory), source);
        MediaCaptionFormat format = MediaCaptionParser.FormatOf(uri.IsFile ? uri.LocalPath : uri.AbsolutePath);
        if (uri.IsFile)
        {
            byte[] data = File.ReadAllBytes(uri.LocalPath);
            return AddCaptionTrack(new MediaCaptionTrack(this, NextSidecarId(), language, label, kind, MediaCaptionParser.Parse(data, format), uri, embedded: false));
        }

        if (uri.Scheme is not ("http" or "https"))
        {
            throw new NotSupportedException($"Captions from '{uri.Scheme}' URIs are not supported (file, http and https are).");
        }

        MediaCaptionTrack track = new(this, NextSidecarId(), language, label, kind, null, uri, embedded: false) { IsLoading = true };
        AddCaptionTrack(track);
        _ = DownloadCaptionsAsync(track, uri, format);
        return track;
    }

    /// <summary>Adds a caption track read from a stream of WebVTT or SRT text (the stream is read to its end; the caller disposes it).</summary>
    public MediaCaptionTrack AddCaptions(Stream stream, MediaCaptionFormat format = MediaCaptionFormat.Auto, string? language = null, string? label = null, MediaCaptionKind kind = MediaCaptionKind.Subtitles)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using MemoryStream copy = new();
        stream.CopyTo(copy);
        return AddCaptionTrack(new MediaCaptionTrack(this, NextSidecarId(), language, label, kind, MediaCaptionParser.Parse(copy.ToArray(), format), null, embedded: false));
    }

    /// <summary>Adds a caption track made of <paramref name="cues"/>.</summary>
    public MediaCaptionTrack AddCaptions(IEnumerable<MediaCaptionCue> cues, string? language = null, string? label = null, MediaCaptionKind kind = MediaCaptionKind.Subtitles)
    {
        ArgumentNullException.ThrowIfNull(cues);
        return AddCaptionTrack(new MediaCaptionTrack(this, NextSidecarId(), language, label, kind, cues, null, embedded: false));
    }

    /// <summary>Removes a caption track added with <c>AddCaptions</c> (embedded tracks belong to the media and cannot be removed).</summary>
    public bool RemoveCaptions(MediaCaptionTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (track.IsEmbedded || !ReferenceEquals(track.Owner, this))
        {
            return false;
        }

        bool wasSelected = track.IsSelected;
        _captionTracks.Remove(track);
        track.Owner = null;
        if (wasSelected)
        {
            track.SetSelected(false);
            UpdateCaptions();
        }

        OnTracksChanged(EventArgs.Empty);
        return true;
    }

    private string NextSidecarId() => "file-" + (++_sidecarCount).ToString(CultureInfo.InvariantCulture);

    private MediaCaptionTrack AddCaptionTrack(MediaCaptionTrack track)
    {
        _captionTracks.Add(track);
        AutoSelectCaptions(track);
        OnTracksChanged(EventArgs.Empty);
        return track;
    }

    private async Task DownloadCaptionsAsync(MediaCaptionTrack track, Uri uri, MediaCaptionFormat format)
    {
        int generation = _shared.Generation;
        IReadOnlyList<MediaCaptionCue>? cues = null;
        try
        {
            using HttpClient client = new();
            byte[] data = await client.GetByteArrayAsync(uri).ConfigureAwait(false);
            cues = MediaCaptionParser.Parse(data, format);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            Trace.WriteLine("WinForms-NT media: the captions '" + uri + "' could not be downloaded: " + ex.Message);
        }

        Post(generation, () =>
        {
            track.IsLoading = false;
            if (cues is not null)
            {
                track.SetCues(cues);
            }

            if (track.IsSelected)
            {
                UpdateCaptions();
            }

            OnTracksChanged(EventArgs.Empty);
        });
    }

    /// <summary>Selects or unselects a track (<see cref="MediaTrack.IsSelected"/>).</summary>
    internal void SelectTrack(MediaTrack track, bool selected)
    {
        if (!ReferenceEquals(track.Owner, this))
        {
            return;
        }

        if (track is MediaCaptionTrack caption)
        {
            SelectCaptionTrack(selected ? caption : null, user: true);
            return;
        }

        SelectStreamTrack(track, selected);
    }

    private void SelectCaptionTrack(MediaCaptionTrack? track, bool user)
    {
        MediaCaptionTrack? current = _captionTracks.Selected;
        if (ReferenceEquals(current, track))
        {
            return;
        }

        current?.SetSelected(false);
        track?.SetSelected(true);
        if (track is not null)
        {
            _lastCaptionTrack = track;
        }

        if (user)
        {
            _captionsWanted = track is not null;
            if (track?.Language is { } language)
            {
                _wantedCaptionLanguage = language;
            }
        }

        // The backend reports the cues of an embedded track only while it is selected.
        try
        {
            _player?.SelectTrack(PlatformMediaTrackKind.Text, track is { IsEmbedded: true } ? track.BackendId : null);
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            Trace.WriteLine("WinForms-NT media: " + ex.Message);
        }

        UpdateCaptionTimer();
        UpdateCaptions(force: true);
        OnTracksChanged(EventArgs.Empty);
    }

    /// <summary>With captions wanted (shown in the previous media), a new track in the wanted language is shown.</summary>
    private void AutoSelectCaptions(MediaCaptionTrack added)
    {
        if (!_captionsWanted || _captionTracks.Selected is not null || !IsVisibleKind(added))
        {
            return;
        }

        if (_wantedCaptionLanguage is null || LanguageMatches(added.Language, _wantedCaptionLanguage))
        {
            SelectCaptionTrack(added, user: false);
        }
    }

    private MediaCaptionTrack? PreferredCaptionTrack(string language)
    {
        foreach (MediaCaptionTrack track in _captionTracks)
        {
            if (IsVisibleKind(track) && LanguageMatches(track.Language, language))
            {
                return track;
            }
        }

        return null;
    }

    private MediaCaptionTrack? FirstVisibleCaptionTrack()
    {
        foreach (MediaCaptionTrack track in _captionTracks)
        {
            if (IsVisibleKind(track))
            {
                return track;
            }
        }

        return null;
    }

    internal static bool IsVisibleKind(MediaCaptionTrack track) => track.CaptionKind is MediaCaptionKind.Subtitles or MediaCaptionKind.Captions;

    /// <summary>Whether two language tags name the same language ("en" and "en-US", "de" and "ger"/"deu").</summary>
    internal static bool LanguageMatches(string? a, string? b)
    {
        if (a is null || b is null)
        {
            return false;
        }

        static string Base(string tag)
        {
            string primary = tag.Split('-', '_')[0].ToLowerInvariant();
            if (primary.Length == 3)
            {
                // ISO 639-2 codes (Matroska, MP4): to the two-letter code when there is one.
                foreach (CultureInfo culture in CultureInfo.GetCultures(CultureTypes.NeutralCultures))
                {
                    if (culture.ThreeLetterISOLanguageName == primary && culture.TwoLetterISOLanguageName.Length == 2)
                    {
                        return culture.TwoLetterISOLanguageName;
                    }
                }

                return primary switch
                {
                    "ger" => "de",
                    "fre" => "fr",
                    "dut" => "nl",
                    "chi" => "zh",
                    "cze" => "cs",
                    "gre" => "el",
                    _ => primary,
                };
            }

            return primary;
        }

        return Base(a) == Base(b);
    }

    /// <summary>Loads the caption files next to a media file (<see cref="AutoLoadCaptions"/>).</summary>
    private void LoadSiblingCaptions(Uri uri)
    {
        if (!_autoLoadCaptions || !uri.IsFile)
        {
            return;
        }

        try
        {
            string path = uri.LocalPath;
            string? directory = Path.GetDirectoryName(path);
            string name = Path.GetFileNameWithoutExtension(path);
            if (directory is null || !Directory.Exists(directory))
            {
                return;
            }

            List<string> files = [];
            foreach (string file in Directory.EnumerateFiles(directory, name + ".*"))
            {
                if (Array.IndexOf(s_captionExtensions, Path.GetExtension(file).ToLowerInvariant()) >= 0)
                {
                    files.Add(file);
                }
            }

            files.Sort(StringComparer.OrdinalIgnoreCase);
            List<MediaCaptionTrack> added = [];
            foreach (string file in files)
            {
                // movie.vtt, movie.en.vtt, movie.pt-BR.srt, movie.en.sdh.srt
                string middle = Path.GetFileNameWithoutExtension(file).Length > name.Length ? Path.GetFileNameWithoutExtension(file)[(name.Length + 1)..] : string.Empty;
                string? language = null;
                MediaCaptionKind kind = MediaCaptionKind.Subtitles;
                foreach (string part in middle.Split('.', StringSplitOptions.RemoveEmptyEntries))
                {
                    string lower = part.ToLowerInvariant();
                    if (lower is "sdh" or "cc" or "hi")
                    {
                        kind = MediaCaptionKind.Captions;
                    }
                    else if (language is null && IsLanguageTag(part))
                    {
                        language = part;
                    }
                }

                byte[] data = File.ReadAllBytes(file);
                IReadOnlyList<MediaCaptionCue> cues = MediaCaptionParser.Parse(data, MediaCaptionParser.FormatOf(file));
                MediaCaptionTrack track = new(this, NextSidecarId(), language, null, kind, cues, new Uri(file), embedded: false);
                _captionTracks.Add(track);
                added.Add(track);
            }

            foreach (MediaCaptionTrack track in added)
            {
                AutoSelectCaptions(track);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.WriteLine("WinForms-NT media: caption files next to '" + uri.LocalPath + "' could not be read: " + ex.Message);
        }
    }

    private static bool IsLanguageTag(string text)
    {
        if (text.Length is < 2 or > 10)
        {
            return false;
        }

        try
        {
            CultureInfo culture = CultureInfo.GetCultureInfo(text);
            return culture.ThreeLetterISOLanguageName != "ivl" && !string.IsNullOrEmpty(culture.Name);
        }
        catch (CultureNotFoundException)
        {
            return false;
        }
    }

    /// <summary>Removes the tracks of the previous media (on open and close).</summary>
    private void ResetTracks()
    {
        bool hadCaptions = _activeCues.Count > 0;
        _captionTracks.RemoveAll(static _ => true);
        ResetStreamTracks();
        _activeCues = Array.Empty<MediaCaptionCue>();
        _sidecarCount = 0;
        _captionTimer.Stop();
        if (hadCaptions)
        {
            OnCaptionsChanged(EventArgs.Empty);
        }
    }

    /// <summary>The backend's tracks changed: the embedded caption tracks follow them.</summary>
    private void SyncBackendTracks()
    {
        if (_player is null)
        {
            return;
        }

        IReadOnlyList<PlatformMediaTrack> tracks;
        try
        {
            tracks = _player.Tracks;
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            Trace.WriteLine("WinForms-NT media: " + ex.Message);
            return;
        }

        bool changed = SyncStreamTracks(tracks);
        HashSet<string> seen = [];
        foreach (PlatformMediaTrack platform in tracks)
        {
            if (platform.Kind != PlatformMediaTrackKind.Text)
            {
                continue;
            }

            seen.Add(platform.Id);
            MediaCaptionTrack? existing = FindEmbeddedCaptionTrack(platform.Id);
            if (existing is null)
            {
                existing = new MediaCaptionTrack(this, "embedded-" + platform.Id, platform.Language, platform.Label, MediaCaptionKind.Subtitles, null, null, embedded: true) { BackendId = platform.Id };
                _captionTracks.Add(existing);
                changed = true;
                AutoSelectCaptions(existing);
            }
            else if (existing.Language != platform.Language || existing.Label != platform.Label)
            {
                existing.Language = platform.Language;
                existing.Label = platform.Label;
                changed = true;
            }
        }

        int before = _captionTracks.Count;
        bool removedSelected = false;
        _captionTracks.RemoveAll(t =>
        {
            bool remove = t.IsEmbedded && !seen.Contains(t.BackendId!);
            removedSelected |= remove && t.IsSelected;
            return remove;
        });
        changed |= before != _captionTracks.Count;

        // Embedded text is reported only for the track WinForms-NT selected (backends may select the first by default).
        MediaCaptionTrack? selected = _captionTracks.Selected;
        string? wanted = selected is { IsEmbedded: true } ? selected.BackendId : null;
        foreach (PlatformMediaTrack platform in tracks)
        {
            if (platform.Kind == PlatformMediaTrackKind.Text && platform.IsSelected != (platform.Id == wanted))
            {
                try
                {
                    _player.SelectTrack(PlatformMediaTrackKind.Text, wanted);
                }
                catch (Exception ex) when (!ex.IsCriticalException())
                {
                    Trace.WriteLine("WinForms-NT media: " + ex.Message);
                }

                break;
            }
        }

        if (removedSelected)
        {
            UpdateCaptionTimer();
            UpdateCaptions(force: true);
        }

        if (changed)
        {
            OnTracksChanged(EventArgs.Empty);
        }
    }

    private MediaCaptionTrack? FindEmbeddedCaptionTrack(string backendId)
    {
        foreach (MediaCaptionTrack track in _captionTracks)
        {
            if (track.IsEmbedded && track.BackendId == backendId)
            {
                return track;
            }
        }

        return null;
    }

    private void HandleTimedText(string trackId, TimeSpan start, TimeSpan? end, string text)
    {
        if (FindEmbeddedCaptionTrack(trackId) is not { } track)
        {
            SyncBackendTracks();
            track = FindEmbeddedCaptionTrack(trackId);
            if (track is null)
            {
                return;
            }
        }

        if (track.AddTimedText(start, end, text) && track.IsSelected)
        {
            UpdateCaptions();
        }
    }

    private void UpdateCaptionTimer()
    {
        if (_state == MediaPlayerState.Playing && _captionTracks.Selected is not null && !DesignMode)
        {
            if (!_captionTimer.Enabled)
            {
                _captionTimer.Interval = 40;
                _captionTimer.Start();
            }
        }
        else
        {
            _captionTimer.Stop();
        }
    }

    /// <summary>Updates <see cref="CurrentCaptions"/> for the position; raises <see cref="CaptionsChanged"/> and, while playing, <see cref="ScriptCommand"/> ("caption") for each new cue.</summary>
    internal void UpdateCaptions(bool force = false)
    {
        MediaCaptionTrack? track = _captionTracks.Selected;
        IReadOnlyList<MediaCaptionCue> cues = track is null || !_opened ? Array.Empty<MediaCaptionCue>() : track.GetCuesAt(Position);
        bool same = cues.Count == _activeCues.Count;
        for (int i = 0; same && i < cues.Count; i++)
        {
            same = ReferenceEquals(cues[i], _activeCues[i]);
        }

        if (same)
        {
            if (force)
            {
                OnCaptionsChanged(EventArgs.Empty);
            }

            return;
        }

        IReadOnlyList<MediaCaptionCue> previous = _activeCues;
        _activeCues = cues;
        if (_state == MediaPlayerState.Playing)
        {
            foreach (MediaCaptionCue cue in cues)
            {
                bool shown = false;
                foreach (MediaCaptionCue old in previous)
                {
                    shown |= ReferenceEquals(old, cue);
                }

                if (!shown)
                {
                    // WPF's caption script commands: the type "caption", the text as the value.
                    OnScriptCommand(new MediaScriptCommandEventArgs("caption", cue.Text));
                }
            }
        }

        OnCaptionsChanged(EventArgs.Empty);
    }

    // -------------------------------------------------------------------------------------------------------------
    // Audio and video tracks
    // -------------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Gets the audio tracks of the media (languages, commentaries), where the backend exposes them; the selected one
    ///  plays. Setting <see cref="MediaTrack.IsSelected"/> of another track switches to it (one audio track always plays:
    ///  unselecting is ignored).
    /// </summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public MediaTrackCollection<MediaTrack> AudioTracks { get; } = new();

    /// <summary>Gets the video tracks of the media (usually one; several for angles), where the backend exposes them.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public MediaTrackCollection<MediaTrack> VideoTracks { get; } = new();

    /// <summary>Gets or sets the audio track that plays, or <see langword="null"/> (no media, or the backend exposes no tracks).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public MediaTrack? SelectedAudioTrack
    {
        get => AudioTracks.Selected;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (!ReferenceEquals(value.Owner, this) || value.Kind != MediaTrackKind.Audio)
            {
                throw new ArgumentException("The track is not an audio track of this player.", nameof(value));
            }

            SelectStreamTrack(value, true);
        }
    }

    private bool HasStreamTracks => AudioTracks.Count > 0 || VideoTracks.Count > 0;

    private void SelectStreamTrack(MediaTrack track, bool selected)
    {
        if (!selected || track.IsSelected)
        {
            return;
        }

        MediaTrackCollection<MediaTrack> tracks = track.Kind == MediaTrackKind.Audio ? AudioTracks : VideoTracks;
        foreach (MediaTrack other in tracks)
        {
            other.SetSelected(ReferenceEquals(other, track));
        }

        try
        {
            _player?.SelectTrack(track.Kind == MediaTrackKind.Audio ? PlatformMediaTrackKind.Audio : PlatformMediaTrackKind.Video, track.Id);
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            Trace.WriteLine("WinForms-NT media: " + ex.Message);
        }

        OnTracksChanged(EventArgs.Empty);
    }

    private void ResetStreamTracks()
    {
        AudioTracks.RemoveAll(static _ => true);
        VideoTracks.RemoveAll(static _ => true);
    }

    /// <summary>Updates the audio and video tracks from the backend's; returns whether they changed.</summary>
    private bool SyncStreamTracks(IReadOnlyList<PlatformMediaTrack> tracks)
        => SyncStreamTracks(tracks, PlatformMediaTrackKind.Audio, AudioTracks, MediaTrackKind.Audio)
            | SyncStreamTracks(tracks, PlatformMediaTrackKind.Video, VideoTracks, MediaTrackKind.Video);

    private bool SyncStreamTracks(IReadOnlyList<PlatformMediaTrack> tracks, PlatformMediaTrackKind platformKind, MediaTrackCollection<MediaTrack> collection, MediaTrackKind kind)
    {
        List<PlatformMediaTrack> wanted = [];
        foreach (PlatformMediaTrack track in tracks)
        {
            if (track.Kind == platformKind)
            {
                wanted.Add(track);
            }
        }

        bool same = wanted.Count == collection.Count;
        for (int i = 0; same && i < wanted.Count; i++)
        {
            MediaTrack current = collection[i];
            same = current.Id == wanted[i].Id && current.Language == wanted[i].Language && current.Label == wanted[i].Label && current.IsSelected == wanted[i].IsSelected;
        }

        if (same)
        {
            return false;
        }

        Dictionary<string, MediaTrack> existing = [];
        foreach (MediaTrack track in collection)
        {
            existing[track.Id] = track;
        }

        collection.RemoveAll(static _ => true);
        foreach (PlatformMediaTrack platform in wanted)
        {
            if (existing.TryGetValue(platform.Id, out MediaTrack? track))
            {
                track.Owner = this;
                track.Language = platform.Language;
                track.Label = platform.Label;
            }
            else
            {
                track = new MediaTrack(this, kind, platform.Id, platform.Language, platform.Label);
            }

            track.SetSelected(platform.IsSelected);
            collection.Add(track);
        }

        return true;
    }
}
