// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GalleryMobile;

/// <summary>
///  Audio and video on a phone (shared by Gallery.Android and Gallery.iOS; docs/MEDIA.md): a <see cref="MediaPlayerView"/>
///  playing the generated SMPTE bars clip (bars.mp4, H.264 + AAC) with the system's decoders (android.media.MediaPlayer,
///  AVFoundation) and a second view with the audio layout playing a tone. Opened by the "Media ›" button or the deep link
///  winformsnt://gallery/media; winformsnt://gallery/media-test (and the iOS smoke run) runs <see cref="RunSelfTestAsync"/>,
///  which logs "MEDIATEST PASSED" or "MEDIATEST FAILED: ...".
/// </summary>
internal sealed class MediaPage : Form
{
    private readonly Label _status = new();

    public MediaPage()
    {
        Text = "Media";
        FormBorderStyle = FormBorderStyle.None;

        Panel header = new() { Dock = DockStyle.Top, Height = 48, BackColor = Color.FromArgb(0, 99, 177) };
        Button back = new() { Text = "‹ Back", AutoSize = true, Location = new Point(6, 8), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
        back.FlatAppearance.BorderSize = 0;
        back.Click += (s, e) => Close();
        header.Controls.Add(back);

        VideoView = new MediaPlayerView { Dock = DockStyle.Top, Height = 240, Loop = true, AccessibleName = "Color bars video" };
        AudioView = new MediaPlayerView { Dock = DockStyle.Top, Height = 110, AccessibleName = "Tone" };
        _status.Dock = DockStyle.Fill;
        _status.Padding = new Padding(8);
        _status.Text = "Tap the video to show the controls, double-tap its sides to seek.";

        Controls.Add(_status);
        Controls.Add(AudioView);
        Controls.Add(VideoView);
        Controls.Add(header);

        VideoView.Player.MediaFailed += (s, e) => _status.Text = "Video failed: " + e.ErrorException.Message;
        VideoView.Player.MediaOpened += (s, e) => _status.Text = $"{VideoView.Player.BackendName}: {VideoView.Player.NaturalVideoWidth}x{VideoView.Player.NaturalVideoHeight}, {VideoView.Player.Duration.TotalSeconds:0.0} s. Tap the video to show the controls, double-tap its sides to seek.";
        Load += (s, e) =>
        {
            try
            {
                // The sidecar captions next to the clip (bars.vtt: English) are loaded with it.
                Clip("bars.vtt");
                VideoView.Source = Clip("bars.mp4");
                AudioView.Source = Clip("tone.wav");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _status.Text = "The clips could not be read: " + ex.Message;
            }
        };
    }

    internal MediaPlayerView VideoView { get; }

    internal MediaPlayerView AudioView { get; }

    /// <summary>Where the logs of the self-test go (logcat or the console).</summary>
    internal static Action<string> LogSink { get; set; } = text => Console.WriteLine($"MEDIAPAGE: {text}");

    /// <summary>The path of a clip: Android copies its asset to the cache (MediaPlayer reads files), iOS has it in the bundle.</summary>
    internal static string Clip(string name)
    {
#if ANDROID
        Android.Content.Context context = Android.App.Application.Context;
        string path = Path.Combine(context.CacheDir!.AbsolutePath, "media-" + name);
        if (!File.Exists(path))
        {
            using Stream input = context.Assets!.Open("Media/" + name);
            using FileStream output = File.Create(path);
            input.CopyTo(output);
        }

        return path;
#elif IOS
        return Path.Combine(Foundation.NSBundle.MainBundle.BundlePath, "Media", name);
#else
        return Path.Combine(AppContext.BaseDirectory, "Media", name);
#endif
    }

    /// <summary>
    ///  Plays the bars clip and checks it: opened with its size and duration, playback moving, a decoded frame showing the
    ///  SMPTE bars (white, yellow, green, blue across the top). Returns the failures (none when it passed).
    /// </summary>
    internal async Task<List<string>> RunSelfTestAsync(Func<int, Task> delay)
    {
        List<string> failures = [];
        System.Windows.Forms.MediaPlayer player = VideoView.Player; // qualified: iOS has a MediaPlayer namespace
        for (int i = 0; i < 150 && player.State is MediaPlayerState.Opening or MediaPlayerState.Closed; i++)
        {
            await delay(100);
        }

        if (!player.IsOpen)
        {
            failures.Add($"the clip did not open ({player.State}: {player.LastError?.Message})");
            Report(failures);
            return failures;
        }

        LogSink($"opened with {player.BackendName}: {player.NaturalVideoWidth}x{player.NaturalVideoHeight}, {player.Duration.TotalSeconds:0.00} s, audio {player.HasAudio}");
        if (player.NaturalVideoWidth != 160 || player.NaturalVideoHeight != 120)
        {
            failures.Add($"video size {player.NaturalVideoWidth}x{player.NaturalVideoHeight} instead of 160x120");
        }

        player.Play();
        for (int i = 0; i < 100 && player.Position < TimeSpan.FromSeconds(0.4); i++)
        {
            await delay(100);
        }

        if (player.Position < TimeSpan.FromSeconds(0.4))
        {
            failures.Add($"playback did not move ({player.Position})");
        }

        player.Pause();
        await delay(300);
        using (Bitmap? frame = player.GetCurrentFrame())
        {
            if (frame is null || frame.Width < 160)
            {
                failures.Add("no decoded frame");
            }
            else
            {
                float sx = frame.Width / 160f, sy = frame.Height / 120f;
                Color At(int x, int y) => frame.GetPixel((int)(x * sx), (int)(y * sy));
                static bool Near(Color c, int r, int g, int b) => Math.Abs(c.R - r) <= 40 && Math.Abs(c.G - g) <= 40 && Math.Abs(c.B - b) <= 40;
                Color white = At(11, 30), yellow = At(34, 30), green = At(80, 30), blue = At(148, 30);
                LogSink($"frame {frame.Width}x{frame.Height}: white {white}, yellow {yellow}, green {green}, blue {blue}");
                if (!(Near(white, 255, 255, 255) && Near(yellow, 255, 255, 0) && Near(green, 0, 255, 0) && Near(blue, 0, 0, 255)))
                {
                    failures.Add("the frame does not show the color bars");
                }
            }
        }

        if (!AudioView.Player.IsOpen || AudioView.Player.HasVideo)
        {
            failures.Add($"the tone did not open as audio ({AudioView.Player.State}: {AudioView.Player.LastError?.Message})");
        }

        await CheckCaptionsAsync(player, delay, failures);
        await CheckStreamAsync(delay, failures);
        LogSink($"system media controls: {player.SystemMediaControls}, metadata: {player.Metadata}");

        // Picture in picture last (the activity becomes small; deep link it again to come back).
        if (VideoView.IsPictureInPictureSupported)
        {
            player.Play();
            VideoView.PictureInPicture = true;
            await delay(1500);
            LogSink($"picture in picture: {VideoView.PictureInPicture}");
            if (!VideoView.PictureInPicture)
            {
                if (OperatingSystem.IsAndroid())
                {
                    failures.Add("picture in picture did not start"); // iOS simulators may refuse AVKit's: logged only
                }
            }
        }
        else
        {
            LogSink("picture in picture: not supported here");
        }

        Report(failures);
        return failures;
    }

    /// <summary>The sidecar captions: a track, its first cue at the start of the clip.</summary>
    private static async Task CheckCaptionsAsync(System.Windows.Forms.MediaPlayer player, Func<int, Task> delay, List<string> failures)
    {
        LogSink($"captions: {player.Captions.Count} track(s)");
        if (player.Captions.Count == 0)
        {
            failures.Add("the sidecar captions (bars.vtt) were not loaded");
            return;
        }

        player.Captions[0].IsSelected = true;
        player.Position = TimeSpan.FromSeconds(0.3);
        await delay(300);
        string shown = string.Join(" / ", player.CurrentCaptions.Select(c => c.Text));
        LogSink("captions at 0.3 s: " + shown);
        if (!shown.Contains("SMPTE", StringComparison.Ordinal))
        {
            failures.Add("the caption at 0.3 s is \"" + shown + "\"");
        }
    }

    /// <summary>The clip from a stream (Android: a MediaDataSource; iOS: an AVAssetResourceLoader delegate).</summary>
    private static async Task CheckStreamAsync(Func<int, Task> delay, List<string> failures)
    {
        using FileStream stream = File.OpenRead(Clip("bars.mp4"));
        using System.Windows.Forms.MediaPlayer player = new();
        player.Open(stream, "video/mp4");
        for (int i = 0; i < 100 && player.State is MediaPlayerState.Opening; i++)
        {
            await delay(100);
        }

        LogSink($"stream: {player.State}, {player.NaturalVideoWidth}x{player.NaturalVideoHeight}, {player.Duration.TotalSeconds:0.00} s {player.LastError?.Message}");
        if (!player.IsOpen || player.NaturalVideoWidth != 160)
        {
            failures.Add($"the clip did not open from a stream ({player.State}: {player.LastError?.Message})");
        }
    }

    private static void Report(List<string> failures)
        => LogSink(failures.Count == 0 ? "MEDIATEST PASSED" : "MEDIATEST FAILED: " + string.Join("; ", failures));
}
