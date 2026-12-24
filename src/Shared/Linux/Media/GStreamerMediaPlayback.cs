// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static System.Windows.Forms.Platform.Linux.GstApi;

namespace System.Windows.Forms.Platform.Linux;

/// <summary>
/// Media through GStreamer 1.x (Linux; docs/MEDIA.md): a <c>playbin</c> per player, with an <c>appsink</c> receiving
/// the video as BGRx frames and the default audio sink (<c>autoaudiosink</c>; <c>WINFORMS_NT_GST_AUDIO_SINK</c> names
/// another, such as <c>fakesink</c>). The codecs are the system's plugins. GStreamer is loaded only when media is
/// opened; without it, opening fails with a message naming the packages to install.
/// </summary>
internal sealed class GStreamerMediaPlayback : IPlatformMediaPlayback
{
    /// <inheritdoc/>
    public string Name => "GStreamer";

    /// <summary>Gets null when GStreamer can be used, otherwise why not (loads GStreamer).</summary>
    public static string? UnavailableReason => EnsureLoaded();

    /// <inheritdoc/>
    public IPlatformMediaPlayer CreatePlayer(IPlatformMediaPlayerClient client) =>
        EnsureLoaded() is { } reason ? new UnavailableMediaPlayer(client, PlatformMediaFailure.NoBackend, reason) : new GStreamerMediaPlaybackPlayer(client);
}

/// <summary>A <c>playbin</c> pipeline.</summary>
internal sealed unsafe class GStreamerMediaPlaybackPlayer : IPlatformMediaPlayer
{
    private static nint s_callbacks;
    private static nint s_textCallbacks;
    private static nint s_sourceCallbacks;

    private readonly IPlatformMediaPlayerClient _client;
    private readonly object _lock = new();
    private readonly object _frameLock = new();
    private volatile bool _acceptFrames;
    private readonly nint _playbin;
    private readonly nint _appsink;
    private readonly nint _textSink;
    private readonly nint _panorama;
    private readonly nint _bus;
    private readonly Thread _busThread;
    private GCHandle _self;
    private volatile bool _disposed;
    private bool _audioFallback;

    /// <summary>Set when the default audio output failed once: later players play without sound from the start.</summary>
    private static volatile bool s_noAudioOutput;

    // State (under _lock).
    private Uri? _source;
    private bool _opening;
    private bool _opened;
    private bool _buffering;
    private double _rate;
    private double _pipelineRate = 1;
    private TimeSpan? _pendingSeek;
    private TimeSpan _lastPosition;
    private TimeSpan? _duration;
    private bool _hasAudio;
    private bool _hasVideo;
    private int _bufferingPercent = 100;
    private bool _local;
    private double _volume = 0.5;
    private double _balance;

    private PlatformVideoFrame? _frame;
    private readonly PlatformVideoFramePool _pool = new();
    private long _sequence;
    private PlatformMediaMetadata? _metadata;
    private PlatformMediaStream? _stream;
    private long _streamOffset;
    private volatile int _selectedText = -1;

    // An audio stream chosen while paused: playbin switches it when playback starts. Switching playbin's audio
    // selector while paused leaves its streaming threads blocked so that the next flushing seek never returns.
    private int _pendingAudio = -1;
    private int _width;
    private int _height;

    internal GStreamerMediaPlaybackPlayer(IPlatformMediaPlayerClient client)
    {
        _client = client;
        _playbin = Make("playbin", null);
        if (_playbin == 0)
        {
            throw new InvalidOperationException("WinForms-NT: GStreamer's playbin element is missing (install gstreamer1.0-plugins-base).");
        }

        _self = GCHandle.Alloc(this, GCHandleType.Weak);

        // Video: BGRA frames with square pixels (videoconvert makes them opaque), to an appsink that keeps the latest
        // frame; copied in one block into a pooled, pinned buffer that the player draws without copying again.
        _appsink = Make("appsink", null);
        if (_appsink != 0)
        {
            fixed (byte* caps = Utf8("video/x-raw,format=BGRA,pixel-aspect-ratio=1/1"))
            {
                nint c = gst_caps_from_string(caps);
                gst_app_sink_set_caps(_appsink, c);
                gst_mini_object_unref(c);
            }

            gst_app_sink_set_max_buffers(_appsink, 2);
            gst_app_sink_set_drop(_appsink, 1);
            gst_app_sink_set_callbacks(_appsink, Callbacks(), GCHandle.ToIntPtr(_self), 0);
            SetObject(_playbin, "video-sink", _appsink);
        }

        // Text streams (subtitles of the media): to an appsink instead of the overlay, so that WinForms-NT draws them
        // (docs/MEDIA.md, Captions). Not synchronized (the cues carry their times) and not prerolled (sparse).
        _textSink = Make("appsink", null);
        if (_textSink != 0)
        {
            fixed (byte* caps = Utf8("text/x-raw"))
            {
                nint c = gst_caps_from_string(caps);
                gst_app_sink_set_caps(_textSink, c);
                gst_mini_object_unref(c);
            }

            SetBoolean(_textSink, "sync", false);
            SetBoolean(_textSink, "async", false);
            gst_app_sink_set_max_buffers(_textSink, 0);
            gst_app_sink_set_callbacks(_textSink, TextCallbacks(), GCHandle.ToIntPtr(_self), 0);
            SetObject(_playbin, "text-sink", _textSink);
        }

        // Audio: the default sink (or the one asked for), with a panorama filter for the balance.
        if (Environment.GetEnvironmentVariable("WINFORMS_NT_GST_AUDIO_SINK") is { Length: > 0 } sinkName && Make(sinkName, null) is var audioSink and not 0)
        {
            SetObject(_playbin, "audio-sink", audioSink);
            _audioFallback = true;
        }
        else if (s_noAudioOutput)
        {
            UseSilentAudioSink();
        }

        _panorama = Make("audiopanorama", null);
        if (_panorama != 0)
        {
            SetObject(_playbin, "audio-filter", _panorama);
        }

        SetDouble(_playbin, "volume", _volume);

        // Streams: playbin makes an appsrc for "appsrc://" URIs and hands it over through "source-setup".
        fixed (byte* signal = "source-setup"u8)
        {
            g_signal_connect_data(_playbin, signal, (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnSourceSetup, GCHandle.ToIntPtr(_self), 0, 0);
        }

        _bus = gst_element_get_bus(_playbin);
        _busThread = new Thread(BusLoop) { IsBackground = true, Name = "WinForms-NT GStreamer bus" };
        _busThread.Start();
    }

    public double Rate
    {
        get => _rate;
        set
        {
            lock (_lock)
            {
                _rate = Math.Max(0, value);
                ApplyRateLocked();
            }
        }
    }

    public TimeSpan Position
    {
        get
        {
            lock (_lock)
            {
                if (_pendingSeek is { } pending)
                {
                    return pending;
                }

                if (_opened)
                {
                    long position;
                    if (gst_element_query_position(_playbin, FormatTime, &position) != 0 && position >= 0)
                    {
                        _lastPosition = TimeSpan.FromTicks(position / 100);
                    }
                }

                return _duration is { } d && _lastPosition > d ? d : _lastPosition;
            }
        }

        set
        {
            lock (_lock)
            {
                TimeSpan position = value < TimeSpan.Zero ? TimeSpan.Zero : value;
                _lastPosition = position;
                if (!_opened)
                {
                    _pendingSeek = position;
                    return;
                }

                Seek(position);
            }
        }
    }

    public TimeSpan? Duration => _duration;

    public double Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0, 1);
            SetDouble(_playbin, "volume", _volume);
        }
    }

    public double Balance
    {
        get => _balance;
        set
        {
            _balance = Math.Clamp(value, -1, 1);
            if (_panorama != 0)
            {
                SetFloat(_panorama, "panorama", (float)_balance);
            }
        }
    }

    public bool IsScrubbingEnabled { get; set; }

    public bool HasAudio => _hasAudio;

    public bool HasVideo => _hasVideo;

    public int NaturalWidth => _hasVideo ? _width : 0;

    public int NaturalHeight => _hasVideo ? _height : 0;

    public bool IsBuffering => _buffering;

    public double BufferingProgress => _bufferingPercent / 100.0;

    public double DownloadProgress => _local || _opened ? 1 : _bufferingPercent / 100.0;

    public bool CanPause => true;

    public PlatformVideoFrame? CurrentFrame => Volatile.Read(ref _frame);

    /// <summary>The global tags of the media: title, artist, album, image.</summary>
    public PlatformMediaMetadata? Metadata
    {
        get
        {
            lock (_lock)
            {
                return _metadata;
            }
        }
    }

    /// <summary>
    ///  The tags of the audio stream of audio-only media (ID3, Vorbis comments, MP4 atoms: title, artist, album,
    ///  cover): music files carry their metadata there. Media with video keep to the global tags (stream titles of a
    ///  movie name its tracks).
    /// </summary>
    private void ReadAudioStreamTagsLocked()
    {
        int current = Math.Max(0, GetInt(_playbin, "current-audio"));
        nint tags = EmitIntToBoxed(_playbin, "get-audio-tags", current, gst_tag_list_get_type());
        if (tags == 0)
        {
            return;
        }

        PlatformMediaMetadata old = _metadata ?? new PlatformMediaMetadata(null, null, null, null);
        PlatformMediaMetadata merged = new(old.Title ?? TagString(tags, "title"), old.Artist ?? TagString(tags, "artist"), old.Album ?? TagString(tags, "album"),
            old.Artwork ?? TagImage(tags, "image") ?? TagImage(tags, "preview-image"));
        gst_mini_object_unref(tags);
        if (merged.Title is not null || merged.Artist is not null || merged.Album is not null || merged.Artwork is not null)
        {
            _metadata = merged;
        }
    }

    /// <summary>The bytes of an image tag (a sample), or null.</summary>
    [SkipLocalsInit]
    private static byte[]? TagImage(nint tags, string tag)
    {
        nint sample = 0;
        fixed (byte* t = Utf8(tag))
        {
            if (gst_tag_list_get_sample(tags, t, &sample) == 0 || sample == 0)
            {
                return null;
            }
        }

        try
        {
            nint buffer = gst_sample_get_buffer(sample);
            byte* map = stackalloc byte[128];
            new Span<byte>(map, 128).Clear();
            if (buffer == 0 || gst_buffer_map(buffer, (nint)map, 1) == 0)
            {
                return null;
            }

            try
            {
                long size = *(long*)(map + 24);
                return size is > 0 and < (32 << 20) ? new ReadOnlySpan<byte>(*(byte**)(map + 16), (int)size).ToArray() : null;
            }
            finally
            {
                gst_buffer_unmap(buffer, (nint)map);
            }
        }
        finally
        {
            gst_mini_object_unref(sample);
        }
    }

    /// <summary>The audio, video and text streams (playbin's <c>n-*</c>, <c>current-*</c> and <c>get-*-tags</c>).</summary>
    public IReadOnlyList<PlatformMediaTrack> Tracks
    {
        get
        {
            var tracks = new List<PlatformMediaTrack>();
            lock (_lock)
            {
                if (!_opened)
                {
                    return tracks;
                }

                AddTracks(tracks, PlatformMediaTrackKind.Video, "n-video", "current-video", "get-video-tags", null);
                AddTracks(tracks, PlatformMediaTrackKind.Audio, "n-audio", "current-audio", "get-audio-tags", _pendingAudio >= 0 ? _pendingAudio : null);
                AddTracks(tracks, PlatformMediaTrackKind.Text, "n-text", "current-text", "get-text-tags", _selectedText);
            }

            return tracks;
        }
    }

    private void AddTracks(List<PlatformMediaTrack> tracks, PlatformMediaTrackKind kind, string count, string current, string tagsSignal, int? selection)
    {
        int n = GetInt(_playbin, count);
        int selected = selection ?? GetInt(_playbin, current);
        if (selection is null && selected < 0 && n > 0)
        {
            selected = 0; // -1 is "automatic": the first stream plays
        }

        for (int i = 0; i < n; i++)
        {
            nint tags = EmitIntToBoxed(_playbin, tagsSignal, i, gst_tag_list_get_type());
            string? language = TagString(tags, "language-code") ?? TagString(tags, "language-name");
            string? title = TagString(tags, "title");
            if (tags != 0)
            {
                gst_mini_object_unref(tags);
            }

            tracks.Add(new PlatformMediaTrack(i.ToString(System.Globalization.CultureInfo.InvariantCulture), kind, language, title, i == selected));
        }
    }

    /// <summary>Selects a stream: <c>current-audio</c>, <c>current-video</c>; text: <c>current-text</c> with the TEXT flag, or the flag cleared for none.</summary>
    public void SelectTrack(PlatformMediaTrackKind kind, string? id)
    {
        int index = id is not null && int.TryParse(id, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int i) ? i : -1;
        lock (_lock)
        {
            switch (kind)
            {
                case PlatformMediaTrackKind.Audio when index >= 0:
                    if (_opened && !(_rate > 0 && !_buffering))
                    {
                        _pendingAudio = index;
                    }
                    else
                    {
                        _pendingAudio = -1;
                        SetInt(_playbin, "current-audio", index);
                    }

                    break;
                case PlatformMediaTrackKind.Video when index >= 0:
                    SetInt(_playbin, "current-video", index);
                    break;
                case PlatformMediaTrackKind.Text:
                {
                    // The text streams stay linked (toggling playbin's TEXT flag while playing does not switch
                    // streams reliably); without a selection their cues are dropped here.
                    bool changed = index >= 0 && GetInt(_playbin, "current-text") != index;
                    _selectedText = index;
                    if (index >= 0)
                    {
                        SetInt(_playbin, "current-text", index);
                    }

                    if (changed && _opened)
                    {
                        // The text sink is not synchronized, so the selector has passed the cues of the other streams
                        // already: a flushing seek to the position sends the new stream's cues again.
                        long position = 0;
                        if (gst_element_query_position(_playbin, FormatTime, &position) != 0 && position >= 0)
                        {
                            Seek(TimeSpan.FromTicks(position / 100));
                        }
                    }

                    break;
                }
            }
        }

        _client.OnTracksChanged();
    }

    /// <summary>GStreamer reads streams through an <c>appsrc</c> in random-access mode (seekable).</summary>
    public bool CanOpenStream => true;

    /// <summary>Opens a stream: playbin's source is an appsrc whose data and seeks come from <paramref name="stream"/>.</summary>
    public void OpenStream(PlatformMediaStream stream) => OpenCore(new Uri("appsrc://"), stream);

    public void Open(Uri source)
    {
        if (source.IsFile && !System.IO.File.Exists(source.LocalPath))
        {
            Close();
            ThreadPool.QueueUserWorkItem(_ => _client.OnFailed(PlatformMediaFailure.NotFound, $"WinForms-NT (GStreamer): '{source.LocalPath}' was not found."));
            return;
        }

        OpenCore(source, null);
    }

    private void OpenCore(Uri source, PlatformMediaStream? stream)
    {
        lock (_lock)
        {
            gst_element_set_state(_playbin, StateNull);

            // Drop the messages of what was open (an error of the previous attempt must not fail this one).
            gst_bus_set_flushing(_bus, 1);
            gst_bus_set_flushing(_bus, 0);
            ResetLocked();
            _source = source;
            _stream = stream;
            Interlocked.Exchange(ref _streamOffset, 0);
            _acceptFrames = true;
            _local = source.IsFile || stream is not null;
            _opening = true;
            SetString(_playbin, "uri", source.AbsoluteUri);

            // Preroll: the first frame and the stream information, then MediaOpened (ASYNC_DONE).
            gst_element_set_state(_playbin, StatePaused);
        }
    }

    public void Close()
    {
        lock (_lock)
        {
            gst_element_set_state(_playbin, StateNull);
            ResetLocked();
        }
    }

    private void ResetLocked()
    {
        _source = null;
        _stream = null;
        _opening = false;
        _opened = false;
        _buffering = false;
        _bufferingPercent = 100;
        _pendingSeek = null;
        _lastPosition = TimeSpan.Zero;
        _duration = null;
        _hasAudio = false;
        _hasVideo = false;
        _metadata = null;
        _pipelineRate = 1;
        _selectedText = -1;
        _pendingAudio = -1;
        lock (_frameLock)
        {
            _acceptFrames = false;
            _width = 0;
            _height = 0;
            Volatile.Write(ref _frame, null);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        lock (_lock)
        {
            gst_element_set_state(_playbin, StateNull);
        }

        _busThread.Join(1000);
        gst_object_unref(_bus);
        gst_object_unref(_playbin);
        _self.Free();
    }

    private void Seek(TimeSpan position)
    {
        _pendingSeek = null;
        long ns = position.Ticks * 100;
        double rate = _rate > 0 ? _rate : _pipelineRate;
        SeekPipeline(rate, ns);
        _pipelineRate = rate;
    }

    /// <summary>
    ///  A flushing seek of the whole pipeline. With text streams it is sent to the video sink (the audio sink without
    ///  video): playbin sends it through the text streams first, and GStreamer 1.28's input-selector deadlocks when a
    ///  seek passes through it after another stream was selected (it holds the read lock of its active pad while the
    ///  demuxer sends the flush back through it on the same thread, where the pending switch takes the write lock).
    ///  From any sink the seek reaches the demuxer, which flushes and seeks every stream.
    /// </summary>
    private void SeekPipeline(double rate, long position)
    {
        nint sink = GetInt(_playbin, "n-text") > 0 ? GetObject(_playbin, _hasVideo ? "video-sink" : "audio-sink") : 0;
        gst_element_seek(sink != 0 ? sink : _playbin, rate, FormatTime, SeekFlagFlush | SeekFlagAccurate, SeekTypeSet, position, SeekTypeNone, -1);
        if (sink != 0)
        {
            gst_object_unref(sink);
        }
    }

    private void ApplyRateLocked()
    {
        if (!_opened)
        {
            return;
        }

        if (_rate > 0 && Math.Abs(_rate - _pipelineRate) > 1e-9)
        {
            // A rate change is a seek from the current position.
            long position = 0;
            gst_element_query_position(_playbin, FormatTime, &position);
            SeekPipeline(_rate, Math.Max(0, position));
            _pipelineRate = _rate;
        }

        // While buffering, the pipeline stays paused; BufferingEnded restores the state.
        gst_element_set_state(_playbin, _rate > 0 && !_buffering ? StatePlaying : StatePaused);
        if (_pendingAudio >= 0 && _rate > 0 && !_buffering)
        {
            SetInt(_playbin, "current-audio", _pendingAudio);
            _pendingAudio = -1;
        }
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Bus
    // -----------------------------------------------------------------------------------------------------------------

    private void BusLoop()
    {
        const int Mask = MessageEos | MessageError | MessageBuffering | MessageDurationChanged | MessageAsyncDone | MessageTag;
        while (!_disposed)
        {
            nint message = gst_bus_timed_pop_filtered(_bus, 100_000_000UL, Mask);
            if (message == 0)
            {
                continue;
            }

            try
            {
                Handle(message);
            }
            catch (Exception e)
            {
                System.Diagnostics.Trace.WriteLine("WinForms-NT GStreamer: " + e);
            }
            finally
            {
                gst_mini_object_unref(message);
            }
        }
    }

    private void Handle(nint message)
    {
        int type = *(int*)(message + MessageTypeOffset);
        switch (type)
        {
            case MessageAsyncDone:
            {
                bool opened = false;
                lock (_lock)
                {
                    if (_opening && !_opened)
                    {
                        _opening = false;
                        _opened = true;
                        opened = true;
                        long duration;
                        if (gst_element_query_duration(_playbin, FormatTime, &duration) != 0 && duration > 0)
                        {
                            _duration = TimeSpan.FromTicks(duration / 100);
                        }

                        _hasVideo = GetInt(_playbin, "n-video") > 0;
                        _hasAudio = GetInt(_playbin, "n-audio") > 0;
                        if (!_hasVideo && _hasAudio)
                        {
                            ReadAudioStreamTagsLocked();
                        }

                        if (_pendingSeek is { } seek && seek > TimeSpan.Zero)
                        {
                            Seek(seek);
                        }

                        _pendingSeek = null;
                        ApplyRateLocked();
                    }
                }

                if (opened)
                {
                    _client.OnOpened();
                }

                break;
            }

            case MessageTag:
            {
                nint tags = 0;
                gst_message_parse_tag(message, &tags);
                if (tags == 0)
                {
                    break;
                }

                // Global tags only (ID3, Vorbis comments, container titles): stream titles name a stream, not the media.
                bool changed = false;
                if (gst_tag_list_get_scope(tags) == 0 /* GST_TAG_SCOPE_GLOBAL */)
                {
                    string? title = TagString(tags, "title"), artist = TagString(tags, "artist"), album = TagString(tags, "album");
                    byte[]? image = TagImage(tags, "image") ?? TagImage(tags, "preview-image");
                    lock (_lock)
                    {
                        PlatformMediaMetadata old = _metadata ?? new PlatformMediaMetadata(null, null, null, null);
                        PlatformMediaMetadata merged = new(title ?? old.Title, artist ?? old.Artist, album ?? old.Album, image ?? old.Artwork);
                        if (merged != old)
                        {
                            _metadata = merged;
                            changed = true;
                        }
                    }
                }

                gst_mini_object_unref(tags);
                if (changed)
                {
                    _client.OnMetadataChanged();
                }

                break;
            }

            case MessageDurationChanged:
            {
                lock (_lock)
                {
                    long duration;
                    if (_opened && gst_element_query_duration(_playbin, FormatTime, &duration) != 0 && duration > 0)
                    {
                        _duration = TimeSpan.FromTicks(duration / 100);
                    }
                }

                break;
            }

            case MessageEos:
                lock (_lock)
                {
                    if (_duration is { } d)
                    {
                        _lastPosition = d;
                    }
                }

                _client.OnEnded();
                break;

            case MessageError:
            {
                nint error = 0, debug = 0;
                gst_message_parse_error(message, &error, &debug);
                uint domain = error == 0 ? 0 : *(uint*)error;
                int code = error == 0 ? 0 : *(int*)(error + 4);
                string text = ErrorMessage(error) ?? "unknown error";
                if (error != 0)
                {
                    g_error_free(error);
                }

                if (debug != 0)
                {
                    g_free(debug);
                }

                PlatformMediaFailure failure = PlatformMediaFailure.Other;
                bool local, wasOpening;
                Uri? source;
                lock (_lock)
                {
                    local = _local;
                    wasOpening = _opening;
                    source = _source;
                    _opening = false;
                }

                if (domain == gst_resource_error_quark())
                {
                    // GST_RESOURCE_ERROR_NOT_FOUND (3), OPEN_READ (5), READ (9)
                    failure = code is 3 or 5 or 9 ? (local ? PlatformMediaFailure.NotFound : PlatformMediaFailure.DownloadFailed) : PlatformMediaFailure.Other;
                }
                else if (domain == gst_stream_error_quark())
                {
                    // TYPE_NOT_FOUND (4), WRONG_TYPE (5), CODEC_NOT_FOUND (6), DECODE (7), DEMUX (9), FORMAT (11)
                    failure = code is 4 or 5 or 6 or 7 or 9 or 11 ? PlatformMediaFailure.UnsupportedFormat : PlatformMediaFailure.Other;
                }

                if (failure == PlatformMediaFailure.Other && wasOpening && source is not null && !_audioFallback)
                {
                    // Usually the audio output: autoaudiosink fails without a sound server or device. Play without
                    // sound rather than not at all (as Windows does without an audio device).
                    if (UseSilentAudioSink())
                    {
                        System.Diagnostics.Trace.WriteLine("WinForms-NT GStreamer: " + text + " Playing without audio output.");
                        s_noAudioOutput = true;
                        Open(source);
                        break;
                    }
                }

                _client.OnFailed(failure, "WinForms-NT (GStreamer): " + text);
                break;
            }

            case MessageBuffering:
            {
                int percent = 100;
                gst_message_parse_buffering(message, &percent);
                bool started = false, ended = false;
                lock (_lock)
                {
                    _bufferingPercent = percent;
                    if (percent < 100 && !_buffering && !_local)
                    {
                        _buffering = started = true;
                        if (_opened)
                        {
                            gst_element_set_state(_playbin, StatePaused);
                        }
                    }
                    else if (percent >= 100 && _buffering)
                    {
                        _buffering = false;
                        ended = true;
                        ApplyRateLocked();
                    }
                }

                if (started)
                {
                    _client.OnBufferingStarted();
                }

                if (ended)
                {
                    _client.OnBufferingEnded();
                }

                break;
            }
        }
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Frames (GStreamer's streaming threads)
    // -----------------------------------------------------------------------------------------------------------------

    private static nint Callbacks()
    {
        if (s_callbacks == 0)
        {
            // GstAppSinkCallbacks: eos, new_preroll, new_sample, new_event, propose_allocation, padding (copied by
            // the appsink; zeroed generously for newer versions).
            nint callbacks = (nint)NativeMemory.AllocZeroed(16, (nuint)sizeof(nint));
            ((nint*)callbacks)[1] = (nint)(delegate* unmanaged<nint, nint, int>)&OnNewPreroll;
            ((nint*)callbacks)[2] = (nint)(delegate* unmanaged<nint, nint, int>)&OnNewSample;
            s_callbacks = callbacks;
        }

        return s_callbacks;
    }

    [UnmanagedCallersOnly]
    private static int OnNewPreroll(nint appsink, nint userData) => Deliver(appsink, userData, preroll: true);

    [UnmanagedCallersOnly]
    private static int OnNewSample(nint appsink, nint userData) => Deliver(appsink, userData, preroll: false);

    private static int Deliver(nint appsink, nint userData, bool preroll)
    {
        nint sample = preroll ? gst_app_sink_pull_preroll(appsink) : gst_app_sink_pull_sample(appsink);
        if (sample == 0)
        {
            return 0;
        }

        try
        {
            if (GCHandle.FromIntPtr(userData).Target is GStreamerMediaPlaybackPlayer player && !player._disposed)
            {
                player.OnSample(sample);
            }
        }
        catch (Exception e)
        {
            System.Diagnostics.Trace.WriteLine("WinForms-NT GStreamer frame: " + e);
        }
        finally
        {
            gst_mini_object_unref(sample);
        }

        return 0; // GST_FLOW_OK
    }

    [SkipLocalsInit]
    private void OnSample(nint sample)
    {
        nint caps = gst_sample_get_caps(sample);
        nint buffer = gst_sample_get_buffer(sample);
        if (caps == 0 || buffer == 0)
        {
            return;
        }

        nint structure = gst_caps_get_structure(caps, 0);
        int width = 0, height = 0;
        fixed (byte* w = "width"u8)
        fixed (byte* h = "height"u8)
        {
            if (gst_structure_get_int(structure, w, &width) == 0 || gst_structure_get_int(structure, h, &height) == 0 || width <= 0 || height <= 0)
            {
                return;
            }
        }

        // GstMapInfo: memory, flags, data (16), size (24), maxsize, user_data[4], reserved[4].
        byte* map = stackalloc byte[128];
        new Span<byte>(map, 128).Clear();
        if (gst_buffer_map(buffer, (nint)map, 1 /* GST_MAP_READ */) == 0)
        {
            return;
        }

        byte[] pixels;
        try
        {
            byte* data = *(byte**)(map + 16);
            long size = *(long*)(map + 24);
            int rowBytes = width * 4;
            int stride = (int)(size / height);
            if (stride < rowBytes)
            {
                return;
            }

            pixels = _pool.Rent(width, height);
            PlatformVideoFramePool.CopyBgra(data, stride, pixels, width, height, setAlpha: false);
        }
        finally
        {
            gst_buffer_unmap(buffer, (nint)map);
        }

        ulong pts = *(ulong*)(buffer + BufferPtsOffset);
        TimeSpan time = pts == ulong.MaxValue ? TimeSpan.Zero : TimeSpan.FromTicks((long)(pts / 100));
        // Not under _lock: the UI and bus threads hold it while they change the pipeline's state or seek, which wait for
        // this streaming thread.
        lock (_frameLock)
        {
            if (!_acceptFrames)
            {
                _pool.Return(pixels);
                return;
            }

            _width = width;
            _height = height;
            Volatile.Write(ref _frame, _pool.Publish(pixels, width, height, time, ++_sequence));
        }

        _client.OnNewFrame();
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Text (GStreamer's streaming threads)
    // -----------------------------------------------------------------------------------------------------------------

    private static nint TextCallbacks()
    {
        if (s_textCallbacks == 0)
        {
            nint callbacks = (nint)NativeMemory.AllocZeroed(16, (nuint)sizeof(nint));
            ((nint*)callbacks)[1] = (nint)(delegate* unmanaged<nint, nint, int>)&OnTextPreroll;
            ((nint*)callbacks)[2] = (nint)(delegate* unmanaged<nint, nint, int>)&OnTextSample;
            s_textCallbacks = callbacks;
        }

        return s_textCallbacks;
    }

    [UnmanagedCallersOnly]
    private static int OnTextPreroll(nint appsink, nint userData) => DeliverText(appsink, userData, preroll: true);

    [UnmanagedCallersOnly]
    private static int OnTextSample(nint appsink, nint userData) => DeliverText(appsink, userData, preroll: false);

    private static int DeliverText(nint appsink, nint userData, bool preroll)
    {
        nint sample = preroll ? gst_app_sink_pull_preroll(appsink) : gst_app_sink_pull_sample(appsink);
        if (sample == 0)
        {
            return 0;
        }

        try
        {
            if (GCHandle.FromIntPtr(userData).Target is GStreamerMediaPlaybackPlayer player && !player._disposed)
            {
                player.OnTextSample(sample);
            }
        }
        catch (Exception e)
        {
            System.Diagnostics.Trace.WriteLine("WinForms-NT GStreamer text: " + e);
        }
        finally
        {
            gst_mini_object_unref(sample);
        }

        return 0;
    }

    [SkipLocalsInit]
    private void OnTextSample(nint sample)
    {
        nint buffer = gst_sample_get_buffer(sample);
        if (buffer == 0 || !_acceptFrames)
        {
            return;
        }

        ulong pts = *(ulong*)(buffer + BufferPtsOffset);
        ulong duration = *(ulong*)(buffer + BufferDurationOffset);
        if (pts == ulong.MaxValue)
        {
            return;
        }

        byte* map = stackalloc byte[128];
        new Span<byte>(map, 128).Clear();
        if (gst_buffer_map(buffer, (nint)map, 1 /* GST_MAP_READ */) == 0)
        {
            return;
        }

        string text;
        try
        {
            byte* data = *(byte**)(map + 16);
            long size = *(long*)(map + 24);
            text = size <= 0 ? string.Empty : System.Text.Encoding.UTF8.GetString(data, (int)Math.Min(size, 1 << 20)).TrimEnd('\0');
        }
        finally
        {
            gst_buffer_unmap(buffer, (nint)map);
        }

        // Pango markup (subparse and the demuxers' default) is the cue markup WinForms-NT parses: <b>, <i>, <u>, entities.
        TimeSpan start = TimeSpan.FromTicks((long)(pts / 100));
        TimeSpan? end = duration == ulong.MaxValue ? null : start + TimeSpan.FromTicks((long)(duration / 100));
        int track = _selectedText;
        if (track < 0)
        {
            return;
        }

        _client.OnTimedText(track.ToString(System.Globalization.CultureInfo.InvariantCulture), start, end, text);
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Stream source (appsrc; GStreamer's threads)
    // -----------------------------------------------------------------------------------------------------------------

    [UnmanagedCallersOnly]
    private static void OnSourceSetup(nint playbin, nint source, nint userData)
    {
        try
        {
            if (GCHandle.FromIntPtr(userData).Target is GStreamerMediaPlaybackPlayer player && player._stream is { } stream)
            {
                gst_app_src_set_size(source, stream.Length);
                gst_app_src_set_stream_type(source, 2 /* GST_APP_STREAM_TYPE_RANDOM_ACCESS */);
                // No caps: typefind finds the container from the bytes.
                gst_app_src_set_callbacks(source, SourceCallbacks(), userData, 0);
            }
        }
        catch (Exception e)
        {
            System.Diagnostics.Trace.WriteLine("WinForms-NT GStreamer stream: " + e);
        }
    }

    private static nint SourceCallbacks()
    {
        if (s_sourceCallbacks == 0)
        {
            // GstAppSrcCallbacks: need_data, enough_data, seek_data, padding.
            nint callbacks = (nint)NativeMemory.AllocZeroed(16, (nuint)sizeof(nint));
            ((nint*)callbacks)[0] = (nint)(delegate* unmanaged<nint, uint, nint, void>)&OnNeedData;
            ((nint*)callbacks)[1] = (nint)(delegate* unmanaged<nint, nint, void>)&OnEnoughData;
            ((nint*)callbacks)[2] = (nint)(delegate* unmanaged<nint, ulong, nint, int>)&OnSeekData;
            s_sourceCallbacks = callbacks;
        }

        return s_sourceCallbacks;
    }

    [UnmanagedCallersOnly]
    private static void OnNeedData(nint source, uint length, nint userData)
    {
        try
        {
            if (GCHandle.FromIntPtr(userData).Target is not GStreamerMediaPlaybackPlayer { _disposed: false } player || player._stream is not { } stream)
            {
                gst_app_src_end_of_stream(source);
                return;
            }

            int size = length is 0 or uint.MaxValue ? 64 * 1024 : (int)Math.Min(length, 1024 * 1024);
            byte[] data = System.Buffers.ArrayPool<byte>.Shared.Rent(size);
            try
            {
                long offset = Interlocked.Read(ref player._streamOffset);
                int read = stream.ReadAt(offset, data.AsSpan(0, size));
                if (read <= 0)
                {
                    gst_app_src_end_of_stream(source);
                    return;
                }

                nint buffer = gst_buffer_new_allocate(0, (nuint)read, 0);
                fixed (byte* p = data)
                {
                    gst_buffer_fill(buffer, 0, p, (nuint)read);
                }

                *(ulong*)(buffer + BufferOffsetOffset) = (ulong)offset;
                Interlocked.Add(ref player._streamOffset, read);
                gst_app_src_push_buffer(source, buffer); // takes the buffer
            }
            finally
            {
                System.Buffers.ArrayPool<byte>.Shared.Return(data);
            }
        }
        catch (Exception e)
        {
            System.Diagnostics.Trace.WriteLine("WinForms-NT GStreamer stream: " + e);
        }
    }

    [UnmanagedCallersOnly]
    private static void OnEnoughData(nint source, nint userData)
    {
    }

    [UnmanagedCallersOnly]
    private static int OnSeekData(nint source, ulong offset, nint userData)
    {
        if (GCHandle.FromIntPtr(userData).Target is GStreamerMediaPlaybackPlayer player && player._stream is { } stream && (long)offset <= stream.Length)
        {
            Interlocked.Exchange(ref player._streamOffset, (long)offset);
            return 1;
        }

        return 0;
    }

    /// <summary>Plays the audio into a <c>fakesink</c> (synchronized to the clock) instead of the default output.</summary>
    private bool UseSilentAudioSink()
    {
        _audioFallback = true;
        nint sink = Make("fakesink", null);
        if (sink == 0)
        {
            return false;
        }

        SetBoolean(sink, "sync", true);
        SetObject(_playbin, "audio-sink", sink);
        return true;
    }

    private static nint Make(string factory, string? name)
    {
        fixed (byte* f = Utf8(factory))
        {
            return gst_element_factory_make(f, null);
        }
    }
}
