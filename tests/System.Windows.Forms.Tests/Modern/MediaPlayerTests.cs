// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests.Modern;

/// <summary>
///  <see cref="MediaPlayer"/> on the deterministic headless backend (<see cref="HeadlessMediaPlayback"/> with a manual
///  clock): lifecycle and events, seeking, speed, loop, failures, buffering, script commands, frames (docs/MEDIA.md).
/// </summary>
public class MediaPlayerTests : HeadlessTest
{
    internal const string Video = "headless://video?duration=3&width=160&height=90&fps=10";

    internal static HeadlessMediaPlayback ManualMedia() => new() { ManualClock = true };

    /// <summary>Pumps the UI thread until <paramref name="condition"/> holds (the headless backend opens on the thread pool).</summary>
    internal static void WaitFor(Func<bool> condition, int timeoutMs = 5000)
    {
        long end = Environment.TickCount64 + timeoutMs;
        while (!condition())
        {
            if (Environment.TickCount64 > end)
            {
                throw new TimeoutException("The condition was not met in time.");
            }

            DoEvents();
            Thread.Sleep(2);
        }

        DoEvents();
    }

    internal static void Advance(HeadlessMediaPlayback media, double seconds)
    {
        media.Advance(TimeSpan.FromSeconds(seconds));
        DoEvents();
    }

    private static MediaPlayer OpenPlayer(HeadlessMediaPlayback media, string source = Video, bool autoPlay = false)
    {
        MediaPlayer player = new() { Backend = media, AutoPlay = autoPlay };
        player.Open(source);
        WaitFor(() => player.State != MediaPlayerState.Opening);
        return player;
    }

    [Fact]
    public void Open_RaisesMediaOpenedWithTheMetadata()
    {
        HeadlessMediaPlayback media = ManualMedia();
        using MediaPlayer player = new() { Backend = media };
        List<string> events = [];
        player.MediaOpened += (s, e) => events.Add("opened");
        player.StateChanged += (s, e) => events.Add("state:" + player.State);
        player.SourceChanged += (s, e) => events.Add("source");
        player.Source = Video;
        Assert.Equal(MediaPlayerState.Opening, player.State);
        Assert.False(player.IsOpen);
        Assert.Null(player.NaturalDuration);
        WaitFor(() => player.IsOpen);

        Assert.Equal(["state:Opening", "source", "state:Paused", "opened"], events);
        Assert.Equal(Video, player.Source);
        Assert.Equal(new Uri(Video), player.SourceUri);
        Assert.Equal("Headless", player.BackendName);
        Assert.Equal(TimeSpan.FromSeconds(3), player.NaturalDuration);
        Assert.Equal(TimeSpan.FromSeconds(3), player.Duration);
        Assert.True(player.HasVideo);
        Assert.True(player.HasAudio);
        Assert.Equal(160, player.NaturalVideoWidth);
        Assert.Equal(90, player.NaturalVideoHeight);
        Assert.True(player.CanPause);
        Assert.True(player.CanSeek);
        Assert.Equal(1, player.DownloadProgress);
        Assert.False(player.IsBuffering);
        Assert.Equal(TimeSpan.Zero, player.Position);
        Assert.False(player.IsPlaying);
    }

    [Fact]
    public void Events_AreRaisedOnTheCreatingThread()
    {
        HeadlessMediaPlayback media = ManualMedia();
        int uiThread = Environment.CurrentManagedThreadId;
        List<int> threads = [];
        using MediaPlayer player = new() { Backend = media, AutoPlay = true };
        player.MediaOpened += (s, e) => threads.Add(Environment.CurrentManagedThreadId);
        player.FrameAvailable += (s, e) => threads.Add(Environment.CurrentManagedThreadId);
        player.StateChanged += (s, e) => threads.Add(Environment.CurrentManagedThreadId);
        player.Open(Video);
        WaitFor(() => player.IsPlaying);

        // Frames from a thread pool thread.
        Task.Run(() => media.Advance(TimeSpan.FromSeconds(0.5))).Wait();
        WaitFor(() => threads.Count >= 4);
        Assert.All(threads, id => Assert.Equal(uiThread, id));
    }

    [Fact]
    public void AutoPlay_PlaysWhenOpen_AndPlayBeforeOpenIsKept()
    {
        HeadlessMediaPlayback media = ManualMedia();
        using MediaPlayer auto = OpenPlayer(media, autoPlay: true);
        Assert.Equal(MediaPlayerState.Playing, auto.State);

        using MediaPlayer manual = new() { Backend = media };
        manual.Open(Video);
        manual.Play();
        Assert.Equal(MediaPlayerState.Opening, manual.State);
        WaitFor(() => manual.IsOpen);
        Assert.Equal(MediaPlayerState.Playing, manual.State);
    }

    [Fact]
    public void Playback_FollowsTheClock_AndPublishesFrames()
    {
        HeadlessMediaPlayback media = ManualMedia();
        using MediaPlayer player = OpenPlayer(media);
        int frames = 0;
        player.FrameAvailable += (s, e) => frames++;

        // Paused: the clock does not move the position.
        Advance(media, 1);
        Assert.Equal(TimeSpan.Zero, player.Position);

        player.Play();
        Advance(media, 1.25);
        Assert.Equal(TimeSpan.FromSeconds(1.25), player.Position);
        Assert.True(frames >= 1);

        using Bitmap frame = player.GetCurrentFrame()!;
        Assert.Equal(new Size(160, 90), frame.Size);
        Assert.Equal(Color.FromArgb(255, 255, 0, 0), frame.GetPixel(10, 10));
        Assert.Equal(Color.FromArgb(255, 0, 255, 0), frame.GetPixel(150, 10));
        Assert.Equal(Color.FromArgb(255, 0, 0, 255), frame.GetPixel(10, 80));
        byte shade = HeadlessMediaPlayback.FrameShade(12); // frame 12 at 1.25 s, 10 fps
        Assert.Equal(Color.FromArgb(255, shade, shade, shade), frame.GetPixel(150, 80));

        player.Pause();
        Assert.Equal(MediaPlayerState.Paused, player.State);
        Advance(media, 1);
        Assert.Equal(TimeSpan.FromSeconds(1.25), player.Position);
    }

    [Fact]
    public void DrawFrame_DrawsTheCurrentFrameStretched()
    {
        HeadlessMediaPlayback media = ManualMedia();
        using MediaPlayer player = OpenPlayer(media);
        using Bitmap target = new(80, 40);
        using (Graphics g = Graphics.FromImage(target))
        {
            g.Clear(Color.White);
            Assert.True(player.DrawFrame(g, new Rectangle(0, 0, 80, 40)));
        }

        Assert.Equal(Color.FromArgb(255, 255, 0, 0), target.GetPixel(5, 5));
        Assert.Equal(Color.FromArgb(255, 0, 255, 0), target.GetPixel(75, 5));
        Assert.Equal(Color.FromArgb(255, 0, 0, 255), target.GetPixel(5, 35));

        player.Close();
        using Graphics g2 = Graphics.FromImage(target);
        Assert.False(player.DrawFrame(g2, new Rectangle(0, 0, 80, 40)));
        Assert.Null(player.GetCurrentFrame());
    }

    [Fact]
    public void Position_Seeks_ClampsAndRaisesPositionChanged()
    {
        HeadlessMediaPlayback media = ManualMedia();
        using MediaPlayer player = OpenPlayer(media);
        player.ScrubbingEnabled = true;
        List<TimeSpan> positions = [];
        player.PositionChanged += (s, e) => positions.Add(player.Position);
        long before = player.CurrentFrameSequence;

        player.Position = TimeSpan.FromSeconds(2);
        Assert.Equal(TimeSpan.FromSeconds(2), player.Position);
        DoEvents();
        Assert.NotEqual(before, player.CurrentFrameSequence); // scrubbing shows the frame of the seek

        player.Position = TimeSpan.FromSeconds(10);
        Assert.Equal(TimeSpan.FromSeconds(3), player.Position);
        player.Position = TimeSpan.FromSeconds(-1);
        Assert.Equal(TimeSpan.Zero, player.Position);
        player.SeekBy(TimeSpan.FromSeconds(1.5));
        Assert.Equal(TimeSpan.FromSeconds(1.5), player.Position);
        Assert.Equal([TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(3), TimeSpan.Zero, TimeSpan.FromSeconds(1.5)], positions);
    }

    [Fact]
    public void PositionChanged_IsThrottledWhilePlaying()
    {
        HeadlessMediaPlayback media = ManualMedia();
        using MediaPlayer player = OpenPlayer(media, autoPlay: true);
        player.PositionChangedInterval = 100000;
        DoEvents();
        int count = 0;
        player.PositionChanged += (s, e) => count++;

        // Frames come every 0.1 s of media time, but PositionChanged waits for its interval.
        for (int i = 0; i < 5; i++)
        {
            Advance(media, 0.1);
        }

        Assert.Equal(0, count);
        player.RaisePositionChanged(force: true);
        Assert.Equal(1, count);
        player.Pause();
        Assert.Equal(1, count); // the position did not move since
    }

    [Fact]
    public void SpeedRatio_ChangesTheRate()
    {
        HeadlessMediaPlayback media = ManualMedia();
        using MediaPlayer player = OpenPlayer(media);
        player.SpeedRatio = 2;
        player.Play();
        Advance(media, 0.5);
        Assert.Equal(TimeSpan.FromSeconds(1), player.Position);
        player.SpeedRatio = 0.5;
        Advance(media, 1);
        Assert.Equal(TimeSpan.FromSeconds(1.5), player.Position);
        Assert.Throws<ArgumentOutOfRangeException>(() => player.SpeedRatio = 0);
        player.SpeedRatio = 100;
        Assert.Equal(16, player.SpeedRatio);
    }

    [Fact]
    public void End_RaisesMediaEnded_AndPlayRestarts()
    {
        HeadlessMediaPlayback media = ManualMedia();
        using MediaPlayer player = OpenPlayer(media, autoPlay: true);
        int ended = 0;
        player.MediaEnded += (s, e) => ended++;
        Advance(media, 3.2);
        Assert.Equal(1, ended);
        Assert.Equal(MediaPlayerState.Ended, player.State);
        Assert.Equal(TimeSpan.FromSeconds(3), player.Position);

        player.Play();
        Assert.Equal(MediaPlayerState.Playing, player.State);
        Assert.Equal(TimeSpan.Zero, player.Position);
        Advance(media, 0.5);
        Assert.Equal(TimeSpan.FromSeconds(0.5), player.Position);
    }

    [Fact]
    public void Loop_RestartsAtTheEnd()
    {
        HeadlessMediaPlayback media = ManualMedia();
        using MediaPlayer player = OpenPlayer(media, autoPlay: true);
        player.Loop = true;
        int ended = 0;
        player.MediaEnded += (s, e) => ended++;
        Advance(media, 3.1);
        Assert.Equal(1, ended);
        Assert.Equal(MediaPlayerState.Playing, player.State);
        Assert.True(player.Position < TimeSpan.FromSeconds(0.5));
        Advance(media, 1);
        Assert.Equal(TimeSpan.FromSeconds(1), player.Position);
        Advance(media, 2.1);
        Assert.Equal(2, ended);
    }

    [Fact]
    public void PauseStopToggle_ChangeTheState()
    {
        HeadlessMediaPlayback media = ManualMedia();
        using MediaPlayer player = OpenPlayer(media);
        List<MediaPlayerState> states = [];
        player.StateChanged += (s, e) => states.Add(player.State);
        player.TogglePlayPause();
        Advance(media, 1);
        player.TogglePlayPause();
        Assert.Equal(TimeSpan.FromSeconds(1), player.Position);
        player.Stop();
        Assert.Equal(TimeSpan.Zero, player.Position);
        player.Play();
        Assert.Equal([MediaPlayerState.Playing, MediaPlayerState.Paused, MediaPlayerState.Stopped, MediaPlayerState.Playing], states);
    }

    [Fact]
    public void Close_ForgetsTheMedia()
    {
        HeadlessMediaPlayback media = ManualMedia();
        using MediaPlayer player = OpenPlayer(media, autoPlay: true);
        player.Close();
        Assert.Equal(MediaPlayerState.Closed, player.State);
        Assert.Null(player.Source);
        Assert.False(player.HasVideo);
        Assert.Null(player.NaturalDuration);
        Assert.Equal(TimeSpan.Zero, player.Position);
        player.Play();
        Assert.Equal(MediaPlayerState.Closed, player.State);

        // Reopening works.
        player.Source = Video;
        WaitFor(() => player.IsOpen);
        Assert.Equal(MediaPlayerState.Playing, player.State);
    }

    [Theory]
    [InlineData("headless://fail?reason=notfound", typeof(FileNotFoundException))]
    [InlineData("headless://fail?reason=format", typeof(NotSupportedException))]
    [InlineData("headless://fail?reason=download", typeof(IOException))]
    [InlineData("headless://fail", typeof(InvalidOperationException))]
    public void Failure_RaisesMediaFailed(string source, Type exceptionType)
    {
        HeadlessMediaPlayback media = ManualMedia();
        using MediaPlayer player = new() { Backend = media, AutoPlay = true };
        MediaFailedEventArgs? failed = null;
        player.MediaFailed += (s, e) => failed = e;
        player.Open(source);
        WaitFor(() => failed is not null);
        Assert.IsType(exceptionType, failed!.ErrorException);
        Assert.Same(failed.ErrorException, player.LastError);
        Assert.Equal(MediaPlayerState.Failed, player.State);
        Assert.False(player.IsOpen);
        player.Play();
        Assert.Equal(MediaPlayerState.Failed, player.State);
    }

    [Fact]
    public void Files_OpenByPath_AudioByExtension_MissingFails()
    {
        HeadlessMediaPlayback media = ManualMedia();
        string directory = Path.Combine(Path.GetTempPath(), $"wfnt-media-{Environment.ProcessId}");
        Directory.CreateDirectory(directory);
        string wav = Path.Combine(directory, "tone.wav");
        File.WriteAllBytes(wav, [0]);
        try
        {
            using MediaPlayer audio = OpenPlayer(media, wav);
            Assert.True(audio.IsOpen);
            Assert.True(audio.HasAudio);
            Assert.False(audio.HasVideo);
            Assert.Equal(0, audio.NaturalVideoWidth);
            Assert.True(audio.SourceUri!.IsFile);

            using MediaPlayer missing = OpenPlayer(media, Path.Combine(directory, "missing.mp4"));
            Assert.Equal(MediaPlayerState.Failed, missing.State);
            FileNotFoundException error = Assert.IsType<FileNotFoundException>(missing.LastError);
            Assert.EndsWith("missing.mp4", error.FileName);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void RelativePaths_AreResolvedAgainstTheApplicationDirectory()
    {
        HeadlessMediaPlayback media = ManualMedia();
        using MediaPlayer player = new() { Backend = media };
        player.Open(Path.Combine("Media", "clip.mp4"));
        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "Media", "clip.mp4"), player.SourceUri!.LocalPath);
    }

    [Fact]
    public void Buffering_IsReportedBeforeOpened()
    {
        HeadlessMediaPlayback media = ManualMedia();
        using MediaPlayer player = new() { Backend = media };
        List<string> events = [];
        player.BufferingStarted += (s, e) => events.Add("started");
        player.BufferingEnded += (s, e) => events.Add("ended");
        player.MediaOpened += (s, e) => events.Add("opened");
        player.Open(Video + "&buffering=1");
        WaitFor(() => player.IsOpen);
        Assert.Equal(["started", "ended", "opened"], events);
        Assert.Equal(1, player.BufferingProgress);
        Assert.False(player.IsBuffering);
    }

    [Fact]
    public void ScriptCommands_AreRaisedAtTheirTimes()
    {
        HeadlessMediaPlayback media = ManualMedia();
        using MediaPlayer player = OpenPlayer(media, Video + "&markers=0.5:caption:Hello;1.5:url:next", autoPlay: true);
        List<(string, string)> commands = [];
        player.ScriptCommand += (s, e) => commands.Add((e.ParameterType, e.ParameterValue));
        Advance(media, 1);
        Assert.Equal([("caption", "Hello")], commands);
        Advance(media, 1);
        Assert.Equal([("caption", "Hello"), ("url", "next")], commands);
    }

    [Fact]
    public void VolumeMuteBalance_AreClampedAndRaiseSettingsChanged()
    {
        HeadlessMediaPlayback media = ManualMedia();
        using MediaPlayer player = OpenPlayer(media);
        int changes = 0;
        player.SettingsChanged += (s, e) => changes++;
        Assert.Equal(0.5, player.Volume);
        player.Volume = 2;
        Assert.Equal(1, player.Volume);
        player.Volume = -1;
        Assert.Equal(0, player.Volume);
        player.Volume = 0.8;
        player.IsMuted = true;
        Assert.Equal(0.8, player.Volume);
        player.Balance = -3;
        Assert.Equal(-1, player.Balance);
        player.Loop = true;
        Assert.Equal(6, changes);
    }

    [Fact]
    public void Selection_FollowsTheEnvironmentVariable()
    {
        string? saved = Environment.GetEnvironmentVariable("WINFORMS_NT_MEDIA");
        try
        {
            Environment.SetEnvironmentVariable("WINFORMS_NT_MEDIA", null);
            Assert.Same(Platform.MediaPlayback, PlatformMediaPlayback.Current);

            Environment.SetEnvironmentVariable("WINFORMS_NT_MEDIA", "None");
            Assert.Equal("None", PlatformMediaPlayback.Current.Name);
            using MediaPlayer player = new();
            MediaFailedEventArgs? failed = null;
            player.MediaFailed += (s, e) => failed = e;
            player.Open(Video);
            WaitFor(() => failed is not null);
            Assert.IsType<NotSupportedException>(failed!.ErrorException);

            Environment.SetEnvironmentVariable("WINFORMS_NT_MEDIA", "Headless");
            Assert.IsType<HeadlessMediaPlayback>(PlatformMediaPlayback.Current);

            HeadlessMediaPlayback chosen = new();
            PlatformMediaPlayback.Use(chosen);
            Assert.Same(chosen, PlatformMediaPlayback.Current);
        }
        finally
        {
            PlatformMediaPlayback.Use(null);
            Environment.SetEnvironmentVariable("WINFORMS_NT_MEDIA", saved);
        }

        Assert.Null(PlatformMediaPlayback.Create("unknown"));
        Assert.Equal("None", PlatformMediaPlayback.Create("none")!.Name);
    }

    [Fact]
    public void Dispose_ClosesThePlayer()
    {
        HeadlessMediaPlayback media = ManualMedia();
        MediaPlayer player = OpenPlayer(media, autoPlay: true);
        int frames = 0;
        player.FrameAvailable += (s, e) => frames++;
        player.Dispose();
        Advance(media, 1);
        Assert.Equal(0, frames);
    }

    [Fact]
    public void DesignMode_DoesNotOpen()
    {
        HeadlessMediaPlayback media = ManualMedia();
        using MediaPlayer player = new() { Backend = media, Site = new DesignSite() };
        player.Source = Video;
        Assert.Equal(Video, player.Source);
        Assert.Equal(MediaPlayerState.Closed, player.State);
        Assert.Null(player.BackendName);
    }

    private sealed class DesignSite : System.ComponentModel.ISite
    {
        public System.ComponentModel.IComponent Component => null!;

        public System.ComponentModel.IContainer? Container => null;

        public bool DesignMode => true;

        public string? Name { get; set; }

        public object? GetService(Type serviceType) => null;
    }
}
