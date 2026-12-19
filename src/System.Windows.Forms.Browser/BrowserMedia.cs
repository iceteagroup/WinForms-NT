// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform.Browser;

/// <summary>
///  <see cref="MediaPlayer"/> and <see cref="MediaPlayerView"/> in a page: the browser's decoders through a hidden
///  &lt;video&gt; element. Each new frame (requestVideoFrameCallback) is drawn into a canvas and its pixels are copied
///  into a <see cref="PlatformVideoFrame"/>, which <see cref="MediaPlayerView"/> draws like on the other platforms.
///  Sources: http(s) URLs; a file under the application's folder is the page's URL of the same relative path (the
///  samples serve their Media folder); another file of the in-memory file system is played from a blob.
/// </summary>
internal sealed class BrowserMediaPlayback : IPlatformMediaPlayback
{
    private readonly BrowserPlatform _platform;

    internal BrowserMediaPlayback(BrowserPlatform platform) => _platform = platform;

    public string Name => "Browser";

    public IPlatformMediaPlayer CreatePlayer(IPlatformMediaPlayerClient client) => new BrowserMediaPlayer(_platform, client);
}

internal sealed class BrowserMediaPlayer : IPlatformMediaPlayer
{
    private static int s_nextId = 1;

    private readonly BrowserPlatform _platform;
    private readonly IPlatformMediaPlayerClient _client;
    private readonly PlatformVideoFramePool _frames = new();
    private PlatformVideoFrame? _frame;
    private long _sequence;
    private double _rate;
    private double _volume = 1;
    private bool _opened;
    private bool _disposed;

    internal BrowserMediaPlayer(BrowserPlatform platform, IPlatformMediaPlayerClient client)
    {
        _platform = platform;
        _client = client;
        Id = s_nextId++;
        BrowserInterop.MediaCreate(Id);
        platform.AddMediaPlayer(this);
    }

    internal int Id { get; }

    public void Open(Uri source)
    {
        _opened = false;
        string url;
        if (source.IsFile)
        {
            string path = source.LocalPath;
            string root = AppContext.BaseDirectory;
            if (path.StartsWith(root, StringComparison.Ordinal) && !File.Exists(path))
            {
                url = path[root.Length..].Replace('\\', '/').TrimStart('/');
            }
            else if (File.Exists(path))
            {
                BrowserInterop.MediaOpenBytes(Id, File.ReadAllBytes(path), NTMediaType(path));
                return;
            }
            else
            {
                _client.OnFailed(PlatformMediaFailure.NotFound, $"{path} was not found.");
                return;
            }
        }
        else
        {
            url = source.AbsoluteUri;
        }

        BrowserInterop.MediaOpen(Id, url);
    }

    private static string NTMediaType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".mp4" or ".m4v" => "video/mp4",
        ".webm" => "video/webm",
        ".mkv" => "video/x-matroska",
        ".wav" => "audio/wav",
        ".mp3" => "audio/mpeg",
        ".ogg" or ".oga" => "audio/ogg",
        ".flac" => "audio/flac",
        _ => string.Empty,
    };

    public void Close()
    {
        _opened = false;
        BrowserInterop.MediaClose(Id);
        _frame = null;
    }

    public double Rate
    {
        get => _rate;
        set
        {
            _rate = Math.Max(0, value);
            BrowserInterop.MediaRate(Id, _rate);
        }
    }

    public TimeSpan Position
    {
        get => TimeSpan.FromSeconds(BrowserInterop.MediaInfo(Id)[0]);
        set => BrowserInterop.MediaSeek(Id, value.TotalSeconds);
    }

    public TimeSpan? Duration
    {
        get
        {
            double d = BrowserInterop.MediaInfo(Id)[1];
            return _opened && double.IsFinite(d) && d > 0 ? TimeSpan.FromSeconds(d) : null;
        }
    }

    public double Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0, 1);
            BrowserInterop.MediaVolume(Id, _volume);
        }
    }

    public double Balance { get; set; }

    public bool IsScrubbingEnabled { get; set; }

    public bool HasAudio => _opened;

    public bool HasVideo => NaturalWidth > 0;

    public int NaturalWidth => _opened ? (int)BrowserInterop.MediaInfo(Id)[2] : 0;

    public int NaturalHeight => _opened ? (int)BrowserInterop.MediaInfo(Id)[3] : 0;

    public bool IsBuffering => BrowserInterop.MediaInfo(Id)[4] != 0;

    public double BufferingProgress => IsBuffering ? 0 : 1;

    public double DownloadProgress => BrowserInterop.MediaInfo(Id)[5];

    public bool CanPause => true;

    public PlatformVideoFrame? CurrentFrame => _frame;

    /// <summary>An event of the video element (winforms-nt.js): 1 opened, 2 ended, 3 failed, 4 buffering, 5 playing, 6 frame.</summary>
    internal void OnEvent(int kind, string text, double width, double height)
    {
        switch (kind)
        {
            case 1:
                _opened = true;
                _client.OnOpened();
                break;
            case 2:
                _client.OnEnded();
                break;
            case 3:
                _client.OnFailed(text.Contains("SRC_NOT_SUPPORTED", StringComparison.Ordinal) || text.Contains("format", StringComparison.OrdinalIgnoreCase) ? PlatformMediaFailure.UnsupportedFormat : PlatformMediaFailure.Other, text);
                break;
            case 4:
                _client.OnBufferingStarted();
                break;
            case 5:
                _client.OnBufferingEnded();
                break;
            case 6:
                TakeFrame((int)width, (int)height);
                break;
        }
    }

    private void TakeFrame(int width, int height)
    {
        if (width <= 0 || height <= 0)
        {
            return;
        }

        byte[] rgba = BrowserInterop.MediaFramePixels(Id);
        if (rgba.Length < width * height * 4)
        {
            return;
        }

        byte[] bgra = _frames.Rent(width, height);
        unsafe
        {
            fixed (byte* s = rgba)
            fixed (byte* t = bgra)
            {
                // RGBA and BGRA differ by the same swap of R and B.
                BrowserWindow.ToRgba((uint*)s, (uint*)t, width * height);
            }
        }

        PlatformVideoFrame frame = _frames.Publish(bgra, width, height, Position, ++_sequence);
        _frame = frame;
        _client.OnNewFrame();
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            _platform.RemoveMediaPlayer(this);
            BrowserInterop.MediaDestroy(Id);
        }
    }
}
