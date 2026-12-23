// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;
using static System.Windows.Forms.Tests.Modern.MediaPlayerTests;

namespace System.Windows.Forms.Tests.Modern;

/// <summary>
///  A test that decodes real media with GStreamer: on Linux where GStreamer 1.x with its base, good and libav plugins is
///  installed (CI ubuntu-latest installs them). Skipped elsewhere, unless WINFORMS_NT_REQUIRE_GSTREAMER=1 makes a
///  missing GStreamer a failure (CI).
/// </summary>
public sealed class GStreamerFactAttribute : FactAttribute
{
    public GStreamerFactAttribute()
    {
        if (!OperatingSystem.IsLinux())
        {
            Skip = "GStreamer is the media backend of Linux.";
        }
        else if (Environment.GetEnvironmentVariable("WINFORMS_NT_REQUIRE_GSTREAMER") != "1" && Missing() is { } reason)
        {
            Skip = reason;
        }
    }

    // The elements the committed clips need (playbin and appsink: base; the demuxers, parsers and VP8/VP9: good; H.264: libav or openh264).
    private static readonly string[][] s_elements =
    [
        ["playbin"], ["appsink"], ["videoconvert"], ["audioconvert"], ["matroskademux"], ["qtdemux"], ["wavparse"], ["flacdec"],
        ["vp8dec", "avdec_vp8"], ["vp9dec", "avdec_vp9"], ["avdec_h264", "openh264dec"],
    ];

    private static string? s_missing;
    private static bool s_checked;

    /// <summary>Why the clips cannot be decoded here: GStreamer missing, or the plugins with the elements they need.</summary>
    private static unsafe string? Missing()
    {
        if (!s_checked)
        {
            s_checked = true;
            s_missing = System.Windows.Forms.Platform.Linux.GstApi.EnsureLoaded();
            if (s_missing is null)
            {
                List<string> missing = [.. s_elements.Where(alternatives => !alternatives.Any(Exists)).Select(alternatives => string.Join(" or ", alternatives))];
                if (missing.Count > 0)
                {
                    s_missing = "GStreamer lacks the elements the test clips need: " + string.Join(", ", missing)
                        + " (Debian/Ubuntu: gstreamer1.0-plugins-base gstreamer1.0-plugins-good gstreamer1.0-libav).";
                }
            }
        }

        return s_missing;

        // gst_element_factory_find: the factory (a plugin feature, not a floating element), so nothing is created.
        static bool Exists(string factory)
        {
            nint library = System.Runtime.InteropServices.NativeLibrary.Load("libgstreamer-1.0.so.0");
            var find = (delegate* unmanaged<byte*, nint>)System.Runtime.InteropServices.NativeLibrary.GetExport(library, "gst_element_factory_find");
            byte[] name = System.Text.Encoding.UTF8.GetBytes(factory + "\0");
            fixed (byte* n = name)
            {
                nint found = find(n);
                if (found == 0)
                {
                    return false;
                }

                System.Windows.Forms.Platform.Linux.GstApi.gst_object_unref(found);
                return true;
            }
        }
    }
}

/// <summary>A <see cref="GStreamerFactAttribute"/> with data.</summary>
public sealed class GStreamerTheoryAttribute : TheoryAttribute
{
    public GStreamerTheoryAttribute() => Skip = new GStreamerFactAttribute().Skip;
}

/// <summary>A test that decodes real media with AVFoundation (macOS; CI macos-latest).</summary>
public sealed class MacFactAttribute : FactAttribute
{
    public MacFactAttribute()
    {
        if (!OperatingSystem.IsMacOS())
        {
            Skip = "AVFoundation is the media backend of macOS.";
        }
    }
}

/// <summary>
///  The native media backends on the committed clips (samples/Media: generated SMPTE color bars and a 440 Hz tone, see
///  docs/MEDIA.md): GStreamer on Linux, AVFoundation on macOS (Media Foundation: tests/System.Windows.Forms.Win32.Tests).
///  The frames must show the bars: white, yellow, cyan, green, magenta, red, blue across the top.
/// </summary>
public class MediaBackendTests : HeadlessTest
{
    internal static string Clip(string name) => Path.Combine(AppContext.BaseDirectory, "Media", name);

    private static bool Near(Color color, int r, int g, int b, int tolerance = 30)
        => Math.Abs(color.R - r) <= tolerance && Math.Abs(color.G - g) <= tolerance && Math.Abs(color.B - b) <= tolerance;

    /// <summary>Checks the SMPTE bars in a 160 x 120 frame (or a picture of it at <paramref name="origin"/>).</summary>
    internal static void AssertBars(Bitmap picture, Point origin = default)
    {
        Color white = picture.GetPixel(origin.X + 11, origin.Y + 30);
        Color yellow = picture.GetPixel(origin.X + 34, origin.Y + 30);
        Color green = picture.GetPixel(origin.X + 80, origin.Y + 30);
        Color blue = picture.GetPixel(origin.X + 148, origin.Y + 30);
        Assert.True(Near(white, 255, 255, 255), "white bar: " + white);
        Assert.True(Near(yellow, 255, 255, 0), "yellow bar: " + yellow);
        Assert.True(Near(green, 0, 255, 0), "green bar: " + green);
        Assert.True(Near(blue, 0, 0, 255), "blue bar: " + blue);
    }

    /// <summary>Opens, checks, plays to the end, seeks, and draws a clip in a view through <paramref name="backend"/>.</summary>
    internal static void DecodeBars(IPlatformMediaPlayback backend, string clip, string snapshotName, int timeoutMs = 15000)
    {
        using MediaPlayer player = new() { Backend = backend };
        player.Open(Clip(clip));
        WaitFor(() => player.State != MediaPlayerState.Opening, timeoutMs);
        Assert.True(player.LastError is null, player.LastError?.GetType().Name + ": " + player.LastError?.Message);
        Assert.Equal(MediaPlayerState.Paused, player.State);
        Assert.Equal(160, player.NaturalVideoWidth);
        Assert.Equal(120, player.NaturalVideoHeight);
        Assert.True(player.HasVideo);
        Assert.True(player.HasAudio);
        Assert.InRange(player.Duration.TotalSeconds, 1.85, 2.15);

        // The prerolled first frame.
        WaitFor(() => player.CurrentFrameSequence >= 0, timeoutMs);
        using (Bitmap frame = player.GetCurrentFrame()!)
        {
            Assert.Equal(new Size(160, 120), frame.Size);
            AssertBars(frame);
        }

        // In a view: the bars on screen.
        MediaPlayerView view = new() { Player = player, Bounds = new Rectangle(0, 0, 200, 160), Stretch = MediaStretch.None, ShowControls = false, NTTouchInput = false };
        using Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new Point(0, 0), ClientSize = new Size(200, 160) };
        form.Controls.Add(view);
        form.Show();

        // Playback to the end.
        bool ended = false;
        player.MediaEnded += (s, e) => ended = true;
        player.Play();
        WaitFor(() => player.Position > TimeSpan.FromSeconds(0.3), timeoutMs);
        Bitmap shot = Snapshot(form, snapshotName);
        AssertBars(shot, new Point(20, 20));
        WaitFor(() => ended, timeoutMs);
        Assert.Equal(MediaPlayerState.Ended, player.State);

        // Seeking back.
        player.Position = TimeSpan.FromSeconds(1);
        WaitFor(() => Math.Abs(player.Position.TotalSeconds - 1) < 0.15, timeoutMs);
        form.Close();
    }

    [GStreamerFact]
    public void GStreamer_WebM_DecodesTheColorBars()
    {
        IPlatformMediaPlayback backend = new System.Windows.Forms.Platform.Linux.GStreamerMediaPlayback();
        Assert.Equal("GStreamer", backend.Name);
        DecodeBars(backend, "bars.webm", "media-gstreamer-webm-bars");
    }

    [GStreamerFact]
    public void GStreamer_AudioOnly_AndMissingFile()
    {
        IPlatformMediaPlayback backend = new System.Windows.Forms.Platform.Linux.GStreamerMediaPlayback();
        using MediaPlayer player = new() { Backend = backend };
        player.Open(Clip("tone.wav"));
        WaitFor(() => player.State != MediaPlayerState.Opening, 15000);
        Assert.True(player.LastError is null, player.LastError?.Message);
        Assert.False(player.HasVideo);
        Assert.True(player.HasAudio);
        Assert.InRange(player.Duration.TotalSeconds, 0.95, 1.05);
        Assert.Null(player.GetCurrentFrame());

        player.Open(Clip("missing.webm"));
        WaitFor(() => player.State != MediaPlayerState.Opening, 15000);
        Assert.IsType<FileNotFoundException>(player.LastError);
    }

    [GStreamerFact]
    public void GStreamer_EmbeddedSubtitles_AreCaptionTracks()
    {
        // bars-subtitles.mkv: bars.webm with two SubRip streams (English with a title, German), docs/MEDIA.md.
        IPlatformMediaPlayback backend = new System.Windows.Forms.Platform.Linux.GStreamerMediaPlayback();
        MediaPlayerView view = new() { Bounds = new Rectangle(0, 0, 320, 240), ShowControls = false, NTTouchInput = false };
        view.Player.Backend = backend;
        using Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new Point(0, 0), ClientSize = new Size(320, 240) };
        form.Controls.Add(view);
        form.Show();
        MediaPlayer player = view.Player;
        player.Open(Clip("bars-subtitles.mkv"));
        WaitFor(() => player.State != MediaPlayerState.Opening, 15000);
        Assert.True(player.LastError is null, player.LastError?.Message);
        WaitFor(() => player.Captions.Count == 2, 5000);
        MediaCaptionTrack english = player.Captions[0], german = player.Captions[1];
        Assert.True(english.IsEmbedded);
        Assert.Equal("English", english.Label);
        Assert.True(MediaPlayer.LanguageMatches(english.Language, "en"), english.Language);
        Assert.True(MediaPlayer.LanguageMatches(german.Language, "de"), german.Language);
        Assert.Null(player.SelectedCaptionTrack);

        german.IsSelected = true;
        List<string> commands = [];
        player.ScriptCommand += (s, e) => commands.Add(e.ParameterType + ":" + e.ParameterValue);
        player.Play();
        WaitFor(() => player.CurrentCaptions.Count == 1 && player.CurrentCaptions[0].Text == "Erster Untertitel", 15000);
        Bitmap shot = Snapshot(form, "media-gstreamer-subtitles");
        Assert.Equal("Erster Untertitel", Assert.Single(view.NTCaptionLines).Text);
        WaitFor(() => player.CurrentCaptions.Count == 1 && player.CurrentCaptions[0].Text == "Zweiter Untertitel", 15000);
        Assert.Contains("caption:Erster Untertitel", commands);

        // Switching to English while playing: its cues arrive from the stream.
        player.Pause();
        english.IsSelected = true;
        player.Position = TimeSpan.FromSeconds(0.1);
        player.Play();
        WaitFor(() => player.CurrentCaptions.Count == 1 && player.CurrentCaptions[0].Text == "First caption", 15000);
        Assert.True(player.CurrentCaptions[0].Runs[1].Italic);
        form.Close();
    }

    /// <summary>
    ///  Selecting a caption track of a playing clip, then seeking and changing the speed at once: GStreamer 1.28 froze
    ///  the UI thread in the seek that follows the selection.
    /// </summary>
    [GStreamerTheory]
    [InlineData("bars-subtitles.mkv")]
    [InlineData("tone-subtitles.mka")]
    public void GStreamer_EmbeddedSubtitles_SelectedWhilePlaying(string clip)
    {
        using MediaPlayer player = new() { Backend = new System.Windows.Forms.Platform.Linux.GStreamerMediaPlayback() };
        player.Open(Clip(clip));
        WaitFor(() => player.State != MediaPlayerState.Opening, 15000);
        Assert.True(player.LastError is null, player.LastError?.Message);
        WaitFor(() => player.Captions.Count == 2, 5000);
        player.Play();
        WaitFor(() => player.Position > TimeSpan.FromSeconds(0.3), 15000);

        player.Captions[1].IsSelected = true;
        WaitFor(() => player.CurrentCaptions.Count == 1 && player.CurrentCaptions[0].Text == "Zweiter Untertitel", 15000);

        player.Captions[0].IsSelected = true;
        player.Position = TimeSpan.FromSeconds(0.1);
        player.SpeedRatio = 0.5;
        WaitFor(() => player.CurrentCaptions.Count == 1 && player.CurrentCaptions[0].Text == "First caption", 15000);
        Assert.Equal(MediaPlayerState.Playing, player.State);
    }

    [GStreamerFact]
    public void GStreamer_Metadata_FromTheTags()
    {
        // tone-tagged.flac: tone.wav as FLAC with Vorbis comments (title, artist, album) and a 16 x 16 red cover picture.
        IPlatformMediaPlayback backend = new System.Windows.Forms.Platform.Linux.GStreamerMediaPlayback();
        using MediaPlayer player = new() { Backend = backend };
        player.Open(Clip("tone-tagged.flac"));
        WaitFor(() => player.State != MediaPlayerState.Opening, 15000);
        Assert.True(player.LastError is null, player.LastError?.Message);
        WaitFor(() => player.Metadata.Artist is not null && player.Metadata.Artwork is not null, 5000);
        Assert.Equal("Tone", player.Metadata.Title);
        Assert.Equal("WinForms-NT", player.Metadata.Artist);
        Assert.Equal("Test clips", player.Metadata.Album);
        Bitmap cover = Assert.IsAssignableFrom<Bitmap>(player.Metadata.Artwork);
        Assert.Equal(new Size(16, 16), cover.Size);
        Assert.True(Near(cover.GetPixel(8, 8), 255, 0, 0), cover.GetPixel(8, 8).ToString());

        // A stream title (bars.webm: "Video", "Audio") is not the media's title: the file name is.
        player.Open(Clip("bars.webm"));
        WaitFor(() => player.State != MediaPlayerState.Opening, 15000);
        Assert.Equal("bars", player.Metadata.Title);
    }

    [GStreamerFact]
    public void GStreamer_AudioTracks_AreSelected()
    {
        // bars-subtitles.mkv has two audio streams: the 440 Hz tone (English, "Tone") and an 880 Hz one (French, "Higher tone").
        IPlatformMediaPlayback backend = new System.Windows.Forms.Platform.Linux.GStreamerMediaPlayback();
        using MediaPlayer player = new() { Backend = backend };
        player.Open(Clip("bars-subtitles.mkv"));
        WaitFor(() => player.State != MediaPlayerState.Opening, 15000);
        Assert.True(player.LastError is null, player.LastError?.Message);
        WaitFor(() => player.AudioTracks.Count == 2, 5000);
        MediaTrack tone = player.AudioTracks[0], higher = player.AudioTracks[1];
        Assert.Equal("Tone", tone.Label);
        Assert.Equal("Higher tone", higher.DisplayName);
        Assert.True(MediaPlayer.LanguageMatches(higher.Language, "fr"), higher.Language);
        Assert.True(tone.IsSelected);
        Assert.Single(player.VideoTracks);

        higher.IsSelected = true;
        WaitFor(() => higher.IsSelected && !tone.IsSelected, 5000);
        Assert.Same(higher, player.SelectedAudioTrack);
        player.Play();
        WaitFor(() => player.Position > TimeSpan.FromSeconds(0.5), 15000);

        // The backend reports the switch (current-audio).
        IPlatformMediaPlayer? platform = typeof(MediaPlayer).GetField("_player", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(player) as IPlatformMediaPlayer;
        Assert.Contains(platform!.Tracks, t => t.Kind == PlatformMediaTrackKind.Audio && t.Id == "1" && t.IsSelected);
    }

    [Fact]
    public void Selection_FindsGStreamerByName()
    {
        // Through the backend assemblies deployed with the tests (X11 and SDL3 carry the GStreamer backend).
        IPlatformMediaPlayback? gstreamer = PlatformMediaPlayback.Create("GStreamer");
        Assert.NotNull(gstreamer);
        Assert.Equal("GStreamer", gstreamer!.Name);
        IPlatformMediaPlayback? avfoundation = PlatformMediaPlayback.Create("AVFoundation");
        Assert.NotNull(avfoundation);
        Assert.Equal("AVFoundation", avfoundation!.Name);
    }

    // AVPlayerItem publishes its status through the main dispatch queue, which only an application's main run loop
    // drains (AppKit's in an app); the test host's main thread never runs one, so the item stays "unknown". The macOS
    // workflow checks AVFoundation decoding in the Gallery instead (Gallery --media-smoke on the AppKit backend).
    [MacFact(Skip = "Needs the main run loop of an application: checked by Gallery --media-smoke in mac.yml")]
    public void AVFoundation_Mp4_DecodesTheColorBars()
    {
        IPlatformMediaPlayback backend = PlatformMediaPlayback.Create("AVFoundation")!;
        DecodeBars(backend, "bars.mp4", "media-avfoundation-mp4-bars");
    }
}
