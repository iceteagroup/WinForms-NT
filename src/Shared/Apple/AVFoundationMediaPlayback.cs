// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;

namespace System.Windows.Forms.Platform.Apple;

/// <summary>
/// Media through AVFoundation (macOS, iOS, Mac Catalyst; docs/MEDIA.md; shared by the AppKit and iOS backends): an <c>AVPlayer</c> plays the audio, an
/// <c>AVPlayerItemVideoOutput</c> hands BGRA pixel buffers to WinForms-NT. Everything goes through the Objective-C runtime
/// (<c>objc_msgSend</c> with exact signatures) on a thread of the player's own, so it needs no bindings and is
/// trimming- and NativeAOT-safe. The codecs are the system's.
/// </summary>
internal sealed class AVFoundationMediaPlayback : IPlatformMediaPlayback
{
    /// <inheritdoc/>
    public string Name => "AVFoundation";

    /// <inheritdoc/>
    public IPlatformMediaPlayer CreatePlayer(IPlatformMediaPlayerClient client) =>
        AVFObjC.EnsureLoaded() is { } reason ? new UnavailableMediaPlayer(client, PlatformMediaFailure.NoBackend, reason) : new AVFoundationMediaPlayer(client);
}

/// <summary>An <c>AVPlayer</c> with a video output, polled on a worker thread.</summary>
internal sealed unsafe partial class AVFoundationMediaPlayer : IPlatformMediaPlayer
{
    private readonly IPlatformMediaPlayerClient _client;
    private readonly BlockingCollection<Action> _commands = new();
    private readonly Thread _thread;
    private readonly object _lock = new();

    private static readonly ConcurrentDictionary<nint, WeakReference<AVFoundationMediaPlayer>> s_byLegibleDelegate = new();
    private static readonly ConcurrentDictionary<nint, PlatformMediaStream> s_streamsByLoader = new();
    private static nint s_loaderDelegateClass;
    private static nint s_loaderQueue;
    private nint _loaderDelegate;
    private static nint s_legibleDelegateClass;
    private static nint s_legibleQueue;

    // Worker thread only.
    private nint _player;
    private nint _item;
    private nint _output;
    private nint _legibleOutput;
    private nint _legibleDelegate;
    private nint _audioGroup;
    private nint _textGroup;
    private readonly List<nint> _audioOptions = new();
    private readonly List<nint> _textOptions = new();
    private readonly List<nint> _videoTracks = new();
    private volatile int _selectedText = -1;
    private IReadOnlyList<PlatformMediaTrack> _tracks = Array.Empty<PlatformMediaTrack>();
    private bool _endReported;
    private bool _needFrame;

    // Shared state.
    private volatile bool _disposed;
    private volatile bool _opened;
    private double _rate;
    private TimeSpan _position;
    private TimeSpan? _duration;
    private bool _hasVideo;
    private bool _hasAudio;
    private int _width;
    private int _height;
    private bool _local;
    private double _volume = 0.5;
    private double _balance;
    private AVFoundationAudioTap.Storage* _tap;
    private volatile bool _buffering;
    private double _bufferingProgress = 1;
    private double _downloadProgress;
    private PlatformVideoFrame? _frame;
    private readonly PlatformVideoFramePool _pool = new();
    private long _sequence;

    internal AVFoundationMediaPlayer(IPlatformMediaPlayerClient client)
    {
        _client = client;
        _thread = new Thread(ThreadMain) { IsBackground = true, Name = "WinForms-NT AVFoundation" };
        _thread.Start();
    }

    public double Rate
    {
        get => _rate;
        set
        {
            double rate = Math.Max(0, value);
            _rate = rate;
            Post(() =>
            {
                _endReported = false;
                ApplyRate();
            });
        }
    }

    public TimeSpan Position
    {
        get
        {
            lock (_lock)
            {
                return _position;
            }
        }

        set
        {
            TimeSpan position = value < TimeSpan.Zero ? TimeSpan.Zero : value;
            lock (_lock)
            {
                _position = position;
            }

            Post(() =>
            {
                if (_player != 0)
                {
                    AVFObjC.CMTime time = AVFObjC.CMTimeMakeWithSeconds(position.TotalSeconds, 600);
                    AVFObjC.CMTime zero = default;
                    zero.Timescale = 1;
                    zero.Flags = 1;
                    AVFObjC.MsgSend(_player, AVFObjC.Sel("seekToTime:toleranceBefore:toleranceAfter:"), time, zero, zero);
                    _endReported = false;
                    _needFrame = true;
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
            float volume = (float)Math.Clamp(value, 0, 1);
            _volume = volume;
            Post(() =>
            {
                if (_player != 0)
                {
                    AVFObjC.MsgSendFloat(_player, AVFObjC.Sel("setVolume:"), volume);
                }
            });
        }
    }

    /// <summary>
    ///  Gets or sets the balance: AVPlayer has no pan, so an audio processing tap scales the channels (attached when
    ///  the balance first leaves the center; see <see cref="AVFoundationAudioTap"/>).
    /// </summary>
    public double Balance
    {
        get => _balance;
        set
        {
            double balance = Math.Clamp(value, -1, 1);
            _balance = balance;
            Post(() =>
            {
                if (_tap != null)
                {
                    Volatile.Write(ref _tap->Balance, (float)balance);
                }
                else if (balance != 0 && _opened && _item != 0)
                {
                    _tap = AVFoundationAudioTap.Attach(_item, balance);
                }
            });
        }
    }

    public bool IsScrubbingEnabled { get; set; }

    public bool HasAudio => _opened && _hasAudio;

    public bool HasVideo => _opened && _hasVideo;

    public int NaturalWidth => HasVideo ? _width : 0;

    public int NaturalHeight => HasVideo ? _height : 0;

    /// <summary>Gets whether playback waits for data (<c>timeControlStatus</c> waiting, or the buffer empty).</summary>
    public bool IsBuffering => _buffering;

    /// <summary>Gets 1 when playback is likely to keep up, else the loaded time ahead of the position over 5 seconds.</summary>
    public double BufferingProgress => _local ? 1 : Volatile.Read(ref _bufferingProgress);

    /// <summary>Gets the end of the loaded time ranges over the duration (1 for local files).</summary>
    public double DownloadProgress => _local ? 1 : Volatile.Read(ref _downloadProgress);

    public bool CanPause => true;

    public PlatformVideoFrame? CurrentFrame => Volatile.Read(ref _frame);

    private PlatformMediaMetadata? _metadata;

    /// <summary>The common metadata of the asset (title, artist, album name, artwork), read when the item is ready.</summary>
    public PlatformMediaMetadata? Metadata => Volatile.Read(ref _metadata);

    private void ReadMetadata()
    {
        nint items = AVFObjC.MsgSend(AVFObjC.MsgSend(_item, AVFObjC.Sel("asset")), AVFObjC.Sel("commonMetadata"));
        long count = items == 0 ? 0 : AVFObjC.MsgSend(items, AVFObjC.Sel("count"));
        string? title = null, artist = null, album = null;
        byte[]? artwork = null;
        for (long i = 0; i < count; i++)
        {
            nint item = AVFObjC.MsgSend(items, AVFObjC.Sel("objectAtIndex:"), (nint)i);
            switch (AVFObjC.ToManagedString(AVFObjC.MsgSend(item, AVFObjC.Sel("commonKey"))))
            {
                case "title":
                    title ??= NullIfEmpty(AVFObjC.ToManagedString(AVFObjC.MsgSend(item, AVFObjC.Sel("stringValue"))));
                    break;
                case "artist":
                    artist ??= NullIfEmpty(AVFObjC.ToManagedString(AVFObjC.MsgSend(item, AVFObjC.Sel("stringValue"))));
                    break;
                case "albumName":
                    album ??= NullIfEmpty(AVFObjC.ToManagedString(AVFObjC.MsgSend(item, AVFObjC.Sel("stringValue"))));
                    break;
                case "artwork" when artwork is null:
                    nint data = AVFObjC.MsgSend(item, AVFObjC.Sel("dataValue"));
                    long length = data == 0 ? 0 : AVFObjC.MsgSend(data, AVFObjC.Sel("length"));
                    if (length is > 0 and < (32 << 20))
                    {
                        artwork = new ReadOnlySpan<byte>((void*)AVFObjC.MsgSend(data, AVFObjC.Sel("bytes")), (int)length).ToArray();
                    }

                    break;
            }
        }

        Volatile.Write(ref _metadata, title is null && artist is null && album is null && artwork is null ? null : new PlatformMediaMetadata(title, artist, album, artwork));
    }

    /// <summary>
    ///  The streams: the options of the audible and legible media selection groups (languages, subtitles) and the
    ///  video tracks of the item, read when the item is ready and after a selection.
    /// </summary>
    public IReadOnlyList<PlatformMediaTrack> Tracks => Volatile.Read(ref _tracks);

    /// <summary>Selects a media selection option (audio, text; none for text) or enables one video track.</summary>
    public void SelectTrack(PlatformMediaTrackKind kind, string? id)
    {
        int index = id is not null && int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out int i) ? i : -1;
        Post(() =>
        {
            if (_item == 0 || !_opened)
            {
                return;
            }

            switch (kind)
            {
                case PlatformMediaTrackKind.Audio when _audioGroup != 0 && index >= 0 && index < _audioOptions.Count:
                    AVFObjC.MsgSend(_item, AVFObjC.Sel("selectMediaOption:inMediaSelectionGroup:"), _audioOptions[index], _audioGroup);
                    break;
                case PlatformMediaTrackKind.Text when _textGroup != 0:
                    _selectedText = index >= 0 && index < _textOptions.Count ? index : -1;
                    AVFObjC.MsgSend(_item, AVFObjC.Sel("selectMediaOption:inMediaSelectionGroup:"), _selectedText >= 0 ? _textOptions[_selectedText] : 0, _textGroup);
                    break;
                case PlatformMediaTrackKind.Video when index >= 0 && index < _videoTracks.Count:
                    for (int t = 0; t < _videoTracks.Count; t++)
                    {
                        AVFObjC.MsgSendBool(_videoTracks[t], AVFObjC.Sel("setEnabled:"), t == index);
                    }

                    break;
            }

            ReadTracks();
            _client.OnTracksChanged();
        });
    }

    /// <summary>Reads the media selection groups and the video tracks (worker thread, the item ready).</summary>
    private void ReadTracks()
    {
        var tracks = new List<PlatformMediaTrack>();
        nint asset = AVFObjC.MsgSend(_item, AVFObjC.Sel("asset"));
        nint selection = AVFObjC.MsgSend(_item, AVFObjC.Sel("currentMediaSelection"));
        if (_audioGroup == 0 && _textGroup == 0)
        {
            _audioGroup = AVFObjC.Retain(AVFObjC.MsgSend(asset, AVFObjC.Sel("mediaSelectionGroupForMediaCharacteristic:"), AVFObjC.MediaCharacteristicAudible));
            _textGroup = AVFObjC.Retain(AVFObjC.MsgSend(asset, AVFObjC.Sel("mediaSelectionGroupForMediaCharacteristic:"), AVFObjC.MediaCharacteristicLegible));
            ReadOptions(_audioGroup, _audioOptions);
            ReadOptions(_textGroup, _textOptions);
            _videoTracks.Clear();
            nint itemTracks = AVFObjC.MsgSend(_item, AVFObjC.Sel("tracks"));
            long count = itemTracks == 0 ? 0 : AVFObjC.MsgSend(itemTracks, AVFObjC.Sel("count"));
            for (long t = 0; t < count; t++)
            {
                nint itemTrack = AVFObjC.MsgSend(itemTracks, AVFObjC.Sel("objectAtIndex:"), (nint)t);
                nint assetTrack = AVFObjC.MsgSend(itemTrack, AVFObjC.Sel("assetTrack"));
                if (assetTrack != 0 && AVFObjC.ToManagedString(AVFObjC.MsgSend(assetTrack, AVFObjC.Sel("mediaType"))) == AVFObjC.ToManagedString(AVFObjC.MediaTypeVideo))
                {
                    _videoTracks.Add(AVFObjC.Retain(itemTrack));
                }
            }
        }

        for (int v = 0; v < _videoTracks.Count; v++)
        {
            nint assetTrack = AVFObjC.MsgSend(_videoTracks[v], AVFObjC.Sel("assetTrack"));
            string? language = NullIfEmpty(AVFObjC.ToManagedString(AVFObjC.MsgSend(assetTrack, AVFObjC.Sel("extendedLanguageTag"))))
                ?? NullIfEmpty(AVFObjC.ToManagedString(AVFObjC.MsgSend(assetTrack, AVFObjC.Sel("languageCode"))));
            bool enabled = AVFObjC.MsgSendBoolResult(_videoTracks[v], AVFObjC.Sel("isEnabled"));
            tracks.Add(new PlatformMediaTrack(v.ToString(CultureInfo.InvariantCulture), PlatformMediaTrackKind.Video, language, null, enabled));
        }

        AddOptions(tracks, PlatformMediaTrackKind.Audio, _audioGroup, _audioOptions, selection);
        AddOptions(tracks, PlatformMediaTrackKind.Text, _textGroup, _textOptions, selection);
        Volatile.Write(ref _tracks, tracks);
    }

    private static void ReadOptions(nint group, List<nint> options)
    {
        options.Clear();
        if (group == 0)
        {
            return;
        }

        nint array = AVFObjC.MsgSend(group, AVFObjC.Sel("options"));
        long count = array == 0 ? 0 : AVFObjC.MsgSend(array, AVFObjC.Sel("count"));
        for (long i = 0; i < count; i++)
        {
            options.Add(AVFObjC.Retain(AVFObjC.MsgSend(array, AVFObjC.Sel("objectAtIndex:"), (nint)i)));
        }
    }

    private static void AddOptions(List<PlatformMediaTrack> tracks, PlatformMediaTrackKind kind, nint group, List<nint> options, nint selection)
    {
        nint selected = group == 0 || selection == 0 ? 0 : AVFObjC.MsgSend(selection, AVFObjC.Sel("selectedMediaOptionInMediaSelectionGroup:"), group);
        for (int i = 0; i < options.Count; i++)
        {
            nint option = options[i];
            string? language = NullIfEmpty(AVFObjC.ToManagedString(AVFObjC.MsgSend(option, AVFObjC.Sel("extendedLanguageTag"))));
            string? label = NullIfEmpty(AVFObjC.ToManagedString(AVFObjC.MsgSend(option, AVFObjC.Sel("displayName"))));
            tracks.Add(new PlatformMediaTrack(i.ToString(CultureInfo.InvariantCulture), kind, language, label, option == selected));
        }
    }

    private static string? NullIfEmpty(string text) => text.Length == 0 ? null : text;

    /// <summary>A legible output: the item's subtitles as attributed strings, delivered to a delegate (WinForms-NT draws them).</summary>
    private void AddLegibleOutput()
    {
        if (s_legibleDelegateClass == 0)
        {
            s_legibleDelegateClass = AVFObjC.DefineClass("WFNTLegibleOutputDelegate", "NSObject",
                ("legibleOutput:didOutputAttributedStrings:nativeSampleBuffers:forItemTime:", (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, AVFObjC.CMTime, void>)&OnLegibleStrings, "v@:@@@{?=qiIq}"));
            s_legibleQueue = AVFObjC.DispatchQueue("WinForms-NT legible output");
        }

        if (s_legibleDelegateClass == 0 || AVFObjC.Class("AVPlayerItemLegibleOutput") == 0)
        {
            return;
        }

        _legibleDelegate = AVFObjC.MsgSend(AVFObjC.MsgSend(s_legibleDelegateClass, AVFObjC.Sel("alloc")), AVFObjC.Sel("init"));
        s_byLegibleDelegate[_legibleDelegate] = new WeakReference<AVFoundationMediaPlayer>(this);
        _legibleOutput = AVFObjC.MsgSend(AVFObjC.MsgSend(AVFObjC.Class("AVPlayerItemLegibleOutput"), AVFObjC.Sel("alloc")), AVFObjC.Sel("init"));
        AVFObjC.MsgSend(_legibleOutput, AVFObjC.Sel("setDelegate:queue:"), _legibleDelegate, s_legibleQueue);
        AVFObjC.MsgSendBool(_legibleOutput, AVFObjC.Sel("setSuppressesPlayerRendering:"), true);
        AVFObjC.MsgSend(_item, AVFObjC.Sel("addOutput:"), _legibleOutput);
    }

    [UnmanagedCallersOnly]
    private static void OnLegibleStrings(nint self, nint cmd, nint output, nint strings, nint samples, AVFObjC.CMTime itemTime)
    {
        try
        {
            if (!s_byLegibleDelegate.TryGetValue(self, out WeakReference<AVFoundationMediaPlayer>? weak) || !weak.TryGetTarget(out AVFoundationMediaPlayer? player) || player._disposed)
            {
                return;
            }

            int track = player._selectedText;
            if (track < 0)
            {
                return;
            }

            long count = strings == 0 ? 0 : AVFObjC.MsgSend(strings, AVFObjC.Sel("count"));
            var text = new System.Text.StringBuilder();
            for (long i = 0; i < count; i++)
            {
                nint attributed = AVFObjC.MsgSend(strings, AVFObjC.Sel("objectAtIndex:"), (nint)i);
                if (text.Length > 0)
                {
                    text.Append('\n');
                }

                text.Append(AVFObjC.ToManagedString(AVFObjC.MsgSend(attributed, AVFObjC.Sel("string"))));
            }

            // The strings show from the item time until the next call (an empty array hides them).
            double seconds = AVFObjC.CMTimeGetSeconds(itemTime);
            TimeSpan start = double.IsNaN(seconds) ? player.Position : TimeSpan.FromSeconds(Math.Max(0, seconds));
            player._client.OnTimedText(track.ToString(CultureInfo.InvariantCulture), start, null, System.Security.SecurityElement.Escape(text.ToString()) ?? string.Empty);
        }
        catch (Exception e)
        {
            System.Diagnostics.Trace.WriteLine("WinForms-NT AVFoundation legible output: " + e);
        }
    }

    /// <summary>AVFoundation reads streams through an <c>AVAssetResourceLoader</c> delegate.</summary>
    public bool CanOpenStream => true;

    /// <summary>
    ///  Opens a stream: an <c>AVURLAsset</c> with a custom URL scheme, whose resource loader asks a delegate for the
    ///  content information (its UTI, length, byte ranges) and the byte ranges, answered from <paramref name="stream"/>.
    /// </summary>
    public void OpenStream(PlatformMediaStream stream)
    {
        _opened = false;
        _local = true;
        Volatile.Write(ref _frame, null);
        lock (_lock)
        {
            _position = TimeSpan.Zero;
            _duration = null;
        }

        string extension = stream.GuessExtension() ?? "mp4";
        Post(() =>
        {
            Unload();
            if (s_loaderDelegateClass == 0)
            {
                s_loaderDelegateClass = AVFObjC.DefineClass("WFNTResourceLoaderDelegate", "NSObject",
                    ("resourceLoader:shouldWaitForLoadingOfRequestedResource:", (nint)(delegate* unmanaged<nint, nint, nint, nint, byte>)&OnLoadingRequest, "B@:@@"));
                s_loaderQueue = AVFObjC.DispatchQueue("WinForms-NT resource loader");
            }

            _loaderDelegate = AVFObjC.MsgSend(AVFObjC.MsgSend(s_loaderDelegateClass, AVFObjC.Sel("alloc")), AVFObjC.Sel("init"));
            s_streamsByLoader[_loaderDelegate] = stream;
            nint url = AVFObjC.MsgSend(AVFObjC.Class("NSURL"), AVFObjC.Sel("URLWithString:"), AVFObjC.String("winforms-nt-stream://media/stream." + extension));
            nint asset = AVFObjC.MsgSend(AVFObjC.Class("AVURLAsset"), AVFObjC.Sel("URLAssetWithURL:options:"), url, 0);
            AVFObjC.MsgSend(AVFObjC.MsgSend(asset, AVFObjC.Sel("resourceLoader")), AVFObjC.Sel("setDelegate:queue:"), _loaderDelegate, s_loaderQueue);
            _item = AVFObjC.Retain(AVFObjC.MsgSend(AVFObjC.Class("AVPlayerItem"), AVFObjC.Sel("playerItemWithAsset:"), asset));
            CreatePlayerForItem();
        });
    }

    /// <summary>The resource loader asks for the content information and a byte range (the loader's queue).</summary>
    [UnmanagedCallersOnly]
    private static byte OnLoadingRequest(nint self, nint cmd, nint loader, nint request)
    {
        try
        {
            if (!s_streamsByLoader.TryGetValue(self, out PlatformMediaStream? stream))
            {
                return 0;
            }

            nint info = AVFObjC.MsgSend(request, AVFObjC.Sel("contentInformationRequest"));
            if (info != 0)
            {
                AVFObjC.MsgSend(info, AVFObjC.Sel("setContentType:"), AVFObjC.String(UniformTypeOf(stream.GuessExtension())));
                AVFObjC.MsgSendLong(info, AVFObjC.Sel("setContentLength:"), stream.Length);
                AVFObjC.MsgSendBool(info, AVFObjC.Sel("setByteRangeAccessSupported:"), true);
            }

            nint data = AVFObjC.MsgSend(request, AVFObjC.Sel("dataRequest"));
            if (data != 0)
            {
                long offset = AVFObjC.MsgSend(data, AVFObjC.Sel("requestedOffset"));
                long length = AVFObjC.MsgSend(data, AVFObjC.Sel("requestedLength"));
                if (AVFObjC.MsgSendBoolResult(data, AVFObjC.Sel("requestsAllDataToEndOfResource")))
                {
                    length = stream.Length - offset;
                }

                byte[] chunk = new byte[256 * 1024];
                while (length > 0)
                {
                    int read = stream.ReadAt(offset, chunk.AsSpan(0, (int)Math.Min(chunk.Length, length)));
                    if (read <= 0)
                    {
                        break;
                    }

                    fixed (byte* p = chunk)
                    {
                        nint bytes = AVFObjC.MsgSend(AVFObjC.Class("NSData"), AVFObjC.Sel("dataWithBytes:length:"), (nint)p, read);
                        AVFObjC.MsgSend(data, AVFObjC.Sel("respondWithData:"), bytes);
                    }

                    offset += read;
                    length -= read;
                }
            }

            AVFObjC.MsgSend(request, AVFObjC.Sel("finishLoading"));
            return 1;
        }
        catch (Exception e)
        {
            System.Diagnostics.Trace.WriteLine("WinForms-NT AVFoundation stream: " + e);
            return 0;
        }
    }

    /// <summary>The uniform type identifier of a file name extension (what the resource loader's content type is).</summary>
    private static string UniformTypeOf(string? extension) => extension switch
    {
        "mov" => "com.apple.quicktime-movie",
        "m4a" => "com.apple.m4a-audio",
        "mp3" => "public.mp3",
        "wav" => "com.microsoft.waveform-audio",
        "aiff" => "public.aiff-audio",
        "aac" => "public.aac-audio",
        "flac" => "org.xiph.flac",
        _ => "public.mpeg-4",
    };

    public void Open(Uri source)
    {
        if (source.IsFile && !System.IO.File.Exists(source.LocalPath))
        {
            Close();
            ThreadPool.QueueUserWorkItem(_ => _client.OnFailed(PlatformMediaFailure.NotFound, $"WinForms-NT (AVFoundation): '{source.LocalPath}' was not found."));
            return;
        }

        _opened = false;
        _local = source.IsFile;
        Volatile.Write(ref _frame, null);
        lock (_lock)
        {
            _position = TimeSpan.Zero;
            _duration = null;
        }

        Post(() =>
        {
            Unload();
            nint url = source.IsFile
                ? AVFObjC.MsgSend(AVFObjC.Class("NSURL"), AVFObjC.Sel("fileURLWithPath:"), AVFObjC.String(source.LocalPath))
                : AVFObjC.MsgSend(AVFObjC.Class("NSURL"), AVFObjC.Sel("URLWithString:"), AVFObjC.String(source.AbsoluteUri));
            _item = AVFObjC.Retain(AVFObjC.MsgSend(AVFObjC.Class("AVPlayerItem"), AVFObjC.Sel("playerItemWithURL:"), url));
            CreatePlayerForItem();
        });
    }

    /// <summary>The outputs and the player of a new item (worker thread).</summary>
    private void CreatePlayerForItem()
    {
        // BGRA pixel buffers.
        nint format = AVFObjC.MsgSendInt(AVFObjC.Class("NSNumber"), AVFObjC.Sel("numberWithInt:"), 0x42475241 /* 'BGRA' */);
        nint attributes = AVFObjC.MsgSend(AVFObjC.Class("NSDictionary"), AVFObjC.Sel("dictionaryWithObject:forKey:"), format, AVFObjC.PixelFormatTypeKey);
        _output = AVFObjC.MsgSend(AVFObjC.MsgSend(AVFObjC.Class("AVPlayerItemVideoOutput"), AVFObjC.Sel("alloc")), AVFObjC.Sel("initWithPixelBufferAttributes:"), attributes);
        AVFObjC.MsgSend(_item, AVFObjC.Sel("addOutput:"), _output);
        AddLegibleOutput();

        _player = AVFObjC.MsgSend(AVFObjC.MsgSend(AVFObjC.Class("AVPlayer"), AVFObjC.Sel("alloc")), AVFObjC.Sel("initWithPlayerItem:"), _item);

        // WinForms-NT chooses the tracks (MediaPlayer's captions and tracks), not the system's accessibility criteria.
        AVFObjC.MsgSendBool(_player, AVFObjC.Sel("setAppliesMediaSelectionCriteriaAutomatically:"), false);
        AVFObjC.MsgSendFloat(_player, AVFObjC.Sel("setVolume:"), (float)_volume);
        _endReported = false;
        _needFrame = true;
    }

    public void Close()
    {
        _opened = false;
        Volatile.Write(ref _frame, null);
        Post(Unload);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _commands.CompleteAdding();
        _thread.Join(2000);
    }

    private void Post(Action command)
    {
        try
        {
            _commands.Add(command);
        }
        catch (InvalidOperationException)
        {
            // Disposed.
        }
    }

    private void Unload()
    {
        _tap = null; // freed by the taps' finalize once the item lets them go
        _buffering = false;
        _bufferingProgress = 1;
        _downloadProgress = 0;
        if (_player != 0)
        {
            AVFObjC.MsgSendFloat(_player, AVFObjC.Sel("setRate:"), 0);
            AVFObjC.Release(_player);
        }

        AVFObjC.Release(_output);
        AVFObjC.Release(_item);
        _player = _item = _output = 0;
        if (_legibleDelegate != 0)
        {
            s_byLegibleDelegate.TryRemove(_legibleDelegate, out _);
            AVFObjC.MsgSend(_legibleOutput, AVFObjC.Sel("setDelegate:queue:"), 0, 0);
            AVFObjC.Release(_legibleDelegate);
        }

        AVFObjC.Release(_legibleOutput);
        _legibleOutput = _legibleDelegate = 0;
        AVFObjC.Release(_audioGroup);
        AVFObjC.Release(_textGroup);
        _audioGroup = _textGroup = 0;
        foreach (nint option in _audioOptions)
        {
            AVFObjC.Release(option);
        }

        foreach (nint option in _textOptions)
        {
            AVFObjC.Release(option);
        }

        foreach (nint track in _videoTracks)
        {
            AVFObjC.Release(track);
        }

        if (_loaderDelegate != 0)
        {
            s_streamsByLoader.TryRemove(_loaderDelegate, out _);
            AVFObjC.Release(_loaderDelegate);
            _loaderDelegate = 0;
        }

        _audioOptions.Clear();
        _textOptions.Clear();
        _videoTracks.Clear();
        _selectedText = -1;
        Volatile.Write(ref _tracks, Array.Empty<PlatformMediaTrack>());
        Volatile.Write(ref _metadata, null);
    }

    private void ApplyRate()
    {
        if (_player != 0 && _opened)
        {
            AVFObjC.MsgSendFloat(_player, AVFObjC.Sel("setRate:"), (float)_rate);
        }
    }

    private void ThreadMain()
    {
        try
        {
            while (!_commands.IsCompleted)
            {
                nint pool = AVFObjC.objc_autoreleasePoolPush();
                try
                {
                    if (_commands.TryTake(out Action? command, _rate > 0 || !_opened ? 10 : 40))
                    {
                        command();
                    }

                    if (_item != 0)
                    {
                        Poll();
                    }
                }
                finally
                {
                    AVFObjC.objc_autoreleasePoolPop(pool);
                }
            }
        }
        catch (Exception e)
        {
            // The player cannot go on (a missing symbol or selector): MediaFailed says why.
            System.Diagnostics.Trace.WriteLine("WinForms-NT AVFoundation: " + e);
            _client.OnFailed(PlatformMediaFailure.Other, $"WinForms-NT (AVFoundation): {e.GetType().Name}: {e.Message}");
        }
        finally
        {
            Unload();
        }
    }

    private void Poll()
    {
        long status = AVFObjC.MsgSend(_item, AVFObjC.Sel("status")); // AVPlayerItemStatus: 0 unknown, 1 ready, 2 failed
        if (status == 2)
        {
            nint error = AVFObjC.MsgSend(_item, AVFObjC.Sel("error"));
            long code = error == 0 ? 0 : AVFObjC.MsgSend(error, AVFObjC.Sel("code"));
            string message = error == 0 ? "unknown error" : AVFObjC.ToManagedString(AVFObjC.MsgSend(error, AVFObjC.Sel("localizedDescription")));
            PlatformMediaFailure failure = code switch
            {
                -1100 or 260 or 4 => _local ? PlatformMediaFailure.NotFound : PlatformMediaFailure.DownloadFailed, // file not found (NSURL / Cocoa)
                -11828 or -11829 or -11833 or -11821 => PlatformMediaFailure.UnsupportedFormat, // AVError: cannot open, unsupported
                _ when !_local && code <= -1000 && code > -1200 => PlatformMediaFailure.DownloadFailed, // NSURLError
                _ => PlatformMediaFailure.Other,
            };
            Unload();
            _client.OnFailed(failure, $"WinForms-NT (AVFoundation): {message} ({code}).");
            return;
        }

        if (status != 1)
        {
            return;
        }

        AVFObjC.CMTime now = AVFObjC.MsgSendTime(_item, AVFObjC.Sel("currentTime"));
        double seconds = AVFObjC.CMTimeGetSeconds(now);
        if (!double.IsNaN(seconds))
        {
            lock (_lock)
            {
                _position = TimeSpan.FromSeconds(Math.Max(0, seconds));
            }
        }

        if (!_opened)
        {
            double duration = AVFObjC.CMTimeGetSeconds(AVFObjC.MsgSendTime(_item, AVFObjC.Sel("duration")));
            nint asset = AVFObjC.MsgSend(_item, AVFObjC.Sel("asset"));
            bool hasVideo = AVFObjC.MsgSend(AVFObjC.MsgSend(asset, AVFObjC.Sel("tracksWithMediaType:"), AVFObjC.MediaTypeVideo), AVFObjC.Sel("count")) > 0;
            bool hasAudio = AVFObjC.MsgSend(AVFObjC.MsgSend(asset, AVFObjC.Sel("tracksWithMediaType:"), AVFObjC.MediaTypeAudio), AVFObjC.Sel("count")) > 0;
            AVFObjC.CGSize size = AVFObjC.MsgSendSize(_item, AVFObjC.Sel("presentationSize"));
            lock (_lock)
            {
                _duration = double.IsNaN(duration) || double.IsInfinity(duration) ? null : TimeSpan.FromSeconds(duration);
                _hasVideo = hasVideo && size.Width > 0;
                _hasAudio = hasAudio;
                _width = (int)Math.Round(size.Width);
                _height = (int)Math.Round(size.Height);
            }

            if (_hasVideo)
            {
                CopyFrame(now, force: true);
            }

            if (_balance != 0)
            {
                _tap = AVFoundationAudioTap.Attach(_item, _balance);
            }

            ReadMetadata();

            // No subtitles until MediaPlayer selects them.
            ReadTracks();
            if (_textGroup != 0)
            {
                AVFObjC.MsgSend(_item, AVFObjC.Sel("selectMediaOption:inMediaSelectionGroup:"), 0, _textGroup);
                ReadTracks();
            }

            _opened = true;
            ApplyRate();
            _client.OnOpened();
            return;
        }

        if (_hasVideo)
        {
            CopyFrame(now, force: _needFrame);
        }

        if (!_local)
        {
            UpdateBuffering(seconds);
        }

        // AVPlayer pauses at the end of the item (rate 0).
        if (!_endReported && _rate > 0 && _duration is { } d && seconds >= d.TotalSeconds - 0.02 && AVFObjC.MsgSendFloatResult(_player, AVFObjC.Sel("rate")) == 0)
        {
            _endReported = true;
            _client.OnEnded();
        }
    }

    /// <summary>The loaded time ranges, <c>playbackLikelyToKeepUp</c>, <c>playbackBufferEmpty</c> and <c>timeControlStatus</c> (network media).</summary>
    private void UpdateBuffering(double position)
    {
        double loadedEnd = 0, ahead = position;
        nint ranges = AVFObjC.MsgSend(_item, AVFObjC.Sel("loadedTimeRanges"));
        long count = ranges == 0 ? 0 : AVFObjC.MsgSend(ranges, AVFObjC.Sel("count"));
        for (long i = 0; i < count; i++)
        {
            nint value = AVFObjC.MsgSend(ranges, AVFObjC.Sel("objectAtIndex:"), (nint)i);
            AVFObjC.CMTimeRange range = AVFObjC.MsgSendTimeRange(value, AVFObjC.Sel("CMTimeRangeValue"));
            double start = AVFObjC.CMTimeGetSeconds(range.Start), end = start + AVFObjC.CMTimeGetSeconds(range.Duration);
            if (double.IsNaN(start) || double.IsNaN(end))
            {
                continue;
            }

            loadedEnd = Math.Max(loadedEnd, end);
            if (start <= position + 0.5 && end >= position)
            {
                ahead = Math.Max(ahead, end);
            }
        }

        bool likely = AVFObjC.MsgSendBoolResult(_item, AVFObjC.Sel("isPlaybackLikelyToKeepUp"));
        bool empty = AVFObjC.MsgSendBoolResult(_item, AVFObjC.Sel("isPlaybackBufferEmpty"));
        long control = AVFObjC.MsgSend(_player, AVFObjC.Sel("timeControlStatus")); // 0 paused, 1 waiting to play, 2 playing
        double duration = _duration?.TotalSeconds ?? 0;
        Volatile.Write(ref _downloadProgress, duration > 0 ? Math.Clamp(loadedEnd / duration, 0, 1) : 0);
        Volatile.Write(ref _bufferingProgress, likely ? 1 : Math.Clamp((ahead - position) / 5.0, 0, 1));
        bool buffering = _rate > 0 ? control == 1 || empty : empty && !likely;
        if (buffering != _buffering)
        {
            _buffering = buffering;
            if (buffering)
            {
                _client.OnBufferingStarted();
            }
            else
            {
                _client.OnBufferingEnded();
            }
        }
    }

    private void CopyFrame(AVFObjC.CMTime time, bool force)
    {
        if (_output == 0 || (!force && !AVFObjC.MsgSendBoolTime(_output, AVFObjC.Sel("hasNewPixelBufferForItemTime:"), time)))
        {
            return;
        }

        nint buffer = AVFObjC.MsgSendCopyBuffer(_output, AVFObjC.Sel("copyPixelBufferForItemTime:itemTimeForDisplay:"), time, null);
        if (buffer == 0)
        {
            return;
        }

        _needFrame = false;
        try
        {
            AVFObjC.CVPixelBufferLockBaseAddress(buffer, 1);
            try
            {
                int width = (int)AVFObjC.CVPixelBufferGetWidth(buffer);
                int height = (int)AVFObjC.CVPixelBufferGetHeight(buffer);
                int stride = (int)AVFObjC.CVPixelBufferGetBytesPerRow(buffer);
                byte* data = (byte*)AVFObjC.CVPixelBufferGetBaseAddress(buffer);
                if (width <= 0 || height <= 0 || data == null)
                {
                    return;
                }

                // Row copies into a pooled, pinned buffer (drawn without another copy), made opaque with vector instructions.
                byte[] pixels = _pool.Rent(width, height);
                PlatformVideoFramePool.CopyBgra(data, stride, pixels, width, height, setAlpha: true);
                Volatile.Write(ref _frame, _pool.Publish(pixels, width, height, TimeSpan.FromSeconds(Math.Max(0, AVFObjC.CMTimeGetSeconds(time))), Interlocked.Increment(ref _sequence)));
            }
            finally
            {
                AVFObjC.CVPixelBufferUnlockBaseAddress(buffer, 1);
            }
        }
        finally
        {
            AVFObjC.CFRelease(buffer);
        }

        _client.OnNewFrame();
    }
}

/// <summary>The Objective-C runtime, AVFoundation, CoreMedia and CoreVideo functions the backend calls.</summary>
#pragma warning disable IDE1006 // the native functions keep their C names
internal static unsafe class AVFObjC
{
    private static readonly object s_lock = new();
    private static bool s_loaded;
    private static string? s_error;
    private static nint s_msgSend;
    private static nint s_msgSendStret;

    internal static delegate* unmanaged<byte*, nint> objc_getClass;
    internal static delegate* unmanaged<byte*, nint> sel_registerName;
    internal static delegate* unmanaged<nint> objc_autoreleasePoolPush;
    internal static delegate* unmanaged<nint, void> objc_autoreleasePoolPop;
    internal static delegate* unmanaged<nint, nint> objc_retain;
    internal static delegate* unmanaged<nint, void> objc_release;
    internal static delegate* unmanaged<CMTime, double> CMTimeGetSeconds;
    internal static delegate* unmanaged<double, int, CMTime> CMTimeMakeWithSeconds;
    internal static delegate* unmanaged<nint, ulong, int> CVPixelBufferLockBaseAddress;
    internal static delegate* unmanaged<nint, ulong, int> CVPixelBufferUnlockBaseAddress;
    internal static delegate* unmanaged<nint, nint> CVPixelBufferGetBaseAddress;
    internal static delegate* unmanaged<nint, nuint> CVPixelBufferGetBytesPerRow;
    internal static delegate* unmanaged<nint, nuint> CVPixelBufferGetWidth;
    internal static delegate* unmanaged<nint, nuint> CVPixelBufferGetHeight;
    internal static delegate* unmanaged<nint, void> CFRelease;

    internal static nint PixelFormatTypeKey;
    internal static nint MediaTypeVideo;
    internal static nint MediaTypeAudio;
    internal static nint MediaCharacteristicAudible;
    internal static nint MediaCharacteristicLegible;

    internal static delegate* unmanaged<nint, byte*, nuint, nint> objc_allocateClassPair;
    internal static delegate* unmanaged<nint, void> objc_registerClassPair;
    internal static delegate* unmanaged<nint, nint, nint, byte*, byte> class_addMethod;
    internal static delegate* unmanaged<byte*, nint, nint> dispatch_queue_create;

    internal static string? EnsureLoaded()
    {
        lock (s_lock)
        {
            if (!s_loaded)
            {
                s_loaded = true;
                s_error = Load();
            }

            return s_error;
        }
    }

    private static string? Load()
    {
        if (!(OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst() || OperatingSystem.IsTvOS()))
        {
            return "WinForms-NT: AVFoundation exists only on Apple platforms.";
        }

        if (!NativeLibrary.TryLoad("/usr/lib/libobjc.A.dylib", out nint objc)
            || !NativeLibrary.TryLoad("/System/Library/Frameworks/AVFoundation.framework/AVFoundation", out nint avf)
            || !NativeLibrary.TryLoad("/System/Library/Frameworks/CoreMedia.framework/CoreMedia", out nint coreMedia)
            || !NativeLibrary.TryLoad("/System/Library/Frameworks/CoreVideo.framework/CoreVideo", out nint coreVideo)
            || !NativeLibrary.TryLoad("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation", out nint coreFoundation))
        {
            return "WinForms-NT: AVFoundation could not be loaded.";
        }

        NativeLibrary.TryLoad("/System/Library/Frameworks/Foundation.framework/Foundation", out _);
        try
        {
            s_msgSend = Get(objc, "objc_msgSend");
            s_msgSendStret = RuntimeInformation.ProcessArchitecture == Architecture.X64 ? Get(objc, "objc_msgSend_stret") : s_msgSend;
            objc_getClass = (delegate* unmanaged<byte*, nint>)Get(objc, "objc_getClass");
            sel_registerName = (delegate* unmanaged<byte*, nint>)Get(objc, "sel_registerName");
            objc_autoreleasePoolPush = (delegate* unmanaged<nint>)Get(objc, "objc_autoreleasePoolPush");
            objc_autoreleasePoolPop = (delegate* unmanaged<nint, void>)Get(objc, "objc_autoreleasePoolPop");
            objc_retain = (delegate* unmanaged<nint, nint>)Get(objc, "objc_retain");
            objc_release = (delegate* unmanaged<nint, void>)Get(objc, "objc_release");
            CMTimeGetSeconds = (delegate* unmanaged<CMTime, double>)Get(coreMedia, "CMTimeGetSeconds");
            CMTimeMakeWithSeconds = (delegate* unmanaged<double, int, CMTime>)Get(coreMedia, "CMTimeMakeWithSeconds");
            CVPixelBufferLockBaseAddress = (delegate* unmanaged<nint, ulong, int>)Get(coreVideo, "CVPixelBufferLockBaseAddress");
            CVPixelBufferUnlockBaseAddress = (delegate* unmanaged<nint, ulong, int>)Get(coreVideo, "CVPixelBufferUnlockBaseAddress");
            CVPixelBufferGetBaseAddress = (delegate* unmanaged<nint, nint>)Get(coreVideo, "CVPixelBufferGetBaseAddress");
            CVPixelBufferGetBytesPerRow = (delegate* unmanaged<nint, nuint>)Get(coreVideo, "CVPixelBufferGetBytesPerRow");
            CVPixelBufferGetWidth = (delegate* unmanaged<nint, nuint>)Get(coreVideo, "CVPixelBufferGetWidth");
            CVPixelBufferGetHeight = (delegate* unmanaged<nint, nuint>)Get(coreVideo, "CVPixelBufferGetHeight");
            CFRelease = (delegate* unmanaged<nint, void>)Get(coreFoundation, "CFRelease");

            // Global constants are pointers to the objects.
            PixelFormatTypeKey = *(nint*)Get(coreVideo, "kCVPixelBufferPixelFormatTypeKey");
            MediaTypeVideo = *(nint*)Get(avf, "AVMediaTypeVideo");
            MediaTypeAudio = *(nint*)Get(avf, "AVMediaTypeAudio");
            MediaCharacteristicAudible = *(nint*)Get(avf, "AVMediaCharacteristicAudible");
            MediaCharacteristicLegible = *(nint*)Get(avf, "AVMediaCharacteristicLegible");
            objc_allocateClassPair = (delegate* unmanaged<nint, byte*, nuint, nint>)Get(objc, "objc_allocateClassPair");
            objc_registerClassPair = (delegate* unmanaged<nint, void>)Get(objc, "objc_registerClassPair");
            class_addMethod = (delegate* unmanaged<nint, nint, nint, byte*, byte>)Get(objc, "class_addMethod");
            if (NativeLibrary.TryLoad("/usr/lib/libSystem.B.dylib", out nint system) && NativeLibrary.TryGetExport(system, "dispatch_queue_create", out nint queueCreate))
            {
                dispatch_queue_create = (delegate* unmanaged<byte*, nint, nint>)queueCreate;
            }
        }
        catch (EntryPointNotFoundException e)
        {
            return "WinForms-NT: AVFoundation is missing " + e.Message + ".";
        }

        if (Class("AVPlayer") == 0)
        {
            return "WinForms-NT: AVFoundation's AVPlayer class was not found.";
        }

        if (OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst())
        {
            // iOS: the playback audio session category, so that media is heard with the ring/silent switch on silent
            // (the default category is silenced by it).
            try
            {
                nint session = MsgSend(Class("AVAudioSession"), Sel("sharedInstance"));
                nint category = *(nint*)Get(avf, "AVAudioSessionCategoryPlayback");
                if (session != 0 && category != 0)
                {
                    ((delegate* unmanaged<nint, nint, nint, nint, byte>)s_msgSend)(session, Sel("setCategory:error:"), category, 0);
                }
            }
            catch (EntryPointNotFoundException)
            {
                // AVFAudio's constants are not reachable through AVFoundation here: keep the default category.
            }
        }

        return null;
    }

    private static nint Get(nint library, string name) =>
        NativeLibrary.TryGetExport(library, name, out nint address) ? address : throw new EntryPointNotFoundException(name);

    internal static nint Class(string name)
    {
        fixed (byte* n = Utf8(name))
        {
            return objc_getClass(n);
        }
    }

    internal static nint Sel(string name)
    {
        fixed (byte* n = Utf8(name))
        {
            return sel_registerName(n);
        }
    }

    internal static nint Retain(nint obj) => obj == 0 ? 0 : objc_retain(obj);

    /// <summary>
    ///  Defines an Objective-C class (once: an existing class of that name is returned) with methods implemented by
    ///  unmanaged function pointers.
    /// </summary>
    internal static nint DefineClass(string name, string superclass, params (string Selector, nint Implementation, string Types)[] methods)
    {
        nint existing = Class(name);
        if (existing != 0)
        {
            return existing;
        }

        nint cls;
        fixed (byte* n = Utf8(name))
        {
            cls = objc_allocateClassPair(Class(superclass), n, 0);
        }

        if (cls == 0)
        {
            return Class(name);
        }

        foreach ((string selector, nint implementation, string types) in methods)
        {
            fixed (byte* t = Utf8(types))
            {
                class_addMethod(cls, Sel(selector), implementation, t);
            }
        }

        objc_registerClassPair(cls);
        return cls;
    }

    /// <summary>A serial dispatch queue (for delegates), or 0.</summary>
    internal static nint DispatchQueue(string label)
    {
        if (dispatch_queue_create == null)
        {
            return 0;
        }

        fixed (byte* l = Utf8(label))
        {
            return dispatch_queue_create(l, 0);
        }
    }

    internal static void MsgSendLong(nint obj, nint sel, long value) => ((delegate* unmanaged<nint, nint, long, void>)s_msgSend)(obj, sel, value);

    internal static void MsgSendRect(nint obj, nint sel, CGRect rect) => ((delegate* unmanaged<nint, nint, CGRect, void>)s_msgSend)(obj, sel, rect);

    internal static void MsgSendObjectDouble(nint obj, nint sel, nint a, nint b, double c) => ((delegate* unmanaged<nint, nint, nint, nint, double, void>)s_msgSend)(obj, sel, a, b, c);

    internal static nint MsgSendDouble(nint obj, nint sel, double value) => ((delegate* unmanaged<nint, nint, double, nint>)s_msgSend)(obj, sel, value);

    internal static nint MsgSendSizeObject(nint obj, nint sel, CGSize size, nint value) => ((delegate* unmanaged<nint, nint, CGSize, nint, nint>)s_msgSend)(obj, sel, size, value);

    internal static void MsgSendBool(nint obj, nint sel, bool value) => ((delegate* unmanaged<nint, nint, byte, void>)s_msgSend)(obj, sel, value ? (byte)1 : (byte)0);

    internal static bool MsgSendBoolResult(nint obj, nint sel) => ((delegate* unmanaged<nint, nint, byte>)s_msgSend)(obj, sel) != 0;

    internal static double MsgSendDoubleResult(nint obj, nint sel) => ((delegate* unmanaged<nint, nint, double>)s_msgSend)(obj, sel);

    internal static void Release(nint obj)
    {
        if (obj != 0)
        {
            objc_release(obj);
        }
    }

    /// <summary>An autoreleased <c>NSString</c>.</summary>
    internal static nint String(string value)
    {
        fixed (byte* s = Utf8(value))
        {
            return ((delegate* unmanaged<nint, nint, byte*, nint>)s_msgSend)(Class("NSString"), Sel("stringWithUTF8String:"), s);
        }
    }

    internal static string ToManagedString(nint nsString) =>
        nsString == 0 ? string.Empty : Marshal.PtrToStringUTF8(MsgSend(nsString, Sel("UTF8String"))) ?? string.Empty;

    internal static nint MsgSend(nint obj, nint sel) => ((delegate* unmanaged<nint, nint, nint>)s_msgSend)(obj, sel);

    internal static nint MsgSend(nint obj, nint sel, nint a) => ((delegate* unmanaged<nint, nint, nint, nint>)s_msgSend)(obj, sel, a);

    internal static nint MsgSend(nint obj, nint sel, nint a, nint b) => ((delegate* unmanaged<nint, nint, nint, nint, nint>)s_msgSend)(obj, sel, a, b);

    internal static nint MsgSend(nint obj, nint sel, CMTime a, CMTime b, CMTime c) => ((delegate* unmanaged<nint, nint, CMTime, CMTime, CMTime, nint>)s_msgSend)(obj, sel, a, b, c);

    internal static nint MsgSendInt(nint obj, nint sel, int a) => ((delegate* unmanaged<nint, nint, int, nint>)s_msgSend)(obj, sel, a);

    internal static void MsgSendFloat(nint obj, nint sel, float a) => ((delegate* unmanaged<nint, nint, float, void>)s_msgSend)(obj, sel, a);

    internal static float MsgSendFloatResult(nint obj, nint sel) => ((delegate* unmanaged<nint, nint, float>)s_msgSend)(obj, sel);

    internal static CMTime MsgSendTime(nint obj, nint sel) => ((delegate* unmanaged<nint, nint, CMTime>)s_msgSendStret)(obj, sel);

    internal static CMTimeRange MsgSendTimeRange(nint obj, nint sel) => ((delegate* unmanaged<nint, nint, CMTimeRange>)s_msgSendStret)(obj, sel);

    internal static CGSize MsgSendSize(nint obj, nint sel) => ((delegate* unmanaged<nint, nint, CGSize>)s_msgSend)(obj, sel);

    internal static bool MsgSendBoolTime(nint obj, nint sel, CMTime a) => ((delegate* unmanaged<nint, nint, CMTime, byte>)s_msgSend)(obj, sel, a) != 0;

    internal static nint MsgSendCopyBuffer(nint obj, nint sel, CMTime a, CMTime* display) => ((delegate* unmanaged<nint, nint, CMTime, CMTime*, nint>)s_msgSend)(obj, sel, a, display);

    private static byte[] Utf8(string value)
    {
        byte[] bytes = new byte[System.Text.Encoding.UTF8.GetByteCount(value) + 1];
        System.Text.Encoding.UTF8.GetBytes(value, 0, value.Length, bytes, 0);
        return bytes;
    }

    /// <summary>CoreMedia's <c>CMTime</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct CMTime
    {
        public long Value;
        public int Timescale;
        public uint Flags;
        public long Epoch;
    }

    /// <summary>CoreMedia's <c>CMTimeRange</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct CMTimeRange
    {
        public CMTime Start;
        public CMTime Duration;
    }

    /// <summary>CoreGraphics' <c>CGRect</c> (64-bit).</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct CGRect
    {
        public double X;
        public double Y;
        public double Width;
        public double Height;
    }

    /// <summary>CoreGraphics' <c>CGSize</c> (64-bit).</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct CGSize
    {
        public double Width;
        public double Height;
    }
}
