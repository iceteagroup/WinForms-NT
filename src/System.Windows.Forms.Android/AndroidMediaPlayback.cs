// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using global::Android.Content;
using global::Android.Media;
using global::Android.OS;
using AMediaPlayer = global::Android.Media.MediaPlayer;

namespace System.Windows.Forms.Platform.Android;

/// <summary>
/// Media on Android (docs/MEDIA.md): <c>android.media.MediaPlayer</c> plays the audio and decodes the video into an
/// <c>ImageReader</c> surface (YUV 4:2:0 frames, converted to BGRA). The codecs are the device's. The player's
/// callbacks run on a thread of their own (a <c>HandlerThread</c>).
/// </summary>
internal sealed class AndroidMediaPlayback : IPlatformMediaPlayback
{
    private readonly Context _context;

    /// <summary>Initializes a new instance of the <see cref="AndroidMediaPlayback"/> class.</summary>
    public AndroidMediaPlayback(Context context) => _context = context;

    /// <inheritdoc/>
    public string Name => "Android";

    /// <inheritdoc/>
    public IPlatformMediaPlayer CreatePlayer(IPlatformMediaPlayerClient client) => new AndroidMediaPlaybackPlayer(_context, client);
}

/// <summary>An <c>android.media.MediaPlayer</c> with an <c>ImageReader</c> for the frames.</summary>
internal sealed class AndroidMediaPlaybackPlayer : Java.Lang.Object, IPlatformMediaPlayer,
    AMediaPlayer.IOnPreparedListener, AMediaPlayer.IOnCompletionListener, AMediaPlayer.IOnErrorListener,
    AMediaPlayer.IOnInfoListener, AMediaPlayer.IOnBufferingUpdateListener, AMediaPlayer.IOnSeekCompleteListener,
    AMediaPlayer.IOnTimedTextListener, AMediaPlayer.IOnSubtitleDataListener,
    ImageReader.IOnImageAvailableListener
{
    // MediaPlayer.TrackInfo track types.
    private const int TrackTypeVideo = 1;
    private const int TrackTypeAudio = 2;
    private const int TrackTypeTimedText = 3;
    private const int TrackTypeSubtitle = 4;

    private const int MediaInfoBufferingStart = 701;
    private const int MediaInfoBufferingEnd = 702;

    private readonly Context _context;
    private readonly IPlatformMediaPlayerClient _client;
    private readonly HandlerThread _thread;
    private readonly Handler _handler;
    private readonly object _lock = new();
    private AMediaPlayer? _player;
    private ImageReader? _reader;
    private bool _opened;
    private bool _local;
    private double _rate;
    private TimeSpan _pendingSeek;
    private int _seeks;
    private TimeSpan? _duration;
    private bool _hasVideo;
    private bool _hasAudio;
    private int _width;
    private int _height;
    private bool _buffering;
    private int _bufferingPercent;
    private double _volume = 0.5;
    private double _balance;
    private PlatformVideoFrame? _frame;
    private readonly PlatformVideoFramePool _pool = new();
    private long _sequence;
    private bool _disposed;
    private IReadOnlyList<PlatformMediaTrack> _tracks = Array.Empty<PlatformMediaTrack>();
    private PlatformMediaMetadata? _metadata;
    private Uri? _source;
    private PlatformMediaStream? _stream;

    /// <summary>The metadata of a local file or a stream (MediaMetadataRetriever: title, artist, album, embedded picture).</summary>
    public PlatformMediaMetadata? Metadata => Volatile.Read(ref _metadata);

    private void ReadMetadata()
    {
        if (_stream is null && _source is not { IsFile: true })
        {
            return; // network media: the retriever would download it again
        }

        try
        {
            using MediaMetadataRetriever retriever = new();
            if (_stream is not null)
            {
                retriever.SetDataSource(new StreamDataSource(_stream));
            }
            else
            {
                retriever.SetDataSource(_source!.LocalPath);
            }

            string? title = retriever.ExtractMetadata(MetadataKey.Title);
            string? artist = retriever.ExtractMetadata(MetadataKey.Artist);
            string? album = retriever.ExtractMetadata(MetadataKey.Album);
            byte[]? picture = retriever.GetEmbeddedPicture();
            if (title is not null || artist is not null || album is not null || picture is not null)
            {
                Volatile.Write(ref _metadata, new PlatformMediaMetadata(title, artist, album, picture));
            }
        }
        catch (Java.Lang.Exception e)
        {
            System.Diagnostics.Trace.WriteLine("WinForms-NT Android media: metadata: " + e.Message);
        }
    }
    private int _selectedText = -1;

    internal AndroidMediaPlaybackPlayer(Context context, IPlatformMediaPlayerClient client)
    {
        _context = context;
        _client = client;
        _thread = new HandlerThread("WinForms-NT media");
        _thread.Start();
        _handler = new Handler(_thread.Looper!);
    }

    public double Rate
    {
        get => _rate;
        set
        {
            _rate = Math.Max(0, value);
            Run(ApplyRate);
        }
    }

    public TimeSpan Position
    {
        get
        {
            lock (_lock)
            {
                // While a seek runs, its target (getCurrentPosition still tells the old position).
                if (_player is not null && _opened && _seeks == 0)
                {
                    try
                    {
                        return TimeSpan.FromMilliseconds(_player.CurrentPosition);
                    }
                    catch (Java.Lang.IllegalStateException)
                    {
                    }
                }

                return _pendingSeek;
            }
        }

        set
        {
            TimeSpan position = value < TimeSpan.Zero ? TimeSpan.Zero : value;
            lock (_lock)
            {
                _pendingSeek = position;
                if (_opened)
                {
                    _seeks++;
                }
            }

            Run(() =>
            {
                if (_player is not null && _opened)
                {
                    if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
                    {
                        _player.SeekTo((long)position.TotalMilliseconds, MediaPlayerSeekMode.Closest);
                    }
                    else
                    {
                        _player.SeekTo((int)position.TotalMilliseconds);
                    }
                }
            });
        }
    }

    public TimeSpan? Duration => _opened ? _duration : null;

    public double Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0, 1);
            Run(ApplyVolume);
        }
    }

    public double Balance
    {
        get => _balance;
        set
        {
            _balance = Math.Clamp(value, -1, 1);
            Run(ApplyVolume);
        }
    }

    public bool IsScrubbingEnabled { get; set; }

    public bool HasAudio => _opened && _hasAudio;

    public bool HasVideo => _opened && _hasVideo;

    public int NaturalWidth => HasVideo ? _width : 0;

    public int NaturalHeight => HasVideo ? _height : 0;

    public bool IsBuffering => _buffering;

    public double BufferingProgress => _buffering ? _bufferingPercent / 100.0 : 1;

    public double DownloadProgress => _local ? 1 : _bufferingPercent / 100.0;

    public bool CanPause => true;

    public PlatformVideoFrame? CurrentFrame => Volatile.Read(ref _frame);

    /// <summary>The streams of <c>getTrackInfo</c> (read on the player's thread when it is prepared and after a selection).</summary>
    public IReadOnlyList<PlatformMediaTrack> Tracks => Volatile.Read(ref _tracks);

    /// <summary>Selects a stream (<c>selectTrack</c>; text: <c>deselectTrack</c> for none).</summary>
    public void SelectTrack(PlatformMediaTrackKind kind, string? id)
    {
        int index = id is not null && int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out int i) ? i : -1;
        Run(() =>
        {
            if (_player is not { } mp || !_opened)
            {
                return;
            }

            try
            {
                if (kind == PlatformMediaTrackKind.Text)
                {
                    if (_selectedText >= 0 && _selectedText != index)
                    {
                        mp.DeselectTrack(_selectedText);
                    }

                    _selectedText = index;
                    if (index >= 0)
                    {
                        mp.SelectTrack(index);
                    }
                }
                else if (index >= 0)
                {
                    mp.SelectTrack(index);
                }
            }
            catch (Java.Lang.Exception e)
            {
                System.Diagnostics.Trace.WriteLine("WinForms-NT Android media: track " + index + ": " + e.Message);
            }

            ReadTracks(mp);
            _client.OnTracksChanged();
        });
    }

    private void ReadTracks(AMediaPlayer mp)
    {
        var tracks = new List<PlatformMediaTrack>();
        AMediaPlayer.TrackInfo[] infos = mp.GetTrackInfo() ?? [];
        int selectedVideo = -1, selectedAudio = -1;
        if (Build.VERSION.SdkInt >= BuildVersionCodes.Lollipop)
        {
            selectedVideo = mp.GetSelectedTrack((MediaTrackType)TrackTypeVideo);
            selectedAudio = mp.GetSelectedTrack((MediaTrackType)TrackTypeAudio);
        }

        for (int i = 0; i < infos.Length; i++)
        {
            AMediaPlayer.TrackInfo? info = infos[i];
            if (info is null)
            {
                continue;
            }

            int type = (int)info.TrackType;
            PlatformMediaTrackKind? kind = type switch
            {
                TrackTypeVideo => PlatformMediaTrackKind.Video,
                TrackTypeAudio => PlatformMediaTrackKind.Audio,
                TrackTypeTimedText or TrackTypeSubtitle => PlatformMediaTrackKind.Text,
                _ => null,
            };
            if (kind is not { } k)
            {
                continue;
            }

            string? language = info.Language is { } l && l != "und" ? l : null;
            bool selected = k switch
            {
                PlatformMediaTrackKind.Video => selectedVideo < 0 ? true : i == selectedVideo,
                PlatformMediaTrackKind.Audio => selectedAudio < 0 ? true : i == selectedAudio,
                _ => i == _selectedText,
            };
            tracks.Add(new PlatformMediaTrack(i.ToString(CultureInfo.InvariantCulture), k, language, null, selected));
        }

        Volatile.Write(ref _tracks, tracks);
    }

    // Timed text (3GPP/MP4 tx3g, SRT): the text to show now, until the next (null hides it).
    void AMediaPlayer.IOnTimedTextListener.OnTimedText(AMediaPlayer? mp, TimedText? text)
    {
        if (mp != _player || _selectedText < 0 || !_opened)
        {
            return;
        }

        TimeSpan now;
        try
        {
            now = TimeSpan.FromMilliseconds(mp!.CurrentPosition);
        }
        catch (Java.Lang.IllegalStateException)
        {
            return;
        }

        _client.OnTimedText(_selectedText.ToString(CultureInfo.InvariantCulture), now, null, text?.Text ?? string.Empty);
    }

    // Subtitle tracks (WebVTT, CEA-608 in MP4/MKV: API 28+): cues with their times.
    void AMediaPlayer.IOnSubtitleDataListener.OnSubtitleData(AMediaPlayer mp, SubtitleData data)
    {
        if (mp != _player || data.TrackIndex != _selectedText)
        {
            return;
        }

        byte[]? bytes = data.GetData();
        string text = bytes is null ? string.Empty : System.Text.Encoding.UTF8.GetString(bytes).TrimEnd('\0');
        TimeSpan start = TimeSpan.FromTicks(data.StartTimeUs * 10);
        TimeSpan end = start + TimeSpan.FromTicks(data.DurationUs * 10);
        _client.OnTimedText(data.TrackIndex.ToString(CultureInfo.InvariantCulture), start, data.DurationUs > 0 ? end : null, text);
    }

    /// <summary>Streams through a <c>MediaDataSource</c> (API 23+).</summary>
    public bool CanOpenStream => Build.VERSION.SdkInt >= BuildVersionCodes.M;

    /// <summary>Opens a stream: <c>setDataSource(MediaDataSource)</c> reads it at the offsets the extractor asks for.</summary>
    public void OpenStream(PlatformMediaStream stream) => OpenCore(null, stream);

    public void Open(Uri source) => OpenCore(source, null);

    private void OpenCore(Uri? source, PlatformMediaStream? stream)
    {
        _source = source;
        _stream = stream;
        Volatile.Write(ref _metadata, null);
        _opened = false;
        _local = source is null || source.IsFile;
        Volatile.Write(ref _frame, null);
        lock (_lock)
        {
            _pendingSeek = TimeSpan.Zero;
        }

        Run(() =>
        {
            Unload();
            AMediaPlayer player = new AMediaPlayer();
            player.SetOnPreparedListener(this);
            player.SetOnCompletionListener(this);
            player.SetOnErrorListener(this);
            player.SetOnInfoListener(this);
            player.SetOnBufferingUpdateListener(this);
            player.SetOnSeekCompleteListener(this);
            player.SetOnTimedTextListener(this);
            if (Build.VERSION.SdkInt >= BuildVersionCodes.P)
            {
                player.SetOnSubtitleDataListener(this);
            }
            try
            {
                if (stream is not null)
                {
                    player.SetDataSource(new StreamDataSource(stream));
                }
                else if (source!.IsFile)
                {
                    player.SetDataSource(source.LocalPath);
                }
                else
                {
                    player.SetDataSource(_context, global::Android.Net.Uri.Parse(source.AbsoluteUri)!);
                }

                _player = player;
                player.PrepareAsync();
            }
            catch (Exception e) when (e is Java.IO.IOException or Java.Lang.IllegalArgumentException or Java.Lang.SecurityException or Java.Lang.IllegalStateException)
            {
                player.Release();
                bool notFound = e is Java.IO.FileNotFoundException || (source is { IsFile: true } && !System.IO.File.Exists(source.LocalPath));
                _client.OnFailed(notFound ? PlatformMediaFailure.NotFound : PlatformMediaFailure.UnsupportedFormat, "WinForms-NT (Android media): " + e.Message);
            }
        });
    }

    public void Close()
    {
        _opened = false;
        Volatile.Write(ref _frame, null);
        Run(Unload);
    }

    void IDisposable.Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Run(() =>
        {
            Unload();
            _thread.QuitSafely();
        });
    }

    private void Run(Action action) => _handler.Post(action);

    private void Unload()
    {
        _opened = false;
        _seeks = 0;
        _selectedText = -1;
        Volatile.Write(ref _tracks, Array.Empty<PlatformMediaTrack>());
        _player?.Release();
        _player = null;
        _reader?.Close();
        _reader = null;
    }

    private void ApplyRate()
    {
        if (_player is null || !_opened)
        {
            return;
        }

        if (_rate > 0)
        {
            if (Build.VERSION.SdkInt >= BuildVersionCodes.M && _player.PlaybackParams is { } parameters && Math.Abs(parameters.Speed - _rate) > 1e-6)
            {
                // A speed above zero also starts playback.
                _player.PlaybackParams = parameters.SetSpeed((float)_rate)!;
            }

            _player.Start();
        }
        else if (_player.IsPlaying)
        {
            _player.Pause();
        }
    }

    private void ApplyVolume()
    {
        // The balance as left and right volumes.
        float left = (float)(_volume * Math.Min(1, 1 - _balance));
        float right = (float)(_volume * Math.Min(1, 1 + _balance));
        _player?.SetVolume(left, right);
    }

    void AMediaPlayer.IOnPreparedListener.OnPrepared(AMediaPlayer? mp)
    {
        if (mp is null || mp != _player)
        {
            return;
        }

        bool hasVideo = false, hasAudio = false;
        foreach (AMediaPlayer.TrackInfo? track in mp.GetTrackInfo() ?? [])
        {
            hasVideo |= track?.TrackType == MediaTrackType.Video;
            hasAudio |= track?.TrackType == MediaTrackType.Audio;
        }

        _width = mp.VideoWidth;
        _height = mp.VideoHeight;
        _hasVideo = hasVideo && _width > 0 && _height > 0;
        _hasAudio = hasAudio;
        int duration = mp.Duration;
        _duration = duration > 0 ? TimeSpan.FromMilliseconds(duration) : null;
        if (_hasVideo)
        {
            _reader = ImageReader.NewInstance(_width, _height, global::Android.Graphics.ImageFormatType.Yuv420888, 3);
            _reader.SetOnImageAvailableListener(this, _handler);
            mp.SetSurface(_reader.Surface);
        }

        ApplyVolume();
        _opened = true;
        ReadTracks(mp);
        ReadMetadata();
        TimeSpan seek;
        lock (_lock)
        {
            seek = _pendingSeek;
        }

        // The first frame: a seek decodes it without playing.
        if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
        {
            mp.SeekTo((long)seek.TotalMilliseconds, MediaPlayerSeekMode.Closest);
        }
        else
        {
            mp.SeekTo((int)seek.TotalMilliseconds);
        }

        ApplyRate();
        _client.OnOpened();
    }

    void AMediaPlayer.IOnCompletionListener.OnCompletion(AMediaPlayer? mp)
    {
        if (mp == _player)
        {
            _client.OnEnded();
        }
    }

    bool AMediaPlayer.IOnErrorListener.OnError(AMediaPlayer? mp, MediaError what, int extra)
    {
        if (mp != _player)
        {
            return true;
        }

        // extra: MEDIA_ERROR_IO (-1004), MALFORMED (-1007), UNSUPPORTED (-1010), TIMED_OUT (-110)
        PlatformMediaFailure failure = extra switch
        {
            -1004 => _local ? PlatformMediaFailure.NotFound : PlatformMediaFailure.DownloadFailed,
            -1007 or -1010 => PlatformMediaFailure.UnsupportedFormat,
            -110 => PlatformMediaFailure.DownloadFailed,
            _ => PlatformMediaFailure.Other,
        };
        Unload();
        _client.OnFailed(failure, $"WinForms-NT (Android media): error {(int)what}, {extra}.");
        return true;
    }

    bool AMediaPlayer.IOnInfoListener.OnInfo(AMediaPlayer? mp, MediaInfo what, int extra)
    {
        if ((int)what == MediaInfoBufferingStart && !_buffering)
        {
            _buffering = true;
            _client.OnBufferingStarted();
        }
        else if ((int)what == MediaInfoBufferingEnd && _buffering)
        {
            _buffering = false;
            _client.OnBufferingEnded();
        }

        return true;
    }

    void AMediaPlayer.IOnBufferingUpdateListener.OnBufferingUpdate(AMediaPlayer? mp, int percent) => _bufferingPercent = percent;

    void AMediaPlayer.IOnSeekCompleteListener.OnSeekComplete(AMediaPlayer? mp)
    {
        lock (_lock)
        {
            _seeks = Math.Max(0, _seeks - 1);
        }

    }

    void ImageReader.IOnImageAvailableListener.OnImageAvailable(ImageReader? reader)
    {
        global::Android.Media.Image? image;
        try
        {
            image = reader?.AcquireLatestImage();
        }
        catch (Java.Lang.IllegalStateException)
        {
            // The reader is closed (the media was closed meanwhile).
            return;
        }

        if (image is null)
        {
            return;
        }

        // Image.close() returns the buffer to the reader: disposing the managed peer does not, and the reader stops
        // after maxImages unclosed images.
        try
        {
            int width = image.Width, height = image.Height;
            global::Android.Media.Image.Plane[]? planes = image.GetPlanes();
            if (planes is null || planes.Length < 3 || width <= 0 || height <= 0)
            {
                return;
            }

            byte[] pixels = _pool.Rent(width, height);
            YuvToBgra(planes, width, height, pixels);
            Volatile.Write(ref _frame, _pool.Publish(pixels, width, height, TimeSpan.FromTicks(image.Timestamp / 100), Interlocked.Increment(ref _sequence)));
        }
        finally
        {
            image.Close();
            image.Dispose();
        }

        _client.OnNewFrame();
    }

    /// <summary>A <c>MediaDataSource</c> over a <see cref="PlatformMediaStream"/> (read on the player's threads).</summary>
    private sealed class StreamDataSource : MediaDataSource
    {
        private readonly PlatformMediaStream _stream;

        internal StreamDataSource(PlatformMediaStream stream) => _stream = stream;

        public override long Size => _stream.Length;

        public override int ReadAt(long position, byte[]? buffer, int offset, int size)
        {
            if (buffer is null || position >= _stream.Length)
            {
                return -1; // the end
            }

            int read = _stream.ReadAt(position, buffer.AsSpan(offset, Math.Min(size, buffer.Length - offset)));
            return read <= 0 ? -1 : read;
        }

        public override void Close()
        {
        }
    }

    /// <summary>YUV 4:2:0 (any plane layout) to BGRA, BT.601 limited range.</summary>
    private static unsafe void YuvToBgra(global::Android.Media.Image.Plane[] planes, int width, int height, byte[] pixels)
    {
        byte* y = (byte*)planes[0].Buffer!.GetDirectBufferAddress();
        byte* u = (byte*)planes[1].Buffer!.GetDirectBufferAddress();
        byte* v = (byte*)planes[2].Buffer!.GetDirectBufferAddress();
        int yStride = planes[0].RowStride, uvStride = planes[1].RowStride, uvPixel = planes[1].PixelStride;
        fixed (byte* target = pixels)
        {
            for (int row = 0; row < height; row++)
            {
                byte* yRow = y + (row * yStride);
                byte* uRow = u + ((row / 2) * uvStride);
                byte* vRow = v + ((row / 2) * uvStride);
                uint* dst = (uint*)(target + (row * width * 4));
                for (int x = 0; x < width; x++)
                {
                    int c = yRow[x] - 16, d = uRow[(x / 2) * uvPixel] - 128, e = vRow[(x / 2) * uvPixel] - 128;
                    int r = Clamp(((298 * c) + (409 * e) + 128) >> 8);
                    int g = Clamp(((298 * c) - (100 * d) - (208 * e) + 128) >> 8);
                    int b = Clamp(((298 * c) + (516 * d) + 128) >> 8);
                    dst[x] = 0xFF000000u | (uint)(r << 16) | (uint)(g << 8) | (uint)b;
                }
            }
        }
    }

    private static int Clamp(int value) => value < 0 ? 0 : value > 255 ? 255 : value;
}
