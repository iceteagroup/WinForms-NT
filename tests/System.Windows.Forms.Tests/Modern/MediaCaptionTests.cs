// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Windows.Forms.Platform.Headless;
using static System.Windows.Forms.Tests.Modern.MediaPlayerTests;

namespace System.Windows.Forms.Tests.Modern;

/// <summary>
///  Captions (docs/MEDIA.md, Captions): the WebVTT and SRT parsers with their edge cases, caption tracks of
///  <see cref="MediaPlayer"/> (sidecar files, files next to the media, embedded text from the backend, selection,
///  cue timing, script commands) and their rendering in <see cref="MediaPlayerView"/>.
/// </summary>
public class MediaCaptionTests : HeadlessTest
{
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    // -------------------------------------------------------------------------------------------------------------
    // WebVTT
    // -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void WebVtt_ParsesCuesSettingsAndMarkup()
    {
        const string Vtt = "﻿WEBVTT - a title\r\nKind: captions\r\n\r\n"
            + "NOTE a comment\r\nover two lines\r\n\r\n"
            + "STYLE\r\n::cue { color: yellow }\r\n\r\n"
            + "intro\r\n00:00:01.000 --> 00:00:02.500 line:10% position:20% size:50% align:start\r\n<b>Bold</b> and <i>italic &amp; <u>under</u></i>\r\nsecond line\r\n\r\n"
            + "01:02.5 --> 01:04 line:-1 align:right vertical:rl region:r1\r\n<v Roger>Hi &lt;there&gt;&nbsp;!</v>\r\n\r\n"
            + "00:00:03.000 --> 00:00:04.000 line:0,end\nNo blank line at the end";
        IReadOnlyList<MediaCaptionCue> cues = MediaCaptionParser.Parse(Vtt);
        Assert.Equal(3, cues.Count);

        MediaCaptionCue first = cues[0];
        Assert.Equal("intro", first.Id);
        Assert.Equal(S(1), first.Start);
        Assert.Equal(S(2.5), first.End);
        Assert.Equal("Bold and italic & under\nsecond line", first.Text);
        Assert.Equal(10, first.Line);
        Assert.True(first.LineIsPercent);
        Assert.Equal(20, first.Position);
        Assert.Equal(50, first.Size);
        Assert.Equal(MediaCaptionAlignment.Start, first.Alignment);
        Assert.Equal(
            [new("Bold", true, false, false), new(" and ", false, false, false), new("italic & ", false, true, false), new("under", false, true, true), new("\n", false, false, false), new("second line", false, false, false)],
            first.Runs);

        MediaCaptionCue third = cues[1];
        Assert.Equal(S(3), third.Start);
        Assert.Equal(0, third.Line);
        Assert.False(third.LineIsPercent);
        Assert.Equal(MediaCaptionLineAlignment.End, third.LineAlignment);
        Assert.Equal("No blank line at the end", third.Text);

        MediaCaptionCue second = cues[2];
        Assert.Equal(S(62.5), second.Start);
        Assert.Equal(S(64), second.End);
        Assert.Equal(-1, second.Line);
        Assert.Equal(MediaCaptionAlignment.Right, second.Alignment);
        Assert.Equal(MediaCaptionWritingDirection.VerticalRightToLeft, second.WritingDirection);
        Assert.Equal("r1", second.Region);
        Assert.Equal("Hi <there> !", second.Text);
    }

    [Theory]
    [InlineData("00:00:01.000", 1.0)]
    [InlineData("00:01.5", 1.5)]
    [InlineData("01:02:03.004", 3723.004)]
    [InlineData("00:00:01,250", 1.25)]
    [InlineData("100:00:00.000", 360000)]
    [InlineData("00:00:07", 7)]
    public void Timestamps_Parse(string text, double seconds)
    {
        Assert.True(MediaCaptionParser.TryParseTimestamp(text, out TimeSpan time));
        Assert.Equal(seconds, time.TotalSeconds, 3);
    }

    [Theory]
    [InlineData("")]
    [InlineData("1.5")]
    [InlineData("00:60:00.000")]
    [InlineData("00:00:61.000")]
    [InlineData("aa:bb.ccc")]
    public void Timestamps_RejectInvalidText(string text) => Assert.False(MediaCaptionParser.TryParseTimestamp(text, out _));

    [Fact]
    public void WebVtt_EdgeCases()
    {
        // Lone CR line ends, a cue ending before it starts (dropped), an id line not followed by timing (skipped),
        // an unknown tag and a lone "<", numeric entities, an empty payload, unordered cues (sorted).
        const string Vtt = "WEBVTT\r\r"
            + "00:00:05.000 --> 00:00:04.000\rbackwards\r\r"
            + "orphan id\rnot a timing line\r\r"
            + "00:00:03.000 --> 00:00:04.000\r<c.yellow>a &lt; b</c> &#65;&#x42; <00:00:03.500>timed <ruby>漢<rt>kan</rt></ruby>\r\r"
            + "00:00:01.000 --> 00:00:02.000\r\r";
        IReadOnlyList<MediaCaptionCue> cues = MediaCaptionParser.Parse(Vtt);
        Assert.Equal(2, cues.Count);
        Assert.Equal(S(1), cues[0].Start);
        Assert.Equal(string.Empty, cues[0].Text);
        Assert.Equal("a < b AB timed 漢", cues[1].Text);
    }

    [Fact]
    public void Auto_DetectsTheFormat()
    {
        Assert.Single(MediaCaptionParser.Parse("WEBVTT\n\n00:01.000 --> 00:02.000\nx"));
        Assert.Single(MediaCaptionParser.Parse("1\n00:00:01,000 --> 00:00:02,000\nx"));
        Assert.Empty(MediaCaptionParser.Parse(string.Empty));
        Assert.Empty(MediaCaptionParser.Parse("WEBVTT\n"));
    }

    // -------------------------------------------------------------------------------------------------------------
    // SubRip
    // -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void SubRip_ParsesCuesAndTags()
    {
        const string Srt = "1\r\n00:00:01,000 --> 00:00:02,000\r\n<i>Hello</i> <font color=\"#ff0000\">world</font>\r\n\r\n"
            + "\r\n\r\n2\r\n00:00:02,500 --> 00:00:04,000 X1:10 X2:20 Y1:30 Y2:40\r\n{\\an8}On top\r\nTwo lines\r\n\r\n"
            + "00:00:05.000 --> 00:00:06.000\r\nNo number, dots\r\n"
            + "4\r\n00:00:07,000 --> 00:00:08,000\r\nNo blank line before\r\n"
            + "5\r\n00:00:09,000 --> 00:00:10,000\r\n{\\an1}{\\pos(10,10)}bottom left";
        IReadOnlyList<MediaCaptionCue> cues = MediaCaptionParser.Parse(Srt);
        Assert.Equal(5, cues.Count);
        Assert.Equal("1", cues[0].Id);
        Assert.Equal("Hello world", cues[0].Text);
        Assert.True(cues[0].Runs[0].Italic);
        Assert.Null(cues[0].Line);

        Assert.Equal("On top\nTwo lines", cues[1].Text);
        Assert.Equal(0, cues[1].Line);
        Assert.True(cues[1].LineIsPercent);
        Assert.Equal(MediaCaptionAlignment.Center, cues[1].Alignment);

        Assert.Null(cues[2].Id);
        Assert.Equal(S(5), cues[2].Start);
        Assert.Equal("No number, dots", cues[2].Text);
        Assert.Equal("No blank line before", cues[3].Text);
        Assert.Equal("bottom left", cues[4].Text);
        Assert.Null(cues[4].Line);
        Assert.Equal(MediaCaptionAlignment.Left, cues[4].Alignment);
    }

    [Fact]
    public void Bytes_DetectTheEncoding()
    {
        const string Srt = "1\n00:00:01,000 --> 00:00:02,000\nÇa déjà vu\n";
        Assert.Equal("Ça déjà vu", MediaCaptionParser.Parse(Encoding.UTF8.GetBytes(Srt))[0].Text);
        Assert.Equal("Ça déjà vu", MediaCaptionParser.Parse(Encoding.Latin1.GetBytes(Srt))[0].Text);
        Assert.Equal("Ça déjà vu", MediaCaptionParser.Parse([.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(Srt)])[0].Text);
        Assert.Equal("Ça déjà vu", MediaCaptionParser.Parse([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(Srt)])[0].Text);
    }

    // -------------------------------------------------------------------------------------------------------------
    // MediaPlayer
    // -------------------------------------------------------------------------------------------------------------

    private static string TempDirectory()
    {
        string directory = Path.Combine(Path.GetTempPath(), "wfnt-captions-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private const string TwoCues = "WEBVTT\n\n00:00:00.500 --> 00:00:01.500\nHello\n\n00:00:01.200 --> 00:00:02.000\nWorld\n";

    [Fact]
    public void Sidecar_ShowsCuesAtTheirTimes()
    {
        string directory = TempDirectory();
        try
        {
            string file = Path.Combine(directory, "captions.vtt");
            File.WriteAllText(file, TwoCues);
            HeadlessMediaPlayback media = ManualMedia();
            using MediaPlayer player = new() { Backend = media };
            player.Open(Video);
            WaitFor(() => player.IsOpen);
            List<string> events = [];
            player.TracksChanged += (s, e) => events.Add("tracks");
            player.CaptionsChanged += (s, e) => events.Add("captions:" + string.Join("|", player.CurrentCaptions.Select(c => c.Text)));
            player.ScriptCommand += (s, e) => events.Add($"script:{e.ParameterType}:{e.ParameterValue}");

            MediaCaptionTrack track = player.AddCaptions(file, "en", "English");
            Assert.Equal(["tracks"], events);
            Assert.Same(track, Assert.Single(player.Captions));
            Assert.Same(player.Captions, player.CaptionTracks);
            Assert.Equal("English", track.DisplayName);
            Assert.Equal(new Uri(file), track.Source);
            Assert.False(track.IsEmbedded);
            Assert.False(track.IsSelected);
            Assert.Equal(2, track.Cues.Count);
            Assert.Null(player.SelectedCaptionTrack);

            events.Clear();
            track.IsSelected = true;
            Assert.Same(track, player.SelectedCaptionTrack);
            Assert.Empty(player.CurrentCaptions);

            player.Play();
            Advance(media, 0.6);
            WaitFor(() => player.CurrentCaptions.Count == 1);
            Assert.Equal("Hello", player.CurrentCaptions[0].Text);
            Advance(media, 0.7);
            WaitFor(() => player.CurrentCaptions.Count == 2);
            Advance(media, 0.4);
            WaitFor(() => player.CurrentCaptions.Count == 1);
            Assert.Equal("World", player.CurrentCaptions[0].Text);
            Advance(media, 0.5);
            WaitFor(() => player.CurrentCaptions.Count == 0);

            Assert.Contains("script:caption:Hello", events);
            Assert.Contains("script:caption:World", events);
            Assert.Contains("captions:Hello|World", events);

            // A seek updates the captions at once (paused: no script command).
            player.Pause();
            events.Clear();
            player.Position = S(1);
            Assert.Equal("Hello", Assert.Single(player.CurrentCaptions).Text);
            Assert.DoesNotContain(events, e => e.StartsWith("script", StringComparison.Ordinal));

            // Hiding the captions.
            player.SelectedCaptionTrack = null;
            Assert.Empty(player.CurrentCaptions);
            Assert.False(track.IsSelected);

            // Another media removes the tracks.
            player.Open(Video);
            Assert.Empty(player.Captions);
            Assert.Null(track.Owner);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void AddCaptions_FromStreamsCuesAndErrors()
    {
        HeadlessMediaPlayback media = ManualMedia();
        using MediaPlayer player = new() { Backend = media };
        player.Open(Video);
        WaitFor(() => player.IsOpen);

        using MemoryStream stream = new(Encoding.UTF8.GetBytes("1\n00:00:00,000 --> 00:00:01,000\nFrom a stream\n"));
        MediaCaptionTrack fromStream = player.AddCaptions(stream, MediaCaptionFormat.Auto, "fr");
        Assert.Equal("From a stream", fromStream.Cues[0].Text);
        Assert.Equal("fr", fromStream.Language);

        MediaCaptionTrack fromCues = player.AddCaptions([new MediaCaptionCue(S(0), S(1), "<b>Made</b> by code")], label: "Code", kind: MediaCaptionKind.Captions);
        Assert.Equal(MediaCaptionKind.Captions, fromCues.CaptionKind);
        Assert.Equal(2, player.Captions.Count);
        Assert.NotEqual(fromStream.Id, fromCues.Id);

        fromCues.IsSelected = true;
        Assert.Equal("Made by code", Assert.Single(player.CurrentCaptions).Text);
        Assert.True(player.RemoveCaptions(fromCues));
        Assert.Empty(player.CurrentCaptions);
        Assert.Null(player.SelectedCaptionTrack);
        Assert.False(player.RemoveCaptions(fromCues));

        Assert.Throws<FileNotFoundException>(() => player.AddCaptions(Path.Combine(Path.GetTempPath(), "missing-" + Guid.NewGuid() + ".vtt")));
        Assert.Throws<NotSupportedException>(() => player.AddCaptions(new Uri("ftp://example.com/x.vtt")));
    }

    [Fact]
    public void SiblingFiles_AreLoadedWithTheirLanguages()
    {
        string directory = TempDirectory();
        try
        {
            string movie = Path.Combine(directory, "movie.mp4");
            File.WriteAllBytes(movie, [0]);
            File.WriteAllText(Path.Combine(directory, "movie.vtt"), TwoCues);
            File.WriteAllText(Path.Combine(directory, "movie.de.srt"), "1\n00:00:00,500 --> 00:00:01,500\nHallo\n");
            File.WriteAllText(Path.Combine(directory, "movie.pt-BR.sdh.vtt"), "WEBVTT\n\n00:00.500 --> 00:01.500\n[música] Olá\n");
            File.WriteAllText(Path.Combine(directory, "movie.txt"), "not captions");
            File.WriteAllText(Path.Combine(directory, "other.vtt"), TwoCues);

            HeadlessMediaPlayback media = ManualMedia();
            using MediaPlayer player = new() { Backend = media };
            player.Open(movie);
            WaitFor(() => player.IsOpen);
            Assert.Equal(3, player.Captions.Count);
            Assert.Equal("de", player.Captions[0].Language);
            Assert.Equal("pt-BR", player.Captions[1].Language);
            Assert.Equal(MediaCaptionKind.Captions, player.Captions[1].CaptionKind);
            Assert.Null(player.Captions[2].Language);
            Assert.Equal("Track 3", player.Captions[2].DisplayName);
            Assert.All(player.Captions, t => Assert.False(t.IsSelected));

            // Off with AutoLoadCaptions = false.
            player.AutoLoadCaptions = false;
            player.Open(movie);
            Assert.Empty(player.Captions);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ToggleCaptions_PrefersTheUILanguage_AndKeepsTheChoiceForTheNextMedia()
    {
        CultureInfo saved = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de-DE");
            HeadlessMediaPlayback media = ManualMedia();
            using MediaPlayer player = new() { Backend = media };
            player.Open(Video);
            WaitFor(() => player.IsOpen);
            Assert.False(player.ToggleCaptions());

            MediaCaptionCue[] cues = [new(S(0), S(3), "x")];
            MediaCaptionTrack en = player.AddCaptions(cues, "en");
            MediaCaptionTrack de = player.AddCaptions(cues, "deu");
            Assert.True(player.ToggleCaptions());
            Assert.Same(de, player.SelectedCaptionTrack);
            Assert.False(player.ToggleCaptions());
            Assert.Null(player.SelectedCaptionTrack);

            en.IsSelected = true;
            Assert.False(de.IsSelected);
            Assert.False(player.ToggleCaptions());
            Assert.True(player.ToggleCaptions());
            Assert.Same(en, player.SelectedCaptionTrack);

            // The next media: a track in the language chosen shows by itself.
            player.Open(Video);
            WaitFor(() => player.IsOpen);
            MediaCaptionTrack fr = player.AddCaptions(cues, "fr");
            Assert.False(fr.IsSelected);
            MediaCaptionTrack en2 = player.AddCaptions(cues, "en-GB");
            Assert.True(en2.IsSelected);
        }
        finally
        {
            CultureInfo.CurrentUICulture = saved;
        }
    }

    [Fact]
    public void Embedded_TextTracksComeFromTheBackend()
    {
        const string Source = "headless://video?duration=3&text=en:English,de&cues=0@0.5@1.5@Hello <b>there</b>;1@0.5@1.5@Hallo;1@2@2.5@Tschüss";
        HeadlessMediaPlayback media = ManualMedia();
        using MediaPlayer player = new() { Backend = media };
        int tracksChanged = 0;
        player.TracksChanged += (s, e) => tracksChanged++;
        player.Open(Source);
        WaitFor(() => player.IsOpen);
        HeadlessMediaPlaybackPlayer backend = Assert.Single(media.Players);

        Assert.Equal(2, player.Captions.Count);
        MediaCaptionTrack en = player.Captions[0], de = player.Captions[1];
        Assert.True(en.IsEmbedded);
        Assert.Equal("English", en.DisplayName);
        Assert.Equal("de", de.Language);
        Assert.True(tracksChanged > 0);

        // The backend selects its first text stream; WinForms-NT shows no captions until asked.
        Assert.Null(player.SelectedCaptionTrack);
        Assert.Equal(-1, backend.SelectedTextTrack);

        de.IsSelected = true;
        Assert.Equal(1, backend.SelectedTextTrack);
        player.Play();
        Advance(media, 0.6);
        WaitFor(() => player.CurrentCaptions.Count == 1);
        Assert.Equal("Hallo", player.CurrentCaptions[0].Text);
        Advance(media, 1.6);
        WaitFor(() => player.CurrentCaptions.Count == 1 && player.CurrentCaptions[0].Text == "Tschüss");
        Assert.Equal(2, de.Cues.Count);

        // Switching to an embedded track shows its cue at the current position after a seek.
        en.IsSelected = true;
        Assert.Equal(0, backend.SelectedTextTrack);
        player.Position = S(1);
        WaitFor(() => player.CurrentCaptions.Count == 1);
        Assert.Equal("Hello there", player.CurrentCaptions[0].Text);
        Assert.True(player.CurrentCaptions[0].Runs[1].Bold);

        // A sidecar track unselects the embedded text in the backend.
        MediaCaptionTrack sidecar = player.AddCaptions([new MediaCaptionCue(S(0), S(3), "side")]);
        sidecar.IsSelected = true;
        Assert.Equal(-1, backend.SelectedTextTrack);
        Assert.Equal("side", Assert.Single(player.CurrentCaptions).Text);
    }

    [Fact]
    public void AudioAndVideoTracks_AreSelected()
    {
        const string Source = "headless://video?duration=3&audiotracks=en:Main,fr:Commentary&videotracks=:Front,:Side";
        HeadlessMediaPlayback media = ManualMedia();
        using MediaPlayer player = new() { Backend = media };
        int changes = 0;
        player.TracksChanged += (s, e) => changes++;
        player.Open(Source);
        WaitFor(() => player.IsOpen);
        HeadlessMediaPlaybackPlayer backend = Assert.Single(media.Players);

        Assert.Equal(2, player.AudioTracks.Count);
        Assert.Equal(2, player.VideoTracks.Count);
        MediaTrack main = player.AudioTracks[0], commentary = player.AudioTracks[1];
        Assert.Equal(MediaTrackKind.Audio, main.Kind);
        Assert.Equal("en", main.Language);
        Assert.Equal("Main", main.DisplayName);
        Assert.Equal("Commentary", commentary.Label);
        Assert.True(main.IsSelected);
        Assert.Same(main, player.SelectedAudioTrack);
        Assert.Equal("Front", player.VideoTracks.Selected!.Label);

        changes = 0;
        commentary.IsSelected = true;
        Assert.True(commentary.IsSelected);
        Assert.False(main.IsSelected);
        Assert.Equal(1, backend.SelectedAudioTrack);
        Assert.True(changes > 0);

        // One audio track always plays: unselecting is ignored.
        commentary.IsSelected = false;
        Assert.True(commentary.IsSelected);
        player.SelectedAudioTrack = main;
        Assert.Equal(0, backend.SelectedAudioTrack);

        player.VideoTracks[1].IsSelected = true;
        Assert.Equal(1, backend.SelectedVideoTrack);
        Assert.Same(player.VideoTracks[1], player.VideoTracks.Selected);

        // The tracks go with the media.
        player.Close();
        Assert.Empty(player.AudioTracks);
        Assert.Null(main.Owner);
    }

    [Fact]
    public void CaptionsMenu_ListsTheAudioTracks()
    {
        (Form form, MediaPlayerView view, _) = ShowView(new Size(480, 270));
        using (form)
        {
            view.Source = "headless://video?duration=10&width=320&height=240&audiotracks=en:Main,fr:Commentary";
            WaitFor(() => view.Player.IsOpen);
            DoEvents();
            MediaTransportBar bar = view.NTTransportBar;
            Assert.True(bar.CaptionsButton.Visible);
            Assert.Equal(AccessibleRole.ButtonMenu, bar.CaptionsButton.AccessibilityObject.Role);
            bar.CaptionsButton.AccessibilityObject.DoDefaultAction();
            ContextMenuStrip menu = Assert.IsType<ContextMenuStrip>(bar.CaptionsMenu);
            Assert.Equal(["Audio", "Main", "Commentary"], menu.Items.Cast<ToolStripItem>().Select(i => i.Text));
            menu.Items[2].PerformClick();
            DoEvents();
            Assert.True(view.Player.AudioTracks[1].IsSelected);
        }
    }

    [Fact]
    public void TimedText_WithoutEndShowsUntilTheNext()
    {
        MediaCaptionTrack track = new(null, "t", null, null, MediaCaptionKind.Subtitles, null, null, embedded: true);
        track.AddTimedText(S(1), null, "one");
        Assert.Equal("one", Assert.Single(track.GetCuesAt(S(5))).Text);
        track.AddTimedText(S(6), null, "two");
        Assert.Equal(S(6), track.Cues[0].End);
        Assert.Equal("two", Assert.Single(track.GetCuesAt(S(7))).Text);
        track.AddTimedText(S(8), null, string.Empty);
        Assert.Empty(track.GetCuesAt(S(9)));
        track.AddTimedText(S(1), null, "one");
        Assert.Equal(2, track.Cues.Count);
    }

    // -------------------------------------------------------------------------------------------------------------
    // MediaPlayerView
    // -------------------------------------------------------------------------------------------------------------

    private const string ViewVideo = "headless://video?duration=10&width=320&height=240&fps=10";

    private static (Form Form, MediaPlayerView View, HeadlessMediaPlayback Media) ShowView(Size size, Action<MediaPlayerView>? setup = null)
    {
        HeadlessMediaPlayback media = ManualMedia();
        MediaPlayerView view = new() { Bounds = new Rectangle(Point.Empty, size), NTTouchInput = false };
        view.Player.Backend = media;
        setup?.Invoke(view);
        Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new Point(10, 10), ClientSize = size };
        form.Controls.Add(view);
        form.Show();
        DoEvents();
        view.Source = ViewVideo;
        WaitFor(() => view.Player.IsOpen);
        view.Play();
        Advance(media, 0.05);
        view.Pause();
        DoEvents();
        return (form, view, media);
    }

    [Fact]
    public void View_DrawsCaptionsInABoxAtTheBottomOfTheVideo()
    {
        (Form form, MediaPlayerView view, HeadlessMediaPlayback media) = ShowView(new Size(400, 300), v => v.ShowControls = false);
        using (form)
        {
            MediaCaptionTrack track = view.Player.AddCaptions([new MediaCaptionCue(S(0), S(5), "Hello captions")]);
            track.IsSelected = true;
            Bitmap shot = Snapshot(form, "media-captions");
            (Rectangle box, string text) = Assert.Single(view.NTCaptionLines);
            Assert.Equal("Hello captions", text);

            // Centered, near the bottom (5 % margin), a line of 1/19 of the video height.
            Assert.InRange(box.X + (box.Width / 2), 195, 205);
            Assert.InRange(box.Bottom, 270, 286);
            Assert.InRange(box.Height, 12, 17);

            // The box is black at 75 % over the blue and gray quarters; the text is white.
            Color left = shot.GetPixel(box.X + 1, box.Y + (box.Height / 2));
            Assert.InRange(left.R, 0, 10);
            Assert.InRange(left.G, 0, 10);
            Assert.InRange(left.B, 55, 75);
            bool white = false;
            for (int x = box.X; x < box.Right && !white; x++)
            {
                for (int y = box.Y; y < box.Bottom && !white; y++)
                {
                    Color c = shot.GetPixel(x, y);
                    white = c.R > 230 && c.G > 230 && c.B > 230;
                }
            }

            Assert.True(white);

            // Twice the scale: twice the line height.
            int height = box.Height;
            view.CaptionScale = 2;
            Snapshot(form, "media-captions-scaled");
            Assert.InRange(Assert.Single(view.NTCaptionLines).Box.Height, (height * 2) - 3, (height * 2) + 3);

            // Theme-independent colors set on the view.
            view.CaptionScale = 1;
            view.CaptionBackColor = Color.FromArgb(255, 255, 255, 0);
            shot = Snapshot(form, "media-captions-yellow");
            box = Assert.Single(view.NTCaptionLines).Box;
            Assert.Equal(Color.FromArgb(255, 255, 255, 0), shot.GetPixel(box.X + 1, box.Y + (box.Height / 2)));
        }
    }

    [Fact]
    public void View_PlacesCuesByTheirSettings()
    {
        (Form form, MediaPlayerView view, _) = ShowView(new Size(400, 300), v => v.ShowControls = false);
        using (form)
        {
            const string Vtt = "WEBVTT\n\n"
                + "00:00.000 --> 00:05.000 line:0\nTop line\n\n"
                + "00:00.000 --> 00:05.000 line:50%,center\nMiddle\n\n"
                + "00:00.000 --> 00:05.000 position:10% size:30% align:left\nLeft\n\n"
                + "00:00.000 --> 00:05.000\nFirst at the bottom\n\n"
                + "00:00.000 --> 00:05.000\nSecond at the bottom\nwith a long text that wraps over several lines because it is long\n";
            view.Player.AddCaptions(new MemoryStream(Encoding.UTF8.GetBytes(Vtt))).IsSelected = true;
            Snapshot(form, "media-captions-placed");
            Dictionary<string, Rectangle> boxes = view.NTCaptionLines.ToDictionary(l => l.Text, l => l.Box);

            // The video is 400 x 300 (4:3 fills it).
            Assert.InRange(boxes["Top line"].Y, 0, 4);
            Assert.InRange(boxes["Middle"].Y + (boxes["Middle"].Height / 2), 140, 160);
            Assert.InRange(boxes["Left"].X, 50, 70);

            // The auto-placed cues stack: the later one lowest, the wrapped one on several lines.
            Assert.True(boxes["First at the bottom"].Bottom <= boxes["Second at the bottom"].Top);
            Assert.True(view.NTCaptionLines.Count >= 7);
        }
    }

    [Fact]
    public void View_CaptionsMoveAboveTheTransportBar()
    {
        (Form form, MediaPlayerView view, _) = ShowView(new Size(400, 300));
        using (form)
        {
            view.Player.AddCaptions([new MediaCaptionCue(S(0), S(5), "Above the bar")]).IsSelected = true;
            Snapshot(form, "media-captions-bar");
            Assert.True(view.ControlsVisible);
            Rectangle box = Assert.Single(view.NTCaptionLines).Box;
            Assert.True(box.Bottom <= view.NTTransportBar.Top, $"{box} over the bar at {view.NTTransportBar.Top}");
        }
    }

    [Fact]
    public void CaptionsButton_TogglesOrOpensTheMenu()
    {
        (Form form, MediaPlayerView view, _) = ShowView(new Size(480, 270));
        using (form)
        {
            MediaTransportBar bar = view.NTTransportBar;
            Assert.False(bar.CaptionsButton.Visible);

            MediaCaptionTrack en = view.Player.AddCaptions([new MediaCaptionCue(S(0), S(5), "x")], "en");
            DoEvents();
            Assert.True(bar.CaptionsButton.Visible);
            Assert.Equal(AccessibleRole.CheckButton, bar.CaptionsButton.AccessibilityObject.Role);
            Assert.Equal("Subtitles and captions", bar.CaptionsButton.AccessibilityObject.Name);
            bar.CaptionsButton.AccessibilityObject.DoDefaultAction();
            Assert.True(en.IsSelected);
            Assert.True((bar.CaptionsButton.AccessibilityObject.State & AccessibleStates.Checked) != 0);
            Snapshot(form, "media-captions-button");
            bar.CaptionsButton.AccessibilityObject.DoDefaultAction();
            Assert.False(en.IsSelected);

            // Keyboard C.
            view.Focus();
            DoEvents();
            WindowOf(form).KeyPress(Keys.C, "c");
            Assert.True(en.IsSelected);
            WindowOf(form).KeyPress(Keys.C, "c");
            Assert.False(en.IsSelected);

            // Two tracks: a menu (Off, English, Deutsch).
            MediaCaptionTrack de = view.Player.AddCaptions([new MediaCaptionCue(S(0), S(5), "y")], "de", "Deutsch");
            DoEvents();
            Assert.Equal(AccessibleRole.ButtonMenu, bar.CaptionsButton.AccessibilityObject.Role);
            bar.CaptionsButton.AccessibilityObject.DoDefaultAction();
            ContextMenuStrip menu = Assert.IsType<ContextMenuStrip>(bar.CaptionsMenu);
            Assert.Equal(["Off", "English", "Deutsch"], menu.Items.Cast<ToolStripItem>().Select(i => i.Text));
            Assert.True(((ToolStripMenuItem)menu.Items[0]).Checked);
            menu.Items[2].PerformClick();
            DoEvents();
            Assert.True(de.IsSelected);
        }
    }
}
