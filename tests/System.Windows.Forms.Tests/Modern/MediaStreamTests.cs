// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Text;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;
using static System.Windows.Forms.Tests.Modern.MediaPlayerTests;

namespace System.Windows.Forms.Tests.Modern;

/// <summary>
///  <see cref="MediaPlayer.Open(Stream, string?)"/> (docs/MEDIA.md, Streams): seekable streams read by the backend,
///  streams that cannot seek and backends without streams through a temporary file; GStreamer's appsrc on real media.
/// </summary>
public class MediaStreamTests : HeadlessTest
{
    /// <summary>A read-only stream that cannot seek (like a network stream).</summary>
    private sealed class ForwardOnlyStream(Stream inner) : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>A backend over the headless one that does not read streams (the default of IPlatformMediaPlayer).</summary>
    private sealed class NoStreamBackend(HeadlessMediaPlayback inner) : IPlatformMediaPlayback
    {
        public string Name => "NoStreams";

        public IPlatformMediaPlayer CreatePlayer(IPlatformMediaPlayerClient client) => new Player(inner.CreatePlayer(client));

        private sealed class Player(IPlatformMediaPlayer inner) : IPlatformMediaPlayer
        {
            public double Rate { get => inner.Rate; set => inner.Rate = value; }

            public TimeSpan Position { get => inner.Position; set => inner.Position = value; }

            public TimeSpan? Duration => inner.Duration;

            public double Volume { get => inner.Volume; set => inner.Volume = value; }

            public double Balance { get => inner.Balance; set => inner.Balance = value; }

            public bool IsScrubbingEnabled { get => inner.IsScrubbingEnabled; set => inner.IsScrubbingEnabled = value; }

            public bool HasAudio => inner.HasAudio;

            public bool HasVideo => inner.HasVideo;

            public int NaturalWidth => inner.NaturalWidth;

            public int NaturalHeight => inner.NaturalHeight;

            public bool IsBuffering => inner.IsBuffering;

            public double BufferingProgress => inner.BufferingProgress;

            public double DownloadProgress => inner.DownloadProgress;

            public bool CanPause => inner.CanPause;

            public PlatformVideoFrame? CurrentFrame => inner.CurrentFrame;

            public void Open(Uri source) => inner.Open(source);

            public void Close() => inner.Close();

            public void Dispose() => inner.Dispose();
        }
    }

    private static MemoryStream Described(string uri) => new(Encoding.UTF8.GetBytes(uri));

    [Fact]
    public void SeekableStream_IsReadByTheBackend()
    {
        HeadlessMediaPlayback media = ManualMedia();
        using MediaPlayer player = new() { Backend = media };
        List<string> events = [];
        player.SourceChanged += (s, e) => events.Add("source");
        using MemoryStream stream = Described("headless://video?duration=3&width=64&height=48");
        stream.Position = 0;
        player.Open(stream);
        Assert.Equal(MediaPlayerState.Opening, player.State);
        Assert.Same(stream, player.SourceStream);
        Assert.Null(player.Source);
        Assert.Null(player.SourceUri);
        WaitFor(() => player.IsOpen);
        Assert.Equal(["source"], events);
        Assert.Equal(64, player.NaturalVideoWidth);
        Assert.Equal(TimeSpan.FromSeconds(3), player.Duration);
        Assert.Null(player.NTTemporaryFile);

        HeadlessMediaPlaybackPlayer backend = Assert.Single(media.Players);
        Assert.NotNull(backend.OpenedStream);
        Assert.Equal(stream.Length, backend.OpenedStream!.Length);
        Assert.Equal(stream.Length, backend.OpenedStream.BytesRead);
        Assert.Equal(stream.ToArray(), backend.StreamBuffer);

        // Source = null closes stream media too.
        player.Source = null;
        Assert.Equal(MediaPlayerState.Closed, player.State);
        Assert.Null(player.SourceStream);
    }

    [Fact]
    public void Stream_StartsAtItsPosition_AndTheContentTypeTellsAudio()
    {
        HeadlessMediaPlayback media = ManualMedia();
        using MediaPlayer player = new() { Backend = media };
        using MemoryStream stream = new([1, 2, 3, 4, 5, 6, 7, 8]);
        stream.Position = 3;
        player.Open(stream, "audio/mpeg");
        WaitFor(() => player.IsOpen);
        Assert.False(player.HasVideo);
        Assert.True(player.HasAudio);
        Assert.Equal(new byte[] { 4, 5, 6, 7, 8 }, Assert.Single(media.Players).StreamBuffer);
        Assert.Equal("audio/mpeg", Assert.Single(media.Players).OpenedStream!.ContentType);
    }

    [Fact]
    public void ForwardOnlyStream_IsCopiedToATemporaryFile()
    {
        HeadlessMediaPlayback media = ManualMedia();
        using MediaPlayer player = new() { Backend = media };
        byte[] wav = [.. "RIFF"u8, 0, 0, 0, 0, .. "WAVEfmt "u8, 0, 0];
        player.Open(new ForwardOnlyStream(new MemoryStream(wav)));
        WaitFor(() => player.State != MediaPlayerState.Opening);
        string file = Assert.IsType<string>(player.NTTemporaryFile);
        Assert.True(File.Exists(file));
        Assert.EndsWith(".wav", file, StringComparison.Ordinal);
        Assert.Equal(wav, File.ReadAllBytes(file));

        // The headless backend opens existing files: audio only for .wav.
        Assert.True(player.IsOpen);
        Assert.False(player.HasVideo);

        // Closing deletes the file.
        player.Close();
        Assert.False(File.Exists(file));
        Assert.Null(player.NTTemporaryFile);
    }

    [Fact]
    public void BackendWithoutStreams_GetsATemporaryFile()
    {
        HeadlessMediaPlayback media = ManualMedia();
        using MediaPlayer player = new() { Backend = new NoStreamBackend(media) };
        using MemoryStream stream = new([0, 0, 0, 24, .. "ftypisom"u8, 0, 0, 0, 0]);
        player.Open(stream, "video/mp4");
        WaitFor(() => player.State != MediaPlayerState.Opening);
        string file = Assert.IsType<string>(player.NTTemporaryFile);
        Assert.EndsWith(".mp4", file, StringComparison.Ordinal);
        Assert.True(player.IsOpen);
        Assert.True(player.HasVideo);

        // Other media: the file goes.
        player.Open(Video);
        Assert.False(File.Exists(file));
        WaitFor(() => player.IsOpen);
    }

    [Fact]
    public void PlatformMediaStream_ReadsAtOffsets_AndGuessesTheFormat()
    {
        PlatformMediaStream stream = new(new MemoryStream([.. "OggS"u8, 1, 2, 3]), null);
        Assert.Equal(7, stream.Length);
        Span<byte> buffer = stackalloc byte[4];
        Assert.Equal(3, stream.ReadAt(4, buffer));
        Assert.Equal(new byte[] { 1, 2, 3 }, buffer[..3].ToArray());
        Assert.Equal(0, stream.ReadAt(7, buffer));
        Assert.Equal("ogg", stream.GuessExtension());
        Assert.Equal("webm", new PlatformMediaStream(new MemoryStream([0x1A, 0x45, 0xDF, 0xA3, 0]), null).GuessExtension());
        Assert.Equal("mp3", new PlatformMediaStream(new MemoryStream([.. "ID3"u8, 4, 0]), null).GuessExtension());
        Assert.Equal("mov", new PlatformMediaStream(new MemoryStream([0, 0, 0, 20, .. "ftypqt  "u8, 0, 0]), null).GuessExtension());
        Assert.Equal("mkv", new PlatformMediaStream(new MemoryStream([1]), "video/x-matroska").GuessExtension());
        Assert.Null(new PlatformMediaStream(new MemoryStream([1, 2, 3]), null).GuessExtension());
        Assert.Equal("video/mp4", new PlatformMediaStream(new MemoryStream([0, 0, 0, 20, .. "ftypisom"u8]), null).GuessContentType());
        Assert.Throws<ArgumentException>(() => new PlatformMediaStream(new ForwardOnlyStream(new MemoryStream()), null));
    }

    [GStreamerFact]
    public void GStreamer_SeekableStream_PlaysThroughAppsrc()
    {
        IPlatformMediaPlayback backend = new System.Windows.Forms.Platform.Linux.GStreamerMediaPlayback();
        using FileStream file = File.OpenRead(MediaBackendTests.Clip("bars.webm"));
        using MediaPlayer player = new() { Backend = backend };
        player.Open(file, "video/webm");
        WaitFor(() => player.State != MediaPlayerState.Opening, 15000);
        Assert.True(player.LastError is null, player.LastError?.Message);
        Assert.Null(player.NTTemporaryFile);
        Assert.Equal(160, player.NaturalVideoWidth);
        Assert.InRange(player.Duration.TotalSeconds, 1.85, 2.15);
        WaitFor(() => player.CurrentFrameSequence >= 0, 15000);
        using (Bitmap frame = player.GetCurrentFrame()!)
        {
            MediaBackendTests.AssertBars(frame);
        }

        bool ended = false;
        player.MediaEnded += (s, e) => ended = true;
        player.Play();
        WaitFor(() => ended, 15000);

        // Seeking reads earlier bytes again (random access).
        player.Position = TimeSpan.FromSeconds(0.5);
        WaitFor(() => Math.Abs(player.Position.TotalSeconds - 0.5) < 0.15, 15000);
    }

    [GStreamerFact]
    public void GStreamer_ForwardOnlyStream_PlaysFromATemporaryFile()
    {
        IPlatformMediaPlayback backend = new System.Windows.Forms.Platform.Linux.GStreamerMediaPlayback();
        using FileStream file = File.OpenRead(MediaBackendTests.Clip("bars.webm"));
        using MediaPlayer player = new() { Backend = backend };
        player.Open(new ForwardOnlyStream(file));
        WaitFor(() => player.State != MediaPlayerState.Opening, 15000);
        Assert.True(player.LastError is null, player.LastError?.Message);
        string temporary = Assert.IsType<string>(player.NTTemporaryFile);
        Assert.EndsWith(".webm", temporary, StringComparison.Ordinal);
        Assert.Equal(160, player.NaturalVideoWidth);
        player.Close();
        Assert.False(File.Exists(temporary));
    }
}
