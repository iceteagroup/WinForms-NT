// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;

namespace System.Windows.Forms.Platform.Headless;

/// <summary>
/// The headless platform's media backend: a deterministic fake player for tests (docs/MEDIA.md). It decodes nothing;
/// media are described by their URI, and frames are synthetic: the top-left quarter red, the top-right green, the
/// bottom-left blue, the bottom-right a gray whose shade tells the frame (<see cref="FrameShade"/>).
/// </summary>
/// <remarks>
/// <para>
/// URIs: <c>headless://video?duration=2&amp;width=320&amp;height=240&amp;fps=10&amp;audio=1</c> (video, with audio unless
/// <c>audio=0</c>), <c>headless://audio?duration=1</c> (audio only), <c>headless://fail?reason=notfound|format|other</c>,
/// <c>markers=0.5:caption:Hello;1:url:x</c> (script commands at times in seconds), <c>buffering=1</c> (buffering
/// events while opening), <c>text=en:English,de</c> (embedded text tracks: language and label),
/// <c>cues=0@0.5@1.5@Hello;1@0.5@1.5@Hallo</c> (their cues: track, start, end, text), <c>audiotracks=en:Main,fr:Commentary</c>
/// and <c>videotracks=:Front,:Side</c> (several audio or video tracks). A file URI opens if the file exists (audio only for audio extensions such as <c>.wav</c>)
/// with the defaults: 2 seconds, 320 x 240, 10 frames per second. HTTP URIs buffer, then open with the defaults.
/// </para>
/// <para>
/// Time is real time, or, with <see cref="ManualClock"/>, moves only with <see cref="Advance"/>.
/// </para>
/// </remarks>
public sealed class HeadlessMediaPlayback : IPlatformMediaPlayback
{
    private static readonly string[] s_audioExtensions = [".wav", ".mp3", ".ogg", ".oga", ".opus", ".m4a", ".aac", ".flac", ".wma"];

    private readonly object _lock = new();
    private readonly List<HeadlessMediaPlaybackPlayer> _players = new();
    private readonly Stopwatch _stopwatch = Stopwatch.StartNew();
    private System.Threading.Timer? _timer;
    private TimeSpan _manualTime;
    private TimeSpan _offset;
    private bool _manual;

    /// <inheritdoc/>
    public string Name => "Headless";

    /// <summary>
    /// Gets or sets whether time moves only with <see cref="Advance"/> (deterministic tests). Default: real time.
    /// </summary>
    public bool ManualClock
    {
        get => _manual;
        set
        {
            lock (_lock)
            {
                if (value == _manual)
                {
                    return;
                }

                // Keep the clock continuous across the switch.
                TimeSpan now = Now;
                _manual = value;
                if (value)
                {
                    _manualTime = now;
                }
                else
                {
                    _offset = now - _stopwatch.Elapsed;
                }
            }
        }
    }

    /// <summary>Gets the media clock.</summary>
    public TimeSpan Now => _manual ? _manualTime : _stopwatch.Elapsed + _offset;

    /// <summary>Raised when a player of this backend opened media (any thread; tests).</summary>
    public event Action<Uri>? MediaOpened;

    internal void RaiseMediaOpened(Uri source) => MediaOpened?.Invoke(source);

    /// <summary>Gets the number of frames per second of media without an <c>fps</c> parameter.</summary>
    public const int DefaultFramesPerSecond = 10;

    /// <summary>The gray shade of a frame's bottom-right quarter.</summary>
    public static byte FrameShade(int frameIndex) => (byte)((frameIndex * 16) % 256);

    /// <summary>Moves the manual clock forward and updates the players (frames, end, script commands).</summary>
    public void Advance(TimeSpan time)
    {
        lock (_lock)
        {
            _manualTime += time;
        }

        Update();
    }

    /// <inheritdoc/>
    public IPlatformMediaPlayer CreatePlayer(IPlatformMediaPlayerClient client)
    {
        var player = new HeadlessMediaPlaybackPlayer(this, client);
        lock (_lock)
        {
            _players.Add(player);
            // Real time moves on its own. A manual clock moves only in Advance, which updates the players itself: the
            // timer would race it (it took a marker Advance had reached and raised it from the thread pool, after the
            // test had looked).
            _timer ??= new System.Threading.Timer(_ => { if (!_manual) Update(); }, null, 15, 15);
        }

        return player;
    }

    /// <summary>The players of this backend (tests).</summary>
    internal HeadlessMediaPlaybackPlayer[] Players
    {
        get
        {
            lock (_lock)
            {
                return _players.ToArray();
            }
        }
    }

    internal void Remove(HeadlessMediaPlaybackPlayer player)
    {
        lock (_lock)
        {
            _players.Remove(player);
            if (_players.Count == 0)
            {
                _timer?.Dispose();
                _timer = null;
            }
        }
    }

    private void Update()
    {
        HeadlessMediaPlaybackPlayer[] players;
        lock (_lock)
        {
            players = _players.ToArray();
        }

        foreach (HeadlessMediaPlaybackPlayer player in players)
        {
            player.Update();
        }
    }

    internal static Description Describe(Uri uri)
    {
        var d = new Description();
        Dictionary<string, string> query = ParseQuery(uri.Query);
        if (uri.Scheme == "headless")
        {
            switch (uri.Host)
            {
                case "audio":
                    d.HasVideo = false;
                    break;
                case "fail":
                    d.Failure = (query.GetValueOrDefault("reason") ?? "other") switch
                    {
                        "notfound" => PlatformMediaFailure.NotFound,
                        "format" => PlatformMediaFailure.UnsupportedFormat,
                        "download" => PlatformMediaFailure.DownloadFailed,
                        _ => PlatformMediaFailure.Other,
                    };
                    break;
            }
        }
        else if (uri.IsFile)
        {
            if (!File.Exists(uri.LocalPath))
            {
                d.Failure = PlatformMediaFailure.NotFound;
            }
            else if (Array.IndexOf(s_audioExtensions, Path.GetExtension(uri.LocalPath).ToLowerInvariant()) >= 0)
            {
                d.HasVideo = false;
            }
        }
        else if (uri.Scheme is "http" or "https")
        {
            d.Network = true;
        }

        if (query.TryGetValue("duration", out string? duration))
        {
            d.Duration = TimeSpan.FromSeconds(double.Parse(duration, CultureInfo.InvariantCulture));
        }

        if (query.TryGetValue("width", out string? width))
        {
            d.Width = int.Parse(width, CultureInfo.InvariantCulture);
        }

        if (query.TryGetValue("height", out string? height))
        {
            d.Height = int.Parse(height, CultureInfo.InvariantCulture);
        }

        if (query.TryGetValue("fps", out string? fps))
        {
            d.FramesPerSecond = Math.Max(1, int.Parse(fps, CultureInfo.InvariantCulture));
        }

        if (query.TryGetValue("audio", out string? audio))
        {
            d.HasAudio = audio != "0";
        }

        if (query.TryGetValue("buffering", out string? buffering))
        {
            d.Network |= buffering != "0";
        }

        if (query.TryGetValue("title", out string? title) | query.TryGetValue("artist", out string? artist) | query.TryGetValue("album", out string? album)
            | query.TryGetValue("artwork", out string? artwork))
        {
            d.Metadata = new PlatformMediaMetadata(title, artist, album, artwork == "1" ? ArtworkPng() : null);
        }

        if (query.TryGetValue("text", out string? text))
        {
            d.TextTracks.AddRange(ParseTracks(text));
        }

        if (query.TryGetValue("audiotracks", out string? audioTracks))
        {
            d.AudioTracks = ParseTracks(audioTracks);
        }

        if (query.TryGetValue("videotracks", out string? videoTracks))
        {
            d.VideoTracks = ParseTracks(videoTracks);
        }

        if (query.TryGetValue("cues", out string? cues))
        {
            foreach (string cue in cues.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = cue.Split('@', 4);
                if (parts.Length == 4)
                {
                    d.TextCues.Add((
                        int.Parse(parts[0], CultureInfo.InvariantCulture),
                        TimeSpan.FromSeconds(double.Parse(parts[1], CultureInfo.InvariantCulture)),
                        TimeSpan.FromSeconds(double.Parse(parts[2], CultureInfo.InvariantCulture)),
                        parts[3]));
                }
            }
        }

        if (query.TryGetValue("markers", out string? markers))
        {
            foreach (string marker in markers.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = marker.Split(':', 3);
                if (parts.Length == 3)
                {
                    d.Markers.Add((TimeSpan.FromSeconds(double.Parse(parts[0], CultureInfo.InvariantCulture)), parts[1], parts[2]));
                }
            }
        }

        return d;
    }

    /// <summary>A 16 x 16 PNG, half red and half blue: the cover of <c>artwork=1</c>.</summary>
    internal static byte[] ArtworkPng()
    {
        using System.Drawing.Bitmap bitmap = new(16, 16);
        for (int y = 0; y < 16; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                bitmap.SetPixel(x, y, x < 8 ? System.Drawing.Color.Red : System.Drawing.Color.Blue);
            }
        }

        using MemoryStream png = new();
        bitmap.Save(png, System.Drawing.Imaging.ImageFormat.Png);
        return png.ToArray();
    }

    private static List<(string? Language, string? Label)> ParseTracks(string text)
    {
        var tracks = new List<(string?, string?)>();
        foreach (string entry in text.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            int colon = entry.IndexOf(':');
            string language = colon < 0 ? entry : entry[..colon];
            string label = colon < 0 ? string.Empty : entry[(colon + 1)..];
            tracks.Add((language.Length == 0 ? null : language, label.Length == 0 ? null : label));
        }

        return tracks;
    }

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = pair.IndexOf('=');
            string key = Uri.UnescapeDataString(eq < 0 ? pair : pair[..eq]);
            result[key] = eq < 0 ? string.Empty : Uri.UnescapeDataString(pair[(eq + 1)..]);
        }

        return result;
    }

    internal sealed class Description
    {
        public TimeSpan Duration = TimeSpan.FromSeconds(2);
        public int Width = 320;
        public int Height = 240;
        public int FramesPerSecond = DefaultFramesPerSecond;
        public bool HasVideo = true;
        public bool HasAudio = true;
        public bool Network;
        public PlatformMediaFailure? Failure;
        public List<(TimeSpan Time, string Type, string Value)> Markers = new();
        public List<(string? Language, string? Label)> TextTracks = new();
        public List<(string? Language, string? Label)> AudioTracks = [(null, null)];
        public List<(string? Language, string? Label)> VideoTracks = [(null, null)];
        public List<(int Track, TimeSpan Start, TimeSpan End, string Text)> TextCues = new();
        public PlatformMediaMetadata? Metadata;
    }
}

/// <summary>A player of <see cref="HeadlessMediaPlayback"/>.</summary>
internal sealed class HeadlessMediaPlaybackPlayer : IPlatformMediaPlayer
{
    private readonly HeadlessMediaPlayback _media;
    private readonly IPlatformMediaPlayerClient _client;
    private readonly object _lock = new();
    private HeadlessMediaPlayback.Description? _description;
    private int _generation;
    private bool _opened;
    private bool _ended;
    private double _rate;
    private TimeSpan _anchorPosition;
    private TimeSpan _anchorTime;
    private TimeSpan _lastMarkerCheck;
    private int _frameIndex = -1;
    private long _sequence;
    private PlatformVideoFrame? _frame;
    private readonly PlatformVideoFramePool _pool = new();
    private bool _disposed;
    private int _audioTrack;
    private int _videoTrack;
    private int _textTrack = -1;
    private TimeSpan _lastCueCheck;

    internal HeadlessMediaPlaybackPlayer(HeadlessMediaPlayback media, IPlatformMediaPlayerClient client)
    {
        _media = media;
        _client = client;
    }

    public double Rate
    {
        get => _rate;
        set
        {
            lock (_lock)
            {
                Rebase();
                _rate = Math.Max(0, value);
            }
        }
    }

    public TimeSpan Position
    {
        get
        {
            lock (_lock)
            {
                return CurrentPosition();
            }
        }

        set
        {
            Action? notify;
            lock (_lock)
            {
                TimeSpan duration = _description?.Duration ?? TimeSpan.MaxValue;
                _anchorPosition = value < TimeSpan.Zero ? TimeSpan.Zero : value > duration ? duration : value;
                _anchorTime = _media.Now;
                _lastMarkerCheck = _anchorPosition;
                _lastCueCheck = _anchorPosition;
                _ended = false;
                notify = _opened && (_rate > 0 || IsScrubbingEnabled) ? PublishFrame(_anchorPosition, force: true) : null;
                notify += ActiveCuesLocked(_anchorPosition);
            }

            notify?.Invoke();
        }
    }

    public TimeSpan? Duration => _opened ? _description?.Duration : null;

    public double Volume { get; set; } = 0.5;

    public double Balance { get; set; }

    public bool IsScrubbingEnabled { get; set; }

    public bool HasAudio => _opened && _description!.HasAudio;

    public bool HasVideo => _opened && _description!.HasVideo;

    public int NaturalWidth => HasVideo ? _description!.Width : 0;

    public int NaturalHeight => HasVideo ? _description!.Height : 0;

    public bool IsBuffering { get; private set; }

    public double BufferingProgress { get; private set; }

    public double DownloadProgress { get; private set; }

    public bool CanPause => true;

    public PlatformVideoFrame? CurrentFrame => Volatile.Read(ref _frame);

    /// <summary>The tracks of the media (the URI's <c>text</c>, <c>audiotracks</c> and <c>videotracks</c>).</summary>
    public IReadOnlyList<PlatformMediaTrack> Tracks
    {
        get
        {
            lock (_lock)
            {
                var tracks = new List<PlatformMediaTrack>();
                if (!_opened || _description is not { } d)
                {
                    return tracks;
                }

                if (d.HasVideo)
                {
                    for (int i = 0; i < d.VideoTracks.Count; i++)
                    {
                        tracks.Add(new PlatformMediaTrack(i.ToString(CultureInfo.InvariantCulture), PlatformMediaTrackKind.Video, d.VideoTracks[i].Language, d.VideoTracks[i].Label, i == _videoTrack));
                    }
                }

                if (d.HasAudio)
                {
                    for (int i = 0; i < d.AudioTracks.Count; i++)
                    {
                        tracks.Add(new PlatformMediaTrack(i.ToString(CultureInfo.InvariantCulture), PlatformMediaTrackKind.Audio, d.AudioTracks[i].Language, d.AudioTracks[i].Label, i == _audioTrack));
                    }
                }

                for (int i = 0; i < d.TextTracks.Count; i++)
                {
                    tracks.Add(new PlatformMediaTrack(i.ToString(CultureInfo.InvariantCulture), PlatformMediaTrackKind.Text, d.TextTracks[i].Language, d.TextTracks[i].Label, i == _textTrack));
                }

                return tracks;
            }
        }
    }

    /// <summary>The metadata of the URI (<c>title</c>, <c>artist</c>, <c>album</c>, <c>artwork=1</c>).</summary>
    public PlatformMediaMetadata? Metadata => _opened ? _description?.Metadata : null;

    /// <summary>The selected audio track index (tests).</summary>
    public int SelectedAudioTrack => _audioTrack;

    /// <summary>The selected video track index (tests).</summary>
    public int SelectedVideoTrack => _videoTrack;

    /// <summary>The selected text track index, or -1 (tests).</summary>
    public int SelectedTextTrack => _textTrack;

    public void SelectTrack(PlatformMediaTrackKind kind, string? id)
    {
        Action? notify;
        lock (_lock)
        {
            int index = id is null ? -1 : int.Parse(id, CultureInfo.InvariantCulture);
            switch (kind)
            {
                case PlatformMediaTrackKind.Audio when index >= 0:
                    _audioTrack = index;
                    break;
                case PlatformMediaTrackKind.Video when index >= 0:
                    _videoTrack = index;
                    break;
                case PlatformMediaTrackKind.Text:
                    _textTrack = index;
                    break;
            }

            notify = _client.OnTracksChanged;
            if (kind == PlatformMediaTrackKind.Text && _opened)
            {
                notify += ActiveCuesLocked(CurrentPosition());
            }
        }

        notify();
    }

    /// <summary>The cues of the selected text track that show at <paramref name="position"/> (after a seek or a selection).</summary>
    private Action? ActiveCuesLocked(TimeSpan position)
    {
        Action? notify = null;
        if (_description is not { } d || _textTrack < 0)
        {
            return null;
        }

        string id = _textTrack.ToString(CultureInfo.InvariantCulture);
        foreach ((int track, TimeSpan start, TimeSpan end, string text) in d.TextCues)
        {
            if (track == _textTrack && start <= position && position < end)
            {
                notify += () => _client.OnTimedText(id, start, end, text);
            }
        }

        return notify;
    }

    /// <summary>The headless player reads streams: the whole stream into a buffer.</summary>
    public bool CanOpenStream => true;

    /// <summary>The stream opened last (tests).</summary>
    internal PlatformMediaStream? OpenedStream { get; private set; }

    /// <summary>The bytes of the stream opened last (tests).</summary>
    internal byte[]? StreamBuffer { get; private set; }

    /// <summary>
    ///  Opens a stream: its bytes are read into a buffer; a stream whose text is a <c>headless:</c> URI is described
    ///  by it, any other plays with the defaults (audio only for an <c>audio/</c> content type).
    /// </summary>
    public void OpenStream(PlatformMediaStream stream)
    {
        OpenedStream = stream;
        byte[] buffer = new byte[stream.Length];
        int total = 0;
        while (total < buffer.Length)
        {
            int read = stream.ReadAt(total, buffer.AsSpan(total));
            if (read <= 0)
            {
                break;
            }

            total += read;
        }

        StreamBuffer = buffer;
        string text = total < 512 ? System.Text.Encoding.UTF8.GetString(buffer, 0, total).Trim() : string.Empty;
        Uri uri = text.StartsWith("headless:", StringComparison.Ordinal) && Uri.TryCreate(text, UriKind.Absolute, out Uri? described)
            ? described
            : new Uri(stream.ContentType?.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) == true ? "headless://audio" : "headless://video");
        Open(uri);
    }

    public void Open(Uri source)
    {
        int generation;
        lock (_lock)
        {
            generation = ++_generation;
            _opened = false;
            _ended = false;
            _description = null;
            _frame = null;
            _frameIndex = -1;
            _anchorPosition = TimeSpan.Zero;
            _anchorTime = _media.Now;
            _lastMarkerCheck = TimeSpan.Zero;
            _lastCueCheck = TimeSpan.Zero;
            _audioTrack = 0;
            _videoTrack = 0;
            _textTrack = -1;
            IsBuffering = false;
            BufferingProgress = 0;
            DownloadProgress = 0;
        }

        // Opening is asynchronous, as with real media.
        ThreadPool.QueueUserWorkItem(_ => FinishOpen(source, generation));
    }

    private void FinishOpen(Uri source, int generation)
    {
        HeadlessMediaPlayback.Description description = HeadlessMediaPlayback.Describe(source);
        if (description.Failure is { } failure)
        {
            if (generation == _generation)
            {
                _client.OnFailed(failure, failure switch
                {
                    PlatformMediaFailure.NotFound => $"WinForms-NT (headless media): '{source}' was not found.",
                    PlatformMediaFailure.UnsupportedFormat => $"WinForms-NT (headless media): the format of '{source}' is not supported.",
                    _ => $"WinForms-NT (headless media): '{source}' failed.",
                });
            }

            return;
        }

        if (description.Network)
        {
            lock (_lock)
            {
                IsBuffering = true;
            }

            _client.OnBufferingStarted();
            lock (_lock)
            {
                IsBuffering = false;
                BufferingProgress = 1;
            }

            _client.OnBufferingEnded();
        }

        lock (_lock)
        {
            if (generation != _generation || _disposed)
            {
                return;
            }

            _description = description;
            _opened = true;

            // Like GStreamer's playbin, the first text stream is selected by default.
            _textTrack = description.TextTracks.Count > 0 ? 0 : -1;
            DownloadProgress = 1;
            BufferingProgress = 1;
            _anchorTime = _media.Now;
            PublishFrame(_anchorPosition, force: true);
        }

        _client.OnOpened();
        Action? cues;
        lock (_lock)
        {
            cues = generation == _generation ? ActiveCuesLocked(_anchorPosition) : null;
        }

        cues?.Invoke();
        _media.RaiseMediaOpened(source);
    }

    public void Close()
    {
        lock (_lock)
        {
            _generation++;
            _opened = false;
            _description = null;
            _frame = null;
            _frameIndex = -1;
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            _generation++;
        }

        _media.Remove(this);
    }

    /// <summary>Moves playback to the clock (frames, end, script commands). Any thread.</summary>
    internal void Update()
    {
        var notifications = new List<Action>();
        lock (_lock)
        {
            if (!_opened || _rate <= 0 || _ended)
            {
                return;
            }

            TimeSpan position = CurrentPosition();
            if (PublishFrame(position, force: false) is { } frame)
            {
                notifications.Add(frame);
            }

            foreach ((TimeSpan time, string type, string value) in _description!.Markers)
            {
                if (time > _lastMarkerCheck && time <= position)
                {
                    notifications.Add(() => _client.OnScriptCommand(type, value));
                }
            }

            _lastMarkerCheck = position;
            if (_textTrack >= 0)
            {
                string id = _textTrack.ToString(CultureInfo.InvariantCulture);
                foreach ((int track, TimeSpan start, TimeSpan end, string text) in _description.TextCues)
                {
                    if (track == _textTrack && start > _lastCueCheck && start <= position)
                    {
                        notifications.Add(() => _client.OnTimedText(id, start, end, text));
                    }
                }
            }

            _lastCueCheck = position;
            if (position >= _description.Duration)
            {
                _ended = true;
                notifications.Add(_client.OnEnded);
            }
        }

        foreach (Action notify in notifications)
        {
            notify();
        }
    }

    private TimeSpan CurrentPosition()
    {
        TimeSpan position = _anchorPosition + ((_media.Now - _anchorTime) * _rate);
        TimeSpan duration = _description?.Duration ?? TimeSpan.MaxValue;
        return position > duration ? duration : position;
    }

    private void Rebase()
    {
        _anchorPosition = CurrentPosition();
        _anchorTime = _media.Now;
    }

    /// <summary>Publishes the frame of a position if it changed; returns the notification to send outside the lock.</summary>
    private Action? PublishFrame(TimeSpan position, bool force)
    {
        HeadlessMediaPlayback.Description? d = _description;
        if (d is null || !d.HasVideo)
        {
            return null;
        }

        int last = Math.Max(0, (int)Math.Ceiling(d.Duration.TotalSeconds * d.FramesPerSecond) - 1);
        int index = Math.Min(last, (int)Math.Floor(position.TotalSeconds * d.FramesPerSecond));
        if (index == _frameIndex && !force)
        {
            return null;
        }

        if (index != _frameIndex || _frame is null)
        {
            _frameIndex = index;
            Volatile.Write(ref _frame, CreateFrame(_pool, d.Width, d.Height, index, TimeSpan.FromSeconds((double)index / d.FramesPerSecond), ++_sequence));
        }

        return _client.OnNewFrame;
    }

    private static PlatformVideoFrame CreateFrame(PlatformVideoFramePool pool, int width, int height, int index, TimeSpan time, long sequence)
    {
        byte[] pixels = pool.Rent(width, height);
        byte shade = HeadlessMediaPlayback.FrameShade(index);
        int halfX = width / 2, halfY = height / 2;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = ((y * width) + x) * 4;
                (byte b, byte g, byte r) = (x < halfX, y < halfY) switch
                {
                    (true, true) => ((byte)0, (byte)0, (byte)255),
                    (false, true) => ((byte)0, (byte)255, (byte)0),
                    (true, false) => ((byte)255, (byte)0, (byte)0),
                    _ => (shade, shade, shade),
                };
                pixels[i] = b;
                pixels[i + 1] = g;
                pixels[i + 2] = r;
                pixels[i + 3] = 255;
            }
        }

        return pool.Publish(pixels, width, height, time, sequence);
    }
}
